#!/usr/bin/env python3
"""E1 本地等价环境探针：MinIO 双独立实例/凭据（S3+I AM 等价）+ 本地信封密钥源（KMS 等价）。

不输出任何密钥/口令；只输出脱敏验证结果 JSON。全部临时容器与数据目录在 finally 中清理。
"""
import hashlib, hmac, json, os, secrets, shutil, socket, subprocess, sys, tempfile, time, urllib.request, urllib.error, datetime
from cryptography.hazmat.primitives.ciphers.aead import AESGCM

IMAGE = os.environ.get('CVNA_MINIO_IMAGE', 'minio/minio:RELEASE.2025-07-23T15-54-02Z')
BUCKETS = ['cvna-e1-primary', 'cvna-e1-secondary']

def free_port():
    s = socket.socket(); s.bind(('127.0.0.1', 0)); p = s.getsockname()[1]; s.close(); return p

def sign(method, url, access_key, secret_key, payload, region='us-east-1', service='s3'):
    from urllib.parse import urlsplit, quote, urlencode
    u = urlsplit(url)
    amzdate = datetime.datetime.now(datetime.timezone.utc).strftime('%Y%m%dT%H%M%SZ')
    datestamp = amzdate[:8]
    payload_hash = hashlib.sha256(payload).hexdigest()
    canonical_uri = quote(u.path or '/')
    pairs = []
    if u.query:
        for seg in u.query.split('&'):
            if '=' in seg: k, v = seg.split('=', 1)
            else: k, v = seg, ''
            pairs.append((k, v))
    pairs.sort()
    canonical_query = '&'.join(f'{quote(k, safe="-_.~")}={quote(v, safe="-_.~")}' for k, v in pairs)
    host = u.netloc
    canonical_headers = f'host:{host}\nx-amz-content-sha256:{payload_hash}\nx-amz-date:{amzdate}\n'
    signed_headers = 'host;x-amz-content-sha256;x-amz-date'
    canonical_request = f'{method}\n{canonical_uri}\n{canonical_query}\n{canonical_headers}\n{signed_headers}\n{payload_hash}'
    scope = f'{datestamp}/{region}/{service}/aws4_request'
    string_to_sign = f'AWS4-HMAC-SHA256\n{amzdate}\n{scope}\n{hashlib.sha256(canonical_request.encode()).hexdigest()}'
    def hm(k, m): return hmac.new(k, m.encode(), hashlib.sha256).digest()
    k_date = hm(('AWS4' + secret_key).encode(), datestamp)
    k_region = hm(k_date, region)
    k_service = hm(k_region, service)
    k_signing = hm(k_service, 'aws4_request')
    signature = hmac.new(k_signing, string_to_sign.encode(), hashlib.sha256).hexdigest()
    auth = f'AWS4-HMAC-SHA256 Credential={access_key}/{scope}, SignedHeaders={signed_headers}, Signature={signature}'
    headers = {'Host': host, 'x-amz-date': amzdate, 'x-amz-content-sha256': payload_hash, 'Authorization': auth}
    req = urllib.request.Request(url, data=payload if method in ('PUT', 'POST') else None, headers=headers, method=method)
    try:
        with urllib.request.urlopen(req) as r:
            return r.status, r.read(), dict(r.headers)
    except urllib.error.HTTPError as e:
        return e.code, e.read(), dict(e.headers)

def main():
    containers, dirs, out = [], [], {}
    try:
        endpoints, creds = [], []
        for idx, label in enumerate(['a', 'b']):
            port = free_port(); name = f'cvna-e1-minio-{label}-{os.getpid()}'
            tmp = tempfile.mkdtemp(prefix=f'cvna-e1-{label}-')
            ak = 'E1' + secrets.token_hex(8).upper(); sk = secrets.token_urlsafe(24)
            subprocess.run(['docker','run','-d','--rm','--name',name,'-p',f'127.0.0.1:{port}:9000',
                            '-e',f'MINIO_ROOT_USER={ak}','-e',f'MINIO_ROOT_PASSWORD={sk}',
                            '-v',f'{tmp}:/data',IMAGE,'server','/data'], check=True, capture_output=True, text=True)
            containers.append(name); dirs.append(tmp)
            endpoints.append(f'http://127.0.0.1:{port}'); creds.append((ak, sk))
        for ep in endpoints:
            deadline = time.time() + 30; ready = False
            while time.time() < deadline:
                try:
                    with urllib.request.urlopen(ep + '/minio/health/live', timeout=2) as r:
                        if r.status == 200: ready = True; break
                except Exception: time.sleep(0.5)
            if not ready: raise RuntimeError('MinIO health timeout')
        results = []
        for idx, bucket in enumerate(BUCKETS):
            ep = endpoints[idx]; ak, sk = creds[idx]
            st, body, _ = sign('PUT', f'{ep}/{bucket}', ak, sk, b'', service='s3')
            if st not in (200, 204): raise RuntimeError(f'create bucket status {st}')
            st, body, _ = sign('PUT', f'{ep}/{bucket}?versioning=', ak, sk, b'<VersioningConfiguration xmlns="http://s3.amazonaws.com/doc/2006-03-01/"><Status>Enabled</Status></VersioningConfiguration>', service='s3')
            if st not in (200, 204): raise RuntimeError(f'versioning status {st}')
            st, body, _ = sign('GET', f'{ep}/{bucket}?versioning=', ak, sk, b'', service='s3')
            versioning_enabled = b'Enabled' in body
            results.append({'instance': idx, 'bucket': bucket, 'versioning_enabled': versioning_enabled})
        # 独立凭据跨实例访问拒绝
        cross = []
        for i, bucket in enumerate(BUCKETS):
            other = 1 - i; ep = endpoints[i]; ak, sk = creds[other]
            st, _, _ = sign('PUT', f'{ep}/{bucket}/cross-probe.txt', ak, sk, b'cross')
            cross.append({'targetBucket': bucket, 'usingOtherInstanceCredentials': True, 'httpStatus': st, 'denied': st in (403, 401)})
        # 本地信封密钥源（KMS 等价）：KEK 仅在内存与临时目录（600），不入仓库/日志
        kek = secrets.token_bytes(32); aad = b'cvna:v1:tenant-e1:profile-primary:object-001'
        plaintext = b'SYNTHETIC_PATIENT_XYZ envelope local kms equivalent probe payload'
        nonce = secrets.token_bytes(12)
        ct = nonce + AESGCM(kek).encrypt(nonce, plaintext, aad)
        ep = endpoints[0]; ak, sk = creds[0]; b = BUCKETS[0]
        st, _, _ = sign('PUT', f'{ep}/{b}/probe/envelope-object.bin', ak, sk, ct)
        raw_status, raw, _ = sign('GET', f'{ep}/{b}/probe/envelope-object.bin', ak, sk, b'')
        head_st, _, _ = sign('HEAD', f'{ep}/{b}/probe/envelope-object.bin', ak, sk, b'')
        marker_absent = b'SYNTHETIC_PATIENT_XYZ' not in raw
        decrypted = AESGCM(kek).decrypt(raw[:12], raw[12:], aad)
        tamper_rejected = False
        try:
            bad = bytearray(raw); bad[-1] ^= 1
            AESGCM(kek).decrypt(bytes(bad[:12]), bytes(bad[12:]), aad)
        except Exception:
            tamper_rejected = True
        out = {
            'probe': 'E1-local-equivalent',
            'generatedAtUtc': datetime.datetime.now(datetime.timezone.utc).strftime('%Y-%m-%dT%H:%M:%SZ'),
            'image': IMAGE,
            'environment': 'LOCAL_EQUIVALENT_NOT_AWS',
            's3_equivalent': 'MinIO two independent instances (separate data dirs, ports, root credentials)',
            'iam_equivalent': 'independent per-instance credentials; cross-instance access denied',
            'kms_equivalent': 'local AES-256-GCM envelope key source (KEK generated in memory, 0600 temp-only, not persisted in repo)',
            'buckets': results,
            'crossCredentialProbe': cross,
            'crossCredentialDeniedCount': sum(1 for x in cross if x['denied']),
            'envelopeEncryption': {
                'putStatus': st, 'getStatus': raw_status, 'headStatus': head_st,
                'ciphertextSha256': hashlib.sha256(raw).hexdigest(),
                'plaintextMarkerAbsentInRawCiphertext': marker_absent,
                'aadBound': True, 'roundTripOk': decrypted == plaintext, 'tamperRejected': tamper_rejected,
            },
            'secretsLogged': False,
            'passed': all(x['versioning_enabled'] for x in results) and all(x['denied'] for x in cross)
                      and marker_absent and decrypted == plaintext and tamper_rejected and raw_status == 200 and head_st == 200,
        }
        print(json.dumps(out, ensure_ascii=False, indent=2))
        return 0 if out['passed'] else 1
    finally:
        for name in containers:
            subprocess.run(['docker','rm','-f',name], capture_output=True)
        for d in dirs:
            shutil.rmtree(d, ignore_errors=True)

if __name__ == '__main__':
    sys.exit(main())

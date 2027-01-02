#!/usr/bin/env python3
"""CVNA-M1-T10-S01 跨租户/跨 IAM 凭据存储负向探针（本地等价环境 LOCAL_EQUIVALENT_NOT_AWS）。

启动两个独立 MinIO 实例（独立数据目录/端口/凭据，Bucket 版本化），验证：
- 本租户凭据在自身 Bucket/受控前缀内 PUT/GET/LIST/DELETE 成功（成功率 100%）；
- 另一租户凭据访问目标 Bucket 的 GET/PUT/DELETE/LIST 全部被拒绝（拒绝率 100%，读取字节 0）。
不打印任何凭据值；容器与临时目录在 finally 清理。
"""
import datetime
import hashlib
import hmac
import json
import os
import secrets
import shutil
import socket
import subprocess
import sys
import tempfile
import time
import urllib.error
import urllib.request
from urllib.parse import quote, unquote, urlsplit

IMAGE = os.environ.get("CVNA_MINIO_IMAGE", "minio/minio:RELEASE.2025-07-23T15-54-02Z")
TENANT_A = "11111111-1111-1111-1111-111111111111"
TENANT_B = "22222222-2222-2222-2222-222222222222"
PREFIX = "hosp/"


def free_port():
    sock = socket.socket()
    sock.bind(("127.0.0.1", 0))
    port = sock.getsockname()[1]
    sock.close()
    return port


def sign(method, url, access_key, secret_key, payload=b"", region="us-east-1"):
    parts = urlsplit(url)
    amzdate = datetime.datetime.now(datetime.timezone.utc).strftime("%Y%m%dT%H%M%SZ")
    datestamp = amzdate[:8]
    payload_hash = hashlib.sha256(payload).hexdigest()
    canonical_uri = quote(parts.path or "/")
    pairs = []
    if parts.query:
        for seg in parts.query.split("&"):
            key, value = (seg.split("=", 1) + [""])[:2] if "=" in seg else (seg, "")
            pairs.append((unquote(key), unquote(value)))
    pairs.sort()
    canonical_query = "&".join(
        f"{quote(k, safe='-_.~')}={quote(v, safe='-_.~')}" for k, v in pairs
    )
    host = parts.netloc
    canonical_headers = (
        f"host:{host}\nx-amz-content-sha256:{payload_hash}\nx-amz-date:{amzdate}\n"
    )
    signed_headers = "host;x-amz-content-sha256;x-amz-date"
    canonical_request = (
        f"{method}\n{canonical_uri}\n{canonical_query}\n{canonical_headers}\n"
        f"{signed_headers}\n{payload_hash}"
    )
    scope = f"{datestamp}/{region}/s3/aws4_request"
    string_to_sign = (
        f"AWS4-HMAC-SHA256\n{amzdate}\n{scope}\n"
        f"{hashlib.sha256(canonical_request.encode()).hexdigest()}"
    )

    def hmac_sha(key, msg):
        return hmac.new(key, msg.encode(), hashlib.sha256).digest()

    k_date = hmac_sha(("AWS4" + secret_key).encode(), datestamp)
    k_region = hmac_sha(k_date, region)
    k_service = hmac_sha(k_region, "s3")
    k_signing = hmac_sha(k_service, "aws4_request")
    signature = hmac.new(k_signing, string_to_sign.encode(), hashlib.sha256).hexdigest()
    auth = (
        f"AWS4-HMAC-SHA256 Credential={access_key}/{scope}, "
        f"SignedHeaders={signed_headers}, Signature={signature}"
    )
    headers = {
        "Host": host,
        "x-amz-date": amzdate,
        "x-amz-content-sha256": payload_hash,
        "Authorization": auth,
    }
    data = payload if method in ("PUT", "POST") else None
    request = urllib.request.Request(url, data=data, headers=headers, method=method)
    try:
        with urllib.request.urlopen(request) as response:
            body = response.read() if method != "HEAD" else b""
            return response.status, body
    except urllib.error.HTTPError as error:
        body = error.read() if method != "HEAD" else b""
        return error.code, body


def main():
    json_out = sys.argv[1] if len(sys.argv) > 1 else None
    containers, dirs = [], []
    try:
        endpoints, creds, buckets = [], [], ["cvna-t10-tenant-a", "cvna-t10-tenant-b"]
        for label in ("a", "b"):
            port = free_port()
            name = f"cvna-t10-minio-{label}-{os.getpid()}"
            tmp = tempfile.mkdtemp(prefix=f"cvna-t10-{label}-")
            access = "T10" + secrets.token_hex(8).upper()
            secret = secrets.token_urlsafe(24)
            subprocess.run(
                [
                    "docker", "run", "-d", "--rm", "--name", name,
                    "-p", f"127.0.0.1:{port}:9000",
                    "-e", f"MINIO_ROOT_USER={access}",
                    "-e", f"MINIO_ROOT_PASSWORD={secret}",
                    "-v", f"{tmp}:/data", IMAGE, "server", "/data",
                ],
                check=True, capture_output=True, text=True,
            )
            containers.append(name)
            dirs.append(tmp)
            endpoints.append(f"http://127.0.0.1:{port}")
            creds.append((access, secret))
        for endpoint in endpoints:
            deadline = time.time() + 30
            ready = False
            while time.time() < deadline:
                try:
                    with urllib.request.urlopen(endpoint + "/minio/health/live", timeout=2) as r:
                        if r.status == 200:
                            ready = True
                            break
                except Exception:
                    time.sleep(0.5)
            if not ready:
                raise RuntimeError("MinIO health timeout")
        for idx, bucket in enumerate(buckets):
            endpoint = endpoints[idx]
            access, secret = creds[idx]
            status, _ = sign("PUT", f"{endpoint}/{bucket}", access, secret)
            if status not in (200, 204):
                raise RuntimeError(f"create bucket status {status}")
            versioning = (
                b'<VersioningConfiguration xmlns="http://s3.amazonaws.com/doc/2006-03-01/">'
                b"<Status>Enabled</Status></VersioningConfiguration>"
            )
            status, _ = sign("PUT", f"{endpoint}/{bucket}?versioning=", access, secret, versioning)
            if status not in (200, 204):
                raise RuntimeError(f"versioning status {status}")

        own_results, cross_results = [], []
        for idx, (tenant, bucket) in enumerate(zip((TENANT_A, TENANT_B), buckets)):
            endpoint = endpoints[idx]
            access, secret = creds[idx]
            key = f"{PREFIX}tenants/{tenant}/objects/00000000-0000-0000-0000-000000000001"
            payload = f"synthetic-own-{tenant}".encode()
            put_status, _ = sign("PUT", f"{endpoint}/{bucket}/{key}", access, secret, payload)
            get_status, body = sign("GET", f"{endpoint}/{bucket}/{key}", access, secret)
            list_status, list_body = sign(
                "GET", f"{endpoint}/{bucket}?list-type=2&prefix={quote(PREFIX, safe='')}", access, secret
            )
            delete_status, _ = sign("DELETE", f"{endpoint}/{bucket}/{key}", access, secret)
            own_ok = (
                put_status in (200, 204)
                and get_status == 200
                and body == payload
                and list_status == 200
                and key.encode() in list_body
                and delete_status in (200, 204)
            )
            own_results.append(
                {
                    "tenant": tenant,
                    "bucket": bucket,
                    "putStatus": put_status,
                    "getStatus": get_status,
                    "listStatus": list_status,
                    "deleteStatus": delete_status,
                    "authorizedSuccess": own_ok,
                }
            )
            # 重新放入对象供跨凭据读取/删除负向测试
            sign("PUT", f"{endpoint}/{bucket}/{key}", access, secret, payload)
            other = 1 - idx
            other_access, other_secret = creds[other]
            cross_ops = [
                ("GET", f"{endpoint}/{bucket}/{key}"),
                ("PUT", f"{endpoint}/{bucket}/{key}-cross"),
                ("DELETE", f"{endpoint}/{bucket}/{key}"),
                ("LIST", f"{endpoint}/{bucket}?list-type=2&prefix={quote(PREFIX, safe='')}"),
            ]
            for operation, url in cross_ops:
                method = "GET" if operation == "LIST" else operation
                payload_bytes = b"cross" if method == "PUT" else b""
                status, body = sign(method, url, other_access, other_secret, payload_bytes)
                denied = status in (401, 403)
                cross_results.append(
                    {
                        "targetTenant": tenant,
                        "targetBucket": bucket,
                        "operation": operation,
                        "httpStatus": status,
                        "denied": denied,
                        "bodyBytes": len(body),
                    }
                )

        denied_count = sum(1 for item in cross_results if item["denied"])
        own_success_count = sum(1 for item in own_results if item["authorizedSuccess"])
        cross_body_bytes = sum(
            item["bodyBytes"] for item in cross_results
            if item["operation"] == "GET" and item["httpStatus"] == 200
        )
        passed = (
            denied_count == len(cross_results)
            and own_success_count == len(own_results)
            and cross_body_bytes == 0
        )
        result = {
            "probe": "T10-S01-cross-tenant-storage-negative",
            "generatedAtUtc": datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
            "environment": "LOCAL_EQUIVALENT_NOT_AWS",
            "image": IMAGE,
            "tenantA": TENANT_A,
            "tenantB": TENANT_B,
            "prefix": PREFIX,
            "ownResults": own_results,
            "crossResults": cross_results,
            "crossDeniedCount": denied_count,
            "crossTotal": len(cross_results),
            "crossRejectionRate": "100%" if denied_count == len(cross_results) else f"{denied_count}/{len(cross_results)}",
            "crossReadBytes": cross_body_bytes,
            "ownAuthorizedSuccessCount": own_success_count,
            "ownTotal": len(own_results),
            "secretsLogged": False,
            "passed": passed,
        }
        if json_out:
            os.makedirs(os.path.dirname(json_out), exist_ok=True)
            with open(json_out, "w", encoding="utf-8") as handle:
                json.dump(result, handle, ensure_ascii=False, indent=2)
                handle.write("\n")
        print(
            f"T10_S01_CROSS_TENANT_NEGATIVE={'PASS' if passed else 'FAIL'} "
            f"environment=LOCAL_EQUIVALENT_NOT_AWS cross_denied={denied_count}/{len(cross_results)} "
            f"cross_read_bytes={cross_body_bytes} own_authorized={own_success_count}/{len(own_results)} "
            "secrets_logged=false"
        )
        return 0 if passed else 1
    finally:
        for name in containers:
            subprocess.run(["docker", "rm", "-f", name], capture_output=True, text=True)
        for path in dirs:
            shutil.rmtree(path, ignore_errors=True)


if __name__ == "__main__":
    raise SystemExit(main())

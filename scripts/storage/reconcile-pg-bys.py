#!/usr/bin/env python3
"""PG-BYS 对账脚本（CVNA-M1-T10-S02）：对比 PostgreSQL storage.storage_object 与 BYOS 桶内对象。

输入（环境变量，均不打印值）：
  CLOUDVNA_RECON_POSTGRES         PostgreSQL URI（如 postgresql://postgres@127.0.0.1:PORT/cloudvna_recon）
  CLOUDVNA_RECON_TENANT_ID        租户 UUID
  CLOUDVNA_RECON_PROFILE_ID       StorageProfile UUID
  CLOUDVNA_RECON_S3_ENDPOINT      BYOS S3 端点（http://127.0.0.1:PORT 或 https://...）
  CLOUDVNA_RECON_S3_BUCKET        Bucket
  CLOUDVNA_RECON_S3_REGION        Region（默认 us-east-1）
  CLOUDVNA_RECON_S3_ACCESS_KEY    环境注入凭据
  CLOUDVNA_RECON_S3_SECRET_KEY    环境注入凭据
  CLOUDVNA_RECON_S3_PREFIX        受控前缀（默认空表示桶根）
  CLOUDVNA_RECON_PGPASSWORD       可选，传给 docker psql 的 PGPASSWORD
选项：
  --check-hashes   对存在且长度一致的对象做流式 SHA-256 校验（GET 全量读取）
输出：stdout 仅输出确定性 JSON 报告；差异存在退出码 4，无差异 0，配置错误 2。
"""
import datetime
import hashlib
import hmac
import json
import os
import re
import subprocess
import sys
import urllib.error
import urllib.request
import xml.etree.ElementTree as ET
from urllib.parse import quote, unquote, urlsplit

GUID_RE = re.compile(r"^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$")


def sign(method, url, access_key, secret_key, region, payload=b""):
    parts = urlsplit(url)
    amzdate = datetime.datetime.now(datetime.timezone.utc).strftime("%Y%m%dT%H%M%SZ")
    datestamp = amzdate[:8]
    payload_hash = hashlib.sha256(payload).hexdigest()
    canonical_uri = quote(parts.path or "/")
    pairs = []
    if parts.query:
        for seg in parts.query.split("&"):
            if "=" in seg:
                key, value = seg.split("=", 1)
            else:
                key, value = seg, ""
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
            return response.status, body, dict(response.headers)
    except urllib.error.HTTPError as error:
        body = error.read() if method != "HEAD" else b""
        return error.code, body, dict(error.headers)


def require_env(name):
    value = os.environ.get(name, "").strip()
    if not value:
        raise RuntimeError(f"缺少必需环境变量：{name}")
    return value


def query_db(uri, tenant_id, profile_id):
    sql = (
        "SELECT object_key, byte_size, sha256 FROM storage.storage_object "
        f"WHERE tenant_id = '{tenant_id}' AND storage_profile_id = '{profile_id}' "
        "ORDER BY object_key"
    )
    command = [
        "docker", "run", "--rm", "--network", "host", "-e", "PGPASSWORD",
        "postgres:16", "psql", uri, "-X", "-A", "-t", "-F", "\t", "-c", sql,
    ]
    env = dict(os.environ)
    env["PGPASSWORD"] = os.environ.get("CLOUDVNA_RECON_PGPASSWORD", "")
    completed = subprocess.run(command, capture_output=True, text=True, env=env)
    if completed.returncode != 0:
        raise RuntimeError("PostgreSQL 查询失败（退出码非 0）")
    records = []
    for line in completed.stdout.splitlines():
        if not line.strip():
            continue
        parts = line.split("\t")
        if len(parts) != 3:
            raise RuntimeError("PostgreSQL 返回列数非法")
        records.append(
            {"objectKey": parts[0], "byteSize": int(parts[1]), "sha256": parts[2]}
        )
    return records


def list_bucket(endpoint, bucket, region, access, secret, prefix):
    objects = {}
    token = None
    while True:
        query = f"list-type=2&prefix={quote(prefix, safe='')}"
        if token:
            query += f"&continuation-token={quote(token, safe='')}"
        status, body, _ = sign(
            "GET", f"{endpoint}/{bucket}?{query}", access, secret, region
        )
        if status != 200:
            raise RuntimeError(f"ListObjectsV2 失败：HTTP {status}")
        root = ET.fromstring(body)
        ns = {"s3": "http://s3.amazonaws.com/doc/2006-03-01/"}
        for item in root.findall("s3:Contents", ns):
            key = item.findtext("s3:Key", default="", namespaces=ns)
            size = int(item.findtext("s3:Size", default="0", namespaces=ns))
            objects[key] = size
        truncated = (root.findtext("s3:IsTruncated", default="false", namespaces=ns) or "").lower() == "true"
        next_token = root.findtext("s3:NextContinuationToken", default=None, namespaces=ns)
        if not truncated or not next_token:
            return objects
        token = next_token


def fetch_sha256(endpoint, bucket, region, access, secret, key):
    status, body, _ = sign(
        "GET", f"{endpoint}/{bucket}/{quote(key, safe='/')}", access, secret, region
    )
    if status != 200:
        raise RuntimeError(f"GetObject 失败：HTTP {status}")
    return hashlib.sha256(body).hexdigest()


def main():
    check_hashes = "--check-hashes" in sys.argv[1:]
    try:
        uri = require_env("CLOUDVNA_RECON_POSTGRES")
        tenant_id = require_env("CLOUDVNA_RECON_TENANT_ID").lower()
        profile_id = require_env("CLOUDVNA_RECON_PROFILE_ID").lower()
        endpoint = require_env("CLOUDVNA_RECON_S3_ENDPOINT").rstrip("/")
        bucket = require_env("CLOUDVNA_RECON_S3_BUCKET")
        region = os.environ.get("CLOUDVNA_RECON_S3_REGION", "us-east-1").strip() or "us-east-1"
        access = require_env("CLOUDVNA_RECON_S3_ACCESS_KEY")
        secret = require_env("CLOUDVNA_RECON_S3_SECRET_KEY")
        prefix = os.environ.get("CLOUDVNA_RECON_S3_PREFIX", "")
        if not GUID_RE.match(tenant_id) or not GUID_RE.match(profile_id):
            raise RuntimeError("TENANT_ID/PROFILE_ID 必须为规范小写 UUID")
    except RuntimeError as error:
        print(json.dumps({"error": str(error)}, ensure_ascii=False))
        return 2

    records = query_db(uri, tenant_id, profile_id)
    bucket_objects = list_bucket(endpoint, bucket, region, access, secret, prefix)
    issues = []
    db_keys = set()
    for record in records:
        key = record["objectKey"]
        db_keys.add(key)
        if key not in bucket_objects:
            issues.append(
                {
                    "objectKey": key,
                    "kind": "MissingInBucket",
                    "detail": f"DB 记录存在但 BYOS 对象缺失（db_bytes={record['byteSize']}）",
                }
            )
            continue
        if bucket_objects[key] != record["byteSize"]:
            issues.append(
                {
                    "objectKey": key,
                    "kind": "SizeMismatch",
                    "detail": f"DB 字节数 {record['byteSize']} 与 BYOS {bucket_objects[key]} 不一致",
                }
            )
            continue
        if check_hashes:
            observed = fetch_sha256(endpoint, bucket, region, access, secret, key)
            if observed != record["sha256"].lower():
                issues.append(
                    {
                        "objectKey": key,
                        "kind": "HashMismatch",
                        "detail": "BYOS 抽样读取 SHA-256 与 DB sha256 不一致",
                    }
                )
    for key in sorted(bucket_objects):
        if key not in db_keys:
            issues.append(
                {
                    "objectKey": key,
                    "kind": "OrphanInBucket",
                    "detail": f"BYOS 对象无 DB 引用（bucket_bytes={bucket_objects[key]}）",
                }
            )
    issues.sort(key=lambda item: (item["objectKey"], item["kind"]))
    kinds = ["HashMismatch", "MissingInBucket", "OrphanInBucket", "SizeMismatch"]
    counts = {kind: sum(1 for issue in issues if issue["kind"] == kind) for kind in kinds}
    has_differences = bool(issues)
    severity = "None" if not has_differences else (
        "Medium" if all(issue["kind"] == "OrphanInBucket" for issue in issues) else "High"
    )
    report = {
        "schema": "cvna-pg-bys-reconciliation:v1",
        "tenantId": tenant_id,
        "storageProfileId": profile_id,
        "bucket": bucket,
        "generatedAt": datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
        "hasDifferences": has_differences,
        "alertSeverity": severity,
        "issueCounts": counts,
        "issues": issues,
    }
    print(json.dumps(report, ensure_ascii=False, sort_keys=False))
    return 4 if has_differences else 0


if __name__ == "__main__":
    raise SystemExit(main())

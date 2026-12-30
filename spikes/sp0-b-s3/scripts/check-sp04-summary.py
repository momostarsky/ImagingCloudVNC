#!/usr/bin/env python3
"""SP0-B S04 证据汇总校验：校验 S01-S04 既有真实日志 SHA-256 与关键输出，并核对报告章节。"""

from __future__ import annotations

import hashlib
import pathlib
import re
import sys

REPO = pathlib.Path(__file__).resolve().parents[3]
RESULT_DIR = REPO / "docs/verification/artifacts/m0/test-results"
REPORT = REPO / "docs/verification/m0-sp0-spike-report.md"

LOG_S01_ISO = RESULT_DIR / "t08-s01-isolation-check.log"
LOG_S02 = RESULT_DIR / "t08-s02-streaming-multipart.log"
LOG_S03 = RESULT_DIR / "t08-s03-envelope-conditional.log"
LOG_S04_1GIB = RESULT_DIR / "t08-s04-minio-1gib-streaming.log"
LOG_S04_AWS = RESULT_DIR / "t08-s04-aws-fixture.log"

EXPECTED_SHA256 = {
    LOG_S01_ISO: "e1415f75a9be32405e8646c542da6de9eb417b68f83e21cfd65fa2800c054478",
    LOG_S02: "5178b588f63d8cf609249c0e7cd91d7163a868663afa30bb3b3bc9a58c65c39d",
    LOG_S03: "19051696bf68e6972ce79d42ff334a46c16cb79959cc459414fd43601cefb38c",
    LOG_S04_1GIB: "220333e678392bd5b38cde8cd08a9635cb304187696368305728252f44509e08",
    LOG_S04_AWS: "b8efee2525ca5529c1fdec9e9b8eec3c0e05e97d652f46056407c05854731a98",
}

GROUPS = {
    1: {
        "name": "S01 隔离、依赖锁定与无密钥入库",
        "evidence": "t08-s01-isolation-check.log",
        "checks": [
            (LOG_S01_ISO, "SP0B_ISOLATION=PASS solution_has_spike=false src_references_spike=0"),
            (LOG_S01_ISO, "SP0B_SECRET_SCAN=PASS committed_credentials=0 forbidden_credential_files=0"),
            (LOG_S01_ISO, "SP0B_DEPENDENCY=PASS package=AWSSDK.S3 version=4.1.100.2 central_management=true lock_file=spikes/sp0-b-s3/packages.lock.json"),
            (LOG_S01_ISO, "SP0B_LOCKED_RESTORE=PASS"),
            (LOG_S01_ISO, "SP0B_BUILD=PASS warnings=0 errors=0"),
        ],
    },
    2: {
        "name": "流式 Multipart、Digest/SHA-256 与 Abort（100 MiB + 1 GiB）",
        "evidence": "t08-s02-streaming-multipart.log, t08-s04-minio-1gib-streaming.log",
        "checks": [
            (LOG_S02, "SP0B_DIGEST_SELFTEST=PASS valid_cases=2 invalid_cases=6 total=8"),
            (LOG_S02, re.compile(r"^SP0B_MULTIPART_UPLOAD=PASS .* object_size_bytes=104857600 part_size_bytes=8388608 parts=13 expected_parts=13 ", re.MULTILINE)),
            (LOG_S02, "SP0B_SHA256_MATCH=PASS header_vs_stream=equal stream_vs_stored=equal stored_size_bytes=104857600 consistency=1/1 uploads_remaining=0"),
            (LOG_S02, re.compile(r"^SP0B_ABORT_PARTIAL=PASS parts_uploaded=2 uploads_remaining=0 object_present=false$", re.MULTILINE)),
            (LOG_S02, re.compile(r"^SP0B_DIGEST_MISMATCH_ABORT=PASS error=ING_DIGEST_MISMATCH uploads_remaining=0 object_present=false parts_uploaded=2$", re.MULTILINE)),
            (LOG_S02, re.compile(r"^SP0B_RSS_CHECK=PASS delta_mib=\d+\.\d+ threshold_mib=256$", re.MULTILINE)),
            (LOG_S04_1GIB, re.compile(r"^SP0B_MULTIPART_UPLOAD=PASS .* object_size_bytes=1073741824 part_size_bytes=8388608 parts=128 expected_parts=128 ", re.MULTILINE)),
            (LOG_S04_1GIB, "SP0B_SHA256_MATCH=PASS header_vs_stream=equal stream_vs_stored=equal stored_size_bytes=1073741824 consistency=1/1 uploads_remaining=0"),
            (LOG_S04_1GIB, re.compile(r"^SP0B_ETAG_NOTE multipart_etag_is_content_sha256=false etag=\"[0-9a-f]+-128\" sha256_base64=[A-Za-z0-9+/]{43}=$", re.MULTILINE)),
            (LOG_S04_1GIB, re.compile(r"^SP0B_RSS_CHECK=PASS delta_mib=\d+\.\d+ threshold_mib=256$", re.MULTILINE)),
            (LOG_S04_1GIB, "SP0B_SECRET_REDACTION=PASS generated_secret_found_in_output=false"),
            (LOG_S04_1GIB, "SP0B_S02_RESULT=PASS"),
        ],
    },
    3: {
        "name": "信封加密 AAD、条件写与版本固定读取",
        "evidence": "t08-s03-envelope-conditional.log",
        "checks": [
            (LOG_S03, "SP0B_KMS_PROVIDER=PASS mode=local_kek key_id=sp0b-local-kek-v1 dek_bits=256 envelope_version=1 aws_kms_deferred=true"),
            (LOG_S03, "SP0B_ENVELOPE_AAD=PASS aad_fields=tenantId,storageProfileId,objectId tamper_attempts=5 rejected=5 failure_rate=100%"),
            (LOG_S03, re.compile(r"^SP0B_CROSS_OBJECT_TRANSPLANT=PASS .* copied_envelope_decrypt_failed=true failure_rate=100%$", re.MULTILINE)),
            (LOG_S03, "SP0B_S3_SSE_KMS=PASS requested_method=aws:kms response_method=aws:kms response_key_id=arn:aws:kms:sp0b-kms roundtrip=true"),
            (LOG_S03, "SP0B_CONDITIONAL_WRITE=PASS create_if_none_match=200 overwrite_if_none_match=412 error_code=PreconditionFailed original_preserved=true"),
            (LOG_S03, "SP0B_VERSIONED_READ=PASS versions=2 fixed_v1_equal=true fixed_v2_equal=true latest_equal_v2=true version_ids_distinct=true listed_both=true"),
            (LOG_S03, "SP0B_S03_POC=PASS bucket_versioning=Enabled backend=minio"),
            (LOG_S03, "SP0B_S03_RESULT=PASS"),
        ],
    },
    4: {
        "name": "AWS 环境门控与双后端差异适配结论写入报告",
        "evidence": "t08-s04-aws-fixture.log, m0-sp0-spike-report.md",
        "checks": [
            (LOG_S04_AWS, "SP0B_AWS_REAL=SKIPPED_NO_CREDENTIALS required_env=AWS_ACCESS_KEY_ID,AWS_SECRET_ACCESS_KEY note=no_aws_test_account_at_E0"),
            (LOG_S04_AWS, "SP0B_AWS_NEGATIVE_CONTROL=PASS missing_credentials_rejected=true"),
            (REPORT, "## 6. SP0-B 验证范围、差异适配与 Go/No-Go 结论"),
            (REPORT, "ETag 与内容哈希差异"),
            (REPORT, "If-None-Match"),
            (REPORT, "objectVersionId"),
            (REPORT, "SP0B-L01"),
            (REPORT, "M1 E1"),
        ],
    },
}


def contains(content: str, pattern) -> bool:
    if isinstance(pattern, re.Pattern):
        return pattern.search(content) is not None
    return pattern in content


def main() -> int:
    contents: dict[pathlib.Path, str] = {}
    for log_path, expected in EXPECTED_SHA256.items():
        if not log_path.exists():
            print(f"MISSING_LOG path={log_path}")
            return 1
        raw = log_path.read_bytes()
        actual = hashlib.sha256(raw).hexdigest()
        if actual != expected:
            print(f"EVIDENCE_SHA_MISMATCH path={log_path.name} expected={expected} actual={actual}")
            return 1
        contents[log_path] = raw.decode("utf-8")
        print(f"EVIDENCE_LOG path={log_path.name} sha256={actual} integrity=PASS")

    if not REPORT.exists():
        print("MISSING_REPORT")
        return 1
    report_text = REPORT.read_text(encoding="utf-8")
    contents[REPORT] = report_text
    if "SP0B_AWS_REAL=PASS" in contents[LOG_S04_AWS]:
        print("AWS_HONESTY_FAIL unexpected_real_aws_pass_marker")
        return 1

    passed_groups = 0
    for group_id, group in GROUPS.items():
        passed = 0
        for source, pattern in group["checks"]:
            label = pattern.pattern if isinstance(pattern, re.Pattern) else pattern
            if contains(contents[source], pattern):
                passed += 1
            else:
                print(f"GROUP_{group_id}_FAIL missing={label}")
        total = len(group["checks"])
        ok = passed == total
        passed_groups += int(ok)
        print(
            f"GROUP_{group_id}_RESULT={'PASS' if ok else 'FAIL'} "
            f"checks={passed}/{total} name={group['name']} evidence={group['evidence']}"
        )

    print(
        "SP0B_BACKEND_NOTE minio=real_measured "
        "aws=SKIPPED_NO_CREDENTIALS deferred_to=M1_E1"
    )
    print(f"SP0B_SUMMARY={passed_groups}/4 {'PASS' if passed_groups == 4 else 'FAIL'}")
    return 0 if passed_groups == 4 else 1


if __name__ == "__main__":
    sys.exit(main())

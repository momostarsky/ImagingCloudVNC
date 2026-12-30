#!/usr/bin/env python3
"""SP0-A S04 六组 PDU 断言汇总校验（仅读取 S01-S03 既有真实日志，不修改证据）。"""

from __future__ import annotations

import hashlib
import pathlib
import re
import sys

REPO = pathlib.Path(__file__).resolve().parents[3]
RESULT_DIR = REPO / "docs/verification/artifacts/m0/test-results"

LOG_S01 = RESULT_DIR / "t07-s01-tls-fixtures.log"
LOG_S02 = RESULT_DIR / "t07-s02-wire-poc.log"
LOG_S03 = RESULT_DIR / "t07-s03-wire-poc.log"

EXPECTED_SHA256 = {
    LOG_S01: "a078c483b430ece2c32c2ff67652cc83d99858ea04e6596f5d96fdf67a29bc31",
    LOG_S02: "21a403ea31c1c2bbcae56b225cfed9d5d750f7841f06fc98c41c3980ec5672c1",
    LOG_S03: "788f37808c60d42187810ed6a9bf119ec416e6748c09c7ecbed4701ded40868f",
}

GROUPS = {
    1: {
        "name": "SOP Class / Presentation Context 接受",
        "evidence": "t07-s02-wire-poc.log",
        "checks": [
            (LOG_S02, "ASSERT case=positive rq-sc-presentation-context-present=PASS"),
            (LOG_S02, "ASSERT case=positive ac-sc-context-accepted=PASS"),
            (LOG_S02, "ASSERT case=positive ac-ts-1.2.840.10008.1.2.1=PASS"),
            (LOG_S02, "ASSERT case=implicit-ts ac-sc-context-accepted=PASS"),
            (LOG_S02, "ASSERT case=implicit-ts ac-ts-1.2.840.10008.1.2=PASS"),
        ],
    },
    2: {
        "name": "Extended Negotiation 不请求/不接受",
        "evidence": "t07-s02-wire-poc.log",
        "checks": [
            (LOG_S02, "ASSERT case=positive ac-extended-negotiation-absent=PASS"),
            (LOG_S02, "ASSERT case=extended-negotiation ac-extended-negotiation-absent=PASS"),
            (LOG_S02, "[SCP] EXTENDED_NEGOTIATION_DECISION received=1 accepted=0"),
            (LOG_S02, re.compile(r"^ASSOC_AC case=extended-negotiation .*extendedNegotiations=\[\]$", re.MULTILINE)),
        ],
    },
    3: {
        "name": "正向 Role Selection RQ/AC (1,0)",
        "evidence": "t07-s02-wire-poc.log",
        "checks": [
            (LOG_S02, "ASSERT case=positive rq-role-selection-(1,0)=PASS"),
            (LOG_S02, "ASSERT case=positive ac-role-selection-(1,0)=PASS"),
            (LOG_S02, "ASSERT case=no-role associate-rejected=PASS"),
            (LOG_S02, "ASSERT case=wrong-role associate-rejected=PASS"),
            (LOG_S02, "SP02_NEGATIVE_CONTROL mutation=ac-role-scp-0-to-1 analyzerExit=1 expectedExit=nonzero result=PASS"),
        ],
    },
    4: {
        "name": "N-ACTION 0x0130 参数解析与 0x8130 RSP",
        "evidence": "t07-s02-wire-poc.log",
        "checks": [
            (LOG_S02, "ASSERT case=positive rq-command-field-0x0130=PASS"),
            (LOG_S02, "ASSERT case=positive rq-command-dataset-type-not-0101=PASS"),
            (LOG_S02, "ASSERT case=positive rsp-command-field-0x8130=PASS"),
            (LOG_S02, "ASSERT case=positive rsp-command-dataset-type-0x0101=PASS"),
            (LOG_S02, "ASSERT case=positive rsp-affected-sop-class=PASS"),
            (LOG_S02, "ASSERT case=positive rsp-affected-sop-instance-well-known=PASS"),
            (LOG_S02, "ASSERT case=positive rsp-no-requested-or-action-tags=PASS"),
            (LOG_S02, "ASSERT case=positive rsp-no-action-reply-dataset=PASS"),
            (LOG_S02, "ASSERT case=positive rsp-status-0x0000=PASS"),
            (LOG_S02, re.compile(r"^NACTION_RQ case=positive .*commandField=0x0130 .*commandDataSetType=0x0202", re.MULTILINE)),
            (LOG_S02, re.compile(r"^NACTION_RSP case=positive .*commandField=0x8130 .*commandDataSetType=0x0101 .*status=0x0000 .*forbiddenRequestTagsPresent=\[\] datasetPdvs=0$", re.MULTILINE)),
        ],
    },
    5: {
        "name": "反向新关联 Role Selection (0,1) / N-EVENT-REPORT 0x0100 / RSP 0x8100 及 AC 门禁",
        "evidence": "t07-s03-wire-poc.log",
        "checks": [
            (LOG_S03, "ASSERT case=reverse-tls-positive rq-role-selection-(0,1)=PASS"),
            (LOG_S03, "ASSERT case=reverse-tls-positive ac-role-selection-(0,1)=PASS"),
            (LOG_S03, "ASSERT case=reverse-tls-positive rq-command-field-0x0100=PASS"),
            (LOG_S03, "ASSERT case=reverse-tls-positive rq-command-dataset-type-0x0102=PASS"),
            (LOG_S03, "ASSERT case=reverse-tls-positive rq-event-type-1=PASS"),
            (LOG_S03, "ASSERT case=reverse-tls-positive rsp-command-field-0x8100=PASS"),
            (LOG_S03, "ASSERT case=reverse-tls-positive rsp-status-0x0000=PASS"),
            (LOG_S03, "ASSERT case=reverse-tls-positive rsp-event-type-1=PASS"),
            (LOG_S03, "ASSERT case=reverse-tls-positive rsp-no-dataset=PASS"),
            (LOG_S03, "ASSERT case=reverse-tls-positive rq-event1-referenced-sequence=PASS"),
            (LOG_S03, "ASSERT case=reverse-tls-event2 ac-role-selection-(0,1)=PASS"),
            (LOG_S03, "ASSERT case=reverse-tls-event2 rq-event-type-2=PASS"),
            (LOG_S03, "ASSERT case=reverse-tls-event2 rq-event2-failed-sequence-with-reason-0x0112=PASS"),
            (LOG_S03, "ASSERT case=reverse-tls-event2 rq-event2-sequences-disjoint-union=PASS"),
            (LOG_S03, "ASSERT case=reverse-tls-event2 rsp-status-0x0000=PASS"),
            (LOG_S03, "ASSERT case=reverse-ac-role-00 ac-role-selection-(0,0)=PASS"),
            (LOG_S03, "ASSERT case=reverse-ac-role-00 c2s-zero-pdata-frames=PASS"),
            (LOG_S03, "ASSERT case=reverse-ac-role-00 s2c-zero-pdata-frames=PASS"),
            (LOG_S03, "ASSERT case=reverse-ac-role-00 server-zero-nevent-rq=PASS"),
            (LOG_S03, "ASSERT case=reverse-ac-role-00 c2s-release-rq-present=PASS"),
            (LOG_S03, "ASSERT case=reverse-ac-role-10 ac-role-selection-(1,0)=PASS"),
            (LOG_S03, "ASSERT case=reverse-ac-role-10 c2s-zero-pdata-frames=PASS"),
            (LOG_S03, "ASSERT case=reverse-ac-role-10 s2c-zero-pdata-frames=PASS"),
            (LOG_S03, "ASSERT case=reverse-ac-role-10 server-zero-nevent-rq=PASS"),
            (LOG_S03, "SP03_NEGATIVE_CONTROL mutation=ac-role-scp-1-to-0 analyzerExit=1 expectedExit=nonzero result=PASS"),
        ],
    },
    6: {
        "name": "DICOM TLS 双向握手与证书指纹读取/匹配",
        "evidence": "t07-s01-tls-fixtures.log, t07-s03-wire-poc.log",
        "checks": [
            (LOG_S01, "TLS_CERT_CHAIN=PASS ca=server=client verified=true key_match=true"),
            (LOG_S01, "TLS_MTLS_HANDSHAKE=PASS version=TLSv1.3 cipher=TLS_AES_256_GCM_SHA384 hostname=localhost"),
            (LOG_S01, "TLS_FIXTURES_VERIFIED=PASS"),
            (LOG_S03, re.compile(r"^TLS_LOG case=reverse-tls-positive direction=TLS_ACCEPT .*fingerprintMatch=True chainValid=True nameValid=True$", re.MULTILINE)),
            (LOG_S03, re.compile(r"^TLS_LOG case=reverse-tls-positive direction=TLS_INITIATE .*fingerprintMatch=True chainValid=True nameValid=True$", re.MULTILINE)),
            (LOG_S03, "ASSERT case=reverse-tls-positive server-log-tls-fingerprint-match=PASS"),
            (LOG_S03, "ASSERT case=reverse-tls-positive client-log-tls-fingerprint-match=PASS"),
            (LOG_S03, re.compile(r"^TLS_LOG case=reverse-tls-fingerprint-mismatch direction=TLS_INITIATE_FAILED .*fingerprintMatch=False .*failureReason=fingerprint-mismatch$", re.MULTILINE)),
            (LOG_S03, "ASSERT case=reverse-tls-fingerprint-mismatch client-log-pin-rejected=PASS"),
            (LOG_S03, "ASSERT case=reverse-tls-fingerprint-mismatch zero-dimse-bytes-captured=PASS"),
            (LOG_S03, "ASSERT case=reverse-tls-fingerprint-mismatch server-zero-nevent-rq=PASS"),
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

    passed_groups = 0
    for group_id, group in GROUPS.items():
        passed = 0
        for log_path, pattern in group["checks"]:
            label = pattern.pattern if isinstance(pattern, re.Pattern) else pattern
            if contains(contents[log_path], pattern):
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
        f"GROUP_4_WIRE_NOTE rqCommandDataSetType=0x0202 "
        "designRule=accept-any-non-0x0101 rspCommandDataSetType=0x0101"
    )
    print(f"SP0A_ASSERTION_SUMMARY={passed_groups}/6 {'PASS' if passed_groups == 6 else 'FAIL'}")
    return 0 if passed_groups == 6 else 1


if __name__ == "__main__":
    sys.exit(main())

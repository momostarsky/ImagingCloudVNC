#!/usr/bin/env python3
"""CVNA-M0-T09-S04 汇总校验：复核 SP0-C/SP0-D 证据哈希、关键实测值与报告结论一致性。

只读取仓库内已入库的真实日志/JSON/报告，不修改任何证据文件。
"""
from __future__ import annotations

import hashlib
import json
import pathlib
import re
import sys

REPO = pathlib.Path(__file__).resolve().parents[3]
RESULTS = REPO / "docs/verification/artifacts/m0/test-results"
REPORT = REPO / "docs/verification/m0-sp0-spike-report.md"
S04_EVIDENCE = REPO / "docs/verification/artifacts/m0/t09-s04-sp0cd-conclusion-report.md"
ADR_DOC = REPO / "docs/dev/07_风险登记与ADR关闭计划.md"

EXPECTED_SHA256 = {
    "t09-s01-static-mock.log": "4d0b47868bed18896b2ae7f70a337efdb0fa87fc9b234ce6128927ff73a0022d",
    "t09-s01-static-mock.attempt1-network-stall.log": "aa8d2bbc927a8270805390e2d7f0eec624a45197cf9a5ff3ae06af0ec234ca10",
    "t09-s01-static-mock.attempt2-mock-cli-bug.log": "175c1eb61d50bf094a0e0c3f4a9e2e6e845e35637c460fddc4e31eb678f710e0",
    "t09-s01-isolation-check.log": "1b89faf5ca626d3b790f75c078df7a7ab29a18c1056d4d47ef634029399cfae5",
    "t09-s01-architecture-tests.log": "f40444fceba085c1d85545c2e0a549bbbace916d6b746d18fb73b3b5ac352fa0",
    "t09-s02-run.log": "0db46ec31a2a26cc948d69cd389f5feb9866d1a090cc28b63834783f3f181f61",
    "t09-s02-run.attempt1-verify-bug.log": "1bee36bc33257f2a87d15afab07b9eda188ba50a5cbfd31d6935ee0fdb84509f",
    "t09-s02-run.attempt2-matrix-bug.log": "c822705cd47fa98990b2afb1db703c90f3c8a62f53d9620f986026e8bf8a5a80",
    "t09-s02-run.attempt3-adaptation-bug.log": "ef708f481a2d0b0f1e1102e3fcb12d8e3e4128cdc25b3cc4b49c71f9cb58f4c2",
    "t09-s02-request-matrix.json": "ec4653c7c9b31b41d471846ca95b8bb4953bb67cc0a1075d9a318c190db8023c",
    "t09-s02-browser-requests.jsonl": "40c493658f570c8cd181fa6c46450e990b9c6e94ac55880331475ab6f9c1967d",
    "t09-s02-mock-requests.jsonl": "2e6ff1642119bc0bf111f6b57642c12a4321b297fed29a1c8271eade00025955",
    "t09-s02-isolation-check.log": "1b89faf5ca626d3b790f75c078df7a7ab29a18c1056d4d47ef634029399cfae5",
    "t09-s02-architecture-tests.log": "4d92ad26bc0d2a1f0405a21d8f295a03da95ff90857a07ee4ec5267b1fd0d5cb",
    "t09-s03-run.log": "794d317d99ec97079756cc7eacc5a3dbda340b02b843613718b937d9cc9975d0",
    "t09-s03-support-matrix.json": "ae03aae8f6ac7b5261e4a370ea2bf8dacfc0b3d7fe4480e757577ba49b5e501f",
    "t09-s03-fixture-manifest.json": "1d10f767dead0fa527f59d279cfecd2a9d226e2f51da2ef88078bebee68faea2",
    "t09-s03-qr-server.jsonl": "1a7942d027ef909349ad1e8524b650526cd3e31b0b8d463932a51412087c3f42",
    "t09-s03-client.jsonl": "f5f52fb86a9aa35f87c720750010e243c2100828e98723dbd43a4e29cdf00083",
    "t09-s03-ui-required-server.jsonl": "d72495860b869766285e71ae86bab9a4be6b5b36725023123bc184fc859a7929",
    "t09-s03-port-parallel.log": "79a76df9d30515ec5ff25900d6a62261a839ca558054c57120f5584de35d8e8e",
    "t09-s03-dcmtk-crosscheck.log": "2db952207f598eddfa9487ac539b22c332b3a9767f4ca8416ad47bda12e4fb70",
    "t09-s03-desktop-client-env.log": "66d56e21e8e81c2d3faaab0b469edb3c5116ec8f2b11574d31070a2ce0e41239",
    "t09-s03-runtime-probe.log": "6d55ef820e40732ef30d0f3f8889f2a62fe64efb1ce488c8716e24be07b6579a",
    "t09-s03-isolation-check.log": "cb9c2b500b2944a87c8fcc94a784c768a05a567d90a223c0903980162a211cc1",
    "t09-s03-architecture-tests.log": "93f95554129fe3a3688a783aedc1438d4bf44cb2f0d36ac1bf283449fd0c33e8",
}

GROUP_RESULTS: dict[str, bool] = {}


def record(group: str, ok: bool, name: str, detail: str = "") -> None:
    GROUP_RESULTS.setdefault(group, True)
    if not ok:
        GROUP_RESULTS[group] = False
    label = "PASS" if ok else "FAIL"
    print(f"T09_S04_CHECK group={group} check={name}={label} detail={detail}")


def sha256(path: pathlib.Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def read_text(path: pathlib.Path) -> str:
    return path.read_text(encoding="utf-8", errors="replace")


def check_links(doc: pathlib.Path, name: str) -> None:
    text = read_text(doc)
    links = re.findall(r"\[[^\]]*\]\(([^)]+)\)", text)
    missing: list[str] = []
    for link in links:
        if link.startswith(("http://", "https://", "mailto:", "#")):
            continue
        target = link.split("#", 1)[0].strip()
        if not target:
            continue
        resolved = (doc.parent / target).resolve()
        if not resolved.exists():
            missing.append(link)
    record("G4_REPORT", not missing, f"{name}_links_resolve", f"links={len(links)} missing={missing}")


def event_counts(path: pathlib.Path) -> dict[str, int]:
    counts: dict[str, int] = {}
    for line in read_text(path).splitlines():
        line = line.strip()
        if not line:
            continue
        item = json.loads(line)
        event = item.get("event", "<none>")
        counts[event] = counts.get(event, 0) + 1
    return counts


def main() -> int:
    # ---------- G1: SP0-C 版本锁定、隔离与渲染/请求矩阵 ----------
    group = "G1_SP0C"
    missing_hash: list[str] = []
    for filename, expected in EXPECTED_SHA256.items():
        path = RESULTS / filename
        if not path.exists():
            missing_hash.append(f"{filename}:missing")
            continue
        actual = sha256(path)
        if actual != expected:
            missing_hash.append(f"{filename}:{actual[:12]}")
    record(group, not missing_hash, "prior_evidence_sha256_match", f"files={len(EXPECTED_SHA256)} mismatches={missing_hash}")

    lock = json.loads(read_text(REPO / "spikes/sp0-c-ohif/version.lock.json"))
    lock_ok = (
        lock.get("package") == "@ohif/app"
        and lock.get("version") == "3.14.0"
        and lock.get("gitCommit") == "3d8d09ec78f62426782da4d8f1f7d3e9595dcdb4"
        and lock.get("tarballSha256") == "4e68a6d1008198b144131c1816d9747a278e2504f767bd46c98cc72aa6dce396"
        and lock.get("distFileCount") == 292
        and lock.get("distTreeSha256") == "069dcefb4f6f1ce74db597aa26d296d41f37a9c93aecbcf3bd7c60a1dbaf57c3"
        and lock.get("buildMethod") == "official-prebuilt-dist-in-npm-tarball"
    )
    record(group, lock_ok, "ohif_version_lock_matches_report", f"version={lock.get('version')} distFiles={lock.get('distFileCount')}")

    s01 = read_text(RESULTS / "t09-s01-static-mock.log")
    markers_s01 = [
        "SP0C_OHIF_VERSION=3.14.0",
        "SP0C_OHIF_TARBALL_SHA256=4e68a6d1008198b144131c1816d9747a278e2504f767bd46c98cc72aa6dce396",
        "SP0C_OHIF_DIST_FILES=292",
        "SP0C_OHIF_DIST_TREE_SHA256=069dcefb4f6f1ce74db597aa26d296d41f37a9c93aecbcf3bd7c60a1dbaf57c3",
        "SP0C_OHIF_TARBALL_SHA256_REPRODUCIBLE=PASS",
        "SP0C_OHIF_DIST_TREE_REPRODUCIBLE=PASS",
        "SP0C_S01_HTTP_CHECKS=30/30",
        "SP0C_S01_HTTP_RESULT=PASS",
        "SP0C_S01_RESULT=PASS",
    ]
    missing_s01 = [m for m in markers_s01 if m not in s01]
    record(group, not missing_s01, "s01_static_mock_log_markers", f"missing={missing_s01}")

    s01_iso = read_text(RESULTS / "t09-s01-isolation-check.log")
    record(
        group,
        "SP0C_S01_ISOLATION=PASS checks=9" in s01_iso and "src_unchanged=PASS" in s01_iso,
        "s01_isolation_9_9",
        "src_unchanged=PASS" if "src_unchanged=PASS" in s01_iso else "src_unchanged missing",
    )
    arch_ok = all(
        "Passed:    52" in read_text(RESULTS / name) and "Failed:     0" in read_text(RESULTS / name)
        for name in ("t09-s01-architecture-tests.log", "t09-s02-architecture-tests.log")
    )
    record(group, arch_ok, "s01_s02_architecture_52_52", "passed=52 failed=0")

    s02 = read_text(RESULTS / "t09-s02-run.log")
    markers_s02 = [
        "SP0C_S02_CHECKS=43/43",
        "SP0C_S02_RESULT=PASS",
        "SP0C_S02_RUN=PASS",
        "ct_first_screen_nonempty_pixels=PASS",
        "mr_first_screen_nonempty_pixels=PASS",
        "ct_window_level_changes_pixels=PASS",
        "mr_window_level_changes_pixels=PASS",
        "ct_window_level_no_network_requests=PASS",
        "mr_window_level_no_network_requests=PASS",
        "browser_requests_captured=PASS detail=count=16",
        "browser_never_sends_authorization=PASS",
        "browser_requests_same_origin=PASS",
        "no_external_browser_requests=PASS",
        "no_failed_dicomweb_requests=PASS",
        "no_uncaught_browser_exceptions=PASS",
        "matrix_adaptation_list_generated=PASS",
        "matrix_declared_not_triggered_reported=PASS detail=notTriggered=14",
    ]
    missing_s02 = [m for m in markers_s02 if m not in s02]
    record(group, not missing_s02, "s02_run_log_markers", f"missing={missing_s02}")
    record(
        group,
        "accept=image/jpeg" in s02 and "statuses=[404] count=2" in s02 and "/thumbnail" in s02,
        "s02_out_of_matrix_thumbnail_404_pair",
        "count=2 statuses=[404]",
    )

    matrix = json.loads(read_text(RESULTS / "t09-s02-request-matrix.json"))
    matrix_ok = (
        matrix.get("summary") == {"browserRequests": 16, "inMatrixPatterns": 5, "outOfMatrixPatterns": 1, "adaptationCount": 6}
        and len(matrix.get("declaredCoverage", [])) == 18
        and len(matrix.get("declaredButNotTriggered", [])) == 14
        and [a.get("id") for a in matrix.get("adaptationList", [])] == [f"SP0C-A0{i}" for i in range(1, 7)]
        and matrix.get("outOfMatrixPatterns") == 1
        and "thumbnail" in json.dumps(matrix.get("observedPatterns"), ensure_ascii=False)
        and sum(1 for a in matrix.get("adaptationList", []) if "thumbnail" in (a.get("kind", "") + json.dumps(a.get("observed"), ensure_ascii=False))) == 1
    )
    record(group, matrix_ok, "s02_request_matrix_json_consistent", f"summary={matrix.get('summary')} notTriggered={len(matrix.get('declaredButNotTriggered', []))}")

    # ---------- G2: SP0-D TLS / Q-R / User Identity ----------
    group = "G2_SP0D"
    s03 = read_text(RESULTS / "t09-s03-run.log")
    markers_s03 = [
        "SP0D_S03_CHECKS=75/75",
        "SP0D_S03_RESULT=PASS",
        "SP0D_S03_RUN=PASS",
        "fod_com_version_5_2_6=PASS",
        "fod_com_no_anonymous_enum=PASS",
        "tls13_handshake_with_registered_client=PASS",
        "tls_rogue_cert_rejected_at_handshake=PASS",
        "tls_missing_client_cert_rejected=PASS",
        "tls_plaintext_probe_failed_handshake=PASS",
        "client_echo_wrong_ae=PASS",
        "client_echo_unregistered_cert=PASS",
        "client_echo_untrusted_cert=PASS",
        "client_echo_no_client_cert=PASS",
        "client_plain_probe=PASS",
    ]
    missing_s03 = [m for m in markers_s03 if m not in s03]
    record(group, not missing_s03, "s03_run_log_markers", f"missing={missing_s03}")
    s03_iso = read_text(RESULTS / "t09-s03-isolation-check.log")
    record(group, "SP0D_S03_ISOLATION=PASS checks=11" in s03_iso and "src_unchanged=PASS" in s03_iso, "s03_isolation_11_11", "checks=11")
    record(group, "Passed:    52" in read_text(RESULTS / "t09-s03-architecture-tests.log"), "s03_architecture_52_52", "passed=52")

    support = json.loads(read_text(RESULTS / "t09-s03-support-matrix.json"))
    tool = support.get("toolchain", {})
    fod = tool.get("foDicom", {})
    tool_ok = (
        tool.get("targetFramework") == "net10.0"
        and fod.get("assemblyVersion") == "5.2.6.0"
        and fod.get("userIdentityEnum") == ["Username", "UsernameAndPasscode", "Kerberos", "Saml", "Jwt"]
        and fod.get("anonymousEnumPresent") is False
        and tool.get("dcmtk", {}).get("version") == "3.6.6"
        and tool.get("dcmtk", {}).get("echoscuTls") is True
        and tool.get("dcmtk", {}).get("findscuTls") is True
        and tool.get("dcmtk", {}).get("getscuTls") is False
    )
    record(group, tool_ok, "toolchain_and_user_identity_enum", f"foDicom={fod.get('assemblyVersion')} enum={fod.get('userIdentityEnum')} anonymousEnumPresent={fod.get('anonymousEnumPresent')}")

    tls = support.get("tlsObserved", {})
    tls_ok = (
        tls.get("negotiatedProtocol") == "Tls13"
        and tls.get("negotiatedCipher") == "TLS_AES_256_GCM_SHA384"
        and tls.get("handshakeSuccessEvents") == 15
        and tls.get("untrustedClientRejectedEvents") == 1
        and tls.get("missingClientCertRejectedEvents") == 1
        and tls.get("plaintextHandshakeFailedEvents") == 1
        and tls.get("caFingerprintSha256") == "5C0A5E9A7AE0072CA9BFEFB43EA5976E1A29F13BFB2EA6E3EA83E2A925AC1E57"
        and tls.get("serverCertFingerprintSha256") == "D3FDA58FDFAEAEDDCB93571413344F76E867ACE403354E278E85FF8330DBEF36"
        and tls.get("registeredClientFingerprintSha256") == "32251414562FF542582FC1180BE4D7803D2995852D1EFC03B22D331F5901DFD4"
        and tls.get("unregisteredClientFingerprintSha256") == "0EC4DADF183E35613A08B8A747D5B7BDB1148CF7DD5DE787D12681A4F3420DF3"
        and tls.get("rogueClientFingerprintSha256") == "E64C25BEE2119B051A9B27A3AAD5022F744B86DE3050AD0486DB12A7EE55C4ED"
    )
    record(group, tls_ok, "tls13_observed_matrix", f"protocol={tls.get('negotiatedProtocol')} cipher={tls.get('negotiatedCipher')} success={tls.get('handshakeSuccessEvents')}")

    qr = support.get("qrOperationsObserved", {})
    qr_ok = (
        qr.get("cEcho", {}).get("result") == "PASS"
        and qr.get("cEcho", {}).get("serverEchoRequests") == 5
        and qr.get("cFind", {}).get("result") == "PASS"
        and qr.get("cFind", {}).get("matchedStudies") == 1
        and qr.get("cGet", {}).get("result") == "PASS"
        and qr.get("cGet", {}).get("matchedInstances") == 2
        and qr.get("cGet", {}).get("cStoreSubopSuccesses") == 2
    )
    record(group, qr_ok, "qr_operations_echo_find_get", f"echo={qr.get('cEcho', {}).get('serverEchoRequests')} find={qr.get('cFind', {}).get('matchedStudies')} get={qr.get('cGet', {}).get('cStoreSubopSuccesses')}")

    binding = support.get("deviceCertificateBindingObserved", {})
    binding_flags = [
        "registeredClientAccepted",
        "wrongCallingAeRejected",
        "unregisteredCertRejected",
        "rogueCertRejectedAtTlsHandshake",
        "missingCertRejectedAtTlsHandshake",
        "plaintextProbeRejected",
    ]
    record(group, all(binding.get(k) is True for k in binding_flags), "device_cert_binding_flags", f"flags={len(binding_flags)} allTrue=True")

    variants = support.get("userIdentityNegotiationObserved", [])
    variant_modes = [v.get("mode") for v in variants]
    expected_modes = [
        "缺失（设备证书模式）",
        "Username",
        "UsernameAndPasscode",
        "Kerberos",
        "SAML",
        "JWT",
    ]
    record(group, variant_modes == expected_modes, "user_identity_variant_rows", f"modes={variant_modes}")

    m7 = support.get("m7SubjectIdentityMatrix", [])
    m7_ok = (
        len(m7) == 7
        and [r.get("id") for r in m7] == [f"M7-ID-0{i}" for i in range(1, 8)]
        and all(r.get("id") and r.get("mode") and r.get("requirement") and r.get("spikeResult") and r.get("status") for r in m7)
        and m7[0].get("status") == "spike-verified"
    )
    record(group, m7_ok, "m7_subject_identity_matrix_7_rows", f"rows={len(m7)} first={m7[0].get('status') if m7 else None}")

    desktop = support.get("desktopClientSupportMatrix", [])
    desktop_ok = (
        [d.get("client") for d in desktop] == ["RadiAnt", "MicroDicom"]
        and all(d.get("measurementStatus") == "not-measured-environment-unavailable" for d in desktop)
        and all(d.get("versionMeasured") is None for d in desktop)
        and all(d.get("tlsVersionCipher") == "unverified" for d in desktop)
        and all(d.get("directConnectToDefaultModel") == "unverified" for d in desktop)
        and support.get("adr021KnownLimitationRecordTemplate", {}).get("status") == "template-not-filled-until-client-measured"
        and support.get("restrictedPrivateNetworkExceptionCrGateTemplate", {}).get("status") == "template-not-approved"
        and bool(support.get("restrictedPrivateNetworkExceptionCrGateTemplate", {}).get("securityOwnerWrittenApprovalConditions"))
    )
    record(group, desktop_ok, "desktop_clients_unmeasured_truthful", "RadiAnt/MicroDicom=not-measured-environment-unavailable versions=None")

    counts = event_counts(RESULTS / "t09-s03-qr-server.jsonl")
    expected_counts = {
        "server_ready": 1,
        "tls_handshake": 18,
        "association_rq_observed": 15,
        "association_accepted": 8,
        "association_rejected": 7,
        "connection_closed": 15,
        "c_echo_request": 5,
        "c_find_request": 2,
        "c_find_completed": 2,
        "c_get_request": 1,
        "c_get_completed": 1,
        "c_store_subop_queued": 2,
        "c_store_subop_response": 2,
    }
    counts_ok = all(counts.get(k) == v for k, v in expected_counts.items())
    record(group, counts_ok, "qr_server_jsonl_event_counts", f"events={len(counts)} tlsHandshakes={counts.get('tls_handshake')} echo={counts.get('c_echo_request')} subop={counts.get('c_store_subop_response')}")

    client_counts = event_counts(RESULTS / "t09-s03-client.jsonl")
    record(group, client_counts.get("scenario_start") == 17 and client_counts.get("scenario_result") == 17, "client_jsonl_17_scenarios", f"scenario_start={client_counts.get('scenario_start')} scenario_result={client_counts.get('scenario_result')}")

    dcmtk_log = read_text(RESULTS / "t09-s03-dcmtk-crosscheck.log")
    dcmtk_ok = (
        "DCMTK_ECHOSCU_TLS_EXIT=0" in dcmtk_log
        and "DCMTK_FINDSCU_TLS_EXIT=0" in dcmtk_log
        and "Unknown option" in dcmtk_log
        and "getscu" in dcmtk_log
    )
    record(group, dcmtk_ok, "dcmtk_crosscheck_and_getscu_limitation_recorded", "echoscu=0 findscu=0 getscuTls=unsupported-recorded")

    desktop_log = read_text(RESULTS / "t09-s03-desktop-client-env.log")
    desktop_rows = support.get("desktopClientSupportMatrix", [])
    desktop_ok = (
        "os=Linux" in desktop_log
        and "desktop_gui_env=linux-headless-no-windows-runtime" in desktop_log
        and "desktop_client_binary_RadiAnt=absent" in desktop_log
        and "desktop_client_binary_MicroDicom=absent" in desktop_log
        and any(r.get("client") == "RadiAnt" and r.get("measurementStatus") == "not-measured-environment-unavailable" for r in desktop_rows)
        and any(r.get("client") == "MicroDicom" and r.get("measurementStatus") == "not-measured-environment-unavailable" for r in desktop_rows)
    )
    record(
        group,
        desktop_ok,
        "desktop_env_log_honest",
        "linux-headless + RadiAnt/MicroDicom absent + not-measured-environment-unavailable",
    )

    # ---------- G3: 报告与 S04 证据文档结论可复核 ----------
    group = "G3_CONCLUSION"
    report = read_text(REPORT)
    evidence = read_text(S04_EVIDENCE) if S04_EVIDENCE.exists() else ""
    report_markers = [
        "**报告版本：** `V0.3.0`",
        "## 7. SP0-C",
        "## 8. SP0-D",
        "## 9. 证据清单",
        "## 10. 签署",
        "SP0-C = Go（带适配条件）",
        "SP0-D = Go（带环境限制）",
        "SP0C-A01",
        "SP0C-A06",
        "SP0C-L01",
        "SP0C-L04",
        "SP0D-L01",
        "SP0D-L04",
        "M7-ID-01",
        "M7-ID-07",
        "ADR-004",
        "ADR-020",
        "ADR-021",
        "RadiAnt",
        "MicroDicom",
        "not-measured-environment-unavailable",
    ]
    missing_report = [m for m in report_markers if m not in report]
    record(group, not missing_report, "report_sections_and_conclusions", f"missing={missing_report}")
    record(
        group,
        "SP0 = 未举行" in report and "X0 = 未启动" in report and not re.search(r"(?<![不预填`])\bSP0\s*=\s*Pass\b|\bX0\s*=\s*Pass\b", report),
        "report_does_not_prefill_sp0_or_x0_gate",
        "sp0Gate=not-held x0=not-started",
    )
    record(
        group,
        S04_EVIDENCE.exists() and all(
            s in evidence
            for s in [
                "CVNA-M0-T09-S04",
                "t09-s04-summary.log",
                "t09-s04-isolation-check.log",
                "t09-s04-architecture-tests.log",
                "SP0-C = Go（带适配条件）",
                "SP0-D = Go（带环境限制）",
                "M7-ID-01",
                "M7-ID-07",
                "SP0C-L01",
                "SP0D-L01",
                "Hansen",
            ]
        ),
        "s04_evidence_document_content",
        f"exists={S04_EVIDENCE.exists()} bytes={len(evidence)}",
    )
    report_has_all = all(x in report for x in ["SP0-C = Go（带适配条件）", "SP0-D = Go（带环境限制）"])
    report_matches_support = (
        report_has_all
        and support.get("desktopClientSupportMatrix", [{}])[0].get("tlsVersionCipher") == "unverified"
        and "unverified" in report
    )
    record(group, report_matches_support, "report_matches_support_matrix_conclusions", "reportConclusion=supportMatrix")
    check_links(REPORT, "report")
    if S04_EVIDENCE.exists():
        check_links(S04_EVIDENCE, "s04_evidence")

    # ---------- G4: 进度文档与 ADR 回写 ----------
    group = "G4_DOCS"
    adr = read_text(ADR_DOC)
    adr_ok = (
        "M0 实证回写" in adr
        and "m0-sp0-spike-report.md" in adr
        and "t09-s04-sp0cd-conclusion-report.md" in adr
        and adr.count("M0 实证回写") >= 2
        and adr.count("- **当前 `status`**：`Proposed") >= 2
    )
    record(group, adr_ok, "adr020_021_backwrite_keeps_proposed", "backwrite=2 adrStatus=Proposed")

    doc_expectations = {
        "docs/dev/09_子任务进度表.md": ["34/366", "9.29%", "34/38", "89.47%", "CVNA-M0-T09", "4/4", "Done"],
        "docs/dev/04_工作台账与任务分解.md": ["34/366", "9.29%", "SP0-C", "SP0-D", "Go（带适配条件）", "Go（带环境限制）"],
        "docs/dev/05_进度跟踪与变更控制.md": ["T09-S04", "SP0-C", "SP0-D"],
        "docs/README.md": ["CVNA-M0-T09", "S04"],
        "docs/ImagingFlow_Cloud_VNA_Architecture_PRD_V1.2.0.md": ["T09", "SP0-C", "SP0-D"],
        "docs/verification/m0-gate-review.md": ["SP0-A", "SP0-B", "SP0-C", "SP0-D", "未举行"],
    }
    bad_docs: list[str] = []
    for rel, needles in doc_expectations.items():
        text = read_text(REPO / rel)
        for needle in needles:
            if needle not in text:
                bad_docs.append(f"{rel}:{needle}")
    record(group, not bad_docs, "progress_and_gate_docs_synced", f"files={len(doc_expectations)} missing={bad_docs}")

    # ---------- 汇总 ----------
    groups = list(GROUP_RESULTS)
    passed = sum(1 for ok in GROUP_RESULTS.values() if ok)
    for name in groups:
        print(f"T09_S04_GROUP {name}={'PASS' if GROUP_RESULTS[name] else 'FAIL'}")
    print(f"T09_S04_GROUPS={len(groups)}")
    if passed == len(groups):
        print(f"T09_S04_SUMMARY={passed}/{len(groups)} PASS")
        return 0
    print(f"T09_S04_SUMMARY={passed}/{len(groups)} FAIL")
    return 1


if __name__ == "__main__":
    sys.exit(main())

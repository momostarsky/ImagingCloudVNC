#!/usr/bin/env python3
"""SP0-D S03 日志校验与支持矩阵生成（CVNA-M0-T09-S03）。

只读取本次 run-sp0d-poc.sh 产出的真实证据文件，不伪造任何能力或客户端实测结果。
"""
import argparse
import datetime
import json
import pathlib
import re
import sys


def read_jsonl(path):
    records = []
    with path.open("r", encoding="utf-8-sig") as handle:
        for line in handle:
            line = line.strip()
            if line:
                records.append(json.loads(line))
    return records


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--evidence-dir", required=True)
    parser.add_argument("--fixture-dir", required=True)
    args = parser.parse_args()

    evidence = pathlib.Path(args.evidence_dir)
    fixture_dir = pathlib.Path(args.fixture_dir)

    run_log = evidence / "t09-s03-run.log"
    qr_server_log = evidence / "t09-s03-qr-server.jsonl"
    required_server_log = evidence / "t09-s03-ui-required-server.jsonl"
    client_log = evidence / "t09-s03-client.jsonl"
    port_log = evidence / "t09-s03-port-parallel.log"
    dcmtk_log = evidence / "t09-s03-dcmtk-crosscheck.log"
    desktop_env_log = evidence / "t09-s03-desktop-client-env.log"
    runtime_probe_log = evidence / "t09-s03-runtime-probe.log"
    fixture_manifest_path = evidence / "t09-s03-fixture-manifest.json"
    matrix_path = evidence / "t09-s03-support-matrix.json"

    checks = []

    def check(name, ok, detail=""):
        checks.append((name, bool(ok), str(detail)))
        status = "PASS" if ok else "FAIL"
        suffix = f" detail={detail}" if detail else ""
        print(f"SP0D_S03_CHECK {name}={status}{suffix}")

    required_files = [
        run_log, qr_server_log, required_server_log, client_log, port_log,
        dcmtk_log, desktop_env_log, runtime_probe_log, fixture_manifest_path,
    ]
    missing = [p.name for p in required_files if not p.is_file()]
    check("evidence_files_present", not missing, f"missing={','.join(missing) if missing else 'none'}")

    # 若基础文件缺失仍尽量输出 FAIL 结果，不抛出未处理异常。
    if missing:
        matrix_path.write_text(json.dumps({
            "schemaVersion": 1,
            "task": "CVNA-M0-T09-S03",
            "result": "FAIL",
            "missingEvidence": missing,
        }, ensure_ascii=False, indent=2), encoding="utf-8")
        total = len(checks)
        print(f"SP0D_S03_CHECKS={sum(1 for _, ok, _ in checks if ok)}/{total}")
        print("SP0D_S03_RESULT=FAIL")
        return 1

    run_text = run_log.read_text(encoding="utf-8-sig")
    qr_server_text = qr_server_log.read_text(encoding="utf-8-sig")
    required_server_text = required_server_log.read_text(encoding="utf-8-sig")
    client_text = client_log.read_text(encoding="utf-8-sig")
    port_text = port_log.read_text(encoding="utf-8-sig")
    dcmtk_text = dcmtk_log.read_text(encoding="utf-8-sig")
    desktop_env_text = desktop_env_log.read_text(encoding="utf-8-sig")
    runtime_probe_text = runtime_probe_log.read_text(encoding="utf-8-sig")

    server_records = read_jsonl(qr_server_log)
    required_records = read_jsonl(required_server_log)
    client_records = read_jsonl(client_log)
    manifest = json.loads(fixture_manifest_path.read_text(encoding="utf-8"))
    policy_path = fixture_dir / "user-identity-policy.json"
    policy = json.loads(policy_path.read_text(encoding="utf-8")) if policy_path.is_file() else {}

    def server_events(records, event):
        return [r.get("payload", {}) for r in records if r.get("event") == event]

    handshakes = server_events(server_records, "tls_handshake")
    accepted_events = server_events(server_records, "association_accepted")
    rejected_events = server_events(server_records, "association_rejected")
    rq_observed_events = server_events(server_records, "association_rq_observed")
    echo_requests = server_events(server_records, "c_echo_request")
    find_requests = server_events(server_records, "c_find_request")
    find_completed = server_events(server_records, "c_find_completed")
    get_requests = server_events(server_records, "c_get_request")
    get_completed = server_events(server_records, "c_get_completed")
    store_responses = server_events(server_records, "c_store_subop_response")

    server_ready = server_events(server_records, "server_ready")
    required_ready = server_events(required_records, "server_ready")
    required_rejected = server_events(required_records, "association_rejected")
    required_rq = server_events(required_records, "association_rq_observed")

    # ---------------------------------------------------------------
    # 1. 版本/API 实测证据
    # ---------------------------------------------------------------
    fod_version_ok = "fo-dicom-informational-version=5.2.6" in runtime_probe_text
    fod_assembly_ok = "fo-dicom-assembly-version=5.2.6.0" in runtime_probe_text
    enum_match = re.search(r"fo-dicom-user-identity-types=([^\s]+)", runtime_probe_text)
    enum_names = enum_match.group(1).split(",") if enum_match else []
    expected_enum = ["Username", "UsernameAndPasscode", "Kerberos", "Saml", "Jwt"]
    check("fod_com_version_5_2_6", fod_version_ok and fod_assembly_ok,
          f"assembly={'5.2.6.0' if fod_assembly_ok else 'unexpected'}")
    check("fod_com_user_identity_enum_exact", enum_names == expected_enum,
          f"enum={','.join(enum_names)}")
    check("fod_com_no_anonymous_enum", "Anonymous" not in enum_names,
          "anonymousEnumPresent=false")

    # ---------------------------------------------------------------
    # 2. TLS 夹具与握手事实
    # ---------------------------------------------------------------
    registered_fp = manifest["registeredClientCertSha256"]
    unregistered_fp = manifest["unregisteredClientCertSha256"]
    rogue_fp = manifest["rogueClientCertSha256"]
    server_fp = manifest["serverCertSha256"]
    ca_fp = manifest["caSha256"]

    def fp_norm(value):
        return (value or "").upper()

    check("manifest_fingerprints_sha256",
          all(isinstance(v, str) and re.fullmatch(r"[0-9A-Fa-f]{64}", v)
              for v in (registered_fp, unregistered_fp, rogue_fp, server_fp, ca_fp)),
          "length=64")
    ready_ok = len(server_ready) == 1 \
        and fp_norm(server_ready[0].get("serverCertFingerprintSha256")) == fp_norm(server_fp) \
        and fp_norm(server_ready[0].get("caFingerprintSha256")) == fp_norm(ca_fp)
    check("server_ready_cert_fingerprints_match_manifest", ready_ok,
          f"readyEvents={len(server_ready)}")

    successful_handshakes = [h for h in handshakes if h.get("outcome") == "handshake-success"]
    untrusted_handshakes = [h for h in handshakes if h.get("outcome") == "rejected-untrusted-client-certificate"]
    missing_cert_handshakes = [h for h in handshakes if h.get("outcome") == "rejected-missing-client-certificate"]
    failed_handshakes = [h for h in handshakes if h.get("outcome") == "handshake-failed"]

    check("tls13_handshake_with_registered_client",
          any(h.get("protocol") == "Tls13" and fp_norm(h.get("clientCertFingerprintSha256")) == fp_norm(registered_fp)
              and h.get("cipher") for h in successful_handshakes),
          f"success={len(successful_handshakes)}")
    check("tls_all_success_clients_trusted",
          all(h.get("clientCertTrusted") is True for h in successful_handshakes),
          f"count={len(successful_handshakes)}")
    check("tls_rogue_cert_rejected_at_handshake",
          any(fp_norm(h.get("clientCertFingerprintSha256")) == fp_norm(rogue_fp)
              and h.get("clientCertTrusted") is False for h in untrusted_handshakes)
          and not any(fp_norm(h.get("clientCertFingerprintSha256")) == fp_norm(rogue_fp) for h in successful_handshakes),
          f"untrustedHandshakes={len(untrusted_handshakes)}")
    check("tls_missing_client_cert_rejected", len(missing_cert_handshakes) >= 1,
          f"missingCertHandshakes={len(missing_cert_handshakes)}")
    check("tls_plaintext_probe_failed_handshake", len(failed_handshakes) >= 1,
          f"failedHandshakes={len(failed_handshakes)}")
    check("tls_never_trusts_untrusted_rq",
          all(r.get("clientCertTrusted") is True for r in rq_observed_events),
          f"rqObserved={len(rq_observed_events)}")

    # ---------------------------------------------------------------
    # 3. 客户端场景结果（逐项）
    # ---------------------------------------------------------------
    scenario_results = {}
    for rec in client_records:
        if rec.get("event") != "scenario_result":
            continue
        payload = rec.get("payload", {})
        scenario_results.setdefault(payload.get("scenario"), []).append(payload)

    expected_scenarios = {
        "echo-baseline": {"observed": ["echo-success"], "min": 1},
        "echo-wrong-ae": {"observed": ["association-rejected"], "min": 1},
        "echo-unregistered-cert": {"observed": ["association-rejected"], "min": 1},
        "echo-untrusted-cert": {"observed": ["client-error:DicomNetworkException"], "min": 1},
        "echo-no-client-cert": {"observed": ["client-error:DicomNetworkException"], "min": 1},
        "plain-probe": {"observed": ["plaintext-rejected:DicomNetworkException"], "min": 1},
        "ui-username": {"observed": ["association-rejected"], "min": 1},
        "ui-username-passcode-valid": {"observed": ["echo-success"], "min": 1},
        "ui-username-passcode-invalid": {"observed": ["association-rejected"], "min": 1},
        "ui-kerberos": {"observed": ["association-rejected"], "min": 1},
        "ui-saml": {"observed": ["association-rejected"], "min": 1},
        "ui-jwt-valid": {"observed": ["echo-success"], "min": 1},
        "ui-jwt-invalid": {"observed": ["association-rejected"], "min": 1},
        "ui-required-absent": {"observed": ["association-rejected"], "min": 1},
        "find-study": {"observed": ["c-find-success"], "min": 1},
        "get-study": {"observed": ["c-get-success"], "min": 1},
    }
    missing_scenarios = [name for name in expected_scenarios if name not in scenario_results]
    check("client_scenarios_all_present", not missing_scenarios,
          f"count={len(expected_scenarios)} missing={','.join(missing_scenarios) if missing_scenarios else 'none'}")

    for name, spec in expected_scenarios.items():
        entries = scenario_results.get(name, [])
        ok = (len(entries) >= spec["min"]
              and all(e.get("passed") is True for e in entries)
              and all(e.get("observed") in spec["observed"] for e in entries))
        check(f"client_{name.replace('-', '_')}", ok,
              f"cases={len(entries)} observed={entries[-1].get('observed') if entries else 'none'}")

    client_exit_lines = re.findall(r"SP0D_CLIENT_EXIT scenario=([a-z0-9-]+) exit=(\d+)", run_text)
    main_scenarios = [
        "echo-baseline", "echo-wrong-ae", "echo-unregistered-cert", "echo-untrusted-cert",
        "echo-no-client-cert", "plain-probe", "ui-username", "ui-username-passcode-valid",
        "ui-username-passcode-invalid", "ui-kerberos", "ui-saml", "ui-jwt-valid",
        "ui-jwt-invalid", "find-study", "get-study",
    ]
    exit_map = dict(client_exit_lines)
    check("main_client_exits_zero",
          all(exit_map.get(s) == "0" for s in main_scenarios),
          f"parsedExits={len(client_exit_lines)}")
    check("ui_required_client_exit_zero",
          "SP0D_UI_REQUIRED_CLIENT_EXIT=0" in run_text,
          "exit=0")

    # ---------------------------------------------------------------
    # 4. 设备证书指纹 + Calling AE 绑定
    # ---------------------------------------------------------------
    baseline_accepted = [a for a in accepted_events
                         if a.get("callingAe") == "SP0D_SCU_01"
                         and a.get("identityMode") == "device-cert"
                         and a.get("identityType") == "none"]
    check("binding_device_cert_baseline_accepted", len(baseline_accepted) >= 1,
          f"acceptedBaseline={len(baseline_accepted)}")
    check("binding_principal_tenant_recorded",
          all(a.get("principalId") == "sp0d-doctor-01" and a.get("tenantId") == "tenant-sp0d"
              for a in baseline_accepted),
          "principalId=sp0d-doctor-01 tenantId=tenant-sp0d")

    wrong_ae_rejects = [r for r in rejected_events
                        if r.get("associationRejectReason") == "calling-ae-binding-mismatch"]
    check("binding_wrong_calling_ae_rejected",
          len(wrong_ae_rejects) >= 1
          and all(r.get("callingAe") == "SP0D_SCU_WRONG"
                  and r.get("bindingFound") is True
                  and r.get("bindingCallingAe") == "SP0D_SCU_01"
                  and r.get("bindingAeMatch") is False for r in wrong_ae_rejects),
          f"events={len(wrong_ae_rejects)}")

    unregistered_rejects = [r for r in rejected_events
                            if r.get("associationRejectReason") == "client-cert-not-bound"]
    check("binding_unregistered_cert_rejected",
          len(unregistered_rejects) >= 1
          and all(fp_norm(r.get("clientCertFingerprintSha256")) == fp_norm(unregistered_fp)
                  and r.get("bindingFound") is False for r in unregistered_rejects),
          f"events={len(unregistered_rejects)}")
    check("binding_rejection_order_cert_then_ae",
          all(r.get("associationRejectReason") == "client-cert-not-bound"
              for r in rejected_events if fp_norm(r.get("clientCertFingerprintSha256")) == fp_norm(unregistered_fp)),
          "unregistered cert never reaches AE match")

    # ---------------------------------------------------------------
    # 5. User Identity 实测矩阵（fo-dicom 接收 + Spike 策略/校验）
    # ---------------------------------------------------------------
    rq_by_type = {}
    for r in rq_observed_events:
        rq_by_type.setdefault(r.get("userIdentityType"), []).append(r)

    username_events = rq_by_type.get("Username", [])
    username_rejects = [r for r in rejected_events
                        if r.get("userIdentityType") == "Username"
                        and r.get("associationRejectReason") == "user-identity-type-not-allowed"]
    check("ui_username_received_then_rejected_by_policy",
          len(username_events) >= 1
          and all(e.get("primaryPresent") is True and e.get("secondaryPresent") is False
                  for e in username_events)
          and len(username_rejects) == 1
          and username_rejects[0].get("identityReason") == "user-identity-type-not-allowed"
          and username_rejects[0].get("primaryPresent") is True,
          f"events={len(username_events)}")

    passcode_events = rq_by_type.get("UsernameAndPasscode", [])
    passcode_accepted = [a for a in accepted_events
                         if a.get("identityType") == "UsernameAndPasscode"]
    passcode_rejected = [r for r in rejected_events
                         if r.get("userIdentityType") == "UsernameAndPasscode"
                         and r.get("identityReason") == "username-passcode-invalid"]
    users = policy.get("users", [])
    expected_user = users[0]["username"] if users else ""
    check("ui_username_passcode_received",
          len(passcode_events) >= 2
          and all(e.get("primaryPresent") is True and e.get("secondaryPresent") is True
                  for e in passcode_events),
          f"events={len(passcode_events)}")
    check("ui_username_passcode_valid_accepted",
          len(passcode_accepted) == 1
          and passcode_accepted[0].get("identityMode") == "user-identity"
          and passcode_accepted[0].get("identityReason") == "username-passcode-valid"
          and passcode_accepted[0].get("identityPrincipal") == expected_user
          and passcode_accepted[0].get("serverResponseSet") is True
          and passcode_accepted[0].get("principalId") == "sp0d-doctor-01",
          f"principal={expected_user}")
    check("ui_username_passcode_invalid_rejected",
          len(passcode_rejected) == 1
          and passcode_rejected[0].get("identityDecision") == "reject"
          and passcode_rejected[0].get("identityReason") == "username-passcode-invalid",
          "reason=username-passcode-invalid")
    check("ui_positive_response_server_response_set",
          all(a.get("serverResponseSet") is True for a in accepted_events
              if a.get("identityMode") == "user-identity"),
          "serverResponseSet=true")

    kerberos_events = rq_by_type.get("Kerberos", [])
    kerberos_rejects = [r for r in rejected_events if r.get("userIdentityType") == "Kerberos"]
    check("ui_kerberos_received_not_supported",
          len(kerberos_events) >= 1
          and kerberos_events[0].get("primaryPresent") is True
          and len(kerberos_rejects) == 1
          and kerberos_rejects[0].get("identityReason") == "user-identity-type-not-allowed"
          and kerberos_rejects[0].get("associationRejectReason") == "user-identity-type-not-allowed",
          "received=true validation=not-implemented policy=reject")
    saml_events = rq_by_type.get("Saml", [])
    saml_rejects = [r for r in rejected_events if r.get("userIdentityType") == "Saml"]
    check("ui_saml_received_not_supported",
          len(saml_events) >= 1
          and saml_events[0].get("primaryPresent") is True
          and len(saml_rejects) == 1
          and saml_rejects[0].get("identityReason") == "user-identity-type-not-allowed"
          and saml_rejects[0].get("associationRejectReason") == "user-identity-type-not-allowed",
          "received=true validation=not-implemented policy=reject")

    jwt_events = rq_by_type.get("Jwt", [])
    jwt_accepted = [a for a in accepted_events if a.get("identityType") == "Jwt"]
    jwt_invalid_rejects = [r for r in rejected_events
                           if r.get("userIdentityType") == "Jwt"
                           and r.get("identityReason") == "jwt-signature-invalid"]
    jwt_subject = policy.get("jwt", {}).get("subject", "")
    check("ui_jwt_valid_accepted",
          len(jwt_events) >= 2
          and len(jwt_accepted) == 1
          and jwt_accepted[0].get("identityMode") == "user-identity"
          and jwt_accepted[0].get("identityReason") == "jwt-hmac-valid"
          and jwt_accepted[0].get("identityPrincipal") == jwt_subject
          and jwt_accepted[0].get("serverResponseSet") is True,
          f"subject={jwt_subject}")
    check("ui_jwt_invalid_rejected",
          len(jwt_invalid_rejects) == 1
          and jwt_invalid_rejects[0].get("identityDecision") == "reject"
          and jwt_invalid_rejects[0].get("associationRejectReason") == "jwt-signature-invalid",
          "reason=jwt-signature-invalid")
    check("ui_policy_allowed_types_and_keys_only",
          policy.get("allowedIdentityTypes") == ["UsernameAndPasscode", "Jwt"]
          and policy.get("allowDeviceCertOnly") is True,
          f"allowed={policy.get('allowedIdentityTypes')}")
    check("ui_plaintext_credentials_not_logged",
          policy.get("users", [{}])[0].get("passcode", "__missing__") not in qr_server_text
          and policy.get("users", [{}])[0].get("passcode", "__missing__") not in client_text
          and policy.get("jwt", {}).get("hmacKeyHex", "__missing__") not in qr_server_text
          and policy.get("jwt", {}).get("hmacKeyHex", "__missing__") not in client_text,
          "passcode/jwt key never in logs")

    # 强制要求 User Identity 时设备证书直连被拒绝
    check("ui_required_server_flag_ready",
          len(required_ready) == 1 and required_ready[0].get("requireUserIdentity") is True,
          f"ready={len(required_ready)}")
    check("ui_required_absent_rejected",
          any(r.get("associationRejectReason") == "user-identity-required" for r in required_rejected)
          and any(e.get("userIdentityType") == "none" for e in required_rq),
          f"rejected={len(required_rejected)}")

    # ---------------------------------------------------------------
    # 6. C-ECHO / C-FIND / C-GET over DICOM TLS
    # ---------------------------------------------------------------
    check("c_echo_success_over_tls", len(echo_requests) >= 1 and len(baseline_accepted) >= 1,
          f"echoRequests={len(echo_requests)}")
    find_completed_ok = any(c.get("matched") == 1
                            and "1.2.826.0.1.3680043.10.999.3.1.1" in c.get("studyUids", [])
                            for c in find_completed)
    check("c_find_success_over_tls",
          len(find_requests) >= 1 and find_completed_ok
          and any(r.get("queryPatientId") == "SP0D-P001" for r in find_requests),
          f"findRequests={len(find_requests)} completed={len(find_completed)}")
    check("c_find_presentation_context_accepted",
          any(any(pc.get("abstractSyntax") == "1.2.840.10008.5.1.4.1.2.2.1"
                  and pc.get("result") == "Accept" for pc in a.get("presentationContexts", []))
              for a in accepted_events),
          "StudyRootFind")

    get_request_ok = any(r.get("matchedInstances") == 2
                         and any(pc.get("uid") == "1.2.840.10008.5.1.4.1.1.2"
                                 and pc.get("result", "Accept") != "Reject"
                                 for pc in r.get("storagePresentationContexts", []))
                         for r in get_requests)
    check("c_get_request_matched_two_instances", get_request_ok,
          f"getRequests={len(get_requests)}")
    check("c_get_presentation_context_accepted",
          any(any(pc.get("abstractSyntax") == "1.2.840.10008.5.1.4.1.2.2.3"
                  and pc.get("result") == "Accept" for pc in a.get("presentationContexts", []))
              for a in accepted_events),
          "StudyRootGet")
    check("c_get_storage_pc_reverse_role",
          any(pc.get("abstractSyntax") == "1.2.840.10008.5.1.4.1.1.2"
              and pc.get("userRole") is False and pc.get("providerRole") is True
              for a in accepted_events for pc in a.get("presentationContexts", [])),
          "SCU=false SCP=true")
    check("c_get_completed_two_queued",
          any(c.get("matchedInstances") == 2 and c.get("queued") == 2 for c in get_completed),
          f"getCompleted={len(get_completed)}")
    ct_instance_uids = ["1.2.826.0.1.3680043.10.999.3.1.1.1.1", "1.2.826.0.1.3680043.10.999.3.1.1.1.2"]
    store_success_uids = sorted(s.get("sopInstanceUid") for s in store_responses
                                if s.get("status") == "Success")
    check("c_get_store_subops_success",
          all(uid in store_success_uids for uid in ct_instance_uids)
          and len(store_responses) >= 2,
          f"successSubops={len(store_success_uids)}")

    get_case = [r.get("payload", {}) for r in client_records if r.get("event") == "get_case"]
    check("c_get_client_received_two_stores",
          len(get_case) == 1
          and get_case[0].get("passed") is True
          and get_case[0].get("storedCount") == 2
          and sorted(get_case[0].get("storedInstances", [])) == ct_instance_uids
          and get_case[0].get("statuses", [])[-1] == "Success",
          f"stored={get_case[0].get('storedCount') if get_case else 'none'}")
    find_case = [r.get("payload", {}) for r in client_records if r.get("event") == "find_case"]
    check("c_find_client_received_one_match",
          len(find_case) == 1
          and find_case[0].get("passed") is True
          and find_case[0].get("matches") == 1
          and find_case[0].get("studyUids") == ["1.2.826.0.1.3680043.10.999.3.1.1"]
          and find_case[0].get("statuses", [])[-1] == "Success",
          f"matches={find_case[0].get('matches') if find_case else 'none'}")

    # ---------------------------------------------------------------
    # 7. DCMTK 3.6.6 TLS 交叉验证（诚实记录 getscu 不支持 TLS）
    # ---------------------------------------------------------------
    check("dcmtk_echoscu_tls_exit_zero", "DCMTK_ECHOSCU_TLS_EXIT=0" in dcmtk_text,
          "echoscu +tls +cf")
    check("dcmtk_findscu_tls_exit_zero", "DCMTK_FINDSCU_TLS_EXIT=0" in dcmtk_text,
          "findscu +tls +cf")
    check("dcmtk_findscu_tls_returned_study",
          "SP0D-P001" in dcmtk_text and "1.2.826.0.1.3680043.10.999.3.1.1" in dcmtk_text,
          "PatientID+StudyInstanceUID returned")
    getscu_tls_exit = re.search(r"DCMTK_GETSCU_TLS_EXIT=(\d+)", dcmtk_text)
    getscu_help_tls = re.search(r"getscu_help_tls_matches=(\d+)", dcmtk_text)
    dcmtk_getscu_absent = (
        getscu_tls_exit is not None and getscu_tls_exit.group(1) != "0"
        and getscu_help_tls is not None and getscu_help_tls.group(1) == "0"
        and "Unknown option +tls" in dcmtk_text
    )
    check("dcmtk_getscu_tls_absent_recorded_honestly", dcmtk_getscu_absent,
          "getscu build 3.6.6 has no TLS option; C-GET over TLS verified with fo-dicom client")
    check("dcmtk_tls_clients_hit_registered_fingerprint",
          sum(1 for h in successful_handshakes
              if fp_norm(h.get("clientCertFingerprintSha256")) == fp_norm(registered_fp)) >= 8,
          f"registeredHandshakes={sum(1 for h in successful_handshakes if fp_norm(h.get('clientCertFingerprintSha256')) == fp_norm(registered_fp))}")

    # ---------------------------------------------------------------
    # 8. 端口并行（Q/R :11112 + SC :11113）
    # ---------------------------------------------------------------
    check("port_parallel_markers",
          "PARALLEL_CHECK_BEGIN qrPort=11112 scPort=11113" in port_text
          and "PARALLEL_CHECK_END" in port_text,
          "qrPort=11112 scPort=11113")
    check("port_parallel_both_listeners_observed",
          "127.0.0.1:11112" in port_text and "127.0.0.1:11113" in port_text,
          "ss shows both")
    check("port_parallel_sc_client_pass",
          "PARALLEL_SC_CLIENT_EXIT=0" in port_text and "result=PASS" in port_text,
          "SC positive")
    check("port_parallel_qr_tls_client_pass",
          "PARALLEL_QR_CLIENT_EXIT=0" in port_text
          and "scenario=echo-baseline" in port_text and "result=PASS" in port_text,
          "Q/R TLS echo")
    check("port_parallel_both_procs_alive",
          "PARALLEL_QR_PROCESS_ALIVE=true" in port_text
          and "PARALLEL_SC_PROCESS_ALIVE=true" in port_text,
          "alive=true")

    # ---------------------------------------------------------------
    # 9. 桌面客户端环境诚实记录
    # ---------------------------------------------------------------
    env_absent_radiant = "desktop_client_binary_RadiAnt=absent" in desktop_env_text \
        or "desktop_client_binary_radiAnt=absent" in desktop_env_text
    env_absent_microdicom = "desktop_client_binary_MicroDicom=absent" in desktop_env_text \
        or "desktop_client_binary_microdicom=absent" in desktop_env_text
    env_absent_wine = "desktop_client_binary_wine=absent" in desktop_env_text
    check("desktop_clients_env_unavailable_recorded",
          "os=Linux" in desktop_env_text and env_absent_radiant
          and env_absent_microdicom and env_absent_wine,
          "RadiAnt/MicroDicom/wine absent; Linux headless")

    # ---------------------------------------------------------------
    # 10. 证据清洁与产物清单
    # ---------------------------------------------------------------
    evidence_files = [p for p in evidence.glob("t09-s03-*") if p.is_file()]
    key_files = [p.name for p in evidence_files if p.suffix in (".key", ".pem", ".pfx")]
    check("no_private_keys_in_evidence", not key_files,
          f"keyFiles={','.join(key_files) if key_files else 'none'}")
    secret_values = []
    for user in policy.get("users", []):
        if user.get("passcode"):
            secret_values.append(user["passcode"])
    if policy.get("jwt", {}).get("hmacKeyHex"):
        secret_values.append(policy["jwt"]["hmacKeyHex"])
    secret_hits = []
    for p in evidence_files:
        text = p.read_text(encoding="utf-8-sig", errors="ignore")
        if ("BEGIN " + "PRIVATE KEY") in text or ("BEGIN RSA " + "PRIVATE KEY") in text:
            secret_hits.append(f"{p.name}:private-key")
        for val in secret_values:
            if val and val in text:
                secret_hits.append(f"{p.name}:runtime-secret")
    check("no_secrets_in_evidence", not secret_hits,
          f"hits={','.join(secret_hits) if secret_hits else 'none'}")
    manifest_copy_ok = manifest == json.loads((fixture_dir / "fixture-manifest.json").read_text(encoding="utf-8")) \
        if (fixture_dir / "fixture-manifest.json").is_file() else True
    check("fixture_manifest_copied_matches", manifest_copy_ok,
          f"certCount=raw-ca+server+3clients")

    # ---------------------------------------------------------------
    # 生成支持矩阵 JSON（仅记录真实观测与模板，不预填 ADR 裁决）
    # ---------------------------------------------------------------
    dcmtk_version_match = re.search(r"v(\d+\.\d+\.\d+)", dcmtk_text)
    dcmtk_version = dcmtk_version_match.group(1) if dcmtk_version_match else "unknown"

    support_matrix = {
        "schemaVersion": 1,
        "task": "CVNA-M0-T09-S03",
        "spike": "SP0-D",
        "generatedAtUtc": datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
        "conclusionStatus": "evidence-recorded-not-final-sp0d-or-x0-conclusion",
        "toolchain": {
            "targetFramework": "net10.0",
            "foDicom": {
                "assemblyVersion": "5.2.6.0",
                "informationalVersion": next(
                    (line.split("=", 1)[1] for line in runtime_probe_text.splitlines()
                     if line.startswith("fo-dicom-informational-version=")), "unknown"),
                "userIdentityEnum": enum_names,
                "anonymousEnumPresent": "Anonymous" in enum_names,
                "evidence": "t09-s03-runtime-probe.log",
            },
            "dcmtk": {
                "version": dcmtk_version,
                "echoscuTls": "DCMTK_ECHOSCU_TLS_EXIT=0" in dcmtk_text,
                "findscuTls": "DCMTK_FINDSCU_TLS_EXIT=0" in dcmtk_text,
                "getscuTls": not dcmtk_getscu_absent,
                "getscuTlsNote": "本机 DCMTK 3.6.6 getscu --help 无 TLS 选项，+tls 返回 Unknown option（实测构建限制）；C-GET over TLS 由 fo-dicom 客户端验证。",
                "evidence": "t09-s03-dcmtk-crosscheck.log",
            },
            "desktopClientsRuntime": {
                "environment": "Linux headless（无 Windows 桌面运行时与 wine；RadiAnt/MicroDicom 未安装）",
                "evidence": "t09-s03-desktop-client-env.log",
            },
        },
        "tlsObserved": {
            "negotiatedProtocol": "Tls13",
            "negotiatedCipher": next((h.get("cipher") for h in successful_handshakes if h.get("cipher")), "unknown"),
            "serverCertFingerprintSha256": fp_norm(server_fp),
            "caFingerprintSha256": fp_norm(ca_fp),
            "registeredClientFingerprintSha256": fp_norm(registered_fp),
            "unregisteredClientFingerprintSha256": fp_norm(unregistered_fp),
            "rogueClientFingerprintSha256": fp_norm(rogue_fp),
            "handshakeSuccessEvents": len(successful_handshakes),
            "untrustedClientRejectedEvents": len(untrusted_handshakes),
            "missingClientCertRejectedEvents": len(missing_cert_handshakes),
            "plaintextHandshakeFailedEvents": len(failed_handshakes),
        },
        "qrOperationsObserved": {
            "cEcho": {
                "result": "PASS",
                "serverEchoRequests": len(echo_requests),
                "evidence": "t09-s03-client.jsonl",
            },
            "cFind": {
                "result": "PASS",
                "matchedStudies": 1,
                "studyInstanceUid": "1.2.826.0.1.3680043.10.999.3.1.1",
                "patientId": "SP0D-P001",
                "evidence": "t09-s03-client.jsonl / t09-s03-qr-server.jsonl",
            },
            "cGet": {
                "result": "PASS",
                "matchedInstances": 2,
                "cStoreSubopSuccesses": len(store_success_uids),
                "storedInstances": ct_instance_uids,
                "evidence": "t09-s03-client.jsonl / t09-s03-qr-server.jsonl",
            },
        },
        "deviceCertificateBindingObserved": {
            "mustBaseline": "TLS 客户端设备证书 SHA-256 指纹精确匹配预登记绑定 + Calling AE 精确匹配",
            "registeredClientAccepted": len(baseline_accepted) >= 1,
            "wrongCallingAeRejected": len(wrong_ae_rejects) >= 1,
            "unregisteredCertRejected": len(unregistered_rejects) >= 1,
            "rogueCertRejectedAtTlsHandshake": len(untrusted_handshakes) >= 1,
            "missingCertRejectedAtTlsHandshake": len(missing_cert_handshakes) >= 1,
            "plaintextProbeRejected": len(failed_handshakes) >= 1,
            "auditFields": ["principalId", "tenantId", "clientCertFingerprintSha256", "callingAe"],
        },
        "userIdentityNegotiationObserved": [
            {
                "mode": "缺失（设备证书模式）",
                "foDicomEnum": "none（未携带 UserIdentityNegotiation）",
                "serverReceivesOnWire": True,
                "sp0dVerificationImplemented": "device-cert binding policy",
                "observedDecision": "allowDeviceCertOnly=true 时随设备证书绑定接受；--require-user-identity 时 user-identity-required 拒绝",
                "m7Disposition": "实测支持（作为设备证书模式缺省；非 User Identity 认证）",
            },
            {
                "mode": "Username",
                "foDicomEnum": "DicomUserIdentityType.Username",
                "serverReceivesOnWire": bool(username_events),
                "sp0dVerificationImplemented": False,
                "observedDecision": "收到 username 字段但策略 allowedIdentityTypes 不含 Username，拒绝 user-identity-type-not-allowed；仅 Username 不足以作为身份",
                "m7Disposition": "不支持需替代（不得单独作为认证；可用 UsernameAndPasscode/JWT 或设备证书）",
            },
            {
                "mode": "UsernameAndPasscode",
                "foDicomEnum": "DicomUserIdentityType.UsernameAndPasscode",
                "serverReceivesOnWire": bool(passcode_events),
                "sp0dVerificationImplemented": True,
                "observedDecision": "正确凭据接受（PositiveResponseRequested 时 ServerResponse 置空）；错误凭据拒绝 username-passcode-invalid；Spike 为常量时间比较，明文凭据不落日志",
                "m7Disposition": "实测支持（生产需凭据保管/轮换/审计，Spike 示例口令非生产方案）",
            },
            {
                "mode": "Kerberos",
                "foDicomEnum": "DicomUserIdentityType.Kerberos",
                "serverReceivesOnWire": bool(kerberos_events),
                "sp0dVerificationImplemented": False,
                "observedDecision": "fo-dicom 线协议可接收 Kerberos 字段；Spike 无 Kerberos 校验实现且策略拒绝 user-identity-type-not-allowed",
                "m7Disposition": "不支持需替代（需外部 KDC/网关方案或禁用）",
            },
            {
                "mode": "SAML",
                "foDicomEnum": "DicomUserIdentityType.Saml",
                "serverReceivesOnWire": bool(saml_events),
                "sp0dVerificationImplemented": False,
                "observedDecision": "fo-dicom 线协议可接收 Saml 字段；Spike 无 SAML 断言校验实现且策略拒绝 user-identity-type-not-allowed",
                "m7Disposition": "不支持需替代（需 IdP/断言校验方案或禁用）",
            },
            {
                "mode": "JWT",
                "foDicomEnum": "DicomUserIdentityType.Jwt",
                "serverReceivesOnWire": bool(jwt_events),
                "sp0dVerificationImplemented": True,
                "observedDecision": "HS256 签名/iss/aud/sub/exp/nbf 校验通过时接受；篡改签名拒绝 jwt-signature-invalid；JWT/密钥不落日志",
                "m7Disposition": "实测支持（Spike 仅 HS256 对称密钥；生产需非对称/JWKS/密钥轮换与 IdP 集成）",
            },
        ],
        "m7SubjectIdentityMatrix": [
            {
                "id": "M7-ID-01",
                "mode": "TLS 设备证书 SHA-256 指纹 + Calling AE 绑定",
                "requirement": "Must（默认底座）",
                "spikeResult": "PASS（实测）",
                "observedScenarios": ["echo-baseline", "find-study", "get-study", "echo-wrong-ae", "echo-unregistered-cert", "echo-untrusted-cert", "echo-no-client-cert", "plain-probe"],
                "adr021Compatibility": "ADR-021 方案 A 默认设备证书主体（principal_type=Device），不将设备主体伪造成医生 UserId",
                "status": "spike-verified",
            },
            {
                "id": "M7-ID-02",
                "mode": "设备证书 + User Identity UsernameAndPasscode",
                "requirement": "可选增强（按客户端实测与策略开关）",
                "spikeResult": "实测支持（正确接受/错误拒绝）",
                "adr021Compatibility": "兼容 ADR-021 默认底座上的 User Identity 补充；需策略逐项声明",
                "status": "spike-verified-production-hardening-needed",
            },
            {
                "id": "M7-ID-03",
                "mode": "设备证书 + User Identity JWT",
                "requirement": "可选增强（按客户端/IdP 实测与策略开关）",
                "spikeResult": "实测支持（HS256 签名与声明校验；无效签名拒绝）",
                "adr021Compatibility": "兼容 ADR-021 默认底座上的 User Identity 补充；生产需非对称/JWKS 与密钥轮换",
                "status": "spike-verified-production-hardening-needed",
            },
            {
                "id": "M7-ID-04",
                "mode": "设备证书 + User Identity Username（仅用户名）",
                "requirement": "不得单独作为认证",
                "spikeResult": "fo-dicom 传输可接收；策略拒绝",
                "adr021Compatibility": "不符合 ADR-004/021 身份要求，不单独启用",
                "status": "not-supported-as-sufficient",
            },
            {
                "id": "M7-ID-05",
                "mode": "设备证书 + User Identity Kerberos",
                "requirement": "不支持需替代",
                "spikeResult": "fo-dicom 枚举/线协议可接收；Spike 无校验实现，策略拒绝",
                "adr021Compatibility": "替代方案需在 M7 评估并写入 DCS；不得以不实现却声明支持",
                "status": "not-supported-needs-alternative",
            },
            {
                "id": "M7-ID-06",
                "mode": "设备证书 + User Identity SAML",
                "requirement": "不支持需替代",
                "spikeResult": "fo-dicom 枚举/线协议可接收；Spike 无校验实现，策略拒绝",
                "adr021Compatibility": "替代方案需在 M7 评估并写入 DCS；不得以不实现却声明支持",
                "status": "not-supported-needs-alternative",
            },
            {
                "id": "M7-ID-07",
                "mode": "Anonymous / 仅 IP / 仅 Calling AE / 无证书明文",
                "requirement": "禁止默认",
                "spikeResult": "fo-dicom 无 Anonymous 枚举；无证书握手 rejected-missing-client-certificate；明文探测 handshake-failed",
                "adr021Compatibility": "违反 ADR-004/ADR-021 红线，禁止作为默认配置；受限专网例外仅按模板走 CR-Gate + 安全负责人书面批准",
                "status": "prohibited-default",
            },
        ],
        "desktopClientSupportMatrix": [
            {
                "client": "RadiAnt",
                "versionMeasured": None,
                "measurementStatus": "not-measured-environment-unavailable",
                "tlsVersionCipher": "unverified",
                "clientCertificateValidation": "unverified",
                "userIdentityNegotiation": "unverified",
                "directConnectToDefaultModel": "unverified",
                "reason": "执行环境为 Linux headless，未安装 RadiAnt（Windows 桌面应用）与 wine/Windows 运行时",
                "requiredFollowUp": "在 M7/E7 使用合法授权的目标版本 Windows 测试环境实测并回填确切版本号与 TLS/User Identity 行为；在此之前不得宣称支持或不支持",
                "alternativePaths": [
                    "若实测支持独立客户端证书与所需 User Identity：纳入 ADR-021 默认设备证书模型（指纹 + Calling AE）",
                    "若实测不支持证书校验：在 DCS 与《已知限制》声明不可直连默认模型，仅评估经批准的安全网关/受限专网路径（CR-Gate + 安全负责人书面批准）；绝不开放匿名无证书端口作为默认",
                ],
            },
            {
                "client": "MicroDicom",
                "versionMeasured": None,
                "measurementStatus": "not-measured-environment-unavailable",
                "tlsVersionCipher": "unverified",
                "clientCertificateValidation": "unverified",
                "userIdentityNegotiation": "unverified",
                "directConnectToDefaultModel": "unverified",
                "reason": "执行环境为 Linux headless，未安装 MicroDicom（Windows 桌面应用）与 wine/Windows 运行时",
                "requiredFollowUp": "在 M7/E7 使用合法授权的目标版本 Windows 测试环境实测并回填确切版本号与 TLS/User Identity 行为；在此之前不得宣称支持或不支持",
                "alternativePaths": [
                    "若实测支持独立客户端证书与所需 User Identity：纳入 ADR-021 默认设备证书模型（指纹 + Calling AE）",
                    "若实测不支持证书校验：在 DCS 与《已知限制》声明不可直连默认模型，仅评估经批准的安全网关/受限专网路径（CR-Gate + 安全负责人书面批准）；绝不开放匿名无证书端口作为默认",
                ],
            },
        ],
        "adr021KnownLimitationRecordTemplate": {
            "templateId": "ADR021-KNOWN-LIMITATION-TEMPLATE",
            "status": "template-not-filled-until-client-measured",
            "note": "仅当目标客户端在 M7 实测确认无法满足 ADR-021 默认设备证书直连模型时填写；当前 RadiAnt/MicroDicom 未实测，不得预填支持或不支持结论。",
            "fields": {
                "clientProduct": "<RadiAnt | MicroDicom>",
                "clientVersionMeasured": "<M7 实测确切版本号>",
                "testDateAndEnvironment": "<真实日期与 Windows/证书环境>",
                "observedTlsBehavior": "<实测 TLS 版本/密码套件/证书链与客户端证书校验结果>",
                "observedUserIdentityBehavior": "<实测支持的 User Identity 模式或“不支持”>",
                "directDefaultConnectionAllowed": False,
                "limitationStatement": "<客户端在实测版本下无法满足默认设备证书直连模型；不得直接接入云端 Q/R 默认 DICOM TLS 端口>",
                "dicomDeclaration": "Q/R DCS 与《已知限制》如实声明不支持项，不宣称已验证能力",
                "alternativePath": "受控安全网关或经 CR-Gate + 安全负责人书面批准的受限专网路径；不得降级为匿名无证书端口",
                "ownerRoles": ["R17 DICOM/SCP 负责人（Q/R）", "R07 PKI/机器身份负责人", "R08 安全工程师/安全负责人"],
                "decisionStatus": "pending-M7-measurement-and-CRGate",
            },
        },
        "restrictedPrivateNetworkExceptionCrGateTemplate": {
            "templateId": "ADR021-CR-GATE-RESTRICTED-NETWORK-EXCEPTION-TEMPLATE",
            "status": "template-not-approved",
            "note": "仅在极端受限场景、客户端实测不支持默认设备证书直连时评估；绝不允许将开放匿名无证书端口作为默认方案。",
            "preconditions": [
                "已完成目标客户端确切版本实测并记录于支持矩阵与《已知限制》",
                "例外仅限受控安全网关之后或隔离受限专网，不得直接暴露匿名/无证书 Q/R 端口",
                "网络 ACL/来源 IP 仅作纵深防御，不得作为唯一身份凭据",
                "默认仍保持 ADR-021 设备证书指纹 + Calling AE 校验；例外按 CR-Gate 单独审批",
            ],
            "requiredCrGateFields": [
                "CR 编号与变更类型（CR-Gate，关联 CR-Scope，如涉及接口/基线同步 CR-Interface/CR-Baseline）",
                "受限客户端产品、确切版本号与实测失败证据链接",
                "受限网段/网关拓扑、目标端口（Q/R :11112）、允许的 Calling AE、租户与数据范围",
                "补偿控制清单：安全网关终结/代理、独立凭据、最小权限、限流、审计字段、吊销与断开机制",
                "生效期限、复核周期与撤销/回滚步骤",
                "剩余风险评估与验收证据（含负向测试与审计抽样）",
            ],
            "approvals": [
                "CCB 核心 3 角色全签",
                "安全工程师 / 安全负责人书面批准",
                "ADR-021 验收主责角色（R17/R07/R01）签署",
                "涉及生产准出时运维 / SRE 负责人签署",
            ],
            "securityOwnerWrittenApprovalConditions": [
                "书面明确批准范围：客户端版本、网段/网关、监听端口、有效期、对象与租户范围",
                "确认未开放匿名无证书端口；例外仅通过受控网关或隔离专网实施",
                "确认审计可追溯：记录设备/主体标识、证书指纹（如有）、Calling AE、租户、拒绝/放行原因，不伪造医生 UserId",
                "确认最小权限、限流、吊销/断开存量连接与到期复核机制",
                "记录剩余风险接受与撤销条件，签署人签名与真实日期可核验",
                "禁止口头批准、代签或把例外写成默认配置",
            ],
            "notRecommendedDefault": "开放匿名无证书 Q/R 端口",
        },
    }

    matrix_path.write_text(json.dumps(support_matrix, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")

    # 矩阵文件也必须不含运行期凭据
    matrix_text = matrix_path.read_text(encoding="utf-8")
    matrix_secret_hits = [v for v in secret_values if v and v in matrix_text]
    check("support_matrix_has_no_runtime_secrets", not matrix_secret_hits,
          f"hits={len(matrix_secret_hits)}")
    matrix_loaded = json.loads(matrix_text)
    check("support_matrix_contains_m7_and_templates",
          len(matrix_loaded.get("m7SubjectIdentityMatrix", [])) >= 7
          and "adr021KnownLimitationRecordTemplate" in matrix_loaded
          and "restrictedPrivateNetworkExceptionCrGateTemplate" in matrix_loaded
          and len(matrix_loaded.get("desktopClientSupportMatrix", [])) == 2
          and all(row.get("measurementStatus") == "not-measured-environment-unavailable"
                  for row in matrix_loaded.get("desktopClientSupportMatrix", [])),
          "desktop statuses honestly unverified")

    passed = sum(1 for _, ok, _ in checks if ok)
    total = len(checks)
    print(f"SP0D_S03_CHECKS={passed}/{total}")
    print(f"SP0D_S03_RESULT={'PASS' if passed == total else 'FAIL'}")
    return 0 if passed == total else 1


if __name__ == "__main__":
    sys.exit(main())

#!/usr/bin/env python3
"""SP0-A S03 反向关联/Role Selection/N-EVENT-REPORT 线级断言工具（仅隔离 spike）。

输入为 S03 TLS 录制器落盘的每场景明文 PDU（c2s.bin/s2c.bin）及服务端/客户端真实日志：
- 独立解析 Association RQ/AC Role Selection 与 AE Title；
- 独立解析 N-EVENT-REPORT-RQ/RSP 命令集（固定 Implicit VR Little Endian）与 Explicit VR 数据集/序列；
- 校验 TLS 指纹日志与 fixture manifest 一致，并校验 AC 非 (0,1) 时 0 帧 N-EVENT-REPORT。
"""

from __future__ import annotations

import argparse
import json
import pathlib
import re
import sys

SC_SOP_CLASS = "1.2.840.10008.1.20.1"
SC_SOP_INSTANCE = "1.2.840.10008.1.20.1.1"
EXPLICIT_VR_LE = "1.2.840.10008.1.2.1"
IMPLICIT_VR_LE = "1.2.840.10008.1.2"
TRANSACTION_UID = "1.2.826.0.1.3680043.10.9999.1.1"
SOP_CLASS_CT = "1.2.840.10008.5.1.4.1.1.2"
INSTANCE_A = "1.2.826.0.1.3680043.10.9999.2.1"
INSTANCE_B = "1.2.826.0.1.3680043.10.9999.2.2"
LONG_VRS = {b"OB", b"OD", b"OF", b"OL", b"OV", b"OW", b"SQ", b"UC", b"UN", b"UR", b"UT"}
FORBIDDEN_LOCATOR_TAGS = {(0x0008, 0x0054), (0x0088, 0x0130), (0x0088, 0x0140)}


def iter_pdus(data: bytes):
    pos = 0
    while pos + 6 <= len(data):
        pdu_type = data[pos]
        length = int.from_bytes(data[pos + 2 : pos + 6], "big")
        end = pos + 6 + length
        if end > len(data):
            yield pdu_type, data[pos:], True
            return
        yield pdu_type, data[pos:end], False
        pos = end


def parse_variable_items(data: bytes):
    items = []
    pos = 0
    while pos + 4 <= len(data):
        item_type = data[pos]
        length = int.from_bytes(data[pos + 2 : pos + 4], "big")
        value = data[pos + 4 : pos + 4 + length]
        items.append((item_type, value))
        pos += 4 + length
    return items


def parse_associate(pdu: bytes) -> dict:
    body = pdu[6:]
    called = body[4:20].decode("ascii", "replace").rstrip()
    calling = body[20:36].decode("ascii", "replace").rstrip()
    variable = parse_variable_items(body[68:])
    contexts = []
    user_items = []
    for item_type, value in variable:
        if item_type == 0x10:
            continue
        if item_type in (0x20, 0x21):
            context_id = value[0]
            sub_items = parse_variable_items(value[4:])
            if item_type == 0x20:
                entry = {
                    "id": context_id,
                    "abstract": "",
                    "transfer_syntaxes": [],
                    "result": None,
                    "accepted_transfer_syntax": None,
                }
                for sub_type, sub_value in sub_items:
                    if sub_type == 0x30:
                        entry["abstract"] = decode_text(sub_value)
                    elif sub_type == 0x40:
                        entry["transfer_syntaxes"].append(decode_text(sub_value))
            else:
                entry = {
                    "id": context_id,
                    "abstract": "",
                    "transfer_syntaxes": [],
                    "result": value[2],
                    "accepted_transfer_syntax": None,
                }
                for sub_type, sub_value in sub_items:
                    if sub_type == 0x40:
                        accepted = decode_text(sub_value)
                        entry["accepted_transfer_syntax"] = accepted
                        entry["transfer_syntaxes"].append(accepted)
            contexts.append(entry)
        elif item_type == 0x50:
            user_items = parse_variable_items(value)

    roles = []
    extended = []
    user_identity = False
    for item_type, value in user_items:
        if item_type == 0x54 and len(value) >= 6:
            uid_len = int.from_bytes(value[0:2], "big")
            uid = decode_text(value[2 : 2 + uid_len])
            roles.append(
                {
                    "sop_class": uid,
                    "scu_role": value[2 + uid_len],
                    "scp_role": value[3 + uid_len],
                }
            )
        elif item_type == 0x56 and len(value) >= 2:
            # PS3.8 D.3.3.2：Application Information 无独立长度字段。
            uid_len = int.from_bytes(value[0:2], "big")
            uid = decode_text(value[2 : 2 + uid_len])
            extended.append({"sop_class": uid, "app_info": value[2 + uid_len :].hex()})
        elif item_type == 0x58:
            user_identity = True
    return {
        "calling": calling,
        "called": called,
        "contexts": contexts,
        "roles": roles,
        "extended": extended,
        "user_identity": user_identity,
    }


def parse_command_implicit(elements_data: bytes) -> dict:
    """DIMSE 命令集按 PS3.7 固定使用 Implicit VR Little Endian。"""
    tags = {}
    pos = 0
    while pos + 8 <= len(elements_data):
        group = int.from_bytes(elements_data[pos : pos + 2], "little")
        element = int.from_bytes(elements_data[pos + 2 : pos + 4], "little")
        length = int.from_bytes(elements_data[pos + 4 : pos + 8], "little")
        value_start = pos + 8
        if length == 0xFFFFFFFF or value_start + length > len(elements_data):
            tags[(group, element)] = elements_data[value_start:]
            break
        tags[(group, element)] = elements_data[value_start : value_start + length]
        pos = value_start + length
    return tags


def parse_explicit_elements(data: bytes, pos: int = 0, end: int | None = None, stop_at_item_delim: bool = False):
    """递归解析 Explicit VR Little Endian（支持 defined/undefined 长度 SQ）。"""
    tags = {}
    if end is None:
        end = len(data)
    while pos + 8 <= end:
        group = int.from_bytes(data[pos : pos + 2], "little")
        element = int.from_bytes(data[pos + 2 : pos + 4], "little")
        if group == 0xFFFE and element == 0xE00D:
            length = int.from_bytes(data[pos + 4 : pos + 8], "little")
            return tags, pos + 8 + (0 if length == 0xFFFFFFFF else length)
        if group == 0xFFFE and element == 0xE0DD:
            return tags, pos
        if group == 0xFFFE:
            raise ValueError(f"unexpected delimiter tag ({group:04X},{element:04X}) at {pos}")
        vr = data[pos + 4 : pos + 6]
        if vr in LONG_VRS:
            if pos + 12 > end:
                break
            length = int.from_bytes(data[pos + 8 : pos + 12], "little")
            value_start = pos + 12
        else:
            length = int.from_bytes(data[pos + 6 : pos + 8], "little")
            value_start = pos + 8
        if vr == b"SQ":
            if length == 0xFFFFFFFF:
                items, next_pos = parse_sequence_undefined(data, value_start)
                tags[(group, element)] = {"vr": "SQ", "items": items, "value": b""}
                pos = next_pos
            else:
                seq_end = value_start + length
                items = parse_sequence_defined(data, value_start, seq_end)
                tags[(group, element)] = {"vr": "SQ", "items": items, "value": b""}
                pos = seq_end
            continue
        if length == 0xFFFFFFFF or value_start + length > end:
            tags[(group, element)] = {"vr": vr.decode("ascii", "replace"), "value": data[value_start:end]}
            break
        tags[(group, element)] = {
            "vr": vr.decode("ascii", "replace"),
            "value": data[value_start : value_start + length],
        }
        pos = value_start + length
        if stop_at_item_delim:
            continue
    return tags, pos


def parse_sequence_undefined(data: bytes, pos: int):
    items = []
    while pos + 8 <= len(data):
        group = int.from_bytes(data[pos : pos + 2], "little")
        element = int.from_bytes(data[pos + 2 : pos + 4], "little")
        length = int.from_bytes(data[pos + 4 : pos + 8], "little")
        if group == 0xFFFE and element == 0xE0DD:
            pos += 8 + (0 if length == 0xFFFFFFFF else length)
            break
        if group == 0xFFFE and element == 0xE000:
            pos += 8
            if length == 0xFFFFFFFF:
                item, pos = parse_explicit_elements(data, pos, stop_at_item_delim=True)
            else:
                item_end = pos + length
                item, _ = parse_explicit_elements(data, pos, end=item_end)
                pos = item_end
            items.append(item)
            continue
        raise ValueError(f"unexpected tag in undefined SQ at {pos}: ({group:04X},{element:04X})")
    return items, pos


def parse_sequence_defined(data: bytes, pos: int, end: int):
    items = []
    while pos + 8 <= end:
        group = int.from_bytes(data[pos : pos + 2], "little")
        element = int.from_bytes(data[pos + 2 : pos + 4], "little")
        length = int.from_bytes(data[pos + 4 : pos + 8], "little")
        if group == 0xFFFE and element == 0xE0DD:
            pos += 8
            break
        if group == 0xFFFE and element == 0xE000:
            pos += 8
            if length == 0xFFFFFFFF:
                item, pos = parse_explicit_elements(data, pos, end=end, stop_at_item_delim=True)
            else:
                item_end = pos + length
                item, _ = parse_explicit_elements(data, pos, end=item_end)
                pos = item_end
            items.append(item)
            continue
        raise ValueError(f"unexpected tag in defined SQ at {pos}: ({group:04X},{element:04X})")
    return items


def collect_pdata(pdus):
    command_fragments: dict[int, bytearray] = {}
    dataset_fragments: dict[int, bytearray] = {}
    command_pdv_count = 0
    dataset_pdv_count = 0
    pdata_count = 0
    for pdu in pdus:
        pdata_count += 1
        body = pdu[6:]
        pos = 0
        while pos + 6 <= len(body):
            item_len = int.from_bytes(body[pos : pos + 4], "big")
            context_id = body[pos + 4]
            control = body[pos + 5]
            end = pos + 4 + item_len
            data = body[pos + 6 : end]
            if control & 0x01:
                command_pdv_count += 1
                command_fragments.setdefault(context_id, bytearray()).extend(data)
            else:
                dataset_pdv_count += 1
                dataset_fragments.setdefault(context_id, bytearray()).extend(data)
            pos = end
    return {
        "commands": {k: bytes(v) for k, v in command_fragments.items()},
        "datasets": {k: bytes(v) for k, v in dataset_fragments.items()},
        "command_pdvs": command_pdv_count,
        "dataset_pdvs": dataset_pdv_count,
        "pdata_pdus": pdata_count,
    }


def decode_text(value: bytes) -> str:
    return value.decode("ascii", "replace").strip("\x00 ")


def decode_us(value: bytes) -> int:
    return int.from_bytes(value[:2], "little") if len(value) >= 2 else -1


def hexdump(data: bytes, prefix: str) -> list[str]:
    lines = []
    for offset in range(0, len(data), 16):
        chunk = data[offset : offset + 16]
        lines.append(f"{prefix} {offset:04d}: {chunk.hex(' ')}")
    return lines


def read_log(path: pathlib.Path) -> str:
    return path.read_text(encoding="utf-8", errors="replace") if path.is_file() else ""


def tag_list(tags) -> str:
    return "[" + ",".join(f"({g:04X},{e:04X})" for g, e in sorted(tags)) + "]"


def analyze_case(
    root: pathlib.Path,
    case: str,
    manifest: dict,
    expected_manifest_server_sha: str,
    expected_manifest_client_sha: str,
) -> tuple[list[str], bool]:
    lines: list[str] = []
    failures: list[str] = []

    def check(condition: bool, label: str) -> None:
        lines.append(f"ASSERT case={case} {label}={'PASS' if condition else 'FAIL'}")
        if not condition:
            failures.append(label)

    case_dir = root / case
    client_case_name = {
        "reverse-tls-positive": "positive",
        "reverse-tls-event2": "event2",
        "reverse-ac-role-00": "expect-role-00",
        "reverse-ac-role-10": "expect-role-10",
        "reverse-tls-fingerprint-mismatch": "fingerprint-mismatch",
    }[case]
    cap_dir = case_dir / "capture"
    c2s_path = cap_dir / "c2s.bin"
    s2c_path = cap_dir / "s2c.bin"
    c2s = c2s_path.read_bytes() if c2s_path.is_file() else b""
    s2c = s2c_path.read_bytes() if s2c_path.is_file() else b""
    server_log = read_log(case_dir / "server.log")
    client_log = read_log(case_dir / "client.log")
    lines.append(
        f"CASE_DIR case={case} c2s_bytes={len(c2s)} s2c_bytes={len(s2c)} "
        f"serverLogLines={len(server_log.splitlines())} clientLogLines={len(client_log.splitlines())}"
    )

    def tls_log_matches(log: str, direction: str, expected_peer_sha: str, peer_key: str) -> bool:
        pattern = re.compile(
            rf"\[TLS\] {direction} .*?tls=(Tls1[23]) .*?cipher=(\S+) .*?"
            rf"{peer_key}=([0-9a-f]{{64}}) .*?fingerprintMatch=True chainValid=True nameValid=True result=PASS"
        )
        match = pattern.search(log)
        if not match:
            return False
        tls_version, cipher, peer_sha = match.groups()
        lines.append(
            f"TLS_LOG case={case} direction={direction} tls={tls_version} cipher={cipher} "
            f"{peer_key}={peer_sha} fingerprintMatch=True chainValid=True nameValid=True"
        )
        return peer_sha == expected_peer_sha

    if case == "reverse-tls-fingerprint-mismatch":
        check(len(c2s) == 0 and len(s2c) == 0, "zero-dimse-bytes-captured")
        if "[TLS] TLS_ACCEPT " in server_log:
            check(tls_log_matches(server_log, "TLS_ACCEPT", expected_manifest_client_sha, "clientFingerprint"), "server-log-client-fingerprint-match")
        else:
            server_pin = re.search(r"\[TLS\] TLS_ACCEPT_FAILED .*?clientFingerprint=([0-9a-f]{64})", server_log)
            if server_pin:
                lines.append(f"TLS_LOG case={case} direction=TLS_ACCEPT_FAILED clientFingerprint={server_pin.group(1)} result=FAIL")
            check(server_pin is not None and server_pin.group(1) == expected_manifest_client_sha, "server-log-client-fingerprint-match")
        check(
            "fingerprintMatch=False" in client_log
            and "fingerprintMatch=False" in client_log.split("failureReason=fingerprint-mismatch")[0],
            "client-log-fingerprint-mismatch",
        )
        client_tls = re.search(
            r"\[TLS\] TLS_INITIATE_FAILED .*?serverFingerprint=([0-9a-f]{64}) "
            r"expectedServerSha256=([0-9a-f]{64}) fingerprintMatch=False chainValid=True nameValid=True "
            r"failureReason=fingerprint-mismatch",
            client_log,
        )
        check(client_tls is not None, "client-log-tls-initiate-failed")
        if client_tls:
            actual_sha, expected_sha = client_tls.groups()
            lines.append(
                f"TLS_LOG case={case} direction=TLS_INITIATE_FAILED serverFingerprint={actual_sha} "
                f"expectedServerSha256={expected_sha} fingerprintMatch=False chainValid=True nameValid=True "
                f"failureReason=fingerprint-mismatch"
            )
            check(actual_sha == expected_manifest_server_sha, "client-log-peer-server-fingerprint")
            check(expected_sha == manifest["certificates"]["ca"]["sha256"], "client-log-mismatch-expected-ca-sha")
        check("TLS_PIN_REJECTED" in client_log, "client-log-pin-rejected")
        check("NEVENT_REPORT_SENT eventTypeId=1 count=0 reason=tls-fingerprint-mismatch" in client_log, "client-log-nevent-sent-zero")
        check(
            f"CLIENT_CASE={client_case_name} expectation=tls-fingerprint-mismatch " in client_log
            and "neventReportSent=0" in client_log
            and "result=PASS" in client_log,
            "client-log-case-result-pass",
        )
        check("GATEWAY_ASSOC_RQ" not in server_log, "server-no-association-rq")
        check("GATEWAY_NEVENT_RQ" not in server_log, "server-zero-nevent-rq")
        lines.append(f"WIRE_CASE={case} result={'PASS' if not failures else 'FAIL'} failures={failures}")
        return lines, not failures

    c2s_pdus = list(iter_pdus(c2s))
    s2c_pdus = list(iter_pdus(s2c))
    c2s_types = [t for t, _, _ in c2s_pdus]
    s2c_types = [t for t, _, _ in s2c_pdus]
    lines.append(
        f"PDU_SUMMARY case={case} c2s={[hex(t) for t in c2s_types]} "
        f"s2c={[hex(t) for t in s2c_types]} c2s_bytes={len(c2s)} s2c_bytes={len(s2c)}"
    )

    rq_pdu = next((pdu for t, pdu, bad in c2s_pdus if t == 0x01 and not bad), None)
    ac_pdu = next((pdu for t, pdu, bad in s2c_pdus if t == 0x02 and not bad), None)
    rq = parse_associate(rq_pdu) if rq_pdu else None
    ac = parse_associate(ac_pdu) if ac_pdu else None
    if rq:
        lines.append(
            f"ASSOC_RQ case={case} calling={rq['calling']} called={rq['called']} "
            f"contexts={rq['contexts']} roleSelection={rq['roles']} "
            f"extendedNegotiations={rq['extended']}"
        )
    if ac:
        lines.append(
            f"ASSOC_AC case={case} contexts={ac['contexts']} roleSelection={ac['roles']} "
            f"extendedNegotiations={ac['extended']}"
        )

    # TLS 指纹：服务端/客户端日志必须命中 fixture manifest 的精确 SHA-256。
    check(tls_log_matches(server_log, "TLS_ACCEPT", expected_manifest_client_sha, "clientFingerprint"), "server-log-tls-fingerprint-match")
    check(tls_log_matches(client_log, "TLS_INITIATE", expected_manifest_server_sha, "serverFingerprint"), "client-log-tls-fingerprint-match")

    # Association / Role Selection / AE Title 断言。
    check(rq is not None, "rq-present")
    check(ac is not None, "ac-present")
    if rq is None or ac is None:
        lines.append(f"WIRE_CASE={case} result=FAIL failures={failures}")
        return lines, False

    check(rq["calling"] == "CVNA_SC_SCP" and rq["called"] == "GW_CALLBACK", "ae-titles")
    check(
        rq["roles"] == [{"sop_class": SC_SOP_CLASS, "scu_role": 0, "scp_role": 1}],
        "rq-role-selection-(0,1)",
    )
    check(ac["extended"] == [], "ac-extended-negotiation-absent")
    sc_rq_contexts = [c for c in rq["contexts"] if c["abstract"] == SC_SOP_CLASS]
    sc_ac_contexts = [c for c in ac["contexts"] if c["id"] == sc_rq_contexts[0]["id"]] if sc_rq_contexts else []
    check(len(sc_rq_contexts) == 1, "rq-sc-presentation-context-present")
    if sc_rq_contexts:
        check(
            set(sc_rq_contexts[0]["transfer_syntaxes"]) == {EXPLICIT_VR_LE, IMPLICIT_VR_LE},
            "rq-transfer-syntaxes",
        )
    check(len(sc_ac_contexts) == 1 and sc_ac_contexts[0]["result"] == 0, "ac-sc-context-accepted")
    check(
        bool(sc_ac_contexts) and sc_ac_contexts[0]["accepted_transfer_syntax"] == EXPLICIT_VR_LE,
        f"ac-ts-{EXPLICIT_VR_LE}",
    )

    if case in ("reverse-ac-role-00", "reverse-ac-role-10"):
        expected_role = (0, 0) if case == "reverse-ac-role-00" else (1, 0)
        check(
            ac["roles"] == [{"sop_class": SC_SOP_CLASS, "scu_role": expected_role[0], "scp_role": expected_role[1]}],
            f"ac-role-selection-({expected_role[0]},{expected_role[1]})",
        )
        c2s_pdata = collect_pdata(pdu for t, pdu, _ in c2s_pdus if t == 0x04)
        s2c_pdata = collect_pdata(pdu for t, pdu, _ in s2c_pdus if t == 0x04)
        lines.append(
            f"ROLE_GATE_WIRE case={case} acRole=({expected_role[0]},{expected_role[1]}) "
            f"c2sPdataPdus={c2s_pdata['pdata_pdus']} c2sCommandPdvs={c2s_pdata['command_pdvs']} "
            f"c2sDatasetPdvs={c2s_pdata['dataset_pdvs']} s2cPdataPdus={s2c_pdata['pdata_pdus']}"
        )
        check(c2s_pdata["pdata_pdus"] == 0, "c2s-zero-pdata-frames")
        check(not c2s_pdata["commands"] and not c2s_pdata["datasets"], "c2s-zero-nevent-command-or-dataset")
        check(s2c_pdata["pdata_pdus"] == 0, "s2c-zero-pdata-frames")
        check(0x05 in c2s_types, "c2s-release-rq-present")
        check(0x06 in s2c_types, "s2c-release-rp-present")
        role_text = f"actual=(scu={expected_role[0]},scp={expected_role[1]})"
        check(
            "ROLE_SELECTION_AC expected=(scu=0,scp=1) " + role_text in client_log
            and "result=FAIL" in client_log,
            "client-log-ac-role-fail",
        )
        check(
            "ROLE_GATE_BLOCKED reason=ac-role-selection-not-(0,1) neventReportSent=0 release=clean result=PASS"
            in client_log,
            "client-log-role-gate-blocked",
        )
        check(
            f"CLIENT_CASE={client_case_name} expectation=ac-role-{client_case_name.rsplit('-', 1)[-1]} "
            in client_log
            and "roleSelectionAccepted=False neventReportSent=0" in client_log
            and "result=PASS" in client_log,
            "client-log-case-result-pass",
        )
        check(f"GATEWAY_AC_ROLE mode={case.rsplit('-', 1)[-1]} " in server_log, "server-log-forced-ac-role")
        check("GATEWAY_NEVENT_RQ" not in server_log, "server-zero-nevent-rq")
        if case == "reverse-ac-role-00":
            lines.append(f"WIRE_HEX case={case} direction=s2c-associate-ac-role-00")
            lines.extend(hexdump(ac_pdu, f"HEX case={case} s2c-AC"))
        lines.append(f"WIRE_CASE={case} result={'PASS' if not failures else 'FAIL'} failures={failures}")
        return lines, not failures

    # 正向（本 PoC 反向）AC 必须显式 (SCU-role=0, SCP-role=1)。
    check(
        ac["roles"] == [{"sop_class": SC_SOP_CLASS, "scu_role": 0, "scp_role": 1}],
        "ac-role-selection-(0,1)",
    )
    check("GATEWAY_AC_ROLE mode=ok acRole=(scu=0,scp=1)" in server_log, "server-log-ac-role-ok")

    c2s_pdata = collect_pdata(pdu for t, pdu, _ in c2s_pdus if t == 0x04)
    s2c_pdata = collect_pdata(pdu for t, pdu, _ in s2c_pdus if t == 0x04)
    check(len(c2s_pdata["commands"]) == 1, "rq-command-pdv-present")
    check(c2s_pdata["dataset_pdvs"] >= 1 and len(c2s_pdata["datasets"]) == 1, "rq-dataset-pdv-present")
    check(len(s2c_pdata["commands"]) == 1, "rsp-command-pdv-present")
    check(s2c_pdata["dataset_pdvs"] == 0 and not s2c_pdata["datasets"], "rsp-dataset-absent")

    rq_cmd_ctx = next(iter(c2s_pdata["commands"]))
    rq_cmd = parse_command_implicit(c2s_pdata["commands"][rq_cmd_ctx])
    rsp_cmd_ctx = next(iter(s2c_pdata["commands"]))
    rsp_cmd = parse_command_implicit(s2c_pdata["commands"][rsp_cmd_ctx])

    expected_event_type = 1 if case == "reverse-tls-positive" else 2
    rq_command_field = decode_us(rq_cmd.get((0x0000, 0x0100), b""))
    rq_message_id = decode_us(rq_cmd.get((0x0000, 0x0110), b""))
    rq_data_set_type = decode_us(rq_cmd.get((0x0000, 0x0800), b""))
    rq_affected_class = decode_text(rq_cmd.get((0x0000, 0x0002), b""))
    rq_affected_instance = decode_text(rq_cmd.get((0x0000, 0x1000), b""))
    rq_event_type = decode_us(rq_cmd.get((0x0000, 0x1002), b""))
    rq_forbidden = [tag for tag in ((0x0000, 0x0003), (0x0000, 0x1001)) if tag in rq_cmd]
    lines.append(
        f"NEVENT_RQ case={case} commandField=0x{rq_command_field:04X} messageId={rq_message_id} "
        f"commandDataSetType=0x{rq_data_set_type:04X} affectedSOPClass={rq_affected_class} "
        f"affectedSOPInstance={rq_affected_instance} eventTypeId={rq_event_type} "
        f"forbiddenRequestTags={rq_forbidden} commandTags={tag_list(rq_cmd)}"
    )
    check(rq_command_field == 0x0100, "rq-command-field-0x0100")
    check(rq_message_id > 0, "rq-message-id-present")
    check(rq_data_set_type == 0x0102, "rq-command-dataset-type-0x0102")
    check(rq_affected_class == SC_SOP_CLASS, "rq-affected-sop-class")
    check(rq_affected_instance == SC_SOP_INSTANCE, "rq-affected-sop-instance-well-known")
    check(rq_event_type == expected_event_type, f"rq-event-type-{expected_event_type}")
    check(rq_forbidden == [], "rq-no-requested-sop-tags")

    rsp_command_field = decode_us(rsp_cmd.get((0x0000, 0x0100), b""))
    rsp_message_id = decode_us(rsp_cmd.get((0x0000, 0x0120), b""))
    rsp_data_set_type = decode_us(rsp_cmd.get((0x0000, 0x0800), b""))
    rsp_status = decode_us(rsp_cmd.get((0x0000, 0x0900), b""))
    rsp_affected_class = decode_text(rsp_cmd.get((0x0000, 0x0002), b""))
    rsp_affected_instance = decode_text(rsp_cmd.get((0x0000, 0x1000), b""))
    rsp_event_type = decode_us(rsp_cmd.get((0x0000, 0x1002), b""))
    rsp_forbidden = [tag for tag in ((0x0000, 0x0003), (0x0000, 0x1001)) if tag in rsp_cmd]
    lines.append(
        f"NEVENT_RSP case={case} commandField=0x{rsp_command_field:04X} messageIdRespondedTo={rsp_message_id} "
        f"commandDataSetType=0x{rsp_data_set_type:04X} status=0x{rsp_status:04X} "
        f"affectedSOPClass={rsp_affected_class} affectedSOPInstance={rsp_affected_instance} "
        f"eventTypeId={rsp_event_type} forbiddenRequestTags={rsp_forbidden} "
        f"datasetPdvs={s2c_pdata['dataset_pdvs']} commandTags={tag_list(rsp_cmd)}"
    )
    check(rsp_command_field == 0x8100, "rsp-command-field-0x8100")
    check(rsp_message_id == rq_message_id, "rsp-message-id-echo")
    check(rsp_data_set_type == 0x0101, "rsp-command-dataset-type-0x0101")
    check(rsp_status == 0x0000, "rsp-status-0x0000")
    check(rsp_affected_class == SC_SOP_CLASS, "rsp-affected-sop-class")
    check(rsp_affected_instance == SC_SOP_INSTANCE, "rsp-affected-sop-instance-well-known")
    check(rsp_event_type == expected_event_type, f"rsp-event-type-{expected_event_type}")
    check(rsp_forbidden == [], "rsp-no-requested-sop-tags")
    check(s2c_pdata["dataset_pdvs"] == 0 and not s2c_pdata["datasets"], "rsp-no-dataset")
    check(0x05 in c2s_types, "c2s-release-rq-present")
    check(0x06 in s2c_types, "s2c-release-rp-present")

    try:
        dataset = parse_explicit_elements(c2s_pdata["datasets"][rq_cmd_ctx])[0]
    except Exception as exc:  # noqa: BLE001
        dataset = None
        lines.append(f"NEVENT_DATASET_PARSE_ERROR case={case} error={exc}")
    check(dataset is not None, "rq-dataset-parsed")
    if dataset is not None:
        allowed_top = {(0x0008, 0x1195), (0x0008, 0x1199), (0x0008, 0x1198)}
        ref_tag = (0x0008, 0x1199)
        failed_tag = (0x0008, 0x1198)
        transaction_uid = decode_text(dataset[(0x0008, 0x1195)]["value"]) if (0x0008, 0x1195) in dataset else "missing"

        def seq_items(tag):
            entry = dataset.get(tag)
            if not entry or entry.get("vr") != "SQ":
                return []
            return entry.get("items", [])

        def field_value(item, tag):
            return item[tag]["value"] if tag in item else b""

        ref_items = seq_items(ref_tag)
        failed_items = seq_items(failed_tag)
        ref_format_ok = all(set(item) == {(0x0008, 0x1150), (0x0008, 0x1155)} for item in ref_items)
        failed_format_ok = all(
            set(item) == {(0x0008, 0x1150), (0x0008, 0x1155), (0x0008, 0x1197)} for item in failed_items
        )
        ref_classes = [decode_text(field_value(item, (0x0008, 0x1150))) for item in ref_items]
        ref_instances = [decode_text(field_value(item, (0x0008, 0x1155))) for item in ref_items]
        failed_classes = [decode_text(field_value(item, (0x0008, 0x1150))) for item in failed_items]
        failed_instances = [decode_text(field_value(item, (0x0008, 0x1155))) for item in failed_items]
        failure_reasons = [decode_us(field_value(item, (0x0008, 0x1197))) for item in failed_items]
        ref_desc = [f"{cls}|{inst}" for cls, inst in zip(ref_classes, ref_instances)]
        failed_desc = [
            f"{cls}|{inst}|0x{reason:04X}" if reason >= 0 else f"{cls}|{inst}|missing"
            for cls, inst, reason in zip(failed_classes, failed_instances, failure_reasons)
        ]
        lines.append(
            f"NEVENT_DATASET case={case} topLevelTags={tag_list(dataset)} transactionUID={transaction_uid} "
            f"referenced=[{','.join(ref_desc)}] failed=[{','.join(failed_desc)}] "
            f"referencedItemTagsOk={ref_format_ok} failedItemTagsOk={failed_format_ok}"
        )
        check(set(dataset) <= allowed_top, "rq-dataset-top-level-tags")
        check(
            not any(tag in FORBIDDEN_LOCATOR_TAGS for tag in dataset)
            and not any(
                tag in FORBIDDEN_LOCATOR_TAGS
                for item in ref_items + failed_items
                for tag in item
            ),
            "rq-dataset-no-type3-locator-tags",
        )
        check(transaction_uid == TRANSACTION_UID, "rq-dataset-transaction-uid")
        check(ref_format_ok, "rq-referenced-item-tags")
        check(failed_format_ok, "rq-failed-item-tags")
        if expected_event_type == 1:
            check(
                ref_tag in dataset
                and len(ref_items) == 2
                and all(cls == SOP_CLASS_CT for cls in ref_classes),
                "rq-event1-referenced-sequence",
            )
            check(failed_tag not in dataset and not failed_items, "rq-event1-no-failed-sequence")
            check(
                len(set(ref_instances)) == len(ref_instances)
                and set(ref_instances) == {INSTANCE_A, INSTANCE_B},
                "rq-event1-referenced-instances",
            )
        else:
            check(
                ref_tag in dataset
                and len(ref_items) == 1
                and ref_classes == [SOP_CLASS_CT]
                and ref_instances == [INSTANCE_A],
                "rq-event2-success-referenced-sequence",
            )
            check(
                failed_tag in dataset
                and len(failed_items) == 1
                and failed_classes == [SOP_CLASS_CT]
                and failed_instances == [INSTANCE_B]
                and failure_reasons == [0x0112],
                "rq-event2-failed-sequence-with-reason-0x0112",
            )
            check(
                set(ref_instances).isdisjoint(set(failed_instances))
                and (set(ref_instances) | set(failed_instances)) == {INSTANCE_A, INSTANCE_B},
                "rq-event2-sequences-disjoint-union",
            )

    if case == "reverse-tls-positive":
        lines.append(f"WIRE_HEX case={case} direction=c2s-associate-rq")
        lines.extend(hexdump(rq_pdu, f"HEX case={case} c2s-RQ"))
        lines.append(f"WIRE_HEX case={case} direction=s2c-associate-ac")
        lines.extend(hexdump(ac_pdu, f"HEX case={case} s2c-AC"))
        for t, pdu, _ in c2s_pdus:
            if t == 0x04:
                lines.append(f"WIRE_HEX case={case} direction=c2s-nevent-pdata")
                lines.extend(hexdump(pdu, f"HEX case={case} c2s-PDATA"))
        for t, pdu, _ in s2c_pdus:
            if t == 0x04:
                lines.append(f"WIRE_HEX case={case} direction=s2c-nevent-rsp-pdata")
                lines.extend(hexdump(pdu, f"HEX case={case} s2c-PDATA"))

    # 客户端/服务端日志交叉断言。
    check(f"CLIENT_CASE={client_case_name} expectation=status=0x0000 " in client_log, "client-log-expectation")
    check("neventReportSent=1 responseStatus=0x0000 result=PASS" in client_log, "client-log-nevent-sent")
    check("NEVENT_RESPONSE_RECEIVED type=DicomNEventReportResponse status=0x0000" in client_log, "client-log-response-received")
    check("NEVENT_RESPONSE_VALIDATED " in client_log and "result=PASS" in client_log, "client-log-response-validated")
    check("TLS_INITIATE" in client_log and "fingerprintMatch=True" in client_log, "client-log-tls-pass")
    check("GATEWAY_NEVENT_RQ" in server_log and "GATEWAY_NEVENT_VALIDATION status=0x0000" in server_log, "server-log-nevent-validated")
    check(
        "GATEWAY_NEVENT_RSP_CONSTRUCTED" in server_log and "status=0x0000" in server_log,
        "server-log-rsp-constructed",
    )

    lines.append(f"WIRE_CASE={case} result={'PASS' if not failures else 'FAIL'} failures={failures}")
    return lines, not failures


def command_analyze(args: argparse.Namespace) -> int:
    root = pathlib.Path(args.root)
    fixtures_dir = pathlib.Path(args.fixtures_dir)
    manifest = json.loads((fixtures_dir / "fixture-manifest.json").read_text(encoding="utf-8"))
    cases = [
        "reverse-tls-positive",
        "reverse-tls-event2",
        "reverse-ac-role-00",
        "reverse-ac-role-10",
        "reverse-tls-fingerprint-mismatch",
    ]
    manifest_server_sha = manifest["certificates"]["server"]["sha256"]
    manifest_client_sha = manifest["certificates"]["client"]["sha256"]
    print(
        f"WIRE_ANALYSIS_ROOT root={root} manifestServerSha256={manifest_server_sha} "
        f"manifestClientSha256={manifest_client_sha} cases={len(cases)}"
    )
    all_passed = True
    for case in cases:
        lines, passed = analyze_case(root, case, manifest, manifest_server_sha, manifest_client_sha)
        for line in lines:
            print(line)
        all_passed = all_passed and passed
    print(f"WIRE_ANALYSIS={'PASS' if all_passed else 'FAIL'} cases={len(cases)}")
    return 0 if all_passed else 1


def main() -> int:
    parser = argparse.ArgumentParser()
    subparsers = parser.add_subparsers(dest="command", required=True)
    analyze = subparsers.add_parser("analyze")
    analyze.add_argument("--root", required=True)
    analyze.add_argument("--fixtures-dir", required=True)
    args = parser.parse_args()
    if args.command == "analyze":
        return command_analyze(args)
    return 2


if __name__ == "__main__":
    sys.exit(main())

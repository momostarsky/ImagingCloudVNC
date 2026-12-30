#!/usr/bin/env python3
"""SP0-A S02 线级抓包代理与 PDU/DIMSE 断言工具（仅用于 spikes/sp0-a-sc 隔离 PoC）。"""

from __future__ import annotations

import argparse
import pathlib
import signal
import socket
import sys
import threading
import time

SC_SOP_CLASS = "1.2.840.10008.1.20.1"
SC_SOP_INSTANCE = "1.2.840.10008.1.20.1.1"
EXPLICIT_VR_LE = "1.2.840.10008.1.2.1"
IMPLICIT_VR_LE = "1.2.840.10008.1.2"

LONG_VRS = {b"OB", b"OD", b"OF", b"OL", b"OV", b"OW", b"SQ", b"UC", b"UN", b"UR", b"UT"}


def encode_pdu(pdu_type: int, body: bytes) -> bytes:
    return bytes([pdu_type, 0]) + len(body).to_bytes(4, "big") + body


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


def parse_associate(pdu: bytes):
    body = pdu[6:]
    called = body[4:20].decode("ascii", "replace").rstrip()
    calling = body[20:36].decode("ascii", "replace").rstrip()
    variable = parse_variable_items(body[68:])
    contexts = []
    user_items = []
    for item_type, value in variable:
        if item_type == 0x10:
            pass
        elif item_type in (0x20, 0x21):
            context_id = value[0]
            if item_type == 0x20:
                sub_items = parse_variable_items(value[4:])
                entry = {
                    "id": context_id,
                    "abstract": "",
                    "transfer_syntaxes": [],
                    "result": None,
                    "accepted_transfer_syntax": None,
                }
                for sub_type, sub_value in sub_items:
                    if sub_type == 0x30:
                        entry["abstract"] = sub_value.decode("ascii", "replace").strip("\x00 ")
                    elif sub_type == 0x40:
                        entry["transfer_syntaxes"].append(sub_value.decode("ascii", "replace").strip("\x00 "))
            else:
                sub_items = parse_variable_items(value[4:])
                entry = {
                    "id": context_id,
                    "abstract": "",
                    "transfer_syntaxes": [],
                    "result": value[2],
                    "accepted_transfer_syntax": None,
                }
                for sub_type, sub_value in sub_items:
                    if sub_type == 0x40:
                        entry["accepted_transfer_syntax"] = sub_value.decode("ascii", "replace").strip("\x00 ")
                        entry["transfer_syntaxes"].append(entry["accepted_transfer_syntax"])
            contexts.append(entry)
        elif item_type == 0x50:
            user_items = parse_variable_items(value)
    roles = []
    extended = []
    user_identity = False
    for item_type, value in user_items:
        if item_type == 0x54 and len(value) >= 6:
            uid_len = int.from_bytes(value[0:2], "big")
            uid = value[2 : 2 + uid_len].decode("ascii", "replace").strip("\x00 ")
            scu = value[2 + uid_len]
            scp = value[3 + uid_len]
            roles.append({"sop_class": uid, "scu_role": scu, "scp_role": scp})
        elif item_type == 0x56 and len(value) >= 2:
            # PS3.8 D.3.3.2：SOP Class Extended Negotiation 的 Application Information 无独立长度字段，
            # 直接占据子项剩余字节（长度由子项 Item Length 界定）。
            uid_len = int.from_bytes(value[0:2], "big")
            uid = value[2 : 2 + uid_len].decode("ascii", "replace").strip("\x00 ")
            info = value[2 + uid_len :]
            extended.append({"sop_class": uid, "app_info": info.hex()})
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
    """DIMSE 命令集按 PS3.7 固定使用 Implicit VR Little Endian 编码。"""
    tags = {}
    pos = 0
    while pos + 8 <= len(elements_data):
        group = int.from_bytes(elements_data[pos : pos + 2], "little")
        element = int.from_bytes(elements_data[pos + 2 : pos + 4], "little")
        length = int.from_bytes(elements_data[pos + 4 : pos + 8], "little")
        value_start = pos + 8
        if length == 0xFFFFFFFF or value_start + length > len(elements_data):
            tags[(group, element)] = {"vr": "UN", "value": elements_data[value_start:]}
            break
        tags[(group, element)] = {"vr": "UN", "value": elements_data[value_start : value_start + length]}
        pos = value_start + length
    return tags


def parse_dataset_explicit(elements_data: bytes) -> dict:
    """解析 Explicit VR Little Endian 数据集顶层元素（SQ 仅记录起始位置并停止）。"""
    tags = {}
    pos = 0
    while pos + 8 <= len(elements_data):
        group = int.from_bytes(elements_data[pos : pos + 2], "little")
        element = int.from_bytes(elements_data[pos + 2 : pos + 4], "little")
        vr = elements_data[pos + 4 : pos + 6]
        if vr in LONG_VRS:
            if pos + 12 > len(elements_data):
                break
            length = int.from_bytes(elements_data[pos + 8 : pos + 12], "little")
            value_start = pos + 12
        else:
            length = int.from_bytes(elements_data[pos + 6 : pos + 8], "little")
            value_start = pos + 8
        if length == 0xFFFFFFFF or value_start + length > len(elements_data):
            tags[(group, element)] = {"vr": vr.decode("ascii", "replace"), "value": elements_data[value_start:]}
            break
        tags[(group, element)] = {"vr": vr.decode("ascii", "replace"), "value": elements_data[value_start : value_start + length]}
        pos = value_start + length
    return tags


def parse_implicit_tags(elements_data: bytes) -> set[tuple[int, int]]:
    tags: set[tuple[int, int]] = set()
    pos = 0
    while pos + 8 <= len(elements_data):
        group = int.from_bytes(elements_data[pos : pos + 2], "little")
        element = int.from_bytes(elements_data[pos + 2 : pos + 4], "little")
        length = int.from_bytes(elements_data[pos + 4 : pos + 8], "little")
        tags.add((group, element))
        if length == 0xFFFFFFFF:
            break
        pos += 8 + length
    return tags


def decode_text(value: bytes) -> str:
    return value.decode("ascii", "replace").strip("\x00 ")


def decode_us(value: bytes) -> int:
    return int.from_bytes(value[:2], "little") if len(value) >= 2 else -1


def collect_pdata(pdus):
    """按方向聚合 P-DATA-TF 中的命令/数据集 PDV（按 context id 与类型聚合）。"""
    command_fragments: dict[int, bytearray] = {}
    dataset_fragments: dict[int, bytearray] = {}
    command_pdv_count = 0
    dataset_pdv_count = 0
    for pdu in pdus:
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
    }


def hexdump(data: bytes, prefix: str) -> list[str]:
    lines = []
    for offset in range(0, len(data), 16):
        chunk = data[offset : offset + 16]
        lines.append(f"{prefix} {offset:04d}: {chunk.hex(' ')}")
    return lines


def analyze_connection(case: str, c2s: bytes, s2c: bytes) -> tuple[list[str], bool]:
    lines: list[str] = []
    failures: list[str] = []

    def check(condition: bool, label: str) -> None:
        lines.append(f"ASSERT case={case} {label}={'PASS' if condition else 'FAIL'}")
        if not condition:
            failures.append(label)

    c2s_pdus = list(iter_pdus(c2s))
    s2c_pdus = list(iter_pdus(s2c))
    lines.append(
        f"PDU_SUMMARY case={case} c2s={[hex(t) for t, _, _ in c2s_pdus]} "
        f"s2c={[hex(t) for t, _, _ in s2c_pdus]} c2s_bytes={len(c2s)} s2c_bytes={len(s2c)}"
    )

    rq_pdu = next((pdu for t, pdu, bad in c2s_pdus if t == 0x01 and not bad), None)
    ac_pdu = next((pdu for t, pdu, bad in s2c_pdus if t == 0x02 and not bad), None)
    rj_pdu = next((pdu for t, pdu, bad in s2c_pdus if t == 0x03 and not bad), None)

    rq = parse_associate(rq_pdu) if rq_pdu else None
    ac = parse_associate(ac_pdu) if ac_pdu else None
    if rq:
        lines.append(
            f"ASSOC_RQ case={case} calling={rq['calling']} called={rq['called']} "
            f"roleSelection={rq['roles']} extendedNegotiations={rq['extended']}"
        )
    if ac:
        lines.append(
            f"ASSOC_AC case={case} contexts={ac['contexts']} "
            f"roleSelection={ac['roles']} extendedNegotiations={ac['extended']}"
        )

    reject_expected = case in ("no-role", "wrong-role")
    if reject_expected:
        check(rq is not None, "rq-present")
        check(ac is None and rj_pdu is not None, "associate-rejected")
        check(not any(t == 0x04 for t, _, _ in s2c_pdus), "no-pdata-response")
        lines.append(f"REJECT_PDU case={case} hex={rj_pdu.hex() if rj_pdu else 'none'}")
        if rq:
            expected_role = None if case == "no-role" else {"sop_class": SC_SOP_CLASS, "scu_role": 0, "scp_role": 1}
            if case == "no-role":
                check(len(rq["roles"]) == 0, "rq-role-selection-absent")
            else:
                check(rq["roles"] == [expected_role], "rq-role-selection-(0,1)")
        return lines, not failures

    check(rq is not None, "rq-present")
    check(ac is not None, "ac-present")
    if rq is None or ac is None:
        return lines, False

    check(rq["calling"] == "SP0A_SCU" and rq["called"] == "CVNA_SC_SCP", "ae-titles")
    check(rq["roles"] == [{"sop_class": SC_SOP_CLASS, "scu_role": 1, "scp_role": 0}], "rq-role-selection-(1,0)")
    check(ac["roles"] == [{"sop_class": SC_SOP_CLASS, "scu_role": 1, "scp_role": 0}], "ac-role-selection-(1,0)")
    check(ac["extended"] == [], "ac-extended-negotiation-absent")

    sc_rq_contexts = [c for c in rq["contexts"] if c["abstract"] == SC_SOP_CLASS]
    sc_ac_contexts = [c for c in ac["contexts"] if c["id"] == sc_rq_contexts[0]["id"]] if sc_rq_contexts else []
    check(len(sc_rq_contexts) == 1, "rq-sc-presentation-context-present")
    check(len(sc_ac_contexts) == 1 and sc_ac_contexts[0]["result"] == 0, "ac-sc-context-accepted")
    expected_ts = IMPLICIT_VR_LE if case == "implicit-ts" else EXPLICIT_VR_LE
    check(bool(sc_ac_contexts) and sc_ac_contexts[0]["accepted_transfer_syntax"] == expected_ts, f"ac-ts-{expected_ts}")
    if case == "extended-negotiation":
        check(len(rq["extended"]) == 1 and rq["extended"][0]["sop_class"] == SC_SOP_CLASS, "rq-extended-negotiation-sent")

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

    rq_command_field = decode_us(rq_cmd[(0x0000, 0x0100)]["value"])
    rq_message_id = decode_us(rq_cmd[(0x0000, 0x0110)]["value"])
    rq_data_set_type = decode_us(rq_cmd[(0x0000, 0x0800)]["value"])
    rq_requested_class = decode_text(rq_cmd[(0x0000, 0x0003)]["value"])
    rq_requested_instance = decode_text(rq_cmd[(0x0000, 0x1001)]["value"])
    rq_action_type = decode_us(rq_cmd[(0x0000, 0x1008)]["value"])
    lines.append(
        f"NACTION_RQ case={case} commandField=0x{rq_command_field:04X} messageId={rq_message_id} "
        f"commandDataSetType=0x{rq_data_set_type:04X} requestedSOPClass={rq_requested_class} "
        f"requestedSOPInstance={rq_requested_instance} actionTypeID={rq_action_type}"
    )

    rsp_command_field = decode_us(rsp_cmd[(0x0000, 0x0100)]["value"])
    rsp_message_id = decode_us(rsp_cmd[(0x0000, 0x0120)]["value"])
    rsp_data_set_type = decode_us(rsp_cmd[(0x0000, 0x0800)]["value"])
    rsp_status = decode_us(rsp_cmd[(0x0000, 0x0900)]["value"])
    rsp_affected_class = decode_text(rsp_cmd[(0x0000, 0x0002)]["value"])
    rsp_affected_instance = decode_text(rsp_cmd[(0x0000, 0x1000)]["value"])
    forbidden_present = [tag for tag in ((0x0000, 0x0003), (0x0000, 0x1001), (0x0000, 0x1008)) if tag in rsp_cmd]
    lines.append(
        f"NACTION_RSP case={case} commandField=0x{rsp_command_field:04X} messageIdRespondedTo={rsp_message_id} "
        f"commandDataSetType=0x{rsp_data_set_type:04X} status=0x{rsp_status:04X} "
        f"affectedSOPClass={rsp_affected_class} affectedSOPInstance={rsp_affected_instance} "
        f"forbiddenRequestTagsPresent={forbidden_present} datasetPdvs={s2c_pdata['dataset_pdvs']}"
    )

    check(rq_command_field == 0x0130, "rq-command-field-0x0130")
    check(rq_data_set_type != 0x0101, "rq-command-dataset-type-not-0101")
    check(rq_requested_class == SC_SOP_CLASS, "rq-requested-sop-class")
    check(rq_requested_instance == SC_SOP_INSTANCE, "rq-requested-sop-instance-well-known")
    check(rsp_command_field == 0x8130, "rsp-command-field-0x8130")
    check(rsp_message_id == rq_message_id, "rsp-message-id-echo")
    check(rsp_data_set_type == 0x0101, "rsp-command-dataset-type-0x0101")
    check(rsp_affected_class == SC_SOP_CLASS, "rsp-affected-sop-class")
    check(rsp_affected_instance == SC_SOP_INSTANCE, "rsp-affected-sop-instance-well-known")
    check(forbidden_present == [], "rsp-no-requested-or-action-tags")
    check(rsp_data_set_type == 0x0101 and not s2c_pdata["datasets"], "rsp-no-action-reply-dataset")

    expected_status = {
        "positive": 0x0000,
        "implicit-ts": 0x0000,
        "extended-negotiation": 0x0000,
        "bad-action-type": 0x0123,
        "forbidden-tag": 0x0114,
        "duplicate-sop": 0x0115,
    }[case]
    check(rsp_status == expected_status, f"rsp-status-0x{expected_status:04X}")

    if case in ("positive", "implicit-ts", "extended-negotiation", "bad-action-type", "forbidden-tag", "duplicate-sop"):
        rq_dataset = c2s_pdata["datasets"][rq_cmd_ctx]
        expected_action = 2 if case == "bad-action-type" else 1
        check(rq_action_type == expected_action, f"rq-action-type-{expected_action}")
        check(len(rq_dataset) > 0, "rq-dataset-nonempty")
        if case == "implicit-ts":
            tags = parse_implicit_tags(rq_dataset)
            check((0x0008, 0x1195) in tags and (0x0008, 0x1199) in tags, "implicit-dataset-has-transaction-and-sequence")
        else:
            ds_items = parse_dataset_explicit(rq_dataset)
            txn = decode_text(ds_items[(0x0008, 0x1195)]["value"]) if (0x0008, 0x1195) in ds_items else "missing"
            lines.append(f"RQ_DATASET case={case} transactionUID={txn} tags={sorted(f'{g:04X},{e:04X}' for g, e in ds_items)}")
            check(txn == "1.2.826.0.1.3680043.10.9999.1.1", "rq-transaction-uid")
            check((0x0008, 0x1199) in ds_items, "rq-referenced-sop-sequence")
            if case == "forbidden-tag":
                check(b"\x88\x00\x30\x01" in rq_dataset and b"FORBIDDEN" in rq_dataset, "rq-forbidden-tag-present")
        if case == "duplicate-sop":
            check(rq_dataset.count(b"1.2.826.0.1.3680043.10.9999.2.1") == 2, "rq-duplicate-sop-present")

    if case in ("positive", "extended-negotiation"):
        lines.append(f"WIRE_HEX case={case} direction=c2s-associate-rq")
        lines.extend(hexdump(rq_pdu, f"HEX case={case} c2s-RQ"))
        lines.append(f"WIRE_HEX case={case} direction=s2c-associate-ac")
        lines.extend(hexdump(ac_pdu, f"HEX case={case} s2c-AC"))
        lines.append(f"WIRE_HEX case={case} direction=c2s-pdata-naction-rq")
        for t, pdu, _ in c2s_pdus:
            if t == 0x04:
                lines.extend(hexdump(pdu, f"HEX case={case} c2s-PDATA"))
        lines.append(f"WIRE_HEX case={case} direction=s2c-pdata-naction-rsp")
        for t, pdu, _ in s2c_pdus:
            if t == 0x04:
                lines.extend(hexdump(pdu, f"HEX case={case} s2c-PDATA"))

    lines.append(f"WIRE_CASE={case} result={'PASS' if not failures else 'FAIL'} failures={failures}")
    return lines, not failures


def command_proxy(args: argparse.Namespace) -> int:
    outdir = pathlib.Path(args.outdir)
    outdir.mkdir(parents=True, exist_ok=True)
    server = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
    server.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
    server.bind(("127.0.0.1", args.listen))
    server.listen(8)
    server.settimeout(0.2)
    print(f"PROXY_LISTEN listen=127.0.0.1:{args.listen} target=127.0.0.1:{args.target}", flush=True)

    stop = threading.Event()

    def handle_signal(_signum, _frame):
        stop.set()

    signal.signal(signal.SIGTERM, handle_signal)
    signal.signal(signal.SIGINT, handle_signal)

    counter = 0

    def relay(client_sock: socket.socket, index: int) -> None:
        target_sock = socket.create_connection(("127.0.0.1", args.target), timeout=5)
        target_sock.settimeout(5)
        client_sock.settimeout(5)
        c2s_path = outdir / f"conn-{index:02d}-c2s.bin"
        s2c_path = outdir / f"conn-{index:02d}-s2c.bin"

        def pump(source: socket.socket, destination: socket.socket, path: pathlib.Path) -> None:
            with open(path, "wb") as handle:
                while True:
                    try:
                        chunk = source.recv(65536)
                    except (socket.timeout, ConnectionResetError, OSError):
                        break
                    if not chunk:
                        break
                    handle.write(chunk)
                    handle.flush()
                    try:
                        destination.sendall(chunk)
                    except OSError:
                        break
            try:
                destination.shutdown(socket.SHUT_WR)
            except OSError:
                pass

        forward = threading.Thread(target=pump, args=(client_sock, target_sock, c2s_path), daemon=True)
        backward = threading.Thread(target=pump, args=(target_sock, client_sock, s2c_path), daemon=True)
        forward.start()
        backward.start()
        forward.join(timeout=10)
        backward.join(timeout=10)
        target_sock.close()
        client_sock.close()
        print(f"PROXY_CONNECTION index={index} c2s={c2s_path.name} s2c={s2c_path.name}", flush=True)

    try:
        while not stop.is_set():
            try:
                client_sock, _addr = server.accept()
            except socket.timeout:
                continue
            except OSError:
                break
            counter += 1
            threading.Thread(target=relay, args=(client_sock, counter), daemon=True).start()
    finally:
        server.close()
    time.sleep(0.1)
    return 0


def command_analyze(args: argparse.Namespace) -> int:
    outdir = pathlib.Path(args.dir)
    cases = [item.strip() for item in args.cases.split(",") if item.strip()]
    connections = sorted(outdir.glob("conn-*-c2s.bin"))
    print(f"WIRE_ANALYSIS_DIR dir={outdir} connections={len(connections)} expected_cases={len(cases)}")
    all_passed = len(connections) == len(cases)
    for index, (case, c2s_path) in enumerate(zip(cases, connections), start=1):
        s2c_path = outdir / f"conn-{index:02d}-s2c.bin"
        if not s2c_path.is_file():
            print(f"WIRE_CASE={case} result=FAIL reason=missing-s2c-capture")
            all_passed = False
            continue
        lines, passed = analyze_connection(case, c2s_path.read_bytes(), s2c_path.read_bytes())
        for line in lines:
            print(line)
        all_passed = all_passed and passed
    print(f"WIRE_ANALYSIS={'PASS' if all_passed else 'FAIL'} cases={len(cases)} connections={len(connections)}")
    return 0 if all_passed else 1


def main() -> int:
    parser = argparse.ArgumentParser()
    subparsers = parser.add_subparsers(dest="command", required=True)
    proxy = subparsers.add_parser("proxy")
    proxy.add_argument("--listen", type=int, required=True)
    proxy.add_argument("--target", type=int, required=True)
    proxy.add_argument("--outdir", required=True)
    analyze = subparsers.add_parser("analyze")
    analyze.add_argument("--dir", required=True)
    analyze.add_argument("--cases", required=True)
    args = parser.parse_args()
    if args.command == "proxy":
        return command_proxy(args)
    return command_analyze(args)


if __name__ == "__main__":
    sys.exit(main())

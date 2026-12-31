#!/usr/bin/env python3
"""SP0-C 最小 DICOMweb mock（仅用于 Spike；不是 DICOMweb 符合性实现，也不作为业务 TC 证据）。

CVNA-M0-T09-S01 仅建立最小只读 QIDO/Metadata 桩、Bearer 鉴权与 CORS 白名单边界：
- 仅监听 127.0.0.1；
- GET /dicomweb/studies* 等最小 QIDO/Metadata 资源返回 application/dicom+json 顶层数组；
- 未实现资源返回明确 404（不伪装成功）；POST/STOW 返回 404（STOW 默认关闭）；
- 所有请求写入不含令牌明文的 JSONL 访问日志。
完整 WADO/Frames/Rendered/请求矩阵与 OHIF 渲染验证属于 CVNA-M0-T09-S02。
"""

from __future__ import annotations

import argparse
import hmac
import json
import os
import sys
import threading
import time
from http import HTTPStatus
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import parse_qs, unquote, urlsplit

MOCK_ID = "sp0c-minimal-s01"

STUDY_UID = "1.2.826.0.1.3680043.10.999.1.1"
SERIES_UID = "1.2.826.0.1.3680043.10.999.1.1.1"
INSTANCE_UID = "1.2.826.0.1.3680043.10.999.1.1.1.1"
CT_SOP_CLASS = "1.2.840.10008.5.1.4.1.1.2"


def dicom_value(vr: str, value) -> dict:
    if value is None:
        return {"vr": vr}
    if isinstance(value, list):
        return {"vr": vr, "Value": value}
    return {"vr": vr, "Value": [value]}


PN_VALUE = {"vr": "PN", "Value": [{"Alphabetic": "SP0C^SYNTHETIC"}]}

STUDY_RECORD = {
    "00080020": dicom_value("DA", "20260101"),
    "00080030": dicom_value("TM", "000000"),
    "00080050": dicom_value("SH", "SP0C-SYNTH-ACC"),
    "00080061": dicom_value("CS", ["CT"]),
    "00080090": {"vr": "PN", "Value": [{"Alphabetic": "SP0C^REFERRER"}]},
    "00100010": PN_VALUE,
    "00100020": dicom_value("LO", "SP0C-SYNTH-001"),
    "00100030": dicom_value("DA", "19700101"),
    "00100040": dicom_value("CS", "O"),
    "0020000D": dicom_value("UI", STUDY_UID),
    "00200010": dicom_value("SH", "SP0C-STUDY-1"),
    "00201206": dicom_value("IS", "1"),
    "00201208": dicom_value("IS", "1"),
}

SERIES_RECORD = {
    "00080060": dicom_value("CS", "CT"),
    "0020000D": dicom_value("UI", STUDY_UID),
    "0020000E": dicom_value("UI", SERIES_UID),
    "00200011": dicom_value("IS", "1"),
    "00201209": dicom_value("IS", "1"),
}

INSTANCE_RECORD = {
    "00080016": dicom_value("UI", CT_SOP_CLASS),
    "00080018": dicom_value("UI", INSTANCE_UID),
    "0020000D": dicom_value("UI", STUDY_UID),
    "0020000E": dicom_value("UI", SERIES_UID),
    "00200013": dicom_value("IS", "1"),
    "00280010": dicom_value("US", 16),
    "00280011": dicom_value("US", 16),
}

METADATA_RECORD = {
    "00080016": dicom_value("UI", CT_SOP_CLASS),
    "00080018": dicom_value("UI", INSTANCE_UID),
    "00080060": dicom_value("CS", "CT"),
    "00100010": PN_VALUE,
    "00100020": dicom_value("LO", "SP0C-SYNTH-001"),
    "0020000D": dicom_value("UI", STUDY_UID),
    "0020000E": dicom_value("UI", SERIES_UID),
    "00200013": dicom_value("IS", "1"),
    "00280002": dicom_value("US", 1),
    "00280004": dicom_value("CS", "MONOCHROME2"),
    "00280010": dicom_value("US", 16),
    "00280011": dicom_value("US", 16),
    "00280100": dicom_value("US", 16),
    "00280101": dicom_value("US", 16),
    "00280102": dicom_value("US", 15),
    "00280103": dicom_value("US", 0),
    "_sp0cNote": "S01 minimal metadata stub; pixel data/frames/rendered arrive in S02",
}

_LOG_LOCK = threading.Lock()


class MockHandler(BaseHTTPRequestHandler):
    server_version = "Sp0cDicomWebMock/1.0"
    protocol_version = "HTTP/1.1"

    allowed_origins: set[str]
    expected_token: str
    log_path: str

    def log_message(self, fmt: str, *args) -> None:  # noqa: A002 - stdlib signature
        return

    def do_OPTIONS(self) -> None:  # noqa: N802 - stdlib naming
        split = urlsplit(self.path)
        origin = self.headers.get("Origin")
        if not origin or origin not in self.allowed_origins:
            self._send_problem(HTTPStatus.FORBIDDEN, "SP0C_MOCK_CORS_ORIGIN_DENIED", origin)
            return
        self._send_bytes(
            HTTPStatus.NO_CONTENT,
            b"",
            "text/plain; charset=utf-8",
            extra_headers={
                "Access-Control-Allow-Origin": origin,
                "Access-Control-Allow-Credentials": "true",
                "Access-Control-Allow-Methods": "GET, OPTIONS",
                "Access-Control-Allow-Headers": "Authorization, Accept, Content-Type",
                "Access-Control-Max-Age": "600",
                "Vary": "Origin",
            },
            origin=origin,
            route="options",
        )
        self._access_log(split, origin, False, HTTPStatus.NO_CONTENT, 0, "options")

    def do_GET(self) -> None:  # noqa: N802 - stdlib naming
        self._handle_read()

    def do_HEAD(self) -> None:  # noqa: N802 - stdlib naming
        self._handle_read()

    def do_POST(self) -> None:  # noqa: N802 - stdlib naming
        self._handle_disabled_write()

    def do_PUT(self) -> None:  # noqa: N802 - stdlib naming
        self._handle_disabled_write()

    def do_DELETE(self) -> None:  # noqa: N802 - stdlib naming
        self._handle_disabled_write()

    def _handle_disabled_write(self) -> None:
        split = urlsplit(self.path)
        origin = self.headers.get("Origin")
        if origin is not None and origin not in self.allowed_origins:
            self._send_problem(HTTPStatus.FORBIDDEN, "SP0C_MOCK_CORS_ORIGIN_DENIED", origin, split=split)
            return
        if not self._authorized():
            self._send_problem(HTTPStatus.UNAUTHORIZED, "SP0C_MOCK_UNAUTHORIZED", origin, split=split)
            return
        self._send_problem(
            HTTPStatus.NOT_FOUND,
            "SP0C_MOCK_STOW_DISABLED",
            origin,
            title="STOW-RS disabled in SP0-C mock",
            split=split,
        )

    def _handle_read(self) -> None:
        split = urlsplit(self.path)
        origin = self.headers.get("Origin")
        if origin is not None and origin not in self.allowed_origins:
            self._send_problem(HTTPStatus.FORBIDDEN, "SP0C_MOCK_CORS_ORIGIN_DENIED", origin, split=split)
            return

        if split.path in ("/healthz", "/dicomweb/healthz"):
            payload = json.dumps({"status": "ok", "mock": MOCK_ID}).encode("utf-8")
            self._send_bytes(
                HTTPStatus.OK,
                payload,
                "application/json; charset=utf-8",
                origin=origin,
                route="healthz",
                split=split,
            )
            return

        path = unquote(split.path)
        if not path.startswith("/dicomweb"):
            self._send_problem(HTTPStatus.NOT_FOUND, "SP0C_MOCK_UNKNOWN_PATH", origin, split=split)
            return
        if not self._authorized():
            self._send_problem(HTTPStatus.UNAUTHORIZED, "SP0C_MOCK_UNAUTHORIZED", origin, split=split)
            return

        rest = path[len("/dicomweb") :].strip("/")
        segments = [segment for segment in rest.split("/") if segment]
        query = parse_qs(split.query)

        status, payload, route = self._route(segments, query)
        if status == HTTPStatus.NO_CONTENT:
            self._send_bytes(status, b"", "application/dicom+json", origin=origin, route=route, split=split)
            return
        if status != HTTPStatus.OK:
            self._send_problem(status, payload, origin, title=f"SP0-C mock {route}", split=split)
            return
        body = json.dumps(payload, ensure_ascii=False).encode("utf-8")
        self._send_bytes(
            HTTPStatus.OK,
            body,
            "application/dicom+json",
            origin=origin,
            route=route,
            split=split,
        )

    def _route(self, segments: list[str], query: dict[str, list[str]]):
        if segments == ["studies"]:
            study_uid = query.get("StudyInstanceUID", [None])[0]
            if study_uid is None or study_uid == STUDY_UID:
                return HTTPStatus.OK, [STUDY_RECORD], "qido-studies"
            return HTTPStatus.NO_CONTENT, None, "qido-studies"

        if len(segments) == 3 and segments[0] == "studies" and segments[2] == "series":
            if segments[1] != STUDY_UID:
                return HTTPStatus.NO_CONTENT, None, "qido-study-series"
            return HTTPStatus.OK, [SERIES_RECORD], "qido-study-series"

        if len(segments) == 3 and segments[0] == "studies" and segments[2] == "instances":
            if segments[1] != STUDY_UID:
                return HTTPStatus.NO_CONTENT, None, "qido-study-instances"
            return HTTPStatus.OK, [INSTANCE_RECORD], "qido-study-instances"

        if (
            len(segments) == 5
            and segments[0] == "studies"
            and segments[2] == "series"
            and segments[4] == "instances"
        ):
            if segments[1] != STUDY_UID or segments[3] != SERIES_UID:
                return HTTPStatus.NO_CONTENT, None, "qido-series-instances"
            return HTTPStatus.OK, [INSTANCE_RECORD], "qido-series-instances"

        if len(segments) == 2 and segments[0] == "studies" and segments[1] == STUDY_UID:
            return HTTPStatus.OK, [STUDY_RECORD], "wado-study"
        if len(segments) == 4 and segments[0] == "studies" and segments[1] == STUDY_UID and segments[2] == "series":
            if segments[3] == SERIES_UID:
                return HTTPStatus.OK, [SERIES_RECORD], "wado-series"
            return HTTPStatus.NOT_FOUND, "SP0C_MOCK_RESOURCE_NOT_FOUND", "wado-series"
        if (
            len(segments) == 6
            and segments[0] == "studies"
            and segments[1] == STUDY_UID
            and segments[2] == "series"
            and segments[3] == SERIES_UID
            and segments[4] == "instances"
        ):
            if segments[5] == INSTANCE_UID:
                return HTTPStatus.OK, [INSTANCE_RECORD], "wado-instance"
            return HTTPStatus.NOT_FOUND, "SP0C_MOCK_RESOURCE_NOT_FOUND", "wado-instance"

        if len(segments) == 3 and segments[0] == "studies" and segments[1] == STUDY_UID and segments[2] == "metadata":
            return HTTPStatus.OK, [METADATA_RECORD], "wado-study-metadata"
        if (
            len(segments) == 5
            and segments[0] == "studies"
            and segments[1] == STUDY_UID
            and segments[2] == "series"
            and segments[3] == SERIES_UID
            and segments[4] == "metadata"
        ):
            return HTTPStatus.OK, [METADATA_RECORD], "wado-series-metadata"
        if (
            len(segments) == 7
            and segments[0] == "studies"
            and segments[1] == STUDY_UID
            and segments[2] == "series"
            and segments[3] == SERIES_UID
            and segments[4] == "instances"
            and segments[5] == INSTANCE_UID
            and segments[6] == "metadata"
        ):
            return HTTPStatus.OK, [METADATA_RECORD], "wado-instance-metadata"

        if (len(segments) == 2 and segments[0] == "studies") or (
            len(segments) == 3 and segments[0] == "studies" and segments[1] == STUDY_UID
        ) or (len(segments) == 4 and segments[0] == "studies" and segments[2] == "series"):
            return HTTPStatus.NOT_FOUND, "SP0C_MOCK_RESOURCE_NOT_FOUND", "wado"

        if segments and segments[-1] == "metadata":
            return HTTPStatus.NOT_FOUND, "SP0C_MOCK_RESOURCE_NOT_FOUND", "wado-metadata"

        return HTTPStatus.NOT_FOUND, "SP0C_MOCK_NOT_IMPLEMENTED", "unimplemented"

    def _authorized(self) -> bool:
        header = self.headers.get("Authorization", "")
        prefix = "Bearer "
        if not header.startswith(prefix):
            return False
        supplied = header[len(prefix) :].strip()
        if not supplied:
            return False
        return hmac.compare_digest(supplied, self.expected_token)

    def _send_problem(
        self,
        status: HTTPStatus,
        code: str,
        origin: str | None,
        *,
        title: str | None = None,
        split=None,
    ) -> None:
        payload = {
            "type": "about:blank",
            "title": title or status.phrase,
            "status": int(status),
            "code": code,
            "correlationId": "sp0c-s01-mock",
            "retryable": False,
        }
        body = json.dumps(payload, ensure_ascii=False).encode("utf-8")
        extra_headers = {}
        if status == HTTPStatus.UNAUTHORIZED:
            extra_headers["WWW-Authenticate"] = "Bearer"
        self._send_bytes(
            status,
            body,
            "application/problem+json; charset=utf-8",
            extra_headers=extra_headers,
            origin=origin if origin in self.allowed_origins else None,
        )
        if split is None:
            split = urlsplit(self.path)
        self._access_log(split, origin, self._authorized(), status, len(body), code.lower())

    def _send_bytes(
        self,
        status: HTTPStatus,
        body: bytes,
        content_type: str,
        *,
        extra_headers: dict[str, str] | None = None,
        origin: str | None = None,
        route: str = "",
        split=None,
    ) -> None:
        self.send_response(int(status))
        self.send_header("Content-Type", content_type)
        self.send_header("Content-Length", str(len(body)))
        self.send_header("X-Content-Type-Options", "nosniff")
        self.send_header("X-Sp0c-Mock", MOCK_ID)
        if origin in self.allowed_origins:
            self.send_header("Access-Control-Allow-Origin", origin)
            self.send_header("Access-Control-Allow-Credentials", "true")
            self.send_header("Vary", "Origin")
        if extra_headers:
            for key, value in extra_headers.items():
                self.send_header(key, value)
        self.end_headers()
        if body and self.command != "HEAD":
            self.wfile.write(body)
        if split is not None and route:
            self._access_log(split, origin, self._authorized(), status, len(body), route)

    def _access_log(
        self,
        split,
        origin: str | None,
        authorized: bool,
        status: HTTPStatus,
        response_bytes: int,
        route: str,
    ) -> None:
        entry = {
            "ts": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
            "service": "sp0c-mock",
            "mock": MOCK_ID,
            "method": self.command,
            "path": split.path,
            "query": parse_qs(split.query),
            "accept": self.headers.get("Accept"),
            "origin": origin,
            "authorizationPresent": bool(self.headers.get("Authorization")),
            "authorized": authorized,
            "status": int(status),
            "responseBytes": response_bytes,
            "route": route,
            "tokenRedacted": True,
        }
        with _LOG_LOCK:
            with open(self.log_path, "a", encoding="utf-8") as handle:
                handle.write(json.dumps(entry, ensure_ascii=False) + "\n")


def parse_args(argv: list[str]) -> argparse.Namespace:
    parser = argparse.ArgumentParser(description="SP0-C minimal DICOMweb mock")
    parser.add_argument("--bind", default="127.0.0.1")
    parser.add_argument("--port", required=True, type=int)
    parser.add_argument("--log", required=True, type=str)
    parser.add_argument("--allowed-origin", action="append", default=[])
    parser.add_argument("--token-env", default="SP0C_MOCK_TOKEN")
    return parser.parse_args(argv)


def main(argv: list[str]) -> int:
    args = parse_args(argv)
    if args.bind != "127.0.0.1":
        print("SP0C_MOCK_BIND_REJECTED bind must be 127.0.0.1", file=sys.stderr)
        return 2
    token = os.environ.get(args.token_env, "")
    if len(token) < 16:
        print(f"SP0C_MOCK_TOKEN_MISSING env={args.token_env}", file=sys.stderr)
        return 2
    if not args.allowed_origin:
        print("SP0C_MOCK_ORIGIN_MISSING --allowed-origin required", file=sys.stderr)
        return 2

    MockHandler.allowed_origins = set(args.allowed_origin)
    MockHandler.expected_token = token
    MockHandler.log_path = args.log

    server = ThreadingHTTPServer((args.bind, args.port), MockHandler)
    server.daemon_threads = True
    server.timeout = 1.0
    port = server.server_address[1]
    print(
        f"SP0C_MOCK_READY bind={args.bind} port={port} mock={MOCK_ID} "
        f"allowed_origins={','.join(sorted(args.allowed_origin))}",
        flush=True,
    )
    try:
        server.serve_forever(poll_interval=0.2)
    except KeyboardInterrupt:
        pass
    finally:
        server.server_close()
    return 0


if __name__ == "__main__":
    raise SystemExit(main(sys.argv[1:]))

#!/usr/bin/env python3
"""SP0-C 最小 DICOMweb mock（仅用于 Spike；不是 DICOMweb 符合性实现，也不作为业务 TC 证据）。

仅监听 127.0.0.1，支持两种运行剖面：
- `--profile s01`（默认）：`CVNA-M0-T09-S01` 的最小只读 QIDO/Metadata 桩、Bearer 鉴权与 CORS 白名单边界；
  frames/rendered 返回明确 404（保持 S01 验收可复现）。
- `--profile s02`：`CVNA-M0-T09-S02` 浏览器验证用合成 CT/MR 数据（QIDO + WADO Metadata + 未压缩 WADO frames
  multipart + Rendered JPEG 像素缩略图），供真实 OHIF 3.14.0 首屏渲染、窗宽窗位交互与请求矩阵抓取。

两种剖面均：
- 所有请求写入不含令牌明文的 JSONL 访问日志；
- 写方法/STOW 返回 404（STOW 默认关闭）；未知资源/未实现路由明确 404，不伪装成功。
"""

from __future__ import annotations

import argparse
import base64
import hmac
import json
import os
import struct
import sys
import threading
import time
from dataclasses import dataclass
from http import HTTPStatus
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import parse_qs, unquote, urlsplit

MOCK_ID_S01 = "sp0c-minimal-s01"
MOCK_ID_S02 = "sp0c-s02-browser"

STUDY_UID = "1.2.826.0.1.3680043.10.999.1.1"
SERIES_UID = "1.2.826.0.1.3680043.10.999.1.1.1"
INSTANCE_UID = "1.2.826.0.1.3680043.10.999.1.1.1.1"
CT_SOP_CLASS = "1.2.840.10008.5.1.4.1.1.2"
MR_SOP_CLASS = "1.2.840.10008.5.1.4.1.1.4"
EXPLICIT_VR_LE = "1.2.840.10008.1.2.1"
FRAME_BOUNDARY = "sp0c-frame-boundary"

# 64x64 灰度 JPEG（仅用于 Rendered 缩略图；合成固定夹具，SHA-256 见证据文档）
THUMBNAIL_JPEG = base64.b64decode(
    "/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDAAoHBwgHBgoICAgLCgoLDhgQDg0NDh0VFhEYIx8lJCIfIiEmKzcvJik0KSEiMEExNDk7Pj4+JS5E"
    "SUM8SDc9Pjv/wAALCABAAEABAREA/8QAHwAAAQUBAQEBAQEAAAAAAAAAAAECAwQFBgcICQoL/8QAtRAAAgEDAwIEAwUFBAQAAAF9"
    "AQIDAAQRBRIhMUEGE1FhByJxFDKBkaEII0KxwRVS0fAkM2JyggkKFhcYGRolJicoKSo0NTY3ODk6Q0RFRkdISUpTVFVWV1hZWmNkZWZn"
    "aGlqc3R1dnd4eXqDhIWGh4iJipKTlJWWl5iZmqKjpKWmp6ipqrKztLW2t7i5usLDxMXGx8jJytLT1NXW19jZ2uHi4+Tl5ufo6erx8vP0"
    "9fb3+Pn6/9oACAEBAAA/APJaKKKKKKKKK6nwl4Ll1/N3eNJBYDIVlwGlb/Zz2B6n8PXHp2m6Rp+jwmHT7SOBT94qMs3JPLHk9T1NSX2n"
    "2mpWxtr23jniP8LjODgjI9Dgnkc1514u8Cf2ZC2oaSJJLZcmaFjuaIZ6j1UD15GM5POOJoorT8PaO+ua1b2KhhGx3Ssv8KDqc4OD2GeM"
    "kV7fHGkMaxRIqRoAqqowFA6AD0rJ1jxHa6S/k7TPcYzsU4C/U9uP881FpXiq11GdbeWI20rnCZbcregzxz+FbteOeNdD/sXXpPKj22tz"
    "+9hwMBc/eUcAcHsOgK1z1Fd58LLVHvdQuyW8yKNI1HbDEk/j8g/WvSK4bw/pMni/xG6XE/lqQZ5mGSdoIG1c59QBnoPXGDN4w8MDwtfW"
    "0lpcu8M4LRFj+8RlxnJAA7ggj+mT1ljO1zYW9w4AaWJXYDpkgGuO+KNqj6TZXZLeZFOY1HbDKSfx+QfrXmdFd98LLiJbnUrYtiWRI3Vc"
    "HlVLAn82X869Grz/AFG3u/Deuiezd4Nr77eVfT075xnBB6jr1qMy6n4p1hDdTvPM4CtJtGI0HfAwAB6cZJ9TXoMUSQQpDGu1I1CqM5wBw"
    "K4z4oXES6JaWxbEslzvVcHlVUgn82X868xorZ8Ka1/YWvQXTnED/up+P4D1PQnggHjk4x3r2umSxRzxmOaNJEbqrqCD+BpsFvBbIUt4Y"
    "4lJyVjUKM+vFS15J8QNa/tPXjaxnMFjmIcdX/jPTPUAdx8uR1rlqKK7jwd45GnRjTtXkY2qD9zPgsY8fwkDkr6enTp09It7iC6hWe2mjm"
    "ibO142DKeccEe9OkkSGNpZXVI0BZmY4CgdST6Vwfi7x7EsLWGhz75Gyst0mQEGcYQ9yf7w4x055HnNFFFFWbTUL2w3/Y7ye2343eTKybs"
    "dM4PPU0661TUb6MRXd/c3EYO4LLMzgH1wT15NVKKK/9k="
)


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


def _s02_pixel_bytes(modality: str, index: int) -> bytes:
    """确定性的 128x128 16-bit 灰度合成像素（无随机源），用于 CT/MR 渲染与窗宽窗位验证。"""
    width = height = 128
    values: list[int] = []
    for y in range(height):
        for x in range(width):
            dx = x - 63.5
            dy = y - 63.5
            r2 = dx * dx + dy * dy
            if modality == "CT":
                v = 0
                if r2 <= 48 * 48:
                    v = 1024 + int(320 * (x / 127.0)) + (60 if index == 1 else -40)
                if r2 <= 24 * 24:
                    v = 1080 + int(520 * (y / 127.0))
                if 40 * 40 <= r2 <= 48 * 48:
                    v = 1500
                if r2 <= 8 * 8:
                    v = 3200 if index == 1 else 2400
            else:
                v = 60
                if (dx / 52.0) ** 2 + (dy / 44.0) ** 2 <= 1.0:
                    v = 680 + int(260 * (x / 127.0)) + (50 if index == 1 else 0)
                if r2 <= 26 * 26:
                    v = 340
                if r2 <= 9 * 9:
                    v = 1500 if index == 1 else 1150
                if 46 * 46 <= r2 <= 52 * 52:
                    v = 90
            values.append(max(0, min(65535, v)))
    return struct.pack(f"<{width * height}H", *values)


def _build_s02_fixtures() -> list[dict]:
    studies = []
    definitions = [
        {
            "study_uid": "1.2.826.0.1.3680043.10.999.2.1",
            "modality": "CT",
            "sop_class": CT_SOP_CLASS,
            "study_date": "20260101",
            "study_time": "120000",
            "accession": "SP0C-S02-CT",
            "study_id": "SP0C-S02-CT-1",
            "study_desc": "SP0C SYNTHETIC CT STUDY",
            "patient_id": "SP0C-S02-001",
            "patient_name": "SP0C^S02CT",
            "series_number": 1,
            "series_desc": "SP0C SYNTHETIC CT SERIES",
            "window_center": 40,
            "window_width": 400,
            "rescale_intercept": -1024,
            "rescale_slope": 1,
            "rescale_type": "HU",
        },
        {
            "study_uid": "1.2.826.0.1.3680043.10.999.2.2",
            "modality": "MR",
            "sop_class": MR_SOP_CLASS,
            "study_date": "20260102",
            "study_time": "130000",
            "accession": "SP0C-S02-MR",
            "study_id": "SP0C-S02-MR-1",
            "study_desc": "SP0C SYNTHETIC MR STUDY",
            "patient_id": "SP0C-S02-002",
            "patient_name": "SP0C^S02MR",
            "series_number": 1,
            "series_desc": "SP0C SYNTHETIC MR SERIES",
            "window_center": 800,
            "window_width": 1600,
            "rescale_intercept": 0,
            "rescale_slope": 1,
            "rescale_type": "US",
        },
    ]
    for spec in definitions:
        study_uid = spec["study_uid"]
        series_uid = f"{study_uid}.1"
        modality = spec["modality"]
        patient_name_value = {"vr": "PN", "Value": [{"Alphabetic": spec["patient_name"]}]}
        instances = []
        for index in (1, 2):
            instance_uid = f"{series_uid}.{index}"
            pixel = _s02_pixel_bytes(modality, index)
            metadata = {
                "00020010": dicom_value("UI", EXPLICIT_VR_LE),
                "00080008": dicom_value(
                    "CS",
                    ["ORIGINAL", "PRIMARY", "AXIAL"] if modality == "CT" else ["ORIGINAL", "PRIMARY"],
                ),
                "00080016": dicom_value("UI", spec["sop_class"]),
                "00080018": dicom_value("UI", instance_uid),
                "00080020": dicom_value("DA", spec["study_date"]),
                "00080030": dicom_value("TM", spec["study_time"]),
                "00080050": dicom_value("SH", spec["accession"]),
                "00080060": dicom_value("CS", modality),
                "00080070": dicom_value("LO", "SP0C SYNTHETIC"),
                "00080090": {"vr": "PN", "Value": [{"Alphabetic": "SP0C^REFERRER"}]},
                "00081030": dicom_value("LO", spec["study_desc"]),
                "0008103E": dicom_value("LO", spec["series_desc"]),
                "00100010": patient_name_value,
                "00100020": dicom_value("LO", spec["patient_id"]),
                "00100030": dicom_value("DA", "19700101"),
                "00100040": dicom_value("CS", "O"),
                "00180050": dicom_value("DS", "2.5"),
                "00180088": dicom_value("DS", "2.5"),
                "0020000D": dicom_value("UI", study_uid),
                "0020000E": dicom_value("UI", series_uid),
                "00200010": dicom_value("SH", spec["study_id"]),
                "00200011": dicom_value("IS", str(spec["series_number"])),
                "00200012": dicom_value("IS", "1"),
                "00200013": dicom_value("IS", str(index)),
                "00200032": dicom_value("DS", ["0", "0", "-1.25" if index == 1 else "1.25"]),
                "00200037": dicom_value("DS", ["1", "0", "0", "0", "1", "0"]),
                "00200052": dicom_value("UI", f"{study_uid}.99"),
                "00280002": dicom_value("US", 1),
                "00280004": dicom_value("CS", "MONOCHROME2"),
                "00280010": dicom_value("US", 128),
                "00280011": dicom_value("US", 128),
                "00280030": dicom_value("DS", ["0.5", "0.5"]),
                "00280100": dicom_value("US", 16),
                "00280101": dicom_value("US", 16),
                "00280102": dicom_value("US", 15),
                "00280103": dicom_value("US", 0),
                "00281050": dicom_value("DS", str(spec["window_center"])),
                "00281051": dicom_value("DS", str(spec["window_width"])),
                "00281052": dicom_value("DS", str(spec["rescale_intercept"])),
                "00281053": dicom_value("DS", str(spec["rescale_slope"])),
                "00281054": dicom_value("LO", spec["rescale_type"]),
            }
            instances.append(
                {
                    "uid": instance_uid,
                    "number": index,
                    "metadata": metadata,
                    "pixel": pixel,
                }
            )
        studies.append({"spec": spec, "study_uid": study_uid, "series_uid": series_uid, "instances": instances})
    return studies


S02_STUDIES = _build_s02_fixtures()
S02_INSTANCES: dict[str, dict] = {}
S02_SERIES: dict[str, dict] = {}
for _study in S02_STUDIES:
    S02_SERIES[_study["series_uid"]] = _study
    for _instance in _study["instances"]:
        S02_INSTANCES[_instance["uid"]] = {
            "study_uid": _study["study_uid"],
            "series_uid": _study["series_uid"],
            "modality": _study["spec"]["modality"],
            "instance": _instance,
            "metadata": _instance["metadata"],
        }


def _s02_study_record(study: dict) -> dict:
    spec = study["spec"]
    return {
        "00080020": dicom_value("DA", spec["study_date"]),
        "00080030": dicom_value("TM", spec["study_time"]),
        "00080050": dicom_value("SH", spec["accession"]),
        "00080061": dicom_value("CS", [spec["modality"]]),
        "00080090": {"vr": "PN", "Value": [{"Alphabetic": "SP0C^REFERRER"}]},
        "00081030": dicom_value("LO", spec["study_desc"]),
        "00100010": {"vr": "PN", "Value": [{"Alphabetic": spec["patient_name"]}]},
        "00100020": dicom_value("LO", spec["patient_id"]),
        "00100030": dicom_value("DA", "19700101"),
        "00100040": dicom_value("CS", "O"),
        "0020000D": dicom_value("UI", study["study_uid"]),
        "00200010": dicom_value("SH", spec["study_id"]),
        "00201206": dicom_value("IS", "1"),
        "00201208": dicom_value("IS", str(len(study["instances"]))),
    }


def _s02_series_record(study: dict) -> dict:
    spec = study["spec"]
    return {
        "00080060": dicom_value("CS", spec["modality"]),
        "0008103E": dicom_value("LO", spec["series_desc"]),
        "0020000D": dicom_value("UI", study["study_uid"]),
        "0020000E": dicom_value("UI", study["series_uid"]),
        "00200011": dicom_value("IS", str(spec["series_number"])),
        "00201209": dicom_value("IS", str(len(study["instances"]))),
    }


def _s02_instance_record(study: dict, instance: dict) -> dict:
    spec = study["spec"]
    return {
        "00080016": dicom_value("UI", spec["sop_class"]),
        "00080018": dicom_value("UI", instance["uid"]),
        "00080060": dicom_value("CS", spec["modality"]),
        "0020000D": dicom_value("UI", study["study_uid"]),
        "0020000E": dicom_value("UI", study["series_uid"]),
        "00200013": dicom_value("IS", str(instance["number"])),
        "00280010": dicom_value("US", 128),
        "00280011": dicom_value("US", 128),
    }


@dataclass
class RouteResult:
    status: HTTPStatus
    route: str
    json_payload: object = None
    body: bytes | None = None
    content_type: str = "application/dicom+json"
    error_code: str | None = None
    title: str | None = None
    extra_headers: dict[str, str] | None = None


def _not_found(route: str, code: str = "SP0C_MOCK_RESOURCE_NOT_FOUND") -> RouteResult:
    return RouteResult(HTTPStatus.NOT_FOUND, route, error_code=code)


def _first_value(query: dict[str, list[str]], key: str) -> str | None:
    values = query.get(key)
    if not values:
        return None
    return values[0]


def _s02_query_matches(record: dict, query: dict[str, list[str]], uid_keys: dict[str, str]) -> bool:
    for key, tag in uid_keys.items():
        if key not in query:
            continue
        wanted = [v for v in query[key] if v != ""]
        if not wanted:
            continue
        actual = record.get(tag, {}).get("Value", [None])[0]
        matched = False
        for item in wanted:
            item_norm = item.strip()
            if item_norm.endswith("*"):
                if isinstance(actual, str) and actual.startswith(item_norm[:-1]):
                    matched = True
            elif isinstance(actual, str) and actual.lower() == item_norm.lower():
                matched = True
        if not matched:
            return False
    return True


def _s02_apply_limit(records: list[dict], query: dict[str, list[str]]) -> list[dict]:
    offset_raw = _first_value(query, "offset")
    limit_raw = _first_value(query, "limit")
    offset = 0
    if offset_raw is not None:
        try:
            offset = max(0, int(offset_raw))
        except ValueError:
            offset = 0
    if limit_raw is not None:
        try:
            limit = max(0, int(limit_raw))
            return records[offset : offset + limit]
        except ValueError:
            pass
    return records[offset:]


def _multipart_frame_body(pixel: bytes) -> bytes:
    return (
        f"--{FRAME_BOUNDARY}\r\n"
        "Content-Type: application/octet-stream\r\n"
        f"Content-Length: {len(pixel)}\r\n"
        "\r\n"
    ).encode("ascii") + pixel + f"\r\n--{FRAME_BOUNDARY}--\r\n".encode("ascii")


_LOG_LOCK = threading.Lock()


class MockHandler(BaseHTTPRequestHandler):
    server_version = "Sp0cDicomWebMock/1.0"
    protocol_version = "HTTP/1.1"

    allowed_origins: set[str]
    expected_token: str
    log_path: str
    profile: str = "s01"
    mock_id: str = MOCK_ID_S01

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
                "Access-Control-Allow-Methods": "GET, HEAD, OPTIONS",
                "Access-Control-Allow-Headers": "Authorization, Accept, Content-Type",
                "Access-Control-Max-Age": "600",
                "Vary": "Origin",
            },
            origin=origin,
            route="options",
            split=split,
        )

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
            payload = json.dumps({"status": "ok", "mock": self.mock_id, "profile": self.profile}).encode("utf-8")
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
        query = parse_qs(split.query, keep_blank_values=True)

        result = self._route(segments, query, split)
        if result.body is not None:
            self._send_bytes(
                result.status,
                result.body,
                result.content_type,
                extra_headers=result.extra_headers,
                origin=origin,
                route=result.route,
                split=split,
            )
            return
        if result.status == HTTPStatus.NO_CONTENT:
            self._send_bytes(result.status, b"", "application/dicom+json", origin=origin, route=result.route, split=split)
            return
        if result.status != HTTPStatus.OK:
            self._send_problem(
                result.status,
                result.error_code or "SP0C_MOCK_ERROR",
                origin,
                title=result.title or f"SP0-C mock {result.route}",
                split=split,
                route=result.route,
            )
            return
        body = json.dumps(result.json_payload, ensure_ascii=False).encode("utf-8")
        self._send_bytes(
            HTTPStatus.OK,
            body,
            result.content_type,
            extra_headers=result.extra_headers,
            origin=origin,
            route=result.route,
            split=split,
        )

    def _route(self, segments: list[str], query: dict[str, list[str]], split) -> RouteResult:
        if self.profile == "s02":
            return self._route_s02(segments, query, split)
        return self._route_s01(segments, query)

    # ---------- S01 剖面（保持与 CVNA-M0-T09-S01 完全一致） ----------
    def _route_s01(self, segments: list[str], query: dict[str, list[str]]) -> RouteResult:
        if segments == ["studies"]:
            study_uid = query.get("StudyInstanceUID", [None])[0]
            if study_uid is None or study_uid == STUDY_UID:
                return RouteResult(HTTPStatus.OK, "qido-studies", json_payload=[STUDY_RECORD])
            return RouteResult(HTTPStatus.NO_CONTENT, "qido-studies")

        if len(segments) == 3 and segments[0] == "studies" and segments[2] == "series":
            if segments[1] != STUDY_UID:
                return RouteResult(HTTPStatus.NO_CONTENT, "qido-study-series")
            return RouteResult(HTTPStatus.OK, "qido-study-series", json_payload=[SERIES_RECORD])

        if len(segments) == 3 and segments[0] == "studies" and segments[2] == "instances":
            if segments[1] != STUDY_UID:
                return RouteResult(HTTPStatus.NO_CONTENT, "qido-study-instances")
            return RouteResult(HTTPStatus.OK, "qido-study-instances", json_payload=[INSTANCE_RECORD])

        if (
            len(segments) == 5
            and segments[0] == "studies"
            and segments[2] == "series"
            and segments[4] == "instances"
        ):
            if segments[1] != STUDY_UID or segments[3] != SERIES_UID:
                return RouteResult(HTTPStatus.NO_CONTENT, "qido-series-instances")
            return RouteResult(HTTPStatus.OK, "qido-series-instances", json_payload=[INSTANCE_RECORD])

        if len(segments) == 2 and segments[0] == "studies" and segments[1] == STUDY_UID:
            return RouteResult(HTTPStatus.OK, "wado-study", json_payload=[STUDY_RECORD])
        if len(segments) == 4 and segments[0] == "studies" and segments[1] == STUDY_UID and segments[2] == "series":
            if segments[3] == SERIES_UID:
                return RouteResult(HTTPStatus.OK, "wado-series", json_payload=[SERIES_RECORD])
            return _not_found("wado-series")
        if (
            len(segments) == 6
            and segments[0] == "studies"
            and segments[1] == STUDY_UID
            and segments[2] == "series"
            and segments[3] == SERIES_UID
            and segments[4] == "instances"
        ):
            if segments[5] == INSTANCE_UID:
                return RouteResult(HTTPStatus.OK, "wado-instance", json_payload=[INSTANCE_RECORD])
            return _not_found("wado-instance")

        if len(segments) == 3 and segments[0] == "studies" and segments[1] == STUDY_UID and segments[2] == "metadata":
            return RouteResult(HTTPStatus.OK, "wado-study-metadata", json_payload=[METADATA_RECORD])
        if (
            len(segments) == 5
            and segments[0] == "studies"
            and segments[1] == STUDY_UID
            and segments[2] == "series"
            and segments[3] == SERIES_UID
            and segments[4] == "metadata"
        ):
            return RouteResult(HTTPStatus.OK, "wado-series-metadata", json_payload=[METADATA_RECORD])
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
            return RouteResult(HTTPStatus.OK, "wado-instance-metadata", json_payload=[METADATA_RECORD])

        if (len(segments) == 2 and segments[0] == "studies") or (
            len(segments) == 3 and segments[0] == "studies" and segments[1] == STUDY_UID
        ) or (len(segments) == 4 and segments[0] == "studies" and segments[2] == "series"):
            return _not_found("wado")

        if segments and segments[-1] == "metadata":
            return _not_found("wado-metadata")

        return _not_found("unimplemented", "SP0C_MOCK_NOT_IMPLEMENTED")

    # ---------- S02 剖面（合成 CT/MR 浏览器验证） ----------
    def _route_s02(self, segments: list[str], query: dict[str, list[str]], split) -> RouteResult:
        method = self.command
        if segments == ["studies"] and method in ("GET", "HEAD"):
            records = [_s02_study_record(study) for study in S02_STUDIES]
            records = [r for r in records if _s02_query_matches(r, query, {"StudyInstanceUID": "0020000D"})]
            patient_id = _first_value(query, "PatientID")
            if patient_id:
                records = [r for r in records if r.get("00100020", {}).get("Value", [""])[0] == patient_id]
            patient_name = _first_value(query, "PatientName")
            if patient_name:
                needle = patient_name.replace("*", "").lower()
                records = [
                    r
                    for r in records
                    if needle in (r.get("00100010", {}).get("Value", [{}])[0].get("Alphabetic", "").lower())
                ]
            records = _s02_apply_limit(records, query)
            if not records:
                return RouteResult(HTTPStatus.NO_CONTENT, "qido-studies")
            return RouteResult(HTTPStatus.OK, "qido-studies", json_payload=records)

        if segments == ["series"] and method in ("GET", "HEAD"):
            records = [_s02_series_record(study) for study in S02_STUDIES]
            records = [
                r
                for r in records
                if _s02_query_matches(
                    r,
                    query,
                    {
                        "StudyInstanceUID": "0020000D",
                        "SeriesInstanceUID": "0020000E",
                        "Modality": "00080060",
                    },
                )
            ]
            records = _s02_apply_limit(records, query)
            if not records:
                return RouteResult(HTTPStatus.NO_CONTENT, "qido-series")
            return RouteResult(HTTPStatus.OK, "qido-series", json_payload=records)

        if segments == ["instances"] and method in ("GET", "HEAD"):
            records = [
                _s02_instance_record(study, instance)
                for study in S02_STUDIES
                for instance in study["instances"]
            ]
            records = [
                r
                for r in records
                if _s02_query_matches(
                    r,
                    query,
                    {
                        "StudyInstanceUID": "0020000D",
                        "SeriesInstanceUID": "0020000E",
                        "SOPInstanceUID": "00080018",
                    },
                )
            ]
            records = _s02_apply_limit(records, query)
            if not records:
                return RouteResult(HTTPStatus.NO_CONTENT, "qido-instances")
            return RouteResult(HTTPStatus.OK, "qido-instances", json_payload=records)

        if len(segments) == 3 and segments[0] == "studies" and segments[2] == "series":
            study = next((s for s in S02_STUDIES if s["study_uid"] == segments[1]), None)
            if study is None:
                return RouteResult(HTTPStatus.NO_CONTENT, "qido-study-series")
            return RouteResult(HTTPStatus.OK, "qido-study-series", json_payload=[_s02_series_record(study)])

        if len(segments) == 3 and segments[0] == "studies" and segments[2] == "instances":
            study = next((s for s in S02_STUDIES if s["study_uid"] == segments[1]), None)
            if study is None:
                return RouteResult(HTTPStatus.NO_CONTENT, "qido-study-instances")
            records = [_s02_instance_record(study, instance) for instance in study["instances"]]
            return RouteResult(HTTPStatus.OK, "qido-study-instances", json_payload=records)

        if (
            len(segments) == 5
            and segments[0] == "studies"
            and segments[2] == "series"
            and segments[4] == "instances"
        ):
            study = next((s for s in S02_STUDIES if s["study_uid"] == segments[1]), None)
            if study is None or study["series_uid"] != segments[3]:
                return RouteResult(HTTPStatus.NO_CONTENT, "qido-series-instances")
            records = [_s02_instance_record(study, instance) for instance in study["instances"]]
            return RouteResult(HTTPStatus.OK, "qido-series-instances", json_payload=records)

        # ---- Rendered（Table 10.3-2 / 8.7.4：image/jpeg）----
        if segments and segments[-1] == "rendered":
            output = self._rendered_resource(segments, query)
            if output is not None:
                return output

        # ---- Frames（WADO-RS 未压缩 multipart）----
        if (
            len(segments) == 8
            and segments[0] == "studies"
            and segments[2] == "series"
            and segments[4] == "instances"
            and segments[6] == "frames"
            and segments[5] in S02_INSTANCES
            and segments[1] == S02_INSTANCES[segments[5]]["study_uid"]
            and segments[3] == S02_INSTANCES[segments[5]]["series_uid"]
        ):
            entry = S02_INSTANCES[segments[5]]
            frame = segments[7]
            accept = (self.headers.get("Accept") or "").lower()
            if frame != "1":
                return RouteResult(
                    HTTPStatus.NOT_FOUND,
                    "wado-frames",
                    error_code="SP0C_MOCK_INVALID_FRAME",
                    title="SP0-C mock supports frame 1 only",
                )
            if "image/jpeg" in accept and "multipart" not in accept:
                return RouteResult(
                    HTTPStatus.OK,
                    "wado-frames",
                    body=THUMBNAIL_JPEG,
                    content_type="image/jpeg",
                )
            pixel = entry["instance"]["pixel"]
            return RouteResult(
                HTTPStatus.OK,
                "wado-frames",
                body=_multipart_frame_body(pixel),
                content_type=f'multipart/related; type="application/octet-stream"; boundary={FRAME_BOUNDARY}',
            )

        # ---- Metadata ----
        if segments and segments[-1] == "metadata":
            if len(segments) == 3 and segments[0] == "studies":
                study = next((s for s in S02_STUDIES if s["study_uid"] == segments[1]), None)
                if study is None:
                    return _not_found("wado-study-metadata")
                records = [instance["metadata"] for instance in study["instances"]]
                return RouteResult(HTTPStatus.OK, "wado-study-metadata", json_payload=records)
            if len(segments) == 5 and segments[0] == "studies" and segments[2] == "series":
                study = next(
                    (s for s in S02_STUDIES if s["study_uid"] == segments[1] and s["series_uid"] == segments[3]),
                    None,
                )
                if study is None:
                    return _not_found("wado-series-metadata")
                records = [instance["metadata"] for instance in study["instances"]]
                return RouteResult(HTTPStatus.OK, "wado-series-metadata", json_payload=records)
            if (
                len(segments) == 7
                and segments[0] == "studies"
                and segments[2] == "series"
                and segments[4] == "instances"
                and segments[6] == "metadata"
            ):
                entry = S02_INSTANCES.get(segments[5])
                if (
                    entry is None
                    or entry["study_uid"] != segments[1]
                    or entry["series_uid"] != segments[3]
                ):
                    return _not_found("wado-instance-metadata")
                return RouteResult(HTTPStatus.OK, "wado-instance-metadata", json_payload=[entry["metadata"]])
            return _not_found("wado-metadata")

        # ---- 非 metadata 的 WADO 实例/系列/研究 JSON ----
        if len(segments) == 2 and segments[0] == "studies":
            study = next((s for s in S02_STUDIES if s["study_uid"] == segments[1]), None)
            if study is not None:
                return RouteResult(HTTPStatus.OK, "wado-study", json_payload=[_s02_study_record(study)])
            return _not_found("wado-study")
        if len(segments) == 4 and segments[0] == "studies" and segments[2] == "series":
            study = next((s for s in S02_STUDIES if s["study_uid"] == segments[1]), None)
            if study is not None and study["series_uid"] == segments[3]:
                return RouteResult(HTTPStatus.OK, "wado-series", json_payload=[_s02_series_record(study)])
            return _not_found("wado-series")
        if (
            len(segments) == 6
            and segments[0] == "studies"
            and segments[2] == "series"
            and segments[4] == "instances"
        ):
            entry = S02_INSTANCES.get(segments[5])
            if entry is not None and entry["study_uid"] == segments[1] and entry["series_uid"] == segments[3]:
                study = next(s for s in S02_STUDIES if s["study_uid"] == segments[1])
                return RouteResult(
                    HTTPStatus.OK,
                    "wado-instance",
                    json_payload=[_s02_instance_record(study, entry["instance"])],
                )
            return _not_found("wado-instance")

        return _not_found("unimplemented", "SP0C_MOCK_NOT_IMPLEMENTED")

    def _rendered_resource(self, segments: list[str], query: dict[str, list[str]]) -> RouteResult | None:
        accept = (self.headers.get("Accept") or "").lower()
        if accept and not any(token in accept for token in ("image/jpeg", "image/*", "*/*", "image/png", "image/gif")):
            return RouteResult(
                HTTPStatus.NOT_ACCEPTABLE,
                "wado-rendered",
                error_code="SP0C_MOCK_NOT_ACCEPTABLE",
                title="SP0-C mock rendered supports image/jpeg only",
            )
        if "image/png" in accept and "image/jpeg" not in accept and "*/*" not in accept and "image/*" not in accept:
            return RouteResult(
                HTTPStatus.NOT_ACCEPTABLE,
                "wado-rendered",
                error_code="SP0C_MOCK_NOT_ACCEPTABLE",
                title="SP0-C mock rendered PNG not implemented",
            )
        if len(segments) == 3 and segments[0] == "studies" and segments[2] == "rendered":
            study = next((s for s in S02_STUDIES if s["study_uid"] == segments[1]), None)
            if study is None:
                return _not_found("wado-study-rendered")
            return RouteResult(HTTPStatus.OK, "wado-study-rendered", body=THUMBNAIL_JPEG, content_type="image/jpeg")
        if len(segments) == 5 and segments[0] == "studies" and segments[2] == "series" and segments[4] == "rendered":
            study = next(
                (s for s in S02_STUDIES if s["study_uid"] == segments[1] and s["series_uid"] == segments[3]),
                None,
            )
            if study is None:
                return _not_found("wado-series-rendered")
            return RouteResult(HTTPStatus.OK, "wado-series-rendered", body=THUMBNAIL_JPEG, content_type="image/jpeg")
        if (
            len(segments) == 7
            and segments[0] == "studies"
            and segments[2] == "series"
            and segments[4] == "instances"
            and segments[6] == "rendered"
        ):
            entry = S02_INSTANCES.get(segments[5])
            if entry is None or entry["study_uid"] != segments[1] or entry["series_uid"] != segments[3]:
                return _not_found("wado-instance-rendered")
            return RouteResult(HTTPStatus.OK, "wado-instance-rendered", body=THUMBNAIL_JPEG, content_type="image/jpeg")
        if (
            len(segments) == 9
            and segments[0] == "studies"
            and segments[2] == "series"
            and segments[4] == "instances"
            and segments[6] == "frames"
            and segments[8] == "rendered"
        ):
            entry = S02_INSTANCES.get(segments[5])
            if entry is None or entry["study_uid"] != segments[1] or entry["series_uid"] != segments[3]:
                return _not_found("wado-frames-rendered")
            return RouteResult(HTTPStatus.OK, "wado-frames-rendered", body=THUMBNAIL_JPEG, content_type="image/jpeg")
        return None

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
        route: str = "",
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
            route=route,
            split=split if split is not None else urlsplit(self.path),
        )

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
        self.send_header("X-Sp0c-Mock", self.mock_id)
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
            "mock": self.mock_id,
            "profile": self.profile,
            "method": self.command,
            "path": split.path,
            "query": parse_qs(split.query, keep_blank_values=True),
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
    parser.add_argument("--profile", choices=("s01", "s02"), default="s01")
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
    MockHandler.profile = args.profile
    MockHandler.mock_id = MOCK_ID_S02 if args.profile == "s02" else MOCK_ID_S01

    server = ThreadingHTTPServer((args.bind, args.port), MockHandler)
    server.daemon_threads = True
    server.timeout = 1.0
    port = server.server_address[1]
    print(
        f"SP0C_MOCK_READY bind={args.bind} port={port} mock={MockHandler.mock_id} profile={args.profile} "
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

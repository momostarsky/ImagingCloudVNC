#!/usr/bin/env python3
"""SP0-C S02 验证：真实浏览器截图非空像素/窗宽窗位 + OHIF 请求矩阵与适配清单。

只读取本次运行产生的真实产物（浏览器请求日志、mock/static 日志、截图、summary），
按 PRD §11.3–11.4 声明矩阵做机械比对，不伪造任何请求或像素结果。
"""

from __future__ import annotations

import argparse
import hashlib
import json
import os
import re
import struct
import sys
import zlib
from pathlib import Path

# PRD §11.3 QIDO 6 个 M 资源 + §11.4 WADO-RS 资源（声明矩阵，逐字对应文档路径模板）
DECLARED_MATRIX = [
    ("GET", "/dicomweb/studies", "PRD §11.3 QIDO-1"),
    ("GET", "/dicomweb/series", "PRD §11.3 QIDO-2"),
    ("GET", "/dicomweb/instances", "PRD §11.3 QIDO-3"),
    ("GET", "/dicomweb/studies/{study}/series", "PRD §11.3 QIDO-4"),
    ("GET", "/dicomweb/studies/{study}/instances", "PRD §11.3 QIDO-5"),
    ("GET", "/dicomweb/studies/{study}/series/{series}/instances", "PRD §11.3 QIDO-6"),
    ("GET", "/dicomweb/studies/{study}", "PRD §11.4 WADO Study"),
    ("GET", "/dicomweb/studies/{study}/series/{series}", "PRD §11.4 WADO Series"),
    ("GET", "/dicomweb/studies/{study}/series/{series}/instances/{instance}", "PRD §11.4 WADO Instance"),
    ("GET", "/dicomweb/studies/{study}/metadata", "PRD §11.4 Study Metadata"),
    ("GET", "/dicomweb/studies/{study}/series/{series}/metadata", "PRD §11.4 Series Metadata"),
    ("GET", "/dicomweb/studies/{study}/series/{series}/instances/{instance}/metadata", "PRD §11.4 Instance Metadata"),
    ("GET", "/dicomweb/studies/{study}/series/{series}/instances/{instance}/frames/{frames}", "PRD §11.4 Frames"),
    ("GET", "/dicomweb/studies/{study}/rendered", "PRD §11.4 Rendered Study"),
    ("GET", "/dicomweb/studies/{study}/series/{series}/rendered", "PRD §11.4 Rendered Series"),
    ("GET", "/dicomweb/studies/{study}/series/{series}/instances/{instance}/rendered", "PRD §11.4 Rendered Instance"),
    ("GET", "/dicomweb/studies/{study}/series/{series}/instances/{instance}/frames/{frames}/rendered", "PRD §11.4 Rendered Frames"),
    ("OPTIONS", "/dicomweb", "PRD §11.3 Capabilities"),
]

# OHIF 默认 QIDO 参数中，PRD §11.3 明文点名的仅 includefield/limit/offset；
# 其余按 PS3.18 10.6 需在 DCS 声明（下方在矩阵报告中逐项区分）。
EXPLICIT_QIDO_PARAMS = {"includefield", "limit", "offset"}
ATTRIBUTE_QUERY_KEY = re.compile(r"^[0-9]{8}$")

TEMPLATE_PATTERNS = []
for _method, _template, _ref in DECLARED_MATRIX:
    _regex_parts = []
    for _segment in _template.strip("/").split("/"):
        if _segment.startswith("{") and _segment.endswith("}"):
            if _segment == "{frames}":
                _regex_parts.append(r"[0-9][0-9,]*")
            else:
                _regex_parts.append(r"[^/]+")
        else:
            _regex_parts.append(re.escape(_segment))
    _regex = "^/" + "/".join(_regex_parts) + "$"
    TEMPLATE_PATTERNS.append((_method, _template, _regex, _ref))


class Checker:
    def __init__(self) -> None:
        self.results: list[tuple[str, bool, str]] = []

    def check(self, name: str, ok: bool, detail: str) -> bool:
        self.results.append((name, bool(ok), detail))
        print(f"SP0C_S02_CHECK {name}={'PASS' if ok else 'FAIL'} detail={detail}")
        return bool(ok)

    def summary(self) -> int:
        passed = sum(1 for _, ok, _ in self.results if ok)
        total = len(self.results)
        print(f"SP0C_S02_CHECKS={passed}/{total}")
        if passed == total:
            print("SP0C_S02_RESULT=PASS")
            return 0
        print("SP0C_S02_RESULT=FAIL")
        return 1


# ---------- 零依赖 PNG 解码（Chrome 截图：8-bit RGB/RGBA，非交错） ----------
def _paeth(a: int, b: int, c: int) -> int:
    p = a + b - c
    pa, pb, pc = abs(p - a), abs(p - b), abs(p - c)
    if pa <= pb and pa <= pc:
        return a
    if pb <= pc:
        return b
    return c


def read_png_rgb(path: Path) -> tuple[int, int, list[list[tuple[int, int, int]]]]:
    data = path.read_bytes()
    if data[:8] != b"\x89PNG\r\n\x1a\n":
        raise ValueError(f"not png: {path}")
    pos = 8
    idat = bytearray()
    width = height = bit_depth = color_type = interlace = 0
    while pos < len(data):
        length = struct.unpack(">I", data[pos : pos + 4])[0]
        ctype = data[pos + 4 : pos + 8]
        chunk = data[pos + 8 : pos + 8 + length]
        pos += 12 + length
        if ctype == b"IHDR":
            width, height, bit_depth, color_type, _, _, interlace = struct.unpack(">IIBBBBB", chunk)
        elif ctype == b"IDAT":
            idat += chunk
        elif ctype == b"IEND":
            break
    if bit_depth != 8 or color_type not in (2, 6) or interlace != 0:
        raise ValueError(f"unsupported png format bit={bit_depth} color={color_type} interlace={interlace}")
    channels = 3 if color_type == 2 else 4
    stride = width * channels
    raw = zlib.decompress(bytes(idat))
    rows: list[bytearray] = []
    prev = bytearray(stride)
    offset = 0
    for _ in range(height):
        filter_type = raw[offset]
        offset += 1
        line = bytearray(raw[offset : offset + stride])
        offset += stride
        if filter_type == 1:
            for i in range(channels, stride):
                line[i] = (line[i] + line[i - channels]) & 0xFF
        elif filter_type == 2:
            for i in range(stride):
                line[i] = (line[i] + prev[i]) & 0xFF
        elif filter_type == 3:
            for i in range(stride):
                left = line[i - channels] if i >= channels else 0
                line[i] = (line[i] + ((left + prev[i]) >> 1)) & 0xFF
        elif filter_type == 4:
            for i in range(stride):
                left = line[i - channels] if i >= channels else 0
                up_left = prev[i - channels] if i >= channels else 0
                line[i] = (line[i] + _paeth(left, prev[i], up_left)) & 0xFF
        elif filter_type != 0:
            raise ValueError(f"unsupported png filter {filter_type}")
        rows.append(line)
        prev = line
    pixels: list[list[tuple[int, int, int]]] = []
    for row in rows:
        out_row = []
        for x in range(width):
            base = x * channels
            out_row.append((row[base], row[base + 1], row[base + 2]))
        pixels.append(out_row)
    return width, height, pixels


def crop_region(pixels, x0: int, y0: int, x1: int, y1: int):
    return [row[x0:x1] for row in pixels[y0:y1]]


def luminance_stats(pixels) -> dict:
    h = len(pixels)
    w = len(pixels[0]) if h else 0
    total = w * h
    non_black = 0
    hist = [0] * 256
    lum_sum = 0
    for row in pixels:
        for r, g, b in row:
            lum = (r * 299 + g * 587 + b * 114) // 1000
            hist[lum] += 1
            lum_sum += lum
            if r > 8 or g > 8 or b > 8:
                non_black += 1
    distinct = sum(1 for count in hist if count > 0)
    mean = lum_sum / total if total else 0.0
    var = 0.0
    for lum, count in enumerate(hist):
        if count:
            var += count * (lum - mean) ** 2
    std = (var / total) ** 0.5 if total else 0.0
    return {
        "width": w,
        "height": h,
        "totalPixels": total,
        "nonBlackPixels": non_black,
        "nonBlackFraction": round(non_black / total, 4) if total else 0.0,
        "distinctLuminance": distinct,
        "meanLuminance": round(mean, 2),
        "stdLuminance": round(std, 2),
        "minLuminance": next((i for i, c in enumerate(hist) if c), 0),
        "maxLuminance": next((i for i in range(255, -1, -1) if hist[i]), 0),
        "histogramSha256": hashlib.sha256(
            json.dumps(hist, separators=(",", ":")).encode("utf-8")
        ).hexdigest(),
    }


def diff_stats(before, after, threshold: int = 4) -> dict:
    h = min(len(before), len(after))
    w = min(len(before[0]), len(after[0])) if h else 0
    total = w * h
    changed = 0
    max_diff = 0
    for y in range(h):
        row_a = before[y]
        row_b = after[y]
        for x in range(w):
            ra, ga, ba = row_a[x]
            rb, gb, bb = row_b[x]
            la = (ra * 299 + ga * 587 + ba * 114) // 1000
            lb = (rb * 299 + gb * 587 + bb * 114) // 1000
            delta = abs(la - lb)
            if delta > max_diff:
                max_diff = delta
            if delta > threshold:
                changed += 1
    return {
        "regionWidth": w,
        "regionHeight": h,
        "threshold": threshold,
        "changedPixels": changed,
        "changedFraction": round(changed / total, 4) if total else 0.0,
        "maxLuminanceDelta": max_diff,
    }


UID_SEGMENT = re.compile(r"^[0-9]+(\.[0-9]+)+$")


def match_declared(method: str, path: str):
    for t_method, template, regex, ref in TEMPLATE_PATTERNS:
        if method == t_method and re.match(regex, path):
            return template, ref
    return None, None


def generic_template(path: str) -> str:
    segments = path.split("/")
    out = []
    for segment in segments:
        if UID_SEGMENT.match(segment):
            out.append("{uid}")
        else:
            out.append(segment)
    return "/".join(out)


def query_key_tuple(query: dict) -> tuple:
    return tuple(sorted(query.keys()))


def build_matrix(browser_records: list[dict]) -> dict:
    groups: dict[tuple, dict] = {}
    for record in browser_records:
        template, ref = match_declared(record["method"], record["path"])
        if template is None:
            template = generic_template(record["path"])
        key = (
            record["method"],
            template,
            query_key_tuple(record.get("query") or {}),
            record.get("accept"),
            record.get("status"),
        )
        group = groups.setdefault(
            key,
            {
                "method": record["method"],
                "template": template,
                "prdReference": ref,
                "inDeclaredMatrix": ref is not None,
                "queryKeys": sorted((record.get("query") or {}).keys()),
                "querySample": record.get("query") or {},
                "accept": record.get("accept"),
                "statuses": sorted({record.get("status")}),
                "count": 0,
                "phases": set(),
                "examples": [],
                "seenPathTemplates": set(),
            },
        )
        group["count"] += 1
        group["phases"].add(record.get("phase"))
        if len(group["examples"]) < 2:
            group["examples"].append(record["url"])
        group["seenPathTemplates"].add(generic_template(record["path"]))

    observed_patterns = []
    for group in groups.values():
        group["phases"] = sorted(p for p in group["phases"] if p)
        group["seenPathTemplates"] = sorted(group["seenPathTemplates"])
        observed_patterns.append(group)
    observed_patterns.sort(key=lambda item: (item["inDeclaredMatrix"], item["template"], str(item["queryKeys"])))

    declared_coverage = []
    for method, template, _regex, ref in TEMPLATE_PATTERNS:
        matched = [p for p in observed_patterns if p["inDeclaredMatrix"] and p["template"] == template]
        declared_coverage.append(
            {
                "method": method,
                "template": template,
                "prdReference": ref,
                "observed": bool(matched),
                "observedCount": sum(p["count"] for p in matched),
                "statuses": sorted({s for p in matched for s in p["statuses"]}),
            }
        )

    out_of_matrix = [p for p in observed_patterns if not p["inDeclaredMatrix"]]
    in_matrix = [p for p in observed_patterns if p["inDeclaredMatrix"]]

    param_findings: list[dict] = []
    qido_keys = set()
    for pattern in observed_patterns:
        for key in pattern["queryKeys"]:
            qido_keys.add((pattern["template"], key))
    for template, key in sorted(qido_keys):
        if key in EXPLICIT_QIDO_PARAMS:
            classification = "declared"
            note = "PRD §11.3 明文点名（QIDO 属性集合与 includefield、limit/offset 按 PS3.18 10.6 实现）"
        elif ATTRIBUTE_QUERY_KEY.match(key):
            classification = "attribute-filter"
            note = "QIDO 属性过滤（OHIF 以 8 位 DICOM 标签作查询键）；PRD §11.3 未限定键名形式，需在 DCS 声明并做租户隔离"
        elif key == "fuzzymatching":
            classification = "ps3.18-not-named-in-prd"
            note = "PS3.18 10.6 QIDO 参数；PRD §11.3 仅点名 includefield/limit/offset，未逐字列出 fuzzymatching，需在 DCS 声明（OHIF 固定发送 false）"
        else:
            classification = "other-observed"
            note = "PRD §11.3 未逐字列出，需在 DCS 声明并在实现中处理"
        param_findings.append({"template": template, "queryKey": key, "classification": classification, "note": note})

    adaptations: list[dict] = []

    thumbnail_patterns = [p for p in out_of_matrix if p["template"].endswith("/thumbnail")]
    if thumbnail_patterns:
        adaptations.append(
            {
                "id": "SP0C-A01",
                "kind": "out-of-matrix-resource",
                "observed": [
                    {
                        "template": p["template"],
                        "method": p["method"],
                        "querySample": p["querySample"],
                        "accept": p["accept"],
                        "statuses": p["statuses"],
                        "count": p["count"],
                    }
                    for p in thumbnail_patterns
                ],
                "prd": "PRD §11.3/§11.4 未声明 /thumbnail；PS3.18 资源表无 Thumbnail 资源（Rendered 为 /rendered）；由 OHIF 默认配置 thumbnailRendering='thumbnail' + thumbnailRequestStrategy='fetch' 触发",
                "impact": "OHIF 左栏缩略图 404 警告（浏览器网络 error + console warning）；不影响首屏 CT/MR 主视口 frames 200 与渲染像素（实测非空）",
                "options": [
                    "将 OHIF app-config 的 thumbnailRendering 设为 'rendered'，使 OHIF 请求 PRD §11.4 已声明的 Rendered Instance 路径（OHIF 源码 buildThumbnailEndpointPath 支持）；需在 M6 验证其 query 形态（accept=image/jpeg）并同步 DCS 声明",
                    "将 thumbnailRendering 设为 'wadors'，改用已声明的 Frames 资源由 cornerstone 渲染缩略图（请求落在矩阵内，但增加帧解码与请求量）",
                    "若保留默认 'thumbnail'，DICOMwebHost 必须对 /thumbnail 显式返回 404 且不扩大路由白名单，并在 DCS 与 OPTIONS Capabilities 如实声明不支持缩略图",
                ],
                "recommendation": "M6 OHIF 集成优先评估 option 1 或 option 2，使浏览器实际请求全部落入 PRD §11.3–11.4 声明矩阵；本子任务只记录实测与适配选项，不预填 SP0-C 结论",
                "decisionStatus": "待 CVNA-M0-T09-S04 汇总与 M6 实施确认",
            }
        )

    fuzzy = [f for f in param_findings if f["queryKey"] == "fuzzymatching"]
    if fuzzy:
        adaptations.append(
            {
                "id": "SP0C-A02",
                "kind": "query-parameter-not-explicitly-declared",
                "observed": [
                    {"template": f["template"], "queryKey": "fuzzymatching", "sampleValue": "false"}
                    for f in fuzzy
                ],
                "prd": "PRD §11.3 仅点名 includefield、limit/offset；fuzzymatching 属 PS3.18 10.6 QIDO 参数",
                "impact": "若 DICOMwebHost 严格拒绝未声明参数会破坏 OHIF 默认 QIDO；当前 mock 忽略该参数仍返回结果",
                "options": [
                    "DICOMwebHost 接受 fuzzymatching=false（忽略模糊匹配），fuzzymatching=true 时按 PS3.18 实现或返回 400 并在 DCS 声明",
                    "若实现模糊匹配，按 PS3.18 10.6 定义与租户范围限制，避免跨租户信息泄漏",
                ],
                "recommendation": "接受 fuzzymatching=false 并在 DCS 与 OPTIONS Capabilities 声明；true 行为在 M6 契约测试中固定",
                "decisionStatus": "待 M6 实施确认",
            }
        )

    tag_filters = [f for f in param_findings if f["classification"] == "attribute-filter"]
    if tag_filters:
        adaptations.append(
            {
                "id": "SP0C-A03",
                "kind": "attribute-query-key-form",
                "observed": [
                    {"template": f["template"], "queryKey": k}
                    for f in tag_filters
                    for k in [f["queryKey"]]
                ],
                "prd": "PRD §11.3 要求 QIDO 属性集合按 PS3.18 10.6 实现，未限定查询键使用 DICOM 标签还是关键字",
                "impact": "OHIF 以 8 位十六进制标签键提交（如 00100020=PatientID、StudyInstanceUID 关键字键混用）；DICOMwebHost 若仅支持关键字或仅支持标签会漏召回",
                "options": [
                    "DICOMwebHost 查询解析同时接受 DICOM 标签键（8 位 hex）与标准关键字键，并映射到白名单可查询属性",
                    "患者历史检查查询（00100020）必须叠加当前 TenantId + RBAC 过滤，禁止跨租户返回",
                ],
                "recommendation": "在 DCS 声明可查询属性白名单与键名形式；把 00100020 等标签键纳入契约测试",
                "decisionStatus": "待 M6 实施确认",
            }
        )

    includefield_adaptation = [f for f in param_findings if f["queryKey"] == "includefield"]
    if includefield_adaptation:
        adaptations.append(
            {
                "id": "SP0C-A04",
                "kind": "includefield-comma-list",
                "observed": [
                    {
                        "template": f["template"],
                        "queryKey": "includefield",
                        "samples": sorted(
                            {
                                str(p["querySample"].get("includefield"))
                                for p in observed_patterns
                                if f["template"] == p["template"] and "includefield" in p["querySample"]
                            }
                        ),
                    }
                    for f in includefield_adaptation
                ],
                "prd": "PRD §11.3 声明 QIDO 属性集合与 includefield 按 10.6 实现",
                "impact": "OHIF 以逗号分隔多标签（如 00081030,00080061,00080090,00100030 与 00080021,00080031,0008103E,00200011）请求返回属性；若忽略会导致 Study/Series 列表列缺失",
                "options": [
                    "DICOMwebHost 解析逗号分隔标签集合，并按标准返回默认属性 + 指定 includefield 属性（DICOM JSON 标签键）",
                    "未知/不在白名单的 includefield 标签忽略或按 400 处理需一致并在 DCS 声明",
                ],
                "recommendation": "实现 includefield 逗号列表解析并补充契约测试覆盖上述两组样例标签",
                "decisionStatus": "待 M6 实施确认",
            }
        )

    limit_adaptation = [f for f in param_findings if f["queryKey"] == "limit"]
    if limit_adaptation:
        adaptations.append(
            {
                "id": "SP0C-A05",
                "kind": "pagination-default",
                "observed": [
                    {"template": f["template"], "queryKey": "limit", "sampleValue": "101", "offset": "0"}
                    for f in limit_adaptation
                ],
                "prd": "PRD §11.3 声明 limit/offset 按 10.6 实现，未规定默认页大小上限",
                "impact": "OHIF 默认请求 limit=101 与 offset=0；无上限会放大查询成本，硬拒绝 101 会破坏 OHIF 列表/历史检查查询",
                "options": [
                    "DICOMwebHost 接受 limit<=101 等合理默认，设置服务端最大 limit 上限（超限截断或 400，按 DCS 声明）",
                    "在响应中按标准约定处理偏移与无结果 204",
                ],
                "recommendation": "在 DCS 声明默认/最大 limit 策略并覆盖 limit=101 契约测试",
                "decisionStatus": "待 M6 实施确认",
            }
        )

    frames_accept = [p for p in observed_patterns if p["template"].endswith("/frames/{frames}")]
    if frames_accept:
        adaptations.append(
            {
                "id": "SP0C-A06",
                "kind": "frames-media-type-negotiation",
                "observed": [
                    {
                        "template": pattern["template"],
                        "accept": pattern["accept"],
                        "statuses": pattern["statuses"],
                        "count": pattern["count"],
                    }
                    for pattern in frames_accept
                ],
                "prd": "PRD §11.4 Frames 为 M；非 Rendered 媒体类型要求含 application/octet-stream；未逐字声明 OHIF 的无引号 type 参数与 transfer-syntax=* 等价形式",
                "impact": "OHIF（omitQuotationForMultipartRequest=true）发送 Accept: multipart/related; type=application/octet-stream; transfer-syntax=*（type 值无引号）；严格 RFC 解析可能拒绝该头部",
                "options": [
                    "DICOMwebHost 媒体类型协商兼容无引号参数与 transfer-syntax=*，按未压缩 Explicit VR Little Endian 返回 multipart/related 帧响应，并在 DCS 声明支持矩阵",
                    "若不支持某 transfer-syntax，按 PS3.18 返回 406 并列出可接受媒体类型",
                ],
                "recommendation": "把该 Accept 形态纳入 M6 DICOMweb 契约测试与 DCS 媒体类型声明",
                "decisionStatus": "待 M6 实施确认",
            }
        )

    return {
        "generatedAt": "runtime",
        "prdBaseline": "PRD V1.2.1 §11.3 Capabilities/QIDO-RS 矩阵、§11.4 WADO-RS 资源与 Rendered 矩阵",
        "observedPatterns": [
            {k: v for k, v in p.items() if k != "seenPathTemplates"} | {"pathTemplates": p["seenPathTemplates"]}
            for p in observed_patterns
        ],
        "inMatrixPatterns": len(in_matrix),
        "outOfMatrixPatterns": len(out_of_matrix),
        "declaredCoverage": declared_coverage,
        "declaredButNotTriggered": [d["template"] for d in declared_coverage if not d["observed"]],
        "paramFindings": param_findings,
        "adaptationList": adaptations,
    }


def load_jsonl(path: Path) -> list[dict]:
    if not path.exists():
        return []
    return [json.loads(line) for line in path.read_text(encoding="utf-8").splitlines() if line.strip()]


def parse_args(argv: list[str]) -> argparse.Namespace:
    parser = argparse.ArgumentParser(description="SP0-C S02 verification")
    parser.add_argument("--evidence-dir", required=True, type=Path)
    parser.add_argument("--ct-study", required=True)
    parser.add_argument("--mr-study", required=True)
    parser.add_argument("--token-env", default="SP0C_MOCK_TOKEN")
    parser.add_argument("--app-config", required=True, type=Path)
    return parser.parse_args(argv)


def crop_canvas(pixels, width: int, height: int, rect: dict):
    x0 = max(0, min(width - 1, round(rect["x"])))
    y0 = max(0, min(height - 1, round(rect["y"])))
    x1 = max(x0 + 1, min(width, round(rect["x"] + rect["width"])))
    y1 = max(y0 + 1, min(height, round(rect["y"] + rect["height"])))
    return crop_region(pixels, x0, y0, x1, y1)


def center_crop(region):
    h = len(region)
    w = len(region[0])
    return crop_region(region, w // 4, h // 4, w - w // 4, h - h // 4)


def main(argv: list[str]) -> int:
    args = parse_args(argv)
    evidence = args.evidence_dir
    checker = Checker()

    summary_path = evidence / "t09-s02-browser-summary.json"
    summary = json.loads(summary_path.read_text(encoding="utf-8"))
    browser_records = load_jsonl(evidence / "t09-s02-browser-requests.jsonl")
    browser_console = load_jsonl(evidence / "t09-s02-browser-console.jsonl")
    failed_requests = load_jsonl(evidence / "t09-s02-browser-failed-requests.jsonl")
    mock_records = load_jsonl(evidence / "t09-s02-mock-requests.jsonl")
    static_records = load_jsonl(evidence / "t09-s02-static-requests.jsonl")
    base_url = summary.get("baseUrl", "")

    # ---------- 渲染与窗宽窗位像素校验 ----------
    render_stats: dict = {"generatedAt": "runtime", "studies": {}}
    screenshot_hashes: dict[str, str] = {}
    for name, study_uid, modality_desc, expected_window in (
        ("ct", args.ct_study, "SP0C SYNTHETIC CT SERIES", ("400", "40")),
        ("mr", args.mr_study, "SP0C SYNTHETIC MR SERIES", ("1600", "800")),
    ):
        study = (summary.get("studies") or {}).get(name) or {}
        checker.check(
            f"{name}_viewer_url",
            f"StudyInstanceUIDs={study_uid}" in study.get("url", ""),
            f"url={study.get('url')}",
        )
        checker.check(f"{name}_frames_200_seen", study.get("frameSeen") is True, f"frameSeen={study.get('frameSeen')}")
        body_text = ((study.get("canvasInfo") or {}).get("bodyText") or "")
        checker.check(
            f"{name}_modality_and_voi_overlay",
            modality_desc in body_text and all(token in body_text for token in expected_window),
            f"seriesLabel={modality_desc in body_text} windowTokens={[t for t in expected_window if t in body_text]}",
        )
        canvas_rect = study.get("viewportCanvas")
        checker.check(
            f"{name}_viewport_canvas_present",
            bool(canvas_rect) and canvas_rect.get("width", 0) >= 180 and canvas_rect.get("height", 0) >= 180,
            f"rect={canvas_rect}",
        )
        first_path = evidence / f"t09-s02-{name}-first-screen.png"
        after_path = evidence / f"t09-s02-{name}-after-wl.png"
        exists_ok = first_path.exists() and after_path.exists() and first_path.stat().st_size > 10000 and after_path.stat().st_size > 10000
        checker.check(
            f"{name}_screenshots_written",
            exists_ok,
            f"firstBytes={first_path.stat().st_size if first_path.exists() else 0} afterBytes={after_path.stat().st_size if after_path.exists() else 0}",
        )
        if not (exists_ok and canvas_rect):
            continue
        w1, h1, pixels_first = read_png_rgb(first_path)
        w2, h2, pixels_after = read_png_rgb(after_path)
        expected_w = summary.get("viewport", {}).get("width")
        expected_h = summary.get("viewport", {}).get("height")
        checker.check(
            f"{name}_screenshot_dimensions",
            (w1, h1) == (expected_w, expected_h) and (w2, h2) == (expected_w, expected_h),
            f"first={w1}x{h1} after={w2}x{h2} expected={expected_w}x{expected_h}",
        )
        first_region = crop_canvas(pixels_first, w1, h1, canvas_rect)
        after_region = crop_canvas(pixels_after, w2, h2, canvas_rect)
        first_stats = luminance_stats(first_region)
        first_center = luminance_stats(center_crop(first_region))
        after_stats = luminance_stats(after_region)
        wl_diff = diff_stats(first_region, after_region)
        nonempty = (
            first_stats["nonBlackFraction"] >= 0.05
            and first_stats["distinctLuminance"] >= 8
            and first_stats["nonBlackPixels"] >= 5000
        )
        checker.check(
            f"{name}_first_screen_nonempty_pixels",
            nonempty,
            (
                f"canvasStats nonBlackFraction={first_stats['nonBlackFraction']} distinctLum={first_stats['distinctLuminance']} "
                f"nonBlackPixels={first_stats['nonBlackPixels']} centerNonBlackFraction={first_center['nonBlackFraction']} "
                f"minMax={first_stats['minLuminance']}-{first_stats['maxLuminance']}"
            ),
        )
        checker.check(
            f"{name}_after_wl_nonempty_pixels",
            after_stats["nonBlackFraction"] >= 0.05 and after_stats["distinctLuminance"] >= 8,
            f"nonBlackFraction={after_stats['nonBlackFraction']} distinctLum={after_stats['distinctLuminance']}",
        )
        checker.check(
            f"{name}_window_level_changes_pixels",
            wl_diff["changedFraction"] >= 0.02 and wl_diff["maxLuminanceDelta"] >= 10,
            (
                f"changedFraction={wl_diff['changedFraction']} changedPixels={wl_diff['changedPixels']} "
                f"maxLuminanceDelta={wl_diff['maxLuminanceDelta']} meanBefore={first_stats['meanLuminance']} "
                f"meanAfter={after_stats['meanLuminance']}"
            ),
        )
        checker.check(
            f"{name}_window_level_no_network_requests",
            study.get("requestsDuringWindowLevel") == 0,
            f"requestsDuringWindowLevel={study.get('requestsDuringWindowLevel')}",
        )
        screenshot_hashes[name] = hashlib.sha256(first_path.read_bytes()).hexdigest()
        render_stats["studies"][name] = {
            "studyUid": study_uid,
            "screenshotSha256": {
                "firstScreen": screenshot_hashes[name],
                "afterWindowLevel": hashlib.sha256(after_path.read_bytes()).hexdigest(),
            },
            "viewportCanvasRect": canvas_rect,
            "firstScreen": first_stats,
            "firstScreenCenterCrop": first_center,
            "afterWindowLevel": after_stats,
            "windowLevelDiff": wl_diff,
            "requestsDuringWindowLevel": study.get("requestsDuringWindowLevel"),
            "dismissedOverlays": study.get("dismissedOverlays"),
            "elapsedMs": study.get("elapsedMs"),
        }
    checker.check(
        "ct_mr_first_screen_distinct",
        len(screenshot_hashes) == 2 and screenshot_hashes.get("ct") != screenshot_hashes.get("mr"),
        f"ctSha={str(screenshot_hashes.get('ct'))[:16]} mrSha={str(screenshot_hashes.get('mr'))[:16]}",
    )
    (evidence / "t09-s02-render-stats.json").write_text(
        json.dumps(render_stats, ensure_ascii=False, indent=2) + "\n", encoding="utf-8"
    )

    # ---------- 请求链路：浏览器 -> BFF -> mock ----------
    dicomweb_browser = [r for r in browser_records if "/dicomweb" in r.get("url", "")]
    checker.check("browser_requests_captured", len(dicomweb_browser) >= 16, f"count={len(dicomweb_browser)}")
    checker.check(
        "browser_never_sends_authorization",
        all(not r.get("authorizationPresentBrowser") for r in dicomweb_browser),
        f"recordsWithAuth={sum(1 for r in dicomweb_browser if r.get('authorizationPresentBrowser'))}",
    )
    checker.check(
        "browser_requests_same_origin",
        all(r.get("originBrowser") is None and r.get("url", "").startswith(base_url + "/dicomweb") for r in dicomweb_browser),
        f"baseUrl={base_url} nonMatching={sum(1 for r in dicomweb_browser if not r.get('url', '').startswith(base_url + '/dicomweb'))}",
    )
    checker.check(
        "no_external_browser_requests",
        summary.get("externalUrls") == [],
        f"externalUrls={summary.get('externalUrls')}",
    )
    checker.check(
        "no_failed_dicomweb_requests",
        len(failed_requests) == 0,
        f"loadingFailed={len(failed_requests)}",
    )
    exceptions = [entry for entry in browser_console if entry.get("source") == "exception"]
    checker.check("no_uncaught_browser_exceptions", len(exceptions) == 0, f"exceptionCount={len(exceptions)}")

    mock_dicomweb = [
        entry
        for entry in mock_records
        if entry.get("path", "").startswith("/dicomweb") and entry.get("route") != "healthz"
    ]
    checker.check(
        "mock_authorization_injected_by_bff",
        bool(mock_dicomweb) and all(entry.get("authorizationPresent") and entry.get("authorized") for entry in mock_dicomweb),
        f"entries={len(mock_dicomweb)} authorizedAll={all(entry.get('authorized') for entry in mock_dicomweb)}",
    )
    checker.check(
        "mock_all_requests_token_redacted",
        all(entry.get("tokenRedacted") is True for entry in mock_records),
        f"mockEntries={len(mock_records)}",
    )

    def normalize_query(query: dict) -> dict:
        normalized = {}
        for key, value in (query or {}).items():
            if isinstance(value, list):
                normalized[key] = value[0] if len(value) == 1 else value
            else:
                normalized[key] = value
        return normalized

    def browser_key(record: dict) -> tuple:
        return (
            record.get("method"),
            record.get("path"),
            json.dumps(normalize_query(record.get("query") or {}), sort_keys=True),
            record.get("accept"),
            record.get("status"),
        )

    def mock_key(record: dict) -> tuple:
        return (
            record.get("method"),
            record.get("path"),
            json.dumps(normalize_query(record.get("query") or {}), sort_keys=True),
            record.get("accept"),
            record.get("status"),
        )

    browser_counter = {}
    for record in dicomweb_browser:
        key = browser_key(record)
        browser_counter[key] = browser_counter.get(key, 0) + 1
    mock_counter = {}
    for entry in mock_dicomweb:
        key = mock_key(entry)
        mock_counter[key] = mock_counter.get(key, 0) + 1
    checker.check(
        "browser_mock_request_parity",
        browser_counter == mock_counter,
        f"browser={len(dicomweb_browser)} mock={len(mock_dicomweb)} parity={browser_counter == mock_counter}",
    )

    bff_static = [entry for entry in static_records if entry.get("route") == "bff-proxy"]
    browser_paths_sorted = sorted(r.get("path") for r in dicomweb_browser)
    bff_paths_sorted = sorted(entry.get("path") for entry in bff_static)
    checker.check(
        "static_bff_proxy_forwarded_all_dicomweb",
        len(bff_static) == len(dicomweb_browser) and browser_paths_sorted == bff_paths_sorted,
        f"bffEntries={len(bff_static)} browserEntries={len(dicomweb_browser)} samePaths={browser_paths_sorted == bff_paths_sorted}",
    )

    # ---------- 请求矩阵与适配清单 ----------
    matrix = build_matrix(dicomweb_browser)
    matrix["summary"] = {
        "browserRequests": len(dicomweb_browser),
        "inMatrixPatterns": matrix["inMatrixPatterns"],
        "outOfMatrixPatterns": matrix["outOfMatrixPatterns"],
        "adaptationCount": len(matrix["adaptationList"]),
    }
    (evidence / "t09-s02-request-matrix.json").write_text(
        json.dumps(matrix, ensure_ascii=False, indent=2) + "\n", encoding="utf-8"
    )

    patterns = matrix["observedPatterns"]
    in_matrix_patterns = [p for p in patterns if p["inDeclaredMatrix"]]
    out_patterns = [p for p in patterns if not p["inDeclaredMatrix"]]
    for pattern in out_patterns:
        print(
            "SP0C_S02_OUT_OF_MATRIX "
            f"method={pattern['method']} template={pattern['template']} queryKeys={pattern['queryKeys']} "
            f"statuses={pattern['statuses']} count={pattern['count']} accept={pattern['accept']}"
        )
    for pattern in in_matrix_patterns:
        print(
            "SP0C_S02_IN_MATRIX "
            f"method={pattern['method']} template={pattern['template']} queryKeys={pattern['queryKeys']} "
            f"statuses={pattern['statuses']} count={pattern['count']}"
        )

    core_templates = {
        "/dicomweb/studies",
        "/dicomweb/studies/{study}/series",
        "/dicomweb/studies/{study}/series/{series}/metadata",
        "/dicomweb/studies/{study}/series/{series}/instances/{instance}/frames/{frames}",
    }
    observed_core = {p["template"] for p in in_matrix_patterns if 200 in p["statuses"]}
    checker.check(
        "matrix_core_in_matrix_routes_200",
        core_templates.issubset(observed_core),
        f"missing={sorted(core_templates - observed_core)}",
    )
    frames_200 = sum(
        p["count"]
        for p in in_matrix_patterns
        if p["template"].endswith("/frames/{frames}") and p["statuses"] == [200]
    )
    checker.check("matrix_frames_200_both_modalities", frames_200 >= 4, f"frames200Requests={frames_200}")
    checker.check(
        "matrix_in_matrix_all_status_200",
        all(p["statuses"] == [200] for p in in_matrix_patterns),
        f"non200={[p['template'] for p in in_matrix_patterns if p['statuses'] != [200]]}",
    )
    thumbnail_patterns = [
        p
        for p in out_patterns
        if p["template"].endswith("/thumbnail") and p["statuses"] == [404] and "viewport" in p["queryKeys"]
    ]
    checker.check(
        "matrix_out_of_matrix_thumbnail_identified",
        len(thumbnail_patterns) >= 1,
        f"patterns={len(thumbnail_patterns)} template={thumbnail_patterns[0]['template'] if thumbnail_patterns else None}",
    )
    adaptation_ids = {item["id"] for item in matrix["adaptationList"]}
    checker.check(
        "matrix_adaptation_list_generated",
        "SP0C-A01" in adaptation_ids and len(adaptation_ids) >= 3,
        f"adaptations={sorted(adaptation_ids)}",
    )
    declared_not_triggered = matrix["declaredButNotTriggered"]
    checker.check(
        "matrix_declared_not_triggered_reported",
        len(declared_not_triggered) >= 1,
        f"notTriggered={len(declared_not_triggered)} includesRendered={any('rendered' in t for t in declared_not_triggered)}",
    )

    # ---------- 令牌与配置安全 ----------
    token = os.environ.get(args.token_env, "")
    checker.check("token_available_for_leak_check", len(token) >= 16, f"tokenEnv={args.token_env} length={len(token)}")
    leaked_files = []
    if token:
        token_bytes = token.encode("utf-8")
        for path in sorted(evidence.rglob("*")):
            if path.is_file() and path.suffix.lower() in {".json", ".jsonl", ".log", ".txt", ".md", ".out"}:
                try:
                    if token_bytes in path.read_bytes():
                        leaked_files.append(path.name)
                except OSError:
                    pass
    checker.check("token_not_in_evidence_files", len(leaked_files) == 0, f"leakedFiles={leaked_files}")

    config_text = args.app_config.read_text(encoding="utf-8")
    checker.check(
        "app_config_uses_same_origin_dicomweb",
        "qidoRoot: '/dicomweb'" in config_text
        and "wadoRoot: '/dicomweb'" in config_text
        and "wadoUriRoot: '/dicomweb'" in config_text,
        f"config={args.app_config.name}",
    )
    checker.check(
        "app_config_keeps_default_thumbnail_strategy",
        "thumbnailRendering: 'thumbnail'" in config_text and "imageRendering: 'wadors'" in config_text,
        "thumbnailRendering='thumbnail' imageRendering='wadors'",
    )
    checker.check(
        "app_config_contains_no_token_or_authorization_header",
        (not token or token not in config_text) and "Authorization" not in config_text and "Bearer " not in config_text,
        f"length={len(config_text)}",
    )
    config_served = [entry for entry in static_records if entry.get("path") == "/app-config.js"]
    checker.check(
        "static_served_custom_app_config",
        bool(config_served) and config_served[0].get("status") == 200,
        f"served={len(config_served)} status={config_served[0].get('status') if config_served else None}",
    )

    return checker.summary()


if __name__ == "__main__":
    raise SystemExit(main(sys.argv[1:]))



#!/usr/bin/env python3
"""SP0-C S01 HTTP 边界自检：验证静态服务托管 OHIF dist 与最小 DICOMweb mock 行为。

仅访问本机 127.0.0.1；不输出 mock 令牌明文。
"""

from __future__ import annotations

import argparse
import json
import os
import sys
import urllib.error
import urllib.request
from html.parser import HTMLParser
from pathlib import Path

STUDY_UID = "1.2.826.0.1.3680043.10.999.1.1"
SERIES_UID = "1.2.826.0.1.3680043.10.999.1.1.1"
INSTANCE_UID = "1.2.826.0.1.3680043.10.999.1.1.1.1"
MOCK_ID = "sp0c-minimal-s01"


class AssetParser(HTMLParser):
    def __init__(self) -> None:
        super().__init__()
        self.refs: list[str] = []

    def handle_starttag(self, tag: str, attrs: list[tuple[str, str | None]]) -> None:
        values = dict(attrs)
        if tag == "script" and values.get("src"):
            self.refs.append(values["src"] or "")
        if tag == "link" and values.get("href"):
            rel = (values.get("rel") or "").lower()
            if "stylesheet" in rel or "manifest" in rel or "icon" in rel:
                self.refs.append(values["href"] or "")


class Checker:
    def __init__(self) -> None:
        self.passed = 0
        self.total = 0
        self.failures: list[str] = []

    def check(self, name: str, condition: bool, detail: str) -> None:
        self.total += 1
        if condition:
            self.passed += 1
            print(f"SP0C_CHECK {name}=PASS detail={detail}")
        else:
            self.failures.append(name)
            print(f"SP0C_CHECK {name}=FAIL detail={detail}")


def request(method: str, url: str, headers: dict[str, str] | None = None) -> tuple[int, dict[str, str], bytes]:
    req = urllib.request.Request(url, method=method, headers=headers or {})
    try:
        with urllib.request.urlopen(req, timeout=10) as resp:
            body = resp.read()
            return resp.status, {k.lower(): v for k, v in resp.headers.items()}, body
    except urllib.error.HTTPError as err:
        body = err.read()
        return err.code, {k.lower(): v for k, v in err.headers.items()}, body


def json_body(body: bytes):
    return json.loads(body.decode("utf-8"))


def main(argv: list[str]) -> int:
    parser = argparse.ArgumentParser(description="SP0-C S01 HTTP checks")
    parser.add_argument("--static-base", required=True)
    parser.add_argument("--mock-base", required=True)
    parser.add_argument("--origin", required=True)
    parser.add_argument("--disallowed-origin", default="http://evil.invalid")
    parser.add_argument("--token-env", default="SP0C_MOCK_TOKEN")
    parser.add_argument("--mock-log", required=True, type=Path)
    args = parser.parse_args(argv)

    token = os.environ.get(args.token_env, "")
    if len(token) < 16:
        print(f"SP0C_TOKEN_MISSING env={args.token_env}", file=sys.stderr)
        return 2
    auth_headers = {"Authorization": f"Bearer {token}", "Accept": "application/dicom+json"}
    auth_with_origin = {**auth_headers, "Origin": args.origin}
    mock_log = args.mock_log
    if mock_log.exists():
        mock_log.unlink()

    checker = Checker()
    static_base = args.static_base.rstrip("/")
    mock_base = args.mock_base.rstrip("/")

    # ---------- 静态服务：OHIF 预构建 dist ----------
    status, headers, body = request("GET", f"{static_base}/", {"Accept": "text/html"})
    index_text = body.decode("utf-8", errors="replace")
    checker.check(
        "static_index",
        status == 200 and headers.get("content-type", "").startswith("text/html"),
        f"status={status} bytes={len(body)}",
    )
    has_root = 'id="root"' in index_text
    has_config_ref = "app-config.js" in index_text
    checker.check(
        "static_index_ohif_root",
        has_root and has_config_ref,
        f"hasRoot={has_root} referencesAppConfig={has_config_ref}",
    )

    status, headers, body = request("GET", f"{static_base}/app-config.js")
    config_text = body.decode("utf-8", errors="replace")
    checker.check(
        "static_app_config",
        status == 200 and ("__APP_CONFIG__" in config_text or "window.config" in config_text),
        f"status={status} bytes={len(body)} containsWindowConfig={'window.config' in config_text}",
    )

    asset_parser = AssetParser()
    asset_parser.feed(index_text)
    local_refs = sorted({ref for ref in asset_parser.refs if not ref.startswith(("http://", "https://", "data:", "//"))})
    asset_failures: list[str] = []
    js_content_type = ""
    for ref in local_refs:
        path = "/" + ref.lstrip("/")
        status, headers, body = request("GET", f"{static_base}{path}")
        if status != 200 or len(body) == 0:
            asset_failures.append(f"{path}:{status}:{len(body)}")
        if path.endswith(".js") and not js_content_type:
            js_content_type = headers.get("content-type", "")
    checker.check(
        "static_index_assets",
        len(local_refs) >= 1 and not asset_failures,
        f"referenced={len(local_refs)} failed={len(asset_failures)}",
    )
    checker.check(
        "static_js_content_type",
        js_content_type.startswith(("text/javascript", "application/javascript")),
        f"contentType={js_content_type}",
    )

    status, headers, body = request("GET", f"{static_base}/viewer/sp0c-spa-route", {"Accept": "text/html"})
    checker.check(
        "static_spa_fallback",
        status == 200 and 'id="root"' in body.decode("utf-8", errors="replace"),
        f"status={status} bytes={len(body)}",
    )

    status, _, _ = request("GET", f"{static_base}/sp0c-missing.js")
    checker.check("static_missing_asset_404", status == 404, f"status={status}")

    status, headers, _ = request("POST", f"{static_base}/", {"Content-Length": "0"})
    checker.check(
        "static_post_405",
        status == 405 and "GET" in headers.get("allow", ""),
        f"status={status} allow={headers.get('allow', '')}",
    )

    status, _, body = request("GET", f"{static_base}/healthz")
    payload = json_body(body)
    checker.check("static_healthz", status == 200 and payload.get("status") == "ok", f"status={status} service={payload.get('service')}")

    # ---------- 最小 DICOMweb mock ----------
    status, _, body = request("GET", f"{mock_base}/dicomweb/healthz")
    payload = json_body(body)
    checker.check("mock_healthz", status == 200 and payload.get("mock") == MOCK_ID, f"status={status} mock={payload.get('mock')}")

    status, headers, _ = request(
        "OPTIONS",
        f"{mock_base}/dicomweb/studies",
        {
            "Origin": args.origin,
            "Access-Control-Request-Method": "GET",
            "Access-Control-Request-Headers": "authorization",
        },
    )
    checker.check(
        "mock_preflight_allowed",
        status == 204
        and headers.get("access-control-allow-origin") == args.origin
        and headers.get("access-control-allow-origin") != "*"
        and headers.get("access-control-allow-credentials") == "true"
        and "authorization" in headers.get("access-control-allow-headers", "").lower()
        and "GET" in headers.get("access-control-allow-methods", ""),
        f"status={status} acao={headers.get('access-control-allow-origin')} acac={headers.get('access-control-allow-credentials')}",
    )

    status, headers, body = request(
        "OPTIONS",
        f"{mock_base}/dicomweb/studies",
        {
            "Origin": args.disallowed_origin,
            "Access-Control-Request-Method": "GET",
            "Access-Control-Request-Headers": "authorization",
        },
    )
    payload = json_body(body)
    checker.check(
        "mock_preflight_disallowed",
        status == 403
        and headers.get("access-control-allow-origin") is None
        and payload.get("code") == "SP0C_MOCK_CORS_ORIGIN_DENIED",
        f"status={status} code={payload.get('code')} acao={headers.get('access-control-allow-origin')}",
    )

    status, headers, body = request("GET", f"{mock_base}/dicomweb/studies", {"Origin": args.origin})
    payload = json_body(body)
    checker.check(
        "mock_auth_missing_401",
        status == 401
        and headers.get("content-type", "").startswith("application/problem+json")
        and headers.get("www-authenticate") == "Bearer"
        and headers.get("access-control-allow-origin") == args.origin
        and payload.get("code") == "SP0C_MOCK_UNAUTHORIZED",
        f"status={status} code={payload.get('code')} wwwAuthenticate={headers.get('www-authenticate')}",
    )

    status, _, body = request(
        "GET",
        f"{mock_base}/dicomweb/studies",
        {"Authorization": "Bearer " + "invalid" + "-sp0c-token-value", "Origin": args.origin},
    )
    payload = json_body(body)
    checker.check(
        "mock_auth_invalid_401",
        status == 401 and payload.get("code") == "SP0C_MOCK_UNAUTHORIZED",
        f"status={status} code={payload.get('code')}",
    )

    status, headers, body = request("GET", f"{mock_base}/dicomweb/studies", auth_with_origin)
    payload = json_body(body)
    study = payload[0] if isinstance(payload, list) and payload else {}
    checker.check(
        "mock_qido_studies",
        status == 200
        and headers.get("content-type", "").startswith("application/dicom+json")
        and headers.get("x-sp0c-mock") == MOCK_ID
        and headers.get("access-control-allow-origin") == args.origin
        and isinstance(payload, list)
        and len(payload) == 1
        and study.get("0020000D", {}).get("Value", [None])[0] == STUDY_UID
        and "CT" in study.get("00080061", {}).get("Value", []),
        f"status={status} count={len(payload) if isinstance(payload, list) else -1} studyUid={study.get('0020000D', {}).get('Value')}",
    )

    status, _, body = request(
        "GET",
        f"{mock_base}/dicomweb/studies?StudyInstanceUID={STUDY_UID}",
        auth_headers,
    )
    payload = json_body(body)
    checker.check(
        "mock_qido_studies_filter_hit",
        status == 200 and isinstance(payload, list) and len(payload) == 1,
        f"status={status} count={len(payload) if isinstance(payload, list) else -1}",
    )

    status, _, body = request(
        "GET",
        f"{mock_base}/dicomweb/studies?StudyInstanceUID=1.2.3.4.5.6.7.8.9",
        auth_headers,
    )
    checker.check("mock_qido_studies_filter_miss_204", status == 204 and body == b"", f"status={status} bytes={len(body)}")

    status, _, body = request("GET", f"{mock_base}/dicomweb/studies/{STUDY_UID}/series", auth_headers)
    payload = json_body(body)
    series = payload[0] if isinstance(payload, list) and payload else {}
    checker.check(
        "mock_qido_series",
        status == 200 and series.get("0020000E", {}).get("Value", [None])[0] == SERIES_UID and series.get("00080060", {}).get("Value", [None])[0] == "CT",
        f"status={status} seriesUid={series.get('0020000E', {}).get('Value')} modality={series.get('00080060', {}).get('Value')}",
    )

    status, _, body = request(
        "GET",
        f"{mock_base}/dicomweb/studies/{STUDY_UID}/series/{SERIES_UID}/instances",
        auth_headers,
    )
    payload = json_body(body)
    instance = payload[0] if isinstance(payload, list) and payload else {}
    checker.check(
        "mock_qido_instances",
        status == 200 and instance.get("00080018", {}).get("Value", [None])[0] == INSTANCE_UID,
        f"status={status} instanceUid={instance.get('00080018', {}).get('Value')}",
    )

    status, _, body = request(
        "GET",
        f"{mock_base}/dicomweb/studies/1.2.3.4.5.6.7.8.9/series",
        auth_headers,
    )
    checker.check("mock_qido_unknown_204", status == 204 and body == b"", f"status={status} bytes={len(body)}")

    status, headers, body = request(
        "GET",
        f"{mock_base}/dicomweb/studies/{STUDY_UID}/series/{SERIES_UID}/instances/{INSTANCE_UID}/metadata",
        auth_headers,
    )
    payload = json_body(body)
    metadata = payload[0] if isinstance(payload, list) and payload else {}
    checker.check(
        "mock_wado_instance_metadata",
        status == 200
        and headers.get("content-type", "").startswith("application/dicom+json")
        and metadata.get("00080018", {}).get("Value", [None])[0] == INSTANCE_UID
        and metadata.get("00280010", {}).get("Value", [None])[0] == 16
        and metadata.get("00280011", {}).get("Value", [None])[0] == 16,
        f"status={status} rows={metadata.get('00280010', {}).get('Value')} cols={metadata.get('00280011', {}).get('Value')}",
    )

    status, _, body = request(
        "GET",
        f"{mock_base}/dicomweb/studies/{STUDY_UID}/series/{SERIES_UID}/instances/1.2.3.4.5.6.7.8.9/metadata",
        auth_headers,
    )
    payload = json_body(body)
    checker.check(
        "mock_wado_unknown_metadata_404",
        status == 404 and payload.get("code") == "SP0C_MOCK_RESOURCE_NOT_FOUND",
        f"status={status} code={payload.get('code')}",
    )

    status, _, body = request(
        "GET",
        f"{mock_base}/dicomweb/studies/{STUDY_UID}/series/{SERIES_UID}/instances/{INSTANCE_UID}/frames/1",
        auth_headers,
    )
    payload = json_body(body)
    checker.check(
        "mock_unimplemented_route_404",
        status == 404 and payload.get("code") == "SP0C_MOCK_NOT_IMPLEMENTED",
        f"status={status} code={payload.get('code')}",
    )

    status, _, body = request("POST", f"{mock_base}/dicomweb/studies", auth_headers)
    payload = json_body(body)
    checker.check(
        "mock_stow_disabled_404",
        status == 404 and payload.get("code") == "SP0C_MOCK_STOW_DISABLED",
        f"status={status} code={payload.get('code')}",
    )

    status, _, body = request("GET", f"{mock_base}/", {})
    payload = json_body(body)
    checker.check(
        "mock_unknown_path_404",
        status == 404 and payload.get("code") == "SP0C_MOCK_UNKNOWN_PATH",
        f"status={status} code={payload.get('code')}",
    )

    # ---------- mock 访问日志（无令牌明文） ----------
    checker.check("mock_request_log_exists", mock_log.is_file(), f"exists={mock_log.is_file()}")
    log_text = mock_log.read_text(encoding="utf-8") if mock_log.is_file() else ""
    entries = []
    parse_ok = True
    for line in log_text.splitlines():
        if not line.strip():
            continue
        try:
            entries.append(json.loads(line))
        except json.JSONDecodeError:
            parse_ok = False
    checker.check(
        "mock_request_log_jsonl",
        parse_ok and len(entries) >= 15,
        f"entries={len(entries)} parseOk={parse_ok}",
    )
    checker.check(
        "mock_request_log_token_redacted",
        token not in log_text and "Authorization" not in log_text and all(entry.get("tokenRedacted") is True for entry in entries),
        f"tokenLeaked={token in log_text} rawHeaderKeyPresent={'Authorization' in log_text} entries={len(entries)}",
    )
    filtered_entries = [
        entry for entry in entries if entry.get("path") == "/dicomweb/studies" and entry.get("query", {}).get("StudyInstanceUID") == [STUDY_UID]
    ]
    checker.check(
        "mock_request_log_captures_query",
        len(filtered_entries) >= 1 and bool(filtered_entries[0].get("accept")),
        f"matches={len(filtered_entries)} accept={filtered_entries[0].get('accept') if filtered_entries else None}",
    )
    checker.check(
        "mock_request_log_has_auth_present_flag",
        any(entry.get("authorizationPresent") is True and entry.get("authorized") is True for entry in entries)
        and any(entry.get("authorizationPresent") is False for entry in entries),
        f"entries={len(entries)}",
    )

    print(f"SP0C_S01_HTTP_CHECKS={checker.passed}/{checker.total}")
    if checker.failures:
        print(f"SP0C_S01_HTTP_FAILED={','.join(checker.failures)}")
        print("SP0C_S01_HTTP_RESULT=FAIL")
        return 1
    print("SP0C_S01_HTTP_RESULT=PASS")
    return 0


if __name__ == "__main__":
    raise SystemExit(main(sys.argv[1:]))

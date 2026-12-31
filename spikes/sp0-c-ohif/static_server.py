#!/usr/bin/env python3
"""SP0-C 隔离静态服务：仅托管 OHIF 预构建 dist/（CVNA-M0-T09-S01）。

- 仅监听 127.0.0.1；不提供任何写接口。
- 支持 SPA 回退到 index.html；支持通过 --app-config 覆盖 /app-config.js（供 S02 指向最小 mock）。
- 本文件属于 spikes/ 内部 PoC，不进入生产 Host/DI。
"""

from __future__ import annotations

import argparse
import http.client
import json
import mimetypes
import os
import pathlib
import sys
import threading
import time
from http import HTTPStatus
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import unquote, urlsplit

CONTENT_TYPES = {
    ".html": "text/html; charset=utf-8",
    ".js": "text/javascript; charset=utf-8",
    ".mjs": "text/javascript; charset=utf-8",
    ".css": "text/css; charset=utf-8",
    ".json": "application/json; charset=utf-8",
    ".webmanifest": "application/manifest+json; charset=utf-8",
    ".map": "application/json; charset=utf-8",
    ".wasm": "application/wasm",
    ".svg": "image/svg+xml",
    ".png": "image/png",
    ".ico": "image/x-icon",
    ".jpg": "image/jpeg",
    ".jpeg": "image/jpeg",
    ".gif": "image/gif",
    ".woff": "font/woff",
    ".woff2": "font/woff2",
    ".ttf": "font/ttf",
    ".txt": "text/plain; charset=utf-8",
    ".xml": "application/xml; charset=utf-8",
    ".pdf": "application/pdf",
}

_LOG_LOCK = threading.Lock()


def guess_content_type(path: pathlib.Path) -> str:
    suffix = path.suffix.lower()
    if suffix in CONTENT_TYPES:
        return CONTENT_TYPES[suffix]
    guessed, _ = mimetypes.guess_type(path.name)
    return guessed or "application/octet-stream"


class StaticHandler(BaseHTTPRequestHandler):
    server_version = "Sp0cStatic/1.0"
    protocol_version = "HTTP/1.1"

    dist_root: pathlib.Path
    app_config_override: pathlib.Path | None
    log_path: pathlib.Path | None
    bff_proxy_target: tuple[str, int] | None
    bff_token: str

    def log_message(self, fmt: str, *args) -> None:  # noqa: A002 - stdlib signature
        return

    def do_GET(self) -> None:  # noqa: N802 - stdlib naming
        self._handle(send_body=True)

    def do_HEAD(self) -> None:  # noqa: N802 - stdlib naming
        self._handle(send_body=False)

    def do_POST(self) -> None:  # noqa: N802 - stdlib naming
        self._method_not_allowed()

    def do_PUT(self) -> None:  # noqa: N802 - stdlib naming
        self._method_not_allowed()

    def do_DELETE(self) -> None:  # noqa: N802 - stdlib naming
        self._method_not_allowed()

    def _method_not_allowed(self) -> None:
        self._send_bytes(
            HTTPStatus.METHOD_NOT_ALLOWED,
            b"method not allowed\n",
            "text/plain; charset=utf-8",
            extra_headers={"Allow": "GET, HEAD"},
        )

    def _handle(self, send_body: bool) -> None:
        split = urlsplit(self.path)
        request_path = unquote(split.path)
        if self.bff_proxy_target is not None and (
            request_path == "/dicomweb" or request_path.startswith("/dicomweb/")
        ):
            self._handle_bff_proxy(split, request_path, send_body)
            return
        status = HTTPStatus.OK
        content_type = "application/octet-stream"
        body = b""

        if request_path == "/healthz":
            body = json.dumps({"status": "ok", "service": "sp0c-static"}).encode("utf-8")
            content_type = "application/json; charset=utf-8"
        else:
            resolved = self._resolve(request_path)
            if resolved is None:
                status = HTTPStatus.NOT_FOUND
                body = b"not found\n"
                content_type = "text/plain; charset=utf-8"
            else:
                content_type = guess_content_type(resolved)
                body = resolved.read_bytes()

        self._send_bytes(status, body, content_type, send_body=send_body)
        self._access_log(request_path, status, len(body) if send_body else 0, content_type)

    def _handle_bff_proxy(self, split, request_path: str, send_body: bool) -> None:
        """同源 BFF 代理：浏览器不持有令牌，由本服务注入短期 Bearer 后转发到 127.0.0.1 mock。"""
        assert self.bff_proxy_target is not None
        host, port = self.bff_proxy_target
        target_path = split.path + (f"?{split.query}" if split.query else "")
        headers = {
            "Accept": self.headers.get("Accept", "*/*"),
            "Authorization": f"Bearer {self.bff_token}",
            "Host": f"{host}:{port}",
        }
        status = HTTPStatus.BAD_GATEWAY
        body = b""
        content_type = "application/problem+json; charset=utf-8"
        upstream_error: str | None = None
        try:
            connection = http.client.HTTPConnection(host, port, timeout=30)
            connection.request(self.command if self.command in ("GET", "HEAD") else "GET", target_path, headers=headers)
            response = connection.getresponse()
            body = response.read()
            status = HTTPStatus(response.status)
            content_type = response.getheader("Content-Type", "application/octet-stream")
            connection.close()
        except Exception as exc:  # noqa: BLE001 - 仅用于 spike 代理错误记录
            upstream_error = type(exc).__name__
            body = json.dumps(
                {
                    "type": "about:blank",
                    "title": "SP0-C BFF upstream error",
                    "status": 502,
                    "code": "SP0C_BFF_UPSTREAM_ERROR",
                }
            ).encode("utf-8")
            status = HTTPStatus.BAD_GATEWAY

        self._send_bytes(
            status,
            body,
            content_type,
            send_body=send_body and self.command != "HEAD",
            extra_headers={"X-Sp0c-Bff": "injected-bearer"},
        )
        self._access_log(
            request_path,
            status,
            len(body) if send_body and self.command != "HEAD" else 0,
            content_type,
            route="bff-proxy",
            upstream_error=upstream_error,
        )

    def _resolve(self, request_path: str) -> pathlib.Path | None:
        if request_path == "/app-config.js" and self.app_config_override is not None:
            return self.app_config_override
        relative = request_path.lstrip("/")
        if relative == "":
            relative = "index.html"
        candidate = (self.dist_root / relative).resolve()
        try:
            candidate.relative_to(self.dist_root)
        except ValueError:
            return None
        if candidate.is_file():
            return candidate
        if candidate.is_dir():
            index_candidate = candidate / "index.html"
            if index_candidate.is_file():
                return index_candidate
        # SPA 回退：仅对无扩展名的前端路由返回 index.html，避免吞掉缺失的静态资源。
        if pathlib.PurePosixPath(request_path).suffix == "":
            index_candidate = self.dist_root / "index.html"
            if index_candidate.is_file():
                return index_candidate
        return None

    def _send_bytes(
        self,
        status: HTTPStatus,
        body: bytes,
        content_type: str,
        *,
        send_body: bool = True,
        extra_headers: dict[str, str] | None = None,
    ) -> None:
        self.send_response(int(status))
        self.send_header("Content-Type", content_type)
        self.send_header("Content-Length", str(len(body)))
        self.send_header("X-Content-Type-Options", "nosniff")
        self.send_header("Referrer-Policy", "no-referrer")
        self.send_header("Cache-Control", "no-store")
        if extra_headers:
            for key, value in extra_headers.items():
                self.send_header(key, value)
        self.end_headers()
        if send_body and body:
            self.wfile.write(body)

    def _access_log(
        self,
        path: str,
        status: HTTPStatus,
        size: int,
        content_type: str,
        *,
        route: str = "static",
        upstream_error: str | None = None,
    ) -> None:
        if self.log_path is None:
            return
        entry = {
            "ts": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
            "service": "sp0c-static",
            "method": self.command,
            "path": path,
            "status": int(status),
            "bytes": size,
            "contentType": content_type,
            "route": route,
        }
        if upstream_error is not None:
            entry["upstreamError"] = upstream_error
        with _LOG_LOCK:
            with self.log_path.open("a", encoding="utf-8") as handle:
                handle.write(json.dumps(entry, ensure_ascii=False) + "\n")


def parse_args(argv: list[str]) -> argparse.Namespace:
    parser = argparse.ArgumentParser(description="SP0-C isolation static server")
    parser.add_argument("--dist-dir", required=True, type=pathlib.Path)
    parser.add_argument("--bind", default="127.0.0.1")
    parser.add_argument("--port", required=True, type=int)
    parser.add_argument("--log", type=pathlib.Path, default=None)
    parser.add_argument("--app-config", type=pathlib.Path, default=None)
    parser.add_argument(
        "--bff-proxy-base",
        type=str,
        default=None,
        help="同源 BFF 代理目标（如 http://127.0.0.1:PORT），仅转发 /dicomweb* 读请求并注入 Bearer",
    )
    parser.add_argument("--bff-token-env", type=str, default="SP0C_MOCK_TOKEN")
    return parser.parse_args(argv)


def main(argv: list[str]) -> int:
    args = parse_args(argv)
    if args.bind != "127.0.0.1":
        print("SP0C_STATIC_BIND_REJECTED bind must be 127.0.0.1", file=sys.stderr)
        return 2
    dist_dir = args.dist_dir.resolve()
    if not (dist_dir / "index.html").is_file():
        print(f"SP0C_STATIC_DIST_MISSING path={dist_dir}/index.html", file=sys.stderr)
        return 2
    if args.app_config is not None and not args.app_config.is_file():
        print(f"SP0C_STATIC_APP_CONFIG_MISSING path={args.app_config}", file=sys.stderr)
        return 2

    bff_target = None
    bff_token = ""
    if args.bff_proxy_base:
        parsed = urlsplit(args.bff_proxy_base)
        if parsed.scheme != "http" or parsed.hostname != "127.0.0.1" or parsed.port is None:
            print(f"SP0C_STATIC_BFF_TARGET_REJECTED target={args.bff_proxy_base}", file=sys.stderr)
            return 2
        bff_token = os.environ.get(args.bff_token_env, "")
        if len(bff_token) < 16:
            print(f"SP0C_STATIC_BFF_TOKEN_MISSING env={args.bff_token_env}", file=sys.stderr)
            return 2
        bff_target = ("127.0.0.1", parsed.port)

    StaticHandler.dist_root = dist_dir
    StaticHandler.app_config_override = args.app_config.resolve() if args.app_config else None
    StaticHandler.log_path = args.log.resolve() if args.log else None
    StaticHandler.bff_proxy_target = bff_target
    StaticHandler.bff_token = bff_token

    server = ThreadingHTTPServer((args.bind, args.port), StaticHandler)
    server.daemon_threads = True
    server.timeout = 1.0
    port = server.server_address[1]
    print(
        f"SP0C_STATIC_READY bind={args.bind} port={port} dist={dist_dir} "
        f"app_config_override={'custom' if StaticHandler.app_config_override else 'none'} "
        f"bff_proxy={'enabled' if bff_target else 'disabled'}",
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

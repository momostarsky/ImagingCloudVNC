#!/usr/bin/env python3
"""SP0-C 隔离静态服务：仅托管 OHIF 预构建 dist/（CVNA-M0-T09-S01）。

- 仅监听 127.0.0.1；不提供任何写接口。
- 支持 SPA 回退到 index.html；支持通过 --app-config 覆盖 /app-config.js（供 S02 指向最小 mock）。
- 本文件属于 spikes/ 内部 PoC，不进入生产 Host/DI。
"""

from __future__ import annotations

import argparse
import json
import mimetypes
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

    def _access_log(self, path: str, status: HTTPStatus, size: int, content_type: str) -> None:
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
        }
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

    StaticHandler.dist_root = dist_dir
    StaticHandler.app_config_override = args.app_config.resolve() if args.app_config else None
    StaticHandler.log_path = args.log.resolve() if args.log else None

    server = ThreadingHTTPServer((args.bind, args.port), StaticHandler)
    server.daemon_threads = True
    server.timeout = 1.0
    port = server.server_address[1]
    print(
        f"SP0C_STATIC_READY bind={args.bind} port={port} dist={dist_dir} "
        f"app_config_override={'custom' if StaticHandler.app_config_override else 'none'}",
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

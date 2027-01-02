#!/usr/bin/env bash
set -euo pipefail

usage() {
  cat <<'EOF'
Usage: check-cert-expiry.sh --cert <cert.pem|der> [--warn-days <n>]

检查证书到期状态：输出 subject/issuer/serial/notAfter/SHA-256 指纹；
若剩余有效期小于 --warn-days（默认 30 天）返回退出码 10，已过期返回 11。
EOF
}

CERT=""; WARN_DAYS=30
while [[ $# -gt 0 ]]; do
  case "$1" in
    --help|-h) usage; exit 0 ;;
    --cert) CERT="${2:-}"; shift 2 ;;
    --warn-days) WARN_DAYS="${2:-}"; shift 2 ;;
    *) echo "未知参数: $1" >&2; usage >&2; exit 2 ;;
  esac
done

[[ -n "$CERT" ]] || { usage >&2; exit 2; }
[[ -f "$CERT" ]] || { echo "证书不存在: $CERT" >&2; exit 3; }
WARN_SECONDS=$((WARN_DAYS * 86400))
echo "SUBJECT=$(openssl x509 -in "$CERT" -noout -subject | sed 's/^subject=//')"
echo "ISSUER=$(openssl x509 -in "$CERT" -noout -issuer | sed 's/^issuer=//')"
echo "SERIAL=$(openssl x509 -in "$CERT" -noout -serial | cut -d= -f2)"
echo "NOT_AFTER=$(openssl x509 -in "$CERT" -noout -enddate | cut -d= -f2)"
echo "SHA256=$(openssl x509 -in "$CERT" -noout -fingerprint -sha256 | cut -d= -f2 | tr -d ':')"
if ! openssl x509 -in "$CERT" -noout -checkend 0 >/dev/null; then
  echo "STATUS=EXPIRED"
  exit 11
fi
if ! openssl x509 -in "$CERT" -noout -checkend "$WARN_SECONDS" >/dev/null; then
  echo "STATUS=EXPIRING_SOON"
  exit 10
fi
echo "STATUS=OK"

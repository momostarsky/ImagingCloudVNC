#!/usr/bin/env bash
set -euo pipefail

usage() {
  cat <<'EOF'
Usage: generate-test-ca.sh --output-dir <outside-repo-dir> [--common-name <CN>]

生成仅用于本地等价测试的 Machine Root CA（RSA 4096）：
- 私钥仅写入 --output-dir/ca.key 且权限 0600；脚本拒绝写入 Git 工作树内目录；
- 仅公开证书 ca.crt 可分发；生产环境禁止使用本脚本生成真实 CA，必须使用 HSM/KMS/离线 CA。
EOF
}

OUTPUT_DIR=""
COMMON_NAME="CloudVNA Local Test Machine Root CA"
while [[ $# -gt 0 ]]; do
  case "$1" in
    --help|-h) usage; exit 0 ;;
    --output-dir) OUTPUT_DIR="${2:-}"; shift 2 ;;
    --common-name) COMMON_NAME="${2:-}"; shift 2 ;;
    *) echo "未知参数: $1" >&2; usage >&2; exit 2 ;;
  esac
done

if [[ -z "$OUTPUT_DIR" ]]; then
  echo "缺少 --output-dir" >&2
  usage >&2
  exit 2
fi

mkdir -p "$OUTPUT_DIR"
chmod 700 "$OUTPUT_DIR"
if git -C "$OUTPUT_DIR" rev-parse --is-inside-work-tree >/dev/null 2>&1; then
  echo "拒绝在 Git 工作树内生成 CA 私钥: $OUTPUT_DIR" >&2
  exit 3
fi
if [[ -e "$OUTPUT_DIR/ca.key" ]]; then
  echo "CA 私钥已存在，拒绝覆盖: $OUTPUT_DIR/ca.key" >&2
  exit 4
fi

umask 077
openssl genrsa -out "$OUTPUT_DIR/ca.key" 4096 >/dev/null 2>&1
chmod 600 "$OUTPUT_DIR/ca.key"
openssl req -x509 -new -key "$OUTPUT_DIR/ca.key" -sha256 -days 3650 \
  -subj "/CN=${COMMON_NAME}/O=CloudVNA Local Equivalent" \
  -addext "basicConstraints=critical,CA:TRUE,pathlen:0" \
  -addext "keyUsage=critical,keyCertSign,cRLSign" \
  -out "$OUTPUT_DIR/ca.crt"
chmod 644 "$OUTPUT_DIR/ca.crt"
echo "CA_KEY_PATH=$OUTPUT_DIR/ca.key (chmod 600, never commit)"
echo "CA_CERT_PATH=$OUTPUT_DIR/ca.crt"
echo "CA_CERT_SHA256=$(openssl x509 -in "$OUTPUT_DIR/ca.crt" -noout -fingerprint -sha256 | cut -d= -f2 | tr -d ':')"

#!/usr/bin/env bash
set -euo pipefail

usage() {
  cat <<'EOF'
Usage: issue-gateway-cert.sh --ca-dir <dir> --csr <gateway.csr> --out-dir <dir> [--days <n>]

用本地测试 CA 签发 Gateway 机器证书（不接触 Gateway 私钥）：
- 先执行 CSR 签名与格式校验（openssl req -verify）；
- 仅使用 CA 公钥/私钥在受控 CA 目录完成签发，输出 leaf 证书与公开链；
- 生产环境应由 HSM/KMS 托管 CA 私钥，禁止把 ca.key 复制到仓库或服务端。
EOF
}

CA_DIR=""; CSR=""; OUT_DIR=""; DAYS=90
while [[ $# -gt 0 ]]; do
  case "$1" in
    --help|-h) usage; exit 0 ;;
    --ca-dir) CA_DIR="${2:-}"; shift 2 ;;
    --csr) CSR="${2:-}"; shift 2 ;;
    --out-dir) OUT_DIR="${2:-}"; shift 2 ;;
    --days) DAYS="${2:-}"; shift 2 ;;
    *) echo "未知参数: $1" >&2; usage >&2; exit 2 ;;
  esac
done

[[ -n "$CA_DIR" && -n "$CSR" && -n "$OUT_DIR" ]] || { usage >&2; exit 2; }
[[ -f "$CA_DIR/ca.key" && -f "$CA_DIR/ca.crt" ]] || { echo "CA 目录缺少 ca.key/ca.crt" >&2; exit 3; }
[[ -f "$CSR" ]] || { echo "CSR 不存在: $CSR" >&2; exit 3; }
mkdir -p "$OUT_DIR"
openssl req -in "$CSR" -verify -noout >/dev/null
SERIAL="$(openssl rand -hex 16)"
openssl x509 -req -in "$CSR" -CA "$CA_DIR/ca.crt" -CAkey "$CA_DIR/ca.key" \
  -set_serial "0x${SERIAL}" -days "$DAYS" -sha256 \
  -copy_extensions copy \
  -out "$OUT_DIR/gateway.crt"
chmod 644 "$OUT_DIR/gateway.crt"
cp "$CA_DIR/ca.crt" "$OUT_DIR/ca-chain.crt"
echo "GATEWAY_CERT_PATH=$OUT_DIR/gateway.crt"
echo "GATEWAY_CHAIN_PATH=$OUT_DIR/ca-chain.crt"
echo "GATEWAY_CERT_SERIAL=$SERIAL"
echo "GATEWAY_CERT_SHA256=$(openssl x509 -in "$OUT_DIR/gateway.crt" -noout -fingerprint -sha256 | cut -d= -f2 | tr -d ':')"

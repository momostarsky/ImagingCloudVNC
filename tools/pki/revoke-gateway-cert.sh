#!/usr/bin/env bash
set -euo pipefail

usage() {
  cat <<'EOF'
Usage: revoke-gateway-cert.sh --ca-dir <dir> --serial <serial> --reason <reason> [--operator <id>]

登记 Gateway 证书吊销（写入 CA 目录 revocations.tsv，权限 0600）并输出需执行的 DB/CRL 发布提示：
- 紧急吊销必须同步更新 Cloud VNA 凭证状态与 CRL/OCSP（见 docs/ops/pki-operations-runbook.md）；
- 本脚本不直接修改生产数据库，避免在未授权环境误操作。
EOF
}

CA_DIR=""; SERIAL=""; REASON=""; OPERATOR="${USER:-unknown}"
while [[ $# -gt 0 ]]; do
  case "$1" in
    --help|-h) usage; exit 0 ;;
    --ca-dir) CA_DIR="${2:-}"; shift 2 ;;
    --serial) SERIAL="${2:-}"; shift 2 ;;
    --reason) REASON="${2:-}"; shift 2 ;;
    --operator) OPERATOR="${2:-}"; shift 2 ;;
    *) echo "未知参数: $1" >&2; usage >&2; exit 2 ;;
  esac
done

[[ -n "$CA_DIR" && -n "$SERIAL" && -n "$REASON" ]] || { usage >&2; exit 2; }
mkdir -p "$CA_DIR"
chmod 700 "$CA_DIR"
RECORD_FILE="$CA_DIR/revocations.tsv"
if [[ ! -f "$RECORD_FILE" ]]; then
  printf 'revoked_at_utc\tserial\treason\toperator\n' > "$RECORD_FILE"
  chmod 600 "$RECORD_FILE"
fi
printf '%s\t%s\t%s\t%s\n' "$(date -u +%Y-%m-%dT%H:%M:%SZ)" "$SERIAL" "$REASON" "$OPERATOR" >> "$RECORD_FILE"
echo "REVOCATION_RECORDED=$RECORD_FILE"
echo "NEXT: 更新 identity.certificate_credential 状态为 Revoked 并触发连接断开与 CRL/OCSP 发布"
echo "NEXT: 在审计日志记录吊销操作人、原因、证书序列号与时间"

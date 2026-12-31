#!/usr/bin/env bash
# SP0-C S02 运行脚本（CVNA-M0-T09-S02）：
# 启动 127.0.0.1 mock（--profile s02）+ 同源 BFF 静态服务（app-config.s02.js），
# 用真实 Chrome Headless 加载 OHIF 渲染合成 CT/MR 并抓取请求，再执行矩阵与像素验证。
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
SPIKE_DIR="$(cd "${SCRIPT_DIR}/.." && pwd)"
REPO_ROOT="$(cd "${SPIKE_DIR}/../.." && pwd)"
DIST_DIR="${SPIKE_DIR}/vendor/ohif-3.14.0/dist"
EVIDENCE_DIR="${SP0C_EVIDENCE_DIR:-${REPO_ROOT}/docs/verification/artifacts/m0/test-results}"
APP_CONFIG="${SPIKE_DIR}/app-config.s02.js"
CT_STUDY="1.2.826.0.1.3680043.10.999.2.1"
MR_STUDY="1.2.826.0.1.3680043.10.999.2.2"
CHROME_BIN="${CHROME_PATH:-google-chrome}"

if [[ ! -f "${DIST_DIR}/index.html" ]]; then
  echo "SP0C_S02_DIST_MISSING path=${DIST_DIR} hint='bash spikes/sp0-c-ohif/scripts/fetch-ohif.sh'" >&2
  exit 2
fi
if ! command -v "${CHROME_BIN}" >/dev/null 2>&1; then
  echo "SP0C_S02_CHROME_MISSING binary=${CHROME_BIN}" >&2
  exit 2
fi
if ! command -v node >/dev/null 2>&1; then
  echo "SP0C_S02_NODE_MISSING" >&2
  exit 2
fi

mkdir -p "${EVIDENCE_DIR}"
# 令牌仅存在于本次进程环境变量，随机生成且不落盘、不打印。
SP0C_MOCK_TOKEN="sp0c-s02-$(python3 -c 'import secrets; print(secrets.token_hex(24))')"
export SP0C_MOCK_TOKEN

read -r STATIC_PORT MOCK_PORT <<EOF
$(python3 - <<'PY'
import socket
s1 = socket.socket()
s1.bind(("127.0.0.1", 0))
p1 = s1.getsockname()[1]
s2 = socket.socket()
s2.bind(("127.0.0.1", 0))
p2 = s2.getsockname()[1]
s1.close()
s2.close()
print(p1, p2)
PY
)
EOF

: > "${EVIDENCE_DIR}/t09-s02-mock-requests.jsonl"
: > "${EVIDENCE_DIR}/t09-s02-static-requests.jsonl"
: > "${EVIDENCE_DIR}/t09-s02-servers.log"
rm -f "${EVIDENCE_DIR}"/t09-s02-ct-first-screen.png \
      "${EVIDENCE_DIR}"/t09-s02-ct-after-wl.png \
      "${EVIDENCE_DIR}"/t09-s02-mr-first-screen.png \
      "${EVIDENCE_DIR}"/t09-s02-mr-after-wl.png \
      "${EVIDENCE_DIR}"/t09-s02-render-stats.json \
      "${EVIDENCE_DIR}"/t09-s02-request-matrix.json

MOCK_PID=""
STATIC_PID=""
cleanup() {
  [[ -n "${STATIC_PID}" ]] && kill "${STATIC_PID}" 2>/dev/null || true
  [[ -n "${MOCK_PID}" ]] && kill "${MOCK_PID}" 2>/dev/null || true
  wait 2>/dev/null || true
}
trap cleanup EXIT

python3 "${SPIKE_DIR}/mock_dicomweb.py" \
  --port "${MOCK_PORT}" \
  --log "${EVIDENCE_DIR}/t09-s02-mock-requests.jsonl" \
  --allowed-origin "http://127.0.0.1:${STATIC_PORT}" \
  --profile s02 \
  >> "${EVIDENCE_DIR}/t09-s02-servers.log" 2>&1 &
MOCK_PID=$!

python3 "${SPIKE_DIR}/static_server.py" \
  --dist "${DIST_DIR}" \
  --port "${STATIC_PORT}" \
  --log "${EVIDENCE_DIR}/t09-s02-static-requests.jsonl" \
  --app-config "${APP_CONFIG}" \
  --bff-proxy-base "http://127.0.0.1:${MOCK_PORT}" \
  >> "${EVIDENCE_DIR}/t09-s02-servers.log" 2>&1 &
STATIC_PID=$!

for _ in $(seq 1 60); do
  if python3 - "http://127.0.0.1:${STATIC_PORT}/healthz" "http://127.0.0.1:${MOCK_PORT}/healthz" <<'PY' 2>/dev/null
import sys
import urllib.request
for url in sys.argv[1:]:
    with urllib.request.urlopen(url, timeout=1) as response:
        if response.status != 200:
            raise SystemExit(1)
PY
  then
    break
  fi
  sleep 0.25
done
if ! kill -0 "${MOCK_PID}" 2>/dev/null || ! kill -0 "${STATIC_PID}" 2>/dev/null; then
  echo "SP0C_S02_SERVERS_FAILED see ${EVIDENCE_DIR}/t09-s02-servers.log" >&2
  exit 2
fi
echo "SP0C_S02_SERVERS_READY static=http://127.0.0.1:${STATIC_PORT} mock=http://127.0.0.1:${MOCK_PORT}"

set +e
node "${SCRIPT_DIR}/capture_s02.mjs" \
  --base-url "http://127.0.0.1:${STATIC_PORT}" \
  --out-dir "${EVIDENCE_DIR}" \
  --chrome "${CHROME_BIN}" \
  --ct-study "${CT_STUDY}" \
  --mr-study "${MR_STUDY}"
CAPTURE_EXIT=$?
set -e
echo "SP0C_S02_CAPTURE_EXIT=${CAPTURE_EXIT}"

set +e
python3 "${SCRIPT_DIR}/verify_s02.py" \
  --evidence-dir "${EVIDENCE_DIR}" \
  --ct-study "${CT_STUDY}" \
  --mr-study "${MR_STUDY}" \
  --app-config "${APP_CONFIG}"
VERIFY_EXIT=$?
set -e
echo "SP0C_S02_VERIFY_EXIT=${VERIFY_EXIT}"

if [[ "${CAPTURE_EXIT}" == "0" && "${VERIFY_EXIT}" == "0" ]]; then
  echo "SP0C_S02_RUN=PASS"
  exit 0
fi
echo "SP0C_S02_RUN=FAIL"
exit 1

#!/usr/bin/env bash
# SP0-C S01：OHIF 版本/tarball SHA-256 可复现校验 + 静态服务 + 最小 DICOMweb mock 验证（CVNA-M0-T09-S01）。
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
SPIKE_DIR="$(cd "${SCRIPT_DIR}/.." && pwd)"
VENDOR_DIR="${SP0C_VENDOR_DIR:-${SPIKE_DIR}/vendor}"

if [[ -n "${SP0C_EVIDENCE_DIR:-}" ]]; then
  mkdir -p "${SP0C_EVIDENCE_DIR}"
  MOCK_LOG="${SP0C_EVIDENCE_DIR}/t09-s01-mock-requests.jsonl"
else
  MOCK_LOG="${TMPDIR:-/tmp}/sp0c-s01-mock-requests-$$.jsonl"
fi

RUN_DIR="$(mktemp -d)"
STATIC_PID=""
MOCK_PID=""
cleanup() {
  if [[ -n "${STATIC_PID}" ]]; then
    kill "${STATIC_PID}" >/dev/null 2>&1 || true
  fi
  if [[ -n "${MOCK_PID}" ]]; then
    kill "${MOCK_PID}" >/dev/null 2>&1 || true
  fi
  rm -rf "${RUN_DIR}"
  if [[ -z "${SP0C_EVIDENCE_DIR:-}" ]]; then
    rm -f "${MOCK_LOG}"
  fi
}
trap cleanup EXIT

echo "SP0C_TOOLCHAIN_NODE=$(node --version)"
echo "SP0C_TOOLCHAIN_NPM=$(npm --version)"
NODE_MAJOR="$(node --version | sed -E 's/^v([0-9]+).*/\1/')"
if [[ "${NODE_MAJOR}" -lt 24 ]]; then
  echo "SP0C_NODE_ENGINE_CHECK=FAIL required=gte24 actual=$(node --version)"
  exit 1
fi
echo "SP0C_NODE_ENGINE_CHECK=PASS engine=gte24 actual=$(node --version)"

# 真实二次下载，验证 tarball SHA-256 可复现（每次均按 version.lock.json 校验）。
SP0C_FORCE_DOWNLOAD=1 bash "${SCRIPT_DIR}/fetch-ohif.sh" > "${RUN_DIR}/fetch1.log"
SP0C_FORCE_DOWNLOAD=1 bash "${SCRIPT_DIR}/fetch-ohif.sh" > "${RUN_DIR}/fetch2.log"
cat "${RUN_DIR}/fetch1.log" | sed 's/^/FETCH1 /'
cat "${RUN_DIR}/fetch2.log" | sed 's/^/FETCH2 /'

fetch_field() {
  awk -F= -v key="$2" '$1==key {print $2; exit}' "$1"
}
SHA_1="$(fetch_field "${RUN_DIR}/fetch1.log" SP0C_OHIF_TARBALL_SHA256)"
SHA_2="$(fetch_field "${RUN_DIR}/fetch2.log" SP0C_OHIF_TARBALL_SHA256)"
TREE_1="$(fetch_field "${RUN_DIR}/fetch1.log" SP0C_OHIF_DIST_TREE_SHA256)"
TREE_2="$(fetch_field "${RUN_DIR}/fetch2.log" SP0C_OHIF_DIST_TREE_SHA256)"
VERSION="$(fetch_field "${RUN_DIR}/fetch2.log" SP0C_OHIF_VERSION)"

echo "SP0C_OHIF_DOWNLOAD_1_SHA256=${SHA_1}"
echo "SP0C_OHIF_DOWNLOAD_2_SHA256=${SHA_2}"
if [[ -n "${SHA_1}" && "${SHA_1}" == "${SHA_2}" ]]; then
  echo "SP0C_OHIF_TARBALL_SHA256_REPRODUCIBLE=PASS"
else
  echo "SP0C_OHIF_TARBALL_SHA256_REPRODUCIBLE=FAIL"
  exit 1
fi
if [[ -n "${TREE_1}" && "${TREE_1}" == "${TREE_2}" ]]; then
  echo "SP0C_OHIF_DIST_TREE_REPRODUCIBLE=PASS"
else
  echo "SP0C_OHIF_DIST_TREE_REPRODUCIBLE=FAIL"
  exit 1
fi

STATIC_PORT="$(python3 - <<'PY'
import socket
sock = socket.socket()
sock.bind(("127.0.0.1", 0))
print(sock.getsockname()[1])
sock.close()
PY
)"
MOCK_PORT="$(python3 - <<'PY'
import socket
sock = socket.socket()
sock.bind(("127.0.0.1", 0))
print(sock.getsockname()[1])
sock.close()
PY
)"

DIST_DIR="${VENDOR_DIR}/ohif-${VERSION}/dist"
python3 "${SPIKE_DIR}/static_server.py" --dist-dir "${DIST_DIR}" --bind 127.0.0.1 --port "${STATIC_PORT}" \
  > "${RUN_DIR}/static-server.log" 2>&1 &
STATIC_PID=$!

TOKEN="$(python3 -c 'import secrets; print(secrets.token_urlsafe(24))')"
export SP0C_MOCK_TOKEN="${TOKEN}"
python3 "${SPIKE_DIR}/mock_dicomweb.py" --bind 127.0.0.1 --port "${MOCK_PORT}" \
  --log "${MOCK_LOG}" --allowed-origin "http://127.0.0.1:${STATIC_PORT}" \
  > "${RUN_DIR}/mock-server.log" 2>&1 &
MOCK_PID=$!

if ! python3 - "${STATIC_PORT}" "${MOCK_PORT}" <<'PY'
import sys
import time
import urllib.request

static_port, mock_port = sys.argv[1], sys.argv[2]
deadline = time.time() + 20
while time.time() < deadline:
    ready = True
    for url in (
        f"http://127.0.0.1:{static_port}/healthz",
        f"http://127.0.0.1:{mock_port}/dicomweb/healthz",
    ):
        try:
            with urllib.request.urlopen(url, timeout=1) as resp:
                if resp.status != 200:
                    ready = False
        except Exception:
            ready = False
    if ready:
        raise SystemExit(0)
    time.sleep(0.2)
raise SystemExit(1)
PY
then
  echo "SP0C_SERVICES_READY=FAIL"
  cat "${RUN_DIR}/static-server.log" >&2 || true
  cat "${RUN_DIR}/mock-server.log" >&2 || true
  exit 1
fi

grep '^SP0C_STATIC_READY ' "${RUN_DIR}/static-server.log" | sed 's/ dist=.*//'
grep '^SP0C_MOCK_READY ' "${RUN_DIR}/mock-server.log"
echo "SP0C_SERVICES_READY=PASS"
echo "SP0C_MOCK_REQUEST_LOG_NAME=$(basename "${MOCK_LOG}")"

python3 "${SCRIPT_DIR}/verify_s01.py" \
  --static-base "http://127.0.0.1:${STATIC_PORT}" \
  --mock-base "http://127.0.0.1:${MOCK_PORT}" \
  --origin "http://127.0.0.1:${STATIC_PORT}" \
  --token-env SP0C_MOCK_TOKEN \
  --mock-log "${MOCK_LOG}"

if ! kill -0 "${STATIC_PID}" >/dev/null 2>&1; then
  echo "SP0C_STATIC_ALIVE=FAIL"
  exit 1
fi
if ! kill -0 "${MOCK_PID}" >/dev/null 2>&1; then
  echo "SP0C_MOCK_ALIVE=FAIL"
  exit 1
fi
echo "SP0C_SERVICES_ALIVE_AFTER_CHECKS=PASS"
echo "SP0C_S01_RESULT=PASS"

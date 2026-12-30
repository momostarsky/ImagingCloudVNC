#!/usr/bin/env bash
# SP0-A S02 正向 Association/Role Selection/N-ACTION 线级 PoC 编排脚本（仅隔离 spike）。
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
SPIKE_DIR="$(cd "${SCRIPT_DIR}/.." && pwd)"
DLL="${SPIKE_DIR}/bin/Debug/net10.0/CloudVNA.Spike.Sp0A.dll"
CASES="positive,implicit-ts,no-role,wrong-role,extended-negotiation,bad-action-type,forbidden-tag,duplicate-sop"

TMP_DIR="$(mktemp -d /tmp/sp02-poc.XXXXXX)"
SCP_PID=""
PROXY_PID=""

cleanup() {
  if [[ -n "${PROXY_PID}" ]]; then
    kill "${PROXY_PID}" 2>/dev/null || true
    wait "${PROXY_PID}" 2>/dev/null || true
  fi
  if [[ -n "${SCP_PID}" ]]; then
    kill "${SCP_PID}" 2>/dev/null || true
    wait "${SCP_PID}" 2>/dev/null || true
  fi
  rm -rf "${TMP_DIR}"
}
trap cleanup EXIT

echo "SP02_POC_BEGIN spike=sp0-a-sc cases=${CASES}"

dotnet restore "${SPIKE_DIR}/Sp0A.Spike.csproj" --locked-mode --nologo --verbosity minimal
dotnet build "${SPIKE_DIR}/Sp0A.Spike.csproj" --no-restore --nologo --verbosity minimal

PORTS="$(python3 - <<'PY'
import socket
sockets = []
ports = []
for _ in range(2):
    s = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
    s.bind(("127.0.0.1", 0))
    ports.append(s.getsockname()[1])
    sockets.append(s)
for s in sockets:
    s.close()
print(f"{ports[0]} {ports[1]}")
PY
)"
read -r SCP_PORT PROXY_PORT <<< "${PORTS}"
echo "SP02_PORTS scp=${SCP_PORT} proxy=${PROXY_PORT}"

dotnet "${DLL}" server --port "${SCP_PORT}" > "${TMP_DIR}/server.log" 2>&1 &
SCP_PID=$!

python3 "${SCRIPT_DIR}/sp02_wire_tool.py" proxy \
  --listen "${PROXY_PORT}" --target "${SCP_PORT}" --outdir "${TMP_DIR}/wire" \
  > "${TMP_DIR}/proxy.log" 2>&1 &
PROXY_PID=$!

for _ in $(seq 1 100); do
  if grep -q "SERVER_LISTEN" "${TMP_DIR}/server.log" 2>/dev/null && \
     grep -q "PROXY_LISTEN" "${TMP_DIR}/proxy.log" 2>/dev/null; then
    break
  fi
  sleep 0.1
done
grep -q "SERVER_LISTEN" "${TMP_DIR}/server.log"
grep -q "PROXY_LISTEN" "${TMP_DIR}/proxy.log"

CLIENT_FAIL=0
IFS=',' read -ra CASE_LIST <<< "${CASES}"
for case_name in "${CASE_LIST[@]}"; do
  echo "SP02_RUN_CLIENT case=${case_name} target=127.0.0.1:${PROXY_PORT}"
  rc=0
  dotnet "${DLL}" client --port "${PROXY_PORT}" --case "${case_name}" || rc=$?
  echo "SP02_CLIENT_EXIT case=${case_name} code=${rc}"
  if [[ "${rc}" -ne 0 ]]; then
    CLIENT_FAIL=1
  fi
  sleep 0.15
done

sleep 0.5
kill "${PROXY_PID}" 2>/dev/null || true
wait "${PROXY_PID}" 2>/dev/null || true
PROXY_PID=""
kill "${SCP_PID}" 2>/dev/null || true
wait "${SCP_PID}" 2>/dev/null || true
SCP_PID=""

echo "SP02_SERVER_LOG_BEGIN"
cat "${TMP_DIR}/server.log"
echo "SP02_SERVER_LOG_END"
echo "SP02_PROXY_LOG_BEGIN"
cat "${TMP_DIR}/proxy.log"
echo "SP02_PROXY_LOG_END"

ANALYZE_RC=0
python3 "${SCRIPT_DIR}/sp02_wire_tool.py" analyze \
  --dir "${TMP_DIR}/wire" --cases "${CASES}" || ANALYZE_RC=$?

NEGATIVE_DIR="${TMP_DIR}/negative-wire"
mkdir -p "${NEGATIVE_DIR}"
python3 - "${TMP_DIR}/wire" "${NEGATIVE_DIR}" <<'PY'
import pathlib
import sys

source = pathlib.Path(sys.argv[1])
target = pathlib.Path(sys.argv[2])
c2s = (source / "conn-01-c2s.bin").read_bytes()
s2c = (source / "conn-01-s2c.bin").read_bytes()
needle = bytes.fromhex("54 00 00 18 00 14") + b"1.2.840.10008.1.20.1" + b"\x01\x00"
if needle not in s2c:
    raise SystemExit("role selection pattern not found in positive AC capture")
mutated = s2c.replace(needle, needle[:-1] + b"\x01", 1)
(target / "conn-01-c2s.bin").write_bytes(c2s)
(target / "conn-01-s2c.bin").write_bytes(mutated)
PY
NEGATIVE_RC=0
python3 "${SCRIPT_DIR}/sp02_wire_tool.py" analyze \
  --dir "${NEGATIVE_DIR}" --cases positive > "${TMP_DIR}/negative.log" 2>&1 || NEGATIVE_RC=$?
if [[ "${NEGATIVE_RC}" -ne 0 ]] && grep -q "ac-role-selection-(1,0)=FAIL" "${TMP_DIR}/negative.log"; then
  echo "SP02_NEGATIVE_CONTROL mutation=ac-role-scp-0-to-1 analyzerExit=${NEGATIVE_RC} expectedExit=nonzero result=PASS"
  grep "ASSERT case=positive ac-role-selection" "${TMP_DIR}/negative.log"
  NEGATIVE_RC=0
else
  echo "SP02_NEGATIVE_CONTROL mutation=ac-role-scp-0-to-1 analyzerExit=${NEGATIVE_RC} expectedExit=nonzero result=FAIL"
  NEGATIVE_RC=1
fi

if [[ "${CLIENT_FAIL}" -eq 0 && "${ANALYZE_RC}" -eq 0 && "${NEGATIVE_RC}" -eq 0 ]]; then
  echo "SP02_POC=PASS cases=${#CASE_LIST[@]}"
  exit 0
fi
echo "SP02_POC=FAIL client_fail=${CLIENT_FAIL} analyze_rc=${ANALYZE_RC} negative_control_rc=${NEGATIVE_RC}"
exit 1

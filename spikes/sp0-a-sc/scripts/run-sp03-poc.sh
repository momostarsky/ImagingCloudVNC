#!/usr/bin/env bash
# SP0-A S03 反向关联 Role Selection (0,1) + mTLS + N-EVENT-REPORT 线级 PoC 编排脚本（仅隔离 spike）。
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
SPIKE_DIR="$(cd "${SCRIPT_DIR}/.." && pwd)"
DLL="${SPIKE_DIR}/bin/Debug/net10.0/CloudVNA.Spike.Sp0A.dll"
FIXTURES_DIR="${SPIKE_DIR}/.tls-fixtures"
SCENARIOS=(
  "reverse-tls-positive ok positive"
  "reverse-tls-event2 ok event2"
  "reverse-ac-role-00 00 expect-role-00"
  "reverse-ac-role-10 10 expect-role-10"
  "reverse-tls-fingerprint-mismatch ok fingerprint-mismatch"
)

TMP_DIR="$(mktemp -d /tmp/sp03-poc.XXXXXX)"
SERVER_PID=""

cleanup() {
  if [[ -n "${SERVER_PID}" ]]; then
    kill "${SERVER_PID}" 2>/dev/null || true
    wait "${SERVER_PID}" 2>/dev/null || true
  fi
  rm -rf "${TMP_DIR}"
}
trap cleanup EXIT

pick_port() {
  python3 - <<'PY'
import socket
s = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
s.bind(("127.0.0.1", 0))
print(s.getsockname()[1])
s.close()
PY
}

echo "SP03_POC_BEGIN spike=sp0-a-sc scenarios=${#SCENARIOS[@]}"

dotnet restore "${SPIKE_DIR}/Sp0A.Spike.csproj" --locked-mode --nologo --verbosity minimal
dotnet build "${SPIKE_DIR}/Sp0A.Spike.csproj" --no-restore --nologo --verbosity minimal

echo "SP03_TLS_FIXTURES_BEGIN dir=${FIXTURES_DIR}"
bash "${SCRIPT_DIR}/generate-tls-fixtures.sh"
echo "SP03_TLS_FIXTURES_END"

mkdir -p "${TMP_DIR}/scenarios"
CLIENT_FAIL=0

for spec in "${SCENARIOS[@]}"; do
  read -r scenario ac_role client_case <<< "${spec}"
  scenario_dir="${TMP_DIR}/scenarios/${scenario}"
  capture_dir="${scenario_dir}/capture"
  mkdir -p "${capture_dir}"
  port="$(pick_port)"
  echo "SP03_SCENARIO_BEGIN name=${scenario} acRoleMode=${ac_role} clientCase=${client_case} port=${port}"

  dotnet "${DLL}" reverse-scp \
    --port "${port}" --ac-role "${ac_role}" \
    --fixtures-dir "${FIXTURES_DIR}" --capture-dir "${capture_dir}" \
    > "${scenario_dir}/server.log" 2>&1 &
  SERVER_PID=$!

  for _ in $(seq 1 100); do
    if grep -q "GW_LISTEN" "${scenario_dir}/server.log" 2>/dev/null; then
      break
    fi
    sleep 0.1
  done
  if ! grep -q "GW_LISTEN" "${scenario_dir}/server.log" 2>/dev/null; then
    echo "SP03_SERVER_START_FAIL scenario=${scenario}"
    cat "${scenario_dir}/server.log" || true
    exit 1
  fi

  rc=0
  dotnet "${DLL}" reverse-client \
    --port "${port}" --case "${client_case}" \
    --fixtures-dir "${FIXTURES_DIR}" \
    > "${scenario_dir}/client.log" 2>&1 || rc=$?
  echo "SP03_CLIENT_EXIT scenario=${scenario} case=${client_case} code=${rc}"
  if [[ "${rc}" -ne 0 ]]; then
    CLIENT_FAIL=1
  fi
  sleep 0.5

  kill "${SERVER_PID}" 2>/dev/null || true
  wait "${SERVER_PID}" 2>/dev/null || true
  SERVER_PID=""

  echo "SP03_SERVER_LOG_BEGIN scenario=${scenario}"
  cat "${scenario_dir}/server.log"
  echo "SP03_SERVER_LOG_END scenario=${scenario}"
  echo "SP03_CLIENT_LOG_BEGIN scenario=${scenario}"
  cat "${scenario_dir}/client.log"
  echo "SP03_CLIENT_LOG_END scenario=${scenario}"
  echo "SP03_SCENARIO_END name=${scenario}"
done

ANALYZE_RC=0
python3 -B "${SCRIPT_DIR}/sp03_wire_tool.py" analyze \
  --root "${TMP_DIR}/scenarios" --fixtures-dir "${FIXTURES_DIR}" || ANALYZE_RC=$?

NEGATIVE_ROOT="${TMP_DIR}/negative"
cp -R "${TMP_DIR}/scenarios" "${NEGATIVE_ROOT}"
python3 -B - "${NEGATIVE_ROOT}" <<'PY'
import pathlib
import sys

root = pathlib.Path(sys.argv[1])
target = root / "reverse-tls-positive" / "capture" / "s2c.bin"
data = target.read_bytes()
needle = bytes.fromhex("54 00 00 18 00 14") + b"1.2.840.10008.1.20.1" + b"\x00\x01"
if needle not in data:
    raise SystemExit("AC role selection (0,1) pattern not found in positive capture")
target.write_bytes(data.replace(needle, needle[:-1] + b"\x00", 1))
PY
NEGATIVE_RC=0
python3 -B "${SCRIPT_DIR}/sp03_wire_tool.py" analyze \
  --root "${NEGATIVE_ROOT}" --fixtures-dir "${FIXTURES_DIR}" \
  > "${TMP_DIR}/negative.log" 2>&1 || NEGATIVE_RC=$?
if [[ "${NEGATIVE_RC}" -ne 0 ]] && grep -q "ASSERT case=reverse-tls-positive ac-role-selection-(0,1)=FAIL" "${TMP_DIR}/negative.log"; then
  echo "SP03_NEGATIVE_CONTROL mutation=ac-role-scp-1-to-0 analyzerExit=${NEGATIVE_RC} expectedExit=nonzero result=PASS"
  grep "ASSERT case=reverse-tls-positive ac-role-selection" "${TMP_DIR}/negative.log"
  grep "WIRE_CASE=reverse-tls-positive" "${TMP_DIR}/negative.log"
  NEGATIVE_RC=0
else
  echo "SP03_NEGATIVE_CONTROL mutation=ac-role-scp-1-to-0 analyzerExit=${NEGATIVE_RC} expectedExit=nonzero result=FAIL"
  NEGATIVE_RC=1
fi

if [[ "${CLIENT_FAIL}" -eq 0 && "${ANALYZE_RC}" -eq 0 && "${NEGATIVE_RC}" -eq 0 ]]; then
  echo "SP03_POC=PASS cases=${#SCENARIOS[@]}"
  exit 0
fi
echo "SP03_POC=FAIL client_fail=${CLIENT_FAIL} analyze_rc=${ANALYZE_RC} negative_control_rc=${NEGATIVE_RC}"
exit 1

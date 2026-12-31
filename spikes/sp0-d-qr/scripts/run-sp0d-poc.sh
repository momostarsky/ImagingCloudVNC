#!/usr/bin/env bash
# SP0-D S03 可复现运行脚本（CVNA-M0-T09-S03）：
# 1) 生成/刷新本地 TLS 夹具（私钥仅在 .gitignore 的 .tls-fixtures/）
# 2) 在 127.0.0.1:11112 启动 Q/R over DICOM TLS SCP，在 11113 启动 SP0-A SC SCP 验证并行监听
# 3) 逐个运行 fo-dicom 客户端场景（TLS/绑定/User Identity/C-FIND/C-GET）
# 4) 在 11114 启动 --require-user-identity 服务验证设备证书直连被拒绝
# 5) DCMTK 3.6.6 TLS 交叉验证 C-ECHO/C-FIND，并记录 getscu 对 TLS 的实际构建支持
# 6) 调用 verify_s03.py 生成支持矩阵与断言结果
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
SPIKE_DIR="$(cd "${SCRIPT_DIR}/.." && pwd)"
REPO_ROOT="$(cd "${SPIKE_DIR}/../.." && pwd)"
EVIDENCE_DIR="${SP0D_EVIDENCE_DIR:-${REPO_ROOT}/docs/verification/artifacts/m0/test-results}"
FIXTURE_DIR="${SPIKE_DIR}/.tls-fixtures"
QR_PORT="${SP0D_QR_PORT:-11112}"
SC_PORT="${SP0D_SC_PORT:-11113}"
UI_REQUIRED_PORT="${SP0D_UI_REQUIRED_PORT:-11114}"
QR_DLL="${SPIKE_DIR}/bin/Release/net10.0/CloudVNA.Spike.Sp0D.dll"
SC_DLL="${REPO_ROOT}/spikes/sp0-a-sc/bin/Release/net10.0/CloudVNA.Spike.Sp0A.dll"

mkdir -p "${EVIDENCE_DIR}"
rm -f "${EVIDENCE_DIR}"/t09-s03-qr-server.jsonl \
      "${EVIDENCE_DIR}"/t09-s03-client.jsonl \
      "${EVIDENCE_DIR}"/t09-s03-ui-required-server.jsonl \
      "${EVIDENCE_DIR}"/t09-s03-port-parallel.log \
      "${EVIDENCE_DIR}"/t09-s03-dcmtk-crosscheck.log \
      "${EVIDENCE_DIR}"/t09-s03-desktop-client-env.log \
      "${EVIDENCE_DIR}"/t09-s03-runtime-probe.log \
      "${EVIDENCE_DIR}"/t09-s03-support-matrix.json \
      "${EVIDENCE_DIR}"/t09-s03-fixture-manifest.json \
      "${EVIDENCE_DIR}"/t09-s03-qr-server.stdout.log \
      "${EVIDENCE_DIR}"/t09-s03-ui-required-server.stdout.log \
      "${EVIDENCE_DIR}"/t09-s03-sc-server.stdout.log

if ss -ltn 2>/dev/null | grep -qE ":(${QR_PORT}|${SC_PORT}|${UI_REQUIRED_PORT})\b"; then
  echo "SP0D_S03_PORT_IN_USE ports=${QR_PORT},${SC_PORT},${UI_REQUIRED_PORT}" >&2
  ss -ltn | grep -E ":(${QR_PORT}|${SC_PORT}|${UI_REQUIRED_PORT})\b" >&2 || true
  exit 2
fi

echo "SP0D_S03_RUN_BEGIN fixtures=${FIXTURE_DIR} qrPort=${QR_PORT} scPort=${SC_PORT} uiRequiredPort=${UI_REQUIRED_PORT}"

echo "=== 1. enough toolchain probe ==="
{
  echo "os=$(uname -s) kernel=$(uname -r) arch=$(uname -m)"
  for binary in RadiAnt radiAnt microdicom MicroDicom wine; do
    if command -v "${binary}" >/dev/null 2>&1; then
      echo "desktop_client_binary_${binary}=present path=$(command -v "${binary}")"
    else
      echo "desktop_client_binary_${binary}=absent"
    fi
  done
  echo "desktop_gui_env=linux-headless-no-windows-runtime"
} > "${EVIDENCE_DIR}/t09-s03-desktop-client-env.log"

echo "=== 2. generate TLS fixtures ==="
bash "${SCRIPT_DIR}/generate-tls-fixtures.sh" --out "${FIXTURE_DIR}" --force
cp "${FIXTURE_DIR}/fixture-manifest.json" "${EVIDENCE_DIR}/t09-s03-fixture-manifest.json"

echo "=== 3. build spikes ==="
dotnet build "${SPIKE_DIR}/Sp0D.Spike.csproj" -c Release --nologo -v:minimal
dotnet build "${REPO_ROOT}/spikes/sp0-a-sc/Sp0A.Spike.csproj" -c Release --nologo -v:minimal

echo "=== 4. fo-dicom runtime/API probe ==="
dotnet "${QR_DLL}" | tee "${EVIDENCE_DIR}/t09-s03-runtime-probe.log"

QR_PID=""
SC_PID=""
UI_REQUIRED_PID=""
cleanup() {
  for pid in "${UI_REQUIRED_PID}" "${SC_PID}" "${QR_PID}"; do
    if [[ -n "${pid}" ]]; then
      kill "${pid}" 2>/dev/null || true
    fi
  done
  wait 2>/dev/null || true
}
trap cleanup EXIT

wait_ready() {
  local file="$1" pattern="$2" pid="$3" name="$4"
  for _ in $(seq 1 80); do
    if grep -q "${pattern}" "${file}" 2>/dev/null; then
      return 0
    fi
    if ! kill -0 "${pid}" 2>/dev/null; then
      echo "SP0D_S03_SERVER_EXITED name=${name}" >&2
      cat "${file}" >&2 || true
      return 1
    fi
    sleep 0.2
  done
  echo "SP0D_S03_SERVER_READY_TIMEOUT name=${name}" >&2
  cat "${file}" >&2 || true
  return 1
}

echo "=== 5. start Q/R TLS SCP and SC SCP concurrently ==="
dotnet "${QR_DLL}" server --host 127.0.0.1 --port "${QR_PORT}" --fixtures "${FIXTURE_DIR}" \
  --log-file "${EVIDENCE_DIR}/t09-s03-qr-server.jsonl" \
  > "${EVIDENCE_DIR}/t09-s03-qr-server.stdout.log" 2>&1 &
QR_PID=$!

dotnet "${SC_DLL}" server --port "${SC_PORT}" \
  > "${EVIDENCE_DIR}/t09-s03-sc-server.stdout.log" 2>&1 &
SC_PID=$!

wait_ready "${EVIDENCE_DIR}/t09-s03-qr-server.stdout.log" "SP0D_SERVER_READY" "${QR_PID}" "qr-tls"
wait_ready "${EVIDENCE_DIR}/t09-s03-sc-server.stdout.log" "SERVER_LISTEN" "${SC_PID}" "sc"

echo "=== 6. port parallelism check (QR:${QR_PORT} + SC:${SC_PORT}) ==="
{
  echo "PARALLEL_CHECK_BEGIN qrPort=${QR_PORT} scPort=${SC_PORT}"
  echo "listener_qr_ready=$(grep -c 'SP0D_SERVER_READY' "${EVIDENCE_DIR}/t09-s03-qr-server.stdout.log")"
  echo "listener_sc_ready=$(grep -c 'SERVER_LISTEN' "${EVIDENCE_DIR}/t09-s03-sc-server.stdout.log")"
  echo "--- ss_before ---"
  ss -ltn | grep -E ":(${QR_PORT}|${SC_PORT})\b" || true
  echo "--- sc_client ---"
  set +e
  dotnet "${SC_DLL}" client --port "${SC_PORT}" --case positive
  echo "PARALLEL_SC_CLIENT_EXIT=$?"
  set -e
  echo "--- qr_tls_client ---"
  set +e
  dotnet "${QR_DLL}" client --host 127.0.0.1 --port "${QR_PORT}" --fixtures "${FIXTURE_DIR}" \
    --scenario echo-baseline --log-file "${EVIDENCE_DIR}/t09-s03-client.jsonl"
  echo "PARALLEL_QR_CLIENT_EXIT=$?"
  set -e
  echo "--- ss_during ---"
  ss -ltn | grep -E ":(${QR_PORT}|${SC_PORT})\b" || true
  echo "PARALLEL_QR_PROCESS_ALIVE=$(kill -0 "${QR_PID}" 2>/dev/null && echo true || echo false)"
  echo "PARALLEL_SC_PROCESS_ALIVE=$(kill -0 "${SC_PID}" 2>/dev/null && echo true || echo false)"
  echo "PARALLEL_CHECK_END"
} > "${EVIDENCE_DIR}/t09-s03-port-parallel.log" 2>&1
cat "${EVIDENCE_DIR}/t09-s03-port-parallel.log"

QR_LISTEN_COUNT="$(ss -ltn | grep -cE ":(${QR_PORT}|${SC_PORT})\b" || true)"
if [[ "${QR_LISTEN_COUNT}" != "2" ]]; then
  echo "SP0D_S03_PORT_PARALLEL_FAIL listeners=${QR_LISTEN_COUNT}" >&2
  exit 1
fi

echo "=== 7. fo-dicom client scenarios against Q/R TLS SCP ==="
SCENARIOS=(
  echo-baseline
  echo-wrong-ae
  echo-unregistered-cert
  echo-untrusted-cert
  echo-no-client-cert
  plain-probe
  ui-username
  ui-username-passcode-valid
  ui-username-passcode-invalid
  ui-kerberos
  ui-saml
  ui-jwt-valid
  ui-jwt-invalid
  find-study
  get-study
)
CLIENT_FAIL=0
for scenario in "${SCENARIOS[@]}"; do
  echo "SP0D_CLIENT_BEGIN scenario=${scenario}"
  set +e
  timeout 30 dotnet "${QR_DLL}" client --host 127.0.0.1 --port "${QR_PORT}" \
    --fixtures "${FIXTURE_DIR}" --scenario "${scenario}" \
    --log-file "${EVIDENCE_DIR}/t09-s03-client.jsonl"
  scenario_exit=$?
  set -e
  echo "SP0D_CLIENT_EXIT scenario=${scenario} exit=${scenario_exit}"
  if [[ "${scenario_exit}" != "0" ]]; then
    CLIENT_FAIL=1
  fi
done

echo "=== 8. DCMTK 3.6.6 TLS cross-check ==="
{
  echo "DCMTK_CROSSCHECK_BEGIN"
  echo "dcmtk_echoscu=$(command -v echoscu || echo absent)"
  echo "dcmtk_findscu=$(command -v findscu || echo absent)"
  echo "dcmtk_getscu=$(command -v getscu || echo absent)"
  echoscu --version 2>&1 | head -n 3 || true
  echo "--- echoscu_tls ---"
  set +e
  echoscu +tls "${FIXTURE_DIR}/registered-client.key" "${FIXTURE_DIR}/registered-client.crt" \
    +cf "${FIXTURE_DIR}/ca.crt" -aet SP0D_SCU_01 -aec CVNA_QR_SCP 127.0.0.1 "${QR_PORT}"
  echo "DCMTK_ECHOSCU_TLS_EXIT=$?"
  set -e
  echo "--- findscu_tls ---"
  set +e
  findscu +tls "${FIXTURE_DIR}/registered-client.key" "${FIXTURE_DIR}/registered-client.crt" \
    +cf "${FIXTURE_DIR}/ca.crt" -aet SP0D_SCU_01 -aec CVNA_QR_SCP \
    -S -k PatientID=SP0D-P001 -k StudyInstanceUID 127.0.0.1 "${QR_PORT}"
  echo "DCMTK_FINDSCU_TLS_EXIT=$?"
  set -e
  echo "--- getscu_tls_support_probe ---"
  echo "getscu_help_tls_matches=$(getscu --help 2>&1 | grep -ci tls || true)"
  set +e
  getscu +tls "${FIXTURE_DIR}/registered-client.key" "${FIXTURE_DIR}/registered-client.crt" \
    +cf "${FIXTURE_DIR}/ca.crt" -aet SP0D_SCU_01 -aec CVNA_QR_SCP \
    -S -k StudyInstanceUID=1.2.826.0.1.3680043.10.999.3.1.1 127.0.0.1 "${QR_PORT}" 2>&1
  getscu_tls_exit=$?
  set -e
  echo "DCMTK_GETSCU_TLS_EXIT=${getscu_tls_exit}"
  echo "DCMTK_CROSSCHECK_END"
} > "${EVIDENCE_DIR}/t09-s03-dcmtk-crosscheck.log" 2>&1
cat "${EVIDENCE_DIR}/t09-s03-dcmtk-crosscheck.log"

echo "=== 9. require-user-identity server negative check ==="
dotnet "${QR_DLL}" server --host 127.0.0.1 --port "${UI_REQUIRED_PORT}" --fixtures "${FIXTURE_DIR}" \
  --require-user-identity --log-file "${EVIDENCE_DIR}/t09-s03-ui-required-server.jsonl" \
  > "${EVIDENCE_DIR}/t09-s03-ui-required-server.stdout.log" 2>&1 &
UI_REQUIRED_PID=$!
wait_ready "${EVIDENCE_DIR}/t09-s03-ui-required-server.stdout.log" "SP0D_SERVER_READY" "${UI_REQUIRED_PID}" "ui-required"

set +e
timeout 30 dotnet "${QR_DLL}" client --host 127.0.0.1 --port "${UI_REQUIRED_PORT}" \
  --fixtures "${FIXTURE_DIR}" --scenario ui-required-absent \
  --log-file "${EVIDENCE_DIR}/t09-s03-client.jsonl"
ui_required_exit=$?
set -e
echo "SP0D_UI_REQUIRED_CLIENT_EXIT=${ui_required_exit}"
if [[ "${ui_required_exit}" != "0" ]]; then
  CLIENT_FAIL=1
fi

# 给服务端异步 C-STORE 子操作响应日志留出写入时间
sleep 0.6
cleanup
UI_REQUIRED_PID=""
SC_PID=""
QR_PID=""

echo "=== 10. verify S03 logs and generate support matrix ==="
set +e
python3 "${SCRIPT_DIR}/verify_s03.py" \
  --evidence-dir "${EVIDENCE_DIR}" \
  --fixture-dir "${FIXTURE_DIR}"
VERIFY_EXIT=$?
set -e
echo "SP0D_S03_VERIFY_EXIT=${VERIFY_EXIT}"
echo "SP0D_S03_CLIENT_FAIL=${CLIENT_FAIL}"

if [[ "${CLIENT_FAIL}" == "0" && "${VERIFY_EXIT}" == "0" ]]; then
  echo "SP0D_S03_RUN=PASS"
  exit 0
fi
echo "SP0D_S03_RUN=FAIL"
exit 1

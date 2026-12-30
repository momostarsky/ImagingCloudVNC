#!/usr/bin/env bash
# 验证 AWS S3 夹具的凭据环境注入与真实连通分支；无测试账号时按 03 口径显式留待 M1 E1。
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
SPIKE_DIR="$(cd "${SCRIPT_DIR}/.." && pwd)"
DLL="${SPIKE_DIR}/bin/Debug/net10.0/CloudVNA.Spike.Sp0B.dll"

dotnet restore "${SPIKE_DIR}/Sp0B.Spike.csproj" --locked-mode --nologo --verbosity quiet
dotnet build "${SPIKE_DIR}/Sp0B.Spike.csproj" --no-restore --nologo --verbosity quiet -warnaserror >/dev/null

if [[ -z "${AWS_ACCESS_KEY_ID:-}" || -z "${AWS_SECRET_ACCESS_KEY:-}" ]]; then
  OUT="$(mktemp)"
  trap 'rm -f "${OUT}"' EXIT
  set +e
  env -u AWS_ACCESS_KEY_ID -u AWS_SECRET_ACCESS_KEY -u AWS_SESSION_TOKEN \
    dotnet "${DLL}" --backend aws --require-credentials >"${OUT}" 2>&1
  RC=$?
  set -e
  cat "${OUT}"
  if [[ "${RC}" -ne 2 ]] || ! grep -Fq "SP0B_AWS_REAL=SKIPPED_NO_CREDENTIALS" "${OUT}"; then
    echo "SP0B_AWS_NEGATIVE_CONTROL=FAIL expected_exit=2 actual_exit=${RC}" >&2
    exit 1
  fi
  echo "SP0B_AWS_CREDENTIALS_PRESENT=0"
  echo "SP0B_AWS_NEGATIVE_CONTROL=PASS missing_credentials_rejected=true"
  echo "SP0B_AWS_FIXTURE=PASS env_gated=true real_connectivity=SKIPPED_NO_CREDENTIALS deferred_to=M1_E1 rule=docs/dev/03_里程碑产物验证与输出文档规范.md"
  exit 0
fi

OUT="$(mktemp)"
trap 'rm -f "${OUT}"' EXIT
set +e
dotnet "${DLL}" --backend aws --require-credentials >"${OUT}" 2>&1
RC=$?
set -e
cat "${OUT}"
if [[ "${RC}" -ne 0 ]]; then
  echo "SP0B_AWS_FIXTURE=FAIL real_connectivity=FAIL exit=${RC}" >&2
  exit 1
fi
if grep -Fq "${AWS_ACCESS_KEY_ID}" "${OUT}" || grep -Fq "${AWS_SECRET_ACCESS_KEY}" "${OUT}"; then
  echo "SP0B_SECRET_REDACTION=FAIL generated_secret_found_in_output=true" >&2
  exit 1
fi
echo "SP0B_AWS_CREDENTIALS_PRESENT=1"
echo "SP0B_SECRET_REDACTION=PASS generated_secret_found_in_output=false"
echo "SP0B_AWS_FIXTURE=PASS env_gated=true real_connectivity=PASS"

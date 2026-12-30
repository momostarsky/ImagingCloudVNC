#!/usr/bin/env bash
# SP0-B S03：KMS 信封加密 AAD、条件写防覆盖与 objectVersionId 固定读取验证（CVNA-M0-T08-S03）。
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
SPIKE_DIR="$(cd "${SCRIPT_DIR}/.." && pwd)"
IMAGE="${SP0B_MINIO_IMAGE:-cvna-sp0b-minio:release-2025-07-23t15-54-02z}"
DLL="${SPIKE_DIR}/bin/Debug/net10.0/CloudVNA.Spike.Sp0B.dll"

if ! docker image inspect "${IMAGE}" >/dev/null 2>&1; then
  bash "${SCRIPT_DIR}/build-minio-fixture-image.sh"
fi

dotnet restore "${SPIKE_DIR}/Sp0B.Spike.csproj" --locked-mode --nologo --verbosity quiet
dotnet build "${SPIKE_DIR}/Sp0B.Spike.csproj" --no-restore --nologo --verbosity quiet -warnaserror >/dev/null

PORT="$(python3 - <<'PY'
import socket
s = socket.socket()
s.bind(("127.0.0.1", 0))
print(s.getsockname()[1])
s.close()
PY
)"
DATA_DIR="$(mktemp -d)"
CID=""
OUT="$(mktemp)"
cleanup() {
  if [[ -n "${CID}" ]]; then
    docker rm -f "${CID}" >/dev/null 2>&1 || true
  fi
  rm -rf "${DATA_DIR}" "${OUT}"
}
trap cleanup EXIT

ACCESS_KEY="sp0b$(python3 -c 'import secrets; print(secrets.token_hex(8))')"
SECRET_KEY="$(python3 -c 'import secrets; print(secrets.token_hex(24))')"
KMS_KEY_B64="$(python3 -c 'import base64, secrets; print(base64.b64encode(secrets.token_bytes(32)).decode())')"
BUCKET="cvna-sp0b-s03-$(python3 -c 'import secrets; print(secrets.token_hex(4))')"
NAME="cvna-sp0b-s03-$$"

CID="$(docker run -d --rm --name "${NAME}" \
  --user "$(id -u):$(id -g)" \
  -p "127.0.0.1:${PORT}:9000" \
  -e "MINIO_ROOT_USER=${ACCESS_KEY}" \
  -e "MINIO_ROOT_PASSWORD=${SECRET_KEY}" \
  -e "MINIO_KMS_SECRET_KEY=sp0b-kms:${KMS_KEY_B64}" \
  -v "${DATA_DIR}:/data" \
  "${IMAGE}")"

if ! python3 - "${PORT}" <<'PY'
import sys, time, urllib.request
port = sys.argv[1]
for _ in range(80):
    try:
        with urllib.request.urlopen(f"http://127.0.0.1:{port}/minio/health/live", timeout=2) as r:
            if r.status == 200:
                raise SystemExit(0)
    except Exception:
        time.sleep(0.5)
raise SystemExit(1)
PY
then
  echo "SP0B_MINIO_HEALTH=FAIL" >&2
  docker logs "${CID}" >&2 || true
  exit 1
fi

echo "SP0B_MINIO_IMAGE=${IMAGE} id=$(docker image inspect --format '{{.Id}}' "${IMAGE}")"
echo "SP0B_MINIO_VERSION=$(docker exec "${CID}" /usr/local/bin/minio --version | head -1)"
echo "SP0B_MINIO_HEALTH=PASS endpoint=http://127.0.0.1:${PORT}/minio/health/live"
echo "SP0B_CREDENTIAL_SOURCE=env_injection values_printed=0"

set +e
AWS_ACCESS_KEY_ID="${ACCESS_KEY}" \
AWS_SECRET_ACCESS_KEY="${SECRET_KEY}" \
AWS_REGION="us-east-1" \
SP0B_S3_ENDPOINT="http://127.0.0.1:${PORT}" \
SP0B_S3_BUCKET="${BUCKET}" \
  dotnet "${DLL}" \
    --backend minio \
    --scenario envelope-conditional \
    --create-bucket >"${OUT}" 2>&1
RC=$?
set -e
cat "${OUT}"
if [[ "${RC}" -ne 0 ]]; then
  echo "SP0B_S03_POC=FAIL exit=${RC}" >&2
  exit 1
fi
if grep -Fq "${ACCESS_KEY}" "${OUT}" || grep -Fq "${SECRET_KEY}" "${OUT}" || grep -Fq "${KMS_KEY_B64}" "${OUT}"; then
  echo "SP0B_SECRET_REDACTION=FAIL generated_secret_found_in_output=true" >&2
  exit 1
fi
echo "SP0B_SECRET_REDACTION=PASS generated_secret_found_in_output=false"
echo "SP0B_S03_RESULT=PASS"

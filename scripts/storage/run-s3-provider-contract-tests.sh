#!/usr/bin/env bash
set -euo pipefail

# 启动一次性本地 MinIO 容器并执行 CVNA-M1-T02-S01/S02/S03/S04 S3 Provider 契约测试。
# 证据边界：本脚本为本地等价环境（LOCAL_EQUIVALENT_NOT_AWS），不连接真实 AWS。
# TC-STO-017 1 GiB RSS 测试由 scripts/storage/run-s3-streaming-memory-tests.sh 在固定内存限额下单独执行。
# 用法：scripts/storage/run-s3-provider-contract-tests.sh [dotnet test 额外参数...]

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
IMAGE="${SP0B_MINIO_IMAGE:-cvna-sp0b-minio:release-2025-07-23t15-54-02z}"
CONTAINER_NAME="cvna-s3-contract-minio-$$"

if ! docker image inspect "${IMAGE}" >/dev/null 2>&1; then
  bash "${REPO_ROOT}/spikes/sp0-b-s3/scripts/build-minio-fixture-image.sh" >/dev/null
fi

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

cleanup() {
  if [[ -n "${CID}" ]]; then
    docker rm -f "${CID}" >/dev/null 2>&1 || true
  fi
  rm -rf "${DATA_DIR}"
}
trap cleanup EXIT

ACCESS_KEY="s3test$(python3 -c 'import secrets; print(secrets.token_hex(8))')"
SECRET_KEY="$(python3 -c 'import secrets; print(secrets.token_hex(24))')"
KMS_KEY_B64="$(python3 -c 'import base64, secrets; print(base64.b64encode(secrets.token_bytes(32)).decode())')"
KMS_KEY_ID="alias/cvna-contract"
BUCKET="cvna-s3-contract-$(python3 -c 'import secrets; print(secrets.token_hex(4))')"

CID="$(docker run -d --rm --name "${CONTAINER_NAME}" \
  --user "$(id -u):$(id -g)" \
  -p "127.0.0.1:${PORT}:9000" \
  -e "MINIO_ROOT_USER=${ACCESS_KEY}" \
  -e "MINIO_ROOT_PASSWORD=${SECRET_KEY}" \
  -e "MINIO_KMS_SECRET_KEY=${KMS_KEY_ID}:${KMS_KEY_B64}" \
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
  echo "S3_CONTRACT_MINIO_HEALTH=FAIL" >&2
  docker logs "${CID}" >&2 || true
  exit 1
fi

echo "S3_CONTRACT_ENV=LOCAL_EQUIVALENT_NOT_AWS backend=minio image=${IMAGE} endpoint_port=${PORT} bucket_created_by_fixture=true credential_source=env_injection values_printed=0"
echo "S3_CONTRACT_KMS=LOCAL_EQUIVALENT alias=${KMS_KEY_ID} master_key_source=env_injection values_printed=0"
echo "S3_CONTRACT_MINIO_SHA256=${SP0B_MINIO_IMAGE:-official-minio-release-mirror-eef6581f6509f43ece007a6f2eb4c5e3ce41498c8956e919a7ac7b4b170fa431}"

export CLOUDVNA_S3_TEST_ENDPOINT="http://127.0.0.1:${PORT}"
export CLOUDVNA_S3_TEST_ACCESS_KEY="${ACCESS_KEY}"
export CLOUDVNA_S3_TEST_SECRET_KEY="${SECRET_KEY}"
export CLOUDVNA_S3_TEST_REGION="us-east-1"
export CLOUDVNA_S3_TEST_BUCKET="${BUCKET}"
export CLOUDVNA_S3_TEST_KMS_KEY_ID="${KMS_KEY_ID}"
export CLOUDVNA_S3_TEST_MINIO_DATA_DIR="${DATA_DIR}"

FILTER="${S3_CONTRACT_FILTER:-FullyQualifiedName!~S3StreamingMemoryContractTests}"

dotnet test "${REPO_ROOT}/tests/integration/CloudVNA.S3ProviderContractTests/CloudVNA.S3ProviderContractTests.csproj" \
  -c Release --no-restore --filter "${FILTER}" "$@"

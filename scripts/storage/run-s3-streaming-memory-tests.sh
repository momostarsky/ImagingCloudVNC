#!/usr/bin/env bash
set -euo pipefail

# CVNA-M1-T02-S04：在固定内存限额的 cgroup 下执行 TC-STO-017 1 GiB 流式 Put/Get RSS 测试。
# 证据边界：本地 MinIO + systemd-run --user --scope（LOCAL_EQUIVALENT_NOT_AWS），不连接真实 AWS。
# 用法：scripts/storage/run-s3-streaming-memory-tests.sh [dotnet test 额外参数...]

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
IMAGE="${SP0B_MINIO_IMAGE:-cvna-sp0b-minio:release-2025-07-23t15-54-02z}"
CONTAINER_NAME="cvna-s3-memory-minio-$$"
MEMORY_LIMIT="${S3_MEMORY_LIMIT:-1G}"
RSS_CSV="${S3_RSS_CSV_PATH:-${REPO_ROOT}/docs/verification/artifacts/m1/perf/s3-streaming-rss.csv}"

if ! docker image inspect "${IMAGE}" >/dev/null 2>&1; then
  bash "${REPO_ROOT}/spikes/sp0-b-s3/scripts/build-minio-fixture-image.sh" >/dev/null
fi

if ! command -v systemd-run >/dev/null 2>&1 ||
  ! systemd-run --user --scope -q -p "MemoryMax=${MEMORY_LIMIT}" -p MemorySwapMax=0 -- true >/dev/null 2>&1; then
  echo "S3_MEMORY_ENV_ERROR=systemd-run cgroup memory scope unavailable" >&2
  exit 1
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
BUCKET="cvna-s3-memory-$(python3 -c 'import secrets; print(secrets.token_hex(4))')"

CID="$(docker run -d --rm --name "${CONTAINER_NAME}" \
  --user "$(id -u):$(id -g)" \
  -p "127.0.0.1:${PORT}:9000" \
  -e "MINIO_ROOT_USER=${ACCESS_KEY}" \
  -e "MINIO_ROOT_PASSWORD=${SECRET_KEY}" \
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
  echo "S3_MEMORY_MINIO_HEALTH=FAIL" >&2
  docker logs "${CID}" >&2 || true
  exit 1
fi

mkdir -p "$(dirname "${RSS_CSV}")"
rm -f "${RSS_CSV}"

echo "S3_MEMORY_ENV=LOCAL_EQUIVALENT_NOT_AWS backend=minio image=${IMAGE} endpoint_port=${PORT} bucket_created_by_fixture=true credential_source=env_injection values_printed=0 cgroup_driver=systemd-run_scope process_isolation=per_scenario memory_limit=${MEMORY_LIMIT} memory_swap_max=0 rss_csv=${RSS_CSV}"
echo "S3_CONTRACT_MINIO_SHA256=${SP0B_MINIO_IMAGE:-official-minio-release-mirror-eef6581f6509f43ece007a6f2eb4c5e3ce41498c8956e919a7ac7b4b170fa431}"

export CLOUDVNA_S3_TEST_ENDPOINT="http://127.0.0.1:${PORT}"
export CLOUDVNA_S3_TEST_ACCESS_KEY="${ACCESS_KEY}"
export CLOUDVNA_S3_TEST_SECRET_KEY="${SECRET_KEY}"
export CLOUDVNA_S3_TEST_REGION="us-east-1"
export CLOUDVNA_S3_TEST_BUCKET="${BUCKET}"
export CLOUDVNA_S3_RSS_CSV_PATH="${RSS_CSV}"

for TEST_FILTER in \
  "TcSto017_single_concurrency_1gib_streaming_rss_within_budget" \
  "TcSto017_ten_concurrent_1gib_streaming_rss_within_budget"; do
  systemd-run --user --scope -q -p "MemoryMax=${MEMORY_LIMIT}" -p MemorySwapMax=0 -- \
    dotnet test "${REPO_ROOT}/tests/integration/CloudVNA.S3ProviderContractTests/CloudVNA.S3ProviderContractTests.csproj" \
    -c Release --no-restore --filter "FullyQualifiedName~${TEST_FILTER}" "$@"
done

if [[ ! -s "${RSS_CSV}" ]]; then
  echo "S3_RSS_CSV_MISSING=${RSS_CSV}" >&2
  exit 1
fi

echo "S3_RSS_CSV=${RSS_CSV} rows=$(($(wc -l < "${RSS_CSV}") - 1))"

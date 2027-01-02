#!/usr/bin/env bash
set -euo pipefail

# 双后端契约测试矩阵入口：按 CLOUDVNA_S3_TEST_BACKEND 或 --backend 选择 minio / aws。
# 证据边界：
#   - minio：本地等价环境（LOCAL_EQUIVALENT_NOT_AWS），启动一次性 MinIO 并执行契约测试；
#   - aws：真实 AWS S3（AWS_S3），仅当 CLOUDVNA_S3_AWS_* 环境变量齐全时执行；
#          缺失时诚实输出 NOT_EXECUTED 并以退出码 3 结束，绝不伪造结果，也不打印任何凭据值。
# 用法：scripts/storage/run-s3-dual-backend-matrix.sh [--backend minio|aws] [dotnet test 额外参数...]

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
BACKEND="${CLOUDVNA_S3_TEST_BACKEND:-minio}"
if [[ "${1:-}" == "--backend" ]]; then
  BACKEND="${2:-}"
  shift 2 || true
fi
BACKEND="$(printf '%s' "${BACKEND}" | tr '[:upper:]' '[:lower:]')"

if [[ "${BACKEND}" == "minio" ]]; then
  echo "MATRIX_BACKEND=minio ENVIRONMENT=LOCAL_EQUIVALENT_NOT_AWS STATUS=EXECUTING SECRETS_LOGGED=false"
  CLOUDVNA_S3_TEST_BACKEND=minio bash "${REPO_ROOT}/scripts/storage/run-s3-provider-contract-tests.sh" "$@"
  echo "MATRIX_BACKEND=minio ENVIRONMENT=LOCAL_EQUIVALENT_NOT_AWS STATUS=EXECUTED EXIT=0"
  exit 0
fi

if [[ "${BACKEND}" != "aws" ]]; then
  echo "MATRIX_BACKEND=${BACKEND} STATUS=INVALID_BACKEND SECRETS_LOGGED=false" >&2
  exit 2
fi

REQUIRED_VARS=(
  CLOUDVNA_S3_AWS_ENDPOINT
  CLOUDVNA_S3_AWS_REGION
  CLOUDVNA_S3_AWS_BUCKET
  CLOUDVNA_S3_AWS_ACCESS_KEY
  CLOUDVNA_S3_AWS_SECRET_KEY
)
MISSING=()
for name in "${REQUIRED_VARS[@]}"; do
  if [[ -z "${!name:-}" ]]; then
    MISSING+=("${name}")
  fi
done

if [[ ${#MISSING[@]} -gt 0 ]]; then
  echo "MATRIX_BACKEND=aws ENVIRONMENT=AWS_S3 STATUS=NOT_EXECUTED REASON=AWS_CREDENTIALS_NOT_PROVIDED MISSING_ENV=$(IFS=,; echo "${MISSING[*]}") SECRETS_LOGGED=false"
  exit 3
fi

echo "MATRIX_BACKEND=aws ENVIRONMENT=AWS_S3 STATUS=EXECUTING CREDENTIAL_SOURCE=env_injection SECRETS_LOGGED=false"
export CLOUDVNA_S3_TEST_ENDPOINT="${CLOUDVNA_S3_AWS_ENDPOINT}"
export CLOUDVNA_S3_TEST_REGION="${CLOUDVNA_S3_AWS_REGION}"
export CLOUDVNA_S3_TEST_BUCKET="${CLOUDVNA_S3_AWS_BUCKET}"
export CLOUDVNA_S3_TEST_ACCESS_KEY="${CLOUDVNA_S3_AWS_ACCESS_KEY}"
export CLOUDVNA_S3_TEST_SECRET_KEY="${CLOUDVNA_S3_AWS_SECRET_KEY}"
if [[ -n "${CLOUDVNA_S3_AWS_SESSION_TOKEN:-}" ]]; then
  export CLOUDVNA_S3_TEST_SESSION_TOKEN="${CLOUDVNA_S3_AWS_SESSION_TOKEN}"
fi
FILTER="${S3_CONTRACT_FILTER:-FullyQualifiedName!~S3StreamingMemoryContractTests}"
dotnet test "${REPO_ROOT}/tests/integration/CloudVNA.S3ProviderContractTests/CloudVNA.S3ProviderContractTests.csproj" \
  -c Release --no-restore --filter "${FILTER}" "$@"
echo "MATRIX_BACKEND=aws ENVIRONMENT=AWS_S3 STATUS=EXECUTED EXIT=0"

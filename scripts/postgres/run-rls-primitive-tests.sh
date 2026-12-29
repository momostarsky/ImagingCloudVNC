#!/usr/bin/env bash
set -euo pipefail

# 启动一次性 PostgreSQL 16 容器，引导 RLS 角色并执行 TC-MT-001–006 原语级测试。
# 用法：scripts/postgres/run-rls-primitive-tests.sh [dotnet test 额外参数...]

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
PORT="${CLOUDVNA_RLS_TEST_PORT:-55443}"
CONTAINER_NAME="cvna-rls-primitive-pg-$$"
DATABASE_NAME="cloudvna_rls_test"

cleanup() {
  docker rm -f "${CONTAINER_NAME}" >/dev/null 2>&1 || true
}
trap cleanup EXIT

docker run --rm -d \
  --name "${CONTAINER_NAME}" \
  -e POSTGRES_HOST_AUTH_METHOD=trust \
  -e POSTGRES_USER=postgres \
  -e POSTGRES_DB=postgres \
  -p "127.0.0.1:${PORT}:5432" \
  postgres:16 >/dev/null

for _ in $(seq 1 60); do
  if docker exec "${CONTAINER_NAME}" pg_isready -U postgres -d postgres >/dev/null 2>&1; then
    break
  fi
  sleep 1
done

docker exec "${CONTAINER_NAME}" pg_isready -U postgres -d postgres >/dev/null
docker exec -i "${CONTAINER_NAME}" psql -v ON_ERROR_STOP=1 -U postgres -d postgres \
  < "${REPO_ROOT}/scripts/postgres/bootstrap-rls-roles.sql" >/dev/null
docker exec "${CONTAINER_NAME}" psql -v ON_ERROR_STOP=1 -U postgres -d postgres \
  -c "CREATE DATABASE ${DATABASE_NAME} OWNER cvna_migrator;" >/dev/null

export CLOUDVNA_RLS_TEST_POSTGRES="Host=127.0.0.1;Port=${PORT};Database=${DATABASE_NAME};Username=postgres;Pooling=false"

dotnet test "${REPO_ROOT}/tests/integration/CloudVNA.RlsPrimitiveTests/CloudVNA.RlsPrimitiveTests.csproj" \
  -c Release "$@"

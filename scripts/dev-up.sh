#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
COMPOSE_DIR="${ROOT_DIR}/deploy/compose"
COMPOSE_FILE="${COMPOSE_DIR}/compose.yaml"
ENV_FILE="${COMPOSE_DIR}/.env"
ENV_EXAMPLE="${COMPOSE_DIR}/.env.example"
PROJECT_NAME="${COMPOSE_PROJECT_NAME:-cloudvna}"

die() {
  echo "COMPOSE_FAIL: $*" >&2
  exit 1
}

require_cmd() {
  command -v "$1" >/dev/null 2>&1 || die "缺少命令 $1"
}

require_cmd docker
require_cmd dotnet
require_cmd openssl
docker compose version >/dev/null 2>&1 || die "Docker Compose v2 不可用"
docker info >/dev/null 2>&1 || die "Docker daemon 不可用"

if [[ ! -f "${ENV_FILE}" ]]; then
  cp "${ENV_EXAMPLE}" "${ENV_FILE}"
  for key in POSTGRES_PASSWORD CVNA_MIGRATOR_PASSWORD CVNA_APP_PASSWORD CVNA_WORKER_PASSWORD MINIO_ROOT_PASSWORD; do
    secret="$(openssl rand -hex 24)"
    sed -i "s|^${key}=__GENERATED__$|${key}=${secret}|" "${ENV_FILE}"
  done
  if grep -v '^#' "${ENV_FILE}" | grep -q '__GENERATED__'; then
    die "${ENV_FILE} 中仍有未替换占位符"
  fi
  chmod 600 "${ENV_FILE}"
  echo "COMPOSE_ENV=generated path=deploy/compose/.env"
else
  echo "COMPOSE_ENV=reused path=deploy/compose/.env"
fi

set -a
# shellcheck disable=SC1090
source "${ENV_FILE}"
set +a

ensure_image() {
  local image="$1"
  if ! docker image inspect "${image}" >/dev/null 2>&1; then
    echo "COMPOSE_PULL_IMAGE=${image}"
    docker pull "${image}" >/dev/null || die "无法拉取镜像 ${image}"
  fi
}

ensure_image "${POSTGRES_IMAGE:-postgres:16}"
ensure_image "${MINIO_IMAGE:-minio/minio:RELEASE.2025-07-23T15-54-02Z}"

HOSTS_IMAGE="${HOSTS_IMAGE:-cloudvna-hosts:local}"
if [[ "${CLOUDVNA_REBUILD_HOSTS:-0}" == "1" ]] || ! docker image inspect "${HOSTS_IMAGE}" >/dev/null 2>&1; then
  echo "COMPOSE_BUILD_HOSTS=start image=${HOSTS_IMAGE}"
  BUILD_DIR="${COMPOSE_DIR}/.build"
  rm -rf "${BUILD_DIR}"
  mkdir -p "${BUILD_DIR}/hosts" "${BUILD_DIR}/migrate"

  dotnet restore "${ROOT_DIR}/CloudVNA.sln" --locked-mode --nologo --verbosity quiet
  dotnet restore "${ROOT_DIR}/tools/CloudVNA.Migrate/CloudVNA.Migrate.csproj" --locked-mode --nologo --verbosity quiet

  for host in ApiHost IngestionHost DicomWebHost DimseHost WorkerHost; do
    dotnet publish "${ROOT_DIR}/src/hosts/CloudVNA.${host}/CloudVNA.${host}.csproj" \
      -c Release --no-restore --nologo --verbosity quiet \
      -p:UseAppHost=false \
      -o "${BUILD_DIR}/hosts/CloudVNA.${host}" \
      -p:DebugType=None -p:DebugSymbols=false
  done
  dotnet publish "${ROOT_DIR}/tools/CloudVNA.Migrate/CloudVNA.Migrate.csproj" \
    -c Release --no-restore --nologo --verbosity quiet \
    -p:UseAppHost=false \
    -o "${BUILD_DIR}/migrate" \
    -p:DebugType=None -p:DebugSymbols=false

  docker build --pull=false -f "${COMPOSE_DIR}/Dockerfile.hosts" -t "${HOSTS_IMAGE}" "${COMPOSE_DIR}" >/dev/null
  echo "COMPOSE_BUILD_HOSTS=done"
else
  echo "COMPOSE_BUILD_HOSTS=cached image=${HOSTS_IMAGE}"
fi

DC=(docker compose --env-file "${ENV_FILE}" -f "${COMPOSE_FILE}" -p "${PROJECT_NAME}")

if [[ "${1:-up}" == "--down" ]]; then
  "${DC[@]}" down -v --remove-orphans
  echo "COMPOSE_STACK_DOWN=PASS"
  exit 0
fi

"${DC[@]}" up -d --remove-orphans

wait_for_migrate() {
  local deadline=$((SECONDS + 120))
  while (( SECONDS < deadline )); do
    local cid
    cid="$("${DC[@]}" ps -a -q migrate 2>/dev/null | head -n1 || true)"
    if [[ -n "${cid}" ]]; then
      local status
      status="$(docker inspect --format '{{.State.Status}}' "${cid}" 2>/dev/null || true)"
      if [[ "${status}" == "exited" ]]; then
        local exit_code
        exit_code="$(docker inspect --format '{{.State.ExitCode}}' "${cid}")"
        if [[ "${exit_code}" == "0" ]]; then
          return 0
        fi
        "${DC[@]}" logs --tail=80 migrate >&2 || true
        die "migrate Job 退出码=${exit_code}"
      fi
      if [[ "${status}" == "dead" ]]; then
        "${DC[@]}" logs --tail=80 migrate >&2 || true
        die "migrate Job 状态=dead"
      fi
    fi
    sleep 1
  done
  "${DC[@]}" logs --tail=80 migrate >&2 || true
  die "等待 migrate Job 超时"
}

wait_for_health() {
  local services=(postgres minio api ingestion dicomweb dimse worker)
  local deadline=$((SECONDS + 180))
  while (( SECONDS < deadline )); do
    local healthy=0
    for service in "${services[@]}"; do
      local cid
      cid="$("${DC[@]}" ps -q "${service}" 2>/dev/null | head -n1 || true)"
      if [[ -z "${cid}" ]]; then
        continue
      fi
      local state health
      state="$(docker inspect --format '{{.State.Status}}' "${cid}" 2>/dev/null || true)"
      health="$(docker inspect --format '{{if .State.Health}}{{.State.Health.Status}}{{else}}none{{end}}' "${cid}" 2>/dev/null || true)"
      if [[ "${state}" == "running" && "${health}" == "healthy" ]]; then
        healthy=$((healthy + 1))
      fi
    done
    if (( healthy == ${#services[@]} )); then
      echo "COMPOSE_HEALTH=${healthy}/${#services[@]}"
      return 0
    fi
    sleep 1
  done
  "${DC[@]}" ps -a >&2 || true
  die "等待服务健康检查超时"
}

wait_for_migrate
wait_for_health

MIGRATE_LOGS="$("${DC[@]}" logs migrate)"
for marker in "COMPOSE_MIGRATIONS=PASS" "COMPOSE_RLS_CHECK=PASS" "COMPOSE_SYNTHETIC_SEED=PASS" "CLOUDVNA_MIGRATE_JOB=PASS"; do
  if ! grep -q "${marker}" <<<"${MIGRATE_LOGS}"; then
    "${DC[@]}" logs migrate >&2 || true
    die "migrate Job 缺少标记 ${marker}"
  fi
done

printf '%s\n' "${MIGRATE_LOGS}" | grep -E "COMPOSE_(MIGRATIONS|RLS_CHECK|SYNTHETIC_SEED)=|CLOUDVNA_MIGRATE_JOB="
echo "COMPOSE_PROJECT=${PROJECT_NAME}"
echo "COMPOSE_STACK_READY=PASS"
echo "COMPOSE_HOSTS_HEALTHY=5/5"
echo "COMPOSE_DEPENDENCIES_HEALTHY=2/2"

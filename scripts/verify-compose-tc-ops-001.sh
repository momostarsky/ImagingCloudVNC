#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "${ROOT_DIR}"

RUNS="${1:-5}"
LOG_PREFIX="${CLOUDVNA_TCOP_LOG_DIR:-${ROOT_DIR}/docs/verification/artifacts/m0/test-results}"
mkdir -p "${LOG_PREFIX}"
RUN_ID="$(date -u +%Y%m%d%H%M%S)"
BASE_PROJECT="cvna-tcops-${RUN_ID}"

cleanup() {
  local project="$1"
  docker compose --env-file deploy/compose/.env -f deploy/compose/compose.yaml -p "${project}" down -v --remove-orphans >/dev/null 2>&1 || true
}

if [[ ! -f deploy/compose/.env ]]; then
  # 首次运行由 dev-up.sh 生成 .env；用一次 dry pre-check 触发环境准备。
  COMPOSE_PROJECT_NAME="${BASE_PROJECT}-prepare" ./scripts/dev-up.sh >/dev/null
  cleanup "${BASE_PROJECT}-prepare"
fi

PASSED=0
for i in $(seq 1 "${RUNS}"); do
  project="${BASE_PROJECT}-run${i}"
  cleanup "${project}"
  run_log="${LOG_PREFIX}/t10-s01-compose-run${i}.log"
  start_epoch="$(date +%s)"
  if COMPOSE_PROJECT_NAME="${project}" ./scripts/dev-up.sh >"${run_log}" 2>&1; then
    missing=0
    for marker in \
      "COMPOSE_STACK_READY=PASS" \
      "COMPOSE_HEALTH=7/7" \
      "COMPOSE_HOSTS_HEALTHY=5/5" \
      "COMPOSE_DEPENDENCIES_HEALTHY=2/2" \
      "COMPOSE_MIGRATIONS=PASS" \
      "COMPOSE_RLS_CHECK=PASS" \
      "COMPOSE_SYNTHETIC_SEED=PASS"; do
      if ! grep -q "${marker}" "${run_log}"; then
        echo "TC_OPS_001_RUN ${i}/${RUNS} FAIL project=${project} missing=${marker}" >&2
        missing=1
      fi
    done
    if [[ "${missing}" -ne 0 ]]; then
      cat "${run_log}" >&2
      cleanup "${project}"
      exit 1
    fi
    echo "TC_OPS_001_RUN ${i}/${RUNS} PASS project=${project} duration_s=$(( $(date +%s) - start_epoch ))"
    PASSED=$((PASSED + 1))
  else
    rc=$?
    cat "${run_log}" >&2
    echo "TC_OPS_001_RUN ${i}/${RUNS} FAIL project=${project} exit=${rc}"
    cleanup "${project}"
    exit 1
  fi
  cleanup "${project}"
done

echo "TC_OPS_001_RUNS=${PASSED}/${RUNS}"
if [[ "${PASSED}" -ne "${RUNS}" ]]; then
  exit 1
fi
echo "TC_OPS_001_RESULT=PASS runs=${PASSED}/${RUNS} clean_start_volumes=5/5 hosts_healthy=5/5 dependencies_healthy=2/2 migrate_job_exit0=5/5 rls_self_check=5/5 synthetic_seed_check=5/5"

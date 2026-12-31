#!/usr/bin/env bash
set -euo pipefail

# PostgreSQL 初始化脚本（仅在首次空数据卷执行）：
# 1. bootstrap-rls-roles.sql 已先行创建 cvna_migrator/cvna_app/cvna_worker 角色；
# 2. 本脚本为角色设置由 scripts/dev-up.sh 生成的本地开发密码并创建 cloudvna 数据库。
psql -v ON_ERROR_STOP=1 --username "${POSTGRES_USER:-postgres}" --dbname postgres \
  --set=migrator_password="${CVNA_MIGRATOR_PASSWORD}" \
  --set=app_password="${CVNA_APP_PASSWORD}" \
  --set=worker_password="${CVNA_WORKER_PASSWORD}" <<'SQL'
ALTER ROLE cvna_migrator WITH LOGIN PASSWORD :'migrator_password';
ALTER ROLE cvna_app WITH LOGIN PASSWORD :'app_password';
ALTER ROLE cvna_worker WITH LOGIN PASSWORD :'worker_password';
SQL

psql -v ON_ERROR_STOP=1 --username "${POSTGRES_USER:-postgres}" --dbname postgres \
  -c "CREATE DATABASE cloudvna OWNER cvna_migrator;"

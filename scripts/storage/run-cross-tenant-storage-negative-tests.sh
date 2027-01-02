#!/usr/bin/env bash
set -euo pipefail

# CVNA-M1-T10-S01 跨租户/跨 IAM 凭据存储负向测试（本地等价环境 LOCAL_EQUIVALENT_NOT_AWS）。
# 启动两个独立 MinIO 实例与独立凭据，验证跨租户 GET/PUT/DELETE/LIST 拒绝率 100%。
# 用法：scripts/storage/run-cross-tenant-storage-negative-tests.sh [JSON 输出路径]

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
JSON_OUT="${1:-${REPO_ROOT}/docs/verification/artifacts/m1/t10-s01-cross-tenant-negative.json}"

python3 "${REPO_ROOT}/scripts/storage/cross-tenant-storage-negative-probe.py" "${JSON_OUT}"
echo "CROSS_TENANT_NEGATIVE_JSON=${JSON_OUT}"

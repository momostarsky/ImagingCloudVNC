#!/usr/bin/env bash
# SP0-C S01 隔离与版本锁定检查（CVNA-M0-T09-S01）。
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
SPIKE_DIR="$(cd "${SCRIPT_DIR}/.." && pwd)"
REPO_ROOT="$(cd "${SPIKE_DIR}/../.." && pwd)"
FAIL=0

pass() { echo "ISO_CHECK $1=PASS $2"; }
fail() { echo "ISO_CHECK $1=FAIL $2"; FAIL=1; }

# 1) 生产 src/ 无改动（相对 main 与工作树）。
SRC_STATUS="$(git -C "${REPO_ROOT}" status --porcelain -- src)"
SRC_DIFF="$(git -C "${REPO_ROOT}" diff --name-only main -- src)"
if [[ -z "${SRC_STATUS}" && -z "${SRC_DIFF}" ]]; then
  pass "src_unchanged" "srcDiffLines=0"
else
  fail "src_unchanged" "status=${SRC_STATUS} diff=${SRC_DIFF}"
fi

# 2) 生产代码/解决方案不引用 SP0-C 静态服务、mock 或 OHIF Spike。
REF_HITS="$({ grep -RInE 'sp0-c|sp0c|mock_dicomweb|static_server|@ohif/app' "${REPO_ROOT}/src" "${REPO_ROOT}/CloudVNA.sln" 2>/dev/null || true; } | wc -l | tr -d ' ')"
if [[ "${REF_HITS}" == "0" ]]; then
  pass "src_no_sp0c_refs" "matches=0"
else
  fail "src_no_sp0c_refs" "matches=${REF_HITS}"
fi

# 3) mock 与静态服务脚本仅位于 spikes/sp0-c-ohif/。
SERVER_COUNT=0
ONLY_IN_SPIKES=1
while IFS= read -r file; do
  [[ -z "${file}" ]] && continue
  SERVER_COUNT=$((SERVER_COUNT + 1))
  case "${file}" in
    "${SPIKE_DIR}/mock_dicomweb.py"|"${SPIKE_DIR}/static_server.py") ;;
    *) ONLY_IN_SPIKES=0 ;;
  esac
done < <(find "${REPO_ROOT}" \
  -path "${REPO_ROOT}/.git" -prune -o \
  -type f \( -name 'mock_dicomweb.py' -o -name 'static_server.py' \) -print | sort)
if [[ "${SERVER_COUNT}" -eq 2 && "${ONLY_IN_SPIKES}" == "1" ]]; then
  pass "mock_and_static_only_in_spikes" "files=2 path=spikes/sp0-c-ohif"
else
  fail "mock_and_static_only_in_spikes" "files=${SERVER_COUNT}"
fi

# 4) vendor 解包产物被 git 忽略，不提交大型 OHIF dist。
if git -C "${REPO_ROOT}" check-ignore -q "spikes/sp0-c-ohif/vendor/" \
  && git -C "${REPO_ROOT}" check-ignore -q "spikes/sp0-c-ohif/vendor/ohif-3.14.0/dist/index.html"; then
  pass "vendor_ignored" "vendor/ ignored=true"
else
  fail "vendor_ignored" "vendor/ not ignored"
fi
TRACKED_VENDOR="$(git -C "${REPO_ROOT}" ls-files spikes/sp0-c-ohif/vendor | wc -l | tr -d ' ')"
if [[ "${TRACKED_VENDOR}" == "0" ]]; then
  pass "vendor_not_tracked" "tracked=0"
else
  fail "vendor_not_tracked" "tracked=${TRACKED_VENDOR}"
fi

# 5) spike 内非 vendor 源文件规模受控（不含大文件/预构建产物）。
LARGE_FILES="$(find "${SPIKE_DIR}" \
  \( -path "${SPIKE_DIR}/vendor" -o -path "${SPIKE_DIR}/run" \) -prune -o \
  -type f -size +200k -print)"
if [[ -z "${LARGE_FILES}" ]]; then
  pass "spike_no_large_tracked_files" "threshold=200k hits=0"
else
  fail "spike_no_large_tracked_files" "hits=${LARGE_FILES}"
fi

# 6) 版本锁定文件与下载脚本一致性。
if LOCK_CHECK="$(python3 - "${SPIKE_DIR}/version.lock.json" "${SCRIPT_DIR}/fetch-ohif.sh" <<'PY'
import json
import pathlib
import sys

lock_path = pathlib.Path(sys.argv[1])
script_path = pathlib.Path(sys.argv[2])
lock = json.loads(lock_path.read_text(encoding="utf-8"))
script = script_path.read_text(encoding="utf-8")

errors = []
if lock["package"] != "@ohif/app":
    errors.append("package")
if lock["version"] != "3.14.0":
    errors.append("version")
if not lock["tarballUrl"].startswith("https://registry.npmjs.org/@ohif/app/-/app-"):
    errors.append("tarballUrl")
sha = lock["tarballSha256"]
if len(sha) != 64 or any(c not in "0123456789abcdef" for c in sha):
    errors.append("tarballSha256")
if len(lock["tarballSha1"]) != 40:
    errors.append("tarballSha1")
if len(lock["distTreeSha256"]) != 64:
    errors.append("distTreeSha256")
if lock["buildMethod"] != "official-prebuilt-dist-in-npm-tarball":
    errors.append("buildMethod")
if "version.lock.json" not in script:
    errors.append("fetch-script-lockbinding")
print(
    f"package={lock['package']} version={lock['version']} gitCommit={lock['gitCommit']} "
    f"sha256={sha[:16]}... errors={','.join(errors) if errors else 'none'}"
)
raise SystemExit(1 if errors else 0)
PY
)"; then
  pass "version_lock" "${LOCK_CHECK}"
else
  fail "version_lock" "${LOCK_CHECK}"
fi

# 7) spike 源文件不含密钥/令牌字面量。
SECRET_HITS="$({ grep -RInE 'ghp_[A-Za-z0-9]{20,}|github_pat_[A-Za-z0-9_]+|AKIA[0-9A-Z]{16}|BEGIN (RSA |EC |OPENSSH )?PRIVATE KEY|Bearer [A-Za-z0-9_-]{12,}' \
  "${SPIKE_DIR}" --exclude-dir=vendor --exclude-dir=run 2>/dev/null || true; } | wc -l | tr -d ' ')"
if [[ "${SECRET_HITS}" == "0" ]]; then
  pass "no_secret_literals" "matches=0"
else
  fail "no_secret_literals" "matches=${SECRET_HITS}"
fi

# 8) 架构测试已锁定 SP0-C 版本与隔离边界。
ARCH_TEST="${REPO_ROOT}/tests/architecture/CloudVNA.ArchitectureTests/SpikeIsolationTests.cs"
if grep -q "Sp0C_ohif_version_lock_is_pinned" "${ARCH_TEST}"; then
  pass "architecture_test_guard" "SpikeIsolationTests.cs contains Sp0C_ohif_version_lock_is_pinned"
else
  fail "architecture_test_guard" "missing Sp0C_ohif_version_lock_is_pinned"
fi

if [[ "${FAIL}" == "0" ]]; then
  echo "SP0C_S01_ISOLATION=PASS checks=9"
  exit 0
fi
echo "SP0C_S01_ISOLATION=FAIL"
exit 1

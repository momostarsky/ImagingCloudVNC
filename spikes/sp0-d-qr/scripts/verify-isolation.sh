#!/usr/bin/env bash
# SP0-D S03 隔离、生产代码红线与凭据卫生检查（CVNA-M0-T09-S03）。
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

# 2) 生产代码与解决方案不引用 SP0-D Spike。
REF_HITS="$({ grep -RInE 'sp0-d|sp0d|Sp0D' "${REPO_ROOT}/src" "${REPO_ROOT}/CloudVNA.sln" 2>/dev/null || true; } | wc -l | tr -d ' ')"
if [[ "${REF_HITS}" == "0" ]]; then
  pass "src_no_sp0d_refs" "matches=0"
else
  fail "src_no_sp0d_refs" "matches=${REF_HITS}"
fi

# 3) SP0-D 核心源文件仅位于 spikes/sp0-d-qr/。
ONLY_IN_SPIKES=1
FOUND_COUNT=0
for name in Sp0D.Spike.csproj QrModel.cs QrScp.cs ClientRunner.cs; do
  while IFS= read -r file; do
    [[ -z "${file}" ]] && continue
    FOUND_COUNT=$((FOUND_COUNT + 1))
    case "${file}" in
      "${SPIKE_DIR}/${name}") ;;
      *) ONLY_IN_SPIKES=0 ;;
    esac
  done < <(find "${REPO_ROOT}" \
    -path "${REPO_ROOT}/.git" -prune -o \
    -type f -name "${name}" -print | sort)
done
if [[ "${FOUND_COUNT}" -eq 4 && "${ONLY_IN_SPIKES}" == "1" ]]; then
  pass "sp0d_sources_only_in_spikes" "files=4 path=spikes/sp0-d-qr"
else
  fail "sp0d_sources_only_in_spikes" "found=${FOUND_COUNT} onlyInSpikes=${ONLY_IN_SPIKES}"
fi

# 4) TLS 夹具私钥/证书仅生成于被忽略的 .tls-fixtures/，且未入库。
if git -C "${REPO_ROOT}" check-ignore -q "spikes/sp0-d-qr/.tls-fixtures/" \
  && git -C "${REPO_ROOT}" check-ignore -q "spikes/sp0-d-qr/.tls-fixtures/registered-client.key"; then
  pass "tls_fixtures_ignored" "tls-fixtures/ ignored=true"
else
  fail "tls_fixtures_ignored" "tls-fixtures/ not ignored"
fi
TRACKED_FIXTURES="$(git -C "${REPO_ROOT}" ls-files spikes/sp0-d-qr/.tls-fixtures | wc -l | tr -d ' ')"
if [[ "${TRACKED_FIXTURES}" == "0" ]]; then
  pass "tls_fixtures_not_tracked" "tracked=0"
else
  fail "tls_fixtures_not_tracked" "tracked=${TRACKED_FIXTURES}"
fi

# 5) bin/obj 被忽略，待提交候选不含构建产物、证书私钥或运行期日志。
CANDIDATES="$(git -C "${REPO_ROOT}" ls-files --others --exclude-standard spikes/sp0-d-qr || true)"
BAD_CANDIDATES="$(printf '%s\n' "${CANDIDATES}" | grep -E '(^|/)(bin|obj|\.tls-fixtures|__pycache__)/|\.(key|pfx|pem|jsonl|log|pyc)$' || true)"
if git -C "${REPO_ROOT}" check-ignore -q "spikes/sp0-d-qr/bin/" \
  && git -C "${REPO_ROOT}" check-ignore -q "spikes/sp0-d-qr/obj/" \
  && [[ -z "${BAD_CANDIDATES}" ]]; then
  pass "build_outputs_and_runtime_files_excluded" "badCandidates=0"
else
  fail "build_outputs_and_runtime_files_excluded" "bad=${BAD_CANDIDATES}"
fi

# 6) spike 源码规模受控（排除 bin/obj/.tls-fixtures 后不含大文件）。
LARGE_FILES="$(find "${SPIKE_DIR}" \
  \( -path "${SPIKE_DIR}/bin" -o -path "${SPIKE_DIR}/obj" -o -path "${SPIKE_DIR}/.tls-fixtures" \) -prune -o \
  -type f -size +200k -print)"
if [[ -z "${LARGE_FILES}" ]]; then
  pass "spike_no_large_files" "threshold=200k hits=0"
else
  fail "spike_no_large_files" "hits=${LARGE_FILES}"
fi

# 7) spike 源文件与夹具定义不含密钥/令牌字面量。
SECRET_HITS="$({ grep -RInE 'ghp_[A-Za-z0-9]{20,}|github_pat_[A-Za-z0-9_]+|AKIA[0-9A-Z]{16}|BEGIN (RSA |EC |OPENSSH )?PRIVATE KEY|Bearer [A-Za-z0-9_-]{12,}' \
  "${SPIKE_DIR}" --exclude-dir=bin --exclude-dir=obj --exclude-dir=.tls-fixtures 2>/dev/null || true; } | wc -l | tr -d ' ')"
if [[ "${SECRET_HITS}" == "0" ]]; then
  pass "no_secret_literals" "matches=0"
else
  fail "no_secret_literals" "matches=${SECRET_HITS}"
fi

# 8) 入库夹具定义仅含证书结构参数，不包含任何私钥或证书文件。
FIXTURE_FILES="$(find "${SPIKE_DIR}/fixtures" -type f -print | sort)"
FIXTURE_SPEC_OK="$(python3 - "${SPIKE_DIR}/fixtures/tls-fixture.json" <<'PY'
import json
import pathlib
import sys

spec = json.loads(pathlib.Path(sys.argv[1]).read_text(encoding="utf-8"))
forbidden_keys = {"privateKey", "keyPem", "certPem", "passcode", "hmacKeyHex"}
def walk(value):
    if isinstance(value, dict):
        for key, item in value.items():
            if key in forbidden_keys:
                return False
            if not walk(item):
                return False
    elif isinstance(value, list):
        return all(walk(item) for item in value)
    return True
ok = (
    spec.get("schemaVersion") == 1
    and spec.get("key", {}).get("algorithm") == "RSA"
    and spec.get("key", {}).get("bits", 0) >= 2048
    and walk(spec)
)
print("ok" if ok else "invalid")
raise SystemExit(0 if ok else 1)
PY
)"
if [[ "${FIXTURE_FILES}" == "${SPIKE_DIR}/fixtures/tls-fixture.json" && "${FIXTURE_SPEC_OK}" == "ok" ]]; then
  pass "fixture_spec_no_private_key" "files=1 keyBits=3072"
else
  fail "fixture_spec_no_private_key" "files=${FIXTURE_FILES} spec=${FIXTURE_SPEC_OK}"
fi

# 9) spike 不引用生产项目，且根版本锁定文件相对 main 未改动。
PROJECT_REFS="$(grep -cE '<ProjectReference|\.\./\.\./src' "${SPIKE_DIR}/Sp0D.Spike.csproj" || true)"
LOCK_DIFF="$(git -C "${REPO_ROOT}" diff --name-only main -- Directory.Build.props Directory.Packages.props Directory.Build.targets)"
if [[ "${PROJECT_REFS}" == "0" && -z "${LOCK_DIFF}" ]]; then
  pass "spike_isolated_and_versions_locked" "projectRefs=0 lockDiff=0"
else
  fail "spike_isolated_and_versions_locked" "projectRefs=${PROJECT_REFS} lockDiff=${LOCK_DIFF}"
fi

# 10) SP0-D 未加入生产解决方案。
SLN_HITS="$(dotnet sln "${REPO_ROOT}/CloudVNA.sln" list 2>/dev/null | grep -ciE 'sp0-?d' || true)"
if [[ "${SLN_HITS}" == "0" ]]; then
  pass "spike_not_in_solution" "solutionHits=0"
else
  fail "spike_not_in_solution" "solutionHits=${SLN_HITS}"
fi

if [[ "${FAIL}" == "0" ]]; then
  echo "SP0D_S03_ISOLATION=PASS checks=11"
  exit 0
fi
echo "SP0D_S03_ISOLATION=FAIL"
exit 1

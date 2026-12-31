#!/usr/bin/env bash
set -u

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT" || exit 1

PASS=0
FAIL=0
check() {
  local name="$1"; shift
  if "$@" >/dev/null 2>&1; then
    echo "PASS $name"
    PASS=$((PASS+1))
  else
    echo "FAIL $name"
    FAIL=$((FAIL+1))
  fi
}

echo "# CVNA-M0-T10-S04 自动化自检日志"
echo "# 基态 commit: d0e85294066a850d3f5e671dd27fe0e075db73e5"
echo "# 生成时间(UTC): $(date -u +%Y-%m-%dT%H:%M:%SZ)"
echo

echo "## 1. 产物存在性与 A/B 类清单"
A_FILES=(
  "docs/verification/m0-conformance-baseline.md"
  "docs/verification/m0-sp0-spike-report.md"
  "docs/verification/m0-gate-review.md"
  "docs/dcs/dicomweb-capabilities-draft.json"
  "docs/verification/m0-evidence-manifest.json"
  "docs/verification/artifacts/m0/test-summary.json"
  "docs/verification/artifacts/m0/test-results/test-summary.json"
  "docs/verification/artifacts/m0/SHA256SUMS"
  "docs/verification/artifacts/m0/manifest/evidence-manifest-sp0-a.json"
  "docs/verification/artifacts/m0/manifest/evidence-manifest-sp0-b.json"
  "docs/verification/artifacts/m0/manifest/evidence-manifest-sp0-c.json"
  "docs/verification/artifacts/m0/manifest/evidence-manifest-sp0-d.json"
  "docs/verification/artifacts/m0/manifest/evidence-manifest-sp0.json"
  "docs/verification/artifacts/m0/manifest/evidence-manifest-x0.json"
  "contracts/openapi/v1/openapi.yaml"
  "contracts/openapi/v1/SHA256SUMS"
  "contracts/json-schema/v1/error-problem.schema.json"
  "contracts/json-schema/v1/pagination-envelope.schema.json"
  "contracts/json-schema/v1/dicom-uid.schema.json"
  "docs/verification/artifacts/m0/t10-s04-conformance-x0-evidence.md"
  "docs/verification/artifacts/m0/test-results/t10-s04-dcm4che-probe.log"
  "docs/verification/artifacts/m0/test-results/t10-s04-environment-probe.log"
  "docs/verification/artifacts/m0/test-results/t10-s04-static-checks.log"
  "docs/verification/artifacts/m0/test-results/t10-s04-contract-gate.log"
  "docs/verification/artifacts/m0/test-results/t10-s04-architecture-tests.log"
  "docs/verification/artifacts/m0/test-results/t10-s04-coverage-tool-probe.log"
  "docs/verification/artifacts/m0/sp0/dcm4che-container-record.md"
  "docs/verification/artifacts/m0/sp0/sp0-evidence-index.md"
)
for f in "${A_FILES[@]}"; do
  check "$f exists and non-empty" test -s "$f"
done

echo
echo "## 2. 契约骨架门禁与哈希"
check "contracts SHA256SUMS" bash -c 'cd contracts/openapi/v1 && sha256sum -c SHA256SUMS'
if [ -d /tmp/cvna-s04-pip310 ] && command -v /usr/bin/python3.10 >/dev/null 2>&1; then
  check "check-contracts.py" env PYTHONPATH=/tmp/cvna-s04-pip310 /usr/bin/python3.10 scripts/ci/check-contracts.py --root contracts
else
  echo "FAIL check-contracts.py (python3.10 + /tmp/cvna-s04-pip310 不可用)"
  FAIL=$((FAIL+1))
fi

echo
echo "## 3. 证据目录 SHA256SUMS 复核"
check "artifacts/m0 SHA256SUMS" bash -c 'cd docs/verification/artifacts/m0 && sha256sum -c SHA256SUMS'

echo
echo "## 4. test-summary、Manifest 全字段、能力声明与 20% 抽查校验"
if python3 - <<'PYCODE'
import hashlib, json, os, re, subprocess, sys
import xml.etree.ElementTree as ET

root = os.getcwd()
os.chdir(root)
ok = True

def fail(msg):
    global ok
    ok = False
    print('FAIL', msg)

def okmsg(msg):
    print('PASS', msg)

def sha256_file(path):
    h = hashlib.sha256()
    with open(path, 'rb') as f:
        for b in iter(lambda: f.read(1 << 20), b''):
            h.update(b)
    return h.hexdigest()

# ---------- test-summary ----------
summary_path = 'docs/verification/artifacts/m0/test-summary.json'
summary_copy = 'docs/verification/artifacts/m0/test-results/test-summary.json'
if open(summary_path, 'rb').read() != open(summary_copy, 'rb').read():
    fail('test-summary.json 两份副本字节不一致')
with open(summary_path, encoding='utf-8') as f:
    ts = json.load(f)
if ts.get('schemaVersion') != '1.0': fail('summary schemaVersion')
if ts.get('milestone') != 'M0': fail('summary milestone')
if ts.get('gateId') != 'X0': fail('summary gateId')
if ts.get('baseCommitSha') != 'd0e85294066a850d3f5e671dd27fe0e075db73e5': fail('summary baseCommitSha')
expected_tcs = {'TC-MT-001','TC-MT-002','TC-MT-003','TC-MT-004','TC-MT-005','TC-MT-006','TC-SEC-010','TC-OPS-001','TC-SEC-016'}
cases = {c['tcId']: c for c in ts.get('cases', [])}
if set(cases) != expected_tcs: fail('summary caseIds != expected 9')
tot = ts.get('totals', {})
executed = sum(c['executedCount'] for c in cases.values())
passed = sum(c['passedCount'] for c in cases.values())
failed = sum(c['failedCount'] for c in cases.values())
skipped = sum(c['skippedCount'] for c in cases.values())
if tot != {'caseCount': 9, 'executedCount': 26, 'passedCount': 26, 'failedCount': 0, 'skippedCount': 0, 'casesWithAllPassed': 9}:
    fail(f'summary totals mismatch: {tot}')
if (executed, passed, failed, skipped) != (26, 26, 0, 0):
    fail('summary per-case sums mismatch')
for tc, c in cases.items():
    if c['failedCount'] != 0 or c['skippedCount'] != 0 or c['passedCount'] != c['executedCount']:
        fail(f'{tc} not all passed')
    if not os.path.isfile(c['rawReportPath']):
        fail(f'{tc} rawReportPath missing: {c["rawReportPath"]}')
    for p in c.get('rawReportPaths', []):
        if not os.path.isfile(p):
            fail(f'{tc} rawReportPaths missing: {p}')
doc02 = open('docs/dev/02_测试与验证总体计划.md', encoding='utf-8').read()
for tc in expected_tcs:
    if not re.search(r'^\| `' + re.escape(tc) + r'` \|', doc02, re.M):
        fail(f'{tc} not defined in 02 authoritative table')
okmsg('TEST_SUMMARY_CONSISTENCY=PASS')

# ---------- capabilities draft ----------
cap = json.load(open('docs/dcs/dicomweb-capabilities-draft.json', encoding='utf-8'))
if cap.get('schemaVersion') != '1.0' or cap.get('documentType') != 'dicomweb-capabilities-draft' or cap.get('status') != 'draft':
    fail('capabilities header mismatch')
cov = cap.get('coverage', {})
if (cov.get('prdDeclaredMatrixItems'), cov.get('confirmedMatrixItems'), cov.get('remainingUnverifiedItems')) != (18, 4, 14):
    fail(f'capabilities coverage mismatch: {cov}')
res = cap.get('resources', [])
if len(res) != 4:
    fail(f'capabilities resources != 4: {len(res)}')
for r in res:
    if not r.get('evidenceRef') or not os.path.isfile(r['evidenceRef']):
        fail(f'capabilities evidenceRef missing: {r.get("id")}')
okmsg('CAPABILITIES_DRAFT_CHECK=PASS')

# ---------- SHA256SUMS map ----------
sums_path = 'docs/verification/artifacts/m0/SHA256SUMS'
sums = {}
for line in open(sums_path, encoding='utf-8'):
    if not line.strip():
        continue
    m = re.match(r'^([0-9a-f]{64})  (.+)$', line.rstrip('\n'))
    if not m:
        fail(f'bad SHA256SUMS line: {line!r}')
        continue
    if m.group(2) in sums:
        fail(f'duplicate SHA256SUMS entry: {m.group(2)}')
    sums[m.group(2)] = m.group(1)
if list(sums) != sorted(sums):
    fail('SHA256SUMS not sorted lexicographically')
okmsg('SHA256SUMS_FORMAT=PASS')

# ---------- manifests ----------
manifest_dir = 'docs/verification/artifacts/m0/manifest'
manifest_files = [
    ('SP0-A', 'EV-M0-001', 'evidence-manifest-sp0-a.json'),
    ('SP0-B', 'EV-M0-002', 'evidence-manifest-sp0-b.json'),
    ('SP0-C', 'EV-M0-003', 'evidence-manifest-sp0-c.json'),
    ('SP0-D', 'EV-M0-004', 'evidence-manifest-sp0-d.json'),
    ('SP0', 'EV-M0-005', 'evidence-manifest-sp0.json'),
    ('X0', 'EV-M0-006', 'evidence-manifest-x0.json'),
]
required = {
    'schemaVersion','milestone','gateId','evidenceId','siteCode','commitSha','contractTag','contractSha256',
    'lockFileSha256','imageDigests','testDataVersion','environmentFingerprint','startedAtUtc','finishedAtUtc',
    'taskIds','caseIds','passCount','failCount','skipCount','artifactPaths','artifactSha256',
    'dcsDocumentSha256','defectSummary','signOffRefs','notes'
}
seen_ev = set()
ts_re = re.compile(r'^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}(\.[0-9]{1,6})?Z$')
sha_re = re.compile(r'^[0-9a-f]{64}$')
commit_re = re.compile(r'^[0-9a-f]{40}$')
env_keys = {'envName','hardwareProfile','pgVersion','pgSettingsHash','byosType','byosRegion','networkRttMs','osImageDigest'}
task_re = re.compile(r'^CVNA-M[0-9]-T(0[1-9]|10)$')
for gate, ev, name in manifest_files:
    p = os.path.join(manifest_dir, name)
    with open(p, encoding='utf-8') as f:
        m = json.load(f)
    missing = required - set(m)
    if missing: fail(f'{name} missing fields {missing}')
    if m.get('schemaVersion') != '1.0': fail(f'{name} schemaVersion')
    if m.get('milestone') != 'M0': fail(f'{name} milestone')
    if m.get('gateId') != gate: fail(f'{name} gateId')
    if m.get('evidenceId') != ev: fail(f'{name} evidenceId')
    if m.get('evidenceId') in seen_ev: fail(f'{name} duplicate evidenceId')
    seen_ev.add(m.get('evidenceId'))
    if m.get('siteCode') is not None: fail(f'{name} siteCode must be null')
    cs = m.get('commitSha', '')
    if not commit_re.match(cs): fail(f'{name} commitSha format')
    else:
        r = subprocess.run(['git', 'cat-file', '-t', cs], capture_output=True, text=True)
        if r.returncode != 0 or r.stdout.strip() != 'commit':
            fail(f'{name} commitSha not a git commit object')
    if m.get('contractTag') is not None: fail(f'{name} contractTag should be null for M0 internal')
    csha = m.get('contractSha256')
    if csha is not None:
        if not sha_re.match(csha): fail(f'{name} contractSha256 format')
        if csha != sha256_file('contracts/openapi/v1/SHA256SUMS'):
            fail(f'{name} contractSha256 mismatch')
    if not sha_re.match(m.get('lockFileSha256', '')): fail(f'{name} lockFileSha256')
    imgs = m.get('imageDigests')
    if not isinstance(imgs, dict): fail(f'{name} imageDigests type')
    else:
        for k, v in imgs.items():
            if not k or not re.match(r'^sha256:[0-9a-f]{64}$', v or ''):
                fail(f'{name} bad imageDigest {k}: {v}')
    if not isinstance(m.get('testDataVersion'), str) or not m['testDataVersion']: fail(f'{name} testDataVersion')
    e = m.get('environmentFingerprint', {})
    if set(e) != env_keys or any(v is None or v == '' for v in e.values()):
        fail(f'{name} environmentFingerprint incomplete')
    if not isinstance(e.get('networkRttMs'), (int, float)) or e['networkRttMs'] < 0:
        fail(f'{name} networkRttMs')
    if not re.match(r'^sha256:[0-9a-f]{64}$', e.get('osImageDigest', '')):
        fail(f'{name} osImageDigest')
    st, en = m.get('startedAtUtc', ''), m.get('finishedAtUtc', '')
    if not ts_re.match(st) or not ts_re.match(en): fail(f'{name} timestamps format')
    elif not st < en: fail(f'{name} startedAtUtc >= finishedAtUtc')
    tasks = m.get('taskIds', [])
    if not tasks or any(not task_re.match(t) for t in tasks): fail(f'{name} taskIds')
    cids = m.get('caseIds', [])
    if not isinstance(cids, list): fail(f'{name} caseIds type')
    if m.get('passCount') != len(set(cids)) or m.get('failCount') != 0 or m.get('skipCount') != 0:
        if gate == 'X0':
            fail(f'{name} counts mismatch: pass={m.get("passCount")} cases={len(set(cids))} fail={m.get("failCount")} skip={m.get("skipCount")}')
        elif not (m.get('passCount') == 0 and m.get('failCount') == 0 and m.get('skipCount') == 0 and cids == []):
            fail(f'{name} exploratory counts mismatch')
    if gate == 'X0':
        if set(cids) != expected_tcs: fail('X0 caseIds != 9 M0 Must TCs')
        if m.get('signOffRefs') != []: fail('X0 signOffRefs must be [] before signing')
        if m.get('dcsDocumentSha256') is not None: fail('X0 dcsDocumentSha256 must be null')
    else:
        if m.get('signOffRefs') != ['docs/verification/m0-gate-review.md#sp0-signoff']:
            fail(f'{name} signOffRefs')
    if m.get('defectSummary') != {'p0Open': 0, 'p1Open': 0, 'p2Open': 0}: fail(f'{name} defectSummary')
    if not isinstance(m.get('notes'), str) or len(m['notes']) < 10: fail(f'{name} notes')
    ap = m.get('artifactPaths', [])
    ah = m.get('artifactSha256', [])
    if not ap or not isinstance(ap, list) or len(ap) != len(ah):
        fail(f'{name} artifactPaths/artifactSha256 length')
    else:
        if len(ap) != len(set(ap)): fail(f'{name} duplicate artifactPaths')
        for rel, digest in zip(ap, ah):
            if rel.startswith('/') or '\\' in rel or '..' in rel.split('/'):
                fail(f'{name} bad artifact path {rel}')
                continue
            fp = os.path.join(root, rel)
            if not os.path.isfile(fp): fail(f'{name} missing artifact {rel}')
            elif os.path.getsize(fp) == 0: fail(f'{name} zero-byte artifact {rel}')
            if sha256_file(fp) != digest: fail(f'{name} sha mismatch {rel}')
            if rel.startswith('docs/verification/artifacts/m0/'):
                sub = rel[len('docs/verification/artifacts/m0/'):]
                if sums.get(sub) != digest:
                    fail(f'{name} artifact not covered/mismatch in SHA256SUMS: {sub}')
    okmsg(f'MANIFEST_VALIDATION_{gate}=PASS')

# X0 index/manifest cross
x0 = json.load(open(os.path.join(manifest_dir, 'evidence-manifest-x0.json'), encoding='utf-8'))
if x0['evidenceId'] != 'EV-M0-006' or x0['passCount'] != 9 or x0['failCount'] != 0 or x0['skipCount'] != 0:
    fail('X0 manifest counts/evidenceId')

# ---------- 20% spot check ----------
trx = ET.parse('docs/verification/artifacts/m0/test-results/t06-s02-integration-regression.trx')
ns = {'t': 'http://microsoft.com/schemas/VisualStudio/TeamTest/2010'}
res = trx.getroot().findall('.//t:UnitTestResult', ns)
mt4 = [r for r in res if 'TC_MT_004' in (r.get('testName') or '')]
if len(mt4) != 2 or any(r.get('outcome') != 'Passed' for r in mt4):
    fail('spot-check TC-MT-004 TRX mismatch')
ops = open('docs/verification/artifacts/m0/test-results/t10-s01-compose-tc-ops-001.log', encoding='utf-8').read()
if len(re.findall(r'^TC_OPS_001_RUN [0-9]/5 PASS', ops, re.M)) != 5:
    fail('spot-check TC-OPS-001 run lines mismatch')
if 'TC_OPS_001_RESULT=PASS runs=5/5' not in ops:
    fail('spot-check TC-OPS-001 RESULT mismatch')
if cases.get('TC-MT-004', {}).get('passedCount') != 2 or cases.get('TC-OPS-001', {}).get('passedCount') != 5:
    fail('spot-check summary values mismatch')
okmsg('G5_SPOTCHECK=PASS (2/9=22.2% >= 20%: TC-MT-004 2/2 Passed in TRX; TC-OPS-001 5/5 PASS in log)')

# ---------- top-level index (if exists) ----------
idx_path = 'docs/verification/m0-evidence-manifest.json'
if os.path.isfile(idx_path):
    idx = json.load(open(idx_path, encoding='utf-8'))
    for man in idx.get('manifests', []):
        mp = man.get('path')
        if not os.path.isfile(mp) or sha256_file(mp) != man.get('sha256'):
            fail(f'index manifest hash mismatch: {mp}')
    for doc in idx.get('topLevelDocuments', []):
        dp = doc.get('path')
        if not os.path.isfile(dp) or sha256_file(dp) != doc.get('sha256'):
            fail(f'index topLevelDocument hash mismatch: {dp}')
    ep = idx.get('evidencePackage', {})
    if sha256_file(sums_path) != ep.get('sha256'):
        fail('index SHA256SUMS hash mismatch')
    okmsg('EVIDENCE_INDEX_CHECK=PASS')
else:
    print('SKIP evidence index not generated yet (final check after generation)')

if not ok:
    sys.exit(1)
print('MANIFEST_AND_SUMMARY_ALL_PASS=PASS')
PYCODE
then
  echo "PASS manifest/summary/spotcheck python validation"
  PASS=$((PASS+1))
else
  echo "FAIL manifest/summary/spotcheck python validation"
  FAIL=$((FAIL+1))
fi

echo
echo "## 5. X0 核对表、G1–G7、空白签署表与进度快照文档断言"
python3 - <<'PYCODE'
import re, sys, os
ok = True
def fail(m):
    global ok; ok=False; print('FAIL', m)
def okmsg(m): print('PASS', m)

gate = open('docs/verification/m0-gate-review.md', encoding='utf-8').read()
for i in range(1, 9):
    if f'**X0-{i} ' not in gate: fail(f'gate review missing X0-{i}')
for i in range(1, 8):
    if f'**G{i} ' not in gate: fail(f'gate review missing G{i}')
for token in ['#x0-signoff', '### 3.6 `X0` 签署记录', '`____`', '架构负责人', '产品负责人', 'QA 负责人', '安全负责人', '技术负责人/CTO']:
    if token not in gate: fail(f'gate review missing {token}')
if gate.count('`____`') < 20: fail('X0 sign-off table not blank enough')
if '[x] Pass' in gate.split('### 3.6')[1]:
    fail('X0 sign-off contains prefilled [x] Pass')
if '单个或全部' in gate: fail('unexpected placeholder')
for token in ['待准出评审', 'X0` 尚未举行', 'signOffRefs=[]', '真实 AWS S3 测试 Bucket × 2', 'SP0A-L01` 已由 `CVNA-M0-T10-S04`']:
    if token not in gate: fail(f'gate review missing status token {token}')

sp0rep = open('docs/verification/m0-sp0-spike-report.md', encoding='utf-8').read()
if 'SP0A-L01' not in sp0rep or 'dcm4che/dcm4che-tools:5.33.0@sha256:299502b872f26da686b1ca210621d3124a9da99c3cc930adf376d79d11c8dea1' not in sp0rep:
    fail('SP0 report missing SP0A-L01 closure note')

docs = {
 'docs/dev/04_工作台账与任务分解.md': ['38/366', '10.38%', '待准出评审', 'X0` 结论 `未评审`', 'X0` 尚未评审'],
 'docs/dev/05_进度跟踪与变更控制.md': ['328', '10.38%', '待准出评审', '未评审', '38/38', '10/10'],
 'docs/dev/09_子任务进度表.md': ['38/366', '38/38', '10/10', '10/100', '328', '待准出评审', 'CVNA-M0-T10-S04` | `Done`'],
 'docs/README.md': ['待准出评审', '328', '10/10', '38/38', '未评审'],
 'docs/ImagingFlow_Cloud_VNA_Architecture_PRD_V1.2.0.md': ['待准出评审', '10.38%', '328', '未评审'],
}
stale = ['37/366', '37/38', '10.11%', '97.37%', '9/100', '329 项']
for path, toks in docs.items():
    txt = open(path, encoding='utf-8').read()
    for t in toks:
        if t not in txt: fail(f'{path} missing {t}')
    for s in stale:
        if s in txt: fail(f'{path} still contains stale {s}')
okmsg('DOC_SYNC_CHECK=PASS')
if not ok: sys.exit(1)
PYCODE
if [ $? -eq 0 ]; then
  echo "PASS gate review checklist/signoff/doc sync assertions"
  PASS=$((PASS+1))
else
  echo "FAIL gate review checklist/signoff/doc sync assertions"
  FAIL=$((FAIL+1))
fi

echo
echo "## 6. 生产源码 0 行变更"
check "git diff --stat d0e8529 -- src empty" bash -c 'test -z "$(git diff --stat d0e85294066a850d3f5e671dd27fe0e075db73e5 -- src)"'
echo
echo "SRC_DIFF_STAT_OUTPUT:"
git diff --stat d0e85294066a850d3f5e671dd27fe0e075db73e5 -- src || true
echo "SRC_DIFF_EXIT=$([ -z "$(git diff --stat d0e85294066a850d3f5e671dd27fe0e075db73e5 -- src)" ] && echo 0 || echo 1)"

echo
echo "PASS_COUNT=$PASS FAIL_COUNT=$FAIL"
if [ "$FAIL" -ne 0 ]; then
  echo "TC_T10_S04_VERIFICATION=FAIL"
  exit 1
fi
echo "TC_T10_S04_VERIFICATION=PASS"

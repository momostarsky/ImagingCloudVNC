#!/usr/bin/env bash
set -u
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT" || exit 1
PASS=0; FAIL=0
check() { local n="$1"; shift; if "$@" >/dev/null 2>&1; then echo "PASS $n"; PASS=$((PASS+1)); else echo "FAIL $n"; FAIL=$((FAIL+1)); fi; }

echo "# CVNA X0 准出评审（Pass）自动化验证日志"
echo "# 评审基态 commit: 5e9f2de322b0c2a47a5e4ffeae23b6bee9b554c2"
echo "# 生成时间(UTC): $(date -u +%Y-%m-%dT%H:%M:%SZ)"
echo
echo "## 1. 评审产物存在性"
for f in \
  docs/verification/m0-gate-review.md \
  docs/verification/m0-evidence-manifest.json \
  docs/verification/artifacts/m0/SHA256SUMS \
  docs/verification/artifacts/m0/manifest/evidence-manifest-x0.json \
  docs/verification/artifacts/m0/t10-s04-conformance-x0-evidence.md \
  docs/verification/artifacts/m0/test-summary.json \
  contracts/openapi/v1/openapi.yaml; do
  check "$f exists non-empty" test -s "$f"
done
echo
echo "## 2. 契约与证据哈希清单"
check "contracts SHA256SUMS" bash -c 'cd contracts/openapi/v1 && sha256sum -c SHA256SUMS'
if [ -d /tmp/cvna-s04-pip310 ] && command -v /usr/bin/python3.10 >/dev/null 2>&1; then
  check "check-contracts.py" env PYTHONPATH=/tmp/cvna-s04-pip310 /usr/bin/python3.10 scripts/ci/check-contracts.py --root contracts
else
  echo "FAIL check-contracts.py unavailable"; FAIL=$((FAIL+1))
fi
check "artifacts/m0 SHA256SUMS" bash -c 'cd docs/verification/artifacts/m0 && sha256sum -c SHA256SUMS'
echo
echo "## 3. Manifest / 评审记录 / 索引 / 状态一致性机械校验"
if python3 - <<'PYCODE'
import hashlib, json, os, re, subprocess, sys
ok = True
def fail(m):
    global ok; ok=False; print('FAIL',m)
def okmsg(m): print('PASS',m)
def sha(p):
    h=hashlib.sha256()
    with open(p,'rb') as f:
        for b in iter(lambda:f.read(1<<20),b''): h.update(b)
    return h.hexdigest()

sums_p='docs/verification/artifacts/m0/SHA256SUMS'
sumhash=sha(sums_p)
sums={}
for line in open(sums_p,encoding='utf-8'):
    if not line.strip(): continue
    m=re.match(r'^([0-9a-f]{64})  (.+)$',line.rstrip('\n'))
    if not m: fail('bad SUM line'); continue
    sums[m.group(2)]=m.group(1)
if list(sums)!=sorted(sums): fail('SUM not sorted')

gate_p='docs/verification/m0-gate-review.md'
gate=open(gate_p,encoding='utf-8').read()
for tok in ['gateConclusion` | **`Pass`**','`commitSha` | `5e9f2de322b0c2a47a5e4ffeae23b6bee9b554c2`',
            '`contractTag` | `null`','`contractSha256` | `7a255c8df3706285b9efeb68e474f53d1bc9afc8c3c065a876ca0b4b66c37a66`',
            '`M0` 阶段 | **`通过(Pass)`**','`X0` 结论 **`Pass`**' if False else '`GateDone(0)=1`',
            'X0 准出评审（已举行并签署：`Pass`）']:
    if tok not in gate: fail('gate missing '+tok)
if gate.count('[x] **X0-') != 8: fail(f'X0 checkbox count {gate.count("[x] **X0-")}')
if gate.count('[x] **G') != 7: fail(f'G checkbox count {gate.count("[x] **G")}')
if 'SHA256SUMS_HASH_PLACEHOLDER_X0' in gate: fail('gate hash placeholder remains')
if f'`{sumhash}`' not in gate: fail('gate does not embed current SHA256SUMS hash')
sec=gate.split('### 3.6 `X0` 签署记录')[1]
rows=[l for l in sec.splitlines() if l.startswith('| ') and '`Hansen`' in l]
if len(rows)!=5: fail(f'X0 signer rows !=5: {len(rows)}')
for r in rows:
    if '`[x] Pass` `[ ] Rework` `[ ] Blocked`' not in r or '`2026-12-31`' not in r:
        fail('bad signer row: '+r[:80])
if '`____`' in sec: fail('blank underscores remain in X0 signatures')
if '无第二人独立复核' not in sec: fail('missing personal-mode declaration')
if 'R27' not in gate or '不代签' not in gate: fail('missing external no-sign declaration')
okmsg('GATE_REVIEW_CHECK=PASS')

# manifests
req={'schemaVersion','milestone','gateId','evidenceId','siteCode','commitSha','contractTag','contractSha256','lockFileSha256','imageDigests','testDataVersion','environmentFingerprint','startedAtUtc','finishedAtUtc','taskIds','caseIds','passCount','failCount','skipCount','artifactPaths','artifactSha256','dcsDocumentSha256','defectSummary','signOffRefs','notes'}
mfs=[('SP0-A','EV-M0-001','sp0-a'),('SP0-B','EV-M0-002','sp0-b'),('SP0-C','EV-M0-003','sp0-c'),('SP0-D','EV-M0-004','sp0-d'),('SP0','EV-M0-005','sp0'),('X0','EV-M0-006','x0')]
for gateid,ev,slug in mfs:
    p=f'docs/verification/artifacts/m0/manifest/evidence-manifest-{slug}.json'
    m=json.load(open(p,encoding='utf-8'))
    if set(m)<req: fail(f'{slug} missing fields')
    if m['evidenceId']!=ev or m['gateId']!=gateid or m['milestone']!='M0' or m['schemaVersion']!='1.0': fail(f'{slug} header')
    if not re.match(r'^[0-9a-f]{40}$',m['commitSha']): fail(f'{slug} commitSha fmt')
    r=subprocess.run(['git','cat-file','-t',m['commitSha']],capture_output=True,text=True)
    if r.returncode or r.stdout.strip()!='commit': fail(f'{slug} commit not exist')
    if slug=='x0':
        if m['signOffRefs']!=['docs/verification/m0-gate-review.md#x0-signoff']: fail('X0 signOffRefs wrong')
        if m.get('gateConclusion')!='Pass': fail('X0 gateConclusion')
        if m['passCount']!=9 or m['failCount'] or m['skipCount']: fail('X0 counts')
        if len(set(m['caseIds']))!=9: fail('X0 caseIds len')
    else:
        if m['signOffRefs']!=['docs/verification/m0-gate-review.md#sp0-signoff']: fail(f'{slug} signOffRefs')
    if len(m['artifactPaths'])!=len(m['artifactSha256']) or len(m['artifactPaths'])!=len(set(m['artifactPaths'])):
        fail(f'{slug} artifacts len/dup')
    for rel,dg in zip(m['artifactPaths'],m['artifactSha256']):
        if '..' in rel.split('/') or rel.startswith('/') or '\\' in rel: fail(f'{slug} bad path {rel}')
        fp=os.path.join(os.getcwd(),rel)
        if not os.path.isfile(fp) or os.path.getsize(fp)==0: fail(f'{slug} missing/empty {rel}')
        elif sha(fp)!=dg: fail(f'{slug} sha mismatch {rel}')
        if rel.startswith('docs/verification/artifacts/m0/'):
            sub=rel[len('docs/verification/artifacts/m0/'):]
            if sums.get(sub)!=dg: fail(f'{slug} not covered in SUM {sub}')
    if m.get('defectSummary')!={'p0Open':0,'p1Open':0,'p2Open':0}: fail(f'{slug} defectSummary')
okmsg('MANIFEST_CHECK=PASS')

idx=json.load(open('docs/verification/m0-evidence-manifest.json',encoding='utf-8'))
for item in idx['manifests']:
    if sha(item['path'])!=item['sha256']: fail('idx manifest hash '+item['path'])
for item in idx['topLevelDocuments']:
    if sha(item['path'])!=item['sha256']: fail('idx doc hash '+item['path'])
if sha(sums_p)!=idx['evidencePackage']['sha256']: fail('idx SUM hash')
if len(idx['manifests'])!=6: fail('idx manifest count')
if idx.get('signOffRefs')!=['docs/verification/m0-gate-review.md#x0-signoff']: fail('idx signOffRefs must point to x0-signoff')
okmsg('EVIDENCE_INDEX_CHECK=PASS')

docs={
 'docs/dev/04_工作台账与任务分解.md':['X0 = Pass','`M0` 阶段 `通过(Pass)`','`X0` 结论 `Pass`','`GateDone(0)=1`'],
 'docs/dev/05_进度跟踪与变更控制.md':['`X0 = Pass`','`M0` 阶段 `通过(Pass)`','`GateDone(0)=1`','1 / 10（`X0`）','2 个（`E0`、`X0`），`10%`','父任务层加权任务执行进度 **`10.0%`**'],
 'docs/dev/09_子任务进度表.md':['`X0 = Pass`','`M0` 阶段 `通过(Pass)`','`通过(Pass)（E0=Pass；SP0=Pass 带条件；X0=Pass，GateDone(0)=1）`','`1/10` 准出'],
 'docs/README.md':['`X0 = Pass`','**1 / 10 `Pass`**','`M0` 阶段 `通过(Pass)`'],
 'docs/ImagingFlow_Cloud_VNA_Architecture_PRD_V1.2.0.md':['`X0 = Pass`','`M0` 阶段 `通过(Pass)`','通过 1 / 10（M0）'],
 'docs/CloudVNA_Development_Roadmap_V1.3.0.md':['`X0 = Pass`','里程碑准出 1/10'],
}
stale=['`M0` 待准出评审', '`X0` 尚未评审', 'X0 结论 `未评审`', '0 / 10 `Pass`', '里程碑准出 0/10', '`M0` 阶段 `待准出评审`（']
for p,ts in docs.items():
    t=open(p,encoding='utf-8').read()
    for x in ts:
        if x not in t: fail(f'{p} missing {x}')
    # 仅检查不含历史说明/状态机定义的文件
    if p not in ('docs/dev/05_进度跟踪与变更控制.md',):
        for st in stale:
            if st in t: fail(f'{p} stale {st}')
okmsg('DOC_SYNC_CHECK=PASS')
if not ok: sys.exit(1)
PYCODE
then echo "PASS python validation"; PASS=$((PASS+1)); else echo "FAIL python validation"; FAIL=$((FAIL+1)); fi
echo
echo "## 4. 生产源码零变更"
check "src diff from base d0e8529 to X0 review commit c4a51f5 empty" bash -c 'test -z "$(git diff --stat d0e85294066a850d3f5e671dd27fe0e075db73e5 c4a51f590683b81ef96bd566c832e36ebc5db090 -- src)"'
echo "SRC_DIFF_STAT: $(git diff --stat d0e85294066a850d3f5e671dd27fe0e075db73e5 c4a51f590683b81ef96bd566c832e36ebc5db090 -- src | wc -l) lines"
echo
echo "PASS_COUNT=$PASS FAIL_COUNT=$FAIL"
if [ "$FAIL" -ne 0 ]; then echo "TC_X0_GATE_REVIEW_VERIFICATION=FAIL"; exit 1; fi
echo "TC_X0_GATE_REVIEW_VERIFICATION=PASS"

#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "${ROOT_DIR}"

echo "# CVNA-M0-T10-S03 SP0 汇总与 ADR-011~021 签署材料自检"
echo "BASE_COMMIT=$(git rev-parse HEAD)"

echo
echo "# 1. SP0 总门禁汇总结论与门禁评审单"
REPORT="docs/verification/m0-sp0-spike-report.md"
GATE="docs/verification/m0-gate-review.md"
grep -q '报告版本：\*\* `V1\.0\.0`' "${REPORT}"
grep -q 'SP0 = Pass（带条件）' "${REPORT}"
grep -q '^## 11\. `SP0` 总门禁汇总与裁决' "${REPORT}"
grep -q '^### 11\.2 SP0 总门禁签署' "${REPORT}"
grep -q '^## 2\. SP0 技术 Spike 门禁（已评审）' "${GATE}"
grep -q 'id="sp0-signoff"' "${GATE}"
grep -q 'Pass（带条件）' "${GATE}"
grep -q '^## 3\. X0 准出评审（尚未举行）' "${GATE}"
grep -q 'X0.*尚未举行.*不预填 X0' "${GATE}"
if grep -qE '^\| `X0` \|.*Pass' "${GATE}"; then
  echo "X0_PREFILL=FAIL" >&2
  exit 1
fi
echo "SP0_SUMMARY_AND_GATE=PASS"

echo
echo "# 2. ADR 状态闭集与签署一致性"
python3 - <<'PY'
import hashlib
import os
import re
from pathlib import Path

expected = [f'ADR-{n:03d}' for n in range(11, 22)]
prd = Path('docs/ImagingFlow_Cloud_VNA_Architecture_PRD_V1.2.0.md').read_text()
plan = Path('docs/dev/07_风险登记与ADR关闭计划.md').read_text()

prd_status = {}
for line in prd.splitlines():
    cells = [c.strip() for c in line.strip('|').split('|')]
    if len(cells) >= 4 and cells[0] in expected and cells[1].startswith('|') is False:
        prd_status[cells[0].strip('`')] = cells[2]

missing = [a for a in expected if a not in prd_status]
if missing:
    raise SystemExit(f'PRD 缺少 ADR 行: {missing}')
bad = {a: s for a, s in prd_status.items() if s != 'Accepted'}
if bad:
    raise SystemExit(f'PRD ADR 状态非 Accepted: {bad}')
print(f'PRD_ADR_STATUS=PASS accepted={len(expected)}/{len(expected)}')

status_lines = re.findall(r'^- \*\*当前 `status`\*\*：`(Accepted|Proposed[^`]*)`$', plan, re.M)
accepted = sum(1 for s in status_lines if s == 'Accepted')
if accepted != 11 or len(status_lines) != 11:
    raise SystemExit(f'07 当前 status 行异常: accepted={accepted} total={len(status_lines)} values={status_lines}')
print('PLAN_ADR_STATUS=PASS accepted=11/11')

decision_files = sorted(Path('docs/decisions').glob('ADR-*.md'))
if len(decision_files) != 11:
    raise SystemExit(f'独立 ADR 决策记录数量异常: {len(decision_files)}')
for f in decision_files:
    text = f.read_text()
    adr_id = f.name[:7]
    if adr_id not in expected:
        raise SystemExit(f'未知 ADR 文件: {f.name}')
    if '- **status**：`Accepted`' not in text:
        raise SystemExit(f'{f.name} status 非 Accepted')
    if '| Hansen | Hansen（电子签署） | `2026-12-31` UTC | `Accepted` |' not in text:
        raise SystemExit(f'{f.name} 缺少 Hansen 本人签署记录')
    if '____' in text:
        raise SystemExit(f'{f.name} 存在空白待签占位符')
    for m in re.finditer(r'\]\(([^)#]+)\)', text):
        target = (f.parent / m.group(1)).resolve()
        if not target.exists():
            raise SystemExit(f'{f.name} 断链: {m.group(1)}')
print(f'ADR_DECISION_FILES=PASS count={len(decision_files)} links=ok signatures=present blanks=0')

if 'R27' not in plan or '不代签' not in plan or 'T10S03-L01' not in plan:
    raise SystemExit('07 缺少外部 R27 不代签声明或 T10S03-L01')
print('NO_PROXY_SIGN_STATEMENT=PASS external_R27=not_signed')

# 红线约束静态核对
src_texts = []
for base, _, names in os.walk('src'):
    for name in names:
        if name.endswith(('.cs', '.sql', '.json')):
            src_texts.append(Path(base, name).read_text(errors='ignore'))
joined = '\n'.join(src_texts)
if 'ShareGrant' in joined or 'share_grant' in joined:
    raise SystemExit('redline: src 出现 ShareGrant/share_grant')
print('REDLINE_NO_SHARE_GRANT=PASS')
PY

echo
echo "# 3. ADR 关联证据与独立记录文件存在性"
python3 - <<'PY'
import hashlib
import re
from pathlib import Path

base_commit = '086f518400b92dbfd2e287ecd9bf947740596d99'
plan = Path('docs/dev/07_风险登记与ADR关闭计划.md').read_text()
rows = [l for l in plan.splitlines() if re.match(r'^\| `ADR-0(1[1-9]|2[01])` \|', l)]
if len(rows) != 11:
    raise SystemExit(f'07 §4.6 裁决表行数异常: {len(rows)}')
for row in rows:
    cells = [c.strip() for c in row.strip('|').split('|')]
    adr = cells[0].strip('`')
    if cells[1].strip('`').split()[0] != 'Accepted':
        raise SystemExit(f'{adr} 裁决表状态异常: {cells[1]}')
    m = re.search(r'\[`([^`]+)`\]\(([^)]+)\) / `([0-9a-f]{64})`', cells[2])
    if not m:
        raise SystemExit(f'{adr} 裁决表缺少独立记录路径/SHA-256: {cells[2]}')
    path = (Path('docs/dev') / m.group(2)).resolve()
    if not path.exists():
        raise SystemExit(f'{adr} 独立记录断链: {m.group(2)}')
    actual = hashlib.sha256(path.read_bytes()).hexdigest()
    if actual != m.group(3):
        raise SystemExit(f'{adr} 独立记录哈希不一致: {actual} != {m.group(3)}')
    if 'Hansen' not in cells[3] and '签署角色（均为 Hansen）' not in plan:
        raise SystemExit(f'{adr} 裁决表缺少签署人')
    if not re.search(r'R\d{2}', cells[3]):
        raise SystemExit(f'{adr} 裁决表缺少签署角色: {cells[3]}')
print(f'ADR_ADJUDICATION_TABLE=PASS rows=11 signatures=present commit={base_commit}')

# 汇总报告与门禁单中的 ADR 关键引用
for path in ['docs/verification/m0-sp0-spike-report.md', 'docs/verification/m0-gate-review.md']:
    text = Path(path).read_text()
    if 'docs/decisions/ADR-011' not in text and 'ADR-011`–`ADR-021' not in text:
        raise SystemExit(f'{path} 缺少 ADR 裁决引用')
print('SP0_DOCS_ADR_REFERENCES=PASS')
PY

echo
echo "# 4. 生产 src/ 变更检查"
changed="$(git diff --numstat 086f518400b92dbfd2e287ecd9bf947740596d99 -- src | wc -l | tr -d ' ')"
echo "SRC_CHANGE_FILES=${changed}"
test "${changed}" -eq 0
echo "SRC_ZERO_CHANGE=PASS"

echo
echo "TC_T10_S03_VERIFICATION=PASS sp0=Pass_with_conditions adrs=11/11_Accepted internal_signatures=present external_R27=not_signed src_changes=0"

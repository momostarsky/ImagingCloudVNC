# CVNA-M2-T10-S05 报告与 X2 门禁评审证据

- 日期：2027-01-02
- 分支：`feat/m1-t05-s01-encryption-contracts`（工作区未提交）
- 任务定义：[08_里程碑子任务分解与依赖关系.md](../../../dev/08_里程碑子任务分解与依赖关系.md) `CVNA-M2-T10-S05`（报告与 X2 门禁评审：产出 RBAC/RLS 矩阵报告、PKI 生命周期报告、门禁评审与证据清单；判据：文档/哈希/测试摘要可核验，阻塞与未签署项如实记录）
- 关联用例：`TC-MT-007`–`019`、`TC-PKI-001`–`016`、`TC-SEC-009/015/018`
- 依赖：`CVNA-M2-T10-S04` 已完成

## 1. 实现范围与设计

1. **RBAC/RLS 矩阵报告**：[m2-rbac-rls-matrix-report.md](../../m2-rbac-rls-matrix-report.md) 记录 26 权限点×6 角色矩阵、管理页可见性实测、真实 PostgreSQL 16 RLS 策略/角色矩阵与 `cvna_platform_ops` 最小权限/工单绑定结果。
2. **PKI 生命周期报告**：[m2-pki-lifecycle-report.md](../../m2-pki-lifecycle-report.md) 覆盖 Enrollment Token 哈希/原子消费/50 并发、CSR、签发/激活、轮换重叠、过期恢复双人审批、吊销与连接断开、mTLS 指纹匹配、限流/TLS 基线及负向矩阵。
3. **X2 门禁评审**：[m2-gate-review.md](../../m2-gate-review.md) 汇总 37/37 子任务、302 单元、52 架构、58 RLS、40 S3、X0 12/0、治理/格式/构建结果；明确 `XGW-003`/`XGW-004` 外部阻塞、12 项 `Pass-Control` 后续里程碑复测项、独立安全/平台运维/架构负责人签署栏保持空白 `____` 未代签，结论为“工程实现与本地等价验证通过（P0=0、P1=0）；带条件通过，外部联调与独立签署待完成”。
4. **证据清单与哈希**：[m2-evidence-manifest.json](../../m2-evidence-manifest.json)（464 条证据路径/大小/SHA-256）与 [SHA256SUMS](../../SHA256SUMS) 覆盖 M2 已归档证据、报告与威胁模型；[test-summary.json](test-results/test-summary.json) 记录套件计数、P0/P1=0、外部阻塞与待签署项。清单排除最终 T10-S05 报告自身以避免循环哈希依赖。
5. **自动化校验**：[M2ThreatModelTests.cs](../../../../tests/unit/CloudVNA.UnitTests/M2ThreatModelTests.cs) S05 用例验证报告/清单/SHA256SUMS/测试摘要存在且结构完整、哈希格式有效、计数与阻塞项一致。

## 2. 测试与验证结果

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁文件恢复 | `dotnet restore CloudVNA.sln --locked-mode` → [t10-s05-restore.log](test-results/t10-s05-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t10-s05-build.log](test-results/t10-s05-build.log) | Pass（`BUILD_EXIT=0`，0 Warning / 0 Error） |
| 代码格式 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t10-s05-format.log](test-results/t10-s05-format.log) | Pass（`FORMAT_EXIT=0`） |
| S05 聚焦单元测试 | `--filter "Requirement=CVNA-M2-T10-S05"` → [t10-s05-unit-focused.log](test-results/t10-s05-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `CloudVNA.UnitTests` → [t10-s05-unit-full.log](test-results/t10-s05-unit-full.log) | Pass（302/302） |
| 架构测试 | `CloudVNA.ArchitectureTests` → [t10-s05-architecture.log](test-results/t10-s05-architecture.log) | Pass（52/52） |
| RLS 集成回归 | `scripts/postgres/run-rls-primitive-tests.sh` → [t10-s05-rls.log](test-results/t10-s05-rls.log) | Pass（58/58） |
| S3 契约回归 | `scripts/storage/run-s3-provider-contract-tests.sh` → [t10-s05-s3-contract.log](test-results/t10-s05-s3-contract.log) | Pass（40/40） |
| X0 回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t10-s05-x0-regression.log](test-results/t10-s05-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`） |
| 治理检查 | `python3 scripts/ci/check-governance-config.py` → [t10-s05-governance.log](test-results/t10-s05-governance.log) | Pass（`result: PASS`） |

## 3. 用例与断言证据

- **报告/清单/摘要**（`M2_reports_manifest_gate_review_and_test_summary_are_complete_and_hashes_verify`，`Requirement=CVNA-M2-T10-S05`）：三份报告/威胁模型/清单/SHA256SUMS/test-summary 均存在；RBAC 报告含角色/资源/操作矩阵与 `member.read`/`cvna_platform_ops`；PKI 报告含 Enrollment/CSR/PendingActivation/重叠窗口/吊销/TTL/`XGW-003`；门禁评审含 X2、`XGW-003`/`XGW-004`、待签署、`P0=0`/`P1=0`。
- **证据哈希**：清单 464 条均存在且 SHA-256 长度 64；SHA256SUMS 行数 ≥ 清单条目且每行含 64 位哈希；测试摘要 `unitTests.total=302`/`failed=0`、架构/RLS/S3 失败 0、X0 failCount=0、`defects.p0/p1=0`、外部阻塞包含 `XGW-003`/`XGW-004`。
- **套件实测**：T10-S05 流水线全绿（302/302 单元、52/52 架构、58/58 RLS、40/40 S3、X0 12/0、构建 0 Warning/0 Error、格式与治理通过）。

## 4. 结论与后续

- `CVNA-M2-T10-S05` 完成判据满足：RBAC/RLS 矩阵报告、PKI 生命周期报告、X2 门禁评审、证据清单/SHA256SUMS/测试摘要已生成且可核验；外部阻塞、后续里程碑 `Pass-Control` 项与独立签署未完成均如实记录，未伪造签署或外部通过结论。
- 里程碑状态：M2 全部 37/37 子任务完成并归档（`done=109/366`、`parents=30/100`），工程验证 P0=0/P1=0；X2 最终放行需 `XGW-003`/`XGW-004` 回传及独立安全/平台运维/架构负责人签署完成。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `docs/verification/m2-rbac-rls-matrix-report.md` | 60 | `a255a0436b91272b01217e8177887679fa6a06211256b4b635ebc5729a483d50` |
| `docs/verification/m2-pki-lifecycle-report.md` | 36 | `d998349e0ab86b84a652b3cbfb3d9341cb58079f54cd2a08719f65ea3da9a80b` |
| `docs/verification/m2-gate-review.md` | 45 | `5c42de7e7d1bdf9da35ec4a03c342c62dfd9fd274cc3c2c639fe6db28a446e1e` |
| `docs/verification/m2-evidence-manifest.json` | 2330 | `b69ff1e095e1d4518661e529dc5e03dfe99cbb53dba44715967d2d8ad655aebc` |
| `docs/verification/SHA256SUMS` | 464 | `47770857a36d6537707e4d52876c4034c86ea47a6f988a471a67dd4e5b6c62be` |
| `docs/verification/artifacts/m2/test-results/test-summary.json` | 52 | `456b40531cc9b701f779d3c8d0c8c2d44e67f6a3e0cc15db5dc7467e166d6780` |
| `docs/security/threat-model-identity-rls.md` | 49 | `8094fecd2cf88b082f089d60fd0d51df2bed6402f72b8f19b247fe3bc8613a5b` |
| `tests/unit/CloudVNA.UnitTests/M2ThreatModelTests.cs` | 119 | `b9e1466323ada6340a653e4e7edd87d486ec513b226168cd283e6e1caef58af5` |
| `docs/verification/artifacts/m2/test-results/t10-s05-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m2/test-results/t10-s05-build.log` | 74 | `8b81d77c292bb2df22c7a26027484d12065f41ff7dc35675c4ce27e216b4bbd1` |
| `docs/verification/artifacts/m2/test-results/t10-s05-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m2/test-results/t10-s05-unit-focused.log` | 5 | `152a1508f98b0373aefffd9c200a5a196d3039d8c12cd8c5fcadbdecbf9b23dc` |
| `docs/verification/artifacts/m2/test-results/t10-s05-unit-full.log` | 5 | `89775941463927afb3060b19b2f0763ad9c766b0f401d04571302545a5d4c715` |
| `docs/verification/artifacts/m2/test-results/t10-s05-architecture.log` | 5 | `746ebb30cce21eec4e45d3865a7bbe00b324dd2cbdf613f42fffb9a60b0dfb7b` |
| `docs/verification/artifacts/m2/test-results/t10-s05-rls.log` | 26 | `d2a2faff72a98fc56d92045a53972ff6bf6d4259bd240a00157745dcd060e29b` |
| `docs/verification/artifacts/m2/test-results/t10-s05-s3-contract.log` | 27 | `316900aff44e0e4cf576d3ae627cf02d2de1a434bff28d928c546e7d129ebaa8` |
| `docs/verification/artifacts/m2/test-results/t10-s05-x0-regression.log` | 32 | `eb87e6881c66b89161546eca74dba56d7499ea739a3dd8c9f5b31c6fa4c4772a` |
| `docs/verification/artifacts/m2/test-results/t10-s05-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

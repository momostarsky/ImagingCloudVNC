# CVNA-M2-T10-S01 安全测试矩阵与合成数据证据

- 日期：2027-01-02
- 分支：`feat/m1-t05-s01-encryption-contracts`（工作区未提交）
- 任务定义：[08_里程碑子任务分解与依赖关系.md](../../../dev/08_里程碑子任务分解与依赖关系.md) `CVNA-M2-T10-S01`（安全测试矩阵与合成数据：准备 RBAC/RLS/PKI 全量负向测试矩阵与合成数据；判据：用例映射 `TC-MT`/`TC-PKI`/`TC-SEC` 无遗漏）
- 关联用例：`TC-MT-007`–`019`、`TC-PKI-001`–`016`、`TC-SEC-009/015/018`（共 32 项）
- 依赖：`CVNA-M2-T09-S04` 已完成

## 1. 实现范围与设计

1. **矩阵文件**：[security-test-matrix.json](security/security-test-matrix.json) 逐项记录 `caseId`、`family`、`requirement`、`status`、`test`、`evidence`、`notes`；覆盖 `TC-MT-007`–`019`（13 项）、`TC-PKI-001`–`016`（16 项）、`TC-SEC-009/015/018`（3 项）共 32 项，无遗漏、无重复。
2. **状态分类**：`Pass`（20 项，本地等价环境完整验证）与 `Pass-Control`（12 项，控制层/单元/策略已验证，完整 REST/会话/DIMSE/PHI/生产运行态或外部 Gateway/CA 联调待 M3/M4/M5/M9 或 `XGW-003`/`XGW-004` 回传）；不伪造端到端通过。
3. **合成数据**：2 个租户、每租户 6 个角色用户（`PlatformAdmin`/`HospitalAdmin`/`Doctor`/`Technician`/`Researcher`/`Auditor`）、2 个 Gateway、每 Gateway 2 张证书，不含真实 PHI；测试校验合成数据计数与六角色完整。
4. **自动化校验**：[M2SecurityMatrixTests.cs](../../../../tests/unit/CloudVNA.UnitTests/M2SecurityMatrixTests.cs) S01 用例校验矩阵 32 项集合精确匹配、每条证据文件真实存在、状态仅 `Pass`/`Pass-Control`，并输出覆盖摘要。

## 2. 测试与验证结果

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁文件恢复 | `dotnet restore CloudVNA.sln --locked-mode` → [t10-s01-restore.log](test-results/t10-s01-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t10-s01-build.log](test-results/t10-s01-build.log) | Pass（`BUILD_EXIT=0`，0 Warning / 0 Error） |
| 代码格式 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t10-s01-format.log](test-results/t10-s01-format.log) | Pass（`FORMAT_EXIT=0`） |
| S01 聚焦单元测试 | `--filter "Requirement=CVNA-M2-T10-S01"` → [t10-s01-unit-focused.log](test-results/t10-s01-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `CloudVNA.UnitTests` → [t10-s01-unit-full.log](test-results/t10-s01-unit-full.log) | Pass（302/302） |
| 架构测试 | `CloudVNA.ArchitectureTests` → [t10-s01-architecture.log](test-results/t10-s01-architecture.log) | Pass（52/52） |
| RLS 集成回归 | `scripts/postgres/run-rls-primitive-tests.sh` → [t10-s01-rls.log](test-results/t10-s01-rls.log) | Pass（58/58） |
| S3 契约回归 | `scripts/storage/run-s3-provider-contract-tests.sh` → [t10-s01-s3-contract.log](test-results/t10-s01-s3-contract.log) | Pass（40/40） |
| X0 回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t10-s01-x0-regression.log](test-results/t10-s01-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`） |
| 治理检查 | `python3 scripts/ci/check-governance-config.py` → [t10-s01-governance.log](test-results/t10-s01-governance.log) | Pass（`result: PASS`） |

首跑记录（诚实留痕）：T10 首轮全量单元测试因 S04 威胁模型关键字缺失与 S05 证据清单尚未生成失败 2 项（300/302）；已补齐威胁模型控制映射、生成清单/测试摘要并重跑 302/302 全绿。矩阵首版状态计数为 20 Pass + 12 Pass-Control，报告已同步修正。

## 3. 用例与断言证据

- **矩阵覆盖**（`Security_test_matrix_covers_all_mt_pki_sec_cases_with_evidence_and_synthetic_data`，`Requirement=CVNA-M2-T10-S01`）：32 项 ID 与预期集合完全一致、无重复；每条 `requirement`/`test`/`notes` 非空，状态为 `Pass` 或 `Pass-Control`，所有 `evidence` 文件存在；合成数据 2 租户×6 角色用户、2 Gateway×2 证书、六角色数量与 `RoleCodes.All` 一致。
- **覆盖摘要**：[security-matrix-coverage.json](security/security-matrix-coverage.json) 记录 `caseCount=32`、`passCount=20`、`passControlCount=12`、`missingCases=0`、`duplicateCases=0`、`syntheticDataVerified=true`。

## 4. 结论与后续

- `CVNA-M2-T10-S01` 完成判据满足：RBAC/RLS/PKI 全量负向测试矩阵 32 项映射无遗漏，合成数据可复现，证据路径全部可解析。
- 证据边界：`Pass-Control` 项的控制层已验证，端到端接口与外部联调未完成部分如实标注并纳入门禁限制，未伪造通过。
- 下一子任务：`CVNA-M2-T10-S02`（执行负向矩阵并记录首跑/重跑/缺陷）。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `docs/verification/artifacts/m2/security/security-test-matrix.json` | 48 | `de3e5e09378f1c352c2d2e89cf1bb6ed0cbb18cd5ad332d86418a71a51ce15f6` |
| `docs/verification/artifacts/m2/security/security-matrix-coverage.json` | 11 | `89d1639c4ef91c76c9a3b9b1151d7903a772e76fdb26db64d78a30f4ae6bf669` |
| `tests/unit/CloudVNA.UnitTests/M2SecurityMatrixTests.cs` | 141 | `e3b9ef70f91863b42b26c11793c164bb94110780a2a053454c24cd6f1c5f2f46` |
| `docs/verification/artifacts/m2/test-results/t10-s01-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m2/test-results/t10-s01-build.log` | 74 | `2f04e92a6fc09d062a9b9b21f12b544b9d3b05b7d0b1c59887220791ae83eea4` |
| `docs/verification/artifacts/m2/test-results/t10-s01-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m2/test-results/t10-s01-unit-focused.log` | 5 | `7bc4647cab9a406969b037504b57384c4f179799b6e08d9ff07879dd9b4ab24d` |
| `docs/verification/artifacts/m2/test-results/t10-s01-unit-full.log` | 5 | `13d21b12e61f14cca67573acfede8b1322136c127286b3bb717d5906767be010` |
| `docs/verification/artifacts/m2/test-results/t10-s01-architecture.log` | 5 | `b482488f4951158733fbb67ff700dae162801bbf6362db3d84625d7d62743e76` |
| `docs/verification/artifacts/m2/test-results/t10-s01-rls.log` | 26 | `c2080c60bdb7d50e95643b527d1215f1affe2acac143c8f88737b29dd1eb8182` |
| `docs/verification/artifacts/m2/test-results/t10-s01-s3-contract.log` | 27 | `577cd56fc3748fbf8da7ea2119f47f42b6cdbf518a56d2bf977feda809105f2d` |
| `docs/verification/artifacts/m2/test-results/t10-s01-x0-regression.log` | 32 | `4d244e5139f0f1204c649f63aaaec4502e89a9ddc4e60df3583e03afb358221c` |
| `docs/verification/artifacts/m2/test-results/t10-s01-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

# CVNA-M1-T10-S04 安全/混沌报告与证据

- 父任务：`CVNA-M1-T10`（跨租户负向、故障/对账、BYOS 手册与安全报告）
- 子任务：`CVNA-M1-T10-S04`（输出 m1-security-storage-test 报告与 chaos/reconciliation 证据）
- 完成判据：报告与证据哈希/链接可核验
- 完成日期：`2027-01-02`

## 1. 任务定义与范围

依据 `08` 与 `03`：输出 `docs/verification/m1-security-storage-test.md` 报告，归档 chaos/reconciliation 与 security 证据，保证报告与证据哈希/链接可核验。

交付范围：
- [m1-security-storage-test.md](../../../m1-security-storage-test.md)：跨租户与权限隔离（8/8 拒绝、跨租户读取字节 0）、加密与密文抽样、Orphan GC 安全与对账、故障注入与 PG-BYS 对账、双后端矩阵结论与诚实限制（`LOCAL_EQUIVALENT_NOT_AWS`、`R-022` Open、`TC-OPS-001` 待演练、X1 签署栏留空）。
- chaos 证据：[t10-s02-reconciliation-probe.json](chaos/t10-s02-reconciliation-probe.json)（6/6 场景）、[t10-s02-fault-injection-timeline.json](chaos/t10-s02-fault-injection-timeline.json)、[orphan-gc-reconciliation.csv](chaos/orphan-gc-reconciliation.csv)（误删 0、dry-run/实跑一致）。
- security 证据：[t10-s01-cross-tenant-negative.json](security/t10-s01-cross-tenant-negative.json)（8/8 拒绝、读取 0 字节、`secretsLogged=false`）。
- 单元证据 [StorageSecurityReconciliationTests.cs](../../../../tests/unit/CloudVNA.UnitTests/StorageSecurityReconciliationTests.cs)（`Requirement=CVNA-M1-T10-S04`，1 个用例）：安全报告证据摘要确定性输出、含 `schema`/`alertSeverity`，不含密钥标记与 `secretAccessKey`/`password` 等敏感字段。

## 2. 验证记录

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁定还原 | `dotnet restore CloudVNA.sln --locked-mode` → [t10-s04-restore.log](test-results/t10-s04-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t10-s04-build.log](test-results/t10-s04-build.log) | Pass（0 Warning / 0 Error） |
| 格式检查 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t10-s04-format.log](test-results/t10-s04-format.log) | Pass（`FORMAT_EXIT=0`） |
| 聚焦单元测试 | `dotnet test ... --filter "Requirement=CVNA-M1-T10-S04"` → [t10-s04-unit-focused.log](test-results/t10-s04-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `dotnet test tests/unit/CloudVNA.UnitTests/...` → [t10-s04-unit-full.log](test-results/t10-s04-unit-full.log) | Pass（265/265） |
| 架构测试 | `dotnet test tests/architecture/CloudVNA.ArchitectureTests/...` → [t10-s04-architecture.log](test-results/t10-s04-architecture.log) | Pass（52/52） |
| RLS 原语回归 | `bash scripts/postgres/run-rls-primitive-tests.sh` → [t10-s04-rls.log](test-results/t10-s04-rls.log) | Pass（53/53） |
| S3 契约测试 | `bash scripts/storage/run-s3-provider-contract-tests.sh` → [t10-s04-s3-contract.log](test-results/t10-s04-s3-contract.log) | Pass（40/40） |
| X0 门禁回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t10-s04-x0-regression.log](test-results/t10-s04-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`，`SRC_DIFF_STAT: 0 lines`） |
| 治理配置检查 | `python3 scripts/ci/check-governance-config.py` → [t10-s04-governance.log](test-results/t10-s04-governance.log) | Pass（`result: PASS`，`findings: []`） |

首跑失败记录（真实保留）：
- 本子任务聚焦单元测试首次运行即通过（1/1）；无失败重试。

## 3. 断言与判据证据

- 单元断言输出：`T10_S04_REPORT_EVIDENCE=PASS deterministic=true redacted=true schema=cvna-pg-bys-reconciliation:v1 alert=High`。
- 报告结论与原始数据一致：跨租户 `8/8` 与 JSON 一致；对账 `6/6` 与 JSON/日志一致；Orphan GC 误删 0 与 `orphan-gc-reconciliation.csv` 及 T08 产物一致；MinIO 40/40 与矩阵日志一致；AWS `NotExecuted` 未被表述为通过。
- 证据哈希：本产物 §5 列出报告、chaos/security JSON、脚本、代码、测试与全部日志的 SHA-256 与行数，可逐文件复核。

## 4. 结论与后续

- `CVNA-M1-T10-S04` 完成判据满足：安全/混沌报告与证据链接有效、哈希可复核、限制诚实声明。
- 父任务 `CVNA-M1-T10` 的 `S01`–`S04` 全部 `Done`，按全量 AND roll-up 为 `Done`/`100%`。
- M1 全部 10 个父任务子项 `Done`；后续进入 `X1` 门禁材料整理与评审（签署栏留空，不伪造签署）。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `docs/verification/m1-security-storage-test.md` | 51 | `d7a44ee97b0516660c65b6451d2b1364ecae6776147dcf8f828eec2a85fa7bec` |
| `src/modules/Storage/CloudVNA.Modules.Storage.Application/Reconciliation/StorageReconciliation.cs` | 193 | `d5f4e823b5c0b8ce8bb0dbe23e6f1ae17d69229fe8afe8f608cbd92e6a479d39` |
| `tests/unit/CloudVNA.UnitTests/StorageSecurityReconciliationTests.cs` | 185 | `315c46a0fb1f29e694e20f3851415dcbe3ae539cb732d77ad80954bbaf83bade` |
| `docs/verification/artifacts/m1/test-results/t10-s04-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m1/test-results/t10-s04-build.log` | 74 | `3b7358ed5a53fd72f7fb2ab03c06e15d98488daf8efafbd7a966dd002b5e0d2c` |
| `docs/verification/artifacts/m1/test-results/t10-s04-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m1/test-results/t10-s04-unit-focused.log` | 5 | `6091e7ecc2183e9d9846ad2f5f62f9d4734c5799d35cbb8695fdba09c1397590` |
| `docs/verification/artifacts/m1/test-results/t10-s04-unit-full.log` | 5 | `927521a7cda7d04d2e295a2ac7a9a692c6dcbf8f3bdedaa282e165591e96bd5a` |
| `docs/verification/artifacts/m1/test-results/t10-s04-architecture.log` | 5 | `0e16924124e470198f474d549343f36c160c4e8189dc76416f87228aa035b9b0` |
| `docs/verification/artifacts/m1/test-results/t10-s04-rls.log` | 18 | `6dbcc1561475f4c8b259f01e118f934b77f3177219caa5cb0aaa55208a588188` |
| `docs/verification/artifacts/m1/test-results/t10-s04-s3-contract.log` | 19 | `0a47ff275d3073b304b158e16d9e54919bfa67dc9bfa096a7f9b7809139a1d9b` |
| `docs/verification/artifacts/m1/test-results/t10-s04-x0-regression.log` | 32 | `f4e1e55649490a1f2d42b018abf9d534e19b8e5eadba4ec37954970461f9b922` |
| `docs/verification/artifacts/m1/test-results/t10-s04-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |
| `docs/verification/artifacts/m1/chaos/t10-s02-reconciliation-probe.json` | 90 | `969f0ac522e31f207f2b2909549185db7a1b8f895e6ef94a3a29675cdcc2f2b8` |
| `docs/verification/artifacts/m1/chaos/t10-s02-fault-injection-timeline.json` | 12 | `90a298835661716b0f48c8c588a11c3e7d7705d8ad932276c0eaef8744b80f15` |
| `docs/verification/artifacts/m1/chaos/orphan-gc-reconciliation.csv` | 3 | `5e06ffa943bdb7a3a90f59576e3909d52c2a253b72b4d6b15caa32431d799bec` |
| `docs/verification/artifacts/m1/security/t10-s01-cross-tenant-negative.json` | 103 | `065003ff445b5720dd7c956ebc9c4d8504dd3c5d55e2c722bcf2c43b83194de7` |

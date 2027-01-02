# CVNA-M1-T08-S01 Orphan 候选与引用差集算法

- 父任务：`CVNA-M1-T08`（Orphan GC、双后端契约矩阵与存储安全验证）
- 子任务：`CVNA-M1-T08-S01`（基于宽限期与引用差集的 orphan 候选查询，支持 dry-run）
- 完成判据：候选集与引用差集可复核；宽限期内不选中
- 完成日期：`2027-01-02`

## 1. 任务定义与范围

依据 `08`：实现 orphan 候选与引用差集算法，按 Profile 授权前缀、DB 引用键集合、临时/保留保护引用与宽限期筛选候选对象，支持 dry-run 且结果可复核（按键有序）。

实现范围：
- [OrphanGcContracts.cs](../../../../src/modules/Storage/CloudVNA.Modules.Storage.Application/Orphans/OrphanGcContracts.cs)：`OrphanGcPolicy`（租户/Profile/桶/规范化前缀/宽限期校验）、`OrphanReferenceSnapshot`（DB 引用键 + 保护键/前缀，只读冻结）、候选/排除原因/选择结果与请求结果模型。
- [OrphanCandidateSelector.cs](../../../../src/modules/Storage/CloudVNA.Modules.Storage.Application/Orphans/OrphanCandidateSelector.cs)：差集算法，判定顺序为“授权前缀外→DB 已引用→受保护→宽限期内”，剩余且 `LastModified <= now - gracePeriod` 的对象为候选；候选与排除列表按键有序，支持 dry-run 复核。
- 单元证据 [StorageOrphanGcTests.cs](../../../../tests/unit/CloudVNA.UnitTests/StorageOrphanGcTests.cs)（`Requirement=CVNA-M1-T08-S01`，1 个用例）：7 类对象中仅 2 个超宽限期无引用对象入选（含恰好等于截止点边界），宽限期内/已引用/受保护精确键/受保护前缀/前缀外对象均不入选。

## 2. 验证记录

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁定还原 | `dotnet restore CloudVNA.sln --locked-mode` → [t08-s01-restore.log](test-results/t08-s01-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t08-s01-build.log](test-results/t08-s01-build.log) | Pass（0 Warning / 0 Error） |
| 格式检查 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t08-s01-format.log](test-results/t08-s01-format.log) | Pass（`FORMAT_EXIT=0`） |
| 聚焦单元测试 | `dotnet test ... --filter "Requirement=CVNA-M1-T08-S01"` → [t08-s01-unit-focused.log](test-results/t08-s01-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `dotnet test tests/unit/CloudVNA.UnitTests/...` → [t08-s01-unit-full.log](test-results/t08-s01-unit-full.log) | Pass（258/258） |
| 架构测试 | `dotnet test tests/architecture/CloudVNA.ArchitectureTests/...` → [t08-s01-architecture.log](test-results/t08-s01-architecture.log) | Pass（52/52） |
| RLS 原语回归 | `bash scripts/postgres/run-rls-primitive-tests.sh` → [t08-s01-rls.log](test-results/t08-s01-rls.log) | Pass（53/53） |
| S3 契约测试 | `bash scripts/storage/run-s3-provider-contract-tests.sh` → [t08-s01-s3-contract.log](test-results/t08-s01-s3-contract.log) | Pass（40/40） |
| X0 门禁回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t08-s01-x0-regression.log](test-results/t08-s01-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`，`SRC_DIFF_STAT: 0 lines`） |
| 治理配置检查 | `python3 scripts/ci/check-governance-config.py` → [t08-s01-governance.log](test-results/t08-s01-governance.log) | Pass（`result: PASS`，`findings: []`） |

首跑失败记录（真实保留）：
- 本子任务聚焦单元测试首次运行即通过（1/1）；开发期首次 `dotnet restore --locked-mode` 因 WorkerHost 新增对 `CloudVNA.Infrastructure` 的工程引用导致锁文件不一致（`NU1004`），按锁定模式更新 `packages.lock.json` 后恢复通过；该变更属于 T08-S03 WorkerHost 接线，已在 S03 证据中说明。

## 3. 断言与判据证据

- 单元断言输出：`T08_S01_CANDIDATES=PASS candidates=2 boundary_selected=true in_grace=1 referenced=1 protected=2 outside=1`。
- 边界与可复核性：`cutoff = now - 24h`，`LastModified == cutoff` 的对象被选中（超过/等于宽限期），`LastModified = now - 23h` 的宽限期内对象不选中；候选与排除集合均按 Key 序排序，供 dry-run 与执行逐键比对。

## 4. 结论与后续

- `CVNA-M1-T08-S01` 完成判据满足：候选集与引用差集可按冻结引用快照复核，宽限期内对象 0 选中，证据日志齐全。
- 下一子任务：`CVNA-M1-T08-S02`（dry-run 报告与删除防护）。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `src/modules/Storage/CloudVNA.Modules.Storage.Application/Orphans/OrphanGcContracts.cs` | 231 | `505f8f59cd5db2c4896dfe394310a2f9a5457e532c9fea4425ead6bfb85d4fbb` |
| `src/modules/Storage/CloudVNA.Modules.Storage.Application/Orphans/OrphanCandidateSelector.cs` | 79 | `74a75ea2fc3c1bdb7569b559dda13d254b18a1dc1ad4bc0507f962b91ecccf00` |
| `tests/unit/CloudVNA.UnitTests/StorageOrphanGcTests.cs` | 210 | `41696f239382a7919885e2f0d46f1e4de37a5eabfbbf08793386bcaad0981ad9` |
| `docs/verification/artifacts/m1/test-results/t08-s01-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m1/test-results/t08-s01-build.log` | 74 | `9bac5835170fb86cbd6d9dc2e563dafaef558d903102f5fd5c0800c8c8905d58` |
| `docs/verification/artifacts/m1/test-results/t08-s01-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m1/test-results/t08-s01-unit-focused.log` | 5 | `b31cf50ae1d4c022d746783f176fe74a7bbe2405e45aa8b8ebc1f08b18d95bf4` |
| `docs/verification/artifacts/m1/test-results/t08-s01-unit-full.log` | 5 | `b2ce8d63bfb47dbe131249c37204aa725794b553f8700e92baf847b99e6f5e2b` |
| `docs/verification/artifacts/m1/test-results/t08-s01-architecture.log` | 5 | `54c4f90879cb78ae579987b73c0b02619baf83be57753dadc27db2ec677a701b` |
| `docs/verification/artifacts/m1/test-results/t08-s01-rls.log` | 18 | `5ff43b4f4cdafa7735099e104df087f12b00572118416adbe9d8d5b22593bb5f` |
| `docs/verification/artifacts/m1/test-results/t08-s01-s3-contract.log` | 19 | `c35b737f697162f02012d9e8871c344ee59af7e543ccebe7e22e5257e1c494b7` |
| `docs/verification/artifacts/m1/test-results/t08-s01-x0-regression.log` | 32 | `b98746ab8fc747e3d2caf8bdaf0d1755ee9c718adfbe9b0ef20d34ff93bed9bf` |
| `docs/verification/artifacts/m1/test-results/t08-s01-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

# CVNA-M1-T08-S04 故障/一致性测试与证据

- 父任务：`CVNA-M1-T08`（Orphan GC、双后端契约矩阵与存储安全验证）
- 子任务：`CVNA-M1-T08-S04`（执行误删防护/中断恢复/dry-run 一致性测试并归档）
- 完成判据：误删数 0；证据链接有效
- 完成日期：`2027-01-02`

## 1. 任务定义与范围

依据 `08`：执行误删防护、中断恢复与 dry-run 一致性测试并归档证据，验证删除失败后重试只清理剩余候选、已引用/受保护对象误删数为 0、dry-run 清单与最终删除并集一致。

实现与证据范围：
- 单元证据 [StorageOrphanGcTests.cs](../../../../tests/unit/CloudVNA.UnitTests/StorageOrphanGcTests.cs)（`Requirement=CVNA-M1-T08-S04`，1 个用例）：首次批次对第二个候选模拟删除失败（记录 `Timeout` 失败），首个候选已删除；重试批次只选择剩余候选并删除；两次删除并集与初始 dry-run 清单相等；已引用与受保护对象始终保留，误删数 = 0。
- 集成证据 [StorageOrphanGcRlsTests.cs](../../../../tests/integration/CloudVNA.RlsPrimitiveTests/StorageOrphanGcRlsTests.cs)（`Requirement=CVNA-M1-T08-S04`，1 个用例）：真实 PostgreSQL/RLS 下，fake S3 Provider 对 `orphanB` 注入 `S3ProviderException(Timeout)`，首跑删除 `orphanA`、失败 1 个并写入 `Failure` 审计（`failedCount:1`）；清除故障后重跑仅删除 `orphanB` 并写入 `Success` 审计（`deletedCount:1`）；两次删除并集等于 dry-run 清单，已引用/受保护对象 0 删除，审计批次共 2 行。

## 2. 验证记录

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁定还原 | `dotnet restore CloudVNA.sln --locked-mode` → [t08-s04-restore.log](test-results/t08-s04-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t08-s04-build.log](test-results/t08-s04-build.log) | Pass（0 Warning / 0 Error） |
| 格式检查 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t08-s04-format.log](test-results/t08-s04-format.log) | Pass（`FORMAT_EXIT=0`） |
| 聚焦单元测试 | `dotnet test ... --filter "Requirement=CVNA-M1-T08-S04"` → [t08-s04-unit-focused.log](test-results/t08-s04-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `dotnet test tests/unit/CloudVNA.UnitTests/...` → [t08-s04-unit-full.log](test-results/t08-s04-unit-full.log) | Pass（258/258） |
| 架构测试 | `dotnet test tests/architecture/CloudVNA.ArchitectureTests/...` → [t08-s04-architecture.log](test-results/t08-s04-architecture.log) | Pass（52/52） |
| RLS 原语回归 | `bash scripts/postgres/run-rls-primitive-tests.sh` → [t08-s04-rls.log](test-results/t08-s04-rls.log) | Pass（53/53，含本子任务新增 1 个用例） |
| S3 契约测试 | `bash scripts/storage/run-s3-provider-contract-tests.sh` → [t08-s04-s3-contract.log](test-results/t08-s04-s3-contract.log) | Pass（40/40） |
| X0 门禁回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t08-s04-x0-regression.log](test-results/t08-s04-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`，`SRC_DIFF_STAT: 0 lines`） |
| 治理配置检查 | `python3 scripts/ci/check-governance-config.py` → [t08-s04-governance.log](test-results/t08-s04-governance.log) | Pass（`result: PASS`，`findings: []`） |

首跑失败记录（真实保留）：
- 本子任务聚焦单元测试首次运行即通过（1/1）；集成用例在 T08-S03 修复测试数据（引用键 objectId 与审计过滤）后与 S03 同时首跑通过，无本子任务专属失败重试。

## 3. 断言与判据证据

- 单元断言输出：`T08_S04_FAULT_CONSISTENCY=PASS first_deleted=1 failed=1 retry_deleted=1 dryrun_equal=true misdeleted=0`。
- 集成断言输出：`T08_S04_CHAOS_RECON=PASS first_deleted=1 failed=1 retry_deleted=1 dryrun_equal=true misdeleted=0 audit_rows=2`。
- 误删防护：`referenced` 与 `protectedKey` 在两个批次及重试后均保留；`totalDeleted.Count(key => referenced||protected) == 0`；审计首行为 `Failure` 且含 `failedCount:1`，次行为 `Success` 且含 `deletedCount:1`。

## 4. 结论与后续

- `CVNA-M1-T08-S04` 完成判据满足：中断恢复幂等安全、dry-run 与最终删除集合一致、误删数 0、证据日志与哈希齐全。
- 父任务 `CVNA-M1-T08` 的 `S01`–`S04` 全部 `Done`，按全量 AND roll-up 为 `Done`/`100%`。
- 下一子任务：`CVNA-M1-T09-S01`（双后端契约测试基座）。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `src/modules/Storage/CloudVNA.Modules.Storage.Application/Orphans/OrphanGcBatch.cs` | 96 | `cdd26d5c82fd5af1c11603f920fd7e214a997563574ed01f7f709874d72b34e3` |
| `src/modules/Storage/CloudVNA.Modules.Storage.Application/Orphans/OrphanDryRunReport.cs` | 170 | `a3eee764259a8ff6f8947f31a564b7861668ff49fcc24c129ccd704349b177c1` |
| `src/infrastructure/CloudVNA.Infrastructure/Storage/StorageOrphanGcService.cs` | 252 | `3aa99eb6a7efd64499c228380f32313a1dcbade0fd663113fa8fc12fa6def54a` |
| `tests/unit/CloudVNA.UnitTests/StorageOrphanGcTests.cs` | 210 | `41696f239382a7919885e2f0d46f1e4de37a5eabfbbf08793386bcaad0981ad9` |
| `tests/integration/CloudVNA.RlsPrimitiveTests/StorageOrphanGcRlsTests.cs` | 315 | `8f7a76f913af17f5a2a4dd43940245a0df556244457408d6c206800e394e4b35` |
| `docs/verification/artifacts/m1/test-results/t08-s04-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m1/test-results/t08-s04-build.log` | 74 | `b90bfee8159bfebe3ae9c7771efee6090bb628b0b2ed2214ca484bed3ef1dda6` |
| `docs/verification/artifacts/m1/test-results/t08-s04-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m1/test-results/t08-s04-unit-focused.log` | 5 | `f79371b5e1b1470c443d6312e38fce33258ea9a52943bec0d35ff8dc82efbce8` |
| `docs/verification/artifacts/m1/test-results/t08-s04-unit-full.log` | 5 | `dac1d2b76ba7b72706acd397510b78f592dd8ca9d6863154dc89f486445f6dd6` |
| `docs/verification/artifacts/m1/test-results/t08-s04-architecture.log` | 5 | `5d9079f5b573443f446d89abcb0ac187a4a9339b65a3ef26012a0ff3474ad1ab` |
| `docs/verification/artifacts/m1/test-results/t08-s04-rls.log` | 18 | `f1a2f453b8783b6ee9a3d3fb6c5926984343a1d5357fe12665d2ddb6dbda6add` |
| `docs/verification/artifacts/m1/test-results/t08-s04-s3-contract.log` | 19 | `1eb999d33f885554bf43af5b696133d0acf7eb13359dfcf2c0285820e9051785` |
| `docs/verification/artifacts/m1/test-results/t08-s04-x0-regression.log` | 32 | `61bf174967f8e4b3ff1358b161efeb9484e0ea54da94f7a0cd84b4020b674629` |
| `docs/verification/artifacts/m1/test-results/t08-s04-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

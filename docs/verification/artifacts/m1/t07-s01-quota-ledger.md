# CVNA-M1-T07-S01 配额计量账本模型与幂等键

- 父任务：`CVNA-M1-T07`（配额计量基础与预留）
- 子任务：`CVNA-M1-T07-S01`（配额计量账本模型：配额计量/预留账本表与幂等键，不使用浮点计量）
- 完成判据：模型与迁移评审通过；字段语义明确
- 完成日期：`2027-01-02`

## 1. 任务定义与范围

依据 `08`：`CVNA-M1-T07-S01` 定义配额计量/预留账本表 `storage.storage_quota_reservation` 与租户内唯一幂等键，全部按整数字节（`bigint`/`long`）计量，不使用浮点。模型包含 `RequestedBytes`、`ConfirmedBytes`、状态（`Reserved/Confirmed/Released/Expired`）、有效期与确认/释放时间字段。

范围边界：
- 领域实体 [StorageQuotaReservation.cs](../../../../src/modules/Storage/CloudVNA.Modules.Storage.Domain/StorageQuotaReservation.cs)：幂等键格式 `^[A-Za-z0-9][A-Za-z0-9:_-]{0,127}$`、整数字节校验、状态迁移与有效占用计算。
- 应用契约 [StorageQuotaContracts.cs](../../../../src/modules/Storage/CloudVNA.Modules.Storage.Application/Quota/StorageQuotaContracts.cs)：`QuotaReservationSummary` 仅含整数类型字段，`StorageQuotaExceededException` 记录整数限额/已用/请求字节。
- 数据库配置 [StorageQuotaReservationConfiguration.cs](../../../../src/modules/Storage/CloudVNA.Modules.Storage.Infrastructure/Persistence/Configurations/StorageQuotaReservationConfiguration.cs) 与迁移 [20270102030109_AddStorageQuotaReservation.cs](../../../../src/infrastructure/CloudVNA.Infrastructure/Migrations/20270102030109_AddStorageQuotaReservation.cs)：7 项检查约束、租户+Profile 复合外键、租户外键、租户内幂等键唯一索引与 RLS 强制。
- 单元测试 [StorageQuotaLedgerTests.cs](../../../../tests/unit/CloudVNA.UnitTests/StorageQuotaLedgerTests.cs)（`Requirement=CVNA-M1-T07-S01`，1 个用例）：字段整数性反射检查（无 float/double/decimal 属性）、幂等键与字节数校验。
- 集成测试 [StorageQuotaReservationRlsTests.cs](../../../../tests/integration/CloudVNA.RlsPrimitiveTests/StorageQuotaReservationRlsTests.cs)（`Requirement=CVNA-M1-T07-S01`，1 个用例）：迁移表/检查约束/唯一索引/RLS 策略核验、幂等重放同 ID、冲突参数拒绝、跨租户不可见；迁移回归 8 个迁移可重复/回滚/重上滚一致。

## 2. 验证记录

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁定还原 | `dotnet restore CloudVNA.sln --locked-mode` → [t07-s01-restore.log](test-results/t07-s01-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t07-s01-build.log](test-results/t07-s01-build.log) | Pass（0 Warning / 0 Error） |
| 格式检查 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t07-s01-format.log](test-results/t07-s01-format.log) | Pass（`FORMAT_EXIT=0`） |
| 聚焦单元测试 | `dotnet test ... --filter "Requirement=CVNA-M1-T07-S01"` → [t07-s01-unit-focused.log](test-results/t07-s01-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `dotnet test tests/unit/CloudVNA.UnitTests/...` → [t07-s01-unit-full.log](test-results/t07-s01-unit-full.log) | Pass（254/254） |
| 架构测试 | `dotnet test tests/architecture/CloudVNA.ArchitectureTests/...` → [t07-s01-architecture.log](test-results/t07-s01-architecture.log) | Pass（52/52） |
| RLS 原语回归 | `bash scripts/postgres/run-rls-primitive-tests.sh` → [t07-s01-rls.log](test-results/t07-s01-rls.log) | Pass（51/51） |
| S3 契约测试 | `bash scripts/storage/run-s3-provider-contract-tests.sh` → [t07-s01-s3-contract.log](test-results/t07-s01-s3-contract.log) | Pass（40/40） |
| X0 门禁回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t07-s01-x0-regression.log](test-results/t07-s01-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`，`SRC_DIFF_STAT: 0 lines`） |
| 治理配置检查 | `python3 scripts/ci/check-governance-config.py` → [t07-s01-governance.log](test-results/t07-s01-governance.log) | Pass（`result: PASS`，`findings: []`） |

开发期失败与修正（诚实记录）：
- 新增第 8 个迁移后，迁移回归测试快照字段首次编辑出现重复定义/重复断言，已重置为基线后按两迁移（凭据/配额）一次性补齐，最终迁移回归通过（51/51）。
- 配额领域单元测试首次对过期预留的有效占用期望值少算 1 项（`Now` 时点过期预留仍占用），修正期望为 `600+450+200`、`Now+10min` 为 `600+450`、`Now+2h` 为 `450` 后通过；`Confirm` 重复调用异常类型断言修正为 `InvalidOperationException`。

## 3. 断言与判据证据

- 单元断言输出：`T07_S01_MODEL=PASS integer_bytes=true float_properties=0 idempotency_key_validated=true`。
- 集成断言输出：`T07_S01_SCHEMA=PASS checks=7 rls_forced=true idempotent_replay=true conflict_rejected=true tenant_isolated=true integer_bytes=true`。
- 数据库确认 `storage_quota_reservation` 具备 7 项检查约束、幂等键唯一索引 `ux_storage_quota_reservation_tenant_key`、租户外键 `fk_storage_quota_reservation_tenant`、Profile 复合外键 `fk_storage_quota_reservation_profile` 与 RLS `tenant_isolation_policy`；幂等重放返回同一 `ReservationId`，同键不同字节数被拒绝。

## 4. 结论与后续

- `CVNA-M1-T07-S01` 完成判据满足：账本表模型、幂等键、整数字节口径、RLS 与迁移可逆性验证通过。
- 下一子任务：`CVNA-M1-T07-S02`（预留/确认/释放原子操作）。
## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `src/modules/Storage/CloudVNA.Modules.Storage.Domain/StorageQuotaReservation.cs` | 134 | `fced3f92e43eb42f3cfb600974abc017178e3860e4c74300a3a695616de07a0b` |
| `src/modules/Storage/CloudVNA.Modules.Storage.Application/Quota/StorageQuotaContracts.cs` | 61 | `4f3d00ee8cc912f157692088be2c2818c159cff998ba341bc2b6d85c5ab06de4` |
| `src/infrastructure/CloudVNA.Infrastructure/Storage/StorageQuotaService.cs` | 166 | `4a939b826d2123a862bc062c703869b334ec7980e9a04a43d02d8ccfeb01e1f4` |
| `src/modules/Storage/CloudVNA.Modules.Storage.Infrastructure/Persistence/Configurations/StorageQuotaReservationConfiguration.cs` | 64 | `7cd4f58ad8dd16fa32bdaed71a2ed4dd94922cfed6ef9875853052a70553cd99` |
| `src/infrastructure/CloudVNA.Infrastructure/Migrations/20270102030109_AddStorageQuotaReservation.cs` | 81 | `353a0f4d8ea8ecfc2919123b4a8c3358a67aac5987a87718e1e655ec0e66b3f5` |
| `tests/unit/CloudVNA.UnitTests/StorageQuotaLedgerTests.cs` | 128 | `930d2fae5017d19e3200e859d63da205e027f58fc2601041500c5188fad510c1` |
| `tests/integration/CloudVNA.RlsPrimitiveTests/StorageQuotaReservationRlsTests.cs` | 291 | `1d8c338828379a9db9e456fa139dfb35ed141084c3e7b2d9394f12467d5a5ff8` |
| `docs/verification/artifacts/m1/test-results/t07-s01-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m1/test-results/t07-s01-build.log` | 74 | `064331fab91ffd4aa6fd96d77cf8d489e2a3cea3cdcec05454662f02521b78a0` |
| `docs/verification/artifacts/m1/test-results/t07-s01-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m1/test-results/t07-s01-unit-focused.log` | 5 | `d7bb5cff9488f2c15a04eade8a02d375405b58e611b4071dc8dba5bd8651edc2` |
| `docs/verification/artifacts/m1/test-results/t07-s01-unit-full.log` | 5 | `c0800769753e2498d3c4a8b7d5008df2e3a324716e3bb271cc113908e6a63bf0` |
| `docs/verification/artifacts/m1/test-results/t07-s01-architecture.log` | 5 | `d26b88047f0779c02014d8f02f10c2f6acc269196adbad5d9f3d16e016bef280` |
| `docs/verification/artifacts/m1/test-results/t07-s01-rls.log` | 18 | `6f50b5408e14fd962f55128811cd862bc22764d76fe0666b9f7fac9ae6779081` |
| `docs/verification/artifacts/m1/test-results/t07-s01-s3-contract.log` | 19 | `5971fd1e8136f7505803c21d1c6b0197d9172ce397dd14dc92671e7c12492d15` |
| `docs/verification/artifacts/m1/test-results/t07-s01-x0-regression.log` | 32 | `1247a0c34eb79b220fd66017863bca4f9cf1671f799a6f8720bc7d1227b6488f` |
| `docs/verification/artifacts/m1/test-results/t07-s01-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

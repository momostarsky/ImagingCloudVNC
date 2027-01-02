# CVNA-M1-T07-S02 配额预留/确认/释放原子操作

- 父任务：`CVNA-M1-T07`（配额计量基础与预留）
- 子任务：`CVNA-M1-T07-S02`（预留/释放原语：实现配额预留、确认与释放原子操作，支持并发）
- 完成判据：并发预留不超卖；与 `TC-EXP-012` 基础口径一致
- 完成日期：`2027-01-02`

## 1. 任务定义与范围

依据 `08`：`CVNA-M1-T07-S02` 实现 `StorageQuotaService.ReserveAsync/ConfirmAsync/ReleaseAsync` 原子原语，在事务内以租户+Profile 咨询锁串行化容量判定，幂等键重放返回既有预留，确认字节不得超过预留字节，释放恢复容量，Profile 无容量上限时不限制。

范围边界：
- 服务 [StorageQuotaService.cs](../../../../src/infrastructure/CloudVNA.Infrastructure/Storage/StorageQuotaService.cs)：`pg_advisory_xact_lock(hashtextextended('storage-quota:{tenant}:{profile}',0))` 串行化同 Profile 容量判断；使用整数字节计算；超额抛 `StorageQuotaExceededException`（含限额/已用/请求字节）。
- 纯函数 [StorageQuotaContracts.cs](../../../../src/modules/Storage/CloudVNA.Modules.Storage.Application/Quota/StorageQuotaContracts.cs)：`CalculateUsedBytes` 与 `FitsWithinLimit` 使用 `checked` 整数运算，过期/释放预留不计占用。
- 单元测试 [StorageQuotaLedgerTests.cs](../../../../tests/unit/CloudVNA.UnitTests/StorageQuotaLedgerTests.cs)（`Requirement=CVNA-M1-T07-S02`，1 个用例）：预留/确认/释放状态迁移、过期释放容量、限额边界精确计算与异常守卫。
- 集成测试 [StorageQuotaReservationRlsTests.cs](../../../../tests/integration/CloudVNA.RlsPrimitiveTests/StorageQuotaReservationRlsTests.cs)（`Requirement=CVNA-M1-T07-S02`，1 个用例）：真实 PostgreSQL 中 1000 字节限额下 600 预留后 500 预留被拒；确认 450 后释放预留恢复容量；确认后不可释放；超时预留自动释放容量；无上限 Profile 可预留大额；确认/释放重放幂等。

## 2. 验证记录

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁定还原 | `dotnet restore CloudVNA.sln --locked-mode` → [t07-s02-restore.log](test-results/t07-s02-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t07-s02-build.log](test-results/t07-s02-build.log) | Pass（0 Warning / 0 Error） |
| 格式检查 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t07-s02-format.log](test-results/t07-s02-format.log) | Pass（`FORMAT_EXIT=0`） |
| 聚焦单元测试 | `dotnet test ... --filter "Requirement=CVNA-M1-T07-S02"` → [t07-s02-unit-focused.log](test-results/t07-s02-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `dotnet test tests/unit/CloudVNA.UnitTests/...` → [t07-s02-unit-full.log](test-results/t07-s02-unit-full.log) | Pass（254/254） |
| 架构测试 | `dotnet test tests/architecture/CloudVNA.ArchitectureTests/...` → [t07-s02-architecture.log](test-results/t07-s02-architecture.log) | Pass（52/52） |
| RLS 原语回归 | `bash scripts/postgres/run-rls-primitive-tests.sh` → [t07-s02-rls.log](test-results/t07-s02-rls.log) | Pass（51/51） |
| S3 契约测试 | `bash scripts/storage/run-s3-provider-contract-tests.sh` → [t07-s02-s3-contract.log](test-results/t07-s02-s3-contract.log) | Pass（40/40） |
| X0 门禁回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t07-s02-x0-regression.log](test-results/t07-s02-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`，`SRC_DIFF_STAT: 0 lines`） |
| 治理配置检查 | `python3 scripts/ci/check-governance-config.py` → [t07-s02-governance.log](test-results/t07-s02-governance.log) | Pass（`result: PASS`，`findings: []`） |

开发期失败与修正（诚实记录）：
- 集成测试首次在租户 B 上下文误用租户 A 的 `TenantContextAccessor` 实例，导致 `TenantContextMissingException`；改为传入租户 B 的 accessor 与 membership 后通过。

## 3. 断言与判据证据

- 单元断言输出：`T07_S02_PRIMITIVE=PASS used_before_expiry=1050 used_after_expiry=450 fits_boundary=true confirm_guard=true release_idempotent=true`。
- 集成断言输出：`T07_S02_ATOMIC=PASS over_quota_rejected=true confirm_450=true release_restores=true unlimited_profile=true replay_idempotent=true`。
- 超额异常携带整数口径 `LimitBytes=1000`、`UsedBytes=600`、`RequestedBytes=500`，与 `TC-EXP-012` 基础配额口径一致；确认/释放幂等重放不重复改变容量。

## 4. 结论与后续

- `CVNA-M1-T07-S02` 完成判据满足：预留/确认/释放原子性、容量边界与 `TC-EXP-012` 基础口径验证通过。
- 下一子任务：`CVNA-M1-T07-S03`（并发配额测试与证据）。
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
| `docs/verification/artifacts/m1/test-results/t07-s02-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m1/test-results/t07-s02-build.log` | 74 | `5b93841850c695ba81845188aff6e8fcbdc5e69cbba13219d3e3def9049141eb` |
| `docs/verification/artifacts/m1/test-results/t07-s02-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m1/test-results/t07-s02-unit-focused.log` | 5 | `23a31c4a056d45f3ef7bcdc06d251e9f8a8ab7b6fab0f901c3b394986b641b1b` |
| `docs/verification/artifacts/m1/test-results/t07-s02-unit-full.log` | 5 | `21582197bce5882c54724fedd498b1adc9e38ac7e4f53c6c712aa58adbf74585` |
| `docs/verification/artifacts/m1/test-results/t07-s02-architecture.log` | 5 | `a4f3eff20ec1020f6e367227f59de77971c8196b3dabd5700abcb0c390092875` |
| `docs/verification/artifacts/m1/test-results/t07-s02-rls.log` | 18 | `43c86d3c95e8cb0d4f3c7d911a12eab7c4d8f3baad071fdafee0764b804514d8` |
| `docs/verification/artifacts/m1/test-results/t07-s02-s3-contract.log` | 19 | `4d0a1fc6d6839e5d6b052613ebc3eb2f12112e0e657007a54891e363464053fe` |
| `docs/verification/artifacts/m1/test-results/t07-s02-x0-regression.log` | 32 | `f1d98a965390cab67e1105bcef0c87b0f6b409e08c2aaaedf2decedfe61830ee` |
| `docs/verification/artifacts/m1/test-results/t07-s02-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

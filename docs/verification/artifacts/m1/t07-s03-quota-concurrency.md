# CVNA-M1-T07-S03 并发配额测试与证据

- 父任务：`CVNA-M1-T07`（配额计量基础与预留）
- 子任务：`CVNA-M1-T07-S03`（并发测试与证据：执行超额/并发配额测试并归档）
- 完成判据：测试通过并记录结果证据
- 完成日期：`2027-01-02`

## 1. 任务定义与范围

依据 `08`：`CVNA-M1-T07-S03` 执行超额与并发配额测试并归档证据，验证并发预留不超卖、同幂等键并发仅产生一条记录、释放后容量可重新利用。

范围边界：
- 单元证据测试 [StorageQuotaLedgerTests.cs](../../../../tests/unit/CloudVNA.UnitTests/StorageQuotaLedgerTests.cs)（`Requirement=CVNA-M1-T07-S03`，1 个用例）：24 次 100 字节顺序请求对 1000 字节限额，精确接受 10 次、拒绝 14 次、占用 1000、超卖 0。
- 集成并发测试 [StorageQuotaReservationRlsTests.cs](../../../../tests/integration/CloudVNA.RlsPrimitiveTests/StorageQuotaReservationRlsTests.cs)（`Requirement=CVNA-M1-T07-S03`，1 个用例）：24 个并行任务各自独立 DbContext/连接对 1000 字节限额预留 100 字节，精确 10 成功/14 超额拒绝；释放一条后 900 字节，再预留 100 成功达到 1000；16 个并行任务使用同一幂等键预留 500 字节，全部返回同一 `ReservationId` 且数据库仅 1 行。

## 2. 验证记录

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁定还原 | `dotnet restore CloudVNA.sln --locked-mode` → [t07-s03-restore.log](test-results/t07-s03-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t07-s03-build.log](test-results/t07-s03-build.log) | Pass（0 Warning / 0 Error） |
| 格式检查 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t07-s03-format.log](test-results/t07-s03-format.log) | Pass（`FORMAT_EXIT=0`） |
| 聚焦单元测试 | `dotnet test ... --filter "Requirement=CVNA-M1-T07-S03"` → [t07-s03-unit-focused.log](test-results/t07-s03-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `dotnet test tests/unit/CloudVNA.UnitTests/...` → [t07-s03-unit-full.log](test-results/t07-s03-unit-full.log) | Pass（254/254） |
| 架构测试 | `dotnet test tests/architecture/CloudVNA.ArchitectureTests/...` → [t07-s03-architecture.log](test-results/t07-s03-architecture.log) | Pass（52/52） |
| RLS 原语回归 | `bash scripts/postgres/run-rls-primitive-tests.sh` → [t07-s03-rls.log](test-results/t07-s03-rls.log) | Pass（51/51） |
| S3 契约测试 | `bash scripts/storage/run-s3-provider-contract-tests.sh` → [t07-s03-s3-contract.log](test-results/t07-s03-s3-contract.log) | Pass（40/40） |
| X0 门禁回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t07-s03-x0-regression.log](test-results/t07-s03-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`，`SRC_DIFF_STAT: 0 lines`） |
| 治理配置检查 | `python3 scripts/ci/check-governance-config.py` → [t07-s03-governance.log](test-results/t07-s03-governance.log) | Pass（`result: PASS`，`findings: []`） |

首跑失败记录（真实保留）：
- 本子任务聚焦测试首跑即通过（单元 1/1、RLS 51/51），无失败重试；开发阶段失败与修正记录于 S01/S02。

## 3. 断言与判据证据

- 单元断言输出：`T07_S03_OVERQUOTA=PASS accepted=10 rejected=14 used_bytes=1000 oversell_bytes=0`。
- 集成断言输出：`T07_S03_CONCURRENCY=PASS attempts=24 accepted=10 rejected=14 used_bytes=1000 oversell_bytes=0 idempotent_parallel=16/1 retry_after_release=true`。
- 并发测试数据库行数确认：Profile A 共 11 行（10 成功 + 释放后新增 1 条），幂等键 `upload:idem-race` 仅 1 行；所有任务无意外异常。

## 4. 结论与后续

- `CVNA-M1-T07-S03` 完成判据满足：并发预留不超卖、超额拒绝精确、幂等键并发唯一、释放后容量恢复，证据日志齐全。
- 父任务 `CVNA-M1-T07` 的 `S01`–`S03` 全部 `Done`，按全量 AND roll-up 为 `Done`/`100%`。
- 下一子任务：`CVNA-M1-T08-S01`（Orphan 候选与引用差集算法）。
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
| `docs/verification/artifacts/m1/test-results/t07-s03-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m1/test-results/t07-s03-build.log` | 74 | `947b2bd76db5d63aa96d975a7dbcc069bcf7b0697bbfaa66cd6ce8b05be9e38e` |
| `docs/verification/artifacts/m1/test-results/t07-s03-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m1/test-results/t07-s03-unit-focused.log` | 5 | `8f2c327d8d99b63efff368a98938fe22ba76d790bd77157a90b97616bdef80e2` |
| `docs/verification/artifacts/m1/test-results/t07-s03-unit-full.log` | 5 | `f4e186f367a9b86b2b8b78178401daddea1c5a12586994d645fc905327d09849` |
| `docs/verification/artifacts/m1/test-results/t07-s03-architecture.log` | 5 | `54c4f90879cb78ae579987b73c0b02619baf83be57753dadc27db2ec677a701b` |
| `docs/verification/artifacts/m1/test-results/t07-s03-rls.log` | 18 | `7af6e98dba29646a1fc0780d2bae4f6b0a0fbf7fa4039aea2dd734c25bef7806` |
| `docs/verification/artifacts/m1/test-results/t07-s03-s3-contract.log` | 19 | `f6dba15104fb4e3e5a6dfdd0f35fa022ebad7376e2f93c7c71e88ef0d5954467` |
| `docs/verification/artifacts/m1/test-results/t07-s03-x0-regression.log` | 32 | `2a2a7ce0ee380d7f88617db1b4e275ebe5b338958d4105168ff0c50138e5787a` |
| `docs/verification/artifacts/m1/test-results/t07-s03-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

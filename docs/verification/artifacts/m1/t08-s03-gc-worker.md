# CVNA-M1-T08-S03 GC Worker 与宽限期执行

- 父任务：`CVNA-M1-T08`（Orphan GC、双后端契约矩阵与存储安全验证）
- 子任务：`CVNA-M1-T08-S03`（实现 WorkerHost GC 后台任务、宽限期与删除批次审计）
- 完成判据：TC-STO-014 通过；删除仅针对当次有效候选
- 完成日期：`2027-01-02`

## 1. 任务定义与范围

依据 `08`：实现 WorkerHost GC 后台任务、宽限期执行与删除批次审计，验证 TC-STO-014（Orphan GC 引用保护、宽限期与 dry-run）。

实现范围：
- [OrphanGcBatch.cs](../../../../src/modules/Storage/CloudVNA.Modules.Storage.Application/Orphans/OrphanGcBatch.cs)：批次计划 `Plan`（强制 dry-run 清单与删除守卫 `Allowed` 集合逐键一致，否则抛错）与确定性审计元数据 `BuildAuditMetadata`。
- [IS3OrphanObjectStore.cs](../../../../src/modules/Storage/CloudVNA.Modules.Storage.Application/Orphans/IS3OrphanObjectStore.cs) 与 [AmazonS3Provider.Orphan.cs](../../../../src/infrastructure/CloudVNA.Infrastructure/S3/AmazonS3Provider.Orphan.cs)：受控前缀 `ListObjectsV2` 分页列举（校验前缀无穿越/控制字符/双斜线）与幂等 `DeleteObject`（NotFound/NoSuchVersion 幂等成功），`AmazonS3Provider` 改为 `partial` 实现该接口。
- [StorageOrphanGcService.cs](../../../../src/infrastructure/CloudVNA.Infrastructure/Storage/StorageOrphanGcService.cs)：在显式事务内读取当前租户 Profile 与 `storage_object` 引用，解析凭据载荷（使用后清零副本）经 `IS3ProviderFactory` 创建隔离 Provider，按同一 `now` 生成 dry-run 报告与执行计划；仅删除 `DeletePlan.Allowed` 中的当次候选；批次写入 `audit.audit_log`（`storage.orphan_gc.batch`，含 batchId/候选数/删除数/失败数/被拦截数/删除键列表）。
- [OrphanGcBackgroundService.cs](../../../../src/hosts/CloudVNA.WorkerHost/OrphanGcBackgroundService.cs) 与 [Program.cs](../../../../src/hosts/CloudVNA.WorkerHost/Program.cs)：WorkerHost 后台任务按 `Storage:Gc:IntervalSeconds` 周期以 `SystemJobTenantContext` 执行批次，默认 `DryRun=true`，单次异常记录日志不终止宿主循环；仅当 `Storage:Gc:Enabled=true` 时注册 DbContext/凭据/Provider/GC 服务。
- 测试证据：[StorageOrphanGcTests.cs](../../../../tests/unit/CloudVNA.UnitTests/StorageOrphanGcTests.cs)（`Requirement=CVNA-M1-T08-S03`，单元 1 个用例）；[StorageOrphanGcRlsTests.cs](../../../../tests/integration/CloudVNA.RlsPrimitiveTests/StorageOrphanGcRlsTests.cs)（`Requirement=CVNA-M1-T08-S03`，真实 PostgreSQL/RLS 集成 1 个用例）。

## 2. 验证记录

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁定还原 | `dotnet restore CloudVNA.sln --locked-mode` → [t08-s03-restore.log](test-results/t08-s03-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t08-s03-build.log](test-results/t08-s03-build.log) | Pass（0 Warning / 0 Error） |
| 格式检查 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t08-s03-format.log](test-results/t08-s03-format.log) | Pass（`FORMAT_EXIT=0`） |
| 聚焦单元测试 | `dotnet test ... --filter "Requirement=CVNA-M1-T08-S03"` → [t08-s03-unit-focused.log](test-results/t08-s03-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `dotnet test tests/unit/CloudVNA.UnitTests/...` → [t08-s03-unit-full.log](test-results/t08-s03-unit-full.log) | Pass（258/258） |
| 架构测试 | `dotnet test tests/architecture/CloudVNA.ArchitectureTests/...` → [t08-s03-architecture.log](test-results/t08-s03-architecture.log) | Pass（52/52） |
| RLS 原语回归 | `bash scripts/postgres/run-rls-primitive-tests.sh` → [t08-s03-rls.log](test-results/t08-s03-rls.log) | Pass（53/53，含本子任务新增 1 个用例） |
| S3 契约测试 | `bash scripts/storage/run-s3-provider-contract-tests.sh` → [t08-s03-s3-contract.log](test-results/t08-s03-s3-contract.log) | Pass（40/40） |
| X0 门禁回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t08-s03-x0-regression.log](test-results/t08-s03-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`，`SRC_DIFF_STAT: 0 lines`） |
| 治理配置检查 | `python3 scripts/ci/check-governance-config.py` → [t08-s03-governance.log](test-results/t08-s03-governance.log) | Pass（`result: PASS`，`findings: []`） |

首跑失败记录（真实保留）：
- 集成测试首跑 2 个用例均失败：测试构造的 DB 引用键与 `StorageObject` 实际 `object_key` 的 objectId 不一致，导致剩余对象断言多出 1 个；审计行数断言未过滤凭据创建产生的 `storage.credential.created` 事件（预期 1 实际 2、预期 2 实际 3）。修正测试数据与按 `Action=storage.orphan_gc.batch` 过滤后 2/2 通过；生产实现未因该失败修改。
- WorkerHost 新增对 `CloudVNA.Infrastructure` 的工程引用后首次 `restore --locked-mode` 报 `NU1004` 锁文件不一致；执行 `dotnet restore --force-evaluate` 更新 `packages.lock.json` 后锁定还原通过。

## 3. 断言与判据证据

- 单元断言输出：`T08_S03_BATCH_AUDIT=PASS candidates=2 deleted=2 referenced_kept=true protected_kept=true in_grace_kept=true audit_metadata=true`。
- 集成断言输出：`T08_S03_WORKER_AUDIT=PASS dryrun_equal=true deleted=1 protected_deleted=0 referenced_deleted=0 in_grace_deleted=0 outside_deleted=0 audit_rows=1 tenant_isolated=true`。
- TC-STO-014 四类对象：①超宽限期无引用对象被 dry-run 列出并在执行时删除；②宽限期内对象未删除；③DB `StorageObject` 引用对象未删除；④受保护精确键与前缀下对象未删除；授权前缀外对象未删除；dry-run 与真实执行报告 `ToCanonicalJson()` 逐字节相等；审计行 `TargetId=ProfileA` 且元数据含 `deletedCount:1`、`candidateCount:1`；租户 B 上下文访问租户 A Profile 被拒绝（`StorageProfile 不存在或不属于当前租户`）。

## 4. 结论与后续

- `CVNA-M1-T08-S03` 完成判据满足：WorkerHost GC 后台任务与批次审计实现完成，删除仅针对当次有效候选，TC-STO-014 关键断言通过。
- 下一子任务：`CVNA-M1-T08-S04`（故障/一致性测试与证据）。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `src/modules/Storage/CloudVNA.Modules.Storage.Application/Orphans/OrphanGcBatch.cs` | 96 | `cdd26d5c82fd5af1c11603f920fd7e214a997563574ed01f7f709874d72b34e3` |
| `src/modules/Storage/CloudVNA.Modules.Storage.Application/Orphans/IS3OrphanObjectStore.cs` | 16 | `214152b642b9793efd3aa0e90acadb91ba121aedef2c5852391235bff7eddaa1` |
| `src/infrastructure/CloudVNA.Infrastructure/S3/AmazonS3Provider.Orphan.cs` | 100 | `82d4bf3de2f9a3c3b8cd8371a823e6b23cc20497f74e2bfb12a665207793dbad` |
| `src/infrastructure/CloudVNA.Infrastructure/S3/AmazonS3ProviderFactory.cs` | 569 | `c10c2eb21f7f0b36e1811606ee0c02b7792502501c46cb0cfa5d26b82fa0bfaa` |
| `src/infrastructure/CloudVNA.Infrastructure/Storage/StorageOrphanGcService.cs` | 252 | `3aa99eb6a7efd64499c228380f32313a1dcbade0fd663113fa8fc12fa6def54a` |
| `src/infrastructure/CloudVNA.Infrastructure/Storage/StorageCredentialService.cs` | 291 | `20f34dd63d03d6dec26f447a17908c9844d1d9866034f4535c3dac8495daace2` |
| `src/hosts/CloudVNA.WorkerHost/OrphanGcBackgroundService.cs` | 103 | `e20de8a28607bec2b3778eb43ed887ae39edff9e7e7a527bacf447b2e17c9bac` |
| `src/hosts/CloudVNA.WorkerHost/Program.cs` | 36 | `87eb357b6b6072f3ccca614fa13d3877432383efb04143e1f3d0118d54d6ee37` |
| `src/hosts/CloudVNA.WorkerHost/CloudVNA.WorkerHost.csproj` | 21 | `3202a930400e99473c8beea55a9faa2282a5c8684245bc6a0b00e1fbc50f7d95` |
| `tests/unit/CloudVNA.UnitTests/StorageOrphanGcTests.cs` | 210 | `41696f239382a7919885e2f0d46f1e4de37a5eabfbbf08793386bcaad0981ad9` |
| `tests/integration/CloudVNA.RlsPrimitiveTests/StorageOrphanGcRlsTests.cs` | 315 | `8f7a76f913af17f5a2a4dd43940245a0df556244457408d6c206800e394e4b35` |
| `docs/verification/artifacts/m1/test-results/t08-s03-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m1/test-results/t08-s03-build.log` | 74 | `960237908491a9c8f9d66c4a6c3fa2011c5ccb693a47554dcd9bf0ce0da5b591` |
| `docs/verification/artifacts/m1/test-results/t08-s03-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m1/test-results/t08-s03-unit-focused.log` | 5 | `f0ef9c077134f82bdcaaf7754003935fd93e9230978d57cd8dc954a7b67f9f57` |
| `docs/verification/artifacts/m1/test-results/t08-s03-unit-full.log` | 5 | `160f06e0cb54d368893c86927c30470437dccd4ec80d6e906ee34fbf6377a6f2` |
| `docs/verification/artifacts/m1/test-results/t08-s03-architecture.log` | 5 | `3ba3cd35c2a1336830fb9bc26ef61f8abc441a77eb999a3a6e48d2604044006e` |
| `docs/verification/artifacts/m1/test-results/t08-s03-rls.log` | 18 | `5ff43b4f4cdafa7735099e104df087f12b00572118416adbe9d8d5b22593bb5f` |
| `docs/verification/artifacts/m1/test-results/t08-s03-s3-contract.log` | 19 | `e8da2bd248f157666ca6b8e5c62945cb94bb345fae1e792a16b76f7b8ec0d560` |
| `docs/verification/artifacts/m1/test-results/t08-s03-x0-regression.log` | 32 | `f377f8e9e21ca236b2ea322fb1fe835a13fbf56c727c8016530ed616a3c9bb15` |
| `docs/verification/artifacts/m1/test-results/t08-s03-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

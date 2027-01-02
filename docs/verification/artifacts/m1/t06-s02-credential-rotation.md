# CVNA-M1-T06-S02 凭据轮换状态机、接口与 Audit 事件

- 父任务：`CVNA-M1-T06`（Profile 加密凭据引用与轮换接口）
- 子任务：`CVNA-M1-T06-S02`（轮换状态机/接口及 Audit 事件写入）
- 完成判据：`TC-STO-018` 通过；轮换窗口不中断且有审计
- 完成日期：`2027-01-02`

## 1. 任务定义与范围

依据 `08`：`CVNA-M1-T06-S02` 实现凭据轮换状态机与接口，并在每次状态变更同一事务内写入 `audit.audit_log` 哈希链事件，保证轮换窗口内旧凭据仍可用、轮换完成或撤销后旧凭据立即失效。

范围边界：
- 状态机：`Active → Draining（设置 overlap_until）→ Superseded`；`Active/Draining → Revoked`；非法迁移抛 `InvalidOperationException`。
- 接口：`BeginRotationAsync`（旧版本 Draining、新版本 Active）、`CompleteRotationAsync`、`RevokeCredentialAsync`、`ListAsync`、`ResolveAsync(versionNo)`；默认解析当前 Active，窗口内旧版本按版本号仍可解析。
- 审计事件：`storage.credential.created`、`storage.credential.rotation.started`、`storage.credential.rotation.completed`、`storage.credential.revoked`，元数据仅包含 Profile/版本/窗口等非敏感字段，不写凭据明文。
- 解析不做陈旧缓存：撤销/轮换后下一次解析立即按数据库状态判定，满足 ≤30s 失效要求。

## 2. 实现与验证方法

- 状态迁移与约束：`StorageCredential.MarkDraining/MarkSuperseded/MarkRevoked/RestoreActiveFromDraining`，数据库检查约束 `ck_storage_credential_overlap`、`ck_storage_credential_retired` 与 `ux_storage_credential_profile_active` 唯一 Active 索引。
- 服务实现 [StorageCredentialService.cs](../../../../src/infrastructure/CloudVNA.Infrastructure/Storage/StorageCredentialService.cs)：轮换操作在显式事务内执行；旧版本先更新为 Draining 再插入新 Active 版本，避免部分唯一索引冲突；所有状态变更调用 `AuditWriter.AppendAsync` 写入租户哈希链。
- 单元测试 [StorageCredentialProtectionTests.cs](../../../../tests/unit/CloudVNA.UnitTests/StorageCredentialProtectionTests.cs)（`Requirement=CVNA-M1-T06-S02`，1 个用例）：状态迁移守卫、窗口边界可用性（到期前 1 秒可用、到期即不可用）、Superseded/Revoked 后不可用、非法迁移拒绝。
- 集成测试 [StorageCredentialRlsTests.cs](../../../../tests/integration/CloudVNA.RlsPrimitiveTests/StorageCredentialRlsTests.cs)（`Requirement=CVNA-M1-T06-S02`，1 个用例）：真实 PostgreSQL 中完成 v1 存储→v2 轮换→窗口内双版本可用→CompleteRotation 后旧版本不可解析→审计 3 条事件且 `AuditIntegrityVerifier` 校验通过。

## 3. 验证记录

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁定还原 | `dotnet restore CloudVNA.sln --locked-mode` → [t06-s02-restore.log](test-results/t06-s02-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t06-s02-build.log](test-results/t06-s02-build.log) | Pass（0 Warning / 0 Error） |
| 格式检查 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t06-s02-format.log](test-results/t06-s02-format.log) | Pass（`FORMAT_EXIT=0`） |
| 聚焦单元测试 | `dotnet test ... --filter "Requirement=CVNA-M1-T06-S02"` → [t06-s02-unit-focused.log](test-results/t06-s02-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `dotnet test tests/unit/CloudVNA.UnitTests/...` → [t06-s02-unit-full.log](test-results/t06-s02-unit-full.log) | Pass（251/251） |
| 架构测试 | `dotnet test tests/architecture/CloudVNA.ArchitectureTests/...` → [t06-s02-architecture.log](test-results/t06-s02-architecture.log) | Pass（52/52） |
| RLS 原语回归 | `bash scripts/postgres/run-rls-primitive-tests.sh` → [t06-s02-rls.log](test-results/t06-s02-rls.log) | Pass（48/48） |
| S3 契约测试 | `bash scripts/storage/run-s3-provider-contract-tests.sh` → [t06-s02-s3-contract.log](test-results/t06-s02-s3-contract.log) | Pass（40/40） |
| X0 门禁回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t06-s02-x0-regression.log](test-results/t06-s02-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`，`SRC_DIFF_STAT: 0 lines`） |
| 治理配置检查 | `python3 scripts/ci/check-governance-config.py` → [t06-s02-governance.log](test-results/t06-s02-governance.log) | Pass（`result: PASS`，`findings: []`） |

首跑失败记录（真实保留）：
- 开发阶段首跑 RLS 轮换测试触发检查约束 `ck_storage_credential_overlap` 失败（`23514`）：`MarkSuperseded` 未清空 `OverlapUntil` 而状态已非 Draining；修复为 Superseded/Revoked 时清空 `OverlapUntil` 后通过。
- 测试读取审计表首跑返回 0 行：EF 查询位于事务外时租户会话未设置 `app.tenant_id` 被 RLS 过滤；将审计读取与完整性校验包裹显式事务后通过。

## 4. 断言与判据证据

- 单元测试断言输出：`T06_S02_STATE_MACHINE=PASS active_to_draining=true window_enforced=true draining_to_superseded=true revoked_clears_overlap=true invalid_transitions_rejected=true`。
- 集成测试断言输出：`T06_S02_ROTATION=PASS overlap_old_usable=true overlap_new_usable=true default_new=true superseded_old_rejected=true audit_events=3 audit_chain_valid=true`。
- 审计元数据解析确认 `previousVersion=1`、`nextVersion=2`，不包含任何凭据明文；审计链 3 条记录哈希链连续有效。
- 数据库检查确认 Superseded 记录存在且旧版本解析返回 null，验证 `TC-STO-018` 轮换窗口不中断与轮换后收敛。

## 6. 结论与后续

- `CVNA-M1-T06-S02` 完成判据满足：轮换状态机与接口、窗口内旧/新凭据可用、完成后旧凭据失效、全部状态变更写入可验证审计链。
- 下一子任务：`CVNA-M1-T06-S03`（凭据加密与轮换验证/证据归档）。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `src/modules/Storage/CloudVNA.Modules.Storage.Domain/StorageCredential.cs` | 158 | `d7a9285e276286f5ba615bf75e95fc7ec38409e128bb48f226547eb8741474e0` |
| `src/modules/Storage/CloudVNA.Modules.Storage.Application/Security/CredentialProtection.cs` | 189 | `9f3c0dada9ee6e11487540b6ba67f4173fb39f4ecf312b85b35668145a543b61` |
| `src/infrastructure/CloudVNA.Infrastructure/Storage/StorageCredentialService.cs` | 285 | `680aab67a7870388e013e03e6dea7edcc671fb316789c0757f5b3204ba7ec36a` |
| `src/modules/Storage/CloudVNA.Modules.Storage.Infrastructure/Persistence/Configurations/StorageCredentialConfiguration.cs` | 78 | `b17736b18eb007d4d7a16ddf12f897dcc52b994ad2fb4701e10f79efeeca0daf` |
| `src/infrastructure/CloudVNA.Infrastructure/Migrations/20270101171932_AddStorageCredential.cs` | 91 | `ca4672db38417f3d45d01c51a526acff9466054a43cb37b8e33963d32768dd1a` |
| `tests/unit/CloudVNA.UnitTests/StorageCredentialProtectionTests.cs` | 160 | `8c33e7c1220e57d93c119f0d6c3822932dcdbeb4cb767ea6a891ba0c343ec0e9` |
| `tests/integration/CloudVNA.RlsPrimitiveTests/StorageCredentialRlsTests.cs` | 291 | `66791f60446ac1f9863a6a4d9dabe9411489be0894df159e5e7c53d5a03d3fb8` |
| `docs/verification/artifacts/m1/test-results/t06-s02-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m1/test-results/t06-s02-build.log` | 74 | `20156e7716a7fb0b1bf1c5ff1413e0b2f9381dbf2c2da98e5a9c7189c1639d0e` |
| `docs/verification/artifacts/m1/test-results/t06-s02-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m1/test-results/t06-s02-unit-focused.log` | 5 | `c848fc42121c08ff53c7207fb1503c1d869c8f8fc18665ef1e4f4a1c3cf49ab8` |
| `docs/verification/artifacts/m1/test-results/t06-s02-unit-full.log` | 5 | `0953612f4568a4b4f16171aa80443ea722c8bec19e6ed30f6099b83e18457135` |
| `docs/verification/artifacts/m1/test-results/t06-s02-architecture.log` | 5 | `4f2868cfe6df39b1e8d2aee8dfa33ada08f7c2d9ec7baea552d9e06f5352a01c` |
| `docs/verification/artifacts/m1/test-results/t06-s02-rls.log` | 18 | `c529fb6d71812c2cda66639e3c30e6c6b4417a057499139b13abb05f8bfd4103` |
| `docs/verification/artifacts/m1/test-results/t06-s02-s3-contract.log` | 19 | `b8aa14cc2890d60f90f85298a5d520d87e2da3b6db74d524b844f46a109d20b2` |
| `docs/verification/artifacts/m1/test-results/t06-s02-x0-regression.log` | 32 | `4d1e89a74e1c0e19e2c76b82498905ab17b3c2ea15501172c334de9c4987771f` |
| `docs/verification/artifacts/m1/test-results/t06-s02-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

# CVNA-M1-T06-S01 凭据加密存储与零回显 API

- 父任务：`CVNA-M1-T06`（Profile 加密凭据引用与轮换接口）
- 子任务：`CVNA-M1-T06-S01`（凭据加密存储与零回显 API）
- 完成判据：凭据加密落库、只写 API 响应/日志零回显
- 完成日期：`2027-01-02`

## 1. 任务定义与范围

依据 `08`：`CVNA-M1-T06-S01` 负责凭据引用加密保存与只写接口，确保查询响应、持久化与日志均不回显凭据明文。本子任务新增凭据实体、AES-256-GCM 保护器、写只读元数据契约、PostgreSQL 表/RLS 迁移与真实 RLS 验证测试。

范围边界：
- 凭据明文（AccessKeyId/SecretAccessKey/SessionToken）仅在写入请求与内存加密过程中存在；持久化仅保存 AES-256-GCM 密文、Nonce、Tag、密钥引用与版本元数据。
- AAD 绑定 `tenantId/storageProfileId/versionNo`，防跨租户/Profile/版本搬运密文。
- 只写 API 返回 `CredentialSummary`，不包含任何凭据明文字段；`CredentialWriteRequest` 属性 `[JsonIgnore]` 且 `ToString()` 脱敏。
- `storage_credential` 表启用 `FORCE ROW LEVEL SECURITY`、复合 Profile 外键、租户外键、状态/信封/轮换检查约束与唯一索引。

## 2. 实现与验证方法

- 领域模型 [StorageCredential.cs](../../../../src/modules/Storage/CloudVNA.Modules.Storage.Domain/StorageCredential.cs)：凭据密文版本实体与校验（Nonce 12 字节、Tag 16 字节、密文 Base64、版本号 >0）。
- 应用层 [CredentialProtection.cs](../../../../src/modules/Storage/CloudVNA.Modules.Storage.Application/Security/CredentialProtection.cs)：`StorageCredentialProtector`（AES-256-GCM + AAD，KEK 缓冲区清零）、`CredentialWriteRequest`（禁止 JSON 序列化明文）、`CredentialSummary`（纯元数据）。
- 基础设施 [StorageCredentialService.cs](../../../../src/infrastructure/CloudVNA.Infrastructure/Storage/StorageCredentialService.cs)：`StoreCredentialAsync` 加密落库并写审计事件，`ResolveAsync` 仅在内存解密并返回可清零租约。
- 数据库 [StorageCredentialConfiguration.cs](../../../../src/modules/Storage/CloudVNA.Modules.Storage.Infrastructure/Persistence/Configurations/StorageCredentialConfiguration.cs) 与迁移 [20270101171932_AddStorageCredential.cs](../../../../src/infrastructure/CloudVNA.Infrastructure/Migrations/20270101171932_AddStorageCredential.cs)。
- 单元测试 [StorageCredentialProtectionTests.cs](../../../../tests/unit/CloudVNA.UnitTests/StorageCredentialProtectionTests.cs)（`Requirement=CVNA-M1-T06-S01`，1 个用例）：加密往返、AAD 不匹配拒绝、密文篡改拒绝、随机 Nonce 不复用、请求/响应 JSON 与 `ToString()` 零回显。
- 集成测试 [StorageCredentialRlsTests.cs](../../../../tests/integration/CloudVNA.RlsPrimitiveTests/StorageCredentialRlsTests.cs)（`Requirement=CVNA-M1-T06-S01`，1 个用例）：真实 PostgreSQL 中落库字符串不含明文凭据、API 元数据不含凭据、审计元数据不含凭据、RLS 跨租户不可见、重复初始存储被拒绝、迁移回归 7 个迁移可重复/可回滚。

## 3. 验证记录

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁定还原 | `dotnet restore CloudVNA.sln --locked-mode` → [t06-s01-restore.log](test-results/t06-s01-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t06-s01-build.log](test-results/t06-s01-build.log) | Pass（0 Warning / 0 Error） |
| 格式检查 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t06-s01-format.log](test-results/t06-s01-format.log) | Pass（`FORMAT_EXIT=0`） |
| 聚焦单元测试 | `dotnet test ... --filter "Requirement=CVNA-M1-T06-S01"` → [t06-s01-unit-focused.log](test-results/t06-s01-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `dotnet test tests/unit/CloudVNA.UnitTests/...` → [t06-s01-unit-full.log](test-results/t06-s01-unit-full.log) | Pass（251/251） |
| 架构测试 | `dotnet test tests/architecture/CloudVNA.ArchitectureTests/...` → [t06-s01-architecture.log](test-results/t06-s01-architecture.log) | Pass（52/52） |
| RLS 原语回归 | `bash scripts/postgres/run-rls-primitive-tests.sh` → [t06-s01-rls.log](test-results/t06-s01-rls.log) | Pass（48/48） |
| S3 契约测试 | `bash scripts/storage/run-s3-provider-contract-tests.sh` → [t06-s01-s3-contract.log](test-results/t06-s01-s3-contract.log) | Pass（40/40） |
| X0 门禁回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t06-s01-x0-regression.log](test-results/t06-s01-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`，`SRC_DIFF_STAT: 0 lines`） |
| 治理配置检查 | `python3 scripts/ci/check-governance-config.py` → [t06-s01-governance.log](test-results/t06-s01-governance.log) | Pass（`result: PASS`，`findings: []`） |

首跑失败记录（真实保留）：
- 首跑 RLS 测试失败 4 例：新增测试上下文未挂载 `AddTenantContextEnforcement` 导致 `storage_profile` 写入触发 RLS 拒绝（42501），迁移回归测试误将回滚后迁移数从 5 改为 6；已补齐拦截器并修正回滚预期为 5，复跑 48/48 通过。
- 首跑格式校验失败（`FORMAT_EXIT=2`）：`StorageCredentialProtectionTests.cs` 存在 1 处空白格式问题，执行 `dotnet format` 修正后复跑 `FORMAT_EXIT=0`。

## 4. 断言与判据证据

- 单元测试断言输出：`T06_S01_ZERO_ECHO=PASS aad_binding=true tamper_rejected=true request_json_redacted=true summary_fields=9`。
- 集成测试断言输出：`T06_S01_STORE=PASS encrypted_at_rest=true plaintext_absent=true audit_metadata_clean=true rls_isolated=true duplicate_active_rejected=true`。
- 真实 PostgreSQL 查询确认：`storage_credential` 落库字段包含密钥引用与 `AES-256-GCM:v1`，不包含 AccessKeyId/SecretAccessKey/SessionToken 明文；`CredentialSummary` JSON 不含任何凭据字段或密文；`audit.audit_log` 元数据仅含 Profile/版本/算法引用。
- 迁移回归确认 `storage_credential` 表 RLS 强制、租户外键与策略存在，且全链 7 个迁移可重复上滚、回滚至基线/零并重新上滚一致。

## 6. 结论与后续

- `CVNA-M1-T06-S01` 完成判据满足：凭据密文落库、AAD 绑定、只写响应与日志零回显、RLS 租户隔离与迁移可逆性均验证通过。
- 后续子任务：`CVNA-M1-T06-S02`（轮换状态机、接口与 Audit 事件）、`CVNA-M1-T06-S03`（验证与证据）。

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
| `docs/verification/artifacts/m1/test-results/t06-s01-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m1/test-results/t06-s01-build.log` | 74 | `f6b343ef5a71c065f99d396f82f0a328a0aa3c8e6e58df28dfaade0f8eea8990` |
| `docs/verification/artifacts/m1/test-results/t06-s01-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m1/test-results/t06-s01-unit-focused.log` | 5 | `91400389784bce4fd43a50b757068b1008729a307c13cd1d335a127824885535` |
| `docs/verification/artifacts/m1/test-results/t06-s01-unit-full.log` | 5 | `c03da1137b161cfa2c7a05662660f1082efbd33d1cb9696be828cab91cdec613` |
| `docs/verification/artifacts/m1/test-results/t06-s01-architecture.log` | 5 | `d442ebe25d558f221dcdf5a92783472d145468c97ebfd360aa11ad2758c1bfe0` |
| `docs/verification/artifacts/m1/test-results/t06-s01-rls.log` | 18 | `096b5c270903d76d1935e10ec9a1ec030ff0ebd66039778ef59d7457ca6e772c` |
| `docs/verification/artifacts/m1/test-results/t06-s01-s3-contract.log` | 19 | `3b8d568ca2a430981ec70b6b77edfdfa8000def63a763e63c1bb472fcc56419e` |
| `docs/verification/artifacts/m1/test-results/t06-s01-x0-regression.log` | 32 | `18829ef622a2e74f01feecc7d141775ba7ec837f0e45a6c264054f431c30c622` |
| `docs/verification/artifacts/m1/test-results/t06-s01-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

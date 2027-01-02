# CVNA-M1-T06-S03 凭据零回显与轮换验证证据

- 父任务：`CVNA-M1-T06`（Profile 加密凭据引用与轮换接口）
- 子任务：`CVNA-M1-T06-S03`（凭据验证与证据归档）
- 完成判据：`TC-STO-006`、`TC-STO-018`、`TC-SEC-013` 断言通过；无凭据明文落库或进日志
- 完成日期：`2027-01-02`

## 1. 任务定义与范围

依据 `08`：`CVNA-M1-T06-S03` 汇总并执行凭据零回显、加密隔离与轮换撤销验证，归档真实测试日志与证据。覆盖：
- 凭据加密 AAD 跨租户/跨 Profile/跨版本隔离；
- 轮换后撤销即时生效（0 秒级，满足 ≤30s），窗口内旧版本作为回退仍可用；
- 所有审计事件与序列化输出不含 AccessKeyId/SecretAccessKey/SessionToken 明文；
- 审计哈希链完整性校验通过。

## 2. 实现与验证方法

- 单元证据测试 [StorageCredentialProtectionTests.cs](../../../../tests/unit/CloudVNA.UnitTests/StorageCredentialProtectionTests.cs)（`Requirement=CVNA-M1-T06-S03`，1 个用例）：验证同一明文在不同租户 AAD 下密文不同，跨租户/Profile/版本三类 AAD 错配全部抛 `StorageEncryptionIntegrityException`，密文不含明文。
- 集成证据测试 [StorageCredentialRlsTests.cs](../../../../tests/integration/CloudVNA.RlsPrimitiveTests/StorageCredentialRlsTests.cs)（`Requirement=CVNA-M1-T06-S03`，1 个用例）：真实 PostgreSQL 中执行存储→轮换→撤销，验证撤销后新版本解析立即返回 null、旧 Draining 版本仍可用作回退、审计表无明文凭据、审计链 `AuditIntegrityVerifier` 通过且耗时 <30s。
- 全量回归覆盖迁移回归（7 个迁移可重复/回滚/重上滚）、RLS 48 例、S3 契约 40 例、架构 52 例与 X0 12 项回归。

## 3. 验证记录

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁定还原 | `dotnet restore CloudVNA.sln --locked-mode` → [t06-s03-restore.log](test-results/t06-s03-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t06-s03-build.log](test-results/t06-s03-build.log) | Pass（0 Warning / 0 Error） |
| 格式检查 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t06-s03-format.log](test-results/t06-s03-format.log) | Pass（`FORMAT_EXIT=0`） |
| 聚焦单元测试 | `dotnet test ... --filter "Requirement=CVNA-M1-T06-S03"` → [t06-s03-unit-focused.log](test-results/t06-s03-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `dotnet test tests/unit/CloudVNA.UnitTests/...` → [t06-s03-unit-full.log](test-results/t06-s03-unit-full.log) | Pass（251/251） |
| 架构测试 | `dotnet test tests/architecture/CloudVNA.ArchitectureTests/...` → [t06-s03-architecture.log](test-results/t06-s03-architecture.log) | Pass（52/52） |
| RLS 原语回归 | `bash scripts/postgres/run-rls-primitive-tests.sh` → [t06-s03-rls.log](test-results/t06-s03-rls.log) | Pass（48/48） |
| S3 契约测试 | `bash scripts/storage/run-s3-provider-contract-tests.sh` → [t06-s03-s3-contract.log](test-results/t06-s03-s3-contract.log) | Pass（40/40） |
| X0 门禁回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t06-s03-x0-regression.log](test-results/t06-s03-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`，`SRC_DIFF_STAT: 0 lines`） |
| 治理配置检查 | `python3 scripts/ci/check-governance-config.py` → [t06-s03-governance.log](test-results/t06-s03-governance.log) | Pass（`result: PASS`，`findings: []`） |

首跑失败记录（真实保留）：
- 本子任务聚焦测试首跑即通过（单元 1/1、RLS 48/48），无失败重试；开发阶段已记录于 S01/S02 的 RLS/格式/约束首跑失败日志与说明。

## 4. 断言与判据证据

- 单元断言输出：`T06_S03_AAD_ISOLATION=PASS cross_tenant_rejected=true cross_profile_rejected=true cross_version_rejected=true ciphertext_not_plaintext=true`。
- 集成断言输出：`T06_S03_REVOKE=PASS immediate_effect_ms<=30 fallback_draining_usable=true audit_no_secret=true`。
- 审计序列化检查确认不含 AccessKeyId/SecretAccessKey（v1/v2 均不出现）；`AuditIntegrityVerifier` 返回 `IsValid=true`。
- `TC-STO-006`（凭据加密保存/不回显）、`TC-STO-018`（轮换窗口不中断、撤销收敛）、`TC-SEC-013`（零回显）相关断言全部通过。

## 6. 结论与后续

- `CVNA-M1-T06-S03` 完成判据满足：凭据加密隔离、轮换窗口与撤销即时性、零回显与审计链证据齐全，测试/架构/RLS/S3/X0/治理/格式全部通过。
- 父任务 `CVNA-M1-T06` 的 `S01`–`S03` 全部 `Done`，按全量 AND roll-up 为 `Done`/`100%`。
- 下一子任务：`CVNA-M1-T07-S01`（配额计量基础模型）。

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
| `docs/verification/artifacts/m1/test-results/t06-s03-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m1/test-results/t06-s03-build.log` | 74 | `94503e3cf1b8e7cc32cf41b221b7ba04b020d26bc20037df40935a0e7f5d6171` |
| `docs/verification/artifacts/m1/test-results/t06-s03-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m1/test-results/t06-s03-unit-focused.log` | 5 | `972cece192cfb598d4e6b08aed933b4c88774f73a2fe58fc97464d095d7d352c` |
| `docs/verification/artifacts/m1/test-results/t06-s03-unit-full.log` | 5 | `069a93547d52038f9dd41d16fbfe103c1aa5204de1adcbaaddbc65025d0c353a` |
| `docs/verification/artifacts/m1/test-results/t06-s03-architecture.log` | 5 | `29644230a371170a5f70f10920864a7c0ca78b021acfd6148bc5ed628dc7e236` |
| `docs/verification/artifacts/m1/test-results/t06-s03-rls.log` | 18 | `f9735a15a6162ca42aea466f94837a86abada4c8f3c0bc36f33fcc11d1ed6a91` |
| `docs/verification/artifacts/m1/test-results/t06-s03-s3-contract.log` | 19 | `67e77dfad0c20e4839eacdeb20b9f535b4f53a80fd5aece29178d708ef674a81` |
| `docs/verification/artifacts/m1/test-results/t06-s03-x0-regression.log` | 32 | `3d8216cf140a32ca5ea2afa774c5ba53a4981bf0fbb4c61528063edec3785dc1` |
| `docs/verification/artifacts/m1/test-results/t06-s03-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

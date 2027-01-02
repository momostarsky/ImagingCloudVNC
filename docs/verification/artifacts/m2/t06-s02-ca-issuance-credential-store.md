# CVNA-M2-T06-S02 CA 签发适配与证书凭证存储证据

- 日期：2027-01-02
- 分支：`feat/m1-t05-s01-encryption-contracts`（工作区未提交）
- 任务定义：[08_里程碑子任务分解与依赖关系.md](../../../dev/08_里程碑子任务分解与依赖关系.md) `CVNA-M2-T06-S02`（CA 签发适配与证书凭证存储：实现证书凭证存储模型与机器 CA 签发适配；判据：私钥不落库/不进服务端）
- 关联用例：`TC-PKI-006`、`TC-PKI-007`、`TC-PKI-008` 基础（凭证入库与指纹）
- 依赖：`CVNA-M2-T06-S01` 已完成

## 1. 实现范围与设计

1. **凭证领域模型**：新增 [CertificateCredential.cs](../../../../src/modules/Identity/CloudVNA.Modules.Identity.Domain/CertificateCredential.cs)：`TenantId` + `Id` 复合主键、`GatewayId`、公开证书 DER、SHA-256 指纹、序列号、Issuer/Subject DN、有效期、状态 `PendingActivation/Active/Revoked/Expired/Superseded`、激活/吊销时间与原因、`SupersedesCredentialId`/`OverlapUntil`；仅保存公开证书 DER 与指纹，**无任何私钥字段**。
2. **机器 CA 适配**：新增 [TestMachineCertificateAuthority.cs](../../../../src/modules/Identity/CloudVNA.Modules.Identity.Application/Pki/TestMachineCertificateAuthority.cs)：运行期内存生成 RSA 3072 根 CA 私钥（不落盘/不入库/不写日志），仅暴露公开根证书 DER 与 `SignAsync`；通过 `X509SignatureGenerator` 按 CSR 公钥签发 leaf 证书并返回链、序列号、指纹、有效期。生产应由 HSM/KMS/离线 CA 替换适配器。
3. **签发编排**：`CertificateAuthorityService` 要求 `certificate.issue` 权限（缺失抛 `CertificateAuthorizationException` 403）、校验 Gateway 属于当前租户（否则 `KeyNotFoundException`）、调用 `CsrValidator`、调用 CA 签发、以 `PendingActivation` 入库；`GetAsync` 要求 `certificate.read`。
4. **持久化与 RLS**：新增 [CertificateCredentialConfiguration.cs](../../../../src/modules/Identity/CloudVNA.Modules.Identity.Infrastructure/Persistence/Configurations/CertificateCredentialConfiguration.cs)、[EfCertificateCredentialStore.cs](../../../../src/infrastructure/CloudVNA.Infrastructure/Identity/EfCertificateCredentialStore.cs) 与迁移 [20270102082435_AddCertificateCredentials.cs](../../../../src/infrastructure/CloudVNA.Infrastructure/Migrations/20270102082435_AddCertificateCredentials.cs)：`identity.certificate_credential` 含指纹/序列号租户内唯一索引、状态/指纹/有效期 CHECK、Gateway 与自替代复合外键、schema USAGE 授权与 RLS ENABLE+FORCE。

## 2. 测试与验证结果

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁文件恢复 | `dotnet restore CloudVNA.sln --locked-mode` → [t06-s02-restore.log](test-results/t06-s02-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t06-s02-build.log](test-results/t06-s02-build.log) | Pass（`BUILD_EXIT=0`，0 Warning / 0 Error） |
| 代码格式 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t06-s02-format.log](test-results/t06-s02-format.log) | Pass（`FORMAT_EXIT=0`） |
| S02 聚焦单元测试 | `--filter "Requirement=CVNA-M2-T06-S02"` → [t06-s02-unit-focused.log](test-results/t06-s02-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `CloudVNA.UnitTests` → [t06-s02-unit-full.log](test-results/t06-s02-unit-full.log) | Pass（286/286） |
| 架构测试 | `CloudVNA.ArchitectureTests` → [t06-s02-architecture.log](test-results/t06-s02-architecture.log) | Pass（52/52） |
| RLS 集成回归 | `scripts/postgres/run-rls-primitive-tests.sh` → [t06-s02-rls.log](test-results/t06-s02-rls.log) | Pass（57/57，含 certificate_credential RLS/FK/无敏感列验证） |
| S3 契约回归 | `scripts/storage/run-s3-provider-contract-tests.sh` → [t06-s02-s3-contract.log](test-results/t06-s02-s3-contract.log) | Pass（40/40） |
| X0 回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t06-s02-x0-regression.log](test-results/t06-s02-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`） |
| 治理检查 | `python3 scripts/ci/check-governance-config.py` → [t06-s02-governance.log](test-results/t06-s02-governance.log) | Pass（`result: PASS`） |

首跑记录：修复 CA 签名 API 用法后聚焦测试与门禁回归全绿；真实 PG 输出 `T06_CREDENTIAL_RLS=PASS rls_forced_tables=1 policies=1 fk_constraints=2 private_key_columns=0 cross_tenant_writes_denied=1`。

## 3. 用例与断言证据

- **签发与入库**（`Machine_ca_signs_csr_creates_pending_credential_without_storing_private_key`，`Requirement=CVNA-M2-T06-S02`）：Doctor 签发抛 `CertificateAuthorizationException`；不存在 Gateway 抛 `KeyNotFoundException`；弱 CSR 抛 `CsrValidationException`；合法签发返回 `PendingActivation` 凭证，`IsUsable(now)=false`；DER 指纹等于 `SHA256(CertificateDer)`；链含 1 张根证书且 `HasPrivateKey=false`；leaf `HasPrivateKey=false` 且序列号一致；按指纹/租户查询正确，跨租户查询 null；`GetAsync` 授权正确。
- **无私钥落库/服务端**：反射断言 `TestMachineCertificateAuthority` 无公开 `PrivateKey` 属性、`CertificateCredential` 无 `PrivateKey` 属性；证书 DER Base64 不含 `PRIVATE KEY`；真实 PG 查询 `identity.certificate_credential` 列名无 `private/secret/key_pem`，表 RLS 强制、2 个外键存在、无上下文 0 行、跨租户写入 42501。

## 4. 结论与后续

- `CVNA-M2-T06-S02` 完成判据满足：凭证模型与存储仅含公开证书/指纹，CA 私钥仅在内存且不进入服务端存储/日志；真实 PG RLS 与约束验证通过。
- 证据边界：本地内存测试 CA 为本地等价实现，不代表生产 HSM/KMS/离线 CA；外部 Gateway 实际签发联调待 `XGW-003`/`XGW-004`。
- 下一子任务：`CVNA-M2-T06-S03`（PendingActivation→Active 状态机与审计）。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `src/modules/Identity/CloudVNA.Modules.Identity.Domain/CertificateCredential.cs` | 155 | `106524834d4c49bc84bb80c90987ece7a99835632f619e87fbc726a6cfefd292` |
| `src/modules/Identity/CloudVNA.Modules.Identity.Application/Pki/TestMachineCertificateAuthority.cs` | 243 | `948ed9132d9cf5b52d584317b535dfb244286f594c19ea6b9ae4cc06b4179e13` |
| `src/modules/Identity/CloudVNA.Modules.Identity.Application/Pki/CertificateAuthorityService.cs` | 169 | `50c2e6d25284bb6c09190e557df652f823c15057cc260f6c8c633493f39b2df5` |
| `src/modules/Identity/CloudVNA.Modules.Identity.Infrastructure/Persistence/Configurations/CertificateCredentialConfiguration.cs` | 56 | `f56b3ca1de6e9a05aa494b3716f1023e5b668417a5bc01d2eb070a28e1209381` |
| `src/infrastructure/CloudVNA.Infrastructure/Identity/EfCertificateCredentialStore.cs` | 108 | `4af5626dc2d00df07dead71908f9c663b0adad00711d80deac21828c884ac03b` |
| `src/infrastructure/CloudVNA.Infrastructure/Migrations/20270102082435_AddCertificateCredentials.cs` | 96 | `3f9cf42c6b97d8cc46c71f0d9f2b5b57d8e99495271db4f0cc95b15ac72369f0` |
| `tests/unit/CloudVNA.UnitTests/PkiCertificateTests.cs` | 239 | `3d70decde727a6f79012bbf183b9137a83ac57f944bdadb2099a47d019b088e6` |
| `tests/integration/CloudVNA.RlsPrimitiveTests/CertificateCredentialRlsTests.cs` | 106 | `cf1c0fda2a6a85b252c1cf55e4435a43fd3dcff5ba6474ce74c2f2e8ecc562a1` |
| `docs/verification/artifacts/m2/test-results/t06-s02-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m2/test-results/t06-s02-build.log` | 74 | `3ed5d49e9058a98ae77ff2f4c6932dd3171fb3d34736f8e4a8ec5b2b6953fdb0` |
| `docs/verification/artifacts/m2/test-results/t06-s02-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m2/test-results/t06-s02-unit-focused.log` | 5 | `63d765d5aa5588407c975289eb9ba34e20819b30d84de1e57f9cd8fcbf6ee885` |
| `docs/verification/artifacts/m2/test-results/t06-s02-unit-full.log` | 5 | `9019df075006ded1c8c646f4347783d48c9f6ac2bc7c7be1bdca916827657922` |
| `docs/verification/artifacts/m2/test-results/t06-s02-architecture.log` | 5 | `0d2ce96f56368bd006a4514b7c4d0cb62656562c63aed49c60b6f77b1ec04c91` |
| `docs/verification/artifacts/m2/test-results/t06-s02-rls.log` | 26 | `781b18662449b6c5b22b5c2fd1adea6699b635b60a53e202feb824a11aebf5a9` |
| `docs/verification/artifacts/m2/test-results/t06-s02-s3-contract.log` | 27 | `a521b00d54b03415a672f3730081f5439cf204c8835e458c1dd87eb94543e12d` |
| `docs/verification/artifacts/m2/test-results/t06-s02-x0-regression.log` | 32 | `2d1e7708f1b0ea467f0dfcd8fc6fc9163e8ecd703a4b5278b797cd026f591ed8` |
| `docs/verification/artifacts/m2/test-results/t06-s02-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

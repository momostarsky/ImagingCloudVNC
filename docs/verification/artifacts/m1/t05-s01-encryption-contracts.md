# CVNA-M1-T05-S01 加密接口契约与 Profile 密钥引用解析证据

- 日期：2027-01-01
- 分支：`feat/m1-t05-s01-encryption-contracts`
- 任务定义：[08_里程碑子任务分解与依赖关系.md](../../../dev/08_里程碑子任务分解与依赖关系.md) `CVNA-M1-T05-S01`（加密接口与密钥解析：定义 KMS/SSE-KMS 与信封加密接口及 Profile 密钥引用解析；判据：接口契约评审通过、未配置密钥时 fail-closed）
- 关联用例：`TC-STO-004`（信封加密、AAD 绑定与篡改检测契约）、`TC-STO-012`（KMS 引用与密钥版本审计元数据契约）
- 依赖：`CVNA-M1-T02-S04`（S3 Provider 抽象契约验证，已完成）；父任务 `CVNA-M1-T05` 的 `S02`–`S04` 仍为 `未开始`

## 1. 范围与契约设计（接口契约评审记录）

1. **单一职责边界**：本子任务只冻结加密端口契约与 Profile 密钥引用解析，不实现 AWS KMS/SSE-KMS 调用（`S02`）、不实现 AES-256-GCM 流式信封加解密（`S03`）、不产出端到端加密验证证据（`S04`）。生产代码仅位于 `CloudVNA.Modules.Storage.Application/Encryption/`，未新增第三方依赖、未修改 `Infrastructure` 与数据库迁移。
2. **KMS / SSE-KMS 接口**（[IKmsProvider.cs](../../../../src/modules/Storage/CloudVNA.Modules.Storage.Application/Encryption/IKmsProvider.cs)）：
   - `IKmsProvider.DescribeKeyAsync` 解析 KMS key/alias 并返回 `KmsKeyDescriptor(KeyId, KeyVersion)`，用于 SSE-KMS 密钥可用性/版本审计；
   - `IKmsProvider.GenerateDataKeyAsync` / `DecryptDataKeyAsync` 定义信封数据密钥的生成与解封，所有调用显式携带 `ObjectEncryptionAad` 并映射为 KMS EncryptionContext；
   - `KmsDataKey` 仅持有 32 字节明文 DEK 与 `KmsDataKeyEnvelope(KeyId, KeyVersion, WrappedKey)`；`Dispose` 用 `CryptographicOperations.ZeroMemory` 清零明文，`ToString` 固定输出 `REDACTED`；`WrappedKey` 只接受规范 Base64。
3. **信封加密接口**（[IObjectEnvelopeEncryptor.cs](../../../../src/modules/Storage/CloudVNA.Modules.Storage.Application/Encryption/IObjectEnvelopeEncryptor.cs)）：
   - `EncryptAsync` / `DecryptAsync` 以 `ObjectEncryptionAad` 为 AAD，返回/消费 `EnvelopeEncryptionMetadata(KeyId, AlgorithmVersion, Nonce, Tag)`；
   - 与领域模型对齐：仅 `AES-256-GCM:v1`，Nonce 必须为 12 字节规范 Base64、Tag 必须为 16 字节规范 Base64，`KeyId` 不超过 `StorageObject.EncryptionKeyIdMaxLength`；
   - 契约要求实现先完成完整 AEAD 认证再输出明文，认证失败抛出 `StorageEncryptionIntegrityException` 且明文流写入 0 字节（供 `S03` 实现与验证）。
4. **AAD 绑定**（[ObjectEncryptionAad.cs](../../../../src/modules/Storage/CloudVNA.Modules.Storage.Application/Encryption/ObjectEncryptionAad.cs)）：绑定 `tenantId`、`storageProfileId`、`objectId`，任一为空 GUID 即拒绝；规范字节为 UTF-8 `{tenantId:D}/{storageProfileId:D}/{objectId:D}`，KMS EncryptionContext 使用同源 `tenantId`/`storageProfileId`/`objectId` 三项，确保跨租户、跨 Profile、跨对象搬运密文时 AAD 不一致。
5. **Profile 密钥引用解析与 fail-closed 矩阵**（[StorageEncryptionContracts.cs](../../../../src/modules/Storage/CloudVNA.Modules.Storage.Application/Encryption/StorageEncryptionContracts.cs)）：

| 输入场景 | 解析结果/行为 | 错误码（`StorageEncryptionConfigurationException`） |
|---|---|---|
| `SseKms` + KMS key ARN / KMS alias ARN / `alias/<name>` | `AwsKmsKey` 或 `AwsKmsAlias`，`IsKmsBacked=true` | — |
| `EnvelopeAesGcm` + KMS 引用或 `local-kek://<name>` | `AwsKmsKey`/`AwsKmsAlias`/`LocalKek` | — |
| 任一模式 + 空/缺失/纯空白密钥引用 | 拒绝，不回退明文 | `STORAGE_ENCRYPTION_KEY_NOT_CONFIGURED` |
| 未定义加密模式（枚举越界） | 拒绝进入加密路径 | `STORAGE_ENCRYPTION_MODE_INVALID` |
| 明文密钥、Base64 密钥、裸 UUID、非法 ARN、含空白/控制字符、超长引用 | 拒绝 | `STORAGE_ENCRYPTION_KEY_INVALID` |
| `SseKms` + `local-kek://` 引用 | 拒绝（构造器同样禁止绕过） | `STORAGE_ENCRYPTION_KEY_MODE_MISMATCH` |

6. **契约中性约束**：`Storage.Application` 不引用 `AWSSDK*` 程序集；`StorageEncryptionKeyReference` 不暴露任何 `Secret`/`Plaintext` 属性或 `byte[]` 密钥材料字段；注册与解析结果只保存 KMS/KEK 引用与密钥版本，不保存明文密钥。

## 2. 测试与验证结果

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁文件恢复 | `dotnet restore CloudVNA.sln --locked-mode` → [t05-s01-restore.log](test-results/t05-s01-restore.log) | Pass（`All projects are up-to-date for restore.`） |
| Release 构建（warnings-as-errors） | `dotnet build CloudVNA.sln -c Release --no-restore` → [t05-s01-build.log](test-results/t05-s01-build.log) | Pass（0 Warning / 0 Error） |
| 代码格式 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t05-s01-static-checks.log](test-results/t05-s01-static-checks.log) | Pass（`FORMAT_VERIFY_NO_CHANGES= True`） |
| S01 聚焦单元测试 | `dotnet test ... --filter "Requirement=CVNA-M1-T05-S01"` → [t05-s01-unit-focused.log](test-results/t05-s01-unit-focused.log) | Pass（39/39，15 个测试方法覆盖密钥解析、fail-closed 矩阵、AAD、元数据、DEK 清零与契约面） |
| 全量单元测试 | `CloudVNA.UnitTests` → [t05-s01-unit.log](test-results/t05-s01-unit.log) | Pass（213/213，较 S03 新增 39 项） |
| 架构测试 | `CloudVNA.ArchitectureTests` → [t05-s01-architecture.log](test-results/t05-s01-architecture.log) | Pass（52/52） |
| RLS 集成回归 | `scripts/postgres/run-rls-primitive-tests.sh` → [t05-s01-rls-regression.log](test-results/t05-s01-rls-regression.log) | Pass（45/45） |
| S3 Provider 契约（MinIO） | `scripts/storage/run-s3-provider-contract-tests.sh` → [t05-s01-s3-contract.log](test-results/t05-s01-s3-contract.log) | Pass（30/30） |
| X0 门禁评审回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t05-s01-x0-regression.log](test-results/t05-s01-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`，`SRC_DIFF_STAT: 0 lines`） |
| 治理配置检查 | `python3 scripts/ci/check-governance-config.py` → [t05-s01-static-checks.log](test-results/t05-s01-static-checks.log) | Pass（`result: PASS`，`findings: []`） |
| 静态校验 | 接口语义/断言/生产行数/测试计数/04-05-09 同步/格式/治理/git diff → [t05-s01-static-checks.log](test-results/t05-s01-static-checks.log) | Pass（`T05_S01_STATIC_CHECKS_PASS= True`，`T05_S01_FAILED_CHECKS= 0`） |

## 3. 用例与断言证据

- **密钥引用解析（覆盖功能 4 项 + fail-closed 4 项）**：`Resolve_parses_kms_reference_for_sse_kms_profile`（3 组：KMS key ARN、KMS alias ARN、`alias/<name>`）、`Resolve_parses_envelope_profile_with_kms_or_local_kek_reference`（3 组：local-kek、KMS key ARN、alias）、`Parse_fails_closed_when_key_reference_is_not_configured`（6 组空/缺失输入均得到 `STORAGE_ENCRYPTION_KEY_NOT_CONFIGURED`）、`Parse_fails_closed_when_encryption_mode_is_undefined`（3 组均得到 `STORAGE_ENCRYPTION_MODE_INVALID`）、`Parse_rejects_non_reference_or_malformed_inputs_fail_closed`（14 组明文/畸形输入 × 2 模式均得到 `STORAGE_ENCRYPTION_KEY_INVALID`）、`Parse_rejects_plaintext_like_base64_or_overlong_references_fail_closed`（Base64 密钥、越界 alias、超长引用均拒绝）、`Sse_kms_with_local_kek_fails_closed_at_resolver_and_reference_constructor`（`STORAGE_ENCRYPTION_KEY_MODE_MISMATCH`，且无法绕过解析器直接构造）、`Key_reference_constructor_rejects_undefined_kind_or_invalid_key_id`。
- **AAD 绑定（TC-STO-004 契约）**：`Aad_canonical_binding_is_deterministic_and_distinct_per_object_or_tenant_or_profile` 断言规范字符串与 UTF-8 字节逐字节一致、`tenantId`/`storageProfileId`/`objectId` 任一变化产生不同 AAD、KMS EncryptionContext 精确为 3 个字段；`Aad_rejects_empty_tenant_profile_or_object_ids` 断言空 GUID 拒绝。
- **信封元数据（TC-STO-004/012 契约）**：`Envelope_metadata_enforces_aes_256_gcm_v1_fields_and_canonical_base64` 断言仅接受 `AES-256-GCM:v1`、12 字节 Nonce 与 16 字节 Tag 规范 Base64，错误算法版本/长度/非规范编码/超长 KeyId 均拒绝。
- **数据密钥材料（TC-STO-012 契约）**：`Kms_data_key_zeroizes_plaintext_on_dispose_and_redacts_to_string` 断言 32 字节明文 DEK 在 `Dispose` 后底层数组全 0、重复 `Dispose` 安全、释放后读取抛出 `ObjectDisposedException`、`ToString` 仅含 `REDACTED` 且不泄露明文；`Kms_data_key_and_envelope_reject_invalid_values` 断言封装密文必须为无空白规范 Base64、明文 DEK 长度必须为 32 字节、KeyVersion 非法字符拒绝并在空白时归一为 `null`。
- **契约边界**：`Encryption_contract_surface_is_provider_neutral_and_has_no_secret_material_properties` 断言两个端口为接口且方法集合正确、`Storage.Application` 未引用 `AWSSDK*`、密钥引用不暴露 `Secret`/`Plaintext`/`byte[]` 属性。

## 4. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `src/modules/Storage/CloudVNA.Modules.Storage.Application/Encryption/StorageEncryptionContracts.cs` | 109 | `36c04bbde9dc639719b82169c147b436207a93ba13b54ac4a70b8253c1b3ecd9` |
| `src/modules/Storage/CloudVNA.Modules.Storage.Application/Encryption/ObjectEncryptionAad.cs` | 50 | `ff95963b020de321428198f9bdc4b94f7cc79f14bba367d3e38b930bbb4a4d3d` |
| `src/modules/Storage/CloudVNA.Modules.Storage.Application/Encryption/IKmsProvider.cs` | 89 | `d274f2cead089350af7e9c698b8f262f38ad616c98652302510224c0b23e4b03` |
| `src/modules/Storage/CloudVNA.Modules.Storage.Application/Encryption/IObjectEnvelopeEncryptor.cs` | 52 | `6b7abdfc647bd6c84672e584193a2cde98c7984cc5e532bf28d48068f15c044d` |
| `tests/unit/CloudVNA.UnitTests/StorageEncryptionContractTests.cs` | 311 | `9906b6ccd3b2f7eee109a51048a91235f456a636d0640fc3716fd54eb005ac83` |
| `docs/verification/artifacts/m1/test-results/t05-s01-restore.log` | 2 | `40d104602671164ab3958225da3e1c8cabd55f0251d6df6bc911d9d5a24f44ce` |
| `docs/verification/artifacts/m1/test-results/t05-s01-build.log` | 73 | `0f66167edad501e333f4208855ecdffb7dcbbea23f85f89c62616a11deedaa87` |
| `docs/verification/artifacts/m1/test-results/t05-s01-unit-focused.log` | 51 | `25b5dd872712b9c656c5dbc553006df8f2bd49704c2718a1b0de2e81f528cc37` |
| `docs/verification/artifacts/m1/test-results/t05-s01-unit.log` | 225 | `ac8185def60a29aaba40159b447cfcfc59143bdf05842c6c301797686dd816f2` |
| `docs/verification/artifacts/m1/test-results/t05-s01-architecture.log` | 64 | `78964e2405a2872a6517ea92dc29877517753da4a2fb62879e30139c911aa5c4` |
| `docs/verification/artifacts/m1/test-results/t05-s01-rls-regression.log` | 70 | `2011ef63b352a22662a851c6931b17e3ad28fdc1205dd4dd090b82c3e5462991` |
| `docs/verification/artifacts/m1/test-results/t05-s01-s3-contract.log` | 55 | `5bd81743719943d889131ab75d634abb377c2f051bc294e943bfe588b5ebb2ab` |
| `docs/verification/artifacts/m1/test-results/t05-s01-x0-regression.log` | 31 | `50ab7f7bc066ab8a945cba6104324f47b430567f80f582a52d02b2b862c4c67e` |
| `docs/verification/artifacts/m1/test-results/t05-s01-static-checks.log` | 27 | `75f47ab12e0a236769c63a3eb7ec4bc271e6c6d6e66af26d1ee20a9d00f7d48b` |

## 5. 结论与后续

- `CVNA-M1-T05-S01` 完成判据已满足：KMS/SSE-KMS 与信封加密端口契约已冻结并经单元测试校验接口面；Profile 密钥引用解析对缺失、非法、模式不兼容输入一律 fail-closed，且明文密钥无法进入引用类型；AAD 与元数据契约可按 ID 追溯。
- 父任务 `CVNA-M1-T05` 剩余 `S02`（SSE-KMS 实现）、`S03`（信封实现与 AAD 绑定）、`S04`（端到端证据）均未开始；按全量 AND roll-up 父任务仍为 `0%`（`进行中`），`X1` 未启动（子任务 `Done` 不触发里程碑准出）。
- 下一子任务：`CVNA-M1-T05-S02`（SSE-KMS 实现与 KMS 权限错误映射）。

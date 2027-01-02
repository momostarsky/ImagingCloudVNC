# CVNA-M1-T05-S03 信封加密与 AAD 绑定证据

- 日期：2027-01-01
- 分支：`feat/m1-t05-s01-encryption-contracts`
- 任务定义：[08_里程碑子任务分解与依赖关系.md](../../../dev/08_里程碑子任务分解与依赖关系.md) `CVNA-M1-T05-S03`（信封加密与 AAD 绑定：实现本地数据密钥加密、KMS 封装及对象/租户 AAD 绑定；判据：跨对象搬运/篡改密文解密失败率 100%）
- 关联用例：`TC-STO-004`（信封加密、AAD 绑定与篡改检测契约）——本子任务完成应用层信封实现与篡改/搬运负向验证；`S04` 的端到端加密验证与“无明文密钥落库或日志”综合证据仍待执行
- 依赖：`CVNA-M1-T05-S01`（加密契约与密钥引用解析）、`CVNA-M1-T05-S02`（SSE-KMS 路径）均已完成；父任务 `CVNA-M1-T05` 仅剩 `S04` 未开始

## 1. 实现范围与设计

实现文件：[AesGcmObjectEnvelopeEncryptor.cs](../../../../src/modules/Storage/CloudVNA.Modules.Storage.Application/Encryption/AesGcmObjectEnvelopeEncryptor.cs)（`IObjectEnvelopeEncryptor` 实现，248 行）。

1. **本地数据密钥加密（AES-256-GCM）**：
   - 每个对象由 `IKmsProvider.GenerateDataKeyAsync` 生成随机 256 位 DEK 与随机 12 字节 Nonce；使用 `AesGcm`（16 字节认证标签）加密明文流。
   - 每次加密使用独立随机 Nonce；相同明文两次加密产生不同 Nonce、Tag 与密文。
   - `EnvelopeEncryptionMetadata` 返回 `KeyId / AlgorithmVersion(AES-256-GCM:v1) / Nonce / Tag`，与 `StorageObject` 已有加密字段一一对应，无需扩张领域模型或数据库列。
2. **KMS 封装与信封格式**：
   - DEK 由 `IKmsProvider` 基于 `StorageEncryptionKeyReference` 与 `ObjectEncryptionAad` 封装（KMS EncryptionContext 绑定租户/Profile/对象），返回 `KmsDataKey` 与 `KmsDataKeyEnvelope`。
   - 封装后的数据密钥与密钥版本写入密文头部随密文持久化：`MAGIC "CVNAENV1"`（8 字节）+ 长度前缀的 `keyId`、`keyVersion`、`wrappedKey`（UTF-8，严格解码，字段长度上限受控）；剩余字节为 AES-GCM 密文。头部不包含明文 DEK 或任何凭据。
   - 加密前校验 KMS 返回的 `Envelope.KeyId` 必须与 Profile 密钥引用一致，否则以 `StorageEncryptionIntegrityException` 拒绝且不写出任何密文字节。
   - 解密时严格校验：元数据 `KeyId == Profile 引用`、信封头 `KeyId == 元数据 KeyId`、信封头魔数/长度/UTF-8/KMS 信封字段合法性；任一失败 fail-closed。
3. **对象/租户 AAD 绑定**：
   - 使用 S01 冻结的 `ObjectEncryptionAad.ToCanonicalBytes()` 作为 AES-GCM AAD，并将 `ObjectEncryptionAad` 透传给 `IKmsProvider` 作为 KMS 封装/解封上下文，形成 KMS 层与 AEAD 层双重绑定。
   - 跨对象（不同 `objectId`）、跨租户（不同 `tenantId`）、跨 Profile（不同 `storageProfileId`）读取均在 KMS 解封或 AES-GCM 认证阶段失败；测试同时覆盖“KMS 忽略 AAD 上下文”的宽松实现，证明纯 AES-GCM AAD 层亦能独立拒绝搬运。
4. **fail-closed 与密钥清零**：
   - 解密必须先完成全部认证后才向明文流写出数据；认证/解析/解封失败时明文流写入 0 字节。
   - 仅接受 `StorageEncryptionMode.EnvelopeAesGcm` 密钥引用；`SseKms` 模式在调用 KMS 前以 `STORAGE_ENCRYPTION_KEY_MODE_MISMATCH` 拒绝。
   - 加密后 `KmsDataKey.Dispose()` 清零 DEK 并清零明文/密文缓冲区；解密后清零 KMS 返回的 DEK 与明文缓冲区；KMS 返回非法长度密钥时先清零再拒绝。
   - 异常仅包含场景描述，不包含 DEK、封装密钥或凭据；错误分类沿用 S01 的 `StorageEncryptionIntegrityException` / `StorageEncryptionConfigurationException`。
5. **测试 KMS 等价实现**：测试内使用运行期随机 32 字节 KEK 的 `AadBoundLocalKmsProvider`（AES-256-GCM 封装 DEK，默认以 KMS EncryptionContext 作为 AAD；可切换为忽略 AAD 以单独验证 AEAD 绑定，并可注入错配 KeyId、非法密钥长度与异常），不写入任何明文密钥到磁盘或日志。

## 2. 测试与验证结果

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁文件恢复 | `dotnet restore CloudVNA.sln --locked-mode` → [t05-s03-restore.log](test-results/t05-s03-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建（warnings-as-errors） | `dotnet build CloudVNA.sln -c Release --no-restore` → [t05-s03-build.log](test-results/t05-s03-build.log) | Pass（`BUILD_EXIT=0`，0 Warning / 0 Error） |
| 代码格式 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t05-s03-format.log](test-results/t05-s03-format.log) | Pass（`FORMAT_EXIT=0`） |
| S03 聚焦单元测试 | `dotnet test ... --filter "Requirement=CVNA-M1-T05-S03"` → [t05-s03-unit-focused.log](test-results/t05-s03-unit-focused.log) | Pass（17/17，12 个测试方法：10 Fact + 2 Theory 展开 7 组） |
| 全量单元测试 | `CloudVNA.UnitTests` → [t05-s03-unit.log](test-results/t05-s03-unit.log) | Pass（245/245，较 S02 新增 17 项） |
| 架构测试 | `CloudVNA.ArchitectureTests` → [t05-s03-architecture.log](test-results/t05-s03-architecture.log) | Pass（52/52） |
| RLS 集成回归 | `scripts/postgres/run-rls-primitive-tests.sh` → [t05-s03-rls-regression.log](test-results/t05-s03-rls-regression.log) | Pass（45/45） |
| S3 Provider 契约回归 | `scripts/storage/run-s3-provider-contract-tests.sh` → [t05-s03-s3-contract.log](test-results/t05-s03-s3-contract.log) | Pass（39/39） |
| X0 门禁评审回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t05-s03-x0-regression.log](test-results/t05-s03-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`，`SRC_DIFF_STAT: 0 lines`） |
| 治理配置检查 | `python3 scripts/ci/check-governance-config.py` → [t05-s03-governance.log](test-results/t05-s03-governance.log) | Pass（`result: PASS`，`findings: []`） |
| 静态校验 | 源码/断言/行数/17-245-52-45-39-12-0/文档同步/日志覆盖/哈希/格式/治理/git diff → [t05-s03-static-checks.log](test-results/t05-s03-static-checks.log) | Pass（`T05_S03_STATIC_CHECKS_PASS= True`，`T05_S03_FAILED_CHECKS= 0`） |

首跑记录：S03 聚焦单元测试首次执行为 17/17 通过（`UNIT_FOCUSED_EXIT=0`），无失败重试；后续全量门禁回归均在首次执行通过。

## 3. 用例与断言证据

测试文件：[AesGcmObjectEnvelopeEncryptorTests.cs](../../../../tests/unit/CloudVNA.UnitTests/AesGcmObjectEnvelopeEncryptorTests.cs)（`Requirement=CVNA-M1-T05-S03`，17 个执行用例）。

- **往返与元数据绑定**（`Encrypt_decrypt_roundtrip_binds_aad_and_kms_context_and_zeroizes_data_keys`）：
  - 断言密文长度大于明文、密文中不含明文 marker、不含生成的明文 DEK 字节，元数据字符串不含 DEK 的 Base64；KMS 收到与目标对象一致的 AAD；加密后 `KmsDataKey` 对应 DEK 缓冲区全零。
  - 断言 `EnvelopeEncryptionMetadata` 可被 `StorageObject.Create(..., EnvelopeAesGcm, KeyId, AlgVersion, Nonce, Tag, ...)` 接受并逐字段一致；解密得到与原文完全相同的字节，解密后 KMS 返回的 DEK 缓冲区清零，头部信封与 KMS 生成信封逐字段一致（`WrappedKey / KeyId / KeyVersion` 经序列化往返无损）。
- **密钥引用类型**（`Envelope_roundtrips_for_all_supported_key_reference_kinds`，3 组 InlineData）：KMS Key ARN、KMS Alias、`local-kek://` 三种 Envelope 引用均完成加解密往返，`KeyVersion` 经密文头部往返保持 `v1`。
- **随机性与载荷边界**（`Encrypt_generates_unique_nonce_and_ciphertext_and_roundtrips_empty_and_binary_payloads`）：空明文、2 KiB 任意二进制、含 marker ASCII 三种载荷均往返成功；相同明文两次加密 Nonce/Tag/密文互不相同。
- **跨对象/租户/Profile 搬运（6/6 拒绝，失败率 100%）**：
  - `Cross_object_tenant_profile_move_is_rejected_100_percent_by_bound_kms_context`：默认绑定 AAD 的 KMS 下，`objectId`/`tenantId`/`storageProfileId` 任一变化均抛出 `StorageEncryptionIntegrityException`，明文流长度 0，拒绝数 3/3。
  - `Cross_object_tenant_profile_move_is_rejected_100_percent_by_aes_gcm_even_if_kms_ignores_context`：使用忽略 AAD 的宽松 KMS 实现，仍由 AES-GCM AAD 层拒绝 3/3，证明双重绑定独立生效。
- **篡改/截断矩阵（11/11 拒绝，失败率 100%）**（`Tampered_ciphertext_metadata_or_header_fails_closed_100_percent_with_zero_plaintext`）：
  - 密文尾字节翻转、密文首字节翻转、密文截断、密文末尾追加、信封魔数破坏、信封长度字段破坏、信封 `keyId` 篡改、封装数据密钥 Base64 字符篡改、元数据 Tag 篡改、元数据 Nonce 篡改、元数据 KeyId 篡改，全部抛出 `StorageEncryptionIntegrityException` 且明文输出 0 字节，拒绝数 11/11。
- **密钥引用与错误模式**（`Decrypt_rejects_wrong_key_reference_mode_or_key_id_before_kms_and_fails_closed`、`Encrypt_rejects_sse_kms_reference_before_kms_call`）：`SseKms` 模式以 `STORAGE_ENCRYPTION_KEY_MODE_MISMATCH` 拒绝且 Provider 调用 0 次；解密时 Profile 密钥引用与元数据不一致在调用 KMS 前拒绝且 Provider 调用 0 次；加密侧模式错误不输出密文。
- **KMS 异常与密钥长度**（`Decrypt_rejects_invalid_kms_returned_key_length_and_zeroizes_key_buffer` 4 组、`Decrypt_propagates_non_cryptographic_kms_failure_without_writing_plaintext`、`Encrypt_fails_closed_when_kms_returns_mismatched_key_id_without_writing_ciphertext`）：KMS 返回 0/16/31/33 字节均拒绝、缓冲区清零；非密码学 KMS 异常（`IOException`）透传且明文流 0 字节；KMS 返回错配 KeyId 时加密拒绝且密文流 0 字节、DEK 清零。
- **参数与流能力守卫**（`Envelope_encryptor_guards_null_arguments_and_stream_capabilities`）：构造器与服务方法的 null 参数抛 `ArgumentNullException`；不可写密文/明文流抛 `ArgumentException`。
- **判据满足**：跨对象搬运、AAD 字段篡改、密文/元数据/信封篡改全部 100% 拒绝且不写出明文（`rejected == attempts`，输出流长度 0），满足 `CVNA-M1-T05-S03`“跨对象搬运/篡改密文解密失败率 100%”。

## 4. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `src/modules/Storage/CloudVNA.Modules.Storage.Application/Encryption/AesGcmObjectEnvelopeEncryptor.cs` | 248 | `ca480e397af89f92995a91b588d3188da0a54bd941052fe9528a60e2a560e5c4` |
| `tests/unit/CloudVNA.UnitTests/AesGcmObjectEnvelopeEncryptorTests.cs` | 547 | `60c4e9a6442c3aa2a534bef020b42e9a22f1663e52e3e11310a7d663505fccca` |
| `docs/verification/artifacts/m1/test-results/t05-s03-restore.log` | 4 | `7ec4a4425eff34bc6c456cd2f81eecc33d6071e4d95defd5ec3ca601a8bbf182` |
| `docs/verification/artifacts/m1/test-results/t05-s03-build.log` | 75 | `5b773d6f24c27aa22eb149c2fdc745171247c34534c46ed11aa88eecaf291b75` |
| `docs/verification/artifacts/m1/test-results/t05-s03-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m1/test-results/t05-s03-unit-focused.log` | 31 | `5f02ded4221221a7a35ad6a817766249b2056770c20b94c6ea55e7a3ea102ee5` |
| `docs/verification/artifacts/m1/test-results/t05-s03-unit.log` | 6 | `d0354ff01bf33488680074a450febbf30458122985bbe56f636aab78103cbd42` |
| `docs/verification/artifacts/m1/test-results/t05-s03-architecture.log` | 6 | `191119bfd31b0d57aa1b26b709ba09e0436d19fb4b876e246809754df631d6da` |
| `docs/verification/artifacts/m1/test-results/t05-s03-rls-regression.log` | 19 | `766f98a4361977caea0bec7b105570e5a5842eb39a867029939ebeae6c31d93f` |
| `docs/verification/artifacts/m1/test-results/t05-s03-s3-contract.log` | 20 | `32eae8e7d78c5944e6abfb9e4ce33d8eff38795020ccd873ddd4df7942e3d35e` |
| `docs/verification/artifacts/m1/test-results/t05-s03-x0-regression.log` | 33 | `ca3f81075b7465cb1a544454821270028f938fd7b3c7946c8a62fada095b7cf4` |
| `docs/verification/artifacts/m1/test-results/t05-s03-governance.log` | 14 | `1e64a73141d3bdf1b7013a6b162bfd3215d8fb02d5df3db361e95adb70f1e850` |
| `docs/verification/artifacts/m1/test-results/t05-s03-static-checks.log` | 31 | `e645216ad112b71dda50b85ce0fc1ca4bab88f82dbac024d5fcfe2e97f8c6808` |

- 生产代码变更规模：新增 `AesGcmObjectEnvelopeEncryptor.cs` **248 行**，未修改既有生产文件（`≤ 300` 行预算；S03 范围仅应用层实现）。

## 5. 结论与后续

- `CVNA-M1-T05-S03` 完成判据满足：AES-256-GCM 信封加密与 KMS 封装实现通过 17/17 聚焦测试、全量单元 245/245、架构 52/52、RLS 45/45、S3 契约 39/39、X0 12/0 回归，格式与治理检查均通过；跨对象/租户/Profile 搬运与 11 类篡改均 100% fail-closed 且不写出明文字节，KMS 返回密钥缓冲区在加密/解密/异常路径均清零。
- 证据边界：本子任务为应用层实现与确定性单元测试（测试 KMS 等价实现基于运行期随机 KEK，AAD 绑定与封装逻辑与真实 KMS 语义一致）；`S04` 仍需补充端到端加密负向/兼容测试以及“无明文密钥落库或日志”的综合证据；本地测试证据不代表真实 AWS KMS/S3 环境验收（按 `03` 口径留待后续环境门禁）。
- 父任务 `CVNA-M1-T05` 剩余 `S04` 未开始；按全量 AND roll-up 父任务仍为 `进行中`/`0%`，`X1` 未启动。下一子任务：`CVNA-M1-T05-S04`（加密验证与证据归档）。

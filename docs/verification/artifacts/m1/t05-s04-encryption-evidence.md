# CVNA-M1-T05-S04 加密验证与证据归档

- 父任务：`CVNA-M1-T05`（BYOS 加密：SSE-KMS + AES-256-GCM 信封与 AAD）
- 子任务：`CVNA-M1-T05-S04`（加密验证与证据：执行加密负向与兼容测试并归档）
- 完成判据：测试通过、无明文密钥落库或进日志
- 完成日期：`2027-01-02`
- 关联证据：[S01 加密契约](t05-s01-encryption-contracts.md)、[S02 SSE-KMS](t05-s02-sse-kms.md)、[S03 信封与 AAD](t05-s03-envelope-aad.md)

## 1. 任务定义与范围

依据 `08`：`CVNA-M1-T05-S04` 单一职责为“加密负向与兼容测试并归档”，验证判据为“测试通过、无明文密钥落库或进日志”。前置依赖 `CVNA-M1-T05-S03` 已完成；本子任务仅新增测试与证据，不改动生产代码（新增/修改生产代码 0 行），遵守 `08 §1.3` 规模预算。

范围边界：
- 负向：模式不匹配/未配置密钥/原始密钥材质写入配置或对象元数据/信封字段缺失/密文篡改/跨对象-租户-Profile 搬运均 fail-closed，失败输出 0 字节明文。
- 兼容：密钥版本轮换后旧密文仍可解密（信封头部保留 `keyVersion`）、同 Profile 双模式元数据契约互斥、MinIO 等价后端下 EnvelopeAesGcm 往返读取。
- 无明文密钥落库或进日志：固定测试 DEK 在密文、信封、`EnvelopeEncryptionMetadata`、`StorageObject`、JSON 持久化投影、异常字符串及 Console 输出中均不出现；KMS 返回的 DEK 缓冲区在正常/异常路径清零；生产加密代码不含 `Console.Write`/日志输出/明文密钥字段。

## 2. 实现与验证方法

- 单元测试 [EncryptionVerificationEvidenceTests.cs](../../../../tests/unit/CloudVNA.UnitTests/EncryptionVerificationEvidenceTests.cs)（`Requirement=CVNA-M1-T05-S04`，3 个用例）：
  1. 模式隔离与明文密钥拒绝：`local-kek://` 被 `SseKms` 拒绝（`STORAGE_ENCRYPTION_KEY_MODE_MISMATCH`）、空密钥拒绝（`STORAGE_ENCRYPTION_KEY_NOT_CONFIGURED`）、原始 Base64 密钥写入 `StorageProfile.EncryptionKeyRef` 与 `StorageObject.EncryptionKeyId` 均抛 `ArgumentException`；Envelope 缺 Nonce/Tag 或 SSE-KMS 携带信封字段均被数据模型拒绝。
  2. 无明文密钥落库/落日志：确定性测试 KMS 记录明文 DEK 快照；断言密文字节与持久化 JSON（`EnvelopeEncryptionMetadata` + `StorageObject`）不含明文 marker、DEK 原始字节、DEK Base64/Hex；`metadata.ToString()`、`StorageObject.ToString()`、`KmsDataKeyEnvelope.ToString()`、异常文本与 Console 捕获均不含 DEK；解密后 KMS 返回缓冲区与加密发放缓冲区全部清零。
  3. 版本轮换兼容与负向矩阵：`v1` 加密后轮换到 `v2` 再加密，旧密文在两版 KEK 下均可解密，密文/Nonce 不同而 `KeyId` 一致；`objectId`/`tenantId`/`storageProfileId` 三类不匹配 AAD 3/3 拒绝，密文尾字节翻转 1/1 拒绝，输出流长度均 0，异常文本不含 DEK。
- 契约测试 [EnvelopeEncryptionContractTests.cs](../../../../tests/integration/CloudVNA.S3ProviderContractTests/EnvelopeEncryptionContractTests.cs)（MinIO 等价 S3 后端，`Requirement=CVNA-M1-T05-S04`，1 个用例）：真实写入 EnvelopeAesGcm 密文对象，扫描 MinIO 数据目录确认不存在明文 marker，并写入明文正对照验证扫描器有效；经 `HeadAsync`/`GetAsync` 读回后解密一致；篡改密文与跨对象 AAD 搬运均 100% 拒绝且 0 字节明文，明文 DEK 不出现在落盘字节中。
- 生产代码静态约束：确认 S01–S03 加密生产源码无 `Console.Write`、无明文密钥字段、无密钥/凭据日志输出；`StorageProfile`/`StorageObject` 仅保存密钥引用与加密元数据（`KeyId`/`AlgorithmVersion`/`Nonce`/`Tag`）。

## 3. 验证记录

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁定还原 | `dotnet restore CloudVNA.sln --locked-mode` → [t05-s04-restore.log](test-results/t05-s04-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t05-s04-build.log](test-results/t05-s04-build.log) | Pass（0 Warning / 0 Error） |
| 格式检查 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t05-s04-format.log](test-results/t05-s04-format.log) | Pass（`FORMAT_EXIT=0`） |
| 聚焦单元测试 | `dotnet test ... --filter "Requirement=CVNA-M1-T05-S04"` → [t05-s04-unit-focused.log](test-results/t05-s04-unit-focused.log) | Pass（3/3） |
| 全量单元测试 | `dotnet test tests/unit/CloudVNA.UnitTests/...` → [t05-s04-unit-full.log](test-results/t05-s04-unit-full.log) | Pass（248/248） |
| 架构测试 | `dotnet test tests/architecture/CloudVNA.ArchitectureTests/...` → [t05-s04-architecture.log](test-results/t05-s04-architecture.log) | Pass（52/52） |
| RLS 原语回归 | `bash scripts/postgres/run-rls-primitive-tests.sh` → [t05-s04-rls.log](test-results/t05-s04-rls.log) | Pass（45/45） |
| S3 契约测试（含 S04） | `bash scripts/storage/run-s3-provider-contract-tests.sh` → [t05-s04-s3-contract.log](test-results/t05-s04-s3-contract.log) | Pass（40/40，`S3_EXIT=0`） |
| X0 门禁回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t05-s04-x0-regression.log](test-results/t05-s04-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`，`SRC_DIFF_STAT: 0 lines`） |
| 治理配置检查 | `python3 scripts/ci/check-governance-config.py` → [t05-s04-governance.log](test-results/t05-s04-governance.log) | Pass（`result: PASS`，`findings: []`） |
| 静态校验 | 源码/测试/日志/文档同步/哈希/格式/治理/git diff → [t05-s04-static-checks.log](test-results/t05-s04-static-checks.log) | Pass（`T05_S04_STATIC_CHECKS_PASS= True`，`T05_S04_FAILED_CHECKS= 0`） |

首跑失败记录（真实保留）：
- S04 聚焦单元测试首次执行即 3/3 通过，无失败重试。
- S3 契约集成测试首跑失败（[t05-s04-s3-contract-first-run-fail.log](test-results/t05-s04-s3-contract-first-run-fail.log)）：新测试创建 Profile 时误用占位桶名与公网端点而非 `S3ContractFixture.Endpoint/Bucket`，`HeadAsync` 阶段返回 404/无对象；修复为使用夹具端点与桶名。
- S3 契约集成测试第二跑失败（[t05-s04-s3-contract-run2-fail.log](test-results/t05-s04-s3-contract-run2-fail.log)）：断言 `storedCiphertext.AsSpan().IndexOf(dek)` 误写期望值 `0`，实际无明文 DEK 返回 `-1`；修正断言为 `-1` 后第三跑 40/40 通过。两次失败日志均保留，证明“密文不含明文 DEK”断言真实生效。

## 4. 断言与判据证据

- 聚焦单元 3 用例断言输出：
  - `T05S04_MODE_ISOLATION=PASS ... sse_local_kek_mismatch=true ... envelope_fields_enforced=true`
  - `T05S04_PLAINTEXT_KEY_LEAK=PASS ... metadata_only_refs=true logs_checked=true`
  - `T05S04_KEY_ROTATION_COMPAT=PASS ... old_ciphertext_readable_after_rotation=true cross_object_rejected=3/3 tampered_rejected=true plaintext_bytes_on_failure=0`
- 集成契约输出：`T05S04_ENVELOPE_MINIO_COMPAT=PASS ... raw_plain_marker_found=false control_detect=true cross_object_rejected=true tampered_rejected=true plaintext_on_failure=0`。
- 结论：加密负向（模式、缺字段、篡改、跨对象/租户/Profile、原始密钥注入）全部 fail-closed；兼容（密钥版本轮换、EnvelopeAesGcm 经 MinIO 真实对象存储往返）通过；无明文 DEK 出现在持久化对象/元数据/JSON/异常/Console 或落盘密文中；KMS 明文密钥缓冲区清零，满足 `CVNA-M1-T05-S04` 判据。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `tests/unit/CloudVNA.UnitTests/EncryptionVerificationEvidenceTests.cs` | 320 | `a5c4782726e9ac60590717ade3be3f445c2cbd91f1410cc3eed457ac50771ba2` |
| `tests/integration/CloudVNA.S3ProviderContractTests/EnvelopeEncryptionContractTests.cs` | 237 | `37a5a1e09a818153c1764fb7aa814abe02576f22c92bda3429daea93471efd94` |
| `docs/verification/artifacts/m1/test-results/t05-s04-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m1/test-results/t05-s04-build.log` | 74 | `16cd2ab9c056a9a72851e4bbb7224d1023d25f74466253f8fd6b54ebd4210a94` |
| `docs/verification/artifacts/m1/test-results/t05-s04-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m1/test-results/t05-s04-unit-focused.log` | 16 | `9edb3cc2847db60ff10313dfc08fb2b036a8dbcf84e40f46e658f66d9023dd04` |
| `docs/verification/artifacts/m1/test-results/t05-s04-unit-full.log` | 5 | `5ad23f2ff07ecd508c5512fbb232de96949d1aea496460e6b5af0ebaf8fece4d` |
| `docs/verification/artifacts/m1/test-results/t05-s04-architecture.log` | 5 | `58fba969b3a72dbfaf30160731e62b55c41485ccf970c359d704bdd7832d398e` |
| `docs/verification/artifacts/m1/test-results/t05-s04-rls.log` | 18 | `d77fbab0fa316005edc2974b2e8dadfbc29bff98fa45fa34964fabacbea115d9` |
| `docs/verification/artifacts/m1/test-results/t05-s04-s3-contract.log` | 19 | `36a9300ec9a113f19bc63c0b91075f9acf8d98a5d54be1b9cd210c5a14d2cfbd` |
| `docs/verification/artifacts/m1/test-results/t05-s04-s3-contract-first-run-fail.log` | 60 | `654285e9a627ba78d2fd3a3149526429d915409b97e1a2db37b10082b4adc0eb` |
| `docs/verification/artifacts/m1/test-results/t05-s04-s3-contract-run2-fail.log` | 29 | `0ffa8a3461f415cc63d8504f0a385aa7ea565b184d445703fe1bbd499015da42` |
| `docs/verification/artifacts/m1/test-results/t05-s04-x0-regression.log` | 32 | `70d48e463935ee519fddfa2dd78e52780390ba6c8659f9429d265869e3bd8df4` |
| `docs/verification/artifacts/m1/test-results/t05-s04-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |
| `docs/verification/artifacts/m1/test-results/t05-s04-static-checks.log` | 31 | `39a9cce18d443311316fe2bf7ae5c4ae1efe9e32b2dd7f0a16f05a2d15488ffa` |

- 生产代码变更：0 行（本子任务仅新增测试与证据文档）。
- 新增测试代码：单元测试 `320` 行、集成契约测试 `237` 行，合计 `557` 行。

## 6. 结论与后续

- `CVNA-M1-T05-S04` 完成判据满足：聚焦单元 3/3、全量单元 248/248、架构 52/52、RLS 45/45、S3 契约 40/40、X0 回归 12/0、格式/治理/静态校验通过；加密负向与兼容矩阵通过，未发现明文密钥落库或进日志。
- 父任务 `CVNA-M1-T05` 的 `S01`–`S04` 全部 `Done`，按全量 AND roll-up 变为 `Done`/`100%`（`1/1/1/1`）。
- 下一子任务：`CVNA-M1-T06-S01`（凭据加密存储与零回显 API）。

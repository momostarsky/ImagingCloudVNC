# CVNA-M1-T05-S02 SSE-KMS 实现与 KMS 权限错误映射证据

- 日期：2027-01-01
- 分支：`feat/m1-t05-s01-encryption-contracts`
- 任务定义：[08_里程碑子任务分解与依赖关系.md](../../../dev/08_里程碑子任务分解与依赖关系.md) `CVNA-M1-T05-S02`（SSE-KMS 实现与 KMS 权限错误映射：为 S3 Put/Multipart/Head/Get 提供 SSE-KMS 路径；判据：SSE-KMS 往返成功、KMS 权限不足 fail-closed 且不泄露凭据）
- 关联用例：`TC-STO-004`（信封加密、AAD 绑定与篡改检测契约）、`TC-STO-012`（KMS 引用与密钥版本审计元数据契约）——本子任务仅覆盖其中与 SSE-KMS 上传/读取、KMS 密钥元数据及权限错误映射相关的测试，不替代 `S03` 信封实现与 `S04` 端到端总验收
- 依赖：`CVNA-M1-T05-S01`（加密接口与密钥引用解析，已完成）；父任务 `CVNA-M1-T05` 的 `S03`、`S04` 仍为 `未开始`

## 1. 实现范围与设计边界

1. **应用层 SSE-KMS 服务**（[SseKmsStorageService.cs](../../../../src/modules/Storage/CloudVNA.Modules.Storage.Application/Encryption/SseKmsStorageService.cs)）：
   - 构造时调用 `StorageEncryptionKeyResolver.Resolve(profile)` 解析 Profile 密钥引用，仅接受 `StorageEncryptionMode.SseKms`，其余模式以 `STORAGE_ENCRYPTION_KEY_MODE_MISMATCH` 拒绝，未配置密钥时由 S01 解析器 fail-closed。
   - `PutAsync` / `PutMultipartAsync` 强制注入 Profile 的 `SseKmsKeyId`；若请求自身携带不同密钥引用则在前置阶段以 `STORAGE_ENCRYPTION_KEY_MODE_MISMATCH` 拒绝且不调用 Provider。
   - 写入完成后立即 `HeadObject` 校验：`ServerSideEncryption` 必须为 `aws:kms` 且 `KmsKeyId` 与 Profile 引用一致，否则抛出 `StorageKmsException`，防止后端静默降级明文。
   - `HeadAsync` / `OpenAsync` 读取时同样校验加密元数据；`OpenAsync` 校验失败先释放响应流再抛出异常，不返回任何明文字节。
   - 密钥引用匹配支持精确值、`arn:aws:kms:<ref>`，以及 alias 引用下以 `:<alias>` 结尾的 KMS ARN（适配 MinIO 元数据规范化形式）。
2. **KMS 错误契约与映射**（[S3Errors.cs](../../../../src/modules/Storage/CloudVNA.Modules.Storage.Application/S3/S3Errors.cs)、[SseKmsStorageService.cs](../../../../src/modules/Storage/CloudVNA.Modules.Storage.Application/Encryption/SseKmsStorageService.cs)）：
   - `S3ErrorCategory` 新增 `KmsAccessDenied`、`KmsKeyNotFound`、`KmsKeyUnavailable`、`KmsKeyInvalid`。
   - 应用层 `StorageKmsErrors.TryMap` 将上述分类或原始 `KMS.*` 错误码映射为 `StorageKmsException`，`Retryable=false`，`ErrorCode` 闭集如下：

| 场景 | 错误码 | 分类 |
|---|---|---|
| KMS 权限不足 / `AccessDenied` 且消息含 `kms:` | `STORAGE_KMS_PERMISSION_DENIED` | `PermissionDenied` |
| KMS 密钥或别名不存在 | `STORAGE_KMS_KEY_NOT_FOUND` | `KeyNotFound` |
| KMS 密钥禁用/不可用 | `STORAGE_KMS_KEY_UNAVAILABLE` | `KeyUnavailable` |
| KMS 密钥用法/算法非法 | `STORAGE_KMS_KEY_INVALID` | `KeyInvalid` |
| 对象未应用 SSE-KMS（无加密、`AES256` 或 Head 缺失） | `STORAGE_KMS_SSE_NOT_APPLIED` | `SseNotApplied` |
| 对象 SSE-KMS 密钥引用与 Profile 不一致 | `STORAGE_KMS_KEY_MISMATCH` | `KeyMismatch` |

   - 异常消息只包含操作名、分类与错误码，不包含 AccessKey/SecretKey 等凭据；非 KMS 的 `S3ProviderException` 原样透传。
   - `KMS.ThrottlingException` 在 Provider 层保持为可重试的 `Throttled`，不误判为永久不可用。
3. **Provider 层 SSE-KMS 字段**（[AmazonS3ProviderFactory.cs](../../../../src/infrastructure/CloudVNA.Infrastructure/S3/AmazonS3ProviderFactory.cs)、[IS3Provider.cs](../../../../src/modules/Storage/CloudVNA.Modules.Storage.Application/S3/IS3Provider.cs)、[S3MultipartModels.cs](../../../../src/modules/Storage/CloudVNA.Modules.Storage.Application/S3/S3MultipartModels.cs)）：
   - `S3PutRequest`、`S3MultipartInitiateRequest`、`S3MultipartPutRequest` 新增可选 `SseKmsKeyId`（非空白、无控制字符校验；零长度 Put 克隆保留该字段）。
   - Put/InitiateMultipart 在 `SseKmsKeyId` 非空时设置 `ServerSideEncryptionMethod.AWSKMS` 与 `ServerSideEncryptionKeyManagementServiceKeyId`；Multipart 分片上传透传 `SseKmsKeyId`。
   - Head/Get 返回 `ServerSideEncryption` 与 `KmsKeyId`；[S3ErrorMapper.cs](../../../../src/infrastructure/CloudVNA.Infrastructure/S3/S3ErrorMapper.cs) 识别 `KMS.*`、`KmsKeyNotAvailable`、`InvalidKmsKeyId` 及消息含 `kms:`/`KMS key` 的权限错误并分类，其余错误分类保持原行为。
4. **范围外**：未实现 AES-256-GCM 流式信封与 AAD 绑定（`S03`），未修改数据库迁移与明文默认上传契约。

## 2. 首跑失败记录与修复

- 首次执行 `S3_CONTRACT_FILTER="Requirement=CVNA-M1-T05-S02" bash scripts/storage/run-s3-provider-contract-tests.sh --logger "console;verbosity=normal"` 时，9 个 S02 契约用例中 **7 通过 / 2 失败**（失败用例为 MinIO SSE-KMS Put/Get 往返相关的 Key 校验）。
- 失败现象：`StorageKmsException`，`ErrorCode=STORAGE_KMS_KEY_MISMATCH`，`DetailCode=KmsKeyIdMismatch`。
- 根因：请求 SSE-KMS 使用 `alias/cvna-contract`，本地 MinIO 等价 KMS 在 Head/Get 元数据中返回规范化键 ID `arn:aws:kms:alias/cvna-contract`，原匹配逻辑只接受精确值或 `arn:aws:kms:<ref>` 中的一种组合，未能覆盖该形式。
- 修复：`SseKmsStorageService.MatchesKeyReference` 增加 alias 场景下 `arn:aws:kms:` 前缀与 `:<alias>` 后缀匹配；契约测试元数据比较同步接受精确值与 `arn:aws:kms:` 前缀形式。修复后 S02 聚焦契约 **9/9 通过**，全量 S3 契约 **39/39 通过**，其余门禁回归见 §3。
- 说明：首跑失败时的原始控制台输出未单独落盘为日志文件，此处如实记录命令、失败计数、错误码与修复结果；修复后的真实运行日志保存在 [t05-s02-s3-contract.log](test-results/t05-s02-s3-contract.log)。

## 3. 测试与验证结果

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁文件恢复 | `dotnet restore CloudVNA.sln --locked-mode` → [t05-s02-restore.log](test-results/t05-s02-restore.log) | Pass（`All projects are up-to-date for restore.`） |
| Release 构建（warnings-as-errors） | `dotnet build CloudVNA.sln -c Release --no-restore` → [t05-s02-build.log](test-results/t05-s02-build.log) | Pass（0 Warning / 0 Error） |
| 代码格式 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t05-s02-format.log](test-results/t05-s02-format.log) | Pass（`FORMAT_EXIT=0`） |
| S02 聚焦单元测试 | `dotnet test ... --filter "Requirement=CVNA-M1-T05-S02"` → [t05-s02-unit-focused.log](test-results/t05-s02-unit-focused.log) | Pass（15/15，10 个测试方法：8 Fact + 2 Theory 展开 7 组） |
| 全量单元测试 | `CloudVNA.UnitTests` → [t05-s02-unit.log](test-results/t05-s02-unit.log) | Pass（228/228，较 S01 新增 15 项） |
| 架构测试 | `CloudVNA.ArchitectureTests` → [t05-s02-architecture.log](test-results/t05-s02-architecture.log) | Pass（52/52） |
| RLS 集成回归 | `scripts/postgres/run-rls-primitive-tests.sh` → [t05-s02-rls-regression.log](test-results/t05-s02-rls-regression.log) | Pass（45/45） |
| S3 Provider 契约（MinIO + 故障注入） | `scripts/storage/run-s3-provider-contract-tests.sh` → [t05-s02-s3-contract.log](test-results/t05-s02-s3-contract.log) | Pass（39/39，其中 S02 契约 9/9） |
| X0 门禁评审回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t05-s02-x0-regression.log](test-results/t05-s02-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`，`SRC_DIFF_STAT: 0 lines`） |
| 治理配置检查 | `python3 scripts/ci/check-governance-config.py` → [t05-s02-governance.log](test-results/t05-s02-governance.log) | Pass（`result: PASS`，`findings: []`） |
| 静态校验 | 源码/断言/生产行数/测试计数/04-05-09 同步/日志覆盖/格式/治理/git diff → [t05-s02-static-checks.log](test-results/t05-s02-static-checks.log) | Pass（`T05_S02_STATIC_CHECKS_PASS= True`，`T05_S02_FAILED_CHECKS= 0`） |

## 4. 用例与断言证据

- **单元测试**（[SseKmsStorageServiceTests.cs](../../../../tests/unit/CloudVNA.UnitTests/SseKmsStorageServiceTests.cs)，`Requirement=CVNA-M1-T05-S02`）：
  - `Constructor_resolves_sse_kms_profile_and_rejects_non_sse_modes`：解析 `SseKms` Profile 引用；`EnvelopeAesGcm`/`local-kek://` 被 `KeyModeMismatch` 拒绝；空参数拒绝。
  - `Put_injects_sse_kms_key_and_verifies_head_metadata`、`Multipart_put_injects_sse_kms_key_and_verifies_head_metadata`：断言请求注入 `SseKmsKeyId`、写入后执行 1 次 Head 并携带版本。
  - `Put_fails_closed_when_sse_kms_not_applied_or_key_mismatch`：无加密、`AES256` 与错误密钥分别得到 `STORAGE_KMS_SSE_NOT_APPLIED` / `STORAGE_KMS_KEY_MISMATCH`，`Retryable=false`。
  - `Put_rejects_request_with_conflicting_key_before_provider_call`：冲突请求 Key 在 Provider 调用前拒绝（Put/Head 均为 0 次）。
  - `Head_verifies_sse_kms_metadata_and_returns_info`、`Open_returns_stream_when_metadata_matches_and_disposes_on_mismatch`：校验 Head/Get 元数据、缺失对象返回 `null`、不匹配时流被释放且不返回字节。
  - `Kms_provider_errors_map_to_typed_fail_closed_exceptions`：4 类 KMS Provider 分类映射到对应 `StorageKmsException`，`Retryable=false`、Provider 调用 1 次且无 Head、异常消息不含 `SecretKey`。
  - `Raw_kms_error_code_maps_even_when_provider_category_is_generic_and_non_kms_passes_through`：通用分类下 `KMS.AccessDeniedException` 仍映射为权限拒绝；`PreconditionFailed` 原样透传。
  - `Key_unavailable_read_rejects_before_returning_stream`：Get 阶段 `KmsKeyUnavailable` 在返回流前拒绝。
- **契约测试**（[SseKmsProviderContractTests.cs](../../../../tests/integration/CloudVNA.S3ProviderContractTests/SseKmsProviderContractTests.cs)，`Requirement=CVNA-M1-T05-S02`，共 9 例）：
  - `TcSto012_sse_kms_put_head_get_roundtrip_records_key_and_raw_storage_is_not_plaintext`：真实 MinIO SSE-KMS Put→Head→Get 往返，Head/Get 返回 `aws:kms` 与密钥元数据，SHA-256 一致；对 MinIO 数据目录全文件扫描断言加密对象文件不含明文 marker（`raw_plain_marker_found=false`）。
  - `TcSto004_related_plaintext_object_without_sse_kms_is_rejected_without_returning_bytes`：正控制对象直连 Provider 明文写入后原始数据目录可扫描到 marker；同一对象经 `SseKmsStorageService` Head/Open 均以 `STORAGE_KMS_SSE_NOT_APPLIED` 拒绝且返回 0 字节。
  - `Multipart_upload_applies_sse_kms_and_roundtrips`：5 MiB 分片 SSE-KMS 上传后 Head 元数据匹配、Get 回流 SHA-256 一致。
  - `Put_injects_sse_kms_headers_and_maps_kms_access_denied_without_retry`：故障注入服务端抓包断言 Put 请求含 `x-amz-server-side-encryption: aws:kms` 与 `x-amz-server-side-encryption-aws-kms-key-id`；`AccessDenied` 消息含 `kms:GenerateDataKey` 映射为 `STORAGE_KMS_PERMISSION_DENIED`，服务端仅收到 1 次请求（不重试），异常文本不含测试凭据。
  - `Kms_error_codes_map_to_typed_fail_closed_exceptions_without_retry`：5 组映射矩阵（`KMS.AccessDeniedException`、`AccessDenied`+`kms:Decrypt`、`KMS.NotFoundException`、`KMS.DisabledException`、`KMS.InvalidKeyUsageException`）分别映射到 4 类错误码，`Operation=GetObject`、`DetailCode` 保真、`Retryable=false`、仅 1 次服务端请求、内层异常为 `S3ProviderException` 且不泄露 SecretKey。
- **TC-STO 覆盖边界**：上述 `TC-STO-012` / `TC-STO-004` 相关用例验证 SSE-KMS 传输路径与 KMS 错误 fail-closed；`S03` 的信封 AES-256-GCM 真实加解密与 AAD 绑定、`S04` 的端到端证据仍待实施，本子任务不宣称覆盖。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `src/modules/Storage/CloudVNA.Modules.Storage.Application/Encryption/SseKmsStorageService.cs` | 193 | `8805997dda550b46fce8c0fd525db2f53bde44ff59cb22f943da7df449bd8ac8` |
| `src/modules/Storage/CloudVNA.Modules.Storage.Application/S3/S3Errors.cs` | 104 | `785938bc61dca13a052797c9874a2e2cc3817063dddf311731c642ab51ec9369` |
| `src/modules/Storage/CloudVNA.Modules.Storage.Application/S3/IS3Provider.cs` | 172 | `c556ea48fe5bf1acb5b880b801364bc7eb94a701d461b663e25225c441208932` |
| `src/modules/Storage/CloudVNA.Modules.Storage.Application/S3/S3MultipartModels.cs` | 215 | `b35b129600d49132d4034f8dc91a259bf65e86b1178c3d252d1638a3c7b769c1` |
| `src/infrastructure/CloudVNA.Infrastructure/S3/AmazonS3ProviderFactory.cs` | 569 | `484ea9538d01f46d654bb53e21704fc29a0cf927fe744b35a8c955043fcbf317` |
| `src/infrastructure/CloudVNA.Infrastructure/S3/S3ErrorMapper.cs` | 153 | `41d3e352f207c549b39a616727fd31b4c01080c2dcadf8dd58bb6e3d63c1c8ca` |
| `tests/unit/CloudVNA.UnitTests/SseKmsStorageServiceTests.cs` | 314 | `f7472fa9ce1a7c310afb9600bd7aa62e5eeeed009dc9fb3c680101a54c325842` |
| `tests/integration/CloudVNA.S3ProviderContractTests/SseKmsProviderContractTests.cs` | 292 | `d2e7376f71ff7781a16fa6455df274fa8b70e67b7a119807c0cc5711ecfbf9d9` |
| `tests/integration/CloudVNA.S3ProviderContractTests/S3ErrorRetryContractTests.cs` | 500 | `8f905c76641677bf29afbb4235250644b235b800c13f556c7938103b01a6a0cb` |
| `scripts/storage/run-s3-provider-contract-tests.sh` | 84 | `fe5aa1e2682361655c135597030ee1b13f931eca42b0da216dbb471caaeb474b` |
| `docs/verification/artifacts/m1/test-results/t05-s02-restore.log` | 2 | `40d104602671164ab3958225da3e1c8cabd55f0251d6df6bc911d9d5a24f44ce` |
| `docs/verification/artifacts/m1/test-results/t05-s02-build.log` | 73 | `8df5d599fb5e6adb223b9c1b89c11131c999d1af1205c513585cde198fe4a090` |
| `docs/verification/artifacts/m1/test-results/t05-s02-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m1/test-results/t05-s02-unit-focused.log` | 27 | `d01b83eaaa97ca2c131169ebf13511fcda1c1aa20601adaba777c652e5826674` |
| `docs/verification/artifacts/m1/test-results/t05-s02-unit.log` | 4 | `ad2c7edfa2656d4e47e7d53b77d0f1c3b233716b76d53ff907dd45ca0d47e6eb` |
| `docs/verification/artifacts/m1/test-results/t05-s02-architecture.log` | 64 | `43b9438236a2a810f85a2a6f978b267433dedcf13f498fec45b961b5764d050f` |
| `docs/verification/artifacts/m1/test-results/t05-s02-rls-regression.log` | 70 | `180444d0d11c924dd87762ae3a76768e17d6b46e5073137f53e8ad3f90fef4f6` |
| `docs/verification/artifacts/m1/test-results/t05-s02-s3-contract.log` | 65 | `2a23f3f5933510568072c0e742e3d3512feceef70817c5c97dd335769c4f8a86` |
| `docs/verification/artifacts/m1/test-results/t05-s02-x0-regression.log` | 31 | `a723ea854f473166b0f13a089ffac96025d881f6079d241e8e17d05272dea603` |
| `docs/verification/artifacts/m1/test-results/t05-s02-governance.log` | 12 | `9c3b12f005aead8642cdae2d6c96a090b398728df8d63e1e29deccacd7125436` |
| `docs/verification/artifacts/m1/test-results/t05-s02-static-checks.log` | 36 | `06e4c606e6cce68c1fd5b89e276e42791d03539fe8882413de20cfedcb942c13` |

- 生产代码变更规模：5 个既有文件新增 94 行 / 删除 12 行，新增 `SseKmsStorageService.cs` 193 行，合计新增 **287 行**、变更总行（增+删）**299 行** ≤ 300 行预算；涉及 `Storage.Application` 与 `Infrastructure` 2 个项目、6 个生产文件。

## 6. 结论与后续

- `CVNA-M1-T05-S02` 完成判据满足：SSE-KMS Put/Multipart/Head/Get 路径在本地 MinIO 等价 KMS 环境完成真实往返且原始数据目录无明文 marker；未应用 SSE-KMS 或密钥不匹配对象一律 fail-closed 且不返回字节；KMS 权限不足/密钥不存在/不可用/非法错误映射为不可重试的 `StorageKmsException`，无凭据泄露、无明文回退；全量回归（单元 228、架构 52、RLS 45、S3 契约 39、X0 12/0）与格式/治理门禁均通过。
- 证据边界：`S02` 证据为本地 MinIO 等价 KMS 与确定性故障注入，不代表真实 AWS KMS/S3 环境验收（按 `03` 口径留待后续环境门禁）；`TC-STO-004/012` 仅为相关测试，不替代 `S03`/`S04` 完整验收。
- 父任务 `CVNA-M1-T05` 剩余 `S03`（信封实现与 AAD 绑定）、`S04`（端到端证据）未开始；按全量 AND roll-up 父任务仍为 `进行中`/`0%`，`X1` 未启动。下一子任务：`CVNA-M1-T05-S03`（信封加密实现与 AAD 绑定）。

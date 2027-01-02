# M1 BYOS 契约测试双后端差异矩阵（`m1-byos-contract-matrix`）

- 文档版本：`V1.0.0`
- 生成日期：`2027-01-02`
- 关联任务：`CVNA-M1-T09`（S01–S03）
- 证据环境声明：**本报告 MinIO 数据为本地等价环境（`LOCAL_EQUIVALENT_NOT_AWS`），不是真实 AWS S3 实测**；真实 AWS S3 列按 `CR-Gate-2026-0001` 保留为生产发布前强制补证项（`R-022` Open），本次未执行、未伪造结果。

## 1. 矩阵执行结果摘要

| 后端 | 环境标签 | 状态 | 通过/失败 | 退出码 | 说明 | 原始日志 |
|---|---|---|---|---:|---|---|
| MinIO（本地等价） | `LOCAL_EQUIVALENT_NOT_AWS` | `Executed` | `40 / 0` | `0` | 一次性 MinIO 容器 + 环境注入临时凭据；`TC-STO` 契约矩阵 40/40 通过 | [t09-s02-matrix-minio.log](artifacts/m1/test-results/t09-s02-matrix-minio.log) |
| 真实 AWS S3 | `AWS_S3` | `NotExecuted` | `0 / 0` | `3` | 当前环境未提供 `CLOUDVNA_S3_AWS_*` 凭据（仅报告缺失变量名，`SECRETS_LOGGED=false`）；登记 `R-022` Open | [t09-s02-matrix-aws.log](artifacts/m1/test-results/t09-s02-matrix-aws.log) |

矩阵入口：[run-s3-dual-backend-matrix.sh](../../scripts/storage/run-s3-dual-backend-matrix.sh)（按 `CLOUDVNA_S3_TEST_BACKEND=minio|aws` 切换后端；凭据仅从环境变量注入，缺失时输出 `NOT_EXECUTED` 并退出 3，不打印任何凭据值）。

## 2. MinIO 与真实 AWS S3 差异矩阵

| 维度 | MinIO 本地等价实测（有原始证据） | 真实 AWS S3（设计预期与适配策略，未实测） | 适配代码与测试证据 |
|---|---|---|---|
| 版本 ID（VersionId） | 版本化 Bucket 返回版本号；未启用版本控制时返回 `null`，适配层生成内部固定版本 `internal-fixed-v1` 并用于定点读取校验 | 启用版本控制的 Bucket 返回版本 ID；暂停/未启用时返回 `null`/`"null"`，同样走 `internal-fixed-*` 固定版本分支 | `StorageObjectStore` 对 `null`/`"null"` 归一到 `internal-fixed-v1`；`AmazonS3Provider.GetAsync/HeadAsync` 透传 `VersionId`；TC-STO-011 契约测试在 MinIO 验证 v1/v2 固定读取与缺失版本 404 |
| 单对象 ETag | 实测为内容 MD5 去引号值；应用只作传输/条件请求参考，SHA-256 仅由流式计算 | SSE-KMS/分片对象 ETag 非 MD5（含 `-N` 后缀或非 MD5 值）；适配层从不将 ETag 写入 `sha256` | `StorageObjectStore.WriteOnceAsync` 仅以流式 SHA-256 落 `Sha256`；`NormalizeETag` 去引号；TC-STO-005 断言 ETag 不参与内容哈希（`S3ConditionalVersionContractTests`、`StorageObjectStoreTests`） |
| Multipart ETag | 实测形如 `<md5>-N`；`CompleteMultipartUpload` 后以 `HeadObject` 长度为准并保留响应 ETag | ETag 格式不稳定且非内容哈希；统一策略同左：只作传输参考，内容一致性由 SHA-256 证明 | `AmazonS3Provider.PutMultipartAsync`/`CompleteMultipartUploadAsync`；TC-STO-008/009（`S3MultipartContractTests`）验证 100 MiB+3 MiB 长度与 SHA-256、Abort 无残留 |
| 加密头（SSE-KMS） | 本地 MinIO + 本地 KMS 密钥源：`PutObject`/`InitiateMultipartUpload` 携带 `x-amz-server-side-encryption: aws:kms` 与 key id，`Head/Get` 回读加密头一致；应用信封 AES-256-GCM 另行绑定 AAD | 真实 AWS KMS 需 IAM `kms:GenerateDataKey/Decrypt` 权限；无权限映射为 `KmsAccessDenied`/`KmsKeyUnavailable` 并阻断写入；加密头字段语义一致 | `AmazonS3Provider` 设置 `ServerSideEncryptionMethod.AWSKMS` 与 `ServerSideEncryptionKeyManagementServiceKeyId`；`S3ErrorMapper` 映射 KMS 错误；TC-STO-004/012（`SseKmsProviderContractTests`、`EnvelopeEncryptionContractTests`） |
| 条件写（If-None-Match / If-Match） | 实测 `If-None-Match: *` 冲突返回 412 并映射 `S3ErrorCategory.Conflict`；`If-Match` 版本竞争恰好一个成功；`CompleteMultipartUpload` 条件头生效 | AWS S3 支持 `If-None-Match: *` 与 `If-Match`；对 SSE-KMS 对象的条件写同样可用；差异仅在错误码文本，映射按 HTTP 状态与错误码统一处理 | `S3WriteConditions`/`FormatCondition`；TC-STO-010/011（`S3ConcurrencyContractTests`、`S3ConditionalVersionContractTests`） |
| 受控列举与删除（Orphan GC） | `ListObjectsV2` 按 Profile 前缀分页返回完整 Key/LastModified/Size；`DeleteObject` 幂等处理 404/NoSuchVersion | AWS S3 `ListObjectsV2` 语义一致（`ContinuationToken`/`IsTruncated`）；删除不存在版本幂等策略一致 | `AmazonS3Provider.Orphan.cs`；TC-STO-014 由 T08 证据验证（[t08-s03-gc-worker.md](artifacts/m1/t08-s03-gc-worker.md)） |
| 重试与错误映射 | 本地故障代理注入 503/504/连接重置验证指数退避与最大重试边界；错误分类统一为 `S3ErrorCategory` | AWS `SlowDown`/`RequestTimeout` 映射同类别；重试次数与超时预算受 `S3ProviderOptions` 约束 | `S3ErrorMapper` 与 `S3ErrorRetryContractTests`；TC-STO-016 由 T10-S02 故障注入补充验证 |

## 3. TC-STO-001–018 覆盖映射（矩阵范围）

| 用例 | 覆盖证据 | 状态 |
|---|---|---|
| `TC-STO-001` | `StorageProfileRlsTests`、`StorageProfileObjectKeyIsolationTests`、`t01-s03-storage-profile-model-tests.md` | Pass（MinIO/RLS 本地等价） |
| `TC-STO-002` | `ObjectKeyGuardTests`、`t03-s02-prefix-guard.md` | Pass（单元） |
| `TC-STO-003` | `ObjectKeyGuardTests`、`t03-s01-canonical-object-key.md` | Pass（单元） |
| `TC-STO-004` | `EnvelopeEncryptionContractTests`、`AesGcmObjectEnvelopeEncryptorTests`、`t05-s03-envelope-aad.md` | Pass（MinIO 本地等价） |
| `TC-STO-005` | `S3ConditionalVersionContractTests`、`StorageObjectStoreTests`、`t04-s02-conditional-immutability.md` | Pass（MinIO 本地等价） |
| `TC-STO-006` | `StorageCredentialRlsTests`、`t06-s03-credential-evidence.md` | Pass（RLS 本地等价） |
| `TC-STO-007` | `S3ProviderContractTests`、`S3ContractEvidenceTests`、`t02-s04-s3-contract-evidence.md` | Pass（MinIO 本地等价） |
| `TC-STO-008` | `S3MultipartContractTests`、`t02-s02-s3-multipart.md` | Pass（MinIO 本地等价） |
| `TC-STO-009` | `S3MultipartContractTests`、`t02-s02-s3-multipart.md` | Pass（MinIO 本地等价） |
| `TC-STO-010` | `S3ConcurrencyContractTests`、`StorageObjectConcurrencyTests`、`t04-s03-concurrency-evidence.md` | Pass（MinIO 本地等价） |
| `TC-STO-011` | `S3ConditionalVersionContractTests`、`t04-s03-concurrency-evidence.md` | Pass（MinIO 本地等价） |
| `TC-STO-012` | `SseKmsProviderContractTests`、`t05-s02-sse-kms.md` | Pass（MinIO 本地等价） |
| `TC-STO-013` | 跨租户 IAM 负向双凭证实测：按 `08` 依赖归属 `CVNA-M1-T10-S01` | 待 T10 执行（不伪造） |
| `TC-STO-014` | `StorageOrphanGcTests`、`StorageOrphanGcRlsTests`、`t08-s03-gc-worker.md`、`t08-s04-fault-consistency.md` | Pass（本地等价） |
| `TC-STO-015` | DB 引用缺失/损坏反向对账：归属 `CVNA-M1-T10-S02` | 待 T10 执行（不伪造） |
| `TC-STO-016` | BYOS 503/超时/连接重置重试与幂等：`S3ErrorRetryContractTests` 覆盖基础分类；完整故障注入归属 `CVNA-M1-T10-S02` | 待 T10 执行（不伪造） |
| `TC-STO-017` | `S3StreamingMemoryContractTests`、`t02-s04-s3-contract-evidence.md` | Pass（固定 cgroup 限额本地等价） |
| `TC-STO-018` | `StorageCredentialRlsTests`、`t06-s02-credential-rotation.md`、`t06-s03-credential-evidence.md` | Pass（RLS 本地等价） |

## 4. 原始数据与哈希证据

| 证据文件 | 行数 | SHA-256 |
|---|---:|---|
| `docs/verification/artifacts/m1/test-results/t09-s02-matrix-minio.log` | 见证据归档 | 见 `t09-s02-matrix-execution.md` §5 |
| `docs/verification/artifacts/m1/test-results/t09-s02-matrix-aws.log` | 见证据归档 | 见 `t09-s02-matrix-execution.md` §5 |

> 结论一致性声明：MinIO 40/40 通过仅代表本地等价环境结果；真实 AWS S3 列全部为设计预期与适配策略，未在本次运行中实测。`R-022` 保持 `Open`，在获得 AWS 预算与凭据后必须执行 `bash scripts/storage/run-s3-dual-backend-matrix.sh --backend aws` 并更新本矩阵与 X1 证据。

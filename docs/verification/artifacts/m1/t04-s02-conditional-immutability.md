# CVNA-M1-T04-S02 条件写与不可变保护验证证据

- 日期：2027-01-01
- 分支：`feat/m1-t04-s02-conditional-immutable`
- 任务定义：[08_里程碑子任务分解与依赖关系.md](../../../dev/08_里程碑子任务分解与依赖关系.md) `CVNA-M1-T04-S02`（条件写与不可变保护：实现 `If-Match`/条件写与版本固定读取，防覆盖已提交对象）
- 关联用例：`TC-STO-005`、`TC-STO-010`、`TC-STO-011`
- 依赖：`CVNA-M1-T04-S01`（`StorageObject` 哈希/版本/ETag 元数据模型，证据见 [t04-s01-storage-object-metadata.md](t04-s01-storage-object-metadata.md)）

## 1. 实现摘要

1. **Provider 条件写契约**：新增 `S3WriteConditions`（`WriteOnce` = `If-None-Match: *`、`IfMatchETag` 乐观并发、`IfNoneMatchETag`），校验条件值为通配符或去引号规范 ETag；`S3PutRequest`、`S3CompleteMultipartRequest`、`S3MultipartPutRequest` 增加可选 `Conditions`。
2. **Amazon S3 Provider 落地**：`PutObjectRequest` 与 `CompleteMultipartUploadRequest` 设置 `IfMatch`/`IfNoneMatch`（ETag 条件按引号规范发送）；空流重建 `PutObjectRequest` 时保留条件；`GetAsync`/`HeadAsync` 增加可选 `versionId` 参数并传入 `VersionId`；`NoSuchVersion`/`MethodNotAllowed`/DeleteMarker 与 404 一并返回 `null`；条件冲突经 `S3ErrorMapper` 映射为 `S3ErrorCategory.Conflict` 非重试。
3. **不可变写入与定点读取服务**：新增 `StorageObjectStore`，写入固定使用 `If-None-Match: *`，冲突抛出稳定错误码 `STORAGE_OBJECT_CONFLICT`（内嵌 Provider `Conflict` 异常）；流式 SHA-256 由只进流 `Sha256ReadStream` 直接从字节计算，ETag 仅写入 `StorageObject.ETag` 字段，绝不作为 SHA-256 来源；`OpenFixedVersionAsync` 按元数据 `ObjectVersionId` 定点读取，内部固定版本使用 `HeadAsync` 校验长度/ETag 防漂移，读取流在 EOF 以 `Sha256VerifyingReadStream` 校验字节长度与 SHA-256，不一致抛出 `STORAGE_OBJECT_INTEGRITY_MISMATCH`。
4. **版本标识**：Provider 返回版本 ID 时原样记录；未启用版本控制（无 `VersionId` 或 `"null"`）时记录 `internal-fixed-v1`，读取时通过长度/ETag/流式 SHA-256 三重校验防止内容被替换。

## 2. 测试与验证结果

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁文件恢复 | `dotnet restore CloudVNA.sln --locked-mode` → [t04-s02-restore.log](test-results/t04-s02-restore.log) | Pass（`All projects are up-to-date for restore.`） |
| Release 构建（warnings-as-errors） | `dotnet build CloudVNA.sln -c Release --no-restore` → [t04-s02-build.log](test-results/t04-s02-build.log) | Pass（0 Warning / 0 Error） |
| 代码格式 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t04-s02-static-checks.log](test-results/t04-s02-static-checks.log) | Pass（`FORMAT_VERIFY_NO_CHANGES= True`） |
| S02 聚焦单元测试 | `Requirement=CVNA-M1-T04-S02` → [t04-s02-unit-focused.log](test-results/t04-s02-unit-focused.log) | Pass（6/6，TC-STO-005 任意 ETag、TC-STO-010 冲突/保留、TC-STO-011 版本固定读取/缺失/DeleteMarker/哈希校验） |
| 全量单元测试 | `CloudVNA.UnitTests` → [t04-s02-unit.log](test-results/t04-s02-unit.log) | Pass（170/170） |
| 架构测试 | `CloudVNA.ArchitectureTests` → [t04-s02-architecture.log](test-results/t04-s02-architecture.log) | Pass（52/52） |
| RLS 集成回归 | `scripts/postgres/run-rls-primitive-tests.sh` → [t04-s02-rls-regression.log](test-results/t04-s02-rls-regression.log) | Pass（45/45） |
| S3 Provider 契约（MinIO） | `scripts/storage/run-s3-provider-contract-tests.sh` → [t04-s02-s3-contract.log](test-results/t04-s02-s3-contract.log) | Pass（26/26，含新增 5 项 S02 契约） |
| X0 门禁评审回归 | `scripts/verify-x0-gate-t10-review.sh` → [t04-s02-x0-regression.log](test-results/t04-s02-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`，`SRC_DIFF_STAT: 0 lines`） |
| 治理配置检查 | `python3 scripts/ci/check-governance-config.py` → [t04-s02-static-checks.log](test-results/t04-s02-static-checks.log) | Pass（`result: PASS`，`findings: []`，9 个 requiredChecks） |
| 静态校验 | 源码语义/ETag→SHA-256 扫描/测试计数/文档同步/格式/治理 → [t04-s02-static-checks.log](test-results/t04-s02-static-checks.log) | Pass（`S04_STATIC_CHECKS_PASS= True`，`S04_FAILED_CHECKS= 0`） |

## 3. 用例证据

### TC-STO-005 ETag 与 SHA-256 严格区分

- Mock/任意 ETag 场景（单元测试）：Fake Provider 返回任意 ETag `098f6bcd4621d373cade4e832627b4f6`，`StorageObjectStore.WriteOnceAsync` 写入对象的 `Sha256` 等于真实字节 SHA-256、与 `ETag` 不相等，Provider 收到 `If-None-Match: *`。
- 真实 MinIO 单次 Put 场景（契约测试）：`metadata.Sha256` 为流式字节 SHA-256（64 位十六进制），`metadata.ETag` 为 S3 返回的 ETag，两者不相等；定点读取后 `IntegrityVerified=true` 且字节摘要一致。
- Multipart 场景（契约测试）：6 MiB 对象按 5 MiB 分片上传 2 片，Provider 返回 ETag 形如 `<32位md5>-2`，与真实 SHA-256 不同；按 SHA-256 固定读取并校验通过，ETag 未被写入 `Sha256`。
- 静态扫描：`src/**/*.cs` 中 ETag 赋值给 `Sha256` 的路径数 = 0（`S3_STATIC_ETAG_TO_SHA256_PATHS= True (paths=0)`）。
- 边界说明：本地 MinIO 未配置 KMS 服务，真实 SSE-KMS 对象「ETag 非 MD5」需在 `CVNA-M1-T05`（KMS/SSE-KMS）与 `CVNA-M1-T09`（真实 AWS S3 双后端矩阵）中补充实机证据；本任务已用 Mock HTTP 任意 ETag + Multipart `-N` ETag 覆盖 Provider/应用层不依赖 ETag 作为 SHA-256 的行为。

### TC-STO-010 条件写与不可变防覆盖

- 未版本控制 Bucket 重复写：首次 `WriteOnceAsync` 成功；同 Key 再次 `WriteOnceAsync` 抛出 `STORAGE_OBJECT_CONFLICT`，内嵌 `S3ProviderException` 为 `Conflict`、非重试、HTTP 412/409；HEAD 与定点读取确认原始字节与 ETag 保持不变。
- 版本控制 Bucket 条件更新：`WriteOnce` 创建 v1（真实版本 ID）；携带 `If-Match: ETag(v1)` 写入 v2 成功并生成新版本 ID；使用过期 `ETag(v1)` 再次 `If-Match` 写入返回 `Conflict`（非重试，412/409）；对已存在 Key 使用 `If-None-Match: *` 返回 `Conflict`；最新版本保持 v2，v1/v2 定点读取互不串版本。
- Multipart 条件写：`PutMultipartAsync` 携带 `S3WriteConditions.WriteOnce` 首次成功（2 分片）；同 Key 再次 Multipart `WriteOnce` 在 `CompleteMultipartUpload` 返回 `Conflict`（MinIO 实际执行条件头），已提交对象 ETag/长度保持不变。
- 幂等/记录保护：应用层 `StorageObjectStore` 仅在写入成功后构造并返回新的 `StorageObject`；冲突路径不产生对象记录、不返回新元数据，已 Available 的元数据不会被同 Key 新字节改写指向。

### TC-STO-011 版本固定读取与 `objectVersionId` 校验

- 版本控制 Bucket 写入 v1/v2 后，按 v1 元数据 `OpenFixedVersionAsync` 只传入 `v1` 的版本 ID，读取字节/哈希等于 v1；按 v2 元数据读取等于 v2，返回 `Info.VersionId` 与元数据一致。
- 不存在的版本 ID：Provider `GetAsync`/`HeadAsync` 返回 `null`，`OpenFixedVersionAsync` 返回 `null`（NotFound）；DeleteMarker 版本 ID 同样返回 `null`，且删除后 v1/v2 历史版本仍可定点读取。
- 哈希篡改场景：元数据 SHA-256 与真实版本内容不匹配时，读取到 EOF 抛出 `STORAGE_OBJECT_INTEGRITY_MISMATCH`，`IntegrityVerified=false`。
- 未版本控制对象内部固定版本：`OpenFixedVersionAsync` 使用默认读取并校验长度/ETag/流式 SHA-256；若底层内容被外部替换导致 ETag 漂移，直接抛出完整性错误。

## 4. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `src/modules/Storage/CloudVNA.Modules.Storage.Application/S3/S3WriteConditions.cs` | 76 | `b2c469f925836789a7286194fc75ffa6158966136d6e2f9705e1dbd628035188` |
| `src/modules/Storage/CloudVNA.Modules.Storage.Application/Objects/StorageObjectStore.cs` | 293 | `47728fea8557580d31a5e434853e722245595aef0dce3e5bb4f6eede499ecc39` |
| `src/modules/Storage/CloudVNA.Modules.Storage.Application/Objects/Sha256Streams.cs` | 270 | `11655665f9926cc43ae3ba7eabfff1cd98b2182773b30787607b4c32c265eea1` |
| `src/modules/Storage/CloudVNA.Modules.Storage.Application/S3/IS3Provider.cs` | 160 | `070f81c7974692824fd06729cb8dd409c8976b6f186e1bf9452c9f05a066c17e` |
| `src/modules/Storage/CloudVNA.Modules.Storage.Application/S3/S3MultipartModels.cs` | 199 | `d2290eb5353cbef8083e32d38d078444b8f401e7b3b172a80168e11632a9d2dc` |
| `src/infrastructure/CloudVNA.Infrastructure/S3/AmazonS3ProviderFactory.cs` | 553 | `7c1fa5f6d69b666cf85f943d53348913d11342c39c2365086bd56ffee1695288` |
| `tests/unit/CloudVNA.UnitTests/StorageObjectStoreTests.cs` | 411 | `6fd416b824e60a3709c0c1a0106978d6c0ac6b17eeef8b145008406690aecb14` |
| `tests/unit/CloudVNA.UnitTests/CloudVNA.UnitTests.csproj` | 18 | `0517d5092db9c5d9602a6c4ab6ca4146384c9de6c2657b4d6f283d54ae8f0de3` |
| `tests/integration/CloudVNA.S3ProviderContractTests/S3ConditionalVersionContractTests.cs` | 467 | `01a39931e8e5dd7fc38f9099ddca41633e69c10f4296206fce45f6cf0ce3e797` |
| `tests/integration/CloudVNA.S3ProviderContractTests/S3ErrorRetryContractTests.cs` | 473 | `13f3776e2fb8c81872c3938884f6f7187ceeaddae66b38ee0b83351fc23bb04e` |
| `docs/verification/artifacts/m1/test-results/t04-s02-restore.log` | 2 | `40d104602671164ab3958225da3e1c8cabd55f0251d6df6bc911d9d5a24f44ce` |
| `docs/verification/artifacts/m1/test-results/t04-s02-build.log` | 73 | `a6e21afe2b8242f5e5502c1185c07eacb572919195d6e7b1bea55096d99caec5` |
| `docs/verification/artifacts/m1/test-results/t04-s02-unit-focused.log` | 18 | `22e5644e42417eeefa1a33fa65ee1a4ae908d063efe7d01bd6bdd441664ab579` |
| `docs/verification/artifacts/m1/test-results/t04-s02-unit.log` | 182 | `0e96e1eb1889856488782ac69b61dc75fa8101b464936feff6cc541c92187584` |
| `docs/verification/artifacts/m1/test-results/t04-s02-architecture.log` | 64 | `c7bd1a3eb67d6267eb92b3eaa169838a2610bbe87218c73605a1472bdc670b4a` |
| `docs/verification/artifacts/m1/test-results/t04-s02-rls-regression.log` | 70 | `e455e539951f7b85e95af0cd873edc0e26faca0a721a0f4ee50b8f4150ebe94b` |
| `docs/verification/artifacts/m1/test-results/t04-s02-s3-contract.log` | 51 | `999b8b71895fd0c27ecd06c2ead532f73db5e2129478c33f8736385dea146a12` |
| `docs/verification/artifacts/m1/test-results/t04-s02-x0-regression.log` | 31 | `666de64f9fef31a4ceaa358698ff676df14263a8eefafda44dc847e6fbaa363f` |
| `docs/verification/artifacts/m1/test-results/t04-s02-static-checks.log` | 40 | `557d439a06929019b2c44502890dd66015eabeef1d7ff2e3b43f293a00461faa` |

## 5. 结论与后续

- `CVNA-M1-T04-S02` 实现与本地等价验证通过：TC-STO-005/010/011 在单元测试与 MinIO 契约测试中均有真实通过记录，冲突返回稳定错误码且不覆盖已提交对象。
- 后续：`CVNA-M1-T04-S03`（并发与边界测试、异常/审计证据）；真实 AWS S3/SSE-KMS 的 ETag 行为与双后端矩阵由 `CVNA-M1-T05`/`CVNA-M1-T09` 承接。

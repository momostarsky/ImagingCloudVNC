# CVNA-M1-T04-S01 验证证据：哈希/版本/ETag 元数据模型

## 1. 元数据

| 字段 | 值 |
| --- | --- |
| 子任务 ID | `CVNA-M1-T04-S01` |
| 子任务名称 | 哈希/版本/ETag 元数据模型：持久化 SHA-256、objectVersionId、ETag 等字段并明确 ETag 不作为 SHA-256 |
| 所属里程碑/父任务 | `M1` / `CVNA-M1-T04`（BYOS 对象存储抽象与不可变对象底座） |
| 依赖 | `CVNA-M1-T02-S04`（Done）、`CVNA-M1-T03-S03`（Done） |
| 完成日期 | 2027-01-01 |
| 任务状态 | `Done`（`1/1/1/1`，`100%`）；父任务 `CVNA-M1-T04` 为 `进行中`（AND 进度 `0%`，待 `S02`/`S03`） |
| 基线提交 | `main` @ `2395d5c`（`feat/m1-t04-s01-storage-object-metadata` 开发分支） |
| 验证环境 | Linux，.NET SDK `10.0.405`，PostgreSQL 16（RLS 测试容器），X0 门禁脚本 |
| 证据目录 | `docs/verification/artifacts/m1/test-results/t04-s01-*.log` |

## 2. 交付内容

### 2.1 领域模型（`Storage.Domain`）

- 新增 `StorageObject : TenantScopedEntity`（[StorageObject.cs](../../../../src/modules/Storage/CloudVNA.Modules.Storage.Domain/StorageObject.cs)）：
  - 持久化字段：`TenantId`、`Id`、`StorageProfileId`、`Bucket`、`ObjectKey`、`ObjectVersionId`、`ByteSize`、`Sha256`、`ETag`、`EncryptionMode`、`EncryptionKeyId`、`EncryptionAlgVersion`、`Nonce`、`Tag`、`CreatedAt`。
  - 派生只读字段：`ContentSha256Base64`（由 `Sha256` 按 RFC 9530 `Digest: sha-256=:<Base64>:` 推导），不独立落库，与 `ETag` 无推导关系。
  - **语义边界**：类注释与属性注释明确 `Sha256` 是最终写入 BYOS 字节的唯一内容完整性证明；`ETag` 仅为传输一致性/条件请求（If-Match 等）参考，**不等于 SHA-256，也不得作为内容哈希证明**。`ObjectVersionId` 明确为云版本号或 Provider 不支持版本时的内部固定版本标识，不与 `ETag`/`Sha256` 混用。
  - 校验：`Sha256` 仅接受 64 位十六进制并规范化小写存储（拒绝 32 位 MD5 类 ETag 充当 SHA-256）；`ETag` 去引号规范值、1–256 可见 ASCII 且禁止双引号/空白/控制字符；`ObjectKey` 必须符合 `{profileKeyPrefix}tenants/{tenantId}/objects/{objectId}` 规范并复用 `ObjectKeyBuilder` 边界校验；`ObjectVersionId` 1–1024 可见 ASCII；`EnvelopeAesGcm` 必须成对提供 `Nonce`/`Tag`，`SseKms` 要求二者为空；`CreatedAt` 规范化为 UTC 微秒精度；对象字段无公共 setter，元数据创建后不可变。
- 复用 `StorageProfile.ValidateBucketName`（仅将可见性由 `private` 调整为 `internal static`，无行为变化）。

### 2.2 持久化与数据库约束（`Storage.Infrastructure` / `Infrastructure`）

- 新增 `StorageObjectConfiguration`（[StorageObjectConfiguration.cs](../../../../src/modules/Storage/CloudVNA.Modules.Storage.Infrastructure/Persistence/Configurations/StorageObjectConfiguration.cs)），将实体映射到 `storage.storage_object`：
  - 列与 PRD §12 `storage_object` 一致：`tenant_id,id,storage_profile_id,bucket,object_key,object_version_id,byte_size,sha256,etag,encryption_mode,key_id,alg_version,nonce,tag,created_at`（共 15 列）。
  - 主键 `(tenant_id, id)`；唯一索引 `ux_storage_object_tenant_bucket_key_version (tenant_id, bucket, object_key, object_version_id)`；查询索引 `ix_storage_object_tenant_profile (tenant_id, storage_profile_id)`。
  - **复合外键** `fk_storage_object_profile (tenant_id, storage_profile_id) → storage.storage_profile(tenant_id, id)`（`ON DELETE RESTRICT`），关闭此前“等待引用表”的跨租户 Profile 引用缺口；另设租户外键 `fk_storage_object_tenant`。
  - 8 项检查约束：`byte_size >= 0`、`sha256` 小写 64 hex、加密模式枚举范围、Envelope/SseKms 字段一致性、`object_key` 规范后缀与 `tenant_id`/`id` 绑定、`object_version_id`/`etag` 非空且无首尾空白、`key_id`/`alg_version` 非空。
- `CloudVnaDbContext` 新增 `DbSet<StorageObject> StorageObjects`，沿用全局租户查询过滤器自动隔离。
- `dotnet ef migrations add` 生成迁移 `20270101011859_AddStorageObjectMetadata` 并手写补充：
  - `fk_storage_object_tenant` 租户外键；
  - `RlsPolicySql.EnableForTenantTable("storage", "storage_object")`（启用并强制 RLS、`tenant_isolation_policy`、`cvna_app` 表权限与 `storage` schema usage）；
  - Down 先 `DisableForTenantTable` 再删表。
- 更新 `MigrationRegressionTests` 迁移总数 `5 → 6`、新增 `storage_object` 表/RLS/策略/外键/唯一索引/检查约束断言；`RlsTestFixture` 清理顺序增加 `storage.storage_object`（先于 `storage_profile`，避免外键阻塞）。

### 2.3 测试与语义证明

- 单元测试 `StorageObjectMetadataModelTests`（[StorageObjectMetadataModelTests.cs](../../../../tests/unit/CloudVNA.UnitTests/StorageObjectMetadataModelTests.cs)，`[Trait("Requirement", "CVNA-M1-T04-S01")]`，10 个 `[Fact]`）：
  - 全部字段创建/保留、RFC 9530 Base64 派生、UTC 微秒截断；
  - `ETag` 仅传输参考：MD5 形态 ETag 可用且不参与 `Sha256`/`ContentSha256Base64` 计算，相同 SHA 不同 ETag 仍得到相同内容摘要，MD5/ETag 值传给 `Sha256` 被拒绝；
  - SHA-256 大小写规范化与长度/字符拒绝；ETag 引号/空白/控制符/超长拒绝；
  - ObjectKey 租户/对象 ID 规范绑定与跨租户/路径穿越拒绝；`ObjectVersionId` 云版本/内部固定版本校验；
  - 加密模式与 `Nonce`/`Tag` 成对约束；`ByteSize`、Bucket、ID、`CreatedAt` 校验；反射确认租户作用域且无公共 setter/公共实例变更方法。
- 集成测试 `StorageObjectMetadataRlsTests`（[StorageObjectMetadataRlsTests.cs](../../../../tests/integration/CloudVNA.RlsPrimitiveTests/StorageObjectMetadataRlsTests.cs)，`[Trait("Requirement", "CVNA-M1-T04-S01")]`，3 个 `[Fact]`）：
  - 模式检查：15 列精确顺序、8 项检查约束、RLS 强制、策略合规、`cvna_app` schema usage、唯一索引/普通索引、复合外键定义；
  - 持久化/读取路径：EF 写入并读取两租户对象，`Sha256` 大写输入落库为小写，`ETag` 独立保留且不等于 `Sha256`，`ContentSha256Base64` 由 `Sha256` 派生；原始 `cvna_app` 查询分别在租户 A/B 命中 1 条、无租户上下文为 0；
  - 数据库边界：重复主键 23505、非法 SHA/ETag/负数大小/信封字段缺失/非规范 ObjectKey 23514、跨租户 RLS 写入 42501、跨租户 Profile 引用 23503，且失败写入未污染两租户数据。

## 3. 规则与验收映射

| 验收/规则 | 实现与证据 | 结果 |
| --- | --- | --- |
| 持久化 SHA-256、objectVersionId、ETag 等字段 | `storage.storage_object` 15 列与 PRD §12 对齐；EF/原始 SQL 读写断言见 `t04-s01-rls-regression.log` | Pass |
| 字段与读取路径正确 | `StorageObject` 字段、`DbSet<StorageObject>`、租户查询过滤器、RLS 策略；单元 10/10、集成 3/3 | Pass |
| 语义注释清晰 / ETag 不作为 SHA-256 | `StorageObject.cs` 类与属性 XML 注释明确 ETag 非内容哈希证明；单元测试 `ETag_is_transport_reference_only_and_never_substitutes_or_influences_sha256`；静态检查断言注释关键字 | Pass |
| 依赖 `CVNA-M1-T02-S04`、`CVNA-M1-T03-S03` 均 Done | 进度表基线已记录；ObjectKey 校验复用 `ObjectKeyBuilder` | Pass |
| 不可变对象元数据边界 | 实体无公共 setter/更新方法；复合外键禁止跨租户 Profile 引用；RLS 强制；唯一 `(tenant, bucket, object_key, object_version_id)` | Pass（T04-S02 条件写/不可变行为、T04-S03 并发测试仍待完成） |
| 门禁回归 | 构建 0 Warning/0 Error；格式退出 0；单元 164/164；架构 52/52；RLS 45/45；S3 契约 21/21；X0 12/12；治理脚本 PASS | Pass |
| 静态校验 | `t04-s01-static-checks.log`（见执行记录） | Pass |

## 4. 执行记录

| 命令/检查 | 结果 | 日志 |
| --- | --- | --- |
| `dotnet restore CloudVNA.sln --locked-mode` | 成功 | [t04-s01-restore.log](test-results/t04-s01-restore.log) |
| `dotnet build CloudVNA.sln -c Release --no-restore` | 0 Warning(s)，0 Error(s) | [t04-s01-build.log](test-results/t04-s01-build.log) |
| `dotnet format CloudVNA.sln --verify-no-changes --no-restore` | 退出码 0 | 静态检查记录 |
| `dotnet test ... --filter "Requirement=CVNA-M1-T04-S01"`（单元） | Total 10 / Passed 10 / Failed 0 | [t04-s01-unit-focused.log](test-results/t04-s01-unit-focused.log) |
| `dotnet test CloudVNA.UnitTests -c Release --no-build` | Total 164 / Passed 164 / Failed 0 | [t04-s01-unit.log](test-results/t04-s01-unit.log) |
| `dotnet test CloudVNA.ArchitectureTests -c Release --no-build` | Total 52 / Passed 52 / Failed 0 | [t04-s01-architecture.log](test-results/t04-s01-architecture.log) |
| `bash scripts/postgres/run-rls-primitive-tests.sh` | Total 45 / Passed 45 / Failed 0（含本任务 3 项 + 迁移回归 6 迁移闭环） | [t04-s01-rls-regression.log](test-results/t04-s01-rls-regression.log) |
| `bash scripts/storage/run-s3-provider-contract-tests.sh` | Total 21 / Passed 21 / Failed 0 | [t04-s01-s3-contract.log](test-results/t04-s01-s3-contract.log) |
| `bash scripts/verify-x0-gate-t10-review.sh` | PASS_COUNT=12 / FAIL_COUNT=0 | [t04-s01-x0-regression.log](test-results/t04-s01-x0-regression.log) |
| `python3 scripts/ci/check-governance-config.py` | `result: PASS`，`findings: []` | 命令输出 |
| 静态检查脚本（源码语义注释、迁移/Rls SQL、测试计数、文档同步、治理配置） | `S04_STATIC_CHECKS_PASS= True`，`S04_FAILED_CHECKS= 0` | [t04-s01-static-checks.log](test-results/t04-s01-static-checks.log) |

## 5. 哈希清单（SHA-256）

| 文件 | 行数 | SHA-256 |
| --- | --- | --- |
| `src/modules/Storage/CloudVNA.Modules.Storage.Domain/StorageObject.cs` | 293 | `45dea0183a18d06d234f801aebc3eb9ce030e186b9d3d4eb986d01371dd4e4e8` |
| `src/modules/Storage/CloudVNA.Modules.Storage.Domain/StorageProfile.cs` | 181 | `cf38fdbe989ccfb4b38c4e65fa7c43f377e219e5dfcb2dae47b306a95ffa9b90` |
| `src/modules/Storage/CloudVNA.Modules.Storage.Infrastructure/Persistence/Configurations/StorageObjectConfiguration.cs` | 113 | `65a5f91473aa0845cd56abe3177928c6e1c9fc41588e938159b020e5401e9c1d` |
| `src/infrastructure/CloudVNA.Infrastructure/Persistence/CloudVnaDbContext.cs` | — | `bd27526c9b8ed73d146964668c983ddce1127a677a1907b15233343e1318a6bd` |
| `src/infrastructure/CloudVNA.Infrastructure/Migrations/20270101011859_AddStorageObjectMetadata.cs` | — | `024da3a5ab54bfab3d9a1b4ec5a897fcbc6d04ab4f28d090c484a4e0c6835585` |
| `src/infrastructure/CloudVNA.Infrastructure/Migrations/20270101011859_AddStorageObjectMetadata.Designer.cs` | — | `973f4b9c56002504a120516c2736f0a0385e9ff83da709512620c5d2a41af6be` |
| `src/infrastructure/CloudVNA.Infrastructure/Migrations/CloudVnaDbContextModelSnapshot.cs` | — | `34851f58cf3916d4a059945e9efbe18081b8f31f591eaca06d00b5b7629fd6ec` |
| `tests/unit/CloudVNA.UnitTests/StorageObjectMetadataModelTests.cs` | 342 | `189b590fa3e1a54017a3d60b06c790120116ec5a1841355780bcdfc7ce013622` |
| `tests/integration/CloudVNA.RlsPrimitiveTests/StorageObjectMetadataRlsTests.cs` | 431 | `e9fb7ad73f17d6dff872e252d919088ad1514f8733c3be5d6de3374540e1bb05` |
| `tests/integration/CloudVNA.RlsPrimitiveTests/MigrationRegressionTests.cs` | — | `7da4c5d5118f64af750319d95d4e160044820dd21358f9a4154a59d528517191` |
| `tests/integration/CloudVNA.RlsPrimitiveTests/RlsTestFixture.cs` | — | `224be730c18b26eea7d85987a39ccadd60bd074c1194d8840b42470d4c31f29f` |
| `docs/verification/artifacts/m1/test-results/t04-s01-restore.log` | — | `40d104602671164ab3958225da3e1c8cabd55f0251d6df6bc911d9d5a24f44ce` |
| `docs/verification/artifacts/m1/test-results/t04-s01-build.log` | — | `897b2bb878d649b959e25a285c8e191ee68f30fbc73da34f3e041a3e18b622dd` |
| `docs/verification/artifacts/m1/test-results/t04-s01-unit-focused.log` | — | `4dc32d199a9202d22d9dda1f9e72eb23664bb46aa86d5a282dfadaf39a5e7f37` |
| `docs/verification/artifacts/m1/test-results/t04-s01-unit.log` | — | `3396cdefef934ab55e4e86e35945a0bbcad4c1d60bc851a712790f8c79439860` |
| `docs/verification/artifacts/m1/test-results/t04-s01-architecture.log` | — | `f10d23473fe985e74b99e10f35c662b097e95c85371c9a3d545916253af0d323` |
| `docs/verification/artifacts/m1/test-results/t04-s01-rls-regression.log` | — | `1d72cafe74f21109c302bb013c48a25f508faee6ed580ee8f350564b7b7d072d` |
| `docs/verification/artifacts/m1/test-results/t04-s01-s3-contract.log` | — | `e5f093bae4c5e589540a8929de19b0903da87f688837b672f0db8b6eebf848e8` |
| `docs/verification/artifacts/m1/test-results/t04-s01-x0-regression.log` | — | `3a3edfcf94cdde76575f3980612869fa6f766ef66a19bfc06536309d5d5a23d4` |
| `docs/verification/artifacts/m1/test-results/t04-s01-static-checks.log` | 34 | `425a10fba99545045ecde2685743946b42cc98c02fbbf92e37b7784c93ea67c2` |

## 6. 残留与签署

- 本子任务仅完成哈希/版本/ETag 元数据模型、持久化/迁移/RLS/复合外键与读取路径验证；**未实现** `T04-S02` 的条件写/不可变保护行为（If-Match/版本固定读取）与 `T04-S03` 的并发测试证据。
- 加密字段（`EncryptionMode`/`EncryptionKeyId`/`EncryptionAlgVersion`/`Nonce`/`Tag`）已完成元数据建模与约束，实际 KMS/信封加解密实现属于后续 T05 范围。
- `X1` 门禁尚未评审；本任务由个人开发者（Hansen）按项目单人维护模式完成自验并签署，无第二名独立评审人。
- `ObjectKeyBuilder`/`StorageObject` 与上传编排器的生产写入接线仍留待后续对象上传编排任务；此前 `t03-s03` 记录的“复合外键待引用表建立”已在本次迁移中关闭。

签署：Hansen（个人开发者） — 2027-01-01，`CVNA-M1-T04-S01` Done。

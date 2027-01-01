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
  - 校验：`Sha256` 仅接受 64 位十六进制并规范化小写存储（拒绝 32 位 MD5 类 ETag 充当 SHA-256）；`ETag` 去引号规范值、1–256 可见 ASCII 且禁止双引号/空白/控制字符；`ObjectKey` 由所选 `StorageProfile` 的 `profileKeyPrefix` 与 `TenantId`/`ObjectId` 通过 `ObjectKeyBuilder.Build` 派生，`Create` 仅接受 `StorageProfile` 并同步派生 `TenantId`/`StorageProfileId`/`Bucket`/`ObjectKey`（同租户不同前缀 Profile 生成不同受控 Key，不接受外部任意 ObjectKey）；`ObjectVersionId` 1–1024 可见 ASCII；`EncryptionKeyId` 复用 `StorageProfile.ValidateEncryptionKeyRef`（仅 KMS ARN/alias 或 `local-kek://` 引用，拒绝原始密钥材料）；`EnvelopeAesGcm` 固定算法版本 `AES-256-GCM:v1`，`Nonce`/`Tag` 必须为标准规范 Base64 且解码后精确 12/16 字节（16 字符 / 22 字符+`==`，拒绝空串、错误长度、非规范填充位与空白），`SseKms` 要求二者为空；所有正则锚点使用 `\z` 严格匹配字符串结尾（拒绝尾部换行）；`CreatedAt` 规范化为 UTC 微秒精度；对象字段无公共 setter，元数据创建后不可变。
- 复用 `StorageProfile.ValidateBucketName` 并将 `StorageProfile.ValidateEncryptionKeyRef` 调整为 `internal static`（支持可选参数名），无既有行为回归；`StorageProfile` 正则锚点全部改为 `\z`（拒绝 Bucket/Region/Key 引用尾部换行）。

### 2.2 持久化与数据库约束（`Storage.Infrastructure` / `Infrastructure`）

- 新增 `StorageObjectConfiguration`（[StorageObjectConfiguration.cs](../../../../src/modules/Storage/CloudVNA.Modules.Storage.Infrastructure/Persistence/Configurations/StorageObjectConfiguration.cs)），将实体映射到 `storage.storage_object`：
  - 列与 PRD §12 `storage_object` 一致：`tenant_id,id,storage_profile_id,bucket,object_key,object_version_id,byte_size,sha256,etag,encryption_mode,key_id,alg_version,nonce,tag,created_at`（共 15 列）。
  - 主键 `(tenant_id, id)`；唯一索引 `ux_storage_object_tenant_bucket_key_version (tenant_id, bucket, object_key, object_version_id)`；查询索引 `ix_storage_object_tenant_profile (tenant_id, storage_profile_id)`。
  - **复合外键** `fk_storage_object_profile (tenant_id, storage_profile_id) → storage.storage_profile(tenant_id, id)`（`ON DELETE RESTRICT`），关闭此前“等待引用表”的跨租户 Profile 引用缺口；另设租户外键 `fk_storage_object_tenant`。
  - 8 项检查约束：`byte_size >= 0`、`sha256` 小写 64 hex、加密模式枚举范围、Envelope 必须 `alg_version = 'AES-256-GCM:v1'` 且 `nonce`/`tag` 非空并精确匹配标准 Base64 长度（`^[A-Za-z0-9+/]{16}$`、`^[A-Za-z0-9+/]{22}==$`）、`object_key` 与 `ObjectKeyRules.NormalizeProfileKeyPrefix` 同步（首个前缀段以字母数字开头、允许后续 `[A-Za-z0-9_-]+/` 段、绑定 `tenant_id`/`id` 后缀且 `char_length <= 217`，即 ≤128 前缀 + 89 固定后缀）、`object_version_id`（`COLLATE "C"` 匹配 `^[!-~]+$` 可见 ASCII）与 `etag`（`COLLATE "C"` 匹配 `^[!#-~]+$`，排除双引号）、`key_id`/`alg_version` 非空。
- `CloudVnaDbContext` 新增 `DbSet<StorageObject> StorageObjects`，沿用全局租户查询过滤器自动隔离。
- `dotnet ef migrations add` 生成迁移 `20270101011859_AddStorageObjectMetadata` 并手写补充：
  - `fk_storage_object_tenant` 租户外键；
  - `RlsPolicySql.EnableForTenantTable("storage", "storage_object")`（启用并强制 RLS、`tenant_isolation_policy`、`cvna_app` 表权限与 `storage` schema usage）；
  - Down 先 `DisableForTenantTable` 再删表。
- 更新 `MigrationRegressionTests` 迁移总数 `5 → 6`、新增 `storage_object` 表/RLS/策略/外键/唯一索引/检查约束断言；存储与 `storage_object` 指标纳入统一 `MigrationSnapshot` 并在每次前滚/回滚后逐项比较；新增“仅回滚 `AddStorageObjectMetadata`”验证（`storage_object` 消失而 `storage_profile` 保持可插入/更新/查询/删除，再次前滚快照一致）；`RlsTestFixture` 清理顺序增加 `storage.storage_object`（先于 `storage_profile`，避免外键阻塞）。

### 2.3 测试与语义证明

- 单元测试 `StorageObjectMetadataModelTests`（[StorageObjectMetadataModelTests.cs](../../../../tests/unit/CloudVNA.UnitTests/StorageObjectMetadataModelTests.cs)，`[Trait("Requirement", "CVNA-M1-T04-S01")]`，10 个 `[Fact]`）：
  - 全部字段创建/保留、RFC 9530 Base64 派生、UTC 微秒截断；
  - `ETag` 仅传输参考：MD5 形态 ETag 可用且不参与 `Sha256`/`ContentSha256Base64` 计算，相同 SHA 不同 ETag 仍得到相同内容摘要，MD5/ETag 值传给 `Sha256` 被拒绝；
  - SHA-256 大小写规范化与长度/字符拒绝；ETag 引号/空白/控制符/尾部换行/超长拒绝；
  - ObjectKey 由 Profile 前缀派生、同租户不同前缀 Profile 生成不同 Key、非法前缀（`_`/`-` 开头、超 128、穿越/双斜杠/无尾斜杠）拒绝、`null` Profile 拒绝；`ObjectVersionId` 云版本/内部固定版本/尾部换行校验；
  - 加密模式与 `Nonce`/`Tag` 成对约束；`EncryptionKeyId` 复用共享引用规则并拒绝原始 32 字节 Base64/64 hex/裸 KMS UUID/超长；Envelope 规范 Base64 长度/字符/非零填充位与算法版本校验；`ByteSize`、Bucket（含尾部换行）、ID、`CreatedAt` 校验；反射确认租户作用域且无公共 setter/公共实例变更方法。
- 集成测试 `StorageObjectMetadataRlsTests`（[StorageObjectMetadataRlsTests.cs](../../../../tests/integration/CloudVNA.RlsPrimitiveTests/StorageObjectMetadataRlsTests.cs)，`[Trait("Requirement", "CVNA-M1-T04-S01")]`，3 个 `[Fact]`）：
  - 模式检查：15 列精确顺序、8 项检查约束、约束定义包含 `AES-256-GCM:v1`/`COLLATE "C"`/`<= 217`、RLS 强制、策略合规、`cvna_app` schema usage、唯一索引/普通索引、复合外键定义；
  - 持久化/读取路径：EF 写入并读取两租户对象，`Sha256` 大写输入落库为小写，`ETag` 独立保留且不等于 `Sha256`，`ContentSha256Base64` 由 `Sha256` 派生；原始 `cvna_app` 查询分别在租户 A/B 命中 1 条、无租户上下文为 0；Envelope 规范 `Nonce`/`Tag` 向量读写一致；
  - 数据库边界：重复主键 23505、非法 SHA/ETag/负数大小/信封字段缺失/空串/错误长度/算法版本不匹配/非规范 ObjectKey/前导 `_`/`-` 前缀/超长前缀/尾部换行或非 ASCII 版本与 ETag 23514、跨租户 RLS 写入 42501、跨租户 Profile 引用 23503，且失败写入未污染两租户数据。

## 3. 规则与验收映射

| 验收/规则 | 实现与证据 | 结果 |
| --- | --- | --- |
| 持久化 SHA-256、objectVersionId、ETag 等字段 | `storage.storage_object` 15 列与 PRD §12 对齐；EF/原始 SQL 读写断言见 `t04-s01-rls-regression.log` | Pass |
| 字段与读取路径正确 | `StorageObject` 字段、`DbSet<StorageObject>`、租户查询过滤器、RLS 策略；单元 10/10、集成 3/3 | Pass |
| 语义注释清晰 / ETag 不作为 SHA-256 | `StorageObject.cs` 类与属性 XML 注释明确 ETag 非内容哈希证明；单元测试 `ETag_is_transport_reference_only_and_never_substitutes_or_influences_sha256`；静态检查断言注释关键字 | Pass |
| 依赖 `CVNA-M1-T02-S04`、`CVNA-M1-T03-S03` 均 Done | 进度表基线已记录；ObjectKey 校验复用 `ObjectKeyBuilder` | Pass |
| 不可变对象元数据边界 | 实体无公共 setter/更新方法；复合外键禁止跨租户 Profile 引用；RLS 强制；唯一 `(tenant, bucket, object_key, object_version_id)` | Pass（T04-S02 条件写/不可变行为、T04-S03 并发测试仍待完成） |
| 门禁回归 | 构建 0 Warning/0 Error；格式退出 0；单元 164/164；架构 52/52；RLS 45/45；S3 契约 21/21；X0 12/12；治理脚本 PASS | Pass |
| 静态校验 | `t04-s01-static-checks.log`（源码语义/共享校验/规范 Base64/数据库约束/文档同步/治理配置，`S04_FAILED_CHECKS= 0`） | Pass |

## 4. 执行记录

| 命令/检查 | 结果 | 日志 |
| --- | --- | --- |
| `dotnet restore CloudVNA.sln --locked-mode` | 成功 | [t04-s01-restore.log](test-results/t04-s01-restore.log) |
| `dotnet build CloudVNA.sln -c Release --no-restore` | 0 Warning(s)，0 Error(s) | [t04-s01-build.log](test-results/t04-s01-build.log) |
| `dotnet format CloudVNA.sln --verify-no-changes --no-restore` | 退出码 0 | 静态检查记录 |
| `dotnet test ... --filter "Requirement=CVNA-M1-T04-S01"`（单元） | Total 10 / Passed 10 / Failed 0 | [t04-s01-unit-focused.log](test-results/t04-s01-unit-focused.log) |
| `dotnet test CloudVNA.UnitTests -c Release --no-build` | Total 164 / Passed 164 / Failed 0 | [t04-s01-unit.log](test-results/t04-s01-unit.log) |
| `dotnet test CloudVNA.ArchitectureTests -c Release --no-build` | Total 52 / Passed 52 / Failed 0 | [t04-s01-architecture.log](test-results/t04-s01-architecture.log) |
| `bash scripts/postgres/run-rls-primitive-tests.sh` | Total 45 / Passed 45 / Failed 0（含本任务 3 项 + 迁移回归 6 迁移闭环与仅回滚 storage_object 验证） | [t04-s01-rls-regression.log](test-results/t04-s01-rls-regression.log) |
| `bash scripts/storage/run-s3-provider-contract-tests.sh` | Total 21 / Passed 21 / Failed 0 | [t04-s01-s3-contract.log](test-results/t04-s01-s3-contract.log) |
| `bash scripts/verify-x0-gate-t10-review.sh` | PASS_COUNT=12 / FAIL_COUNT=0 | [t04-s01-x0-regression.log](test-results/t04-s01-x0-regression.log) |
| `python3 scripts/ci/check-governance-config.py` | `result: PASS`，`findings: []` | 命令输出 |
| 静态检查脚本（源码语义注释、迁移/Rls SQL、测试计数、文档同步、治理配置） | `S04_STATIC_CHECKS_PASS= True`，`S04_FAILED_CHECKS= 0` | [t04-s01-static-checks.log](test-results/t04-s01-static-checks.log) |

## 5. 哈希清单（SHA-256）

| 文件 | 行数 | SHA-256 |
| --- | --- | --- |
| `src/modules/Storage/CloudVNA.Modules.Storage.Domain/StorageObject.cs` | 293 | `07aaf7613feb2d7b5678c5ab0fd8208b7eef6fa35d95397b39c9033af9cedb1a` |
| `src/modules/Storage/CloudVNA.Modules.Storage.Domain/StorageProfile.cs` | 181 | `8ad86bc436ae35cb93ffb5fd0436a52ef771fe9faf058884c4c240fd64e3e459` |
| `src/modules/Storage/CloudVNA.Modules.Storage.Infrastructure/Persistence/Configurations/StorageObjectConfiguration.cs` | 116 | `d9f3c017b3fc87da3f20223c5633f383c2b39bb6dfd6f161740ee1e4c8943fa4` |
| `src/infrastructure/CloudVNA.Infrastructure/Persistence/CloudVnaDbContext.cs` | — | `bd27526c9b8ed73d146964668c983ddce1127a677a1907b15233343e1318a6bd` |
| `src/infrastructure/CloudVNA.Infrastructure/Migrations/20270101011859_AddStorageObjectMetadata.cs` | — | `cf2bbf04172242fcfd597225663a52df1b322fc8cd58a4bb278577875c5b3ae8` |
| `src/infrastructure/CloudVNA.Infrastructure/Migrations/20270101011859_AddStorageObjectMetadata.Designer.cs` | — | `4103e981330ab64a7fa787765a9f63b7351f89a3829b7836cf16c0b926a0652e` |
| `src/infrastructure/CloudVNA.Infrastructure/Migrations/CloudVnaDbContextModelSnapshot.cs` | — | `33abb54d2f606dc51252860279168b4aeb513e33540f536d41437a51ec844518` |
| `tests/unit/CloudVNA.UnitTests/StorageObjectMetadataModelTests.cs` | 508 | `6a213cbda802cbb8d2eb97f5e6163de85aaf1a4322095383351c49b48943eacf` |
| `tests/integration/CloudVNA.RlsPrimitiveTests/StorageObjectMetadataRlsTests.cs` | 527 | `ec6fdae1a55add503d4e99a1d5e6b4b3ac4876cc7d41617ac1d9e2ef2a1b483b` |
| `tests/integration/CloudVNA.RlsPrimitiveTests/MigrationRegressionTests.cs` | — | `73e49bdbcadac4812d18133e577c45f6285ad4308cf7abc134b6b789c0cecb51` |
| `tests/integration/CloudVNA.RlsPrimitiveTests/RlsTestFixture.cs` | — | `224be730c18b26eea7d85987a39ccadd60bd074c1194d8840b42470d4c31f29f` |
| `docs/verification/artifacts/m1/test-results/t04-s01-restore.log` | — | `40d104602671164ab3958225da3e1c8cabd55f0251d6df6bc911d9d5a24f44ce` |
| `docs/verification/artifacts/m1/test-results/t04-s01-build.log` | — | `512abed1ec2d1d3b2abbaf454d3e0a9da51115c29410e675193dfd94befc467d` |
| `docs/verification/artifacts/m1/test-results/t04-s01-unit-focused.log` | — | `e212934fe40eb2c6f461ecb245aee54deb59366522e6b0f5e135f76f6f921165` |
| `docs/verification/artifacts/m1/test-results/t04-s01-unit.log` | — | `a9a78277f4c2815db19642f01db9cea5752e9b2ef933d58dbc2107ea92e9daec` |
| `docs/verification/artifacts/m1/test-results/t04-s01-architecture.log` | — | `882a6639491fe1141b84906adc18d1c741cfb54d3f6bb9dafef56a0950e3f786` |
| `docs/verification/artifacts/m1/test-results/t04-s01-rls-regression.log` | — | `f71514208dec52f45228d7c1079875a3961b327b58e8c5d66dace8cc8da316ad` |
| `docs/verification/artifacts/m1/test-results/t04-s01-s3-contract.log` | — | `81b6f9b3741aa3e35f384ca00a5cc4cc5bdb6221ed8c3c48ffd570151aacf593` |
| `docs/verification/artifacts/m1/test-results/t04-s01-x0-regression.log` | — | `0c5f0e677f2e6b13a616c8c5c0c960e64371c6dcb0af3c4923f1b46bae90c9a1` |
| `docs/verification/artifacts/m1/test-results/t04-s01-static-checks.log` | 38 | `df0a3acebc6975f5bb9baa9b6b134e7eb04d0c4961cd0c8ca5a5802fa15c6212` |

## 6. 残留与签署

- 本子任务仅完成哈希/版本/ETag 元数据模型、持久化/迁移/RLS/复合外键与读取路径验证；**未实现** `T04-S02` 的条件写/不可变保护行为（If-Match/版本固定读取）与 `T04-S03` 的并发测试证据。
- 加密字段（`EncryptionMode`/`EncryptionKeyId`/`EncryptionAlgVersion`/`Nonce`/`Tag`）已完成元数据建模与约束，实际 KMS/信封加解密实现属于后续 T05 范围。
- `X1` 门禁尚未评审；本任务由个人开发者（Hansen）按项目单人维护模式完成自验并签署，无第二名独立评审人。
- `ObjectKeyBuilder`/`StorageObject` 与上传编排器的生产写入接线仍留待后续对象上传编排任务；此前 `t03-s03` 记录的“复合外键待引用表建立”已在本次迁移中关闭。

签署：Hansen（个人开发者） — 2027-01-01，`CVNA-M1-T04-S01` Done。

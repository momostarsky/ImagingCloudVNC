# CVNA-M1-T01-S01 证据与设计评审：StorageProfile 模型与 Schema 设计

## 1. 元数据

| 字段 | 值 |
|---|---|
| 需求编号 | `CVNA-M1-T01-S01` |
| 所属主任务 | `CVNA-M1-T01`（Profile 模型与密钥引用） |
| 里程碑 / 阶段 | `M1`（`执行中`，`E1 = Pass` 2026-12-31，按 `CR-Gate-2026-0001` 本地等价环境） |
| 架构基线 | `CVNA-ARCH-1.2.1` |
| 基线提交 | `e0a08894d13a90fa527616df61ed2816378095af`（`main`，E1 评审合入后） |
| 取证日期（UTC） | `2026-12-31` |
| 验收判据 | 设计评审通过并映射 PRD §7.1/§14.1；无明文凭据字段 |
| 直接前置 | 仅隐含门禁 `E1 = Pass`（`docs/verification/m1-gate-review.md#e1-signoff`） |
| 生产代码变更 | 新增 `StorageProfile.cs` + `StorageProfileTypes.cs`，共 226 行（≤300 行上限；未修改既有生产文件、未新增迁移/RLS） |
| 个人开发者签署 | `Hansen`（个人开发者模式，按角色帽权自评；无第二独立评审人，不冒签任何外部角色） |

## 2. 产物清单与 SHA-256

| 产物 | SHA-256 |
|---|---|
| `src/modules/Storage/CloudVNA.Modules.Storage.Domain/StorageProfile.cs` | `d3eec0fb33d2bb29383539943581bcfc78eb91282170dfc8f88d40615e9fb9c5` |
| `src/modules/Storage/CloudVNA.Modules.Storage.Domain/StorageProfileTypes.cs` | `0b812d193c65b6520376c39ca3e3c05841c9b54fc7b2296cf9a20eeb42f55506` |
| `docs/verification/artifacts/m1/t01-s01-storage-profile.schema.json`（设计草稿，非已发布契约） | `02b092acf9438fdf931b97c092925498fa310afcec4e37997667839bdd49d257` |
| `docs/verification/artifacts/m1/test-results/t01-s01-restore.log` | `ffbfa5dabb67fcecd726345ef2ba70c986ea861bee021cf361210caa6809c8ec` |
| `docs/verification/artifacts/m1/test-results/t01-s01-build.log` | `b9dcf31e4b06a620e33c66b31e154b998876b3512e87a333f21828d8d9d6ac81` |
| `docs/verification/artifacts/m1/test-results/t01-s01-architecture.log` | `1494894e4a6193e4d4dcdd487c37b513e2f8aa642899c997ccb0fb13e89adabb` |
| `docs/verification/artifacts/m1/test-results/t01-s01-static-checks.log` | `969b1eb22bec04a1ddcdde43cc29d06aeaac414568fb848e45edc3cfd6362f86` |

> 上表哈希按提交前内容计算；本证据文档本身不列入自身哈希。设计草稿 schema 显式标注 `DRAFT-DESIGN-ONLY`，不改变 `contracts/openapi/v1` 已冻结基线。

## 3. PRD §7.1 字段映射与模型设计

`StorageProfile : TenantScopedEntity`（`CloudVNA.Modules.Storage.Domain`），聚合根主键为复合 `(tenant_id, id)`，一个 Profile 只归属一个 Tenant（`TenantId` 由基类构造强制非空且 `protected set`，不可经请求体改归属）。模型不提供明文凭据/密钥属性，只有引用字段。

| PRD §7.1 字段 / 任务要求 | 模型属性（C#） | DB 列（设计） | 类型与空值 | 校验/语义 |
|---|---|---|---|---|
| `storageProfileId` | `Id` | `id` | `uuid NOT NULL` | 服务端生成；非空 Guid；与 `tenant_id` 组成复合 PK；非空校验于构造器 |
| `tenantId` | `TenantId`（继承） | `tenant_id` | `uuid NOT NULL` | 必填；单租户归属；`Tenancy` 外键 `tenant_id -> tenancy.tenant(id)`；由服务端上下文/聚合创建提供 |
| `name` | `Name` | `name` | `varchar(128) NOT NULL` | trim 后 1–128；无控制字符；租户内唯一 `(tenant_id, name)` |
| `providerType` | `ProviderType` | `provider_type` | `varchar(32) NOT NULL` | 枚举 `S3`/`AzureBlob`/`Gcs`；V1.0 仅接受 `S3`，其余为接口预留并拒绝创建 |
| `endpoint` | `Endpoint` | `endpoint` | `varchar(2048) NOT NULL` | 绝对 URI；非回环必须 `https`；仅回环本地等价环境允许 `http`；禁止 userinfo/query/fragment/路径；规范化保存 authority（去尾 `/`） |
| `region` | `Region` | `region` | `varchar(64) NOT NULL` | 2–64；`^[a-z0-9](?:[a-z0-9-]{0,62}[a-z0-9])?$`；本地 MinIO 用如 `us-east-1` |
| `bucketName` | `BucketName` | `bucket_name` | `varchar(63) NOT NULL` | 3–63；`^[a-z0-9][a-z0-9.-]{1,61}[a-z0-9]$`；禁止 `..` 与 IPv4 形态 |
| `keyPrefix`（`profileKeyPrefix`） | `KeyPrefix` | `key_prefix` | `varchar(128) NOT NULL DEFAULT ''` | 空或 `^[A-Za-z0-9][A-Za-z0-9/_-]*/$`；禁止 `..`、`//`、前导 `/`、反斜杠、控制字符、首尾空白；≤128；不悄悄规范化 |
| `credentialSecretRef` | `CredentialSecretRef` | `credential_secret_ref` | `varchar(512) NOT NULL` | 仅引用：`vault://`、`secret://`、`env://`（`env://` 仅本地/测试注入，生产走外部 Secret Store）；禁止 userinfo/query/fragment；禁止任何明文凭据字段 |
| 加密模式（PRD §7.3） | `EncryptionMode` | `encryption_mode` | `varchar(32) NOT NULL` | 仅 `SseKms` / `EnvelopeAesGcm`；不允许空或 `None`，加密必须开启 |
| 密钥引用（任务“加密/密钥引用”） | `EncryptionKeyRef` | `encryption_key_ref` | `varchar(512) NOT NULL` | KMS key/alias ARN、`alias/<name>` 或 `local-kek://<name>`；无原始密钥材料；`local-kek://` 仅 `CR-Gate-2026-0001` 本地等价环境，不冒充真实 AWS KMS（`R-022` Open） |
| `defaultForNewObjects` | `DefaultForNewObjects` | `default_for_new_objects` | `boolean NOT NULL DEFAULT false` | 每 Tenant 最多一个 Active 默认 Profile（部分唯一索引）；为 true 时必须 `write_enabled=true` 且 `status='Active'` |
| `readEnabled` | `ReadEnabled` | `read_enabled` | `boolean NOT NULL DEFAULT true` | Active Profile 至少启用读/写之一 |
| `writeEnabled` | `WriteEnabled` | `write_enabled` | `boolean NOT NULL DEFAULT true` | 同上；`defaultForNewObjects=true` 时必为 true |
| `lifecycleClass` | `LifecycleClass` | `lifecycle_class` | `varchar(32) NOT NULL` | M1 枚举 `Standard`/`InfrequentAccess`/`Archive`；后续生命周期扩展须走正式 CR |
| `status` | `Status` | `status` | `varchar(32) NOT NULL DEFAULT 'Active'` | `Active`/`Disabled`；新建固定 Active；禁用不物理删除，保留历史读取/审计链 |
| 容量（任务“容量”/`D-CODE` 配额参数） | `CapacityLimitBytes` | `capacity_limit_bytes` | `bigint NULL` | 可选 Profile 字节上限，> 0 或 null（null 表示仅受 Tenant 配额）；有效上限 = min(Profile, Tenant 配额) |
| 容量（对象数） | `ObjectCountLimit` | `object_count_limit` | `bigint NULL` | 可选对象数上限，> 0 或 null；同样不削弱 Tenant 配额 |

### 3.1 凭据与密钥边界（无明文凭据字段）

- 领域类型上**不存在** `AccessKey`、`AccessKeyId`、`SecretKey`、`SecretAccessKey`、`Password`、`SessionToken`、`CredentialJson`、`CredentialBlob`、`EncryptionKey`、`PlaintextKey`、`KmsPlaintext` 等属性；仅保存 `CredentialSecretRef`（Secret 引用）与 `EncryptionKeyRef`（KMS/本地等价 key 引用）。
- `CredentialSecretRef` 必须以 URI 方案声明引用来源且不得携带凭据值/query/fragment/userinfo；即使误填原始 AccessKey（如 `AKIA...`）也会因缺少允许 scheme 被域模型拒绝。
- `EncryptionKeyRef` 只接受 KMS ARN/alias 或本地等价 `local-kek://` 引用，不接受 32 字节原始密钥/明文 DEK。
- 设计草稿 JSON Schema 设 `additionalProperties: false` 并显式列 `not.anyOf` 禁用字段清单（11 个敏感字面名），作为后续 API/契约防注入未预期字段的基线。
- 明文凭据/密钥不写数据库、JSONB、迁移种子、日志或错误消息；运行时由 M1-T06 的 Secret Store 解析与轮换接口负责，不在本子任务提前实现。
- 按 PRD §7.1 权限规则：仅 Hospital Admin（本租户）或受控 Platform Admin 可配置/修改 `profileKeyPrefix`、Bucket、凭据引用；Gateway/普通用户/请求参数均不得提交或修改完整 ObjectKey（后续 M1-T03/T06 落实强制执行）。

## 4. 数据库 Schema 设计（由 S02 实现，不在本子任务建表）

```sql
-- 设计稿，尚未执行；S02 以 EF Core Migration（Expand-Contract）落地。
CREATE SCHEMA IF NOT EXISTS storage;

CREATE TABLE storage.storage_profile (
    tenant_id                 uuid         NOT NULL,
    id                        uuid         NOT NULL,
    name                      varchar(128) NOT NULL,
    provider_type             varchar(32)  NOT NULL,
    endpoint                  varchar(2048) NOT NULL,
    region                    varchar(64)  NOT NULL,
    bucket_name               varchar(63)  NOT NULL,
    key_prefix                varchar(128) NOT NULL DEFAULT '',
    credential_secret_ref     varchar(512) NOT NULL,
    encryption_mode           varchar(32)  NOT NULL,
    encryption_key_ref        varchar(512) NOT NULL,
    default_for_new_objects   boolean      NOT NULL DEFAULT false,
    read_enabled              boolean      NOT NULL DEFAULT true,
    write_enabled             boolean      NOT NULL DEFAULT true,
    lifecycle_class           varchar(32)  NOT NULL,
    status                    varchar(32)  NOT NULL DEFAULT 'Active',
    capacity_limit_bytes      bigint       NULL,
    object_count_limit        bigint       NULL,
    CONSTRAINT pk_storage_profile PRIMARY KEY (tenant_id, id),
    CONSTRAINT fk_storage_profile_tenant FOREIGN KEY (tenant_id)
        REFERENCES tenancy.tenant (id) ON DELETE RESTRICT,
    CONSTRAINT ck_storage_profile_provider_v1 CHECK (provider_type = 'S3'),
    CONSTRAINT ck_storage_profile_encryption CHECK (encryption_mode IN ('SseKms', 'EnvelopeAesGcm')),
    CONSTRAINT ck_storage_profile_lifecycle CHECK (lifecycle_class IN ('Standard', 'InfrequentAccess', 'Archive')),
    CONSTRAINT ck_storage_profile_status CHECK (status IN ('Active', 'Disabled')),
    CONSTRAINT ck_storage_profile_active_flags CHECK (status <> 'Active' OR read_enabled OR write_enabled),
    CONSTRAINT ck_storage_profile_default_flags CHECK (NOT default_for_new_objects OR (status = 'Active' AND write_enabled)),
    CONSTRAINT ck_storage_profile_capacity CHECK (capacity_limit_bytes IS NULL OR capacity_limit_bytes > 0),
    CONSTRAINT ck_storage_profile_object_limit CHECK (object_count_limit IS NULL OR object_count_limit > 0)
);

CREATE UNIQUE INDEX ux_storage_profile_tenant_name
    ON storage.storage_profile (tenant_id, name);
CREATE UNIQUE INDEX ux_storage_profile_tenant_default_active
    ON storage.storage_profile (tenant_id)
    WHERE default_for_new_objects = true AND status = 'Active';
CREATE INDEX ix_storage_profile_tenant_status
    ON storage.storage_profile (tenant_id, status);

-- S02 必须同时执行：ENABLE ROW LEVEL SECURITY + FORCE ROW LEVEL SECURITY，
-- 并沿用 M0 RlsPolicySql 的 app.tenant_id 断言策略与审计触发；禁止仅在应用层过滤。
```

### 4.1 与 PRD §14.1 / §14.2 的映射

| 口径 | 本设计 | 结论 |
|---|---|---|
| PRD §14.1 `storage_profile(tenant_id, id, provider_type, bucket, key_prefix, secret_ref, status)` | 全部覆盖：`tenant_id`、`id`、`provider_type`、`bucket_name`（=PRD `bucket` 语义列）、`key_prefix`、`credential_secret_ref`（=PRD `secret_ref` 语义列）、`status`；并补齐 endpoint/region/加密/配额等 §7.1 要求 | 通过（列名扩展不改变语义） |
| PRD §14.2-1 租户归属不变量：StorageProfile 只属于一个 Tenant | `tenant_id NOT NULL` + `TenantScopedEntity` 继承 + PK `(tenant_id, id)` + `fk_storage_profile_tenant`；`StorageObject` 后续用复合 FK `(tenant_id, storage_profile_id)` 指向本表复合 PK | 通过（表级约束设计已给 S02） |
| MT §6.1 唯一约束 `(tenant_id, name)` | `ux_storage_profile_tenant_name` | 通过 |
| MT §6.1 每 Tenant 最多一个 Active 默认新对象 Profile | `ux_storage_profile_tenant_default_active` 部分唯一索引 + 域模型 `defaultForNewObjects => writeEnabled`；状态唯一 Active 固定于创建 | 通过 |
| MT §6.1 RLS `ENABLE + FORCE` | 设计稿注释明确由 S02 强制落地；M1-T01-S03 验证跨租户不可见/直插 FK 拒绝 | 设计通过；实现留 S02/S03，不提前宣称 |
| MT §6.1 凭据只存 `credential_secret_ref`，不写真实 Secret Access Key | 领域模型与设计 schema 均无明文属性/列；静态扫描 0 命中 | 通过 |
| MT §6.2 `profileKeyPrefix` 规则 | 与 MT 规则逐条一致（空或安全字符集、单 `/` 结尾、拒绝 `..`/`//`/前导 `/`/超长/控制字符） | 通过 |
| `CR-Gate-2026-0001` 本地等价环境边界 | endpoint 仅回环允许 `http`；`local-kek://` 仅本地等价环境引用；设计不依赖真实 AWS 资源，不声称 AWS 已验证（`R-022` Open） | 通过 |

> 未提前实现项：本子任务不建表、不写 EF 配置/迁移、不写 RLS 策略、不写模型测试（`TC-STO-001`/`TC-MT-020` 断言）；这些分别属于 `CVNA-M1-T01-S02` 与 `S03`，本证据不宣称通过。

## 5. 校验规则矩阵（模型构造期与后续 DB CHECK 分工）

| 规则 | 领域模型（本子任务已实现） | DB CHECK/索引（S02 落地） |
|---|---|---|
| 空值/ID | `TenantId`、`Id` 非空；`Name/Endpoint/Region/Bucket/CredentialSecretRef/EncryptionKeyRef` 非空白 | `NOT NULL`；PK/FK；唯一索引 |
| Endpoint 安全 | 绝对 URI；https 强制；仅 `Uri.IsLoopback` 允许 http；禁 userinfo/query/fragment/路径；≤2048 | `NOT NULL` + 长度由 `varchar(2048)` 限制；业务校验为主（复杂规则不与 DB 重复实现） |
| 路由与桶 | region/bucket 正则、桶禁 `..`/IPv4；`KeyPrefix` 规则与 MT 完全一致 | `varchar` 长度 + status/enum CHECK；前缀/桶细规则由应用层守门 + 集成测试 |
| 凭据/加密引用 | scheme/ARN/local-kek 白名单；禁控制字符；≤512；原始 AK 形态被拒 | 仅列类型/长度；**无任何明文凭据/密钥列** |
| 状态/写入不变量 | Active 至少读/写之一；默认 Profile 必须可写；创建固定 Active；Provider V1.0 仅 S3 | 对应 CHECK 约束 + 部分唯一索引 |
| 容量参数 | `>0` 或 `null` | `>0` 或 `NULL` CHECK |
| 加密模式/生命周期枚举 | `Enum.IsDefined` 校验 | `IN (...)` CHECK |

## 6. 设计评审记录（个人开发者模式）

| 评审项 | 结果 | 说明 |
|---|---|---|
| PRD §7.1 字段完整映射 | 通过 | §3 表逐字段覆盖 15 个 PRD 字段 + 加密模式/密钥引用/容量参数 |
| PRD §14.1 与 §14.2 不变量映射 | 通过 | §4.1 明确 composite PK、tenant FK、唯一索引、部分唯一索引、RLS 设计留 S02 |
| 无明文凭据字段 | 通过 | 领域模型无敏感成员；设计 schema `additionalProperties:false` + `not` 禁 11 个敏感字段名；静态检查日志 0 命中 |
| 凭据/密钥只引用 | 通过 | `CredentialSecretRef`、`EncryptionKeyRef` 白名单校验；拒绝原始 AK 形态与原始 key |
| 本地等价环境边界 | 通过 | 仅回环 HTTP/`local-kek://`，未冒充真实 AWS；真实 AWS 补证 `R-022` Open |
| 范围与分层纪律 | 通过 | 仅新增 Storage.Domain 两个文件（226 行 ≤300 行），无 EF/基础设施/迁移/API/测试提前实现 |
| 评审方式 | 个人开发者自评（角色帽权） | `Hansen`（存储后端负责人 + 架构评审帽权）；无独立复核人；不冒签 |

## 7. 实测结果与验收判据对照

| 验收判据 | 实测证据 | 结论 |
|---|---|---|
| 设计评审通过 | §6 评审记录 + 本文设计表 | **Pass** |
| 映射 PRD §7.1 / §14.1 | §3、§4、§4.1 映射表（字段与不变量全覆盖） | **Pass** |
| 无明文凭据字段 | `t01-s01-static-checks.log`：`FORBIDDEN_PLAINTEXT_PROPERTY_HITS=0`、`PLAINTEXT_CREDENTIAL_MEMBER_HITS=0`、`STATIC_CHECKS_PASS=True`；模型/设计 schema 仅存引用字段 | **Pass** |
| 锁定还原 | `t01-s01-restore.log`：`dotnet restore CloudVNA.sln --locked-mode` EXIT 0 | **Pass** |
| Release 构建 | `t01-s01-build.log`：`0 Warning(s) / 0 Error(s)` | **Pass** |
| 架构回归 | `t01-s01-architecture.log`：`Passed: 52 / Failed: 0 / Skipped: 0`（EXIT 0） | **Pass** |
| 生产代码规模 ≤300 行 | `StorageProfile.cs` + `StorageProfileTypes.cs` = **226 行**（静态检查日志 `PRODUCTION_LINES=226`） | **Pass** |

> 本子任务为设计与域模型定义：未声称完成 `TC-STO-001`/`TC-MT-020`、迁移/RLS/运行时模型测试；上述测试由 `CVNA-M1-T01-S02`/`S03` 承接。

## 8. 复现命令

```bash
dotnet restore CloudVNA.sln --locked-mode
dotnet build CloudVNA.sln -c Release --no-restore -v minimal
dotnet test tests/architecture/CloudVNA.ArchitectureTests/CloudVNA.ArchitectureTests.csproj -c Release --no-build -v minimal
sha256sum src/modules/Storage/CloudVNA.Modules.Storage.Domain/StorageProfile.cs \
  src/modules/Storage/CloudVNA.Modules.Storage.Domain/StorageProfileTypes.cs \
  docs/verification/artifacts/m1/t01-s01-storage-profile.schema.json
```

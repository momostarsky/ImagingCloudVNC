# ImagingFlow Cloud VNA — 多租户实施方案（Multi-Tenant Implementation Plan）

- **内部版本：** V1.2.1（文件名保留 V1.2.0；架构基线 `CVNA-ARCH-1.2.1`）
- **修订日期：** 2026-12-29
- **状态：** Implementation Design（设计基线，未编码；待 M0 评审签署）
- **上位文档：** [PRD V1.2.1](ImagingFlow_Cloud_VNA_Architecture_PRD_V1.2.0.md)（ADR-001、002、004、007、008、011~014、019、021）
- **相关文档：** [入库专项](CloudVNA_DICOM_Ingestion_Implementation_Plan_V1.2.0.md)、[SC 专项](CloudVNA_Storage_Commitment_Design_V1.2.0.md)、[02 测试计划](dev/02_测试与验证总体计划.md)

> 本文件废止 V1.2.0 末尾“补充：多租户身份仅适用于 Cloud VNA 资源边界”等追加式附注，全部有效规则已并入正文。本文中的多租户身份体系约束 **Cloud VNA 平台边界**；Gateway 本地普通 DICOM 转发不需要 Cloud VNA 的 Tenant、mTLS 证书或 RBAC。

---

## 1. 目标与核心隔离模型

多租户体系保证：多家医院共享一套 Cloud VNA 应用与中心 PostgreSQL，但任何用户、机器、后台任务或缓存键都不能越出已授权租户边界。隔离由四层纵深同时实施，任何一层单独失守都不应导致数据泄漏：

1. **身份与上下文层**：可信凭证（OIDC/Membership、mTLS 证书、DICOM TLS 证书+User Identity）→ 服务端解析分型上下文，拒绝客户端自报 `TenantId`。
2. **应用授权层（RBAC + 资源策略）**：权限点检查 + 资源归属 + 状态约束（如禁自批、项目成员校验、主体数据范围）。
3. **数据库层（PostgreSQL RLS + EF 过滤 + 复合外键）**：`FORCE ROW LEVEL SECURITY`、`SET LOCAL` 事务变量、非 Owner 无 `BYPASSRLS` 角色、跨表 `(tenant_id, id)` 复合外键。
4. **存储/缓存/运行层**：BYOS Profile 单租户归属、服务端不可变 ObjectKey、KMS/Secret Store 凭据引用、缓存键含 `TenantId`、后台任务恢复上下文与二次归属校验。

基本基数约束：

- 一个 Tenant（医院/机构）可有 0..N 个 `Gateway`、0..N 个 `StorageProfile`、0..N 个 `GatewayCallbackProfile` 与 `RetrieveDestination`。
- 一个 `Gateway` 只能归属 **1 个** Tenant；一个有效 `GatewayCredential` 只能绑定 **1 个** `Gateway`（从而绑定唯一 Tenant）；证书轮换重叠期内一个 `Gateway` 可拥有多张 `Active` 证书。
- 一个 `StorageProfile` 只能归属 **1 个** Tenant（**不支持跨租户共享同一 StorageProfile**）；不同 Tenant 可以指向各自独立的 Bucket 与云凭据，即使是同一 S3 集群的不同桶。
- 一个 `DicomClientPrincipal`（Q/R 设备主体）只能归属 **1 个** Tenant。
- 用户 `User` 可属于多个 Tenant（多条 `TenantMembership`），但每次业务请求只对应**一个** `UserTenantContext`。

---

## 2. 角色、权限点与 RBAC 矩阵

### 2.1 权限模型

采用“RBAC 权限点 + 资源级策略”双层判定。权限点命名规范：`<domain>:<action>`（例如 `storage-profile:write`、`export:approve`、`audit:export`、`qr-destination:manage`、`dicom:store`、`platform:cross-tenant`）。授权表达式在 `Application` 层策略处理器执行，Controller/页面按钮仅做入口呈现。

### 2.2 用户角色权限矩阵

符号：`✓` = 允许（限本 Tenant 或注明范围）；`申请` = 可发起但须他人审批；`受控` = 仅限平台显式跨租户工单/双人审批且全审计；`—` = 默认拒绝。

| 能力 / 权限点 | Platform Admin | Hospital Admin | Doctor | Technician | Researcher | Auditor |
|---|---:|---:|---:|---:|---:|---:|
| 创建/停用 Tenant（`tenant:manage`） | 受控（平台初始化与运营流程） | — | — | — | — | — |
| 本租户成员邀请/停用/角色分配（`member:manage`） | 受控 | ✓ | — | — | — | — |
| 配置 Storage Profile / 凭据引用（`storage-profile:write`） | 受控 | ✓ | — | — | — | — |
| 查看 Storage Profile 非敏感元数据（`storage-profile:read`） | 受控 | ✓ | — | ✓（配额/状态） | — | ✓（审计核对） |
| 注册/暂停 Gateway、管理 AE 与回调（`gateway:manage`） | 受控 | ✓ | — | ✓（查看与状态确认，不含证书签发/吊销） | — | ✓（只读） |
| 签发/吊销 Enrollment Token 与证书（`gateway-cert:manage`） | 受控 | ✓ | — | — | — | — |
| 检索本租户 Study/Series/Instance/Device（`image:search`） | 受控 | ✓ | ✓ | ✓ | 仅所属研究项目授权范围或按医院授予的检索权限点 | 默认 `—`（可配置仅元数据统计脱敏权限） |
| 查看/下载本租户影像（`image:read`/`image:download`） | 受控 | ✓（记审计） | ✓ | ✓（记审计，限下载开关） | 仅所属项目已授权范围（下载受项目策略控制） | —（默认不可看像素） |
| 查看/导出本租户审计（`audit:read`/`audit:export`） | 受控（平台审计与目标租户审计分离） | ✓（本院范围，导出记审计） | — | — | — | ✓（授权范围，导出记审计） |
| 创建科研项目/提交导出申请（`export:request`） | 受控 | ✓ | — | — | ✓ | — |
| 审批科研导出（`export:approve`） | 受控（不替代医院业务审批，除非合同明确授权且工单双人） | ✓（须持 `export:approve` 且非申请人本人） | 按医院授权可授予指定临床审批人（独立权限点，非 Doctor 默认拥有） | — | —（绝不自批） | — |
| 配置保留策略/法律保全/删除审批（`lifecycle:manage`） | 受控 | ✓（法律保全解除需双人/审批） | — | — | — | ✓（只读核对） |
| 配置 Q/R 设备主体与 `RetrieveDestination`（`qr-destination:manage`） | 受控 | ✓ | — | — | — | ✓（只读） |
| 触发平台跨租户后台重放/运维干预（`platform:ops-replay`） | 受控（强制工单号 + 双人审批 + 审计） | — | — | — | — | — |

约束：`ResearchExportApprover` 作为独立权限点存在（授予 Hospital Admin 或被指定的审批用户），`export:request` 与 `export:approve` 在同一次导出申请上必须满足 `approved_by != requested_by`（应用校验 + PostgreSQL `CHECK (approved_by IS NULL OR approved_by <> requested_by)` 约束）。

### 2.3 机器与服务主体（不伪造 `UserId`）

| `principal_type` | 标识 | 认证方式 | 上下文 | 允许接口范围 |
|---|---|---|---|---|
| `User` | `UserId` + `MembershipId` | OIDC Bearer Token / 门户会话 | `UserTenantContext` | 对应用户 RBAC 允许的门户/API/DICOMweb/Q/R（User Identity） |
| `Gateway` | `GatewayId` + `CredentialId` | HTTPS mTLS 或 DIMSE TLS 客户端证书（指纹匹配有效凭证）+ 绑定 AE（DIMSE） | `GatewayTenantContext` | `/api/v1/gateway/*` 下该 Gateway 授权端点、SC SCP N-ACTION；**拒绝**访问任何仅用户角色接口与另一 Gateway 的会话/Intent |
| `Device` | `DicomClientPrincipalId` + 证书指纹 | DICOM TLS 客户端证书指纹 + 绑定 Calling AE | 内部 Q/R 主体上下文（映射到单一 `TenantId` + 设备策略集合，不生成伪 `UserId`） | Q/R SCP 允许的信息模型与实例范围；不能调用 HTTPS 管理 API |
| `Service` | `ServicePrincipalId`（如 `ImportService`） | 独立 mTLS 证书或受限 OAuth2 Client Credentials（若启用内部导入） | 服务主体上下文（指定单一目标 `TenantId` 与最小权限点） | 仅限显式授权的服务接口（如未来经 CR 启用的受控 STOW `dicom:store`） |

---

## 3. TenantContext 分型与解析规则

### 3.1 三种上下文记录

| 类型 | 字段 | 约束 |
|---|---|---|
| `UserTenantContext` | `TenantId: Guid`、`UserId: Guid`、`MembershipId: Guid`、`Permissions: IReadOnlySet<string>`、`PrincipalType="User"` | `TenantId/UserId/MembershipId` 均非空；`GatewayId` 为可空扩展且用户上下文**不得强制**非空 |
| `GatewayTenantContext` | `TenantId: Guid`、`GatewayId: Guid`、`CredentialId: Guid`、`CertificateSha256: string`、`Permissions: IReadOnlySet<string>`、`PrincipalType="Gateway"` | `UserId` 不存在（可空且不填充）；三个必填 Guid 与指纹必须来自已认证证书映射，不能来自请求参数 |
| `PlatformTenantContext` | `TenantId: Guid`（本次显式操作的目标 Tenant）、`OperatorUserId: Guid`、`ApprovalTicketId: string`（审批工单号）、`ApproverUserId: Guid?`（需双人审批时必填且 != OperatorUserId）、`ReasonCode: string`、`Permissions` | 只能由专用跨租户运维服务在验证审批记录后构造；普通中间件**永不**自动构造该上下文 |

后台任务上下文：Worker 不伪造用户登录；内部使用 `SystemJobTenantContext`（仅强制 `TenantId` 非空，`JobId`、`SourceEventId`、可选 `GatewayId` 从业务归属二次加载），仅用于调用已标记允许系统身份的 `Application` 用例，并受 RLS `app.tenant_id` 约束。

### 3.2 用户请求 Tenant 解析优先级

1. 验证 Bearer Token 签名、`iss`、`aud`、`exp`/`nbf`、令牌吊销/会话状态；提取 `sub` → 内部 `UserId`。
2. 目标 Tenant 的选择来源（按优先级）：
   - BFF/门户路由中已绑定的租户工作区（服务端会话中保存当前 `TenantId`）；
   - 请求路径/Header `X-Tenant-Id` 或 Body `tenantId`（**仅作为“候选目标”**，绝不直接信任）。
3. 查 `tenancy.membership` 验证 `(UserId, candidateTenantId)` 存在且 `Status = Active`；无候选 Tenant 且用户只有一个 Active Membership 时可默认选用并记录，有多个 Membership 时必须显式指定。
4. 加载该 Membership 的 Role 与权限点集合，构建 `UserTenantContext`；若候选 `TenantId` 与 Membership 不符或无 Membership → 拒绝（返回 `403` 或按资源定位防枚举规则 `404`，见第 6.2 节）。
5. 用户显式传入 `tenantId` 参数若与路径资源所属 Tenant 不一致 → 拒绝，绝不执行跨租户重定向。

### 3.3 机器与 DIMSE 请求 Tenant 解析

- **Gateway HTTPS**：TLS 握手验证证书链/有效期/EKU/吊销 → 计算 DER SHA-256 指纹 → 查 `gateway_credential` 有效记录（`Status=Active`、未吊销、未过期）→ `GatewayId` → 校验 `gateway.Status=Active`、`tenant.Status=Active` → 得 `TenantId` → 构建 `GatewayTenantContext`。请求 Body/Query/Header 中的 `TenantId` 一律忽略（若为路径一致性校验发现不一致则直接拒绝）；路径中 `{sessionId}`、`{batchId}`、`{transactionUid}` 必须在仓储查询中带 `(tenant_id, gateway_id)` 归属过滤。
- **Gateway DIMSE（N-ACTION）**：DIMSE TLS 客户端证书走同一套凭证校验得 `GatewayId`/`TenantId`，**外加** Calling AE Title 必须在该 Gateway 绑定的 DICOM AE 列表中且标记可用于 SC（`dicom_endpoint` 归属校验）。禁止把 HTTPS 会话的 Cookie/Token 当成 DIMSE 身份，也禁止 DIMSE 连接复用 HTTPS 连接对象。
- **反向 N-EVENT-REPORT 回调目标选择**：Cloud VNA 从 SC 事务关联的 `gateway_id` 读取该 Gateway 已启用且 `G-SC-SITE`/配置允许的 `GatewayCallbackProfile`（回调 Host/Port、回调 AE、预期对端证书指纹、本站 Calling AE），**绝不从 N-ACTION dataset 中临时读取回调 IP/主机去连接**（防 SSRF/回调劫持）。若 N-ACTION 携带标准中允许的 AE 相关参数，仅作核对参考，网络目标永远取预登记配置。

---

## 4. PostgreSQL RLS、EF 与连接池隔离规范

### 4.1 数据库角色分离

| 角色（名称示例，部署脚本统一前缀 `cvna_`） | 用途 | 关键属性 | 权限 |
|---|---|---|---|
| `cvna_migrator` | EF 迁移与 DDL 执行 | `LOGIN`（仅 CI/CD 与迁移 Job 使用），对象 Owner 角色 | 表/Schema Owner 权限 |
| `cvna_app` | 所有面向用户/Gateway 的业务 Host 常规连接 | `LOGIN NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE`；**非任何业务表 Owner** | 业务 schema 的 `USAGE`，表按最小需要 `SELECT/INSERT/UPDATE/DELETE`（审计表例外） |
| `cvna_worker` | `WorkerHost` 后台任务常规租户事务连接 | 同 `cvna_app`（非 Owner、无 `BYPASSRLS`） | 任务所需表 DML，RLS 强制约束 |
| `cvna_platform_ops` | 显式跨租户运维专用连接池（仅限受控服务与工单上下文） | `LOGIN NOSUPERUSER NOBYPASSRLS`；通过专用 RLS Policy 允许 `current_setting('app.platform_ops', true) = 'on'` 且需配合已验证 `PlatformTenantContext` | 显式授予跨租户所需最小权限；**业务 Host 常规连接池绝不使用该角色**，连接池与常规 `cvna_app` 物理隔离并独立限并发 |
| `cvna_audit_writer` | 审计写入（若独立连接）或复用 `cvna_app` 最小权限 | 非 Owner、无 `BYPASSRLS` | 对 `audit.audit_log` **仅 `INSERT`**（查询另授受限只读），配合 DB Trigger 禁 `UPDATE/DELETE` |

### 4.2 RLS Policy 与表检查

每张带 `tenant_id uuid not null` 的租户业务表必须配置（迁移模板统一生成，禁止手抄漏表）：

```sql
ALTER TABLE <schema>.<table> ENABLE ROW LEVEL SECURITY;
ALTER TABLE <schema>.<table> FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation_policy ON <schema>.<table>
    USING (tenant_id = current_setting('app.tenant_id', true)::uuid)
    WITH CHECK (tenant_id = current_setting('app.tenant_id', true)::uuid);
```

说明：

- `current_setting('app.tenant_id', true)` 未设置时返回 `NULL`，`tenant_id = NULL` 结果为 `NULL`（非 true），因此读写默认 Fail-Closed。非法非 UUID 字符串触发转换异常同样拒绝。
- 对 `cvna_platform_ops` 的额外策略单独命名（如 `platform_ops_policy`），并使用 `TO cvna_platform_ops` 限定角色，避免 PERMISSIVE 策略意外放宽给 `PUBLIC` 或 `cvna_app`；注意 PostgreSQL 同一命令多条 PERMISSIVE Policy 是 OR 关系，因此**严禁给 `PUBLIC` 建宽松策略**，`tenant_isolation_policy` 用 `TO cvna_app, cvna_worker` 显式指定角色更安全（M0 迁移模板按此生成）。
- CI 启动自检与集成测试 `TC-MT-001`/`TC-MT-002` 查询 `pg_class`（`relrowsecurity=true` 且 `relforcerowsecurity=true`）和 `pg_roles`（应用角色 `rolbypassrls=false`、非表 owner、非 superuser），并枚举 `information_schema.columns` 检查所有非白名单业务表均有 `tenant_id` 且存在 RLS Policy。白名单仅限纯平台目录表（如平台服务字典），白名单变更须安全负责人评审。

### 4.3 事务上下文设置与连接池防泄漏

- 统一由 `CloudVnaDbContext` 的事务/命令拦截器在事务开启后执行第一条命令：参数化设置 `SET LOCAL app.tenant_id = '<Guid 的 N 格式小写无连字符或标准连字符格式>'`。Guid 已由类型系统保证格式，使用 `SET LOCAL` 事务级作用域保证 `COMMIT`/`ROLLBACK` 后自动失效；**绝不使用会话级 `SET app.tenant_id` 而不清理**。
- 未显式开事务的单条 `SaveChanges`：EF 执行 `SaveChanges` 拦截器自动包裹在事务内并先设 `SET LOCAL`（确保 RLS 与查询过滤器在任何 SQL 之前生效）。
- 原生 SQL（`FromSqlRaw`/`ExecuteSqlRaw`）必须经过统一封装入口，默认检查 SQL 中涉及租户表时当前事务已设置 `app.tenant_id`；禁止代码中拼接触发 `SET app.tenant_id` 字符串。
- 连接池复用测试：高并发交替以 Tenant A 和 Tenant B 上下文获取连接执行查询，随后故意用不设置上下文的方式尝试查询 → 必须返回 0 行而非残留上一租户数据（`TC-MT-003`/`TC-MT-004`/`TC-MT-005`）。

### 4.4 EF 全局过滤器、写拦截与复合外键

- 所有实现 `ITenantScoped`（含 `TenantId`）的实体统一注册 `HasQueryFilter(e => e.TenantId == _contextAccessor.CurrentTenantId)`；`IgnoreQueryFilters()` 在代码库中视为高危 API，架构审查静态扫描只允许在已评审的 `PlatformTenantContext` 跨租户仓储方法中出现并附审计，PR 合并需安全标签审批。
- `SaveChanges` 前拦截器：遍历所有 `Added/Modified/Deleted` 的 `ITenantScoped` 实体：`Added` 强制校验 `entity.TenantId == Context.TenantId`（若未赋值则填充，若显式填入不同值直接抛异常拒绝）；`Modified/Deleted` 校验原值 `OriginalValue(TenantId)` 未变更且等于当前上下文 `TenantId`。
- 跨表关联一律使用 `(tenant_id, id)` 复合外键（被引用表建 `UNIQUE(tenant_id, id)` 或复合 PK）。典型例子：`storage_object` 引用 `storage_profile` 用 `FOREIGN KEY (tenant_id, storage_profile_id) REFERENCES storage.storage_profile(tenant_id, id)`；`ingestion_instance` 引用 `transfer_batch` 与 `storage_object` 同理；`gateway_credential` 引用 `gateway` 用 `(tenant_id, gateway_id)`。这样即使应用层漏写归属判断，数据库层也阻止跨租户挂接。
- 唯一索引：业务自然键都带 `tenant_id` 前导（如 `(tenant_id, study_instance_uid)`）；但外部证书指纹 `cert_sha256`、DICOM `TransactionUID` 等全局唯一标识额外建**全局唯一约束**或全局哈希索引并配合归属校验，避免不同租户碰撞同一 UID 造成路由歧义（`transaction_uid` 全局唯一最简且安全，推荐采用）。

---

## 5. Enrollment、PKI 与证书生命周期详细设计

### 5.1 端点与认证要求

| 端点 | 挂载 Host | 调用者认证 | 请求/响应要点 | 审计动作 |
|---|---|---|---|---|
| `POST /api/v1/gateway-enrollments/tokens` | `ApiHost` | `UserTenantContext`（`gateway-cert:manage`） | Body `gatewayId`、`ttlMinutes`（上限如 60 分钟）、预期用途；响应 `201` 返回一次明文 `enrollmentToken`、`expiresAt`、`tokenId`；库内只存哈希 | `enrollment_token.issued` |
| `POST /api/v1/enrollment/exchange`（公开 TLS 但**无需客户端证书**，靠一次性 Token） | `IngestionHost`（独立限流与 WAF 规则，仅开放此路径与 rotate 必要路径；业务上传路径仍需 mTLS） | 请求 Body `enrollmentToken`（高熵）+ `csrPem`；TLS 服务端证书验证由 Gateway 校验 | Body **禁止任何私钥字段**；成功返回 `201`：`certificatePem`、`caChainPem`、`credentialId`、`notAfter`；Token 无效/过期/已用统一返回 `400`/`401`（统一错误码 `ENROLLMENT_INVALID`，不区分“Token 不存在”与“已被消费”以防探测） | `enrollment.succeeded` / `enrollment.rejected`（记录 tokenId 或哈希前缀非明文） |
| `POST /api/v1/gateway/identity/certificates/rotate` | `IngestionHost` | `GatewayTenantContext`（**有效未过期 Active 客户端证书 mTLS**） | Body `csrPem`；校验 CSR 与当前 Gateway 绑定、新公钥不得与仍有效的其他非轮换凭证冲突；签发新证书（`PendingActivation` 或签发后重叠激活规则：规定首次 mTLS 握手转 Active，旧证书在重叠期保持有效） | `certificate.rotated` |
| `POST /api/v1/gateways/{gatewayId}/credentials/{credentialId}/revoke` | `ApiHost` | `UserTenantContext`（`gateway-cert:manage`）或受控 Platform | Body `reason`；状态置 `Revoked`、写 `revokedAt`，发布内部失效信号立即清缓存，并调用连接注册表断开该 Credential 的存量 HTTPS 与 DIMSE 连接 | `certificate.revoked` |
| `POST /api/v1/gateway/identity/activate-check` 或任意首次业务 mTLS 探测 | `IngestionHost` | mTLS（允许 `PendingActivation` 证书进入此握手校验路径） | 首次有效 mTLS 握手通过即在短事务内将 `PendingActivation` 更新为 `Active`（幂等）并返回 `credentialId`/`status=Active`；`PendingActivation` 访问其他业务端点返回 `403`（`CERTIFICATE_NOT_ACTIVATED`） | `certificate.activated` |

### 5.2 `EnrollmentToken` 与 `GatewayCredential` 状态机

`EnrollmentToken.status`：`Issued` → `Consumed`（终态）；`Issued` → `Expired`（到期惰性/定时标记，逻辑判断 `expires_at <= now` 即拒绝）或 `Revoked`（管理员撤销未使用 Token）。字段：`token_hash`（对 Token 原文做 SHA-256；Token 原文为 ≥ 32 字节密码学随机数的 Base64Url 编码，不可枚举，SHA-256 抗暴力穷举足够；如需额外防御数据库泄露彩虹表可加密钥 HMAC）、`created_by`、`consumed_credential_id`（可空，消费后回填）、`consumed_at`。

原子消费事务伪步骤（与 CSR 先验后消费严格一致）：

1. 解析并验证 CSR：ASN.1 签名自验通过、公钥算法与强度在白名单（RSA ≥ 3072 或 ECDSA P-256/P-384）、`SubjectAlternativeName` 包含服务端要求的机器标识（或按签发模板强制覆盖 SAN 为绑定 Gateway 标识）、拒绝 CSR 中携带的危险扩展或私钥 PEM 混合内容。CSR 不合法直接返回 `400` 且**不消费 Token**。
2. 开启 DB 事务（使用 `cvna_app` 系统注册写入策略，允许通过专门封装写入 `gateways` schema 的凭证表——注意：Enrollment 时尚未建立用户租户上下文，因此用专门的注册服务方法在显式参数 `TenantId/GatewayId` 校验下开启事务并 `SET LOCAL app.tenant_id` 为该 Token 绑定租户后再操作）。
3. 原子消费 Token：`UPDATE gateways.enrollment_token SET status='Consumed', consumed_at=now() WHERE token_hash=@hash AND status='Issued' AND expires_at > now() AND gateway_id=@expectedGateway` 检查受影响行数 == 1（或 `SELECT ... FOR UPDATE` 后检查状态与过期再更新，两者并发语义等价安全）。受影响行数 ≠ 1 → 回滚返回统一 `ENROLLMENT_INVALID`。
4. 调用 CA 签名服务签发证书（CA 签名密钥在 KMS/离线保护签名服务中；如 CA 签名在 DB 事务外预签后再入事务，需保证失败幂等与证书记录可追踪——**推荐流程**：先在事务外完成 CSR 语法验证与 CA 签名参数预检，再在单事务内执行“原子消费 Token + 插入 `PendingActivation` Credential 记录并提交”，事务提交后立即触发 CA 签发并更新证书 PEM 序列/指纹关联或先签名再在事务内写入——为避免长事务包含外部 CA 调用，固定实现顺序为：**①校验 Token 有效性快照（不消费）→ ②CA 签发证书得证书 DER → ③开启短 DB 事务：原子消费 Token（检查行数=1）+ 写入完整证书元数据（含证书指纹、Issuer、Serial、NotBefore/After）→ 提交；若 ③ 失败回滚则 Token 未被消费，已预签但未登记的证书因指纹不在 DB 中而完全无法通过认证（视为无效废证），由后台对账清理其记录/登记废证哈希**。）此顺序保证：不出现“Token 已消费但 DB 无凭证记录”的半状态，也不出现“DB 有有效凭证但 Token 未消费”；预签废证不在有效凭证表即永不认证通过，安全闭合。
5. 响应证书 PEM 与 CA 链给 Gateway；Gateway 本地校验证书公钥与其本地私钥匹配后安全保存（文件权限 0600 / 系统证书库 / Secret Store），随后发起首次 mTLS 握手激活。

`GatewayCredential.status`：`PendingActivation` → `Active` → `Revoked`（终态，记录原因与时间）；`Active` 到期后逻辑失效（`not_after <= now` 即拒绝），状态查询可显示 `Expired`（可为存储派生态或惰性更新态，认证逻辑永远同时判断时间区间）；`PendingActivation` 超过签发后宽限期（如 24h）未完成首次握手则标记 `ExpiredPending` 不再允许激活（需重新签发）。`supersedes_credential_id` 记录轮换来源凭证，支持追踪证书谱系。

### 5.3 证书匹配、重叠与吊销断连实现要点

- **匹配**：TLS 中间件取 `X509Certificate2.RawDataCert`（完整 DER）算 `SHA256` 十六进制小写，查 `gateway_credential.cert_sha256`（唯一索引）并过滤 `status = 'Active'` 与有效期；`issuer`/`serial_number` 只做唯一性约束与诊断显示，不作为独立放行条件。`Issuer` 比较规范化 X500 字符串时只做辅助展示，避免字符串编码差异误判。
- **CA 吊销信息**：若平台 CA 支持 CRL/OCSP，在 TLS 链验证开启吊销检查（`X509RevocationMode.Online` 配合超时降级策略须 M0 安全评审；默认对自维护机器 CA 采用平台实时 DB `Revoked` 状态 + CRL 分发双保险，自维护 CA 的证书吊销首先靠平台 DB `status=Revoked` + 指纹白名单精确匹配实现即时阻断，因此即使 CRL 分发延迟也不会放行已吊销证书，因为证书必须命中 DB 中 `Active` 指纹记录）。这是“DB 登记指纹白名单”相对纯链验证的核心安全优势，必须在设计文档和评审中强调。
- **主动断连**：`IngestionHost` 维护 `ConnectionRegistry`（按 `CredentialId`、`GatewayId` 索引当前 `IHttpContext` 长连接/SignalR/流式请求取消令牌）；`DimseHost` 维护 `AssociationRegistry`（按客户端证书指纹/ `CredentialId` 索引活跃 `IDicomAssociation`）。吊销事件通过 PG `NOTIFY`/`LISTEN` 或 Outbox 低延迟事件广播到各 Host 实例 → 各实例触发对应连接的 `CancellationTokenSource.Cancel()` 与 DIMSE `Association.Release/Abort`（紧急吊销用 Abort 立即断开）。
- **HTTPS mTLS 终止点要求**：生产默认 `IngestionHost` 直接终止 mTLS（Ingress TLS Passthrough，或在 Host 同 Pod 的 localhost 可信 sidecar 终结并由 mTLS/Unix Socket 保护内部跳）；若由 Ingress 终止 mTLS，必须配置只接受 Ingress 来源 IP 的内网监听，且客户端证书指纹头仅由 Ingress 覆写（删除外部客户端同名头），否则属于 P0 认证绕过风险。

---

## 6. BYOS StorageProfile、ObjectKey 与密钥隔离

### 6.1 Profile 归属与凭据保护

- `StorageProfile` 强制包含 `tenant_id`（`NOT NULL`）并启用 RLS + `FORCE RLS`；唯一约束 `(tenant_id, name)`；默认写入 Profile 部分唯一索引 `(tenant_id) WHERE default_for_new_objects = true AND status = 'Active'`（每个 Tenant 最多一个默认新对象 Profile，允许多个只读/历史 Profile 用于迁移读取）。
- Profile 上显式指定路由：入库上传使用上传发起时该 Tenant 的默认 `Active` Profile 并在 `IngestionInstance` 固定记录所用 `storage_profile_id`；Profile 后续切换默认不 retroactive 改变已接收对象的归属。跨 Profile 读取按对象自身记录的 `storage_profile_id` 查找（前提是该 Profile 仍 `ReadEnabled` 且属于同一 Tenant）。
- 凭据只存 `credential_secret_ref`（如 `vault://kv/data/cvna/tenants/{tenantId}/profiles/{profileId}` 或 KMS 加密引用的 Secret 版本 ID）。数据库迁移脚本与种子数据绝不写入真实 Secret Access Key。Provider 客户端 SDK 的 `HttpClient`/凭证缓存按 `(storageProfileId, secretVersion)` 隔离，禁止全局静态单一 S3 客户端同时服务多租户不同凭据造成串用（凭证轮换时按版本失效旧客户端并优雅关闭）。
- 最小 IAM 权限基线（写入 `BYOS` 配置手册，M1 验证）：医院提供的 S3 凭据只授予**本医院指定 Bucket** 指定前缀（或桶级按客户安全偏好）的 `s3:PutObject`、`s3:GetObject`、`s3:AbortMultipartUpload`、`s3:ListMultipartUploadParts`、`s3:CreateMultipartUpload`，以及清单核对所需的最小 `s3:ListBucket`（限定 `prefix` 条件）；`s3:DeleteObject` 仅授予 Orphan GC / Lifecycle 执行角色或按前缀条件受限，普通上传运行凭证是否拥有 Delete 权限在威胁模型中权衡（推荐：上传与读取凭证**不授予** DeleteObject，GC 使用独立受限凭证执行删除，降低应用被入侵后批量删桶风险——作为基线建议写入 M1 验证项）。

### 6.2 ObjectKey 校验算法规则

- 生成时机：阶段①短事务内由服务端生成 `objectId = Guid.NewGuid()`（或 UUIDv7，项目统一 UUIDv7 便于索引局部性且无 PHI），`objectKey` 由服务端根据该 Profile 的 `profileKeyPrefix` 与当前上下文 `TenantId` 拼接。
- `profileKeyPrefix` 校验正则/逻辑（只允许安全字符集）：`^$|^[A-Za-z0-9][A-Za-z0-9/_-]*/$`（为空或字母数字开头、后续仅字母数字/`/`/`_`/`-` 且以单个 `/` 结尾）；额外拒绝包含 `..` 子串、连续 `//`、以 `/` 单独开头、长度超过 128 字符或控制字符的值。拼接后再次断言 `objectKey.StartsWith(prefix, StringComparison.Ordinal)` 且 `objectKey` 包含 `/tenants/{tenantId:D}/objects/{objectId}` 且不含 `..`。
- 客户端（含 Gateway）请求头/Body 若提交 `objectKey`、`bucket` 字段 → 忽略并记录契约警告或按严格模式返回 `400`（OpenAPI 声明 `additionalProperties: false` 时由请求模型校验直接返回 `400`，推荐 OpenAPI 对写接口统一 `additionalProperties: false` 防注入意外字段）。

### 6.3 信封加密 AAD 与跨对象替换防护

- 若 Profile `encryption_mode = EnvelopeAesGcm`：DEK 由 KMS `GenerateDataKey` 生成（返回明文 DEK 仅在内存中使用并用后立即清零，密文 DEK `encryptedDataKey` 存 `StorageObject`），加密 `nonce`（12 字节随机）与 `tag` 存表；`AAD = UTF8("cvna:v1:" + tenantId + ":" + storageProfileId + ":" + objectId)`。读取解密时必须同时提供相同 `tenantId`（当前 RLS 上下文）与 `storageProfileId`/`objectId` 作为 AAD，任何跨租户搬运密文的行为都会因 AAD 或认证标签失败抛异常（`TC-STO-013`）。
- 若 `encryption_mode = SseKms`：使用指定 KMS Key ARN 的 SSE-KMS 并校验 Bucket Policy 强制 SSE-KMS（拒绝非加密 Put）；对象元数据仍记录 KMS KeyId，读取按云端解密处理但保留流式 SHA-256 复核（SHA-256 仍对规范 Part 10 明文字节计算）。

---

## 7. 缓存、后台任务、Q/R 主体与防枚举隔离

### 7.1 缓存键与吊销失效

- 所有缓存键统一结构：`cvna:{env}:{cacheSchemaVersion}:t:{tenantId}:<domain>:<key>`；平台级缓存（如 OIDC 公钥 JWKS）显式以 `platform` 命名空间前缀，禁止与普通租户缓存混用。不使用原始 `PatientID`/`PatientName` 作缓存键（检索条件缓存键用规范化哈希且默认不缓存含 PHI 的结果集，仅缓存用户权限映射/证书元数据等非患者数据）。
- 权限与凭证缓存值：`Membership` 状态/权限点集合缓存 TTL ≤ 30s；`GatewayCredential`/`Gateway` 状态缓存 TTL ≤ 30s。主动失效：成员停用、角色变更、Gateway 暂停、证书吊销在提交 DB 事务后同步删除对应缓存键并（对证书/Gateway 停用）发送跨实例失效通知与断开连接。测试必须同时证明：①主动失效接口返回后新请求立即拒绝（`≤ 5s` 内生效目标）；②模拟主动通知丢失时 ≤ 30s TTL 后仍收敛拒绝。

### 7.2 后台 Worker 与 Envelope 隔离

- Outbox/Job Envelope 必填：`eventId`（或 `jobId`）、`eventType`、`schemaVersion`、`tenantId`、`aggregateId`、`correlationId`、`occurredAt`、`payloadSha256`、`payload`。
- 消费者伪流程：①Inbox 查 `(consumerName, eventId)` 是否已处理（同事务）；②读取 Envelope `tenantId` 与聚合记录 `tenant_id` 是否一致（不一致直接抛安全异常进 DLQ 并告警，绝不继续）；③开启 DB 事务并 `SET LOCAL app.tenant_id = envelope.tenant_id`；④执行业务处理（读取对象存储时再次核对 `StorageObject.tenant_id == envelope.tenant_id` 且 Profile 归属相同）；⑤写 Inbox 完成记录并提交。
- 跨租户扫描型任务（如全平台证书到期扫描、全局指标聚合）只允许两类实现：a) 使用 `cvna_platform_ops` 专用连接池且只读非 PHI 聚合字段并记系统审计；b) 先查出活跃 TenantId 列表，然后**逐 Tenant 开独立事务**设 `app.tenant_id` 执行常规逻辑。禁止在 `cvna_app` 连接上设置“全局超级租户变量”扫描所有租户。

### 7.3 Q/R 设备主体与 User Identity 授权（对接 M7）

- `dicom_client_principal` 字段：`id`、`tenant_id`、`name`、`cert_sha256`（唯一）、`calling_ae`（与证书联合绑定，同一证书若允许多个 Calling AE 须逐一预登记关联表，默认一对一）、`status`（`Active`/`Suspended`/`Revoked`）、`allowed_info_models`（如 `StudyRoot`）、`data_scope_policy`（如 `AllTenant` 或按特定科室/AE/项目标签的授权范围规则引用）、`allow_c_get`、`allow_c_move`（默认 `false`）及 `allowed_retrieve_destination_ids`。
- Q/R 每次 Association：验证 TLS 客户端证书 → 匹配 `cert_sha256` 且状态 `Active` → 校验 `Calling AE == 绑定 calling_ae` → 若支持且客户端发起 User Identity 模式，额外验证 User Identity 并将上下文升级为 `UserTenantContext` 叠加策略（两者取交集，更严格）；若仅设备模式，则 `principal_type=Device`，`principalId = dicom_client_principal.id`，审计中 `UserId` 为 NULL（**不填**默认管理员或伪造医生 ID）。AE Title 与来源 IP 永不单独放行。

### 7.4 资源定位与防枚举响应策略

- 默认策略：**对资源型 URL 中不存在的 ID 或存在但不属于当前上下文/权限的 ID，统一返回 `404 Not Found`**（响应体使用统一 Problem Details 格式，不泄露“资源存在但你没权限”与“资源不存在”的差异）；对“明确需要知道操作不被允许的自身集合操作”（如对本人提交的导出做自批、越权角色尝试管理成员这类不依赖猜测资源 ID 的动作）返回 `403 Forbidden` + 稳定业务错误码。
- 例外：`/api/v1/gateway/*` 中 Gateway 用自己的证书请求另一个 Gateway 的 `sessionId`/`transactionUid` → 同样 `404`（并记安全审计 `cross_tenant_resource_probe`）。所有 `404` 防枚举拒绝记录安全审计（含当前 `principalId`、请求路由模板、目标 ID 哈希/内部值于受控审计字段、`correlationId`），但高频扫描触发按主体限流与告警（防日志洪泛 DoS，超限返回 `429`）。

---

## 8. `MT1`–`MT7` 工作包到里程碑与任务的映射

`MT*` 仅为多租户工作包标签，不占用主里程碑号。与 [04 工作台账](dev/04_工作台账与任务分解.md) 100 项基线任务的对应关系：

| 标签 | 工作包内容 | 主里程碑 | 对应主台账任务 ID | 核心验证用例 |
|---|---|---|---|---|
| `MT1` | Tenant/Membership/RBAC 基础表、`TenantContext` 分型接口、RLS 策略模板与拦截器机制 | `M0`（机制）/ `M2`（业务表与流程） | `CVNA-M0-T03`、`CVNA-M0-T04`、`CVNA-M2-T01`、`CVNA-M2-T02` | `TC-MT-001`~`TC-MT-009` |
| `MT2` | 用户 OIDC 登录、六角色权限矩阵、成员停用与缓存失效 | `M2` | `CVNA-M2-T02`、`CVNA-M2-T03`、`CVNA-M2-T10` | `TC-MT-009`~`TC-MT-010`、`TC-MT-016` |
| `MT3` | Gateway 注册、Enrollment Token、CSR/CA、轮换、恢复与吊销断连 | `M2` | `CVNA-M2-T04`~`CVNA-M2-T08` | `TC-PKI-001`~`TC-PKI-016` |
| `MT4` | `StorageProfile` 单租户归属、ObjectKey 规范化、凭据引用与加密 AAD | `M1` | `CVNA-M1-T01`、`CVNA-M1-T03`、`CVNA-M1-T05`、`CVNA-M1-T06` | `TC-MT-020`、`TC-STO-001`~`TC-STO-006`、`TC-STO-013` |
| `MT5` | 后台 Worker Envelope `tenantId` 恢复、Inbox 幂等与跨模块事务上下文 | `M0`（原语）/ `M3`（业务链） | `CVNA-M0-T05`、`CVNA-M3-T07`、`CVNA-M3-T08` | `TC-MT-017`、`TC-ING-017`~`TC-ING-019` |
| `MT6` | 门户/检索/DICOMweb/Q/R 资源权限、PHI 字段最小化、审计 | `M5`/`M6`/`M7` | `CVNA-M5-T03`、`CVNA-M5-T08`、`CVNA-M6-T08`、`CVNA-M7-T01`、`CVNA-M7-T03` | `TC-MT-016`、`TC-MT-019`、`TC-RET-002`、`TC-SEC-002` |
| `MT7` | 平台跨租户受控运维（`PlatformTenantContext`、审批工单、独立角色、全审计） | `M2`（机制）/ `M9`（演练） | `CVNA-M2-T09`、`CVNA-M9-T02` | `TC-MT-014`、`TC-MT-015` |

---

## 9. 安全测试矩阵与 Definition of Done

### 9.1 必测负向与边界场景（关联 [02](dev/02_测试与验证总体计划.md)）

| 测试组 | 核心场景 | 必过用例 ID（示例锚点） | 通过标准 |
|---|---|---|---|
| RLS 与连接池 | 表 owner/BYPASSRLS 配置漂移、无上下文查询、跨事务残留、恶意 `SET` 尝试 | `TC-MT-001`~`TC-MT-006` | 配置漂移启动自检失败阻断启动；无上下文 0 行；0 跨租户泄漏 |
| 用户越权 | 改 Header/Query/Body `tenantId`、伪造 MembershipId、跨租户读 Study/Batch/Export ID、普通用户调管理 API | `TC-MT-007`~`TC-MT-016`、`TC-MT-019` | 100% 拦截（资源定位默认 `404`）、审计记录 100% |
| 机器身份越权 | 用户 Token 调 `/api/v1/gateway/*`、Gateway 证书调用户管理接口、Gateway A 读 Gateway B 的 Session/Intent、Header 伪造 `X-Client-Cert` | `TC-MT-011`~`TC-MT-013`、`TC-SEC-001` | 100% 拦截；外部直连伪造证书头无效 |
| Enrollment/PKI | 并发抢 Token、过期 Token、重放 Token、坏 CSR 不消费 Token、坏 EKU/SAN、Issuer+Serial 撞库、过期 renew、吊销断连 | `TC-PKI-001`~`TC-PKI-016` | 并发仅 1 成功；坏 CSR 后 Token 仍可用；撞库拒绝；吊销新请求立即拒且存量连接断开 |
| 平台跨租户 | 无工单号/审批人=操作人/非平台角色构造 `PlatformTenantContext` | `TC-MT-014`、`TC-MT-015` | 100% 拒绝；合法路径全审计且使用独立 DB 角色 |
| BYOS/密钥隔离 | 跨租户读 Profile、伪造完整 ObjectKey、前缀 `../` 穿越、密文跨对象搬运改 AAD、ETag 冒充哈希 | `TC-MT-020`、`TC-STO-002`~`TC-STO-005`、`TC-STO-011`、`TC-STO-013` | 100% 拦截或解密认证失败；无明文 Secret 落库 |
| Worker 与缓存 | Envelope `tenantId` 与业务实体不符、Inbox 重放、TTL 失效收敛 | `TC-MT-017`、`TC-MT-018`、`TC-ING-019` | 归属不符进 DLQ 不处理；副作用不重复；≤ 30s 收敛 |

### 9.2 Definition of Done（多租户范围）

1. 全部 `MT1`–`MT7` 在对应里程碑验收：M2 准出（`X2`）时 `MT1`/`MT2`/`MT3`/`MT5`（原语）/`MT7`（机制）完成并通过上表全部测试；M1 `X1` 时 `MT4` 的 Profile/Key/加密隔离测试通过。
2. 所有租户业务表具备 `tenant_id NOT NULL`、启用且 `FORCE` RLS、显式角色 Policy（无 `PUBLIC` 宽松策略）、`tenant_id` 前导索引与必要的 `(tenant_id, id)` 复合外键；CI 自动检查覆盖率 100%（无漏配表白名单私自扩充）。
3. 代码库无“以客户端传入 `tenantId` 直接建立上下文”“仅靠页面隐藏做权限”“以 Issuer+Serial 或指纹任一匹配放行”“私钥上传/明文 Secret 入库”“`IgnoreQueryFilters` 无审批散落”五类反模式（静态扫描 + Code Review 清单双重确认）。
4. 六用户角色权限矩阵实测结果与第 2.2 节 100% 一致，输出角色×资源×操作测试报告（`docs/verification/m2-rbac-rls-matrix-report.md`）。
5. 平台跨租户操作 100% 有审批工单号、独立连接角色、原因码与审计记录，演练吊销/成员停用缓存失效与存量连接断开实测时延达标并归档。

### 9.3 跨医院共享（`ShareGrant`）显式排除规则（ADR-011）

- V1.0 不建 `ShareGrant` 表、不写相关 EF Migration、不注册相关 DI 服务、不暴露 `/shares` 或 `/share-grants` 路由、不开放跨租户 RLS 读取策略。跨医院共享仅保留未来独立 ADR 与威胁建模入口。
- CI 在 M8（或从 M2 起每次 schema 迁移审查）增加负向检查：`pg_tables` 与 OpenAPI 路径中不得出现 `share_grant`/`share-grants` 实体；任何试图以“共享”为由给某条 RLS Policy 加跨租户 OR 条件的迁移，直接触发安全审查阻断（`CR-ADR` 级别变更）。
- 医疗机构确有跨院会诊/转诊查看需求时，V1.0 建议由医院在其院间现有安全机制或经授权人工流程处理，不在 Cloud VNA V1.0 内临时绕过租户边界。


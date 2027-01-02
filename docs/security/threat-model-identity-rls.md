# 身份、租户隔离与 PKI 威胁模型（M2）

- 版本：v1.0（Draft）
- 日期：2027-01-02
- 范围：OIDC/成员身份上下文、六角色 RBAC、租户 RLS 与全局过滤、Gateway 注册/Enrollment Token、机器证书生命周期、Ingestion mTLS/限流、平台跨租户审批上下文。
- 方法：STRIDE + 数据流/信任边界分析；控制项映射到源码、迁移与自动化测试证据。
- 编制说明：本文件由单一执行人在无外部安全评审环境下编制，**独立安全负责人签署栏保持空白（____），不得由执行人自签或伪造签署**。

## 1. 资产与信任边界

| 资产 | 说明 | 主要边界 |
|---|---|---|
| 租户业务数据（成员、Gateway、证书、后续 PHI 索引） | 必须租户隔离 | 浏览器/API → ApiHost → PostgreSQL RLS |
| 身份令牌与成员上下文 | OIDC Token、Membership、权限集合 | IdP/浏览器 → Identity → Application |
| Enrollment Token | 一次性注册凭证，仅存哈希 | 运维签发 → Gateway 注册 |
| 机器证书与私钥 | 服务端仅存公开证书 DER/指纹；私钥仅 Gateway 本地 | Gateway ↔ IngestionHost mTLS |
| 平台运维上下文 | 跨租户限时访问，需双人审批与审计 | 平台运维 → ApiHost/DB `cvna_platform_ops` |
| 审计事件 | 成功与拒绝尝试全量留痕 | 应用服务 → 审计 sink/存储 |

信任边界：①公网/浏览器与 ApiHost；②Gateway 与 IngestionHost TLS 边界；③应用连接到 PostgreSQL（`cvna_app`/`cvna_worker`/`cvna_platform_ops` 独立角色）；④平台运维与普通租户控制面。

## 2. STRIDE 威胁分析与控制

| 威胁类别 | 威胁场景 | 控制措施（映射） | 验证证据 |
|---|---|---|---|
| **Spoofing 身份伪造** | 伪造 OIDC Token、伪造 Membership、伪造 `X-Client-Cert` 头或仅凭 Issuer+Serial 冒充 Gateway 证书 | OIDC 签名/issuer/audience/nonce 严格校验（`OidcJwtValidator`）；Membership 必须有效且 Active（`UserTenantContextFactory`）；Ingestion 仅信任 TLS 客户端证书 DER SHA-256 精确指纹并移除伪造头（`GatewayMtlsMiddleware`/`GatewayMtlsAuthenticator`），禁止 Issuer/Serial 回退 | `t02-s01`/`t02-s02`、`t08-s01`、`t08-s02`；`TC-MT-009`、`TC-PKI-008/009` |
| **Tampering 篡改** | 篡改 header/body `tenantId`、篡改 JWT 载荷、篡改 Outbox Envelope 租户、篡改证书 DER/指纹 | 上下文候选 tenantId 仅作候选并强制 Membership 归属校验（`HttpTenantContextResolver`/`UserTenantContextFactory`）；DbContext 全局过滤 + 事务级 `set_config('app.tenant_id', ..., true)` RLS；Envelope 租户不一致进入 DLQ；证书 DER 指纹精确比对且校验状态/有效期/重叠窗口 | `t01-s03`、`t02-s02`、`t08-s01`、`t07-s01`；`TC-MT-007/008/017`、`TC-PKI-009/011` |
| **Repudiation 抵赖** | 平台运维越权操作后否认、审批自批或审计缺失 | `PlatformAccessTicketService` 实现平台访问工单双人审批（禁止 `Approver == Requester`，领域+服务双重校验）；每次申请/审批/拒绝/撤销/上下文校验成功与拒绝均写 `PlatformAccessAuditEvent`，拒绝尝试 `SecurityAlert=true`；数据库 append-only 审计表（M0 原语） | `t09-s03`/`t09-s04`、`platform-access-negative-summary.json`；`TC-MT-014/015`、`TC-SEC-009` |
| **Information Disclosure 信息泄露** | 跨租户读取成员/Gateway/证书、平台角色绕过 RLS、错误响应泄漏 SQL/栈/指纹、侧信道枚举 | 所有租户表 `ENABLE+FORCE ROW LEVEL SECURITY` + `tenant_isolation_policy`；`cvna_platform_ops` 独立 `NOBYPASSRLS` 角色且最小表权限，平台策略要求 `app.tenant_id`+`app.platform_ops='on'`+`app.platform_ticket`；`platform_ops_policy` 仅授权工单表/证书表；标准 `problem+json` 仅返回稳定错误码与通用描述；管理页面跨租户资源 404 | `t09-s02`、`t08-s02`/`t08-s03`、`t10-s03`、`TC-MT-016`、`TC-SEC-018` |
| **Denial of Service 拒绝服务** | Gateway 高频请求耗尽资源、证书吊销后继续连接、限流缺失 | `GatewayRateLimiter` 按租户与 `(租户,Gateway)` 两级固定窗口限流并返回 `429`/`Retry-After`；吊销即时断开受影响连接并主动失效缓存，TTL 硬上限 30s 兜底；TLS 1.2 ECDHE/TLS 1.3 基线拒绝弱套件 | `t08-s02`/`t08-s03`、`t07-s03`；`TC-PKI-013/014/015`、`TC-SEC-015` |
| **Elevation of Privilege 权限提升** | 六角色越权、缓存未失效继续使用旧权限、平台运维自批/无工单/过期工单/权限升级、Enrollment Token 重放或并发双花 | 26 权限点×6 角色矩阵由服务端独立鉴权（前端隐藏不替代服务端）；权限缓存主动失效 + TTL≤30s；平台工单限时（≤4h）+ 目标租户/操作人/审批人/权限子集校验；Enrollment Token 仅存哈希 + 事务内条件 UPDATE 原子消费（50 并发仅 1 成功）；管理页操作按钮按能力隐藏且 POST 处理器独立鉴权 | `t01-s02`/`t01-s04`、`t03-s01`–`t03-s03`、`t05-s01`–`t05-s03`、`t09-s01`–`t09-s04`、`t10-s03`；`TC-MT-010/014/015/018/019`、`TC-PKI-001`–`004` |

## 3. 关键攻击路径与残余风险

1. **Gateway 证书私钥保护**：服务端不存储私钥，证书签发只接受 CSR；但真实 Gateway 密钥生成/HSM 存储与外部 CA 联调依赖 `XGW-003`/`XGW-004`，尚未回传结果，残余风险为**外部联调待验证**。
2. **真实 TLS 握手矩阵**：TLS 1.2/1.3 策略与弱套件拒绝已通过策略/中间件单元测试与 Kestrel 配置验证；真实 OpenSSL 对端握手、证书吊销链校验（CRL/OCSP）与 mTLS 端到端联调待 M4/M7 环境，残余风险为**运行态验证待补**。
3. **平台运维生产隔离**：`cvna_platform_ops` 角色属性/最小权限/RLS 已在本地 PostgreSQL 16 验证；生产连接池隔离、运行态 `pg_stat_activity` 审计与外部渗透测试（`TC-SEC-009`）待 M9/部署环境，残余风险为**运行态待复核**。
4. **后续接口面**：M2 已验证控制面核心与中间件；Gateway 会话/Intent 端点（M3）、DICOM AE 绑定（M4）、PHI 字段级最小化与资源防枚举 404（M5）需在对应里程碑复测矩阵中的 `Pass-Control` 用例。
5. **外部 IdP/CA 等价性**：本地 OIDC 等价 IdP 与本地测试 CA 用于自动化测试，不等同生产 Keycloak/HSM/外部 CA；生产接入需重新执行对应证据并归档。

## 4. 签署栏（不得代签）

| 角色 | 姓名 | 签署结论 | 日期 |
|---|---|---|---|
| 独立安全负责人 | ____ | ____ | ____ |
| 平台运维负责人 | ____ | ____ | ____ |
| 架构负责人 | ____ | ____ | ____ |

> 单执行人限制说明：本次仅由执行人完成威胁模型编制与本地等价验证，未获得独立安全评审人签署；上述签署栏故意保持空白，不得视为已签署或已通过外部安全评审。

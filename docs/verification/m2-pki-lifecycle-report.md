# M2 PKI 与 Gateway 证书生命周期验证报告

- 日期：2027-01-02
- 里程碑：M2（身份与访问控制）
- 范围：Enrollment Token、CSR 校验、证书签发/激活、轮换重叠、过期恢复双人审批、吊销与连接断开、Ingestion mTLS 与限流。
- 环境：本地等价环境（本地测试 CA、内存/真实 PostgreSQL 16）；外部 `XGW-003`/`XGW-004` 未回传，未伪造外部联调结果。

## 1. 生命周期阶段与实测证据

| 阶段 | 实现与控制 | 验证结果 | 证据 |
|---|---|---|---|
| Enrollment Token 签发与存储 | 仅存 SHA-256 哈希；明文格式 `cvna_enr_v1.<tenantId>.<base64url(32B)>`，仅签发响应返回一次；RLS 按租户隔离 | 哈希/明文/租户格式断言通过；DB 不落明文 | `artifacts/m2/t05-s01-enrollment-token-hash.md` |
| Token 原子消费与重放 | 事务级 `set_config('app.tenant_id',...,true)` + 条件 `UPDATE ... RETURNING`；过期/伪造/撤销/已消费全部拒绝；真实 PG 50 并发仅 1 次成功 | 50 并发成功 1、失败 49；重放 0 次签发；证据 `token-race-50-result.json` | `artifacts/m2/t05-s02-enrollment-token-atomic-consume.md`、`t05-s03-token-race-evidence.md` |
| CSR 校验 | ASN.1 解析与严格验签；RSA≥3072 / ECDSA P-256/384/521；clientAuth EKU；唯一 SAN URI `urn:cloudvna:gateway:<gatewayId>`；坏 CSR 不消费 Token | 非法密钥/签名/EKU/SAN 全部拒绝；坏 CSR 后 Token 仍可消费 | `artifacts/m2/t06-s01-csr-validation.md` |
| 证书签发与凭证存储 | 本地测试 CA（内存 RSA 3072 根）签发；凭证表仅存公开证书 DER/指纹/状态/有效期，无任何私钥字段；跨模块原生外键；RLS | 私钥字段不存在；待激活凭证不可用；DB 仅存 DER/指纹 | `artifacts/m2/t06-s02-ca-issuance-credential-store.md` |
| 激活状态机 | `PendingActivation → Active` 事务内原子迁移（条件 UPDATE），重复激活幂等返回已激活，仅 1 条审计 | 状态机与并发幂等通过；审计唯一 | `artifacts/m2/t06-s03-certificate-activation-state-machine.md` |
| 证书轮换 | `certificate.rotate` 权限；旧证必须 Active；CSR 绑定同 Gateway；重叠窗口 0–30 天默认 7 天；旧证 `OverlapUntil=min(now+overlap, NotAfter)`；新证 `PendingActivation` 且 `SupersedesCredentialId=old.Id`；历史保留 | 窗口内新旧均可用、窗口结束旧证拒绝；未授权/超窗/错 CSR/不存在凭证拒绝 | `artifacts/m2/t07-s01-certificate-rotation.md` |
| 过期恢复与双人审批 | 仅过期证书可申请；`certificate.issue` 独立审批，禁止自批；签发新证 `PendingActivation`，旧证 `Superseded`，旧 `NotAfter` 不变；记录审批人/时间/原因/新凭证 | 未过期申请拒绝；自批/自拒拒绝；独立审批后新证签发且旧有效期不延长；重复处理拒绝 | `artifacts/m2/t07-s02-expired-recovery-approval.md` |
| 吊销与连接断开 | `certificate.revoke` 权限；按租户隔离；仅断开 `(tenantId, credentialId)` 受影响连接；主动失效缓存 ≤5s，TTL 硬上限 30s 兜底；吊销后新连接立即回源拒绝 | 4 条受影响连接全断且 `<5s`；其他租户/凭证 0 误伤；主动失效立即拒绝；TTL 30s 收敛；跨租户拒绝 | `artifacts/m2/t07-s03-revocation-disconnect.md` |
| Ingestion mTLS 指纹匹配 | 仅读取真实 TLS 客户端证书 DER SHA-256，64 位小写十六进制精确匹配；无 Issuer/Serial 回退或 OR 匹配；移除伪造 `X-Client-Cert` 头；状态/有效期/重叠窗口检查 | 同 CA 未登记证书 100% 拒绝；同 Issuer+Serial 克隆证书拒绝；静态扫描无回退；状态拒绝矩阵通过 | `artifacts/m2/t08-s01-mtls-fingerprint-middleware.md` |
| 限流与 TLS 基线 | 租户+Gateway 两级固定窗口限流；`429` + `Retry-After`；`problem+json` 通用错误不泄漏内部细节；TLS 仅 1.2（ECDHE）/1.3，拒绝弱套件与纯 RSA 密钥交换；Kestrel `SslProtocols=Tls12\|Tls13` | 限流/恢复/隔离断言通过；错误体脱敏；TLS 策略矩阵通过；7 项负向集成 7/7 通过 | `artifacts/m2/t08-s02-rate-limit-problem-response.md`、`t08-s03-mtls-rate-limit-negative-evidence.md` |
| 生命周期负向矩阵 | 8 项负向场景：未授权轮换/恢复、跨租户吊销、自批、错误 Gateway CSR、重签待激活、旧历史保留、吊销后不可用 | 8/8 通过，P0/P1=0；证据 `pki-lifecycle-negative-summary.json` | `artifacts/m2/t07-s04-lifecycle-negative-evidence.md` |

## 2. 权限、租户与审计断言

- 未授权轮换/恢复/吊销均抛 `CertificateLifecycleAuthorizationException`（403）；跨租户吊销抛 `KeyNotFoundException`（不泄露存在性）；自批抛 `CertificateRecoverySelfApprovalException`（403）。
- 证书凭证/恢复请求表均启用 `ENABLE+FORCE RLS` 与 `tenant_isolation_policy`；`platform_ops_policy` 仅对 `cvna_platform_ops` 开放且需工单绑定，平台角色仅 `SELECT/UPDATE`（无 `DELETE`）。
- 吊销原因、吊销时间、审批人/时间/决策原因、连接断开记录均写入实体/注册表/审计 sink；吊销后缓存主动失效与 TTL 兜底双路径验证。

## 3. 证据边界与未决外部依赖

1. **外部 Gateway/CA 联调未回传**：`XGW-003`（证书签发/轮换/吊销端到端）与 `XGW-004`（Gateway 真实连接断开与 mTLS 握手）仍为外部阻塞项；本地测试 CA 与内存连接注册表不等同真实 Gateway/HSM/外部 CA。
2. **真实 TLS 握手矩阵**：TLS 1.2/1.3 策略、弱套件与中间件行为通过单元/适配器测试与 Kestrel 配置验证；真实 OpenSSL 对端握手与 CRL/OCSP 吊销链校验待 M4/M7 环境补充。
3. **API 契约字段**：证书申请 REST 的 `additionalProperties:false` 与禁止 `privateKey` 字段属 M3 契约实现；M2 已在 CSR/领域/存储层保证服务端不接收也不存储私钥。

结论：M2 PKI 生命周期与 Ingestion mTLS/限流控制在本地等价环境完成实现与验证，负向矩阵 P0/P1=0；外部联调与独立安全签署待补齐，未伪造通过。

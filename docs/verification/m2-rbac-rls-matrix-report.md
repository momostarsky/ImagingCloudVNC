# M2 角色-资源-操作 RBAC 与 RLS 矩阵报告

- 日期：2027-01-02
- 里程碑：M2（身份与访问控制）
- 范围：26 个权限点 × 6 角色矩阵；PostgreSQL RLS 策略覆盖与平台运维独立角色；证据索引见 [m2-evidence-manifest.json](m2-evidence-manifest.json)。
- 环境：本地等价环境（真实 PostgreSQL 16 容器 + 单元/架构测试）；外部 `XGW-003`/`XGW-004` 未回传，详见 [m2-gate-review.md](m2-gate-review.md)。

## 1. 角色-资源-操作权限矩阵（实测）

图例：`Y`=允许，`—`=拒绝（服务端独立鉴权）。矩阵由 `PermissionCatalog` / `RolePermissionMatrix` 定义，`TenancyRbacModelTests` 与 `AdminPortalTests` 验证。

| 资源 | 操作 / 权限点 | PlatformAdmin | HospitalAdmin | Doctor | Technician | Researcher | Auditor |
|---|---|---|---|---|---|---|---|
| Study/Series 元数据 | 检索 `study.search` | — | Y | Y | Y | Y | Y |
| Study/Series 元数据 | 读取 `study.read` | — | — | Y | Y | Y | — |
| Study 影像 | 下载 `study.download` | — | — | Y | — | — | — |
| Instance 元数据 | 读取 `instance.read` | — | — | Y | Y | — | — |
| Instance 像素 | 下载 `instance.download` | — | — | Y | — | — | — |
| Series 影像 | 下载 `series.download` | — | — | Y | — | — | — |
| Manifest | 读取 `manifest.read` | Y | Y | Y | Y | Y | Y |
| Manifest | 校验 `manifest.verify` | Y | Y | — | Y | — | Y |
| 导出申请 | 创建 `export.create` | — | — | Y | — | Y | — |
| 导出申请 | 下载已批准包 `export.download` | — | — | Y | — | Y | — |
| 导出申请 | 审批 `export.approve` | — | Y | — | — | — | — |
| 审计记录 | 查询 `audit.read` | Y | Y | — | — | — | Y |
| 审计记录 | 导出 `audit.export` | Y | — | — | — | — | Y |
| 租户成员 | 查看 `member.read` | Y | Y | — | — | — | — |
| 租户成员 | 管理成员与角色 `member.manage` | Y | Y | — | — | — | — |
| Gateway | 查看 `gateway.read` | Y | Y | — | Y | — | — |
| Gateway | 管理注册/暂停恢复 `gateway.manage` | Y | Y | — | — | — | — |
| Gateway 证书 | 查看 `certificate.read` | Y | Y | — | — | — | — |
| Gateway 证书 | 签发 `certificate.issue` | Y | Y | — | — | — | — |
| Gateway 证书 | 轮换 `certificate.rotate` | Y | Y | — | — | — | — |
| Gateway 证书 | 吊销 `certificate.revoke` | Y | Y | — | — | — | — |
| 存储配置 | 查看 `storage.read` | Y | Y | — | — | — | — |
| 存储配置 | 管理 `storage.manage` | Y | Y | — | — | — | — |
| 存储承诺 | 管理 `sc.manage` | Y | Y | — | — | — | — |
| 租户配置 | 管理 `tenant.manage` | Y | — | — | — | — | — |
| 平台跨租户运维 | 受控运维 `platform.operate`（需双人审批工单） | Y | — | — | — | — | — |

管理页面可见性实测：`HospitalAdmin` 可见成员/Gateway/证书管理页与操作能力；`Doctor` 访问三页均返回 `ForbidResult`（403），POST 操作处理器独立拒绝；跨租户资源详情统一 `NotFoundResult`（404）；无认证上下文拒绝。

## 2. 租户隔离与 RLS 策略矩阵（真实 PostgreSQL 16）

| 表 | 租户隔离策略 | 平台策略 | 运行时角色权限 | 验证证据 |
|---|---|---|---|---|
| `tenancy.tenant` / `membership` / `role_assignment` / `role` / `role_permission` | `tenant_isolation_policy`（USING+WITH CHECK） | — | `cvna_app`/`cvna_worker` 受策略约束；无 `PUBLIC` | `t01-s03-rls-global-filter.md`、`TenancyRbacRlsTests` |
| `storage.*` | `tenant_isolation_policy` | — | 同上 | `t01-s03`、M0 证据 |
| `gateways.gateway` / `calling_ae_binding` / `gateway_callback_profile` / `enrollment_token` | `tenant_isolation_policy`（ENABLE+FORCE） | — | `cvna_app`/`cvna_worker` | `t04-s04`、`GatewaysRlsTests`、`EnrollmentTokenRlsTests` |
| `identity.certificate_credential` | `tenant_isolation_policy` | `platform_ops_policy` TO `cvna_platform_ops`（需 `app.tenant_id`+`app.platform_ops='on'`+`app.platform_ticket`） | 平台角色仅 `SELECT, UPDATE`，无 `DELETE` | `t06-s04`、`CertificateCredentialRlsTests`、`PlatformAccessRlsTests` |
| `identity.certificate_recovery_request` | `tenant_isolation_policy` | — | `cvna_app`/`cvna_worker` | `t07-s02`、迁移回归 14 个迁移 |
| `tenancy.platform_access_ticket` | `tenant_isolation_policy` | `platform_ops_policy` TO `cvna_platform_ops` | 平台角色仅 `SELECT, INSERT, UPDATE`，无 `DELETE`；`cvna_app` 写平台工单被 `42501` 拒绝 | `t09-s02`、`PlatformAccessRlsTests` |

独立角色实测（`cvna_platform_ops`）：`rolsuper=false`、`rolbypassrls=false`、`rolcreatedb=false`、`rolcreaterole=false`；拥有业务表数量 0；无 GUC 0 行、仅租户+平台标志 0 行、绑定租户+平台标志+工单号可见 1 行、切换租户 0 行；`tenancy.membership`/`storage.storage_profile` 无 `SELECT` 权限，`storage` schema 无 `USAGE`。

## 3. 负向用例与结论

- 全量矩阵 32 项（`TC-MT-007`–`019`、`TC-PKI-001`–`016`、`TC-SEC-009/015/018`）均已映射到自动化测试与证据，无遗漏、无重复；其中 20 项 `Pass`、12 项 `Pass-Control`（控制层已验证，端到端接口/外部联调待 M3/M4/M5/M9 或 `XGW-003`/`XGW-004` 回传）。详见 `docs/verification/artifacts/m2/security/security-test-matrix.json`。
- 负向执行记录：`P0=0`、`P1=0`；首跑/重跑无未关闭高危缺陷；首跑历史缺陷（快照未同步、测试断言/过时枚举等）均已在对应子任务修复并重跑全绿。
- 结论：M2 RBAC 六角色矩阵、租户 RLS 与平台运维最小权限/工单绑定控制已在本地等价环境验证；生产运行态连接池隔离、外部渗透与真实 TLS/CA 联调待外部环境补齐，未伪造通过结论。

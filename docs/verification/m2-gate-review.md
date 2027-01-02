# M2 X2 门禁评审记录

- 日期：2027-01-02
- 里程碑：M2（身份与访问控制）
- 评审类型：X2 门禁评审（工程验证 + 证据完整性）
- 分支：`feat/m1-t05-s01-encryption-contracts`（工作区未提交）
- 评审结论：**工程实现与本地等价验证通过（P0=0、P1=0）；带条件通过，外部联调与独立签署待完成**（不伪造外部签署或外部通过结论）。

## 1. 门禁检查项与结果

| 检查项 | 预期 | 实测结果 | 证据 |
|---|---|---|---|
| M2 子任务完成度 | 37/37 | 37/37 完成并归档（`docs/dev/09_子任务进度表.md`） | 各子任务 artifact §1–§5 |
| 单元测试 | 全绿 | 302/302 通过，0 失败 | `artifacts/m2/test-results/test-summary.json`、`t10-s05-unit-full.log` |
| 架构测试 | 全绿 | 52/52 通过（模块/Host 组合根/持久化规则） | `t10-s05-architecture.log` |
| RLS 集成测试 | 全绿 | 58/58 通过（真实 PostgreSQL 16，含平台角色用例） | `t10-s05-rls.log` |
| S3 契约回归 | 全绿 | 40/40 通过 | `t10-s05-s3-contract.log` |
| X0 回归 | 12/0 | `PASS_COUNT=12 FAIL_COUNT=0` | `t10-s05-x0-regression.log` |
| 治理配置检查 | PASS | `result: PASS` | `t10-s05-governance.log` |
| 代码格式 | 0 变更 | `dotnet format --verify-no-changes` 通过 | `t10-s05-format.log` |
| 构建警告 | 0 Warning / 0 Error | 0/0 | `t10-s05-build.log` |
| 安全负向矩阵 | 无遗漏、P0/P1=0 | 32/32 项映射（20 Pass + 12 Pass-Control），首跑/重跑 P0=0、P1=0 | `artifacts/m2/security/security-test-matrix.json`、`m2-security-test-run.json` |
| RBAC/RLS 矩阵报告 | 完成 | 26 权限点×6 角色 + RLS/平台角色矩阵已实测归档 | [m2-rbac-rls-matrix-report.md](m2-rbac-rls-matrix-report.md) |
| PKI 生命周期报告 | 完成 | Enrollment/CSR/激活/轮换/恢复/吊销/mTLS 全链路证据归档 | [m2-pki-lifecycle-report.md](m2-pki-lifecycle-report.md) |
| 管理页面 | 授权可见、跨租户 404 | 成员/Gateway/证书 Razor Pages + 能力隐藏 + 服务端独立鉴权 + 跨租户 404 | `artifacts/m2/t10-s03-admin-portal-pages.md` |
| 威胁模型 | 六类威胁、映射、签署 | 已编制 [threat-model-identity-rls.md](../security/threat-model-identity-rls.md)，签署栏保持空白 | `artifacts/m2/t10-s04-threat-model.md` |
| 证据清单/哈希 | 完整可核验 | [m2-evidence-manifest.json](m2-evidence-manifest.json) 与 [SHA256SUMS](SHA256SUMS) 已生成并校验 | `artifacts/m2/t10-s05-reports-gate-review.md` |

## 2. 阻塞项、限制与未签署项（诚实记录）

1. **外部 `XGW-003`/`XGW-004` 未回传**：真实 Gateway 证书签发/轮换/吊销联调、真实 TLS 握手与连接断开验证仍为外部阻塞；矩阵中相关用例标记为 `Pass-Control`，未伪造端到端通过。
2. **独立安全签署未完成**：威胁模型签署栏（独立安全负责人/平台运维负责人/架构负责人）保持空白 `____`；单执行人环境不得自签或代签，X2 门禁外部安全评审签署待完成。
3. **后续里程碑接口面**：`TC-MT-011/012/013/016/019`、`TC-PKI-006/016`、`TC-SEC-009/015/018` 等 12 项为控制层 `Pass-Control`；完整 REST/会话/DIMSE/PHI 字段裁剪/生产连接池与外部渗透复核分别待 M3/M4/M5/M9 环境补齐。
4. **等价环境差异**：本地 OIDC 等价 IdP、本地测试 CA、内存审计 sink 与内存连接注册表不等同生产 Keycloak/HSM/外部 CA/append-only 审计存储；生产接入需重跑对应证据。

## 3. 门禁签署栏（不得代签）

| 角色 | 姓名 | 结论 | 日期 |
|---|---|---|---|
| 独立安全负责人 | ____ | ____ | ____ |
| 平台运维负责人 | ____ | ____ | ____ |
| 架构负责人 | ____ | ____ | ____ |
| 执行人（仅工程验证） | ____ | 工程验证通过，外部项待补 | 2027-01-02 |

> 签署说明：本评审记录仅代表执行人完成 M2 工程实现、自动化测试、证据归档与本地等价验证，**不代表外部安全评审或 X2 最终放行已签署**；外部签署完成前 M2 按“工程完成、门禁待签署”管理。

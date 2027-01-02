# Cloud VNA PKI 运维 Runbook（M2 草案）

- 文档版本：`v0.1.0-draft`
- 架构基线：`CVNA-ARCH-1.2.1`
- 日期：2027-01-02
- 状态：`Draft`（M2 本地等价实现配套草案；生产启用前须由独立安全负责人评审并签署，执行人不得代签）
- 关联文档：[04 工作台账](../dev/04_工作台账与任务分解.md) `CVNA-M2-T06`/`T07`、[02 测试与验证总体计划](../dev/02_测试与验证总体计划.md) `TC-PKI-001`–`016`、[03 产物规范](../dev/03_里程碑产物验证与输出文档规范.md)
- 脚本目录：[tools/pki](../../tools/pki)

> **安全边界声明**：本 Runbook 与脚本仅面向本地等价测试/演练。任何真实 CA 私钥必须托管于 HSM/KMS 或离线受控 CA 设备，**禁止**进入 Git 仓库、容器镜像、应用数据库、日志或工单附件；本仓库不包含任何私钥或口令。

## 1. 适用范围与角色职责

1. **Machine CA**：为 Gateway 机器客户端签发 mTLS 证书；Gateway 私钥仅生成/保存在医院侧 Gateway 控制域，Cloud VNA 服务端仅保存公开证书 DER 与 SHA-256 指纹（`identity.certificate_credential`）。
2. **CA 管理员**（独立于业务管理员）：持有 CA 私钥访问权限，执行签发、轮换、吊销与 CRL/OCSP 发布；操作须双人复核并写入审计。
3. **安全负责人**：审批 CA 策略、威胁模型与年度/事件后评审；本草案签署栏留待独立安全负责人完成。
4. **平台/医院管理员**：在 Cloud VNA 内发起证书签发/轮换/恢复申请，不接触 CA 私钥。

## 2. CA 私钥保护

1. 生产 CA 私钥仅存于 HSM/KMS（FIPS 140-2/3 或等效）或离线 CA 机，导出受双人双控与审计约束；服务端应用、数据库、日志与镜像中严禁出现私钥。
2. 本地等价测试可使用 [generate-test-ca.sh](../../tools/pki/generate-test-ca.sh) 在 Git 工作树之外生成临时测试 CA：私钥权限 `0600`、目录 `0700`，脚本拒绝写入 Git 工作树。
3. 测试 CA 与私钥不得用于任何真实医院/生产流量；测试结束应销毁临时目录。
4. 访问审计：CA 私钥使用、证书签发、吊销与恢复操作必须记录操作人、时间（UTC）、序列号/指纹、原因与工单号。

## 3. 证书签发流程（预登记 → CSR → 签发 → 激活）

1. 管理员在 Cloud VNA 预登记 Gateway、Calling AE 与回调 Profile（白名单字段，无明文密钥）。
2. Gateway 侧生成密钥对与 CSR：RSA ≥ 3072 位或 ECDSA P-256/P-384/P-521，必须包含 `clientAuth` EKU 与唯一 `urn:cloudvna:gateway:<gatewayId>` SAN URI；**Gateway 私钥不出 Gateway 控制域**。
3. 管理员调用签发接口/服务：服务端通过 `CsrValidator` 严格验签并校验密钥强度、EKU 与 SAN；由 Machine CA 签发，凭证以 `PendingActivation` 状态入库（仅存公开证书 DER、序列号、指纹、有效期）。
4. Gateway 首次使用该证书完成 mTLS 握手时，服务端按 DER SHA-256 精确匹配凭证并原子迁移 `PendingActivation → Active`，写入激活审计；未激活/已吊销/已过期证书拒绝接入。

## 4. 证书轮换（重叠窗口）

1. 在旧证书到期前发起轮换：Gateway 生成新密钥对与 CSR（建议独立密钥），管理员签发新凭证并记录 `SupersedesCredentialId`。
2. 新旧证书在受控重叠窗口内并行有效；窗口结束或旧证书 `NotAfter` 到达后旧证书不可用于新建连接。
3. 轮换完成后观察连接切换与错误率，再吊销/标记旧证书；全过程保留原凭证历史与审计。

## 5. 过期与恢复（禁止直接延长有效期）

1. 监控脚本 [check-cert-expiry.sh](../../tools/pki/check-cert-expiry.sh) 提前 ≥30 天告警（退出码 10 为临期，11 为过期）。
2. 过期证书**不得**通过修改数据库日期恢复；必须由授权管理员发起恢复/续期申请，经独立审批人批准后重新签发新证书（保留原历史与审计），并按吊销/替代流程处理旧凭证。
3. 未授权角色发起恢复申请必须被拒绝（403）并记录审计。

## 6. 吊销与应急响应

1. 触发条件：Gateway 失窃/私钥疑似泄露、未授权设备接入、证书配置错误、员工离岗等。
2. 执行 [revoke-gateway-cert.sh](../../tools/pki/revoke-gateway-cert.sh) 登记吊销（CA 目录 `revocations.tsv`，`0600`），随后在 Cloud VNA 执行凭证吊销状态迁移并发布 CRL/OCSP。
3. 服务端吊销后：目标凭证的新连接立即被拒绝；已建立连接在 SLA 内断开；**同租户其他未吊销 Gateway 与其他租户连接不得被误断**。
4. 应急时限建议（需在生产 SLO 评审中确认）：吊销传播 ≤5s（主动失效），TTL 兜底 ≤30s；全部受影响连接断开并留存审计。
5. 数据库吊销参考命令（由授权运维在受控环境执行，变量由环境注入，不写入脚本明文）：

```sql
BEGIN;
SELECT set_config('app.tenant_id', :'tenant_id', true);
UPDATE identity.certificate_credential
   SET status = 'Revoked', revoked_at = now(), revocation_reason = :'reason'
 WHERE tenant_id = :'tenant_id'::uuid AND serial_number = lower(:'serial')
   AND status IN ('PendingActivation','Active');
COMMIT;
```

## 7. 过期恢复审批与审计要求

1. 恢复申请必须记录：目标 Gateway/凭证、过期原因、影响范围、申请人、审批人、有效期与工单号；申请人不得自批，须执行双人审批。
2. 新签发凭证与旧凭证建立替代关系，保留全部历史记录；任何直接延期/删除历史/覆盖序列号行为视为违规。
3. 审计日志只追加（`audit` schema 禁改触发器），包含操作时间、操作人、租户、Gateway、证书序列号/指纹与结果。

## 8. 本地测试与验证命令

```bash
# 1) 语法检查与帮助（不产生密钥）
bash -n tools/pki/generate-test-ca.sh tools/pki/issue-gateway-cert.sh tools/pki/revoke-gateway-cert.sh tools/pki/check-cert-expiry.sh
tools/pki/generate-test-ca.sh --help

# 2) 在仓库外临时目录生成本地测试 CA（私钥 0600，不提交）
TMP_CA="$(mktemp -d /tmp/cloudvna-pki-XXXXXX)"
tools/pki/generate-test-ca.sh --output-dir "$TMP_CA/ca"

# 3) 签发 Gateway 证书（CSR 由 Gateway 生成；示例仅验证命令可执行）
tools/pki/issue-gateway-cert.sh --ca-dir "$TMP_CA/ca" --csr /path/to/gateway.csr --out-dir "$TMP_CA/out" --days 90

# 4) 到期检查与吊销登记
tools/pki/check-cert-expiry.sh --cert "$TMP_CA/out/gateway.crt" --warn-days 30
tools/pki/revoke-gateway-cert.sh --ca-dir "$TMP_CA/ca" --serial "<serial>" --reason "key-compromise" --operator "<operator>"

# 5) 清理临时测试 CA（销毁私钥）
rm -rf "$TMP_CA"
```

## 9. 评审与签署（待独立安全负责人）

| 角色 | 姓名 | 结论 | 日期（UTC） | 备注 |
|---|---|---|---|---|
| 编制（执行人） | Hansen（个人开发者角色帽，`CR-Gate-2026-0001` 本地等价口径） | 草案提交 | 2027-01-02 | 仅本地等价实现配套草案 |
| 独立安全负责人评审 | ____ | 待评审 | ____ | 未签署，执行人不得代签 |
| 平台运维负责人评审 | ____ | 待评审 | ____ | 未签署，执行人不得代签 |

> 未完成独立评审与签署前，本 Runbook 不得作为生产 CA 操作依据；`X2` 准出不得据此声明生产 PKI 就绪。

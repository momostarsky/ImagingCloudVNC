# ADR-012：医疗级合规表述与 PHI 边界

- **adrId**：`ADR-012`
- **status**：`Accepted`
- **评审基线 commit**：`086f518400b92dbfd2e287ecd9bf947740596d99`（S02 合并提交；本文件作为 `CVNA-M0-T10-S03` 签署材料随后合入 `main`）
- **主责 Owner**：合规与隐私顾问（R24，co-main）
- **裁决日期**：`2026-12-31` UTC（`CVNA-M0-T10-S03` M0 ADR 评审签署）
- **PRD §3 同步**：已同步（`docs/ImagingFlow_Cloud_VNA_Architecture_PRD_V1.2.0.md`）

## 背景与核心问题

医疗数据平台必须在对外表述、日志指标和审计上保持诚实合规边界，避免虚假认证宣称与 PHI 泄露。

## 决策（采纳 M0 默认方案）

不声明 HIPAA 认证或绝对匿名；指标标签与普通日志禁 PHI；审计只追加并维持哈希链；去标识声明限定 PS3.15 Profile/Option。

## 备选方案与取舍

不采纳方案 A（宣称“HIPAA 认证/绝对匿名”或将 PHI 写入普通日志/指标标签）：无法诚实举证且触碰隐私红线，不批准。

## 后果与边界条件

门户/文档/API 文案必须使用限定声明；Burned-in 去标识未来按 Fail-Closed 处理（`M8`）；日志和指标由安全扫描门禁约束。

## 关联验证证据

- [t05-s03-audit-append-only-hash-chain.md](../verification/artifacts/m0/t05-s03-audit-append-only-hash-chain.md)
- [t06-s02-security-scan-gates.md](../verification/artifacts/m0/t06-s02-security-scan-gates.md)
- [t06-s03-sbom-contract-gates.md](../verification/artifacts/m0/t06-s03-sbom-contract-gates.md)
- [t10-s03-sp0-adr-signoff.md](../verification/artifacts/m0/t10-s03-sp0-adr-signoff.md)

## 遗留条件与后续关闭门禁

`M5` 审计查询与门户文案、`M8` 去标识与 Burned-in 复核（`TC-EXP-007`）必须按本边界落地。

## 签署记录（本人电子签署）

| 角色编号 | 角色名称 | 姓名 | 本人签名 | UTC 日期 | 结论 |
|---|---|---|---|---|---|
| R24 | 合规与隐私顾问（或合规负责人） | Hansen | Hansen（电子签署） | `2026-12-31` UTC | `Accepted` |
| R08 | 安全工程师 / 安全负责人 | Hansen | Hansen（电子签署） | `2026-12-31` UTC | `Accepted` |
| R01 | 技术负责人 / 总体架构师 | Hansen | Hansen（电子签署） | `2026-12-31` UTC | `Accepted` |

- 说明：个人开发者模式下各仓内角色由 `Hansen` 按角色帽权分别自评签署，无第二人独立复核、无代签（外部 R27/R28 不在本记录代签）。

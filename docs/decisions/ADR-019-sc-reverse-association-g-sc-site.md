# ADR-019：SC 反向关联与 `G-SC-SITE` 站点门禁

- **adrId**：`ADR-019`
- **status**：`Accepted`
- **评审基线 commit**：`086f518400b92dbfd2e287ecd9bf947740596d99`（S02 合并提交；本文件作为 `CVNA-M0-T10-S03` 签署材料随后合入 `main`）
- **主责 Owner**：DICOM/SC 负责人（R11）
- **裁决日期**：`2026-12-31` UTC（`CVNA-M0-T10-S03` M0 ADR 评审签署）
- **PRD §3 同步**：已同步（`docs/ImagingFlow_Cloud_VNA_Architecture_PRD_V1.2.0.md`）

## 背景与核心问题

Storage Commitment 的规范回执通道与站点网络路径必须可验证、可审计，并防止以 HTTPS 查询替代标准回执。

## 决策（采纳 M0 默认方案）

V1.0 固定新反向 Association 发 N-EVENT-REPORT（Role Selection SCU-role=0/SCP-role=1），云→院网络路径须端到端 DICOM TLS；`M4` 验收技术闭环，生产站点启用须过 `G-SC-SITE`；HTTPS 查询仅运维镜像，不驱动 `Committed`。

## 备选方案与取舍

不采纳方案 A（同关联 N-ACTION 响应或 HTTPS 轮询作为规范回执）：不满足 PS3.4 Push Model 与反向关联审计要求；维持反向 N-EVENT-REPORT 方案。

## 后果与边界条件

反向关联 Role Selection 必须按 `(0,1)` 校验；SC 状态仅在合规回执后 `Committed`；站点上线需逐站点网络/证书/路径证明。

## 关联验证证据

- [t07-s02-positive-association-role-naction.md](../verification/artifacts/m0/t07-s02-positive-association-role-naction.md)
- [t07-s03-reverse-role-nevent.md](../verification/artifacts/m0/t07-s03-reverse-role-nevent.md)
- [t10-s03-sp0-adr-signoff.md](../verification/artifacts/m0/t10-s03-sp0-adr-signoff.md)

## 遗留条件与后续关闭门禁

`M4` `TC-SC-001`–`TC-SC-023` 技术闭环与 `M6`/站点 `G-SC-SITE` 核验；当前仅 SP0-A 夹具级证据。

## 签署记录（本人电子签署）

| 角色编号 | 角色名称 | 姓名 | 本人签名 | UTC 日期 | 结论 |
|---|---|---|---|---|---|
| R11 | DICOM/SC 负责人 | Hansen | Hansen（电子签署） | `2026-12-31` UTC | `Accepted` |
| R08 | 安全工程师 / 安全负责人 | Hansen | Hansen（电子签署） | `2026-12-31` UTC | `Accepted` |
| R20 | 运维 / SRE 负责人 | Hansen | Hansen（电子签署） | `2026-12-31` UTC | `Accepted` |
| R01 | 技术负责人 / 总体架构师 | Hansen | Hansen（电子签署） | `2026-12-31` UTC | `Accepted` |
| R22 | 测试 / QA 负责人 | Hansen | Hansen（电子签署） | `2026-12-31` UTC | `Accepted` |

- 说明：个人开发者模式下各仓内角色由 `Hansen` 按角色帽权分别自评签署，无第二人独立复核、无代签（外部 R27/R28 不在本记录代签）。

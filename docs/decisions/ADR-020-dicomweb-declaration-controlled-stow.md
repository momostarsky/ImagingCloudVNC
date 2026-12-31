# ADR-020：DICOMweb 完整声明与受控 STOW

- **adrId**：`ADR-020`
- **status**：`Accepted`
- **评审基线 commit**：`086f518400b92dbfd2e287ecd9bf947740596d99`（S02 合并提交；本文件作为 `CVNA-M0-T10-S03` 签署材料随后合入 `main`）
- **主责 Owner**：DICOMweb/Viewer 负责人（R15）
- **裁决日期**：`2026-12-31` UTC（`CVNA-M0-T10-S03` M0 ADR 评审签署）
- **PRD §3 同步**：已同步（`docs/ImagingFlow_Cloud_VNA_Architecture_PRD_V1.2.0.md`）

## 背景与核心问题

OHIF 3.14.0 首屏与交互依赖 DICOMweb 检索/取回能力，必须只声明真实实现的能力、控制 STOW 风险并保护 Token。

## 决策（采纳 M0 默认方案）

按 PS3.18 `2026e` 声明覆盖 Retrieve M 项（含 Rendered）与 QIDO 6 M 资源及必选媒体类型；STOW 默认关闭且不作主入库路径；Token 不入 URL。

## 备选方案与取舍

不采纳方案 A（为追求“全覆盖”虚假声明未实现能力、把 STOW 作为主入库或放宽越界 `/thumbnail` 路由）：违反能力诚实性/权限边界；维持受控声明方案。

## 后果与边界条件

`SP0C-A01`–`A06` 已由 S03 确认为 M6 必落地适配基线；M6 须实现并补测剩余 14 项声明与 `/thumbnail` 策略（保持非默认路由，若需长期支持须 `CR-Interface`）；`M0-T10-S04` 冻结版本基线与 capabilities 草案。

## 关联验证证据

- [t09-s01-sp0c-isolation-static-mock.md](../verification/artifacts/m0/t09-s01-sp0c-isolation-static-mock.md)
- [t09-s02-sp0c-datasource-request-matrix.md](../verification/artifacts/m0/t09-s02-sp0c-datasource-request-matrix.md)
- [t09-s04-sp0cd-conclusion-report.md](../verification/artifacts/m0/t09-s04-sp0cd-conclusion-report.md)
- [t10-s03-sp0-adr-signoff.md](../verification/artifacts/m0/t10-s03-sp0-adr-signoff.md)

## 遗留条件与后续关闭门禁

`SP0C-L01`–`L04` 与 A01–A06 留待 `M6` 完成并经 `TC-DWEB-*` 补测；S04 完成 `m0-conformance-baseline.md` 与 `docs/dcs/dicomweb-capabilities-draft.json`。

## 签署记录（本人电子签署）

| 角色编号 | 角色名称 | 姓名 | 本人签名 | UTC 日期 | 结论 |
|---|---|---|---|---|---|
| R15 | DICOMweb/Viewer 负责人 | Hansen | Hansen（电子签署） | `2026-12-31` UTC | `Accepted` |
| R01 | 技术负责人 / 总体架构师 | Hansen | Hansen（电子签署） | `2026-12-31` UTC | `Accepted` |
| R22 | 测试 / QA 负责人 | Hansen | Hansen（电子签署） | `2026-12-31` UTC | `Accepted` |
| R08 | 安全工程师 / 安全负责人 | Hansen | Hansen（电子签署） | `2026-12-31` UTC | `Accepted` |

- 说明：个人开发者模式下各仓内角色由 `Hansen` 按角色帽权分别自评签署，无第二人独立复核、无代签（外部 R27/R28 不在本记录代签）。

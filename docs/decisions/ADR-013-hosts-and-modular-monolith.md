# ADR-013：5 薄 Host + 14 模块模块化单体

- **adrId**：`ADR-013`
- **status**：`Accepted`
- **评审基线 commit**：`086f518400b92dbfd2e287ecd9bf947740596d99`（S02 合并提交；本文件作为 `CVNA-M0-T10-S03` 签署材料随后合入 `main`）
- **主责 Owner**：平台/后端架构师（R02）
- **裁决日期**：`2026-12-31` UTC（`CVNA-M0-T10-S03` M0 ADR 评审签署）
- **PRD §3 同步**：已同步（`docs/ImagingFlow_Cloud_VNA_Architecture_PRD_V1.2.0.md`）

## 背景与核心问题

需要兼顾独立进程隔离、清晰模块边界与个人/小团队可维护性，避免过度拆分造成运维与跨进程复杂度。

## 决策（采纳 M0 默认方案）

`ApiHost`/`IngestionHost`/`DicomWebHost`/`DimseHost`/`WorkerHost` 独立进程与端口；OHIF 静态产物由边缘层提供，不设 ViewerHost；模块间禁跨层引用与跨表直改。

## 备选方案与取舍

不采纳方案 A（拆分微服务或合并为单进程）：前者超出 V1.0 范围且增加运维面，后者破坏协议进程隔离；维持默认模块化单体。

## 后果与边界条件

解决方案保持 5 Host 与 14 模块；模块依赖由架构测试强制；后续 `M1`–`M8` 必须沿用骨架，不新增 ViewerHost 或跨模块直改表。

## 关联验证证据

- [t02-s02-module-skeleton.md](../verification/artifacts/m0/t02-s02-module-skeleton.md)
- [t02-s03-architecture-tests.md](../verification/artifacts/m0/t02-s03-architecture-tests.md)
- [t10-s03-sp0-adr-signoff.md](../verification/artifacts/m0/t10-s03-sp0-adr-signoff.md)

## 遗留条件与后续关闭门禁

`X0` 核验骨架与架构测试；`M6` 维持 OHIF 静态由边缘层提供；若变更 Host 数量须走 `CR-ADR`。

## 签署记录（本人电子签署）

| 角色编号 | 角色名称 | 姓名 | 本人签名 | UTC 日期 | 结论 |
|---|---|---|---|---|---|
| R02 | 平台/后端架构师 | Hansen | Hansen（电子签署） | `2026-12-31` UTC | `Accepted` |
| R01 | 技术负责人 / 总体架构师 | Hansen | Hansen（电子签署） | `2026-12-31` UTC | `Accepted` |
| R22 | 测试 / QA 负责人 | Hansen | Hansen（电子签署） | `2026-12-31` UTC | `Accepted` |

- 说明：个人开发者模式下各仓内角色由 `Hansen` 按角色帽权分别自评签署，无第二人独立复核、无代签（外部 R27/R28 不在本记录代签）。

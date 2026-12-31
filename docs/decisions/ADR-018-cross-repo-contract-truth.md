# ADR-018：跨仓契约唯一真源与消费方式

- **adrId**：`ADR-018`
- **status**：`Accepted`
- **评审基线 commit**：`086f518400b92dbfd2e287ecd9bf947740596d99`（S02 合并提交；本文件作为 `CVNA-M0-T10-S03` 签署材料随后合入 `main`）
- **主责 Owner**：技术负责人 / 总体架构师（R01）
- **裁决日期**：`2026-12-31` UTC（`CVNA-M0-T10-S03` M0 ADR 评审签署）
- **PRD §3 同步**：已同步（`docs/ImagingFlow_Cloud_VNA_Architecture_PRD_V1.2.0.md`）

## 背景与核心问题

Cloud VNA 与 Gateway 仓需要稳定契约协作，避免共享内部实现或手工同步导致契约漂移。

## 决策（采纳 M0 默认方案）

OpenAPI/JSON Schema/DCS 快照存 Cloud VNA 仓 `contracts/` 并发布带哈希不可变契约包；Gateway 按 tag/digest 消费，禁共享内部 C# DTO/Entity NuGet。

## 备选方案与取舍

不采纳方案 A（共享内部 C# DTO/Entity NuGet 或手工拷贝契约）：造成实现耦合与不可追溯漂移；维持 `contracts/` 唯一真源方案。

## 后果与边界条件

M0 需建立契约目录/门禁骨架与哈希快照（`T06-S03` 门禁逻辑已备，`M0-T10-S04` 将补齐契约快照/基线索引）；跨仓消费方确认由外部 Gateway 维护者本人填写，本仓不代签。

## 关联验证证据

- [t06-s03-sbom-contract-gates.md](../verification/artifacts/m0/t06-s03-sbom-contract-gates.md)
- [t10-s03-sp0-adr-signoff.md](../verification/artifacts/m0/t10-s03-sp0-adr-signoff.md)

> 外部跨仓消费侧确认栏：由外部 Gateway 维护者（R27）本人填写，本记录不代签、不虚构；当前状态：**待外部本人确认（`T10S03-L01`）**。

## 遗留条件与后续关闭门禁

外部 Gateway 维护者（R27）跨仓消费侧确认尚待本人填写，未代签（`T10S03-L01`）；正式跨仓契约 tag 与兼容性验证在 `M3/M4` 与外部 `XGW-*` 节点完成；`M0-T10-S04` 归档 `contracts/openapi/v1/SHA256SUMS` 快照。

## 签署记录（本人电子签署）

| 角色编号 | 角色名称 | 姓名 | 本人签名 | UTC 日期 | 结论 |
|---|---|---|---|---|---|
| R01 | 技术负责人 / 总体架构师 | Hansen | Hansen（电子签署） | `2026-12-31` UTC | `Accepted` |
| R02 | 平台/后端架构师 | Hansen | Hansen（电子签署） | `2026-12-31` UTC | `Accepted` |
| R22 | 测试 / QA 负责人 | Hansen | Hansen（电子签署） | `2026-12-31` UTC | `Accepted` |

- 说明：个人开发者模式下各仓内角色由 `Hansen` 按角色帽权分别自评签署，无第二人独立复核、无代签（外部 R27/R28 不在本记录代签）。

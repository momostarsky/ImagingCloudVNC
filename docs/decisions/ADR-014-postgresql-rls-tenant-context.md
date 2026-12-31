# ADR-014：共享 PostgreSQL + 强制 RLS + 分型上下文

- **adrId**：`ADR-014`
- **status**：`Accepted`
- **评审基线 commit**：`086f518400b92dbfd2e287ecd9bf947740596d99`（S02 合并提交；本文件作为 `CVNA-M0-T10-S03` 签署材料随后合入 `main`）
- **主责 Owner**：平台/后端架构师（R02）
- **裁决日期**：`2026-12-31` UTC（`CVNA-M0-T10-S03` M0 ADR 评审签署）
- **PRD §3 同步**：已同步（`docs/ImagingFlow_Cloud_VNA_Architecture_PRD_V1.2.0.md`）

## 背景与核心问题

共享库下必须确保跨租户隔离不依赖单一应用层过滤，且应用角色不能成为表 owner 或拥有 BYPASSRLS。

## 决策（采纳 M0 默认方案）

共享库、模块独立 schema/表前缀；`ENABLE + FORCE ROW LEVEL SECURITY`，应用角色非 owner 且无 `BYPASSRLS`，`SET LOCAL app.tenant_id` + EF 过滤器双保险；上下文分 User/Gateway/Platform 三类。

## 备选方案与取舍

不采纳方案 A（仅应用层过滤或一租户一库）：前者缺少纵深防御，后者与共享库基线和成本口径不符；维持强制 RLS 默认方案。

## 后果与边界条件

所有租户表必须带 tenant 策略；缺少 `app.tenant_id` 时必须 fail-closed 返回 0 行；`M2` `PlatformTenantContext` 须使用独立数据库角色与双人审批。

## 关联验证证据

- [t03-s02-rls-migration-context.md](../verification/artifacts/m0/t03-s02-rls-migration-context.md)
- [t03-s03-rls-primitive-tests.md](../verification/artifacts/m0/t03-s03-rls-primitive-tests.md)
- [t03-s04-migration-regression-x0-evidence.md](../verification/artifacts/m0/t03-s04-migration-regression-x0-evidence.md)
- [t10-s01-compose-dev-env.md](../verification/artifacts/m0/t10-s01-compose-dev-env.md)
- [t10-s03-sp0-adr-signoff.md](../verification/artifacts/m0/t10-s03-sp0-adr-signoff.md)

## 遗留条件与后续关闭门禁

`M2` 双人审批/独立运维 DB 角色、`M8` 生命周期删除与 RLS 集成测试须继续验证；`X0` 核验 RLS 自检。

## 签署记录（本人电子签署）

| 角色编号 | 角色名称 | 姓名 | 本人签名 | UTC 日期 | 结论 |
|---|---|---|---|---|---|
| R02 | 平台/后端架构师 | Hansen | Hansen（电子签署） | `2026-12-31` UTC | `Accepted` |
| R08 | 安全工程师 / 安全负责人 | Hansen | Hansen（电子签署） | `2026-12-31` UTC | `Accepted` |
| R01 | 技术负责人 / 总体架构师 | Hansen | Hansen（电子签署） | `2026-12-31` UTC | `Accepted` |
| R22 | 测试 / QA 负责人 | Hansen | Hansen（电子签署） | `2026-12-31` UTC | `Accepted` |

- 说明：个人开发者模式下各仓内角色由 `Hansen` 按角色帽权分别自评签署，无第二人独立复核、无代签（外部 R27/R28 不在本记录代签）。

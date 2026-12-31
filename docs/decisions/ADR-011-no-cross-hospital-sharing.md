# ADR-011：跨医院共享（V1.0 移出实现）

- **adrId**：`ADR-011`
- **status**：`Accepted`
- **评审基线 commit**：`086f518400b92dbfd2e287ecd9bf947740596d99`（S02 合并提交；本文件作为 `CVNA-M0-T10-S03` 签署材料随后合入 `main`）
- **主责 Owner**：技术负责人 / 总体架构师（R01）
- **裁决日期**：`2026-12-31` UTC（`CVNA-M0-T10-S03` M0 ADR 评审签署）
- **PRD §3 同步**：已同步（`docs/ImagingFlow_Cloud_VNA_Architecture_PRD_V1.2.0.md`）

## 背景与核心问题

V1.0 试点不提供平台内跨医院共享能力，也不接受以临时放开 RLS 或复用普通下载接口绕过导出审批的做法。

## 决策（采纳 M0 默认方案）

V1.0 不建 `ShareGrant` 表、不开放共享 API、不改 RLS 放行跨租户；跨院共享属于未来独立产品决策，重启须另立 ADR 修订与威胁建模。

## 备选方案与取舍

不采纳方案 A（在 V1.0 引入 `ShareGrant` / 共享 API / RLS 跨租户例外）：触碰租户隔离与 PHI 底线，属于 `07 §4.4` 红线，且无批准 CR-ADR/CR-Scope。

## 后果与边界条件

全仓迁移/实体/路由不得出现活跃 `ShareGrant` 或共享端点；未来重启必须经新 ADR 与独立威胁建模；`M8` 专项“无 ShareGrant”验证继续执行。

## 关联验证证据

- [t02-s03-architecture-tests.md](../verification/artifacts/m0/t02-s03-architecture-tests.md)
- [t03-s02-rls-migration-context.md](../verification/artifacts/m0/t03-s02-rls-migration-context.md)
- [t03-s03-rls-primitive-tests.md](../verification/artifacts/m0/t03-s03-rls-primitive-tests.md)
- [t10-s03-sp0-adr-signoff.md](../verification/artifacts/m0/t10-s03-sp0-adr-signoff.md)

## 遗留条件与后续关闭门禁

`M8` 执行 `TC-SEC-020` 与“无 ShareGrant”路由/实体扫描；任何共享诉求一律拒绝临时实现。

## 签署记录（本人电子签署）

| 角色编号 | 角色名称 | 姓名 | 本人签名 | UTC 日期 | 结论 |
|---|---|---|---|---|---|
| R01 | 技术负责人 / 总体架构师 | Hansen | Hansen（电子签署） | `2026-12-31` UTC | `Accepted` |
| R08 | 安全工程师 / 安全负责人 | Hansen | Hansen（电子签署） | `2026-12-31` UTC | `Accepted` |
| R25 | 产品经理（PO）/ 业务验收负责人 | Hansen | Hansen（电子签署） | `2026-12-31` UTC | `Accepted` |

- 说明：个人开发者模式下各仓内角色由 `Hansen` 按角色帽权分别自评签署，无第二人独立复核、无代签（外部 R27/R28 不在本记录代签）。

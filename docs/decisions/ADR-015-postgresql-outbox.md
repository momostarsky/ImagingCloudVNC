# ADR-015：纯 PostgreSQL Outbox（无消息 Broker）

- **adrId**：`ADR-015`
- **status**：`Accepted`
- **评审基线 commit**：`086f518400b92dbfd2e287ecd9bf947740596d99`（S02 合并提交；本文件作为 `CVNA-M0-T10-S03` 签署材料随后合入 `main`）
- **主责 Owner**：平台/后端架构师（R02）
- **裁决日期**：`2026-12-31` UTC（`CVNA-M0-T10-S03` M0 ADR 评审签署）
- **PRD §3 同步**：已同步（`docs/ImagingFlow_Cloud_VNA_Architecture_PRD_V1.2.0.md`）

## 背景与核心问题

V1.0 需要可靠领域事件投递、幂等消费与失败隔离，但不希望把外部消息中间件作为必需依赖。

## 决策（采纳 M0 默认方案）

V1.0 业务写与 Outbox 同事务提交，不引入 RabbitMQ/Kafka 作为必依赖；Inbox/幂等消费 + DLQ；未来引入 Broker 须独立 ADR。

## 备选方案与取舍

不采纳方案 A（以外部 Broker 作为默认必依赖）：增加部署与一致性复杂度，V1.0 无必须收益；保留 PostgreSQL Outbox/Inbox 默认方案。

## 后果与边界条件

消费者必须幂等（Inbox unique）；Outbox 调度、重试与 DLQ 状态可观测；`M3`/`M4` 开始承接业务事件。

## 关联验证证据

- [t05-s01-outbox-inbox-schema-writer.md](../verification/artifacts/m0/t05-s01-outbox-inbox-schema-writer.md)
- [t05-s02-outbox-dispatch-inbox-idempotency.md](../verification/artifacts/m0/t05-s02-outbox-dispatch-inbox-idempotency.md)
- [t05-s04-concurrency-crash-x0-evidence.md](../verification/artifacts/m0/t05-s04-concurrency-crash-x0-evidence.md)
- [t10-s03-sp0-adr-signoff.md](../verification/artifacts/m0/t10-s03-sp0-adr-signoff.md)

## 遗留条件与后续关闭门禁

后续业务模块必须使用 Outbox/Inbox 原语；如需 Broker 须先立新 ADR 并走 `CR-ADR`。

## 签署记录（本人电子签署）

| 角色编号 | 角色名称 | 姓名 | 本人签名 | UTC 日期 | 结论 |
|---|---|---|---|---|---|
| R02 | 平台/后端架构师 | Hansen | Hansen（电子签署） | `2026-12-31` UTC | `Accepted` |
| R01 | 技术负责人 / 总体架构师 | Hansen | Hansen（电子签署） | `2026-12-31` UTC | `Accepted` |
| R20 | 运维 / SRE 负责人 | Hansen | Hansen（电子签署） | `2026-12-31` UTC | `Accepted` |
| R22 | 测试 / QA 负责人 | Hansen | Hansen（电子签署） | `2026-12-31` UTC | `Accepted` |

- 说明：个人开发者模式下各仓内角色由 `Hansen` 按角色帽权分别自评签署，无第二人独立复核、无代签（外部 R27/R28 不在本记录代签）。

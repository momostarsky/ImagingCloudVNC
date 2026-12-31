# ADR-017：两阶段流式上传（DB 事务不包对象写入）

- **adrId**：`ADR-017`
- **status**：`Accepted`
- **评审基线 commit**：`086f518400b92dbfd2e287ecd9bf947740596d99`（S02 合并提交；本文件作为 `CVNA-M0-T10-S03` 签署材料随后合入 `main`）
- **主责 Owner**：入库链路负责人（R09）
- **裁决日期**：`2026-12-31` UTC（`CVNA-M0-T10-S03` M0 ADR 评审签署）
- **PRD §3 同步**：已同步（`docs/ImagingFlow_Cloud_VNA_Architecture_PRD_V1.2.0.md`）

## 背景与核心问题

大文件流式写入对象存储耗时较长，不能持有数据库长事务，同时要保证幂等、条件写与孤儿回收。

## 决策（采纳 M0 默认方案）

短事务预登记幂等与 `objectId` → 事务外流式写 BYOS 并校验 → 短事务原子落 StorageObject/Instance/Outbox；孤儿由宽限期 GC 回收；禁持长事务写 S3。

## 备选方案与取舍

不采纳方案 A（DB 长事务包 S3 写入或仅单阶段提交）：会放大锁/连接占用并产生不可恢复不一致；维持两阶段流式方案。

## 后果与边界条件

预登记需幂等键与状态机；失败/中断产生可回收孤儿；条件写用 412 防覆盖、版本元数据用于读取固定版本。

## 关联验证证据

- [t05-s01-outbox-inbox-schema-writer.md](../verification/artifacts/m0/t05-s01-outbox-inbox-schema-writer.md)
- [t05-s04-concurrency-crash-x0-evidence.md](../verification/artifacts/m0/t05-s04-concurrency-crash-x0-evidence.md)
- [t08-s03-envelope-conditional.md](../verification/artifacts/m0/t08-s03-envelope-conditional.md)
- [t08-s04-sp0b-conclusion-report.md](../verification/artifacts/m0/t08-s04-sp0b-conclusion-report.md)
- [t10-s03-sp0-adr-signoff.md](../verification/artifacts/m0/t10-s03-sp0-adr-signoff.md)

## 遗留条件与后续关闭门禁

`M1` 实现孤儿 GC 与真实 S3 适配，`M3` 完成端到端 `TransferSession` 状态机与崩溃恢复测试。

## 签署记录（本人电子签署）

| 角色编号 | 角色名称 | 姓名 | 本人签名 | UTC 日期 | 结论 |
|---|---|---|---|---|---|
| R09 | 入库链路负责人 | Hansen | Hansen（电子签署） | `2026-12-31` UTC | `Accepted` |
| R04 | 存储后端负责人 | Hansen | Hansen（电子签署） | `2026-12-31` UTC | `Accepted` |
| R01 | 技术负责人 / 总体架构师 | Hansen | Hansen（电子签署） | `2026-12-31` UTC | `Accepted` |
| R03 | 后端工程师（平台与基础设施方向） | Hansen | Hansen（电子签署） | `2026-12-31` UTC | `Accepted` |

- 说明：个人开发者模式下各仓内角色由 `Hansen` 按角色帽权分别自评签署，无第二人独立复核、无代签（外部 R27/R28 不在本记录代签）。

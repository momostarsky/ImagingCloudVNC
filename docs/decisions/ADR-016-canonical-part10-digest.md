# ADR-016：Canonical Part 10 字节与 RFC 9530 Digest

- **adrId**：`ADR-016`
- **status**：`Accepted`
- **评审基线 commit**：`086f518400b92dbfd2e287ecd9bf947740596d99`（S02 合并提交；本文件作为 `CVNA-M0-T10-S03` 签署材料随后合入 `main`）
- **主责 Owner**：入库链路负责人（R09）
- **裁决日期**：`2026-12-31` UTC（`CVNA-M0-T10-S03` M0 ADR 评审签署）
- **PRD §3 同步**：已同步（`docs/ImagingFlow_Cloud_VNA_Architecture_PRD_V1.2.0.md`）

## 背景与核心问题

对象完整性与跨仓一致性依赖可重复验证的最终字节与 HTTP Digest，云端不得改写 Spool 规范字节。

## 决策（采纳 M0 默认方案）

Gateway 落盘 Spool 时一次性生成规范 PS3.10 字节（保留私有属性与像素原编码），SHA-256 对该最终字节计算；HTTP 用 `Digest: sha-256=:<base64>:`；云端不改写字节流。

## 备选方案与取舍

不采纳方案 A（云端重新编码、丢弃私有属性或对源文件而非最终字节算哈希）：破坏字节不变性与私有 Tag/原始像素保留要求；维持默认方案。

## 后果与边界条件

上传接收端只校验不重编码；`Digest` 与对象 SHA-256 必须一致；`M1/M3` 真实写路径需保持同一规则。

## 关联验证证据

- [t08-s02-streaming-multipart.md](../verification/artifacts/m0/t08-s02-streaming-multipart.md)
- [t08-s04-sp0b-conclusion-report.md](../verification/artifacts/m0/t08-s04-sp0b-conclusion-report.md)
- [t10-s02-synthetic-dicom-generator.md](../verification/artifacts/m0/t10-s02-synthetic-dicom-generator.md)
- [t10-s03-sp0-adr-signoff.md](../verification/artifacts/m0/t10-s03-sp0-adr-signoff.md)

## 遗留条件与后续关闭门禁

真实 AWS S3/KMS 与规范字节契约细节在 `M1 E1` 及 `M3` 继续验证；`SP0B-L01` 不因本 ADR 接受而豁免。

## 签署记录（本人电子签署）

| 角色编号 | 角色名称 | 姓名 | 本人签名 | UTC 日期 | 结论 |
|---|---|---|---|---|---|
| R09 | 入库链路负责人 | Hansen | Hansen（电子签署） | `2026-12-31` UTC | `Accepted` |
| R04 | 存储后端负责人 | Hansen | Hansen（电子签署） | `2026-12-31` UTC | `Accepted` |
| R01 | 技术负责人 / 总体架构师 | Hansen | Hansen（电子签署） | `2026-12-31` UTC | `Accepted` |
| R08 | 安全工程师 / 安全负责人 | Hansen | Hansen（电子签署） | `2026-12-31` UTC | `Accepted` |

- 说明：个人开发者模式下各仓内角色由 `Hansen` 按角色帽权分别自评签署，无第二人独立复核、无代签（外部 R27/R28 不在本记录代签）。

# ADR-021：Q/R 机器主体与受控 Retrieve 目标

- **adrId**：`ADR-021`
- **status**：`Accepted`
- **评审基线 commit**：`086f518400b92dbfd2e287ecd9bf947740596d99`（S02 合并提交；本文件作为 `CVNA-M0-T10-S03` 签署材料随后合入 `main`）
- **主责 Owner**：DICOM/SCP 负责人（Q/R）（R17）
- **裁决日期**：`2026-12-31` UTC（`CVNA-M0-T10-S03` M0 ADR 评审签署）
- **PRD §3 同步**：已同步（`docs/ImagingFlow_Cloud_VNA_Architecture_PRD_V1.2.0.md`）

## 背景与核心问题

桌面 viewer 接入云端 DIMSE Q/R 时，AE/IP 不能作为认证依据；C-MOVE 还必须防止任意目标被利用形成 SSRF/数据外发。

## 决策（采纳 M0 默认方案）

桌面 viewer 默认用独立 TLS 设备证书主体（审计 `principal_type=Device`）；C-MOVE 仅允许同 Tenant 预登记且授权的 `RetrieveDestination`；匿名无证书端口默认零开放。

## 备选方案与取舍

不采纳方案 A（仅凭 AE Title/IP 认证或允许 C-MOVE 指向任意主机）：无法抵抗冒充与内网横向滥用；维持设备证书+C-Any 目标白名单方案。

## 后果与边界条件

DIMSE 入口必须 TLS 双向校验并绑定 Calling AE；审计记录 `Device` 主体；桌面客户端不支持时的具体限制与证书部署模板须诚实披露。

## 关联验证证据

- [t09-s03-sp0d-qr-tls-user-identity.md](../verification/artifacts/m0/t09-s03-sp0d-qr-tls-user-identity.md)
- [t09-s04-sp0cd-conclusion-report.md](../verification/artifacts/m0/t09-s04-sp0cd-conclusion-report.md)
- [t10-s03-sp0-adr-signoff.md](../verification/artifacts/m0/t10-s03-sp0-adr-signoff.md)

## 遗留条件与后续关闭门禁

RadiAnt/MicroDicom 未实测 `unverified`（`SP0D-L01`），须在 `M7/E7` 补测并给出限制模板；设备证书全链路、C-MOVE 白名单与审计在 `M7` 落地。

## 签署记录（本人电子签署）

| 角色编号 | 角色名称 | 姓名 | 本人签名 | UTC 日期 | 结论 |
|---|---|---|---|---|---|
| R17 | DICOM/SCP 负责人（Q/R） | Hansen | Hansen（电子签署） | `2026-12-31` UTC | `Accepted` |
| R07 | PKI / 机器身份负责人 | Hansen | Hansen（电子签署） | `2026-12-31` UTC | `Accepted` |
| R08 | 安全工程师 / 安全负责人 | Hansen | Hansen（电子签署） | `2026-12-31` UTC | `Accepted` |
| R01 | 技术负责人 / 总体架构师 | Hansen | Hansen（电子签署） | `2026-12-31` UTC | `Accepted` |

- 说明：个人开发者模式下各仓内角色由 `Hansen` 按角色帽权分别自评签署，无第二人独立复核、无代签（外部 R27/R28 不在本记录代签）。

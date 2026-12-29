# ImagingFlow Cloud VNA — Storage Commitment 设计说明书

- **内部版本：** V1.2.1（文件名保留 V1.2.0；架构基线 `CVNA-ARCH-1.2.1`）
- **修订日期：** 2026-12-29
- **状态：** Protocol & Architecture Baseline（设计基线，未编码；M4 验证后发布正式 DCS）
- **标准基线：** DICOM PS3.4 Annex J（Storage Commitment Push Model）、PS3.8（DIMSE-N、Association/Role Selection、DICOM Upper Layer TLS）、PS3.15（安全配置）、PS3.5（VR/UI 与 US 编码）
- **上位文档：** [PRD V1.2.1](ImagingFlow_Cloud_VNA_Architecture_PRD_V1.2.0.md)（ADR-007~009、019）、[入库专项](CloudVNA_DICOM_Ingestion_Implementation_Plan_V1.2.0.md)、[多租户专项](CloudVNA_MultiTenant_Implementation_Plan_V1.2.0.md)

> 本文件废止 V1.2.0 正文中“`Acknowledged` 状态”“用 HTTPS 拉取代替/辅助 SC 结果”“同关联默认返回优先”及末尾“协议取舍（待最终确认）”追加附录等相互矛盾的条款。正文以下列规则为唯一有效基线。

---

## 1. 目标、范围与不变红线

### 1.1 适用范围

Storage Commitment（存储承诺，简称 SC）**仅**用于医院 ImagingFlow Gateway（SCU 角色）与 ImagingFlow Cloud VNA（SCP 角色）之间的 Cloud VNA 归档路径（路径 B）。普通 DICOM 转发到其他 PACS/VNA 目标**不使用** Cloud VNA 的 SC SCP，也不因未走 SC 而影响普通转发。

SC 在 Cloud VNA 架构中回答的唯一问题是：**“Cloud VNA（SCP）是否已经安全持久化地保存了这些指定的 DICOM 实例，并承担按已声明条件保存与提供检索的责任？”** 它不回答：

- 医院 PACS 是否还会产生同一 Study 的新实例（SC 不知道未来实例）；
- 某个传输会话是否已结束（那是传输层 `TransferSession.status == Closed` 的事）；
- 全部期望实例是否已 100% 成功（那是 Manifest `isComplete` 与 `ManifestFinalized` 的事）。

### 1.2 七条不可违反红线

1. **N-ACTION 成功 ≠ 实例已 Committed**：N-ACTION 成功 RSP 只代表请求被受理进入异步处理。
2. **HTTP 上传 201/200 与 `UploadReceipt` ≠ SC Committed**：只代表对象写入 BYOS 并通过接收校验。
3. **标准 SC 结果唯一规范通道 = DIMSE `N-EVENT-REPORT`**。HTTPS `GET /api/v1/gateway/commitment-intents/{transactionUid}` 仅供运维对账镜像，Gateway 绝不据此把本地实例标记为 `Committed`；V1.0 **不实现**“自定义 HTTP 回执替代 SC”分支。
4. **SCP 承诺对象必须在 BYOS 已持久化并通过完整性验证（Storage Level 2 Full）**：逐字节哈希与对象版本核验通过；未核验通过、不存在或读取失败的实例必须放入 `Failed SOP Sequence`。
5. **`TransactionUID` 不复用**：收到非成功 N-ACTION RSP 后或发出 N-EVENT-REPORT 后，`TransactionUID` 对该事务生命周期结束，绝不用于发起新事务或绑定不同清单。
6. **身份不靠 IP 或 AE 猜测**：正向 N-ACTION 必须验证 DICOM TLS 客户端证书指纹匹配有效凭证 + Calling AE 与 Gateway 绑定匹配；反向 N-EVENT-REPORT 必须验证 Cloud VNA 服务端证书指纹与 Calling AE、Role Selection 与关联匹配。
7. **Spool 删除以 SC 确认为核心前提**：Gateway 本地实例未获有效 SC 成功确认前，不得因云端上传成功或磁盘压力删除其唯一 Spool 文件。

---

## 2. SOP Class、UID、Role Selection 与协商规则

### 2.1 标识常量

| 名称 | 值 | 说明 |
|---|---|---|
| Storage Commitment Push Model SOP Class UID | `1.2.840.10008.1.20.1` | DIMSE-N Service Class 标识；用于 Association Presentation Context、Role Selection 项、N-ACTION/N-EVENT-REPORT 的 SOP Class UID |
| Storage Commitment Push Model Well-known SOP Instance UID | `1.2.840.10008.1.20.1.1` | PS3.4 J.3.5 规定的固定 well-known SOP Instance UID；用于 N-ACTION 命令集 `Requested SOP Instance UID (0000,1001)` 与 N-EVENT-REPORT 命令集 `Affected SOP Instance UID (0000,1000)`（注意 Association Presentation Context 的 abstract syntax 用 **SOP Class UID** `1.2.840.10008.1.20.1`，不用本 Instance UID） |
| DIMSE Service 操作类型 | N-ACTION（RQ/RSP）、N-EVENT-REPORT（RQ/RSP） | 属于 DIMSE-N 非对象操作；与 C-STORE/C-FIND 的 DIMSE-C 消息编码与命令字段不同 |

### 2.2 Association、Presentation Context 与 Role Selection

- **Association 建立**：DIMSE-N 使用独立 DICOM Upper Layer Association（DICOM TLS），**不与 HTTPS 443 混用**，默认也不与普通 PACS 上传用的 C-STORE SCP 关联混用（逻辑服务独立配置监听端口或独立 AE 角色，DCS 明确）。V1.0 `DimseHost` 配置 SC SCP 专用 AE（默认 `CVNA_SC_SCP`，≤ 16 字节，不以空格开头/结尾；默认字符规则允许大写字母/数字/空格/下划线 `_`，其中 `_` 为工程互操作惯例，严格按 PS3.5 仅允许大写字母/数字/空格的站点可在配置中改为不含 `_` 的等效 AE，校验规则对默认与自定义配置统一适用）与 SC 专用 TCP 端口（默认 **`11113`**，由部署配置指定；Q/R 专用端口默认 `11112`、AE `CVNA_QR_SCP`，两者隔离不混用）。
- **Presentation Context**：Abstract Syntax = `1.2.840.10008.1.20.1`，Transfer Syntax 支持 `Explicit VR Little Endian`（`1.2.840.10008.1.2.1`，首选）与 `Implicit VR Little Endian`（`1.2.840.10008.1.2`，次选）；在 Association-AC 中只选择双方接受的一项 Presentation Context。N-ACTION 接收后按该 Presentation Context ID 解析 dataset。
- **Role Selection（PS3.4 J.2.1：支持必须强制，SOP Class Extended Negotiation 禁止）**：
  - Role Selection 项编码（Association User Information 子项）的 SOP Class UID 字段 = `1.2.840.10008.1.20.1`；`SCU-role` 与 `SCP-role` 是两个 1 字节布尔值（`0` 或 `1`），指 **Storage Commitment 服务类的 SCU/SCP 角色**，而不是 Association Requestor/Acceptor 也不是 DIMSE PDU 发送方向（DIMSE-N 中 Association Requestor 完全可以作为服务类 SCP 发送 N-EVENT-REPORT RQ PDU）。
  - **RQ 与 AC 位语义易错点（已用 dcm4che `Association.isSCUFor/isSCPFor` 源码核实）**：
    - 在 **A-ASSOCIATE-RQ** 中：`SCU-role` = Requestor 是否希望承担该服务类的 SCU 角色；`SCP-role` = Requestor 是否希望承担该服务类的 SCP 角色。
    - 在 **A-ASSOCIATE-AC** 中：字段由 **Acceptor** 填写，值表示 **Acceptor 是否同意 Requestor 承担对应角色**：AC 的 `SCU-role = 1` 意为“同意 Requestor 当 SCU”（因此 Acceptor 自己当 SCP）；AC 的 `SCP-role = 1` 意为“同意 Requestor 当 SCP”（因此 Acceptor 自己当 SCU）。
  - 正反向精确取值表：

    | 关联方向 | Requestor | RQ Role Selection `(SCU-role, SCP-role)` | AC Role Selection `(SCU-role, SCP-role)` | 发送 N-ACTION / N-EVENT-REPORT 的前置判断（代码判定式） |
    |---|---|---|---|---|
    | 正向（N-ACTION） | Gateway | `(1, 0)`（Gateway 作 SC 服务类 SCU 发 N-ACTION） | `(1, 0)`（Acceptor 同意 Requestor 为 SCU，Cloud VNA 自己为 SC 服务类 SCP） | Cloud VNA 校验对端被允许的 SCU 角色（本端作为 Acceptor 是 SC 服务类 SCP，对应 `isSCPFor` 允许）后处理 N-ACTION |
    | 反向（N-EVENT-REPORT） | Cloud VNA | `(0, 1)`（Cloud VNA 作 SC 服务类 SCP 发 N-EVENT-REPORT） | `(0, 1)`（Acceptor Gateway 同意 Requestor 为 SC 服务类 SCP，Gateway 自己为 SC 服务类 SCU） | Cloud VNA 仅当 `AC` 的 `SCP-role == 1`（等价 dcm4che `requestor` 侧 `isSCPFor` 检查 `rolsel.isSCP()` 为 true）时才发送 N-EVENT-REPORT |

  - 反向取值与 dcm4che 参考实现 `new RoleSelection(UID.StorageCommitmentPushModel, false, true)` 完全一致。若对方库有“宽松模式”（如 dcm4che `isRoleSelectionNegotiationLenient`），**本系统 V1.0 生产配置关闭宽松回退**：RQ 必须显式带 Role Selection，AC 必须显式接受对应角色位；若 Gateway 的 AC 未将 `SCP-role` 置 1（Role Selection 被忽略或拒绝），Cloud VNA 记录协商失败告警并按退避策略重试（重试时重新建立关联），绝不强行发送 N-EVENT-REPORT。

### 2.3 SOP Class Extended Negotiation 禁用

PS3.4 J.2.1 规定 Storage Commitment Push Model **不支持 SOP Class Extended Negotiation**。因此：

- 双方不在 SC Presentation Context 上发送 Extended Negotiation 子项传递承诺参数（无“SCU/SCP 承诺级别参数通过扩展协商交换”的机制）。
- 承诺相关的策略参数（保存时限、删除条件、容量、检索方式、支持的 SOP Class 白名单、Failure Reason 规则）全部通过 **SCP DCS（Conformance Statement）** 静态声明 + **管理配置预检**（Gateway 管理员/Connector 配置校验 SCP DCS 能力）传达，不在线上扩展协商中动态修改。

---

## 3. 网络拓扑与双向 DICOM TLS 身份

### 3.1 四个连接/通道的区别（严禁混用）

```text
通道 1: Gateway --HTTPS (TCP 443, mTLS)--> Cloud VNA IngestionHost
         用途: Enrollment、Session/Batch、实例上传、close、SC Intent 预登记、运维镜像 GET
         身份: HTTPS 客户端证书 SHA-256 指纹 -> GatewayCredential -> GatewayId/TenantId

通道 2: Gateway --DICOM TLS (TCP SC 端口, 双向 TLS)--> Cloud VNA DimseHost (SC SCP)
         用途: Association(Role Selection SCU=1/SCP=0 请求) + N-ACTION
         身份: 客户端证书 SHA-256 指纹匹配有效 GatewayCredential + Calling AE 与 Gateway 绑定

通道 3: Cloud VNA --DICOM TLS (TCP 出站, 双向 TLS)--> Gateway 回调 SCP (站点回调 AE)
         用途: 新反向 Association(Role Selection SCU=0/SCP=1 请求, CloudVNA 承担 SCP 发 N-EVENT-REPORT) + N-EVENT-REPORT
         连接发起方: Cloud VNA (Requestor); 连接接收方: Gateway (Acceptor)
         Cloud VNA 身份: CloudVNA 自身 SCP TLS 证书 + Calling AE = 预登记 CloudVNA AE
         Gateway 校验: 对端证书 SHA-256 指纹 == 该站点登记的 CloudVNA SCP 证书指纹 + Calling AE 匹配 + Role Selection SCP-role 接受
         对 Gateway 的服务器身份校验(CloudVNA 侧): Gateway 回调端 TLS 证书指纹 == 该站点预登记回调证书指纹 + AC 对应 AE/角色符合预期

通道 4: 浏览器/用户 --HTTPS (OIDC Bearer)--> ApiHost / DicomWebHost (与 SC 结果驱动无关)
```

### 3.2 云→院回调网络可达性（站点前置条件）

- 通道 1/2 的出站连接**不能**用来接收通道 3 的 N-EVENT-REPORT（除非使用私有非标准隧道反代，V1.0 不采用私有隧道伪装标准关联，标准做法是可路由网络或透明 TCP 转发隧道）。
- 站点必须提供以下之一（在 `GatewayCallbackProfile` 登记类型并验证）：
  1. **站点 VPN / 专线**：云侧（或 VPC 子网）通过 IPSec/专线网关路由直达 Gateway 回调 AE 的内网 IP:Port（推荐默认方案，网络边界清晰）。
  2. **受控安全隧道 + 内网 ACL 白名单**：在院边界内建立受控加密隧道并将云侧源 IP 固定（经 NAT 固定出口），院防火墙只对固定云出口 IP 放行指定回调端口到指定 Gateway 主机；隧道只做网络层封装/转发（或 TCP 透传），**不得在不可信公共中继终止 DICOM TLS**，DICOM TLS 必须端到端终止于 Cloud VNA `DimseHost` 与 Gateway 回调 SCP 之间。
  3. 云侧直接公网 IP:Port 仅在客户明确批准并配合双向 mTLS 证书指纹白名单 + 严格源 IP ACL 的场景作为备选（安全评审强制批准）。
- `GatewayCallbackProfile` 字段：`id`、`tenant_id`、`gateway_id`、`callback_ae_title`、`host`（IP 或 DNS 名）、`port`、`network_path_type`（`SiteVpn`/`PrivateLine`/`ControlledTunnel`/`ApprovedPublicAcl`）、`expected_gateway_callback_cert_sha256`（Gateway 回调端 TLS 证书指纹）、`expected_calling_ae_from_cloud`（Cloud VNA 连过去时使用的 Calling AE，默认 CloudVNA 注册 AE）、`cloudvna_sc_scp_cert_sha256`（Gateway 侧需预置校验的 CloudVNA 证书指纹，双向登记一致性核对）、`status`、`verified_at`、`last_connectivity_check_at`。
- **预检（Connectivity & Security Precheck）**：管理员触发预检 → Cloud VNA 尝试与回调端点建立 DICOM TLS 并完成 A-ASSOCIATE（带 Role Selection `SCU-role=0, SCP-role=1` + Calling/Called AE）预检（不发送真实事务 N-EVENT-REPORT，或用专用预检测试协商后在无业务数据下正常 Release）→ 验证对端证书指纹与角色接受位 → 记录 `verified_at`。预检失败原因分级（TCP 不可达/TLS 握手失败/证书指纹不匹配/AE 不匹配/Role Selection 拒绝）明确返回给授权管理员（界面只显示脱敏原因码，不外泄证书私钥）。

### 3.3 DICOM TLS 安全基线

- 协议版本：TLS 1.3 优先，最低允许 TLS 1.2（禁用 SSLv3/TLS 1.0/1.1）；密码套件按 PS3.15 安全 Profile 现代基线配置（禁用 RC4、3DES、NULL、匿名 DH 与已知弱套件；具体套件列表在 M0 安全基线冻结并写入 DCS）。
- 双向证书认证：正向关联 Cloud VNA 要求客户端证书（`ClientCertificateRequired`），校验链、有效期、Key Usage（Digital Signature/Key Encipherment 符合算法要求）、Extended Key Usage（`clientAuth`）；反向关联 Cloud VNA 作为客户端发送客户端证书（若 Gateway 配置为双向校验，推荐双向强制 mTLS），Cloud VNA 作为 Requestor 校验 Gateway 回调证书链/指纹，Gateway 作为 Acceptor 校验 Cloud VNA 证书链/指纹。
- **证书指纹精确匹配**：与 HTTPS 一致，DIMSE 侧不能只靠 CA 链可信就放行，必须匹配平台/网关预登记的证书 SHA-256 指纹与绑定记录（正向还要求凭证状态 `Active` 未吊销；反向要求 Cloud VNA 当前 SC 证书指纹与该 Gateway 预登记指纹一致）。
- **吊销断连**：Gateway 证书在 Cloud VNA 侧被吊销后，`DimseHost` 通过 `AssociationRegistry` 主动 Abort 该证书关联的所有存量 Association 并拒绝新握手；同理 Gateway 侧禁用某 Cloud VNA 证书时也应断开存量回调关联并拒绝新入站。

## 4. N-ACTION 规范：Command Set、数据集、校验顺序与 RSP

### 4.1 N-ACTION-RQ Command Set 精确表（PS3.7 10.1.4 Table 10.1-4）

**极高频实现错误警示**：N-ACTION 请求命令集中 SOP Class/Instance 用的是 `Requested SOP Class UID (0000,0003)` 与 `Requested SOP Instance UID (0000,1001)`；而 **N-ACTION-RSP** 与 **N-EVENT-REPORT-RQ/RSP** 中允许/要求出现的是 `Affected SOP Class UID (0000,0002)` 与 `Affected SOP Instance UID (0000,1000)`。四个命令字绝不可混用（`Requested SOP Class UID` 不允许出现在 N-ACTION-RSP 中）。

| Tag | 名称 | VR | Type（命令表） | N-ACTION-RQ 取值与规则 |
|---|---|---|---|---|
| `(0000,0100)` | Command Field | US | 1 | 固定 `0x0130`（N-ACTION-RQ）；RSP 为 `0x8130`（N-ACTION-RSP） |
| `(0000,0110)` | Message ID | US | 1 | `1..65535`；同一关联内不得与任何未完成操作/通知重复（重复由 DIMSE 层返回 `0x0210` Duplicate invocation） |
| `(0000,0800)` | Command Data Set Type | US | 1 | 存在 Action Information 数据集时**不得**等于 `0x0101`；DICOM 标准为 `0x0102`，dcm4che 默认 `0x0000`——**接收方只按 `!= 0x0101` 判有数据集**，禁止硬编码只认 `0x0102`；本系统 SCP 发送时固定写 `0x0102` |
| `(0000,0003)` | Requested SOP Class UID | UI | 1（M） | 固定 `1.2.840.10008.1.20.1`；不一致返回失败 RSP |
| `(0000,1001)` | Requested SOP Instance UID | UI | 1（M） | 固定 well-known SOP Instance UID `1.2.840.10008.1.20.1.1`；不一致返回失败 RSP |
| `(0000,1008)` | Action Type ID | US | 1（M） | **在 Command Set 中，不在数据集内**；固定 `1`（Request Storage Commitment） |

### 4.2 N-ACTION Action Information（数据集）精确 Tag 表（PS3.4 Table J.3-1）

数据集编码遵循协商的 Presentation Context Transfer Syntax（V1.0 SCP 侧声明 Explicit VR Little Endian `1.2.840.10008.1.2.1` 为 Must，Implicit VR Little Endian `1.2.840.10008.1.2` 建议同时支持以兼容更多设备；DCS 如实声明）。**空值表达规则**：序列项内 Type 1 字段必须非空存在；Type 1C 仅在满足条件时存在且非空；禁止以 0 长度 Type 1 属性假装提供值。

| Tag | 名称 | VR | Usage (SCU/SCP) | 本系统 V1.0 处理规则 |
|---|---|---|---|---|
| `(0008,1195)` | Transaction UID | UI | 1/1 | 必填非空、合法 DICOM UID（长度 ≤64、以数字/点组成、不以点开头或结尾、无连续点、首非 0 段或允许的前导零组件按 PS3.5 检查）；对应有效预登记 Intent |
| `(0008,1199)` | Referenced SOP Sequence | SQ | 1/1 | 必填、项数 ≥1；项内同一 `(SOPClassUID, SOPInstanceUID)` 不得重复；PS3.4 J.3.2.1.1.3 明确 “A SOP Instance may be referenced only once within the Referenced SOP Sequence”（按 `Referenced SOP Instance UID` 判唯一，同一实例引用两个不同 Class UID 同样拒绝） |
| `>(0008,1150)` | Referenced SOP Class UID | UI | 1/1 | 每项必填；非空合法 UID；与 Intent 中记录的该实例期望 SOP Class UID 一致（若存在上传记录则也须一致） |
| `>(0008,1155)` | Referenced SOP Instance UID | UI | 1/1 | 每项必填；属于冻结期望集（或预登记允许范围，见 4.4） |
| `(0088,0130)` | Storage Media File-Set ID | SH | 3/3 | **V1.0 省略**；若出现（无论在序列外还是项内）返回 `0x0114` 失败 RSP（本服务不支持 Media File-Set 存储定位） |
| `(0088,0140)` | Storage Media File-Set UID | UI | 3/3 | **V1.0 省略**；若出现返回 `0x0114` 失败 RSP。标准规则注：即便支持，它们也只能“在序列外出现”或“在项内出现”二选一（J.3.2.1.1.1 `but not both`） |
| `>(0088,0130)` / `>(0088,0140)` | 项内 Storage Media File-Set | SH / UI | 3/3 | V1.0 同上，出现即拒 |
| `(0008,1111)` | Referenced Performed Procedure Step Sequence (Retired) | SQ | Retired | 标准已于 PS3.4-2001 后退役（J.3.2.1.1.2），V1.0 出现即拒（`0x0114`）或严格按 DCS 声明拒绝；**严禁**将其作为“Study 完成”语义（J.3.2.1.1.2 已明确废弃该语义） |

> 任何本表之外的非标准私有属性、顶层未知标签：V1.0 执行严格数据集合规检查——公开标准 Type 3 已知标签若属合法扩展且非存储定位语义可记录告警忽略；出现未知标签或影响实例集合解释的私有/私有块序列标签一律拒绝（`0x0114` / `0x0212`），并在审计中记录标签号而非实例 PHI。重试时 Gateway 必须原样重发完全相同的字节级 SOP 集合，不允许调整顺序以外的内容来“试探”通过。

### 4.3 N-ACTION-RSP Command Set 与状态码映射

N-ACTION-RSP Command Set（无 Action Reply 数据集）固定包含：

| Tag | 名称 | VR | 取值 |
|---|---|---|---|
| `(0000,0100)` | Command Field | US | `0x8130` |
| `(0000,0120)` | Message ID Being Responded To | US | 等于请求的 `Message ID (0000,0110)`（注意 Tag 是 `0120`，不是 `0110`） |
| `(0000,0800)` | Command Data Set Type | US | `0x0101`（无数据集） |
| `(0000,0900)` | Status | US | 见下表 |
| `(0000,0002)` | Affected SOP Class UID | UI | `1.2.840.10008.1.20.1`（`U(=)`，本系统回显） |
| `(0000,1000)` | Affected SOP Instance UID | UI | `1.2.840.10008.1.20.1.1`（`U`，若回显必须等于请求 `Requested SOP Instance UID`，本系统回显） |
| `(0000,0901)` | Offending Element | AT | 可选：错误涉及的顶层参数 Tag（仅失败时） |
| `(0000,0902)` | Error Comment | LO | 可选：≤64 字符、仅 Default Character Repertoire ASCII、**不含 PHI/UID/内部路径**的英文短码（如 `intent-not-active`、`sop-set-mismatch`） |

PS3.4 J.3.2.1.4 规定 N-ACTION **没有服务类专用状态码**，只能使用 PS3.7 通用状态码（10.1.4.1.10 明列集合）：

| Status | 含义（PS3.7 10.1.4.1.10） | 本系统精确触发条件（不会把 PS3.3 的 Failure Reason 值当 RSP Status 用） | 是否持久化进入处理 | Gateway 收到后的正确动作 |
|---|---|---|---|---|
| `0x0000` | Success | 身份、Role Selection、参数、预登记 Intent、SOP 子集与 Intent 完全相等校验全通过，**且事务已成功提交持久化**（创建 SC 执行单与待校验任务并入队，详见 4.4） | 是（同事务写 SC 执行单 + Outbox） | 仅知 SCP 已受理请求，**不得标 Committed**；可释放正向关联，等待 N-EVENT-REPORT（可跨新关联） |
| `0x0118` | No such SOP Class (0118H) | 未协商该抽象语法却收到 PDU，或命令中类 UID 非 `1.2.840.10008.1.20.1` | 否 | 判本服务配置/Presentation Context 不兼容；**Transaction UID 失效，不得原 UID 重用**（DCS 声明） |
| `0x0119` | Class-Instance conflict (0119H) | `Requested SOP Instance UID (0000,1001)` 不是 `1.2.840.10008.1.20.1.1` | 否 | 客户端协议实现错误；修复后使用新预登记 `Transaction UID` |
| `0x0124` | Refused: Not authorized (0124H) | mTLS 对端证书指纹未匹配该 Tenant 下 `Active` 的 Gateway Credential，或 Calling AE 与证书绑定记录不符（注意：能到应用层拒绝说明 TLS 已建链但业务绑定校验不通过），或预登记 Intent 的 `gatewayId` ≠ TLS 证书解析出的 `gatewayId` | 否 | 检查证书/私钥绑定关系、Gateway 证书轮换状态、Calling AE 配置；绝不换证书绕过，排查安全事件 |
| `0x0123` | No such Action (0123H) | `Action Type ID (0000,1008)` ≠ `1` | 否 | 不支持的 Action Type；非标准客户端，修复实现 |
| `0x0113` | No such Event Type（N-ACTION 不适用；此码用于 N-EVENT-REPORT） | N-ACTION 场景不用 | 否 | — |
| `0x0114` | No such argument (0114H) | 包含不支持参数：`(0088,0130)`、`(0088,0140)`、`(0008,1111)`、不支持的扩展必需参数 | 否 | 移除不支持参数；但**必须更换新的预登记 `Transaction UID`** 重试（旧 UID 已按规则作废） |
| `0x0115` | Invalid argument value (0115H) | `Transaction UID` 缺失/语法非法/已作废或正在被同 UID 活跃占用；数据集缺失或 `Referenced SOP Sequence` 为空或重复 SOP；**未找到有效预登记 Intent**（未先调 `PUT /commitment-intents`、已过期或 `intentStatus` 非 `Registered`）；**N-ACTION SOP 集 ≠ Intent 预登记集**（多、少或不在冻结期望集内）；Session 非 `Closed` | 否（同 UID 并发竞争只允许一个事务提交成功，后到者返回 `0x0115` 并在 Error Comment 写 `intent-already-claimed`） | **不得盲目重用原 Transaction UID**（J.3.2.1.2 明确非成功 RSP 后 Transaction UID 不再 active 且不可复用）；查询运维镜像（仅对账）定位原因后，为剩余未承诺实例创建**新 Intent（新 Transaction UID）**重发 |
| `0x0213` | Resource limitation (0213H) | 服务侧瞬时资源耗尽（SC 校验队列已满、数据库连接池耗尽、存储读取配额保护触发、系统降级开关关闭 SC 接收） | 否（未提交） | 指数退避后重试；重试必须**新建 Intent 并使用新预登记 `Transaction UID`**（DCS 统一声明这一保守规则，因为 Gateway 不应依赖发送端超时状态猜测服务端是否已提交） |
| `0x0110` | Processing Failure (0110H) | SCP 内部持久化/事务异常、数据库不可用导致无法可靠落库、未知内部错误 | 否（回滚） | 同 `0x0213`：退避 + 查运维镜像对账 + **新预登记 Transaction UID** 重试 |

> **超时/断链且未收到 RSP 的处理（一致性核心）**：Gateway 发完 N-ACTION 后在超时内没收到 RSP，**无法确定 SCP 是否已提交受理**。规则：Gateway 在 Spool 中将该批次标记为 `SCTimeoutUnknown`（仍保留 Spool 文件，绝不标失败删除也绝不标 Committed）；运维或自动恢复逻辑**先查 `GET /api/v1/gateway/commitment-intents/{transactionUid}` 运维镜像**辅助诊断（该接口固定 `forOperationalReconciliationOnly: true`），若云端已生成该 UID 的执行记录且正在等待结果，本地保持等待或观察，**不再为同一批 SOP 新建并发重复承诺任务**；若需重新发起承诺，默认采用**新预登记 Transaction UID**（前置条件是该 SOP 不在另一 `active_hold_released = false` 的在途执行项中，避免重复并发承诺冲突；旧超时执行单若后来正常收到迟到结果或确认结果则各自独立收敛，互不篡改）。

### 4.4 SCP 收到 N-ACTION 的严格处理顺序（七步原子边界）

1. **关联级前置（Acceptor 侧，建立连接时）**：已完成 TLS 1.2+/1.3 双向认证，客户端证书 DER SHA-256 指纹精确命中该 Tenant `Active` Gateway Credential；`UserTenantContext` 由 Gateway 映射为 Gateway 租户上下文 `GatewayTenantContext`（`SET LOCAL app.tenant_id`）；Presentation Context 仅允许 SC SOP Class `1.2.840.10008.1.20.1`（Verification `1.2.840.10008.1.1` 若启用须独立 SOP Class 不在此响应业务；Storage Commitment 端口同时支持必要 Storage SOP Class 供 Q/R 另配端口隔离，SC 专用端口只放 SC 与 Verification）；Role Selection AC 按 `(1,0)` 回应对端为 SC 服务类 SCU，且后续 N-ACTION 必须在该角色协商生效的关联上到达。
2. **命令头初检（不读全数据集即可早拒）**：校验 `Command Data Set Type`、`Message ID` 关联内唯一（DIMSE 库完成）、`Requested SOP Class UID`、`Requested SOP Instance UID`、`Action Type ID`；不符时仍**消费/读取完当前消息数据流或按 PS3.7 早拒关闭 PDU 处理**（注意 PS3.7 10.1.4.2：Success/Warning 必须收完整数据集后才返回，Failed/Refused 可提前返回，但为防对端继续写阻塞导致连接异常，默认读完数据集到界定符再回失败 RSP，若发现超限字节数则直接关闭关联并记安全审计）。
3. **数据集边界解析**：流式/受控读取命令后续数据集（设单 N-ACTION 最大 Item 数上限，默认 10000，超过返回 `0x0213` 或 `0x0115` 并受 DCS 声明；禁止无界内存反序列化），严格检查必需 Tag、VR、Type 1C、SOP 实例去重、拒绝 `(0088,0130)/(0088,0140)/(0008,1111)`。
4. **身份与 Intent 匹配校验（数据库只读/校验阶段）**：
   - 用 `Transaction UID` 查 `StorageCommitmentIntent`（租户上下文内查询，RLS 保护）；要求存在、`tenant_id` 与证书对应租户一致、`gateway_id` 与 TLS 证书 `gatewayId` 相等、`intentStatus = Registered`（未过期：`expiresAt > now()`，未被认领/取消/过期）、绑定 `sessionId` 非空且该 Session 状态 = `Closed`。
   - **SOP 集合精确相等**：N-ACTION `Referenced SOP Sequence` 的 SOP Instance UID 集合与预登记 Intent 的 `sopInstanceUids` 集合**完全相等**（集合大小相等且互为子集；顺序无关但任一差异即拒绝）；每个 SOP 必须属于该 Session 的冻结期望集（`transfer_batch_item` 去重集合）且 `SOPClassUID` 与期望记录匹配。**禁止** SCP 在收到 N-ACTION 时悄悄修改期望集或替客户端裁剪 SOP 列表。
   - **子集规则说明**：预登记 Intent 本身就代表“本次 N-ACTION 打算承诺的子集”（典型是 `close` 后尚未 `SC成功` 的剩余实例全集，或客户端指定的不重叠子集）。因此 V1.0 的“N-ACTION SOP 集 == Intent 集”与“Intent 集是冻结期望集的子集”两条同时成立，既允许一次 `close` 分多次互不重叠 Intent 请求，也绝不允许 N-ACTION 临场多塞实例。
5. **单事务原子认领并返回受理**（Transaction 内 `SELECT ... FOR UPDATE` 锁 Intent 行 + 查活跃执行单唯一约束）：
   - 以 `SELECT ... FOR UPDATE` 锁定 Intent 行后复核 `intentStatus` 仍为 `Registered` 且 `expires_at > now()`（防止两个并发 N-ACTION 用同一 `Transaction UID` 重复认领；**数据库部分唯一索引 `uq_sc_active_item` 保证同一 Tenant 同一 SOP Instance 同一时间至多关联一个 `active_hold_released = false` 的活跃 SC 执行项**，见 6.5）。
   - 将 Intent `intentStatus` 从 `Registered → ConsumedByAction`（内部状态机见 6.3），创建 `StorageCommitmentTransaction` 执行记录（`executionStatus = Accepted`、`notificationStatus = PendingValidation`），快照固化 `transactionUid`、`sessionId`、`studyInstanceUid`、`gatewayId`、完整有序 SOP `(ClassUID, InstanceUID)` 列表、`expectedSopCount`、原请求接收关联标识与接收时间。
   - 同事务将本次认领实例的云端实例投影 `commitmentStatus` 从 `NotRequested`/`Failed` 更新为 `Requested`（仅允许这两个源状态；DB CHECK 或更新条件守卫），写入 Outbox 事件 `StorageCommitmentAccepted`（`schemaVersion="1.0"`）与审计事件（含 `transactionUid` 哈希/脱敏短码、`gatewayId`、`sessionId`、SOP 数，不含患者姓名）。
   - **提交事务后才返回 `0x0000` N-ACTION-RSP**。若事务回滚则返回 `0x0110` 且状态与接收前一致（Intent 保持 `Registered`，但因 SCP 无法向客户端保证未提交内部锁表状态，客户端按 4.3 规则默认使用新预登记 UID 重试）。
6. **异步执行与结果冻结阶段**：WorkerHost 消费 `StorageCommitmentAccepted` 拉取执行单，同事务将 `executionStatus` 置 `Verifying` 并将未完成实例投影 `commitmentStatus` 置 `Verifying`，随后对执行单内每个实例做 Storage Level 2（Full）核验（见第 5 节），收集每项成功/失败与 Failure Reason。核验完成后，在**单个数据库事务**内：① INSERT 不可变 `StorageCommitmentResult`（含规范化序列化的完整结果数据集内容、`resultHash`、`aggregateOutcome`）；② 将 `executionStatus` 置 `Verified`；③ 将 `notificationStatus` 推进为 **`Validated`**（含义严格等于 PRD §10.5 的“验证完成、结果集已冻结”，对应聚合 `aggregateOutcome = AllCommitted` 或 `FailuresExist`）；④ 更新实例云端投影 `commitmentStatus`（本项验证成功 → `Committed` 并记 `scCommittedAt`；本项失败 → `Failed` 并记 `failureReason`）；⑤ 写入 Outbox 事件 `StorageCommitmentResultReady` 触发投递调度。只有 `Failed` 数 == 0 才生成 EventType 1，否则（≥1 失败）生成 EventType 2（全部失败时 `Referenced SOP Sequence` 按 Type 1C 省略）。
7. **可立即评估场景说明**：PS3.4 J.3.2.1.3 允许 SCP 收到请求后立即评估并在**同一关联或另一关联**发 N-EVENT-REPORT（可在 N-ACTION-RSP 之前或之后发送事件，但若在同一关联，必须先完成 N-ACTION-RSP 发送再发 N-EVENT-REPORT，避免对端 DIMSE 状态机未就绪；本系统统一设计为**跨独立反向关联发送，先持久化执行单并回 `0x0000` RSP，再触发反向通知**——彻底解耦正反向生命周期）。

## 5. 存储验证等级、N-EVENT-REPORT 规范与结果生成

### 5.1 Storage Level 2 (Full) 精确核验规则（PS3.4 J.3.3.1.2 引用）

PS3.4 J.3.3.1.2 明确规定 SCP 必须按 Storage Service Class 的 **Storage Level 2 (Full)** 存储 SOP Instances（“shall store all Attributes, including Private Attributes”）。本系统 SC 承诺某 SOP 成功之前，必须同时满足以下 5 个可证条件，缺一不可：

1. **对象存在且归属正确**：`IngestionInstance`（或对象存储映射表）中该 SOP Instance 对应的有效版本存在，`objectStatus = Available`，属于当前 Tenant（RLS 强制）且未被隔离（不在 `ConflictQuarantined` 隔离记录中充当有效版本——若实例冲突且无有效一致版本则承诺失败；若已存在先前 `Available` 的同字节权威对象且匹配冻结期望集校验规则，按 5.2 哈希一致处理）。
2. **BYOS 实际字节核验（不只查 DB 行）**：Worker 从 `StorageProfile` 指向的 BYOS 打开该版本对象流，**流式读取真实字节**，同时计算 SHA-256 与累计字节数；要求：
   - 字节数 == 数据库 `StorageObject.byteLength`（且 == Gateway 上传时 `UploadReceipt.byteLength`）；
   - 计算所得 SHA-256（转小写 hex 与 RFC 9530 Base64 双格式比对）== `StorageObject.sha256`（最终 Canonical Part 10 字节哈希）。**ETag 绝不用作哈希比对依据**（Multipart ETag 不是内容 MD5/SHA-256）。
3. **PS3.10 与身份一致性核验（Storage Level 2 对“存的就是这个实例”的要求）**：流式解析该字节流的 PS3.10 文件头（File Meta Information、Transfer Syntax UID）及数据集头部至 Pixel Data 前（**不将整个像素数据载入内存**），核对：
   - 数据集内 `SOP Class UID (0008,0016)` == 请求引用的 `Referenced SOP Class UID (0008,1150)`，且与数据库 `sop_class_uid` 一致；
   - 数据集内 `SOP Instance UID (0008,0018)` == `Referenced SOP Instance UID (0008,1155)`，File Meta 的 `Media Storage SOP Class UID (0002,0002)` / `Media Storage SOP Instance UID (0002,0003)` 与数据集一致（Canonical Part 10 保证一致）；
   - 私有属性未在服务端入库时被剥离（原始字节整体存储未重写 = 天然保留私有属性；若云端存在元数据重写场景则只允许写侧不可变原字节存储，SC 侧核验的就是这唯一不可变对象字节，不重写再存）。
4. **持久性与加密可解性**：对象若采用 `EnvelopeAesGcm` 信封加密，SC 校验流必须实际解密读取完整明文流并算 SHA-256（不能只对密文长度估算或跳过解密）；KMS 数据密钥解封失败 = SC 承诺失败（Failure Reason `0x0110` Processing failure 或 `0x0213` Resource limitation 视是否瞬时资源问题）。若采用 `SseKms` 则由 S3 服务端解密返回对象字节，SC 同样流式校验明文 SHA-256。
5. **索引状态区分（SC 成功与 Manifest 完整的边界）**：SC 承诺验证的是“存储本身安全保管”，**不要求** `indexStatus == Indexed` 才可判 SC 成功；但是 `ManifestFinalized` 额外要求 `Available + Indexed + SC成功`（见 PRD 8.5 与第 9 节）。若 SC 成功时 `indexStatus` 仍为 `Pending/Indexing`，后续索引完成后自然满足清单条件；若后续永久索引失败则清单进入 `ClosedWithExceptions`，不回滚已发出的存储承诺（存储承诺与索引解耦）。

### 5.2 字节冲突与跨会话重传时的承诺语义

- **正常路径**：同 Tenant 同 SOP Instance 已存在 `Available` 且 SHA-256 与本次期望/已有上传一致的权威 `StorageObject`，则直接对该对象做 Level 2 核验，成功即承诺。
- **冲突隔离实例**：若某 SOP Instance UID 在上传时发生过不同字节冲突（`SOP_INSTANCE_CONFLICT` / `ConflictQuarantined`），只有**冻结期望集对应的权威有效对象**存在且通过 Level 2 字节与 SOP 身份校验时才可承诺成功；若该实例在期望集中没有任何通过哈希核验的 `Available` 版本，则承诺失败（Failure Reason `0x0112` No such object instance——按 PS3.3 语义 “No such object instance” 在存储承诺中表示 SCP 未保管可确认的对象实例；若因内部读取失败非“不存在”则优先用 `0x0110` Processing failure，避免让 Gateway 误以为对象从未到达而盲目覆盖——配合 Error Comment 不允许在 N-EVENT-REPORT dataset 里加自定义文本，所以具体原因完整写入云端审计与运维查询接口，Failure Reason 严格从下表选）。

### 5.3 Failure Reason `(0008,1197)` 取值表（PS3.3 Storage Commitment IOD）

`Failure Reason` VR = `US`，仅出现在 **EventType 2 的 `Failed SOP Sequence` 项内**（Type 1）。**严禁**把 Failure Reason 值塞进 N-ACTION RSP 的 `Status (0000,0900)` 字段（尽管数值常相同，标准定义位置与类型不同）。本系统 SCP 只使用以下 5 个标准值：

| Failure Reason (US) | 标准含义 | 本系统触发场景（映射自 5.1 核验失败原因） | Gateway 侧预期动作 |
|---|---|---|---|
| `0x0110` | Processing failure | BYOS 读取内部错误、解密失败且非容量问题、流式解析发现对象非合法 Part 10 或内部校验器异常 | 重新检查对象/重传该 SOP 到新 Session 并重发新 SC 请求 |
| `0x0112` | No such object instance | 期望/请求的实例在有效 `Available` 存储中不存在（如从未上传成功、已被授权保留策略清除、冲突后无有效版本） | 确认 Spool 本地文件，通过新 Session 补传后重新发起 Storage Commitment |
| `0x0213` | Resource limitation | 读取 BYOS 遭遇限流/配额/临时容量保护，无法在重试预算内完成核验 | 延迟后新建 Intent 重试（无需先重传文件） |
| `0x0122` | Refused: SOP class not supported | 请求的 SOP Class UID 不在本系统 V1.0 支持的 Storage SOP Class 列表内（或不支持的非标准私有 SOP Class） | 记录 DCS 不支持项，不重试无意义同类请求，业务按异常终结处理 |
| `0x0119` | Class/Instance conflict | 实例在库中对应的 `SOP Class UID` 与请求 `Referenced SOP Class UID` 不一致，或 SOP Instance 存在冲突隔离导致类/实例不匹配 | 排查上游 SOP Class/Instance UID 生成冲突，必要时人工处理冲突隔离 |

> 接收方（Gateway SCU 解析 N-EVENT-REPORT 时）兼容策略：除上述 5 个已知值外，若对端其他 SCP 返回了 PS3.3 其他标准 `Failure Reason` US 值，Gateway 必须原样按整数记录为失败项（展示原始 US 码）而**不得因未知枚举抛解析异常导致整份 N-EVENT-REPORT 拒绝**，因为集合一致性校验依赖所有引用项都被归类到成功或失败。

### 5.4 N-EVENT-REPORT 规范（PS3.4 J.3.3.1 Table J.3-2 + PS3.7 10.1.1 Table 10.1-1）

#### 5.4.1 Command Set（注意全部用 `Affected` 前缀 Tag）

| Tag | 名称 | VR | 值（本系统发送） | 说明 |
|---|---|---|---|---|
| `(0000,0100)` | Command Field | US | `0x0100`（RQ）；`0x8100`（RSP） |  |
| `(0000,0110)` | Message ID | US | 本次反向关联内唯一且不与未完成操作冲突 | RSP 里对应的是 `Message ID Being Responded To (0000,0120)` |
| `(0000,0800)` | Command Data Set Type | US | `0x0102`（必有数据集） | RSP 为 `0x0101` |
| `(0000,0002)` | **Affected** SOP Class UID | UI | `1.2.840.10008.1.20.1` | 绝不用 `(0000,0003)` |
| `(0000,1000)` | **Affected** SOP Instance UID | UI | `1.2.840.10008.1.20.1.1` | 与 dcm4che `as.neventReport(UID.StorageCommitmentPushModel, UID.StorageCommitmentPushModelInstance, ...)` 一致；绝不用 `(0000,1001)` |
| `(0000,1002)` | Event Type ID | US | `1` 或 `2` | **在 Command Set 中，不在数据集内** |

#### 5.4.2 Event Information（数据集）两种事件精确结构

通用不变量（PS3.4 J.3.3.1.2 末段强制要求）：
- 数据集必须包含与发起 N-ACTION **完全相同的 `Transaction UID (0008,1195)`**。
- 发起 N-ACTION 的全部 SOP Instances 必须完整出现在本事件的 `Referenced SOP Sequence (0008,1199)` 与 `Failed SOP Sequence (0008,1198)` 的并集中，**两序列互不重叠**（成功项不能同时出现在 Failed 中，反之亦然；按 `(SOP Instance UID)` 判重，引用项数合计 == 原请求实例数）。
- **V1.0 省略所有 Type 3 可选定位属性**：不发送顶层或项内 `Retrieve AE Title (0008,0054)`（若未来启用，遵守 J.3.3.1.1.1：要么只在序列外且对全序列实例有效，要么只在部分/全部项内，不能内外混用；Gateway 收到的接口不依赖它）、不发送 `Storage Media File-Set ID (0088,0130)` / `Storage Media File-Set UID (0088,0140)`。省略这些 Type 3 属性完全合规，避免向 Gateway 暗示不存在的 DIMSE C-MOVE Retrieve AE 路由。

| 字段 | Tag / VR | EventType 1：Storage Commitment Request Successful | EventType 2：Storage Commitment Request Complete – Failures Exist |
|---|---|---|---|
| `Event Type ID`（Command Set） | `(0000,1002)` US | `1` | `2` |
| `Transaction UID` | `(0008,1195)` UI | Type 1（顶层） | Type 1（顶层） |
| `Referenced SOP Sequence` | `(0008,1199)` SQ | **Type 1，必填非空**，只列本次全部成功项（此时为原请求全集） | **Type 1C**：只要 ≥1 个成功项就**必须存在且非空**并**只列成功项**；若 **0 个成功项则必须省略整个属性**（不能出现空序列或 0 长 SQ——J.3.3.1.1 Table J.3-2 与 J.3.3.1.2 “shall be provided if ... one or more”） |
| `>Referenced SOP Class UID` | `(0008,1150)` UI | Type 1（每项） | Type 1（每项） |
| `>Referenced SOP Instance UID` | `(0008,1155)` UI | Type 1（每项） | Type 1（每项） |
| `Failed SOP Sequence` | `(0008,1198)` SQ | **禁止出现**（也不得为空序列占位） | **Type 1，必填非空**（EventType 2 至少 1 个失败项才成立）。**EventType 与序列归属在结果冻结落库时一次性决定**：结果冻结前仅对瞬时 BYOS/KMS 读取故障按 §9.3 做有界内部重验（默认最多 3 次指数退避）；一旦结果冻结写入 `StorageCommitmentResult` 落库，EventType（1 或 2）、`Referenced`/`Failed` 列表与 Failure Reason **永不改变**，绝不因冻结后重跑验证或重发而改发另一 EventType |
| `>Referenced SOP Class UID` | `(0008,1150)` UI | — | Type 1（每项） |
| `>Referenced SOP Instance UID` | `(0008,1155)` UI | — | Type 1（每项） |
| `>Failure Reason` | `(0008,1197)` US | — | Type 1（每项，取 5.3 表值） |

> **持久化结果不可变规则（重试不产生自相矛盾事件的关键）**：一旦 Worker 完成 Level 2 核验并进入通知阶段，就把**本次确定的 EventType（1 或 2）、Referenced 列表、Failed 列表（含每项 Failure Reason）与规范化后的完整数据集字节/规范排序序列**作为一条不可变记录持久化到数据库（`StorageCommitmentResult`，以 `resultHash` 标识唯一内容，落库后禁止任何 UPDATE）。此后无论发送多少次重试、是否跨越新关联、是否网络中断未收到 RSP，**发送的数据集内容必须逐字节/逐属性一致**（序列项按 `(SOPClassUID, SOPInstanceUID)` Ordinal 排序后编码，确保重复序列化也确定性一致；命令头 `Message ID` 因是新关联或新消息可每次分配新的关联内唯一值，这属于 DIMSE 传输消息标识而非存储承诺语义内容）。绝不出现“第一次发失败列表 A，重试时偷偷改成成功”的情况——若 SCP 在持久化结果前发现可恢复瞬时失败，可在结果固化前做有界内部重试（默认最多 3 次指数退避，计入 SC 时延预算）；**固化后即为最终承诺结论**，失败项只能由 Gateway 后续补传并以新 Transaction UID 再次请求来闭环。

#### 5.4.3 N-EVENT-REPORT 在 Gateway 端期望收到的处理与 RSP

本系统作为 SCP 发出 N-EVENT-REPORT 后，校验 RSP 的规则：
- `Command Field (0000,0100)` = `0x8100`；
- `Message ID Being Responded To (0000,0120)` == 本次发送的 `Message ID (0000,0110)`（不匹配的旧响应忽略并记告警，不可终结当前通知）；
- 若 RSP 包含 `Affected SOP Class UID (0000,0002)` / `Affected SOP Instance UID (0000,1000)`（`U(=)`），则必须分别等于请求的 `1.2.840.10008.1.20.1` 与 `1.2.840.10008.1.20.1.1`，不等则视为无效响应（记协议告警，不标成功）；
- `Status (0000,0900)`（VR US）：
  - `0x0000`（Success）→ **成功送达确认**：SCP 内部将 `notificationStatus` 从 `NotifyPending`/`NotifyRetrying` 置为 `Reported`，停止重试，释放重试定时器，写入通知完成审计。
  - 非 `0x0000`（如 Gateway 业务落库失败返回 `0x0110`、`0x0213`、`0x0115` 等，或 `0x0124`）→ **绝不标 `Reported`**；按 6.4 退避策略在重试预算内重发**完全相同的数据集内容**（新关联、新 `Message ID`）；若收到 `0x0124`（Not authorized）或连续失败达到告警阈值，触发高优先级运维告警（DIMSE 对端配置/授权不匹配或回调端故障），但**不得因此把 Spool 已验证对象删除或修改承诺结论**。

## 6. 反向连接管理、跨关联身份一致性、状态机与幂等并发

### 6.1 跨关联与 AE Title 严格规则（PS3.4 J.3.3.1.2 强制）

标准原文：*“An SCP shall be capable of issuing the N-EVENT-REPORT on a different association than the one on which the N-ACTION operation was performed... When responding on a different Association, the SCP must use the same AE Title as it used on the original Association, because the DICOM Standard defines a Service between two peer applications, each identified by an AE Title.”*

落地到本系统的精确设计：
1. **Cloud VNA SC SCP AE Title 唯一身份**：每个 Cloud VNA 部署（每个 SC 服务集群，经 Ingress/TCP 负载均衡暴露同一逻辑 AE）配置**唯一对外 SC SCP AE Title**（默认如 `CVNA_SC_SCP`，可通过配置调整但同一站点对其所有 SC 端口实例一致，长度 ≤16，符合 DICOM AE 字符集：大写字母/数字/空格/下划线，不以空格/下划线开头或结尾——部署初始化校验拒绝非法 AE Title）。
   - 正向关联：Gateway 连接的 `Called AE Title` == 该 `SCP AE Title`（DIMSE 层严格校验 Called AE 匹配监听配置，否则按 PS3.8 拒绝关联 `Called AE Title Not Recognized`）；Cloud VNA 记录的 `originalCalledAeTitle` = 该值。
   - 反向关联：Cloud VNA 作为 Association Requestor 发起连接时，**`Calling AE Title` 必须严格等于原关联的 `Called AE Title`（即同一个 `CVNA_SC_SCP`，不可另起名为 `CVNA_NOTIFY` 的 AE）**；反向的 `Called AE Title` = 目标 `GatewayCallbackProfile.callbackAeTitle`（Gateway 回调监听端配置的 AE Title，在关联校验时 Gateway 端必须接受该 Called AE）。
   - 同一 Gateway 在同一时刻若配置了多个 `GatewayCallbackProfile`（多目标场景），Storage Commitment 的回调目标**永远只取该 SC 请求来源 Gateway 绑定且状态 `Active` 的唯一默认 SC 回调配置**（Gateway 注册/`GatewayCallbackProfile` 中 `isDefaultForStorageCommitment = true` 且未停用）；禁止用回调地址“猜测”或由 N-ACTION 数据集中任何字段指定 IP/AE。
2. **不把 N-EVENT-REPORT 绑死在 N-ACTION 关联上**：正向 N-ACTION 关联在收到 `0x0000` RSP 后**允许并预期随时被 Gateway 释放**（PS3.4 J.3.2.1.2：“At any time after receipt of the N-ACTION response, the SCU may release the association”）。Cloud VNA 的 Worker **绝不假设 N-ACTION 关联仍然存活**，永远按预登记的 `GatewayCallbackProfile`（mTLS 客户端证书配置 + 目标主机/端口/AE）新建反向 DIMSE TLS 连接。
   - 特殊说明：Cloud VNA 主动向 Gateway 发起 TCP 连接，因此连接方向是 **Cloud VNA → Gateway 回调监听端口**；在此基础上应用层 Association 请求由 Cloud VNA（Association Requestor）发出、Role Selection 声明 Cloud VNA 为 SC 服务类 SCP（RQ `(0,1)`，Gateway AC `(0,1)` 接受）以发送 N-EVENT-REPORT RQ PDU。方向辨析：**TCP 连接发起方 = Association Requestor = Cloud VNA；服务类 SCP 角色 = Cloud VNA；DIMSE 消息 RQ 发送方 = Cloud VNA**。三者在此处恰好重合，但与“正向 N-ACTION 的 Requestor=Gateway”相反，测试矩阵必须双向分别断言。
3. **预发送准入检查（SP0/M4 校验项）**：Worker 发送 N-EVENT-REPORT 前在代码中强制断言：
   - TLS 握手成功，对端（Gateway）服务器证书链受信任（或按 Gateway 固定证书指纹 pin 校验，V1.0 采用 Gateway 客户端/服务器双向证书体系：Cloud VNA 校验 Gateway 回调服务器证书指纹绑定或有效 CA 链 + SAN 匹配 `callbackProfile` 主机名/IP）；
   - A-ASSOCIATE-AC 中 Presentation Context 接受 `1.2.840.10008.1.20.1` 且 Abstract Syntax 匹配；
   - AC 的 Role Selection 项中 SOP Class UID = `1.2.840.10008.1.20.1` 且 **`SCP-role == 1`（本端作为 Requestor 的 SCP 角色被接受）**，同时 `SCU-role` 为 `0`（若对端库实现把未提角色省略按默认规则处理，本系统严格校验显式返回 `SCP-role == 1`）；
   - 全部满足后才发送 N-EVENT-REPORT-RQ PDU；否则释放关联（A-RELEASE-RQ/RP），`notificationStatus` 置 `NotifyRetrying` 并记 `RoleSelectionRejected` 原因码供运维诊断。
4. **关联级异常处理**：TCP 连接失败、TLS 握手失败、Association RJ（对端拒绝）、AC 中未接受 SC SOP Class 或 Role Selection 不符、发送超时、未在响应超时（默认 30s 可配）收到 RSP、收到非 `0x0000` RSP——全部归为“本次通知尝试未确认”，**保持结果记录不变**，按 6.4 退避计划重试，直到收到合法 `0x0000` RSP 或进入运维介入态（见 6.4 永不静默丢弃规则）。

### 6.2 Gateway 端（SCU）对 N-EVENT-REPORT 的身份验证与落库顺序

以下同时作为 Cloud VNA 侧联调契约与对 Gateway 仓库设计的强制验收要求（写入 `contracts/` 的 DCS 与 SC 时序契约）：

1. **双向 TLS 与服务端身份**：Gateway 回调监听端要求客户端证书（mTLS），校验对端证书指纹/CA 链匹配所信任的 Cloud VNA SC SCP 客户端证书指纹（预登记在 Gateway 侧，或按受信 CA + Cloud VNA 明确证书指纹绑定）；未通过 mTLS 直接在 TLS 层拒绝。
2. **关联层身份**：`Calling AE Title` == 预登记的 Cloud VNA SC SCP AE Title（且与正向 SC SCP 的 `Called AE Title` 一致）；`Called AE Title` == 本回调端配置的 `callbackAeTitle`；Role Selection 接受对端 `SCP-role=1`（即 Gateway 在 AC 返回 `(0,1)`）；Presentation Context 接受 `1.2.840.10008.1.20.1`。
3. **N-EVENT-REPORT 消息级身份与集合一致性**：
   - Command Set `Affected SOP Class UID == 1.2.840.10008.1.20.1` 且 `Affected SOP Instance UID == 1.2.840.10008.1.20.1.1`；
   - `Transaction UID` 在本地活跃事务表中存在（该 Gateway 自己发起并收到过 `0x0000` N-ACTION-RSP 的 Transaction UID，或正处于等待结果的活跃集合中——**绝不处理本地从未成功请求过的 `Transaction UID`**）；
   - 把 `Referenced SOP Sequence`（若存在）与 `Failed SOP Sequence` 的实例集并集与该 `Transaction UID` 本地记录的请求全集比较：**必须完全相等且两序列互不重叠**（EventType 1 时 Failed 必须不存在；EventType 2 时 Failed 必须非空且每项带合法 US `Failure Reason`）。不相等、重叠、重复或 EventType 非法 → 落安全审计并返回**非 `0x0000` RSP**（如 `0x0115` Invalid argument value 或 `0x0113` 事件类型不识），不修改任何实例状态。
4. **Gateway 本地状态更新（Gateway 侧原子事务）**：
   - EventType 1：全部引用项标记 `Committed`（本地 Spool 状态 `SCCommitted`）；
   - EventType 2：**仅** `Referenced SOP Sequence`（成功序列，不是失败项！常见笔误陷阱）中标 `Committed`，`Failed SOP Sequence` 中标 `SCFailed`（记录 `Failure Reason`）；未涉及的其他 Spool 实例保持原状态；
   - 关闭该 `Transaction UID` 的活跃状态（标记已终结，不再接受同 UID 后续事件；但若随后收到**内容完全相同的重复事件重发**——例如 Gateway 其实已提交但 RSP 在路上丢失——Gateway 对“已终结且内容指纹完全相同的重复 `Transaction UID` + 相同结果集”应幂等返回 `0x0000`，而不是报错，从而让 Cloud VNA 停止重试；若同 UID 到达**内容不同**的结果则返回非成功并告警！这一点兼顾了 6.4 重试可靠性与 `Transaction UID` 不复用语义）。
   - **必须先将上述本地状态写入 Gateway 本地数据库提交成功后，才返回 `0x0000` N-EVENT-REPORT RSP**。若 DB 写失败/回滚 → 返回 `0x0110`（Processing Failure）或 `0x0213`（Resource limitation），确保“SCU 回了 `0x0000`”在语义上等于“结果已被 Gateway 持久化确认”。

### 6.3 状态机精确定义（删除 `Acknowledged`，分离内部执行与通知投递状态）

SC 领域不使用含义模糊的 `Acknowledged`（它容易混淆“N-ACTION 已回 0x0000”与“N-EVENT-REPORT 已回 0x0000”）。明确拆成三层状态：

#### A. 预登记 Intent 状态（`StorageCommitmentIntent.intentStatus`，与 ING §4.3.5 完全一致的四态）

| `intentStatus` | 含义 | 合法后继状态 |
|---|---|---|
| `Registered` | 已预登记（HTTPS `PUT /api/v1/gateway/commitment-intents/{transactionUid}` 成功），未过期、未被 N-ACTION 认领 | `ConsumedByAction`（被合法 N-ACTION 原子认领）、`Expired`（超过 `expiresAt` 定时清理任务标记）、`Cancelled`（仅当仍为 `Registered` 且未被认领时可取消作废；V1.0 取消仅允许预登记所属 Gateway 自身在未发 N-ACTION 前调用受控取消或由系统租户管理员运维操作并审计，不提供匿名接口） |
| `ConsumedByAction` | 已通过 N-ACTION 全量校验并原子认领，关联唯一 `StorageCommitmentTransaction`（`transactionId` 非空） | 终态（Intent 作为一次性准入票据已被消费，后续生命周期看关联执行单的 `notificationStatus`） |
| `Expired` | 到期未使用（`expiresInSeconds` 默认 `86400` 秒，允许范围 `60`–`86400` 秒，见 ING §4.3.5） | 终态（不可复活；需要承诺重新预登记新 UID） |
| `Cancelled` | 未认领前被取消作废 | 终态 |

数据库约束：`CHECK (intent_status IN ('Registered','ConsumedByAction','Expired','Cancelled'))`；仅 `intentStatus = Registered` 且 `expires_at <= now()` 的记录可被定时任务改为 `Expired`。API 响应只输出 `intentStatus`（以及 `PUT`/`GET` 契约规定的字段），**不输出 `status` 别名**（与 ING §4.3.5 完全一致，避免双字段歧义）。

#### B. 执行阶段与通知状态（`StorageCommitmentTransaction` 双字段，枚举与 PRD §10.5、ING §4.3.5 严格一致）

`executionStatus`（后台 Level 2 执行进度，供运维查看）取值仅 3 个：`Accepted`（N-ACTION 已受理落库）→ `Verifying`（Worker 正在执行 Level 2 核验）→ `Verified`（结果已冻结落库）。`executionStatus` **没有取消终态**（结果一旦产生绝不撤销，见不可变规则）。

`notificationStatus`（结果通知状态，**严格 5 值枚举，DB `CHECK` 约束固定为这 5 个值，绝无 `Acknowledged`、绝不混入其他字符串**）：

`PendingValidation` → `Validated` → `NotifyPending` → `Reported`（成功直线）；未确认分支为 `NotifyPending → NotifyRetrying → NotifyPending`（到点重领再发）与 `NotifyRetrying → Reported`（重试中遇到历史在途响应成功或迟到的合法成功 RSP 亦可收敛，见守卫说明）。

| `notificationStatus` | 精确定义（进入条件） | 后续合法转移 |
|---|---|---|
| `PendingValidation` | N-ACTION 全量校验通过、认领落库后初始值（对应 `executionStatus = Accepted`/`Verifying`）；结果集**尚未**验证冻结，`aggregateOutcome = null` | `Validated`（仅由 Level 2 完成且 `StorageCommitmentResult` 成功 INSERT 的同一事务推进） |
| `Validated` | 验证完成、结果集已冻结（`StorageCommitmentResult` 与 `aggregateOutcome` 已持久化，实例投影已同步），投递调度器尚未接管 | `NotifyPending`（调度器原子领取待发送任务时转移并写投递租约；首次 `Validated → NotifyPending` 通常毫秒级完成） |
| `NotifyPending` | 调度器已领取冻结结果并正在/准备执行一次 N-EVENT-REPORT 投递（持有未过期 `notifyLeaseUntil` 投递租约） | `Reported`（收到合法 `0x0000` RSP）或 `NotifyRetrying`（本次尝试确认失败/超时，释放租约并排定 `nextRetryAt`） |
| `NotifyRetrying` | 上一次投递尝试未获合法 `0x0000` RSP，处于退避等待期（`nextRetryAt` 非空，`notifyLeaseUntil` 已清空） | `NotifyPending`（到达 `nextRetryAt` 被调度器重新领取时）或 `Reported`（特殊情形：上一次“客户端已处理但响应丢失/超时”后，迟到的重复消息对账或同连接迟到 `0x0000` RSP 在对应关联仍可归属时到达且匹配本次执行单未过期 `outboundMessageId`——允许直接收敛 `Reported`，由 `NotificationAttempt` 表按已记录尝试核对归属） |
| `Reported` | 收到匹配已记录尝试、含 `Status = 0x0000` 且可选 `Affected*` 回显一致的 N-EVENT-REPORT RSP | 终态（停止一切重试，清空 `nextRetryAt` 与租约，写 `reportedAt` 并置实例项 `active_hold_released = true`） |

- 聚合结果字段 `aggregateOutcome`（`StorageCommitmentResult` / `StorageCommitmentTransaction` 上的业务结论，不随 `notificationStatus` 改变）：`AllCommitted`（EventType 1）/ `FailuresExist`（EventType 2，附 `succeededCount` 与 `failedCount`）；在 `PendingValidation → Validated` 的同一事务内写入，**一经写入不可更改**（未冻结前为 `null`）。
- 状态转换统一使用 PostgreSQL 乐观锁 `version` 列（`UPDATE ... WHERE id = $1 AND version = $2 AND notification_status = $expectedFrom`）或 `SELECT ... FOR UPDATE` 行锁，更新受影响行数 ≠1 时放弃本次并发操作并重新读取最新状态，绝不覆盖并发结果。
- **`Reported` 是通知成功终态，只表示 SCP 的 N-EVENT-REPORT 得到了 Gateway 的 `0x0000` 确认；不直接触发本地 Spool 删除（Gateway 侧 Spool 删除另有条件，见 8 节）。**

#### C. 网关侧（SCU）本地事务视图（非 Cloud VNA 表，供 DCS 与对账对齐）

`PendingUpload → Uploaded（Spool 就绪）→ SCRequested（N-ACTION 已发，未收 RSP）→ SCAccepted（收到 0x0000 N-ACTION-RSP，等待 N-EVENT-REPORT）/ SCTimeoutUnknown（N-ACTION 超时未收 RSP）→ Committed（仅由通过全部身份与集合校验、且本地 DB 事务提交成功的 N-EVENT-REPORT 中 Referenced 成功序列驱动）/ SCFailed（EventType 2 的 Failed 序列项，附 Failure Reason）`。通用上传任务完成状态 `Delivered` 绝不直接映射 `Committed`。

### 6.4 重试策略：N-ACTION 与 N-EVENT-REPORT 必须分开规定

| 阶段 | 重试主体与触发 | 退避序列（默认配置，可经配置覆盖） | 幂等键 / 消息标识规则 | 终止与上限策略 |
|---|---|---|---|---|
| N-ACTION（Gateway → Cloud VNA） | Gateway SCU | 对网络超时/连接失败：建议 30s、60s、120s（带 ±20% 抖动）；对失败 RSP `0x0213`/`0x0110`：建议 60s、300s 退避 | **重发 N-ACTION 必须新建预登记 `Transaction UID`**（本设计 DCS 保守声明，规避“未收到 RSP 但服务端已受理”歧义；仅当上层业务明确查运维镜像确认从未创建执行单时才允许人工重试，同样建议新 UID）。重新发前保证该批 SOP 仍处于 Spool 未删除 | 客户端配置最大尝试次数（建议 5 次）后进入人工运维告警态，保留 Spool，绝不删除文件 |
| N-EVENT-REPORT（Cloud VNA → Gateway） | Cloud VNA WorkerHost 调度器 | 有界前段 + **长尾持续低频重试**：前 10 次按 `30s, 60s, 120s, 300s, 600s, 900s, 1800s, 1800s, 3600s, 3600s`（带 ±15% 随机抖动防多执行单同刻惊群）；此后固定**每 2 小时（7200s，带抖动）一次无限期重试**，直至收到 `0x0000` | **重发的是持久化的完全相同的 `StorageCommitmentResult` 数据集内容**（相同 `Transaction UID`、相同 EventType、相同 Referenced/Failed 序列与每项 Failure Reason；序列项编码顺序固定 Ordinal 排序）。命令头 `Message ID` 每次在新关联中重新取唯一值（仅作关联内匹配）。**绝不修改结果内容、绝不重跑 Level 2 把失败偷偷改成成功、绝不新建第二个 `Transaction UID` 发送同一结果** | **永不因重试次数耗尽而丢弃结果、永不虚标 `Reported`**；`attemptCount >= 20` 或距离 `NotifyPending` 超过 30 分钟（可配）未确认时，触发 `SCNotificationStalled` 告警（站内通知 + 运维指标 + 可选外部 Webhook 告警通道），提供运维修复网络/白名单/Role Selection 配置后自动续重试，收到 `0x0000` 即告警自动恢复关闭 |

> 为什么“超时后先查运维镜像，默认重试用新预登记 UID”与“N-EVENT-REPORT 重发相同结果”不矛盾？前者是 **SCU 重发请求**（新请求天然需要新 `Transaction UID` 以区分事务，标准规定失败状态后旧 UID 不可复用）；后者是 **SCP 重发同一事务的结果通知**（PS3.4 要求结果携带与发起 N-ACTION **相同**的 `Transaction UID`，因此跨关联重发必须保持原 `Transaction UID` 与原结果内容不变）。这两组规则方向相反但逻辑自洽。

### 6.5 幂等、唯一约束、并发与 Worker 崩溃恢复

数据库约束（PostgreSQL，迁移脚本在 M4 创建，写入 PRD §14 数据不变量补充）：
1. `commitment_intent`：`UNIQUE (transaction_uid)`（**全局唯一约束**兜底跨租户/跨 Gateway 碰撞；正常查询均在 RLS 租户上下文内进行，跨 Gateway/跨 Tenant 访问一律 `404`；若全局唯一冲突来自他租户占用则返回不含归属信息的通用 `409 INTENT_CONFLICT` 或直接视为客户端 UID 生成冲突换 UID）；展开关联表 `commitment_intent_item (tenant_id, intent_id, sop_instance_uid, sop_class_uid)` 加 `UNIQUE (intent_id, sop_instance_uid)`（预登记阶段 SOP 已去重，此约束作最后防线；**允许**提前为多个互不重叠子集预登记 Intent，活跃执行互斥由 6.5-2 的 `uq_sc_active_item` 在认领/预登记在途过滤处保证）；Intent 过期清理按 `expires_at <= now() AND intent_status = 'Registered'` 批量幂等更新为 `Expired`。
2. `storage_commitment_transaction`（SC 执行单）：
   - `UNIQUE (tenant_id, transaction_uid)`；子表 `storage_commitment_item (tenant_id, transaction_id, sop_instance_uid, item_state, failure_reason, active_hold_released, ...)` 另加 `CHECK (item_state IN ('Pending','Succeeded','Failed'))`，`UNIQUE (tenant_id, transaction_id, sop_instance_uid)`。
   - 活跃防重叠：对 `storage_commitment_item` 建立**部分唯一索引**：`CREATE UNIQUE INDEX uq_sc_active_item ON storage_commitment_item (tenant_id, sop_instance_uid) WHERE active_hold_released = false;` —— `active_hold_released`（默认 `false`）的解除规则严格定义为：
     - **正常解除**：所属执行单 `notificationStatus` 转为 `Reported` 的同一事务内，将该执行单全部子项 `active_hold_released` 置 `true`（结果无论是全成功还是部分失败，都已在通知送达对端闭环后释放占用，此后失败项才能安全地发起新的补传+新 SC 请求）。
     - **受控运维解除（不改变结果、不中断原结果重试）**：仅当某执行单因对端长期失联等原因导致 `NotificationAttempt` 已阻塞且**业务上已由新会话补传完成或需先行解绑其他无关新事务**时，经平台运维审批工单（双人复核）写入 `active_hold_released = true` 并记录不可删除审计。注意：解除的只是**并发占用标记**，执行单自身的 `notificationStatus` **保持不变**（若为 `NotifyRetrying` 仍继续重发原冻结结果直至 `Reported`），绝不新增第六个状态值、绝不篡改 `StorageCommitmentResult`。
     - 同一 SOP 已有 `active_hold_released = false` 的在途项时，新建 Intent 若显式包含该实例返回 `409 INTENT_CONFLICT`（`subCode="SC_ITEM_IN_FLIGHT"`）；N-ACTION 认领阶段同样复查 `uq_sc_active_item` 插入冲突，捕获唯一冲突后整事务回滚并返回 `0x0213`（Resource limitation，Error Comment `item-in-flight`），保证绝不会出现同一 SOP 同时存在两份在途结果。
3. 崩溃恢复（WorkerHost 重启/租约超时）：
   - `executionStatus IN ('Accepted','Verifying')`（此时 `notificationStatus = PendingValidation`）且 `leaseUntil`（默认 60s，执行中心跳续约）过期的执行单，由恢复调度器用 `FOR UPDATE SKIP LOCKED` 接管，将 `executionStatus` 重置回 `Accepted` 重跑 Level 2 校验（幂等，因为结果表 `UNIQUE (tenant_id, transaction_id)` 约束确保尚未写入结果；若写入事务已提交但 Worker 在提交后崩溃，则 DB 中已存在结果且状态已是 `Validated`，恢复扫描不会回退 `Validated`）；
   - `notificationStatus = NotifyPending` 且 `notifyLeaseUntil` 过期的执行单由恢复扫描改为 `NotifyRetrying` 并将 `nextRetryAt` 置为 `now()`，立即可被重新领取；
   - 每次通知尝试开始前在 DB 中 UPSERT/INSERT 一条 `NotificationAttempt`（含 `attemptNo`、`outboundMessageId`、发送目标回调配置 ID、`startedAt`，并与执行单租约同事务提交）后将 `attemptCount` 递增并写 `lastAttemptAt`；若在收到 RSP 前 Worker 崩溃，恢复后从 `NotifyRetrying` 重发持久化的同一 `StorageCommitmentResult`——由于 Gateway 端按 6.2-4 对“已处理过且内容完全相同的重复 `Transaction UID`”幂等回 `0x0000`，即便上一次 RSP 丢失也能最终安全收敛到 `Reported`（迟到 RSP 归属核对直接查 `NotificationAttempt.outboundMessageId`）。

## 7. HTTPS 辅助接口契约与幂等实现细节（`IngestionHost` 承载）

### 7.1 承载位置、身份认证与路由边界

- 两个端点均挂载在 **`IngestionHost`** 的 `/api/v1/gateway/commitment-intents/{transactionUid}` 下，归属 OpenAPI 文件 **`contracts/openapi/v1/ingestion-openapi-v1.json`** 的 `commitment-intents` tag（与入库接口共用同一个 Gateway 数据面 OpenAPI 文档，不另起相互冲突的 `/api/v1/gateway` 描述文件）。`ApiHost` **不注册**这两个路径（架构测试验证路由表）。
- 认证方式：**Gateway 机器身份 mTLS**（与入库上传同一套 TLS 与凭证校验管线：TLS 握手校验证书链/EKU/有效期 → 证书 DER SHA-256 指纹精确匹配 DB `Active` 且 `credentialStatus` 未吊销记录 → 建立 `GatewayTenantContext` → 事务首条 `SET LOCAL app.tenant_id`）。本组 HTTPS 接口**仅使用 HTTPS 上的 mTLS 身份**，绝不读取 `GatewayId`/`TenantId` 请求头或 Body 字段建立身份；Body 出现 `tenantId`/`gatewayId` 因 `additionalProperties: false` 直接返回 `400`。跨 Gateway 访问同一 `transactionUid` 返回 `404`（`code="ING_RESOURCE_NOT_FOUND"`），审计记录越权探测（审计中记真实客户端证书对应 `gatewayId` 与目标哈希/短码，不写对方数据）。

### 7.2 `PUT /api/v1/gateway/commitment-intents/{transactionUid}` 完整契约

请求头：`Content-Type: application/json`、`Idempotency-Key: <1..128 ASCII>`（必填；缺失返回 `400` `ING_IDEMPOTENCY_KEY_INVALID`）。URL `{transactionUid}` 为合法 DICOM UID（不匹配 §4.2 `ING_UID_INVALID` 规则返回 `400`）。

请求 Body JSON 示例（`additionalProperties: false`）：

```json
{
  "sessionId": "019c2f7a-3b4c-7d5e-8f01-1234567890ab",
  "expiresInSeconds": 7200
}
```

- `sopInstanceUids` 省略时的默认集（见 ING §4.3.5）：该 Session 冻结期望 SOP 集中当前 `commitmentStatus ∈ {NotRequested, Failed}` 且当前无 `active_hold_released = false` 活跃 SC 执行项的全部 SOP。显式给出 `sopInstanceUids` 时，数组非空、无重复、元素全为合法 UID、全部属于冻结期望集且不含已 `Committed` 或已在途实例（否则返回 `422` 或 `409`，细码见 ING §4.2/4.3.5）。
- `sopSetSha256` 算法（确定性纯函数）：把本 Intent 全部 SOPInstanceUID 字符串放入 `string` 数组按 **`StringComparer.Ordinal`（基于 UTF-16 码元序；合法 DICOM UID 只含 ASCII 数字和 `.`，等价于 ASCII 字典序，如 `1.2.3.10` < `1.2.3.2`）** 升序排序 → 用单个换行符 `\n`（LF，U+000A）拼接，**末尾不加换行符** → 以 UTF-8（无 BOM）编码为字节 → 计算 SHA-256 → 转为 **64 位小写十六进制字符串**。示例：对两个 SOP UID `["1.2.3.2", "1.2.3.10"]`，排序后为 `1.2.3.10\n1.2.3.2`（末尾无 `\n`）。
- 规范化请求指纹 `requestHash`（用于幂等判定）：对规范化后的 Body 做确定性序列化（字段固定按字典序输出 `expiresInSeconds`（解析默认值后）与排序后的 `sessionId`、`sopInstanceUids`），计算 SHA-256；存于 `commitment_intent.request_hash` 与 `idempotency_key`。判定规则：`UNIQUE (gateway_id, endpoint, idempotency_key)`（网关幂等表）与 `UNIQUE (transaction_uid)` 配合：
  - 同 Gateway + 同 `transactionUid` + 同规范化 `requestHash`：返回 **`200`** 当前 Intent 快照（若状态已被消费或过期，也如实返回当前最新 `intentStatus` 而非回滚为 `Registered`——幂等读取语义，客户端应检查返回的 `intentStatus`）；
  - 同 Gateway + 同 `transactionUid` + 不同 `requestHash`（含不同 `sessionId` 或不同 SOP 集）：返回 **`409 INTENT_CONFLICT`**（`subCode="TRANSACTION_UID_CONTENT_MISMATCH"`），绝不覆盖旧 Intent；
  - 同 Gateway + 不同 `transactionUid` + 同 `Idempotency-Key` 但不同体：按网关幂等键规则返回 `409 IDEMPOTENCY_KEY_REUSED`；幂等键相同且规范化体相同但 URL `transactionUid` 不同也视为不同目标返回 `409`。

201 响应 JSON 示例（200 幂等重放体结构相同，`intentStatus` 以当前 DB 值为准）：

```json
{
  "transactionUid": "1.2.826.0.1.3680043.10.54321.20261229.9001.1",
  "sessionId": "019c2f7a-3b4c-7d5e-8f01-1234567890ab",
  "gatewayId": "019c1a00-0000-7000-8000-000000000042",
  "intentStatus": "Registered",
  "sopCount": 2,
  "sopSetSha256": "6b86b273ff34fce19d6b804eff5a3f5747ada4eaa22f1d49c01e52ddb7875b4b",
  "expiresAt": "2026-12-29T12:00:00Z"
}
```

（注：上例 `sopSetSha256` 仅作 64 位 hex 格式示意，测试断言以按上述算法对实际数组计算的结果为准。）

### 7.3 `GET /api/v1/gateway/commitment-intents/{transactionUid}` 完整契约（仅运维镜像）

该接口与 `PUT` 一样在 `IngestionHost` 提供，供 **mTLS Gateway 证书**查询自身 `Transaction UID` 的云端镜像（租户管理员用户也可在 `ApiHost` 的运维只读入口 `/api/v1/tenants/current/sc-transactions`（归属 M4/M5 运维门户只读视图，非本 `/api/v1/gateway` 路径）查询脱敏汇总，不在本节重复定义）。返回值中的 SOP UID 属于 Gateway 自己上传的数据范围，符合 Gateway 最小可见边界。

200 响应 JSON 示例（结果尚未冻结时 `aggregateOutcome = null`、`success = null`）：

```json
{
  "transactionUid": "1.2.826.0.1.3680043.10.54321.20261229.9001.1",
  "intentStatus": "ConsumedByAction",
  "transactionId": "019c2f90-1111-7222-8333-abcdef012345",
  "transactionExecutionStatus": "Verified",
  "notificationStatus": "NotifyRetrying",
  "aggregateOutcome": "FailuresExist",
  "attemptCount": 2,
  "lastAttemptAt": "2026-12-29T10:05:10Z",
  "reportedAt": null,
  "forOperationalReconciliationOnly": true,
  "items": [
    { "sopInstanceUid": "1.2.826.0.1.3680043.8.1.1", "success": true, "failureReason": null },
    { "sopInstanceUid": "1.2.826.0.1.3680043.8.1.2", "success": false, "failureReason": 274 }
  ]
}
```

（上例 `failureReason: 274` = `0x0112` No such object instance 的十进制表示——JSON 数值与 DICOM US 值一致。）

**强制防滥用约束（架构红线，写入 DCS 与 Gateway 契约评审）**：
1. 响应体顶层布尔字段 `forOperationalReconciliationOnly` 必须**恒为 JSON 字面量 `true`**（由代码固定赋值而非配置项），`contracts/openapi/v1/ingestion-openapi-v1.json` 中该字段 Schema 统一声明 `enum: [true]`（OpenAPI 3.0/3.1 与 JSON Schema 兼容写法，不用 `const`），契约测试断言 `false`/`null`/缺字段均判失败。
2. Gateway 侧（跨仓 `XGW-009`）代码评审与契约测试必须保证：**Gateway 本地 `Committed` 状态字段的唯一写入调用点位于 DIMSE N-EVENT-REPORT 处理服务内部**（通过模块内程序集可见性 `internal` + 架构测试扫描所有写 `localCommitmentState = Committed` 的引用点），HTTPS 客户端 SDK 生成的类型命名不得出现诱导直接赋值的 `MarkCommitted` 方法，运维镜像查询结果只可写入独立的“云端对账缓存视图”字段（UI/排障页面展示），绝不回写本地承诺状态字段。CI 静态检查规则与用例见 `TC-SC-023`。
3. 查询本接口的轮询频率限制：纳入 Gateway 管理/查询限流桶（默认单 Gateway 30 req/s，突发 60），防止超时风暴时 Gateway 高频轮询压垮数据库（超限返回 `429 RATE_LIMITED` + `Retry-After`）。

## 8. 与 Gateway 本地 Spool 删除、通用投递目标与多目标保留的联锁

### 8.1 Spool 文件删除的唯一合法条件（四条件 AND，Gateway 侧执行）

PS3.4 J.3.3.1.3 / J.3.2 确立了 SCU 在收到肯定存储承诺结果前不得假定 SCP 已安全保管实例的原则。为此，Cloud VNA 作为存储承诺目标时，Gateway 本地 Spool 中某 SOP Instance 文件被**自动物理删除**必须**同时满足以下 4 个条件**（缺一不可，由 Gateway 后台清理任务在事务性状态检查 + 文件系统互斥锁下判定）：

1. **SC 承诺已成功闭环到该实例**：该实例在 Gateway 本地 Spool 元数据中的承诺状态为 `Committed`，且该状态是由**通过 mTLS、Calling AE 白名单、Role Selection、Transaction UID 活跃性及全集一致性校验，并已在本地事务提交成功的 N-EVENT-REPORT**（EventType 1 全集，或 EventType 2 的 `Referenced SOP Sequence`）写入的。**上传成功（HTTP `201`）、`GET manifest` 查询返回、SCP `GET` 运维镜像显示 `success=true`、通用 Delivery Job 完成（`Delivered`）均不满足此条件**。
2. **已完成对应 `0x0000` 处理确认（或等价持久化完成）**：Gateway 对该 N-EVENT-REPORT 已提交本地 DB 事务并**已发出 `0x0000` N-EVENT-REPORT-RSP**（即“本地落库提交成功才回 `0x0000`”的同一提交单元已完成）。若状态已提交但 RSP 因连接断开未发出，清理任务仍须等下次 SCP 重发同一结果并再次幂等回 `0x0000` 后才允许删除——确保 Gateway 不回 `0x0000` 就不删证据，杜绝“删了文件却还在重收事件”的歧义。可通过 `committedNotificationAcked = true` 持久化布尔位记录“该实例所属结果集已至少成功回出过一次 `0x0000` RSP”。
3. **宽限期已届满**：从满足条件 1、2 的时间戳（`committedGraceStartAt`）起算，已过去配置的 **Spool 保留宽限期**（默认 **24 小时 = 86400 秒**，可配置范围 `0`–`168` 小时；医院生产推荐 ≥24h 以便在误承诺争议或网络抖动后仍能快速本地重发）。宽限期计时只按系统时钟（UTC）单调持久化值比较，不因进程重启清零。
4. **无其他未满足的保留依赖**：该 Spool 文件没有被以下任一依赖引用：①同一 Gateway 内**尚未完成投递的其他目标 Delivery Job**（如院内普通 PACS DICOM 转发目标 `Delivered` 未达、失败重试中——若通用转发与 SC 共用一份 Spool 缓存文件，物理文件只有在所有引用计数归零且各目标策略允许时才能删）；②未完成的法律保全/医院人工冻结标记（Legal Hold / Freeze）；③本租户若配置了“未满足 `ManifestFinalized` 前保全本地全部证据”的高安全策略且该策略仍激活，则还须满足该附加策略。

**SC 失败项（EventType 2 的 `Failed SOP Sequence`）**：一律保留 Spool 原文件，**绝不自动删除**；进入失败处理队列，依据 `Failure Reason` 提示运维重新补传或排查（重新补传必须走**新 TransferSession**，SC 重试必须用**新预登记 `Transaction UID`**）。若本地文件损坏或已被人工清除导致无法重发，记录不可删除审计并升级 P1/P2 告警（按影响面分级，见 `06`）。

### 8.2 通用 Delivery Job 状态与 SC 状态完全隔离

- Gateway 的“上传/转发管道”（通用 `DeliveryJob`）与“Storage Commitment 管道”（`StorageCommitmentTransaction` / Spool 承诺状态）是**两个独立的聚合根与状态机**，只共享只读的 Spool 文件引用计数，不共享完成语义：
  - `DeliveryJob.Delivered`（例如 `POST .../instances/...` 拿到 `201/200`）只表示字节已到达 Cloud VNA 并被接收管道确认；**它永远不会把 SC 状态改为 `Committed`，也不触发 SC 宽限期计时**。
  - 反之，SC `Committed` 也不会把一个仍在排队的普通转发 `DeliveryJob` 标为完成（不会用 SC 成功去“顶替” PACS 目标转发）。
- 兼容不同部署形态：若站点只配置了 Cloud VNA 入库而未配置普通转发目标，则引用计数里只有 SC 一项，SC 闭环 + 宽限期到后即可释放；若站点同时配置了普通转发目标，则两条路径互不阻塞、互不误删。

### 8.3 Spool 容量水位压力下的保护策略

当 Gateway 磁盘使用率超过高水位阈值（默认警告 80%、严重 90%、紧急 95%，可配）时：
- 清理器优先按“已满足 4 条件且宽限期最老”的顺序清理；**禁止**通过下调宽限期绕过阈值临时硬编码逻辑（如需调整宽限期必须走正式配置变更并审计）。
- 达到紧急水位且仍有大量未 `Committed` 数据时：Gateway 按背压策略对新的 PACS C-STORE 返回 DICOM 标准 `Out of Resources / Insufficient Storage`（`A700`/`A701` 等标准 Storage 失败状态码，具体 DCS 值以 Gateway DCS 为准）拒绝继续落盘或触发外部告警，**绝不删除尚未承诺成功的实例腾空间**。Cloud VNA 侧无需也不应控制 Gateway 删盘，Cloud VNA 仅通过容量指标与告警面板监控（不含 PHI label）。

## 9. 工程归属、跨模块协作、配置项与不可变契约包

### 9.1 代码工程与模块边界（与 PRD §4、ADR-001/002 一致）

本设计不创建任何源码工程或文件（本次纯设计），仅规定未来 M4 实现时的精确工程归属：

- 模块工程：`src/modules/StorageCommitment/` 下四层 `CloudVNA.Modules.StorageCommitment.Domain`、`CloudVNA.Modules.StorageCommitment.Application`、`CloudVNA.Modules.StorageCommitment.Infrastructure`、`CloudVNA.Modules.StorageCommitment.Contracts`（程序集与命名空间前缀 `CloudVNA.Modules.StorageCommitment.*`）。清单状态机在 `src/modules/Manifest/` 同构四层（`CloudVNA.Modules.Manifest.Domain` 等），SC 模块**不直接写 Manifest 表**；SC 只发布内部领域/Outbox 集成事件（如 `InstanceCommitmentStatusChanged`、`StorageCommitmentResultReady`）供 `Manifest` 模块订阅后在自己的 schema 内更新（跨模块通信走 Outbox 集成事件——事件契约放发布方模块 `.Contracts`、公共信封接口在 `CloudVNA.Modules.BuildingBlocks.Contracts`——或目标模块 `.Contracts` 公开接口，不设独立 `Events` 模块项目）。
- 各层依赖与类型规则：
  - `StorageCommitment.Domain`：纯 C# `net10.0` 类库，不引用 ASP.NET、EF Core、fo-dicom（遵守 PRD §4.3 架构约束）。DIMSE Tag 定义为本模块自有只读值对象 `ScTag(ushort Group, ushort Element)` 与 VR 标识枚举、`FailureReason` 常量类、`TransactionUid` 值对象（自包含 PS3.5 UID 语法校验正则与规则）、`RoleSelectionRequirement`、N-ACTION 集合相等性比较器与 Type 1C 结构纯函数校验器（输入为与传输库无关的纯值记录 `ScActionRequestData` / `ScEventReportData`）。业务不变量与状态转移守卫全部在这一层可用纯 xUnit 单元测试覆盖（无需网络/DB）。
  - `StorageCommitment.Application`：定义应用服务接口（如 `ICommitmentIntentApplicationService`：`PreRegisterAsync`、`GetMirrorAsync`、`ValidateAndClaimActionAsync`、`RecordLevel2OutcomeAsync`、`ProcessNotificationResultAsync`）与用例编排命令/结果 DTO（这些 Application 公开接口可被 `IngestionHost`、`DimseHost`（组合根）和 `WorkerHost` 调用；**禁止** Host 直接引用或实例化 `Infrastructure` 内部类，一切外部端口如 `IDimseNotifier`、`IStorageByteStreamVerifier` 定义在 Application 的出站端口接口中，由 Infrastructure 实现并在模块 Composition Root 注册 DI）。
  - `StorageCommitment.Infrastructure`：
    - 持久化：本模块实体与 EF Core `IEntityTypeConfiguration`（位于模块 schema **`sc`** 下（与 PRD §4.3、§14.1 一致），`UNIQUE`/`CHECK`/部分唯一索引按 6.3/6.5 配置）。实体写入**只能经统一 `CloudVnaDbContext`**（位于 `src/infrastructure/CloudVNA.Infrastructure`，组合根注入）工作单元执行（各模块 `IEntityTypeConfiguration` 被 `CloudVnaDbContext` 集中扫描 ApplyConfiguration，迁移链也集中在 `src/infrastructure/` 保证跨模块引用 `(tenant_id, id)` 外键与业务写 + Outbox 同事务，见 PRD §4.3 与 ADR-013/014）。
    - DIMSE 网络与编码：使用 `SP0-A` 锁定版本的 `fo-dicom`（5.2.6 对齐目标，具体锁定小版本及程序集名以 M0 `m0-conformance-baseline.md` 与反射签名核对为准；注意 fo-dicom 5.x 中网络类型位于主包内的 `Dicom.Network` 命名空间，不盲目照抄旧版分包的 `using`）。Infrastructure 内包含：`ScDimsePayloadMapper`（本模块纯值记录 ↔ `DicomDataset`/Command 字典互转，严格区分 Command Set 与 Dataset Set，命令写入前用断言防止 `Requested`/`Affected` Tag 串用）、基于 fo-dicom `IDicomServer`/`DicomService` 扩展模型或 `SP0-A` 验证通过的服务端扩展点实现的 **SC SCP 服务端连接处理器**（承载 N-ACTION 接收与 RSP 回复、Role Selection 校验）、基于客户端 `IClientConnection`/反向连接工厂的 **反向 SCU（以服务类 SCP 角色）通知客户端**（负责 Role Selection `(0,1)` 请求、AC 接受位检查、发送 N-EVENT-REPORT 并匹配 RSP `Message ID Being Responded To`）。
  - `StorageCommitment.Contracts`：只放跨进程/跨模块无依赖的契约值（事件名常量、`schemaVersion="1.0"` 标识、与 `contracts/json-schema/v1/` 对应的不可变事件载荷 record），不引用 Application/Infrastructure，不放 HTTP Controller DTO（HTTP 请求/响应 Schema 以 `contracts/openapi/v1/ingestion-openapi-v1.json` 为唯一权威源，由代码生成或 NSwag/Kiota 生成到 Host 的 `Contracts` 适配层并加 CI schema diff 测试，**绝不发布跨仓共享的 C# 内部 DTO NuGet**）。

### 9.2 Host 进程角色与 DIMSE 端口隔离部署

| 进程 | 在 SC 功能中的职责 | 明确不做的事 |
|---|---|---|
| `DimseHost` | 承载 SC SCP DIMSE TCP/TLS 监听（**独立监听端口与独立 AE Title**，默认端口如 `11113` 可配、默认 Called AE = `CVNA_SC_SCP`），通过 DI 调用 `StorageCommitment.Application` 用例；同时负责持有/维护出站的反向 DIMSE TLS 连接池（或由通知 Worker 按需建立短连接，见 9.3 选型约束） | 不挂任何 HTTP 路由；不把 SC 与 Cloud Q/R（M7）共用同一未隔离 AE/端口导致角色策略混淆（SC 专用端口与 Q/R 专用端口分开配置、独立证书或同证书不同 AE/端口绑定校验，具体监听实例隔离规则见下） |
| `IngestionHost` | 暴露 `/api/v1/gateway/commitment-intents/{transactionUid}` 的 `PUT` 与 `GET` HTTPS mTLS 接口，Controller 仅做参数校验与调用 `ICommitmentIntentApplicationService` | 不处理 N-ACTION / N-EVENT-REPORT；不直接查询 SC 表 SQL（经 Application 查询） |
| `WorkerHost` | 运行 SC Level 2 验证 Worker（消费 `StorageCommitmentAccepted` Outbox / 执行队列，拉 BYOS 流核验 SHA-256/SOP UID/私有属性）、SC 通知调度器（扫描 `Validated`/`NotifyRetrying` 到期任务、新建反向连接发送 N-EVENT-REPORT、处理 RSP、退避重试与 `SCNotificationStalled` 告警）、Intent 过期标记作业、Spool 超时未闭环对账作业；触发 `Manifest` 模块的聚合评估（通过发布事件给 Manifest 作业，不直接改 Manifest 表） | 不直接执行 SQL 修改其他模块 schema 的表；不把 HTTP `GET` 镜像当作触发本地承诺状态推进的输入 |
| `ApiHost` | 面向用户的 RBAC 只读运维视图（只读查询 SC 状态与 Manifest 状态，用户 Token 鉴权，`UserTenantContext` + RLS） | 不暴露 `/api/v1/gateway/*` 机器端点 |

**关于反向通知连接的宿主归属（一致性规则）**：为防止多副本部署下 Worker 与 `DimseHost` 对同一 `GatewayCallbackProfile` 并发乱序或连接池状态冲突，V1.0 采用**短连接无状态通知模型**：Worker 每次通知尝试（或同一执行单单次尝试的 1 条 N-EVENT-REPORT）按需新建一次完整的反向 DIMSE TCP+TLS+Association 会话，完成 RSP 收发后立即发 A-RELEASE-RQ 正常释放关联（若超时则直接关闭底层 TCP），不在多节点间共享长连接状态。这样天然满足跨关联要求、Worker 崩溃可任意节点接管，且避免连接亲和性问题（NFR-06 `p95 ≤ 5min` 完全可覆盖每次新建 TLS 的开销）。同一 Worker 进程内对同一目标 Gateway 同时并发通知数设上限（默认 `maxConcurrentNotificationsPerGateway = 4` 可配，信号量控制，保护院内 Gateway 回调监听资源）。

**SC 与 Q/R 在 `DimseHost` 的隔离规则**：V1.0 `DimseHost` 进程内可按端口拆分监听器（例如 SC 监听 `:11113` AE=`CVNA_SC_SCP`，M7 Q/R 监听 `:11112` AE=`CVNA_QR_SCP`）；监听配置声明每个端口允许的 Abstract Syntax 白名单（SC 端口只允许 `1.2.840.10008.1.20.1` 及可选 `1.2.840.10008.1.1` C-ECHO 用于连通预检；Q/R 端口按 M7 DCS 允许 Q/R 与 Storage 相关上下文）。若医院网络要求把 SC 与 Q/R 跑在不同实例/容器上，部署层支持用环境变量指定“只启用 SC 监听器 / 只启用 Q/R 监听器”（无代码分叉）。

### 9.3 SC 运行配置项清单（`SC:` 配置节，统一强类型 Options + 启动自校验）

| 配置键（环境变量前缀 `CloudVNA__SC__` 映射） | 默认值 | 允许范围 / 校验规则 | 说明 |
|---|---|---|---|
| `ScListenerEnabled` | `false`（M4 测试环境显式 `true`；生产站点启用另受 `G-SC-SITE` 开关约束） | `true` / `false` | 未启用时 `DimseHost` 不绑定 SC 端口 |
| `ScListenerPort` | `11113` | `1024..65535`（非特权端口；若配 `<1024` 需容器授权配置且启动告警） | 监听端口 |
| `ScCallingAeTitle`（对外 SCP AE Title，正反向共用） | `CVNA_SC_SCP` | ≤16 字符、大写字母/数字/空格/下划线，去首尾空格后非空且不以 `_` 结尾 | 正向 Called AE 与反向 Calling AE **严格同一值**（PS3.4 J.3.3.1.2） |
| `RequireMutualTls` | `true`（硬约束常量，配置设 `false` 将**启动失败拒绝启动**） | 仅允许 `true` | 生产/非生产一律强制双向 TLS，无降级后门 |
| `StrictRoleSelection` | `true`（硬约束常量，`false` 拒绝启动） | 仅允许 `true` | 关闭任何宽松回退；反向 AC 必须 `SCP-role=1` 才发 N-EVENT-REPORT |
| `TlsProtocols` | `Tls12, Tls13` | 白名单子集（禁止 Tls1.0/Tls1.1/Ssl3） | 加密套件采用运行时 OS 安全默认，禁用 NULL/RC4/3DES/匿名套件 |
| `AcceptedTransferSyntaxes`（SC 关联） | Explicit VR LE `1.2.840.10008.1.2.1`；Implicit VR LE `1.2.840.10008.1.2`（建议开启） | 非空数组，来自允许列表 | 与 Presentation Context 协商一致 |
| `MaxReferencedSopsPerAction` | `10000` | `1..100000` | 单 N-ACTION 最大实例数；超限返回 `0x0213`/`0x0115` 并在 DCS 声明实际上限 |
| `IntentDefaultExpiresSeconds` | `86400` | `60..86400` | 对应 `expiresInSeconds` 默认值（与 ING §4.3.5 一致） |
| `IntentMaxExpiresSeconds` | `86400` | `60..86400` | 上限（默认与最大值一致即 24h） |
| `VerificationInternalRetryMax` | `3` | `0..10` | 结果**冻结前**对瞬时 BYOS/KMS 读取失败的内部有界重试次数（指数退避 2s/4s/8s） |
| `AssociationTimeoutSeconds` / `DimseResponseTimeoutSeconds` | `15` / `30` | `5..120` | TCP/TLS 与 Association、单条 DIMSE RQ 等待 RSP 超时（秒） |
| `NotifyRetryDelaysSeconds`（前段序列，JSON 数组） | `[30,60,120,300,600,900,1800,1800,3600,3600]` | 正整数数组，长度 `1..50`，非递减 | 第 1..N 次失败后的退避秒数（加 ±15% 随机抖动） |
| `NotifyLongTailIntervalSeconds` | `7200` | `300..86400` | 前段序列用尽后的长尾持续重试间隔（秒），**永不因次数耗尽放弃** |
| `NotifyStallAlertAfterMinutes` / `NotifyStallAlertMinAttempts` | `30` / `20` | 正整数 | 满足任一即触发 `SCNotificationStalled` 告警（去重窗口默认 6 小时） |
| `VerificationLeaseSeconds` / `NotifyLeaseSeconds` | `60` / `120` | `15..600` | Worker 执行租约与投递租约秒数（心跳续约间隔为租约的 1/3） |
| `MaxConcurrentNotificationsPerGateway` | `4` | `1..32` | 单 Worker 对单 Gateway 回调端并发反向连接上限 |
| `SiteStorageCommitmentEnabled`（站点维度 DB 配置，非纯环境变量） | `false` | 布尔 + 门禁状态机字段 | **生产对外 SC 承诺放行开关**：只有该站点 `G-SC-SITE` 门禁记录为 `Pass`（在 M6 统一核验放行规则）后，平台管理员才能开启生产对外语义；`M4 X4` 通过本身不会自动把任何站点置为 `Pass`。未过 `G-SC-SITE` 的站点只允许预演模式（系统标记 `rehearsalOnly=true`、界面显式提示“预演未放行”、DCS/报告不作生产承诺，或禁用 SC 接收配置） |

### 9.4 不可变跨仓契约包（Contracts-as-Artifact）

与 Gateway 之间不共享 C# 类库/NuGet，统一在 Cloud VNA 仓库 `contracts/` 目录维护契约源文件，并在每个对外里程碑生成带哈希的不可变契约发布包：

| 契约文件路径 | 内容 | 版本与不可变规则 | 里程碑状态要求 |
|---|---|---|---|
| `contracts/openapi/v1/ingestion-openapi-v1.json` | 全部 `/api/v1/gateway/*` HTTP 契约，含本设计 `PUT`/`GET` `/commitment-intents/{transactionUid}`、Error `code` 枚举与 `subCode` 说明、`Digest`/`Idempotency-Key`/`Retry-After` Header、`additionalProperties: false`、`forOperationalReconciliationOnly` `enum: [true]` | 版本固定 **OpenAPI `3.1.0`**（与 JSON Schema Draft 2020-12 对齐；布尔常量统一写 **`enum: [true]`** 而非 `const`，兼顾解析器兼容），M0 `CVNA-M0-T06` 的 OpenAPI 校验器按此固定版本验证（ING §9.3 使用同一文件）。同路径文件随实现演进须经 CR 门禁；**对已交付给 Gateway 的发布版本，内容不可原地篡改**，通过 Git tag（如 `contracts/v1.0.0-rc.1`）+ 不可变 Release Artifact + SHA256 清单固化。向后兼容新增可选响应字段须预先评审并同步契约测试 | M2 建骨架；M3 入库部分冻结；**M4 加入 `commitment-intents` 完整契约并随 `X4` 冻结 SC 部分** |
| `contracts/json-schema/v1/commitment-intent.schema.json` | Intent 预登记请求与响应 JSON Schema（Draft 2020-12），供独立工具与跨语言测试验证 | Draft 2020-12；`$id` 含版本路径；正/反样例各 ≥10 个（放 `contracts/json-schema/v1/examples/` 对应子目录） | M4 |
| `contracts/json-schema/v1/sc-result-reconciliation.schema.json` | `GET` 运维镜像响应 Schema（显式含 `"forOperationalReconciliationOnly": { "enum": [true] }`） | 同上（统一用 `enum: [true]`） | M4 |
| `contracts/dicom-conformance/cloudvna-sc-scp-draft.md`（M4 契约源产物路径） | SCP 与 SCU（反向发起方）双侧 DICOM Conformance Statement 初稿的**契约源快照**；发布草案文档 `docs/dcs/cloudvna-storage-commitment-scp-dcs-v1-draft.md` 由前者在评审后**逐字节同步生成**，两者内容逐字节一致，并由配套机器可读文件 `cloudvna-sc-dimse-profile.json` 的 `dcsDocumentSha256` 字段记录该 Markdown 文件的 SHA-256 | 遵循 PS3.4 结构，逐项列出 SOP Class、Presentation Context、Role Selection、Extended Negotiation=不支持、Transfer Syntax、Tag Usage 与 Type、Failure Reason 码表、Retrieve AE 省略、网络/TLS 要求、超时与 UID 生命周期政策 | M4 冻结草案（`contracts/.../cloudvna-sc-scp-draft.md` 与 `docs/dcs/cloudvna-storage-commitment-scp-dcs-v1-draft.md` 同步）→ M6 `G-SC-SITE` 核验前按站点实测复核无未声明偏差（若更新草案须重走评审与哈希刷新）；**正式版 M6 发布为 `docs/dcs/cloudvna-storage-commitment-scp-dcs-v1.md`**（与 Roadmap §8/§9 未来输出文档衔接，M9 汇编终版） |
| `contracts/dicom-conformance/cloudvna-sc-dimse-profile.json` | 供机器校验/测试生成器读取的 SC DIMSE Profile 参数 JSON（SOP Class UID、Instance UID、Action Type、Event Types、Role Selection RQ/AC 位、允许的 Failure Reason US 列表、Presentation Context 与 Transfer Syntax UID、最大 SOP 数） | 纯 JSON，无注释；键名稳定；含 `profileVersion: "1.0.0"` 与 `dcsDocumentSha256` 字段绑定同版本 DCS Markdown 文件 SHA-256 | M4（`X4` 前必须生成，供 fo-dicom/DCMTK/dcm4che 互操作测试脚本共用断言参数） |

**哈希清单与跨仓消费**：每次契约包发布产出 `SHA256SUMS`（对每个发布文件计算 SHA-256），在 Git tag 注解与构建产物说明中记录仓库 commit 全哈希（40 位小写 hex）与契约包 digest。Gateway 仓库（跨仓任务 `XGW-008`/`XGW-009`）在自身的契约同步说明中记录所消费的 Cloud VNA **tag 名称 + commit SHA + `ingestion-openapi-v1.json` SHA-256 + DCS SHA-256**；Gateway 升级消费版本必须走 Gateway 侧依赖/契约更新 PR 并附契约 diff 评审记录。禁止手工复制某个临时工作区未提交 JSON 给 Gateway 联调后当作正式基线。

## 10. DCS（PS3.4 J.3.6）条款规范（初稿内容基线）

DCS 正式文档遵循 PS3.4 通用结构，本章规定 `cloudvna-sc-scp-draft.md`（与 `docs/dcs/cloudvna-storage-commitment-scp-dcs-v1-draft.md`）必须包含的实质性声明条款。**DCS 是承诺边界，未在实现与测试中证明的能力一律不得写入 Supported**。本章内容本身也是 M4 DCS 评审的核对清单。

### 10.1 支持与声明的服务类 / 角色摘要表

| 项目 | 本系统 Cloud VNA 声明值 | 说明与约束 |
|---|---|---|
| Storage Commitment Push Model SOP Class | `1.2.840.10008.1.20.1` | 唯一声明的 Storage Commitment SOP Class |
| well-known SOP Instance UID | `1.2.840.10008.1.20.1.1` | N-ACTION 用 `Requested SOP Instance UID (0000,1001)`；N-EVENT-REPORT 用 `Affected SOP Instance UID (0000,1000)`；两者值均为该 well-known UID |
| SCP 角色（Storage Commitment 服务类） | **SCP 支持（N-ACTION 接收方）+ 在反向关联上以 SC 服务类 SCP 角色发送 N-EVENT-REPORT** | DIMSE-N 操作层面：Cloud VNA 在反向 Association 上是 Association Requestor，但承担 Storage Commitment **服务类 SCP** 角色发送 N-EVENT-REPORT RQ；Gateway 在反向 Association 是 Association Acceptor 但承担 Storage Commitment **服务类 SCU** 角色接收 N-EVENT-REPORT。DCS 必须用文字与表格双重写清这一“Association 方向”与“服务类 SCU/SCP 角色”的区分 |
| 支持的 Storage SOP Class 范围（可被承诺的影像实例类） | 在 DCS 中以完整表格列出（以 Storage SOP Class 基础目录 + M3/M4 支持的 Storage SOP Classes 为准，引用 **Cloud VNA 入库支持的 Storage SOP Class 白名单**（与 ING `ING_SOP_CLASS_UNSUPPORTED` 校验白名单同源，M3 冻结并写入 DCS），不承诺 PS3.4 未声明的私有 SOP Class；不在白名单的实例在入库批次声明阶段即以 `400 ING_SOP_CLASS_UNSUPPORTED` 拒绝） | M4 DCS 初稿附精确 SOP Class UID 列表表；若列表随 M6 调整，M6 `G-SC-SITE` 前同步刷新 DCS 并重新走 diff 评审 |
| Extended Negotiation（扩展协商） | **不支持（不接收/不声明 Storage Commitment 扩展协商）** | PS3.4 J.2.1：扩展协商对本服务类是可选禁止混用的项——我们明确禁用，Application Extended Negotiation 子项若出现非本服务类声明内容忽略；若出现针对 SC SOP Class 的 Extended Negotiation 请求信息，不依赖也不据此改变行为（如携带，严格记录并在 DCS 声明忽略/不支持扩展参数） |
| SOP Class Common Extended Negotiation | 不支持 | 不声明 |

### 10.2 Association 建立、Role Selection 与 Presentation Context 声明

- **正向关联（Gateway → Cloud VNA，N-ACTION）**：
  - Called AE Title：必须等于部署配置的 `ScCallingAeTitle`（默认 `CVNA_SC_SCP`）；Called AE 不匹配拒绝关联。
  - Calling AE Title：必须等于该客户端证书在 Cloud VNA 绑定的 Gateway 回调/机器 AE 记录（按租户/Gateway 配置校验的合法非空 DICOM AE Title）；Calling AE 与证书绑定不匹配拒绝关联。
  - DICOM TLS：强制 TLS 1.2 / 1.3，要求客户端证书（mTLS），Cloud VNA 为 TLS 服务端；客户端证书指纹必须精确匹配 DB 中该 Tenant 下有效 `Active` Gateway Credential 的 DER SHA-256 指纹，链/有效期/EKU 校验通过；吊销/未登记/过期/非 Active 证书在 TLS 或业务准入阶段拒绝。
  - Role Selection：要求并响应 SC SOP Class Role Selection。对正向关联期望 Gateway RQ 携带 `(SCU-role=1, SCP-role=0)`，Cloud VNA 在 AC 返回 `(SCU-role=1, SCP-role=0)`；若 RQ 未包含 SC Role Selection 或请求角色相反（如请求自己为 SCP），AC 不授予其预期角色（并在 DCS 声明严格模式下随后对不满足角色分配的 N-ACTION 拒绝或断开）。默认严格拒绝宽松回退。
  - Presentation Context：Abstract Syntax `1.2.840.10008.1.20.1` 为 Must；Transfer Syntax 接受 `1.2.840.10008.1.2.1`（Explicit VR Little Endian，必须首选）与 `1.2.840.10008.1.2`（Implicit VR Little Endian，声明支持项）。不声明支持 JPEG/封装 Transfer Syntax 传输命令数据集（DIMSE-N 数据集不压缩像素，显式/隐式 VR 已覆盖全部要求）。Verification SOP Class `1.2.840.10008.1.1` 若配置在预检上下文白名单中则支持 C-ECHO（`C-ECHO` 仅验证连通，不代表 SC 启用放行）；DCS 表格如实列出实际接受的 Presentation Context 组合。
- **反向关联（Cloud VNA → Gateway 回调端，N-EVENT-REPORT）**：
  - TCP 目标、端口、Called AE Title：取自该 Gateway 预登记且启用中的 `GatewayCallbackProfile`（`callbackHost`、`callbackPort`、`callbackAeTitle`），不接受 N-ACTION 动态指定地址。
  - Calling AE Title：等于 Cloud VNA 的 SC SCP AE Title（与原关联 Called AE Title 相同）。
  - DICOM TLS：Cloud VNA 作为 TLS 客户端发起 mTLS（出示本系统 SC SCP 客户端证书，该证书指纹供 Gateway 侧预登记信任）；同时校验 Gateway 回调端服务器证书（受信 CA 链 + SAN 或预登记证书指纹 pin 匹配）。
  - Role Selection：Cloud VNA 在 RQ 中发送 SC SOP Class `(SCU-role=0, SCP-role=1)`；Gateway 必须在 AC 中返回 SC SOP Class `(SCU-role=0, SCP-role=1)`（即 `SCP-role` 位为 `1` 表示同意 Cloud VNA 为服务类 SCP）；未获接受则不发送 N-EVENT-REPORT 并进入退避重试。
  - Presentation Context：Abstract Syntax `1.2.840.10008.1.20.1`；Transfer Syntax 按优先级声明 Explicit VR LE 首选、Implicit VR LE 次选（与正向保持一致或按对端接受之一建立，DCS 如实列出 Client 角色支持列表）。

### 10.3 行为与参数声明条款（J.3.2 / J.3.3 必答项逐条对应）

| DCS 章节主题 | 必须写入的明确声明内容 |
|---|---|
| N-ACTION 支持的操作（Action Type） | 仅 Action Type `1`（Request Storage Commitment）；其他 `Action Type ID` 返回 N-ACTION-RSP `Status = 0x0123`（No such Action） |
| N-ACTION 数据集属性支持表 | 按 Table J.3-1 逐行列出 `Transaction UID (0008,1195)`（Type 1）、`Referenced SOP Sequence (0008,1199)`（Type 1，≥1 项）、项内 `Referenced SOP Class UID (0008,1150)`（Type 1）、`Referenced SOP Instance UID (0008,1155)`（Type 1）；`Storage Media File-Set ID (0088,0130)`、`Storage Media File-Set UID (0088,0140)`（顶层与项内）均声明为 **不支持（接收即拒绝，`0x0114`）**；退役属性 `(0008,1111)` 不支持且拒收 |
| SOP 引用唯一性与实例数上限 | 同一 N-ACTION 的 `Referenced SOP Sequence` 中同一 SOP Instance 不得重复出现，出现即拒（`0x0115`）；单请求实例数上限 `MaxReferencedSopsPerAction`（默认 10000，以部署声明为准）；引用 SOP 必须属于某个已预登记且匹配的 Intent，且与 Intent SOP 集完全相等、属于对应 `Closed` Session 冻结期望集 |
| 预登记与 Intent 要求（非标准传输但属 SC 服务使用前置流程，在 DCS “其他关联流程/接口”节显式说明） | 声明：本 SCP 要求 SCU 在 N-ACTION 前先通过受保护的 HTTPS mTLS 管理接口预登记 `Transaction UID` 与期望 SOP 子集；未预登记、Intent 已过期/已消费/已取消或集合不匹配均返回非成功 N-ACTION RSP（主用 `0x0115`，授权不符 `0x0124`）。这是本 SCP 的 DCS 特有准入规则，**客户端若不遵守预登记流程则 N-ACTION 必然失败**，必须放在 DCS 显眼位置，绝不隐藏 |
| Storage Level 2 (Full) 支持承诺 | 声明承诺验证级别为 Storage Level 2 (Full)：逐实例读取 BYOS 实际存储字节、计算 SHA-256 与字节数比对、解析 PS3.10 核对 `SOP Class UID`/`SOP Instance UID`/File Meta 一致性、确认私有属性未剥离（对象原字节不可变保存）；存储承诺成功与检索元数据索引（`indexStatus`）解耦，索引状态在清单层面另有说明 |
| 持久性、保留期限与存储删除语义（PS3.4 J.2 / J.3 要求 DCS 声明保留与删除条件） | 声明：SOP 实例持久保存在该租户指定的 BYOS（客户自有 S3 兼容对象存储）中；云端**不提供**独立的 DICOM DIMSE 删除服务；对象的生命周期删除/到期删除仅按该租户配置的 Lifecycle 保留策略与法律保全规则执行（保留策略未启用前不作基于时间的自动物理删除；启用保留策略时声明默认最短保留期限配置项、软删除宽限期与 BYOS 版本控制/不可变策略要求——具体数值引用部署的 Lifecycle 配置，不承诺无限期永不删除）；法律保全期间不删除 |
| 容量与配额限制 | 声明受租户存储配额与单对象大小上限约束（默认单实例 2 GiB 可配，以部署配置为准），SC 验证不受磁盘配额阻断（已接收存储的对象核验能力），资源耗尽类暂态失败返回 `0x0213`（N-ACTION 阶段）或 Failure Reason `0x0213`（事件阶段） |
| N-EVENT-REPORT 发送关联规则 | 声明支持在**不同的新反向 Association** 上发送 N-EVENT-REPORT（V1.0 标准与默认路径均为新反向关联；不回依赖 N-ACTION 原关联存活）；反向关联上 `Calling AE Title` 与发起 N-ACTION 关联的 `Called AE Title` 相同（同一 SC 服务实例 AE Title） |
| N-EVENT-REPORT Event Type 与数据集使用声明 | Event Type 1 与 Event Type 2 均支持发送。Event Type 1：`Transaction UID` + `Referenced SOP Sequence`（无 `Failed SOP Sequence`）；Event Type 2：`Transaction UID` + `Failed SOP Sequence`（Type 1，项内含 `Failure Reason (0008,1197)` US）+ `Referenced SOP Sequence`（Type 1C：≥1 成功必填且只列成功项，0 成功完全省略）。两个序列并集恒等于原 N-ACTION 请求集合且交集为空 |
| `Retrieve AE Title (0008,0054)` 声明 | **N-EVENT-REPORT 中恒省略 `Retrieve AE Title (0008,0054)`（顶层与项内均不提供）**。理由说明：该属性为 PS3.4 Table J.3-2 的 Type 3 可选属性，用于 SCU 通过 DIMSE Retrieve AE 获取实例的定位提示；Cloud VNA 承诺对象的检索获取通过独立声明的 **DICOMweb WADO-RS 服务（PS3.18，位于 `DicomWebHost`，按 `dicomweb` DCS 声明）** 提供（以及在相应功能启用后的 DICOM Q/R 服务，见对应 DCS），不通过 SC Event Information 中的 DIMSE Retrieve AE 定位，因此恒省略，绝不填写占位或不可达 AE Title |
| Storage Media File-Set 属性声明 | N-EVENT-REPORT 中同样恒省略 `(0088,0130)` 与 `(0088,0140)`（对象存储保管，非离线物理介质 File-Set） |
| Failure Reason `(0008,1197)` 发送取值表 | 列出本 SCP 可能发送的全部 Failure Reason US 值及触发条件：`0x0110`（Processing failure）、`0x0112`（No such object instance）、`0x0213`（Resource limitation）、`0x0122`（Refused: SOP class not supported）、`0x0119`（Class/Instance conflict）。不承诺发送其他值 |
| N-EVENT-REPORT RSP 处理与重试声明 | 收到 `Status = 0x0000`（且 `Message ID Being Responded To` 匹配本次发送 `Message ID`）即停止对该冻结结果的重试并记录 `Reported`；收到非 `0x0000` RSP、网络超时、TCP/TLS 失败、Association 拒绝或 Role Selection 未获接受均重发**完全相同的冻结结果数据集内容与相同 `Transaction UID` 和 Event Type**（命令 `Message ID` 在新关联中取唯一值）。重试间隔策略：默认前 10 次 `30/60/120/300/600/900/1800/1800/3600/3600` 秒（±15% 抖动），之后每 `7200` 秒持续重试，直至成功确认或运维受控介入；**声明不因重试次数达到阈值而丢弃结果或伪造确认** |
| `Transaction UID` 生命周期规则（PS3.4 J.3.2.1.2 明确必须在 DCS 声明！） | 声明：同一 `Transaction UID` 在 SCP 返回非成功 N-ACTION RSP（或 SCP 发出 N-EVENT-REPORT）后即不再处于 active 状态，**客户端不得复用该 `Transaction UID` 发起新的 N-ACTION**；对未收到 N-ACTION RSP 的超时情形，客户端应先按本系统提供的运维镜像流程核对，**重试默认使用新的已预登记 `Transaction UID`**；客户端应使用高质量随机 UUID/站点前缀生成全局唯一 UID 防止碰撞（碰撞将收到 `409` 预登记冲突或 `0x0115`） |
| 安全与网络拓扑要求 | 要求双向 DICOM TLS（mTLS）与 HTTPS mTLS；正向网络由 Gateway（SCU）主动连接 Cloud VNA 公布的 SC DIMSE 监听地址；反向网络要求 **Cloud VNA 出站能够 TCP 直连（或经透明 L4 VPN/专线/受控隧道转发，不得由中间代理终止 DICOM TLS）到达 Gateway 预登记的回调监听地址与端口**。防火墙/NAT/安全组须同时放行两条通道；Cloud VNA 不通过 N-EVENT-REPORT 之外的 HTTPS 状态接口替代承诺事件通道 |

### 10.4 SCU DCS（Gateway 侧应声明内容，写入跨仓契约与联调核对单）

Gateway 作为 Storage Commitment SCU 的 DCS（由 Gateway 维护者在其仓库发布，Cloud VNA 侧在 M4/M6 联合评审中逐项核对一致）必须声明：

1. 支持 Storage Commitment Push Model `1.2.840.10008.1.20.1`，SCU 角色发起 N-ACTION、接收 N-EVENT-REPORT；强制支持 Role Selection，正向 RQ `(1,0)`、反向 AC 对 Cloud VNA RQ `(0,1)` 回应 `(0,1)`。
2. 支持跨关联接收 N-EVENT-REPORT：在正向 N-ACTION 收到 `0x0000` 后允许释放关联，回调监听端口持续监听独立的新反向 DICOM TLS 关联（处理并发多 Gateway/多事务）。
3. 调用前执行 HTTPS mTLS `PUT` 预登记 Intent（`sessionId` 已 `Closed`、SOP 子集匹配），仅在预登记成功后才发送 N-ACTION；处理全部 N-ACTION 失败状态码（特别是 `0x0115`、`0x0213`、`0x0110`、`0x0124`、`0x0114`）与超时路径（超时后查运维镜像并默认使用新预登记 UID）。
4. 对入站 N-EVENT-REPORT 严格执行：客户端证书信任校验、Calling AE 匹配预登记 Cloud VNA AE、Role Selection 接受、Command Set `Affected` UID 校验、集合与本地活跃 `Transaction UID` 全集一致性/无交集校验；**仅当 DB 事务成功落库后才返回 `0x0000` RSP**；对内容完全相同的重复已终结事件幂等返回 `0x0000`，对内容冲突事件返回非成功并告警。
5. Spool 保留策略声明：声明删除四条件（SC `Committed` + 已完成 `0x0000` 确认 + 默认 24h 可配宽限期 + 无其他目标/保全依赖），声明 `Failure Reason` 处理策略（默认对所有失败项保留 Spool 并重传）以及高磁盘水位背压策略。

## 11. 测试与互操作验证计划

### 11.1 测试分层、环境、工具与真实性规则

1. **测试分层**：
   - **单元测试（UT，`Domain`/`Application` 纯逻辑）**：覆盖 UID 校验器、`ScTag` 定义、Role Selection RQ/AC 位判定真值表、N-ACTION 参数与集合相等性判定、EventType 1/2 与 Type 1C 构造纯函数、Failure Reason 映射表、退避序列计算与抖动边界（注入固定随机种子与 `TimeProvider` 可控时钟）、状态机全部合法/非法边转换。UT 不访问网络/数据库，毫秒级完成，纳入每次 PR CI。
   - **集成测试（IT，真实 PG 16 + 真实 MinIO / 测试专用真实 AWS S3）**：`IngestionHost`、`DimseHost`、`WorkerHost` 三进程在 Docker Compose 集成测试拓扑中真实启动，PostgreSQL 连接使用非 Owner、非超级用户、无 `BYPASSRLS` 的 `cvna_app`/`cvna_worker` 角色（绝不用超级用户连接测试绕过 RLS）；BYOS 使用 MinIO（必跑）并在准出前对真实 AWS S3 跑 M1 存储契约回归与 SC 抽样（EnvelopeAesGcm 若 KMS 在测试环境用受控本地 KMS 兼容模拟或真实测试 KMS 密钥，必须在报告中如实写明测试 KMS 类型，不得把本地假 KMS 写成真实云 KMS 已验证）。
   - **契约测试（CT）**：`ingestion-openapi-v1.json` Schema 与运行时 HTTP 请求/响应交叉校验（Provider 端契约测试）；`contracts/json-schema/v1/` 三个 SC/事件 Schema 正/反样本校验（正 ≥10、反 ≥10，覆盖多/缺字段、非法类型、空序列、错误枚举、`forOperationalReconciliationOnly` 非 `true`）；`cloudvna-sc-dimse-profile.json` 与运行时代码常量的一致性自检（防止 DCS Profile 写一套、代码常量另一套）。
   - **故障注入与混沌测试（Chaos）**：`toxiproxy`（或等效 TCP 代理）注入延迟、丢包、连接 RST、半开连接、限速；通过 Docker/Kubernetes 控制接口对 `DimseHost`/`WorkerHost`/`IngestionHost` 发 `SIGKILL`；对 PG 注入 `pg_terminate_backend` 与短时暂停写入；对 BYOS 注入 500/503、超时与字节篡改（仅在隔离测试桶对专门创建的测试对象进行）。故障注入必须落到“客户端可观察行为 + DB 状态 + BYOS 字节”三层断言，禁止只看日志。
2. **跨实现互操作工具矩阵（严格基于已核实事实，禁止编造命令）**：

   | 实现 / 工具 | 本设计验证中的角色 | 已核实可用性（2026-12 基线核实）与约束 |
   |---|---|---|
   | **fo-dicom**（SP0-A 锁定版本，与 Gateway 基线 5.2.6 对齐核对） | ①本系统 Cloud VNA SCP 与反向通知器**实现栈本身**；②独立构建的测试 SCU 验证器（独立测试可执行程序，使用锁定 fo-dicom 版本的 `Dicom.Network` API 发起 N-ACTION 并作为对端接收 N-EVENT-REPORT） | 具体 NuGet 版本、程序集名与 API 方法签名在 M0 `SP0-A` 通过编译与反射核实（禁止照抄旧版 README 的命名空间/构造函数签名），结果写入 `docs/verification/m0-conformance-baseline.md` |
   | **Gateway 真实 SCU**（Gateway `XGW-008`/`XGW-009` 联调版本，跨仓交付） | 端到端真实链路联调：预登记 HTTPS → Spool 上传 → `close` → DIMSE N-ACTION → 跨关联接收 N-EVENT-REPORT → 本地 `Committed` 与 Spool 生命周期 | M4 准入 `E4` 硬条件要求 `XGW-008`/`XGW-009` 已具备联调版本；测试中记录 Gateway 仓库 commit 全哈希 |
   | **dcm4che 独立 SC 实现**（官方容器镜像/工具链，非本系统代码） | 第三方独立实现交叉互操作：与 Cloud VNA SCP 交叉验证 N-ACTION/N-EVENT-REPORT 报文语义、Role Selection 与集合结构 | 已核实 `dcm4che` 源码中 `Commands.mkNEventReportRQ` / `mkNActionRQ` 编码规则与 `SendStgCmtResult`（dcmqrscp 结果发送逻辑，`new RoleSelection(UID.StorageCommitmentPushModel, false, true)`）。**具体可独立运行的工具主类名、命令参数与镜像 digest 必须在 M0 `SP0-A` 用容器实测（`--help`/`java` 主类运行）后冻结**，M4 报告只写实际执行过的完整命令与镜像 digest |
   | **DCMTK 3.6.6**（本机已安装 Debian `dcmtk` 包） | ①C-ECHO 网络与 TLS 预检（`echoscu`）；②C-STORE 推送合成 DICOM 到 Gateway/PACS 链路（`storescu`）及接收端造数（`storescp`）；③`dcmdump` 检查保存的 DIMSE 数据集编码字节（Tag、VR、值正确性） | **重要事实修正与禁令**：本机 DCMTK 3.6.6 经 `dpkg -L dcmtk` 核实**未安装 `stgcmts` 二进制**，且 3.6.6 `storescp --help` 无 Storage Commitment SCP 承诺选项。因此**任何文档、测试用例或验收报告中严禁声称“用本机 `stgcmts` 或 `storescp` 完成了 SC 互操作”**；DCMTK 3.6.6 在 SC 测试中只承担上述已核实的辅助职责，SC 协议互操作由 fo-dicom、真实 Gateway SCU 与 dcm4che 独立实现承担 |

3. **合成测试数据与证据留存**：
   - 所有患者/检查信息使用合成数据生成器构造（合成 `PatientName` 固定含标记子串 `SYNTHETIC_PATIENT_XYZ`、合成 `PatientID` 带 `SYNTHPID` 前缀），既方便校验 PHI 泄漏（扫描日志/告警/metrics label 命中即失败），又保证测试永不使用真实患者数据。生成文件包含私有属性块与多种 Transfer Syntax（Explicit VR LE、Implicit VR LE、JPEG Lossless），确保 Level 2 验证覆盖私有属性保留与非解压直存。
   - 每个测试用例执行输出机器可读结果文件（JUnit XML / TRX + 用例 ID 注解）与必要证据附件（捕获的 DIMSE 命令 PDU 摘要——脱敏后仅保留 Tag/VR/长度与 UID 哈希短码、DB 状态快照 JSON、SHA-256 比对表、故障注入时间线）。保存路径为未来验收报告下的 `docs/verification/artifacts/<milestone>/` 附件目录（仅作报告支撑证据，顶层验收文档严格按 `03` 与 Roadmap 规定清单输出）。

### 11.2 `TC-SC` 测试用例逐条权威定义（`TC-SC-001`–`TC-SC-024`）

下表是 `TC-SC` 编号族的**唯一步骤/预期权威定义**（对应 Roadmap M4 准出要求 `TC-SC-001`–`TC-SC-024` 100% 通过）。`TC-ING-001`–`024` 与 `TC-MAN-001`–`012`（权威定义见 [ING 文档 §9.4](CloudVNA_DICOM_Ingestion_Implementation_Plan_V1.2.0.md)）以及 [02 测试与验证总体计划](dev/02_测试与验证总体计划.md) 中的 `TC-MT`、`TC-SEC` 相关回归用例共同构成 M4 测试准出基线。

| 用例 ID | 场景与前置条件 | 执行步骤要点 | 必须满足的精确预期断言 | 层级 |
|---|---|---|---|---|
| `TC-SC-001` | Cloud VNA SC SCP 已启动，监听 `ScListenerPort`（默认 `11113`），对外 AE = `CVNA_SC_SCP`；测试 Gateway 证书为有效 `Active` 且指纹已入库 | ①正向建立 DICOM TLS 关联，携带匹配 Calling AE、Called AE=`CVNA_SC_SCP`、Role Selection `(1,0)`、Abstract Syntax `1.2.840.10008.1.20.1`（分别测 Explicit VR LE 与 Implicit VR LE Transfer Syntax）；②Called AE 改为 `WRONG_AE`；③用绑定 Calling AE=`AE_A` 的证书冒充 Calling AE=`AE_B` 建立关联 | ①关联成功（AC 接受 SC 上下文与 Role Selection `(1,0)`），随后可发 C-ECHO（若在预检白名单）验证通道；②③均被拒绝关联（RJ/RJ 或 TLS 阶段拒绝），DB 无业务写入，记录安全审计且不泄漏其他 Tenant 信息 | IT / M4 |
| `TC-SC-002` | 准备 4 张客户端证书：C1 有效 `Active` 且指纹已登记；C2 证书 DER 已吊销（DB `Revoked`）；C3 证书未在 DB 登记但由同一测试 CA 签发（与某有效证书 Issuer 相同）；C4 手工构造与 C1 相同 Issuer+Serial 但公钥/内容不同（DER SHA-256 指纹不同）的测试证书（若测试 CA 不允许同序列号重签，则直接修改 DB 中一条记录的指纹指向另一张有效链证书而保留 Issuer+Serial 字段来模拟撞库行） | 分别用 C1–C4 建立 mTLS 并发送合法 N-ACTION；另在 C1 发起请求后对其执行吊销并立即尝试新关联与存量关联新请求 | C1 正常；C2/C3 在 TLS 或准入阶段 100% 拒绝；C4 **必须拒绝**（即使 Issuer+Serial 与 DB 某行相同，证明绝不使用“指纹 OR Issuer+Serial 任一匹配”逻辑；若 TLS 已通应用层拒绝，N-ACTION 返回 `0x0124` 且 0 持久化）；C1 吊销后新连接 100% 失败，存量连接被主动断开或在下一条业务消息准入被拒（与 `TC-PKI-015` 联合验证断连时延与一致性） | IT-Sec / M4 |
| `TC-SC-003` | Role Selection 严格模式 `StrictRoleSelection=true`；预置可控反向对端（脚本可配置 AC 中 Role Selection 返回值） | ①正向 RQ 不带 Role Selection 项，或 RQ 请求 `(SCU-role=0, SCP-role=1)`（Gateway 想自己当 SCP），随后发 N-ACTION；②反向测试：Cloud VNA 向模拟 Gateway 发 RQ，模拟端分别在 AC 返回：`SCP-role=1,SCU-role=0`（场景 2a）、`SCP-role=0,SCU-role=0`（场景 2b，未授予）、完全不含 Role Selection 子项（场景 2c，被忽略） | ①正向未达成 SCU 角色分配时不按标准 SC 处理其 N-ACTION（拒绝 RQ/返回非成功并审计，0 认领执行单）；②反向：2a 中 Cloud VNA 发送恰好 1 次 N-EVENT-REPORT 并处理 RSP；2b 与 2c 中 Cloud VNA 通过抓包/对端计数器统计实际发出的 **N-EVENT-REPORT PDU 数 = 0**，执行单进入 `NotifyRetrying` 并记录 `RoleSelectionRejected` 失败原因码，释放本次关联，按退避重试新建关联（重试时 2b/2c 下仍 0 发送） | IT / M4 |
| `TC-SC-004` | 合法预登记 Intent 已就绪（`Registered`），SOP 集为 2 项；测试客户端分别构造命令头变体与合法请求 | ①发送完全合规 N-ACTION，分别令 `Command Data Set Type` = `0x0102` 与 = `0x0000`（模拟 dcm4che 非 `0x0101` 值）；②`Requested SOP Class UID` 改为非 SC 类 UID；③`Requested SOP Instance UID` 改为非 `1.2.840.10008.1.20.1.1` 的随机 UID；④`Action Type ID` 改为 `2`；⑤捕获所有 N-ACTION-RSP 的完整命令元素列表 | ①两种 `Command Data Set Type`（均 `!= 0x0101`）都正确识别为有数据集并正常受理 `0x0000`；②返回 `0x0118`；③返回 `0x0119`；④返回 `0x0123`。所有失败 RSP：0 执行单持久化、Intent 仍为 `Registered`；成功 RSP：持久化执行单后返回 `0x0000`，且 RSP Command Set 含 `(0000,0100)=0x8130`、`(0000,0120)=请求 Message ID`、`(0000,0900)`、`(0000,0800)=0x0101`、可选 `Affected`（`0002`/`1000`）值正确，**绝不包含** `Requested SOP Class UID (0000,0003)` 或 `Requested SOP Instance UID (0000,1001)` | IT-CT / M4 |
| `TC-SC-005` | 对每个负向子场景单独使用**全新的预登记 `Transaction UID`**（预登记先成功，避免混入“无 Intent”原因） | 分别发送 N-ACTION 数据集：a) `Referenced SOP Sequence` 为 0 项；b) 同一 SOPInstanceUID 出现两次（第二次故意改不同 `Referenced SOP Class UID` 验证按实例判重）；c) 缺 `Transaction UID (0008,1195)` 或其值为空；d) 项内缺 `Referenced SOP Class UID (0008,1150)` 或 Type 1 值为 0 字节；e) 在顶层放 `(0088,0130)`；f) 在项内放 `(0088,0140)`；g) 放退役 `Referenced Performed Procedure Step Sequence (0008,1111)`；h) `Transaction UID` 为非法字符串（含非数字字符）；i) 超过 `MaxReferencedSopsPerAction` 上限（测试下调上限为 5，发 6 项） | a/b/c/d/h 返回 `0x0115`（或 VR 语法层标准失败码，断言非 `0x0000` 且 0 执行单）；e/f/g 返回 `0x0114`；i 返回 `0x0213` 或 `0x0115`（非成功且 0 执行单）。若返回 `Error Comment (0000,0902)`，断言 VR=LO、长度 ≤64、仅可打印 ASCII（32–126）、不含数字点串长 UID 与合成 PHI 标记 `SYNTHETIC_PATIENT_XYZ`；Intent 未被消费，0 后台 Level 2 任务产生 | IT-CT / M4 |
| `TC-SC-006` | `IngestionHost` 运行中；准备 Open 会话 S_open、Closed 会话 S_closed（含期望 SOP 集 E）、其他 Gateway 的 Closed 会话 S_other | 用 Gateway 证书调用 `PUT /api/v1/gateway/commitment-intents/{txUid}`：①`sessionId=S_open`；②`sessionId=S_other`；③`sessionId=S_closed` 且显式 `sopInstanceUids` 含不属于 E 的 SOP；④显式含已 `Committed` 实例；⑤显式含 `active_hold_released=false` 的在途实例；⑥`sessionId=S_closed` 且省略 `sopInstanceUids` 但全部期望项均已 `Committed`；⑦`expiresInSeconds=59` 与 `86401`；⑧Body 带 `"tenantId":"..."`；⑨缺 `Idempotency-Key` 头 | ①`409`（`INTENT_CONFLICT`，`subCode="SESSION_NOT_CLOSED"`）；②`404`（防枚举）；③`422 SC_INTENT_SOP_NOT_IN_SESSION`；④`409`（`subCode="SC_ITEM_ALREADY_COMMITTED"`）；⑤`409`（`subCode="SC_ITEM_IN_FLIGHT"`）；⑥`400 SC_INTENT_EMPTY`；⑦`400`；⑧`400`；⑨`400`。全部失败响应为 RFC 9457 Problem Details（含 `code`/`correlationId`/`retryable` 字段），0 Intent 落库 | IT-CT / M4 |
| `TC-SC-007` | Closed 会话含期望项 `{S1, S2}`；SOP UID 含 `1.2.3.10` 与 `1.2.3.2` | ①`PUT` 带 `txUid=T1`、合法 Body 与幂等键 K1 → 再原样重发 3 次（换新 `Idempotency-Key` 值重放同 URL/同体也测一次）；②同 `txUid=T1` 但把 `sopInstanceUids` 改成 `{S1}`；③同 `txUid=T1` 换 `expiresInSeconds`；④另一个 Gateway 证书对同一 `txUid` 发起预登记 | ①首次 `201`、重放 `200` 且同一记录 ID；②③返回 `409 INTENT_CONFLICT`；④不返回原 Intent 内容（统一 `404` 或不含归属信息的通用 `409`，原记录内容未变）；独立脚本计算 `sopSetSha256` 与返回字段 100% 一致（验证 `1.2.3.10` 在 `1.2.3.2` 前、单 `\n` 拼接、末尾无换行） | IT-CT / M4 |
| `TC-SC-008` | Session 冻结期望集 `{S1, S2, S3, S4}`（全 Closed 且已上传 `Available`），预登记 Intent `T_sub` 子集为 `{S1, S2, S3}`；另为 Gateway B 准备 Intent `T_B` | 依次发送 N-ACTION：①SOP 集 `{S1, S2}`（少 1 项）；②SOP 集 `{S1, S2, S3, S4}`（多 1 项）；③SOP 集 `{S1, S2, S4}`（数量相等但替换成员）——每次前先重新预登记对应新 `Transaction UID` 的 Intent 子集 `{S1, S2, S3}`，使 N-ACTION 子集与 Intent 不匹配；④单独预登记仅含 `{S1,S2,S3}` 的 Intent，用匹配证书发**精确等于 `{S1, S2, S3}`** 的 N-ACTION；⑤用 Gateway B 的有效 mTLS 证书发送属于 Gateway A 的有效 `Transaction UID`（SOP 集与 Intent 相等） | ①②③全部返回 `0x0115`（Error Comment `sop-set-mismatch`），持久化执行单数 = 0，实例 `commitmentStatus` 不变；④返回 `0x0000` 且受理执行单仅含 3 个实例（证明允许冻结期望集的真子集预登记承诺，只要与 Intent 完全相等）；⑤返回 `0x0124`（`subCode`/Error Comment `intent-gateway-mismatch` 语义，拒绝跨 Gateway 认领），Gateway B 自身无任何执行单生成，0 结果通知发往 B 的回调端 | IT-Sec / M4 |
| `TC-SC-009` | 预登记 3 个 Intent：`T_exp`（`expiresInSeconds=60`，测试用时间偏移或测试配置最短 60s 后推进）、`T_can`（随后执行受控取消使 `intentStatus=Cancelled`）、`T_use`（先成功完成一次 N-ACTION） | ①待 `T_exp` 过期（定时任务标记或查询时惰性判定为过期）后发 N-ACTION；②用 `T_can` 发 N-ACTION；③用已经成功受理过的 `T_use` 的同一 `Transaction UID` 再次发送相同 N-ACTION 10 次 | ①②均返回非成功（`0x0115`），0 新执行单；③第一次重放返回非成功（`0x0115`，Error Comment 指明 UID 已非活跃，如 `transaction-uid-not-active`），10 次重放均不生成新执行单、不重复触发 Level 2 验证、不重复发送 N-EVENT-REPORT（原执行单只按自己的生命周期完成 1 次结果发送与确认） | IT / M4 |
| `TC-SC-010` | 已上传 10 个实例并全部 `Available`（含带私有属性块与 JPEG Lossless Transfer Syntax 的文件）。对其中第 10 个实例，在测试环境**直接连接 MinIO/存储后端 API**（不走 Cloud VNA 业务代码）将桶中该对象覆盖为**相同长度但字节内容不同**的对象（`StorageObject` DB 行中的 `byteLength` 不变、`sha256` 保持原正确值不动） | 对这 10 个实例预登记 Intent 并发 N-ACTION，让 Cloud VNA Worker 执行完整 Level 2 验证并观察结果 | 前 9 个真实字节未篡改的实例 SC 验证成功（Level 2 实际流式拉取 BYOS 字节、解密/解封装头解析核对 SOP UID 与 Class UID 通过，SHA-256 匹配）；第 10 个被外部篡改的实例**必须验证失败**，`failureReason = 0x0110`（Processing failure，因内容哈希不符属处理/完整性失败），且结果中其余 9 个在 `Referenced SOP Sequence`、这 1 个在 `Failed SOP Sequence`（EventType 2）——证明 Level 2 确实读取了 BYOS 实际字节计算 SHA-256 而非只查 DB 状态字段 | IT / M4 |
| `TC-SC-011` | BYOS `StorageProfile` 配置为 `EnvelopeAesGcm` 信封加密；上传 4 个加密对象（DEK 密文、12 字节 nonce、tag 存 DB，AAD=`cvna:v1:{tenantId}:{storageProfileId}:{objectId}`） | ①对正常 4 个对象做 SC 验证；②对其中对象 O2 在测试桶中翻转密文流中间 1 个字节（长度不变）；③在测试中临时构造错误 `encryptedDataKey`/错误 AAD 参数的测试实例映射（对象 O3 指向另一对象 O1 的 `encryptedDataKey`/`objectId` 组合导致 AAD 或 GCM tag 不匹配） | 正常对象流式解密并算明文 SHA-256 与 `StorageObject.sha256` 一致 → 成功；O2 因 GCM 认证失败解密报错 → SC 失败（`0x0110`），绝不错误地把密文长度相等当通过；O3 因 AAD/密钥不匹配认证失败 → SC 失败（`0x0110`），绝不跨对象复用 DEK/AAD 放行 | IT / M4 |
| `TC-SC-012` | 为覆盖 Failure Reason 全部 5 个发送值构造 5 组独立测试：G1 存储内部异常（对某测试对象注入持续 BYOS 读取非限流错误/损坏文件头导致解析异常）；G2 期望项对应实例从未上传成功或被授权清理（无有效 `Available` 对象）；G3 BYOS 持续返回 `429`/限流/容量保护且超过冻结前内部重试预算；G4 请求引用非 DCS 声明支持的 SOP Class UID（若预登记契约允许非影像类 UID 通过格式校验——若预登记层直接拒非列表类则此子场景改为在 DCS 声明由预登记层拦截；为严格验证 SCP 发出 `0x0122` 的能力，通过测试夹具在内部结果构造器输入非支持类记录验证构造分支，并在报告中区分端到端与单元层）；G5 存储中该实例记录的 `sop_class_uid` 与请求 `Referenced SOP Class UID` 不一致（通过测试夹具构造映射错配） | 分别执行 Level 2 验证（G4/G5 标明验证层级为结果映射单元+集成组装测试） | 5 组分别产出失败项且 `Failure Reason (0008,1197)` 值精确为：G1=`0x0110`、G2=`0x0112`、G3=`0x0213`、G4=`0x0122`、G5=`0x0119`（全部 VR 为 `US`，位于 `Failed SOP Sequence` 项内）；5 个值均在 DCS 声明表中且无一超出 DCS 声明集合；0 失败项出现在 `Referenced SOP Sequence` | UT+IT / M4 |
| `TC-SC-013` | 准备 4 个已上传 `Available` 实例，通过测试配置暂时挂起索引 Worker（使 `indexStatus` 保持 `Pending`） | 对这 4 个实例预登记 Intent → 发 N-ACTION → 观察 N-ACTION 返回后与后台 Level 2 完成后各实例 `commitmentStatus`、`scCommittedAt` 与结果通知发送情况；随后恢复索引 Worker | ①N-ACTION 返回 `0x0000` 后，4 个实例投影 `commitmentStatus` 变为 `Requested`；②Worker 开始验证期间可观测为 `Verifying`（允许高速转换但状态历史/更新路径可追踪）；③Level 2 全部成功冻结后：N-EVENT-REPORT 为 **EventType 1** 正常发出，4 个实例 `commitmentStatus` 变为 `Committed` 且 `scCommittedAt` 非空——**即使此刻 `indexStatus` 仍为 `Pending`**（证明 SC 承诺不被索引阻塞）；④但当前 Manifest 运行状态保持 `TransferClosed` 而不进入 `ManifestFinalized`（与 `TC-MAN-005` 联合断言）；⑤恢复索引为 `Indexed` 后（且通知已 `Reported`）才满足清单定稿条件 | IT / M4 |

| `TC-SC-014` | N-ACTION-RSP Command Set 精确性与 Action Reply 禁止 | SCU 抓包解析失败/成功 RSP 原始 PDU | ①`CommandField (0000,0100)` = `0x8130`；②`MessageIDBeingRespondedTo (0000,0120)` 精确等于请求 `MessageID (0000,0110)`；③`CommandDataSetType (0000,0800)` = `0x0101` 且**无** dataset 字节；④`AffectedSOPClassUID (0000,0002)` = `1.2.840.10008.1.20.1` 且**绝不出现** `RequestedSOPClassUID (0000,0003)`、`RequestedSOPInstanceUID (0000,1001)`、`ActionTypeID (0000,1008)`；⑤`Status (0000,0900)` 为 US；⑥`ErrorComment (0000,0902)`（若存在）≤64 字节、纯可打印 ASCII（`0x20–0x7E`）、不含 UID 数字点串与 PHI 标记；⑦非标准 Action Reply Dataset 出现次数 = 0 |
| `TC-SC-015` | N-EVENT-REPORT-RQ Command Set 精确性 | 抓取反向关联发出的 N-EVENT-REPORT-RQ | ①`CommandField (0000,0100)` = `0x0100`；②`MessageID (0000,0110)` 非 0 且本次发送唯一；③`CommandDataSetType (0000,0800)` = `0x0102`；④`AffectedSOPClassUID (0000,0002)` = `1.2.840.10008.1.20.1`、`AffectedSOPInstanceUID (0000,1000)` = `1.2.840.10008.1.20.1.1`，且**绝不出现** `0003`/`1001`；⑤`EventTypeID (0000,1002)` 位于 **Command Set**、VR=US、值 ∈ {`1`, `2`}，且 dataset 内不含 `0000,1002` |
| `TC-SC-016` | EventType 1/2 数据集与 Type 1C 条件完备性 | 构造全成功、部分失败、全失败三种冻结结果并抓取数据集 | ①三者均含 `TransactionUID (0008,1195)` == 原事务 UID；②EventType 1：`FailedSOPSequence (0008,1198)` **整个属性省略**（非空 SQ 也判失败），`ReferencedSOPSequence (0008,1199)` 非空且等于原请求全集；③EventType 2：`1198` 非空且每项含 `0008,1150`/`0008,1155`/`FailureReason (0008,1197)`（VR US，取值 ∈ 5 个白名单码）；④EventType 2 成功项 ≥ 1 时 `1199` 非空且**只含成功项**，成功项 = 0 时 `1199` **整个属性省略**（0 长空序列出现次数 = 0）；⑤两序列 SOP Instance 并集 == 原请求全集、交集为空、各自无重复；⑥`0008,0054`/`0088,0130`/`0088,0140` 省略率 100% |
| `TC-SC-017` | Failure Reason 白名单与 RSP Status 严格隔离 | 构造对象不存在/读取哈希不符/未通过完整性等失败与参数拒绝 | ①SCP 发出的 `FailureReason` 只取 `0x0110`/`0x0112`/`0x0213`/`0x0122`/`0x0119` 五个 US 值；②`0x0122` 出现在任何 N-ACTION-RSP `Status` 中的次数 = 0（DCS 不声明其作为 RSP Status）；③模拟测试对端在 SCU 侧收到白名单之外的合法 US 值时解析器不崩溃、按未承诺处理并原码落日志，不误判成功 |
| `TC-SC-018` | 跨关联 Calling/Called AE 严格规则与身份绑定 | 正向关联建立后先正常释放；随后观察反向关联 A-ASSOCIATE-RQ，并在负向用例中伪造 Calling AE | ①反向为**全新独立 TCP/DICOM TLS Association**（新源端口/新 socket，非同 socket 复用），发起前正向关联已释放；②反向 `Calling AE Title` == 原 N-ACTION 关联的 `Called AE Title`（默认 `CVNA_SC_SCP`），`Called AE Title` == 预登记 `callbackAeTitle`；③Gateway 侧校验反向 `Calling AE` 不在白名单（例如篡改为 `CVNA_QR_SCP`）时 N-EVENT-REPORT 不被接受为有效承诺；④`callingAeTitle` 非默认配置时，SC SCP Called AE 强制取非默认配置 `ScCallingAeTitle`，不出现“关联监听默认名”与“报文声明名”分裂 |
| `TC-SC-019` | 反向连接目标防 SSRF 与防篡改 | 在 N-ACTION dataset/Command 扩展中尝试携带 IP/端口/URL；使用非默认 `callbackProfileId` 或跨租户 CallbackProfile ID | ①N-ACTION 含任何网络端点参数按未知/非法参数拒绝（`0x0114`），0 例外连；②Gateway 侧 IP/端口始终只来自其本地预登记配置，忽略云端指定目标；③Cloud VNA 反向目标 Host/Port 解析严格走 `GatewayCallbackProfile` 白名单（禁 `127.0.0.1`、`::1`、链路本地 `169.254.0.0/16`/云元数据地址，非登记内网段 ACL 校验）；④跨租户 `callbackProfileId` 或越权引用返回 `400`/`404` 且 0 次出站连接 |
| `TC-SC-020` | `StorageCommitmentResult` 不可变与确定性重发编码 | 冻结 EventType 2 结果后连续重发 20 次，并在两次重发间将某失败 SOP 重新成功上传 BYOS；尝试用 SQL/EF 修改 `StorageCommitmentResult` | ①DB Trigger/权限拒绝任何对结果头与结果项的 `UPDATE`/`DELETE`（测试直写 100% 抛错）；②20 次重发的 `resultHash`、EventType（保持 2）、`Referenced`/`Failed` 成员与 Failure Reason 逐字节相等（数据集除命令层 `MessageID` 外哈希完全相同，字节级仅因 Presentation Context/VR 传输语法若变才会变——同一测试固定传输语法断言逐字节相等）；③**绝不**因失败项后续在 BYOS 就绪而重跑 Level 2 改发 EventType 1 |
| `TC-SC-021` | Worker 崩溃恢复、租约接管与迟到 RSP 归属 | 在 `Verifying`、`NotifyPending`、`NotifyRetrying` 分别 `kill -9` Worker 并等待租约过期后由新 Worker 接管；在超时后延迟投递合法迟到 `0x0000` RSP 与 Message ID 不符的假迟到 RSP | ①`Verifying` 租约（默认 60s）、`NotifyRetrying`/`NotifyPending` 租约（默认 120s）过期后可被其他 Worker 无人工干预接管；②接管后结果哈希不变、关联状态单调不倒退；③延迟到达的 `0x0000` 只要 `Called/Calling`、AE、证书与 `outboundMessageId` 精确匹配本执行单某次有效 `NotificationAttempt`，即可从 `NotifyRetrying` 直接收敛为 `Reported`（对应实例投影 `commitmentStatus` 保持 `Committed`），不重复重发；④`outboundMessageId` 不属于本执行单任何 Attempt 的响应忽略，执行单状态变更次数 = 0；⑤Inbox 去重保证同一通知结果只落一次 |
| `TC-SC-022` | `SCNotificationStalled` 告警、长尾零丢弃与 `G-SC-SITE` 生产隔离 | 模拟对端持续拒绝/超时直至 `attemptCount >= 20` 且持续超 30 分钟；继续失败至 30 次永久停止自动重试；随后手动重投触发成功 `0x0000`；检查 `X4 = Pass` 后生产开关配置 | ①`attemptCount >= 20` 或 `now - createdAt > 30min` 首次触发 `SCNotificationStalled` 告警，且同一 `executionId` 未恢复前告警去重合并（不刷屏，仅计数递增）；②`Reported` 后告警自动关闭并记恢复事件；③第 30 次失败后 `notificationStatus` **仍为 `NotifyRetrying`**，执行单与结果对象删除数 = 0，记录 `autoRetryExhausted=true` 并支持有审计的人工重投；④`X4 = Pass` 后任何医院生产站点 `SiteStorageCommitmentEnabled` 自动开启数量 = 0，未过 `G-SC-SITE` 时 SC 配置被强制 `rehearsalOnly=true` |
| `TC-SC-023` | 运维镜像硬隔离、跨 Gateway 404、限流与 Gateway 侧唯一写点 | 调用 `GET /api/v1/gateway/commitment-intents/{uid}`：正常、跨 Gateway UID、突发超配额并发；运行 OpenAPI/Schema 契约测试与 Gateway 仓架构测试/SDK 扫描 | ①所有 200 响应 `forOperationalReconciliationOnly` 恒为 JSON `true`，Schema 用 `enum: [true]` 且契约测试拒绝 `false`/缺失/`null`；②跨 Gateway UID 返回统一 `404` 且 0 泄漏对方状态/结果哈希，写安全审计；③突发请求触发 `429` + `Retry-After`，且该接口限流不影响 `POST /intents` 与上传接口配额；④OpenAPI 与 DCS 全文不含任何“用该接口确认 SC/标记 Committed”的表述；⑤Gateway 侧架构测试确认本地实例 `Committed` 唯一写点位于通过身份验证的 N-EVENT-REPORT 处理器，SDK/DTO 中 `MarkCommitted` 之类公开方法出现次数 = 0 |
| `TC-SC-024` | Spool 删除四条件 AND、磁盘高压不误删与路径 A/B 严格隔离（含站点网络预检隔离性） | ①组合 §8.1 四条件（C1 已收有效 N-EVENT-REPORT 写入 `Committed`、C2 已向 SCP 成功发出过 `0x0000` RSP 即 `committedNotificationAcked=true`、C3 自 C1/C2 满足起算宽限期 `committedGraceStartAt` 已届满、C4 无其他目标 Delivery Job 未完成引用且无 LegalHold/冻结/保全策略）共 16 个布尔组合，并测试未走 SC 的普通实例在 BYOS 存活但本地被清理策略扫描的场景；②把 Spool 磁盘水位打到 95% 高压告警且 BYOS 503；③医院 PACS 配两个目标：路径 A 普通 PACS C-STORE、路径 B Cloud VNA（开启/阻塞 SC 回调隧道） | ①默认配置下严格按 §8.1 四条件 C1∧C2∧C3∧C4 全为 true 才允许物理删除：16 个布尔组合中**仅 1 个全真组合允许删除，其余 15 个组合删除数均为 0**（特别断言：未收到有效 N-EVENT-REPORT 即使通用上传 `Delivered` 或运维镜像显示成功也绝不删除；已提交本地库但未成功发出 `0x0000` 不删除；宽限期未届满不删除）；未走 SC 的普通实例仅按既有普通 Delivery 生命周期规则处理、绝不借用 SC 删除许可，且 V1.0 基线不提供“绕过四条件删除未承诺 SC 目标 Spool”的配置项；②磁盘 95% 只触发背压/告警/暂停新非承诺接收策略，未满足四条件实例删除数恒 = 0；④路径 B 回调隧道完全阻断导致 SC 卡死时，路径 A 普通 PACS 转发成功率保持 100%、RTT 退化在 PRD 允许阈值内，路径 A 实例绝不发送 SC N-ACTION；⑤站点回调端口网络预检（VPN/专线/DICOM TLS 端到端、不透传解密）失败仅阻断该站点 `G-SC-SITE`，不影响云端 M4 技术验收结论的正确标注 |

## 12. 回退、未决项与签署检查

### 12.1 回退与降级原则

1. **协议失败不降级为非标准回执**：反向 N-EVENT-REPORT 网络不可达、Role Selection 被拒或对端不支持时，SCP 侧结果保持真实（执行 `executionStatus` 按 `Accepted`/`Verifying`/`Verified` 实际状态记录，实例 `commitmentStatus` 按真实 Level 2 验证结果记录），通知 `notificationStatus` 进入 `NotifyRetrying` 有界退避与长尾保留，**严禁**自动切换为“HTTPS 回执算 SC Committed”或“发送方自己宣告成功”。`CommitmentIntent` 过期只把 `intentStatus` 置 `Expired` 并释放**未执行**预登记占位，**绝不**取消或回退已进入 `Verifying` 或已 `Verified` 的执行单。
2. **身份或信任不确定时宁可不承诺**：证书不匹配、指纹无法核对、反向 Role Selection 位不符合预期时，宁可关闭关联/重试，也不发送无保护上下文或把未验证结果发给不可信端点；确因对端永久不可达超过运营宽限，由医院管理员在门户知情确认后走受控的**业务人工对账流程**（人工对账只记录业务处置事实，不改写 SC `executionStatus`/`notificationStatus` 协议状态，也不代表 SCP 已发承诺）。
3. **Spool 保留优先于磁盘清理**：遇到持续 `Failed`（如哈希冲突未解除）时，Gateway 保留 Spool 并告警，由医院管理员决定重新生成传输会话（新 `TransactionUID`）或人工导出迁移；系统绝不自动删除唯一副本。
4. **代码与迁移回退**：按 PRD `expand-contract` 规则先回退应用版本（保持向后兼容表结构），SC 模块迁移回滚前必须确认无处于 `Verifying`/`NotifyPending`/`NotifyRetrying` 的活动执行单或已制定双写/重放保护方案；严禁直接 `DROP` 有历史结果证据的表。

### 12.2 未决项与验证归属

| 未决项 | 当前基线处理 | 验证/关闭门禁 |
|---|---|---|
| fo-dicom 跨关联 N-EVENT-REPORT 编码、Role Selection 自定义位与 `DicomUID.StorageCommitmentPushModel` 常量实际 API 名 | 设计以 DICOM 标准与 dcm4che 源码语义为准；代码适配器隔离在 `Infrastructure` | M0 `SP0-A`（`CVNA-M0-T07`）反射/编译/互操作核实；若证伪走 ADR-013/SC 适配 CR，不改变协议语义 |
| `dcm4che` 互操作对端容器镜像 tag/digest 锁定 | 不在设计文档中硬编码未拉取验证的 digest；镜像名固定 `dcm4che/dcm4che` 官方镜像仓库 | M0 拉取后把精确 tag + digest 写入 `docs/verification/m0-conformance-baseline.md` |
| 试点医院回调网络路径（公网映射/VPN/专线/院内反向代理透传 DICOM TLS）与回调 AE 命名 | 默认 `:11113` / `CVNA_SC_SCP`；站点按实网登记 `callbackHost`/`callbackPort`/`callbackAeTitle` | `G-SC-SITE`（M4 后准备、`X6` 核验放行规则，站点上线前逐项签署） |
| `FailureReason` 细分原因与内部错误码映射是否需扩展白名单外的 PS3.4 J.3.5 标准码 | V1.0 固定只用 5 个 PS3.4 Table J.3.5-1 值（`0x0110`/`0x0112`/`0x0213`/`0x0122`/`0x0119`）覆盖存储承诺失败类，不杜撰私有码 | M4 DCS 草案冻结评审确认；如扩展仅限 PS3.4 J.3.5 标准表内码且同步 Gateway 解析测试 |
| 反向关联最大并发、每次 N-EVENT-REPORT 最大引用 SOP 数 | 默认 `MaxReferencedSopsPerAction = 10000`、`MaxConcurrentOutboundAssociations` 可配（默认 16），超出按 §5.2 分批或 `0x0213` | M4 `TC-SC-011`/`TC-SC-021` 压测标定后写 DCS |

### 12.3 签署检查清单（M4 `X4` 与 `G-SC-SITE` 复核）

- [ ] 本文件与 [PRD](ImagingFlow_Cloud_VNA_Architecture_PRD_V1.2.0.md) §10、[ING](CloudVNA_DICOM_Ingestion_Implementation_Plan_V1.2.0.md) §4.3.5/§7 无字段名、状态枚举、端口、AE、状态码冲突。
- [ ] `TC-SC-001`–`TC-SC-024` 全部通过且有原始 PDU/抓包（脱敏）、`audit` 摘要与测试报告，`EvidenceManifest` 哈希完整。
- [ ] `TC-ING-001`–`024` 与 `TC-MAN-001`–`012`（[ING §9.4](CloudVNA_DICOM_Ingestion_Implementation_Plan_V1.2.0.md)）中 SC 相关子项回归通过。
- [ ] 跨实现互操作包含 **fo-dicom（双向角色）+ dcm4che（独立实现）** 双实现证据；未伪造 DCMTK `stgcmts` 证据。
- [ ] `contracts/dicom-conformance/cloudvna-sc-scp-draft.md` 与 `docs/dcs/cloudvna-storage-commitment-scp-dcs-v1-draft.md` 逐字节一致，`dcsDocumentSha256` 与 `SHA256SUMS` 匹配。
- [ ] 签署栏由真实责任人本人填写姓名、角色、结论（`Pass`/`Rework`）、日期与证据包哈希；本基线编制阶段**不预填任何签署**。


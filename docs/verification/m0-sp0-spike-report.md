# CloudVNA M0 SP0 技术 Spike 报告

- **架构基线：** `CVNA-ARCH-1.2.1`
- **报告版本：** `V0.1.0`（仅 `SP0-A` 分项；`SP0-B`–`SP0-D` 未执行）
- **生成日期：** `2026-12-30`（UTC）
- **执行基态：** `main` = `e68aca4634d35391cc63057757c278ff0f0fc6dd`（`CVNA-M0-T07-S03` squash 合并提交）
- **范围说明：** 本报告按 [03 §4.1](../dev/03_里程碑产物验证与输出文档规范.md) 与 [08](../dev/08_里程碑子任务分解与依赖关系.md) 要求建立。当前仅 `SP0-A`（`CVNA-M0-T07`）完成；`SP0-B`、`SP0-C`、`SP0-D` 尚未开始，本报告不预填其结果。`SP0` 技术门禁与 `X0` 准出评审均未举行，不预填其结论与签署。
- **事实与签署声明：** 个人开发者模式，执行与自评签署均为 `Hansen`（按角色帽权自评，无第二人独立复核）；所有结论均基于仓库内真实命令输出与可复核日志。

---

## 1. 分项结论总览

| 子 Spike | 关联任务 | 完成度 | 分项结论 | 数据支撑 | 证据 |
|---|---|---|---|---|---|
| `SP0-A` fo-dicom SC 与反向 Association/TLS PoC | `CVNA-M0-T07` | `4/4` `Done` | **`Go`（`Pass`）** | 6/6 组 PDU 断言通过；反射核对 18/18；S02/S03 负向控制通过；隔离/架构回归通过 | [t07-s01-sp0a-isolation-deps-tls-fixtures.md](artifacts/m0/t07-s01-sp0a-isolation-deps-tls-fixtures.md)、[t07-s02-positive-association-role-naction.md](artifacts/m0/t07-s02-positive-association-role-naction.md)、[t07-s03-reverse-role-nevent.md](artifacts/m0/t07-s03-reverse-role-nevent.md)、[t07-s04-sp0a-conclusion-report.md](artifacts/m0/t07-s04-sp0a-conclusion-report.md) |
| `SP0-B` S3 流式 Multipart/SHA-256/信封加密与 KMS PoC | `CVNA-M0-T08` | `0/4` 未开始 | 未评估 | — | — |
| `SP0-C` OHIF 版本与 DICOMweb 兼容 PoC | `CVNA-M0-T09` | `0/4` 未开始 | 未评估 | — | — |
| `SP0-D` Q/R over DICOM TLS 与桌面客户端 User Identity 调研 | `CVNA-M0-T09` | `0/4` 未开始 | 未评估 | — | — |

- **门禁状态：** `E0 = Pass`（2026-12-29，不变）；`SP0 = 未启动/未举行`（`SP0-A` 分项已完成，`SP0-B`–`SP0-D` 未执行，不预填 `SP0` 汇总结论）；`X0 = 未启动`。
- **`SP0-A` 分项结论：** **`Go`**。fo-dicom 5.2.6 在隔离 PoC 中通过 6 组 PDU 断言，未触发 `No-Go/Rework`，无需启用替代协议栈或降级安全基线。

---

## 2. SP0-A 验证范围与方法

- **隔离边界：** 全部代码与脚本位于 `spikes/sp0-a-sc/`；生产 `src/` 新增/修改 `0` 行，主解决方案 `CloudVNA.sln` 不引用 Spike，依赖固定 `fo-dicom 5.2.6` 并启用 `packages.lock.json` 锁定恢复。
- **方法：**
  1. 使用 fo-dicom `DicomServerFactory` / 高级客户端 API 构建真实 DICOM 服务端与客户端；TLS 使用自定义 `ITlsAcceptor` / `ITlsInitiator` 与 `SslStream`，从 `.tls-fixtures/fixture-manifest.json` 读取并校验证书 SHA-256。
  2. 线级抓取与断言由独立 Python 工具（`sp02_wire_tool.py`、`sp03_wire_tool.py`）完成，不依赖 fo-dicom 自身解码结果，覆盖 Association RQ/AC/RJ、PDU 十六进制、Implicit VR LE 命令集、Explicit VR 数据集与序列。
  3. 每个关键断言均配负向控制（变异 AC Role 位后分析器必须失败/非零退出），避免“工具自证”。
- **实测环境：** `.NET SDK 10.0.405`、`fo-dicom.core 5.2.6.0`、`Docker 29.10.2`、`Node v24.24.0`；TLS 夹具为本机生成且私钥未入库（`.tls-fixtures/` 已 gitignore）。

---

## 3. SP0-A 六组 PDU 断言汇总

汇总校验命令与结果见 [t07-s04-six-assertion-summary.log](artifacts/m0/test-results/t07-s04-six-assertion-summary.log)：`SP0A_ASSERTION_SUMMARY=6/6 PASS`。

| 组 | 断言主题 | 实测结论 | 关键实测值 | 证据 |
|---|---|---|---|---|
| 1 | SOP Class / Presentation Context 接受 | `PASS` | SCP 监听 `CVNA_SC_SCP`，仅接受 Abstract Syntax `1.2.840.10008.1.20.1`；按首选/次选分别接受 Explicit VR LE `1.2.840.10008.1.2.1`（`positive`）与 Implicit VR LE `1.2.840.10008.1.2`（`implicit-ts`），N-ACTION 均成功响应 `0x0000` | S02 日志 `ASSERT case=positive ac-sc-context-accepted=PASS`、`ac-ts-...=PASS`、`implicit-ts ...=PASS` |
| 2 | Extended Negotiation 不请求/不接受 | `PASS` | 正向场景 RQ/AC 均无 `0x56` 子项；客户端显式携带 `0x56`（SC 类 `1.2.840.10008.1.20.1`，App Info `01`）时，SCP 记录 `EXTENDED_NEGOTIATION_DECISION received=1 accepted=0`，AC 无扩展协商子项，N-ACTION 行为不变 | S02 日志 `ASSERT case=extended-negotiation ac-extended-negotiation-absent=PASS`、`ASSOC_AC case=extended-negotiation ... extendedNegotiations=[]` |
| 3 | 正向 Role Selection RQ/AC `(1,0)` | `PASS` | 正向 RQ/AC 线级均为 `SCU-role=1, SCP-role=0`；无 Role Selection（`no-role`）或反置 `(0,1)`（`wrong-role`）均在 Association 阶段被 `A-ASSOCIATE-RJ`（`03 00 00 00 00 04 00 01 02 01`）拒绝，0 条 P-DATA | S02 日志 `rq-role-selection-(1,0)=PASS`、`ac-role-selection-(1,0)=PASS`、`no-role/wrong-role associate-rejected=PASS`、`SP02_NEGATIVE_CONTROL ...=PASS` |
| 4 | N-ACTION `0x0130` 参数解析与 `0x8130` RSP | `PASS`（带库行为注记） | RQ `Command Field=0x0130`、`Requested SOP Class=1.2.840.10008.1.20.1`、`Requested SOP Instance=1.2.840.10008.1.20.1.1`、`Action Type ID=1`，数据集含 Transaction UID `(0008,1195)` 与 2 项 `Referenced SOP Sequence (0008,1199)`；RSP `0x8130`、回显 Message ID、`0800=0x0101`、Affected SOP Class/Instance 匹配、无 Action Reply dataset、不含 `0003/1001/1008`、`0x0000`。**注记：** fo-dicom 5.2.6 发出的 N-ACTION-RQ 线级 `0800=0x0202`（不是 `0x0102`）；设计 [§4.1](../CloudVNA_Storage_Commitment_Design_V1.2.0.md) 明确接收方只按 `0800 != 0x0101` 判断存在数据集，因此接收端按设计正确解析。发送侧需要 `0x0102` 的 N-EVENT-REPORT 已在 S03 显式规范化并经线级断言确认 | S02 日志 `NACTION_RQ/NACTION_RSP case=positive`、`ASSERT case=positive rq-command-dataset-type-not-0101=PASS`、`rsp-...=PASS` |
| 5 | 反向新关联 Role Selection `(0,1)`、N-EVENT-REPORT 与 AC 门禁 | `PASS` | 反向 RQ/AC 均为 `SCU-role=0, SCP-role=1`（Calling `CVNA_SC_SCP`、Called `GW_CALLBACK`）；EventType 1：`NEVENT-RQ 0x0100`、`0800=0x0102`、数据集仅 `(0008,1195)/(0008,1199)`（2 项），`NEVENT-RSP 0x8100`、`0800=0x0101`、`0x0000`、无 dataset；EventType 2：数据集顶层 `(0008,1195)/(0008,1198)/(0008,1199)`，Referenced 1 项 + Failed 1 项（`(0008,1197)=0x0112`），两序列互斥且并集完整，RSP `0x0000`。AC 被强制为 `(0,0)` 或 `(1,0)`（`SCP-role=0`）时，客户端门禁拦截：`c2sPdataPdus=0`、`s2cPdataPdus=0`、`neventReportSent=0`、服务端 0 条 N-EVENT-REPORT，并完成 `A-RELEASE-RQ/RP` 干净释放 | S03 日志 `NEVENT_RQ/NEVENT_RSP/NEVENT_DATASET`、`ROLE_GATE_WIRE case=reverse-ac-role-00/10`、`ASSERT case=reverse-ac-role-* zero-pdata-frames=PASS`、`SP03_NEGATIVE_CONTROL ...=PASS` |
| 6 | DICOM TLS 双向握手与证书指纹读取/匹配 | `PASS` | 生成了 CA/服务器/客户端证书链并完成 mTLS（`Tls13`/`TLS_AES_256_GCM_SHA384`）；正向 TLS 日志显示服务端校验客户端指纹、客户端校验服务器指纹均 `fingerprintMatch=True chainValid=True nameValid=True`；指纹失配场景客户端返回 `TLS_INITIATE_FAILED ... fingerprintMatch=False ... failureReason=fingerprint-mismatch` 并 `TLS_PIN_REJECTED`，捕获 `0` DIMSE 字节，服务端无 `A-ASSOCIATE-RQ`/N-EVENT-REPORT | S01 日志 `TLS_CERT_CHAIN=PASS`、`TLS_MTLS_HANDSHAKE=PASS`；S03 日志 `TLS_LOG case=reverse-tls-positive`、`TLS_LOG case=reverse-tls-fingerprint-mismatch`、`zero-dimse-bytes-captured=PASS` |

> **断言口径说明：** 第 4 组的 N-ACTION-RQ 线级 `0800=0x0202` 是 fo-dicom 5.2.6 默认行为，已作为“库行为注记”记录；按设计 §4.1 的 `!= 0x0101` 接收规则，该组判定为 `PASS`。S03 的 N-EVENT-REPORT 发送侧已显式规范化为设计要求的 `0x0102` 并由独立解码器确认。

---

## 4. 反射核对与库行为发现

反射探针脚本 [reflect-api.sh](../../spikes/sp0-a-sc/scripts/reflect-api.sh) 的真实输出见 [t07-s04-reflection.log](artifacts/m0/test-results/t07-s04-reflection.log)：`SP04_REFLECTION=PASS assertions=18 failed=0`。

- **程序集与 UID：** `fo-dicom.core 5.2.6.0`（informational `5.2.6+fb8beee...`）；`DicomUID.StorageCommitmentPushModel = 1.2.840.10008.1.20.1`、`StorageCommitmentPushModelInstance = 1.2.840.10008.1.20.1.1`。
- **N 服务接口：** `IDicomNServiceProvider.OnNActionRequestAsync(DicomNActionRequest) -> Task<DicomNActionResponse>`、`OnNEventReportRequestAsync(DicomNEventReportRequest) -> Task<DicomNEventReportResponse>`；`IDicomServiceProvider.OnReceiveAssociationRequestAsync(DicomAssociation)` / `OnReceiveAssociationReleaseRequestAsync()`。
- **Role 位访问：** `DicomPresentationContext.UserRole/ProviderRole` 的 getter 为 public、setter 为 `internal`；负向控制通过反射强制 AC Role 位为 `(0,0)`/`(1,0)`，Go 路径不需要反射修改协议行为。
- **TLS 与高级客户端 API：** `DicomServerFactory.Create<T>` 支持 `ITlsAcceptor`，`DicomClientFactory.Create` 支持 `ITlsInitiator`；`IAdvancedDicomClientConnectionFactory.OpenConnectionAsync` → `IAdvancedDicomClientConnection.OpenAssociationAsync` → `IAdvancedDicomClientAssociation.SendRequestAsync` / `ReleaseAsync`，可先检查 AC Role 再决定是否发送 N-EVENT-REPORT。
- **生产实现必知库行为：**
  1. 高层 `DicomClient` 会预排队请求，不能在收到 AC 后按 Role 门禁拦截发送；反向 SC 必须使用高级客户端 API 或等价可控实现。
  2. `DicomNEventReportRequest` 默认命令集 `(0000,0800)` 为 `0x0202`，发送前需显式设为 `0x0102`（本次 PoC 已验证 wire 生效；接收端 fo-dicom 解析对象日志显示 `0x0202`，以线级捕获为权威）。
  3. `new DicomNActionResponse(request, status)` 默认回显 `Action Type ID (0000,1008)`，必须移除后再发送以满足 `TC-SC-014`；`DicomNEventReportResponse` 的发送侧由 PoC 按 RSP 要求校验回显字段与无 dataset。
  4. `DicomService.Setup` 为 `internal`，自定义 DI 需通过注册回调捕获服务集合。
  5. 自定义 TLS 适配器可同时实现证书指纹 pin 与双向认证，指纹失配必须在 DIMSE 字节发送前拒连。

---

## 5. Go/No-Go 结论与回退路径

### 5.1 结论

- **`SP0-A` Go/No-Go：`Go`（`Pass`）**。
- **理由：** 6/6 组 PDU 断言通过；18/18 反射断言通过；S02/S03 分析器负向控制通过；隔离与架构测试（50/50）通过；未发现阻断性失败。fo-dicom 5.2.6 + 自定义 TLS + 高级客户端 API 可满足 Cloud VNA `SP0-A` 关键技术点验证目标。
- **不改变门禁：** 本结论仅限 `SP0-A`；`SP0` 总门禁仍未举行，`X0` 仍 `未启动`。

### 5.2 回退路径（若后续实现/验证出现阻断）

按 [07 风险与 ADR 关闭计划](../dev/07_风险登记与ADR关闭计划.md) 与 SC 设计约定，保持以下顺序与红线：

1. **默认路径（当前 Go 路径）：** 固定 `fo-dicom 5.2.6`（锁定包与 lock 文件）+ 隔离适配层 + 自定义 `ITlsAcceptor`/`ITlsInitiator` + 高级客户端 API；生产实现沿用本报告记录的 Role/数据集/TLS 指纹约束。
2. **库行为变化/升级回退：** 若后续 fo-dicom 版本或安全补丁导致行为变化，先以线级断言复验；必要时“隔离适配层 + ADR 补充说明”，不得静默改变协议语义；升级需重新走依赖锁定、SBOM 与安全门禁。
3. **协议栈替代回退：** 若生产阶段证明 fo-dicom 无法满足某项强制约束，才评估替代栈（如 DCMTK 或其他商用/开源栈），必须先完成新的隔离 Spike、ADR 变更与安全评审；当前证据未触发该回退。
4. **不可接受的回退（红线）：** 不得以 HTTPS/私有 HTTP 回调替代 DICOM N-EVENT-REPORT；不得跳过 Role Selection `(0,1)` 或 AC 门禁放行；不得关闭 TLS 双向认证或证书指纹校验。

### 5.3 条件、未决项与限制

| 编号 | 未决项/限制 | 影响 | 关闭计划 |
|---|---|---|---|
| SP0A-L01 | 当前环境无法从 Docker Hub 拉取 `dcm4che/dcm4che-tools` 镜像（实测 `docker pull` 挂起，无本地镜像），尚未记录镜像 tag/digest 与可运行主类 | [03](../dev/03_里程碑产物验证与输出文档规范.md) 要求的互操作工具镜像探针未完成；不影响 6 组线级断言本身 | 在 `SP0` 总门禁前于可联网环境补拉镜像并记录 `tag@digest` 与主类启动输出；若环境仍不可用，按 CR 记录替代方案 |
| SP0A-L02 | 真实 Gateway 跨仓联调与生产 `DimseHost` 未实现 | 当前仅回环隔离 PoC；不能替代 `XGW-008`/`XGW-009`/`XGW-010` 与后续里程碑集成测试 | 由后续 Gateway 联调任务与生产实现补齐，沿用本报告线级基线 |
| SP0A-L03 | 反向关联单独验证，未与“正向释放后同一业务链路反向新关联”串接为单次端到端场景 | S02 已覆盖正向关联/释放，S03 已覆盖反向新关联/释放；单条链路串联未单独构造 | 生产实现与集成测试中按真实会话状态机覆盖 |
| SP0A-L04 | AC 省略 Role Selection 子项未单独构造；已测 AC `(0,0)` 与 `(1,0)`（`SCP-role=0`）均 0 帧 | 按客户端严格等值门禁 `UserRole==false && ProviderRole==true`，省略项逻辑等价拦截 | 可由单元测试/后续场景补充覆盖，不作为当前阻断项 |
| SP0A-L05 | TLS 实测协商为 `TLS 1.3`；未单独构造 TLS 1.2 回退与多版本矩阵 | 当前验证通过，但旧客户端 TLS 1.2 兼容性未锁定 | 生产前按基线在兼容矩阵中补测 |
| SP0A-L06 | PoC 为单关联/单事件最小样例，不含并发、重试、超时、持久化状态与审计落库 | 仅验证协议关键点，不代表生产可靠性 | 由 `M1` 及以后业务实现、测试覆盖 |

---

## 6. 证据清单

- **S01：** [t07-s01-sp0a-isolation-deps-tls-fixtures.md](artifacts/m0/t07-s01-sp0a-isolation-deps-tls-fixtures.md)、[t07-s01-isolation-check.log](artifacts/m0/test-results/t07-s01-isolation-check.log)、[t07-s01-tls-fixtures.log](artifacts/m0/test-results/t07-s01-tls-fixtures.log)
- **S02：** [t07-s02-positive-association-role-naction.md](artifacts/m0/t07-s02-positive-association-role-naction.md)、[t07-s02-wire-poc.log](artifacts/m0/test-results/t07-s02-wire-poc.log)
- **S03：** [t07-s03-reverse-role-nevent.md](artifacts/m0/t07-s03-reverse-role-nevent.md)、[t07-s03-wire-poc.log](artifacts/m0/test-results/t07-s03-wire-poc.log)
- **S04：** [t07-s04-sp0a-conclusion-report.md](artifacts/m0/t07-s04-sp0a-conclusion-report.md)、[t07-s04-six-assertion-summary.log](artifacts/m0/test-results/t07-s04-six-assertion-summary.log)、[t07-s04-reflection.log](artifacts/m0/test-results/t07-s04-reflection.log)、[t07-s04-isolation-check.log](artifacts/m0/test-results/t07-s04-isolation-check.log)、[t07-s04-architecture-tests.log](artifacts/m0/test-results/t07-s04-architecture-tests.log)

---

## 7. 签署

| 角色 | 姓名/代号 | 结论 | 日期（UTC） | 范围与意见 |
|---|---|---|---|---|
| 个人开发者（架构/协议/QA/安全按帽权自评） | `Hansen` | `Go`（仅 `SP0-A` 分项） | `2026-12-30` | 6/6 组 PDU 断言通过、18/18 反射断言通过、负向控制与隔离/架构回归通过；未决项 SP0A-L01–L06 已登记，不预填 `SP0`/`X0` 结论与签署 |

> 个人开发者模式声明：本签署为一人多岗自评，**无第二人独立复核**；外部角色（Gateway 维护者代表、院方代表）不在本报告代签。

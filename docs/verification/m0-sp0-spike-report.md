# CloudVNA M0 SP0 技术 Spike 报告

- **架构基线：** `CVNA-ARCH-1.2.1`
- **报告版本：** `V0.2.0`（`SP0-A`、`SP0-B` 分项；`SP0-C`–`SP0-D` 未执行）
- **生成日期：** `2026-12-30`（UTC）
- **执行基态：** `main` = `1310fab7a4beb9138ca0acbe7498503576649160`（`CVNA-M0-T08-S03` squash 合并提交）
- **范围说明：** 本报告按 [03 §4.1](../dev/03_里程碑产物验证与输出文档规范.md) 与 [08](../dev/08_里程碑子任务分解与依赖关系.md) 要求建立。当前 `SP0-A`（`CVNA-M0-T07`）与 `SP0-B`（`CVNA-M0-T08`）完成；`SP0-C`、`SP0-D` 尚未开始，本报告不预填其结果。`SP0-B` 的 AWS 真实桶/AWS KMS 因无账号凭据按 `03` 留待 `M1 E1`（`SP0B-L01`），不得以 MinIO 冒充 AWS。`SP0` 技术门禁与 `X0` 准出评审均未举行，不预填其结论与签署。
- **事实与签署声明：** 个人开发者模式，执行与自评签署均为 `Hansen`（按角色帽权自评，无第二人独立复核）；所有结论均基于仓库内真实命令输出与可复核日志。

---

## 1. 分项结论总览

| 子 Spike | 关联任务 | 完成度 | 分项结论 | 数据支撑 | 证据 |
|---|---|---|---|---|---|
| `SP0-A` fo-dicom SC 与反向 Association/TLS PoC | `CVNA-M0-T07` | `4/4` `Done` | **`Go`（`Pass`）** | 6/6 组 PDU 断言通过；反射核对 18/18；S02/S03 负向控制通过；隔离/架构回归通过 | [t07-s01-sp0a-isolation-deps-tls-fixtures.md](artifacts/m0/t07-s01-sp0a-isolation-deps-tls-fixtures.md)、[t07-s02-positive-association-role-naction.md](artifacts/m0/t07-s02-positive-association-role-naction.md)、[t07-s03-reverse-role-nevent.md](artifacts/m0/t07-s03-reverse-role-nevent.md)、[t07-s04-sp0a-conclusion-report.md](artifacts/m0/t07-s04-sp0a-conclusion-report.md) |
| `SP0-B` S3 流式 Multipart/SHA-256/信封加密与 KMS PoC | `CVNA-M0-T08` | `4/4` `Done` | **`Go`（带环境限制）** | MinIO 真实容器 100 MiB + 1 GiB（128×8 MiB 分片）流式上传、SHA-256 一致率 1/1、RSS 增量 42.11 MiB < 256 MiB、Abort 双场景零残留、AAD 篡改/跨对象搬运 5/5 拒绝、条件写 412 防覆盖、版本固定读取 2 版本、SSE-KMS 往返通过；AWS 真实桶/KMS 因无凭据按 `SP0B-L01` 留待 `M1 E1` | [t08-s01-sp0b-isolation-s3-fixtures.md](artifacts/m0/t08-s01-sp0b-isolation-s3-fixtures.md)、[t08-s02-streaming-multipart.md](artifacts/m0/t08-s02-streaming-multipart.md)、[t08-s03-envelope-conditional.md](artifacts/m0/t08-s03-envelope-conditional.md)、[t08-s04-sp0b-conclusion-report.md](artifacts/m0/t08-s04-sp0b-conclusion-report.md) |
| `SP0-C` OHIF 版本与 DICOMweb 兼容 PoC | `CVNA-M0-T09` | `0/4` 未开始 | 未评估 | — | — |
| `SP0-D` Q/R over DICOM TLS 与桌面客户端 User Identity 调研 | `CVNA-M0-T09` | `0/4` 未开始 | 未评估 | — | — |

- **门禁状态：** `E0 = Pass`（2026-12-29，不变）；`SP0 = 未启动/未举行`（`SP0-A`、`SP0-B` 分项已完成，`SP0-C`–`SP0-D` 未执行，不预填 `SP0` 汇总结论）；`X0 = 未启动`。
- **`SP0-A` 分项结论：** **`Go`**。fo-dicom 5.2.6 在隔离 PoC 中通过 6 组 PDU 断言，未触发 `No-Go/Rework`，无需启用替代协议栈或降级安全基线。
- **`SP0-B` 分项结论：** **`Go`（带环境限制）**。MinIO 真实容器上 100 MiB 与 1 GiB 流式 Multipart、SHA-256、Abort、信封 AAD、条件写、版本固定读取与 SSE-KMS 均实测通过；AWS 真实桶/AWS KMS 未实测（`SP0B-L01`，`M1 E1` 硬门禁前必须复测），不以 MinIO 冒充 AWS。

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

## 6. SP0-B 验证范围、差异适配与 Go/No-Go 结论

### 6.1 验证范围与方法

- **隔离边界：** 全部代码与依赖位于 `spikes/sp0-b-s3/`，生产 `src/` 改动 `0` 行；`AWSSDK.S3` 版本 `4.1.100.2` 由根 `Directory.Packages.props` 统一管理，`packages.lock.json` 锁定 restore，`verify-isolation.sh` 通过密钥/依赖/构建检查。
- **后端实测口径：** MinIO 使用真实容器镜像 `cvna-sp0b-minio:release-2025-07-23t15-54-02z`（镜像 ID `sha256:cbefcb479b0653c82bcafd1ff742b0ac45e0f48bf5daa683f999c1cc23ffaedb`，二进制版本 `RELEASE.2025-07-23T15-54-02Z`，commit `7ced9663e6a791fef9dc6be798ff24cda9c730ac`）；AWS 分支保留真实 SDK 调用入口，但无 AWS 账号/凭据时仅执行环境变量门控，输出 `SKIPPED_NO_CREDENTIALS`，不伪造成功。
- **验证链路：**
  1. `S01`：隔离、`AWSSDK.S3` 依赖锁定、MinIO 真实连通、AWS 无凭据负向门控。
  2. `S02`：`100 MiB` 确定模式流 + 8 MiB 复用缓冲 + 13 分片流式上传；RFC 9530 `Digest` 解析自测 `8/8`；边界计算 SHA-256 并下载复算；显式 Abort 与摘要不匹配 Abort；`/proc/self/status` `VmRSS` 20 ms 采样。
  3. `S03`：本地 KMS 信封加密（每对象随机 256 位 DEK、AES-256-GCM、长度前缀 AAD 绑定 `tenantId/storageProfileId/objectId`、KEK 包裹并绑定上下文）；AAD 篡改与跨对象搬运 5 类负向验证；MinIO `MINIO_KMS_SECRET_KEY` SSE-KMS 往返；`If-None-Match:*` 条件写；版本控制下 `objectVersionId` 固定读取。
  4. `S04`：补充真实 MinIO `1 GiB`（`128 × 8 MiB` 分片）流式验证，汇总 `S01`–`S04` 证据哈希与关键输出，并将双后端差异适配结论写入本报告。

### 6.2 双后端差异与适配结论

| 维度 | MinIO 实测（真实日志） | AWS S3/KMS 口径 | 适配结论 |
|---|---|---|---|
| **ETag 与内容哈希差异** | `100 MiB` 多分片 ETag 为 `"798d48a752deffa8db9431586dc86848-13"`，`1 GiB` 为 `"51c857d8883325bd8706fd0fc73c5280-128"`，`SP0B_ETAG_NOTE multipart_etag_is_content_sha256=false` | AWS 真实桶未实测（`SP0B-L01`）；AWS S3 Multipart ETag 同样不是内容 SHA-256（形式为不透明摘要加 `-N` 分片后缀） | 两种后端均**禁止将 ETag 当内容摘要**；对象完整性以应用层流式 SHA-256 + RFC 9530 `Digest` 为准，下载落盘后必须复算比对。
| 流式内存与对象规模 | `100 MiB` RSS 增量 `38.54 MiB`；`1 GiB` RSS 增量 `42.11 MiB`，均 `<256 MiB` | AWS 真实桶未实测；流式实现与后端无关，仍按同阈值验证 | 适配层固定有界缓冲（8 MiB part + 1 MiB 下载校验），不得整文件入内存；`1 GiB` 与并发宿主级 RSS 继续在后续里程碑复测。
| 版本控制与 `objectVersionId` | 桶版本控制 `Enabled`；写入产生不同版本 ID；按 `VersionId` 固定读取 v1/v2 均正确、最新等于 v2、`ListVersions` 列出两版本、metadata 长度正确 | AWS S3 版本控制语义一致但未实测；版本 ID 格式视为不透明字符串 | 适配层必须持久化 Put/Complete 返回的 `objectVersionId`，固定读取时显式传入 `VersionId`；若版本固定配置开启而响应缺失版本 ID，应失败关闭，不解析版本字符串。
| 条件写头差异 | `If-None-Match:*` 首次写入 200；覆盖写入返回 412 `PreconditionFailed`，原始内容保持不变 | AWS S3 条件写（`If-None-Match`）文档语义为 412，真实 AWS 未实测；`If-Match` 未在本 Spike 覆盖 | 适配层将 412 映射为对象已存在/并发冲突，禁止盲目重试或回退为非条件覆盖；新对象写入默认使用 `If-None-Match:*`，`If-Match` 使用前需在 `M1 E1` 补测。
| SSE-KMS/信封加密与 keyId | `MINIO_KMS_SECRET_KEY` 下 `aws:kms` 往返通过，响应将键名规范化为 `arn:aws:kms:sp0b-kms`；本地信封 AAD 篡改/跨对象搬运 `5/5` 拒绝 | 真实 AWS KMS 密钥策略/ARN 未实测（`SP0B-L01`） | 适配层将 KMS keyId 视为不透明标识（接受后端规范化 ARN），校验响应加密方式与 keyId 非空而非精确字符串；业务对象先做本地信封 AAD 再做服务端 SSE-KMS，双后端不降级 AAD 绑定。
| Abort 与残留清理 | 显式 Abort 与 `ING_DIGEST_MISMATCH` 自动 Abort 后 `uploads_remaining=0`、`object_present=false` | AWS 真实桶未实测；适配层保持相同状态机 | 摘要不匹配/校验失败时在 Complete 之前 Abort，并校验无未完成 Multipart 与对象残留；禁止“先完成再校验”。
| `Digest`/错误语义 | RFC 9530 解析自测 `8/8`（2 合法/6 非法）；非法映射 `ING_DIGEST_INVALID`，不匹配映射 `ING_DIGEST_MISMATCH` | 后端无关，AWS 侧复用同一客户端校验 | 在校验通过前不发起安全放行；错误码保持领域层稳定，不直接透传后端异常文本。

### 6.3 Go/No-Go 与回退路径

- **分项结论：** `SP0-B = Go（带环境限制）`。`4/4` 子任务完成；MinIO 真实容器上的流式 Multipart、1 GiB RSS、SHA-256 一致率、Abort、信封 AAD、条件写、版本固定读取与 SSE-KMS 均有真实日志和 SHA-256 归档；`SP0B-L01`（AWS 真实桶/AWS KMS）按 `03` 留待 `M1 E1`，在进入 `M1 E1` 硬门禁前必须补测并归档，不得以 MinIO 结果替代。
- **默认路径：** 采用“流式 Multipart + 应用层 SHA-256/Digest + 本地信封 AAD + `If-None-Match` 条件写 + `objectVersionId` 固定读取”的主存储适配基线；任何后端差异仅影响 keyId/版本 ID 的格式处理，不改变完整性、防覆盖与加密边界。
- **回退路径：** 若 `M1 E1` 真实 AWS S3/KMS 暴露与 MinIO 不同的行为，优先在存储适配层做兼容映射并补充证据；不得回退到“ETag 当哈希、无条件覆盖写、无 AAD 信封、缺失版本 ID 仍固定读取”等不安全降级；确需调整基线时按 `CR-Interface`/ADR 变更流程处理。
- **未决限制：** `SP0B-L01` AWS 真实桶/KMS 未实测（`M1 E1`）；`SP0B-L02` MinIO 镜像由官方二进制本地构建而非 Docker Hub 拉取；`SP0B-L05` 并发/宿主级 RSS 与 `1 GiB` 的跨后端复测；`SP0B-L06` 本地 KMS 提供者为进程内 KEK，不具备 HSM/轮换/审计能力。上述限制均已在 S01–S04 证据文档登记，不阻碍 `SP0-B` 分项在环境限制下给出 `Go`，但不得据此宣称 `SP0` 总门禁通过。

---

## 7. 证据清单

### SP0-A

- **S01：** [t07-s01-sp0a-isolation-deps-tls-fixtures.md](artifacts/m0/t07-s01-sp0a-isolation-deps-tls-fixtures.md)、[t07-s01-isolation-check.log](artifacts/m0/test-results/t07-s01-isolation-check.log)、[t07-s01-tls-fixtures.log](artifacts/m0/test-results/t07-s01-tls-fixtures.log)
- **S02：** [t07-s02-positive-association-role-naction.md](artifacts/m0/t07-s02-positive-association-role-naction.md)、[t07-s02-wire-poc.log](artifacts/m0/test-results/t07-s02-wire-poc.log)
- **S03：** [t07-s03-reverse-role-nevent.md](artifacts/m0/t07-s03-reverse-role-nevent.md)、[t07-s03-wire-poc.log](artifacts/m0/test-results/t07-s03-wire-poc.log)
- **S04：** [t07-s04-sp0a-conclusion-report.md](artifacts/m0/t07-s04-sp0a-conclusion-report.md)、[t07-s04-six-assertion-summary.log](artifacts/m0/test-results/t07-s04-six-assertion-summary.log)、[t07-s04-reflection.log](artifacts/m0/test-results/t07-s04-reflection.log)、[t07-s04-isolation-check.log](artifacts/m0/test-results/t07-s04-isolation-check.log)、[t07-s04-architecture-tests.log](artifacts/m0/test-results/t07-s04-architecture-tests.log)

### SP0-B

- **S01：** [t08-s01-sp0b-isolation-s3-fixtures.md](artifacts/m0/t08-s01-sp0b-isolation-s3-fixtures.md)、[t08-s01-isolation-check.log](artifacts/m0/test-results/t08-s01-isolation-check.log)、[t08-s01-minio-connectivity.log](artifacts/m0/test-results/t08-s01-minio-connectivity.log)、[t08-s01-aws-fixture.log](artifacts/m0/test-results/t08-s01-aws-fixture.log)
- **S02：** [t08-s02-streaming-multipart.md](artifacts/m0/t08-s02-streaming-multipart.md)、[t08-s02-streaming-multipart.log](artifacts/m0/test-results/t08-s02-streaming-multipart.log)、[t08-s02-isolation-check.log](artifacts/m0/test-results/t08-s02-isolation-check.log)、[t08-s02-s01-regression.log](artifacts/m0/test-results/t08-s02-s01-regression.log)、[t08-s02-architecture-tests.log](artifacts/m0/test-results/t08-s02-architecture-tests.log)
- **S03：** [t08-s03-envelope-conditional.md](artifacts/m0/t08-s03-envelope-conditional.md)、[t08-s03-envelope-conditional.log](artifacts/m0/test-results/t08-s03-envelope-conditional.log)、[t08-s03-isolation-check.log](artifacts/m0/test-results/t08-s03-isolation-check.log)、[t08-s03-s02-regression.log](artifacts/m0/test-results/t08-s03-s02-regression.log)、[t08-s03-architecture-tests.log](artifacts/m0/test-results/t08-s03-architecture-tests.log)
- **S04：** [t08-s04-sp0b-conclusion-report.md](artifacts/m0/t08-s04-sp0b-conclusion-report.md)、[t08-s04-minio-1gib-streaming.log](artifacts/m0/test-results/t08-s04-minio-1gib-streaming.log)、[t08-s04-aws-fixture.log](artifacts/m0/test-results/t08-s04-aws-fixture.log)、[t08-s04-diff-summary.log](artifacts/m0/test-results/t08-s04-diff-summary.log)、[t08-s04-isolation-check.log](artifacts/m0/test-results/t08-s04-isolation-check.log)、[t08-s04-architecture-tests.log](artifacts/m0/test-results/t08-s04-architecture-tests.log)

---

## 8. 签署

| 角色 | 姓名/代号 | 结论 | 日期（UTC） | 范围与意见 |
|---|---|---|---|---|
| 个人开发者（架构/协议/QA/安全按帽权自评） | `Hansen` | `Go`（仅 `SP0-A` 分项） | `2026-12-30` | 6/6 组 PDU 断言通过、18/18 反射断言通过、负向控制与隔离/架构回归通过；未决项 SP0A-L01–L06 已登记，不预填 `SP0`/`X0` 结论与签署 |
| 个人开发者（存储/安全按帽权自评） | `Hansen` | `Go`（仅 `SP0-B` 分项，带环境限制） | `2026-12-30` | MinIO 真实容器 100 MiB/1 GiB 流式、SHA-256、Abort、AAD 篡改/跨对象 5/5 拒绝、条件写 412、版本固定读取、SSE-KMS 通过；AWS 真实桶/KMS 按 `SP0B-L01` 留待 `M1 E1`，未决项 SP0B-L01/L02/L05/L06 已登记，不预填 `SP0`/`X0` 结论与签署 |

> 个人开发者模式声明：本签署为一人多岗自评，**无第二人独立复核**；外部角色（Gateway 维护者代表、院方代表）不在本报告代签。

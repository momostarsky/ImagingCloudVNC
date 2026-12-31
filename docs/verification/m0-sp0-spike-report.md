# CloudVNA M0 SP0 技术 Spike 报告

- **架构基线：** `CVNA-ARCH-1.2.1`
- **报告版本：** `V1.0.0`（`SP0-A`–`SP0-D` 四个子 Spike 分项结论汇总 + `CVNA-M0-T10-S03` 的 `SP0` 总门禁汇总裁决与签署；`SP0 = Pass（带条件）`，`X0` 评审未举行/未启动）
- **生成日期：** `2026-12-31`（UTC）
- **执行基态：** `main` = `bbb4296555194cc98830d12072d20df308b15450`（`CVNA-M0-T09-S03` squash 合并提交）；**升版评审基态：** `main` = `086f518400b92dbfd2e287ecd9bf947740596d99`（`CVNA-M0-T10-S02` squash 合并提交）
- **范围说明：** 本报告按 [03 §4.1](../dev/03_里程碑产物验证与输出文档规范.md) 与 [08](../dev/08_里程碑子任务分解与依赖关系.md) 要求建立。`SP0-A`（`CVNA-M0-T07`）、`SP0-B`（`CVNA-M0-T08`）、`SP0-C`/`SP0-D`（`CVNA-M0-T09`）四个子 Spike 分项结论均已建立；`CVNA-M0-T10-S03` 已于 2026-12-31 完成 `SP0` 总门禁汇总裁决与签署（见 §11），`SP0 = Pass（带条件）`，`ADR-011`–`ADR-021` 全部裁决为 `Accepted`；`X0` 准出评审尚未举行，本报告不预填 `X0` 结论与签署。`SP0-B` 的 AWS 真实桶/AWS KMS 因无账号凭据按 `03` 留待 `M1 E1`（`SP0B-L01`），不得以 MinIO 冒充 AWS；`SP0-D` 的桌面客户端实测留待 `M7/E7`（`SP0D-L01`）。
- **事实与签署声明：** 个人开发者模式，执行与自评签署均为 `Hansen`（按角色帽权自评，无第二人独立复核）；所有结论均基于仓库内真实命令输出与可复核日志，未实测项均明确标注为 `unverified` 或留待后续任务。

---

## 1. 分项结论总览

| 子 Spike | 关联任务 | 完成度 | 分项结论 | 数据支撑 | 证据 |
|---|---|---|---|---|---|
| `SP0-A` fo-dicom SC 与反向 Association/TLS PoC | `CVNA-M0-T07` | `4/4` `Done` | **`Go`（`Pass`）** | 6/6 组 PDU 断言通过；反射核对 18/18；S02/S03 负向控制通过；隔离/架构回归通过 | [t07-s01-sp0a-isolation-deps-tls-fixtures.md](artifacts/m0/t07-s01-sp0a-isolation-deps-tls-fixtures.md)、[t07-s02-positive-association-role-naction.md](artifacts/m0/t07-s02-positive-association-role-naction.md)、[t07-s03-reverse-role-nevent.md](artifacts/m0/t07-s03-reverse-role-nevent.md)、[t07-s04-sp0a-conclusion-report.md](artifacts/m0/t07-s04-sp0a-conclusion-report.md) |
| `SP0-B` S3 流式 Multipart/SHA-256/信封加密与 KMS PoC | `CVNA-M0-T08` | `4/4` `Done` | **`Go`（带环境限制）** | MinIO 真实容器 100 MiB + 1 GiB（128×8 MiB 分片）流式上传、SHA-256 一致率 1/1、RSS 增量 42.11 MiB < 256 MiB、Abort 双场景零残留、AAD 篡改/跨对象搬运 5/5 拒绝、条件写 412 防覆盖、版本固定读取 2 版本、SSE-KMS 往返通过；AWS 真实桶/KMS 因无凭据按 `SP0B-L01` 留待 `M1 E1` | [t08-s01-sp0b-isolation-s3-fixtures.md](artifacts/m0/t08-s01-sp0b-isolation-s3-fixtures.md)、[t08-s02-streaming-multipart.md](artifacts/m0/t08-s02-streaming-multipart.md)、[t08-s03-envelope-conditional.md](artifacts/m0/t08-s03-envelope-conditional.md)、[t08-s04-sp0b-conclusion-report.md](artifacts/m0/t08-s04-sp0b-conclusion-report.md) |
| `SP0-C` OHIF 版本与 DICOMweb 兼容 PoC | `CVNA-M0-T09` | `4/4` `Done` | **`Go`（带适配条件）** | `@ohif/app@3.14.0` 版本/tarball/`dist` 树哈希二次复算一致；CT/MR 首屏真实渲染非空像素（CT `0.3422`/中心 `0.9769`，MR `0.7622`/中心 `1.0`）；窗宽窗位改变像素且拖拽期 0 请求；16 条 DICOMweb 请求全部同源、浏览器无 `Authorization`、无外部请求；5 组在声明矩阵内全部 `200`，1 组越界 `/thumbnail`（`404`，2 次）；14 项声明首屏未触发并形成 `SP0C-A01`–`A06` 适配清单 | [t09-s01-sp0c-isolation-static-mock.md](artifacts/m0/t09-s01-sp0c-isolation-static-mock.md)、[t09-s02-sp0c-datasource-request-matrix.md](artifacts/m0/t09-s02-sp0c-datasource-request-matrix.md)、[t09-s04-sp0cd-conclusion-report.md](artifacts/m0/t09-s04-sp0cd-conclusion-report.md) |
| `SP0-D` Q/R over DICOM TLS 与桌面客户端 User Identity 调研 | `CVNA-M0-T09` | `4/4` `Done` | **`Go`（带环境限制）** | fo-dicom 5.2.6 真实 TLS 1.3 双向认证（15 次可信握手、rogue/无证书/明文拒绝）；错误 Calling AE/未登记证书拒绝；C-ECHO/C-FIND/C-GET（2/2 `C-STORE` 子操作 `Success`）；设备证书 SHA-256 指纹 + Calling AE 绑定；User Identity 7 模式矩阵与 7 行 M7 身份模式矩阵；SC `:11113`/Q-R `:11112` 并行；DCMTK `echoscu/findscu` 交叉通过；RadiAnt/MicroDicom 因 Linux headless 未实测（`unverified`），模板留待 `M7/E7` | [t09-s03-sp0d-qr-tls-user-identity.md](artifacts/m0/t09-s03-sp0d-qr-tls-user-identity.md)、[t09-s04-sp0cd-conclusion-report.md](artifacts/m0/t09-s04-sp0cd-conclusion-report.md) |

- **门禁状态：** `E0 = Pass`（2026-12-29，不变）；`SP0 = Pass（带条件）`（2026-12-31 由 `CVNA-M0-T10-S03` 评审签署，见 §11；条件与未决项保留至 `M1 E1`/`M6`/`M7 E7`）；`X0 = 未启动`。
- **`SP0-A` 分项结论：** **`Go`**。fo-dicom 5.2.6 在隔离 PoC 中通过 6 组 PDU 断言，未触发 `No-Go/Rework`，无需启用替代协议栈或降级安全基线。
- **`SP0-B` 分项结论：** **`Go`（带环境限制）**。MinIO 真实容器上 100 MiB 与 1 GiB 流式 Multipart、SHA-256、Abort、信封 AAD、条件写、版本固定读取与 SSE-KMS 均实测通过；AWS 真实桶/AWS KMS 未实测（`SP0B-L01`，`M1 E1` 硬门禁前必须复测），不以 MinIO 冒充 AWS。
- **`SP0-C` 分项结论：** **`Go`（带适配条件）**。OHIF `@ohif/app@3.14.0` 锁定可复现，CT/MR 首屏渲染与窗宽窗位交互通过，请求同源且无令牌泄露；但仅触发 `4/18` 声明矩阵、存在 1 组 `/thumbnail` 越界，M6 必须落地 `SP0C-A01`–`A06` 适配并在 `TC-DWEB-*` 补测剩余 14 项声明后方可退出门禁，不得宣称矩阵全覆盖（详见 §7）。
- **`SP0-D` 分项结论：** **`Go`（带环境限制）**。TLS 1.3 双向认证、设备证书指纹 + Calling AE 绑定、C-ECHO/C-FIND/C-GET、SC/Q-R 端口并行、DCMTK 交叉与 User Identity 7 模式矩阵实测通过；`RadiAnt`/`MicroDicom` 因 Linux headless 未实测（`SP0D-L01`）留待 `M7/E7`，不得虚构支持结论（详见 §8）。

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
- **不改变门禁：** 本结论仅限 `SP0-A`；`SP0` 总门禁已由 `CVNA-M0-T10-S03` 汇总评审为 `Pass（带条件）`（见 §11），`X0` 仍 `未启动`。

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

> **S04 补测注记（2026-12-31）**：`SP0A-L01` 已由 `CVNA-M0-T10-S04` 在本地已有镜像上完成容器实测并关闭——`dcm4che/dcm4che-tools:5.33.0@sha256:299502b872f26da686b1ca210621d3124a9da99c3cc930adf376d79d11c8dea1`，容器内 127 个工具入口（`storescu`/`storescp`/`findscu`/`getscu`/`movescu`/`dcm2json`/`dcmdump` 可用，无 `echoscu`），证据见 [dcm4che-container-record.md](artifacts/m0/sp0/dcm4che-container-record.md) 与 [t10-s04-dcm4che-probe.log](artifacts/m0/test-results/t10-s04-dcm4che-probe.log)。该补测仅关闭镜像探针限制，不扩大为端到端互操作结论；`SP0A-L02`–`L06` 保留，原始历史记录不改写。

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
- **未决限制：** `SP0B-L01` AWS 真实桶/KMS 未实测（`M1 E1`）；`SP0B-L02` MinIO 镜像由官方二进制本地构建而非 Docker Hub 拉取；`SP0B-L05` 并发/宿主级 RSS 与 `1 GiB` 的跨后端复测；`SP0B-L06` 本地 KMS 提供者为进程内 KEK，不具备 HSM/轮换/审计能力。上述限制均已在 S01–S04 证据文档登记，不阻碍 `SP0-B` 分项在环境限制下给出 `Go`；`SP0` 总门禁已由 `CVNA-M0-T10-S03` 依 `03 §4.1` 评审为 `Pass（带条件）`（见 §11），但不得据此宣称 AWS/KMS 已实测或 `X0` 已通过。

---

## 7. SP0-C 验证范围、版本锁定与兼容性结论

### 7.1 验证范围与方法

- **隔离边界：** 全部脚本与配置位于 `spikes/sp0-c-ohif/`，生产 `src/` 变更 `0` 行、`CloudVNA.sln` 无引用、OHIF 预构建产物位于 gitignore 的 `vendor/` 不入库；隔离检查 `9/9`、架构测试 `52/52`。
- **版本获取：** `spikes/sp0-c-ohif/scripts/fetch-ohif.sh` 仅按 `version.lock.json` 下载 `@ohif/app@3.14.0` 官方 npm tarball，校验 SHA-256/SHA-1/字节数/npm `sha512` integrity 与 tar 路径安全；正式运行强制二次真实下载并复算 tarball 哈希与 `dist/` 树摘要，二者完全一致。
- **渲染与抓取：** `static_server.py`（`127.0.0.1`）托管 OHIF 预构建 `dist/` 并通过 `--app-config` 指向本机 `mock_dicomweb.py --profile s02`（BFF 代理注入 Bearer，浏览器无令牌）；Chrome Headless（CDP）加载合成 CT/MR（各 2 实例 128×128 16-bit）首屏、统计 canvas 非空像素、模拟窗宽窗位拖拽后再截图，并抓取全部 DICOMweb 请求与响应。
- **mock 边界：** `mock_dicomweb.py` 是 Spike 传输层桩，不是 DICOMweb 符合性实现；CT/MR 像素由确定性函数生成（非患者数据），不能替代业务 `TC-DWEB-*` 证据。

### 7.2 版本与构建方式锁定（可复现）

| 字段 | 锁定值 |
|---|---|
| npm 包 / 版本 | `@ohif/app` `3.14.0`（npm `latest`；GitHub `v3.14.0` 为最新正式 release，`3.15.0-beta.1` 不采用） |
| Git tag / commit | `v3.14.0` → `3d8d09ec78f62426782da4d8f1f7d3e9595dcdb4` |
| Tarball | `https://registry.npmjs.org/@ohif/app/-/app-3.14.0.tgz`；字节数 `51208202` |
| Tarball SHA-256 | `4e68a6d1008198b144131c1816d9747a278e2504f767bd46c98cc72aa6dce396`（二次下载复算一致） |
| `dist` 文件数 / 树摘要 SHA-256 | `292` / `069dcefb4f6f1ce74db597aa26d296d41f37a9c93aecbcf3bd7c60a1dbaf57c3`（二次解包复算一致） |
| 构建方式 | `official-prebuilt-dist-in-npm-tarball`（官方预构建 `dist/`，不改 OHIF 源码、不源码重构建；生产源码可重复构建边界见 `SP0C-L01`） |
| 运行工具链 | Node `v24.24.0`、npm `11.21.3`（满足 `engines.node >= 24`） |
| 事实源 | [version.lock.json](../../spikes/sp0-c-ohif/version.lock.json)；S01 证据 [t09-s01-sp0c-isolation-static-mock.md](artifacts/m0/t09-s01-sp0c-isolation-static-mock.md) |

### 7.3 兼容性实测结论

1. **首屏渲染（实测通过）：** CT 首屏 canvas `nonBlackFraction=0.3422`、中心裁剪 `0.9769`、`distinctLuminance=256`、范围 `0–255`；MR `nonBlackFraction=0.7622`、中心裁剪 `1.0`、`distinctLuminance=201`、范围 `0–238`；两张截图哈希不同，证明两个模态均真实解码并渲染非空像素。
2. **窗宽窗位交互（实测通过）：** 视口内拖拽后 CT 改变 `218477` 像素（`changedFraction=0.2327`，最大亮度差 `197`），MR 改变 `208409` 像素（`0.222`，最大亮度差 `197`）；拖拽期间 DICOMweb 请求数均为 `0`；overlay 显示 CT `W:400 L:40`、MR `W:1600 L:800`，与合成夹具一致。
3. **网络与安全边界（实测通过）：** 浏览器 CDP 抓取 `16` 条 DICOMweb 请求（CT 8 + MR 8），与 mock 侧 `16` 条一一对应；全部同源、浏览器侧 `Authorization` 出现 `0` 次、无外部请求、无失败请求、无未捕获异常（`exceptionCount=0`）；mock 侧全部 `authorizationPresent=true/authorized=true/tokenRedacted=true`，BFF 代理注入令牌不落日志。
4. **声明矩阵比对（部分覆盖，如实披露）：** PRD §11.3–§11.4 共声明 `18` 项；本次首屏流程实际触发 `4` 个声明模板（`/dicomweb/studies`、`/studies/{study}/series`、`/studies/{study}/series/{series}/metadata`、`.../frames/{frames}`；`5` 组观测模式）且全部 `200`，`matrix_in_matrix_all_status_200=PASS`；**仍有 `14` 项声明资源未被首屏触发**（含全部 `rendered`、`OPTIONS /dicomweb` Capabilities、全局 QIDO series/instances、部分 metadata 等），本报告不宣称“OHIF 请求 100% 覆盖声明矩阵”。
5. **越界请求（实测发现）：** 观测到 `1` 组超出声明矩阵的请求：`GET /dicomweb/studies/{uid}/series/{uid}/instances/{uid}/thumbnail?viewport=256,256`（`Accept: image/jpeg`，返回 `404`，每模态 1 次、共 `2` 次），由 OHIF 默认 `thumbnailRendering='thumbnail'` 触发；不影响主视口渲染，但构成 1 项待 M6 适配的越界。

### 7.4 超出矩阵与参数适配清单（`SP0C-A01`–`SP0C-A06`）

| 编号 | 观测 | S03 确认结论（M6 必须落地验证） |
|---|---|---|
| `SP0C-A01` | 越界资源 `/thumbnail`（2 次，`404`） | 优先在 M6 OHIF `app-config` 将 `thumbnailRendering` 设为 `rendered` 或 `wadors`，使请求落入已声明矩阵；若保留默认，则 DICOMwebHost 必须对该路径显式返回 `404` 且不扩大路由白名单，并在 DCS/Capabilities 如实声明不支持 |
| `SP0C-A02` | `fuzzymatching=false` | 接受 `false` 并在 DCS/Capabilities 声明；`true` 行为在 M6 契约测试固定（不做跨租户模糊匹配） |
| `SP0C-A03` | 以 8 位 DICOM 标签作查询键（如 `00100020`） | 在 DCS 声明可查询属性白名单与键名形式，并将标签键纳入契约测试；必须叠加租户/RBAC 隔离 |
| `SP0C-A04` | `includefield` 逗号列表（studies/series） | 实现逗号列表解析并补充样例标签（`00081030,00080061,00080090,00100030`；`00080021,00080031,0008103E,00200011`）契约测试 |
| `SP0C-A05` | 分页默认 `limit=101` | 在 DCS 声明默认/最大 `limit` 策略并覆盖契约测试 |
| `SP0C-A06` | `frames` 请求 `Accept: multipart/related; type=application/octet-stream; transfer-syntax=*`（4 次 `200`） | 将该媒体类型协商形态纳入 M6 DICOMweb 契约测试与 DCS 声明 |

### 7.5 Go/No-Go 与回退路径

- **`SP0-C = Go（带适配条件）`**。`4/4` 子任务完成；版本/产物哈希可复现锁定，OHIF 首屏 CT/MR 真实渲染与窗宽窗位交互通过，浏览器网络同源且无令牌泄露，首屏触发的声明资源全部 `200`，越界仅 `/thumbnail` 且已形成 `SP0C-A01`–`A06` 明确适配清单。
- **条件（不满足前不得进入 M6 退出门禁）：** `SP0C-A01` 必须在 M6 选定并落地（`rendered`/`wadors` 或显式声明不支持）；`SP0C-A02`–`A06` 参数/媒体类型行为在 DCS 与契约测试固定；`14` 项未触发声明在 M6 `TC-DWEB-*` 逐个补测，不得以本次首屏结果宣称全覆盖。
- **默认路径：** 固定 `@ohif/app@3.14.0` 预构建产物 + 版本锁文件 + 同源 BFF 注入令牌 + 仅声明矩阵内的 QIDO/WADO-RS 资源；生产前补齐可重复源码构建与 SBOM（`SP0C-L01`）。
- **回退路径：** 若 M6 发现 OHIF 无法仅通过 `app-config` 收敛到声明矩阵，按 `CR-Interface`/`CR-Baseline` 变更 DCS 与 PRD 矩阵并补充契约测试；不得默认放开未声明资源、不得在浏览器侧暴露令牌、不得使用 `*` CORS，也不得以预构建产物版本漂移替代版本锁定。

### 7.6 限制、失败项与留痕

| 编号 | 限制/失败项 | 影响 | 关闭计划 |
|---|---|---|---|
| `SP0C-L01` | 仅使用 npm tarball 内 `official-prebuilt-dist-in-npm-tarball`，未源码重构建 | 生产可重复源码构建尚未验证 | M6 在容器化锁定环境完成源码构建与 SBOM，并登记 `m0-conformance-baseline.md` |
| `SP0C-L02` | 首屏流程仅触发 `4/18` 声明资源；`14` 项未触发 | 不能宣称矩阵全覆盖 | M6 `TC-DWEB-*` 逐项补测；其他 OHIF 视图/交互触发结果回填 |
| `SP0C-L03` | `/thumbnail` 越界（`404`，2 次）且 `SP0C-A01`–`A06` 未定稿 | 越界与参数行为尚未在生产 DICOMwebHost/OHIF 配置固定 | S04 汇总并移交 M6；M6 落地后补回归证据 |
| `SP0C-L04` | mock 为传输层桩、合成为主；验证仅在本机 Chrome Headless + SwiftShader 软件 WebGL 环境 | 不代表真实临床数据/压缩传输/硬件 GPU/其他浏览器表现，不能替代 `TC-DWEB-*` | 生产实现与 M6 使用真实夹具与浏览器矩阵复验 |
| 失败留痕 | S01 首跑/二跑失败（网络停滞、mock CLI 缺陷）及 S02 三次失败（直方图序列化、矩阵归一化、适配生成语法） | 均为 Spike 脚本自身缺陷，已修复并重跑真实 `PASS` | 全部 attempt 日志保留未删除：`t09-s01-static-mock.attempt1-network-stall.log`、`attempt2-mock-cli-bug.log`；`t09-s02-run.attempt1-verify-bug.log`、`attempt2-matrix-bug.log`、`attempt3-adaptation-bug.log` |

> **`CVNA-M0-T10-S03` 确认（2026-12-31）**：`SP0C-A01`–`SP0C-A06` 全部确认为 `M6` 必须落地的适配基线，不修改 PRD §11.3–§11.4 声明矩阵、无需 `CR-Interface`；`A01` 不允许为满足 OHIF 默认配置而放宽未声明 `/thumbnail` 路由，若长期支持必须另走 `CR-Interface`。M6 须补测剩余 14 项声明并在 `TC-DWEB-*` 留证后方可退出相关门禁。

---

## 8. SP0-D 验证范围、TLS/Q-R 与 M7 身份模式矩阵

### 8.1 验证范围与方法

- **隔离边界：** 全部代码与脚本位于 `spikes/sp0-d-qr/`，生产 `src/` 变更 `0` 行、`CloudVNA.sln` 无引用；隔离检查 `11/11`、架构测试 `52/52`；证书、私钥、测试口令与 JWT 密钥仅在本地夹具目录生成且不入库（`.tls-fixtures/` 已 gitignore）。
- **协议与环境：** `.NET SDK` `net10.0` + `fo-dicom 5.2.6`（程序集 `5.2.6.0`）；真实 `SslStream` 双向 TLS（自签 CA、服务器证书、注册/未注册/rogue 客户端证书）；SC SCP 监听 `:11113` 与 Q/R SCP 监听 `:11112` 并行验证；DCMTK `3.6.6` 客户端交叉校验。
- **验证链路：** `S01`（隔离与 TLS 夹具）、`S02`（`C-ECHO`、`C-FIND` Study Root、`C-GET` + `C-STORE` 子操作与负向控制）、`S03`（端口并行、User Identity 7 模式、DCMTK 交叉、桌面客户端环境探测、支持矩阵与模板）；`S04` 汇总并写入本报告。

### 8.2 版本锁定与关键行为发现

| 项目 | 实测锁定值 |
|---|---|
| fo-dicom | `5.2.6`（assembly `5.2.6.0`，informational `5.2.6+fb8beee...`） |
| `DicomUserIdentityType` 枚举 | `Username`、`UsernameAndPasscode`、`Kerberos`、`Saml`、`Jwt`；**无 `Anonymous`**（`anonymousEnumPresent=false`） |
| TLS 实测协商 | `TLS 1.3`（`Tls13`）/ `TLS_AES_256_GCM_SHA384`，双向证书校验通过 |
| DCMTK | `3.6.6`：`echoscu`/`findscu` 支持 `+tls +cf` 并通过；`getscu` 本机构建无 TLS 选项（`Unknown option +tls`，如实记录） |
| 桌面客户端运行环境 | Linux headless，无 Windows 运行时与 wine；`RadiAnt`、`MicroDicom` 未安装、未实测 |

### 8.3 TLS、设备证书绑定与 Q/R 实测结果

- **TLS 握手与负向控制：** 服务端日志 `18` 次 TLS 握手事件 = `15` 次注册客户端可信握手 + `1` 次 rogue 证书拒绝（`rejected-untrusted-client-certificate`）+ `1` 次无客户端证书拒绝（`rejected-missing-client-certificate`）+ `1` 次明文探测握手失败（`handshake-failed`）。
- **主体绑定策略（实测）：** 注册客户端证书 SHA-256 指纹精确匹配 + Calling AE 精确匹配时接受；错误 Calling AE 拒绝 `calling-ae-binding-mismatch`；未登记证书（TLS 通过但未绑定）拒绝 `client-cert-not-bound`，不回退到 AE/IP 白名单；rogue 证书、无证书、明文探测均在 TLS 层或关联层拒绝。
- **Q/R 操作：**
  - `C-ECHO`：正向 `echo-baseline` `Success`（服务端 `c_echo_request=5`），错误口令/无效 JWT/强制 User Identity 缺失等负向场景按策略拒绝；
  - `C-FIND`（Study Root）：`PatientID=SP0D-P001` 返回 `1` 个 Study（`1.2.826.0.1.3680043.10.999.3.1.1`），状态 `Pending`→`Success`；
  - `C-GET`：匹配 `2` 个 CT 实例，`2/2` 个 `C-STORE` 子操作 `Success`，客户端收到 `2` 个实例；
  - 端口并行：SC SCP `:11113` 与 Q/R SCP `:11112` 同时监听并行通过；
  - DCMTK 交叉：`echoscu`/`findscu` 独立客户端退出码 `0`。
- **审计与日志：** 关联审计字段覆盖 `principalId`、`tenantId`、`clientCertFingerprintSha256`、`callingAe`；测试口令/JWT 与密钥不落日志、不入库。

### 8.4 User Identity 兼容性矩阵（7 种协商模式）

| 模式 | fo-dicom 枚举/线协议 | 服务端校验与实测决策 | M7 处置 |
|---|---|---|---|
| 缺失（设备证书模式） | 未携带 UserIdentityNegotiation | `allowDeviceCertOnly=true` 时随设备证书绑定接受；`--require-user-identity` 时拒绝 `user-identity-required` | 实测支持（作为设备证书模式缺省，非 User Identity 认证） |
| `Username` | `DicomUserIdentityType.Username` | 收到 username 字段但策略 `allowedIdentityTypes` 不含，拒绝 `user-identity-type-not-allowed` | 不支持需替代（不得单独作为认证） |
| `UsernameAndPasscode` | `DicomUserIdentityType.UsernameAndPasscode` | 正确凭据接受；错误凭据拒绝 `username-passcode-invalid`；常量时间比较、明文凭据不落日志 | 实测支持（生产需凭据保管/轮换/审计） |
| `Kerberos` | `DicomUserIdentityType.Kerberos` | 线协议可接收字段，Spike 无校验实现，策略拒绝 | 不支持需替代（外部 KDC/网关或禁用） |
| `SAML` | `DicomUserIdentityType.Saml` | 线协议可接收字段，Spike 无断言校验实现，策略拒绝 | 不支持需替代（IdP/断言校验或禁用） |
| `JWT` | `DicomUserIdentityType.Jwt` | 正确 HS256 签名与 `iss/aud/sub/exp/nbf` 接受；篡改签名拒绝 `jwt-signature-invalid`；密钥/令牌不落日志 | 实测支持（生产需非对称/JWKS/密钥轮换与 IdP 集成） |

### 8.5 M7 身份模式矩阵（承自 S03 支持矩阵，S04 汇总）

| 编号 | 身份模式 | 要求 | Spike 实测 | 与 ADR-021 兼容性 | 状态 |
|---|---|---|---|---|---|
| `M7-ID-01` | TLS 设备证书 SHA-256 指纹 + Calling AE 绑定 | **Must（默认底座）** | `PASS`（实测） | 方案 A 默认设备证书主体（`principal_type=Device`），不将设备主体伪造成医生 UserId | `spike-verified` |
| `M7-ID-02` | 设备证书 + User Identity `UsernameAndPasscode` | 可选增强（按客户端实测与策略开关） | 实测支持（正确接受/错误拒绝） | 兼容默认底座上的 User Identity 补充；需策略逐项声明 | `spike-verified-production-hardening-needed` |
| `M7-ID-03` | 设备证书 + User Identity `JWT` | 可选增强（按客户端/IdP 实测与策略开关） | 实测支持（HS256 校验；无效签名拒绝） | 兼容默认底座上的补充；生产需非对称/JWKS/轮换 | `spike-verified-production-hardening-needed` |
| `M7-ID-04` | 设备证书 + User Identity `Username`（仅用户名） | 不得单独作为认证 | 传输可接收；策略拒绝 | 不符合 ADR-004/021 身份要求，不单独启用 | `not-supported-as-sufficient` |
| `M7-ID-05` | 设备证书 + User Identity `Kerberos` | 不支持需替代 | 枚举/线协议可接收；无校验实现，策略拒绝 | 替代方案需在 M7 评估并写入 DCS；不得未实现却声明支持 | `not-supported-needs-alternative` |
| `M7-ID-06` | 设备证书 + User Identity `SAML` | 不支持需替代 | 枚举/线协议可接收；无校验实现，策略拒绝 | 替代方案需在 M7 评估并写入 DCS；不得未实现却声明支持 | `not-supported-needs-alternative` |
| `M7-ID-07` | `Anonymous` / 仅 IP / 仅 Calling AE / 无证书明文 | **禁止默认** | 无 `Anonymous` 枚举；无证书握手拒绝；明文握手失败 | 违反 ADR-004/ADR-021 红线；受限专网例外仅按模板走 CR-Gate + 安全负责人书面批准 | `prohibited-default` |

### 8.6 桌面客户端实测边界与替代路径

- **未实测事实（不得写成支持结论）：** `RadiAnt`、`MicroDicom` 在支持矩阵中均为 `not-measured-environment-unavailable`，`versionMeasured=null`，`tlsVersionCipher`/`clientCertificateValidation`/`userIdentityNegotiation`/`directConnectToDefaultModel` 均为 `unverified`；必须在 `M7/E7` 使用合法授权、确定版本号的 Windows 环境实测回填，在此之前不得宣称支持或不支持。
- **模板化替代路径（支持矩阵已落盘，未预填结论）：**
  - `adr021KnownLimitationRecordTemplate`（`template-not-filled-until-client-measured`）：仅当 M7 实测确认某客户端无法满足默认设备证书直连模型时填写《已知限制》，如实声明不得直连云端 Q/R 默认端口。
  - `restrictedPrivateNetworkExceptionCrGateTemplate`（`template-not-approved`）：仅极端受限场景评估，须满足前置条件、CR-Gate 字段与“安全工程师/安全负责人书面批准”条件（明确批准范围、确认未开放匿名无证书端口、审计可追溯、最小权限与到期撤销、禁止口头批准/代签/写成默认配置）；**默认仍保持设备证书指纹 + Calling AE 校验**。
- **本环境未执行：** 未安装/未运行 Windows 桌面客户端与 wine，未产生任何客户端版本号或 TLS 行为实测数据；相应证据仅记录环境探测结果。

### 8.7 Go/No-Go 与回退路径

- **`SP0-D = Go（带环境限制）`**。`4/4` 子任务完成；TLS 1.3 双向认证、证书指纹 + Calling AE 绑定、C-ECHO/C-FIND/C-GET（含 C-STORE 子操作）、SC/Q-R 端口并行、DCMTK 交叉与 User Identity 7 模式矩阵均实测通过，负向控制完整；桌面客户端实测受环境限制留待 `M7/E7`，未伪造结论。
- **默认身份底座：** 采用 `M7-ID-01`（TLS 客户端设备证书 SHA-256 指纹精确匹配预登记绑定 + Calling AE 精确匹配，`principal_type=Device` 不伪造医生 UserId），对应 ADR-021 方案 A；`UsernameAndPasscode`/`JWT` 仅作为策略开关下的可选增强并需完成生产化加固。
- **不支持与禁止项：** `Username` 不得单独认证；`Kerberos`/`SAML` 当前无校验实现、策略拒绝，M7 需评估替代或明确不支持声明；`Anonymous`/仅 IP/仅 Calling AE/无证书明文禁止作为默认配置；受限专网例外必须走 CR-Gate 与安全负责人书面批准，不得写成默认配置。
- **回退路径：** 若 M7 实测确认某桌面客户端不支持默认设备证书直连，按 `adr021KnownLimitationRecordTemplate` 记录《已知限制》并评估受控安全网关/受限专网路径；不得降级为匿名无证书端口，也不得伪造医生 UserId。
- **ADR 回写边界：** 本节与 §7 记录了 `SP0-C`/`SP0-D` 证据向 `ADR-020`/`ADR-021` 卡片的实证回写（[07](../dev/07_风险登记与ADR关闭计划.md)）；`ADR-020`/`ADR-021` 的 `Accepted` 裁决及 `ADR-011`–`ADR-021` 最终签署已由 `CVNA-M0-T10-S03` 按流程完成（见 §11 与 [t10-s03-sp0-adr-signoff.md](artifacts/m0/t10-s03-sp0-adr-signoff.md)），分项 Spike 报告本身不代签。

### 8.8 限制、失败项与留痕

| 编号 | 限制/未决项 | 影响 | 关闭计划 |
|---|---|---|---|
| `SP0D-L01` | `RadiAnt`/`MicroDicom` 未实测（Linux headless），字段均为 `unverified` | 桌面客户端直连兼容性无实测结论；不得宣称支持或不支持 | `M7/E7` 在合法授权 Windows 环境实测并回填支持矩阵与《已知限制》 |
| `SP0D-L02` | 本机 DCMTK `3.6.6` `getscu` 构建无 TLS 选项 | C-GET over TLS 仅由 fo-dicom 客户端端到端验证 | 如需独立客户端交叉，在具备 TLS 支持的 DCMTK 构建复测并留痕 |
| `SP0D-L03` | User Identity 生产化缺口：`UsernameAndPasscode` 凭据保管/轮换/防重放/审计；`JWT` 仅 HS256；`Kerberos`/`SAML` 无校验实现 | 当前不等于生产身份方案 | M7 前完成非对称/JWKS/轮换/IdP 集成或明确不支持声明；生产凭据受控 |
| `SP0D-L04` | 仅合成 64×64 CT/MR 夹具、单 Study 查询/取回、TLS 1.3 实测；未覆盖大规模并发、传输语法矩阵、存储承诺、PACS 级联、生产 KMS/PKI | 仅验证关键路径，不代表生产容量与全兼容矩阵 | M1/M7 及后续集成与性能测试补齐；TLS 1.2 兼容矩阵按 ADR 基线补测 |
| 失败留痕 | `S03` 正式首跑一次通过（`75/75`），未产生正式首跑失败 attempt；未删除/覆盖任何历史日志 | — | 保留全部 15 份 S03 证据文件与 S04 汇总日志 |

---

## 9. 证据清单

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

### SP0-C

- **S01：** [t09-s01-sp0c-isolation-static-mock.md](artifacts/m0/t09-s01-sp0c-isolation-static-mock.md)、[t09-s01-static-mock.log](artifacts/m0/test-results/t09-s01-static-mock.log)、[t09-s01-mock-requests.jsonl](artifacts/m0/test-results/t09-s01-mock-requests.jsonl)、[t09-s01-isolation-check.log](artifacts/m0/test-results/t09-s01-isolation-check.log)、[t09-s01-architecture-tests.log](artifacts/m0/test-results/t09-s01-architecture-tests.log)、[version.lock.json](../../spikes/sp0-c-ohif/version.lock.json)、失败留痕 [t09-s01-static-mock.attempt1-network-stall.log](artifacts/m0/test-results/t09-s01-static-mock.attempt1-network-stall.log)、[t09-s01-static-mock.attempt2-mock-cli-bug.log](artifacts/m0/test-results/t09-s01-static-mock.attempt2-mock-cli-bug.log)
- **S02：** [t09-s02-sp0c-datasource-request-matrix.md](artifacts/m0/t09-s02-sp0c-datasource-request-matrix.md)、[t09-s02-run.log](artifacts/m0/test-results/t09-s02-run.log)、[t09-s02-request-matrix.json](artifacts/m0/test-results/t09-s02-request-matrix.json)、[t09-s02-render-stats.json](artifacts/m0/test-results/t09-s02-render-stats.json)、[t09-s02-browser-requests.jsonl](artifacts/m0/test-results/t09-s02-browser-requests.jsonl)、[t09-s02-mock-requests.jsonl](artifacts/m0/test-results/t09-s02-mock-requests.jsonl)、[t09-s02-browser-summary.json](artifacts/m0/test-results/t09-s02-browser-summary.json)、[t09-s02-ct-first-screen.png](artifacts/m0/test-results/t09-s02-ct-first-screen.png)、[t09-s02-mr-first-screen.png](artifacts/m0/test-results/t09-s02-mr-first-screen.png)、[t09-s02-isolation-check.log](artifacts/m0/test-results/t09-s02-isolation-check.log)、[t09-s02-architecture-tests.log](artifacts/m0/test-results/t09-s02-architecture-tests.log)、失败留痕 [t09-s02-run.attempt1-verify-bug.log](artifacts/m0/test-results/t09-s02-run.attempt1-verify-bug.log)、[t09-s02-run.attempt2-matrix-bug.log](artifacts/m0/test-results/t09-s02-run.attempt2-matrix-bug.log)、[t09-s02-run.attempt3-adaptation-bug.log](artifacts/m0/test-results/t09-s02-run.attempt3-adaptation-bug.log)
- **S04：** [t09-s04-sp0cd-conclusion-report.md](artifacts/m0/t09-s04-sp0cd-conclusion-report.md)、[t09-s04-summary.log](artifacts/m0/test-results/t09-s04-summary.log)、[t09-s04-isolation-check.log](artifacts/m0/test-results/t09-s04-isolation-check.log)、[t09-s04-architecture-tests.log](artifacts/m0/test-results/t09-s04-architecture-tests.log)

### SP0-D

- **S03：** [t09-s03-sp0d-qr-tls-user-identity.md](artifacts/m0/t09-s03-sp0d-qr-tls-user-identity.md)、[t09-s03-run.log](artifacts/m0/test-results/t09-s03-run.log)、[t09-s03-support-matrix.json](artifacts/m0/test-results/t09-s03-support-matrix.json)、[t09-s03-fixture-manifest.json](artifacts/m0/test-results/t09-s03-fixture-manifest.json)、[t09-s03-qr-server.jsonl](artifacts/m0/test-results/t09-s03-qr-server.jsonl)、[t09-s03-client.jsonl](artifacts/m0/test-results/t09-s03-client.jsonl)、[t09-s03-ui-required-server.jsonl](artifacts/m0/test-results/t09-s03-ui-required-server.jsonl)、[t09-s03-port-parallel.log](artifacts/m0/test-results/t09-s03-port-parallel.log)、[t09-s03-dcmtk-crosscheck.log](artifacts/m0/test-results/t09-s03-dcmtk-crosscheck.log)、[t09-s03-desktop-client-env.log](artifacts/m0/test-results/t09-s03-desktop-client-env.log)、[t09-s03-runtime-probe.log](artifacts/m0/test-results/t09-s03-runtime-probe.log)、[t09-s03-isolation-check.log](artifacts/m0/test-results/t09-s03-isolation-check.log)、[t09-s03-architecture-tests.log](artifacts/m0/test-results/t09-s03-architecture-tests.log)
- **S04：** [t09-s04-sp0cd-conclusion-report.md](artifacts/m0/t09-s04-sp0cd-conclusion-report.md)、[t09-s04-summary.log](artifacts/m0/test-results/t09-s04-summary.log)、[t09-s04-isolation-check.log](artifacts/m0/test-results/t09-s04-isolation-check.log)、[t09-s04-architecture-tests.log](artifacts/m0/test-results/t09-s04-architecture-tests.log)

---

## 10. 签署

| 角色 | 姓名/代号 | 结论 | 日期（UTC） | 范围与意见 |
|---|---|---|---|---|
| 个人开发者（架构/协议/QA/安全按帽权自评） | `Hansen` | `Go`（仅 `SP0-A` 分项） | `2026-12-30` | 6/6 组 PDU 断言通过、18/18 反射断言通过、负向控制与隔离/架构回归通过；未决项 SP0A-L01–L06 已登记，不预填 `SP0`/`X0` 结论与签署 |
| 个人开发者（存储/安全按帽权自评） | `Hansen` | `Go`（仅 `SP0-B` 分项，带环境限制） | `2026-12-30` | MinIO 真实容器 100 MiB/1 GiB 流式、SHA-256、Abort、AAD 篡改/跨对象 5/5 拒绝、条件写 412、版本固定读取、SSE-KMS 通过；AWS 真实桶/KMS 按 `SP0B-L01` 留待 `M1 E1`，未决项 SP0B-L01/L02/L05/L06 已登记，不预填 `SP0`/`X0` 结论与签署 |
| 个人开发者（前端/OHIF 集成按帽权自评） | `Hansen` | `Go`（仅 `SP0-C` 分项，带适配条件） | `2026-12-31` | `@ohif/app@3.14.0` 版本/产物哈希锁定、CT/MR 首屏渲染与窗宽窗位通过、16 条同源请求无令牌泄露；`14` 项声明首屏未触发与 `/thumbnail` 越界如实记录，`SP0C-A01`–`A06` 与 `SP0C-L01`–`L04` 已登记并移交 M6，不预填 `SP0`/`X0` 结论与签署 |
| 个人开发者（协议/安全/桌面客户端兼容按帽权自评） | `Hansen` | `Go`（仅 `SP0-D` 分项，带环境限制） | `2026-12-31` | TLS 1.3 双向认证与设备证书指纹 + Calling AE 绑定、C-ECHO/FIND/GET、端口并行、DCMTK 交叉与 User Identity 7 模式矩阵通过；`RadiAnt`/`MicroDicom` 未实测（`SP0D-L01`）留待 `M7/E7`，未决项 `SP0D-L01`–`L04` 已登记，不预填 `SP0`/`X0` 结论与签署 |

> 个人开发者模式声明：本签署为一人多岗自评，**无第二人独立复核**；外部角色（Gateway 维护者代表、院方代表）不在本报告代签。

---

## 11. `SP0` 总门禁汇总与裁决（`CVNA-M0-T10-S03`，2026-12-31）

### 11.1 总结论

| 子 Spike | 分项结论 | 关键条件/限制 | 证据 |
|---|---|---|---|
| `SP0-A` 标准 SC 核心链路 | **`Pass`（`Go`）** | `SP0A-L01`–`L06` 遗留条件保留；`M4` 全链路实现继续验证 | [t07-s04-sp0a-conclusion-report.md](artifacts/m0/t07-s04-sp0a-conclusion-report.md) |
| `SP0-B` S3 流式与信封加密 | **`Pass`（`Go`，带环境限制）** | `SP0B-L01`：真实 AWS 桶/KMS 未实测，按 `03` 留待 `M1 E1` 硬门禁；不得用 MinIO 冒充 AWS | [t08-s04-sp0b-conclusion-report.md](artifacts/m0/t08-s04-sp0b-conclusion-report.md) |
| `SP0-C` OHIF/DICOMweb 兼容 | **`Pass`（`Go`，带适配条件）** | `SP0C-A01`–`A06` 已于 S03 确认为 M6 必落地；首屏仅触发 4/18 声明，剩余 14 项留待 `M6` 补测；不得宣称矩阵全覆盖（`SP0C-L01`–`L04`） | [t09-s04-sp0cd-conclusion-report.md](artifacts/m0/t09-s04-sp0cd-conclusion-report.md) |
| `SP0-D` Q/R TLS 与客户端身份 | **`Pass`（`Go`，带环境限制）** | `SP0D-L01`：RadiAnt/MicroDicom 未实测 `unverified`，留待 `M7/E7`；不得虚构支持结论 | [t09-s04-sp0cd-conclusion-report.md](artifacts/m0/t09-s04-sp0cd-conclusion-report.md) |

- **最终结论：`SP0 = Pass（带条件）`**，评审日期 `2026-12-31` UTC，评审任务 `CVNA-M0-T10-S03`。
- **判定依据（`03` 规则）**：`SP0-A` 为 `Pass`（标准 SC 核心链路通过 6/6 断言）；`SP0-B`/`SP0-C`/`SP0-D` 各自形成明确结论（`Pass`/`Go`），未对任何 Must/Should 局部假设作出需 `CR-ADR`/`CR-Scope` 的替代决策：
  - `SP0-B` 真实 AWS 未测属 `03` 明文允许的环境限制（`M1 E1` 硬门禁前补齐），MinIO 实测不带替 AWS；
  - `SP0-C` 的 `/thumbnail` 越界与参数适配为 M6 实现约束，不改变 PRD §11.3–§11.4 声明矩阵，`A01`–`A06` 已由 S03 确认；
  - `SP0-D` 桌面 GUI 客户端不可测属环境限制，按 `03`/ADR-021 保留 `unverified` 并给限制模板，`M7/E7` 补测。
- **边界声明**：`SP0 = Pass` 仅关闭 M0 技术 Spike 门禁，**不豁免** `M1 E1` 的 AWS 真实桶/KMS 复测、`M6` 的 A01–A06 与剩余 14 项声明核验、`M7/E7` 的 RadiAnt/MicroDicom 补测；`SP0-B` 分项报告的环境限制自证边界仍保留，总门禁结论仅以本 §11 汇总裁决为准。`X0` 仍须按 `03` 完成其余材料后另行评审（未预填）。

### 11.2 SP0 总门禁签署

| 角色 | 姓名/代号 | 结论 | 日期（UTC） | 签署意见与范围 |
|---|---|---|---|---|
| `R01` 技术负责人 / 总体架构师（主签） | `Hansen` | `Pass（带条件）` | `2026-12-31` | 四项子 Spike 结论齐备、SP0-A Pass；确认 `SP0C-A01`–`A06` 与全部遗留条件移交后续硬门禁；`ADR-011`–`021` 全部 `Accepted`（详见 [t10-s03-sp0-adr-signoff.md](artifacts/m0/t10-s03-sp0-adr-signoff.md)） |
| `R08` 安全工程师 / 安全负责人 | `Hansen` | `Pass（带条件）` | `2026-12-31` | 未触碰 §4.4 红线；ADR-011/012/014/016/019/020/021 安全约束接受；R27 外部确认不代签 |
| `R22` 测试 / QA 负责人 | `Hansen` | `Pass（带条件）` | `2026-12-31` | 证据链完整、`TC-OPS-001` 5/5、合成样本、架构测试与负向控制可复核；保留未实测项不宣称通过 |
| `R20` 运维 / SRE 负责人 | `Hansen` | `Pass（带条件）` | `2026-12-31` | Compose 一键环境与端口/依赖自检通过；`G-SC-SITE` 与生产网络/证书留待 M6/M9 持续核验 |
| `R11` DICOM/SC 负责人 | `Hansen` | `Pass（带条件）` | `2026-12-31` | SP0-A 断言与反向 Role Selection 通过；`M4` 全链路 SC 与 `G-SC-SITE` 待落地 |
| `R04` 存储后端负责人 | `Hansen` | `Pass（带条件）` | `2026-12-31` | MinIO 流式/信封/条件写实测通过；真实 AWS 桶/KMS 留待 `M1 E1`（`SP0B-L01`） |
| `R15` DICOMweb/Viewer 负责人 | `Hansen` | `Pass（带条件）` | `2026-12-31` | 接受 `SP0C-A01`–`A06` 为 M6 必落地项与剩余 14 项补测；版本锁定证据已归档，S04 冻结基线 |
| `R17` DICOM/SCP 负责人（Q/R） | `Hansen` | `Pass（带条件）` | `2026-12-31` | SP0-D TLS/Calling AE/User Identity 矩阵通过；RadiAnt/MicroDicom 留待 `M7/E7`（`SP0D-L01`） |
| `R25` 产品经理（PO）/ 业务验收负责人 | `Hansen` | `Pass（带条件）` | `2026-12-31` | 确认本期范围不包含跨院共享/越界路由默认放开；遗留条件与限制对外口径诚实 |

> **不代签声明**：上述内部角色姓名与签名均由个人开发者 `Hansen` 按角色帽权本人电子签署（无第二人独立复核）；外部角色 `R27`（Gateway 仓维护者代表）与 `R28`（院方代表）**未在本次 SP0 或 ADR 签署中代签**。`ADR-018` 的外部消费侧确认保留为 `T10S03-L01`。

### 11.3 ADR-011～021 裁决摘要

- 11/11 项全部由 `Proposed` 裁决为 `Accepted`（采纳 PRD 默认方案，无核心结论偏离、无红线“不采纳”项，无需 `CR-ADR`）；逐项签署、独立决策记录路径与 SHA-256、证据链接与条件见 [t10-s03-sp0-adr-signoff.md](artifacts/m0/t10-s03-sp0-adr-signoff.md)、[07 §4.6](../dev/07_风险登记与ADR关闭计划.md) 与 `docs/decisions/ADR-011`～`ADR-021`。
- `SP0` 遗留条件与 ADR 签署限制（`T10S03-L01`–`L05`）保留，不预填 `X0`。

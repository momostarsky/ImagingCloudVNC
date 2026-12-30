# CVNA-M0-T07-S03 — 反向新关联 Role Selection `(0,1)` / N-EVENT-REPORT / TLS 指纹 PoC 证据

| 字段 | 值 |
|---|---|
| 证据编号 | `CVNA-M0-T07-S03` |
| 所属主任务 | `CVNA-M0-T07`（SP0-A fo-dicom SC 与反向 Association/TLS PoC；本子任务 3/4，父任务按 AND roll-up 保持 `进行中`/`0%`） |
| 架构基线 | `CVNA-ARCH-1.2.1` |
| 前置依赖 | `CVNA-M0-T07-S02`（`Done`）；仅在隔离 spike `spikes/sp0-a-sc/` 内扩展，不进入 `src/` 或主解决方案 |
| 执行日期 | `2026-12-30`（UTC） |
| 执行基态 | `main` = `22a97af43203b82da9e23315ca309730530eb51b`（PR `#3` squash 合并提交，分支保护生效） |
| 个人开发者签署 | `Hansen`（个人开发者模式，按角色自评并留存真实命令日志） |

## 1. 验收判据与结论

| 验收判据（`docs/dev/08` `CVNA-M0-T07-S03`；SC 设计 §2.2/§3.3/§5.4/§6.1） | 实际结果 | 证据 |
|---|---|---|
| 反向新关联：Cloud VNA 作为 TCP 连接发起方（Requestor），RQ 携带 `Calling AE = CVNA_SC_SCP`、`Called AE = GW_CALLBACK` 与 Role Selection `(SCU-role=0, SCP-role=1)` | `PASS`：线级 `A-ASSOCIATE-RQ` 独立解析得到 Calling/Called AE 精确匹配，Role Selection 子项 `1.2.840.10008.1.20.1` 为 `scu_role=0, scp_role=1`；Presentation Context 同时提议 Explicit/Implicit VR LE | `t07-s03-wire-poc.log`（`ASSOC_RQ case=reverse-tls-*`、`rq-role-selection-(0,1)`） |
| AC 必须为 `(0,1)`（`SCP-role=1` 且 `SCU-role=0`）才发送 N-EVENT-REPORT；AC `(0,1)` 时发送正确并收到 `0x0000` | `PASS`：`reverse-tls-positive`（EventType 1）与 `reverse-tls-event2`（EventType 2）均在客户端检查 AC `actual=(scu=0,scp=1)` 后发送 1 次 N-EVENT-REPORT；线级 RQ 命令 `0x0100`、`Command Data Set Type=0x0102`、Affected SOP Class `1.2.840.10008.1.20.1`、Affected SOP Instance `1.2.840.10008.1.20.1.1`、Event Type ID `1/2`，无 `0003/1001`；RSP 为 `0x8100`、`Message ID Being Responded To` 回显、`0x0101`、Status `0x0000`、Affected `0002/1000` 匹配、无 dataset | `t07-s03-wire-poc.log`（`TLS_LOG`、`ASSOC_AC`、`NEVENT_RQ`、`NEVENT_RSP`、`NEVENT_DATASET`、`NEVENT_RESPONSE_VALIDATED`、`NEVENT_REPORT_SENT`） |
| 对端回的 AC 为 `(0,0)` 时发出 0 帧 N-EVENT-REPORT | `PASS`：Gateway 负向模拟（仅 PoC 反射强制 AC 位）返回 AC `(scu=0,scp=0)`；Cloud VNA 客户端检测后**不发送任何请求**并正常释放关联；线级录制中 c2s 仅 `A-ASSOCIATE-RQ(0x01)` + `A-RELEASE-RQ(0x05)`，s2c 仅 `A-ASSOCIATE-AC(0x02)` + `A-RELEASE-RP(0x06)`，双向 `P-DATA-TF` 数量均为 0，服务端未触发 `GATEWAY_NEVENT_RQ` | `t07-s03-wire-poc.log`（`ASSOC_AC case=reverse-ac-role-00`、`ROLE_GATE_WIRE`、`c2s-zero-pdata-frames`、`server-zero-nevent-rq`） |
| 额外严格门禁：AC `(1,0)`（非 `(0,1)`）同样 0 帧 N-EVENT-REPORT | `PASS`：AC `(scu=1,scp=0)` 时客户端 `ROLE_SELECTION_AC ... result=FAIL` 后 `ROLE_GATE_BLOCKED ... neventReportSent=0 release=clean result=PASS`；线级双向 0 条 `P-DATA-TF`，服务端 0 条 `N-EVENT-REPORT` | `t07-s03-wire-poc.log`（`case=reverse-ac-role-10`、`ROLE_GATE_WIRE`） |
| DICOM TLS 双向认证与证书指纹读取（SHA-256） | `PASS`：客户端/服务端使用 S01 夹具执行 mTLS，实测协商 `Tls13` / `TLS_AES_256_GCM_SHA384`；双方从 `fixture-manifest.json` 读取期望 SHA-256 并与对端证书 `RawData` 的 SHA-256 精确比对：服务端记录 `clientFingerprint=1966ffa5...e177 fingerprintMatch=True`，客户端记录 `serverFingerprint=a8eb7427...f70a fingerprintMatch=True`，链校验（自建 `X509Chain` + 夹具 CA）与名称校验均 `True`；指纹失配负向场景中客户端 `TLS_INITIATE_FAILED ... fingerprintMatch=False failureReason=fingerprint-mismatch`，未建立 DIMSE 关联、0 帧 N-EVENT、0 字节明文 DIMSE 录制 | `t07-s03-wire-poc.log`（`TLS_LOG`、`TLS_PIN_REJECTED`、`zero-dimse-bytes-captured`、`server-no-association-rq`） |

**结论：`CVNA-M0-T07-S03` = `Done` / `100%`（C1-C4 = `1/1/1/1`）。** 本子任务仅完成 SP0-A 反向新关联、Role Selection AC 门禁、N-EVENT-REPORT EventType 1/2 最小样本、RSP 校验与 TLS 指纹读取/失配拒连的线级验证；**不声明** S04（SP0-A 综合结论/6 组 PDU 断言汇总/Go-No-Go）结果，不改变 `E0 = Pass`，`X0` 保持 `未启动`。

## 2. 变更边界与规模

- 生产业务源码 `src/`：**0 行新增/修改**；未新增或修改业务功能实现。
- 非生成代码/脚本文件：**4 个**（修改 `spikes/sp0-a-sc/Program.cs`；新增 `spikes/sp0-a-sc/ReversePoc.cs`、`spikes/sp0-a-sc/scripts/sp03_wire_tool.py`、`spikes/sp0-a-sc/scripts/run-sp03-poc.sh`），满足 `≤12` 非生成文件限制；`Program.cs` 512 行、`ReversePoc.cs` 1024 行、`sp03_wire_tool.py` 717 行、`run-sp03-poc.sh` 138 行，均为隔离 spike/测试工具。
- 未新增 NuGet 依赖：沿用 S01 的 `fo-dicom 5.2.6` 中央版本与 `packages.lock.json`（13 个包），`dotnet restore --locked-mode` 通过。
- 新增日志 3 个（真实命令输出）与证据文档 1 个；`src/`、`tests/`、`scripts/ci/` 均未修改。S03 仅在本机回环上使用 S01 生成的 TLS 夹具采集录制后的**明文 DIMSE PDU**（自定义 `ITlsAcceptor`/`ITlsInitiator` 包裹 `SslStream` 并记录明文）；不据此宣称任何生产 TLS/DimseHost 行为。

## 3. 产物清单与 SHA-256

| 产物 | 类型 | SHA-256 |
|---|---|---|
| `spikes/sp0-a-sc/Program.cs` | 源码 | `199c1c95759db8245a80ce517045ba3362c603b5417cd82620e6d8e9140dcb7d` |
| `spikes/sp0-a-sc/ReversePoc.cs` | 源码 | `5f4da6c79dbf6643b23e1dfdb801cc007e9695d09fae7751980102dbb0190021` |
| `spikes/sp0-a-sc/scripts/sp03_wire_tool.py` | 测试工具 | `af0aea7ad4c3adf7f042629d083e79b40cfcfd00d841b5a0e950533da087a492` |
| `spikes/sp0-a-sc/scripts/run-sp03-poc.sh` | 脚本 | `225caf983bb68153cd9cac220de567b9d37b37a59223a60614bc5d510b246d43` |
| `docs/verification/artifacts/m0/test-results/t07-s03-wire-poc.log` | 日志 | `788f37808c60d42187810ed6a9bf119ec416e6748c09c7ecbed4701ded40868f` |
| `docs/verification/artifacts/m0/test-results/t07-s03-isolation-check.log` | 日志 | `c0884ade11456c371b01254aeb0004e0e8b36151f25f6f77325c2868dee2a112` |
| `docs/verification/artifacts/m0/test-results/t07-s03-architecture-tests.log` | 日志 | `0d6bb9fed11ef66606f7b76b74c752f9bfa1824dbe3ea86953e2afcf79021461` |

## 4. 实现要点（SP0-A 反向 PoC）

1. **反向 Gateway TLS SCP（模拟回调方）**：`Sp0AGatewayScp : DicomService, IDicomServiceProvider, IDicomNServiceProvider`，`DicomServerFactory.Create<Sp0AGatewayScp>("127.0.0.1", port, new RecordingTlsAcceptor(...), ...)`。接收关联时校验 `CallingAE == CVNA_SC_SCP`、`CalledAE == GW_CALLBACK`、RQ Role (`UserRole=false, ProviderRole=true`)，接受 SC Presentation Context 的 Explicit/Implicit VR LE；支持 PoC 测试参数 `--ac-role ok|00|10`（通过反射写入 `DicomPresentationContext.UserRole/ProviderRole` 的内部 setter 模拟错误 AC，仅用于负向场景，不进入生产实现），并在线级证明 `SendAssociationAcceptAsync` 按强制后的位输出 AC Role Selection。
2. **反向 Cloud VNA 客户端（Requestor）**：通过 fo-dicom **Advanced 客户端 API**（`IAdvancedDicomClientConnectionFactory.OpenConnectionAsync` → `OpenAssociationAsync` → `ReleaseAsync` / `SendRequestAsync`）实现，而非高层 `DicomClient`。关键原因：高层 `DicomClient` 在排队请求后才会触发关联，无法提供“AC 角色非 `(0,1)` 时绝对不发任何请求”的强保证；`OpenAssociationAsync` 返回后先检查 `association.Association.PresentationContexts` 的 AC Role 位，只有 `UserRole == false && ProviderRole == true` 才构造并发送 `DicomNEventReportRequest`，否则仅 `ReleaseAsync` 并记录 `ROLE_GATE_BLOCKED ... neventReportSent=0`。这为后续生产反向通道实现提供了可行的 fo-dicom 接入路径（或明确绕过/封装部分 fo-dicom 状态机）。
3. **TLS 指纹读取与双向认证**：自定义 `RecordingTlsAcceptor : ITlsAcceptor` 与 `DiagnosticTlsInitiator : ITlsInitiator`，内部使用 `SslStream` 手工握手；从 `.tls-fixtures/fixture-manifest.json` 读取 CA/Server/Client 证书 SHA-256，握手回调中计算对端 `X509Certificate.GetRawCertData()` 的 SHA-256 并比对，使用 `X509Chain`（`CustomRootTrust` + 夹具 CA、EKU `serverAuth`/`clientAuth`、Revocation `NoCheck`）验证链，并检查 SAN 名称匹配；控制台打印 `TLS_ACCEPT`/`TLS_INITIATE`（真实协议/套件/对端指纹/匹配结果）或失败日志。服务端 `RecordingStream` 透明记录 `SslStream` 解密后的双向明文 PDU (`c2s.bin`/`s2c.bin`) 供独立分析器断言；指纹失配场景由客户端故意用 CA 的 SHA-256 作为期望服务器指纹，触发 `fingerprint-mismatch` 并拒绝握手。
4. **N-EVENT-REPORT 数据集与响应**：
   - EventType 1：数据集仅含 `Transaction UID (0008,1195)` 与 `Referenced SOP Sequence (0008,1199)` 两项（每项 `(0008,1150)/(0008,1155)`），不含 `Failed SOP Sequence (0008,1198)`。
   - EventType 2：`Referenced SOP Sequence` 1 项（成功实例）与 `Failed SOP Sequence` 1 项（失败实例，含 `Failure Reason (0008,1197) US = 0x0112`），两序列不相交、并集等于请求全集（`.2.1`、`.2.2`）。
   - V1.0 省略 `Type 3` 定位属性：线级断言顶层/序列项均无 `(0008,0054)`、`(0088,0130)`、`(0088,0140)`。
   - Gateway 解析请求并校验结构（EventType 1/2 序列约束、UNION/互斥、必填属性、非已知失败原因原样记录而不拒绝），成功返回 `DicomNEventReportResponse(request, DicomStatus.Success)`；客户端校验 RSP `Command Field 0x8100`、`Message ID Being Responded To == 请求 MessageID`、`Command Data Set Type 0x0101`、无 dataset、Status `0x0000`、可选 Affected 类/实例匹配、EventType 回显匹配后才标记成功。
5. **独立线级分析器**：`sp03_wire_tool.py` 独立解析 Association RQ/AC（含 Role Selection 子项）、Implicit VR LE Command Set、Explicit VR 数据集与递归 sequence/item，逐场景断言并打印十六进制 PDU；同时校验服务端/客户端日志中的 TLS 指纹与 manifest 精确一致。负向控制：把 `reverse-tls-positive` 的 AC Role Selection 中 `SCP-role` 字节 `1→0`（`(0,1)→(0,0)`）后重跑，分析器退出码 1 且命中 `ASSERT case=reverse-tls-positive ac-role-selection-(0,1)=FAIL`。

### fo-dicom 5.2.6 实测发现（供 S04 综合与生产实现参考）

- **`FellowOakDicom.Setup` 为 internal**：隔离 spike 在 `DicomSetupBuilder.RegisterServices` 回调中捕获 `IServiceCollection` 并 `BuildServiceProvider()`，以获取 `IAdvancedDicomClientConnectionFactory`（沿 `AddFellowOakDicom()` 注册）。生产代码应通过正式 DI 注入而非该技巧。
- **高层 `DicomClient` 不满足“先看 AC 后决定是否发请求”**：请求需先加入队列才能驱动连接，无法在 AC 非 `(0,1)` 时强保证 0 帧；Advanced API（`OpenConnectionAsync`/`OpenAssociationAsync`/`SendRequestAsync`）可行地实现严格门禁。
- **`DicomNEventReportRequest` 默认 `Command Data Set Type (0000,0800)=0x0202`**（与 S02 的 N-ACTION 同类库行为），非设计要求的 `0x0102`；S03 在发送前显式 `request.Command.AddOrUpdate(DicomTag.CommandDataSetType, (ushort)0x0102)`，线级分析器确认线上为 `0x0102`。Gateway 侧 fo-dicom 反序列化后的请求对象日志显示 `libraryParsedCommandDataSetType=0x0202`（接收侧对象默认值），线级报文仍独立断言为 `0x0102`。
- **`DicomPresentationContext.UserRole/ProviderRole` 的 setter 为 internal**：反射设置后 `SendAssociationAcceptAsync` 会按强制值在线级 AC 输出 `(0,0)` / `(1,0)`，足以构造 AC 角色负向测试；但生产实现不得依赖该反射。
- **`DicomNEventReportRequest`/`DicomNEventReportResponse` 命令集字段符合项目 SC 设计**：RQ 使用 Affected `0002/1000`（非 Requested），EventTypeID `(0000,1002)` 位于命令集；RSP 默认 `0x8100`、`0120` 回显、`0800=0x0101`、回显 Affected `0002/1000` 与 `1002`，无 dataset、无 `0003/1001`。
- **TLS 1.3 握手特性**：当客户端因证书指纹 pin 失配而拒绝时，TLS 1.3 服务端可能已先完成自身握手并记录 `TLS_ACCEPT`（服务端对客户端证书校验通过），客户端则记录 `TLS_INITIATE_FAILED`；双方均未进入 DIMSE，线级录制为 0 字节。该现象已记录供生产 TLS 失败告警设计参考。

## 5. 真实验证记录

### 5.1 场景矩阵（5/5 通过）

| 场景 | 构造 | 预期 | 实测结果 | 线级关键证据 |
|---|---|---|---|---|
| `reverse-tls-positive` | mTLS；RQ Role `(0,1)`；Gateway AC `(0,1)`；客户端发送 EventType 1（2 个成功实例） | `0x0000` 且发送 1 帧 N-EVENT-REPORT | `PASS`，客户端退出码 0 | RQ/AC Role 均 `(0,1)`；`NEVENT_RQ` `0x0100`/`0800=0x0102`/EventType `1`；数据集 `(0008,1195)`+`(0008,1199)`；RSP `0x8100`/`0120=1`/`0101`/`0x0000`/无 dataset；双方 TLS 指纹匹配 |
| `reverse-tls-event2` | mTLS；AC `(0,1)`；客户端发送 EventType 2（1 成功 `.2.1` + 1 失败 `.2.2`，Failure Reason `0x0112`） | `0x0000` 且两序列互斥并集完整 | `PASS`，客户端退出码 0 | `NEVENT_RQ` EventType `2`；数据集顶层 `[(0008,1195),(0008,1198),(0008,1199)]`；`failed=[...|...|0x0112]`；`referencedItemTagsOk=True`/`failedItemTagsOk=True`；RSP `0x8100`/`0x0000` |
| `reverse-ac-role-00` | Gateway 强制 AC `(0,0)`；客户端期望被门禁拦截 | 0 帧 N-EVENT，干净释放 | `PASS`，客户端退出码 0 | AC `(0,0)`；`ROLE_SELECTION_AC ... result=FAIL` + `ROLE_GATE_BLOCKED ... neventReportSent=0 release=clean result=PASS`；`ROLE_GATE_WIRE c2sPdataPdus=0 s2cPdataPdus=0`；服务端 0 条 `GATEWAY_NEVENT_RQ` |
| `reverse-ac-role-10` | Gateway 强制 AC `(1,0)`；客户端期望被门禁拦截 | 0 帧 N-EVENT，干净释放 | `PASS`，客户端退出码 0 | AC `(1,0)`；`ROLE_GATE_WIRE c2sPdataPdus=0 s2cPdataPdus=0`；`c2s=[0x1,0x5]`、`s2c=[0x2,0x6]`；服务端 0 条 `GATEWAY_NEVENT_RQ` |
| `reverse-tls-fingerprint-mismatch` | 客户端将期望服务器指纹改为 CA SHA-256（失配） | 客户端拒绝 TLS，0 帧 N-EVENT | `PASS`，客户端退出码 0 | `TLS_INITIATE_FAILED ... fingerprintMatch=False failureReason=fingerprint-mismatch`；`TLS_PIN_REJECTED`；`zero-dimse-bytes-captured`；`NEVENT_REPORT_SENT ... count=0`；服务端无 `GATEWAY_ASSOC_RQ`/`GATEWAY_NEVENT_RQ` |

### 5.2 真实日志摘录（`t07-s03-wire-poc.log`）

```text
SP03_POC_BEGIN spike=sp0-a-sc scenarios=5
SP03_SCENARIO_BEGIN name=reverse-tls-positive acRoleMode=ok clientCase=positive port=40611
[GW] GATEWAY_ASSOC_RQ callingAE=CVNA_SC_SCP calledAE=GW_CALLBACK ... rqRole=(scu=0,scp=1) expectedRqRole=(scu=0,scp=1) roleMatch=True
[GW] GATEWAY_AC_ROLE mode=ok acRole=(scu=0,scp=1)
[GW] GATEWAY_ASSOC_DECISION=accept mode=ok acRole=(scu=0,scp=1)
[CLIENT] REVERSE_ASSOC_REQUEST callingAE=CVNA_SC_SCP calledAE=GW_CALLBACK abstract=1.2.840.10008.1.20.1 rqRole=(scu=0,scp=1)
[CLIENT] ROLE_SELECTION_AC expected=(scu=0,scp=1) actual=(scu=0,scp=1) acceptedTransferSyntax=1.2.840.10008.1.2.1 result=PASS
[GW] GATEWAY_NEVENT_VALIDATION status=0x0000 detail=transactionUid=1.2.826.0.1.3680043.10.9999.1.1 eventTypeId=1 referencedCount=2 failedCount=0 failureReasons=[] disjoint=True instanceSet=[1.2.826.0.1.3680043.10.9999.2.1,1.2.826.0.1.3680043.10.9999.2.2] referencedSequencePresent=True
[CLIENT] NEVENT_RESPONSE_VALIDATED commandField=0x8100 messageIdRespondedTo=1 expectedMessageId=1 commandDataSetType=0x0101 status=0x0000 affectedSOPClass=1.2.840.10008.1.20.1 affectedSOPInstance=1.2.840.10008.1.20.1.1 result=PASS
[CLIENT] NEVENT_REPORT_SENT eventTypeId=1 count=1 responseStatus=0x0000 result=PASS
SP03_SCENARIO_BEGIN name=reverse-tls-event2 acRoleMode=ok clientCase=event2 port=47041
[GW] GATEWAY_NEVENT_VALIDATION status=0x0000 detail=transactionUid=1.2.826.0.1.3680043.10.9999.1.1 eventTypeId=2 referencedCount=1 failedCount=1 failureReasons=[0x0112] disjoint=True instanceSet=[1.2.826.0.1.3680043.10.9999.2.1,1.2.826.0.1.3680043.10.9999.2.2] referencedSequencePresent=True
[CLIENT] NEVENT_RESPONSE_VALIDATED commandField=0x8100 messageIdRespondedTo=1 expectedMessageId=1 commandDataSetType=0x0101 status=0x0000 ...
SP03_SCENARIO_BEGIN name=reverse-ac-role-00 acRoleMode=00 clientCase=expect-role-00 port=49211
[GW] GATEWAY_AC_ROLE mode=00 acRole=(scu=0,scp=0)
[CLIENT] ROLE_SELECTION_AC expected=(scu=0,scp=1) actual=(scu=0,scp=0) acceptedTransferSyntax=1.2.840.10008.1.2.1 result=FAIL
[CLIENT] ROLE_GATE_BLOCKED reason=ac-role-selection-not-(0,1) neventReportSent=0 release=clean result=PASS
SP03_SCENARIO_BEGIN name=reverse-ac-role-10 acRoleMode=10 clientCase=expect-role-10 port=50223
[GW] GATEWAY_AC_ROLE mode=10 acRole=(scu=1,scp=0)
[CLIENT] ROLE_SELECTION_AC expected=(scu=0,scp=1) actual=(scu=1,scp=0) acceptedTransferSyntax=1.2.840.10008.1.2.1 result=FAIL
[CLIENT] ROLE_GATE_BLOCKED reason=ac-role-selection-not-(0,1) neventReportSent=0 release=clean result=PASS
SP03_SCENARIO_BEGIN name=reverse-tls-fingerprint-mismatch acRoleMode=ok clientCase=fingerprint-mismatch port=58609
[CLIENT] TLS_PIN_REJECTED case=fingerprint-mismatch peerFingerprint=a8eb7427...f70a expectedServerSha256=1aafe73b...627e failureReason=fingerprint-mismatch error=AuthenticationException:...
[CLIENT] NEVENT_REPORT_SENT eventTypeId=1 count=0 reason=tls-fingerprint-mismatch
ASSOC_RQ case=reverse-tls-positive calling=CVNA_SC_SCP called=GW_CALLBACK ... roleSelection=[{'sop_class': '1.2.840.10008.1.20.1', 'scu_role': 0, 'scp_role': 1}] extendedNegotiations=[]
ASSOC_AC case=reverse-tls-positive ... roleSelection=[{'sop_class': '1.2.840.10008.1.20.1', 'scu_role': 0, 'scp_role': 1}] extendedNegotiations=[]
TLS_LOG case=reverse-tls-positive direction=TLS_ACCEPT tls=Tls13 cipher=TLS_AES_256_GCM_SHA384 clientFingerprint=1966ffa5...e177 fingerprintMatch=True chainValid=True nameValid=True
TLS_LOG case=reverse-tls-positive direction=TLS_INITIATE tls=Tls13 cipher=TLS_AES_256_GCM_SHA384 serverFingerprint=a8eb7427...f70a fingerprintMatch=True chainValid=True nameValid=True
NEVENT_RQ case=reverse-tls-positive commandField=0x0100 messageId=1 commandDataSetType=0x0102 affectedSOPClass=1.2.840.10008.1.20.1 affectedSOPInstance=1.2.840.10008.1.20.1.1 eventTypeId=1 forbiddenRequestTags=[] commandTags=[(0000,0000),(0000,0002),(0000,0100),(0000,0110),(0000,0800),(0000,1000),(0000,1002)]
NEVENT_RSP case=reverse-tls-positive commandField=0x8100 messageIdRespondedTo=1 commandDataSetType=0x0101 status=0x0000 affectedSOPClass=1.2.840.10008.1.20.1 affectedSOPInstance=1.2.840.10008.1.20.1.1 eventTypeId=1 forbiddenRequestTags=[] datasetPdvs=0 commandTags=[(0000,0000),(0000,0002),(0000,0100),(0000,0120),(0000,0800),(0000,0900),(0000,1000),(0000,1002)]
NEVENT_DATASET case=reverse-tls-positive topLevelTags=[(0008,1195),(0008,1199)] transactionUID=1.2.826.0.1.3680043.10.9999.1.1 referenced=[1.2.840.10008.5.1.4.1.1.2|1.2.826.0.1.3680043.10.9999.2.1,1.2.840.10008.5.1.4.1.1.2|1.2.826.0.1.3680043.10.9999.2.2] failed=[] referencedItemTagsOk=True failedItemTagsOk=True
NEVENT_RQ case=reverse-tls-event2 commandField=0x0100 messageId=1 commandDataSetType=0x0102 affectedSOPClass=1.2.840.10008.1.20.1 affectedSOPInstance=1.2.840.10008.1.20.1.1 eventTypeId=2 forbiddenRequestTags=[] ...
NEVENT_DATASET case=reverse-tls-event2 topLevelTags=[(0008,1195),(0008,1198),(0008,1199)] transactionUID=1.2.826.0.1.3680043.10.9999.1.1 referenced=[1.2.840.10008.5.1.4.1.1.2|1.2.826.0.1.3680043.10.9999.2.1] failed=[1.2.840.10008.5.1.4.1.1.2|1.2.826.0.1.3680043.10.9999.2.2|0x0112] referencedItemTagsOk=True failedItemTagsOk=True
ROLE_GATE_WIRE case=reverse-ac-role-00 acRole=(0,0) c2sPdataPdus=0 c2sCommandPdvs=0 c2sDatasetPdvs=0 s2cPdataPdus=0
ROLE_GATE_WIRE case=reverse-ac-role-10 acRole=(1,0) c2sPdataPdus=0 c2sCommandPdvs=0 c2sDatasetPdvs=0 s2cPdataPdus=0
TLS_LOG case=reverse-tls-fingerprint-mismatch direction=TLS_INITIATE_FAILED serverFingerprint=a8eb7427...f70a expectedServerSha256=1aafe73b...627e fingerprintMatch=False chainValid=True nameValid=True failureReason=fingerprint-mismatch
WIRE_ANALYSIS=PASS cases=5
SP03_NEGATIVE_CONTROL mutation=ac-role-scp-1-to-0 analyzerExit=1 expectedExit=nonzero result=PASS
ASSERT case=reverse-tls-positive ac-role-selection-(0,1)=FAIL
WIRE_CASE=reverse-tls-positive result=FAIL failures=['ac-role-selection-(0,1)']
SP03_POC=PASS cases=5
```

说明：`reverse-ac-role-00/10` 中客户端 `ROLE_SELECTION_AC ... result=FAIL` 是门禁对非法 AC 的**预期检测结果**，随后 `ROLE_GATE_BLOCKED ... result=PASS` 与 `CLIENT_CASE=... result=PASS` 表示“成功拦截且 0 帧发送”；并非场景失败。完整 PDU 十六进制与全部断言见 `t07-s03-wire-poc.log`（`WIRE_HEX`/`ASSERT`/`WIRE_CASE`）。

### 5.3 隔离与回归

| 检查 | 命令 | 结果 | 日志 |
|---|---|---|---|
| 隔离边界 + 锁定依赖 | `./spikes/sp0-a-sc/scripts/verify-isolation.sh` | `SP0A_ISOLATION=PASS`、`SP0A_DEPENDENCY=PASS`、`SP0A_LOCKED_RESTORE=PASS`，退出码 `0` | `t07-s03-isolation-check.log` |
| S01/S02 无参 banner 兼容 | `dotnet spikes/sp0-a-sc/bin/Debug/net10.0/CloudVNA.Spike.Sp0A.dll` | 输出 `spike=sp0-a-sc`、`fo-dicom-assembly-version=5.2.6.0`、`dicom-dataset-type=FellowOakDicom.DicomDataset`，退出码 `0` | `t07-s03-isolation-check.log` |
| 架构测试回归 | `dotnet test tests/architecture/CloudVNA.ArchitectureTests/CloudVNA.ArchitectureTests.csproj --no-restore --nologo --verbosity minimal` | `Failed: 0, Passed: 50, Total: 50` | `t07-s03-architecture-tests.log` |
| 分析器负向控制 | 将 `reverse-tls-positive` 抓包 AC Role Selection `SCP-role` 字节 `1→0` 后重跑断言 | `analyzerExit=1` 且命中 `ac-role-selection-(0,1)=FAIL`，`SP03_NEGATIVE_CONTROL ... result=PASS` | `t07-s03-wire-poc.log` |

## 6. 复现命令

```bash
cd /home/dhz/proj/ImagingCloudVNC

# 1) 反向关联/TLS 指纹/N-EVENT-REPORT 全场景 + 线级分析（含负向控制；自动复用或生成 .tls-fixtures）
./spikes/sp0-a-sc/scripts/run-sp03-poc.sh

# 2) 隔离边界与锁定依赖 + 无参 banner
./spikes/sp0-a-sc/scripts/verify-isolation.sh

# 3) 架构测试回归
dotnet test tests/architecture/CloudVNA.ArchitectureTests/CloudVNA.ArchitectureTests.csproj --no-restore --nologo --verbosity minimal
```

## 7. 范围边界与遗留

- 本子任务不产出 SP0-A 综合结论/6 组 PDU 断言汇总/`SP0`/`X0` Go-No-Go（由 `CVNA-M0-T07-S04` 汇总）；`E0 = Pass` 与既有历史证据不变；`X0` 保持 `未启动`。
- 本 PoC 仅为回环 TLS 1.3 与单条 N-EVENT-REPORT 最小样本；不实现生产 DI 代码、Intent 预登记/数据库持久化、Message ID 跨并发去重、断线重连/重发、TLS 证书生命周期/CRL/OCSP、TLS 1.2 兼容矩阵或多失败项/多成功项大规模压力场景。
- Gateway 负向 AC 角色由测试反射强制，仅用于证明 Cloud VNA 发送门禁与线级 0 帧；不代表生产 Gateway 行为。Gateway 请求校验为最小结构校验，未实现完整 Gateway 业务状态机。
- 负向指纹失配场景仅验证客户端 pin 拒绝与零 DIMSE；未验证服务端对客户端证书失配的拒绝路径（S01 夹具已做 mTLS 正向与私钥不入库校验，S03 未重复服务端失配测试）。
- 个人开发者 `Hansen` 自评：**`PASS`（C1/C2/C3/C4 全部满足）**。

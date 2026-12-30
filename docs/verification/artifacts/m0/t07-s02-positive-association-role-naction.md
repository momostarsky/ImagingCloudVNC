# CVNA-M0-T07-S02 — SP0-A 正向 Association / Role Selection / N-ACTION 线级 PoC 证据

| 字段 | 值 |
|---|---|
| 证据编号 | `CVNA-M0-T07-S02` |
| 所属主任务 | `CVNA-M0-T07`（SP0-A fo-dicom SC 与反向 Association/TLS PoC；本子任务 2/4，父任务按 AND roll-up 保持 `进行中`/`0%`） |
| 架构基线 | `CVNA-ARCH-1.2.1` |
| 前置依赖 | `CVNA-M0-T07-S01`（`Done`）；仅在隔离 spike `spikes/sp0-a-sc/` 内扩展，不进入 `src/` 或主解决方案 |
| 执行日期 | `2026-12-30`（UTC） |
| 执行基态 | `main` = `bb5a061e50d3e617b9f27bc2983c8c61d261b903`（PR `#2` squash 合并提交，分支保护生效） |
| 个人开发者签署 | `Hansen`（个人开发者模式，按角色自评并留存真实命令日志） |

## 1. 验收判据与结论

| 验收判据（`docs/dev/08` `CVNA-M0-T07-S02`） | 实际结果 | 证据 |
|---|---|---|
| 正向 RQ/AC Role Selection 为 `(SCU-role=1, SCP-role=0)` | `PASS`：对端 RQ 携带 Role Selection 子项 `1.2.840.10008.1.20.1` 且线级字节为 `SCU=1, SCP=0`；SCP 严格校验通过后 AC 线级同样回显 `(1,0)`；缺失 Role Selection 或 `(0,1)` 反置均在 Association 阶段被 `A-ASSOCIATE-RJ` 拒绝（0 条 N-ACTION PDU） | `t07-s02-wire-poc.log`（`ASSOC_RQ` / `ASSOC_AC` / `REJECT_PDU`） |
| 正向 SCP 监听与 Presentation Context 接受 | `PASS`：fo-dicom `DicomServerFactory` 匿名回环监听 `CVNA_SC_SCP`；仅接受 Abstract Syntax `1.2.840.10008.1.20.1`，按首选顺序接受 `Explicit VR Little Endian 1.2.840.10008.1.2.1`（`positive`）与次选 `Implicit VR Little Endian 1.2.840.10008.1.2`（`implicit-ts`）；两种 Transfer Syntax 下 N-ACTION 均解析成功并返回 `0x0000` | `t07-s02-wire-poc.log`（`ac-ts-*`、`implicit-dataset-has-transaction-and-sequence`） |
| SOP Class Extended Negotiation 拒绝/忽略 | `PASS`：客户端在 RQ 中携带 Extended Negotiation 子项 `0x56`（SC 类 `1.2.840.10008.1.20.1`，App Info `01`）；SCP 记录 `EXTENDED_NEGOTIATION_DECISION received=1 accepted=0` 并忽略；线级 AC 中 `0x56` 子项数量为 `0`，且 N-ACTION 行为不变仍按 `0x0000` 处理 | `t07-s02-wire-poc.log`（`ASSOC_RQ/AC case=extended-negotiation`、`ac-extended-negotiation-absent`） |
| N-ACTION 参数解析与 `0x8130` RSP 线级留存 | `PASS`：解析 N-ACTION-RQ `Command Field 0x0130`、`Command Data Set Type != 0x0101`、`Requested SOP Class 1.2.840.10008.1.20.1`、`Requested SOP Instance 1.2.840.10008.1.20.1.1`、`Action Type ID 1` 与数据集 `Transaction UID (0008,1195)`、`Referenced SOP Sequence (0008,1199)` 两项；RSP 为 `Command Field 0x8130`、`Message ID Being Responded To` 回显、`Command Data Set Type 0x0101`、`Affected SOP Class 0002`/`Affected SOP Instance 1000` 回显，无 Action Reply 数据集，且不含 `0003/1001/1008`；8 个场景（含 4 类负向 N-ACTION）线级断言全部通过，完整 PDU 十六进制留存于日志 | `t07-s02-wire-poc.log`（`NACTION_RQ` / `NACTION_RSP` / `WIRE_HEX`） |

**结论：`CVNA-M0-T07-S02` = `Done` / `100%`（C1-C4 = `1/1/1/1`）。** 本子任务仅完成 SP0-A 正向 SCP 关联、Role Selection、扩展协商拒绝、N-ACTION 解析与 `0x8130` RSP 的最小线级验证；**不声明** S03（反向新关联 Role Selection `(0,1)` / N-EVENT-REPORT）或 S04（SP0-A 综合结论）结果，不改变 `E0 = Pass`，`X0` 保持 `未启动`。

## 2. 变更边界与规模

- 生产业务源码 `src/`：**0 行新增/修改**；未新增或修改业务功能实现。
- 非生成代码/脚本文件：**3 个**（`spikes/sp0-a-sc/Program.cs` 修改；新增 `spikes/sp0-a-sc/scripts/sp02_wire_tool.py`、`spikes/sp0-a-sc/scripts/run-sp02-poc.sh`），满足 `≤12` 非生成文件限制；`Program.cs` 504 行、`sp02_wire_tool.py` 496 行、`run-sp02-poc.sh` 133 行，均为隔离 spike/测试工具。
- 未新增 NuGet 依赖：沿用 S01 的 `fo-dicom 5.2.6` 中央版本与 `packages.lock.json`（13 个包），`dotnet restore --locked-mode` 通过。
- 新增日志 3 个（真实命令输出）与证据文档 1 个；`src/`、`tests/`、`scripts/ci/` 均未修改。S02 仅在本机回环明文 TCP 上采集 DIMSE 线级报文（TLS 夹具与握手已在 S01 验证，未在 S02 重复）；不据此宣称任何生产 TLS/DimseHost 行为。

## 3. 产物清单与 SHA-256

| 产物 | 类型 | SHA-256 |
|---|---|---|
| `spikes/sp0-a-sc/Program.cs` | 源码 | `ca1b4e750a57f1871504af7ac6971c46c284cdda851b754f321d25801e9a9975` |
| `spikes/sp0-a-sc/scripts/sp02_wire_tool.py` | 测试工具 | `d6d9782c003365e0c48b0f33a73fafbea06a3918018a5e095ee2589f689fbc57` |
| `spikes/sp0-a-sc/scripts/run-sp02-poc.sh` | 脚本 | `d4e3557cbb0458e101cf16442862c71569072f5dae40353c48e750fa6f5b3797` |
| `docs/verification/artifacts/m0/test-results/t07-s02-wire-poc.log` | 日志 | `21a403ea31c1c2bbcae56b225cfed9d5d750f7841f06fc98c41c3980ec5672c1` |
| `docs/verification/artifacts/m0/test-results/t07-s02-isolation-check.log` | 日志 | `c0884ade11456c371b01254aeb0004e0e8b36151f25f6f77325c2868dee2a112` |
| `docs/verification/artifacts/m0/test-results/t07-s02-architecture-tests.log` | 日志 | `3a3376026db60c297c96c06777f119e86237780a762a9cf66be19c8d59a207c5` |

## 4. 实现要点（SP0-A 正向 PoC）

1. **SCP 服务（fo-dicom 5.2.6）**：`Sp0AScp : DicomService, IDicomServiceProvider, IDicomNServiceProvider`，`DicomServerFactory.Create<Sp0AScp>("127.0.0.1", port, ...)` 监听，AE `CVNA_SC_SCP`；接收关联时记录 Calling/Called AE、Presentation Context（ID/Abstract Syntax/Transfer Syntax/Role 位）、Extended Negotiation 子项。
   - 仅接受 `1.2.840.10008.1.20.1`；按 `Explicit VR Little Endian` 首选、`Implicit VR Little Endian` 次选调用 `AcceptTransferSyntaxes`。
   - Role Selection 严格模式（关闭宽松回退）：`UserRole == 1 && ProviderRole == 0` 才 `SendAssociationAcceptAsync`；否则 `SendAssociationRejectAsync(Permanent, ServiceProviderACSE, NoReasonGiven)`，线级 `A-ASSOCIATE-RJ`（`03 00 00 00 00 04 00 01 02 01`）。
   - Extended Negotiation：记录后不调用 `AcceptApplicationInfo`，AC 不携带 `0x56` 子项；行为不受影响。
2. **N-ACTION 解析与校验**：`OnNActionRequestAsync` 校验顺序：`Requested SOP Class`（不符 `0x0118`）→ `Requested SOP Instance`（不符 `0x0119`）→ `Action Type ID == 1`（不符 `0x0123`）→ 数据集存在 → 禁止 Tag `(0088,0130)` / `(0088,0140)` / `(0008,1111)`（出现 `0x0114`）→ `Transaction UID (0008,1195)` 非空 → `Referenced SOP Sequence (0008,1199)` 非空且每项 `(0008,1150)/(0008,1155)` 齐全、SOP Instance UID 去重（否则 `0x0115`）。本阶段为无状态 PoC，不涉及 Intent 预登记/持久化（留待后续里程碑）。
3. **线级双工具**：`run-sp02-poc.sh` 启动 SCP、回环记录代理与 8 个客户端场景，输出真实命令与服务日志；`sp02_wire_tool.py proxy` 逐连接保存双向原始字节，`analyze` 独立解码 A-ASSOCIATE-RQ/AC/RJ、P-DATA-TF PDV、Implicit VR Little Endian Command Set 与 Explicit/Implicit 数据集，执行线级断言并输出十六进制 PDU。独立于 fo-dicom 的解码器可防止“库自证”。
4. **fo-dicom 5.2.6 实测发现（供后续实现与 S04 报告引用）**：
   - 客户端 `DicomPresentationContext(id, uid, userRole, providerRole)` + `AdditionalPresentationContexts` 能在线级 RQ 正确生成 Role Selection 子项；SCP 解析该位后 AC 按相同位回写，实测 `(1,0)` 精确一致。
   - **N-ACTION-RQ `Command Data Set Type` 实测值为 `0x0202`**（非标准示例的 `0x0102`/`0x0000`），印证设计“接收方只按 `!= 0x0101` 判有数据集”的必要性；SCP 响应侧固定 `0x0101`。
   - **fo-dicom `new DicomNActionResponse(request, status)` 默认在 RSP 中回显 `Action Type ID (0000,1008)`**；项目 SC 设计与 `TC-SC-014` 要求 RSP 不含 `0003/1001/1008`，PoC 在发送前 `response.Command.Remove(DicomTag.ActionTypeID)` 并在线级断言确认已移除。这是后续生产 DIMSE 实现必须显式处理的库行为。
   - fo-dicom 命令集按 PS3.7 使用 **Implicit VR Little Endian** 编码；Extended Negotiation 子项的 Application Information 无独立长度字段（PS3.8 D.3.3.2），分析器已按线级实测修正。
   - 未接受的 Extended Negotiation 不会被 fo-dicom 自动回显到 AC，满足“记录/忽略、不据此改变行为”。

## 5. 真实验证记录

### 5.1 客户端场景矩阵（8/8 通过）

| 场景 | 构造 | 预期 | 实测结果 | 线级关键证据 |
|---|---|---|---|---|
| `positive` | Role `(1,0)`、Explicit+Implicit、合法 2 项 N-ACTION | `0x0000` | `PASS`，客户端退出码 0 | AC 接受 TS `1.2.840.10008.1.2.1`；RSP `0x8130`/`0x0101`/无 dataset |
| `implicit-ts` | Role `(1,0)`、仅 Implicit VR LE | `0x0000` | `PASS`，客户端退出码 0 | AC 接受 TS `1.2.840.10008.1.2`；Implicit 数据集含 `(0008,1195)`、`(0008,1199)` |
| `no-role` | 无 Role Selection 子项 | 关联被拒 | `PASS`，客户端退出码 0 | 仅 `RQ(0x01)`→`RJ(0x03)`，0 条 P-DATA |
| `wrong-role` | Role `(0,1)` | 关联被拒 | `PASS`，客户端退出码 0 | RQ Role `(0,1)`；`RJ` 同上 |
| `extended-negotiation` | Role `(1,0)` + Extended Negotiation 子项 | `0x0000` 且 AC 无扩展协商 | `PASS`，客户端退出码 0 | RQ 含 `0x56`（app info `01`）；AC 无 `0x56`；`received=1 accepted=0` |
| `bad-action-type` | `Action Type ID=2` | `0x0123` | `PASS`，客户端退出码 0 | RSP `0x8130` 状态 `0x0123` |
| `forbidden-tag` | 数据集含 `(0088,0130)` | `0x0114` | `PASS`，客户端退出码 0 | 线级数据集确认含 `88 00 30 01`/`FORBIDDEN`；RSP `0x0114` |
| `duplicate-sop` | Sequence 重复同一 `(0008,1155)` | `0x0115` | `PASS`，客户端退出码 0 | 线级重复 UID 计数 2；RSP `0x0115` |

### 5.2 真实日志摘录（`t07-s02-wire-poc.log`）

```text
ASSOC_RQ case=positive calling=SP0A_SCU called=CVNA_SC_SCP roleSelection=[{'sop_class': '1.2.840.10008.1.20.1', 'scu_role': 1, 'scp_role': 0}] extendedNegotiations=[]
ASSOC_AC case=positive contexts=[{'id': 1, 'abstract': '', 'transfer_syntaxes': ['1.2.840.10008.1.2.1'], 'result': 0, 'accepted_transfer_syntax': '1.2.840.10008.1.2.1'}] roleSelection=[{'sop_class': '1.2.840.10008.1.20.1', 'scu_role': 1, 'scp_role': 0}] extendedNegotiations=[]
NACTION_RQ case=positive commandField=0x0130 messageId=1 commandDataSetType=0x0202 requestedSOPClass=1.2.840.10008.1.20.1 requestedSOPInstance=1.2.840.10008.1.20.1.1 actionTypeID=1
NACTION_RSP case=positive commandField=0x8130 messageIdRespondedTo=1 commandDataSetType=0x0101 status=0x0000 affectedSOPClass=1.2.840.10008.1.20.1 affectedSOPInstance=1.2.840.10008.1.20.1.1 forbiddenRequestTagsPresent=[] datasetPdvs=0
RQ_DATASET case=positive transactionUID=1.2.826.0.1.3680043.10.9999.1.1 tags=['0008,1195', '0008,1199']
ASSOC_RQ case=extended-negotiation ... extendedNegotiations=[{'sop_class': '1.2.840.10008.1.20.1', 'app_info': '01'}]
ASSOC_AC case=extended-negotiation ... extendedNegotiations=[]
PDU_SUMMARY case=no-role c2s=['0x1'] s2c=['0x3'] c2s_bytes=228 s2c_bytes=10
REJECT_PDU case=no-role hex=03000000000400010201
PDU_SUMMARY case=wrong-role c2s=['0x1'] s2c=['0x3'] c2s_bytes=256 s2c_bytes=10
REJECT_PDU case=wrong-role hex=03000000000400010201
NACTION_RSP case=bad-action-type commandField=0x8130 messageIdRespondedTo=1 commandDataSetType=0x0101 status=0x0123 ... forbiddenRequestTagsPresent=[] datasetPdvs=0
NACTION_RSP case=forbidden-tag ... status=0x0114 ... forbiddenRequestTagsPresent=[] datasetPdvs=0
NACTION_RSP case=duplicate-sop ... status=0x0115 ... forbiddenRequestTagsPresent=[] datasetPdvs=0
WIRE_ANALYSIS=PASS cases=8 connections=8
SP02_NEGATIVE_CONTROL mutation=ac-role-scp-0-to-1 analyzerExit=1 expectedExit=nonzero result=PASS
SP02_POC=PASS cases=8
```

SCP 服务端日志摘录：

```text
[SCP] ROLE_SELECTION_CHECK abstract=1.2.840.10008.1.20.1 rqScuRole=1 rqScpRole=0 expected=(1,0) result=PASS
[SCP] EXTENDED_NEGOTIATION_DECISION received=0 accepted=0
[SCP] ASSOC_DECISION=accept
[SCP] NACTION_VALIDATION status=0x0000 detail=transactionUid=1.2.826.0.1.3680043.10.9999.1.1 sopCount=2 items=[1.2.840.10008.5.1.4.1.1.2|1.2.826.0.1.3680043.10.9999.2.1,1.2.840.10008.5.1.4.1.1.2|1.2.826.0.1.3680043.10.9999.2.2]
[SCP] NACTION_RSP_CONSTRUCTED libraryEmittedActionTypeId=True afterRemovalContainsActionTypeId=False commandField=0x8130 messageIdRespondedTo=1 status=0x0000 commandDataSetType=0x0101 hasDataset=False
[SCP] ROLE_SELECTION_CHECK ... rqScuRole=absent rqScpRole=absent expected=(1,0) result=FAIL
[SCP] ASSOC_DECISION=reject reason=role-selection-not-(1,0)
[SCP] RQ_EXTENDED_NEGOTIATION serviceClass=none sopClass=1.2.840.10008.1.20.1 requestedAppInfo=01 action=ignored-not-accepted
[SCP] EXTENDED_NEGOTIATION_DECISION received=1 accepted=0
[SCP] NACTION_VALIDATION status=0x0123 detail=action-type-id-not-1
[SCP] NACTION_VALIDATION status=0x0114 detail=forbidden-tag:(0088,0130)
[SCP] NACTION_VALIDATION status=0x0115 detail=duplicate-referenced-sop-instance:1.2.826.0.1.3680043.10.9999.2.1
```

完整 A-ASSOCIATE-RQ/AC 与 P-DATA-TF 十六进制报文见 `t07-s02-wire-poc.log` 中 `WIRE_HEX`/`HEX` 行（`positive` 与 `extended-negotiation` 全覆盖）。

### 5.3 隔离与回归

| 检查 | 命令 | 结果 | 日志 |
|---|---|---|---|
| 隔离边界 + 锁定依赖 | `./spikes/sp0-a-sc/scripts/verify-isolation.sh` | `SP0A_ISOLATION=PASS`、`SP0A_DEPENDENCY=PASS`、`SP0A_LOCKED_RESTORE=PASS`，退出码 `0` | `t07-s02-isolation-check.log` |
| S01 无参 banner 兼容 | `dotnet .../CloudVNA.Spike.Sp0A.dll` | 输出 `spike=sp0-a-sc`、`fo-dicom-assembly-version=5.2.6.0`、`dicom-dataset-type=FellowOakDicom.DicomDataset`，退出码 `0` | `t07-s02-isolation-check.log` |
| 架构测试回归 | `dotnet test tests/architecture/CloudVNA.ArchitectureTests/... --no-restore` | `Failed: 0, Passed: 50, Total: 50` | `t07-s02-architecture-tests.log` |
| 分析器负向控制 | 将 `positive` 抓包 AC Role Selection `SCP-role` 字节 `00→01` 后重跑断言 | `analyzerExit=1` 且命中 `ac-role-selection-(1,0)=FAIL`，`SP02_NEGATIVE_CONTROL ... result=PASS` | `t07-s02-wire-poc.log` |

## 6. 复现命令

```bash
cd /home/dhz/proj/ImagingCloudVNC

# 1) 正向 SCP/Role Selection/扩展协商/N-ACTION 全场景 + 线级分析（含负向控制）
./spikes/sp0-a-sc/scripts/run-sp02-poc.sh

# 2) 隔离边界与锁定依赖
./spikes/sp0-a-sc/scripts/verify-isolation.sh

# 3) 架构测试回归
dotnet test tests/architecture/CloudVNA.ArchitectureTests/CloudVNA.ArchitectureTests.csproj --no-restore --nologo --verbosity minimal
```

## 7. 范围边界与遗留

- 本子任务不实现反向新关联（Cloud VNA 作为 Requestor 请求 Role Selection `(0,1)`、发送 N-EVENT-REPORT `0x0100` 并接收 `0x8100`），由 `CVNA-M0-T07-S03` 推进；不产出 SP0-A 综合报告、不作 `SP0`/`X0` 结论（由 `CVNA-M0-T07-S04` 汇总）。
- 本 PoC 不含 TLS 传输、客户端证书指纹读取、Intent 预登记/数据库持久化、Message ID 并发去重、N-EVENT-REPORT 回调可达性；以上均按后续子任务/里程碑处理。
- 负向 N-ACTION 场景用于验证参数解析与失败状态码通路，无状态 SCP 不持久化 Intent，因此不声明“Intent 仍为 Registered”等 M4 集成断言（见 `TC-SC-004` 的 IT-CT 范围）。
- `E0 = Pass` 结论与既有历史证据不变；无新增缺陷、无 CR；个人开发者 `Hansen` 自评：**`PASS`（C1/C2/C3/C4 全部满足）**。

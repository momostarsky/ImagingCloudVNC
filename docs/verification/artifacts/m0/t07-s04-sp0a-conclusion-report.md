# CVNA-M0-T07-S04 — SP0-A 结论与报告证据

| 字段 | 值 |
|---|---|
| 证据编号 | `CVNA-M0-T07-S04` |
| 所属主任务 | `CVNA-M0-T07`（SP0-A fo-dicom SC 与反向 Association/TLS PoC；本子任务 4/4，父任务 `Done`/`100%`；`SP0` 总门禁仍未举行） |
| 架构基线 | `CVNA-ARCH-1.2.1` |
| 前置依赖 | `CVNA-M0-T07-S03`（`Done`）；仅隔离 `spikes/sp0-a-sc/` 与验证文档，不进入 `src/` 或主解决方案 |
| 执行日期 | `2026-12-30`（UTC） |
| 执行基态 | `main` = `e68aca4634d35391cc63057757c278ff0f0fc6dd`（PR `#4` squash 合并提交，分支保护生效） |
| 个人开发者签署 | `Hansen`（个人开发者模式，按角色自评并留存真实命令日志） |
| 输出报告 | [m0-sp0-spike-report.md](../../m0-sp0-spike-report.md)（仅 `SP0-A` 章节；`SP0-B`–`SP0-D` 未执行不预填） |

## 1. 验收判据与结论

| 验收判据（`docs/dev/08` `CVNA-M0-T07-S04`） | 实际结果 | 证据 |
|---|---|---|
| 汇总 6 组 PDU 断言，写入 `m0-sp0-spike-report` 对应章节 | `PASS`：报告 §3 给出 6 组摘要（SOP Class/Presentation Context；Extended Negotiation 不请求/不接受；正向 Role `(1,0)`；N-ACTION `0x0130` 与 `0x8130` RSP；反向 Role `(0,1)`/N-EVENT-REPORT 与 AC 门禁；DICOM TLS 双向握手与证书指纹）；汇总校验输出 `SP0A_ASSERTION_SUMMARY=6/6 PASS` | [t07-s04-six-assertion-summary.log](test-results/t07-s04-six-assertion-summary.log)、[m0-sp0-spike-report.md](../../m0-sp0-spike-report.md) §3 |
| 6/6 断言通过或明确 No-Go/Rework | `PASS`：6/6 组通过（`GROUP_1`–`GROUP_6` 全部 `PASS`）；`SP0-A` 结论 `Go`（`Pass`）；未触发 `No-Go/Rework` | [t07-s04-six-assertion-summary.log](test-results/t07-s04-six-assertion-summary.log)、[m0-sp0-spike-report.md](../../m0-sp0-spike-report.md) §5 |
| 给出 Go/No-Go 结论与回退路径 | `PASS`：报告 §5 给出 `SP0-A = Go`、4 级回退路径（当前默认路径、库升级/行为变化回退、协议栈替代回退、红线禁止项）与未决项 `SP0A-L01`–`SP0A-L06` | [m0-sp0-spike-report.md](../../m0-sp0-spike-report.md) §5 |
| 报告证据可核验 | `PASS`：既有 S01/S02/S03 日志 SHA-256 复核一致；反射探针 `18/18 PASS`；隔离 `SP0A_ISOLATION/DEPENDENCY/LOCKED_RESTORE=PASS`；架构测试 `50/50`；无 `__pycache__` 或临时文件入库 | [t07-s04-reflection.log](test-results/t07-s04-reflection.log)、[t07-s04-isolation-check.log](test-results/t07-s04-isolation-check.log)、[t07-s04-architecture-tests.log](test-results/t07-s04-architecture-tests.log) |

**结论：`CVNA-M0-T07-S04` = `Done` / `100%`（C1–C4 = `1/1/1/1`）。** 本子任务完成 `SP0-A` 六组 PDU 断言汇总、反射核对与 `Go` 结论；不预填 `SP0` 总门禁、`X0` 或 `SP0-B/C/D` 结论；不改变 `E0 = Pass`，`X0` 保持 `未启动`。

## 2. 变更边界与规模

- 生产业务源码 `src/`：**0 行新增/修改**。
- 非生成文件：**4 个**（新增 `spikes/sp0-a-sc/scripts/reflect-api.sh`、`spikes/sp0-a-sc/scripts/check-sp04-summary.py`、`docs/verification/m0-sp0-spike-report.md`、本证据文档），满足 `≤12` 非生成文件限制；`src/`、`tests/`、`scripts/ci/` 未修改。
- 新增真实日志 4 个：`t07-s04-reflection.log`、`t07-s04-six-assertion-summary.log`、`t07-s04-isolation-check.log`、`t07-s04-architecture-tests.log`。
- 未修改 `spikes/sp0-a-sc/Program.cs`、`ReversePoc.cs`、S02/S03 脚本与已归档日志；S01/S02/S03 证据文件保持历史基线不动。
- 新增依赖：无（沿用 `fo-dicom 5.2.6` 与 `packages.lock.json` 锁定恢复）。

## 3. 产物清单与 SHA-256

| 产物 | 类型 | SHA-256 |
|---|---|---|
| `spikes/sp0-a-sc/scripts/reflect-api.sh` | 脚本 | `95f164791663a2a7c8566c49cd3867b8f97abe3c52aa0313ff4a8587a44b927f` |
| `spikes/sp0-a-sc/scripts/check-sp04-summary.py` | 脚本 | `5d9cf5e57b6ac0e8a48518f03d3895ca7511135175f1335333bf70a11377f6` |
| `docs/verification/m0-sp0-spike-report.md` | 报告 | `d39c10442eb605e095af881abbe5cb0ddb5ce5a6331aaf8b7c8b67044e3a405b` |
| `docs/verification/artifacts/m0/test-results/t07-s04-reflection.log` | 日志 | `969a2352d619040fe3c9dfbf6cc296c7f693999da3603afa85ed4472ec9f4375` |
| `docs/verification/artifacts/m0/test-results/t07-s04-six-assertion-summary.log` | 日志 | `b087e5a4fe65189ef1204073f023367eed8bf3af31c1b920cf9832247da69393` |
| `docs/verification/artifacts/m0/test-results/t07-s04-isolation-check.log` | 日志 | `c0884ade11456c371b01254aeb0004e0e8b36151f25f6f77325c2868dee2a112` |
| `docs/verification/artifacts/m0/test-results/t07-s04-architecture-tests.log` | 日志 | `4b41502a13c33f9c93365a72662d3fe125c20d05b4ce36ec626b0468db2864ff` |

既有证据日志完整性（`check-sp04-summary.py` 已逐项校验）：

| 既有日志 | SHA-256 |
|---|---|
| `t07-s01-tls-fixtures.log` | `a078c483b430ece2c32c2ff67652cc83d99858ea04e6596f5d96fdf67a29bc31` |
| `t07-s02-wire-poc.log` | `21a403ea31c1c2bbcae56b225cfed9d5d750f7841f06fc98c41c3980ec5672c1` |
| `t07-s03-wire-poc.log` | `788f37808c60d42187810ed6a9bf119ec416e6748c09c7ecbed4701ded40868f` |

## 4. 真实验证记录

### 4.1 六组断言汇总（`SP0A_ASSERTION_SUMMARY=6/6 PASS`）

```text
EVIDENCE_LOG path=t07-s01-tls-fixtures.log sha256=a078c483b430ece2c32c2ff67652cc83d99858ea04e6596f5d96fdf67a29bc31 integrity=PASS
EVIDENCE_LOG path=t07-s02-wire-poc.log sha256=21a403ea31c1c2bbcae56b225cfed9d5d750f7841f06fc98c41c3980ec5672c1 integrity=PASS
EVIDENCE_LOG path=t07-s03-wire-poc.log sha256=788f37808c60d42187810ed6a9bf119ec416e6748c09c7ecbed4701ded40868f integrity=PASS
GROUP_1_RESULT=PASS checks=5/5 name=SOP Class / Presentation Context 接受 evidence=t07-s02-wire-poc.log
GROUP_2_RESULT=PASS checks=4/4 name=Extended Negotiation 不请求/不接受 evidence=t07-s02-wire-poc.log
GROUP_3_RESULT=PASS checks=5/5 name=正向 Role Selection RQ/AC (1,0) evidence=t07-s02-wire-poc.log
GROUP_4_RESULT=PASS checks=11/11 name=N-ACTION 0x0130 参数解析与 0x8130 RSP evidence=t07-s02-wire-poc.log
GROUP_5_RESULT=PASS checks=25/25 name=反向新关联 Role Selection (0,1) / N-EVENT-REPORT 0x0100 / RSP 0x8100 及 AC 门禁 evidence=t07-s03-wire-poc.log
GROUP_6_RESULT=PASS checks=11/11 name=DICOM TLS 双向握手与证书指纹读取/匹配 evidence=t07-s01-tls-fixtures.log, t07-s03-wire-poc.log
GROUP_4_WIRE_NOTE rqCommandDataSetType=0x0202 designRule=accept-any-non-0x0101 rspCommandDataSetType=0x0101
SP0A_ASSERTION_SUMMARY=6/6 PASS
```

### 4.2 反射核对（`SP04_REFLECTION=PASS assertions=18 failed=0`）

```text
FO_DICOM_ASSEMBLY=fo-dicom.core
FO_DICOM_VERSION=5.2.6.0
FO_DICOM_INFORMATIONAL=5.2.6+fb8beee64a38290160c4a966a630a6724a5d54d7
DICUOMUID_FIELD name=StorageCommitmentPushModel found=True type=FellowOakDicom.DicomUID value=Storage Commitment Push Model SOP Class [1.2.840.10008.1.20.1]
DICUOMUID_FIELD name=StorageCommitmentPushModelInstance found=True type=FellowOakDicom.DicomUID value=Storage Commitment Push Model SOP Instance [1.2.840.10008.1.20.1.1]
PRESENTATION_CONTEXT_PROPERTY name=UserRole type=System.Nullable`1[[System.Boolean, ...]] getterPublic=True setterPublic=False setterAccessibility=internal
PRESENTATION_CONTEXT_PROPERTY name=ProviderRole type=System.Nullable`1[[System.Boolean, ...]] getterPublic=True setterPublic=False setterAccessibility=internal
...
ASSERT reflection dicom-status-success=PASS
SP04_REFLECTION=PASS assertions=18 failed=0
```

反射同时确认 `IDicomNServiceProvider.OnNActionRequestAsync/OnNEventReportRequestAsync`、`DicomServerFactory.Create` 的 `ITlsAcceptor` 重载、`DicomClientFactory.Create` 的 `ITlsInitiator` 重载、高级客户端 `OpenConnectionAsync/OpenAssociationAsync/SendRequestAsync/ReleaseAsync` 以及 `ITlsAcceptor.AcceptTls`/`ITlsInitiator.InitiateTls` 的真实签名。

### 4.3 六组关键线级证据（摘自既有真实日志）

```text
[Group 1/2/3/4] t07-s02-wire-poc.log:
ASSOC_RQ case=positive calling=SP0A_SCU called=CVNA_SC_SCP roleSelection=[{'sop_class': '1.2.840.10008.1.20.1', 'scu_role': 1, 'scp_role': 0}] extendedNegotiations=[]
ASSOC_AC case=positive ... roleSelection=[{'sop_class': '1.2.840.10008.1.20.1', 'scu_role': 1, 'scp_role': 0}] extendedNegotiations=[]
NACTION_RQ case=positive commandField=0x0130 messageId=1 commandDataSetType=0x0202 requestedSOPClass=1.2.840.10008.1.20.1 requestedSOPInstance=1.2.840.10008.1.20.1.1 actionTypeID=1
NACTION_RSP case=positive commandField=0x8130 messageIdRespondedTo=1 commandDataSetType=0x0101 status=0x0000 affectedSOPClass=1.2.840.10008.1.20.1 affectedSOPInstance=1.2.840.10008.1.20.1.1 forbiddenRequestTagsPresent=[] datasetPdvs=0
[SCP] EXTENDED_NEGOTIATION_DECISION received=1 accepted=0
WIRE_ANALYSIS=PASS cases=8 connections=8
SP02_NEGATIVE_CONTROL mutation=ac-role-scp-0-to-1 analyzerExit=1 expectedExit=nonzero result=PASS
```

```text
[Group 5/6] t07-s03-wire-poc.log:
ASSOC_RQ case=reverse-tls-positive calling=CVNA_SC_SCP called=GW_CALLBACK ... roleSelection=[{'sop_class': '1.2.840.10008.1.20.1', 'scu_role': 0, 'scp_role': 1}]
ASSOC_AC case=reverse-tls-positive ... roleSelection=[{'sop_class': '1.2.840.10008.1.20.1', 'scu_role': 0, 'scp_role': 1}]
NEVENT_RQ case=reverse-tls-positive commandField=0x0100 messageId=1 commandDataSetType=0x0102 ... eventTypeId=1
NEVENT_RSP case=reverse-tls-positive commandField=0x8100 messageIdRespondedTo=1 commandDataSetType=0x0101 status=0x0000 ... eventTypeId=1 ... datasetPdvs=0
NEVENT_DATASET case=reverse-tls-positive topLevelTags=[(0008,1195),(0008,1199)] transactionUID=1.2.826.0.1.3680043.10.9999.1.1 referenced=[...2.1,...2.2] failed=[]
NEVENT_DATASET case=reverse-tls-event2 topLevelTags=[(0008,1195),(0008,1198),(0008,1199)] ... referenced=[...2.1] failed=[...2.2|0x0112]
ROLE_GATE_WIRE case=reverse-ac-role-00 acRole=(0,0) c2sPdataPdus=0 c2sCommandPdvs=0 c2sDatasetPdvs=0 s2cPdataPdus=0
ROLE_GATE_WIRE case=reverse-ac-role-10 acRole=(1,0) c2sPdataPdus=0 c2sCommandPdvs=0 c2sDatasetPdvs=0 s2cPdataPdus=0
TLS_LOG case=reverse-tls-positive direction=TLS_ACCEPT tls=Tls13 cipher=TLS_AES_256_GCM_SHA384 clientFingerprint=1966ff...e177 fingerprintMatch=True chainValid=True nameValid=True
TLS_LOG case=reverse-tls-positive direction=TLS_INITIATE tls=Tls13 cipher=TLS_AES_256_GCM_SHA384 serverFingerprint=a8eb74...f70a fingerprintMatch=True chainValid=True nameValid=True
TLS_LOG case=reverse-tls-fingerprint-mismatch direction=TLS_INITIATE_FAILED serverFingerprint=a8eb74...f70a expectedServerSha256=1aafe7...627e fingerprintMatch=False chainValid=True nameValid=True failureReason=fingerprint-mismatch
WIRE_ANALYSIS=PASS cases=5
SP03_NEGATIVE_CONTROL mutation=ac-role-scp-1-to-0 analyzerExit=1 expectedExit=nonzero result=PASS
SP03_POC=PASS cases=5
```

### 4.4 隔离、架构与退化检查

```text
$ bash spikes/sp0-a-sc/scripts/verify-isolation.sh
SP0A_ISOLATION=PASS solution_has_spike=false src_references_spike=0
SP0A_DEPENDENCY=PASS package=fo-dicom version=5.2.6 central_management=true lock_file=spikes/sp0-a-sc/packages.lock.json
SP0A_LOCKED_RESTORE=PASS
EXIT_CODE=0
$ dotnet spikes/sp0-a-sc/bin/Debug/net10.0/CloudVNA.Spike.Sp0A.dll
spike=sp0-a-sc
fo-dicom-assembly-version=5.2.6.0
EXIT_CODE=0
Passed!  - Failed:     0, Passed:    50, Skipped:     0, Total:    50 - CloudVNA.ArchitectureTests.dll (net10.0)
```

## 5. 复现命令

```bash
# 1) 反射核对（18 项断言）
bash spikes/sp0-a-sc/scripts/reflect-api.sh \
  > docs/verification/artifacts/m0/test-results/t07-s04-reflection.log 2>&1
# 2) 六组断言汇总（校验既有日志 SHA-256 与关键断言行）
python3 -B spikes/sp0-a-sc/scripts/check-sp04-summary.py \
  > docs/verification/artifacts/m0/test-results/t07-s04-six-assertion-summary.log 2>&1
# 3) 隔离与无参 banner 兼容
./spikes/sp0-a-sc/scripts/verify-isolation.sh
dotnet spikes/sp0-a-sc/bin/Debug/net10.0/CloudVNA.Spike.Sp0A.dll
# 4) 架构测试
dotnet test tests/architecture/CloudVNA.ArchitectureTests/CloudVNA.ArchitectureTests.csproj --no-restore --nologo --verbosity minimal
```

## 6. 边界、未决项与遗留

- `SP0-A` 结论为 `Go`；`SP0` 总门禁仍未举行（`SP0-B/C/D` 未开始），`X0` 仍未启动，`E0 = Pass` 不变。
- `SP0A-L01`：当前环境无法从 Docker Hub 拉取 `dcm4che/dcm4che-tools:5.33.0`，未取得镜像 tag/digest 与可运行主类；该互操作工具前提待 `SP0` 总门禁前补齐或按 CR 替代。
- `SP0A-L02`–`L06`：真实 Gateway 联调/生产 `DimseHost` 未实现；反向链路未与正向释放串接为单次端到端场景；AC 省略 Role Selection 未单独构造（`(0,0)`/`(1,0)` 已覆盖 `SCP-role=0`）；TLS 仅实测 TLS 1.3；PoC 为最小单事件样例，不含并发/重试/持久化。
- 生产实现必须保留并验证报告 §4 记录的库行为约束：高级客户端 API 门禁、N-EVENT-REPORT `0x0102` 规范化、N-ACTION-RSP 移除 `Action Type ID`、TLS 指纹失配拒连。

## 7. 个人开发者自评签署

| 字段 | 值 |
|---|---|
| 签署人/代号 | `Hansen`（个人开发者模式，按架构/DICOM/QA/安全帽权自评签署，无第二人独立复核） |
| 结论 | `CVNA-M0-T07-S04 = Done / 100%`；`SP0-A = Go (Pass)`，6/6 组 PDU 断言通过 |
| 签署日期（UTC） | `2026-12-30` |
| 确认证据 | [m0-sp0-spike-report.md](../../m0-sp0-spike-report.md)、[t07-s04-six-assertion-summary.log](test-results/t07-s04-six-assertion-summary.log)、[t07-s04-reflection.log](test-results/t07-s04-reflection.log) |

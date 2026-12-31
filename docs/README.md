# Cloud VNA 架构基线与研发过程治理文档包

- **架构基线标识：** `CVNA-ARCH-1.2.1`
- **修订日期：** 2026-12-29
- **最近审核修订：** 2026-12-29 文档包去重与一致性清理、新增里程碑子任务分解与子任务进度表（`08`/`09`），并加入“个人开发者模式（一人多岗）”治理条款（`04`/`01`/`03`/`05`/`06`；原因与修订方法见 §6）
- **当前状态：** 架构与过程治理基线（`M0` 通过(Pass)：`E0 = Pass`、`SP0 = Pass（带条件）`、`X0 = Pass`（2026-12-31，`GateDone(0)=1`）；`E1 = Pass`（2026-12-31，按 `CR-Gate-2026-0001` 以本地等价 MinIO + 本地信封密钥源通过，证据显式标注 `LOCAL_EQUIVALENT_NOT_AWS`；`M1` 阶段 `执行中`，`X1` 未启动；全路线门禁节点 3/20=15%；真实 AWS 补证登记 `R-022` Open）、`CVNA-M0-T01`–`CVNA-M0-T10` 全部 `Done`（`M0` 子任务 38/38 `Done`）；`CVNA-M0-T01`、`CVNA-M0-T02`、`CVNA-M0-T03`、`CVNA-M0-T04`、`CVNA-M0-T05` 均已完成；已建立工程配置基线、5 Host 骨架、14 模块×4 层空骨架（56 个项目）、架构依赖测试（50/50 通过）、项目依赖图（61 节点/111 边、无环）、`CloudVnaDbContext`/租户实体基线与首个基线迁移、PG 迁移链/RLS 策略与事务级 `SET LOCAL` 上下文原语、RLS 原语自检/会话级设置拦截与 `TC-MT-001`–`TC-MT-006` 自动化原语测试（10/10 通过）、迁移重复/回滚/空上下文启动回归（2/2，全量 12/12 通过）、分型租户上下文接口与 fail-closed 契约（`ITenantContext` 等，接口评审通过）、上下文访问器与 HTTP/Worker/Platform 解析器及 DbContext 租户查询过滤/事务与 SaveChanges 拦截器（`CVNA-M0-T04-S02`，伪造 Header/Body `tenantId` 被拒绝、缺上下文 fail-closed）、`TC-MT-003`–`TC-MT-005` 原语级拦截器测试（`CVNA-M0-T04-S03`，真实 PostgreSQL 全量 23/23、架构 48/48 通过）、`events` schema Outbox/Inbox 表、租约状态字段与同事务写入原语（`CVNA-M0-T05-S01`，真实 PostgreSQL 全量 26/26 通过）、Outbox 轮询/租约分发、Inbox 幂等消费与持久化作业租户上下文恢复原语（`CVNA-M0-T05-S02`，重复投递零重复副作用、崩溃恢复消息不丢失，真实 PostgreSQL 全量 30/30、架构 48/48 通过）、`audit.audit_log` 只追加表、DB 禁改触发器/权限/RLS 与哈希链写入/校验原语（`CVNA-M0-T05-S03`，UPDATE/DELETE/TRUNCATE 全角色 42501 拒绝、TC-SEC-010 原语断言通过，真实 PostgreSQL 全量 34/34、架构 48/48 通过）、`CVNA-M0-T05-S04`，`TC-MT-017` 跨租户/空信封拒绝+DLQ+安全告警+零误写、并发认领恰好一次、业务中途崩溃回滚重投与 Audit 并发哈希链，真实 PostgreSQL 全量 38/38、架构 48/48 通过）、`CVNA-M0-T06-S01`，GitHub Actions 基础 CI 流水线（PR 触发、锁定还原、Release 构建 0 Warning/0 Error、格式门禁退出码 0、新增 3 条纯领域单元测试 3/3、架构 48/48、负向控制失败退出码 1）已建立；`CVNA-M0-T06-S02`，GitHub Actions 安全扫描与依赖门禁（Gitleaks 密钥扫描、Semgrep + Roslyn 安全分析、NuGet High/Critical 漏洞阻断、CPM 锁定绕过阻断与带到期校验的例外流程，TC-SEC-016 密钥/高危依赖/CPM 负向预演通过）已建立（分支保护转 `S04`，已完成）；`CVNA-M0-T06-S03`，SBOM 与契约校验门禁（固定版本 CycloneDX 6.1.0 / Microsoft SBOM Tool 4.1.13 生成 CycloneDX 1.6 与 SPDX 2.2，47 个 NuGet 组件与 `packages.lock.json` 版本完全一致；OpenAPI 3.1.0 / JSON Schema Draft 2020-12 契约门禁脚本空目录 PASS、有效/无效夹具退出码 0/1，不预建未来契约实体）已建立；`CVNA-M0-T06-S04`，分支保护、PR 模板与基线证据（PR 模板 8 项必填字段、CODEOWNERS、`main` 声明式保护策略 9 个必需检查；正向校验退出码 0、负向夹具 5 findings 退出码 1、dry-run 无远端变更；推送 `f47eb95` 后 3 工作流/9 检查全 `success`；`--apply` 致 `protected=true`、`enforcement_level=everyone`、`enforce_admins=true`、9 必需检查已绑定，闭环 PR `#1` 经保护分支合入）已完成；`CVNA-M0-T07-S01`，SP0-A 隔离工程与 fo-dicom 5.2.6 锁（13 个包、locked-mode 通过）及 DICOM TLS 夹具（CA/SCP/SCU 双向 TLS 1.3、私钥不入库）已建立，架构隔离测试 50/50 通过、隔离正向/负向与 TLS 负向控制均通过已完成，`X0 ④` 架构骨架与上下文隔离证据已归档评审；`CVNA-M0-T07-S02`，SP0-A 正向 Association/Role Selection/N-ACTION 线级 PoC 已完成（正向 SCP 监听与 Presentation Context Explicit/Implicit VR LE 接受、Role Selection RQ/AC `(1,0)` 线级断言、缺失/反置角色严格拒绝、Extended Negotiation 记录/忽略且 AC 零回显、N-ACTION 参数解析与 `0x8130` RSP 无 dataset/无 `0003/1001/1008`，8 场景含 4 类负向 N-ACTION 与 1 项分析器负向控制全通过，隔离与架构 50/50 回归通过）；`CVNA-M0-T07-S03`，SP0-A 反向新关联 Role Selection `(0,1)` 与 N-EVENT-REPORT 线级 PoC 已完成（反向 RQ/AC Role `(0,1)`、N-EVENT-REPORT `0x0100`/EventType 1/2 与 `0x8100` `0x0000`、AC `(0,0)`/`(1,0)` 时 0 帧 N-EVENT-REPORT 且干净释放、TLS 证书指纹匹配与失配拒连，5 场景与 1 项负向控制全通过，隔离与架构 50/50 回归通过）；`CVNA-M0-T07-S04`，SP0-A 结论与报告已完成（[m0-sp0-spike-report.md](verification/m0-sp0-spike-report.md) 写入六组 PDU 断言 `6/6 PASS`、fo-dicom API 反射核对 `18/18 PASS`、`SP0-A = Go` 结论与回退路径/未决项；`SP0` 总门禁当时尚未举行，已于 2026-12-31 S03 关闭为 `Pass（带条件）`）；`CVNA-M0-T08-S01`，SP0-B 隔离工程与双后端夹具已完成（新增 `spikes/sp0-b-s3` 隔离工程、`AWSSDK.S3` 4.1.100.2 + lock 锁定、无密钥入库扫描通过、真实 MinIO 容器鉴权/建桶连通与缺失凭据负向控制通过、AWS S3 夹具环境变量注入与真实分支就绪但按 `03` 口径留待 `M1 E1`、架构 51/51 通过）、SP0-B 100 MiB 流式 Multipart 与 Digest/SHA-256 验证（`CVNA-M0-T08-S02`，13 分片上传、Digest 解析自测 8/8、header/上传流/落盘对象 SHA-256 一致率 1/1、显式与摘要不匹配 Abort 零残留、RSS 增量 38.54 MiB < 256 MiB，AWS 真实桶按 `03` 留待 `M1 E1`）、SP0-B 信封加密 AAD/条件写/版本固定读取验证（`CVNA-M0-T08-S03`，本地 KMS 信封 AES-256-GCM AAD 篡改/跨对象搬运 5/5 拒绝失败率 100%、`If-None-Match` 条件写防覆盖 412、`objectVersionId` 固定读取 2 版本一致、MinIO SSE-KMS 往返通过；真实 AWS KMS/S3 按 `03` 留待 `M1 E1`）、SP0-B 双后端差异与 Go/No-Go 报告（`CVNA-M0-T08-S04`，真实 MinIO 1 GiB 流式 128 分片实测 RSS 增量 42.11 MiB < 256 MiB、差异适配 7 维写入报告 §6、汇总校验 4/4 PASS、`SP0-B = Go（带环境限制）`；真实 AWS 桶/KMS 按 `SP0B-L01` 留待 `M1 E1`）已完成；`CVNA-M0-T09-S01`，SP0-C OHIF 版本锁定与隔离静态服务/最小 DICOMweb mock 已完成（`@ohif/app@3.14.0` 官方预构建 dist 292 文件、tarball SHA-256 `4e68a6d1…` 二次下载与 dist 树摘要复现一致、静态服务与最小 mock 仅位于 `spikes/sp0-c-ohif`、HTTP 边界 30/30、隔离 9/9、架构 52/52）、`CVNA-M0-T09-S02` SP0-C OHIF 数据源兼容与请求矩阵验证已完成（真实 Chrome 加载合成 CT/MR 首屏渲染非空像素、窗宽窗位拖拽改变像素且 0 网络请求、抓取 `16` 条请求并与 PRD §11.3–11.4 声明矩阵比对、`5` 组矩阵内模式全 `200`、发现 `/thumbnail` 越界并生成 `SP0C-A01`–`A06` 适配清单、`43/43` 检查、隔离 9/9、架构 52/52，`SP0-C` 结论 `Go（带适配条件）` 见 `S04`）、`CVNA-M0-T09-S03` SP0-D Q/R over DICOM TLS 与 User Identity 兼容性 Spike 已完成（fo-dicom 5.2.6 真实 TLS 1.3 双向证书校验下 `C-ECHO`/`C-FIND`/`C-GET`（2 个 C-STORE 子操作 `Success`）、客户端证书 SHA-256 指纹 + Calling AE 绑定正负向、5 类 User Identity 实测矩阵、SC `:11113` 与 Q/R `:11112` 并行、DCMTK 3.6.6 TLS 交叉验证并记录其 `getscu` 无 TLS 选项、`75/75` 检查、隔离 `11/11`、架构 `52/52`；RadiAnt/MicroDicom 因 Linux 环境不可用未实测并给出 ADR-021 已知限制/受限专网 CR-Gate/安全负责人书面批准模板，`SP0-D` 结论 `Go（带环境限制）` 见 `S04`）、`CVNA-M0-T09-S04` SP0-C/SP0-D 结论与报告已完成（版本锁定、兼容结论、Go/No-Go、失败/限制项 `SP0C-L01`–`L04`/`SP0D-L01`–`L04` 与 M7 身份模式矩阵 `M7-ID-01`–`M7-ID-07` 写入 [m0-sp0-spike-report.md](verification/m0-sp0-spike-report.md) §7–§8（报告 `V0.3.0`），ADR-020/021 卡片实证回写保持 `Proposed`，汇总校验 `5/5 PASS`、隔离 `9/11`、架构 `52/52` 通过、生产 `src/` 0 行变更）、`CVNA-M0-T10-S01` Compose 一键开发环境与依赖服务自检已完成（`deploy/compose/` + `scripts/dev-up.sh`，`TC-OPS-001` 5 次干净卷冷启动 5/5 PASS，5 Host + PG16 + MinIO 共 7/7 `healthy`，迁移 Job exit 0，`RlsReadinessCheck` 与合成种子 fail-closed 校验通过，证据见 [t10-s01-compose-dev-env.md](verification/artifacts/m0/t10-s01-compose-dev-env.md)）、`CVNA-M0-T10-S02` 合成 DICOM 数据生成器已完成（`tests/tools/CloudVNA.TestDataGenerator`，覆盖私有/嵌套私有 Tag、多帧 CT/MR、已知哈希与 Burned-in YES/NO/缺失样本，7 个样本 `dcmdump` 解析通过、三次固定种子生成字节零差异，证据见 [t10-s02-synthetic-dicom-generator.md](verification/artifacts/m0/t10-s02-synthetic-dicom-generator.md)）、`CVNA-M0-T10-S03` SP0 汇总与 ADR 签署已完成（`SP0 = Pass（带条件）`，ADR-011~021 全部 `Accepted`，11 份 `docs/decisions/` 签署记录，PRD §3 与 `07 §4.6` 同步，证据见 [t10-s03-sp0-adr-signoff.md](verification/artifacts/m0/t10-s03-sp0-adr-signoff.md)），尚无业务功能源码；`E0 = Pass` 于 2026-12-29、`SP0 = Pass（带条件）` 于 2026-12-31 通过；`M0`–`M9` 准出 `0/10`；100 项主任务中 `CVNA-M0-T01`、`CVNA-M0-T02`、`CVNA-M0-T03`、`CVNA-M0-T04`、`CVNA-M0-T05`、`CVNA-M0-T06`、`CVNA-M0-T07`、`CVNA-M0-T08`、`CVNA-M0-T09` 为 `Done`/`100%`（其中 `CVNA-M0-T09` 的 `S01`–`S04` 全部完成、父任务按双 Spike 全量 AND 为 `1/1/1/1`/`100%`）、`CVNA-M0-T10` 进行中（`S01`、`S02`、`S03` 完成、父任务全量 AND 仍为 `0/0/0/0`/`0%`）、90 项 `未开始`；366 项子任务中 `CVNA-M0-T01-S01`、`S02`、`S03`、`CVNA-M0-T02-S01`、`CVNA-M0-T02-S02`、`CVNA-M0-T02-S03`、`CVNA-M0-T02-S04`、`CVNA-M0-T03-S01`、`CVNA-M0-T03-S02`、`CVNA-M0-T03-S03`、`CVNA-M0-T03-S04`、`CVNA-M0-T04-S01`、`CVNA-M0-T04-S02`、`CVNA-M0-T04-S03`、`CVNA-M0-T05-S01`、`CVNA-M0-T05-S02`、`CVNA-M0-T05-S03`、`CVNA-M0-T05-S04`、`CVNA-M0-T06-S01`、`CVNA-M0-T06-S02`、`CVNA-M0-T06-S03`、`CVNA-M0-T06-S04`、`CVNA-M0-T07-S01`、`CVNA-M0-T07-S02`、`CVNA-M0-T07-S03`、`CVNA-M0-T07-S04`、`CVNA-M0-T08-S01`、`CVNA-M0-T08-S02`、`CVNA-M0-T08-S03`、`CVNA-M0-T08-S04`、`CVNA-M0-T09-S01`、`CVNA-M0-T09-S02`、`CVNA-M0-T09-S03`、`CVNA-M0-T09-S04`、`CVNA-M0-T10-S01`、`CVNA-M0-T10-S02`、`CVNA-M0-T10-S03`、`CVNA-M0-T10-S04` 已完成、328 项 `未开始`；真实软件缺陷 `0` 个）
- **项目名称：** CloudVNA（Vendor Neutral Archive）

本包包含外部《ImagingFlow Gateway V1.1.0 升级开发指南》原文、Cloud VNA 五份架构与实施设计文档，以及 `docs/dev/` 下九份研发与交付过程治理文档。

## 1. 核心边界

- ImagingFlow Gateway 是独立产品，可不连接 Cloud VNA 独立运行。
- 普通 DICOM 节点转发不需要 Cloud VNA mTLS 或 Storage Commitment（SC）。
- 只有 Gateway 推送到 Cloud VNA 的路径 B 链路，才启用 Cloud VNA mTLS、Storage Commitment、`StudyTransferClosed` 和 Manifest Finalization；普通 PACS 转发（路径 A）的投递与 Spool 生命周期绝不受 SC 状态牵连。
- Cloud VNA 是 Gateway 的可选目标，不是 Gateway Core 的依赖。
- Cloud VNA 生产 SC 放行按 `G-SC-SITE` **逐站点独立放行**（11 项核验 `SITECHECK-01`–`11` + 五项签署）；放行规则核验在 `M6` 正式执行并在 `X6` 统一核验，单个申请站点未通过 `G-SC-SITE` 不阻塞 `X6` MVP 准出，但未放行站点必须系统级强制 `SiteStorageCommitmentEnabled=false`、`rehearsalOnly=true` 并标识“SC 预演未放行”；所有试点目标站点必须在 `X9` 前通过 `G-SC-SITE`。
- 唯一里程碑顺序为 `M0`–`M9` 严格串行：准入 `E(n+1)` 硬依赖准出 `X(n)=Pass`（`ConditionalPass` 不解锁下游业务编码）；`MVP` = `X6=Pass`（满足 PRD §16.2 DoD），`医院生产试点` = `X9=Pass`（满足 PRD §16.3 DoD）。

### 1.1 产品定位（V1.0 基线裁定）

1. **核心定位**：Cloud VNA 是**非诊断用途**的医学影像归档与科研数据服务平台（VNA + 影像数据服务层），运行在现有 PACS/RIS/HIS/影像设备之上，**不替代 PACS，也不提供临床诊断功能**（不自研诊断级 Viewer、不做 AI 诊断、不替代诊断工作流；OHIF 仅用于授权浏览）。权威出处：[PRD §2.1–§2.2](ImagingFlow_Cloud_VNA_Architecture_PRD_V1.2.0.md)。
2. **数据使用治理**：医院伦理/数据治理审批属于**数据使用授权**，仍须按 [03](dev/03_里程碑产物验证与输出文档规范.md) M8/M9 要求取得书面批准；适用数据保护法规与合同义务仍须履行。
3. **表述红线**：不得虚假宣称“绝对匿名”或无事实依据的合规认证（`ADR-012`、[07 §4.3](dev/07_风险登记与ADR关闭计划.md)）；去标识声明限定 DICOM PS3.15 Profile/Option，且 PS3.15 Annex E 明示属性去标识不保证信息对象完全匿名：<https://dicom.nema.org/medical/dicom/current/output/chtml/part15/chapter_E.html>。
4. **变更触发**：未来若新增诊断用途或分析/解释功能，必须走 `CR-Scope` + `CR-ADR` 重新评估。

### 1.2 与外部《ImagingFlow Gateway V1.1.0 升级开发指南》的关系

- [ImagingFlowGateway_V1.1.0_Upgrade_Guide.md](ImagingFlowGateway_V1.1.0_Upgrade_Guide.md) 是外部独立产品（ImagingFlow Gateway）的指南原文，本仓**保持原文件字节与 SHA-256 不变**，严禁手改本地 Guide 冒充外部新版。
- 该 Guide 与本基线存在 8 项待对齐差异（接口层级、mTLS 与 DIMSE TLS 分离、Role Selection 与反向关联参数、禁止 HTTPS 拉取置 `Committed`、`ManifestFinalized` 条件、整包发布门禁与 `G-SC-SITE` 解耦、共享 Spool 清理联锁、任务号段表述），权威差异说明见 [Roadmap §13.3](CloudVNA_Development_Roadmap_V1.3.0.md) 第 13.3 节，闭环跟踪与关闭判据见 [07 §6](dev/07_风险登记与ADR关闭计划.md)。
- Gateway 仓内的正式任务号段建议为 `V11-CVNA-001`–`V11-CVNA-012`（或维护者登记的其他确定号段），**未经 Gateway 维护者书面确认，不声称这些 ID 已被预留**；`V11-001`–`V11-010` 已被 Gateway 既有事项占用。

## 2. 版本说明与基线规则

1. **架构基线统一标识**为 `CVNA-ARCH-1.2.1`（替代早期文档中的 `V1.2.0` 基线号写法）。
2. **文件名保留历史版本号不变**（`V1.2.0` / `V1.3.0`），以避免破坏跨文档相对链接；**文档内部版本号**按修订递增（PRD/MT/ING/SC 为 `V1.2.1`，Roadmap 为 `V1.3.1`，`docs/dev/` 九份文档均为 `V1.0.0`）。
3. **废止“附录优先于正文”**：各文档附录（含 PRD 附录 A 旧路径映射）仅作历史追溯与查阅辅助，权威规范以正文、Accepted ADR 与上述优先级规则为准。
4. 冲突裁决优先级（PRD §1.1）：法律法规/DICOM 标准 > Accepted ADR > PRD > Roadmap > 三份专项（MT/ING/SC） > `docs/dev` 过程治理文档。
5. 文档包内每个主题只有一个权威定义位置；同一规则不在多处重复定义，其他文档只允许引用编号或链接。

## 3. 文档清单与版本表

### 3.1 外部参考文档（不修改）

| 文件 | 文档自身版本 | 基线/状态说明 |
|---|---|---|
| [ImagingFlowGateway_V1.1.0_Upgrade_Guide.md](ImagingFlowGateway_V1.1.0_Upgrade_Guide.md) | 外部 `V1.1.0` | 外部原文，未修改；差异见 Roadmap §13.3 与 `07` §6 |

### 3.2 Cloud VNA 架构与实施设计文档

| 文档 | 内部版本 | 架构基线 | 核心职责 |
|---|---|---|---|
| [ImagingFlow_Cloud_VNA_Architecture_PRD_V1.2.0.md](ImagingFlow_Cloud_VNA_Architecture_PRD_V1.2.0.md) | `V1.2.1` | `CVNA-ARCH-1.2.1` | 产品需求、范围 MoSCoW、14 模块与 5 Host、ADR-001~021 总表（§3）、协议与状态机、NFR、MVP/试点 DoD |
| [CloudVNA_MultiTenant_Implementation_Plan_V1.2.0.md](CloudVNA_MultiTenant_Implementation_Plan_V1.2.0.md) | `V1.2.1` | `CVNA-ARCH-1.2.1` | 多租户隔离、RLS、BYOS/StorageProfile、配额与 `TC-MT-*` 权威定义 |
| [CloudVNA_DICOM_Ingestion_Implementation_Plan_V1.2.0.md](CloudVNA_DICOM_Ingestion_Implementation_Plan_V1.2.0.md) | `V1.2.1` | `CVNA-ARCH-1.2.1` | mTLS 机器接入、两阶段上传、`close` 冻结、Manifest 状态机与 `TC-ING-*`/`TC-MAN-*` 权威定义 |
| [CloudVNA_Storage_Commitment_Design_V1.2.0.md](CloudVNA_Storage_Commitment_Design_V1.2.0.md) | `V1.2.1` | `CVNA-ARCH-1.2.1` | DIMSE SC 正向/反向 Role Selection、Level 2 Full 验证、正交状态机、Spool C1–C4、`G-SC-SITE` 与 `TC-SC-*` 权威定义 |
| [CloudVNA_Development_Roadmap_V1.3.0.md](CloudVNA_Development_Roadmap_V1.3.0.md) | `V1.3.1` | `CVNA-ARCH-1.2.1` | 唯一 `M0`–`M9` 串行门禁路线图、`E0`–`E9`/`X0`–`X9` 准入准出、每里程碑目标/产物/验证/未来输出文档/回退、外部 Guide 差异 |

### 3.3 研发与交付过程治理文档（`docs/dev/`）

| 文档 | 版本 | 核心职责（唯一权威范围） | 不承担的职责（指向其他文档） |
|---|---|---|---|
| [01_研发总体计划与工程规范.md](dev/01_研发总体计划与工程规范.md) | `V1.0.0` | 串行门禁研发纪律、MoSCoW 与 `P0–P3` 分离、5 Host/14 模块工程结构、分支/提交/评审/编码/EF 迁移规范、依赖安全、契约消费、DoR/DoD | 具体用例步骤（见 02）、逐任务状态（见 04） |
| [02_测试与验证总体计划.md](dev/02_测试与验证总体计划.md) | `V1.0.0` | 测试分层与环境矩阵、合成测试数据规范、非 MT/ING/SC 家族测试用例**逐条权威定义**（MT/STO/PKI/SEC/RET/DWEB/QR/EXP/OPS）、NFR-01~09 验证方案、质量准出指标 | `TC-ING-*`/`TC-MAN-*` 定义（见 ING §9.4）；`TC-SC-*` 定义（见 SC §11.2）；里程碑报告模板路径（见 03） |
| [03_里程碑产物验证与输出文档规范.md](dev/03_里程碑产物验证与输出文档规范.md) | `V1.0.0` | 产物四分法、命名/哈希/证据 Manifest 规范、`M0`–`M9` 每个里程碑的交付产物、验证活动、未来输出文档清单、准出核对表、签署与回退规则、契约包与 DCS 演进 | 实时任务进度（见 04）；TC 逐条预期（见 02/ING/SC） |
| [04_工作台账与任务分解.md](dev/04_工作台账与任务分解.md) | `V1.0.0` | 主任务层唯一权威台账：台账字段字典与状态/进度机械计算规则、M0–M9 各 10 项共 100 项主任务台账、任务依赖 DAG、Spike 与 `G-SC-SITE` 工作包、`XGW-001`–`012` 外部任务表、角色分工（角色级，未虚构人名） | 子任务拆分与子任务级进度（见 08/09）；进度公式与周报模板（见 05）；变更审批流（见 05） |
| [05_进度跟踪与变更控制.md](dev/05_进度跟踪与变更控制.md) | `V1.0.0` | 进度唯一口径与当前基线值、红黄绿预警规则（非工期导向）、例会/评审节奏与报告模板、CR 类型/字段/审批矩阵、契约兼容与 `schemaVersion` 规则、CR 台账（当前为空） | 缺陷 SLA（见 06）；ADR 细节验证归属（见 07） |
| [06_缺陷管理与BUG修复流程.md](dev/06_缺陷管理与BUG修复流程.md) | `V1.0.0` | 与 Gateway 对齐的 `P0–P3` 严重度与示例、SLA 响应/缓解政策、缺陷状态机与字段字典、修复闭环/回归/RCA 规范、当前真实缺陷台账（0 项）与空白缺陷单模板 | 未发生的设计假设与外部风险（见 07）；需求优先级（MoSCoW，见 01） |
| [07_风险登记与ADR关闭计划.md](dev/07_风险登记与ADR关闭计划.md) | `V1.0.0` | 风险评级与处置流程、`R-001`–`R-021` 初始风险台账、ADR 生命周期与 ADR-011~021 签署/验证两层关闭计划、ADR 签署模板（未代签）、外部 Upgrade Guide 8 项差异闭环台账 | 已发生软件缺陷（见 06）；实时任务状态（见 04） |
| [08_里程碑子任务分解与依赖关系.md](dev/08_里程碑子任务分解与依赖关系.md) | `V1.0.0` | 子任务编号 `CVNA-M<x>-T<nn>-S<kk>`、单一职责与规模/大模型上下文预算硬约束、M0–M9 共 366 项子任务的职责边界与完成判据、里程碑/任务/子任务三级依赖（隐含门禁 + 跨任务 FS 映射） | 子任务实时进度（见 09）；主任务定义与门禁（见 04/05） |
| [09_子任务进度表.md](dev/09_子任务进度表.md) | `V1.0.0` | 子任务层实时进度唯一维护点：状态/C1–C4/进度/最近更新/证据与阻塞说明、父任务 AND roll-up 规则、每次子任务完成的同步更新清单、里程碑子任务汇总与 366 行进度明细、更新记录模板 | 主任务唯一台账（见 04）；门禁状态机（见 05）；子任务拆分定义（见 08） |

> 原 `docs/dev/README.md` 的导航、事实基线与维护规则已合并入本文件，该重复文件已删除（详见 §6 第 1 条）。

## 4. 文档权威边界、阅读顺序与冲突裁决

### 4.1 推荐审阅顺序（`E0` 准入评审前）

1. 本文件 → [PRD](ImagingFlow_Cloud_VNA_Architecture_PRD_V1.2.0.md)（产品边界、14 模块、ADR-001~021、协议与 NFR 基线）。
2. [Roadmap](CloudVNA_Development_Roadmap_V1.3.0.md)（唯一 `M0`–`M9` 顺序、门禁规则、100 项任务范围、与外部 Guide 的 8 项差异）。
3. 三份专项：[MT](CloudVNA_MultiTenant_Implementation_Plan_V1.2.0.md)、[ING](CloudVNA_DICOM_Ingestion_Implementation_Plan_V1.2.0.md)、[SC](CloudVNA_Storage_Commitment_Design_V1.2.0.md)。
4. 过程治理：`01`（怎么写代码）→ `02`（怎么测与验收）→ `03`（每里程碑交什么、出什么文档、怎么签）→ `04`（谁做什么、前置依赖与当前状态）→ `08`（每项主任务拆成哪些单一职责子任务、子任务依赖与规模边界）→ `09`（子任务当前进度，每完成一个子任务即同步更新并回写 `04`）→ `05`（怎么报进度与提变更）→ `06`（出缺陷怎么办）→ `07`（风险、ADR 关闭与外部差异闭环）。

### 4.2 `docs/dev` 内部冲突裁决规则

沿用 PRD §1.1 总优先级（法律法规/DICOM 标准 > Accepted ADR > PRD > Roadmap > 三份专项 > `docs/dev` 过程治理文档）。在 `docs/dev` 内部：

- **流程与字段规则**：以各文件“核心职责”列为准，不跨文件重复定义同一字段的枚举值。
- **任务名称与里程碑顺序**：任务名称/范围与 [Roadmap](CloudVNA_Development_Roadmap_V1.3.0.md) 第 3–12 节保持一致；`04` 是**主任务**实时状态、前置依赖、证据链接的唯一维护点，`09` 是**子任务**实时状态的唯一维护点（每完成一个子任务同步更新 `09` 并按 `09 §2.2` roll-up 回 `04`），Roadmap 不记录实时完成状态。
- **测试用例定义**：每个 `TC-XXX-nnn` 只有一个权威定义位置（见 [02 §3.1 权威定义位置总表](dev/02_测试与验证总体计划.md)），其余文档只能引用编号，不得另写冲突的预期。
- **里程碑未来输出文档路径**：以 Roadmap 第 3–12 节“未来输出文档”列出的路径为必交项；[03](dev/03_里程碑产物验证与输出文档规范.md) 为其超集（明确区分“Roadmap 必交”与“规范补充”），二者增删必须同步走 `CR-Gate` 或 `CR-Baseline`。

## 5. 当前真实进度与基线事实

| 维度 | 当前真实值 | 核验依据 |
|---|---|---|
| 源码与工程 | 0 个业务功能源码；已有 5 个 Host 骨架项目、56 个模块层项目（14 模块×4 层）、1 个基础设施项目（`CloudVNA.Infrastructure`）、基线迁移与 RLS 策略迁移及 `events` schema Outbox/Inbox、`audit` schema 只追加表迁移（`InitialTenancyBaseline` + `AddTenantRlsPolicies` + `AddEventsOutboxInbox` + `AddAuditLogAppendOnly`，覆盖全部当前租户表、事件表与审计表）、租户基线实体、事务级 `SET LOCAL` 上下文原语（`TenantRlsSession`）、角色 bootstrap 脚本（`scripts/postgres/bootstrap-rls-roles.sql`）、RLS 自检原语（`RlsReadinessCheck`）与会话级设置拦截器（`TenantRlsCommandInterceptor`）、Outbox/Inbox 实体、`TransactionalEventWriter` 同事务写入原语、`OutboxEnvelope` 分发信封、`OutboxDispatcher` 轮询/租约抢占/退避与死信原语（含 `TC-MT-017` 安全守卫与告警回调）、`InboxConsumer` 幂等消费原语、`AuditLog` 只追加实体、`AuditWriter` 哈希链写入原语、`AuditIntegrityVerifier` 链完整性校验原语、1 个架构测试项目（52 条架构测试，含 SP0-A/SP0-B/SP0-C 隔离与版本锁定断言）、1 个 RLS 原语与迁移回归集成测试项目（`CloudVNA.RlsPrimitiveTests`，10 条 `TC-MT-001`–`TC-MT-006` 测试 + 2 条迁移重复/回滚/空上下文启动回归 + 7 条租户上下文合同测试 + 1 条真实 PG 租户拦截集成测试 + 3 条 `TC-MT-003`–`TC-MT-005` 原语级拦截器测试 + 3 条 Outbox/Inbox 迁移与原语测试 + 4 条 Outbox 轮询分发、Inbox 幂等消费与租户上下文恢复测试 + 4 条 Audit 只追加与哈希链测试 + 4 条 `TC-MT-017`/并发/崩溃原语测试，共 38 条，一次性 PostgreSQL 16 脚本 `scripts/postgres/run-rls-primitive-tests.sh`）、CI 工作流（`.github/workflows/ci.yml`：PR 触发的 build/format/unit-tests/architecture-tests 4 作业；`.github/workflows/security.yml`：secret-scan / sast / dependency-vulnerability 3 作业）、安全扫描配置与门禁脚本（`.gitleaks.toml`、`.semgrep/security.yml`、`.security/exceptions.json`、`scripts/ci/evaluate-security-findings.py`、`tests/.editorconfig`）、SBOM 与契约校验工作流（`.github/workflows/sbom-contracts.yml`：sbom / contract-validation 作业）与脚本（`scripts/ci/verify-sbom.py`、`scripts/ci/check-contracts.py`）、隔离 SP0-A 工程与依赖锁（`spikes/sp0-a-sc/Sp0A.Spike.csproj`、`spikes/sp0-a-sc/packages.lock.json`：`fo-dicom 5.2.6` + 12 个传递依赖）及 DICOM TLS 测试夹具脚本与规格（`spikes/sp0-a-sc/fixtures/tls-fixture.json`、`spikes/sp0-a-sc/scripts/generate-tls-fixtures.sh`、`spikes/sp0-a-sc/scripts/verify-isolation.sh`）、隔离 SP0-C 版本锁定/静态服务/最小 DICOMweb mock 工程（`spikes/sp0-c-ohif/version.lock.json`、`scripts/fetch-ohif.sh`、`static_server.py`、`mock_dicomweb.py`、`scripts/run-sp0c-s01.sh`、`scripts/verify_s01.py`、`scripts/verify-isolation.sh`；`vendor/` 已 gitignore）、隔离 SP0-D Q/R over DICOM TLS Spike 工程（`spikes/sp0-d-qr/Sp0D.Spike.csproj`、`QrModel.cs`、`QrScp.cs`、`ClientRunner.cs`、`Program.cs`、`fixtures/tls-fixture.json`、`scripts/generate-tls-fixtures.sh`、`scripts/run-sp0d-poc.sh`、`scripts/verify_s03.py`、`scripts/verify-isolation.sh`；`.tls-fixtures/` 已 gitignore）、治理配置（`.github/pull_request_template.md`、`.github/CODEOWNERS`、`.github/branch-protection.main.json`、`scripts/ci/check-governance-config.py`、`scripts/ci/apply-branch-protection.sh`；本地校验通过，远端 `main` 分支保护已生效：`protected=true`、9 必需检查绑定、`enforce_admins=true`）与单元测试项目（`tests/unit/CloudVNA.UnitTests`，3 条纯领域测试）、依赖图导出脚本（`scripts/export-dependency-graph.py`）及工程配置、分型租户上下文接口契约与上下文解析/拦截器（`ITenantContext`、HTTP/Worker/Platform 解析、DbContext 租户守卫）；已导出依赖图（61 节点/111 边、无环）与 X0 ④ 架构骨架证据；Git 历史为 `a7458ac`（初始）→ `3ec63ce`（架构基线与 `docs/dev` 文档）→ `4fd874b`（产品定位修订）→ `e5e4bd8`（合并重复文档导航、修订一致性错误）→ `71c68fe`（新增子任务分解 `08` 与子任务进度表 `09`）→ `437ed27`（更新 README 基线记录）→ `c3a22c0`（个人开发者模式与角色登记）→ `e7fcd44`（M0-T01 工程配置基线）→ `e5a0c14`（M0-T02-S01 5 Host 骨架）→ `085c56d`（M0-T02-S02 14 模块四层骨架）→ `d8f20f9`（M0-T02-S03 架构依赖测试）→ `12802d0`（M0-T02-S04 依赖图与 X0 ④ 证据）→ `5fc8062`（M0-T03-S01 DbContext 与租户基线模型）→ `d0841d3`（M0-T03-S02 PG 迁移链与租户 RLS 策略及 SET LOCAL 上下文）→ `2998d0a`（M0-T03-S03 TC-MT-001–006 原语测试与首跑留痕）→ `eaf4b31`（M0-T03-S04 迁移回归与 X0 证据链接汇总）→ `3c64ec6`（M0-T04-S01 分型租户上下文接口与 fail-closed 契约）→ `fec0478`（M0-T04-S02 租户上下文解析与 DbContext 拦截器）→ `13e0a91`（M0-T04-S03 原语级拦截器测试与上下文隔离证据）→ `927c32d`（M0-T05-S01 建立 events Outbox/Inbox 表与事务写入原语）→ `2fa130f`（M0-T05-S02 实现 Outbox 轮询分发与 Inbox 幂等消费）→ `f891c9b`（M0-T05-S02 补归档专项日志与 TRX）→ `006adba`（M0-T05-S03 实现 Audit 只追加表、禁改触发器与哈希链原语）→ `3eeb216`（M0-T05-S04 完成 TC-MT-017 与并发崩溃原语测试及 X0 证据）→ `a1ab8ef`（M0-T06-S01 建立 GitHub Actions 基础 CI 流水线）→ `e2444ab`（M0-T06-S02 接入 CI 安全扫描与依赖漏洞/密钥门禁）→ `f2c6a57`（M0-T06-S03 接入 SBOM 与契约校验门禁）→ `f47eb95`（M0-T06-S04 分支保护/PR 模板治理配置；远端 `main` 已推送，3 工作流/9 检查全通过，分支保护已生效），`docs/` 已纳入版本控制 | `git log` 与工作区状态 |
| 里程碑准出 | **1 / 10 `Pass`**（`M0` 已通过 `X0`；`M1`–`M9` 未准出）；`E0 = Pass` 于 2026-12-29 通过，`SP0 = Pass（带条件）` 与 `X0 = Pass` 于 2026-12-31 通过，`M0` 阶段 `通过(Pass)`（[m0-gate-review.md](verification/m0-gate-review.md#x0-signoff)）；`E1` 待评审 | [Roadmap](CloudVNA_Development_Roadmap_V1.3.0.md)、[05 §3.4](dev/05_进度跟踪与变更控制.md) |
| 主台账任务 | **100 项**：`CVNA-M0-T01`、`CVNA-M0-T02`、`CVNA-M0-T03`、`CVNA-M0-T04`、`CVNA-M0-T05`、`CVNA-M0-T06`、`CVNA-M0-T07`、`CVNA-M0-T08`、`CVNA-M0-T09`、`CVNA-M0-T10` 为 `Done`/`100%`（证据已填；`CVNA-M0-T09` 双 Spike 全量 AND 父任务 C1–C4 = `1/1/1/1`/`100%`；`CVNA-M0-T10` 的 `S01`–`S04` 全部完成、父任务全量 AND `2/2/2/2`/`100%`），90 项 `未开始`/`0%`，`Done` 计数 = 10 | [04 工作台账](dev/04_工作台账与任务分解.md) |
| 子任务 | **366 项**：`CVNA-M0-T01-S01`、`S02`、`S03`、`CVNA-M0-T02-S01`、`CVNA-M0-T02-S02`、`CVNA-M0-T02-S03`、`CVNA-M0-T02-S04`、`CVNA-M0-T03-S01`、`CVNA-M0-T03-S02`、`CVNA-M0-T03-S03`、`CVNA-M0-T03-S04`、`CVNA-M0-T04-S01`、`CVNA-M0-T04-S02`、`CVNA-M0-T04-S03`、`CVNA-M0-T05-S01`、`CVNA-M0-T05-S02`、`CVNA-M0-T05-S03`、`CVNA-M0-T05-S04`、`CVNA-M0-T06-S01`、`CVNA-M0-T06-S02`、`CVNA-M0-T06-S03`、`CVNA-M0-T06-S04`、`CVNA-M0-T07-S01`、`CVNA-M0-T07-S02`、`CVNA-M0-T07-S03`、`CVNA-M0-T07-S04`、`CVNA-M0-T08-S01`、`CVNA-M0-T08-S02`、`CVNA-M0-T08-S03`、`CVNA-M0-T08-S04`、`CVNA-M0-T09-S01`、`CVNA-M0-T09-S02`、`CVNA-M0-T09-S03`、`CVNA-M0-T09-S04`、`CVNA-M0-T10-S01`、`CVNA-M0-T10-S02`、`CVNA-M0-T10-S03`、`CVNA-M0-T10-S04` 为 `Done`/`100%`（真实证据链接已填），328 项 `未开始`/`0%`/证据 `—`，`Done` 计数 = 38 | [08 子任务分解](dev/08_里程碑子任务分解与依赖关系.md)、[09 子任务进度表](dev/09_子任务进度表.md) |
| 跨仓外部任务 | `XGW-001`–`XGW-012` 全部 `未开始`（外部协同确认状态：未确认） | [04 外部任务表](dev/04_工作台账与任务分解.md) |
| 已登记真实软件缺陷 | **0 个**（未编码，无真实软件运行缺陷；本套文档只定义缺陷流程、字段与空台账） | [06 缺陷管理](dev/06_缺陷管理与BUG修复流程.md) |
| 风险登记 | `R-001`–`R-021` 共 21 项已识别设计/外部/合规风险，初始状态均为 `Open` | [07 风险与 ADR](dev/07_风险登记与ADR关闭计划.md) |
| ADR 状态 | ADR-001~010 保留 `Accepted`；ADR-011~021 为 `Proposed`（`E0` 已通过；待 `X0` 前按 [07 §4](dev/07_风险登记与ADR关闭计划.md) 处置为 `Accepted` 或明确不采纳） | [PRD §3](ImagingFlow_Cloud_VNA_Architecture_PRD_V1.2.0.md) |

> 任何文档、汇报或演示若声称“已完成某里程碑”“部分业务已编码”“已有缺陷修复闭环”，均与本基线冲突，属于无效或伪造陈述。

## 6. 文档审核与修订记录（2026-12-29）

**文件去留结论**：删除重复文件 `docs/dev/README.md`（内容已合并入本文件 §3.3、§4、§5、§7）；其余文档全部保留，原因如下：

- 五份设计文档各承载唯一权威内容（PRD 产品与 ADR 总表、MT/ING/SC 三组共 60 个 TC 权威定义、Roadmap 里程碑与必交输出清单），删除任一将破坏唯一权威与既有引用。
- 外部《ImagingFlowGateway_V1.1.0_Upgrade_Guide.md》是 `GUIDE-DIFF-1`–`8` 差异闭环的对照基准且受 SHA-256 锚定，不属于可删除文件。

| 编号 | 发现的问题/错误 | 涉及文档 | 错误/问题原因 | 修订方法与结果 |
|---|---|---|---|---|
| 1 | `docs/README.md` 与 `docs/dev/README.md` 重复维护文档清单、版本表、阅读顺序、冲突优先级与定位说明 | `docs/README.md`、`docs/dev/README.md`、`docs/dev/03`、`docs/dev/07`、PRD | 两处导航分别维护，内容已出现计数与事实不同步 | 将 `docs/dev/README.md` 的职责分工、阅读顺序、冲突裁决、外部 Guide 关系、真实基线事实与维护规则合并进本文件；删除 `docs/dev/README.md`；同步更新所有指向它的链接与说明 |
| 2 | 声称“`docs/` 尚未提交、仓库仅有初始提交 `a7458ac`” | PRD §1.2、`docs/dev/README.md` | 事实过期：后续已产生提交 `3ec63ce`、`4fd874b`，`docs/` 已提交 | 改为当前真实的提交历史与“`docs/` 已纳入版本控制”；源码/迁移仍为 0 的事实不变（见 §5） |
| 3 | `07` §4.3 标题写 `ADR-011～ADR-016`，但该节实际包含 `ADR-011`～`ADR-021` 共 11 张评审卡 | `docs/dev/07` | 标题范围未随 ADR 卡扩充同步更新，与第 4 节标题、正文“11 张卡”矛盾 | 标题更正为 `ADR-011～ADR-021 逐项评审卡` |
| 4 | `02` 头部引用“PRD（§17 NFR、§11 DICOMweb）” | `docs/dev/02` | PRD 没有 §17，NFR 位于 PRD §15.4；属于不存在的节号引用 | 更正为“PRD（§15.4 NFR、§11 DICOMweb）” |
| 5 | `07` 头部引用“Roadmap（§M0、…）” | `docs/dev/07` | `§M0` 不是有效章节号（Roadmap 的 M0 是第 3 节） | 更正为“Roadmap（M0 章节、…）” |
| 6 | 索引元数据行 `- **NAME** CloudVNA (Vendor Neutral Archive)` 格式混用、字段名不规范 | `docs/README.md` | 早期草稿英文字段未随文档中文化统一 | 更正为 `- **项目名称：** CloudVNA（Vendor Neutral Archive）` |
| 7 | 文档总数仍写“八份研发与交付过程治理文档 / `docs/dev/` 八份 / 基线文档 5+8 份” | `docs/README.md`、`docs/dev/03` | 删除重复的 `docs/dev/README.md` 后计数过期 | 当次统一更新为七份，`03` 两处更新为 7 份与 5+7 份；新增 `08`/`09` 后再次同步为九份与 5+9 份（见第 9 条） |
| 8 | 原索引 §5“非 dev 文档去留评估…本轮不移除任何文件”与一次性过程说明 | `docs/README.md` | 属于任务过程自述，不是长期有效的文档规则；且“不移除任何文件”已与本次合并删除矛盾 | 以本节“文档审核与修订记录”替代原 §5，保留去留结论与修订依据；`docs/README.md` 移除一次性“本轮审核修订”过程说明，其他文档保留该行作为修订日期说明（不构成规范） |
| 9 | 里程碑规划只有 100 项主任务粒度，缺少可执行子任务列表、子任务依赖与子任务级进度同步机制；文档计数仍为七份 | `docs/dev/08`、`docs/dev/09`、`docs/README.md`、`docs/dev/04`、`docs/dev/05`、`docs/dev/03` | 主任务粒度不足以约束单次执行规模与大模型上下文，且无法按子任务同步更新进度 | 新增 `08`（366 项单一职责子任务、依赖与规模/上下文硬约束）与 `09`（子任务进度唯一维护点与 `04` roll-up 规则）；同步 `docs/README.md`、`04`、`05`、`03` 的导航、计数与进度口径 |
| 10 | 角色独立性条款（QA 不得自签、P0/P1 不得自关、PR 作者不得自批、CR 回避规则）与个人开发者一人多岗的事实冲突，按原条款无法完成 `E0` 与后续门禁签署 | `docs/dev/04`、`01`、`03`、`05`、`06` | 原条款假设团队多人，未定义单人团队合法路径，易诱发虚构复核人或自相矛盾阻塞 | 加入“个人开发者模式（一人多岗）”条款：`R01`–`R26` 由同一自然人以代号 `Hansen` 登记并帽权分离；以 CI 自动化门禁、逐项自检证据与“个人开发者自评”标注替代独立复核；外部角色（`R27`/`R28`、Gateway 会签）仍由外部本人签署；六条红线、`P0/P1=0`、Must `TC` 100% 与运行时防自批/双人审批不豁免 |
| 11 | E0 准入评审未实际举行与签署；PRD §1.2 记录的 Node 版本、Gateway 工作副本状态与实测不符 | `docs/verification/m0-gate-review.md`、`docs/README.md`、`docs/dev/03`、`04`、`05`、`09`、PRD §1.2 | 角色以代号登记完成、PG16 镜像与 Gateway `v1.0.0` 实测核实后，`E0` 已具备准入条件；环境事实需与实测一致 | 新增真实 `E0` 评审单（`E0 = Pass`，2026-12-29；个人开发者按角色帽权签署，无第二人独立复核；外部角色留白不代签），同步 `04 §4.1`、`05 §1.3/§3.4`、`03`、`09` 与 `README` 门禁状态；修正 PRD §1.2 的 Node 版本为 `v24.24.0`、PG16 镜像 digest 与 Gateway 本地副本的实际 SHA；`SP0`/`X0` 仍未举行、不预填 |
| 12 | 无法验证 `M0` 首个可执行子任务的实际环境输入；工具链版本仅散落在评审单中，无独立可复核证据 | `docs/verification/artifacts/m0/toolchain-inventory.md`、`docs/dev/09`、`docs/dev/04`、`docs/dev/05`、`docs/README.md`、PRD §1.2 | 执行 `CVNA-M0-T01-S01` 时必须对 `.NET 10 SDK`、Docker、PG16 镜像、DCMTK 3.6.6 逐项实测并留存命令与版本 | 生成工具链与版本约束盘点证据（含命令、实测版本、与 `E0` 条件逐项对照、已知缺口 `stgcmts`/CI/Node）；`09` 将 `CVNA-M0-T01-S01` 置为 `Done`/`100%` 并回填证据链接，`04` 父任务 `CVNA-M0-T01` 按 AND roll-up 置 `进行中`/`0%`；重算 `09` 汇总与 `05` 基线表 |

## 7. 文档维护规则

1. 文档修改必须通过 PR 评审，并按 [05 变更控制](dev/05_进度跟踪与变更控制.md) 判断是否需要 `CR-Scope`/`CR-Gate`/`CR-ADR`/`CR-Interface`/`CR-Baseline`。
2. 修改基线版本号时同步检查各文件头部“内部版本/基线号”与本文件版本表；文件名保持现状不改（避免破坏跨文档相对链接）。
3. **禁止**创建占位空目录、空报告或伪造签署文件来“预先满足”里程碑未来输出文档要求；未来文档只在对应里程碑真实执行时产出并附可核验证据。未来路径（`docs/verification/`、`docs/dcs/`、`docs/ops/`、`docs/security/`、`docs/user-guide/`、`docs/pilot/`、`docs/decisions/`、`contracts/`、`spikes/`、`deploy/` 等）仅以反引号规范约定，不预创建、不写成可点击链接。
4. 删除或合并文件前必须先确认其内容已被唯一权威文档覆盖、同步更新全部引用；涉及权威定义迁移的按 [05](dev/05_进度跟踪与变更控制.md) 走 `CR-Baseline`。

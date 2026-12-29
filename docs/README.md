# Cloud VNA 架构基线与研发过程治理文档包

- **架构基线标识：** `CVNA-ARCH-1.2.1`
- **修订日期：** 2026-12-29
- **本轮审核修订：** 2026-12-29 产品定位审核修订（明确非诊断用途定位；`E0` 签署前基线评审修订，定位裁定见 docs/README §1.1）
- **当前状态：** 架构与过程治理设计基线（本次仅修订/编制 Markdown 设计文档，**不编码**；`M0`–`M9` 均未启动准出，任务 `0%`/`未开始`，真实软件缺陷 `0` 个）
- **NAME** CloudVNA (Vendor Neutral Archive)

本包包含外部《ImagingFlow Gateway V1.1.0 升级开发指南》原文、Cloud VNA 五份架构与实施设计文档（统一修订版），以及 `docs/dev/` 下八份研发与交付过程治理文档。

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

## 2. 版本说明与基线规则

1. **架构基线统一标识**为 `CVNA-ARCH-1.2.1`（替代早期文档中的 `V1.2.0` 基线号写法）。
2. **文件名保留历史版本号不变**（`V1.2.0` / `V1.3.0`），以避免破坏跨文档相对链接；**文档内部版本号**按修订递增（PRD/MT/ING/SC 为 `V1.2.1`，Roadmap 为 `V1.3.1`，`docs/dev/` 八份文档均为 `V1.0.0`）。
3. **废止“附录优先于正文”**：各文档附录（含 PRD 附录 A 旧路径映射）仅作历史追溯与查阅辅助，权威规范以正文、Accepted ADR 与上述优先级规则为准。
4. 冲突裁决优先级（PRD §1.1）：法律法规/DICOM 标准 > Accepted ADR > PRD > Roadmap > 三份专项（MT/ING/SC） > `docs/dev` 过程治理文档。`docs/dev` 内部各主题的唯一权威范围见 [docs/dev/README.md](dev/README.md) §2–§3。
5. 《ImagingFlow Gateway V1.1.0 升级开发指南》属于外部独立产品文档，本次**保持原文件字节与 SHA-256 完全不变**；其与 Cloud VNA 基线的 8 项差异（`GUIDE-DIFF-1`–`8`）在 Roadmap §13.3 说明，并由 [07 §6](dev/07_风险登记与ADR关闭计划.md) 跟踪闭环，严禁手改本地 Guide 冒充外部新版。

## 3. 文档清单与版本表

### 3.1 外部参考文档（不修改）

| 文件 | 文档自身版本 | 基线/状态说明 |
|---|---|---|
| [ImagingFlowGateway_V1.1.0_Upgrade_Guide.md](ImagingFlowGateway_V1.1.0_Upgrade_Guide.md) | 外部 `V1.1.0` | 外部原文，未修改；差异见 Roadmap §13.3 与 `07` §6 |

### 3.2 Cloud VNA 架构与实施设计文档（本次修订）

| 文档 | 内部版本 | 架构基线 | 核心职责 |
|---|---|---|---|
| [ImagingFlow_Cloud_VNA_Architecture_PRD_V1.2.0.md](ImagingFlow_Cloud_VNA_Architecture_PRD_V1.2.0.md) | `V1.2.1` | `CVNA-ARCH-1.2.1` | 产品需求、范围 MoSCoW、14 模块与 5 Host、ADR-001~021 总表（§3）、协议与状态机、NFR、MVP/试点 DoD |
| [CloudVNA_MultiTenant_Implementation_Plan_V1.2.0.md](CloudVNA_MultiTenant_Implementation_Plan_V1.2.0.md) | `V1.2.1` | `CVNA-ARCH-1.2.1` | 多租户隔离、RLS、BYOS/StorageProfile、配额与 `TC-MT-*` 权威定义 |
| [CloudVNA_DICOM_Ingestion_Implementation_Plan_V1.2.0.md](CloudVNA_DICOM_Ingestion_Implementation_Plan_V1.2.0.md) | `V1.2.1` | `CVNA-ARCH-1.2.1` | mTLS 机器接入、两阶段上传、`close` 冻结、Manifest 状态机与 `TC-ING-*`/`TC-MAN-*` 权威定义 |
| [CloudVNA_Storage_Commitment_Design_V1.2.0.md](CloudVNA_Storage_Commitment_Design_V1.2.0.md) | `V1.2.1` | `CVNA-ARCH-1.2.1` | DIMSE SC 正向/反向 Role Selection、Level 2 Full 验证、正交状态机、Spool C1–C4、`G-SC-SITE` 与 `TC-SC-*` 权威定义 |
| [CloudVNA_Development_Roadmap_V1.3.0.md](CloudVNA_Development_Roadmap_V1.3.0.md) | `V1.3.1` | `CVNA-ARCH-1.2.1` | 唯一 `M0`–`M9` 串行门禁路线图、`E0`–`E9`/`X0`–`X9` 准入准出、每里程碑目标/产物/验证/未来输出文档/回退、外部 Guide 差异 |

### 3.3 研发与交付过程治理文档（`docs/dev/`，本次新增设计）

| 文档 | 版本 | 核心职责 |
|---|---|---|
| [dev/README.md](dev/README.md) | `V1.0.0` | `docs/dev` 导航、当前真实进度与事实基线、文档优先级与维护规则 |
| [01_研发总体计划与工程规范.md](dev/01_研发总体计划与工程规范.md) | `V1.0.0` | 研发纪律、各门禁阶段允许/禁止活动、工程结构与编码/分支/迁移规范、DoR/DoD |
| [02_测试与验证总体计划.md](dev/02_测试与验证总体计划.md) | `V1.0.0` | 测试分层与环境矩阵、非 MT/ING/SC 家族 150 个 TC 权威定义、NFR-01~09 验证、质量门禁与不可豁免规则 |
| [03_里程碑产物验证与输出文档规范.md](dev/03_里程碑产物验证与输出文档规范.md) | `V1.0.0` | 产物四分法、Evidence Manifest 与哈希规范、`M0`–`M9` 每里程碑交付产物、验证活动、未来输出文档清单、签署与回退规则 |
| [04_工作台账与任务分解.md](dev/04_工作台账与任务分解.md) | `V1.0.0` | 100 项主任务台账（全部 `未开始`/`0%`）、依赖 DAG、`SP0` 与 `SITECHECK-01`–`11` 工作包、`XGW-001`–`012` 外部任务、角色分工 |
| [05_进度跟踪与变更控制.md](dev/05_进度跟踪与变更控制.md) | `V1.0.0` | 进度唯一口径、门禁状态机（`milestoneStage`/`gateConclusion`）、预警与报告节奏、契约兼容与五类 CR 变更控制（当前 CR 为 0） |
| [06_缺陷管理与BUG修复流程.md](dev/06_缺陷管理与BUG修复流程.md) | `V1.0.0` | `P0`–`P3` 严重度、SLA 响应/缓解/根因目标、缺陷状态机与 RCA/防回归规范、真实缺陷台账（当前 0 项）与空白模板 |
| [07_风险登记与ADR关闭计划.md](dev/07_风险登记与ADR关闭计划.md) | `V1.0.0` | 风险评级与 `R-001`–`R-021` 台账（全 `Open`）、ADR 生命周期与 ADR-011~021 两层关闭计划、Guide 8 项差异（`GUIDE-DIFF-1`–`8`）跟踪 |

## 4. 阅读与执行入口

1. 架构与产品基线审阅：先读本文件 → [PRD](ImagingFlow_Cloud_VNA_Architecture_PRD_V1.2.0.md) → [Roadmap](CloudVNA_Development_Roadmap_V1.3.0.md) → 三份专项（[MT](CloudVNA_MultiTenant_Implementation_Plan_V1.2.0.md)、[ING](CloudVNA_DICOM_Ingestion_Implementation_Plan_V1.2.0.md)、[SC](CloudVNA_Storage_Commitment_Design_V1.2.0.md)）。
2. 研发与交付过程治理入口：进入 [docs/dev/README.md](dev/README.md)，按其推荐顺序阅读 `01`–`07`。
3. **不预建未来产物目录**：`docs/verification/`、`docs/dcs/`、`docs/ops/`、`docs/security/`、`docs/user-guide/`、`docs/pilot/`、`docs/decisions/`、`contracts/`、`spikes/`、`deploy/` 等路径仅为未来里程碑真实执行时的规范约定，本次一律不创建目录或占位文件。

## 5. 非 dev 文档去留评估与内容合并说明（2026-12-29 审核结论）

**结论：6 份非 dev 文档全部保留，本轮不移除任何文件。** 依据（引用计数为 dev 八份文档 + 本索引中按文件名出现的次数，可脚本复核；另有大量 § 级引用未计入）：

| 文档 | 去留结论 | 依据 |
|---|---|---|
| [PRD](ImagingFlow_Cloud_VNA_Architecture_PRD_V1.2.0.md) | 保留 | 产品定位/范围 MoSCoW/ADR-001~021 总表（§3）与 MVP/试点 DoD 的唯一权威；被按文件名引用 14 处 |
| [Roadmap](CloudVNA_Development_Roadmap_V1.3.0.md) | 保留 | `M0`–`M9` 门禁骨架与“未来输出文档”必交清单的唯一权威；被引用 24 处；[03](dev/03_里程碑产物验证与输出文档规范.md) 各里程碑 A 类清单逐字依赖它 |
| [MT 专项](CloudVNA_MultiTenant_Implementation_Plan_V1.2.0.md) | 保留 | `TC-MT-001`–`020` 共 20 个用例与 RLS/BYOS/配额细则的权威定义；被引用 6 处 |
| [ING 专项](CloudVNA_DICOM_Ingestion_Implementation_Plan_V1.2.0.md) | 保留 | `TC-ING-*`/`TC-MAN-*` 共 36 个用例的唯一权威定义（[02](dev/02_测试与验证总体计划.md) 明确不重复定义）；被引用 8 处 |
| [SC 专项](CloudVNA_Storage_Commitment_Design_V1.2.0.md) | 保留 | `TC-SC-001`–`024` 共 24 个用例的唯一权威定义与 SC 协议/Spool C1–C4 细则；被引用 7 处 |
| [Upgrade Guide](ImagingFlowGateway_V1.1.0_Upgrade_Guide.md) | 保留（外部原文，不修改） | 外部 Gateway 产品指南原文与 SHA-256 锚定对象；`GUIDE-DIFF-1`–`8` 差异闭环（[07 §6](dev/07_风险登记与ADR关闭计划.md)）的对照基准；被引用 10 处 |

移除任何一份都会破坏“每个 TC 只有一个权威定义位置”“Roadmap 必交清单”与既有相对链接，属于 `CR-Baseline` 级重构，本轮不执行。若未来确需精简文档包，正确路径是先走 `CR-Baseline` 把专项 TC 定义与细则并入 PRD/Roadmap 并同步改写全部引用，而不是直接删除文件。

**已合并进本索引的内容**：产品定位裁定（§1.1，汇总 PRD §2.1–§2.2、`ADR-012` 与本轮产品负责人裁定）、核心边界（§1）、版本表（§3）。各设计文档的技术细节仍以其正文为权威，本索引不重复定义。

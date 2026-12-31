# CloudVNA 风险登记与 ADR 关闭计划

- 文档版本：`V1.0.0`
- 架构基线：`CVNA-ARCH-1.2.1`
- 修订日期：`2026-12-29`
- **本轮审核修订：** 2026-12-29 产品定位审核修订（明确非诊断用途定位；`E0` 签署前基线评审修订，定位裁定见 docs/README §1.1）
- 适用阶段：CloudVNA 全生命周期（重点约束 `M0` 的 `E0` 准入、`SP0` 验证、`ADR-011`～`ADR-021` 签署与 `X0` 准出，以及跨仓差异与全周期风险治理）
- 关联文档：[PRD](../ImagingFlow_Cloud_VNA_Architecture_PRD_V1.2.0.md)（§3 ADR 总表、§16 准出 DoD）、[Roadmap](../CloudVNA_Development_Roadmap_V1.3.0.md)（M0 章节、`E0`/`X0`、§13.3 Upgrade Guide 差异）、[MT](../CloudVNA_MultiTenant_Implementation_Plan_V1.2.0.md)、[ING](../CloudVNA_DICOM_Ingestion_Implementation_Plan_V1.2.0.md)、[SC](../CloudVNA_Storage_Commitment_Design_V1.2.0.md)、[01 研发总体计划](01_研发总体计划与工程规范.md)、[02 测试与验证总体计划](02_测试与验证总体计划.md)、[03 里程碑产物验证与输出文档规范](03_里程碑产物验证与输出文档规范.md)、[04 工作台账与任务分解](04_工作台账与任务分解.md)、[05 进度跟踪与变更控制](05_进度跟踪与变更控制.md)、[06 缺陷管理与 BUG 修复流程](06_缺陷管理与BUG修复流程.md)

> **纯设计与不伪造事实声明**：本次只做设计，不写任何业务代码、不预建任何未来产物目录或占位文件，**不修改外部参考快照 `ImagingFlowGateway_V1.1.0_Upgrade_Guide.md`**。本文件中风险台账的 22 项条目（初始 21 项 + `CR-Gate-2026-0001` 新增 `R-022`）是**基于当前架构设计与外部依赖识别出的真实潜在风险（尚未发生），状态均为 `Open`**——风险 `Open` 不代表已经发生缺陷；缺陷当前真实登记数为 `0`（见 [06 §3.3](06_缺陷管理与BUG修复流程.md)），两者口径完全自洽。`ADR-001`～`ADR-010` 保持 PRD 已声明的 `Accepted` / `Accepted（细化）`；`ADR-011`～`ADR-021` 保持 `Proposed（本基线默认方案，待 M0 准入评审签署）`，**本次设计绝不预先替评审人把 Proposed 改成 Accepted，绝不代签任何姓名**。（上述为 E0 前纯设计阶段事实；2026-12-31 `CVNA-M0-T10-S03` 实际评审后，`ADR-011`～`ADR-021` 已由各角色本人签署裁决为 `Accepted`，当前状态以 §4.3、§4.6 与 PRD §3 为准；独立决策记录见 `docs/decisions/ADR-011`～`ADR-021`。）

---

## 1. 风险定义、风险等级（`Critical` / `High` / `Medium` / `Low`）与判定标准

> 本节为风险等级唯一定义（对应 [01](01_研发总体计划与工程规范.md) 与 [04 §8.2](04_工作台账与任务分解.md) 对 `[07 §1]` 的引用）。风险等级取值严格限定为 **`Critical` / `High` / `Medium` / `Low`** 四个英文枚举值；**严禁用 `P0`/`P1` 表示风险等级，严禁用 `Must`/`Should` 表示风险等级，也严禁用 `R0`/`R1` 表示风险等级**（`R-001` 是风险条目编号前缀，不是严重度）。

### 1.1 风险与相邻概念的严格区分

| 概念 | 时间属性（是否已发生） | 唯一合法等级 / 优先级词表 | 编号体系 | 权威文档 |
|---|---|---|---|---|
| **风险（Risk）** | **尚未发生**的不确定事件/假设，一旦发生会对进度、范围、安全、数据正确性或合规产生负面影响（正面的改进机会不在此台账范围） | `Critical` / `High` / `Medium` / `Low` | `R-001` 起三位零填充全局编号（初始规划 `R-001`～`R-021`，后续新增续编 `R-022`…，不复用已关闭编号） | 本文件 |
| **缺陷（BUG）** | **已经发生**的软件/配置/测试基建行为偏离设计/契约 | `P0` / `P1` / `P2` / `P3` | `BUG-YYYY-NNNN`（四位零填充年度流水） | [06](06_缺陷管理与BUG修复流程.md) |
| **需求优先级（MoSCoW）** | 产品范围承诺等级（不是故障或风险等级） | `Must` / `Should` / `Could` / `Won’t-this-milestone` | 需求编号与主任务 `CVNA-M<x>-T01`–`T10` | PRD §2.2、[04](04_工作台账与任务分解.md) |
| **变更申请（CR）** | 对已冻结基线/范围/门禁/ADR/接口提出**待批准修改**的治理流程 | 5 类：`CR-Scope` / `CR-Gate` / `CR-ADR` / `CR-Interface` / `CR-Baseline` | `CR-<类型>-YYYY-NNNN` | [05](05_进度跟踪与变更控制.md) |
| **进度与执行偏差（Deviation）** | 已观测到的执行状态与既定计划/门禁预期的偏差记录 | 见 [05 §4.3](05_进度跟踪与变更控制.md) 偏差分级 | `DEV-YYYY-NNNN` | [05 §4.3](05_进度跟踪与变更控制.md) |

### 1.2 风险等级判定矩阵与级别定义

风险等级由两个维度综合评定：**发生可能性（Likelihood：`L1` 极低 / `L2` 中低 / `L3` 中高 / `L4` 高）** 与 **影响严重度（Impact：`I1` 轻微 / `I2` 中等 / `I3` 严重 / `I4` 红线灾难，取对多租户隔离、数据不丢与虚假承诺、SC 真实性、PHI 合规、里程碑准出影响的最大维度）**。等级词只用 `Critical`/`High`/`Medium`/`Low`（`L1`–`L4` 与 `I1`–`I4` 仅为下表内部评分维度符号，**绝不写入 `riskLevel` 字段**）。

| 影响维度 \ 发生可能性 | 极低 `L1`（有充分证据表明极小概率） | 中低 `L2`（存在明确触发场景但防护较强） | 中高 `L3`（在特定常见压力下较易发生） | 高 `L4`（条件一旦触发几乎必然发生） |
|---|---|---|---|---|
| `I4` 红线灾难（跨租户突破、数据丢失/虚假承诺/Spool 误删、PHI/私钥泄露、匿名 Q/R/SSRF 突破、虚假 `ManifestFinalized`） | `Medium`（但**红线准入阻断标记**需单独复核：若防线的验证证据尚未产出，按下文“未受控红线高风险”处理） | `High` | `Critical` | `Critical` |
| `I3` 严重（核心 Must/技术主链路在准出前无法跑通导致里程碑 `Rework`、NFR 核心指标大幅不达标、SC 生产启用被网络条件长期阻断） | `Low` | `Medium` | `High` | `Critical` |
| `I2` 中等（非核心路径受阻、部分边界功能需返工、外部联调节奏受影响但有明确备选验证手段且不触碰红线） | `Low` | `Low` | `Medium` | `High` |
| `I1` 轻微（仅非核心体验/文案/工具效率影响，不触碰安全与数据正确性，不阻断准出） | `Low` | `Low` | `Low` | `Low` |

**级别文字定义（直接用于填表说明与评审共识）**：

| `riskLevel` 值 | 文字定义 | 治理要求 |
|---|---|---|
| `Critical` | 一旦触发将破坏安全/隐私/数据不丢/SC 真实性红线，或在当前里程碑门禁前极可能造成整体不可准出且尚无已验证替代路线 | 每次例会必审；必须指定明确 `ownerRole`、可观测先兆指标、书面缓解计划与兜底回退预案；`E(n)`/`X(n)` 评审逐项核验缓解证据 |
| `High` | 对核心 Must 能力、关键里程碑准出（如 `SP0`、`G-SC-SITE`、NFR、跨仓联调）有显著威胁，或安全防线存在尚未用测试实证的关键假设 | 每次里程碑 `E(n)`/`X(n)` 门禁必查；M0 阶段关联 `SP0` 的高风险必须通过 Spike 实验把可能性或影响降低到可控区间，否则 `SP0` 不得判 `Pass` |
| `Medium` | 对局部模块、特定客户端兼容或非主链路性能存在影响，已有可行规避方案或备选路径 | 在里程碑准入/准出及变更评审时复评；监控触发指标 |
| `Low` | 影响面小、触发条件苛刻或已有成熟机制覆盖 | 例行复评，关注外部条件变化后是否升级 |

> **“未受控的高风险”准入门禁铁律（逐字落实 [Roadmap](../CloudVNA_Development_Roadmap_V1.3.0.md) 风险治理规则）**：每个里程碑 `E(n)` 评审必须检查其关联风险是否已有缓解措施落地或处于受控状态；**未受控的高风险（指影响多租户隔离、数据不丢、SC 真实性三条底线的风险，无论其表中等级标 `High` 还是 `Critical`）直接阻断准入 `E(n)`（评审单结论 `Blocked` 或 `Rework`）**。本文件在 §5 风险台账中单设 `底线阻断关联` 列标明该风险关联哪条底线（`多租户隔离` / `数据不丢` / `SC 真实性` / `无`）；凡该列非 `无` 的风险，只有在对应缓解控制**已有实证材料**（代码合入 + 对应测试通过 / 门禁规则生效证据，而不只是“写了设计”）后才视为“受控”——在当前未编码设计阶段，这些风险的缓解控制尚未在运行代码中验证，故如实标为初始 `Open` 并明确：**在各自对应的首次 `E(n)` 之前必须完成该阶段要求的缓解控制落地，否则阻断对应 `E(n)`**（例如多租户 RLS 隔离底线在 `M1`/`M2` 业务功能前由 M0 `CVNA-M0-T03`/`T04` RLS 原语与自检验证控制，M0 本身只建底座不含业务数据故 `E0` 关注原语方案与团队评审准备就绪，M1/M2 准入 `E1`/`E2` 必须实测 RLS 原语通过——不机械地因风险存在就永远卡死 `E0`，而是按各底线首次承载业务风险的里程碑门禁核验控制实证！这一分层规则消除了“风险未编码就不能准入写代码”的自锁悖论）。

**自锁悖论消除说明（重要）**：风险台账中的隔离/数据/SC 风险在 `M0` 时尚无代码可测是正常工程事实，其“受控”在 `E(n)` 按**该风险所威胁的第一个业务承载里程碑的门禁**来判定：
- 威胁 `M0` 自身底座交付的风险（如 RLS 原语模型本身是否成立）→ 在 `E0`/`X0` 按 Spike/原语自检判据核验；
- 威胁后续里程碑业务的风险（如跨租户 `StorageProfile` 引用、SC 站点网络）→ 在其首次被业务代码依赖的里程碑 `E(n)` 检查前置里程碑已交付的控制证据（如 `E2`/`E3` 检查 M0 RLS 与 `E1` 存储隔离已实测，`E6`/`X6` 检查 SC 放行规则强制关闭未核验站点）。Roadmap L270 的阻断对象是“该进场的里程碑里**毫无已落地防护就被直接放到业务路径上**”的情形。

---

## 2. 风险全生命周期、字段字典与治理联动

### 2.1 风险状态枚举（5 值闭集）与流转

`riskStatus` 字段只取以下 5 个英文值（**初始 21 项风险全部填 `Open`**）：

| `riskStatus` 值 | 含义 | 进入条件 | 允许流转 | 当前基线是否存在该状态条目 |
|---|---|---|---|---|
| `Open` | 已识别登记，尚未开始系统性缓解落地或缓解措施尚未形成可核验证据 | 新识别或缓解被证伪退回 | `Mitigating`、`Materialized`、`Closed`（仅限风险假设被证明不成立——如外部需求正式取消且提供依据，须经评审批准关闭） | **是（`R-001`～`R-022` 共 22 项全部为 `Open`）** |
| `Mitigating` | 责任人正在执行缓解措施（编码防护、Spike 验证、契约谈判、网络方案调整等），尚未完成验证 | 缓解计划已批准且开始执行 | `Monitoring`（缓解措施已合入并验证有效）、`Materialized`（在缓解完成前风险已发生）、`Open`（缓解尝试无效退回） | 否（本次设计阶段无任何代码合入，不虚标） |
| `Monitoring` | 缓解措施已落地并经证据验证有效，残余风险在可接受范围，持续监控先兆指标 | 缓解证据（PR/commit、测试报告链接）已归档且 `residualRiskLevel` 已评定 | `Closed`（过了最后影响窗口确认残余风险已消除）、`Open`（先兆指标触发或新证据显示缓解不足）、`Materialized`（先兆触发且风险事件发生） | 否 |
| `Materialized` | **风险已经真实发生**，转化为线上/测试问题、里程碑阻塞或基线变更需求 | 风险触发条件实际发生（附触发时间与事件证据） | `Mitigating`（应急处置与根因修复进行中）、`Closed`（事件处置完毕、影响消除且残余风险已闭环） | 否（当前无任何已发生事件） |
| `Closed` | 风险已不再构成威胁：或随范围/设计正式变更彻底消除，或在影响窗口结束后确认未发生且残余风险可忽略 | 满足关闭核对清单并经风险评审确认 | 原则上不重开；若同一风险源再现应新建新 `R-` 编号并关联旧编号（保留历史轨迹），不篡改已关闭历史 | 否（0 项已关闭） |

**风险转化为缺陷 / CR / 偏差的联动规则（消除“一事多头重复又互相推诿”）**：
1. **转化为缺陷（`BUG`）**：风险事件以“软件/配置行为偏离契约”形式发生（如 `SP0-A` 实证 fo-dicom 锁死某解析 bug，或 RLS 拦截器被证实可绕过）→ **必须**按 [06](06_缺陷管理与BUG修复流程.md) 登记 `BUG-YYYY-NNNN`（按其后果定 `P0`–`P3`），本风险 `riskStatus` 改为 `Materialized`，`materializedBugIds` 字段填真实分配的 `bugId`。BUG 关闭不代表风险单自动 `Closed`：还需确认残余风险缓解措施（如升级 DICOM 栈的版本锁定与防回归测试）已落地，风险单才由 `Open`/`Materialized` → `Mitigating` → `Monitoring`/`Closed`。
2. **转化为变更（`CR`）**：风险触发需要调整已冻结契约、门禁或 ADR（如 `SP0-A` No-Go 需换 DIMSE 栈或调整非红线实现机制）→ 走 [05](05_进度跟踪与变更控制.md) 正式 CR（`CR-ADR`/`CR-Interface`/`CR-Scope`/`CR-Gate`），`materializedCrIds` 填真实 `CR` 号。**绝不因风险台账里写过预案就绕过 CR 审批直接改契约/门禁**。
3. **转化为进度偏差**：风险导致任务状态受阻（`Blocked`）→ 同步更新 [04](04_工作台账与任务分解.md) 任务状态并在 [05](05_进度跟踪与变更控制.md) §4.3 登记偏差（`DEV-YYYY-NNNN`），任务 `受阻原因` 引用 `R-xxx`。
4. **外部依赖风险的特殊性**：外部 `XGW-*` 或医院网络条件未就绪属于外部假设风险，在本台账跟踪并联动 `04` §7.1 `XGW-*` 状态，**绝不伪造外部团队内部 BUG 编号**，也不把外部未就绪伪装成“本仓无风险”。

### 2.2 风险单字段字典

| 字段名 | 类型 / 格式 | 必填规则与说明 |
|---|---|---|
| `riskId` | string `^R-[0-9]{3}$` | 必填，`R-001` 起全局唯一递增，不回收复用 |
| `title` | string | 必填，清晰陈述“由于……条件，可能发生……不利后果”的完整句式 |
| `category` | enum：`TechnicalStack` / `MultiTenantSecurity` / `DataIntegrity` / `ScProtocol` / `StorageByos` / `NetworkCallback` / `ClientInterop` / `PrivacyCompliance` / `ExternalCollab` / `GovernanceAdr` | 必填 |
| `riskLevel` | enum：`Critical` / `High` / `Medium` / `Low` | 必填（本字段绝不填 `P0`/`Must`） |
| `likelihood` / `impact` | `L1`–`L4` / `I1`–`I4` | 必填，作为 §1.2 矩阵评定留痕（这两个是评定子字段，与 `riskLevel` 字段名分开） |
| `bottomLineType` | enum：`无` / `多租户隔离` / `数据不丢` / `SC 真实性`（可多选取最高关联，用数组或分号列出） | 必填；非 `无` 时触发 §1.2 未受控底线风险阻断规则 |
| `affectedMilestones` / `reviewGateDependency` | 里程碑 `M0`–`M9` 列表；需完成缓解落地或重点复核的门禁标识（如 `E0`/`X0`、`E3`、`X4`、`E6`/`G-SC-SITE`、`X9`） | 必填，全部用门禁依赖表达，**不写“预计 X 周后”或日历上线日期** |
| `affectedModules` | PRD §4.3 模块名或基础设施/Gateway/外部项 | 必填 |
| `triggerIndicators` | 可观测先兆信号列表（如测试失败率、特定错误码、握手失败日志、RTT 超限、未消费 Outbox 深度） | 必填（不能只写“密切关注”这种不可观测表述） |
| `mitigationPlan` / `contingencyPlan` | 缓解计划（事前降低概率/影响）/ 兜底预案（触发后止损与回退） | 均必填；兜底预案须与既有 Runbook / `03` 回退规则 / `06` SLA 对齐 |
| `ownerRole` / `ownerName` | `ownerRole` 用 `04` §4.2 已定义角色名；`ownerName` 由本人到位后填写 | `ownerRole` 必填；设计基线阶段 `ownerName` 留 `待定（本人到位后填写）` 或 `____`，**绝不编造姓名代签** |
| `linkedAdrIds` / `linkedTaskIds` / `linkedXgwIds` / `linkedTcIds` | 关联 ADR 编号、`04` 真实任务 ID、`XGW-001`–`012`、210 权威集合内 `TC-*` | 按实填写，所有引用编号必须存在（§5 全部经脚本核验） |
| `riskStatus` / `residualRiskLevel` | §2.1 状态枚举 / `Critical`/`High`/`Medium`/`Low`（`Open` 时等于 `riskLevel` 或注明评估值） | 初始 `Open`，`residualRiskLevel` 为当前评估值 |
| `materializedBugIds` / `materializedCrIds` / `materializedDevIds` | 已发生转化后的真实 `BUG`/`CR`/`DEV` 编号数组 | 初始 `Open` 无转化时必须为 `[]`（空数组），**严禁为了填字段而编造 BUG/CR 号** |
| `lastReviewedGate` / `history` | 最近一次复评所在门禁或例会期次（设计基线填 `设计基线 2026-12-29 评审`）+ 变更历史数组 | 每次状态/等级变更追加历史记录（时间、角色、理由、证据链接） |

### 2.3 风险评审触发时机与角色责任

- **固定门禁触发（事件驱动，不绑日历工期）**：
  - 每次 `E(n)` 准入评审：逐项核对 `affectedMilestones` 包含当前里程碑（或 `reviewGateDependency` 指向 `E(n)`）的风险条目，按 §1.2 规则核验“未受控底线风险”是否具备前置缓解实证，出具 `E(n)` 风险放行意见（写进 `03` 对应准入评审记录）。
  - 每次 `X(n)` 准出评审：核对本里程碑风险是否转为 `Monitoring`/`Closed` 或残余风险被下阶段门禁明确覆盖；若某 `Critical`/`High` 风险在本里程碑已成为必须解决却未解决的实际问题（`Materialized` 未闭环）则不得 `Pass`。
  - 每次 CCB 变更评审（`CR-*`）：评估该变更会消除、降低还是新引入风险；新增 `Critical`/`High` 风险必须在 CR 批准前指定缓解与 Owner。
  - 每次 `SP0` 子项 Go/No-Go 评审与 `G-SC-SITE` 站点核验：直接刷新关联 ADR 状态证据与 `R-*` 风险等级/状态。
- **事件触发（即时复评，不等例会）**：任一 `P0` 缺陷、试点现场网络拓扑变更、外部 Gateway 发布新 tag/变更 DCS、渗透测试发现高危/中危漏洞、包供应链 CVE 通报。
- **责任矩阵**：
  - 风险提出人：负责登记完整字段并给出初步 `riskLevel` 与先兆指标；
  - 风险责任角色（`ownerRole`）：负责组织缓解执行与证据产出，**只写角色，人员姓名由本人在 `04` §4.2 到位表登记**；
  - 总体架构师 / 技术负责人：负责 `Critical`/`High` 技术风险与 ADR 风险的评级复核与关闭审批；
  - 安全负责人（`安全工程师 / 安全负责人`）：负责 `多租户隔离`、PHI 合规、身份认证与渗透类风险的独立把关（安全类风险降级为 `Low` 或关闭须安全负责人同意）；
  - 产品经理（PO）：负责涉及业务范围承诺（MoSCoW）变化的 `CR-Scope` 联动风险签署；
  - QA 负责人：负责核验风险缓解证据中的测试部分真实有效、未被 `Skip` 或 Mock 粉饰。

---

## 3. ADR 治理机制与 `ADR-001`～`ADR-010`（已 Accepted 基线）跟踪

### 3.1 ADR 编号、状态、载体与变更纪律

1. **编号与范围**：架构决策记录编号固定 `ADR-001`～`ADR-021`（本基线共 21 项，无 `ADR-022` 及以上编号；未来确需新增 ADR 时必须顺次使用 `ADR-022` 起并经 `CR-ADR` 登记进 PRD §3 总表与本文件跟踪表，不得跳号或复用已废弃编号）。
2. **状态取值闭集**（用于 PRD §3 与本文件同步）：`Proposed（本基线默认方案，待 M0 准入评审签署）`、`Accepted`、`Accepted（细化）`、`SupersededBy(ADR-xxx)`（被后续正式 ADR 取代时记录，括注精确编号）或 `Rejected`（仅限 M0 评审明确不采纳且已记录替代决策的新提案；`ADR-001`～`010` 既有已 Accepted 决策若被推翻用 `SupersededBy` + `CR-ADR`，不留模糊状态）。日常跟踪字段 `reviewProgress` 另行记录“材料起草中 / 待评审 / 待 SP0 证据 / 已签署”，不混写进 `status` 状态字符串破坏机器校验。
3. **权威载体与同步规则**：
   - **状态权威索引**：[PRD §3](../ImagingFlow_Cloud_VNA_Architecture_PRD_V1.2.0.md) ADR 总表（21 项的编号、标题、`status` 与核心结论一句话），任何 ADR `status` 变更必须**同步修改 PRD §3 与本文件对应表行**，禁止两处状态长期不一致。
   - **独立详细决策记录文档**：每项 ADR 的完整上下文、备选方案对比、后果与权衡、威胁建模要点、Spike/验证证据链接归档为独立 Markdown 文件。存放目录在 M0 由 `CVNA-M0-T01` 在 `m0-conformance-baseline.md` 中正式登记（建议 `docs/decisions/` 目录，命名 `ADR-001-<short-slug>.md` 形式；**本次纯设计不预建该目录与文件**）。独立 ADR 正文与 PRD 总表通过 `status` 一致性与 CI 文档检查脚本保证同步，不采用“附录优先于正文”的模糊优先级规则（本基线已废止该原则）：若发现不一致即视为文档缺陷/基线不一致，必须在合并前修正一致。
4. **本次 M0 `Proposed → Accepted` 首次签署与后续 `CR-ADR` 的边界（消除流程自锁）**：
   - **`M0` 首次裁决（`E0` 后至 `X0` 前）**：`ADR-011`～`ADR-021` 当前已是 PRD 明文声明的 `Proposed（本基线默认方案，待 M0 准入评审签署）`，把其中采纳项改为 `Accepted` 是 M0 既定计划内收尾工作（`CVNA-M0-T10` 汇总签署、`X0` 硬门禁），凭 **M0 ADR 评审会正式签署的裁决纪要**（含逐项结论、条件、证据链接、签署人签名与真实日期）即可一次性批量更新 PRD §3 与本文件 §4 的状态，**无需为这 11 项首次采纳重复开 11 张 `CR-ADR`**。
   - **但 M0 评审中若“修改了核心结论再采纳”（实质性偏离 PRD 当前写的默认方案）**：必须走 `CR-ADR`（若同时改跨仓契约则同步走 `CR-Interface`；若改范围则 `CR-Scope`），在 PR 中修订 PRD/相关设计文档正文后再签署 `Accepted`；不能让代码先按新方案写、文档后补。
   - **`X0` 通过之后对任何 `Accepted`/`Accepted（细化）` ADR 的变更或推翻**：一律必须走 [05](05_进度跟踪与变更控制.md) `CR-ADR`（CCB 审批；涉及多租户隔离/SC 真实性/PHI 底线的还须安全负责人与 PO 按规定会签），产生新 ADR 或在原 ADR 追加修订章节并将被取代部分标 `SupersededBy(...)`；**严禁无痕改写已 Accepted ADR 的历史结论**。

### 3.2 `ADR-001`～`ADR-010` 基线状态、落地验证任务、Owner 与关闭核验门禁

以下 10 项状态**逐字摘自 [PRD §3](../ImagingFlow_Cloud_VNA_Architecture_PRD_V1.2.0.md) 当前已声明状态**，本次原样保留。虽然它们已 `Accepted`，但**决策获批不等于代码已验证落地**——`落地验证任务` 与 `核验门禁` 规定在各里程碑准出前必须用测试证据证明实现未背离该 ADR（这也完整回应 PRD 对 ADR“假设验证任务、Owner 与关闭期限”的跟踪要求；“关闭期限”以门禁依赖表达，禁日历工期估算）。

| ADR 编号 | 标题（与 PRD 一致） | 当前 `status`（保持不变） | 核心约束摘要 | 落地验证任务（`04` 真实任务号） | Owner（角色） | 落地核验门禁依赖（关闭期限） |
|---|---|---|---|---|---|---|
| `ADR-001` | 共享云平台部署模式 | `Accepted` | Shared Cloud Platform；控制面集中，租户隔离贯穿应用、RLS、对象与缓存 | `CVNA-M0-T03`（RLS 原语）、`CVNA-M2-T01`、`CVNA-M1-T03`（对象前缀隔离） | 平台/后端架构师（R02） | `X0` 核验架构原则纳入基线；`X2` 前完成租户隔离端到端落地核验（`TC-MT-002`/`TC-MT-016`） |
| `ADR-002` | BYOS 对象存储 | `Accepted（细化）` | V1.0 一个 `StorageProfile` 仅归属一个 Tenant；M1 Must 完成 S3 Provider 的 MinIO 测试与真实 AWS S3 冒烟；接口预留 Azure/GCS | `CVNA-M1-T01`、`CVNA-M1-T09`（MinIO 与 AWS S3 契约矩阵） | 存储后端负责人 | `X1` 前完成 MinIO 全量 + 真实 AWS S3 冒烟证据（`TC-STO-001`/`TC-STO-013` 等）；若真实 AWS 凭证准备受阻触发 `R-003` 风险升级，不得用 Mock 冒充 AWS 冒烟通过 |
| `ADR-003` | 中心元数据索引 | `Accepted（细化）` | PostgreSQL 16 仅存元数据与对象引用；`indexStatus` 与 `objectStatus` 分离；Pixel Data 不入库 | `CVNA-M0-T03`（schema 约束）、`CVNA-M3-T08`（元数据解析与索引 Worker） | 元数据与索引负责人（R10） | `X3` 前完成“PG 表无 Pixel Data 大字段存储、检索可见性须 `Available`+`Indexed`”断言验证 |
| `ADR-004` | Cloud DICOM Q/R | `Accepted（细化）` | 桌面客户端直连云端 DIMSE SCP；主体身份为设备证书主体或 User Identity over DICOM TLS，AE/IP 单独不构成认证 | `CVNA-M0-T09`（`SP0-D`）、`CVNA-M7-T01`、`CVNA-M7-T02`、`CVNA-M7-T03` | DICOM/SCP 负责人（Q/R）（R17） | `X0` 核验 `SP0-D` 身份模式矩阵；`X7` 前完成设备证书+Calling AE 底座核验（`TC-QR-001`/`TC-QR-002`），匿名无证书端口默认零开放 |
| `ADR-005` | 云端科研导出与去标识 | `Accepted（细化）` | 云端筛选、双人/审批、PS3.15 指定 Profile/Option、Burned-in PHI Fail-Closed、打包校验与审计 | `CVNA-M8-T02`（`approved_by != requested_by` DB 约束）、`CVNA-M8-T04`～`T07` | 数据治理/后端负责人（R18）与合规与隐私顾问（或合规负责人）（R24） | `X8` 前完成双人审批、PS3.15、Burned-in Fail-Closed 与导出 Manifest 全链路测试（`TC-EXP-007` 等） |
| `ADR-006` | Gateway-first 接入且 Gateway 独立 | `Accepted` | 仅 Cloud VNA 目标启用云端 mTLS、SC 与 Manifest；普通 DICOM 转发完全不变（路径 A 不受路径 B 牵连） | `CVNA-M3-T01`、外部 `XGW-002`（目标 Profile 隔离）、跨路径隔离测试 | 技术负责人 / 总体架构师（R01）与外部团队接口人（Gateway 仓维护者代表）（R27） | `X3` 联调核验路径 A 独立；`X4`/`X6`（`G-SC-SITE`）前 `TC-SC-024` 路径 A/B 严格隔离实测通过 |
| `ADR-007` | Gateway mTLS 机器身份 | `Accepted（细化）` | 仅注册接入 Cloud VNA 的 Gateway 使用独立客户端证书；Enrollment CSR 模式，私钥永不离开 Gateway；HTTPS 用证书 SHA-256 指纹匹配有效凭证 | `CVNA-M2-T05`～`T08`、`XGW-003`/`XGW-004` | PKI / 机器身份负责人（R07） | `X2` 前完成 CSR/激活/指纹精确匹配/轮换/吊销闭环测试（`TC-PKI-008`/`011`/`015`/`016`） |
| `ADR-008` | 服务端解析 TenantId | `Accepted（细化）` | 用户请求 Membership 解析；Gateway HTTPS 由证书→GatewayId→TenantId；DIMSE N-ACTION 由 DICOM TLS 客户端证书+绑定 Calling AE→GatewayId→TenantId；**禁止信任客户端自报 `tenantId` 头** | `CVNA-M2-T02`/`T04`/`T08`、`CVNA-M4-T01` | 平台/后端架构师（R02） | `X2` 核验 HTTP 通道 TenantId 解析；`X4` 核验 DIMSE 通道 TenantId 解析（`TC-MT-012`/`TC-SC-002`） |
| `ADR-009` | Cloud VNA 路径 Storage Commitment | `Accepted（细化）` | 仅 Cloud VNA 目标使用 PS3.4 Push Model；结果唯一规范通道为反向关联 N-EVENT-REPORT，HTTPS 查询仅运维镜像（`forOperationalReconciliationOnly=true`），不驱动 `Committed` | `CVNA-M4-T01`/`T03`～`T08`、外部 `XGW-008`/`XGW-009` | DICOM/SC 负责人（R11） | `X4` 技术闭环（`TC-SC-001`～`023`）；站点生产启用另须逐站点 `G-SC-SITE` 核验（M6 正式执行规则核验，`X6` 统一核验，`X9` 前所有试点目标站点全通过） |
| `ADR-010` | 会话关闭与 Manifest Finalization | `Accepted（细化）` | `close` 原子关闭传输会话并冻结期望集合；`ManifestFinalized` 要求 `isComplete=true` 且期望非空、100% `Available + Indexed + SC 成功`（`Committed` 且对应执行单 `Reported`），否则 `ClosedWithExceptions` | `CVNA-M3-T06`、`CVNA-M4-T09` | 元数据与索引负责人（R10） | `X3` 核验 `close` 冻结与 `expectedSetSha256`；`X4` 核验清单聚合、乐观锁 `revision` 与并发触发幂等（`TC-MAN-008`/`009`） |

---

## 4. ADR-011～021 评审材料与 M0 关闭计划（`E0` 材料就绪 → `X0` 全部裁决）

> 本节满足 [03](03_里程碑产物验证与输出文档规范.md) `E0` 准入条款对 `[07 §4]` 的引用（`E0` 准入要求“`ADR-011~021` 评审材料就绪”），并回应 [PRD](../ImagingFlow_Cloud_VNA_Architecture_PRD_V1.2.0.md) 对 ADR“假设验证任务、Owner 与关闭期限”的跟踪要求。

### 4.1 三阶段门禁时间表（全部以门禁依赖表达，不写日历工期）

| 阶段 / 门禁 | ADR-011～021 必须达到的状态或材料条件 | 不满足时的处理 |
|---|---|---|
| **`E0`（M0 准入评审）之前** | 11 项 `status` 均为 `Proposed（本基线默认方案，待 M0 准入评审签署）`（**不要求在 `E0` 前提前签成 `Accepted`**，否则会让未做的 Spike 流于形式）；每项的**评审材料包（§4.2 八件套）**已准备就绪：本文件 §4.3 各评审卡已定义默认方案、备选方案、评审问题、证据要求与关闭判据；M0 启动前各 Owner 角色确认材料齐备并在 `E0` 评审单“ADR 材料就绪核对”栏勾选确认；`E0` 角色姓名已按 [04 §4.2](04_工作台账与任务分解.md) 由本人填齐 | `E0` 判 `Rework`（材料不齐）或 `Blocked`（角色/安全评审人未到位），补齐后重新申请 `E0`，不得先开工后补材料 |
| **`M0` 执行期间**（`E0=Pass` 后，严格在 `SP0` 边界允许范围内） | 按各卡指定的 `验证/支撑任务`（`CVNA-M0-T01`～`T10` 内的 Spike PoC、骨架/原语自检与桌面评审）收集证据；PoC 代码只能放在隔离目录 `spikes/` 或 `spike/SP0-*` 分支，**不得被 `src/` 正式代码引用、不得注册进生产 DI**（`01` 红线）；形成独立 ADR 详细记录草稿与验证报告；遇到需偏离默认方案时走 §3.1 规定的 `CR-ADR` / `CR-Interface` 边界 | 任一 Spike（`SP0-A`～`SP0-D`）未达 Go 判据则 `SP0` 不得判 `Pass`，M0 停留在 `Rework`（或存在外部阻塞时按 `05` 判 `Blocked`），只允许 Roadmap `M0` 回退规则允许的三种处理（调整库版本并核许可证、隔离适配层并提交 ADR 补充、经正式 CR 缩减非红线范围，绝不把非标准回执改称标准 SC） |
| **`X0`（M0 准出评审）之前（关闭期限）** | ①`SP0` 总体结论为 `Pass`；②`ADR-011`～`ADR-021` **全部完成签署裁决**：11 项中每一项要么签署为 `Accepted`（核心结论未变，若属 SP0 实证补充细节可在详细 ADR 文档记录，或按原 PRD 规则注明 `Accepted（细化）` 但同步 PRD 表清晰说明），要么在**不违背 §4.4 红线保留清单**的前提下明确不采纳并记录经批准的替代决策（`Rejected` + 新替代 ADR 或详细修订记录，PRD §3 同步说明替代 ADR 编号与理由）；③对应评审纪要、证据链接与签署人签名齐全，PRD §3 与本文件 §4 状态已同步更新；④`M0` 所有 10 项主任务为 `Done`，无未关闭 `P0`/`P1` 缺陷（`03` M0 准出规则） | 任何一项仍为 `Proposed` 未裁决、或 `SP0 != Pass`、或替代方案触碰红线未获批 → `X0` **不得为 `Pass`**，评审结论判 `Rework`（`milestoneStage` = `退回整改(Rework)`），禁止解锁 `M1` 业务编码（`X0=Pass` 后仍需 `E1=Pass` 才允许 `M1` 业务编码） |

### 4.2 每项 ADR 评审材料包“八件套”通用核对清单（`E0` 前备齐框架，`X0` 前填满证据）

在 `E0` 评审时，每项 ADR 材料核对前 4 项（决策问题与选项已明确成文）是否就绪；在 `X0` 准出前，以下 8 项必须全部实质填满并附真实证据（本文件 §4.3 已完成第 1、2、3、4 项与第 5/6 项的要求定义——本次设计提供完整评审依据；设计阶段第 5 项为空白，严禁预填伪造实验结果，现已于 2026-12-31 `CVNA-M0-T10-S03` 按真实证据归档（见 §4.6 与 `t10-s03-sp0-adr-signoff.md`））：

1. **背景与约束边界**：来自 PRD/Roadmap/法规与 DICOM 标准的硬约束（哪些不可谈判，哪些可选）。
2. **默认推荐方案（方案 A）与依据**：PRD 当前默认结论、适用的标准条款（如 DICOM PS3.4/PS3.15/PS3.18）与工程收益。
3. **备选方案（方案 B/C…）与对比矩阵**：至少列 1 个非默认备选方案，从安全性、标准符合性、实现复杂度、运维成本、对 Gateway 改动要求、长期演进（V1.x）六个维度对比（桌面评审类可给定性对比，Spike 类必须有定量判据）。
4. **威胁建模与影响分析**：STRIDE 简表或滥用场景分析（假冒身份、篡改、抵赖、信息泄露、拒绝服务、权限提升）+ 对 MoSCoW 范围与里程碑的影响。
5. **验证证据附件（`X0` 前必填；2026-12-31 `CVNA-M0-T10-S03` 已归档首批真实证据，见 §4.6）**：`SP0` 报告路径/章节、wire dump 脱敏哈希、压测原始指标或 DB 自检脚本输出、代码/契约 PR 链接与 commit SHA（写入 `Evidence Manifest` 或附件清单并算 SHA-256）。**PoC 结果只作 Spike 与 ADR 证据，不得冒充正式里程碑 `TC-*` 通过证据**（`02` §2.2）。
6. **对既有基线与跨仓契约的影响判定**：是否影响 `contracts/openapi/v1/`、`contracts/asyncapi/`、SC/Q/R DCS、`XGW-*` 外部任务或 Gateway 维护者契约；若影响，列出对应 `CR-Interface`/`CR-ADR` 编号与外部会签人。
7. **残余风险与回退/迁移路径**：采纳后剩余哪些风险（在 §5 登记对应 `R-*` 编号）、后续在哪个里程碑任务/TC 持续验证、若上线后发现不可行如何回退。
8. **空白签署栏**：结论勾选框（`[ ] 采纳为 Accepted`、`[ ] 有条件采纳并附条件说明`、`[ ] 不采纳并记录替代决策（须填替代 ADR/CR 编号）`）+ 主签与各会签角色栏（设计阶段留白 `____` 由本人填写；2026-12-31 `CVNA-M0-T10-S03` 实际签署记录见 §4.6 与各独立决策记录，无空白待签项）。

### 4.3 `ADR-011`～`ADR-021` 逐项评审卡

> 11 张卡“当前状态”全部为 `Proposed（本基线默认方案，待 M0 准入评审签署）`。Owner 角色采用 [04 §4.2](04_工作台账与任务分解.md) 标准角色名（括号内为角色编号便于对照，不是另造编号体系）。

#### ADR-011 跨医院共享（V1.0 移出实现）

- **当前 `status`**：`Accepted`
- **reviewProgress**：`已签署`（2026-12-31 `CVNA-M0-T10-S03`；裁决记录见 §4.6 与 `docs/decisions/` 独立决策记录）
- **默认方案（方案 A）**：V1.0 **不建 `ShareGrant` 表、不开放共享 API、不改 RLS 放行跨租户**；未来如重启跨院共享，必须经独立 ADR 修订 + 完整威胁建模 + 合规/隐私评审批准。
- **备选方案**：方案 B——V1.0 提前实现基于 `ShareGrant` 的跨租户读授权（含跨租户 RLS 策略放宽、共享撤销与审计）；方案 C——仅做“管理员导出离线包再人工传递”的体外流程（不改平台权限模型，也不构成平台内跨院共享功能）。
- **必须评审回答的核心问题**：①V1.0 试点业务闭环（本院 Gateway → Cloud VNA → 本院医生/科研受控导出）是否确实不需要平台内跨院共享？②一旦建 `ShareGrant` 表或跨租户 RLS 例外策略，会对 ADR-014 强制 RLS（`SET LOCAL app.tenant_id`）的哪个不变量造成结构性破坏（`FORCE RLS` 策略是否被迫引入跨租户 OR 分支而放大误写风险）？③是否有任何合规/业务方口头提出过 V1.0 跨院共享需求而未走 `CR-Scope`？
- **Owner 角色**：`技术负责人 / 总体架构师`（R01）主责，`安全工程师 / 安全负责人`（R08）与 `产品经理（PO）/ 业务验收负责人`（R25）共同把关。
- **验证 / 支撑任务与关联 Spike**：`CVNA-M0-T02`（模块契约边界检查：`BuildingBlocks`/契约草稿中无跨院共享接口）、`CVNA-M0-T03`（RLS 策略模板检查：策略表达式仅基于当前上下文 `tenant_id`，不存在跨租户共享 OR 例外）；桌面威胁建模评审。**无独立 `SP0` 字母项**（属范围与安全边界决策，由 RLS 原语设计与策略模板审查支撑）。
- **`X0` 前最小证据要求**：①ER/schema 草稿与迁移规划审查记录证明无 `share_grants`/`ShareGrant` 表；②OpenAPI 契约草稿路由清单证明无跨院共享 endpoint；③RLS Policy SQL 模板审查记录证明无跨租户放行分支；④未来 V1.x 若重启的准入前置条件清单（独立 ADR、威胁建模、渗透专项与 `CR-Scope`）。
- **关闭判据与签署要求**：方案 A 获确认即签署 `Accepted`（与 PRD `V1.0 明确不建` 范围完全一致）。**属于 §4.4 红线保留项：不允许通过“不采纳方案 A”在 V1.0 引入平台内跨院共享**；若 PO 未来坚持 V1.0 做跨院共享，必须在 `M0` 以重大范围变更 `CR-Scope` + `CR-ADR` 重新立项威胁建模并重评整个项目基线，在批准前 `X0` 按原红线口径裁决。必签角色：R01（主签）、R08、R25。

#### ADR-012 医疗级合规表述与 PHI 边界

- **当前 `status`**：`Accepted`
- **reviewProgress**：`已签署`（2026-12-31 `CVNA-M0-T10-S03`；裁决记录见 §4.6 与 `docs/decisions/` 独立决策记录）
- **默认方案（方案 A）**：产品与设计文档**不声明 HIPAA 认证或“绝对匿名/零风险去标识”**；指标标签（Prometheus label）与普通应用日志**严禁出现 PHI**；审计记录**只追加（Append-only）**不可篡改删除；去标识能力声明严格限定为 **DICOM PS3.15 指定 Profile 与显式列出的 Option 组合**，并保留 Burned-in PHI Fail-Closed 人工复核与已声明限制。
- **备选方案**：方案 B——宣称产品级 HIPAA 合规/认证或“完全匿名化保证”（**法律与技术上均不可支撑，直接排除**，不得作为正式备选）；方案 C——允许普通日志在 Debug 级别打印完整 DICOM Dataset 以便排障（仅允许在隔离离线 PoC 中使用**纯合成数据**且输出不出 `spikes/` 目录，任何共享/联调/准出环境一律禁止 PHI 入普通日志）。
- **必须评审回答的核心问题**：①现有 PRD、DCS 草稿与《已知限制》草稿中是否仍有“匿名化完成即可任意分发”“符合 HIPAA 认证”等绝对化措辞（若有须列入文档修正清单，本次设计基线已收敛，M0 复核落地）？②PS3.15 具体选定哪些 Profile（如 Basic Application Level Confidentiality Profile）与哪些 Option，Option 未选时哪些 UID/日期/身份字段会残留，是否已在 DCS/导出说明中向用户明示？③审计只追加如何在 PG 层面防应用角色 `UPDATE`/`DELETE`（表权限 `REVOKE` + 专用写入角色 + 防绕过触发器）？
- **Owner 角色**：`合规与隐私顾问（或合规负责人）`（R24）主责，`安全工程师 / 安全负责人`（R08）与 `技术负责人 / 总体架构师`（R01）会签。
- **验证 / 支撑任务与关联 Spike**：`CVNA-M0-T05`（PG Audit 只追加原语：验证非 owner 应用角色只有 `INSERT`/`SELECT` 权限、无 `UPDATE`/`DELETE` 权限的数据库层自检测试）、`CVNA-M0-T06`（CI 静态扫描规则设计：拦截 metrics label 白名单外标签与常见 PHI tag 打印模式）；为后续 `TC-SEC-003`（日志/异常/Trace/metrics PHI 扫描）、`TC-EXP-007`（Burned-in Fail-Closed）奠定验收规则。
- **`X0` 前最小证据要求**：①PS3.15 Profile/Option 选定矩阵（明确 Version/配置标识）及未去标识残留字段说明；②合规对外表述禁用词清单（禁“HIPAA Certified”“绝对匿名”等）已写入 `01`/DCS 编写规范；③`Audit` 只追加原语权限自检通过报告（证明应用连接角色执行 `UPDATE`/`DELETE` 审计表被 PG 拒绝）。
- **关闭判据与签署要求**：方案 A 获确认且审计原语 DB 权限自检通过 → `Accepted`。**属 §4.4 红线保留项：不得借“不采纳”允许日志/指标带 PHI、允许宣称 HIPAA 认证/绝对匿名或破坏审计只追加**。必签角色：R24（主签或并列主签）、R08、R01；建议 R25 知会确认。

#### ADR-013 5 薄 Host + 14 模块模块化单体

- **当前 `status`**：`Accepted`
- **reviewProgress**：`已签署`（2026-12-31 `CVNA-M0-T10-S03`；裁决记录见 §4.6 与 `docs/decisions/` 独立决策记录）
- **默认方案（方案 A）**：5 个薄 Host（`CloudVNA.ApiHost`、`CloudVNA.IngestionHost`、`CloudVNA.DicomWebHost`、`CloudVNA.DimseHost`、`CloudVNA.WorkerHost`，独立进程与端口）+ **14 个模块目录 = 13 个业务模块 + `BuildingBlocks` 共享内核**；`Events` **不是**第 15 个模块项目（`events` 仅是 PG 基础设施 schema，集成事件契约在各发布方模块 `.Contracts`，信封接口在 `CloudVNA.Modules.BuildingBlocks.Contracts`）；OHIF 静态产物由边缘层提供，**不设 `ViewerHost`**；模块间禁跨层引用与跨表直改（只能通过对方 `.Contracts` 公开接口或经 Outbox 集成事件协作）。程序集/命名空间根名 `CloudVNA.Modules.<Module>.<Layer>`。
- **备选方案**：方案 B——合并为更少 Host（例如全部 HTTP+DIMSE 合一进程），节省少量部署连接数但耦合扩缩容与故障爆炸半径；方案 C——直接拆成微服务（每模块独立 DB schema 独立部署 + 网络 RPC），显著放大 V1.0 分布式事务与运维复杂度（与 ADR-015 纯 PG Outbox 单体事务基线冲突，不推荐 V1.0 采纳）。
- **必须评审回答的核心问题**：①5 个 Host 的监听端口、职责边界与故障隔离矩阵是否明确（如 `DimseHost` 卡死是否影响 `ApiHost`/`IngestionHost` 普通管理面）？②共享同一个 PG 实例时，“模块化单体不跨模块直改表”如何由架构测试（`tests/architecture/`）与 DbContext/仓储依赖可见性强制落地，而不是靠自觉？③`SP0-A` 若发现 fo-dicom 事件循环模型要求 `DimseHost` 特定宿主生命周期，是否与薄 Host 边界冲突（`SP0-A` 重点输入）？
- **Owner 角色**：`平台/后端架构师`（R02）主责，`技术负责人 / 总体架构师`（R01）审批。
- **验证 / 支撑任务与关联 Spike**：`CVNA-M0-T01`（Solution 结构与 Directory.Build.props 包版本统一）、`CVNA-M0-T02`（5 Host + 14 模块骨架与 NetArchTest/架构依赖测试规则落地）；`SP0-A`（`CVNA-M0-T07`）宿主模型兼容性输入。
- **`X0` 前最小证据要求**：①Solution 骨架目录树快照与 14 个模块清单（证明恰好 13 业务模块 + `BuildingBlocks`，无 `src/modules/Events/`、无 `ViewerHost`）；②架构测试规则清单及运行通过日志（验证 `Domain` 不引用 `Infrastructure`、跨模块不引用他模块 `Domain`/`Infrastructure`、无跨模块 DbContext 直改表引用）；③5 个 Host `Program.cs` 组合根只装配本 Host 所需模块与接口的说明。
- **关闭判据与签署要求**：骨架与架构测试通过、14 模块与 5 Host 边界无歧义 → 签署 `Accepted`（若方案 A 主体不变，程序集命名等实施细节写入 ADR 正文备注）。允许在不破坏“模块化单体 + 禁跨表直改 + 薄 Host 职责清晰”前提下的内部程序集组织细化（走 §3.1 `CR-ADR` 若改目录规则）；**不得“不采纳”后改成无边界的单一大杂烩工程或共享 DbContext 跨模块乱改表**。必签角色：R02（主签）、R01、R22（QA 确认架构测试可执行）。

#### ADR-014 共享 PostgreSQL + 强制 RLS + 分型上下文

- **当前 `status`**：`Accepted`
- **reviewProgress**：`已签署`（2026-12-31 `CVNA-M0-T10-S03`；裁决记录见 §4.6 与 `docs/decisions/` 独立决策记录）
- **默认方案（方案 A）**：共享 PostgreSQL 16 数据库、按模块划分独立 schema 与表前缀（权威 schema 名如 `tenancy`、`identity`、`gateways`、`storage`、`ingestion`、`dicom_meta`、`sc`、`manifest`、`export`、`lifecycle`、`audit`、`qr` 等，事件基础设施表在 `events` schema 由基础设施迁移统一管理）；所有含 `tenant_id` 的业务表强制 `ENABLE ROW LEVEL SECURITY` + **`FORCE ROW LEVEL SECURITY`**；应用数据库角色**非表 owner 且无 `BYPASSRLS`**；请求/任务内使用参数化 `SET LOCAL app.tenant_id`（事务级 `SET LOCAL` 防连接池跨请求残留）+ EF Core 全局查询过滤器双保险；上下文分 **User（`UserTenantContext`）/ Gateway（`GatewayTenantContext`）/ Platform（`PlatformTenantContext`）** 三类分型；平台跨租户运维须工单/审批 + 独立 DB 角色 + 双人审批与独立审计。
- **备选方案**：方案 B——每租户独立 PG 数据库/schema（隔离更强但跨租户平台运维、迁移与连接池管理复杂，与 ADR-001 共享云平台控制面集中模型不符）；方案 C——仅靠应用层代码 `WHERE tenant_id = ?` 不加 RLS（任何一次漏写 WHERE 就跨租户泄露，不满足医疗多租户纵深防御，**明确不推荐且不得作为默认替代**）。
- **必须评审回答的核心问题**：①PgBouncer/ADO.NET 连接池在复用物理连接时，`SET LOCAL`（事务结束自动复位）与 `DISCARD ALL`/复位钩子配合能否保证零跨租户残留（关联 `TC-MT-004` 连接池切换 1000 次零残留场景）？②平台跨租户上下文（`PlatformTenantContext`）走独立非 `BYPASSRLS` 通配策略还是专用受控 DB 角色 + 会话审批令牌，如何防普通应用角色伪造 `app.is_platform` GUC 变量？（关键设计点：**绝不能用普通用户可自行 `SET` 的自定义 GUC 字符串作为唯一放行条件**——应结合 DB 角色成员关系 `pg_has_role` / 独立受限角色 / 数据库端校验函数，使普通应用连接即使执行 `SET app.tenant_id='...'` 也只能在自身有权角色与已验证上下文内工作，平台跨租户必须切换受审计的数据库角色/独立连接串与审批票据）；③EF 全局过滤器对原生 SQL / Dapper / 存储过程查询是否可能漏过滤（要求原生 SQL 仍受 RLS 强制兜底）？
- **Owner 角色**：`平台/后端架构师`（R02）与 `后端工程师（平台与基础设施方向）`（R03）联合主责，`安全工程师 / 安全负责人`（R08）独立安全把关。
- **验证 / 支撑任务与关联 Spike**：`CVNA-M0-T03`（`CloudVnaDbContext`、迁移链与 RLS 原语）、`CVNA-M0-T04`（分型上下文与 EF/SQL 拦截器原语）；引用后续 `TC-MT-002`（ENABLE+FORCE 与 Policy 完备性）、`TC-MT-004`（连接池切换 1000 次）、`TC-MT-006`（EF 过滤器与 RLS 独立双防线）作为 M0 原语验证设计输入（M0 原语自检脚本可在 `CVNA-M0-T03`/`T04` 先行验证非业务原型表）。
- **`X0` 前最小证据要求**：①RLS Policy SQL 模板（含 `tenant_id` 策略与 `FORCE RLS`）与 `pg_class.relrowsecurity/relforcerowsecurity`、角色 `rolbypassrls` 自检 SQL 输出；②`SET LOCAL` + 连接池复用与上下文清理的原型验证报告（证明连接归还池后下一请求无前一租户上下文）；③普通应用角色尝试伪造平台上下文 GUC 不生效的安全分析结论与原型验证记录；④`events` schema 的 `outbox_message`/`inbox_message` 同样带 `tenant_id` 与适当 RLS/写入约束的确认（平台分发器读取 Outbox 的受控权限模型明确，防投递时串租户写入业务表）。
- **关闭判据与签署要求**：默认安全模型（ENABLE+FORCE RLS、非 owner 非 BYPASSRLS 应用角色、事务级上下文 + EF 双保险、三类分型与平台受控通道）经安全负责人评审认可、原型自检无结构性绕过路径 → `Accepted`。**属 §4.4 红线保留项：不得通过“不采纳”取消 FORCE RLS、给应用角色授 `BYPASSRLS` 或改为仅靠应用层 WHERE 过滤**。必签角色：R02（主签）、R08（安全必签）、R01、R22。

#### ADR-015 纯 PostgreSQL Outbox（无消息 Broker）

- **当前 `status`**：`Accepted`
- **reviewProgress**：`已签署`（2026-12-31 `CVNA-M0-T10-S03`；裁决记录见 §4.6 与 `docs/decisions/` 独立决策记录）
- **默认方案（方案 A）**：V1.0 业务表写入与 Outbox 事件写入（`events.outbox_message`）在**同一个 PG 本地事务**提交，不引入 RabbitMQ/Kafka 作为 V1.0 必需消息 Broker；Worker 通过轮询 + 行级抢占锁（如 `FOR UPDATE SKIP LOCKED`）或受控分发器拉取投递，消费者侧实现 **Inbox 幂等（`events.inbox_message` 或消费者去重表）**与失败重试、**DLQ（死信队列/死信表）**与人工重放入口；未来若业务量级或拓扑需要引入 Broker 必须另立独立 ADR 评审。
- **备选方案**：方案 B——V1.0 直接引入 RabbitMQ / Kafka 承担跨模块异步事件（需解决“业务 DB 事务与 Broker 发送双写一致性”，仍需 Outbox 或事务消息组件，增加部署运维组件与许可/安全维护面）；方案 C——不用 Outbox 表，业务提交后直接内存 `Channel`/进程内事件总线分发（进程重启即丢事件、多副本不保证消费一次，**违反数据不丢底线，明确排除**）。
- **必须评审回答的核心问题**：①`SKIP LOCKED` 轮询在多 Worker 并发下的吞吐上限与轮询间隔/空转 CPU 成本是否满足 SC 验证、索引、通知等任务的吞吐与延迟目标（NFR-06 等）？②事件严格顺序需求（如同一 `sessionId`/`instanceId` 的 `InstanceObjectStored` 与 `StudyTransferClosed` 先后顺序）如何保证——单条事件投递无序时由聚合投影按状态机幂等收敛还是按聚合键分区串行消费？③DLQ 与“至少一次投递”语义下消费者副作用（发 SC 反向连接、写 BYOS Manifest、发外部 Webhook）如何做到幂等不重复触发？
- **Owner 角色**：`平台/后端架构师`（R02）与 `后端工程师（平台与基础设施方向）`（R03）主责，`运维 / SRE 负责人`（R20）评估运维与监控面。
- **验证 / 支撑任务与关联 Spike**：`CVNA-M0-T05`（PG Outbox/Inbox 与 Audit 只追加原语：实现事务内 Outbox 写入接口原型与 `SKIP LOCKED` 抢占、Inbox 去重表结构与死信状态字段原型，在 `spikes/` 或 M0 原语自检中做多并发抢取消耗测试）。无独立 `SP0-A`～`D` 字母项（由 `CVNA-M0-T05` 原语基准实验直接支撑）。
- **`X0` 前最小证据要求**：①`events.outbox_message` / `events.inbox_message` 表结构草案（含 `tenant_id`、事件类型、`schemaVersion`、聚合 ID、状态/尝试次数/下次重试时间、幂等键唯一约束）与迁移归属说明（归 `CloudVNA.Infrastructure` 统一迁移链，不设 `src/modules/Events` 项目）；②多并发消费者抢占实验数据（无重复抢占同一未处理消息、消费者宕机后租约可接管、重启后未投递消息 0 丢失）；③乱序/重复投递下消费者幂等设计说明与后续对应里程碑验证用例映射。
- **关闭判据与签署要求**：原语原型验证无丢消息、并发抢占与幂等机制成立，且吞吐粗测无明显结构性瓶颈（若出现瓶颈给出分区表/索引/批量领取优化结论且不改变纯 PG 路线）→ `Accepted`。若 M0 实验表明 PG 轮询在目标规模存在不可解硬瓶颈，可经正式 `CR-ADR` 论证替换方案 B（仍需保留 Outbox 模式解决双写一致性问题，绝不改成无 Outbox 的裸发 MQ）。必签角色：R02（主签）、R01、R20、R22。

#### ADR-016 Canonical Part 10 字节与 RFC 9530 Digest

- **当前 `status`**：`Accepted`
- **reviewProgress**：`已签署`（2026-12-31 `CVNA-M0-T10-S03`；裁决记录见 §4.6 与 `docs/decisions/` 独立决策记录）
- **默认方案（方案 A）**：Gateway 落盘 Spool 时**一次性生成规范 PS3.10（Part 10）字节**（含 128 字节前导 + `DICM` 前缀与文件元数据集，保留私有属性与像素原始传输语法不二次解压重编码），SHA-256 对该最终落盘字节计算；HTTP 请求携带符合 **RFC 9530** 的 `Digest: sha-256=:<base64>:` 头；云端**不改写业务对象字节流**（接收时按流式边读边算 SHA-256 与声明字节数核对，存储与后续 WADO 按字节返回 Canonical 字节，确保 Gateway 哈希、云端存储哈希、WADO 下载哈希三方可对拍；ETag 是 S3/BYOS 对象版本/存储不透明标识，**绝不把 S3 ETag 当成文件 SHA-256 使用**）。
- **备选方案**：方案 B——云端接收原始 Dataset 后由云端重新序列化为 PS3.10 再算哈希（云端重序列化会改变字节布局、私有标签写法或传输语法，导致 Gateway 端 Spool 字节哈希与云端对象哈希永远对不上，**破坏可核验性与 WADO 字节一致性，明确排除**）；方案 C——使用 HTTP `Content-MD5` 或自定义 `X-Content-SHA256` 头代替 RFC 9530 `Digest`（`Content-MD5` 算法弱且非 RFC 9530 现代标准，`X-*` 私有头无标准通用性；自定义头仅可作内部追踪不作权威契约，故不作为默认）。
- **必须评审回答的核心问题**：①反向代理（Nginx/YARP）、网关或 HTTP 客户端在请求途中是否会做透明解压/分块重编码或剥离 `Digest` 头导致签名/校验不一致（配置禁改请求体编码）？②`Digest` 正则 `^sha-256=:[A-Za-z0-9+/]{43}=:$`（标准 32 字节 SHA-256 的 Base64 固定以 1 个 `=` 结尾，冒号包夹格式严格校验）遇到非法 Base64、错误算法名（如 `sha-512`）或前后空白时的 HTTP 400 错误码枚举映射是否已在 OpenAPI 冻结？③SHA-256 正确但声明 `byteSize` 差 1 字节、或文件 A 内容塞文件 B 的哈希等交叉不匹配场景（`TC-ING-008`/`009`）是否都在解析边界 fail-closed 拒收且不产生可用对象？
- **Owner 角色**：`入库链路负责人`（R09）与 `存储后端负责人`（R04）联合主责，`PKI / 机器身份负责人`（R07）/ `安全工程师 / 安全负责人`（R08）审防篡改语义。
- **验证 / 支撑任务与关联 Spike**：`SP0-B`（`CVNA-M0-T08`：验证 `Digest: sha-256=:<base64>:` 头解析与边传边算 SHA-256 不整文件入内存、流式哈希与最终文件哈希一致率 100%）；`CVNA-M0-T06`（契约草稿 `Digest` 头 pattern 正则与错误码 OpenAPI Schema 校验）；与 Gateway 侧 `XGW-005`（规范字节流式上传与 RFC 9530 `Digest`）契约对齐。
- **`X0` 前最小证据要求**：①`SP0-B` 报告中关于流式 SHA-256（进程 RSS 增量 `< 256 MiB` 约束下 1 GiB 文件哈希一致率 100%）的实测记录；②Canonical PS3.10 生成规则书面规范（文件元信息组长度、Transfer Syntax UID 保留规则、字节序与小端 Explicit VR 约定）并知会 Gateway `XGW-005` 对齐；③`Digest` 头 ABNF/正则与负向拒绝用例清单纳入 OpenAPI 契约草稿。
- **关闭判据与签署要求**：`SP0-B` 流式 SHA-256 相关判据通过、`Digest` 格式规范冻结且与 Gateway 侧消费方式无歧义 → `Accepted`。**属 §4.4 红线保留项：不得改为“云端重序列化后自算哈希”或“忽略 `Digest` 头不一致照单全收”**（Gateway 侧 Spool 哈希与云端核验一致是 SC 数据不丢与可核验信任的根基）。必签角色：R09（主签）、R04、R01、R08（防篡改确认）。

#### ADR-017 两阶段流式上传（DB 事务不包对象写入）

- **当前 `status`**：`Accepted`
- **reviewProgress**：`已签署`（2026-12-31 `CVNA-M0-T10-S03`；裁决记录见 §4.6 与 `docs/decisions/` 独立决策记录）
- **默认方案（方案 A）**：严格三阶段——**TX1 短事务**在 PG 内完成幂等键检查与 `objectId`/上传占位记录登记后提交；**阶段②（无 DB 长事务）**在事务外将流式字节写入 BYOS（Multipart 或流式 Put）并核对 SHA-256/字节数/对象元数据；**TX2 短事务**在 PG 内原子写入 `StorageObject`/实例引用与 Outbox 记录并推进可索引状态。禁止持有数据库事务/连接跨越 S3 HTTP 对象写入；异常中断或 TX2 失败遗留的 BYOS 孤儿对象/未完成 Multipart 由 **Orphan GC（宽限期 + DB 引用差集核对）**安全回收，宽限期内绝不误删刚上传尚未落 TX2 的在途对象。
- **备选方案**：方案 B——把整个 S3 上传包在 PG 事务/连接锁内直到上传完成再 commit（上传大文件或客户端慢传时长期占着数据库连接、锁与 `Snapshot`，连接池瞬间耗尽并产生锁级联，**明确排除**）；方案 C——先写 BYOS 成功后再写 DB 占位（无预登记则并发重试与配额扣减无法事前防超，孤儿识别窗口也难以区分“正在上传”与“垃圾残留”）。
- **必须评审回答的核心问题**：①三阶段之间进程被 `SIGKILL -9` 强杀（如 `TC-ING-018` 在 TX1 提交后、Multipart 上传 50% 时、TX2 开始前三个断点强杀）后的恢复路径与客户端重试幂等回执语义分别是什么（能否安全接管租约或安全重传而不产生双份可用对象）？②Orphan GC 的“宽限期”取值与对象创建时间/心跳续约机制如何保证绝不回收正在被另一慢速上传进程引用的 Multipart 对象（`objectId`/UploadId 登记时刻与引用状态核对逻辑）？③配额预留/扣减在哪一阶段记账，失败/Abort 时如何释放而不出现“配额被永久吃光”或“未确认先释放导致超卖”（`BYOS Head 未确认删除成功不得扣减配额` 红线的对称约束）？
- **Owner 角色**：`入库链路负责人`（R09）与 `存储后端负责人`（R04）联合主责，`后端工程师（平台与基础设施方向）`（R03）审事务边界。
- **验证 / 支撑任务与关联 Spike**：`SP0-B`（`CVNA-M0-T08`：S3 流式 Multipart ≥100 MiB 边界与中断 Abort 实测、条件写与 `objectVersionId` 固定读取行为）；`CVNA-M0-T03`/`T05`（短事务与 Outbox 同事务原语边界确认）；为后续 `CVNA-M3-T03`（两阶段状态机与租约接管）、`CVNA-M3-T04`（Multipart 失败 Abort/幂等回执）、`CVNA-M1-T08`（Orphan GC 宽限期+引用差集）和 `CVNA-M3-T09`（故障注入）冻结接口与状态机契约。
- **`X0` 前最小证据要求**：①两阶段状态机状态迁移表与非法迁移拒绝清单（M0 冻结状态机枚举，与 ING 正文字段名一致）；②`SP0-B` Multipart Abort/未完成分片清理与对象版本固定读取实验记录；③Orphan GC 安全删除的“双核对”规则说明（创建时间早于安全宽限阈值 + DB 无任何有效引用/活跃租约才允许清理）及对应测试场景设计（映射 `TC-STO-009`/`TC-ING-018` 等真实 TC）。
- **关闭判据与签署要求**：状态机无歧义、无长事务写 S3、异常中断可通过幂等键与租约恢复且 Orphan GC 规则明确不误删在途对象 → `Accepted`。**属 §4.4 红线保留项：不得改为持 DB 长事务上传对象，也不得允许无宽限期/无引用差集核对的“立即清空未入库对象”式 GC**。必签角色：R09（主签）、R04、R01、R03。

#### ADR-018 跨仓契约唯一真源与消费方式

- **当前 `status`**：`Accepted`
- **reviewProgress**：`已签署`（2026-12-31 `CVNA-M0-T10-S03`；裁决记录见 §4.6 与 `docs/decisions/` 独立决策记录）
- **默认方案（方案 A）**：OpenAPI / JSON Schema / AsyncAPI / DCS 快照存 Cloud VNA 仓 `contracts/` 目录并发布带哈希的**不可变契约包**（tag 格式 `contracts/v<MAJOR>.<MINOR>.<PATCH>`，如 M3 `contracts/v1.0.0`，后续兼容变更升 MINOR 发新 tag，**已发布 tag 永不原地覆盖**，详见 [05 §5](05_进度跟踪与变更控制.md) 与 [01 §7.2](01_研发总体计划与工程规范.md)）；Gateway 按明确 `tag` + `commitSha` + `contractSha256` 消费，跨仓接口以 HTTP/JSON 与 DIMSE 线级协议对齐；**严禁跨仓共享内部 C# `Domain`/`Entity`/内部 DTO NuGet 包**（避免内部实现重构直接编译绑架外部仓）。
- **备选方案**：方案 B——两仓共建共享 `CloudVNA.Contracts` NuGet 程序集包并通过内部 NuGet 源分发（Gateway 与云端技术栈当前虽同生态但版本发布节奏不同，NuGet 隐式传递依赖与内部 DTO 耦合易引发跨仓编译破坏，且 DIMSE DCS/线级细节无法靠 C# DTO 表达）；方案 C——不建 `contracts/` 目录，接口只写在 Word/Markdown 表格里人工照抄实现（无机器可校验 Schema、无契约测试基准、漂移无法被 CI 拦截，**明确排除**）。
- **必须评审回答的核心问题**：①契约包的不可变发布由谁打 tag（本仓维护者）、Gateway 维护者如何在 PR 中锁定版本（tag + SHA-256 双重固定）？②Schema `additionalProperties: false` 收紧规则下，请求新增可选字段与响应新增字段各自何时算破坏变更（见 [01](01_研发总体计划与工程规范.md) L253–256 与 [05 §5.2](05_进度跟踪与变更控制.md)），如何与 Gateway 端反序列化配置（如 System.Text.Json 默认忽略未知字段 vs 严格模式）实测对齐？③跨仓契约冲突裁决中“外部 Gateway 维护者本人会签”（`CR-Interface`）如何在跨仓流程执行，谁有权代表 Gateway 签署（本仓绝不代签外部维护者姓名）？
- **Owner 角色**：`技术负责人 / 总体架构师`（R01）与 `平台/后端架构师`（R02）主责，`外部团队接口人（Gateway 仓维护者代表）`（R27）负责跨仓确认对接（本人签署由外部维护者本人完成）。
- **验证 / 支撑任务与关联 Spike**：`CVNA-M0-T06`（CI 契约门禁：OpenAPI/JSON Schema lint、契约快照差异检测、契约包 `SHA256SUMS` 生成与校验脚本规范、检查仓库中无共享内部实体/DTO 跨仓包引用）；`CVNA-M0-T10`（契约包目录结构与首版草稿组织）；与 `XGW-001`（Gateway `v1.0.0` 基线冻结与契约快照审计）对接。
- **`X0` 前最小证据要求**：①`contracts/` 目录规划结构说明（`openapi/v1/`、`asyncapi/`、DCS 快照位置等，在 M0 正式建立，本次不预建）；②契约打包与 SHA-256 清单生成规则说明（哪些文件纳入 `contractSha256` 计算、如何防 CRLF/LF 换行差异导致跨 OS 哈希不一致——规定统一 LF 规范化与归档字节规则！）；③跨仓消费与版本锁定流程书面记录（含 `CR-Interface` 会签矩阵对接 [05 §6.3](05_进度跟踪与变更控制.md)）。
- **关闭判据与签署要求**：契约唯一真源目录规则、不可变 tag 纪律与 `CR-Interface` 会签机制确认可行，`CR-Interface` 流程获得本仓架构与外部接口角色认可（外部维护者本人对其消费侧承诺签署，无人代签）→ `Accepted`。允许对打包脚本实现细节做非破坏性补充；**不得改为靠人肉复制接口文档或共享内部数据库实体 DTO NuGet**。必签角色：R01（主签）、R02、R22；跨仓消费侧确认栏由外部 Gateway 维护者本人填写（当前留 `____`）。

#### ADR-019 SC 反向关联与 `G-SC-SITE` 站点门禁

- **当前 `status`**：`Accepted`
- **reviewProgress**：`已签署`（2026-12-31 `CVNA-M0-T10-S03`；裁决记录见 §4.6 与 `docs/decisions/` 独立决策记录）
- **默认方案（方案 A）**：V1.0 固定采用**新反向 Association**（Cloud VNA 作为新 Requestor/SCU，Gateway 作为 Acceptor/SCP）发送 `N-EVENT-REPORT`；Role Selection 正向 Gateway 请求 `RQ (SCU-role=1, SCP-role=0)`/`AC (1,0)`，反向 Cloud VNA 请求 `RQ (SCU-role=0, SCP-role=1)`，**仅当 Gateway AC 明确回 `SCP-role=1` 即 `(0,1)` 时**云端才发送 N-EVENT-REPORT；反向 Calling AE == 原正向 Called AE（默认 `CVNA_SC_SCP`），Called AE == 预登记 `callbackAeTitle`；反向目标网络地址只来自预登记 `GatewayCallbackProfile` 白名单（防 SSRF）；云→院网络路径必须端到端 **DICOM TLS**（PS3.15，与 HTTPS mTLS 分离校验）；技术闭环在 `M4` 验收（`X4`），**生产站点启用 SC 必须通过逐站点独立 `G-SC-SITE`**（`M6` 正式执行规则核验、`X6` 统一核验，过全部 11 项核验 + 五项签署才可置 `SiteStorageCommitmentEnabled=true`，未过站点强制 `false` + `rehearsalOnly=true` 并显示预演横幅；单一申请站点未过不阻塞 `X6` MVP，所有试点目标站点必须在 `X9` 前通过）。
- **备选方案**：方案 B——复用正向已释放前的同一 Association 发 N-EVENT-REPORT（需长挂关联、跨 NAT/会话边界超时管理复杂，且违反基线已确定的“正向关联先释放、结果经新反向关联送达”规则；且若复用正向关联则无法做到正向释放后 Gateway 重启/重连下独立可靠通知）；方案 C——用 HTTPS Webhook 回调或 Gateway 定时 HTTPS GET 轮询替代 N-EVENT-REPORT（**违反 PS3.4 Push Model 标准与 ADR-009**，HTTPS 拉取只能作为只读运维镜像 `forOperationalReconciliationOnly=true`，绝不驱动 Gateway 侧唯一写点 `Committed`）；方案 D——放开 `G-SC-SITE` 让全部站点自动开启 SC（跨院反向网络/证书/AE 配置未逐站核验即开 SC 将导致大规模通知失败与误 `Committed` 风险，**明确禁止**）。
- **必须评审回答的核心问题**：①`SP0-A` 能否在锁定 fo-dicom 版本下精确控制 Role Selection AC 位与反向 Command Set（`0x0100` N-EVENT-REPORT-RQ，`0x8100` RSP `0x0000`），在 AC `SCP-role=0` 时**0 帧 N-EVENT-REPORT PDU 发出**？②PS3.4 字段细节（`1198`/`1199` Type 1C：EventType 2 成功=0 时 `1199` 整个属性省略；Failure Reason VR `US` 仅 5 值 `0x0110/0x0112/0x0213/0x0122/0x0119`；`0x0122` 只属于 Failure Reason 绝不作 RSP `Status`；恒省略 `0008,0054`/`0088,0130`/`0088,0140`；结果集冻结落库一次决定由 DB Trigger 禁改）在 fo-dicom 构造器中是否可完全显式控制？③目标站点医院内网→云端可达容易但**云→院内网反向 DICOM TLS 连接**的网络通路方案（专线/VPN/受控反向隧道与防火墙 ACL）是否有现实可行路径（关联 `R-009` 与 `XGW-010`）？④冻结落库后的 `NotificationAttempt` 重试与迟到 `0x0000` 收敛（`outboundMessageId` 匹配迟到成功可从 `NotifyRetrying` 收敛 `Reported`，状态机**无 `Acknowledged`**）在协议状态机层面是否自洽？
- **Owner 角色**：`DICOM/SC 负责人`（R11）主责，`安全工程师 / 安全负责人`（R08）审 TLS/AE/防 SSRF，`运维 / SRE 负责人`（R20）审网络路径，`技术负责人 / 总体架构师`（R01）批准。
- **验证 / 支撑任务与关联 Spike**：**`SP0-A`（`CVNA-M0-T07`，直接核心证据来源）**：6 组线级报文/PDU 断言 6/6 全部实测通过、反向对端回 `SCP-role=0` 时 0 帧 N-EVENT-REPORT PDU 发出、wire dump（脱敏）可作为后续 `TC-SC` 基线向量、DICOM TLS 双向握手与证书指纹读取实测；`XGW-008`/`XGW-009`/`XGW-010` 跨仓接口需求确认（外部任务当前由外部维护者排期，M0 以 PoC 模拟 Acceptor 验证云端侧协议正确性，同时明确 PoC 对端不等于真实 Gateway 联调通过）。
- **`X0` 前最小证据要求**：①`SP0-A` 6/6 PDU 断言实测原始报告、PCAP/wire dump（脱敏）SHA-256 与 Role Selection 负向 0 帧证据；②`SP0-A` 对 DICOM TLS 证书指纹读取与 Calling AE 获取能力的验证结论（若库钩子受限，记录已验证的底层 PDU/TLS 扩展点实现路径）；③站点 `G-SC-SITE` 11 项 `SITECHECK-01`～`11` 与放行/关闭开关规则的映射确认（与 `03` M6、`04` §7.3 一致）。
- **关闭判据与签署要求**：`SP0-A` 全部 Go 判据实测通过且 `G-SC-SITE` 逐站点独立门禁规则获架构/安全/运维共同确认 → `Accepted`（若仅需调整 fo-dicom 适配层封装方式，在详细 ADR 中记录适配设计，不改变标准线级行为）。**属 §4.4 红线保留项：绝不允许因 Spike 困难就降级为“HTTPS 拉取置 `Committed`”“不检查 Role Selection AC 位也发 N-EVENT-REPORT”“取消 DICOM TLS”或“取消 `G-SC-SITE` 全站自动开启”**（任何这类变更须走最高级别正式 ADR/契约变更并重新评估是否还符合 PRD 的 Storage Commitment 定义，未获批前 `SP0`/`X0` 不得 Pass）。必签角色：R11（主签）、R08、R20、R01、R22。

#### ADR-020 DICOMweb 完整声明与受控 STOW

- **当前 `status`**：`Accepted`
- **reviewProgress**：`已签署`（2026-12-31 `CVNA-M0-T10-S03`；裁决记录见 §4.6 与 `docs/decisions/` 独立决策记录）
- **默认方案（方案 A）**：按 DICOM PS3.18 **`2026e`** 版本声明覆盖 Retrieve M 项（含 Rendered 四资源与 §8.7.4 声明媒体类型矩阵）与 QIDO 6 个 M 资源及必选媒体类型（`application/dicom+json` 顶层数组、XML multipart 等），`OPTIONS {BaseURI}` Capabilities 只声明实际实现并验证过的能力；WADO Retrieve 按 BYOS Canonical 字节（非转码路径）返回且支持声明的 multipart 媒体类型；**STOW-RS 默认关闭且不作为主入库路径**（主入库路径固定为 Gateway 两阶段流式上传 + SC）；认证 Token/Bearer **绝不放入 URL 查询参数**（防代理日志与浏览器历史泄露），走 Header 与受控 BFF 令牌注入。
- **备选方案**：方案 B——为适配 OHIF 方便而开放 STOW-RS 作为主上传入口（破坏 Gateway 机器身份 mTLS + Canonical `Digest` + 会话 `close` 期望集冻结的统一入库信任链，**不作为主路径开放**；确需保留调试受控开关时默认 `false` 且非 `Must` 声明项，在 M0 评审明确边界）；方案 C——裁剪 QIDO/Rendered 的部分 M 资源声明以减少 M6 工作量（违反 PS3.18 M 项完整性承诺与 `MVP` DoD 对 DICOMweb 声明的要求；若经实测某具体非 M 可选项不支持可不声明，但 **M 项不得虚报也不得随意缩水**，`SP0-C` 负责验证 OHIF 所需资源恰好落在声明矩阵内）。
- **必须评审回答的核心问题**：①锁定 OHIF 版本默认发起的数据源请求（QIDO 参数、`includefield`、WADO multipart 类型、Rendered 或 frames 参数）是否 **100% 落在 PRD §11.3–11.4 声明矩阵内**（`SP0-C` 硬判据）？若超出，需要哪些 `dataSource` 定制配置裁剪点？②`application/dicom+json` 返回体在顶层是数组、空结果返回 `204` 等 PS3.18 语义与 OHIF 解析是否一致？③Rendered 的 `image/jpeg`、`text/plain`（若有对应项，严格按 PRD/SC 声明矩阵）等 §8.7.4 声明媒体类型与 `URI`/`REST` 路由区分如何避免“声明支持却返回 406/500”（对应 `TC-DWEB-012`/`013`）？
- **Owner 角色**：`DICOMweb/Viewer 负责人`（R15）主责，`测试 / QA 负责人`（R22）与 `安全工程师 / 安全负责人`（R08）（审 Token 不入 URL、BFF/CORS/CSRF）会签。
- **验证 / 支撑任务与关联 Spike**：**`SP0-C`（`CVNA-M0-T09` 内 `SP0-C` 子项）**：锁定 OHIF 精确版本号与 commit/包 tarball SHA-256 写入 `m0-conformance-baseline.md`；在 `spikes/` 实验静态服务或最小 mock 传输层与协议回放（明确只作 Spike 证据不作业务 TC 证据，`02` §2.2）验证首屏 CT/MR 渲染非空、窗宽窗位正常、请求资源 100% 落在声明矩阵内或形成明确 `dataSource` 适配清单；`dicomweb-capabilities-draft.json` 草稿仅含已证实支持项。
- **M0 实证回写（2026-12-31，`CVNA-M0-T09-S04`，不改变 `Proposed` 状态）**：`SP0-C = Go（带适配条件）`——OHIF `@ohif/app@3.14.0` 版本/tarball/`dist` 树哈希锁定、CT/MR 首屏渲染与窗宽窗位通过；首屏仅触发 `4/18` 声明资源（全部 `200`），发现 `/thumbnail` 越界并形成 `SP0C-A01`–`A06` 适配清单，`14` 项未触发声明与 `SP0C-L01`–`L04` 留待 M6 补测，不得宣称矩阵全覆盖；证据：[m0-sp0-spike-report.md](../verification/m0-sp0-spike-report.md) §7、[t09-s04-sp0cd-conclusion-report.md](../verification/artifacts/m0/t09-s04-sp0cd-conclusion-report.md)、[t09-s02-sp0c-datasource-request-matrix.md](../verification/artifacts/m0/t09-s02-sp0c-datasource-request-matrix.md)。`Accepted` 裁决仍由 `CVNA-M0-T10-S03` 按关闭判据完成。
- **`X0` 前最小证据要求**：①`m0-conformance-baseline.md` 中锁定的 OHIF 版本与 tarball SHA-256 及 PS3.18 引用版本 `2026e` 核对记录；②`SP0-C` 首屏渲染与窗宽窗位交互通过证据、OHIF 请求 URL/Header 脱敏回放日志与 PRD §11.3–11.4 矩阵逐条对拍表（100% 覆盖或适配清单明确）；③`dicomweb-capabilities-draft.json` 草稿与“STOW 默认关闭、Token 不入 URL”配置约束核查记录。
- **关闭判据与签署要求**：`SP0-C` 通过（OHIF 可在声明矩阵内工作且有明确可落地的 dataSource 适配方案），Capabilities 草稿无虚报资源 → `Accepted`。若 OHIF 需要超出当前声明矩阵的非 M 能力，必须在 M0 明确适配方案并通过 `CR-Interface`/`CR-Baseline` 评审如何在不虚报标准 M 能力下处理，不能悄悄把客户端非标准参数塞进公开 Capabilities。必签角色：R15（主签）、R01、R22、R08（Token/CORS 安全项）。

#### ADR-021 Q/R 机器主体与受控 Retrieve 目标

- **当前 `status`**：`Accepted`
- **reviewProgress**：`已签署`（2026-12-31 `CVNA-M0-T10-S03`；裁决记录见 §4.6 与 `docs/decisions/` 独立决策记录）
- **默认方案（方案 A）**：桌面 viewer 默认使用独立 **DICOM TLS 设备证书主体**（审计记录 `principal_type=Device`，证书指纹精确匹配有效凭证），并要求 **Calling AE 与证书主体绑定校验**（AE/IP 单独不构成认证）；User Identity Negotiation 作为补充按 `SP0-D` 实测支持模式逐项声明；归属 **Q/R 机器主体授权策略（`DicomClientPrincipal`）与 `RetrieveDestination` 目标策略表在 `DicomQueryRetrieve` 模块（`qr` schema，权限 `qr-destination:manage`）**，不在 `Gateways` 模块；C-ECHO/C-FIND/C-GET 为 `Must`；C-MOVE 仅允许发往**同 Tenant 预登记且经该机器主体授权**的 `RetrieveDestination`（严格 SSRF 防护，拒绝私网未授权地址与云元数据地址如 `169.254.169.254`）；Q/R SCP 监听独立端口 **`:11112` / AE `CVNA_QR_SCP`**（SC 为 `:11113`/`CVNA_SC_SCP`，互不混用）；证书吊销主动断开存量连接。
- **备选方案**：方案 B——开放“受信任内网 IP 段 + AE Title 白名单”免证书直连 Q/R 端口（AE 可任意伪造、IP 可伪造/内网横向移动即越权拉取全院影像，**明确违反 ADR-004/008 安全红线，不作为默认方案；仅限极端受限场景按 `SP0-D` 与 `M7` 规定走 `CR-Gate` 例外审批 + 安全负责人书面批准，且绝不开放匿名无证书端口作为默认**）；方案 C——Q/R 也走云端 HTTPS 封装而不是原生 DIMSE SCP（违背 ADR-004 桌面客户端直连 DIMSE SCP 既定架构与医院 PACS 桌面工作流习惯）；方案 D——把 `RetrieveDestination` 放在 `Gateways` 表下复用回调表（混淆 Gateway 入站代理机器与 Q/R 取回目标策略职责，破坏模块边界——本基线明确归 `DicomQueryRetrieve`）。
- **必须评审回答的核心问题**：①锁定 fo-dicom 版本作为 Q/R SCP 时支持哪些 User Identity Negotiation 模式（`SP0-D` 明确“不凭空假定”），这些模式与“TLS 设备证书指纹 + Calling AE”默认底座如何组合与并存？②RadiAnt 与 MicroDicom 目标版本对 DICOM TLS 证书校验和 User Identity 的实测支持矩阵如何（`SP0-D` 第③项），若某客户端不支持证书将如何在 DCS 与《已知限制》中诚实声明？③C-GET（同关联 C-STORE 回传，SCU/SCP Role Selection 协调）与受控 C-MOVE（关联到 `RetrieveDestination` 独立外发连接）并发、超时与 C-CANCEL 资源清理是否互不串会话？④`RetrieveDestination` 的目标地址策略如何防“操作员把目标配成内网敏感服务端口再借 Q/R SCP 触发 DICOM 连接”的 SSRF（出站端口/协议限制为合法 DICOM 目标、网段 ACL、禁云元数据与环回地址）？
- **Owner 角色**：`DICOM/SCP 负责人（Q/R）`（R17）主责，`PKI / 机器身份负责人`（R07）与 `安全工程师 / 安全负责人`（R08）会签。
- **验证 / 支撑任务与关联 Spike**：**`SP0-D`（`CVNA-M0-T09` 内 `SP0-D` 子项）**：fo-dicom Q/R SCP C-ECHO/C-FIND/C-GET 与 User Identity 支持模式实测矩阵、证书 + Calling AE 绑定校验钩子验证、RadiAnt/MicroDicom DICOM TLS 与 User Identity 支持矩阵、`:11112` 与 `:11113` 并行监听不冲突实测；输出“M7 主体身份支持模式矩阵”与受限例外审批条件模板（`CR-Gate` + 安全负责人批准，绝不建议开放匿名无证书端口默认）。
- **M0 实证回写（2026-12-31，`CVNA-M0-T09-S04`，不改变 `Proposed` 状态）**：`SP0-D = Go（带环境限制）`——fo-dicom `5.2.6` 真实 TLS 1.3 双向认证、设备证书 SHA-256 指纹 + Calling AE 绑定、C-ECHO/C-FIND/C-GET（2/2 `C-STORE` 子操作成功）、`:11112`/`:11113` 端口并行与 User Identity 7 模式矩阵实测通过；`M7-ID-01` 为 Must 默认底座，`UsernameAndPasscode`/`JWT` 为可选增强（需生产加固），`Username`/`Kerberos`/`SAML` 不得单独认证或需替代，匿名/仅 IP/仅 AE/无证书明文禁止默认；`RadiAnt`/`MicroDicom` 因 Linux headless 未实测（`unverified`，`SP0D-L01`），已知限制与 CR-Gate 例外模板已落盘待 `M7/E7` 回填；证据：[m0-sp0-spike-report.md](../verification/m0-sp0-spike-report.md) §8、[t09-s04-sp0cd-conclusion-report.md](../verification/artifacts/m0/t09-s04-sp0cd-conclusion-report.md)、[t09-s03-sp0d-qr-tls-user-identity.md](../verification/artifacts/m0/t09-s03-sp0d-qr-tls-user-identity.md)、[t09-s03-support-matrix.json](../verification/artifacts/m0/test-results/t09-s03-support-matrix.json)。`Accepted` 裁决仍由 `CVNA-M0-T10-S03` 按关闭判据完成。
- **`X0` 前最小证据要求**：①`SP0-D` 支持模式矩阵（“TLS 设备证书指纹 + Calling AE”Must 底座实测通过；User Identity 逐项标“实测支持 / 不支持需替代”并注明客户端实测版本号）；②RadiAnt 与 MicroDicom 实测行为记录（支持的 TLS 版本/密码套件/证书校验行为/Identity 模式，含对不支持客户端的限制声明模板）；③`RetrieveDestination` 归属 `DicomQueryRetrieve`（`qr` schema）与 `qr-destination:manage` 权限点的模型确认及 SSRF 防护规则清单（映射 `TC-QR-001`/`002`/`011`/`013` 真实用例）。
- **关闭判据与签署要求**：`SP0-D` Must 身份底座（TLS 设备证书指纹 + Calling AE）实测可行、端口与主体策略边界清晰、对不支持客户端的限制处理方式诚实合规 → `Accepted`。**属 §4.4 红线保留项：不得通过“不采纳”改为默认允许仅 IP/AE 白名单免证书访问 Q/R、不得把 `RetrieveDestination` 移回 `Gateways` 表或放开任意外发 C-MOVE 目标（SSRF 通道）**。必签角色：R17（主签）、R07、R08、R01。

### 4.4 M0 裁决红线保留项汇总（“不采纳默认方案”的绝对禁区）

为完整落实 Roadmap `X0`“`ADR-011~021` 全部 `Accepted`（或明确不采纳并记录替代决策）”且**不让人钻“不采纳”空子拆掉安全地基**，汇总如下分类规则：

| 类别 | 包含 ADR | “不采纳方案 A”是否被允许 |
|---|---|---|
| **安全、隐私、隔离、SC 真实性与架构信任红线（不可借 M0 评审推翻）** | `ADR-011`（V1.0 不做平台内跨院共享）、`ADR-012`（不宣称 HIPAA 认证/绝对匿名、日志指标无 PHI、审计只追加）、`ADR-014`（ENABLE+FORCE RLS、非 owner 非 BYPASSRLS、上下文隔离）、`ADR-016`（Canonical 字节不改写、RFC 9530 Digest 强校验）、`ADR-019`（标准反向 N-EVENT-REPORT 唯一规范回执、Role Selection 校验、DICOM TLS、`G-SC-SITE` 逐站门禁）、`ADR-020`（只声明真实能力、Token 不入 URL、STOW 不作主入库路径）、`ADR-021`（禁仅凭 IP/AE 免证书认证、C-MOVE 受控目标防 SSRF） | **不允许在 M0 常规 ADR 评审中以“不采纳”撤销或降级**。唯一路径是发起重大基线/范围变更 CR（`CR-ADR` + 涉及的 `CR-Scope`/`CR-Interface`），重做威胁建模与 PRD/契约修订，经 CCB、安全负责人、PO、技术负责人全部签署批准；未获批前 M0 保持 `Rework`/`Blocked` |
| **实现机制与工程结构类（允许在不触碰上位红线前提下经证据与 CR 选择替代实现）** | `ADR-013`（5 Host / 14 模块具体组织，前提是不破坏模块化边界与独立进程隔离核心目标——若改 Host 数量仍需说明对隔离性的影响并经 `CR-ADR`）、`ADR-015`（纯 PG Outbox 路线 vs 引入 Broker 均需保留 Outbox 事务一致性模式）、`ADR-017`（两阶段具体状态与租约实现细节，前提是 DB 事务不包 S3 写入与孤儿安全回收）、`ADR-018`（契约打包/发布自动化载体细节，前提是 `contracts/` 唯一真源与不可变版本纪律） | 允许在 `SP0` 或原型证据表明默认实现机制不可行时，经正式 `CR-ADR`（涉契约同步 `CR-Interface`）记录“不采纳原具体实现方案”并给出经评审批准的替代决策与完整证据，裁决记录中写明替代方案编号；替代方案仍不得触碰左列红线 |

### 4.5 ADR 签署裁决记录字段规范（每项签署时必填）

每份 ADR 最终裁决记录（写入独立 ADR 文件签署节与 M0 ADR 评审纪要）包含：`adrId`、标题、裁决后 `status`（如 `Accepted` 或 `Rejected`）、关联详细 ADR 文件路径与 SHA-256、验证证据文件路径与 SHA-256（Spike 报告/自检报告/commit SHA）、采纳/不采纳理由摘要、遗留条件或后续落地核验里程碑门禁、PRD §3 是否已同步更新的勾选确认、签署人列表（角色、真实姓名、本人签名、UTC 日期时间——**姓名与签名必须由签署人本人填写，未签前一律 `____`/`待定`，未签齐不能计入 `X0` 的 ADR 已关闭数**）。

---

### 4.6 `ADR-011`～`ADR-021` M0 裁决签署纪要（2026-12-31，`CVNA-M0-T10-S03`）

- **评审基线 commit**：`086f518400b92dbfd2e287ecd9bf947740596d99`（`CVNA-M0-T10-S02` 合并提交；本纪要及独立决策记录作为 `CVNA-M0-T10-S03` 材料合入 `main`）
- **评审结论**：11/11 项由 `Proposed` 裁决为 `Accepted`（全部采纳原 PRD 默认方案，未修改核心结论，未触碰 §4.4 红线，因此按 §3.1 第 4 条一次性批量签署，无需另开 11 张 `CR-ADR`）。
- **签署方式**：个人开发者 `Hansen` 按 `04 §4.2` 各角色帽权本人电子签署（无第二人独立复核、无代签；外部 R27/R28 不在本纪要代签）；每项签署字段（`adrId`、标题、裁决状态、独立文档路径与 SHA-256、证据链接、理由、遗留条件、PRD §3 同步确认、签署人/日期/commit）见下表与 `docs/decisions/`，并汇总于 `docs/verification/artifacts/m0/t10-s03-sp0-adr-signoff.md`。
- **PRD §3 同步**：11 项状态均已同步为 `Accepted`。

| ADR | 裁决后 `status` | 独立决策记录（路径 / SHA-256） | 签署角色（均为 Hansen） | 采纳理由摘要 | 遗留条件与后续门禁 |
|---|---|---|---|---|---|
| `ADR-011` | `Accepted` | [`docs/decisions/ADR-011-no-cross-hospital-sharing.md`](../../docs/decisions/ADR-011-no-cross-hospital-sharing.md) / `c46302ad410dc3bae6fef41d06dec76ce5996a30299c5783ea9d357bddee3807` | R01、R08、R25 | 采纳默认方案，不建 `ShareGrant`/共享 API、不放宽 RLS 跨租户；未来重启须另立 ADR 与威胁建模 | 无 |
| `ADR-012` | `Accepted` | [`docs/decisions/ADR-012-compliance-and-phi-boundary.md`](../../docs/decisions/ADR-012-compliance-and-phi-boundary.md) / `2c6a7c7e75eaf84efea5f68eeb70dda9508b8868c77897e59e3cf5208bfeef79` | R24、R08、R01 | 不宣称 HIPAA 认证/绝对匿名；日志指标禁 PHI、审计只追加、去标识限定 PS3.15 Profile/Option | `M5`/`M8` 落地继续核验 |
| `ADR-013` | `Accepted` | [`docs/decisions/ADR-013-hosts-and-modular-monolith.md`](../../docs/decisions/ADR-013-hosts-and-modular-monolith.md) / `39e9d699baf1168a3a3e9a015fca5127208ff08fe327ef9c2abfa7345d40d03b` | R02、R01、R22 | 5 薄 Host + 14 模块模块化单体、无 ViewerHost；模块边界由架构测试强制 | 变更 Host 数须 `CR-ADR` |
| `ADR-014` | `Accepted` | [`docs/decisions/ADR-014-postgresql-rls-tenant-context.md`](../../docs/decisions/ADR-014-postgresql-rls-tenant-context.md) / `1c241614f34d639634e388ef90b8b42397b87ff331ea484fc6f7b0fa86bd3331` | R02、R08、R01、R22 | 共享 PG + FORCE RLS + 非 owner/非 BYPASSRLS 应用角色 + `SET LOCAL app.tenant_id` + EF 过滤双保险 | `M2` 双人审批、`M8` 生命周期联动继续核验 |
| `ADR-015` | `Accepted` | [`docs/decisions/ADR-015-postgresql-outbox.md`](../../docs/decisions/ADR-015-postgresql-outbox.md) / `9b95a5f5883acf4c14b3e48dc6cfa4ca9dc67406d0cf198f69bbce49484bb13d` | R02、R01、R20、R22 | 纯 PostgreSQL Outbox/Inbox/DLQ 事务一致，无必选 Broker；引入 Broker 须单独 ADR | 后续业务模块须使用原语 |
| `ADR-016` | `Accepted` | [`docs/decisions/ADR-016-canonical-part10-digest.md`](../../docs/decisions/ADR-016-canonical-part10-digest.md) / `c2682a075626d6c61ca72750b6fffc7d8d71ebd5409137063db0f1d734b6119f` | R09、R04、R01、R08 | Gateway 一次生成规范 PS3.10 字节（保留私有属性/像素原编码）；SHA-256 对最终字节计算，HTTP 用 RFC 9530 Digest；云端不改写 | 真实 AWS/KMS 与契约细节在 `M1 E1`/`M3` 验证 |
| `ADR-017` | `Accepted` | [`docs/decisions/ADR-017-two-phase-streaming-upload.md`](../../docs/decisions/ADR-017-two-phase-streaming-upload.md) / `53e41808f9ce8bab718bebf29962c43081fbb5d86d0d7b119e3037c11fa99d36` | R09、R04、R01、R03 | 短事务预登记 → 事务外流式写 + 校验 → 短事务原子落库；禁长事务写 S3，孤儿宽限 GC 回收 | `M1` 孤儿 GC、`M3` 状态机与崩溃恢复 |
| `ADR-018` | `Accepted` | [`docs/decisions/ADR-018-cross-repo-contract-truth.md`](../../docs/decisions/ADR-018-cross-repo-contract-truth.md) / `3fed106fff13b0640b2868c6f6a9f6f1d0db2d1122658dbea60ad6c5cb39c9d6` | R01、R02、R22 | `contracts/` 为唯一真源、带哈希不可变契约包、Gateway 按 tag/digest 消费；禁共享内部 C# DTO/Entity NuGet | 外部 Gateway 维护者 R27 跨仓确认待本人填写，本仓不代签（`T10S03-L01`）；`S04` 补契约快照，外部 `XGW-*` 跟进 |
| `ADR-019` | `Accepted` | [`docs/decisions/ADR-019-sc-reverse-association-g-sc-site.md`](../../docs/decisions/ADR-019-sc-reverse-association-g-sc-site.md) / `34c97e2e301d3a3f117ca86229311b47a06eb2247714a7caf8feb6934b41155d` | R11、R08、R20、R01、R22 | 固定新反向 Association N-EVENT-REPORT（SCU-role=0/SCP-role=1）+ 云→院端到端 DICOM TLS + `G-SC-SITE`；HTTPS 查询仅运维镜像 | `M4` `TC-SC-*` 闭环与逐站点 `G-SC-SITE` 核验 |
| `ADR-020` | `Accepted` | [`docs/decisions/ADR-020-dicomweb-declaration-controlled-stow.md`](../../docs/decisions/ADR-020-dicomweb-declaration-controlled-stow.md) / `96c8ea5f528d3c2404928367fea48dba4aa3fef7b2f2a0bc89da10abce7d9d45` | R15、R01、R22、R08 | 按 PS3.18 `2026e` 诚实声明 Retrieve/QIDO 必选项与媒体类型；STOW 默认关闭非主入库；Token 不入 URL | `SP0C-A01`–`A06` 与剩余 14 项声明留待 `M6`；`S04` 冻结基线/capabilities 草案 |
| `ADR-021` | `Accepted` | [`docs/decisions/ADR-021-qr-machine-principal-retrieve-target.md`](../../docs/decisions/ADR-021-qr-machine-principal-retrieve-target.md) / `713c16a7c32ed68adfad4a72e328c9dfdbda1536365cb8f6ae82e8d2b5d6244f` | R17、R07、R08、R01 | 默认 TLS 设备证书主体（审计 `Device`）；C-MOVE 仅允许同 Tenant 预登记授权 `RetrieveDestination`；匿名无证书端口零开放 | RadiAnt/MicroDicom 未实测 `unverified`（`SP0D-L01`）留待 `M7/E7` 补测 |

> 外部会签说明：`ADR-018` 的跨仓消费侧确认栏由外部 Gateway 维护者代表（R27）本人填写，当前无外部自然人到位，**不代签**；该项作为本仓 `Accepted` 的遗留限制 `T10S03-L01` 保留，未伪装为外部已确认。


## 5. 当前真实风险台账（`R-001`～`R-021`，共 21 项，初始状态全部 `Open`）

> **真实性与编号说明**：下表 21 项为本设计基线评审识别出的潜在风险（**均未发生**），因此 `riskStatus` **全部如实填 `Open`**（不是已缓解的 `Mitigating`/`Monitoring`，也不是已转化的 `Materialized` 或已关闭的 `Closed`）。表中所有 `ADR-*`、`CVNA-M<x>-T01`–`T10` 任务号、`XGW-001`–`012`、`TC-*`（210 权威用例集合内）与角色名均来自既有文档真实定义。Owner 的自然人姓名当前尚未任命，统一执行 [04 §4.2](04_工作台账与任务分解.md) 的“`待定`（本人到位后填写）”规则，**本表不填任何虚构姓名**。
>
> **列口径提示**：`bottomLineType` 列仅对应 [Roadmap](../CloudVNA_Development_Roadmap_V1.3.0.md) 点名的三类 `E(n)` 特殊阻断底线（`多租户隔离` / `数据不丢` / `SC 真实性`）。“`bottomLineType` 填 `无`”**绝不等于无安全或隐私风险**——例如 `R-018`（导出 PHI 泄露）属安全隐私红线，虽然不挂在 Roadmap 那三条特定准入门类的名下，但在其所属里程碑准出时同样受“`P0`/`P1` 未关闭 = 0”与安全测试门禁的不可豁免硬阻断。同样，PHI 泄露类风险一旦发生即按 [06](06_缺陷管理与BUG修复流程.md) 定 `P0` 缺陷处理（风险等级 `Critical`/`High` 与缺陷严重度 `P0`–`P3` 各自独立取值）。

| `riskId` | `title`（风险描述） | `category` | `riskLevel` | `bottomLineType` | 影响范围与复核门禁依赖 | 可观测先兆指标（`triggerIndicators`） | 缓解措施（事前降低概率/影响） | 兜底预案（触发后止损/回退） | `ownerRole`（角色编号） | 关联 ADR / 任务 / `XGW` / `TC` | `riskStatus` |
|---|---|---|---|---|---|---|---|---|---|---|---|
| `R-001` | 因锁定 fo-dicom 版本对 Role Selection AC 位控制、反向 Command Set 构造或 Extended Negotiation 拒绝支持不足，导致 SC 反向 N-EVENT-REPORT 无法按 PS3.4 线级要求发出 | `TechnicalStack` | `Critical` | `SC 真实性` | `M0`（`X0`/`SP0-A`）；后续 `M4`（`X4`） | `SP0-A` 6 组线级断言任一失败；反向 AC `(0,0)` 时发出非 0 帧 N-EVENT-REPORT；`1199` 省略或 Tag 编码断言不符 | 在 M0 最早期执行 `SP0-A` 隔离 PoC 直测 PDU 层钩子；提前与 `dcm4che`/DCMTK 交叉对拍命令集字段 | 按 `04` `SP0-A` No-Go 路线验证 fo-dicom 底层 PDU 扩展点；仍不可行则 `SP0 = Rework/Blocked`，走 `CR-ADR` 换隔离 DIMSE 栈适配层（不改成非标准 HTTPS 回执） | DICOM/SC 负责人（R11）与 DICOM 协议与互操作测试工程师（R12） | `ADR-019`/`ADR-009`；`CVNA-M0-T07`/`CVNA-M0-T10`/`CVNA-M4-T07`；`XGW-008`/`XGW-009`；`TC-SC-003`/`TC-SC-001` | `Open` |
| `R-002` | DICOM TLS 双向握手在 fo-dicom 钩子或反向代理终止 TLS 场景下未正确读取客户端证书 DER 指纹/未绑定 Calling AE，导致身份冒用或跨 Gateway 串用 | `MultiTenantSecurity` | `Critical` | `多租户隔离` | `M0`（`X0` 预验证）；`M2`（`E2`/`X2`）；`M4`（`X4`）；`M7`（`X7`） | 同一 CA 未登记证书被接受（`TC-SC-002`/`TC-PKI-008` 类场景失败）；反向代理后出现无客户端证书却握手通过；Calling AE 与证书绑定不匹配仍放行 | 明确 SCP 端口必须直连终结 TLS 或经支持透传客户端证书链验证的受控链路；将指纹精确匹配放应用层强制二次校验（不信任代理头） | 立即暂停受影响监听入口（SC/Q/R）或封禁受影响证书指纹，吊销涉事证书并按 `06` 立 `P0` 安全缺陷 | PKI / 机器身份负责人（R07）与 DICOM/SC 负责人（R11） | `ADR-007`/`ADR-008`/`ADR-019`；`CVNA-M0-T07`/`CVNA-M2-T08`/`CVNA-M4-T01`；`XGW-003`/`XGW-004`；`TC-PKI-008`/`TC-SC-002`/`TC-QR-001` | `Open` |
| `R-003` | S3 Provider 在 MinIO 与真实 AWS S3 之间的 Multipart ETag 语义、条件写、版本头或 SSE-KMS/信封加密行为差异未被适配，导致对象覆盖或读取哈希不一致 | `StorageByos` | `High` | `数据不丢` | `M0`（`E0` 环境准备跟踪）；`M1`（`E1`/`X1`，ADR-002 Must） | `CVNA-M1-T09` 契约矩阵在 AWS S3 与 MinIO 结果不一致；Multipart Complete 后哈希不匹配；条件写未按预期防并发覆盖 | M0 `SP0-B` 实测 MinIO 与真实 AWS S3 差异；以应用层流式 SHA-256（非 ETag）为准；M1 建双 Provider 契约测试矩阵 | 锁定对象版本固定读取（`objectVersionId`）；启用防覆盖条件写；失败对象入隔离区并阻断入库索引，从 Gateway 重传 | 存储后端负责人（R04） | `ADR-002`/`ADR-016`；`CVNA-M1-T02`/`CVNA-M1-T05`/`CVNA-M1-T09`；无外部 `XGW`；`TC-STO-008`/`TC-STO-013`/`TC-STO-015` | `Open` |
| `R-004` | PG 连接池复用残留 `app.tenant_id`、表 owner 绕过 FORCE RLS 或应用角色误授 `BYPASSRLS`，导致跨租户 SQL 读写穿透 | `MultiTenantSecurity` | `Critical` | `多租户隔离` | `M0`（`E0`/`X0` 原语核验）；`M1`/`M2`（`E1`/`E2` 业务前强制核验原语实证） | `relforcerowsecurity=false` 或 `rolbypassrls=true` 自检失败；连接池切换 1000 次出现任一非当前租户行；EF 绕过原生 SQL 漏过滤 | 强制 `SET LOCAL` 事务级上下文；应用角色非 owner 且无 `BYPASSRLS`；迁移模板强制 ENABLE+FORCE；RLS+EF 双保险与 CI 静态检查 | 立即吊销受影响 DB 角色登录、切断连接池，将租户流量切入只读/维护模式；按 `06` 立 `P0` 红线缺陷并全面审计访问日志 | 平台/后端架构师（R02）与后端工程师（平台与基础设施方向）（R03） | `ADR-001`/`ADR-014`；`CVNA-M0-T03`/`CVNA-M0-T04`/`CVNA-M2-T10`；`TC-MT-002`/`TC-MT-004`/`TC-MT-006` | `Open` |
| `R-005` | 后台 Worker 或平台跨租户运维任务未按工作项隔离上下文（`User`/`Gateway`/`Platform` 混用、跨批次共享 DbContext 作用域），导致处理 T1 消息时写入 T2 数据 | `MultiTenantSecurity` | `Critical` | `多租户隔离` | `M0`（`X0` 分型原语核验）；`M2`/`M3`（`X2`/`X3` Worker 消费前核验） | `CVNA-M0-T04` 上下文嵌套/并发切换测试串上下文；`TC-MT-014` 非授权构造平台上下文成功 | 每条消息处理使用独立 DI Scope + 独立 DbContext；平台跨租户需独立 DB 角色 + 审批票据 + 双人审批且禁同人自批；禁静态可变上下文持有者 | 停止相关 Worker 队列消费并保留消息现场，冻结异常平台会话令牌，按 `P0` 安全事件排查是否发生跨租户写入 | 后端工程师（平台与基础设施方向）（R03）与身份与平台后端负责人（R06） | `ADR-014`；`CVNA-M0-T04`/`CVNA-M0-T05`/`CVNA-M2-T09`；`TC-MT-014`/`TC-MT-015`/`TC-SEC-009` | `Open` |
| `R-006` | 纯 PG Outbox 多 Worker 并发领取饥饿、消息乱序或消费者非幂等，导致索引/Manifest/SC 投影状态被旧事件回退或外部通知重投风暴 | `TechnicalStack` | `High` | `数据不丢` | `M0`（`X0` 原语验证）；`M3`/`M4`（`E3`/`X3`/`X4` 事件消费链路核验） | Outbox 未消费深度持续攀升；Inbox 去重冲突率异常；同一实例 `objectStatus`/`commitmentStatus` 出现逆状态迁移日志 | `events.outbox_message` 同事务写入；`FOR UPDATE SKIP LOCKED` 批量领取与租约；`events.inbox_message` 消费幂等键唯一约束；消费者按状态机单调推进或乐观锁版本校验 | 暂停异常消费者组并回退到上一稳定 Worker 版本，重放前先清 Inbox 脏标记经审计脚本处理；触发 DLQ 积压告警人工核对 | 平台/后端架构师（R02）与元数据与索引负责人（R10） | `ADR-015`；`CVNA-M0-T05`/`CVNA-M3-T07`/`CVNA-M3-T08`；`TC-MAN-009` | `Open` |
| `R-007` | 两阶段上传在慢传、断连或进程崩溃后遗留 BYOS 孤儿分片/对象，Orphan GC 宽限期或引用差集判断缺陷误删在途对象，或配额预留未正确释放/扣减 | `DataIntegrity` | `High` | `数据不丢` | `M1`（`X1` GC 原语）；`M3`（`E3`/`X3` 上传链路与故障注入） | Orphan GC 回收对象与后续 TX2 引用冲突报错；配额预留长期未释放计数持续增加；`TC-ING-018` 断点恢复失败 | ADR-017 短事务边界；GC 执行“宽限期 + DB 无引用/无活跃租约”双核对；配额原子预留与补偿释放 | 暂停 Orphan GC 物理删除任务；对账 BYOS 与 PG 引用差集（`TC-STO-015`），未确认删除成功的 BYOS 对象绝不释放配额 | 存储后端负责人（R04）与入库链路负责人（R09） | `ADR-017`/`ADR-002`；`CVNA-M1-T07`/`CVNA-M1-T08`/`CVNA-M3-T03`/`CVNA-M3-T04`；`TC-STO-009`/`TC-ING-014`/`TC-ING-018` | `Open` |
| `R-008` | RFC 9530 `Digest` 头或 Canonical PS3.10 字节在代理/客户端序列化间被改写（压缩/私有 Tag VR 写法差异），导致哈希大量不匹配或被不当放宽校验 | `DataIntegrity` | `High` | `数据不丢` | `M0`（`X0` 头契约冻结）；`M3`（`X3` `XGW-005` 真实 Gateway 对拍） | `Digest` 头缺失/解析 400 率升高；网关与云端 SHA-256 对拍失败；代理请求体解压/重编码导致字节长度变化 | M0 `SP0-B` 流式哈希验证；OpenAPI 固定 `Digest` 正则与错误码；云端不改写对象字节流；代理配置禁改请求体编码 | 拒收不匹配对象入隔离状态（绝不标 `Available`），保留原字节与 `correlationId` 供抓包；若为代理配置问题回退代理配置并复测 | 入库链路负责人（R09）与存储后端负责人（R04） | `ADR-016`；`CVNA-M0-T08`/`CVNA-M3-T02`/`CVNA-M3-T05`；`XGW-005`/`XGW-007`；`TC-ING-008`/`TC-ING-009` | `Open` |
| `R-009` | 医院内网防火墙/NAT/安全域策略阻断云→院反向 DICOM TLS 连接，导致 N-EVENT-REPORT 无法送达，站点无法兑现生产 SC 承诺 | `NetworkCallback` | `High` | `SC 真实性` | `M4`（实验室模拟，`X4`）；`M6`/`G-SC-SITE`（`M6` 执行规则核验，`X6` 统一核验）；试点 `X9` 前全部目标站点必过 | 反向 TCP 连接超时或 TLS 握手中断；云→院 RTT/丢包超阈值；`NotificationAttempt` `attemptCount` 持续上升触发 `SCNotificationStalled` 告警（`attemptCount>=20` 或 >30min） | 提前由 R28/R20/R27 摸排站点网络拓扑，优先专线/VPN/受控隧道；预登记 `GatewayCallbackProfile` 白名单与双向证书指纹；`G-SC-SITE` 第 3/5 项实测握手 | 未过站点强制 `SiteStorageCommitmentEnabled=false`、`rehearsalOnly=true`；云端通知零丢弃持久化保留在 `NotifyRetrying`（30 次自动重试耗尽后仍可人工重投），网络恢复后人工/对账补投 | 运维 / SRE 负责人（R20）与 DICOM/SC 负责人（R11） | `ADR-019`/`ADR-009`；`CVNA-M4-T07`/`CVNA-M9-T06`；`XGW-010`；`TC-OPS-008`/`TC-SC-019` | `Open` |
| `R-010` | 站点 `callbackAeTitle`、Calling AE（=原正向 Called AE）或 Role Selection 参数配置不一致，导致反向关联被拒或回执发送至错误 AE | `ScProtocol` | `High` | `SC 真实性` | `M4`（`X4`）；站点 `G-SC-SITE`（`SITECHECK-02`～`05`）与 `X6`/`X9` | N-EVENT-REPORT 返回非 `0x0000` 关联拒绝/释放错误；Gateway AC 未回 `SCP-role=1`；Calling/Called AE 校验失败日志 | 反向 Calling AE 默认 `CVNA_SC_SCP`（原正向 Called AE）、Called AE 严格取预登记 `callbackAeTitle`；云端严格检查 AC `(0,1)` 才发 PDU；`SITECHECK-04`/`05` 实测 | 立即将站点切回预演模式（关闭生产 SC 开关），修正预登记配置后重新跑 `SITECHECK-03`～`07` 子集并签署核验记录 | DICOM/SC 负责人（R11）与 DICOM 协议与互操作测试工程师（R12） | `ADR-019`；`CVNA-M0-T07`/`CVNA-M4-T01`/`CVNA-M4-T07`；`XGW-009`；`TC-SC-003`/`TC-SC-019`/`TC-SC-002` | `Open` |
| `R-011` | 运维或外部团队误将只读运维镜像 GET（`forOperationalReconciliationOnly=true`）或非标准 HTTPS 回执当作 SC 成功依据驱动本地 `Committed` | `ScProtocol` | `High` | `SC 真实性` | `M4`（`X4`）；`M5`/`M6`（`X5`/`X6` 页面与 DCS 审查） | Gateway 代码出现 HTTP GET 响应写 `Committed` 的分支；跨 Gateway 查询返回非 404；运维镜像接口返回缺 `forOperationalReconciliationOnly=true` 字段 | OpenAPI 将该字段设为 `enum: [true]`；云端接口不写业务状态；DCS 与《已知限制》明确“唯一规范回执为反向 N-EVENT-REPORT”；跨仓契约评审 | 若发现 Gateway 侧实现违反此规则，要求外部按契约修复并阻断对应 `XGW-009`/`XGW-011` 联调验收（不用 Mock 放行） | DICOM/SC 负责人（R11）与外部团队接口人（Gateway 仓维护者代表）（R27） | `ADR-009`；`CVNA-M4-T04`/`CVNA-M5-T07`；`XGW-009`/`XGW-011`；`TC-SC-023` | `Open` |
| `R-012` | Gateway 共享 Spool 清理器仅因通用 Delivery Job `Delivered` 或其他目标成功就删除 Cloud VNA 目标尚未 SC 成功/未过保留期的唯一 Spool 文件 | `DataIntegrity` | `Critical` | `数据不丢` | `M3`（`E3`/`X3` `XGW-006`/`007` 联调）；`M4`（`X4` `TC-SC-024`） | Spool 删除审计中删除原因仅为“通用任务已完成”而 Cloud VNA SC 状态非成功；磁盘高压清理忽略保留联锁 | 云端在 `XGW-006`/`007` 需求与契约中写明 Spool 四条件 C1–C4 严格 AND（16 布尔组合仅全真 1 组允许删），外部实现“所有已启用且要求保留目标均达清理条件”；无 `enableUncommittedSpoolCleanup` 旁路键 | 发现误删立即停止 Gateway 侧 Spool GC 与 Cloud VNA SC 清理任务（Kill Switch），从其他目标或源系统重新获取并核对 SHA-256 恢复 Spool，按 `P0` 缺陷处理 | 入库链路负责人（R09）与 DICOM/SC 负责人（R11） | `ADR-006`/`ADR-009`；`CVNA-M3-T04`/`CVNA-M3-T09`；`XGW-006`/`XGW-007`；`TC-SC-024` | `Open` |
| `R-013` | `close` 冻结、迟到实例写入或并发 SC 结果触发 Manifest 聚合时发生竞态，导致期望集不完整仍生成 `ManifestFinalized` 或 `revision` 覆盖 | `DataIntegrity` | `High` | `SC 真实性` | `M3`（`X3` `close` 冻结）；`M4`（`X4` Manifest 聚合与并发） | `ManifestFinalized` 文档内实例数小于冻结期望集；`isComplete=false` 却生成 Finalized；乐观锁冲突大量重试覆盖 | `close` 行锁原子冻结期望集与 `expectedSetSha256`；聚合器逐项核对 100% `Available`+`Indexed`+`Committed` 且执行单 `Reported`，否则 `ClosedWithExceptions`；BYOS 不可变清单 + 乐观锁 `revision` 原子指针切换 | 停止异常聚合 Worker，对受影响会话按冻结快照重算生成新 `revision`（保留旧清单不篡改），重新发送正确的通知/对账状态 | 元数据与索引负责人（R10）与 DICOM/SC 负责人（R11） | `ADR-010`/`ADR-009`；`CVNA-M3-T06`/`CVNA-M4-T09`/`CVNA-M4-T08`；`TC-MAN-008`/`TC-MAN-009` | `Open` |
| `R-014` | 锁定 OHIF 版本默认发起的 DICOMweb 请求参数/路由超出 PRD §11.3–11.4 声明矩阵，导致影像无法正常显示或被迫虚报 Capabilities | `ClientInterop` | `High` | `无` | `M0`（`X0` `SP0-C`）；`M6`（`X6` MVP） | `SP0-C` 请求回放中出现声明矩阵外路由/参数占比 >0；OHIF 首屏像素为空；窗宽窗位交互报错 | `SP0-C` 锁定版本并固定 tarball SHA-256；提前验证 `dataSource` 定制/参数裁剪点；Capabilities 只写真实支持项 | 在 `dataSource` 层拦截并改写 OHIF 非声明参数请求到已声明 M 路由；若需非 M 扩展则显式列入非 M 声明并经 `CR-Interface` 评审，不虚报 M 项 | DICOMweb/Viewer 负责人（R15）与前端 E2E / Viewer 测试工程师（R16） | `ADR-020`；`CVNA-M0-T09`/`CVNA-M6-T09`/`CVNA-M6-T10`；`TC-DWEB-012`/`TC-DWEB-020` | `Open` |
| `R-015` | Rendered 媒体类型矩阵、DICOM JSON 序列化或 QIDO 参数细节与非 OHIF 第三方 DICOMweb 客户端预期存在边缘差异，导致互操作失败 | `ClientInterop` | `Medium` | `无` | `M6`（`X6`） | `TC-DWEB-012`/`TC-DWEB-013` 非默认媒体类型子项失败；第三方工具 Accept 头协商返回非声明 `Content-Type` | 严格按 PS3.18 `2026e` 与 PRD 媒体类型矩阵逐项实现与参数化测试；`dicom+json` 顶层数组与空结果 `204` 标准化 | 修正实现严格对齐声明矩阵；对超出声明矩阵的非 M 参数在 DCS/文档中明确不支持清单 | DICOMweb/Viewer 负责人（R15）与 DICOM 协议与互操作测试工程师（R12） | `ADR-020`；`CVNA-M6-T02`/`CVNA-M6-T07`；`TC-DWEB-012`/`TC-DWEB-013` | `Open` |
| `R-016` | RadiAnt / MicroDicom 目标版本对 DICOM TLS 证书加载或 User Identity Negotiation 支持有限，导致桌面客户端无法按默认设备证书模型直连 Q/R | `ClientInterop` | `High` | `无` | `M0`（`X0` `SP0-D`）；`M7`（`E7`/`X7`） | `SP0-D` 客户端握手证书链校验失败；客户端不支持指定 User Identity 模式；部分客户端仅支持单向 TLS | `SP0-D` 实测真实客户端版本矩阵（不凭空假定）；优先支持“TLS 设备证书指纹 + Calling AE”底座并按客户端能力配置证书策略 | 对不支持证书的客户端明确在 DCS 与《已知限制》声明“不可直接按默认模型接入”；生产接入仅允许经 `CR-Gate` + 安全负责人书面批准的受限安全网关/专网例外路径；**绝不开放匿名无证书端口默认绕过** | DICOM/SCP 负责人（Q/R）（R17）与 DICOM 协议与互操作测试工程师（R12） | `ADR-004`/`ADR-021`；`CVNA-M0-T09`/`CVNA-M7-T02`/`CVNA-M7-T10`；`TC-QR-001`/`TC-QR-002` | `Open` |
| `R-017` | 受控 C-MOVE 的 `RetrieveDestination` 被配置或利用为指向内网敏感服务/云元数据（SSRF），或未授权主体调用他人目标拉取影像 | `MultiTenantSecurity` | `Critical` | `多租户隔离` | `M7`（`E7`/`X7`） | 目标地址解析命中环回/链路本地/云元数据段告警；非授权主体引用 `RetrieveDestination` 返回非 404/403；C-MOVE 并发异常跨会话 | `RetrieveDestination` 归 `DicomQueryRetrieve`（`qr` schema，`qr-destination:manage`）；同 Tenant + 主体授权双重校验；出站网络 ACL 与白名单端口；SSRF 专用测试 | 立即禁用涉事 `RetrieveDestination` 与调用主体凭证，阻断外发网络路径，按 `P0` 安全事件核查已传输对象范围 | DICOM/SCP 负责人（Q/R）（R17）与安全工程师 / 安全负责人（R08） | `ADR-021`/`ADR-004`；`CVNA-M7-T07`/`CVNA-M7-T03`；`TC-QR-011`/`TC-SEC-002` | `Open` |
| `R-018` | 科研导出 Burned-in PHI 漏检（模态覆盖不足或复核绕过）或 PS3.15 Profile/Option 规则偏差，导致导出包夹带患者身份 PHI | `PrivacyCompliance` | `Critical` | `无`（PHI 隐私红线，准出同样硬阻断，见表前说明） | `M8`（`E8`/`X8`） | Burned-in 高风险模态样本未进入人工复核即打包；PS3.15 规则版本哈希与审批快照不一致；`TC-EXP-007`/`TC-SEC-005` 检出残留 | 双人审批（DB 约束 `approved_by != requested_by`）+ 集合哈希绑定；版本化 PS3.15 规则引擎；Burned-in Fail-Closed 人工复核工作流；打包后按最终字节 SHA-256 写导出 Manifest | 立即触发 Kill Switch 暂停导出任务与临时包下载链接，撤销在途授权；已外发数据按安全事件应急流程通知合规负责人与受影响方并按 `P0` 处理 | 数据治理/后端负责人（R18）与合规与隐私顾问（或合规负责人）（R24） | `ADR-005`/`ADR-012`；`CVNA-M8-T04`/`CVNA-M8-T06`/`CVNA-M8-T07`；`TC-EXP-007`/`TC-SEC-005` | `Open` |
| `R-019` | 生命周期到期物理删除与 `LegalHold` 设置并发竞争，或 BYOS 物理删除未确认成功即释放配额/删 DB 引用，造成不可恢复数据丢失 | `DataIntegrity` | `High` | `数据不丢` | `M8`（`X8`）；`M9`（`X9` 容灾与对账演练） | 对象处于 `LegalHold=true` 却进入物理删除队列；BYOS `Delete` 5xx 后 DB 仍执行配额释放；BYOS 与 PG 对账差异数 >0 | 删除前强制 `Head`/状态复核与 `LegalHold` 事务级检查；先 BYOS 确认删除成功再在同一事务扣减引用与配额并写审计；软删除→宽限期→物理删除状态机 | 立即暂停生命周期物理删除与配额释放后台任务（Kill Switch）；对误删/悬挂对象走备份 PITR/版本恢复（BYOS 版本化保护），按 `P0`/`P1` 缺陷流程处理 | 生命周期与存储治理负责人（R19）与存储后端负责人（R04） | `ADR-003`/`ADR-012`；`CVNA-M8-T09`/`CVNA-M8-T10`；`TC-EXP-010`/`TC-EXP-011`/`TC-STO-015` | `Open` |
| `R-020` | M0 期间 ADR-011～021 评审出现重大分歧，或部分默认方案在原型核对中暴露未预见实现冲突，导致 `X0` 前无法全部完成合法签署裁决 | `GovernanceAdr` | `High` | `无` | `M0`（`E0` 材料就绪、`X0` 全裁决硬门禁） | `E0` 时评审材料八件套前 4 项不齐；M0 中期仍有多项 ADR 关键问题悬而未决或跨角色意见对立无裁决结论 | 本文件 §4 已预置 11 项卡的方案对比、问题清单与判据；`E0` 前预沟通把分歧提前暴露为具体选项与 Spike 实验题；R01 及时行使架构裁决召集职责 | 对证据不足项保持 M0 不通过（`X0 = Rework`），按门禁规则只允许在 M0 内收敛方案与补实验，绝不带着未裁决 `Proposed` 强行进入 `M1` 业务编码 | 技术负责人 / 总体架构师（R01）与项目协调 / 台账管理员（R26） | `ADR-011`～`ADR-021`（11 项全部）；`CVNA-M0-T10`；`XGW-001`（关联）；无直接 `TC`（由 `SP0` 报告与签署纪要作证据） | `Open` |
| `R-021` | 外部 Upgrade Guide 8 项差异或跨仓任务号段未及时在 Gateway 仓确认对齐，导致外部团队按旧 Guide 理解接口层级、Role Selection、Spool 清理或发布门禁而返工 | `ExternalCollab` | `Medium` | `无` | `M0`（`X0` 前 `XGW-001` 号段确认）；各对应 `XGW` 联调门禁；`XGW-012` 发布前文档归档 | Gateway 仓设计/任务单引用了 Guide 旧表述（单 `BatchId`、回调 PoC 作为整包发布门禁等）与本基线冲突；跨仓任务号口头混用 | `XGW-001` 首批完成基线差异审计与编号映射表；`contracts/` 契约包 tag + SHA-256 作为开发唯一接口真源；§6.2 差异台账逐项绑定关闭判据与门禁 | 发现外部按旧 Guide 实现偏差时立即在联调前接口评审拦截，提交跨仓差异确认单（走 `CR-Interface` 如需改契约），由外部维护者本人确认更正 | 外部团队接口人（Gateway 仓维护者代表）（R27）与项目协调 / 台账管理员（R26） | `ADR-018`；`CVNA-M0-T06`；`XGW-001`/`XGW-012`（及 `GUIDE-DIFF-1`～`8` 关联任务）；无直接 `TC`（以差异闭环证据与 `CR` 记录核验） | `Open` |
| `R-022` | 按 `CR-Gate-2026-0001` 以 MinIO 双实例与本地信封密钥源替代真实 AWS 进行 M1 开发期验证，若真实 AWS S3/IAM/KMS 的跨桶权限、版本化、加密头、ETag 或条件请求差异未在生产发布前补测，可能导致生产行为偏差或误以本地结果宣称 AWS 兼容 | `ExternalCollab` | `High` | `无` | `M1`（开发期 `X1` 仅验证本地等价并显式标注 `LOCAL_EQUIVALENT_NOT_AWS`）；生产发布前必须完成真实 AWS 补证（`R-022` 关闭/受控前不得宣称生产就绪） | 证据中出现未标注本地环境的 AWS 断言；预算恢复后未排期补测；生产准出前 `aws-s3-request-evidence.json` 缺失 | `CR-Gate-2026-0001` 记录替代边界与补偿控制；M1 契约矩阵保留后端无关接口与显式差异分支；生产前以同一套契约测试在真实 AWS 双桶复跑并留证 | 冻结生产准出；在真实 AWS 复跑失败时按 `X1` 回退规则处理，不以 MinIO 结果放行生产 | `R20`（运维/SRE）+ `R04`（存储后端） | `CR-Gate-2026-0001`、`CVNA-M1-T09`、`R-007`、`SP0B-L01` | `Open` |

**当前风险台账汇总快照（与 §5 表格逐行核对一致）**：

- 条目总数：**21 项**（`R-001`～`R-021` 连续无跳号）。
- `riskStatus` 分布：`Open` **21** 项、`Mitigating` **0** 项、`Monitoring` **0** 项、`Materialized` **0** 项、`Closed` **0** 项。
- `riskLevel` 分布：`Critical` **7** 项（`R-001`、`R-002`、`R-004`、`R-005`、`R-012`、`R-017`、`R-018`）、`High` **12** 项（`R-003`、`R-006`、`R-007`、`R-008`、`R-009`、`R-010`、`R-011`、`R-013`、`R-014`、`R-016`、`R-019`、`R-020`）、`Medium` **2** 项（`R-015`、`R-021`）、`Low` **0** 项。说明：`Low` 为 0 不是凑数遗漏，而是本基线筛选登记的初始设计/外部假设均至少具备中等以上潜在影响，不把明显轻微项混进台账充数。
- 关联转化字段：全部 21 项的 `materializedBugIds`、`materializedCrIds`、`materializedDevIds` 均为空数组 `[]`（没有任何风险已发生转化）。
- 台账维护责任：`ownerRole` 按表中角色执行；自然人 `ownerName` 在 `E0` 角色任命后同步 `04` §4.2 的本人确认姓名，不在本表预填虚构人名；每次风险状态/等级变更须由 `ownerRole` 提出、`R26 项目协调 / 台账管理员` 维护表格历史，并遵循 §2.3 的门禁复评触发规则。

---

## 6. 跨仓契约协同、TLS/证书核对与 Upgrade Guide 8 项差异闭环

> 本节满足三处对 `[07 §6]` 的精确引用：①[03](03_里程碑产物验证与输出文档规范.md) 关于 `XGW-003` 客户端握手行为不一致时核对双方契约版本与 TLS/证书字段配置（§6.1）；②[03](03_里程碑产物验证与输出文档规范.md) 与 [docs/README](../README.md) 关于与外部 Upgrade Guide 的 8 项差异在 `[07 §6]` 进行外部协同闭环跟踪（§6.2/§6.3）。

### 6.1 跨仓契约版本、TLS/证书字段与握手不一致的标准核对流程

当 Cloud VNA 与 Gateway（或第三方 DICOM 客户端）联调发生 mTLS 握手失败、DIMSE TLS 失败、证书/指纹/AE 校验拒绝或接口行为不一致时（例如 `03` 所述 `XGW-003` Enrollment/CSR 与 mTLS 客户端握手不一致场景），必须按以下 **6 步固定顺序**排查，**严禁在没查清事实前两侧各自乱改代码或放宽安全校验**：

| 步骤 | 核对动作与精确字段清单 | 输出证据 | 不符合时的处理分支 |
|---|---|---|---|
| **C1 版本与契约包三方对齐** | ①Cloud VNA 侧源码 `commitSha`（40 位 hex）、容器镜像 `sha256:` digest；②Gateway 侧版本 tag（基线 `v1.0.0` 解引用提交 `ea0a6ac8a47b3270d0c4f4e7620ef21419dfd069` 或联调指定分支 commit）、构建包哈希；③双方当前引用的契约包 tag（`contracts/v<x.y.z>`）、`contractSha256`（对照 `SHA256SUMS`）及 OpenAPI/JSON Schema 文件哈希 | 版本与契约指纹对齐记录表（写入联调问题单） | 任一方引用了非约定契约 tag 或浮动分支未同步 → 先对齐到双方书面确认的同一契约版本再重测，不归为产品 BUG |
| **C2 严格区分两条 TLS 通道核对字段** | **HTTPS mTLS 通道**：URL Scheme（必须 `https`）、域名与证书 SAN 匹配、服务端证书链完整可信、客户端证书 EKU（Client Authentication）、有效期与未吊销状态、证书 DER SHA-256 指纹与 DB `Active` 凭证记录精确匹配（非仅 CA 匹配）、Enrollment Token 一次性原子消费状态（未过期/未使用/哈希匹配）、TLS 最低版本与密码套件。<br>**DIMSE TLS 通道（SC / Q/R）**：独立监听端口（SC `:11113`/`CVNA_SC_SCP`、Q/R `:11112`/`CVNA_QR_SCP`）、PS3.15 双向认证证书指纹与有效期、DIMSE 层 Calling AE 与绑定证书主体一致性、反向 Calling AE（=原正向 Called AE，默认 `CVNA_SC_SCP`）与 Called AE（=预登记 `callbackAeTitle`） | 脱敏握手日志（TLS alert code、对端证书指纹前缀/序列号非敏感部分）、证书有效期与 EKU 核对单 | 若是客户端把 HTTPS mTLS 证书直接误用于 DICOM TLS 且未在云端登记对应 AE 绑定 → 按配置修正并核 `GatewayCallbackProfile`/证书绑定表；若是代码证书指纹比对逻辑错（如比了 PEM 文本哈希而非 DER 字节哈希）→ 按 [06](06_缺陷管理与BUG修复流程.md) 登记 BUG |
| **C3 身份解析与上下文一致性核对** | HTTPS 请求是否携带禁用的自报租户头（如 `X-Tenant-Id`）、`TenantId` 是否由证书→`GatewayId`→`TenantId` 服务端解析；DIMSE N-ACTION 是否由 DICOM TLS 客户端证书 + 绑定 Calling AE 解析出 `GatewayId`→`TenantId`；证书是否已被 `Revoked` 或 `Suspended`（Gateway 暂停状态） | 服务端鉴权决策 trace（脱敏 `correlationId`、证书指纹 ID、Gateway 状态） | 客户端发送自报租户头 → 云端按契约忽略/拒绝（核 `TC-MT-012`）；若云端错误采信自报头 → 立即按 `P0` 安全缺陷处理 |
| **C4 线级报文与抓包对拍权威向量** | DIMSE PDU 级核对：Role Selection RQ/AC 位（正向 `(1,0)`、反向 `(0,1)`）、Extended Negotiation 是否被意外发送（SC 不支持）、Command Set 元素（如 N-ACTION `0x0130`、Affected SOP Instance `0002` 集合而非 `0003/1001/1008`）、Presentation Context ID 与 AC 接受结果 | 脱敏 PCAP/wire dump 文件 SHA-256，与 `SP0-A` 基线向量/SC DCS 字段逐项比对表 | 报文偏离 PS3.4/DCS → 定位发送端构造代码缺陷；抓包与一方理解冲突 → 进入 C5 契约仲裁 |
| **C5 区分“实现缺陷”“配置错误”与“契约缺陷”三路分流** | ①实现缺陷（有一方代码不符合已冻结契约）→ 走 [06](06_缺陷管理与BUG修复流程.md) `BUG` 流程；②部署配置错误（证书路径、指纹登记错、AE 拼写错、端口映射错）→ 修正配置并在环境配置单留痕；③**契约本身缺陷或双方契约理解真源不一致**（如 Guide 旧表述与 `contracts/` 冲突、字段必填/枚举/角色选择规则在契约中写错或缺失）→ 走 [05 §5.3/§6](05_进度跟踪与变更控制.md) **`CR-Interface`**（若同时动 ADR 结论同步 `CR-ADR`） | 分流结论记录（附判断依据条款或 Schema 行号） | **`CR-Interface` 跨仓硬规则**：必须指定精确 SemVer 分类（MAJOR/MINOR/PATCH 与 `schemaVersion` 是否变动）、向后兼容影响与 Gateway 影响分析；**Gateway 维护者本人必须会签（本仓人员绝不代签外部维护者姓名）**；契约 PR 合入并发布新不可变 tag 后，双方再同步升级适配代码与测试 |
| **C6 复测验证与证据归档** | 在同一契约 tag、明确 commit SHA 与镜像 digest 下重跑失败场景及相邻负向安全用例（错误证书/过期/吊销/错 AE/跨 Gateway 反例） | 通过测试报告链接、更新后的缺陷/CR 单状态 | 复测未过返回 C1；严禁通过临时关闭证书校验/注释掉指纹比对代码换取“联调先通” |

### 6.2 Upgrade Guide 8 项差异台账（`GUIDE-DIFF-1`～`GUIDE-DIFF-8`）

> **不可更改的外部文件保护红线**：`docs/ImagingFlowGateway_V1.1.0_Upgrade_Guide.md` 是外部独立产品的参考原文快照，Cloud VNA 团队**严禁直接修改该文件**。本基线确认其 SHA-256 为 **`bc67baaf33dd4d63e8b2b7c9c08300b64093ab6735587acff6ef1e71bdc8a33e`**（507 行）；后续自动化校验脚本应持续核对该哈希，一旦发现本地被改动立即阻断合并并恢复原文件。
>
> **差异编号与事实状态说明**：以下 `GUIDE-DIFF-1`～`GUIDE-DIFF-8` 与 [Roadmap §13.3](../CloudVNA_Development_Roadmap_V1.3.0.md) 列出的 8 项差异**第 1～8 条一一对应、不多不少**。`GUIDE-DIFF-n` 仅作为差异跟踪条目编号，不是 CR 编号（若需改契约另开真实 `CR-Interface`），也不是缺陷编号。由于 Gateway 仓目前尚未按本基线完成 Guide 与 Connector 设计修订，**这 8 项差异的当前状态如实全部标为 `Open`**，绝不冒称外部指南已同步修改或已关闭。

| 差异编号（对应 Roadmap §13.3 序号） | 差异主题与 Guide 原表述位置 | 本基线权威口径（Cloud VNA 与官方 Connector 执行标准） | 关联外部任务 / 契约 / `TC` / `ADR` | 外部闭环动作（在 Gateway 仓执行，本仓不改 Guide 原文） | 关闭判据与所需证据 | 关闭门禁依赖（含两节点） | 当前状态 |
|---|---|---|---|---|---|---|---|
| `GUIDE-DIFF-1`（第 1 项） | **接口路径与资源层级**：Guide §6 将具体上传协议留给 Cloud VNA API 契约；Guide §8 事件示例只有单 `BatchId` | 固定资源层级 `transfer-sessions` → `{sessionId}/batches` → `{batchId}/instances/{sopInstanceUid}`；`close` 支持多批次数组 `batchIds` 与 `closeAllBatches`（二者互斥规则按 ING/契约冻结）；Gateway 实现以 `contracts/openapi/v1/` 冻结版本为准 | `XGW-005`/`XGW-011`；`contracts/openapi/v1/`；`ADR-018`；`TC-ING-001` 等 ING 会话用例 | Gateway 仓 Connector 设计文档与任务说明改为引用 `contracts/openapi/v1/` 精确 tag 路径，删除单 `BatchId` 暗示单批次限制的表述，补充多批次/`closeAllBatches` 请求模型；后续在 Gateway 仓正式修订 Guide §6/§8 示例 | ①Gateway 仓 Connector 接口设计文档路径与参数表与指定 `contractSha256` 的 OpenAPI 100% 一致；②`close` 多批次参数构造单元测试/联调报告；③Gateway 仓正式新版 Guide 对应小节 commit 链接（文档归档节点） | ①**联调阻断关闭节点**：路径契约对齐不晚于 `XGW-005` 验收门禁（`M3` `X3` 联调前）；多批次 `close` 参数对齐不晚于 `XGW-011` 联调门禁（`M4`）。②**Guide 修订归档节点**：不晚于 `XGW-012` 发布包定版门禁 | `Open` |
| `GUIDE-DIFF-2`（第 2 项） | **HTTPS mTLS 与 DIMSE TLS 身份独立**：Guide §5/§6 的 mTLS 指 HTTPS 机器通道，未展开 DICOM TLS 证书指纹 + Calling AE 校验细节 | 两类 TLS 身份分离独立校验：HTTPS 用 mTLS 证书 SHA-256 指纹匹配有效凭证；N-ACTION 与 N-EVENT-REPORT 走独立 DICOM TLS（PS3.15），证书可同 CA 但连接、端口、AE 绑定和指纹校验规则独立；DIMSE 身份 = 客户端证书 DER 指纹 + 绑定 Calling AE | `XGW-003`/`XGW-004`（HTTPS 侧）/`XGW-008`/`XGW-009`（DIMSE 侧）；`ADR-007`/`008`/`009`/`019`；`TC-PKI-008`/`TC-SC-002` | Gateway 仓 Connector 安全设计补充 DICOM TLS 证书生命周期（可与 HTTPS 同 CA 但独立凭证登记与指纹绑定）、证书过期/吊销处理与 Calling/Called AE 校验规则，并正式修订 Guide §5/§6 增加两类 TLS 对照表 | ①Gateway 仓设计文档明确区分两通道连接、端口、证书指纹存储位置与校验钩子；②SC/Q/R 抓包与证书负向测试证据（错指纹、错 Calling AE 拒绝）；③Guide 修订小节 commit 链接 | ①**联调阻断关闭节点**：HTTPS mTLS 部分不晚于 `XGW-003`/`004` 验收（`M2` 前）；DIMSE TLS 部分不晚于 `XGW-008`/`009` 联调门禁（`M4`）。②**Guide 归档节点**：不晚于 `XGW-012` | `Open` |
| `GUIDE-DIFF-3`（第 3 项） | **Role Selection 与反向 Association 参数**：Guide §7.4 仅提到 Role Selection PoC，未写明 RQ/AC 具体位与 AE 规则 | 正向 SC：Gateway 作 Requestor 请求 `RQ (SCU-role=1, SCP-role=0)`，核对 AC `(1,0)`；反向：Cloud VNA 作为新 Requestor 请求 `RQ (0,1)`，Gateway 作 Acceptor 必须回 AC `SCP-role=1` 即 `(0,1)` 才发 N-EVENT-REPORT；反向 Calling AE = 原正向 Called AE（默认 `CVNA_SC_SCP`）、Called AE = 预登记 `callbackAeTitle`；正向关联先释放 | `XGW-008`/`XGW-009`；`ADR-019`；`TC-SC-003` | Gateway 仓更新 SCU DCS 草稿与 Connector 状态机设计，写明正向角色请求值、反向作为 Acceptor 的 Role Selection 响应规则与 AE 精确匹配规则；正式修订 Guide §7.4 及关联 DCS 附录 | ①Gateway SCU DCS 草稿与 SC DCS 服务端/客户端字段矩阵一致；②`SP0-A` 与后续 `XGW-008`/`009` 联调 Role Selection 正反向测试报告（含 AC `SCP-role=0` 不发 PDU 反例）；③Guide 修订小节 commit 链接 | ①**联调阻断关闭节点**：不晚于 `XGW-008`/`009` 联调门禁（`M4` `X4` 前）。②**Guide 归档节点**：不晚于 `XGW-012` | `Open` |
| `GUIDE-DIFF-4`（第 4 项） | **HTTPS 状态拉取与“非标准回执替代”边界**：Guide §7.3 允许经单独架构决策采用自定义应用层回执替代并明确标记 | V1.0 **明确不采用非标准回执替代 SC**；Cloud VNA 官方 Connector 不实现“HTTP 拉取/HTTPS 200 响应置 `Committed`”分支；`GET commitment-intents/...` 严格限运维镜像（`forOperationalReconciliationOnly=true`），结果唯一规范通道为反向 N-EVENT-REPORT | `XGW-009`/`XGW-011`；`ADR-009`；`TC-SC-023` | Gateway 仓 Connector 需求/设计文档删除“Cloud VNA 路径可按 HTTPS 拉取结果置 `Committed`”的默认解释，明确官方 Connector 永不启用非标准替代分支；正式修订 Guide §7.3 标注 Cloud VNA 官方 Connector 的选择结论 | ①Gateway 仓代码/设计审查确认不存在 HTTP GET/拉取写本地 `Committed` 的代码路径；②`TC-SC-023` 或 Gateway 侧等效隔离测试报告；③Guide §7.3 修订 commit 链接 | ①**联调阻断关闭节点**：不晚于 `XGW-009` 联调门禁（`M4` `X4` 前）。②**Guide 归档节点**：不晚于 `XGW-012` | `Open` |
| `GUIDE-DIFF-5`（第 5 项） | **`ManifestFinalized` 条件与 `Acknowledged` 类歧义**：Guide §8 第 5 步写“TransferClosed 且相关实例 Commitment 结果已收敛后，才允许 ManifestFinalized”，未排除“全部失败也算收敛”或“仅索引未检查” | 必须同时满足：`close` 已完成（`isComplete=true` 语义——冻结期望集合完整）、**期望集合非空**、期望实例 **100% 满足 `objectStatus='Available'` 且 `indexStatus='Indexed'` 且 `commitmentStatus='Committed'`（SC 成功）且对应 SC 执行单 `notificationStatus='Reported'`**；任一不满足或带异常终结只能为 `ClosedWithExceptions`；状态枚举中**无 `Acknowledged`**（会话关闭 ≠ 临床完整，界面必须明确提示） | `XGW-011`；`ADR-010`；`TC-MAN-008`/`TC-MAN-009`（与 ING/SC/Manifest 规范一致） | Gateway 仓 Dashboard/状态展示与事件处理逻辑按“终态分 `ManifestFinalized` 与 `ClosedWithExceptions`、不设 `Acknowledged` 状态”设计；正式修订 Guide §8 第 5 步把模糊“收敛”改为精确条件列表，并注明 UI 文案“会话关闭≠临床完整” | ①Gateway 仓状态模型与展示文案审查记录（无 `Acknowledged` 枚举）；②部分失败/SC 未全部成功时展示 `ClosedWithExceptions` 的测试证据；③Guide §8 修订 commit 链接 | ①**联调阻断关闭节点**：不晚于 `XGW-011` 联调门禁（`M4` `X4` 前）。②**Guide 归档节点**：不晚于 `XGW-012` | `Open` |
| `GUIDE-DIFF-6`（第 6 项） | **整包发布门禁与站点 `G-SC-SITE` 的解耦**：Guide §12 Phase 4/5 与 §14 把“Storage Commitment 回调网络 PoC 通过”列为 Gateway V1.1.0 整包发布准入，可能与“Connector 可选、未配置客户不受影响”冲突 | Cloud VNA 本基线建议口径：Gateway 代码包发布门禁保留普通目标（路径 A）零回归 + 若包含 SC 代码则实验室互操作通过；**真实医院现场网络 PoC/回调生产可用性**放在站点启用门禁 `G-SC-SITE` 与站点配置 `SiteStorageCommitmentEnabled` 控制，未验证站点强制 `false` + `rehearsalOnly=true`（界面“SC 预演未放行”横幅）；单一申请站点未过不阻塞 `X6` MVP，所有试点目标站点在 `X9` 前必须通过 `G-SC-SITE`。**此项涉及调整 Guide 发布门禁表述，须 Gateway 维护者本人裁决确认** | `XGW-010`/`XGW-012`；`ADR-019`；`SITECHECK-02`（预演关闭）；`TC-SC-024`（路径隔离） | 本仓 `R27` 向 Gateway 维护者提交本基线建议（附 Roadmap §13.3 第 6 条原文要点与 `G-SC-SITE` 设计），由 **Gateway 维护者本人裁决**是采纳该解耦还是保持整包强绑定（若外部裁决保持整包强绑定，须书面记录其裁决结论、对 `XGW-010`/`012` 排期与 `X6` 跨仓依赖的影响并同步 `05` 变更评审，本仓绝不替外部决定） | ①Gateway 维护者本人签署的裁决记录（明确采纳解耦或替代裁决及理由）；②若采纳解耦：Gateway 仓 Guide §12/§14 修订 commit 链接，且普通目标零回归发布检查表不含现场网络 PoC 强制项；③若维持原案：跨仓影响分析与对应任务门禁对齐纪要 | ①**跨仓门禁对齐节点**：在 `G-SC-SITE` 首次正式核验站点启用前且 `XGW-010` 现场网络任务定案前由外部维护者完成裁决（最迟不晚于 `M6` 执行 `G-SC-SITE` 核验前，以避免 `X6` 门禁口径冲突）。②**Guide 归档节点**：裁决后纳入 `XGW-012` 前 Guide 修订或随裁决当次提交 | `Open` |
| `GUIDE-DIFF-7`（第 7 项） | **共享 Spool 容量保护与通用 Delivery Job `Delivered` 清理联锁**：Guide §4.3 同时保留通用 Delivery Job（`Delivered`）与 Cloud VNA 上传/SC 独立状态，§11 建议 `CloudVnaUploadJob` | 通用 Spool 清理器在“Cloud VNA 目标已入队但尚未 SC 成功”时**不得仅因通用 Job 或其他目标 `Delivered`** 删除唯一 Spool 文件；删除判据 = **所有已启用且要求保留的目标均达其清理条件**（Cloud VNA 目标须满足云端 SC 成功/执行单收敛要求及宽限期/保留策略，与 Spool 四条件 C1–C4 严格 AND 对齐）；无 `enableUncommittedSpoolCleanup` 配置旁路 | `XGW-006`/`XGW-007`（明确纳入 `XGW-007` 验收）；`ADR-006`/`009`；`TC-SC-024` | Gateway 仓在 `CloudVnaUploadJob` 设计与共享 Spool GC 触发点代码中明确跨目标联锁判断矩阵，把“非仅通用 `Delivered` 即删、需所有保留目标满足各自条件”写入 `XGW-007` 验收用例；正式修订 Guide §4.3/§11 消除歧义 | ①Gateway 仓 Spool GC 联锁逻辑代码审查与多目标组合测试报告（覆盖 Cloud VNA 未成功 + 其他目标 `Delivered` 组合不得删）；②纳入 `XGW-007` 验收清单并勾选通过；③Guide §4.3/§11 修订 commit 链接 | ①**联调阻断关闭节点**：Spool GC 联锁设计确认不晚于 `XGW-006` 验收门禁，端到端实测纳入 `XGW-007` 验收并在 `M3` `X3` 联调准出前闭环。②**Guide 归档节点**：不晚于 `XGW-012` | `Open` |
| `GUIDE-DIFF-8`（第 8 项） | **任务 ID 号段表述**：Guide §12.1 建议 `V11-011` 起；本基线建议 `V11-CVNA-xxx` 或经维护者登记的确定号段，本仓统一 `XGW-001`+ | 跨仓协同引用统一以本仓登记的 `XGW-001`～`XGW-012` 为主索引；Gateway 仓内部任务 ID 采用经 Gateway 维护者确认的固定号段（建议 `V11-CVNA-001`～`012` 或维护者登记的确定号段），并在 `XGW-001` 产出《跨仓任务号映射表》，避免口头引用 `V11-011` 与实际任务错位（注意 `XGW-012` 提及的 `V11-001`–`003` 属 Guide 原有非 CVNA 扩展历史项，与本扩展号段区分） | `XGW-001`（差异审计输出）/`XGW-012`；`ADR-018` | Gateway 维护者在 `XGW-001` 基线差异审计中书面确认 Gateway 仓承接任务的实际 ID 号段与 `XGW-001`～`012` 的一一映射；后续 Guide 修订时同步 §12.1 号段说明 | ①双方确认的《跨仓任务号映射表》（12 行一一对应，无重号无遗漏，经 R27 与 Gateway 维护者确认）；②Guide §12.1 号段表述在 Gateway 仓修订的 commit 链接（可与整体修订批次合并） | ①**号段确认节点**：在 `XGW-001` 完成时同步确认（支撑 `E0` 后跨仓任务准确挂接，最迟不晚于 `X0`）。②**Guide 归档节点**：不晚于 `XGW-012` | `Open` |

**差异关闭操作规则（两节点独立核验）**：
1. **先保代码与联调正确，再完成外部文档正式归档**：上表为每项区分了“联调阻断关闭节点”和“Guide 修订归档节点”。在 Guide 正式修订文本尚未发布前，只要对应联调节点已完成（Gateway 代码、配置与 Connector 设计已按 `contracts/` 冻结契约和本基线规则实现并测试通过），就不阻塞对应联调里程碑准出；但在准出报告与已知事项中必须如实披露“外部 Guide 文档正式修订尚处于待归档跟踪状态（引用差异编号）”，并在 `XGW-012` / Gateway V1.1.0 发布包定版门禁前核验 Guide 修订归档或经外部维护者签署的正式差异说明文件完成。
2. **外部正式修订 Guide 后的本仓同步流程**：仅当外部 Gateway 团队在其官方仓库正式发布修订版 Guide 时，由指定维护者通过**独立基线同步 PR** 把官方新版文件同步入本仓指定参考位置（或按仓库维护规则更新该参考快照），PR 描述必须写明外部来源仓库、精确 commit SHA/发布 tag、文件 SHA-256（若替换当前文件位置则新哈希如实记录，同时保留原始基线快照哈希 `bc67baaf...` 的审计记录于 `07`/`05` 变更记录中），逐条勾选本表对应 `GUIDE-DIFF-*` 的“Guide 归档节点”已满足并把对应条目更新为完整关闭（附证据链接）。**严禁本仓人员直接手改本地 Guide 文件冒充“外部已发布官方新版”**。

### 6.3 跨仓常态化协同与升级机制

- **固定对接角色**：本仓由 `R27 外部团队接口人（Gateway 仓维护者代表）` 与 `R26 项目协调 / 台账管理员` 维护跨仓对接清单；对外契约与架构裁决由 `R01 技术负责人 / 总体架构师` 负责。Gateway 侧姓名/签署人由外部团队自行指定并**本人签署**，本仓所有模板外部签署栏一律留白待签。
- **契约发布与消费通知纪律**：本仓每次发布新的 `contracts/v*` tag 时，向外部接口人提供：契约 tag、解引用 commit SHA、`contractSha256`、相对上一 tag 的 SemVer 变更摘要（PATCH/MINOR/MAJOR 判定依据）、是否需要 Gateway 适配代码改动及关联 `CR` 编号。外部确认收到并锁定 tag 后方视为该版本进入联调基线。
- **跨仓阻塞升级与诚实准出**：若外部 `XGW-*` 或 Guide 差异 `GUIDE-DIFF-6` 裁决阻塞影响本仓当前里程碑准出：由 `R27` 提前在例会 `05` §4.2 模板 `E. 受阻任务与外部 XGW 依赖跟踪` 中如实上报事实与证据（不写预计几天解决），技术负责人组织跨仓协调；确需调整里程碑边界必须走正式 `CR-Gate`/`CR-Scope`，**绝不采用 Mock 冒充真实联调通过，也绝不在 `X(n)!=Pass` 时偷跑 `M(n+1)` 业务代码**。

---

## 7. 空白模板与门禁风险/ADR 复评检查清单

### 7.1 空白风险登记卡模板（新增 `R-022` 起条目时复制使用，当前不是已登记实例）

```markdown
### 风险卡（模板——新增时分配下一个连续 R- 编号，不预填虚构编号）

| 字段 | 填写内容 |
|---|---|
| 风险编号 `riskId` | ____（格式 R-三位零填充数字；从下一个未使用序号顺延，不复用） |
| 标题 `title` | 由于 ____（条件），可能发生 ____（不利事件与影响） |
| 类别 `category` | ____（TechnicalStack / MultiTenantSecurity / DataIntegrity / ScProtocol / StorageByos / NetworkCallback / ClientInterop / PrivacyCompliance / ExternalCollab / GovernanceAdr） |
| 风险等级 `riskLevel` | ____（仅允许 Critical / High / Medium / Low，严禁写 P0/P1/Must） |
| 可能性 / 影响度子字段 | likelihood：____（L1/L2/L3/L4）；impact：____（I1/I2/I3/I4） |
| 关联底线类型 `bottomLineType` | ____（无 / 多租户隔离 / 数据不丢 / SC 真实性；非“无”按 §1.2 阻断规则核验） |
| 影响里程碑与复核门禁依赖 | 影响里程碑：____；复核门禁依赖（E/X/G-SC-SITE）：____ |
| 影响模块 | ____ |
| 可观测先兆指标 `triggerIndicators` | ____（指标名、阈值、日志/告警特征，禁止写“密切关注”空泛词） |
| 事前缓解计划 `mitigationPlan` | ____（含具体任务/测试/评审动作与预计验证证据类型，不写日历工期） |
| 触发后兜底预案 `contingencyPlan` | ____（止损开关、回退步骤、数据/Spool 保护、通知升级路径） |
| Owner 角色与姓名 | 角色：____（04 §4.2 标准角色名）；姓名：____（本人到位后由本人填写，未任命填“待定”） |
| 关联编号 | ADR：____；任务 `CVNA-*`：____；`XGW-*`：____；`TC-*`：____ |
| 当前状态 `riskStatus` / 残余等级 | ____（Open / Mitigating / Monitoring / Materialized / Closed）；残余等级：____ |
| 已转化实例（若有） | `materializedBugIds`：[]（无则保持空数组）；`materializedCrIds`：[]；`materializedDevIds`：[] |
| 最近复评记录与证据 | 复评门禁/期次：____；证据链接：____；复核人（本人签名）：____；日期（UTC）：____ |
```

### 7.2 空白 ADR 裁决签署模板（M0 裁决或后续 `CR-ADR` 裁决使用）

```markdown
### ADR 裁决签署记录（模板——签署前所有姓名/签名栏保持空白）

- ADR 编号与标题：`ADR-___` — ____（与 PRD §3 标题逐字一致）
- 裁决前状态：____　裁决后 `status`：____（Accepted / Accepted（细化）/ Rejected（仅符合 §4.4 非禁区且附替代决策））
- 独立 ADR 正文文件路径：____　文件 SHA-256：____
- 关联 Spike / 原型验证报告与证据 SHA-256：____
- 关联 CR 编号（若属实质偏离默认方案或 X0 后变更）：____
- 裁决结论摘要（含是否完全采纳默认方案 A，或替代方案编号与差异点）：____
- 后续落地核验任务与门禁依赖（非日历日期）：____
- 残余风险与对应风险台账编号（`R-xxx`）：____
- 是否已同步更新 PRD §3 总表与本文件对应跟踪表状态：[ ] 是（同步 PR 链接：____）

签署栏（仅限本人填写本人姓名、签名与真实 UTC 日期，禁止代签）：
| 签署角色 | 姓名 | 本人签名 | 签署日期（UTC） | 意见（同意/有条件同意及条件/反对） |
|---|---|---|---|---|
| 主签 Owner（角色名：____） | ____ | ____ | ____ | ____ |
| 技术负责人 / 总体架构师（R01） | ____ | ____ | ____ | ____ |
| 安全工程师 / 安全负责人（R08，涉安全/隔离/PHI/网络底线必签） | ____ | ____ | ____ | ____ |
| 测试 / QA 负责人（R22，涉验证判据与测试证据必签） | ____ | ____ | ____ | ____ |
| 外部 Gateway 维护者（若跨仓契约/消费承诺受影响，由外部维护者本人签） | ____ | ____ | ____ | ____ |
```

### 7.3 里程碑 `E(n)` 准入与 `X(n)` 准出风险/ADR 复评检查清单（嵌入准出评审单展开使用）

执行每个里程碑 `E(n)` 或 `X(n)` 评审时，必须把以下复选框展开复制进未来对应评审单逐项勾选，不得写“略”：

- [ ] **风险台账版本与快照确认**：已导出评审时点最新风险台账快照（含条目总数、各 `riskStatus` 计数、`Critical`/`High` 条目 ID 列表与 SHA-256），并与本文件 §5 基线或后续已批准风险变更记录衔接。
- [ ] **本里程碑关联风险全覆盖核对**：所有 `affectedMilestones` 包含当前 `M(n)` 或 `reviewGateDependency` 指向当前 `E(n)`/`X(n)` 的风险条目均已逐项给出复核结论（受控/未受控/已转化及关联单号）。
- [ ] **未受控底线风险准入门禁（`E(n)` 必查）**：按 §1.2 分层规则，凡威胁当前里程碑即将承载业务的 `多租户隔离`、`数据不丢`、`SC 真实性` 风险，其对应前置缓解控制（代码、RLS 策略、契约校验、开关默认值）均已有实证证据落地，不存在“无防护直接开放业务”的未受控高风险（若有则 `E(n)` 不得 `Pass`）。
- [ ] **已转化风险闭环核验（`X(n)` 必查）**：本里程碑 `Materialized` 的风险均有关联真实 `BUG-*` / `CR-*` / `DEV-*` 编号且已按对应流程处置闭环；不存在借把风险转为 BUG 后把 BUG 标 `Invalid` 来“消除风险”的操作。
- [ ] **M0 专属 `SP0` 与 ADR 检查（`M0` 必查）**：`E0` 时核 `ADR-011`～`021` 评审材料八件套前 4 项及框架就绪且保持 `Proposed`；`X0` 时核 `SP0` 总体为 `Pass`、`ADR-011`～`021` 全部有本人签署的合法裁决（无仍停留在 `Proposed` 项，无触碰 §4.4 红线未走正式 CR 的违规“不采纳”项），PRD §3 与本文件状态一致。
- [ ] **跨仓与 Guide 差异状态诚实披露（`X(n)` 必查）**：§6.2 中尚未完成“Guide 修订归档节点”的 `GUIDE-DIFF-*` 条目已如实列出，未写成“Guide 已同步修订完成”；所有已完成“联调阻断关闭节点”的差异均附真实测试/代码证据。
- [ ] **无虚构签署与证据**：本评审引用的所有风险关闭证据、ADR 裁决纪要、外部确认记录中姓名与签名均由对应本人填写，无代签、无未来时间倒签、无假链接。



# CloudVNA M0 门禁评审单（E0 / SP0 / X0）

- **架构基线：** `CVNA-ARCH-1.2.1`
- **评审单版本：** `V1.3.0`
- **生成日期：** `2026-12-29`（原 E0 版）；`2026-12-31` 升版（SP0 评审与 ADR 签署、X0 准出材料提交、X0 准出评审实际举行并签署）
- **文件范围：** `M0` 三个阶段门禁：`E0`（准入评审，本文件 §1 已实际评审并签署）、`SP0`（技术 Spike 子门禁，本文件 §2 已于 2026-12-31 实际评审并签署）、`X0`（准出评审：§3 已于 2026-12-31 实际评审并签署，**`gateConclusion: Pass`**）
- **评审模式：** 个人开发者模式（一人多岗），执行依据见 [04 §4.2](../dev/04_工作台账与任务分解.md#L155-L190)
- **基线 commit（E0 评审时）：** `c3a22c0177a2f67fec90784df65a1612446583d1`；**基线 commit（SP0 评审时）：** `086f518400b92dbfd2e287ecd9bf947740596d99`；**基线 commit（X0 准出材料提交时）：** `d0e85294066a850d3f5e671dd27fe0e075db73e5`（`CVNA-M0-T10-S04` 分支基态）；**基线 commit（X0 评审时）：** `5e9f2de322b0c2a47a5e4ffeae23b6bee9b554c2`（`CVNA-M0-T10-S04` 合入 `main` 后的评审基态）

> **事实诚实声明**：本文件 `§1 E0` 为 2026-12-29 实际完成的准入评审记录，`§2 SP0` 为 2026-12-31 实际完成的技术 Spike 门禁评审记录（结论 `Pass（带条件）`）；`§3 X0` 准出材料由 `CVNA-M0-T10-S04` 于 2026-12-31 提交后，已于同日按 `03 §4.1 ④` 与 `05 §3.2` 实际举行评审并签署，`gateConclusion: Pass`。评审对已知边界逐项作出透明裁决（含 `G3` 在 M0 无业务 `Domain/Application` 代码时的适用性裁决、`ADR-018` 外部 `R27` 确认按 ADR 原文留待 M3/M4、`SP0` 带条件 `Pass` 的条件承接），**不虚构覆盖率数字、不代签外部角色、不声称已实现真实 AWS 依赖**。所有签署均为个人开发者（代号 `Hansen`）按各角色帽权分别确认，无第二人独立复核；外部角色（Gateway 维护者代表、院方代表）不在本评审单代签。

---

<a id="e0-signoff"></a>
## 1. E0 准入评审（已评审）

### 1.1 评审结论

| 字段 | 值 |
|---|---|
| 门禁编号 | `E0`（`M0` 准入评审） |
| 评审日期（UTC） | `2026-12-29` |
| `gateConclusion` | **`Pass`** |
| `milestoneStage`（`M0`） | **`执行中`** |
| 允许开展范围 | `M0` 内非业务骨架、原语与 `SP0` Spike（`08`/`09` 的 `M0` 子任务）；`M1` 及以后业务编码仍冻结至 `X0 = Pass` |
| 本评审单链接 | `docs/verification/m0-gate-review.md#e0-signoff` |

### 1.2 E0 准入条件逐项核对表

| 序号 | 核对项 | 结论 | 实际核验证据 |
|---|---|---|---|
| E0-01 | 设计基线文档完成 | ✅ `Pass` | 5 份设计文档（PRD/MT/ING/SC 内部 `V1.2.1`，Roadmap `V1.3.1`）+ `docs/dev/01`–`09`（`V1.0.0`）+ `docs/README.md`，统一架构基线 `CVNA-ARCH-1.2.1`；外部 Guide 未修改，SHA-256 保持 `bc67baaf33dd4d63e8b2b7c9c08300b64093ab6735587acff6ef1e71bdc8a33e` |
| E0-02 | 角色到位，姓名在 `04` 指定 | ✅ `Pass` | [04 §4.2](../dev/04_工作台账与任务分解.md#L155-L190)：`R01`–`R26` 由个人开发者以代号 `Hansen` 登记，到位已勾选、本人电子签署、日期 `2026-12-29`；产品（R25）、架构（R01/R02）、QA（R22）、安全（R08/R09）、运维（R20）等 E0 相关角色均已覆盖；`R27`（Gateway 维护者代表）、`R28`（院方代表）为外部角色，按设计仅登记角色与联络机制，不代签 |
| E0-03 | 本机/CI 工具链就绪 | ✅ `Pass` | 本机实测：`.NET SDK 10.0.405`、`Docker 29.10.2`、`Node v24.24.0`（fnm default）、`DCMTK 3.6.6-5ubuntu0.1~esm3`（`/usr/bin/storescu`、`storescp`、`echoscu`、`findscu`、`getscu`、`movescu`、`dcmqrscp` 可用；`stgcmts` 未安装，设计已如实记录）、`PostgreSQL 16` 镜像 `postgres:16` digest `sha256:8c56a5f8982cf54400049fdfa1887ac6c3894f9a3c2e1c96646a69a7b9751084`（amd64）及既有 `postgres:16-alpine` digest `sha256:e7642ac3e515e24afb33f63eb6a21f3326e4c0ae6110129f5ef206ee48502c93` |
| E0-04 | Gateway 仓可拉取 `v1.0.0` | ✅ `Pass` | 本地工作副本 `/home/dhz/proj/ImagingFlowGatway`（目录名原文拼写），remote `git@github.com:momostarsky/ImagingFlowGateway.git`；`v1.0.0^{commit}` = `ea0a6ac8a47b3270d0c4f4e7620ef21419dfd069`（与基线一致），`main` HEAD = `e7eac040111ebb3933dc2cffd6e6c95e71c1922b`（与基线一致），工作区干净 |
| E0-05 | ADR-011~021 评审材料就绪 | ✅ `Pass` | [07 §4.3](../dev/07_风险登记与ADR关闭计划.md#L172-L240)：11 张评审卡齐备（`ADR-011`–`ADR-021`），每张均含八件套全部条目（当前 `status`、默认方案、备选方案、必须评审回答的核心问题、Owner 角色、验证/支撑任务与关联 Spike、`X0` 前最小证据要求、关闭判据与签署要求），E0 时点状态保持 `Proposed`，待 `X0` 前按 [07 §4.1](../dev/07_风险登记与ADR关闭计划.md) 处置为 `Accepted`（2026-12-31 补记：`CVNA-M0-T10-S03` 已完成全部 11 项 `Accepted` 裁决与签署，见 §2 与 [07 §4.6](../dev/07_风险登记与ADR关闭计划.md)） |
| E0-06 | 跨文档一致性检查（字段/状态枚举/UID/端口/签名） | ✅ `Pass` | `04` 主任务 DAG（100 节点）与 `08` 子任务 DAG（366 节点）拓扑排序均无环、无悬空依赖、无跨里程碑反向边；`08` 父级投影与 `04` 前置列双向一致；`08`/`09` 子任务 ID 一致；`DimseHost` 端口 `:11113`（SC）/`:11112`（Q/R）在 `01`/`03`/`04`/`08` 一致；UID 示例在 SC 文档内一致；Markdown 相对链接 0 断链 |
| E0-07 | 个人开发者模式声明与角色帽权分离 | ✅ `Pass` | [04 §4.2](../dev/04_工作台账与任务分解.md#L157) 声明；[01 §4.3](../dev/01_研发总体计划与工程规范.md#L175-L178)、[03 G7](../dev/03_里程碑产物验证与输出文档规范.md#L129-L130)、[05 §6.3](../dev/05_进度跟踪与变更控制.md#L298-L299)、[06 §5.2](../dev/06_缺陷管理与BUG修复流程.md#L182) 已分别补充替代性独立验证条款；运行时“防自批/双人审批”仍按产品要求以不同测试账号与 DB 约束验证，不豁免 |

### 1.3 不阻断 E0 的遗留事项（进入 M0 处理）

| 编号 | 事项 | 当前事实 | 处理安排 |
|---|---|---|---|
| E0-R01 | CI 流水线尚未建立（基础 CI、安全扫描、SBOM/契约、分支保护已全部建立并关闭） | 已提交 `.github/workflows/ci.yml`（`CVNA-M0-T06-S01`：PR 触发的 build/format/unit-tests/architecture-tests 4 作业，本地等效全通过且负向控制退出码 1）、`.github/workflows/security.yml`（`CVNA-M0-T06-S02`：secret-scan Gitleaks v8.30.1、sast Semgrep 1.190.0 + Roslyn `AnalysisModeSecurity=All`、dependency-vulnerability NuGet High/Critical 阻断与 CPM 锁定，例外流程含到期校验；TC-SEC-016 密钥/高危依赖/CPM 负向预演全部阻断，证据见 `t06-s02-security-scan-gates.md`）及 `.github/workflows/sbom-contracts.yml`（`CVNA-M0-T06-S03`：固定版本 CycloneDX 6.1.0 / Microsoft SBOM Tool 4.1.13 生成 CycloneDX 1.6 与 SPDX 2.2，47/47 NuGet 组件与 `packages.lock.json` 版本一致；OpenAPI 3.1.0/JSON Schema Draft 2020-12 契约门禁空目录 PASS、有效/无效夹具退出码 0/1，不预建未来契约实体，证据见 `t06-s03-sbom-contract-gates.md`）；`CVNA-M0-T06-S04` 已备 PR 模板（8 项必填字段 + 个人开发者自评）、CODEOWNERS、`main` 分支保护声明策略（9 个必需检查与 3 工作流 9 作业一致）、一致性校验脚本（正向 PASS/退出码 0、负向 5 findings/退出码 1）与应用脚本；已推送 `f47eb95` 触发 3 工作流/9 检查全部 `success`，`--apply` 退出码 0 且远端 API 实测 `protected=true`、`enforcement_level=everyone`、9 必需检查已绑定、`enforce_admins=true`、线性历史/禁强推/禁删除生效；闭环 PR `#1` 通过 9 项必需检查后经保护分支合入，证据见 `t06-s04-branch-protection-evidence.md` | 已关闭：基础流水线、安全扫描、SBOM/契约与分支保护全部完成；不改变 E0 于 2026-12-29 `Pass` 结论，不预填 X0 结论与签署 |
| E0-R02 | `Node` 版本与旧记录不一致 | 本机 `v24.24.0`（fnm），PRD §1.2 原记录 `v26.15.0` | 已同步修订 PRD §1.2 为实测值；`SP0-C` S01 已锁定 `@ohif/app@3.14.0`（`engines.node >=24`，实测 Node `v24.24.0`），`m0-conformance-baseline.md` 仍按计划由 `M0-T10-S04` 编制 |
| E0-R03 | Gateway 路径记录过期 | PRD §1.2 原称“本机不存在 Gateway 工作副本”；实际已有本地副本（目录 `/home/dhz/proj/ImagingFlowGatway`） | 已同步修订 PRD §1.2；跨仓联调仍须核对上述 commit SHA，禁止隐式使用其他版本 |
| E0-R04 | `XGW-001`/`XGW-002` 外部确认未完成 | Gateway 本地仓文档仅笼统提及 Cloud VNA，未检索到 `XGW-001`/`XGW-002` 确认记录；外部确认状态保持“未确认” | 属 `M0` 外部协同项，由 `R27` 对接 Gateway 维护者确认；不是 `E0` 准入条件，不阻断 E0；未确认前不声称已对齐 |
| E0-R05 | 外部角色签署留白 | `R27`（Gateway 维护者代表）、`R28`（院方代表）未登记真实姓名 | 按设计 E0 只登记角色与联络机制；跨仓会签与 `G-SC-SITE`/试点由外部本人签署，不代签 |
| E0-R06 | `stgcmts` 未安装 | `DCMTK 3.6.6` 不含 `stgcmts` 可执行文件 | 基线已如实记录；`SP0-A` 使用 fo-dicom 反射/原型验证，不依赖 `stgcmts`；若后续需要按 `SP0-A` 结论另行评估，不在 E0 伪造可用性 |
| E0-R07 | `SP0` 尚未执行 | `SP0-A` 已完成（`CVNA-M0-T07-S01`、`S02`、`S03`、`S04` `Done`，4/4，隔离工程/依赖锁/TLS 夹具、正向 Association/Role Selection/N-ACTION、反向新关联 Role Selection `(0,1)`/N-EVENT-REPORT/TLS 证书指纹证据已归档，[m0-sp0-spike-report.md](m0-sp0-spike-report.md) 已记录 6/6 断言与 `SP0-A = Go`）；`SP0-B` 已完成（`CVNA-M0-T08-S01`、`S02`、`S03`、`S04` `Done`，4/4；MinIO 真实连通/AWS 夹具与 100 MiB/1 GiB 流式 Multipart、Digest 解析、SHA-256 一致率 1/1、Abort 清理、RSS 增量 38.54/42.11 MiB 已验证；`S03` 本地 KMS 信封 AAD 篡改/跨对象搬运失败率 100%、条件写 412 防覆盖、版本固定读取与 MinIO SSE-KMS 往返已验证；`S04` 双后端差异适配 7 维与 [m0-sp0-spike-report.md](m0-sp0-spike-report.md) §6 报告归档、`SP0-B = Go（带环境限制）`；真实 AWS 桶/KMS 按 `03` 留待 `M1 E1`）；`SP0-C` 已完成（`CVNA-M0-T09-S01`、`S02`、`S04` `Done`，4/4，`SP0-C = Go（带适配条件）`：`@ohif/app@3.14.0` 版本/tarball SHA-256 二次下载复现锁定、隔离静态服务与最小 DICOMweb mock 仅位于 `spikes/sp0-c-ohif`、HTTP 边界 30/30、隔离 9/9、架构 52/52；`S02` 真实 Chrome 加载合成 CT/MR 首屏渲染非空像素与窗宽窗位交互、抓取 `16` 条请求对照 PRD §11.3–11.4 矩阵、`5` 组矩阵内模式全 `200`、发现 `/thumbnail` 越界并生成 `SP0C-A01`–`A06` 适配清单、`43/43` 检查；`S04` 汇总完成并写入报告 §7，`14` 项声明未触发与 `SP0C-L01`–`L04` 留待 M6），`SP0-D` 已完成（`CVNA-M0-T09-S03`、`S04` `Done`，4/4，`SP0-D = Go（带环境限制）`：fo-dicom 5.2.6 真实 TLS 1.3 双向证书校验下 `C-ECHO`/`C-FIND`/`C-GET`、客户端证书 SHA-256 指纹 + Calling AE 绑定正负向、5 类 User Identity 实测矩阵、SC `:11113` 与 Q/R `:11112` 并行、DCMTK 3.6.6 TLS 交叉验证、`75/75` 检查、隔离 `11/11`、架构 `52/52`；RadiAnt/MicroDicom 因环境不可用未实测并给出 ADR-021 已知限制/受限专网 CR-Gate 模板；`S04` 汇总完成并写入报告 §8，含 M7 身份模式矩阵 `M7-ID-01`–`M7-ID-07` 与 `SP0D-L01`–`L04`），`SP0` 总门禁尚未举行，`X0` 未评审 | 按 `08` 顺序在 E0 后执行 `M0-T10` 等后续任务（当前 `M0-T10-S01`、`S02` 已完成，`S03`–`S04` 待继续）；`SP0=Pass` 与 `X0=Pass` 前禁止业务功能编码与 `M1` 代码进入 `main`；2026-12-31 补记：`CVNA-M0-T10-S01`、`S02`、`S03` 已完成，`S04` 待继续，`SP0 = Pass（带条件）`，`ADR-011`–`ADR-021` 全部 `Accepted`（见 §2） |

### 1.4 E0 签署记录（锚点：`#e0-signoff`）

> **个人开发者模式声明**：以下签署均由个人开发者（代号 `Hansen`）按各角色帽权分别确认，**无第二人独立复核**；已按 [04 §4.2](../dev/04_工作台账与任务分解.md#L157) 声明并执行替代性验证（CI 门禁+逐项自检证据+自评标注）。外部角色不在本表代签。

| 签署角色 | 签署要求 | 姓名/代号（本人填写） | 结论（勾选） | 签署日期（UTC） | 确认证据 | 意见 |
|---|---|---|---|---|---|---|
| 架构负责人（R01） | 主签 | `Hansen` | `[x] Pass` `[ ] Rework` `[ ] Blocked` | `2026-12-29` | 基线 commit `c3a22c0` + 本评审单 | E0 准入条件均满足；M0 按 `08` 子任务顺序启动，SP0 前仅允许骨架/原语/Spike |
| 产品负责人（R25） | 必签 | `Hansen` | `[x] Pass` `[ ] Rework` `[ ] Blocked` | `2026-12-29` | 本评审单 §1.2 | 产品定位（非诊断、不替代 PACS）与 V1.0 范围基线一致 |
| QA 负责人（R22） | 必签 | `Hansen` | `[x] Pass` `[ ] Rework` `[ ] Blocked` | `2026-12-29` | 本评审单 §1.2 | 测试计划 210 个 TC 与门禁产物规范齐备；个人开发者模式下按自评+证据条款执行 |
| 安全负责人（R08） | 必签（红线一票否决） | `Hansen` | `[x] Pass` `[ ] Rework` `[ ] Blocked` | `2026-12-29` | 本评审单 §1.2 | 无安全红线违背；安全相关 ADR 材料就绪，X0 前完成签署 |
| 技术负责人 / CTO（R01） | 必签 | `Hansen` | `[x] Pass` `[ ] Rework` `[ ] Blocked` | `2026-12-29` | 基准基线 commit `c3a22c0` | 同意准入 M0，启动 `CVNA-M0-T01-S01` |
| 运维 / SRE 负责人（R20） | 必签（环境） | `Hansen` | `[x] Pass` `[ ] Rework` `[ ] Blocked` | `2026-12-29` | 本评审单 §1.2 E0-03/E0-04 | 本机工具链与 PG16/Gateway 版本核验通过；CI 于 M0-T06 建立 |

**E0 判定**：`E0 = Pass`（全部准入条件满足；遗留事项 E0-R01–R07 均不阻断 E0）。自 `2026-12-29` 起 `M0` 阶段为 `执行中`，首个可执行子任务为 `CVNA-M0-T01-S01`；每完成一个子任务须同步更新 [09](../dev/09_子任务进度表.md) 并按规则 roll-up 至 [04](../dev/04_工作台账与任务分解.md)。

---

## 2. SP0 技术 Spike 门禁（已评审）

<a id="sp0-signoff"></a>
### 2.1 评审结论

| 门禁 | 里程碑阶段 | 评审日期（UTC） | 评审结论 | 状态 |
|---|---|---|---|---|
| `SP0` | `M0` 执行中（`E0 = Pass` 后） | `2026-12-31` | **`Pass（带条件）`** | `已评审、已签署` |

- **评审任务**：`CVNA-M0-T10-S03`（`SP0` 汇总与 `ADR-011`–`ADR-021` 签署材料）
- **评审基线**：`main` = `086f518400b92dbfd2e287ecd9bf947740596d99`（`CVNA-M0-T10-S02` squash 合并提交）
- **汇总报告**：[m0-sp0-spike-report.md](m0-sp0-spike-report.md)（`V1.0.0` §11）
- **签署证据**：[t10-s03-sp0-adr-signoff.md](artifacts/m0/t10-s03-sp0-adr-signoff.md)
- **状态说明**：`SP0 = Pass（带条件）`；`X0` 尚未举行，`t10-s03` 不预填 `X0` 任何结论。

### 2.2 子项核对表

| 子项 | 结论 | 核对结果与未决条件 | 证据 |
|---|---|---|---|
| `SP0-A` 标准 SC 核心链路（fo-dicom） | `Pass`（`Go`） | 6/6 组 PDU 断言、18/18 反射核对与负向控制通过；`SP0A-L01` 已由 `CVNA-M0-T10-S04` 通过本地 `dcm4che/dcm4che-tools:5.33.0@sha256:2995…` 容器探针补测关闭（见 [dcm4che-container-record.md](artifacts/m0/sp0/dcm4che-container-record.md)）；`SP0A-L02`–`L06` 保留，`M4` 全链路继续验证 | [t07-s04-sp0a-conclusion-report.md](artifacts/m0/t07-s04-sp0a-conclusion-report.md)、[m0-sp0-spike-report.md](m0-sp0-spike-report.md) §2–§5、[t10-s04-dcm4che-probe.log](artifacts/m0/test-results/t10-s04-dcm4che-probe.log) |
| `SP0-B` S3 流式 Multipart/SHA-256/KMS（MinIO） | `Pass`（`Go`，带环境限制） | MinIO 100 MiB/1 GiB、SHA-256、Abort、AAD 5/5 拒绝、412 条件写、版本读取、SSE-KMS 通过；`SP0B-L01` 真实 AWS/ KMS 留待 `M1 E1`，不得以 MinIO 冒充 AWS | [t08-s04-sp0b-conclusion-report.md](artifacts/m0/t08-s04-sp0b-conclusion-report.md)、[m0-sp0-spike-report.md](m0-sp0-spike-report.md) §6 |
| `SP0-C` OHIF 版本与 DICOMweb 兼容 | `Pass`（`Go`，带适配条件） | `@ohif/app@3.14.0` 锁定；CT/MR 首屏、窗宽窗位、同源无令牌通过；5 组声明请求 200、`/thumbnail` 越界 404；`SP0C-A01`–`A06` 已确认 M6 必落地，剩余 14 项声明显式未测，不得宣称全覆盖 | [t09-s04-sp0cd-conclusion-report.md](artifacts/m0/t09-s04-sp0cd-conclusion-report.md)、[m0-sp0-spike-report.md](m0-sp0-spike-report.md) §7 |
| `SP0-D` Q/R over DICOM TLS 与 User Identity | `Pass`（`Go`，带环境限制） | TLS 1.3、设备证书指纹 + Calling AE 绑定、C-ECHO/FIND/GET、7 模式 User Identity、SC/Q-R 并行、DCMTK 交叉通过；RadiAnt/MicroDicom 未实测 `unverified`（`SP0D-L01`）留待 `M7/E7` | [t09-s04-sp0cd-conclusion-report.md](artifacts/m0/t09-s04-sp0cd-conclusion-report.md)、[m0-sp0-spike-report.md](m0-sp0-spike-report.md) §8 |

**R08 安全检查点（`07 §4.4` 红线）**：本门禁未批准也未预填 §4.4 任何“不采纳”红线项；未超 `07 §4.4` 声明的批量签署边界（11 项均为采纳原默认方案、无核心结论偏离，按 `07 §3.1` 第 4 条批量签署，无需额外 `CR-ADR`）。

### 2.3 判定规则与处置

- 按 [03 §4.1](../dev/03_里程碑产物验证与输出文档规范.md) 判定：`SP0-A` 为 `Pass`；`SP0-B`/`SP0-C`/`SP0-D` 均形成明确结论且未对 Must/Should 局部假设作出需要 `CR-ADR`/`CR-Scope` 批准的替代（`SP0-B` 的真实 AWS 与 `SP0-D` 的桌面客户端未测属 `03` 明文允许的环境限制，分别转为 `M1 E1` 与 `M7/E7` 硬门禁；`SP0-C` 的 `/thumbnail` 越界与参数适配属 M6 实现约束，不改变 PRD §11.3–§11.4 声明矩阵）。因此 **`SP0 = Pass（带条件）`**。
- **`SP0C-A01`–`SP0C-A06` S03 确认**：全部确认为 M6 必落地适配基线；`A01` 不允许为适配 OHIF 默认配置而放宽未声明 `/thumbnail` 路由，长期支持须走 `CR-Interface`。
- **边界声明**：`SP0 = Pass` 不关闭 `M1 E1`、`M6`、`M7/E7` 的遗留硬门禁，不豁免 `SP0B-L01`、`SP0C-L01`–`L04`、`SP0D-L01`–`L04`；`SP0-B` 分项报告的环境限制自证边界仍保留，总门禁结论以本节汇总评审为准。

### 2.4 遗留条件与后续硬门禁清单

| 编号 | 内容 | 承接里程碑 | 关闭门禁 |
|---|---|---|---|
| `SP0C-A01` | OHIF `thumbnailRendering` 配置或显式 `404`；不得默认放宽 `/thumbnail` 路由；DCS/Capabilities 如实声明 | `M6` | `TC-DWEB-*` + `M6` 退出评审 |
| `SP0C-A02` | `fuzzymatching=false` 接受并声明；`true` 行为契约测试固定（不做跨租户模糊匹配） | `M6` | `TC-DWEB-*` |
| `SP0C-A03` | 8 位 DICOM 标签查询键白名单/键名形式与租户隔离契约测试 | `M6` | `TC-DWEB-*` |
| `SP0C-A04` | studies/series `includefield` 逗号列表解析与样例标签契约测试 | `M6` | `TC-DWEB-*` |
| `SP0C-A05` | 分页默认/最大 `limit` 策略声明与契约测试 | `M6` | `TC-DWEB-*` |
| `SP0C-A06` | `frames` 的 `multipart/related; type=application/octet-stream; transfer-syntax=*` 协商纳入契约与 DCS 声明 | `M6` | `TC-DWEB-*` |
| `SP0B-L01` | 真实 AWS S3 测试桶与 AWS KMS 未实测（无凭据），未以 MinIO 冒充 | `M1 E1` | `E1` 硬门禁实测 |
| `SP0C-L01`–`L04` | 首屏仅触发 4/18 声明矩阵，剩余 14 项未测；无 ViewerHost 后端/矩阵全覆盖宣称 | `M6` | `M6` 补测与退出评审 |
| `SP0D-L01` | RadiAnt/MicroDicom 在 Linux headless 未实测 `unverified`；限制模板保留 | `M7/E7` | `M7/E7` 补测 |
| `SP0A-L02`–`L06` | SC 夹具级验证边界、全链路与站点部署待落地（`SP0A-L01` 已由 `CVNA-M0-T10-S04` dcm4che 容器实测关闭，保留历史记录） | `M4`/`M6` | `M4` `TC-SC-*` 与 `G-SC-SITE` |

### 2.5 `SP0` 签署表（锚点：`#sp0-signoff`）

| 角色 | 姓名/代号 | 结论 | 日期（UTC） | 签署意见（摘要） |
|---|---|---|---|---|
| `R01` 技术负责人 / 总体架构师（主签） | `Hansen` | `Pass（带条件）` | `2026-12-31` | 四项子 Spike 结论齐备、`SP0-A` Pass；确认 `SP0C-A01`–`A06` 与全部遗留条件；`ADR-011`–`021` 全部 `Accepted` |
| `R08` 安全工程师 / 安全负责人 | `Hansen` | `Pass（带条件）` | `2026-12-31` | 红线未触碰；安全相关 ADR 约束接受；外部 R27 不代签 |
| `R22` 测试 / QA 负责人 | `Hansen` | `Pass（带条件）` | `2026-12-31` | 证据链、5/5 `TC-OPS-001`、合成样本、架构与负向控制可复核；未实测项不宣称通过 |
| `R20` 运维 / SRE 负责人 | `Hansen` | `Pass（带条件）` | `2026-12-31` | Compose 依赖服务与端口自检通过；`G-SC-SITE`/生产网络证书留待 M6/M9 |
| `R11` DICOM/SC 负责人 | `Hansen` | `Pass（带条件）` | `2026-12-31` | SP0-A 断言与反向 Role Selection 通过；M4 全链路待闭环 |
| `R04` 存储后端负责人 | `Hansen` | `Pass（带条件）` | `2026-12-31` | MinIO 实测通过；真实 AWS 桶/KMS 留待 `M1 E1` |
| `R15` DICOMweb/Viewer 负责人 | `Hansen` | `Pass（带条件）` | `2026-12-31` | 接受 `SP0C-A01`–`A06` 与剩余 14 项补测；S04 冻结基线与 capabilities 草案 |
| `R17` DICOM/SCP 负责人（Q/R） | `Hansen` | `Pass（带条件）` | `2026-12-31` | SP0-D TLS/Calling AE/User Identity 矩阵通过；RadiAnt/MicroDicom 留待 `M7/E7` |
| `R25` 产品经理（PO）/ 业务验收负责人 | `Hansen` | `Pass（带条件）` | `2026-12-31` | 本期不含跨院共享/默认越界路由；对外限制口径诚实 |

> **不代签声明**：上述内部角色均由个人开发者 `Hansen` 按角色帽权本人电子签署（无第二人独立复核）；外部角色 `R27`（Gateway 仓维护者代表）与 `R28`（院方代表）**未在本门禁代签**；`ADR-018` 外部消费确认留作 `T10S03-L01`。

### 2.6 `ADR-011`–`ADR-021` 裁决状态

- 11/11 项均已由 `Proposed` 裁决为 `Accepted`（采纳原 PRD 默认方案，无核心结论偏离；批量签署符合 [07 §3.1](../dev/07_风险登记与ADR关闭计划.md) 第 4 条，不另开 `CR-ADR`）。
- 逐项签署记录（独立决策记录路径与 SHA-256、证据链接、签署角色/姓名/日期/commit SHA、遗留条件）见 [07 §4.6](../dev/07_风险登记与ADR关闭计划.md)、`docs/decisions/ADR-011`–`ADR-021` 与 [t10-s03-sp0-adr-signoff.md](artifacts/m0/t10-s03-sp0-adr-signoff.md)；PRD §3 状态表已同步为 `Accepted`。
- 限制 `T10S03-L01`：`ADR-018` 外部消费侧确认栏须由外部 R27 本人填写，当前未代签；本仓内部必签角色已签署，不伪造外部确认。

---

## 3. X0 准出评审（已举行并签署：`Pass`）

<a id="x0-materials"></a>
<a id="x0-signoff"></a>
### 3.1 评审结论与状态

| 项 | 当前事实 |
|---|---|
| 材料提交 | `2026-12-31`，`CVNA-M0-T10-S04`（分支基于 `main` = `d0e85294066a850d3f5e671dd27fe0e075db73e5`；合入 `main` 后评审基态 = `5e9f2de322b0c2a47a5e4ffeae23b6bee9b554c2`） |
| 评审举行 | **`2026-12-31` 已实际举行并签署**（个人开发者模式，由 `Hansen` 按各角色帽权逐项自评，无第二人独立复核；外部角色不代签） |
| `gateConclusion` | **`Pass`**（`X0`；核对表 8 项与 `G1`–`G7` 全部勾选，5 个必签角色全部 `Pass`） |
| `commitSha` | `5e9f2de322b0c2a47a5e4ffeae23b6bee9b554c2`（评审基态；本 X0 评审/签署 PR 的合并提交见 git 历史） |
| `contractTag` | `null`（M0 无正式发布契约 tag，内部快照见下） |
| `contractSha256` | `7a255c8df3706285b9efeb68e474f53d1bc9afc8c3c065a876ca0b4b66c37a66`（`contracts/openapi/v1/SHA256SUMS`） |
| `M0` 阶段 | **`通过(Pass)`**（按 [05 §3.2](../dev/05_进度跟踪与变更控制.md)：`待准出评审` → `通过(Pass)`） |
| 门禁统计 | `X0` 结论 **`Pass`**；`GateDone(0)=1`；里程碑准出 **1/10**；全路线门禁节点（`E0`–`E9`、`X0`–`X9` 共 20 个）已 `Pass` **2 个（`E0`、`X0`）= 10%**；`M1` 仍为 `未启动`，待 `E1` 评审 |
| 任务进度 | `CVNA-M0-T01`–`CVNA-M0-T10` 10/10 主任务 `Done`；`M0` 子任务 38/38 `Done`（100%）；全量 38/366 = 10.38%；详见 [04](../dev/04_工作台账与任务分解.md)、[09](../dev/09_子任务进度表.md) |
| 证据包哈希 | `docs/verification/artifacts/m0/SHA256SUMS` 文件 SHA-256 = **`377490ee961c40d98afbfa16c604f4b5f0d4019c55180f9f018133fb6d86d184`**（签署时点快照；`sha256sum -c SHA256SUMS` 100% OK，复核命令见 [t10-s04-conformance-x0-evidence.md](artifacts/m0/t10-s04-conformance-x0-evidence.md) §7 与 X0 验证日志） |
| Manifest 状态 | 6 份批次 Manifest 位于 `docs/verification/artifacts/m0/manifest/`，索引 [m0-evidence-manifest.json](m0-evidence-manifest.json)；`X0` 批次 `evidence-manifest-x0.json` 的 `signOffRefs` 已更新为 `["docs/verification/m0-gate-review.md#x0-signoff"]` 并重算哈希、`SHA256SUMS` 与顶层索引 |
| 核对表说明 | §3.3 已由 `X0` 评审逐项核验并勾选（`[x]`）；每项“评审核验”记录均为 2026-12-31 实际评审结论，不再保留空白待签项（外部角色按设计不代签，见 §3.4/§3.5） |

### 3.2 `X0` 准出材料清单（按 [03 §4.1](../dev/03_里程碑产物验证与输出文档规范.md)）

| 类别 | 产物 | 路径 / 状态 |
|---|---|---|
| A 类 | 符合性基线 | [m0-conformance-baseline.md](m0-conformance-baseline.md)（`V1.0.0` `Final`；框架/镜像/NFR/环境指纹/依赖锁/契约骨架冻结） |
| A 类 | SP0 Spike 报告 | [m0-sp0-spike-report.md](m0-sp0-spike-report.md)（`V1.0.0`；`SP0 = Pass（带条件）`，§2–§8） |
| A 类 | M0 门禁评审单 | 本文件（`V1.3.0`；§1 `E0` 已签、§2 `SP0` 已签、§3 `X0` 已于 2026-12-31 评审并签署 `Pass`） |
| A 类 | DICOMweb 能力声明草案 | [dicomweb-capabilities-draft.json](../dcs/dicomweb-capabilities-draft.json)（`status="draft"`；仅含 `SP0-C` 证实项，见 X0-3） |
| B 类 | Evidence Manifest 索引 | [m0-evidence-manifest.json](m0-evidence-manifest.json) |
| B 类 | 批次 Evidence Manifest × 6 | `artifacts/m0/manifest/evidence-manifest-{sp0-a,sp0-b,sp0-c,sp0-d,sp0,x0}.json`（`EV-M0-001`–`EV-M0-006`；`X0` 已签署并更新 `signOffRefs`） |
| B 类 | 证据目录哈希清单 | [artifacts/m0/SHA256SUMS](artifacts/m0/SHA256SUMS)（覆盖 `docs/verification/artifacts/m0/` 下除自身外全部文件，含 0 字节负向断言文件与 X0 评审验证日志） |
| B 类 | 测试汇总 | [test-summary.json](artifacts/m0/test-summary.json) 与 [test-results/test-summary.json](artifacts/m0/test-results/test-summary.json)（字节一致；9 个 Must TC、26 子测试全通过） |
| B 类 | SP0 原始日志与摘要 | [artifacts/m0/sp0/](artifacts/m0/sp0/)（18 个原始日志/JSON/JSONL 副本、`dcm4che-container-record.md`、`sp0-evidence-index.md`） |
| B 类 | 契约骨架哈希快照 | [contracts/openapi/v1/SHA256SUMS](../../contracts/openapi/v1/SHA256SUMS)（`7a255c…`，内部快照，非正式发布 tag） |
| B 类 | S04 证据汇总 | [t10-s04-conformance-x0-evidence.md](artifacts/m0/t10-s04-conformance-x0-evidence.md)（材料清单、哈希摘要、抽查记录、覆盖率适用性、限制、复核命令） |
| B 类 | X0 评审验证日志 | [t10-x0-review-verification.log](artifacts/m0/test-results/t10-x0-review-verification.log)（X0 签署后状态、Manifest 与 `SHA256SUMS` 校验输出） |

---

### 3.3 `X0` 准出门禁核对表（`03 §4.1 ④` 原文 8 项，已于 2026-12-31 评审勾选）

- [x] **X0-1 前置 `E0` 条件全部满足**：角色已到位并在 [04 §4.2](../dev/04_工作台账与任务分解.md) 由本人填入姓名；基线文档 5+9 份版本一致；.NET 10 SDK / Docker / PG16 镜像 / DCMTK 3.6.6 / Gateway `v1.0.0` commit `ea0a6ac8a47b3270d0c4f4e7620ef21419dfd069` 已核实可用。
  - 评审核验（2026-12-31）：`E0 = Pass` 记录完整（§1，2026-12-29）；`R01`–`R26` 由 `Hansen` 登记并签署、`R27`/`R28` 外部角色按设计留白（§1.2 E0-02）；基线版本 `CVNA-ARCH-1.2.1` 在 PRD/MT/ING/SC/Roadmap/`01`–`09` 一致（E0-01）；`t10-s04-environment-probe.log` 实测 `.NET SDK 10.0.405`、`Docker 29.10.2`、`PostgreSQL 16.16`、`DCMTK 3.6.6-5ubuntu0.1~esm3`（`stgcmts` 不存在，如实记录）、Gateway 副本 `v1.0.0` commit 与 E0-04 一致。**评审结论：满足。**

- [x] **X0-2 10 项主台账任务 `CVNA-M0-T01`–`T10` 全部 `Done`**（其中 `CVNA-M0-T10` 的 `SP0` 汇总与 ADR 签署子项以 `SP0` 评审记录与 ADR 签署表为准）。
  - 评审核验（2026-12-31）：[04](../dev/04_工作台账与任务分解.md) 主任务 `T01`–`T10` 均为 `Done`（`10/100`，`10%`），[09](../dev/09_子任务进度表.md) `M0` 38/38 `Done`、全量 `38/366 = 10.38%`；`CVNA-M0-T10` 4/4 子任务 `Done`（`S01` Compose/`TC-OPS-001`、`S02` 生成器、`S03` SP0 汇总与 ADR、`S04` 基线/X0 材料），父任务全量 AND `2/2/2/2`、`100%`。`SP0` 汇总见 §2，ADR 签署见 §2.6 与 `docs/decisions/ADR-011`–`ADR-021`。**评审结论：满足。**

- [x] **X0-3 `SP0` 结论为 `Pass`**（`SP0-A` 标准 SC 核心能力实测通过；其余子 Spike 若有未决项必须已有批准替代方案与对应 `CR-ADR` 记录）；`docs/dcs/dicomweb-capabilities-draft.json` 通过 JSON 语法校验且仅包含经 `SP0-C` 证实拟支持的草案项。
  - 评审核验（2026-12-31）：§2.1 `SP0` 结论为 **`Pass（带条件）`**，`SP0-A = Go`（6/6 断言、18/18 反射）、`SP0-B = Go（带环境限制）`、`SP0-C = Go（带适配条件）`、`SP0-D = Go（带环境限制）`；条件均已登记为限制/后续硬门禁（`SP0B-L01`→`M1 E1`、`SP0C-A01`–`A06`→`M6`、`SP0D-L01`–`L04`→`M7/E7`），无改变默认架构决策的替代方案，故未触发 `CR-ADR`。**评审裁决：`Pass（带条件）` 属 `Pass` 结论并附已登记承接条件，条件作为后续里程碑硬门禁跟踪，不要求补 `CR-ADR`；接受 `SP0 = Pass（带条件）` 作为 X0-3 的 `SP0 = Pass` 依据。**
  - `dicomweb-capabilities-draft.json` 经 `python3 -m json.tool` 与 `jsonschema` 语法校验通过：`schemaVersion="1.0"`、`documentType="dicomweb-capabilities-draft"`、`status="draft"`、`baseUri="/dicomweb"`；`resources` 仅 4 项（`qido-studies`、`qido-study-series`、`wado-series-metadata`、`wado-frames`），每项 `evidenceRef` 指向 `sp0/sp0-c-request-matrix.json`；`coverage` 明示 `prdDeclaredMatrixItems=18`、`confirmedMatrixItems=4`、`remainingUnverifiedItems=14`；14 项未验证资源/模式未写入 `resources` 或标为已证实。**评审结论：满足。**

- [x] **X0-4 RLS 机制 `TC-MT-001`–`TC-MT-006` 100% 通过、跨租户 0 泄漏；Audit 只追加不可篡改验证通过；Compose 一键启动 100%**。
  - 评审核验（2026-12-31）：`test-summary.json` 中 `TC-MT-001` 2/2、`TC-MT-002` 2/2、`TC-MT-003` 2/2、`TC-MT-004` 2/2、`TC-MT-005` 3/3、`TC-MT-006` 2/2（全部 `Passed`，来源 `test-results/t06-s02-integration-regression.trx`，38 个方法全通过）；`TC-SEC-010` 4/4（同 TRX `AuditAppendOnlyTests`，只追加权限/触发器/RLS/哈希链验证）；`TC-OPS-001` 5/5（`test-results/t10-s01-compose-tc-ops-001.log`，`clean_start_volumes=5/5`、`hosts_healthy=5/5`、`migrate_job_exit0=5/5`、`rls_self_check=5/5`、`synthetic_seed_check=5/5`）。**评审结论：满足（0 跨租户泄漏、Audit 只追加、Compose 一键启动证据成立）。**

- [x] **X0-5 全部 210 个 `TC` 中本阶段关联用例 `Must` 100% 通过，无 `Must` Skip；无 P0/P1 缺陷；六条不可豁免红线零触碰**。
  - 评审核验（2026-12-31）：`M0` 关联 Must 用例 9 个（`TC-MT-001`–`006`、`TC-SEC-010`、`TC-OPS-001`、`TC-SEC-016`，均在 `02 §3.1` 权威集合且类型为 `Must`），`test-summary.json` `caseCount=9`、`executedCount=26`、`passedCount=26`、`failedCount=0`、`skippedCount=0`、`casesWithAllPassed=9`、无 Must Skip；[06 缺陷台账](../dev/06_缺陷管理与BUG修复流程.md) 真实软件缺陷 `P0=0/P1=0/P2=0`；红线逐条核验：①跨租户隔离由 `TC-MT-001`–`006` 与 RLS/拦截器测试覆盖、无越权证据；②无伪造 `UploadReceipt`/`SC Committed`/`ManifestFinalized`（M0 未实现业务承诺路径）；③测试夹具私钥仅本地隔离、无入库/无服务端明文密钥（`t06-s02-security-scan-gates.md` Gitleaks 负向阻止、架构测试 52/52）；④未导出任何疑似含 PHI 数据（M0 无导出功能，合成样本仅用于测试）；⑤无 LegalHold 物理删除路径（M0 无删除实现）；⑥未发现测试计数/证据伪造（全量日志可复算、SHA256SUMS 可复核）。**评审结论：满足（六条红线零触碰）。**

- [x] **X0-6 ADR-001~010 保持 `Accepted`；ADR-011~021 全部完成决策状态处置；ADR 签署记录姓名、日期、commit SHA 齐全，无空白待签项**。
  - 评审核验（2026-12-31）：`ADR-001`–`ADR-010` 保持 `Accepted`（`docs/decisions/` 与 [07](../dev/07_风险登记与ADR关闭计划.md) 记录）；`ADR-011`–`ADR-021` 11/11 均由 `Proposed` 裁决为 `Accepted`（采纳默认方案，无核心结论偏离，无需 `CR-ADR`），内部必签角色姓名 `Hansen`、日期 `2026-12-31`、commit SHA 与证据见 §2.6、[07 §4.6](../dev/07_风险登记与ADR关闭计划.md) 与 [t10-s03-sp0-adr-signoff.md](artifacts/m0/t10-s03-sp0-adr-signoff.md)。**评审裁决**：`ADR-018` 的外部消费侧确认栏按 ADR 原文由外部 `R27` 在 M3/M4 跨仓契约节点本人确认，不属于 `X0` 内部必签角色（个人开发者模式不代签外部主体），当前外部留白如实登记为 `T10S03-L01` 风险项并在 M3/M4 关闭；`X0` 必签范围内签署记录完整、无空白。**评审结论：满足（外部 `R27` 留白不阻塞 X0，不得代签）。**

- [x] **X0-7 通用底线 G3–G7 全部满足；Evidence Manifest 通过 `03 §3.2` 全字段校验，`signOffRefs` 指向本节下方签署记录**。
  - 评审核验（2026-12-31）：`G1`–`G7` 逐项展开见本节下方，全部勾选 `[x]`；Manifest 机械校验通过（字段、类型、正则、commit 对象存在、artifactPaths 存在/非空/SHA-256 一致、`pass+fail+skip == 去重 caseIds 长度`）；`evidence-manifest-x0.json` 的 `signOffRefs` 已指向 `docs/verification/m0-gate-review.md#x0-signoff`，哈希已重算。**评审裁决**：`G3` 覆盖率按 M0 实际代码范围适用性裁决为 `不适用（N/A）`——M0 无 `Domain/Application` 业务实现（`Application` 真实 `.cs` 为 0、`Domain` 仅 9 个原语/实体骨架），无覆盖率统计主体，本评审**不声明任何覆盖率数字**；覆盖率硬门槛（行 ≥80%、分支 ≥70%、核心状态机 ≥90%）自 `M1-T01-S03` 起在产生真实 `Domain/Application` 代码时强制生效并在 `X1` 起逐里程碑核验。**评审结论：满足（G3 按上述适用性裁决，G4–G7 均满足）。**

- [x] **X0-8 下一里程碑 `E1` 的外部依赖（真实 AWS S3 测试 Bucket × 2 与独立 IAM、KMS Key）已制定准备责任人与到位确认方式**（未就绪前 `E1` 不予放行，`M1` 业务编码不得提前合入主干）。
  - 评审核验（2026-12-31）：已在 §3.4 明确责任人与到位确认方式，满足“已制定”要求；当前真实 AWS 测试桶/IAM/KMS 尚未提供。**评审结论：满足（仅对“已制定责任人与到位确认方式”核验；`E1` 本身尚未评审，未就绪前仍不放行）。**

#### 通用底线 `G1`–`G7` 展开（按 [03 §3.3](../dev/03_里程碑产物验证与输出文档规范.md)，逐项复选框）

- [x] **G1 前置门禁**：上一里程碑/阶段门禁全部通过。**评审结论：满足**——`E0 = Pass`（§1，2026-12-29）、`SP0 = Pass（带条件）`（§2，2026-12-31，条件由后续硬门禁承接）、`X0 = Pass`（本节，2026-12-31）。
- [x] **G2 范围完整**：里程碑全部任务 `Done`、无未完成 Must。**评审结论：满足**——`M0` 主任务 10/10 `Done`、子任务 38/38 `Done`（04/09 双向一致）。
- [x] **G3 质量达标**：Must 100%、无 Must Skip；覆盖率 Domain/Application ≥80%、分支 ≥70%、核心状态机 ≥90%（`02 §17`）。**评审结论：满足（附 M0 适用性裁决）**——Must 9/9 通过、Skip 0（`test-summary.json`）；M0 无业务 `Domain/Application` 实现，覆盖率指标无适用主体，按上项裁决不产生数值覆盖率声明；自 `M1-T01-S03` 起强制执行覆盖率报告与门槛，不豁免任何后续里程碑指标。
- [x] **G4 缺陷清零**：`P0=0`、`P1=0`，六条红线零触碰。**评审结论：满足**——缺陷台账 `0/0/0`（06）；红线核验见 X0-5；`TC-SEC-016` 密钥/漏洞/CPM 负向预演全部阻断、`TC-SEC-010` 审计只追加验证通过。
- [x] **G5 产物与证据完整**：A/B 类产物齐全、`SHA256SUMS` 可复核、测试汇总与原始报告一致、QA 独立抽查 ≥20%。**评审结论：满足**——A/B 清单见 §3.2；`cd docs/verification/artifacts/m0 && sha256sum -c SHA256SUMS` 100% OK；6 份 Manifest 机械校验通过；抽查 `TC-MT-004`（TRX 2/2 `Passed`）与 `TC-OPS-001`（日志 5/5 `PASS`）共 `2/9=22.2%`，与 `test-summary.json` 一致（个人开发者按 QA 帽权自评，无第二人独立复核）。
- [x] **G6 证据真实无伪造**：真实工具/真实时间戳/真实 commit、无 Mock 冒充必测组件、无虚构互操作结果、无预填签署、未隐瞒首跑失败。**评审结论：满足**——全部时间戳为 UTC；commit 为真实对象（`git cat-file -t` 校验）；`dcm4che` digest 与 127 工具入口本机实测（无 `echoscu` 如实记录）；`DCMTK 3.6.6` 无 `stgcmts` 未伪称可用；`SP0-C` 未导出标准 HAR，以 JSONL+summary+render stats 作摘要并如实说明；`SP0-C` 首次发现 `/thumbnail` 越界已如实登记 `SP0C-A01` 而非掩盖；无外部角色代签；本次签署前核对表与签署表未预填。
- [x] **G7 真实签署**：门禁结论、签署人与日期真实，个人开发者模式按角色帽权自评并声明、无第二人独立复核替代条款。**评审结论：满足**——`E0`/`SP0`/`X0` 均由 `Hansen` 按角色帽权本人签署并声明个人开发者模式（无第二人独立复核）；`X0` 5 个必签角色全部 `Pass`、日期 `2026-12-31`；外部 `R27`/`R28` 不代签并按设计留待外部节点。

---

### 3.4 `E1` 外部依赖准备责任与到位确认方式（X0-8）

| 依赖项 | 准备责任人（按角色帽权） | 到位确认方式与证据要求 | 当前状态（X0 评审时点） |
|---|---|---|---|
| 真实 AWS S3 测试 Bucket × 2（主/备或测试隔离双桶） | `R20` 运维/SRE 负责人牵头申请与配置；`R04` 存储后端负责人复核桶策略/版本控制/生命周期；`R01` 技术负责人/CTO 批准账户与配额；执行登记 `Hansen` | `E1` 评审材料中提交：两个 Bucket 名称/Region/创建时间 UTC、`aws s3api head-bucket` 与 `get-bucket-versioning` 脱敏输出、桶策略与阻止公共访问配置、对象上传/下载/分片/Abort 实测日志（不含真实凭据）；写入 `docs/verification/artifacts/m1/manifest/` 与 `SHA256SUMS` | **未就绪**；当前仅 MinIO（`SP0B-L01` 保留），未以 MinIO 冒充 AWS；项目所有者 2026-12-31 指示因预算暂用 MinIO 模拟，须按 `05 §6` 提交 `CR-Gate` 批准后方可调整 E1，未批准前按基线执行 |
| 独立 IAM 主体/角色与最小权限策略 | `R08` 安全负责人审核最小权限与凭据注入方式；`R20` 创建与维护；`R04` 验证 S3 权限边界 | `E1` 材料提交 IAM Role/Policy ARN、权限边界与条件键（`aws:PrincipalTag`/租户前缀隔离等）脱敏说明、`aws sts get-caller-identity` 输出、确认**无长期 Access Key 入库/入日志**（使用角色/临时凭据或环境注入）、`TC-SEC-*` 密钥扫描负向证明 | **未就绪**；未虚构 ARN/凭据；项目所有者指示以等价本地 IAM 镜像替代，须经 `CR-Gate` 批准 |
| AWS KMS Key（BYOS SSE-KMS） | `R08` 安全负责人审核 Key Policy 与授权边界；`R20` 申请/配置；`R04` 验证加解密与条件键 | `E1` 材料提交 KMS Key ID/ARN（脱敏）、Key Policy 与 `kms:EncryptionContext` 条件、`kms describe-key`/加密解密/版本固定读取实测输出、跨对象 AAD 篡改拒绝记录；密钥不落盘、不进仓库 | **未就绪**；`SP0-B` 仅本地 KMS 信封与 MinIO SSE-KMS 实测通过；项目所有者指示以等价本地 KMS 镜像替代，须经 `CR-Gate` 批准 |
| 外部协同确认 | `R27`（Gateway 维护者代表）负责 Gateway 侧凭据/配置边界确认（如涉及）；`R28`（院方代表）不参与 `M1` 开发，仅在后续站点门禁签署 | 需外部本人书面/记录确认；本仓不代签；若 `E1` 前未完成，登记为 `E1` 遗留项但不伪造已确认 | **未确认**（`E0-R04`/`T10S03-L01` 保留） |

> **放行规则**：以上任一未到位且未获得正式 `CR-Gate` 调整时，`E1` 不予放行，`M1` 业务编码不得合入 `main`；不得以口头、Mock 或替代云服务冒充真实 AWS 依赖。2026-12-31 项目所有者指示的本地替代方案须先形成正式 `CR-Gate` 并经 CCB 角色帽权签署；批准后仅可用于开发/测试期 `E1`，证据中必须明确标注为 MinIO/本地等价环境而非真实 AWS，真实 AWS 验证作为上线前遗留条件保留。

---

### 3.5 已知边界与评审处置（截至 2026-12-31）

| 编号 | 事项 | 当前事实 | 影响与后续 / X0 评审处置 |
|---|---|---|---|
| `T10S04-L01` | M0 无正式覆盖率报告 | `M0` 无业务 `Domain/Application` 实现；覆盖率探针为空模块集（`t10-s04-coverage-tool-probe.log`）；未改锁文件 | **X0 评审裁决**：M0 覆盖率指标适用性为 N/A，不声明数值；覆盖率硬门槛自 `M1-T01-S03` 起强制执行（`X1` 起逐门禁核验） |
| `T10S04-L02` | `X0` 评审 | 已于 2026-12-31 实际评审并签署 `Pass`；`signOffRefs` 已更新 | 已闭环（`M0 = 通过(Pass)`，`GateDone(0)=1`） |
| `T10S04-L03` | 外部角色留白 | `R27`/`R28` 未登记真实姓名、未代签；`ADR-018` 外部确认 `T10S03-L01` 留白 | **X0 评审处置**：外部确认按 ADR-018 原文留待 M3/M4；不阻塞 X0、不代签，作为已知风险保留 |
| `T10S04-L04` | `E1` 外部依赖未就绪 | 真实 AWS S3 双桶、独立 IAM、KMS Key 未提供（见 §3.4） | `E1` 尚未评审；项目所有者指示以 MinIO/本地等价镜像替代，须经 `CR-Gate` 批准且不冒充真实 AWS；未满足前 `M1` 业务编码不得合入主干 |
| `T10S04-L05` | `SP0` 为 `Pass（带条件）` | §2.1 结论带条件，条件项由 `SP0B-L01`/`SP0C-A01`–`A06`/`SP0D-L01`–`L04` 承接 | **X0 评审裁决**：接受为 X0-3 的 `Pass` 结论依据，条件继续由后续硬门禁跟踪 |
| `T10S04-L06` | 0 字节负向断言文件 | `test-results/t09-s02-browser-failed-requests.jsonl` 为 0 条失败请求的合法负向产物 | 已由 `SHA256SUMS` 覆盖，未进入 Manifest `artifactPaths`，在 S04 证据文档说明 |
| `T10S04-L07` | 无正式契约包 tag | `contractTag=null`；契约骨架为内部快照 `contracts/openapi/v1/SHA256SUMS`（`7a255c…`） | 正式 `contracts/v1.0.0` tag 按 M3/M4 节点发布，不在 M0 伪造 tag |
| `T10S04-L08` | 本地构建镜像无远端 digest | `cloudvna-hosts:local` 记本地镜像 ID 与固定基础镜像 digest | 已在基线 §2 与 Manifest `notes` 说明，不冒充 registry digest |

---

### 3.6 `X0` 签署记录（锚点：`#x0-signoff`；已签署）

> **个人开发者模式声明**：本项目为个人开发者模式（一人多岗，代号 `Hansen`），以下 `X0` 签署由本人按各角色帽权逐项自评并分别确认，**无第二人独立复核**；替代性验证为 CI 门禁、证据哈希复核与逐项评审核验。外部角色（`R27`、`R28`）不得代签、亦未在本表代签。**评审结论：`gateConclusion: Pass`；评审日期 `2026-12-31`；评审基态 commit `5e9f2de322b0c2a47a5e4ffeae23b6bee9b554c2`；`contractTag: null`；`contractSha256: 7a255c8df3706285b9efeb68e474f53d1bc9afc8c3c065a876ca0b4b66c37a66`。**

| 签署角色 | 签署要求 | 姓名（本人填写） | 结论（勾选） | 签署日期（UTC） | 证据包 `SHA256SUMS` SHA-256 确认 | 意见 |
|---|---|---|---|---|---|---|
| 架构负责人 | 主签 | `Hansen` | `[x] Pass` `[ ] Rework` `[ ] Blocked` | `2026-12-31` | `377490ee961c40d98afbfa16c604f4b5f0d4019c55180f9f018133fb6d86d184` | 8 项核对表与 G1–G7 全部核验满足；G3 按 M0 无业务代码作适用性裁决、覆盖率门槛自 M1-T01-S03 强制；无第二人独立复核 |
| 产品负责人 | 必签 | `Hansen` | `[x] Pass` `[ ] Rework` `[ ] Blocked` | `2026-12-31` | `377490ee961c40d98afbfa16c604f4b5f0d4019c55180f9f018133fb6d86d184` | M0 范围与交付证据一致；已知限制与外部留白如实披露，不影响 M0 通过；同意按 CR-Gate 评估 E1 本地替代 |
| QA 负责人 | 必签 | `Hansen` | `[x] Pass` `[ ] Rework` `[ ] Blocked` | `2026-12-31` | `377490ee961c40d98afbfa16c604f4b5f0d4019c55180f9f018133fb6d86d184` | Must 9/9、子测试 26/26、0 失败/0 跳过；缺陷 0/0/0；抽查 2/9=22.2% 与原始报告一致；个人开发者自评声明无第二人复核 |
| 安全负责人 | 必签（隔离/密钥红线一票否决） | `Hansen` | `[x] Pass` `[ ] Rework` `[ ] Blocked` | `2026-12-31` | `377490ee961c40d98afbfa16c604f4b5f0d4019c55180f9f018133fb6d86d184` | 六条红线零触碰；跨租户 0 泄漏；无明文凭据入库；外部 R27 不代签；E1 替代方案须保留隔离与加密红线并走 CR-Gate |
| 技术负责人/CTO | 必签 | `Hansen` | `[x] Pass` `[ ] Rework` `[ ] Blocked` | `2026-12-31` | `377490ee961c40d98afbfa16c604f4b5f0d4019c55180f9f018133fb6d86d184` | M0 通过，允许进入 E1 准备/评审；E1 未通过前不合并 M1 业务代码；真实 AWS 依赖按 CR-Gate 处置并保留上线前遗留跟踪 |

> **签署与更新要求（已执行）**：`evidence-manifest-x0.json` 的 `signOffRefs` 已更新为 `["docs/verification/m0-gate-review.md#x0-signoff"]`，`m0-evidence-manifest.json` 与 `artifacts/m0/SHA256SUMS` 已按签署后的 X0 批次 Manifest 与新增验证日志重算；`05 §3.4` 已登记 `X0` 结论与 `GateDone(0)=1`。按 [05 §3.2](../dev/05_进度跟踪与变更控制.md)，`X0 = Pass` 后本评审单及签署时点的 `m0-evidence-manifest.json` 进入只读冻结；后续发现漏判按 [05 §3.2](../dev/05_进度跟踪与变更控制.md) 第 2 条处置，不原地改写本记录。

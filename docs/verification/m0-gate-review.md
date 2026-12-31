# CloudVNA M0 门禁评审单（E0 / SP0 / X0）

- **架构基线：** `CVNA-ARCH-1.2.1`
- **评审单版本：** `V1.0.0`
- **生成日期：** `2026-12-29`
- **文件范围：** `M0` 三个阶段门禁：`E0`（准入评审，本文件 §1 已实际评审并签署）、`SP0`（技术 Spike 子门禁，未举行）、`X0`（准出评审，未举行）
- **评审模式：** 个人开发者模式（一人多岗），执行依据见 [04 §4.2](../dev/04_工作台账与任务分解.md#L155-L190)
- **基线 commit（评审时）：** `c3a22c0177a2f67fec90784df65a1612446583d1`

> **事实诚实声明**：本文件 `§1 E0` 为 2026-12-29 实际完成的准入评审记录，核对项均附可复核的命令/文件证据；`§2 SP0` 与 `§3 X0` **尚未举行、尚未评审**，本文件不预填其结论或签署。所有签署均为个人开发者（代号 `Hansen`）按各角色帽权分别确认，无第二人独立复核；外部角色（Gateway 维护者代表、院方代表）不在本评审单代签。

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
| E0-05 | ADR-011~021 评审材料就绪 | ✅ `Pass` | [07 §4.3](../dev/07_风险登记与ADR关闭计划.md#L172-L240)：11 张评审卡齐备（`ADR-011`–`ADR-021`），每张均含八件套全部条目（当前 `status`、默认方案、备选方案、必须评审回答的核心问题、Owner 角色、验证/支撑任务与关联 Spike、`X0` 前最小证据要求、关闭判据与签署要求），当前状态保持 `Proposed`，待 `X0` 前按 [07 §4.1](../dev/07_风险登记与ADR关闭计划.md) 处置为 `Accepted` |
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
| E0-R07 | `SP0` 尚未执行 | `SP0-A` 已完成（`CVNA-M0-T07-S01`、`S02`、`S03`、`S04` `Done`，4/4，隔离工程/依赖锁/TLS 夹具、正向 Association/Role Selection/N-ACTION、反向新关联 Role Selection `(0,1)`/N-EVENT-REPORT/TLS 证书指纹证据已归档，[m0-sp0-spike-report.md](m0-sp0-spike-report.md) 已记录 6/6 断言与 `SP0-A = Go`）；`SP0-B` 已完成（`CVNA-M0-T08-S01`、`S02`、`S03`、`S04` `Done`，4/4；MinIO 真实连通/AWS 夹具与 100 MiB/1 GiB 流式 Multipart、Digest 解析、SHA-256 一致率 1/1、Abort 清理、RSS 增量 38.54/42.11 MiB 已验证；`S03` 本地 KMS 信封 AAD 篡改/跨对象搬运失败率 100%、条件写 412 防覆盖、版本固定读取与 MinIO SSE-KMS 往返已验证；`S04` 双后端差异适配 7 维与 [m0-sp0-spike-report.md](m0-sp0-spike-report.md) §6 报告归档、`SP0-B = Go（带环境限制）`；真实 AWS 桶/KMS 按 `03` 留待 `M1 E1`）；`SP0-C` 已完成（`CVNA-M0-T09-S01`、`S02`、`S04` `Done`，4/4，`SP0-C = Go（带适配条件）`：`@ohif/app@3.14.0` 版本/tarball SHA-256 二次下载复现锁定、隔离静态服务与最小 DICOMweb mock 仅位于 `spikes/sp0-c-ohif`、HTTP 边界 30/30、隔离 9/9、架构 52/52；`S02` 真实 Chrome 加载合成 CT/MR 首屏渲染非空像素与窗宽窗位交互、抓取 `16` 条请求对照 PRD §11.3–11.4 矩阵、`5` 组矩阵内模式全 `200`、发现 `/thumbnail` 越界并生成 `SP0C-A01`–`A06` 适配清单、`43/43` 检查；`S04` 汇总完成并写入报告 §7，`14` 项声明未触发与 `SP0C-L01`–`L04` 留待 M6），`SP0-D` 已完成（`CVNA-M0-T09-S03`、`S04` `Done`，4/4，`SP0-D = Go（带环境限制）`：fo-dicom 5.2.6 真实 TLS 1.3 双向证书校验下 `C-ECHO`/`C-FIND`/`C-GET`、客户端证书 SHA-256 指纹 + Calling AE 绑定正负向、5 类 User Identity 实测矩阵、SC `:11113` 与 Q/R `:11112` 并行、DCMTK 3.6.6 TLS 交叉验证、`75/75` 检查、隔离 `11/11`、架构 `52/52`；RadiAnt/MicroDicom 因环境不可用未实测并给出 ADR-021 已知限制/受限专网 CR-Gate 模板；`S04` 汇总完成并写入报告 §8，含 M7 身份模式矩阵 `M7-ID-01`–`M7-ID-07` 与 `SP0D-L01`–`L04`），`SP0` 总门禁尚未举行，`X0` 未评审 | 按 `08` 顺序在 E0 后执行 `M0-T10` 等后续任务（当前 `M0-T10-S01`、`S02` 已完成，`S03`–`S04` 待继续）；`SP0=Pass` 与 `X0=Pass` 前禁止业务功能编码与 `M1` 代码进入 `main` |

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

## 2. SP0 技术 Spike 门禁（尚未举行）

- **状态**：`未启动`（未举行）；`SP0-A` 的 4 个子任务 `S01`–`S04` 已完成（4/4），分项报告已写入 [m0-sp0-spike-report.md](m0-sp0-spike-report.md) 并记录 `SP0-A = Go`（6/6 PDU 断言通过、`SP0A-L01`–`L06` 未决项）；`SP0-B` 已完成（`CVNA-M0-T08-S01`、`S02`、`S03`、`S04` `Done`，4/4；分项报告写入 [m0-sp0-spike-report.md](m0-sp0-spike-report.md) §6 并记录 `SP0-B = Go（带环境限制）`；真实 AWS 桶/KMS 按 `03` 留待 `M1 E1`）；`SP0-C` 已完成（`CVNA-M0-T09-S01`、`S02`、`S04` `Done`，4/4；`SP0-C = Go（带适配条件）`，版本锁定/隔离静态服务/最小 mock、OHIF 首屏渲染/请求矩阵与 `SP0C-A01`–`A06`、`SP0C-L01`–`L04` 证据已归档并写入报告 §7），`SP0-D` 已完成（`CVNA-M0-T09-S03`、`S04` `Done`，4/4；`SP0-D = Go（带环境限制）`，Q/R over DICOM TLS、证书指纹+Calling AE 绑定、5 类 User Identity 实测矩阵、端口并行与 DCMTK 交叉验证证据已归档并写入报告 §8；RadiAnt/MicroDicom 因环境不可用未实测 `unverified` 并给出 ADR-021 已知限制/受限专网 CR-Gate 模板，留待 `M7/E7`），**`SP0` 总门禁尚未举行，本文件不预填 SP0 结论与签署**。
- **计划输出**：`docs/verification/m0-sp0-spike-report.md`（含四个子 Spike 分项结论与未决风险；当前 `SP0-A`–`SP0-D` 四个分项均已建立并写入报告 `V0.3.0`：`SP0-A = Go`、`SP0-B = Go（带环境限制）`、`SP0-C = Go（带适配条件）`、`SP0-D = Go（带环境限制）`；`SP0` 总门禁结论与签署仍待 `CVNA-M0-T10-S03` 举行后填写，本文件不预填），以及 `docs/verification/artifacts/m0/sp0/` 下的原始日志/实测命令记录。
- **判定规则**：按 [03 §4.1](../dev/03_里程碑产物验证与输出文档规范.md#L162-L168) 执行；`SP0-A` 必须 `Pass`，其余子项若有未决项须有批准的替代方案。

---

## 3. X0 准出评审（尚未举行）

- **状态**：`未启动`；`M0` 的 10 项主任务中 `CVNA-M0-T01`、`CVNA-M0-T02`、`CVNA-M0-T03`、`CVNA-M0-T04`、`CVNA-M0-T05`、`CVNA-M0-T06`、`CVNA-M0-T07`、`CVNA-M0-T08`、`CVNA-M0-T09` 已完成（`S01`–`S04` 全部完成，各 4/4；`CVNA-M0-T09` 按 §3.4 双 Spike 全量 AND 父任务 C1–C4 = `1/1/1/1`/`100%`）、`CVNA-M0-T10` 进行中（`S01` Compose 一键开发环境与依赖服务自检已完成，`TC-OPS-001` 5/5 PASS；`S02` 合成 DICOM 数据生成器已完成，7 个样本 `dcmdump` 解析通过、固定种子哈希复现；`S03`–`S04` 未开始，父任务全量 AND 仍 `0/0/0/0`）；`SP0-A` 分项报告已建立（`Go`），`SP0-B` 分项报告已建立（`Go（带环境限制）`，AWS 真实桶/KMS 留待 `M1 E1`），`SP0-C` 已完成（`Go（带适配条件）`，`S01`–`S04` 完成）、`SP0-D` 已完成（`Go（带环境限制）`，`S03`–`S04` 完成，桌面客户端未实测 `unverified` 且替代模板已给、留待 `M7/E7`），`SP0` 总门禁未举行，**本文件不预填 X0 结论与签署**。
- **计划输出**：届时补齐 [03 §4.1 ④](../dev/03_里程碑产物验证与输出文档规范.md#L187-L208) `X0` 准出核对表与签署表；`docs/dcs/dicomweb-capabilities-draft.json`、`m0-evidence-manifest.json`、`docs/verification/artifacts/m0/SHA256SUMS` 按 `03` 规范生成。

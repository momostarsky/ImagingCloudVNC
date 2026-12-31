# ImagingFlow Cloud VNA 总体技术架构与产品需求规格说明书（PRD）

- **文档标识：** CVNA-ARCH（基线号 `CVNA-ARCH-1.2.1`）
- **内部版本：** V1.2.1（文件名保留 V1.2.0 以维持既有引用稳定，版本以文内标识为准）
- **修订日期：** 2026-12-29
- **本轮审核修订：** 2026-12-29 产品定位审核修订（明确非诊断用途定位；`E0` 签署前基线评审修订，定位裁定见 docs/README §1.1）
- **状态：** Architecture Baseline（`E0` 已于 2026-12-29 通过、`X0` 已于 2026-12-31 通过；`M0` 阶段 `通过(Pass)`；`E1` 已于 2026-12-31 按 `CR-Gate-2026-0001` 以本地等价环境通过（`M1` 执行中，`X1` 未启动，真实 AWS 补证 `R-022` Open）（`SP0 = Pass（带条件）`，`X0 = Pass`，`GateDone(0)=1`）：工程配置基线已建立（`CVNA-M0-T01` 已完成），5 Host 骨架、14 模块×4 层空骨架（56 个项目）、架构依赖测试与项目依赖图（61 节点/111 边、无环）已建立（`CVNA-M0-T02` 已完成），`CloudVnaDbContext` 与租户实体基线模型、PG 迁移链/RLS 策略及事务级 `SET LOCAL` 上下文原语、RLS 原语自检/会话级设置拦截与 `TC-MT-001`–`TC-MT-006` 自动化原语测试（10/10 通过）、迁移重复/回滚/空上下文启动回归（2/2，全量 12/12 通过）已建立（`CVNA-M0-T03` 已完成），分型租户上下文接口与 fail-closed 契约已评审通过、上下文访问器与 HTTP/Worker/Platform 解析器及 DbContext 租户查询过滤/事务与 SaveChanges 拦截器已实现、`TC-MT-003`–`TC-MT-005` 原语级拦截器测试与真实 PostgreSQL 全量回归 23/23 已通过（`CVNA-M0-T04` 已完成），`events` schema Outbox/Inbox 表、租约状态字段迁移与同事务写入原语及业务+事件原子提交/回滚样本通过（`CVNA-M0-T05-S01`，全量回归 26/26），Outbox 轮询/租约分发、Inbox 幂等消费与持久化作业租户上下文恢复原语及重复投递零副作用/崩溃恢复不丢消息样本通过（`CVNA-M0-T05-S02`，全量回归 30/30、架构 48/48），`audit.audit_log` 只追加表、DB 禁改触发器/权限/RLS、哈希链写入与完整性校验原语及 `TC-SEC-010` 原语断言通过（`CVNA-M0-T05-S03`，全量回归 34/34、架构 48/48），`TC-MT-017` 跨租户/空信封拒绝+DLQ+安全告警+零误写、并发认领恰好一次、业务中途崩溃回滚重投与 Audit 并发哈希链测试通过（`CVNA-M0-T05-S04`，全量回归 38/38、架构 48/48），GitHub Actions 基础 CI 流水线（PR 触发、锁定还原、Release 构建 0 Warning/0 Error、格式门禁、3 条纯领域单元测试、架构 48/48、负向控制失败退出码 1）已建立（`CVNA-M0-T06-S01`），GitHub Actions 安全扫描与依赖门禁（Gitleaks 密钥扫描、Semgrep + Roslyn 安全分析、NuGet High/Critical 漏洞阻断、CPM 锁定绕过阻断与带到期校验的例外流程，TC-SEC-016 密钥/高危依赖/CPM 负向预演通过）已建立（`CVNA-M0-T06-S02`，分支保护转 `S04`，已完成），SBOM 与契约校验门禁已建立（`CVNA-M0-T06-S03`，CycloneDX 1.6 / SPDX 2.2 组件 47/47 与 `packages.lock.json` 一致；OpenAPI 3.1.0 / JSON Schema Draft 2020-12 契约门禁空目录 PASS、有效/无效夹具 0/1，不预建未来契约实体），`CVNA-M0-T06-S04` 分支保护、PR 模板与基线证据已完成（PR 模板 8 项必填字段/CODEOWNERS/分支保护策略 9 个必需检查；本地正向 PASS/负向 5 findings/dry-run 通过；推送 `f47eb95` 后 3 工作流/9 检查全 `success`；`--apply` 致 `main` `protected=true`、`enforcement_level=everyone`、`enforce_admins=true`，闭环 PR `#1` 经保护分支合入），`CVNA-M0-T07-S01` SP0-A 隔离 PoC 工程/依赖锁/DICOM TLS 夹具已完成（fo-dicom 5.2.6 + 12 传递依赖锁文件、隔离正/负向控制、TLS 1.3 双向握手与私钥不入库校验通过，架构测试 50/50 通过），`CVNA-M0-T07-S02` SP0-A 正向 Association/Role Selection/N-ACTION 线级 PoC 已完成（SCP 监听与 Presentation Context Explicit/Implicit VR LE 接受、Role Selection RQ/AC `(1,0)` 线级断言、缺失/反置角色拒绝、Extended Negotiation 记录/忽略且 AC 零回显、N-ACTION 解析与 `0x8130` RSP 无 dataset/无 `0003/1001/1008`，8 场景与 1 项负向控制全通过），`CVNA-M0-T07-S03` SP0-A 反向新关联 Role Selection `(0,1)` 与 N-EVENT-REPORT 线级 PoC 已完成（反向 RQ/AC Role `(0,1)`、N-EVENT-REPORT `0x0100`/EventType 1/2 与 `0x8100` `0x0000`、AC `(0,0)`/`(1,0)` 时 0 帧 N-EVENT-REPORT 且干净释放、TLS 证书指纹匹配与失配拒连，5 场景与 1 项负向控制全通过），`CVNA-M0-T07-S04` SP0-A 结论与报告已完成（写入 [m0-sp0-spike-report.md](verification/m0-sp0-spike-report.md)：六组 PDU 断言 `6/6 PASS`、反射核对 `18/18 PASS`、`SP0-A = Go` 与回退路径/未决项；`SP0` 总门禁当时尚未举行，已于 2026-12-31 S03 关闭为 `Pass（带条件）`），`CVNA-M0-T08-S01` SP0-B 隔离工程与双后端夹具已完成（`spikes/sp0-b-s3` 隔离、`AWSSDK.S3` 4.1.100.2 + lock 锁定、无密钥入库、真实 MinIO 容器连通与 AWS S3 夹具环境变量注入；AWS 真实桶连通按 `03` 口径留待 `M1 E1`，架构 51/51 通过）、SP0-B 流式 Multipart 与 Digest/SHA-256 验证（`CVNA-M0-T08-S02`，100 MiB 13 分片、Digest 解析 8/8、SHA-256 一致率 1/1、Abort 双场景零残留、RSS 增量 38.54 MiB < 256 MiB）、SP0-B 信封加密 AAD/条件写/版本固定读取（`CVNA-M0-T08-S03`，AAD 篡改/跨对象搬运 5/5 拒绝、`If-None-Match` 条件写 412 防覆盖、`objectVersionId` 固定读取 2 版本、MinIO SSE-KMS 往返）、SP0-B 双后端差异与 Go/No-Go 报告（`CVNA-M0-T08-S04`，真实 MinIO 1 GiB 流式 128 分片 RSS 增量 42.11 MiB < 256 MiB、差异适配 7 维写入 [m0-sp0-spike-report.md](verification/m0-sp0-spike-report.md) §6、汇总校验 4/4 PASS、`SP0-B = Go（带环境限制）`；真实 AWS 桶/KMS 按 `SP0B-L01` 留待 `M1 E1`）、`CVNA-M0-T09-S01` SP0-C OHIF 版本锁定与隔离静态服务/最小 DICOMweb mock 已完成（`@ohif/app@3.14.0` 官方预构建 dist 292 文件、tarball SHA-256 `4e68a6d1…` 二次下载与 dist 树摘要复现一致、静态服务与最小 mock 仅位于 `spikes/sp0-c-ohif`、HTTP 边界 30/30、隔离 9/9、架构 52/52）、`CVNA-M0-T09-S02` SP0-C OHIF 数据源兼容与请求矩阵验证已完成（真实 Chrome 加载合成 CT/MR 首屏渲染非空像素、窗宽窗位拖拽改变像素且 0 网络请求、抓取 `16` 条请求并与 PRD §11.3–11.4 声明矩阵比对、`5` 组矩阵内模式全 `200`、发现 `/thumbnail` 越界并生成 `SP0C-A01`–`A06` 适配清单、`43/43` 检查、隔离 9/9、架构 52/52，`SP0-C` 结论 `Go（带适配条件）` 见 `S04`）、`CVNA-M0-T09-S03` SP0-D Q/R over DICOM TLS 与 User Identity 兼容性 Spike 已完成（fo-dicom 5.2.6 真实 TLS 1.3 双向证书校验下 `C-ECHO`/`C-FIND`/`C-GET`（2 个 C-STORE 子操作 `Success`）、客户端证书 SHA-256 指纹 + Calling AE 绑定正负向、5 类 User Identity 实测矩阵、SC `:11113` 与 Q/R `:11112` 并行、DCMTK 3.6.6 TLS 交叉验证并如实记录其 `getscu` 无 TLS 选项、`75/75` 检查、隔离 `11/11`、架构 `52/52`；RadiAnt/MicroDicom 因 Linux 环境不可用未实测，矩阵如实标 `unverified` 并给出 ADR-021 已知限制/受限专网 CR-Gate/安全负责人书面批准模板，`SP0-D` 结论 `Go（带环境限制）` 见 `S04`）、`CVNA-M0-T09-S04` SP0-C/SP0-D 结论与报告已完成（汇总版本锁定、兼容结论、Go/No-Go、失败/限制项 `SP0C-L01`–`L04`/`SP0D-L01`–`L04`、`SP0C-A01`–`A06` 与 M7 身份模式矩阵 `M7-ID-01`–`M7-ID-07` 写入 [m0-sp0-spike-report.md](verification/m0-sp0-spike-report.md) §7–§8（报告 `V0.3.0`），ADR-020/021 卡片实证回写保持 `Proposed`，汇总校验、隔离 `9/11`、架构 `52/52` 通过、生产 `src/` 0 行变更；`SP0 = Pass（带条件）`（2026-12-31 S03）、`X0 = Pass`（2026-12-31，GateDone(0)=1））、`CVNA-M0-T10-S01` Compose 一键开发环境与依赖服务自检已完成（`deploy/compose/` 与 `scripts/dev-up.sh`，`TC-OPS-001` 5 次干净卷冷启动 5/5 PASS，5 Host + PG16 + MinIO 共 7/7 `healthy`，迁移 Job exit 0，`RlsReadinessCheck` 与合成种子 fail-closed 校验通过，证据见 [t10-s01-compose-dev-env.md](verification/artifacts/m0/t10-s01-compose-dev-env.md)）、`CVNA-M0-T10-S02` 合成 DICOM 数据生成器已完成（`tests/tools/CloudVNA.TestDataGenerator`，覆盖私有/嵌套私有 Tag、多帧 CT/MR、已知哈希与 Burned-in YES/NO/缺失样本，7 个样本 `dcmdump` 解析通过、三次固定种子生成字节零差异，证据见 [t10-s02-synthetic-dicom-generator.md](verification/artifacts/m0/t10-s02-synthetic-dicom-generator.md)）、`CVNA-M0-T10-S03` SP0 汇总与 ADR 签署已完成（`SP0 = Pass（带条件）`，ADR-011~021 全部 `Accepted`，11 份独立决策记录见 `docs/decisions/`，PRD §3 与 `07 §4.6` 同步，证据见 [t10-s03-sp0-adr-signoff.md](verification/artifacts/m0/t10-s03-sp0-adr-signoff.md)）、`CVNA-M0-T10-S04` 符合性基线与 X0 准出材料已完成（`m0-conformance-baseline.md`、契约骨架 `contracts/openapi/v1/SHA256SUMS`、6 份 Evidence Manifest、`SHA256SUMS`、X0 核对表与材料自检；`M0` 阶段 `待准出评审` 后于 2026-12-31 举行 X0 评审并签署 `Pass`，`M0` 转为 `通过(Pass)`，证据见 [t10-s04-conformance-x0-evidence.md](verification/artifacts/m0/t10-s04-conformance-x0-evidence.md) 与 [m0-gate-review.md#x0-signoff](verification/m0-gate-review.md#x0-signoff)），尚无业务功能源码）
- **配套产品：** ImagingFlow Gateway（独立产品；V1.0.0 tag 解引用提交 `ea0a6ac8a47b3270d0c4f4e7620ef21419dfd069`，`main` 核验提交 `e7eac040111ebb3933dc2cffd6e6c95e71c1922b`）
- **技术基线：** C# / .NET 10、ASP.NET Core（Web API + Razor Pages 管理门户）、PostgreSQL 16、EF Core 10、fo-dicom（版本在 M0 SP0 锁定，互操作基线对齐 Gateway 的 5.2.6）、S3 兼容 BYOS、OHIF
- **标准基线：** DICOM PS3.4（Storage Commitment Push Model）、PS3.8（DIMSE / TLS / Role Selection / User Identity）、PS3.15（安全与去标识）、PS3.18 `2026e`（DICOMweb）

> 本基线废止 V1.2.0 及此前各文档中“补充附录优先于正文”的做法。全部有效规则已收敛进正文；与外部《ImagingFlow Gateway V1.1.0 升级开发指南》的未对齐项在 [README](README.md) 与 [docs/dev/07](dev/07_风险登记与ADR关闭计划.md) 显式跟踪，不改写外部产品指南。

---

## 1. 文档治理、优先级与真实状态

### 1.1 规范优先级

发生冲突时按以下顺序裁决，低层文档不得推翻高层约束：

1. 外部强制标准与适用法律法规（DICOM PS3.x、数据保护法规）。
2. 已批准（Accepted）且未被后续 ADR 显式取代的架构决策记录（ADR）。
3. 本 PRD（架构与产品需求基线）。
4. [开发路线图 V1.3.1](CloudVNA_Development_Roadmap_V1.3.0.md)（唯一里程碑顺序与门禁）。
5. 三份专项设计（[多租户](CloudVNA_MultiTenant_Implementation_Plan_V1.2.0.md)、[入库](CloudVNA_DICOM_Ingestion_Implementation_Plan_V1.2.0.md)、[Storage Commitment](CloudVNA_Storage_Commitment_Design_V1.2.0.md)）。
6. [docs/README](README.md) 与 `docs/dev/` 下的过程治理文档（开发、测试、门禁产物、台账、进度、缺陷、风险、模板）。

实时执行状态只以 [04 工作台账](dev/04_工作台账与任务分解.md) 与可核验证据为准，文档自述不构成完成证明。外部《ImagingFlowGateway V1.1.0 升级开发指南》约束 Gateway 仓目标形态，本基线不直接修改该文件；其与本基线的差异须通过跨仓变更流程闭环。

### 1.2 当前真实状态

- 仓库 Git 历史为 `a7458ac`（初始）→ `3ec63ce`（架构基线与 `docs/dev` 文档）→ `4fd874b`（产品定位修订）→ `e5e4bd8`（合并重复文档导航、修订一致性错误）→ `71c68fe`（新增子任务分解 `08` 与子任务进度表 `09`）→ `437ed27`（更新 README 基线记录）→ `c3a22c0`（个人开发者模式与角色登记）→ `e7fcd44`（M0-T01 工程配置基线）→ `e5a0c14`（M0-T02-S01 5 Host 骨架）→ `085c56d`（M0-T02-S02 14 模块四层骨架）→ `d8f20f9`（M0-T02-S03 架构依赖测试）→ `12802d0`（M0-T02-S04 依赖图与 X0 ④ 证据）→ `5fc8062`（M0-T03-S01 DbContext 与租户基线模型）→ `d0841d3`（M0-T03-S02 PG 迁移链与租户 RLS 策略及 SET LOCAL 上下文）→ `2998d0a`（M0-T03-S03 TC-MT-001–006 原语测试与首跑留痕）→ `eaf4b31`（M0-T03-S04 迁移回归与 X0 证据链接汇总）→ `3c64ec6`（M0-T04-S01 分型租户上下文接口与 fail-closed 契约）→ `fec0478`（M0-T04-S02 租户上下文解析与 DbContext 拦截器）→ `13e0a91`（M0-T04-S03 原语级拦截器测试与上下文隔离证据）→ `927c32d`（M0-T05-S01 建立 events Outbox/Inbox 表与事务写入原语）→ `2fa130f`（M0-T05-S02 实现 Outbox 轮询分发与 Inbox 幂等消费）→ `f891c9b`（M0-T05-S02 补归档专项日志与 TRX）→ `006adba`（M0-T05-S03 实现 Audit 只追加表、禁改触发器与哈希链原语）→ `3eeb216`（M0-T05-S04 完成 TC-MT-017 与并发崩溃原语测试及 X0 证据）→ `a1ab8ef`（M0-T06-S01 建立 GitHub Actions 基础 CI 流水线）→ `e2444ab`（M0-T06-S02 接入 CI 安全扫描与依赖漏洞/密钥门禁）→ `f2c6a57`（M0-T06-S03 接入 SBOM 与契约校验门禁）→ `f47eb95`（M0-T06-S04 分支保护/PR 模板治理配置；远端 `main` 已推送，3 工作流/9 检查全通过，分支保护已生效）→ `0d941fb`（M0-T06-S04 闭环 PR #1 受保护分支合入），`docs/` 已纳入版本控制；**尚无 Cloud VNA 业务功能源码或已部署环境**（已有 5 Host 骨架项目、14 模块×4 层空实现骨架共 56 个项目、1 个基础设施项目及基线/RLS 策略/`events` Outbox/Inbox/`audit.audit_log` 迁移、1 个架构测试项目（50 条架构测试，含 2 条 SP0-A 隔离断言）、1 个 RLS 原语与迁移回归集成测试项目、依赖图导出脚本、分型租户上下文接口契约、上下文解析/拦截器与原语级拦截器测试、Outbox/Inbox 实体、事务写入原语与轮询分发/幂等消费原语、Outbox 安全守卫/告警回调、Audit 只追加实体、哈希链写入/完整性校验原语、GitHub Actions CI 基础流水线与 3 条单元测试项目、GitHub Actions 安全扫描与依赖门禁（Gitleaks/Semgrep/Roslyn 与 NuGet 漏洞/CPM 锁定、例外流程）、SBOM 与契约校验工作流（`.github/workflows/sbom-contracts.yml`：sbom / contract-validation 作业）与脚本（`scripts/ci/verify-sbom.py`、`scripts/ci/check-contracts.py`）、治理配置（`.github/pull_request_template.md`、`.github/CODEOWNERS`、`.github/branch-protection.main.json`、`scripts/ci/check-governance-config.py`、`scripts/ci/apply-branch-protection.sh`；本地校验通过，远端 `main` 分支保护已生效：`protected=true`、9 必需检查绑定、`enforce_admins=true`）；隔离 SP0-A PoC（`spikes/sp0-a-sc/`：`fo-dicom 5.2.6` + 12 传递依赖锁定、隔离正/负向校验脚本、DICOM TLS 夹具规格与 CA/SCP/SCU 双向 TLS 1.3 验证脚本，架构隔离测试 `SpikeIsolationTests` 2 条）、工程配置）。
- 里程碑门禁：**`E0 = Pass`**（2026-12-29，评审单 [`m0-gate-review.md`](verification/m0-gate-review.md#e0-signoff)）、**`SP0 = Pass（带条件）`**（2026-12-31，[`#sp0-signoff`](verification/m0-gate-review.md#sp0-signoff)）、**`X0 = Pass`**（2026-12-31，[`#x0-signoff`](verification/m0-gate-review.md#x0-signoff)），`M0` 阶段 `通过(Pass)`（`GateDone(0)=1`）；里程碑准出计数：**通过 1 / 10（M0）**；基线任务进度：**100 项主台账任务中 `CVNA-M0-T01`–`CVNA-M0-T10` 已完成（`Done`/`100%`；`CVNA-M0-T09` 双 Spike 全量 AND 父任务 C1–C4 = `1/1/1/1`/`100%`；`CVNA-M0-T10` 的 `S01`–`S04` 全部完成、父任务全量 AND `2/2/2/2`/`100%`），其余 90 项 `未开始`/`0%`；366 项子任务中 `CVNA-M0-T01-S01`–`CVNA-M0-T10-S04` 共 38 项已完成（`Done`/`100%`），其余 328 项 `未开始`/`0%`，平均子任务进度 `10.38%`）**（见 [04](dev/04_工作台账与任务分解.md)、[09](dev/09_子任务进度表.md)）。
- 本机环境已核验：.NET SDK `10.0.405`、Docker Server `29.10.2`、Node `v24.24.0`、DCMTK `3.6.6`（`storescu`/`storescp`/`findscu`/`getscu`/`movescu`/`echoscu`/`dcmqrscp` 等，**未安装 `stgcmts`**）、PostgreSQL 16 镜像 `postgres:16`（`sha256:8c56a5f8982cf54400049fdfa1887ac6c3894f9a3c2e1c96646a69a7b9751084`）、x86_64。`psql` CLI、`pnpm`、Java/dcm4che 不在宿主 PATH（集成测试用 Testcontainers，dcm4che 用容器镜像，`pnpm` 按 OHIF 锁定版本 `packageManager` 在容器内提供）。
- 本机已有 Gateway 工作副本 `/home/dhz/proj/ImagingFlowGatway`（目录名原文拼写；remote `git@github.com:momostarsky/ImagingFlowGateway.git`）：`v1.0.0^{commit}` = `ea0a6ac8a47b3270d0c4f4e7620ef21419dfd069`、`main` = `e7eac040111ebb3933dc2cffd6e6c95e71c1922b`，与基线一致；跨仓联调前必须核对上述 commit SHA 并锁定。

### 1.3 术语与编号纪律

- **需求优先级**统一用 MoSCoW：`Must`（本阶段必做）、`Should`（重要可协商）、`Could`（有余力可做）、`Won’t-this-milestone`（本里程碑明确不做）。**禁止用 P0/P1 表示需求优先级**（Gateway 自带 `v1.1-planning-baseline.md` 表格中的 P1/P2/P3 是其仓库自有标签，跨仓引用时须注明原义）。
- **缺陷严重度**沿用 Gateway 口径 `P0–P3`（定义与流程见 [06 缺陷管理](dev/06_缺陷管理与BUG修复流程.md)），与需求优先级完全分离。
- **唯一主里程碑**：`M0–M9`（顺序见第 16 节）。`MT1–MT7` 仅为多租户工作包标签；Gateway 侧阶段在外部协同语境记为 `GW-Ph0`~`GW-Ph5`，不占用 Cloud VNA 主 `M` 编号。
- **已确认事实 vs 待验证项**：架构决策写为默认方案不等于已完成 PoC；标注 `Proposed` 的新增 ADR 须经 M0 准入评审签署，M0 `SP0` Spike 子门禁负责验证技术假设。

---

## 2. 产品定位、范围与角色

### 2.1 产品定位与核心边界

ImagingFlow Cloud VNA 是面向海外中小型医院、影像中心和医疗集团的共享式、多租户医学影像归档与数据服务平台（VNA + 影像数据服务层），运行在现有 PACS/RIS/HIS/设备之上，不替代其诊断工作流。本产品为**非诊断用途**的影像归档与科研数据服务（定位裁定见 [docs/README §1.1](README.md)）。

- **Shared Control Plane, Tenant-owned Storage**：应用平台与 PostgreSQL 元数据索引共享；影像对象写入各医院自有 BYOS（Bring Your Own Storage）。
- **Central Metadata, Immutable Objects**：中心库保存租户、权限、元数据索引、对象引用与状态，不保存 Pixel Data 或大体积 DICOM 文件；对象写入后不可变。
- **Gateway-first Ingestion**：医院影像经专属 ImagingFlow Gateway 入库到 Cloud VNA。Gateway 是独立产品，普通 DICOM 节点转发不需要 Cloud VNA mTLS、Storage Commitment 或 Manifest。
- **No Silent Data Loss / No False Success**：接收成功、对象持久化校验成功、元数据已索引、DICOM Storage Commitment 成功、传输会话关闭、清单完整终结是不同事实，严禁混同。
- **Standards-based Access**：DICOMweb 按 PS3.18 `2026e` 声明并实现符合性矩阵；Storage Commitment 严格按 PS3.4 Annex J；桌面访问提供 Cloud DICOM Q/R。

### 2.2 V1.0 范围（MoSCoW）

| 优先级 | 范围项 |
|---|---|
| Must | 多租户共享控制面、用户 RBAC + PostgreSQL RLS、Gateway 机器身份（mTLS Enrollment/轮换/吊销）、BYOS（S3 Provider：MinIO + 真实 AWS S3 验证）、可靠流式入库与 PG Outbox、元数据索引、Storage Commitment SCP、传输会话关闭与 Manifest、检索与管理门户、DICOMweb（Capabilities/QIDO/WADO Retrieve 含 Rendered）+ OHIF、Cloud Q/R（C-ECHO/C-FIND/C-GET 与主体授权）、科研导出（PS3.15 去标识与审批）、生命周期与审计、生产化容灾与试点验收 |
| Should | 受控 STOW-RS（默认关闭，仅内部迁移/导入主体）、C-MOVE SCP（受控目标 AE）、Patient Root FIND/GET、非试点目标云厂商 Provider（Azure Blob / GCS，若试点选用则升为该里程碑 Must） |
| Could | 受控 Webhook 外部通知（签名、重试、白名单端点） |
| Won’t-this-milestone（V1.0 明确不做） | 跨医院共享 `ShareGrant` 及运行时表/接口（仅保留未来 ADR 入口）、替代 PACS 诊断工作流、自研诊断级 Web Viewer、AI 诊断、完整 RIS/HIS、PostgreSQL 存影像大对象、跨区域多活写入、宣称 HIPAA 认证或“绝对匿名” |

### 2.3 角色与机器主体

| 主体类型 `principal_type` | 角色/主体 | 说明与边界 |
|---|---|---|
| `User` | Platform Admin | 平台运营管理员；跨租户访问必须走显式 `PlatformTenantContext`（指定目标 Tenant、审批工单/双人审批、全量审计） |
| `User` | Hospital Admin | 医院管理员；管理本租户用户、Gateway、AE、Storage Profile、保留策略与导出审批 |
| `User` | Doctor | 医生/影像专业人员；按授权检索、浏览和下载本院影像 |
| `User` | Technician | 技师；检索、查看检查状态与对账，不具备导出审批权 |
| `User` | Researcher | 科研人员；创建研究项目、筛选数据、提交导出申请（不能自批） |
| `User` | Auditor | 审计人员；只读查看授权范围内审计日志与合规报表（默认不可看影像像素） |
| `Gateway`（机器） | Gateway 机器主体 | 独立 mTLS 客户端证书 + `GatewayId`，绑定唯一 Tenant；不使用 `UserId` |
| `Device`（机器） | `DicomQrDevice` 设备主体 | 桌面 viewer Q/R 主体：独立 DICOM TLS 客户端证书指纹 + 绑定 Calling AE + 预登记策略，归属单一 Tenant |
| `Service`（机器） | `ImportService` 导入主体 | 受控内部迁移/导入（如未来启用 STOW-RS），权限最小化、独立审计 |

---

## 3. ADR 总表（继承、修订与新增）

状态约定：原 PRD 已 Accepted 的 ADR 保留原状态并在“修订说明”列明收敛点；本次新增或实质改变契约的 ADR 标为 `Proposed（本基线默认方案，待 M0 准入评审签署）`，不伪造签署事实。ADR 签署后如有变更必须走 [05 变更控制](dev/05_进度跟踪与变更控制.md)。（2026-12-31 补记：`CVNA-M0-T10-S03` 已实际评审并裁决 `ADR-011`～`ADR-021` 全部为 `Accepted`，见 §3 状态表、[07 §4.6](dev/07_风险登记与ADR关闭计划.md) 与 [S03 证据](verification/artifacts/m0/t10-s03-sp0-adr-signoff.md)。）

| ADR | 标题 | 状态 | 本基线决策与修订说明 |
|---|---|---|---|
| ADR-001 | 共享云平台部署模式 | Accepted | Shared Cloud Platform；控制面集中，租户隔离贯穿应用、RLS、对象与缓存 |
| ADR-002 | BYOS 对象存储 | Accepted（细化） | V1.0 一个 `StorageProfile` 仅归属一个 Tenant；M1 Must 完成 S3 Provider 的 MinIO 测试与真实 AWS S3 冒烟；接口预留 Azure/GCS |
| ADR-003 | 中心元数据索引 | Accepted（细化） | PostgreSQL 16 仅存元数据与对象引用；索引 `indexStatus` 与对象 `objectStatus` 分离；Pixel Data 不入库 |
| ADR-004 | Cloud DICOM Q/R | Accepted（细化） | 桌面客户端直连云端 DIMSE SCP；主体身份为设备证书主体或 User Identity over DICOM TLS，AE/IP 单独不构成认证 |
| ADR-005 | 云端科研导出与去标识 | Accepted（细化） | 云端筛选、双人/审批、PS3.15 指定 Profile/Option、Burned-in PHI Fail-Closed、打包校验与审计 |
| ADR-006 | Gateway-first 接入且 Gateway 独立 | Accepted | 仅 Cloud VNA 目标启用云端 mTLS、SC 与 Manifest；普通 DICOM 转发完全不变 |
| ADR-007 | Gateway mTLS 机器身份 | Accepted（细化） | 仅注册接入 Cloud VNA 的 Gateway 使用独立客户端证书；Enrollment CSR 模式，私钥永不离开 Gateway；HTTPS 用证书 SHA-256 指纹匹配有效凭证 |
| ADR-008 | 服务端解析 TenantId | Accepted（细化） | 用户请求由 Membership 解析；Gateway HTTPS 由证书→GatewayId→TenantId；DIMSE N-ACTION 由 DICOM TLS 客户端证书+绑定 Calling AE→GatewayId→TenantId |
| ADR-009 | Cloud VNA 路径 Storage Commitment | Accepted（细化） | 仅 Cloud VNA 目标使用 PS3.4 Push Model；结果唯一规范通道为反向关联 N-EVENT-REPORT，HTTPS 查询仅运维镜像 |
| ADR-010 | 会话关闭与 Manifest Finalization | Accepted（细化） | `close` 原子关闭传输会话并冻结期望集合；`ManifestFinalized` 要求 `isComplete=true` 且期望实例 100% Available+Indexed+SC 成功 |
| ADR-011 | 跨医院共享（V1.0 移出实现） | Accepted | V1.0 不建 `ShareGrant` 表、不开放共享 API、不改 RLS 放行跨租户；未来如重启须经独立 ADR 修订与威胁建模 |
| ADR-012 | 医疗级合规表述与 PHI 边界 | Accepted | 不声明 HIPAA 认证或绝对匿名；指标标签与普通日志禁 PHI；审计只追加；去标识声明限定 PS3.15 Profile/Option |
| ADR-013 | 5 薄 Host + 14 模块模块化单体 | Accepted | `ApiHost`/`IngestionHost`/`DicomWebHost`/`DimseHost`/`WorkerHost` 独立进程与端口；OHIF 静态产物由边缘层提供，不设 ViewerHost；模块间禁跨层引用与跨表直改 |
| ADR-014 | 共享 PostgreSQL + 强制 RLS + 分型上下文 | Accepted | 共享库、模块独立 schema/表前缀；`ENABLE + FORCE ROW LEVEL SECURITY`，应用角色非 owner 且无 `BYPASSRLS`，`SET LOCAL app.tenant_id` + EF 过滤器双保险；上下文分 User/Gateway/Platform 三类 |
| ADR-015 | 纯 PostgreSQL Outbox（无消息 Broker） | Accepted | V1.0 业务写与 Outbox 同事务提交，不引入 RabbitMQ/Kafka 作为必依赖；Inbox/幂等消费 + DLQ；Broker 若未来引入须独立 ADR |
| ADR-016 | Canonical Part 10 字节与 RFC 9530 Digest | Accepted | Gateway 落盘 Spool 时一次性生成规范 PS3.10 字节（保留私有属性与像素原编码），SHA-256 对该最终字节计算；HTTP 用 `Digest: sha-256=:<base64>:`；云端不改写字节流 |
| ADR-017 | 两阶段流式上传（DB 事务不包对象写入） | Accepted | 短事务预登记幂等与 `objectId` → 事务外流式写 BYOS 并校验 → 短事务原子落 StorageObject/Instance/Outbox；孤儿由宽限期 GC 回收；禁持长事务写 S3 |
| ADR-018 | 跨仓契约唯一真源与消费方式 | Accepted | OpenAPI/JSON Schema/DCS 快照存 Cloud VNA 仓 `contracts/` 并发布带哈希不可变契约包；Gateway 按 tag/digest 消费，禁共享内部 C# DTO/Entity NuGet |
| ADR-019 | SC 反向关联与 `G-SC-SITE` 站点门禁 | Accepted | V1.0 固定新反向 Association 发 N-EVENT-REPORT（Role Selection SCU-role=0/SCP-role=1），云→院网络路径须端到端 DICOM TLS；M4 验收技术闭环，生产站点启用须过 `G-SC-SITE` |
| ADR-020 | DICOMweb 完整声明与受控 STOW | Accepted | 按 PS3.18 `2026e` 声明覆盖 Retrieve M 项（含 Rendered）与 QIDO 6 M 资源及必选媒体类型；STOW 默认关闭且不作主入库路径；Token 不入 URL |
| ADR-021 | Q/R 机器主体与受控 Retrieve 目标 | Accepted | 桌面 viewer 默认用独立 TLS 设备证书主体（审计 `principal_type=Device`）；C-MOVE 仅允许同 Tenant 预登记且授权的 `RetrieveDestination` |

ADR 的假设验证任务、Owner 与关闭期限见 [07 风险登记与 ADR 关闭计划](dev/07_风险登记与ADR关闭计划.md)。

---

## 4. 系统上下文、部署单元与工程结构

### 4.1 逻辑拓扑与网络边界

```text
[医院内网]
  PACS / Modality --DICOM C-STORE(TCP/TLS)--> [ImagingFlow Gateway: Spool + Core + 可选 Cloud VNA Connector]
  桌面 Viewer --DICOM TLS(Q/R)--+
                                              |  ^ N-ACTION (DICOM TLS, SCU->SCP)
                                              v  |
[公网/专线/VPN 边界]                    Cloud --> Gateway 回调 AE: N-EVENT-REPORT (反向 Association, DICOM TLS)
  浏览器(OHIF/门户) --HTTPS(OIDC/Bearer)--+         ^ Role Selection SCP-role=1
  Gateway Connector --HTTPS mTLS--------+
                                      v
[Cloud VNA 边缘层: Ingress/WAF/TLS 终止(HTTPS 对外或按证书透传 mTLS 策略)/限流/路由]
  +-- /api/v1/gateway/*      --> IngestionHost   (HTTPS mTLS 数据面, 独立扩缩容)
  +-- /api/v1/* (非 gateway) --> ApiHost         (用户/管理门户 REST + Razor Pages 门户)
  +-- /dicomweb/*            --> DicomWebHost    (QIDO/WADO/Capabilities/受控 STOW)
  +-- 静态资源               --> Nginx/Ingress/CDN --> OHIF 静态构建产物(无业务 ViewerHost 进程)
[DimseHost: DICOM TLS TCP 监听, 与 HTTPS 完全分离; SC SCP 与 Q/R SCP 可配置独立端口/AE]
[WorkerHost: PG Outbox 分发、索引、SC 结果验证、Manifest 聚合、孤儿 GC、生命周期、科研导出]
                                      |
              PostgreSQL 16 (RLS + 各模块 schema)  +  各租户 BYOS (S3 兼容对象存储)
```

关键网络事实：

- **HTTPS mTLS 不承载 DIMSE-N**。N-ACTION 与 N-EVENT-REPORT 均运行在独立 DICOM TLS Association 上（PS3.15 安全配置），连接身份与证书指纹在 DIMSE 层独立校验。
- **云→院反向连接必须可达**。Gateway 上传用的出站 HTTPS 连接不能用来收 N-EVENT-REPORT；站点须在注册回调 Profile 中配置云侧可达的回调 AE 地址，并通过站点 VPN/专线/ACL 或在院边界内终止透传、不解密 DICOM TLS 的受控隧道提供端到端路径。
- **边缘层对 `IngestionHost` 与 `DimseHost` 的处理**：HTTPS 管理/用户接口可在 Ingress 终止 TLS 并使用 OIDC/Bearer；`IngestionHost` 的 mTLS 客户端证书校验须在终止点完成并以防篡改内网通道传递经验证的证书指纹，或采用 TLS Passthrough 由 `IngestionHost` 直接终止 mTLS（默认推荐 Passthrough 或同源可信 sidecar 终结，严禁信任公网请求自带的 `X-Client-Cert` 头）。`DimseHost` 端口不经 HTTP Ingress。

### 4.2 五个薄 Host 与职责边界

| Host（项目命名） | 监听/入口 | 核心职责 | 明确不包含 |
|---|---|---|---|
| `ApiHost`（`ImagingFlow.CloudVNA.ApiHost`） | HTTPS `/api/v1/*`（非 `/gateway/`）+ Razor Pages | 登录/OIDC 回调、租户与成员管理、Gateway/Profile 注册管理、检索门户 API、科研与生命周期管理、审计查询 | 不挂 `/api/v1/gateway/*` 机器上传路由，不处理大文件流式入库 |
| `IngestionHost` | HTTPS mTLS `/api/v1/gateway/*` | 机器身份认证、Session/Batch 管理、流式实例上传、会话关闭、SC Intent 预登记与状态镜像查询 | 不处理门户用户 Cookie 会话，不承担 Q/R SCP |
| `DicomWebHost` | HTTPS `/dicomweb/*` | Capabilities、QIDO-RS、WADO-RS（含 Rendered/Frames/BulkData/Metadata）、受控 STOW-RS（默认关） | 不暴露 `/api/v1` 管理接口 |
| `DimseHost` | DICOM TLS TCP（可拆端口/AE） | Storage Commitment SCP（N-ACTION/反向 N-EVENT-REPORT）与 Cloud Q/R SCP（C-ECHO/FIND/GET，受控 MOVE） | 不跑 HTTPS，不以 IP/AE 单独认证 |
| `WorkerHost` | 无公网监听（仅内部健康/指标） | PG Outbox 分发、Inbox 幂等消费、元数据索引、SC 承诺验证与通知协调、Manifest 聚合、Orphan GC、保留/删除/导出作业 | 不接收外部同步业务请求 |

小生产或本地验证可把 5 个 Host 容器部署在同一台主机，但**端口、连接池配额、CPU/内存配额、扩缩容策略相互独立**。OHIF 构建为静态文件，由 Nginx/Ingress/CDN 托管，通过运行时配置指向 `DicomWebHost` 并经 BFF/反向代理注入短期 Bearer Token（Token 不进 URL）。

### 4.3 目录树与 14 个模块项目（13 个业务模块 + `BuildingBlocks` 共享内核）

```text
src/
  hosts/
    CloudVNA.ApiHost/ CloudVNA.IngestionHost/ CloudVNA.DicomWebHost/ CloudVNA.DimseHost/ CloudVNA.WorkerHost/
  modules/
    Tenancy/             CloudVNA.Modules.Tenancy.{Domain,Application,Infrastructure,Contracts}.csproj
    Identity/            CloudVNA.Modules.Identity.{Domain,Application,Infrastructure,Contracts}.csproj
    Gateways/            CloudVNA.Modules.Gateways.{Domain,Application,Infrastructure,Contracts}.csproj
    Storage/             CloudVNA.Modules.Storage.{Domain,Application,Infrastructure,Contracts}.csproj
    Ingestion/           CloudVNA.Modules.Ingestion.{Domain,Application,Infrastructure,Contracts}.csproj
    DicomMetadata/       CloudVNA.Modules.DicomMetadata.{Domain,Application,Infrastructure,Contracts}.csproj
    StorageCommitment/   CloudVNA.Modules.StorageCommitment.{Domain,Application,Infrastructure,Contracts}.csproj
    Manifest/            CloudVNA.Modules.Manifest.{Domain,Application,Infrastructure,Contracts}.csproj
    DicomWeb/            CloudVNA.Modules.DicomWeb.{Domain,Application,Infrastructure,Contracts}.csproj
    DicomQueryRetrieve/  CloudVNA.Modules.DicomQueryRetrieve.{Domain,Application,Infrastructure,Contracts}.csproj
    ResearchExport/      CloudVNA.Modules.ResearchExport.{Domain,Application,Infrastructure,Contracts}.csproj
    Lifecycle/           CloudVNA.Modules.Lifecycle.{Domain,Application,Infrastructure,Contracts}.csproj
    Audit/               CloudVNA.Modules.Audit.{Domain,Application,Infrastructure,Contracts}.csproj
    BuildingBlocks/      CloudVNA.Modules.BuildingBlocks.{Domain,Application,Infrastructure,Contracts}.csproj  # 共享内核（14 模块目录之一），不含业务实体
  infrastructure/
    CloudVNA.Infrastructure/  # 不计入 14 模块目录：组合唯一 CloudVnaDbContext、唯一迁移链（含 events.outbox_message/inbox_message 基础设施表）、RLS 拦截器、Outbox 分发器、KMS/S3 通用适配
contracts/
  openapi/  json-schema/  dicom-conformance/
tests/
  unit/  architecture/  contract/  integration/  interoperability/  security/  e2e/  performance/
spikes/                        # 仅 M0 SP0 隔离 PoC，禁止被 src/ 任何项目引用、不进生产 DI
deploy/
  compose/  helm/  observability/
```


14 个模块项目职责（13 个业务模块 + `BuildingBlocks` 共享内核；每个模块目录恰好 4 个 `.csproj`，文件名为 `CloudVNA.Modules.<Module>.<Layer>.csproj`，程序集与根命名空间均为 `CloudVNA.Modules.<Module>.<Layer>`，`BuildingBlocks` 同规则）：

| 模块 | 所属 schema | 核心职责 | 主要里程碑 |
|---|---|---|---|
| `Tenancy` | `tenancy` | Tenant、Membership、RBAC 角色权限、`TenantContext` 抽象、RLS 策略约定 | M0（底座）、M2 |
| `Identity` | `identity` | 用户 OIDC 主体映射、非 Gateway 机器服务主体/设备证书凭证登记、会话与令牌撤销状态、权限缓存失效 | M2 |
| `Gateways` | `gateways` | Gateway 注册、AE 绑定与暂停/恢复、`EnrollmentToken` 哈希、Gateway 机器证书凭证生命周期（CSR/轮换/吊销）与 `GatewayCallbackProfile` 回调/DICOM TLS 配置 | M2 |
| `Storage` | `storage` | `StorageProfile`、Provider 抽象、对象元数据、信封加密密钥引用、Orphan GC | M1 |
| `Ingestion` | `ingestion` | TransferSession、Batch、实例接收幂等与上传回执、关闭冻结 | M3 |
| `DicomMetadata` | `dicom_meta` | Study/Series/Instance/Device 索引、检索投影、对账 | M3（索引）、M5（检索） |
| `StorageCommitment` | `sc` | SC Intent、事务与逐实例记录、SCP 处理、结果校验、通知协调 | M4 |
| `Manifest` | `manifest` | 清单快照版本、关闭聚合、不可变 Manifest 对象写入与指针切换 | M4 |
| `DicomWeb` | （无自有业务表，仅审计/投影查询） | QIDO/WADO/Rendered/Capabilities/受控 STOW 协议适配与授权 | M6 |
| `DicomQueryRetrieve` | `qr`（策略与目标表） | Q/R 机器主体授权策略（`DicomClientPrincipal`）、`RetrieveDestination` 目标策略表（`qr-destination:manage`）、C-ECHO/FIND/GET/受控 MOVE SCP 与 Q/R 会话审计摘要（不建像素存储） | M7 |
| `ResearchExport` | `export` | 研究项目、查询快照、审批、PS3.15 去标识、打包校验、过期清理 | M8 |
| `Lifecycle` | `lifecycle` | 保留策略、法律保全、删除审批、存储配额与用量 | M8 |
| `Audit` | `audit` | 只追加审计记录、受控查询与导出（导出本身也记审计） | M0（原语）、M2 起全面接入 |
| `BuildingBlocks` | （无独立业务表，共享内核） | 强类型 ID、`TenantContext` 接口与三类上下文实现、分页/`Result`/`Digest` 值对象、Outbox 信封与集成事件基础接口、`IClock`/`IGuidGenerator` | M0（全里程碑复用） |

> **`Events` 与 `events` schema 的边界**：`Events` **不是第 15 个模块项目**；集成事件契约定义在各模块 `.Contracts`（共享信封接口在 `BuildingBlocks.Contracts`），持久化载体为 PostgreSQL `events` schema 下的 `events.outbox_message` / `events.inbox_message` 基础设施表（支持重试退避、租约分发与 DLQ 语义；受控 Webhook 本基线未提供），由 `src/infrastructure/CloudVNA.Infrastructure/` 的统一迁移链与 Outbox 分发器管理，`events.outbox_message` 强制携带 `tenant_id`。

依赖铁律：

1. 模块之间**禁止引用彼此的 `Domain` 或 `Infrastructure` 项目**，禁止跨模块直接写表；跨模块同步协作只调用目标模块 `Application` 暴露的契约接口，异步协作只通过 PG Outbox 领域事件。
2. `Domain` 不引用 ASP.NET Core、EF Core、S3 SDK 或 fo-dicom 网络类型（值对象可引用基础 UID 字符串类型约定）；`Application` 编排用例并声明仓储/存储端口；`Infrastructure` 实现端口；Host 仅做组合根、传输适配与中间件。
3. 唯一 `CloudVnaDbContext` 组合各模块 `IEntityTypeConfiguration` 并执行统一迁移链，从而保证**业务写 + Outbox 写同一物理事务**。RLS 拦截器按当前会话上下文设置 `app.tenant_id`，模型校验器在启动与架构测试中验证每张租户业务表都有 `tenant_id` 与 RLS 策略。
4. 依赖方向用 NetArchTest 类架构测试在 CI 强制（跨模块依赖方向与分层测试见 [02 测试与验证总体计划](dev/02_测试与验证总体计划.md)，M0 工程基线联合门禁关联 `TC-OPS-001` 与 `TC-SEC-016`）。

---

## 5. 多租户上下文、RBAC 与数据库隔离

### 5.1 分型 TenantContext

| 上下文类型 | 必填字段 | 可空字段 | 来源与用途 |
|---|---|---|---|
| `UserTenantContext` | `TenantId`、`UserId`、`MembershipId`、权限集合 | `GatewayId`（不得强制非空） | 用户登录/OIDC + 已验证的 Tenant Membership；用于门户、检索、DICOMweb、科研、审计 |
| `GatewayTenantContext` | `TenantId`、`GatewayId`、`CredentialId` | `UserId`（机器请求无用户） | Gateway HTTPS mTLS 或 DIMSE TLS 客户端证书 + 绑定校验；用于 `/api/v1/gateway/*` 与 SC SCP |
| `PlatformTenantContext` | `TenantId`（显式指定的目标租户）、`OperatorUserId`、审批工单号/双人审批引用、权限集合 | 无 | 平台运营跨租户受控操作；**必须**落审计，普通 API 不得自动升级为该上下文 |

- 后台 Worker 从已持久化的任务/Outbox Envelope 恢复 `TenantId`（Envelope 含 `eventId`、`schemaVersion`、`tenantId`、`correlationId`、负载哈希），若任务来源是某 Gateway 且需访问 Gateway 资源，再从业务记录二次核对 `GatewayId`；**绝不信任消息体自行声明的跨租户 ID 而不核对业务归属**。
- 禁止从 `InstitutionName`、DICOM Header、来源 IP、URL `tenantId` 参数单独决定租户。请求显式传入的 `tenantId` 与已认证上下文不一致时按防枚举策略拒绝（默认 404）并记录安全审计。

### 5.2 用户 RBAC 与资源级策略

用户 RBAC 角色：`Platform Admin`、`Hospital Admin`、`Doctor`、`Technician`、`Researcher`、`Auditor`（另设权限点 `ResearchExportApprover` 可授予 Hospital Admin 或被指定的独立审批人，申请人不得审批本人申请）。权限判定 = RBAC 权限点 + 资源归属（Tenant 一致）+ 资源状态（如已导出、法律保全、项目授权范围）。页面菜单隐藏不算授权。机器主体走独立授权策略（`principal_type`），绝不映射为某个医生用户。

成员停用、角色降级、证书吊销后的缓存策略：授权/凭证校验缓存 TTL **≤ 30 秒**，同时维护主动失效通道（成员停用、证书吊销、Gateway 暂停时立即清除对应缓存键并断开存量连接）；测试必须覆盖“TTL 内自动收敛”和“主动撤销即时拒绝新请求”两条路径。

### 5.3 PostgreSQL RLS 与纵深防御（MUST）

1. 数据库迁移使用独立 Owner 角色执行；应用运行角色**非表 Owner**、**无 `BYPASSRLS`**、**无 `SUPERUSER`**。
2. 所有含 `tenant_id` 的业务表执行 `ENABLE ROW LEVEL SECURITY` 与 `FORCE ROW LEVEL SECURITY`，策略为 `tenant_id = current_setting('app.tenant_id', true)::uuid`（`current_setting(..., true)` 缺失时为空，`::uuid` 转换失败即 Fail-Closed 拒绝）。平台跨租户专用角色单独建策略并仅限平台跨租户连接池使用。
3. 每个事务开始时由中间件/工作单元拦截器执行参数化/安全转义的 `SET LOCAL app.tenant_id = '<Guid>'`；事务结束自动随事务释放，禁止用会话级 `SET` 泄漏到连接池。连接池归还连接前由复位拦截器确保无残留设置，并用 `TC-MT-003`/`TC-MT-004` 压测验证。
4. EF Core 全局查询过滤器与 `SaveChanges` 拦截器作为第二道防线：查询自动附加 `TenantId` 条件；新增/修改时强制写入当前 `TenantId` 且禁止修改既有行的 `TenantId`。
5. 复合索引与唯一约束以 `tenant_id` 为前导列（如 `(tenant_id, study_instance_uid, ...)`）；外键引用跨租户资源时应用层与复合外键同时校验归属。
6. RLS 不替代应用 RBAC：通过 RLS 只代表能访问本租户行，能否执行导出/删除/审批仍由应用权限点判定。详见 [多租户专项](CloudVNA_MultiTenant_Implementation_Plan_V1.2.0.md)。

---

## 6. Gateway 机器身份、PKI 与证书生命周期

### 6.1 Enrollment 与签发（私钥不出院）

1. Hospital Admin（或受控 Platform Admin 代操作）在 Cloud VNA 为目标 Tenant 创建 `Gateway` 记录并签发一次性 `EnrollmentToken`。Token 为高熵随机串，数据库**只存哈希**（SHA-256/HMAC），绑定 `TenantId`、`GatewayId`、预期用途、过期时间，明文仅在签发响应中返回一次。
2. Gateway 本地生成私钥（RSA ≥ 3072 或 ECDSA P-256/P-384，具体算法与曲线白名单在 M0 冻结）与 CSR（SAN 含 Gateway 唯一标识 URI/DNS，EKU 含 Client Authentication）。**私钥永不离开 Gateway，服务端禁止生成、传输或代管 Gateway 私钥**；API 收到私钥字段直接拒绝并告警。
3. Gateway 通过 TLS（Enrollment 专用受保护端点，提交 Token + CSR）发起注册。Cloud VNA 按以下严格顺序执行：
   - 先验证 CSR 签名、公钥强度、算法白名单、SAN/EKU 与格式合法性（**先验后消费**）；
   - 在**同一数据库事务**内以原子条件更新消费 Token（仅当未使用、未过期、绑定 Gateway 匹配），并写入 `GatewayCredential`（状态 `PendingActivation`，记录证书 SHA-256 指纹、Issuer、SerialNumber、NotBefore/NotAfter、公钥哈希）；
   - 并发两个请求携带同一 Token 时仅一个事务提交成功（依赖行锁或唯一约束），失败方收到统一拒绝且不泄露内部占用细节；
   - CA 签名签发客户端证书（可由 Cloud VNA 专用中间 CA 签名或注册企业 CA 已签发证书；Cloud VNA 自身用 CA 私钥存于 KMS/HSM 或严格权限保护的密钥服务，禁止明文入仓/入库）。
4. **激活**：`PendingActivation` 证书在完成**一次有效 mTLS 握手**（证书链、有效期、EKU、指纹登记核对全部通过）后转为 `Active`。未激活证书仅允许访问激活探测端点，不能上传数据或发起业务写操作。
5. 证书与主体约束：一个有效 `GatewayCredential` 只能绑定一个 `GatewayId`，一个 `Gateway` 只能归属一个 `TenantId`；证书轮换重叠期允许同一 Gateway 下存在多条有效 Credential，但每条 Credential 仍唯一映射该 Gateway。

### 6.2 认证匹配规则（精确且防混淆）

mTLS 连接身份判定**同时满足**以下条件才建立 `GatewayTenantContext`：

- TLS 握手链验证通过（受信根/中间 CA、签名链完整），有效期 `NotBefore <= now < NotAfter`，EKU 含 `clientAuth`（OID `1.3.6.1.5.5.7.3.2`），吊销状态未被拒绝（CRL/OCSP 或平台维护的吊销列表 + 本地状态，离线吊销源策略在 M0 安全基线明确，默认 Fail-Closed 或短缓存+最后已知良好策略须审计）。
- **以证书 DER 的 SHA-256 指纹精确匹配数据库中状态有效（`Active`、未吊销、未过期）的 `GatewayCredential` 记录**。Issuer+SerialNumber 仅作辅助索引并设 `(issuer, serial_number)` 唯一约束，**绝不允许“指纹或 Issuer+Serial 任一命中即通过”**。
- 关联 `Gateway.Status == Active` 与 `Tenant.Status == Active`，且凭证用途（HTTPS 数据面 / 管理回调）符合配置。

### 6.3 轮换、恢复、吊销与缓存

| 场景 | 规则 | 验证用例 |
|---|---|---|
| 计划内轮换 | 使用**未过期且有效**的旧证书 mTLS 认证 + 新 CSR（`POST /api/v1/gateway/identity/certificates/rotate`）；新旧证书进入受控重叠期（默认建议 24h–72h 可配，站点策略为准），新证书首次握手后 `Active`，旧证书到期或主动吊销 | `TC-PKI-013` |
| 旧证书已过期 | 不得靠未认证 renew 续命；走管理员审批的恢复签发流程（重新核验操作者身份并重新 Enrollment 或受控重签） | `TC-PKI-014` |
| 主动吊销/泄露应急 | 凭证状态置 `Revoked`，新 TLS 连接立即拒绝；**主动断开**该凭证关联的存量 HTTPS 长连接与 DIMSE 关联（连接注册表按 `CredentialId`/`GatewayId` 索引），写审计并触发告警 | `TC-PKI-015` |
| Gateway 暂停/恢复 | Hospital Admin/Platform Admin 可软禁用 Gateway（停止新接收/承诺，历史数据与审计保留）；恢复后需重新鉴权检查 | `TC-PKI-016` |
| 到期告警 | 到期前按配置阈值（如 30/14/7 天）产生平台与租户告警（指标不带 PHI） | `TC-PKI-016` |

---

## 7. BYOS 对象存储与不可变对象模型

### 7.1 StorageProfile 与凭据

`StorageProfile` 字段：`storageProfileId`、`tenantId`（必填，**一个 Profile 只归属一个 Tenant**，不支持跨租户共享同一 Profile）、`name`、`providerType`（V1.0 Must：`S3`；预留 `AzureBlob`、`Gcs`）、`endpoint`（AWS 官方端点或 S3 兼容端点如 MinIO）、`region`、`bucketName`、`keyPrefix`（即 `profileKeyPrefix`）、`credentialSecretRef`（指向 KMS/外部 Secret Store/Vault 引用，**凭据与密钥不明文存数据库或 JSONB**）、`defaultForNewObjects`、`readEnabled`、`writeEnabled`、`lifecycleClass`、`status`。

权限规则：只有 Hospital Admin（本租户）或受控 Platform Admin 能配置/修改 `profileKeyPrefix`、Bucket、凭据引用。普通用户、Gateway 机器上下文、请求 Body/Query 均**不得提交或修改完整 ObjectKey**。平台运营方不能因托管平台而默认可读医院 BYOS 对象；跨租户/平台侧代运维读取必须走显式审批与临时最小权限授权并全量审计。

Provider 里程碑要求：M1 准出必须同时通过 **MinIO 自动化测试**与**真实 AWS S3 冒烟测试**（含版本化、权限隔离、加密/密钥、Multipart、SHA-256、ETag 非哈希验证）。Azure Blob / GCS 在架构接口预留；若医院试点选定其为实际 BYOS，则对应 Provider 必须在试点启用前的相应里程碑升为 `Must` 并完成真实云验证（Azure/GCS 目标最迟在其首次承载试点数据前验证，非试点目标可列 `Should` 于 M9 前按发布范围完成，不得把试点依赖拖到试点后）。

### 7.2 Canonical ObjectKey 与不可变性

```text
ObjectKey = {profileKeyPrefix}tenants/{tenantId}/objects/{objectId}
```

- `objectId` 为服务端生成的 UUID（与具体 SOP Instance 内部主键分离，不含 PHI，不含 PatientID/姓名/原始 AccessionNumber）。
- `profileKeyPrefix` 规则：为空字符串，或以 `/` 结尾且以字母数字起始的相对前缀（示例 `hospital-a/prod/`）；服务端拒绝包含 `..` 路径段、反斜杠 `\`、控制字符、连续斜杠歧义或首尾空白的前缀。拼接前统一规范化并校验最终 Key 落在该 Profile 允许的前缀与租户路径下。
- **对象不可变（Write-Once）**：不同内容绝不写入同一 `ObjectKey`；重传相同字节命中幂等则复用原 `StorageObject` 记录。BYOS Bucket 建议开启版本控制与默认加密，对象元数据记录 `bucket`、`objectKey`、`objectVersionId`（云返回版本号，若 Provider 不支持版本则记录内部固定版本标识并在 DCS/文档说明）、`byteSize`、`sha256`（十六进制小写规范化存储）、`etag`（仅作传输/条件请求参考，**ETag 不作内容哈希证明**）、`encryptionKeyId`、`encryptionAlgVersion`、`contentSha256Base64`（用于 RFC 9530 Digest）。
- **Storage Level 2 (Full) 与私有属性保留**：对象保存完整 DICOM 数据集（含私有属性与原始像素编码，不转码、不重压缩像素）。满足 DICOM Storage Commitment 对 Full 级存储的要求，同时承担对应访问控制与保留策略责任。

### 7.3 Canonical Part 10 字节与加密

- **Canonical 字节定义**：Gateway 在收到 C-STORE 并写入本地 Spool 时，一次性生成标准 PS3.10 文件字节（正确 File Meta 组 `0002`，传输语法与接收/规范化后保持一致且 File Meta Transfer Syntax UID 与实际编码一致，保留全部数据集属性含私有属性与原始像素数据，不重写像素、不转码）。**SHA-256 对这份最终写入 BYOS 的完全相同字节计算**。Cloud VNA 将接收到的字节流原样写入 BYOS（不重新序列化数据集、不增删属性），写后按流式哈希复核。
- **对象加密（双层）**：①传输加密 TLS 1.2+（优先 1.3）；②应用层信封加密与云侧静态加密配合——若启用应用层信封加密，数据加密密钥（DEK）由 KMS 数据密钥接口生成，密文 + `keyId` + 算法版本（如 AES-256-GCM）+ `nonce/tag` 记录于 `StorageObject`，AAD 绑定 `{tenantId}/{storageProfileId}/{objectId}` 防止密文跨租户/跨对象替换搬运；具体密钥材料只来自 KMS/Secret Store，严禁明文写入 JSONB。Provider 层 SSE-KMS/SSE-S3 也可作为基线配置，M1 在 Storage Profile 中明确加密模式（`SseKms` 或 `EnvelopeAesGcm`）并对所选模式做负向篡改测试。

---

## 8. 可靠入库、传输会话与 Manifest

> 详细字段、错误码与流程见 [入库专项 V1.2.1](CloudVNA_DICOM_Ingestion_Implementation_Plan_V1.2.0.md)。所有接口唯一前缀为 `/api/v1/gateway/*`，仅挂载于 `IngestionHost`，要求 HTTPS mTLS `GatewayTenantContext`。跨仓契约真源为 `contracts/openapi/` 与 `contracts/json-schema/`。

### 8.1 资源层级与语义

- **TransferSession（1:N Batch）**：某 Gateway 对某 `StudyInstanceUID` 的一次逻辑推送会话，初始状态 `Open`，关闭后 `Closed`。同一 Study 可有多个 Session（补传必须新建 Session）。
- **Batch（1:N Item）**：传输流控分块。Item 声明 `sopClassUid`、`sopInstanceUid`、`byteSize`、`sha256`（小写 hex，64 位）。Batch 在会话关闭时纳入冻结范围。
- **`gatewaySessionUid` / `batchId` / `sessionId` 区分**：URL 路径参数 `{sessionId}` 指服务端 `transferSessionId`（UUID），`{batchId}` 指服务端 Batch ID（UUID）；`gatewaySessionUid` 是请求体内 Gateway 本地会话标识（用于幂等与对账），三者禁止混用。

### 8.2 主契约 API 与状态码

| 方法与路径 | 请求要点 | 成功响应 | 关键失败状态码 |
|---|---|---|---|
| `POST /api/v1/gateway/transfer-sessions` | Header `Idempotency-Key`（作用域 `TenantId+GatewayId`）；Body `gatewaySessionUid`、`studyInstanceUid`、可选 `schemaVersion`/元信息 | `201` 新建 / `200` 幂等命中，返回 `transferSessionId`、`status=Open` | `400` 参数/UID 非法；`401/403` 证书无效或权限不符；`409` 同幂等键不同体；`429` 限流；`503` 暂不可用 |
| `POST /api/v1/gateway/transfer-sessions/{sessionId}/batches` | `Idempotency-Key`；Body 本批 `items[]`（`sopInstanceUid`、`sopClassUid`、`byteSize`、`sha256`） | `201` / `200` 幂等命中，返回 `batchId` | `400` 清单非法/重复项；`404` 会话不存在或不属于本 Gateway（防枚举）；`409` 会话已关闭或幂等键冲突 |
| `PUT /api/v1/gateway/transfer-sessions/{sessionId}/batches/{batchId}/instances/{sopInstanceUid}` | `Content-Type: application/octet-stream`；**必带** `Digest: sha-256=:<base64>:`（RFC 9530）；可选 `Idempotency-Key`；流式 Body 为规范 Part 10 字节 | `201` 新存回执 / `200` 同字节幂等命中，返回 `UploadReceipt` | `400` Digest 缺失/格式错、哈希或大小不符、非合法 PS3.10、UID 与路径不符；`404` 会话/批次不属于本 Gateway；`409` 会话已关闭或同 SOP UID 不同字节冲突；`413` 超出大小限制；`503` 暂不可用（带 `Retry-After`） |
| `POST /api/v1/gateway/transfer-sessions/{sessionId}/close` | `Idempotency-Key`；Body `closedBatchIds`（数组）**或** `closeAllBatches: true`（两者互斥，同传或都不传返回 `400`） | `200` 返回关闭回执（`status=Closed`、`closedAt`、冻结 `expectedSopCount` 与 `expectedSetSha256`）；重复同参关闭幂等返回同结果 | `400` 参数互斥/引用不存在批次/`ING_SESSION_EMPTY` 空期望集合；`409` 会话已关闭但关闭参数不同、`SESSION_CLOSE_CONFLICT` 批次未全覆盖或 `ING_SESSION_DRAINING` 在途上传未排空（可重试带 `Retry-After`）；`503` 暂不可用 |
| `GET /api/v1/gateway/transfer-sessions/{sessionId}` | 机器身份读取 | `200` 会话、批次计数、实例正交状态与失败原因摘要（运维/对账用） | `404` 不存在或非本 Gateway |
| `GET /api/v1/gateway/studies/{studyInstanceUid}/manifest` | 机器身份按当前上下文 Tenant 查询 | `200` 当前清单状态、`revision`、`isFinal`、`isComplete`、成功/待处理/失败计数及清单对象引用；`404` 尚无清单 | `404` 不存在或无权限 |
| `PUT /api/v1/gateway/commitment-intents/{transactionUid}` | Body `sessionId`（必须 `Closed`）、可选 `sopInstanceUids[]`（子集，默认该会话未承诺且无在途承诺的期望项）、可选 `expiresInSeconds` | `201` 新建 / `200` 同键同体幂等命中，返回 `transactionUid`、`intentStatus`（`Registered` 等）、`sopCount`、`sopSetSha256`、`expiresAt` | `400` UID 非法/重复或解析后集合为空（`SC_INTENT_EMPTY`）；`422` SOP 不属于会话期望集合（`SC_INTENT_SOP_NOT_IN_SESSION`）；`409` Session 未关闭（`INTENT_CONFLICT` + `subCode=SESSION_NOT_CLOSED`）或 Intent 冲突；`404` Session 不存在或不属本 Gateway |
| `GET /api/v1/gateway/commitment-intents/{transactionUid}` | 机器身份读取 | `200` 内部处理/通知状态与逐实例结果镜像（**仅运维对账，不驱动 SC 承诺状态**） | `404` 不存在 |

`UploadReceipt` 字段：`instanceRecordId`、`objectId`、`objectVersionId`、`byteSize`、`sha256`、`objectStatus`（成功落盘时为 `Available`）、`indexStatus`（通常为 `Pending`）、`commitmentStatus`（初始 `NotRequested`）、`receivedAt`。

- `UploadReceipt` 只证明**云端已接收、写入 BYOS 并完成大小/SHA-256/PS3.10/UID 校验**。
- 通用投递 `DELIVERED` / HTTP 200/201 **绝不等于 DICOM SC Committed**；Gateway 本地实例的 `Committed` 只能由验明身份且匹配活跃 `TransactionUID` 的 DIMSE `N-EVENT-REPORT` 驱动（见第 10 节）。

### 8.3 两阶段流式上传（不持长 DB 事务）

1. **阶段①（短 DB 事务）**：校验 mTLS 身份与 `GatewayTenantContext` → 锁定/读取 Session 并检查 `status == Open` 与批次归属 → 检查租户配额与实例大小上限 → 以唯一键 `(tenant_id, gateway_id, batch_id, sop_instance_uid)` 创建或读取幂等接收记录（若已 `Completed` 则直接比对哈希走幂等返回；若 `InProgress` 且持有效租约则返回 `409`/`503` 让客户端稍后重试，租约超时允许接管）并固定服务端 `objectId`。
2. **阶段②（DB 事务外）**：将请求流直接边读边算 SHA-256 与字节计数、边解析 PS3.10 File Meta 与 `SOPInstanceUID`/`SOPClassUID`（仅流式读元数据头与标签字典，不将像素装入内存；采用分块缓冲）写入目标 BYOS 对象（S3 Multipart 上传或暂存后以同一服务端 Key 提交），开启版本化/不可变条件。若长度不符、`Digest` 不符、UID 不符或非合法 PS3.10，立即 `AbortMultipartUpload`/清理临时对象并返回 `400`，不产生 `Available` 记录。
3. **阶段③（短 DB 事务）**：开启事务并 `SET LOCAL app.tenant_id` → 对幂等接收记录/Session 行加锁（`SELECT ... FOR UPDATE`）→ 复核 Session 仍为 `Open`、无同 SOP 冲突 → 原子写入 `StorageObject` + 完成 `IngestionInstance`（`objectStatus=Available`、`indexStatus=Pending`）+ 写入 PG `Outbox`（`InstanceObjectStored` 事件）+ 完成幂等记录 → 提交。
   - 若复核时发现 Session 已在阶段②期间关闭，或同 SOP UID 已存在不同内容，则本次对象不覆盖任何有效对象：记录冲突隔离（`ConflictQuarantined`，原有效对象保留不动）并回滚/不发布可用事件，返回 `409`；对应无引用对象由宽限期 GC 清理。
   - 若阶段③ DB 提交失败（如 PG 不可用），事务整体回滚（PG Outbox 也在 PG 内，**不存在“PG 故障时保留 PG Outbox”的说法**），向客户端返回 `503`（带 `Retry-After`）；BYOS 可能残留已写入但 DB 未引用的孤儿对象，由 Orphan GC 按“DB 无引用 **且** 对象年龄超过宽限期（默认 ≥ 24h 可配）”安全回收。
4. **返回**：提交成功后返回 `201`（或幂等命中 `200`）与 `UploadReceipt`。任何 5xx 下 Gateway 必须保留本地 Spool，不得删除本地唯一副本。

### 8.4 幂等、冲突与关闭并发

- HTTP `Idempotency-Key` 作用域为 `(tenant_id, gateway_id, endpoint_scope, idempotency_key)`，记录请求体规范化哈希：同键同体返回首次结果；同键不同体返回 `409`（错误码 `IDEMPOTENCY_KEY_REUSED`）。
- 实例业务幂等主键为 `(tenant_id, gateway_id, batch_id, sop_instance_uid)`；同内容重复上传返回原对象回执，不产生新对象。同 SOPInstanceUID 不同字节绝不静默覆盖原有效对象：标记冲突隔离并审计，交由对账/人工或明确的新版本业务策略处理（V1.0 默认不覆盖已接收有效对象）。
- `close` 与并发 `PUT` 通过同一 Session 行锁串行化：获得锁后复核 Session 状态。`close` 在持 Session 锁时若发现存在租约未过期的在途 `Receiving` 上传，**不关闭会话（Session 保持 `Open`，事务回滚）**，返回 `409 ING_SESSION_DRAINING`（`code="ING_SESSION_DRAINING"`、`retryable=true` 并带 `Retry-After` 响应头），让在途上传正常完成阶段③提交后由 Gateway 用同一 `Idempotency-Key` 稍后重试 `close`。一旦 `close` 成功提交（`Closed`），此后到达的 `PUT` 在阶段①即被拒绝（`409 SESSION_CLOSED`）；若存在已越过阶段①但租约已过期或被其他路径判定关闭后仍未提交阶段③的事务，阶段③复核发现已关闭 → 拒绝并隔离孤儿对象，绝不混入已冻结期望集合。空期望集合（无声明 SOP）的会话拒绝关闭并返回 `400 ING_SESSION_EMPTY`（防“0 实例完整检查”）。若传 `closedBatchIds` 未覆盖 Session 全部已创建批次或与已关闭参数不一致，返回 `409 SESSION_CLOSE_CONFLICT`（前者 `subCode="ING_UNCLOSED_BATCHES"`，后者 `subCode="CLOSE_PARAMS_MISMATCH"`）。
- `close` 冻结内容：期望 SOP 集合（会话内已成功接收及已声明批次的规则须明确：**V1.0 冻结的期望集合 = 会话内声明批次中的全部不重复 SOP Instance UID 集合**，未实际上传成功的声明项也会体现为缺失/失败，从而防止“声明了但没传完却显示完整”）、`expectedSopCount`、按排序后规范化 SOP UID 列表计算的 `expectedSetSha256`、`closedAt`。
  - 设计说明：冻结期望集合包含**已声明但未成功上传**的项，意味着缺传会阻止 `ManifestFinalized` 而进入异常终结或补传流程，这正是“防虚假完整”的核心保障。

### 8.5 正交状态维度（禁止揉成单一枚举）

| 维度 | 取值 | 推进者 |
|---|---|---|
| `objectStatus` | `Receiving`、`Verifying`、`Available`、`ConflictQuarantined`、`Failed` | Ingestion 上传流程 / Orphan 对账 |
| `indexStatus` | `Pending`、`Indexed`、`Failed` | DicomMetadata Index Worker（消费 PG Outbox） |
| `commitmentStatus`（实例级） | `NotRequested`、`Requested`、`Verifying`、`Committed`、`Failed` | Storage Commitment 模块（基于 SC 事务与验证结果；Gateway 本地状态另由其自身 SCU 状态机维护） |

检索与 WADO/Q/R 的数据可见条件统一为：**`objectStatus == Available` 且 `indexStatus == Indexed`**（且通过用户/主体权限过滤）。未完成索引或对象未验证可用的记录不可被检索出来下载。

### 8.6 `StudyTransferClosed` 应用层事件

- 触发点：会话 `close` 在数据库事务内写 Outbox，事件类型 `StudyTransferClosed`，`schemaVersion = "1.0"`。
- Payload 字段：`eventId`、`occurredAt`、`tenantId`、`gatewayId`、`studyInstanceUid`、`transferSessionId`、`batchIds[]`、`expectedSopCount`、`expectedSetSha256`、`schemaVersion`。
- **语义红线**：该事件只表示“**指定 Gateway 的一个传输会话已关闭，且以下声明集合被冻结**”。它**绝不代表** DICOM 标准 Study 已完整、医院 PACS 不会再产生新实例、或临床诊断意义上的检查完整。UI、API、告警文案不得写“Study 已完整”而只能写“会话已关闭/清单待收敛”等准确措辞。

### 8.7 Manifest 状态机与唯一严格成功终结态

| Manifest 状态 | `isFinal` | `isComplete` | 进入条件与含义 |
|---|---|---|---|
| `TransferOpen` | `false` | `false` | 会话仍 `Open` 或尚无关闭事件；可展示已接收/已索引/已承诺计数 |
| `TransferClosed` | `false` | `false` | 会话已 `Closed`，期望集合已冻结，SC 尚未全部发起或尚未全部收敛 |
| `CommittedSnapshot` | `false` | `false` | 某次 SC 结果回报后的中间快照（`isFinal=false`），明确列出已承诺数、待处理数、失败数；**不得宣称完整**，也不作最终快照名使用混淆——它是非最终快照标识，仅用于审计轨迹快照记录，当前清单指针仍停留在 `TransferClosed` 直至最终收敛 |
| `ManifestFinalized` | `true` | `true` | **唯一严格成功终结态**：关联会话已 `Closed`；冻结期望集合**非空**；期望集合中 **100%** 实例满足 `objectStatus=Available` + `indexStatus=Indexed` + DICOM SC 承诺成功（属于已发出的 `EventTypeID=1` 全部成功结果，或 `EventTypeID=2` 中 `Referenced SOP Sequence` 列出的成功项，且对应 SC 执行单 `notificationStatus=Reported` 已获 Gateway `0x0000` 确认）；不可变 Manifest JSON 对象已写入该 Tenant BYOS 且其 `sha256` 落库，DB 当前指针原子切换（乐观锁 `revision`） |
| `ClosedWithExceptions` | `true` | `false` | 会话已关闭且重试耗尽或经授权人工终止，未满足 100% 成功条件；生成不可变异常清单对象（列出每个缺失/失败 SOP UID 与标准 Failure Reason/内部原因），写入 BYOS 并落哈希，**绝不计入完整完成**。后续补传走**新 Session** 收敛后产生新 `revision` 的清单记录（原异常终结快照作为历史版本保留） |

关于 `CommittedSnapshot` 的实现约束：为避免“中间态被误当终态”，运行期**当前状态字段**只在 `TransferOpen`、`TransferClosed`、`ManifestFinalized`、`ClosedWithExceptions` 四态迁移；中间快照若落审计/历史表，状态值记为 `Snapshot` 并强制 `isFinal=false`，不更新当前指针。示例自检：**期望 120 个实例、仅 118 个承诺成功（2 个失败或缺失）时，严禁标记 `ManifestFinalized`**，只能保持 `TransferClosed`（重试中）或终结为 `ClosedWithExceptions`。

Manifest 对象内容与生成：包含 `tenantId`（内部标识，导出清单对外分享前脱敏）、`studyInstanceUid`、`transferSessionId`（若跨多 Session 聚合可列出关联 Session 列表并逐一满足关闭条件，V1.0 以单会话 Manifest 为 Must、多会话聚合规则为显式版本化快照输入）、`revision`、`state`、`isFinal`、`isComplete`、`expectedSopCount`、`expectedSetSha256`、按 `sopInstanceUid` 排序的实例数组（含 `sopClassUid`、`sha256`、`byteSize`、`objectVersionId`、`indexStatus`、`commitmentStatus`、`scTransactionUid`、`failureReason`）、生成时间、生成器版本。清单文件写入路径为同租户不可变 Key 规则下的清单专用前缀（同样走服务端 `objectId` 与哈希校验），DB 以 `(tenant_id, study_instance_uid, transfer_session_id, revision)` 唯一约束和乐观锁并发控制。

---

## 9. PostgreSQL Outbox / Inbox、后台任务与一致性

### 9.1 纯 PG Outbox（V1.0 无消息 Broker）

- 业务事务提交业务表变更与 `events.outbox` 行（同一数据库、同一物理事务）。Outbox 字段：`event_id`（UUID PK）、`tenant_id`、`aggregate_type`、`aggregate_id`、`event_type`、`schema_version`、`payload`（JSONB）、`payload_sha256`、`correlation_id`、`occurred_at`、`available_at`、`locked_by`、`locked_until`、`attempt_count`、`status`（`Pending`/`Dispatched`/`Failed`/`DeadLetter`）。
- `WorkerHost` 使用 `FOR UPDATE SKIP LOCKED` 批量领取到期任务并设置短租约（`locked_until`），崩溃后租约过期由其他 Worker 接管（至少一次投递语义）。消费者必须幂等：以 `events.inbox`（`(consumer_name, event_id)` 唯一键）记录已消费事件，业务副作用与 Inbox 插入同事务提交。
- 内部投递优先采用**数据库内直接派发/领域处理器路由**（PG Outbox → 内部 Handler 或进程内 Job 队列持久化表），不把“发送到外部 Broker”作为索引、SC 或 Manifest 正确性的前置条件。重试采用带抖动指数退避，超过最大次数进入 `DeadLetter`，提供受权限控制的运维重放入口（重放也记审计）。
- 后台任务（索引、SC 验证、Manifest 聚合、Orphan GC、导出、生命周期）统一从持久化 Job 表恢复 `tenant_id` 并在每事务内 `SET LOCAL app.tenant_id`；跨租户批扫描只允许专用平台系统连接池按“先枚举活跃 TenantId 列表、再逐租户以独立事务处理”的方式执行，严禁无租户上下文直接全表更新租户业务行。

### 9.2 Orphan GC、对账与无静默丢失

- **Orphan 定义**：BYOS 中存在而 `StorageObject` 表无引用（或接收事务回滚）的对象。Orphan GC 列出 Bucket 前缀对象并与 DB 引用做差集，仅当 `lastModified` 早于 `now - orphanGracePeriod`（默认 24h，必须大于最长上传会话/事务超时）才删除；有版本控制的桶只清理对应孤儿版本且先记录审计与清单。受法律保全或 `Lifecycle` 保留标记的对象永不进入自动 GC。
- **反向对账（DB→BYOS）**：定期抽样/全量核对 `Available` 记录的 Bucket/Key/VersionId/Size 存在性；发现对象缺失立即将 `objectStatus` 标为异常阻断检索（不得继续宣称可用），产生 P1 级运维告警并按备份/Spool 恢复流程处置。
- **PG 故障期间**：Gateway 保留 Spool 并按 `503 + Retry-After` 退避重试；Cloud VNA 不做“内存队列先收下、稍后补库”的虚假接收承诺。

---

## 10. Storage Commitment（PS3.4 Annex J）精确设计

> 完整规范表、状态机、网络拓扑与测试矩阵见 [Storage Commitment 专项 V1.2.1](CloudVNA_Storage_Commitment_Design_V1.2.0.md)。

### 10.1 SOP Class、Role Selection 与扩展协商

- Storage Commitment Push Model SOP Class UID：`1.2.840.10008.1.20.1`；Storage Commitment Push Model 的 well-known SOP Instance UID：`1.2.840.10008.1.20.1.1`。
- **Role Selection（PS3.4 J.2.1）必须支持**，且须区分“Association Requestor/Acceptor”与“Storage Commitment 服务类 SCU/SCP 角色”（AC 中的位表示 **Acceptor 是否同意 Requestor 承担对应服务类角色**）：
  - 正向关联（Gateway 为 Association Requestor）：Gateway 在 RQ 中发 `(SCU-role=1, SCP-role=0)` 请求自己承担服务类 SCU 角色发 N-ACTION；Cloud VNA（Acceptor）在 AC 中回 `(SCU-role=1, SCP-role=0)` 表示同意 Requestor 当服务类 SCU（Cloud VNA 自己当服务类 SCP 收 N-ACTION）。
  - 反向新关联（Cloud VNA 为 Association Requestor，发送 N-EVENT-REPORT RQ）：Cloud VNA 在 RQ 中发 `(SCU-role=0, SCP-role=1)` 请求自己承担服务类 SCP 角色；Gateway（Acceptor）必须在 AC 中回 `(SCU-role=0, SCP-role=1)`（其中 `SCP-role=1` 表示同意 Requestor 承担服务类 SCP）。Cloud VNA **仅当收到 AC 的 `SCP-role == 1` 时**才允许发送 N-EVENT-REPORT（详见 10.4 与 [SC 专项 §2.2](CloudVNA_Storage_Commitment_Design_V1.2.0.md)）。
  - **SOP Class Extended Negotiation 禁止用于本服务**（J.2.1 明确不允许），也不依赖 Extended Negotiation 表达承诺级别参数。

### 10.2 N-ACTION 精确约束（J.3.2）

| 位置 | 字段 / Tag | 规则 |
|---|---|---|
| Command Set | Action Type ID `(0000,1008)` | 固定 `1`（US，在 **Command Set** 中，不在 dataset）；Requested SOP Class UID `(0000,0003)` = `1.2.840.10008.1.20.1`；Requested SOP Instance UID `(0000,1001)` = `1.2.840.10008.1.20.1.1` |
| Dataset（Mandatory Type 1） | Transaction UID `(0008,1195)`（UI，Type 1） | 非空合法 UID；同一 SCP 内未终结事务唯一；生命周期见 10.5 |
| Dataset（Mandatory Type 1） | Referenced SOP Sequence `(0008,1199)`（SQ，Type 1） | 至少 1 项；项内 `Referenced SOP Class UID (0008,1150)`（UI，Type 1）、`Referenced SOP Instance UID (0008,1155)`（UI，Type 1） |
| Dataset（Type 3，V1.0 省略） | Storage Media File-Set ID `(0088,0130)` / UID `(0088,0140)` | V1.0 **不发送、不声明支持介质文件集定位**；只要属性出现（顶层或项内，无论值是否为空）即返回失败 RSP（`0x0114`）并在 DCS 写明，避免序列内外同层歧义 |
| 禁止字段 | 退役的 `Referenced Performed Procedure Step Sequence (Retired)` `(0008,1111)` 等非标准/退役字段 | 不发送，收到即拒（`0x0114`）；同一 SOP Instance 在一次请求的 `(0008,1199)` 中**只能出现一次**，重复即判定请求非法（`0x0115`） |

- N-ACTION 接收处理顺序：①DIMSE TLS 客户端证书验证（链/有效期/EKU/吊销）并按 SHA-256 指纹查有效 `GatewayCredential` → 得 `GatewayId`/`TenantId`；②校验 Calling AE 与该 Gateway 绑定的 SC Calling AE 匹配；③校验命令字段、dataset Type 1/重复项/参数合法性；④按 `TransactionUID` 查有效 `CommitmentIntent`（`PUT /commitment-intents/{transactionUid}` 预登记），要求 Intent 所属 `GatewayId` 与 TLS 身份一致、关联 Session 已 `Closed`、N-ACTION 的 SOP 集合与有效 Intent 集合**完全相等**（SOP Instance UID 集合一致且无额外/缺失项，SOP Class UID 与实例索引一致）。
- 任一前置或业务校验失败：返回非成功 N-ACTION RSP（`Status (0000,0900)` 采用 PS3.7 通用 N-ACTION 状态码，映射表在专项与 DCS 固定）：SOP Class 非 `1.2.840.10008.1.20.1` → `0x0118`；SOP Instance 非 well-known `1.2.840.10008.1.20.1.1`（Class/Instance 冲突）→ `0x0119`；Action Type 非 `1` → `0x0123`；含不支持的参数属性（`(0088,0130)`/`(0088,0140)`/`(0008,1111)` 等）→ `0x0114`；参数值非法（空序列、重复 SOP、UID 语法错、与 Intent 集合不等、Intent 已过期/已消费）→ `0x0115`；身份/归属未授权（如跨 Gateway 认领）→ `0x0124`；超实例数/资源上限 → `0x0213`（或 `0x0115`）；内部处理异常 → `0x0110`；DIMSE 重复调用 → `0x0210`。**不进入处理、不持久化为活跃执行单**（失败前置校验不消费 Intent）；调用方不得将该 `TransactionUID` 复用于其他事务。注意：`0x0122` 等是 N-EVENT-REPORT 数据集中 `Failure Reason (0008,1197)` 的取值，**不得**当作 N-ACTION-RSP 的 `Status` 使用。`Error Comment (0000,0902)` 若携带，仅允许 ≤64 字节可打印 ASCII 且不含 PHI/UID。
- 全部通过：在单事务内持久化 SC 事务与逐实例项（含与冻结期望集合/对象引用的绑定），将对应实例 `commitmentStatus` 置 `Requested`，返回 N-ACTION 成功 RSP（`0x0000`）。**N-ACTION 成功仅表示请求被接受处理，不表示任何实例已 Committed。**

### 10.3 N-EVENT-REPORT 精确约束（J.3.3，Table J.3-2）

命令字段（Command Set）：`Command Field (0000,0100)` = `0x0100`（N-EVENT-REPORT-RQ）/ `0x8100`（N-EVENT-REPORT-RSP）；`Message ID (0000,0110)` 由请求方分配，RSP 以 `Message ID Being Responded To (0000,0120)` 回指；N-EVENT-REPORT 属 N 类操作，命令集使用 **`Affected SOP Class UID (0000,0002)` = `1.2.840.10008.1.20.1`** 与 **`Affected SOP Instance UID (0000,1000)` = `1.2.840.10008.1.20.1.1`**（**不使用** N-ACTION 专用的 `Requested` `(0000,0003)`/`(0000,1001)`）；`Event Type ID (0000,1002)`（VR US）位于 **Command Set**，取值 `1` 或 `2`；`Command Data Set Type (0000,0800)` 对 RQ 有数据集时为 `!= 0x0101`（V1.0 编码固定 `0x0102`），RSP 无数据集固定 `0x0101`；RSP `Status (0000,0900)`（US），成功为 `0x0000`。

| 场景 | EventTypeID `(0000,1002)` | Dataset 字段与 Type | 序列一致性规则 |
|---|---|---|---|
| 全部成功 | `1` | `Transaction UID (0008,1195)`（Type 1）；`Referenced SOP Sequence (0008,1199)`（Type 1，列全部成功项，每项含 `0008,1150`/`0008,1155`） | 成功序列 = 原请求全集；**不得含** `Failed SOP Sequence` |
| 存在失败（含部分成功、全部失败） | `2` | `Transaction UID (0008,1195)`（Type 1）；`Failed SOP Sequence (0008,1198)`（**Type 1**）；`Referenced SOP Sequence (0008,1199)`（**Type 1C**） | `Failed SOP Sequence` 每项含 `0008,1150`/`0008,1155`/`Failure Reason (0008,1197)`（均 Type 1；`Failure Reason` 的 VR 为 `US` 二进制无符号 16 位整数，本文以十六进制字面量书写码值）；当成功项 ≥ 1 时 `Referenced SOP Sequence` **必填且只列成功项**，当成功项 = 0 时**必须省略整个属性**（Type 1C 条件，禁止 0 长空序列占位）；两序列并集必须恰好等于原请求全集且互不重叠 |

Failure Reason `(0008,1197)`（US，标准十六进制编码）映射原则（具体语义按 PS3.4 与 CP2442 核对后在 DCS 固定）：

| 内部失败原因 | Failure Reason（US，文档十六进制表示） | 含义 |
|---|---|---|
| 对象在 BYOS 不存在 / 版本不符且无法恢复 | `0x0112` | No such object instance |
| 对象已接收但字节/SHA-256/PS3.10 核验失败、处理异常 | `0x0110` | Processing failure |
| SOP Class 不受 SCP 支持或不在允许清单 | `0x0122` | Referenced SOP Class not supported |
| BYOS 容量/配额或平台资源限制导致无法完成存储验证 | `0x0213` | Resource limitation |
| SOP Class UID 与 Instance UID 冲突 / 数据集类实例不匹配 | `0x0119` | Class/Instance conflict |

SC 验证内容（承诺前必须执行）：读取 `StorageObject` 实际指向的 BYOS 对象（匹配记录的 `objectVersionId` 或做版本固定读取），核对流式读取字节数、`SHA-256` 与接收哈希一致、可读且仍满足完整保存（Storage Level 2 Full）要求；结合元数据索引状态推进内部验证，但**SC 承诺针对存储本身**，其承诺条件是 SCP 已完成持久化与完整性核验并可按声明机制提供检索；`ManifestFinalized` 才额外强制要求 `indexStatus=Indexed`。若对象不存在、内容哈希不符、BYOS 读取失败或 SOP Class 不受支持，一律不得放入成功序列。SCP 承诺保留期限、删除条件、持久性、容量与检索特征在 SCP DCS 中如实声明，禁止“永久保存、100% 不丢失”虚假承诺。

### 10.4 反向 Association 发送 N-EVENT-REPORT（V1.0 固定策略）

- **SCP 必须能跨 Association 发送 N-EVENT-REPORT，SCU 必须能跨 Association 接收**（PS3.4 J.3.3.1/J.3.3.2）。V1.0 产品配置**固定使用独立新建反向 Association**，不在原 N-ACTION Association 上同步返回结果，以支持批量异步验证与跨连接可靠性；标准 SCU 亦可在 N-ACTION 后释放原关联。
- 反向 Association 参数（已通过 dcm4che `SendStgCmtResult.java` 实现交叉印证 `new RoleSelection(UID.StorageCommitmentPushModel, false, true)`）：
  - Cloud VNA（SCP）作为**新 Association 的 Association Requestor**，但在 Storage Commitment 服务类中承担 **SCP 角色**发 N-EVENT-REPORT RQ；对端为预登记的 Gateway 回调 AE（Association Acceptor，承担 Storage Commitment **服务类 SCU 角色**接收 N-EVENT-REPORT）。
  - Role Selection 项 SOP Class UID = `1.2.840.10008.1.20.1`，请求值 **`SCU-role = 0, SCP-role = 1`**（表示在 Storage Commitment 服务类中本方承担 SCP 角色、对方承担 SCU 角色；**不是 DIMSE PDU 消息方向的 Requestor/Acceptor 角色**，不得写反）。
  - `Calling AE Title` = Cloud VNA 预登记的 SC SCP AE（向 Gateway 公布并在 Gateway 侧白名单配置）；`Called AE Title` = Gateway 注册的回调 AE Title。
  - 注意 PS3.8 中 AC 的 Role Selection 位表示“Acceptor 是否同意 **Requestor** 承担该角色”：Gateway 作为 Acceptor 在 AC 中返回 `SCP-role = 1`（且 `SCU-role = 0`）表示同意 Requestor（Cloud VNA）承担 SC 服务类 SCP 角色、Gateway 自己承担 SC 服务类 SCU 角色接收 N-EVENT-REPORT。只有收到该 AC 对应 `SCP-role` 位 = 1 后，Cloud VNA 才允许发送 N-EVENT-REPORT；若 Role Selection 被拒、被忽略或协商失败，不得强行发送，标记录入重试并告警（正向关联对应：Gateway 作为 Requestor 发 RQ `(SCU-role=1, SCP-role=0)`，Cloud VNA 在 AC 回应 `(SCU-role=1, SCP-role=0)`）。
- **DIMSE 双向 TLS 身份**：
  - Cloud VNA → Gateway 反向连接：双方使用独立 DICOM TLS 证书（PS3.15 安全配置，协议 TLS 1.2+、密码套件与证书配置基线 M0 冻结）。Gateway 作为 TLS Server/Acceptor 必须校验 Cloud VNA 对端证书链/指纹 == 该 Gateway 登记的 Cloud VNA SC SCP 证书指纹，并校验 `Calling AE == 预登记 CloudVNA AE` 且 AC 角色接受；Cloud VNA 校验对端证书/指纹 == 该站点登记的 Gateway SC 回调证书指纹，防止伪造 SCP 接收或伪造回调。
  - N-ACTION 正向连接：Cloud VNA（Acceptor）校验客户端证书指纹 == 有效 `GatewayCredential` 且 Calling AE 与 Gateway 绑定 AE 匹配。
  - 证书吊销或 Gateway 停用时，主动断开存量 DIMSE 关联并拒绝新关联。

### 10.5 Transaction UID 生命周期与结果通知状态

- **唯一规范结果通道**：DICOM `N-EVENT-REPORT`。`GET /commitment-intents/{transactionUid}` 返回的状态镜像仅供 Gateway 运维界面/对账参考，**不能据此将本地实例标记为 SC Committed**。
- `TransactionUID` 生命周期红线（J.3.2.1）：
  1. 收到**非成功 N-ACTION RSP** 后，SCP 不处理该请求，该 `TransactionUID` **立即失效，不得复用于其他事务**。
  2. SCP **发出 N-EVENT-REPORT 后**，该 `TransactionUID` 对本次事务即完成使命、不得复用于新的事务请求（SCU 不得拿旧 UID 再发新 N-ACTION；SCP 内部以 `(TransactionUID, 持久化结果哈希)` 识别传输层重发，绝不当作新事务受理）。
  3. Gateway 发送 N-ACTION 超时/断连导致结果未知时，**先通过运维查询接口或幂等状态核对确认是否已建立事务**，不得盲目用同一 UID 携带不同清单重发；重传策略在 DCS 声明（默认：超时后查询；若确认 SCP 未受理且未回成功 RSP，重试仍须使用全新生成并预登记的 `TransactionUID`，避免与已受理事务歧义冲突——UID 永不跨不同事务复用）。

内部结果通知状态（`StorageCommitment` 模块 `notificationStatus`，不混入实例 `commitmentStatus`）：

`PendingValidation`（待验证） → `Validated`（验证完成、结果集已冻结，内部聚合结论 `AllCommitted` 或 `FailuresExist`） → `NotifyPending`（待通知） → `NotifyRetrying`（重试中） → `Reported`（已收到成功 `0x0000` N-EVENT-REPORT RSP，停止重试）。

- **传输重试规则**：在未收到成功 `0x0000` N-EVENT-REPORT RSP 前，只允许重发**完全相同的持久化结果内容**（同一 `TransactionUID`、同一 EventTypeID、同一成功/失败序列与 Failure Reason，新的 DIMSE Message ID 属于关联内命令标识；不得修改成功/失败清单）。收到 `0x0000` RSP 后标记 `Reported` 并停止重试；收到非 `0x0000` 或超时按退避策略重试同一结果并告警。
- **废止状态**：删除非标准状态名 `Acknowledged`；文档、代码枚举、数据库约束与指标标签统一使用 `Reported`。
- **Gateway 侧 SCU 落地规则**：收到 N-EVENT-REPORT 后先验证对端 TLS 身份 + Calling AE + AC Role Selection + `TransactionUID` 匹配本地持久化的活跃事务 + 序列非重叠与全集一致性校验。EventType `1` → 该事务全部请求实例本地标 `Committed`；EventType `2` → **仅**将 `Referenced SOP Sequence` 中的实例标 `Committed`，将 `Failed SOP Sequence` 中实例标 `Failed` 并记录 `FailureReason`。处理结果持久化后回 `0x0000` RSP；若本地持久化失败则回非成功 RSP 以便 SCP 重发，绝不回成功却丢状态。重复收到相同已处理结果幂等返回 `0x0000` 不重复变更状态；未知/过期 TransactionUID 进入隔离告警并回适当非成功/拒绝响应（策略在 DCS 声明）。

### 10.6 DCS（Conformance Statement / J.3.6）与 G-SC-SITE 门禁

- **SCU DCS**（Gateway 侧输出）写明：何时发起 N-ACTION（对象上传完成且会话关闭、Intent 预登记成功后）、请求的 SOP Class 范围（明确列出支持的 SOP Class UID 白名单策略）、`TransactionUID` 生成与有效期/重传策略、**本地 Spool 副本删除条件**、收到成功（EventType 1 与 EventType 2 部分成功）/失败响应后的行为与人工介入入口。
- **SCP DCS**（Cloud VNA 侧输出）写明：收到 N-ACTION 的行为与前置校验（会话关闭/Intent/集合匹配）、承诺级别参数（存储持久性机制与级别、备份策略、删除条件与最短保留宽限期、容量与配额限制、是否易失——BYOS 持久化非易失但受生命周期与保留策略约束，不承诺无限期永久）、检索机制与特征（DICOMweb WADO-RS `/dicomweb/...` 与/或 Cloud Q/R Retrieve AE，含平均/最大检索延迟目标与生效条件）。
- **Retrieve AE 省略红线**：在没有真实可用且已验证的 DICOM Retrieve AE 时，SCP DCS 与 N-EVENT-REPORT/元数据中**必须省略** Retrieve AE Title `(0008,0054)`，绝不填写一个连不通的占位 AE Title。若 G-SC-SITE 声明了 Retrieve AE，则该 AE 必须在门禁前实测可检索到已承诺对象。
- **两道门禁分离**：
  - **M4 里程碑准出（`X4`）**：验证 SC 协议/密码学身份/状态机/持久化/重试/跨实现互操作（fo-dicom 双向 + DCMTK 3.6.6 或 dcm4che 独立实现交叉验证）以及内部对象可取与 DCS 文本完整性（跨实现互操作由 fo-dicom 双向 + dcm4che 独立实现交叉验证承担；DCMTK 3.6.6 仅用于 `echoscu` 预检、`storescu`/`storescp` 辅助与 `dcmdump` 核查——本机 DCMTK 3.6.6 **未安装 `stgcmts`** 且 `storescp` 不支持 SC 承诺，严禁虚构 DCMTK SC 互操作证据）；此时仅证明技术与协议闭环，不自动放行医院生产对外承诺。
  - **G-SC-SITE（站点生产 SC 启用门禁，统一在 M6 MVP 门禁检查放行规则）**：某医院站点要生产启用 SC 承诺对外语义，必须同时满足：①SCP 的 WADO-RS 或经批准的 DICOM Retrieve 检索路径已对该站点实测可用；②SCP DCS 已发布且与实现一致（含保留/删除/检索参数，若有 Retrieve AE 则实测通过）；③该站点回调网络路径（VPN/专线/隧道/ACL）与双向 DICOM TLS 证书、mTLS PoC/连通预检、反向 Association Role Selection 实测通过；④`X4` 已通过且无 P0/P1 缺陷。未完成 `G-SC-SITE` 的站点，SC 功能只能处于预演/关闭状态，界面与文档不得宣称该站点已具备生产 Storage Commitment 能力。

---

## 11. 检索、管理门户与 DICOMweb（PS3.18 `2026e`）

### 11.1 管理检索与授权下载（M5）

- REST API（`ApiHost`，用户 Bearer/OIDC 会话）提供 Study/Series/Instance/Device 检索：支持 `StudyDate`/`StudyDateTime` 范围、`Modality`、`AccessionNumber`、`PatientID`（仅精确匹配或受权限控制的检索，权限与审计记录）、`StudyDescription`、`Manufacturer`、`ManufacturerModelName`、`StationName` 等参数；强制分页（`limit`/`offset` 或游标，最大页大小服务端封顶）、白名单排序字段、全部查询参数化并带 `tenant_id` 过滤。
- 检索结果必须满足第 8.5 节可见性规则；响应按角色最小化返回 PHI（如 Auditor 默认只返回脱敏统计与非 PHI 字段）。
- 授权下载（单实例/批量 ZIP 流式打包）在 `ApiHost` 执行权限检查与审计，从 BYOS 流式读取生成下载流；不向浏览器暴露 BYOS AccessKey/Secret，预签名 URL 仅在严格限定单对象、短 TTL、绑定当前租户且有明确产品决策时使用（默认走应用代理流式下载，避免预签名 URL 外泄与跨域凭证问题）。

### 11.2 DICOMweb 基线版本与符合性声明原则

基线锁定 PS3.18 `2026e`。Cloud VNA 的 `DICOMweb` 符合性声明（Conformance Statement）必须逐项按**实际开放的路由、方法与媒体类型**声明；若宣称完整支持 QIDO-RS 或 WADO-RS Retrieve 服务，必须覆盖对应表中的 **M（Mandatory）** 资源与 **R（Required）/D（Default）** 项，不得只写“面向 OHIF 的简化接口”却宣称完整标准符合性。所有响应只返回 `objectStatus=Available && indexStatus=Indexed` 且属于当前 `TenantId` 的对象；无权限或不存在的资源 ID 默认统一返回 `404`（防枚举）并写审计日志（安全事件用受控关联 ID，不在日志正文写未脱敏 PHI）。

### 11.3 Capabilities 与 QIDO-RS 矩阵

- **Retrieve Capabilities**：`OPTIONS {BaseURI}`（示例 `OPTIONS /dicomweb/`）。返回 `200`，Body 为 PS3.18 Annex H Capabilities Description（媒体类型 `application/vnd.sun.wadl+xml` 或 `application/json`，按请求 `Accept` 协商；**不是 `application/dicom+json`，也不是 `GET /dicomweb/capabilities`**）。Capabilities 内容必须如实反映实际启用的资源、媒体类型与 STOW 是否开放。
- **QIDO-RS Native 6 个 M 资源**（PS3.18 10.6.1，全部必须实现）：
  1. `GET /dicomweb/studies`
  2. `GET /dicomweb/series`
  3. `GET /dicomweb/instances`
  4. `GET /dicomweb/studies/{study}` 的子资源之外必须实现的 relational 路由：`GET /dicomweb/studies/{study}/series`
  5. `GET /dicomweb/studies/{study}/instances`（relational Instance 查询，最易遗漏，必须实现）
  6. `GET /dicomweb/studies/{study}/series/{series}/instances`
  - 返回码：`200`（有匹配结果）、`204`（查询合法但无匹配结果，按标准约定；`202` 不用于同步查询）、`400`（查询语法非法）、`401`/`404`（未认证/无权限防枚举）。
  - 响应媒体类型：`application/dicom+json`（Default，Annex F **顶层数组**，无业务自定义包装对象包裹）与 `multipart/related; type="application/dicom+xml"`（Required，须支持）及标准支持的 XML 变体按声明执行；QIDO 属性集合与 `includefield`、`limit`/`offset` 按 10.6 实现并在 DCS 声明。

### 11.4 WADO-RS 资源与 Rendered 矩阵（Table 10.3-2 与 8.7.4）

Retrieve 路径资源（`{BaseURI}` = `/dicomweb`）：

| 资源类别 | 路径模板 | 要求级别与基线 |
|---|---|---|
| Study | `GET /dicomweb/studies/{study}` | M |
| Series | `GET /dicomweb/studies/{study}/series/{series}` | M |
| Instance | `GET /dicomweb/studies/{study}/series/{series}/instances/{instance}` | M |
| Study Metadata | `GET /dicomweb/studies/{study}/metadata` | M |
| Series Metadata | `GET /dicomweb/studies/{study}/series/{series}/metadata` | M |
| Instance Metadata | `GET /dicomweb/studies/{study}/series/{series}/instances/{instance}/metadata` | M |
| Bulk Data | `GET {bulkdataURI}`（实际路径为服务端生成的受控不透明路径，如 `/dicomweb/bulkdata/{opaqueToken}` 或对象内标准 bulkdata 路径，不可由客户端任意指定内部文件路径） | M |
| Frames | `GET /dicomweb/studies/{study}/series/{series}/instances/{instance}/frames/{frames}` | M（声明支持的媒体类型按帧媒体类型表） |
| Rendered Study | `GET /dicomweb/studies/{study}/rendered` | 按 Table 10.3-2 M（支持状态与媒体类型按 8.7.4） |
| Rendered Series | `GET /dicomweb/studies/{study}/series/{series}/rendered` | 按 Table 10.3-2 M（同上） |
| Rendered Instance | `GET /dicomweb/studies/{study}/series/{series}/instances/{instance}/rendered` | 按 Table 10.3-2 M（同上） |
| Rendered Frames | `GET /dicomweb/studies/{study}/series/{series}/instances/{instance}/frames/{frames}/rendered` | 按 Table 10.3-2 M（同上） |

- **非 Rendered 媒体类型要求**（Table 10.4.4-1 等）：
  - Instance / Series / Study 实例集：至少 `multipart/related; type="application/dicom"`（Default）与 `multipart/related; type="application/octet-stream"`（Required）；注意 PS3.18 对压缩/未压缩 Transfer Syntax 组合的约束在实现与 DCS 中逐项声明。帧（Frames）支持声明的 `application/octet-stream` 及 `image/jpeg` 等压缩帧媒体类型按实际解码能力声明（Rendered 与原始帧不得混淆）。
  - Metadata：`application/dicom+json`（Default，顶层数组或按对应 Metadata 资源规范形态）与 `multipart/related; type="application/dicom+xml"`（Required）。
  - BulkData：`application/octet-stream`（`multipart/related; type="application/octet-stream"` 按标准规定）。
- **Rendered 媒体类型表（PS3.18 8.7.4，`URI` 列 = `/rendered` 路径支持，`REST` 列 = `Accept` 头触发；`D` = Default 支持，`R` = Required 必选，`O` = Optional 可选）**：

| 类别 | 媒体类型 | `URI`（`/rendered` 路径） | `REST`（`Accept` 头） | Cloud VNA V1.0 承诺 |
|---|---|---|---|---|
| Single Frame Image | `image/jpeg` | D | D | Must（默认实现，`D/D`） |
| Single Frame Image | `image/gif` | O | R | Should（按 `R` 要求实现或按标准符合性声明如实调整，未实现时不得宣称该 Accept 符合） |
| Single Frame Image | `image/png` | O | R | Should（同上，`R/R` 对齐标准必选接受触发） |
| Text | `text/html` | D | D | Must（对文本对象/可渲染对象提供 `D/D`，不支持文本渲染的对象返回标准规定错误码） |
| Text | `text/plain` | R | R | Must（`R/R`） |
| Text | `text/xml` | O | R | Should（`R` 列为 R，纳入 M6 实现核验范围） |
| Multi-frame / Video | 对应视频/多帧媒体类型 | O | O | Could / Won’t-this-milestone（M6 不声明视频编码渲染符合性） |

> 实施规则：上表“Should”中 `REST` 列为 `R` 的媒体类型（`image/gif`、`image/png`、`text/xml` 在 `R` 列标记为 R）在宣称完整 Rendered 符合性前必须按标准原文核对类别归属（单帧图像 vs 多帧 vs 文本的适用范围）并优先实现；若经 M0/M6 标准符合性评审确认某项仅适用于特定对象类别或不纳入声明，必须在 DICOMweb Conformance Statement 与 `OPTIONS` Capabilities 中一致体现，严禁声称支持却在运行时返回不支持。M6 门禁以“声明的矩阵 = `OPTIONS` 返回 = 实测行为”三者一致为准，且所有 M 级路由可调用、默认媒体类型与必选媒体类型全部通过契约测试。

- **安全要求**：`{study}`/`{series}`/`{instance}` 先经当前 `TenantId` + RBAC 校验（不存在或跨租户统一 `404`）；`bulkdataURI` 只能由服务端生成（同源受控路径或不透明随机引用，映射表存服务端），客户端提交任意外部 URL 不得被服务端抓取（防 SSRF）；多帧范围 `{frames}` 解析严格限制帧号合法性，防超大范围 DoS。
- **认证**：支持 `Authorization: Bearer <token>`（短期访问令牌，或 BFF 反向代理对用户会话校验后注入内部短期令牌），支持 `Accept` 内容协商；**禁止把 Token 放在 URL Query 参数**（会进代理访问日志与浏览器历史）；浏览器直连场景配置严格 CORS 白名单（不用 `*` 配凭据），BFF 路径配置 CSRF 防护。

### 11.5 STOW-RS（默认关闭，非 MVP Must）

- 配置开关默认 `Disabled`。未启用时统一返回 `404`（生产默认隐藏端点，防探测；如安全策略固定选 `405` 或 `403`，必须全环境一致并写入文档与测试，绝不能返回 `202` 伪装异步受理）。
- 若后续里程碑（M8 或经批准的迁移窗口）启用：仅限 `ImportService` 或具备 `dicom:store` 权限的受控内部主体（独立配置 + 审计 + 限流），走独立 `ImportBatch` 模型；**绝不自动产生 Gateway 的 `StudyTransferClosed`、绝不冒充 Gateway 触发 SC**。
- 若服务端在导入时重建 PS3.10 字节，SHA-256 必须按**最终写入 BYOS 的对象字节**重新计算（不能沿用重建前输入流哈希）。状态码严格遵循 PS3.18 10.5.3：处理完成后 **`200`** = 全部请求实例存储成功；**`202`** = **部分实例已存储，但其余实例有警告或失败**（绝非“异步已受理”）；**`400`** = 请求语法错误全未存；**`409`** = 冲突全未存；**`415`** = 媒体类型不支持。成功响应 payload 必须包含 Store Instances Response Module（PS3.18 Annex I）：通过 `Referenced SOP Sequence` 与 `Failed SOP Sequence`（含 Failure Reason）逐项映射到每个请求的 SOP Instance。`POST /dicomweb/studies` 与 `POST /dicomweb/studies/{study}` 两条 M 路径在启用时一致实现。

---

## 12. Cloud DICOM Query/Retrieve（M7）

### 12.1 主体身份（两种模式，禁止匿名 AE/IP 信任）

1. **模式 A（默认，面向不支持 User Identity 的桌面 viewer）**：`DicomClientPrincipal` 设备主体。要求同时具备：①独立客户端 DICOM TLS 证书（链/有效期/EKU/吊销验证，SHA-256 指纹匹配预登记 `DicomClientPrincipal`）；②`Calling AE Title` 与该设备主体预登记绑定值一致；③设备主体归属**单一 `TenantId`** 并绑定数据范围/角色策略。审计记录 `principal_type=Device`、`devicePrincipalId`、证书指纹与 Calling AE，**绝不伪造成某个医生的 `UserId`**。可进一步结合客户端来源网络 ACL（仅作网络层纵深限制，不作身份凭据）。
2. **模式 B（增强，PS3.8 User Identity Negotiation over DICOM TLS）**：客户端在 Association 请求中发送 User Identity（如 Username/Passcode 或 SAML/Token 模式，具体支持项 M0 SP0 探测并冻结），服务端验证凭证并映射到 `UserTenantContext`（`principal_type=User`）与 Membership/RBAC。M0 SP0 调研 RadiAnt / MicroDicom 对 User Identity 与客户端证书的支持情况，结论决定 M7 的默认互操作配置。
- **严禁**：仅凭 AE Title 或来源 IP 建立租户或用户身份；未通过 TLS 与主体校验的 Association 一律拒绝（PS3.8 拒绝原因码明确记录审计）。

### 12.2 SOP Class 范围与 C-MOVE 控制

| 服务 | 范围 | MoSCoW | 说明 |
|---|---|---|---|
| Verification SOP Class（C-ECHO SCP） | DIMSE C | Must | 连通与身份预检，不返回 PHI |
| Study Root Query/Retrieve Information Model - FIND（C-FIND SCP） | Study Root（Patient/Study/Series/Instance 级别按 Study Root 模型） | Must | 仅返回当前主体授权范围内且 `Available + Indexed` 的对象 |
| Study Root - GET（C-GET SCP） | Study Root | Must | 在同一 Association 上用 C-STORE 回传（SCP 作为 C-STORE SCU），支持 C-CANCEL 与超时；不依赖云→院反向网络 |
| Patient Root - FIND / GET | Patient Root 模型 | Should | 按目标桌面客户端互操作需求启用，DCS 只声明实际支持的信息模型与级别 |
| C-MOVE SCP | Study Root（Patient Root 视需求） | Should（受控启用） | 目标 `{moveDestination}` 必须是**同一 Tenant 预登记且当前主体获授权**的 `RetrieveDestination`（其主机/端口/AE/证书指纹固定，防开放代理/SSRF/跨租户发送）；支持 C-CANCEL、移动超时与最大子操作并发限制 |

- C-FIND/C-GET/C-MOVE 结果集严格按 `TenantId` + 主体权限过滤；C-GET 回传 C-STORE 或 C-MOVE 发送对象的尺寸/压缩传输语法按 DCS 声明。SCU 未请求的 SOP Class/Transfer Syntax 不强行发送。
- DICOM TLS 连接配置、Supported SOP Class UID、信息模型级别（Study Root / Patient Root）、Move Destination 限制、User Identity 支持、C-CANCEL 与超时参数全部写入 Q/R DCS；只声明已实现并测试通过的项目。
- 目标互操作矩阵：RadiAnt、MicroDicom（现场指定版本在 M7 记录准确版本号）与 DCMTK 3.6.6（`echoscu`/`findscu`/`getscu`/`movescu`）交叉验证；桌面客户端版本与结果逐项回填兼容性矩阵。

---

## 13. 科研导出、生命周期与审计

### 13.1 科研导出（M8）

- 流程：`ResearchProject` 创建（绑定 `tenantId` 与项目成员）→ 查询快照冻结（保存规范化查询条件、命中 SOP 集合哈希与快照时间，数据后续变化不影响已审批快照）→ 数据量/对象数/预估字节容量预览 → 提交导出申请 → **独立审批人审批**（禁止自批；审批记录绑定快照哈希，审批后修改条件必须重新审批）→ Worker 在租户上下文内读取 BYOS → 去标识 → 打包并生成导出清单与校验和 → 限时受控下载 → 到期清理临时导出包。
- **PS3.15 去标识规则**：明确声明采用的 PS3.15 Annex E 基本 Profile（Basic Application Level Confidentiality Profile）及启用的 Option 列表（如 Clean Pixel Data 之外 Option 的启用条件、Retain Longitudinal Full Dates Option 是否启用、UID 重映射一致性规则），并版本化规则集（`deidentificationProfileVersion`）。每条导出记录使用的 Profile/Option、规则版本、执行器版本、输入/输出实例数与 SHA-256。
- **Burned-in PHI Fail-Closed（硬红线）**：DICOM Tag 去标识**不能清除像素内烧录文字**。流程必须检查 `Burned In Annotation (0012,0030)`：若值为 `YES`，或该属性缺失/未知且属于高风险模态（如 US、XA、NM、MG、DX/CR 图像增强标注、内镜/病理图像等由 M8 策略表定义）时，**默认 Fail-Closed 转入人工复核队列**（由授权人员确认像素无 PHI 或在受控环境下完成像素清理并复核），未经复核通过不得打包导出。**绝不宣称“自动 Tag 清理/OCR 即可绝对无 PHI”**；如使用 OCR 仅作辅助提示，不作放行唯一依据。
- UID 映射与一致性：对同一研究项目内同一原始 UID 使用确定性的带密钥映射（项目级 secret/HMAC 派生映射，映射表按 `tenant_id + project_id` 隔离加密保存），保证 Study/Series/Instance UID 与引用关系（Referenced Series/SOP 等）在去标识后内部一致，同时不可被外部反推出原 UID。
- 导出包内容：去标识后的 Part 10 文件 + `manifest.json`（记录 Profile/Option、数量、每文件 SHA-256、原清单哈希）+ `deidentification-report.json`（仅记录规则统计与人工复核计数，报告本身不含被清除的 PHI 明文映射）。下载令牌短期有效且绑定审批人/申请人权限；导出包与临时文件在到期后由 Worker 清理并审计。

### 13.2 生命周期、配额与删除（M8）

- `RetentionPolicy`（按 Tenant、可选按 Modality/来源标签维度）：定义最短保留期与归档存储类别迁移策略；`LegalHold`（法律保全）记录优先于一切保留到期删除与自动清理。法律保全期间禁止删除、禁止清理唯一副本，解除保全能且只能由授权角色双人/审批执行并写审计。
- 删除流程（软删除→宽限期→物理删除）：申请 → 权限与审批校验（检查非法律保全、非已承诺存储仍在保留期内）→ 对象/索引标记 `PendingDeletion` 并立即停止检索与 WADO/Q/R 暴露（但物理字节未删，宽限期内可撤销恢复）→ 宽限期后 Worker 删除 BYOS 指定版本对象并核对 Head 不存在 → 清理/匿名化元数据中的非必要索引（审计记录保留操作事实与对象引用哈希，按合规最小化要求处理）。BYOS 删除失败不标“已物理删除”，保留任务重试并告警。
- 配额：按 Tenant 统计已用字节数、对象数、上传中预留量；配额达到阈值告警，超限后新上传返回配额拒绝（入库接口映射 `413` 或 `403`+明确配额错误码，契约统一在 OpenAPI 固定，默认配额超限用 `403` + `QUOTA_EXCEEDED`、单实例大小超限用 `413` + `ING_INSTANCE_TOO_LARGE`，与 ING §4.2 错误码表一致）。释放空间仅在实际物理删除完成后扣减。

### 13.3 审计（只追加、最小化、可追溯）

- 审计事件至少覆盖：登录/认证成败与成员变更、角色/权限变更、Tenant/Gateway 创建禁用、Enrollment 签发/消费/拒绝、证书签发/轮换/吊销/握手拒绝、Storage Profile 创建修改、上传冲突与配额拒绝、会话关闭、SC 事务接受/结果/异常、Manifest 终结、检索（记录查询条件摘要而非完整 PHI 列表）、影像查看与下载、Q/R 关联与检索（主体类型、设备/用户 ID、AE、实例计数）、导出申请/审批/下载/清理、生命周期删除与法律保全、跨租户平台操作、权限拒绝与安全攻击拦截、DLQ 重放与人工运维操作。
- 审计记录字段：`auditId`（UUID）、`occurredAt`（UTC，单调序列辅助）、`tenantId`（平台级事件为平台保留标识并单独分类）、`principalType`、`principalId`（用户/Gateway/设备/服务主体 ID）、`credentialFingerprint`（如适用）、`action`（稳定动作码目录）、`targetType`、`targetId`（内部对象 ID）、`outcome`（`Success`/`Denied`/`Failure`）、`reasonCode`、`ipHash`（或受控网络标识，按隐私政策）、`correlationId`、`metadataJson`（最小化非 PHI 上下文，禁止 PatientName/PatientID 明文）。
- **只追加保护**：应用业务连接角色对 `audit.audit_log` 仅授予 `INSERT`（与受限 `SELECT`），**不授予 `UPDATE`/`DELETE`/`TRUNCATE`**；数据库层以 Trigger 拒绝任何 UPDATE/DELETE（迁移维护窗口除外，需专用 Owner 审批并留痕）。V1.0 不声称审计已达到第三方 WORM 硬件级不可篡改（与 Gateway 合规边界一致）；如有更高监管要求，通过基础设施层日志归档到对象锁（Object Lock/WORM 桶）加固并单独验收。审计查询限 `Auditor` / `Hospital Admin`（本院范围）/受控 `Platform Admin`，审计导出动作本身也必须写入审计。

---

## 14. 核心数据模型与跨表不变量

### 14.1 主要实体（每模块 schema 内，所有租户表带 `tenant_id`）

| 模块/schema | 主要表 | 关键字段与唯一约束（均以 `tenant_id` 为前导或包含） |
|---|---|---|
| `tenancy` | `tenant`、`membership`、`role_assignment` | `tenant(id, status, country, time_zone)`；`membership(tenant_id, user_id, status)` 唯一活跃成员约束；`role_assignment(tenant_id, membership_id, role_code)` |
| `identity` | `user_account`、`external_identity`、`service_principal` | `user_account` 不直接代表租户权限；权限完全来自 `tenancy.membership`；`external_identity(issuer, subject)` 全局唯一 |
| `gateways` | `gateway`、`gateway_credential`、`enrollment_token`、`dicom_endpoint`、`gateway_callback_profile` | `gateway(id, tenant_id, status, name)`（`id` 全局唯一，`tenant_id` 不可变）；`gateway_credential(id, tenant_id, gateway_id, cert_sha256 UNIQUE, issuer, serial_number, not_before, not_after, status, supersedes_credential_id)`，唯一约束 `(issuer, serial_number)`；`enrollment_token(id, tenant_id, gateway_id, token_hash UNIQUE, expires_at, consumed_at, status)`；`dicom_endpoint` 绑定 Calling AE 与 Gateway；`gateway_callback_profile` 存回调 AE、Host/Port、对端预期证书指纹与 CloudVNA 回调 Calling AE、网络路径类型 |
| `storage` | `storage_profile`、`storage_object`、`object_encryption_metadata`（可合并列） | `storage_profile(tenant_id, id, provider_type, bucket, key_prefix, secret_ref, status)`；`storage_object(tenant_id, id, storage_profile_id, bucket, object_key, object_version_id, byte_size, sha256, etag, encryption_mode, key_id, alg_version, nonce, tag, created_at)`，唯一 `(tenant_id, bucket, object_key, object_version_id)`，禁跨租户 Profile 外键（复合外键 `(tenant_id, storage_profile_id)` 引用 `storage_profile(tenant_id, id)`） |
| `ingestion` | `transfer_session`、`transfer_batch`、`transfer_batch_item`、`ingestion_instance`、`idempotency_record` | `transfer_session(tenant_id, id, gateway_id, gateway_session_uid, study_instance_uid, status[Open/Closed], closed_at, expected_sop_count, expected_set_sha256)`；`transfer_batch(tenant_id, id, session_id, gateway_id, ...)`；`transfer_batch_item` 唯一 `(tenant_id, batch_id, sop_instance_uid)`；`ingestion_instance` 唯一 `(tenant_id, gateway_id, batch_id, sop_instance_uid)`，存 `instance_record_id`、`object_id`（FK 到 `storage_object` 且同 `tenant_id`）、`object_status`、`index_status`、`commitment_status`（注意：SC 状态权威来源可由 SC 模块聚合投影，明确单一写者）；`idempotency_record` 唯一 `(tenant_id, gateway_id, scope, idempotency_key)` + `request_hash` |
| `dicom_meta` | `study_index`、`series_index`、`instance_index`、`device_index` | 全部复合外键/条件确保与 `tenant_id` 一致；`instance_index` 唯一 `(tenant_id, sop_instance_uid)`（若同租户同 SOPInstanceUID 不同 Session 重传相同内容，复用/映射同一逻辑实例索引并关联多个接收记录，具体去重策略在入库专项固定：索引按 `(tenant_id, sop_instance_uid)` 唯一，底层多个 `ingestion_instance` 接收记录可指向同一 `StorageObject` 或各自对象但索引选最新有效 Verified 版本） |
| `sc` | `commitment_intent`、`commitment_intent_item`、`commitment_transaction`、`commitment_transaction_item`、`commitment_notification` | `commitment_intent` 主键 `(tenant_id, transaction_uid)`（`transaction_uid` 全局唯一约束防跨租户碰撞）；`commitment_transaction` 存 `gateway_id`、`session_id`、SOP 集合哈希、`notification_status`、`aggregate_outcome`（`AllCommitted`/`FailuresExist`/空）、`result_sha256`、EventTypeID、发送尝试次数；`commitment_transaction_item` 存每项 `success_flag` 与 `failure_reason_us` |
| `manifest` | `manifest_snapshot`（或 `manifest_revision`） | 唯一 `(tenant_id, study_instance_uid, transfer_session_id, revision)`；存 `state`、`is_final`、`is_complete`、`expected_sop_count`、`expected_set_sha256`、清单 `StorageObject` 引用与 `manifest_sha256`；Study+Session 当前指针表带 `row_version` 乐观锁 |
| `qr` | `dicom_client_principal`、`retrieve_destination` | `dicom_client_principal` 存唯一 `cert_sha256`、`calling_ae`、`tenant_id`、权限策略、`status`；`retrieve_destination` 存 `tenant_id`、`ae_title`、`host`、`port`、预期 TLS 指纹、`status` 与主体授权关系 |
| `export` | `research_project`、`project_member`、`export_request`、`export_item`、`export_package` | `export_request` 存快照哈希、Profile/Option 版本、`requested_by`、`approved_by`（应用与 DB Check 约束禁止 `requested_by = approved_by`）、审批时间、状态机、下载过期时间 |
| `lifecycle` | `retention_policy`、`legal_hold`、`deletion_job` | 法律保全与删除任务引用内部 `object_id`/`tenant_id`；保留删除前检查 `LegalHold` 活跃状态 |
| `audit` | `audit_log` | 只追加（禁 UPDATE/DELETE 权限 + Trigger）；索引 `(tenant_id, occurred_at DESC)`、`(principal_type, principal_id, occurred_at DESC)`、`action` |
| `events` | `outbox`、`inbox`、`dead_letter`、`job_lease` | Outbox 按 `(status, available_at)` 索引；Inbox 唯一 `(consumer_name, event_id)` |

### 14.2 核心不变量（必须被 DB 约束、领域校验与测试三重保证）

1. **租户归属不变量**：任何 `Gateway` 只属于一个 `Tenant`；任何 `GatewayCredential` 只属于一个 `Gateway`（且 `GatewayCredential.tenant_id` 必须与 `Gateway.tenant_id` 相同，由复合外键强制）；任何 `StorageProfile` 只属于一个 `Tenant`；`StorageObject` 的 `tenant_id` 与其 `StorageProfile.tenant_id` 相同。
2. **无跨租户外键**：跨表关联租户资源必须使用 `(tenant_id, id)` 复合外键，防止代码缺陷把 Tenant A 的 `object_id` 挂到 Tenant B 的 `ingestion_instance`。
3. **不可变与幂等**：`Available` 的 `StorageObject` 的 `bucket/object_key/version_id/sha256` 不可被 UPDATE 修改（只允许新建记录）；同幂等键同请求哈希只产生一次业务副作用。
4. **状态前置不变量**：`indexStatus = Indexed` 仅允许在 `objectStatus = Available` 后设置；`commitmentStatus = Committed`（云端视角记录，在 Level 2 验证成功且不可变结果冻结落库时设置）仅允许在 SC 结果集合中该项被确认成功且 SC 结果已完成验证后设置（注意 Gateway 本地 `Committed` 仅由 N-EVENT-REPORT 驱动）；`ManifestFinalized` 必须同时满足 `isFinal=true`、`isComplete=true`、关联会话 `Closed`、`expectedSopCount > 0`、成功项数 = `expectedSopCount`、每个成功项对应 SC 执行单 `notificationStatus = Reported`（通知闭环确认）、Manifest 对象已写入 BYOS 且哈希非空。
5. **审批不变量**：导出申请 `approved_by != requested_by`；法律保全存在时 `deletion_job` 不得进入物理删除执行态。
6. **关联归属**：N-ACTION 关联的 `GatewayId` 必须等于 SC Intent 预登记的 `GatewayId`；Intent 的 `sessionId` 所属 `GatewayId` 也必须等于同一 `GatewayId`。

---

## 15. 安全隐私、可观测性、高可用容灾与 NFR

### 15.1 安全与 PHI 边界（ADR-012）

- **认证与传输**：用户认证走 OIDC（授权码 + PKCE）或平台 Identity 登录；短期 Access Token（建议有效期 ≤ 15 分钟）+ 安全刷新令牌轮换（HttpOnly、Secure、SameSite 严格 Cookie 用于门户 BFF，移动端/程序化 Bearer 不入 URL）。管理端点强制 CSRF（Cookie 会话）或纯 Bearer 非 Cookie 校验。
- **限流与防滥用**：边缘层与 `IngestionHost` 双层限流（按 `GatewayId`、按 `TenantId`、按用户/IP），上传配额与单文件上限（默认单实例上限建议 2 GiB 可配，超大数字切片等特殊 SOP 需管理员显式调高并压测）。`DimseHost` 限制单 AE/单证书最大并发关联数、最大 PDU 大小、Association 空闲超时（防 Slowloris）、N-EVENT-REPORT 回调超时与最大在途回调连接数。
- **日志与指标禁 PHI**：Prometheus label 与普通运行日志模板字段**绝不包含** `PatientName`、`PatientID`、姓名拼音/别名、出生日期、完整 AccessionNumber、StudyDescription 自由文本；指标 label **也不放高基数原始 UID**（`study_instance_uid`、`sop_instance_uid` 等不进入 metrics label；Trace 与审计中用受控内部 ID 或哈希关联）。日志输出采用统一脱敏器并在 CI 跑 PHI 样本扫描测试（`TC-SEC-003` 等）。私钥、Enrollment Token 明文、KMS 密钥、Storage Secret Key、访问 Token 永不写日志/异常堆栈/诊断包。
- **合规措辞**：产品材料、DCS、UI 和帮助文档统一声明“提供安全与隐私控制基线，具体合规责任由部署方、运营方与医疗机构共同依法确定；不声明 HIPAA 认证或数据绝对匿名”。
- **Webhook（若启用 Could 项）**：仅允许管理员配置白名单 HTTPS 端点（禁内网环回/元数据 IP 段 SSRF，DNS 解析后二次校验 IP），HMAC-SHA256 签名 + 时间戳防重放，Payload 不含像素与直接患者标识。

### 15.2 可观测性

- 指标（OpenTelemetry/Prometheus，label 仅含 `tenant_tier`/`host`/`provider_type`/`status_code`/`state` 等低基数非 PHI 维度；租户级看板通过受限内部聚合查询而非公开 metrics 标签）：
  - 入库：`ingest_upload_total{result}`、`ingest_upload_duration_seconds`（histogram）、`ingest_inprogress_leases`、`outbox_pending`、`outbox_oldest_age_seconds`、`dlq_depth`、`index_lag_seconds`、`orphan_gc_deleted_total`。
  - SC：`sc_naction_received_total{outcome}`、`sc_validation_duration_seconds`、`sc_active_transactions`、`sc_notify_retry_total`、`sc_notify_oldest_pending_seconds`、`sc_event_report_rsp_total{status_class}`。
  - 存储与检索：`storage_put_duration_seconds`、`storage_get_duration_seconds`、`dicomweb_request_duration_seconds{route_template,status}`（`route_template` 用路由模板如 `/studies/{study}`，**禁止原始 UID 进 label**）、`qido_result_count`（histogram 非 label）。
  - PKI：`gateway_cert_expiry_days`（label 限受控非 PHI 内部标识或聚合桶，默认聚合桶避免可关联性滥用；具体证书告警走内部告警管理器记录 `credentialId` 非患者数据）。
- 结构化日志：统一 `correlationId`（从网关 `traceparent`/W3C Trace Context 贯穿 HTTPS、Outbox、Worker、DIMSE 任务上下文——DIMSE 关联内部用 `associationId` 与 `correlationId` 映射）、`host`、`module`、`tenantInternalRef`（内部随机 UUID 或受控哈希，非医院名称）、错误码；禁止打印完整 DICOM dataset dump 到 INFO 日志（调试级 dump 在生产禁用）。
- 健康检查：`/health/live` 仅进程存活；`/health/ready` 检查 PG 可连接且迁移版本兼容、KMS/Secret Store 可访问、必要配置就绪（S3 外部短暂抖动采用降级策略而非无限重启，避免雪崩；具体就绪策略在部署文档明确）。
- 告警分级：P0 级安全/数据丢失风险（如跨租户拦截触发、哈希大面积不符、备份失败）立即电话/值班告警；SC 通知积压超阈值、Outbox 最老事件年龄超阈值、证书即将到期、Orphan GC 异常量进入运维告警。

### 15.3 高可用、备份与灾难恢复

- **V1.0 生产目标形态**（M9 验证）：无状态 Host（`ApiHost`、`IngestionHost`、`DicomWebHost`、`WorkerHost`）≥ 2 副本跨故障域部署（Kubernetes Deployment 或 Compose/Swarm/VM 多机方案）；`DimseHost` 采用有状态关联感知的 TCP 负载均衡（支持源地址亲和或长连接保持，SC 回调发起不依赖入站粘性会话）≥ 2 副本（具体数量按容量）。
- **PostgreSQL**：生产推荐托管 PG 或主备流复制 + 自动故障切换，PITR（WAL 连续归档）开启；定期快照 + 跨故障域副本。RPO/RTO 设计目标（M9 演练实测验证，非无条件承诺）：元数据与索引中心库 **RPO ≤ 5 分钟**（WAL 归档正常）、**RTO ≤ 60 分钟**；BYOS 本身依赖各医院所选云桶的持久性与跨区域复制配置（平台在 DCS 与运维手册说明：BYOS 桶级冗余由客户云配置与策略决定）。
- **备份范围**：PostgreSQL（含 RLS 策略、角色权限脚本、迁移历史）+ 配置/密钥引用元数据（KMS 密钥本身按 KMS 容灾策略备份，绝不导出明文 DEK 到普通备份文件）+ Manifest/审计归档策略。BYOS 对象由客户 Bucket 版本控制/跨区域复制策略保护，平台提供按哈希重传恢复工具（在源 Spool/原 PACS 仍存在时）。
- **回滚边界**：数据库迁移采用 expand-contract（见 [01](dev/01_研发总体计划与工程规范.md)）；破坏性 contract 步骤只在后续发布且备份验证后执行。V1.0 服务回滚遵循“先切回兼容旧版本应用镜像（在 expand 兼容窗口内）或恢复升级前备份”的原则，禁止让旧二进制强行读写不兼容的新 schema。

### 15.4 NFR 量化目标与测试条件（验收口径）

> 下列指标为设计目标，必须在指定硬件、数据规模与测试方法下实测，未测即视为未达成。具体测试拓扑、数据集与脚本规范见 [02 测试计划](dev/02_测试与验证总体计划.md)。

测试基准环境约定（M0 冻结压测配置档案）：8 vCPU / 32 GiB 单 Host 容器配额基准（压测时标明 `ApiHost`/`IngestionHost`/`DicomWebHost`/`WorkerHost`/`DimseHost` 各自分配核数与内存，默认基准：`IngestionHost` 4 vCPU/8 GiB × 2 实例、`DicomWebHost` 2 vCPU/4 GiB × 2 实例、`WorkerHost` 2 vCPU/4 GiB × 2 实例、`DimseHost` 2 vCPU/4 GiB × 2 实例、PostgreSQL 8 vCPU/32 GiB 独享实例、NVMe SSD、MinIO 4 盘本地 NVMe 或同规格云盘；真实 AWS S3 另测网络 RTT 并记录）。合成数据集 S1（20 万实例、Study 规模 50/500/2000 实例三档、CT 单帧 ~500 KB、MR 多帧/增强及 50–300 MB 大对象按比例分布，另含 1 GB 级大对象抽样，完全合成无 PHI）。

| 指标编号 | NFR 项 | 目标值 | 测试条件与方法 | 验证阶段 |
|---|---|---|---|---|
| NFR-01 | 元数据索引延迟 | 从上传事务提交到可检索 `p95 ≤ 30s`、`p99 ≤ 60s`（正常负载，Outbox 无积压故障） | 持续吞吐 80% 额定速率写入 S1 负载，统计 `indexStatus=Indexed` 时间差 | M3 基线测量，M6/M9 复测 |
| NFR-02 | 入库吞吐与并发 | 基准环境聚合上传吞吐 ≥ 150 MB/s（未压缩字节或按数据集标称带宽），支持 ≥ 20 个并发 Gateway 会话与 ≥ 100 并发流式 PUT | 20 个模拟 Gateway 客户端（mTLS），S1 混合尺寸，持续 30 分钟无 5xx 非预期错误与零数据丢失 | M3/M6，M9 扩压 |
| NFR-03 | 大文件内存安全 | 单实例 1 GiB 流式上传/下载时 `IngestionHost` 单实例 RSS 增量 < 256 MiB（不随文件大小线性增长） | 单并发与 10 并发 1 GiB 文件上传/下载，观测进程 RSS 与堆分配 | M3 |
| NFR-04 | 检索性能 | 200 万 Study / 1000 万 Instance 索引规模（或试点预估最大规模 × 2 倍，取大者，M0 压测档案冻结）下，常用检索查询 `p95 ≤ 500ms`（不含大对象像素下载） | 预置合成索引数据集，`limit=50` 分页查询 `StudyDate+Modality` 组合等 5 个标准查询模板 | M5 小规模验证，M9 全量规模验证 |
| NFR-05 | WADO 取帧延迟 | 常规 CT 单帧（≤1 MB）WADO 读取 `p95 ≤ 500ms`（BYOS 同区域/低 RTT 条件） | MinIO 同机房网络与 AWS S3 同区域分别记录，排除客户端网络抖动 | M6 |
| NFR-06 | SC 验证与通知时延 | 已满足前置条件后，1000 实例事务从 N-ACTION 成功到发出 N-EVENT-REPORT（正常负载）`p95 ≤ 5 分钟`；回调失败恢复重试成功率 100%（最终送达且内容不变） | 模拟反向网络中断 10 分钟后恢复，检查重发内容哈希一致 | M4（协议）/ M6 站点门禁 |
| NFR-07 | 租户隔离与安全 | 跨租户负向测试 100% 拦截（0 泄漏），RLS/上下文绕过测试 0 成功 | 自动化安全套件（含并发连接池切换、伪造 Header/Body、跨租户 UID 枚举）+ 第三方/独立渗透测试 | M2 起每里程碑回归，M9 渗透验收 |
| NFR-08 | 可用性与长稳 | M9 预生产连续运行 24h 全链路合成负载零数据丢失、零虚假 `ManifestFinalized`、无持续内存/句柄/磁盘泄漏（RSS 增长斜率趋稳 < 5%/24h 非线性增长）；72h 按试点要求执行 | 故障注入（随机杀 Worker、PG 重启、BYOS 短暂 503）混合运行；Gateway 同步验证其 `V11-002` 边界 | M9 |
| NFR-09 | 故障恢复 | Worker 被 kill 后任务租约接管 ≤ 60s 恢复执行，不重复产生业务副作用；PG 短暂故障（60s）恢复后无已确认回执丢失（所有已返回 201 的对象均可检索并最终可索引） | `kill -9` / 容器强制终止、PG 网络分区/重启演练 | M3/M4 注入测试，M9 综合演练 |

---

## 16. 里程碑映射、MVP 与准出基线

### 16.1 唯一里程碑顺序与模块落位

唯一主里程碑序列（严格按序推进，前一个里程碑准出状态必须为 `Pass` 才能进入下一个里程碑的业务开发准入）：

`M0 工程基线、多租户底座与Spike门禁 → M1 BYOS存储抽象与隔离 → M2 多租户权限与Gateway机器身份 → M3 可靠入库与元数据索引 → M4 Storage Commitment与传输会话Manifest → M5 检索、管理门户与授权下载 → M6 DICOMweb与OHIF（MVP门禁，并在此完成站点生产SC启用门禁 G-SC-SITE） → M7 Cloud DICOM Q/R → M8 科研导出、去标识与生命周期 → M9 生产化、容灾与医院试点验收`。

各里程碑的准入（`E0`–`E9`）、Spike 子门禁（`SP0`）、准出（`X0`–`X9`）、10 项主台账任务（`CVNA-M0-T01`–`CVNA-M0-T10` 等，共 100 项）、产物与输出文档的权威细表见：

- [开发路线图 V1.3.1](CloudVNA_Development_Roadmap_V1.3.0.md)
- [03 里程碑产物验证与输出文档规范](dev/03_里程碑产物验证与输出文档规范.md)
- [04 工作台账与任务分解](dev/04_工作台账与任务分解.md)

模块与里程碑对应关系：

| 里程碑 | 主要建设模块/Host | 优先级核心产出 | 特殊门禁 |
|---|---|---|---|
| M0 | 5 Host 骨架、14 模块工程骨架、`BuildingBlocks`、`CloudVnaDbContext`/RLS 机制、`Audit`/`Events` 原语、CI/CD | 工程基线、RLS 隔离机制、跨仓契约骨架、`SP0` 四个子门禁 Spike：`SP0-A`（fo-dicom SC 与反向 Association/TLS PoC）、`SP0-B`（S3 流式 Multipart/SHA-256/信封加密与 KMS PoC）、`SP0-C`（OHIF 版本与 DICOMweb 数据源兼容 PoC）、`SP0-D`（Q/R over DICOM TLS 与桌面客户端 User Identity 调研 PoC） | `SP0` 未过禁止业务功能编码；`X0` Pass 解锁 M1 |
| M1 | `Storage`（S3 Provider、Profile、ObjectKey、信封/KMS、Orphan GC） | MinIO + 真实 AWS S3 双验证，跨租户 Bucket/凭据隔离 | `X1` |
| M2 | `Tenancy`、`Identity`、`Gateways`、RBAC/RLS 全量、`ApiHost` 基础权限页、`IngestionHost` mTLS 认证 | 分型上下文、Enrollment 原子消费与激活、轮换吊销断连 | `X2`（跨租户越权 0 通过） |
| M3 | `Ingestion`、`DicomMetadata`（索引写入）、`IngestionHost` 数据面、`WorkerHost` 索引与 Outbox | 两阶段流式上传、Digest、幂等冲突、close 冻结与事件、PG 故障恢复、NFR-01/02/03 初测 | `X3`（Gateway 联调 `XGW-005`/`006`） |
| M4 | `StorageCommitment`、`Manifest`、`DimseHost`（SC SCP）、`WorkerHost` SC 验证与通知 | DIMSE TLS 身份、Intent 匹配、N-ACTION/N-EVENT-REPORT 精确编码、反向 Association、Manifest 严格终结、DCS 初稿 | `X4`（仅技术闭环，不自动放行站点生产 SC） |
| M5 | `DicomMetadata` 查询、`ApiHost` 门户与检索/下载、`Lifecycle` 配额查询基础 | 授权检索、Device 查询、RBAC 门户、流式下载与审计、跨租户防枚举 | `X5` |
| M6 | `DicomWeb`（Capabilities/QIDO/WADO 含 Rendered）、`DicomWebHost`、OHIF 集成 | PS3.18 `2026e` 声明矩阵三者一致、OHIF E2E、浏览器鉴权安全、**MVP 门禁**与 `G-SC-SITE` 放行规则生效 | `X6` = MVP 门禁（MVP 达成） |
| M7 | `DicomQueryRetrieve`、`DimseHost`（Q/R SCP）、`RetrieveDestination`/`DicomClientPrincipal` | C-ECHO/FIND/GET（+受控 MOVE）、设备主体/User Identity、桌面客户端互操作矩阵、Q/R DCS | `X7` |
| M8 | `ResearchExport`、`Lifecycle` 完整、`Events` 受控通知（可选） | 审批防自批、PS3.15 Profile/Option、Burned-in PHI Fail-Closed、保留/法律保全/宽限期删除；无跨院 ShareGrant | `X8`（去标识独立风险评估） |
| M9 | 全模块生产化、部署、备份容灾、可观测、长稳与现场互操作 | 真实云/现场验证、24h/72h 长稳、备份恢复与回滚演练、渗透测试、DCS 终稿与运维手册、试点验收签署 | `X9` = 医院生产试点门禁 |

### 16.2 MVP 定义（M6 准出）

MVP 不是“能上传几个文件并在浏览器看到”，而是可验证的多租户云端影像归档与浏览最小闭环。MVP 达成必须同时满足：

1. 里程碑 `M0`–`M5` 均为 `Pass`（不是 `ConditionalPass`），无未关闭的 `P0`/`P1` 缺陷，安全红线豁免为零。
2. 至少 2 个相互隔离的测试 Tenant（各自独立 `StorageProfile`、MinIO 桶或前缀隔离测试 + 至少 1 个真实 AWS S3 桶验证记录），证明 A 院用户/Gateway/OHIF/QIDO 路径无法读取 B 院任何对象、元数据或清单。
3. 全链路贯通：模拟/真实 Gateway 经 mTLS Enrollment → Session/Batch/流式上传 → `close` 冻结 → DIMSE N-ACTION → 反向 Association N-EVENT-REPORT（全成功与部分失败两类场景均实测）→ 元数据 Indexed → 检索门户授权查询 → OHIF 通过 DICOMweb QIDO/WADO 打开影像浏览多帧与缩放/窗宽窗位 → 满足全部条件时产生 `ManifestFinalized`（`isComplete=true`）且 BYOS 清单对象哈希可复核。
4. DICOMweb 声明一致性：已发布的 DICOMweb Conformance Statement、`OPTIONS` Capabilities 响应与实际路由/媒体类型实测三者完全一致；QIDO 6 个 M 资源、WADO Retrieve M 资源（含 Rendered 声明矩阵与必选媒体类型）契约测试 100% 通过；STOW-RS 默认关闭验证返回固定关闭状态码（默认 `404`）。
5. 生产 SC 启用的站点边界清晰：试点站点若要对外启用生产 SC，则 `G-SC-SITE` 全部条件在该站点实测通过并签署站点启用单；未完成 `G-SC-SITE` 的站点在系统中标记为“SC 预演未放行”，不对外作生产存储承诺。
6. 输出 `M6` 全部规定文档与证据（见 [03](dev/03_里程碑产物验证与输出文档规范.md) M6 节），由产品负责人、架构负责人、QA 负责人、安全负责人共同签署准出评审单。

### 16.3 医院生产试点 DoD（M9 准出）

在 MVP 基础上追加：Cloud Q/R 与目标桌面客户端矩阵验证通过（M7 `Pass`）；科研导出审批、去标识与法律保全/生命周期闭环通过独立安全评估（M8 `Pass`）；目标 BYOS Provider 生产级真实云验证与凭证轮换通过；性能、24h（试点要求时 72h）长稳与故障注入达到 NFR-01~09；PostgreSQL 备份/PITR 恢复与升级回滚演练通过；P0/P1=0，P2 延期项均有书面理由、缓解与复核条件；渗透测试发现的高危/中危问题闭环；SCP/SCU DICOM Conformance Statement、Q/R DCS、DICOMweb DCS 与代码/配置冻结版本一致；医院现场完成 PACS/设备→Gateway→Cloud VNA 真实环境验证（在客户授权与脱敏/隐私审批框架下进行），运维手册、监控告警、应急预案齐备，医院授权代表与平台运营/产品/技术负责人共同签署试点验收单。

---

## 附录 A：旧草案接口路径与术语映射

> 仅作历史草案追溯，用于防止实现方照旧草案写出错误路由。外部《ImagingFlow Gateway V1.1.0 升级开发指南》本身未写死上传 URL（§6 声明由 Cloud VNA API 契约决定），因此下表同时对照早期入库草案写法与 Upgrade Guide 的术语粒度。

| 旧草案/Upgrade Guide 表述 | 本基线规范映射 | 说明 |
|---|---|---|
| `/api/v1/gateway/sessions`（早期草案猜测路径） | `POST /api/v1/gateway/transfer-sessions` | 正式资源名为 `transfer-sessions` |
| `/api/v1/gateway/transfers`（早期草案） | `transfer-sessions` + `/{sessionId}/batches` | 区分逻辑会话与流控批次 |
| 以 `batchId` 作为上传父路径且无 Session | `PUT .../transfer-sessions/{sessionId}/batches/{batchId}/instances/{sopInstanceUid}` | 路径同时包含 `sessionId` 与 `batchId` 并校验归属，防止跨会话混用批次 |
| 单一 `batchId` 写入 `StudyTransferClosed`（Upgrade Guide §8） | `close` 请求 `closedBatchIds[]` 或 `closeAllBatches:true`；事件含 `batchIds[]`、`expectedSopCount`、`expectedSetSha256`、`schemaVersion` | 明确关闭一个或多个批次并冻结集合摘要 |
| HTTPS 上传后“拉取结果替代 SC 回调”（部分讨论稿设想） | `GET .../commitment-intents/{transactionUid}` 仅运维镜像；结果只由 N-EVENT-REPORT 驱动 | 非标准替代不得称为标准 DICOM SC |
| `Acknowledged`（旧 SC 状态） | `Reported`（内部 `notificationStatus`） | 收到成功 `0x0000` N-EVENT-REPORT RSP 的终态 |
| `ManifestFinalized` 仅看“结果收敛”（Upgrade Guide §8） | 必须 `isComplete=true` 且 100% 满足 Available + Indexed + SC 成功；否则异常终结用 `ClosedWithExceptions` | 消除“全失败收敛也 Finalized”漏洞 |
| `StudyComplete` / “Study 完整”（旧 UI 措辞） | `SessionClosed`（会话关闭）与 `ManifestFinalized`（明确条件清单完整） | 不宣称超出传输会话范围的临床 Study 完整性 |
| `MT1–MT7` 作为里程碑号、Gateway `Phase 0–5` 混用 `M` 号 | 主里程碑仅 `M0`–`M9`；`MT1`–`MT7` 仅作工作包标签；Gateway 阶段记 `GW-Ph0`–`GW-Ph5` | 消除多套 M 编号冲突 |

## 附录 B：引用标准、规范与外部核验入口

- DICOM PS3.4 Storage Commitment Push Model（Annex J）：J.2.1 Role Selection / 禁止 SOP Class Extended Negotiation；J.3.2 N-ACTION；J.3.3 N-EVENT-REPORT；J.3.5 Well-known SOP Instance；J.3.6 DCS 要求：<https://dicom.nema.org/medical/dicom/current/output/chtml/part04/sect_J.2.html>、<https://dicom.nema.org/medical/dicom/current/output/chtml/part04/sect_J.3.2.html>、<https://dicom.nema.org/medical/dicom/current/output/chtml/part04/sect_J.3.3.html>、<https://dicom.nema.org/medical/dicom/current/output/chtml/part04/sect_J.3.5.html>、<https://dicom.nema.org/medical/dicom/current/output/chtml/part04/sect_J.3.6.2.html>
- CP2442（Failure Reason 语义协调）：<https://dicom.nema.org/MEDICAL/dicom/Final/cp2442_ft_harmonize_the_meaning_of_failure_reasons.pdf>
- DICOM PS3.18（Web 服务，基线 `2026e`）：Capabilities/Retrieve Capabilities（PS3.18 第 8 章能力相关节与 Annex H）、Rendered（8.7.4）、媒体类型与事务（8.9）、WADO-RS（10.3，Table 10.3-2、10.4.4-1）、STOW-RS（10.5.3）、QIDO-RS（10.6，10.6.1-1）：<https://dicom.nema.org/medical/dicom/current/output/chtml/part18/sect_8.7.4.html>、<https://dicom.nema.org/medical/dicom/current/output/chtml/part18/sect_8.9.html>、<https://dicom.nema.org/medical/dicom/current/output/chtml/part18/sect_10.3.html>、<https://dicom.nema.org/medical/dicom/current/output/chtml/part18/sect_10.5.3.html>、<https://dicom.nema.org/medical/dicom/current/output/chtml/part18/sect_10.6.html>
- 跨实现参考源码（dcm4che `SendStgCmtResult.java`，Role Selection `scu=false, scp=true` 实证）：<https://raw.githubusercontent.com/dcm4che/dcm4che/master/dcm4che-tool/dcm4che-tool-dcmqrscp/src/main/java/org/dcm4che3/tool/dcmqrscp/SendStgCmtResult.java>
- ImagingFlow Gateway 远端仓库核验材料：`v1.0.0`（提交 `ea0a6ac8a47b3270d0c4f4e7620ef21419dfd069`）与 `main`（提交 `e7eac040111ebb3933dc2cffd6e6c95e71c1922b`）的 `docs/v1.1-planning-baseline.md`（`V11-001`–`V11-010` 已占用、101 配置键/45 审计动作/9 迁移/导出字段契约冻结）、`docs/known-issues.md`（P0–P3 定义与 `M7-OBS-001`–`005`）：
  - <https://github.com/momostarsky/ImagingFlowGateway/blob/v1.0.0/docs/v1.1-planning-baseline.md>
  - <https://github.com/momostarsky/ImagingFlowGateway/blob/v1.0.0/docs/known-issues.md>
- 本地保留未修改的外部指南：[ImagingFlowGateway_V1.1.0_Upgrade_Guide.md](ImagingFlowGateway_V1.1.0_Upgrade_Guide.md)。


# ImagingFlow Cloud VNA 开发实施路线图与里程碑验收规范（Development Roadmap）

- **内部版本：** V1.3.1（文件名保留 V1.3.0；与 PRD `V1.2.1` / 基线 `CVNA-ARCH-1.2.1` 对齐）
- **修订日期：** 2026-12-29
- **本轮审核修订：** 2026-12-29 产品定位审核修订（明确非诊断用途定位；`E0` 签署前基线评审修订，定位裁定见 docs/README §1.1）
- **状态：** Development Baseline（`E0 = Pass` 于 2026-12-29 通过、`X0 = Pass` 于 2026-12-31 通过，`M0` 阶段 `通过(Pass)`；尚未开始业务编码；里程碑准出 1/10）
- **配套文档：** [PRD V1.2.1](ImagingFlow_Cloud_VNA_Architecture_PRD_V1.2.0.md)、[03 里程碑产物验证规范](dev/03_里程碑产物验证与输出文档规范.md)、[04 工作台账](dev/04_工作台账与任务分解.md)、[05 进度与变更控制](dev/05_进度跟踪与变更控制.md)

---

## 1. 路线图总则

### 1.1 适用范围与原则

本路线图定义 Cloud VNA **唯一**主里程碑序列 `M0–M9`、严格串行门禁、每里程碑准入/准出条件、任务号段、产物与验证口径。不改动 PRD 的基础产品边界：Shared Platform、BYOS、Central PostgreSQL 元数据、Gateway-first 可选连接器、mTLS 仅用于 Cloud VNA 通道、Storage Commitment 仅用于 Cloud VNA 目标。

不可违反的原则：

1. **严格顺序**：只有上一里程碑门禁状态为 `Pass`，才允许下一里程碑的业务功能编码准入（`E(n+1)` 依赖 `X(n) = Pass`）。严禁“边做 M2 边补 M1 准出”造成债务跨阶段滚雪球。
2. **Spike 先行**：M0 内设 `SP0` 子门禁；`SP0` 未通过前，只允许底座工程骨架、CI、RLS 机制验证、非业务 PoC 与契约草稿推进，**禁止业务功能正式编码**。
3. **不以时间换质量**：本路线图不给出工期或日历日期承诺，里程碑按“完成定义 + 验证证据”推进；进度统计采用 [05](dev/05_进度跟踪与变更控制.md) 的统一口径。
4. **需求与缺陷编号分离**：需求/范围优先级用 `Must`/`Should`/`Could`/`Won’t-this-milestone`；缺陷严重度用 `P0–P3`（与 Gateway 完全一致）。
5. **外部解耦**：Gateway 是独立产品。Cloud VNA 的里程碑不以“把所有 Gateway 客户绑上 SC 回调 PoC”为前提，而是通过 `XGW-001`+ 外部任务和 `G-SC-SITE` 站点门禁精确协同。

### 1.2 门禁状态机与状态语义

门禁状态（适用于每个 `E(n)` 准入评审、`X(n)` 准出评审、`SP0`、`G-SC-SITE`）：

`未启动` → `准入评审中`（或对应评审中） → `执行中` → `待准出评审` → `通过(Pass)` 或 `退回整改(Rework)`；异常外部阻塞可置 `Blocked`（暂停计时与推进，记录阻塞单）。

| 门禁结论 | 是否允许进入下一里程碑业务编码 | 允许动作 | 解除条件 |
|---|---|---|---|
| `Pass`（通过） | **是**（且仅限下一个顺序里程碑） | 解锁紧邻下一里程碑准入评审；已批准并行项仅限本里程碑明确声明的非业务准备（如测试数据脚本编写） | — |
| `ConditionalPass`（有条件通过） | **否，一律不视为 `Pass`** | 仅允许非编码准备、文档整改、测试环境搭建、契约评审；禁止启动下一里程碑业务代码合入主干 | 全部条件关闭并经原签署角色复核转为 `Pass` |
| `Rework`（退回整改） | 否 | 仅限整改本里程碑未达标项、回归测试与补充证据 | 重新提交准出评审并获 `Pass` |
| `Blocked` | 否 | 仅处理阻塞项与保持现场可恢复 | 阻塞单关闭后回到评审流程 |

- 里程碑准入编号：`E0`–`E9`；准出编号：`X0`–`X9`。`MVP` = 达成 `X6 = Pass`；`医院生产试点` = 达成 `X9 = Pass`。
- 跨医院站点生产启用 Storage Commitment 另设 **`G-SC-SITE`**（站点级门禁，可在 `X4` 后启动准备，其生产放行规则在 `X6` 统一核验）。`M4`（`X4`）只证明 SC 技术/协议/状态机与内部对象可取闭环，不等于医院生产 SC 承诺放行。

### 1.3 旧编号与工作包映射（唯一映射表）

旧 PRD V1.2.0 与新里程碑映射：

| 旧 PRD V1.2.0 编号 | 新里程碑归属 | 说明 |
|---|---|---|
| `M0` | `M0` / `M2` | 工程底座进 `M0`，租户权限主体进 `M2` |
| `M1` | `M1` | BYOS 存储抽象与隔离 |
| `M2` | `M2` / `M3` | 身份机器接入进 `M2`，可靠入库进 `M3` |
| `M3` | `M5` | 检索与门户管理（基础管理页允许在 M3/M5 做增量完善） |
| `M4` | `M6` | DICOMweb 与 OHIF |
| `M5` | `M7` | Cloud DICOM Q/R |
| `M6` + `M7` | `M8` | 科研导出与生命周期（跨医院共享移出 V1.0 实现） |
| `M8` | `M9` | 生产化与医院试点 |

旧 Roadmap V1.3.0 与新里程碑映射：

| 旧 Roadmap V1.3.0 编号 | 新里程碑归属 | 说明 |
|---|---|---|
| `M0` | `M0` | 工程基线 + 多租户底座 + `SP0` 门禁 |
| `M1` | `M1` | BYOS 存储抽象与隔离 |
| `M2` | `M2` | 多租户权限与 Gateway 机器身份 |
| `M3` | `M2` / `M3` | Gateway mTLS 上传身份在 `M2` 闭环，可靠传输与索引进 `M3` |
| `M4` | `M4` | Storage Commitment 与 Manifest |
| `M5` | `M5` | 检索、管理门户与授权下载 |
| `M6` | `M6` | DICOMweb 与 OHIF（MVP） |
| `M7` | `M7` | Cloud DICOM Q/R |
| `M8` | `M8` | 科研导出与生命周期（去掉跨院共享） |
| `M9` | `M9` | 生产化、容灾与医院试点 |

多租户工作包 `MT1`–`MT7`（降为标签，不再当里程碑号）映射：

| 标签 | 内容 | 主落位里程碑 |
|---|---|---|
| `MT1` | Tenant/Membership/角色与 `TenantContext` 类型模型、基础表与 RLS 机制 | `M0`（机制）、`M2`（业务） |
| `MT2` | 用户 RBAC 权限矩阵、成员生命周期、认证缓存失效 | `M2` |
| `MT3` | Gateway 注册、Enrollment Token、CSR/证书、轮换/吊销 | `M2` |
| `MT4` | `StorageProfile` 单租户归属、ObjectKey 隔离与凭据保护 | `M1` |
| `MT5` | 后台 Worker 上下文恢复、Outbox Envelope `tenant_id` 与 Inbox | `M0`（原语）、`M3`（入库链路） |
| `MT6` | 门户/检索/DICOMweb/Q/R 资源级权限与审计 | `M5`、`M6`、`M7` |
| `MT7` | 平台跨租户受控运维（审批工单 + 独立角色 + 审计） | `M2`（机制）、`M9`（演练） |

Gateway 侧阶段只在外部协同语境称为 `GW-Ph0`–`GW-Ph5`（对应外部 Upgrade Guide 的 Phase 0–5），映射到 `XGW-001`–`XGW-012`（见 [04](dev/04_工作台账与任务分解.md) 外部任务表）。

---

## 2. 里程碑总览与任务号段

每个里程碑在基线中包含 **10 项**主台账任务（编号连续 `CVNA-Mx-T01`–`CVNA-Mx-T10`，基线共 **100 项**，全部初始 `未开始` / `0%`）。基线冻结后新增范围须走 [05 CR 变更](dev/05_进度跟踪与变更控制.md)。下文第 3–12 节各里程碑条目内括号里的简写 `T01`–`T10` 均指该里程碑完整任务 ID `CVNA-M<x>-T01`–`CVNA-M<x>-T10`（例如 M4 节内 `T03` = `CVNA-M4-T03`）。

| 里程碑 | 名称（固定） | 准入 | 准出 | 任务号段（10 项） | 主责任模块/Host | 核心外部协同 |
|---|---|---|---|---|---|---|
| M0 | 工程基线、多租户底座与Spike门禁 | `E0` | `X0`（含 `SP0`） | `CVNA-M0-T01`~`CVNA-M0-T10` | 全部 5 Host 骨架、14 模块骨架、`BuildingBlocks`、`Infrastructure`、`Events`、`Audit` | `XGW-001`、`XGW-002` 方案对齐 |
| M1 | BYOS存储抽象与隔离 | `E1`（需 `X0=Pass`） | `X1` | `CVNA-M1-T01`~`CVNA-M1-T10` | `Storage`、`WorkerHost`（Orphan GC） | S3/MinIO 与真实 AWS S3 测试账号就绪 |
| M2 | 多租户权限与Gateway机器身份 | `E2`（需 `X1=Pass`） | `X2` | `CVNA-M2-T01`~`CVNA-M2-T10` | `Tenancy`、`Identity`、`Gateways`、`ApiHost`、`IngestionHost`（认证） | `XGW-001`~`XGW-004`（`GW-Ph0`~`GW-Ph2`） |
| M3 | 可靠入库与元数据索引 | `E3`（需 `X2=Pass`） | `X3` | `CVNA-M3-T01`~`CVNA-M3-T10` | `Ingestion`、`DicomMetadata`（索引）、`IngestionHost`、`WorkerHost` | `XGW-005`~`XGW-007`（`GW-Ph3`） |
| M4 | Storage Commitment与传输会话Manifest | `E4`（需 `X3=Pass`） | `X4` | `CVNA-M4-T01`~`CVNA-M4-T10` | `StorageCommitment`、`Manifest`、`DimseHost`（SC）、`WorkerHost` | `XGW-008`~`XGW-010`（`GW-Ph4`） |
| M5 | 检索、管理门户与授权下载 | `E5`（需 `X4=Pass`） | `X5` | `CVNA-M5-T01`~`CVNA-M5-T10` | `DicomMetadata`（查询）、`ApiHost`、Razor Pages 门户 | `XGW-011` 状态展示需求确认 |
| M6 | DICOMweb与OHIF（MVP门禁） | `E6`（需 `X5=Pass`） | `X6` | `CVNA-M6-T01`~`CVNA-M6-T10` | `DicomWeb`、`DicomWebHost`、OHIF 静态集成 | 浏览器/OHIF E2E；`G-SC-SITE` 放行规则核验 |
| M7 | Cloud DICOM Q/R | `E7`（需 `X6=Pass`） | `X7` | `CVNA-M7-T01`~`CVNA-M7-T10` | `DicomQueryRetrieve`、`DimseHost`（Q/R） | RadiAnt/MicroDicom 现场/授权测试副本 |
| M8 | 科研导出、去标识与生命周期 | `E8`（需 `X7=Pass`） | `X8` | `CVNA-M8-T01`~`CVNA-M8-T10` | `ResearchExport`、`Lifecycle`、`WorkerHost` | 医院伦理/数据治理审批流程对齐（外部制度） |
| M9 | 生产化、容灾与医院试点验收 | `E9`（需 `X8=Pass`） | `X9` | `CVNA-M9-T01`~`CVNA-M9-T10` | 全部 Host、部署/Helm/Compose、监控告警 | `XGW-011`/`XGW-012` 发布就绪、Gateway 既有 `V11` 现场项、试点医院 |

---

## 3. M0 — 工程基线、多租户底座与Spike门禁

- **目标**：建立可重复构建/测试/部署的工程底座、5 Host 与 14 模块边界、PostgreSQL RLS 与上下文机制、PG Outbox/Audit 原语、契约目录与 CI 门禁，并用 `SP0` Spike 消除 SC/Q/R/OHIF/存储高风险技术假设。
- **非目标（`Won’t-this-milestone`）**：不实现正式用户登录业务流、不上传业务 DICOM 数据、不实现完整 SC 业务事务与检索门户；`SP0` 未通过前禁止任何业务功能模块正式编码。
- **准入 `E0`**：设计基线文档完成；产品、架构、QA、安全与运维角色到位（姓名在 `04` 指定）；本机/CI 具备 .NET 10 SDK、Docker、PostgreSQL 16 镜像、DCMTK 3.6.6；Gateway 仓可拉取 `v1.0.0`（`ea0a6ac8a47b3270d0c4f4e7620ef21419dfd069`）；ADR-011~021 评审材料就绪。
- **核心任务与责任角色**（全部 10 项任务详情见 [04](dev/04_工作台账与任务分解.md)）：`CVNA-M0-T01`~`CVNA-M0-T10`，覆盖 Solution 与包版本锁定（`CVNA-M0-T01`，平台/后端架构师）、5 Host 与 14 模块骨架和依赖规则（`CVNA-M0-T02`）、RLS 与 `CloudVnaDbContext`/迁移链（`CVNA-M0-T03`）、分型上下文与拦截器（`CVNA-M0-T04`）、PG Outbox/Inbox 与 Audit 只追加原语（`CVNA-M0-T05`）、CI 质量/安全/SBOM/契约门禁（`CVNA-M0-T06`）、`SP0-A` fo-dicom SC 与反向 Association/TLS PoC（`CVNA-M0-T07`）、`SP0-B` S3 流式 Multipart/SHA-256/信封加密与 KMS PoC（`CVNA-M0-T08`）、`SP0-C` OHIF 版本与 DICOMweb 数据源兼容 PoC（`CVNA-M0-T09`）与 `SP0-D` Q/R over DICOM TLS 及桌面客户端（RadiAnt/MicroDicom）User Identity 调研 PoC（`CVNA-M0-T09`，同一任务并行产出两项 Spike 结论）、Compose 一键环境/合成数据生成器/`SP0` 汇总与 ADR 签署（`CVNA-M0-T10`）。
- **交付产物**：`.sln` 与 5+14 项目骨架、`Directory.Packages.props` + `packages.lock.json`、EF 初始迁移（`tenancy` 基础/RLS 策略模板/`events`/`audit` 表）、`contracts/openapi/v1/` 骨架与错误模型、`deploy/compose/` 本地栈（PG16/MinIO/各 Host）、CI 流水线定义、4 份独立 Spike 代码（位于 `spikes/` 隔离目录，不进入生产 DI）与测试报告。
- **验证与量化阈值**：干净克隆环境按文档一键启动成功率 100%；`dotnet build -c Release` 0 warning/0 error；RLS 机制测试 `TC-MT-001`~`TC-MT-006` 全通过（含连接池跨租户复用 1000 次切换 0 泄漏）；Outbox 同事务回滚/崩溃恢复验证通过；Spike 证据覆盖 SC Role Selection（SCP 侧接受 SCU N-ACTION、反向请求 `SCU-role=0, SCP-role=1` 被对端 AC 接受）、fo-dicom 程序集实际 API 签名核对（`DicomUID.StorageCommitmentPushModel` 等字段名、异步 `IDicomNEventReportRequestProvider` 模式以锁定程序集反射/编译核实为准，禁止照抄旧 README）、大文件流式内存增量 < 256 MiB、OHIF 锁定版本的 QIDO/WADO 请求格式实测匹配。关联用例 `TC-MT-001`~`TC-MT-006`、`TC-OPS-001`、`TC-SEC-016`。
- **未来执行时须输出的文档**（**本次仅规定路径，不预先创建报告**）：`docs/verification/m0-sp0-spike-report.md`（含 `SP0-A`–`SP0-D` 4 个子 Spike 分项结论与未决风险）、`docs/verification/m0-conformance-baseline.md`（锁定框架/fo-dicom/OHIF/DCMTK 版本与镜像 digest）、`docs/verification/m0-gate-review.md`（`E0`/`SP0`/`X0` 评审单及签署）、`docs/dcs/dicomweb-capabilities-draft.json`（初始草案快照）。
- **准出 `X0` 与签署**：所有 M0 基线任务为 `Done`；`SP0` 结论为 `Pass`（任一关键技术假设被证伪且未形成批准替代方案则 `Rework`）；无 P0/P1 缺陷；ADR-011~021 全部 `Accepted`（或明确不采纳并记录替代决策）。签署：架构负责人（主签）、产品负责人、QA 负责人、安全负责人、技术负责人/CTO。
- **回退规则**：若 `SP0` 失败（如锁定 fo-dicom 版本无法可靠实现跨关联 N-EVENT-REPORT 或特定 TLS 配置），停留在 M0 `Rework`：只允许三种处理——调整库版本（重新核对许可证与兼容性）、更换隔离的 DICOM 栈适配层并提交 ADR-013/SC 适配补充、或经正式 CR 缩减声明范围（不得把非标准回执改称标准 SC）。

## 4. M1 — BYOS存储抽象与隔离

- **目标**：完成 `Storage` 模块与 BYOS 隔离，通过统一 `IObjectStorageProvider` 抽象实现 S3 兼容存储读写、哈希/版本/加密与孤儿回收，并同时验证 MinIO 与真实 AWS S3。
- **非目标**：不实现租户用户管理全流程（Profile 可由测试夹具/受控种子 API 写入，正式 RBAC 门户在 M2/M5）；不实现上传 Session API；不承诺未测 Azure/GCS 生产可用。
- **准入 `E1`**：`X0 = Pass`；真实 AWS S3 测试 Bucket × 2（分属两套独立 IAM 凭证）与 KMS Key（或合规信封密钥源）就绪，凭据通过 Secret Store/环境注入，严禁写入 Git；云测试预算与清理策略获运维批准。 **按 `CR-Gate-2026-0001`（2026-12-31，仅 M1 开发/测试期）**：以两个独立 MinIO 实例/Bucket（独立凭据、版本化）+ 本地 AES-256-GCM 信封密钥源作 `LOCAL_EQUIVALENT_NOT_AWS` 等价环境；真实 AWS 双桶/IAM/KMS 保留为生产发布前强制补证项（`R-022` Open），不得冒充 AWS；安全红线零降级。
- **核心任务与责任角色**：`CVNA-M1-T01`~`CVNA-M1-T10`（存储后端负责人主责，平台后端与安全工程师协作）：Profile 模型与密钥引用（`T01`）、S3 Provider 流式 Put/Get/Head/Exists/Multipart（`T02`）、ObjectKey 规范化与前缀校验（`T03`）、SHA-256/版本/ETag 元数据与条件请求（`T04`）、KMS/SSE-KMS 或信封加密与 AAD（`T05`）、Profile 加密凭据引用与轮换接口（`T06`）、配额计量基础与预留（`T07`）、Orphan GC（宽限期 + 引用差集）（`T08`）、MinIO 与 AWS S3 契约测试矩阵（`T09`）、跨租户负向与故障注入/对账工具（`T10`）。
- **交付产物**：`Storage` 四层代码与 EF 迁移、Provider 契约测试套件、Orphan GC Worker 与 dry-run 报表工具、`deploy/compose` MinIO 配置与 AWS S3 集成测试配置模板、BYOS 配置与密钥轮换设计说明。
- **验证与量化阈值**：MinIO 双独立实例上同一套契约测试 100% 通过（Put/Get/Head/版本读取/Multipart ≥ 100 MiB/中止清理/条件失败；按 `CR-Gate-2026-0001` 开发期口径，真实 AWS 同套复跑移至生产发布前 `R-022`）；`TC-STO-001`~`TC-STO-018` 全通过；两个测试 Tenant 使用不同 Bucket/凭据，跨租户 IAM 访问拒绝率 100%；`profileKeyPrefix` 非法输入拒绝率 100%；ETag 被当 SHA-256 使用的代码路径静态/单元检查为 0；加密开启时直接下载密文不包含输入明文标记串（抽样测试命中率 0）；1 GiB 流式传输单实例 RSS 增量 < 256 MiB；Orphan GC 对宽限期内或无 DB 连接确认的对象删除数为 0（dry-run 与真实 GC 对账一致）。
- **未来输出文档**：`docs/verification/m1-byos-contract-matrix.md`（MinIO 与真实 AWS S3 差异矩阵：版本 ID、ETag、加密头、Multipart ETag、条件写）、`docs/verification/m1-security-storage-test.md`（跨租户与加密测试报告）、`docs/verification/m1-gate-review.md`、`docs/ops/byos-provisioning-guide.md`（医院 BYOS 开通与最小 IAM 权限手册初版）。
- **准出 `X1` 与签署**：10 项任务 `Done`；开发期以 MinIO 双独立实例 + 本地信封密钥源契约矩阵与安全证据齐（显式 `LOCAL_EQUIVALENT_NOT_AWS`，不含 Secret）；真实 AWS S3 双验证保留为生产发布前强制补证项（`CR-Gate-2026-0001`、`R-022` Open，不得以 MinIO 结果冒充 AWS）；P0/P1=0；P2 限制有书面记录。签署：架构负责人、存储/后端负责人、QA 负责人、安全负责人。
- **回退规则**：若本地等价环境或后续真实 AWS 验证失败（如对象锁/版本/加密头差异导致哈希核对不一致），`X1 = Rework`；按 `CR-Gate-2026-0001`，M1 开发期 `X1` 通过不宣称真实 AWS 已验证，生产发布前必须完成 AWS 补证，否则不得进入生产准出；若某试点医院确定只用 Azure/GCS，须先按 CR 将该 Provider 升为试点前 Must 并补足本门禁等价验证后再准出。

## 5. M2 — 多租户权限与Gateway机器身份

- **目标**：交付完整租户/成员/RBAC、分型上下文、RLS 强制隔离、用户 OIDC/登录认证与缓存失效、Gateway Enrollment/PKI 证书全生命周期及 `IngestionHost` mTLS 身份解析。
- **非目标**：不开放正式 DICOM 实例上传入库（mTLS 认证、心跳与身份自检接口可用）；不做 Q/R 桌面主体（在 M7）。
- **准入 `E2`**：`X1 = Pass`；OIDC 测试提供方（或本地 Keycloak 容器 IdP）配置可用；Cloud VNA 机器 CA（根/中间 CA 与 KMS/密钥保护签名服务）测试 PKI 就绪；Gateway 侧 `XGW-001`/`XGW-002` 完成，`XGW-003` 具备联调版本。
- **核心任务与责任角色**：`CVNA-M2-T01`~`CVNA-M2-T10`（身份与平台后端负责人主责，安全工程师深度参与）：Tenant/Membership/RBAC 数据模型与权限点目录（`T01`）、OIDC 认证与 `UserTenantContext` 构建（`T02`）、成员停用/角色变更缓存失效与令牌吊销（`T03`）、`Gateway` 注册/AE 绑定/暂停恢复（`T04`）、Enrollment Token 哈希存储与原子消费（`T05`）、CSR 校验/CA 签发/`PendingActivation`→`Active` 激活（`T06`）、证书轮换/过期恢复审批/吊销与存量连接主动断开（`T07`）、`IngestionHost` mTLS 指纹精确匹配中间件与限流（`T08`）、`PlatformTenantContext` 审批工单/独立 DB 角色/双人审批与审计（`T09`）、RBAC/RLS/PKI 安全负向测试与管理基础页（`T10`）。
- **交付产物**：`Tenancy`/`Identity`/`Gateways` 模块与迁移（含全部复合外键与 RLS Policy）、机器 CA 运维脚本/配置（不含私钥明文）、`IngestionHost` mTLS 认证与连接注册表（支持按 `CredentialId`/`GatewayId` 断开连接）、Enrollment/证书管理 REST API 与 OpenAPI 快照、基础管理页面（Gateway/成员/证书列表与操作）。
- **验证与量化阈值**：`TC-MT-007`~`TC-MT-019`、`TC-PKI-001`~`TC-PKI-016` 100% 通过；同 Token 并发 50 请求仅 1 次成功消费；无效/过期/吊销/未登记指纹/仅 Issuer+Serial 撞库证书拒绝率 100%；跨租户越权测试（修改 URL/Body/Header `tenantId`、越权 `batchId`/资源 ID）0 次泄漏（默认 404）且 100% 写审计；吊销操作后新请求拒绝时延 ≤ 5s（主动清缓存 + 存量连接断开 ≤ 10s 完成），自然缓存 TTL ≤ 30s 收敛验证通过；与 Gateway 测试客户端（`XGW-003`）跨进程 mTLS 握手、轮换重叠期双证书并存与吊销断连联调通过。
- **未来输出文档**：`docs/verification/m2-rbac-rls-matrix-report.md`（角色×资源×操作实测矩阵）、`docs/verification/m2-pki-lifecycle-report.md`（Enrollment/轮换/吊销/断连证据）、`docs/security/threat-model-identity-rls.md`（身份与租户威胁模型及缓解映射）、`docs/verification/m2-gate-review.md`、`docs/ops/pki-operations-runbook.md`（CA 保护、吊销应急与恢复流程）。
- **准出 `X2` 与签署**：10 项任务 `Done`；安全负向用例全绿、无 P0/P1；威胁模型评审签字；外部 `XGW-003` 最小握手联调记录归档（Gateway 仓代码合入节奏按其自身发布流程，但接口行为须与本契约测试一致）。签署：架构负责人、安全负责人（一票否决）、QA 负责人、产品负责人。
- **回退规则**：出现任何跨租户可读/可写成功或证书伪造通过即判 P0 缺陷并 `Rework`；禁止通过关闭 RLS、关闭全局过滤器、放宽证书指纹匹配或跳过 Calling AE 校验来“修复”联调失败。

## 6. M3 — 可靠入库与元数据索引

- **目标**：完成 Gateway→Cloud VNA 的 Session/Batch/实例流式上传、两阶段一致性、幂等与冲突隔离、会话关闭冻结与 `StudyTransferClosed` 事件、PG Outbox/Inbox 可靠分发、DICOM 元数据与 Device 索引。
- **非目标**：不把 `UploadReceipt` 当 SC 承诺；不在本里程碑宣称标准 SC 闭环（M4 实现）；STOW-RS 不在本里程碑开放（默认关闭）。
- **准入 `E3`**：`X2 = Pass`；Gateway 侧 `XGW-005`/`XGW-006` 达到可联调构建（具备规范 Part 10 字节与 `Digest` 头发送能力）；S3 Provider（M1）在目标吞吐下稳定；合成 DICOM 数据集生成器含私有属性、多帧与已知哈希样本。
- **核心任务与责任角色**：`CVNA-M3-T01`~`CVNA-M3-T10`（入库链路负责人主责）：`TransferSession`/`Batch`/Item 模型与 API（`T01`）、`Digest` RFC 9530 解析与流式 PS3.10/UID/哈希校验（`T02`）、两阶段上传状态机与租约接管（`T03`）、S3 Multipart 对接与失败 Abort/幂等回执（`T04`）、冲突隔离与防覆盖（`T05`）、`close` 行锁原子冻结与 `expectedSetSha256` 计算（`T06`）、`StudyTransferClosed` 与 `InstanceObjectStored` Outbox 同事务写入（`T07`）、`DicomMetadata` Study/Series/Instance/Device 解析与索引 Worker（`T08`）、PG 故障/超时/Worker 崩溃故障注入与 Orphan GC 对账联调（`T09`）、入库对账查询 API 与基础指标/仪表盘（`T10`）。
- **交付产物**：`Ingestion` 与 `DicomMetadata` 模块及迁移、`IngestionHost` `/api/v1/gateway/transfer-sessions*` 完整端点与 OpenAPI/JSON Schema 契约包 v1（不可变 digest 发布）、`WorkerHost` 索引消费者与 Inbox、入库故障注入测试套件、跨仓契约测试包（供 Gateway CI 拉取执行）。
- **验证与量化阈值**：`TC-ING-001`~`TC-ING-024`、`TC-MT-017`、`TC-MT-020`、`TC-SEC-003`（入库路径 PHI 日志扫描）100% 通过；NFR-01 索引延迟 `p95 ≤ 30s`、`p99 ≤ 60s`（基准环境 S1 负载 80% 速率）；NFR-02 聚合吞吐 ≥ 150 MB/s、≥ 20 Gateway 会话 / ≥ 100 并发 PUT；NFR-03 1 GiB 上传 RSS 增量 < 256 MiB；故障注入（阶段②后杀进程、阶段③提交前 kill PG 连接 60s、Outbox 提交后 Worker 立即崩溃）重复 50 轮：所有已返回 `201/200` 的实例最终 `Available` 且 `Indexed`，零丢失、零重复有效业务行、零已关闭会话混入新实例；`close` 并发压测中关闭后到达的写入 100% 被拒且 `expectedSetSha256` 与实际冻结集合 100% 一致；BYOS 中抽样 1000 个文件字节级哈希与 Gateway 落盘 Part 10 原文件完全一致（私有属性与像素编码未改写）；跨进程与 Gateway 真实 Connector（`XGW-005`/`006`）联调通过。
- **未来输出文档**：`docs/verification/m3-ingestion-reliability-report.md`（含故障注入矩阵、恢复统计、孤儿 GC 对账）、`docs/verification/m3-performance-baseline.md`（NFR-01/02/03 原始数据与硬件拓扑）、`contracts/openapi/v1/ingestion-openapi-v1.json`（冻结契约快照）与哈希清单、`docs/verification/m3-gate-review.md`。
- **准出 `X3` 与签署**：10 项任务 `Done`；量化阈值全部达标；P0/P1=0；契约快照哈希经 Gateway 侧核对兼容。签署：架构负责人、后端负责人、QA 负责人、性能/运维代表。
- **回退规则**：任何“PG 未提交成功但向 Gateway 返回 201”“close 后仍写入原 Session 期望集合”“同字节不同哈希却覆盖对象”均为 P0，里程碑立即 `Rework` 且冻结后续里程碑准入。

## 7. M4 — Storage Commitment与传输会话Manifest

- **目标**：实现符合 PS3.4 Annex J 的 Storage Commitment SCP（DIMSE-N 双向 TLS 身份、Role Selection、N-ACTION 精确校验、Intent 预登记匹配、Storage Level 2 Full 验证、跨关联反向 N-EVENT-REPORT 与传输重发）、SC Intent 预登记 API、传输会话 Manifest 状态机与严格 `ManifestFinalized` / `ClosedWithExceptions`。
- **非目标**：`X4` 通过**不等于**任何医院已满足生产 SC 启用条件（生产对外承诺须 `G-SC-SITE`）；不用 HTTPS 拉取状态替代 N-EVENT-REPORT 作为承诺结果通道；不填写未验证可用的 Retrieve AE `(0008,0054)`。
- **准入 `E4`**：`X3 = Pass`；`SP0-A` 确定的 fo-dicom 版本与 DIMSE-N 封装模式评审通过；Gateway 侧 `XGW-008`/`XGW-009` 具备 SCU 与跨关联回调接收联调版本；专用 DIMSE 监听端口/TLS 证书（Cloud VNA SC SCP 证书）与测试网络路径就绪。
- **核心任务与责任角色**：`CVNA-M4-T01`~`CVNA-M4-T10`（DICOM/SC 负责人主责）：`DimseHost` SC Association/TLS/Role Selection 处理与 Calling AE+证书指纹绑定（`T01`）、`PUT/GET commitment-intents` 预登记（校验 `Closed` Session 与期望子集）（`T02`）、N-ACTION Command/Dataset Tag 与集合相等性精确校验（`T03`）、SC 事务持久化与实例 `commitmentStatus` 推进（`T04`）、Storage Level 2 Full 逐对象 BYOS 读取/版本/SHA-256 验证 Worker（`T05`）、EventType 1/2 与 Type 1C / Failure Reason 结果构造与冻结哈希（`T06`）、反向 Association（SCU-role=0/SCP-role=1、Calling/Called AE 规则）发送与重试/退避/`Reported` 终态（`T07`）、Transaction UID 生命周期防复用与超时对账（`T08`）、`Manifest` 聚合器/乐观锁 `revision`/不可变清单 BYOS 写入与原子指针切换（`T09`）、跨实现互操作（fo-dicom 双向 + dcm4che/DCMTK 独立实现）与 SCP DCS 初稿（`T10`）。
- **交付产物**：`StorageCommitment` 与 `Manifest` 模块及迁移、`DimseHost` SC SCP 与反向通知器、`WorkerHost` SC 校验与清单聚合作业、`contracts/dicom-conformance/cloudvna-sc-scp-draft.md`（SCP DCS 初稿，明确标注 Retrieve AE 省略或实测值）、独立实现互操作脚本/容器配置（dcm4che 容器 + DCMTK 3.6.6 工具）、Manifest JSON Schema 与示例快照。
- **验证与量化阈值**：`TC-SC-001`~`TC-SC-024`（`TC-SC-024` 的站点 VPN 部分可在预生产网络预检环境执行并记录，正式站点项在 `G-SC-SITE` 复核）、`TC-MAN-001`~`TC-MAN-012` 100% 通过；N-ACTION 非标准字段/缺 Tag/重复 SOP 引用/集合不匹配/Intent Gateway 不符拒绝率 100%；EventType 2 在“部分成功”和“0 成功”两种场景下序列合集恒等于原请求全集、交集为空、0 成功时 `Referenced SOP Sequence` 省略（100% 通过）；未收到 `0x0000` RSP 重发的报文 dataset 与命令 EventType/UID 哈希与首次冻结值 100% 一致，收到 `0x0000` 后重发次数为 0；代码与数据库枚举中不存在 `Acknowledged`（CI 静态扫描 0 命中）；期望 120 成功 118 场景构造测试中 `ManifestFinalized` 出现次数为 **0**（只能保持 `TransferClosed` 或进入 `ClosedWithExceptions` 且 `isComplete=false`）；全 120 成功且 Indexed 后 `ManifestFinalized` 成功、BYOS 清单哈希与 DB 记录 100% 一致、并发 20 个聚合触发仅产生递增合法 revision 无分叉；跨进程互操作：fo-dicom 锁定版本 ↔ Cloud VNA SCP、Gateway SCU ↔ Cloud VNA SCP，以及 dcm4che 独立 SC 实现交叉收发 N-EVENT-REPORT（dcm4che 侧作为参考工具/SCU/SCP 交叉验证以 SP0 核实其可独立运行的工具类为准）全部通过；NFR-06 `p95 ≤ 5 分钟` 达标。
- **未来输出文档**：`docs/verification/m4-sc-interop-matrix.md`（fo-dicom/DCMTK/dcm4che 交叉互操作证据）、`docs/verification/m4-sc-fault-and-retry-report.md`（断网/重启/重复事件/UID 防复用）、`docs/verification/m4-manifest-state-report.md`（状态迁移与 100% 条件证据）、`docs/dcs/cloudvna-storage-commitment-scp-dcs-v1-draft.md`（与 `contracts/dicom-conformance/` 同步，明确不声明未实现项）、`docs/verification/m4-gate-review.md`。
- **准出 `X4` 与签署**：10 项任务 `Done`；互操作矩阵与故障恢复全通过；P0/P1=0；SCP DCS 经 DICOM 标准符合性评审。签署：架构负责人（DICOM 标准主审）、安全负责人（TLS/身份）、QA 负责人、产品负责人。
- **回退规则**：若反向网络在测试环境无法打通或独立实现交叉验证失败，`X4 = Rework`；禁止通过把 SC 改成“HTTP 查询成功即 Committed”或修改 EventType 含义绕过。允许在 M4 内整改协议适配，但 M5 业务开发必须等待 `X4 = Pass`（M5 前置链按严格串行执行，团队可在等待期做非编码的 M5 查询 SQL 评审/原型文档，不提交 M5 业务代码）。

---

## 8. M5 — 检索、管理门户与授权下载

- **目标**：提供租户内 Study/Series/Instance/Device 检索、Razor Pages + Web API 管理门户（用户/角色/Gateway/证书/Storage Profile/传输会话/Manifest 视图）、受控 PHI 展示、审计查询和授权影像流式下载。
- **非目标**：不替代完整 DICOMweb（OHIF 浏览在 M6 准出）；不提供跨医院检索；不向门户暴露 BYOS 永久密钥。
- **准入 `E5`**：`X4 = Pass`；`DicomMetadata` 索引数据规模可支撑检索测试（提供批量合成元数据回填工具，但测试数据与业务接口隔离）；RBAC 权限点目录在 M2 基础上补齐检索/下载/审计权限点。
- **核心任务与责任角色**：`CVNA-M5-T01`~`CVNA-M5-T10`（门户/检索后端与前端负责人协作）：Study/Series/Instance/Device 检索查询服务与索引优化（`T01`）、强制分页/白名单排序/参数化与 `tenant_id` 过滤（`T02`）、检索权限与 PHI 字段级裁剪（按角色）（`T03`）、管理门户布局/登录会话安全（CSRF/Cookie）与成员/Gateway/证书管理页（`T04`）、Storage Profile 配置页（凭据只写不回显）与连通自检（`T05`）、传输会话/批次/实例正交状态与冲突隔离查看页（`T06`）、Manifest 状态与不可变清单下载查看（明确“会话关闭≠临床完整”文案）（`T07`）、授权单实例/批量流式下载与打包审计（`T08`）、审计只追加查询与导出（导出记审计）（`T09`）、检索与门户安全/性能测试（`T10`）。
- **交付产物**：检索与管理 API（OpenAPI 更新）、Razor Pages 管理门户页面与前端静态资源（不含业务 Viewer）、查询复合索引迁移脚本、下载审计报表、检索 API 文档。
- **验证与量化阈值**：`TC-RET-001`~`TC-RET-012`、`TC-MT-016`、`TC-MT-019`、`TC-SEC-002`（跨租户检索枚举）100% 通过；所有列表查询 SQL 经 `EXPLAIN` 检查命中 `tenant_id` 前导索引（无全表扫描），分页上限服务端强制生效；跨租户资源 ID 访问返回 `404` 比例 100% 且审计写入 100%；Auditor 角色调用影像内容下载接口拒绝率 100%；未 `Available` 或未 `Indexed` 的对象出现在检索/下载结果中的次数为 **0**；在冻结的 NFR-04 数据规模预演子集（≥ 20 万 Study / 100 万 Instance，完整规模在 M9 复核）上常用查询 `p95 ≤ 500ms`；批量下载中途取消后服务端流与临时资源 100% 释放（句柄泄漏检查通过）。
- **未来输出文档**：`docs/verification/m5-search-and-portal-report.md`、`docs/verification/m5-access-control-audit-report.md`（含 PHI 字段级最小化检查表）、`docs/user-guide/portal-admin-and-search-guide.md`（初版用户/管理员手册）、`docs/verification/m5-gate-review.md`。
- **准出 `X5` 与签署**：10 项任务 `Done`；权限/PHI 最小化负向用例全绿；P0/P1=0。签署：产品负责人（UX 与文案边界主签）、安全负责人、QA 负责人、架构负责人。
- **回退规则**：发现任一跨租户数据出现在检索列表、导出审计或下载流中即判 P0 并 `Rework`；禁止通过给 Auditor/Researcher 放开超范围接口临时绕过权限矩阵。

## 9. M6 — DICOMweb与OHIF（MVP门禁）

- **目标**：按 PS3.18 `2026e` 实现并声明 Capabilities、QIDO-RS、WADO-RS（Retrieve/Metadata/BulkData/Frames/Rendered）与 OHIF 集成，完成端到端浏览器影像浏览 MVP，并正式执行 `G-SC-SITE` 放行规则核验。
- **非目标**：STOW-RS 默认关闭（仅完成默认关闭与“如误启用也只走受控 ImportBatch”的契约保护验证，不作为 MVP Must 开放）；不宣称视频/多帧编码渲染支持（`O` 项）；不自研诊断级 Web Viewer。
- **准入 `E6`**：`X5 = Pass`；OHIF 锁定版本（`SP0-C` 确定）与构建工具链（Node/`pnpm` 容器化锁定）可重复构建静态产物；DICOMweb 符合性声明矩阵（`contracts/dicom-conformance/dicomweb-matrix.md`）评审通过。
- **核心任务与责任角色**：`CVNA-M6-T01`~`CVNA-M6-T10`（DICOMweb/Viewer 负责人主责）：`OPTIONS {BaseURI}` Capabilities 生成与动态配置一致性（`T01`）、QIDO-RS 全部 6 个 M 资源与 `dicom+json`/XML multipart 媒体类型（`T02`）、QIDO 查询参数/`includefield`/`limit`/`offset` 与空结果 `204`（`T03`）、WADO Study/Series/Instance 与两种 `multipart/related` 必选媒体类型（`T04`）、Metadata 三种资源与 `dicom+json`/`dicom+xml`（`T05`）、BulkData 不透明引用与 Frames（含范围校验与压缩帧媒体类型声明）（`T06`）、Rendered 四资源与 `8.7.4` 声明媒体类型矩阵实现（`image/jpeg`、`text/plain` 等 Must/`R` 项）（`T07`）、`DicomWebHost` Bearer 认证/BFF 令牌注入/CORS/CSRF/防 SSRF 与统一 `404` 防枚举（`T08`）、OHIF 静态构建、运行时配置与 BFF 代理启动集成（`T09`）、DICOMweb 契约测试、OHIF E2E 自动化与 `G-SC-SITE` 门禁执行器/检查单（`T10`）。
- **交付产物**：`DicomWeb` 模块、`DicomWebHost`、OHIF 版本锁定与补丁清单（若有配置适配）、`contracts/dicom-conformance/dicomweb-conformance-statement.md` 与机器可读声明快照、OHIF 部署配置（Nginx/Ingress 示例）、`G-SC-SITE` 站点启用检查表与自动化核验脚本、STOW 默认关闭配置证明。
- **验证与量化阈值**：`TC-DWEB-001`~`TC-DWEB-020`、`TC-SEC-002`、`TC-SEC-004`、`TC-SEC-006` 100% 通过；QIDO 6 个 M 资源（含 `/studies/{study}/instances`）与 WADO Retrieve M 资源（Study/Series/Instance/Metadata×3/BulkData/Frames/Rendered×4）路由契约测试通过率 100%；声明矩阵 = `OPTIONS` 响应 = 实测行为三者 diff 为空；`application/dicom+json` 响应 100% 为 Annex F 顶层数组（无业务包装）；Rendered `D`/`R` 声明项 `Accept` 与 `/rendered` 路径实测一致；Token 出现在 URL Query 的请求被拒绝或忽略且不认证（测试 0 例凭 URL Token 通过认证）；BulkData 外部 URL/内网地址 SSRF 测试拦截率 100%；STOW-RS `POST /dicomweb/studies` 与 `/studies/{study}` 在默认配置下返回固定关闭码（默认 `404`），返回 `202` 的次数为 **0**；OHIF 对多帧 CT/MR（含私有属性对象）、大实例与跨租户 Study 的 E2E：授权 Study 打开并正确渲染帧、跨租户 Study 打不开且无对象数据泄漏（`X6` 证据必须附 Playwright/浏览器自动化报告与截图摘要）；NFR-05 WADO `p95 ≤ 500ms`（同区域 MinIO 基线）达标。`G-SC-SITE`：对申请生产 SC 的试点站点逐项核验检索路径可用（WADO 实测 200 且字节哈希一致，或已验证 Retrieve AE）、DCS 发布且含保留/删除参数（无虚假 Retrieve AE）、反向网络与双向 TLS/Role Selection 通过、`X4=Pass`；任一站点未过则该站点标志位保持 `Disabled`（系统级开关强制，非仅 UI 提示）。
- **未来输出文档**：`docs/verification/m6-dicomweb-conformance-report.md`（逐资源/媒体类型实测结果）、`docs/verification/m6-ohif-e2e-report.md`（含浏览器/分辨率/渲染截图摘要与跨租户负向截图）、`docs/dcs/cloudvna-dicomweb-conformance-statement.md`（正式发布版，链入契约快照）、`docs/dcs/cloudvna-storage-commitment-scp-dcs-v1.md`（SC 正式版，由 M4 草案按站点实测复核后同步发布）、`docs/verification/m6-g-sc-site-checklist.md`（按申请站点逐份填写，无站点申请时出具“本里程碑无生产站点放行”说明及站点门禁锁定测试证据）、`docs/verification/m6-mvp-gate-review.md`（MVP 准出评审单）。
- **准出 `X6`（MVP 门禁）与签署**：PRD 第 16.2 节 MVP 六条全部满足；10 项任务 `Done`；P0/P1=0、安全红线零豁免。签署：产品负责人（主签 MVP）、架构负责人、QA 负责人、安全负责人、DICOM 标准负责人、运维代表。
- **回退规则**：若 Rendered `R` 项无法按期实现，不能通过悄悄从代码注释删要求却仍宣称完整 WADO-RS Rendered 符合性来准出——必须二选一：实现并通过测试，或经正式 `CR-Scope` 调整对外符合性声明（精确限定声明子集、同步修改 PRD 声明与 Capabilities 且确认不违反 PS3.18 对服务整体符合性的定义，必要时对外表述改为“部分实现/不支持完整 WADO-RS Retrieve 服务”并明确列出非符合项），评审未达成一致则 `Rework`。

## 10. M7 — Cloud DICOM Q/R

- **目标**：实现受认证的 Cloud DICOM Query/Retrieve SCP，支持桌面客户端（设备主体证书模式与评估后的 User Identity 模式）安全检索与获取授权影像。
- **非目标**：不把 AE Title 或来源 IP 作为身份认证；不为未验证 C-MOVE 网络/权限的环境默认开放 C-MOVE；不声称兼容未实测的全部 DICOM 客户端。
- **准入 `E7`**：`X6 = Pass`；DIMSE 监听资源与 Q/R 专用端口/AE 隔离方案确认；`SP0-D` Q/R over DICOM TLS 与 User Identity 调研结论已评审；DCMTK 3.6.6 工具与本机/容器可用；RadiAnt/MicroDicom 测试安装包（合法授权测试版本）或预生产验证环境可用；试点桌面客户端型号清单确认。
- **核心任务与责任角色**：`CVNA-M7-T01`~`CVNA-M7-T10`（DICOM/SCP 负责人主责）：DIMSE TLS 关联与设备证书指纹 + Calling AE 校验（`T01`）、User Identity Negotiation 服务端验证（按 SP0 结论支持的模式）（`T02`）、`DicomClientPrincipal` 与策略/审计主体模型（`T03`）、C-ECHO SCP（`T04`）、Study Root C-FIND SCP（Patient/Study/Series/Instance 级匹配键与分页/取消，过滤未 `Available`/`Indexed` 对象）（`T05`）、C-GET SCP（同关联 C-STORE 回传、并发限制、流控与 C-CANCEL）（`T06`）、受控 C-MOVE SCP 与 `RetrieveDestination` 预登记/同租户/主体授权校验（`T07`）、Patient Root FIND/GET 评估实现（按 Should 优先级，未实现则 DCS 明确不声明）（`T08`）、Q/R 限流/空闲超时/最大关联数/证书吊销主动断开集成（`T09`）、Q/R DCS 与桌面客户端互操作矩阵测试（`T10`）。
- **交付产物**：`DicomQueryRetrieve` 模块与策略表迁移、`DimseHost` Q/R SCP（可与 SC 端口分离）、`RetrieveDestination` 管理 API（仅 Hospital Admin 可配置且做地址白名单/非云元数据段校验）、Q/R DCS、兼容性矩阵文档。
- **验证与量化阈值**：`TC-QR-001`~`TC-QR-014` 100% 通过；无证书/指纹未登记/Calling AE 不匹配/AE 冒用/跨租户 UID 查询拦截率 100%，审计中设备主体 `principal_type=Device` 准确记录且伪造 `UserId` 数为 0；C-FIND/C-GET 结果 100% 属于当前主体 Tenant 与数据授权范围且状态可见（未 `Available`/`Indexed` 项返回数为 0）；C-GET 大数据量传输支持 C-CANCEL，取消后 5s 内停止发送后续实例且连接可正常关闭或按协议释放；C-MOVE 指向未登记目标/他租户目标/云元数据 IP（如 `169.254.169.254`）拒绝率 100%；Q/R DCS 中每个声明的 SOP Class/信息模型级别与自动化探测响应 100% 一致；互操作矩阵覆盖 DCMTK 3.6.6（`echoscu`/`findscu`/`getscu`/`movescu`）全通过，RadiAnt 与 MicroDicom 按试点目标清单实测（若某客户端不支持设备证书+必须匿名则按 ADR-021 限制记录为已知兼容性限制，绝不为其开匿名无证书端口；若试点必须支持无 User Identity 的指定客户端且安全策略要求网络层隔离，须单独 CR + 安全负责人批准受限专网部署方案，默认不纳入基线 Must）。
- **未来输出文档**：`docs/verification/m7-dicom-qr-interop-matrix.md`（客户端版本/OS/TLS 模式/SOP Class 逐项结果）、`docs/dcs/cloudvna-dicom-qr-conformance-statement.md`、`docs/ops/dicom-client-onboarding-guide.md`（证书、AE、端口与故障排查）、`docs/verification/m7-gate-review.md`。
- **准出 `X7` 与签署**：10 项任务 `Done`；DCS 与实测一致；P0/P1=0；目标客户端互操作达到试点要求。签署：DICOM 标准负责人、安全负责人、QA 负责人、产品负责人。
- **回退规则**：任何仅凭 IP/AE 放行检索或跨租户返回结果的行为均为 P0 安全缺陷并 `Rework`；C-MOVE 联调未通过时可经 `CR-Scope` 将 C-MOVE 从试点声明范围移除（保持 `Should`/关闭），但不得保留“文档写支持、运行时不安全可用”的不一致状态。

## 11. M8 — 科研导出、去标识与生命周期

- **目标**：实现科研数据选取/快照/审批、PS3.15 指定 Profile/Option 去标识、Burned-in PHI Fail-Closed 人工复核、校验打包与限时下载、存储配额、保留策略、法律保全和可恢复删除。
- **非目标**：**不实现跨医院共享、不建 `ShareGrant` 表、不开放跨租户共享接口**；不宣称 HIPAA 认证或绝对匿名；STOW-RS 不因本里程碑自动开放（如启用须另行走 CR 并仅允许 `ImportService`/`dicom:store`）。
- **准入 `E8`**：`X7 = Pass`；医院/机构数据治理与伦理审批流程要求已收集（用于配置审批角色与材料要求）；PS3.15 Profile/Option 选择清单与高风险模态 Burned-in 策略表经安全/合规评审；独立测试集包含 `(0012,0030)=YES`、缺失该 Tag 的高风险模态、私有 Tag、嵌套序列 UID 引用样本。
- **核心任务与责任角色**：`CVNA-M8-T01`~`CVNA-M8-T10`（数据治理/后端负责人主责，安全合规深度评审）：`ResearchProject`/成员/查询快照与集合哈希（`T01`）、导出申请与审批状态机（DB 约束 `approved_by != requested_by`、快照哈希绑定）（`T02`）、容量/数量预估与审批后锁定（`T03`）、PS3.15 基本 Profile 与 Option 规则引擎（版本化配置）（`T04`）、项目级确定性 UID 映射与嵌套引用一致性（`T05`）、`Burned In Annotation` 检查与高风险模态 Fail-Closed 人工复核工作流（`T06`）、去标识执行与打包（Part 10 重建后按最终输出字节算 SHA-256、导出 Manifest 与去标识报告）（`T07`）、限时受控下载与临时包到期清理审计（`T08`）、`RetentionPolicy`/`LegalHold`/宽限期删除/物理删除核验与 BYOS-PG 一致性对账（`T09`）、配额扣减释放闭环与去标识/生命周期专项安全测试及“无 ShareGrant”验证（`T10`）。
- **交付产物**：`ResearchExport`、`Lifecycle` 完整模块与迁移（检查约束含禁自批），导出 Worker 与人工复核队列界面/API，版本化去标识规则配置文件（纳入 Git 与发布哈希），导出包规范文档，生命周期与法律保全运维手册，跨院共享未实现的架构/数据库负向证明。
- **验证与量化阈值**：`TC-EXP-001`~`TC-EXP-012`、`TC-SEC-005`（PHI 审计与导出报告最小化）、`TC-OPS-005`（删除与生命周期一致性故障恢复）100% 通过；自批尝试拦截率 100%（含 API 直调与 DB 直写 Check 约束）；审批后篡改查询条件或 UID 集合导致快照哈希不符并拒绝执行的比例 100%；`Burned In Annotation=YES` 及策略定义的高风险模态属性缺失样本进入导出包而未人工复核的比例为 **0**（Fail-Closed 100% 生效）；私有 Tag 按所选 Profile 清除或按显式 Option 保留的行为与规则版本 100% 一致；导出包内每个文件 SHA-256 与 `manifest.json` 匹配率 100%、文件间 Study/Series/Instance UID 引用完整无悬空；法律保全期间物理删除执行次数为 **0**；宽限期内撤销删除恢复后对象可重新检索读取比例 100%；BYOS 物理删除失败时 DB 不虚标“已物理删除”（测试 50 轮 100% 符合）；数据库 schema 与 OpenAPI 路由扫描 `ShareGrant`/`share-grants` 命中数为 **0**（仅设计/历史文档允许出现字样）；如本里程碑获批启用受控 STOW（默认不启用），额外验证 10.5.3 状态码与 Annex I 响应序列（200/202 含义准确，绝不返回伪异步 202）。
- **未来输出文档**：`docs/verification/m8-deidentification-validation-report.md`（规则版本、样本清单、私有 Tag/UID 一致性、Burned-in Fail-Closed 实测）、`docs/security/deidentification-risk-assessment.md`（残余风险声明：人工复核必要性、不保证绝对匿名）、`docs/verification/m8-lifecycle-legalhold-report.md`、`docs/ops/data-lifecycle-and-export-runbook.md`、`docs/verification/m8-gate-review.md`。
- **准出 `X8` 与签署**：10 项任务 `Done`；去标识与生命周期风险评审通过；P0/P1=0。签署：安全/隐私负责人（一票否决）、产品负责人、架构负责人、QA 负责人。
- **回退规则**：若发现未复核 Burned-in 样本进入导出包或发生法律保全对象被删，立即判 P0、暂停导出/删除功能（Kill Switch 配置）、保全证据并 `Rework`；任何要求“放开跨院共享救急”的诉求必须走独立未来 ADR，不得在本里程碑临时关闭 RLS 实现。

## 12. M9 — 生产化、容灾与医院试点验收

- **目标**：把 MVP 及 Q/R、导出、生命周期能力转化为可生产运营产品：高可用与资源隔离、真实目标 BYOS 验证、凭证与证书运营轮换、性能与长稳、故障注入、备份/PITR 恢复、升级回滚、渗透测试、完整 DCS 与运维体系，完成医院生产试点验收。
- **非目标**：不承诺跨区域多活写、不承诺 HIPAA 认证；不在未完成医院数据使用审批与现场互操作前签署生产上线（本产品为归档与科研数据服务，非临床诊断用途）。
- **准入 `E9`**：`X8 = Pass`；试点医院现场网络/VPN/专线/回调可达性方案、PACS 发送方式与 Storage Profile（真实 BYOS）就绪；Gateway 侧生产候选版本（含 `XGW-012` 普通目标回归与升级备份回滚验证）就绪，且试点现场准入所需的 Gateway 既有项（参考 `V11-001`/`V11-002`/`V11-003` 与 `M7-OBS-001`~`005` 中试点适用项）已在 Gateway 仓按其实际计划完成或有书面豁免；预生产环境（拓扑与生产一致、数据全合成或经审批脱敏）可用。
- **核心任务与责任角色**：`CVNA-M9-T01`~`CVNA-M9-T10`（运维/SRE 与技术负责人主责）：生产 Helm/Compose 与资源配额/反亲和/多副本配置（`T01`）、TLS/证书/Secret 生产轮换与 KMS 权限审计（`T02`）、真实目标 BYOS（如试点选 Azure/GCS 则先完成对应 Provider 验证）全链路验证（`T03`）、全量 NFR 性能压测（NFR-01~06 在目标规模实测）（`T04`）、24h（及试点要求 72h）长稳与内存/句柄/连接/磁盘泄漏趋势分析（`T05`）、综合故障注入（PG 主备切换、BYOS 503 风暴、Worker kill、云→院隧道中断恢复）（`T06`）、PostgreSQL PITR 备份恢复与升级/回滚演练（`T07`）、独立渗透测试与高危/中危整改回归、SBOM 与可复现构建发布（`T08`）、监控告警/值班手册/应急预案/DCS 终稿汇编与医院现场端到端验收（`T09`）、试点验收材料归档与运维交接（`T10`）。
- **交付产物**：生产部署清单（Helm Chart / Compose 生产 overlay，不可变镜像 digest）、可复现构建报告与 SBOM、备份/PITR/回滚脚本与演练记录、全套 DCS 终稿（SC SCP、SCU 要求说明、Q/R、DICOMweb）与产品合规边界声明、运维手册/应急预案/监控大盘配置即代码、医院试点验收签署文件、第三方/独立渗透测试报告与整改证据。
- **验证与量化阈值**：`TC-OPS-002`~`TC-OPS-016` 及全量回归测试（`TC-*` 基线目录全部自动化/半自动用例）执行率 100%；NFR-01~09 全部实测达标（NFR-04 在 M0 冻结的目标索引规模全量验证；NFR-08 完成连续 24h 无虚假 `ManifestFinalized`、无静默数据丢失，RSS/句柄/连接无持续非线性增长；试点合同/方案要求 72h 时同样达标）；PITR 演练实测 RPO ≤ 5 分钟（WAL 归档正常条件）、RTO ≤ 60 分钟（含元数据校验与抽样对象哈希核对）；升级与回滚演练后未完成的 Gateway 上传/SC 事务无丢失（在源 Spool 与云端对账一致）；跨租户安全负向与渗透测试未关闭高危/中危数为 **0**、P0/P1 缺陷数为 **0**；所有 DCS 与发布二进制/配置声明一致性评审 100% 通过；医院试点现场至少 1 家目标医院完成：PACS→Gateway→Cloud VNA→目标 BYOS 全链路、 Enrollment/轮换、会话关闭、SC（若该站点启用则 `G-SC-SITE` 已签署）、门户/OHIF 浏览、桌面 Q/R、一次受控科研导出与审计追溯的端到端实测。
- **未来输出文档**：`docs/verification/m9-performance-and-stability-report.md`、`docs/verification/m9-dr-drill-and-rollback-report.md`、`docs/verification/m9-penetration-and-security-closure.md`、`docs/dcs/` 下全部终版 DCS、`docs/ops/production-runbook.md`（生产运维总手册）、`docs/ops/incident-response-plan.md`、`docs/pilot/hospital-pilot-acceptance-report.md`（医院试点验收签署件）、`docs/verification/m9-gate-review.md`。
- **准出 `X9`（医院生产试点门禁）与签署**：PRD 第 16.3 节医院生产试点 DoD 全满足；10 项任务 `Done`；所有 P0/P1 关闭并验证，P2 延期逐项有书面理由、缓解措施与复核入口。签署：医院授权代表（试点验收方）、产品负责人、技术负责人/CTO、安全/隐私负责人、QA 负责人、运维/SRE 负责人。
- **回退规则**：试点现场发生 P0（数据丢失/虚假成功/跨租户泄露）立即启动应急预案：暂停受影响站点 SC 生产标志或入口路由（保护现场与 Spool 不删除）、按 [06](dev/06_缺陷管理与BUG修复流程.md) P0 流程响应（24h 内给出根因与修复/回退方案目标）、必要时回滚到上一稳定发布包或恢复升级前备份；未通过复验与重新签署前不得恢复生产宣称。

---

## 13. 跨仓协同与 ImagingFlow Gateway 外部前置

### 13.1 外部协同阶段与任务映射

Gateway 的外部阶段按 `GW-Ph0`–`GW-Ph5` 引用，跨仓外部任务在本仓统一使用 `XGW-001`–`XGW-012`（权威定义见 [04 外部任务表](dev/04_工作台账与任务分解.md)）：

| 外部参考阶段 | 外部任务 | Cloud VNA 依赖里程碑 | 协同验收边界 |
|---|---|---|---|
| `GW-Ph0` 基线冻结与差异审计 | `XGW-001` | `M0`/`M2` | 锁定 Gateway `v1.0.0`（提交 `ea0a6ac8a47b3270d0c4f4e7620ef21419dfd069`）审计 Core 接口、Delivery 状态机与 Spool GC 点；不改动普通 DICOM 路径 |
| `GW-Ph1` Connector 抽象与配置 | `XGW-002` | `M0`/`M2` | `CloudVnaDestination` 默认 Disabled；普通目标配置零变更 |
| `GW-Ph2` Enrollment 与 mTLS | `XGW-003`、`XGW-004` | `M2` | 本地私钥/CSR、Token 保护、轮换/吊销/诊断脱敏；与 Cloud VNA `M2` mTLS 联调 |
| `GW-Ph3` Upload Worker | `XGW-005`、`XGW-006`、`XGW-007` | `M3` | 规范 Part 10 字节 + RFC 9530 `Digest`、Session/Batch API、503 保留 Spool、Spool GC 与 SC 状态联锁 |
| `GW-Ph4` Storage Commitment SCU | `XGW-008`、`XGW-009`、`XGW-010` | `M4` | Role Selection、N-ACTION、`TransactionUID` 生命周期、反向关联 DICOM TLS/证书指纹/AE 校验、EventType 1/2 逐实例映射；HTTP 查询不驱动 `Committed` |
| `GW-Ph5` 关闭/发布 | `XGW-011`、`XGW-012` | `M5`/`M9` | 多批次 `close` 参数对齐、Manifest 状态展示、多目标故障隔离、升级备份回滚与普通目标回归 |

### 13.2 Gateway V11 号段与既有延期项的已核验事实

- 经对远端 `momostarsky/ImagingFlowGateway` 的 `v1.0.0`（tag 对象 `3b7c485...`，解引用提交 `ea0a6ac8a47b3270d0c4f4e7620ef21419dfd069`）与 `main`（提交 `e7eac040111ebb3933dc2cffd6e6c95e71c1922b`）的 `docs/v1.1-planning-baseline.md` 实测核对：**`V11-001`–`V11-010` 已全部被 Gateway 既有现场/长稳/断电/压缩语法/Windows/systemd/证书/反馈/xunit/可复现构建事项占用**，未有任何空号；`V11-001` 对应现场互操作（关联 `M7-OBS-001`），`V11-002` 对应 24h/72h 长稳（`M7-OBS-002`），`V11-003` 对应断电/PG 故障恢复（`M7-OBS-005`）等。
- 本地保留未修改的《ImagingFlowGateway_V1.1.0_Upgrade_Guide.md》§12.1 **正确写明**了 `V11-001`–`V11-010` 为既有事项并建议 Cloud VNA Connector 新工作“V11-011 起”。本仓不否定该建议，但为避免未来 Gateway 自身 V1.1 规划继续占用 `V11-011+` 造成跨仓歧义：
  1. 本仓跨仓依赖统一用 **`XGW-001`+** 跟踪，绝不把 `V11-*` 当作本仓主键。
  2. Gateway 仓内的正式任务 ID 建议使用带专属标识的号段 **`V11-CVNA-001`**–**`V11-CVNA-012`**（与 `XGW-001`–`012` 一一对应），或由 Gateway 维护者在其 `api-changelog`/规划基线中正式登记确认号段；**未经 Gateway 维护者书面确认，不声称任何 Gateway 侧 ID 已被预留或已立项**。
- Gateway V1.0.0 已冻结契约（`/api/v1` 端点、错误码、101 项配置键、45 项审计动作、9 项迁移链、`manifest.csv` 10 列与 `deidentification-report.json` 字段）不可被 Cloud VNA Connector 静默破坏；新增配置/审计动作/表必须走 Gateway 自身 `api-changelog.md`、契约快照与只向前迁移流程，回滚按恢复升级前数据库/配置备份执行。
- Gateway 既有 5 项 P2 延期 `M7-OBS-001`~`005`（现场互操作、24h/72h 长稳、Windows 原生、JPEG 压缩语法端到端、真实断电/PG kill 组合）与单节点单 Worker、应用层审计非 WORM、合成数据验证等边界是 Gateway 自身限制。Cloud VNA `M9` 医院试点若依赖这些场景（例如试点医院用 JPEG Lossless 或要求 72h 长稳），必须在 `E9` 前由 Gateway 侧完成对应项或形成书面的现场范围限制说明，不得把 Gateway 未验证项包装成 Cloud VNA 已验证能力。

### 13.3 Upgrade Guide 与本基线的待对齐差异（外部仓处理）

以下差异已在 [README](README.md) 与 [07](dev/07_风险登记与ADR关闭计划.md) 登记，需由 Gateway 维护者在未来修订 Upgrade Guide / Connector 设计时确认（**本仓本次不修改 `ImagingFlowGateway_V1.1.0_Upgrade_Guide.md`**）：

1. **接口路径与资源层级**：Guide §6 将具体上传协议留给 Cloud VNA API 契约；本基线固定为 `transfer-sessions` → `{sessionId}/batches` → `{batchId}/instances/{sopInstanceUid}`，且 close 支持多批次数组与 `closeAllBatches`（Guide §8 事件示例只有单 `BatchId`）。Gateway 实现须以 `contracts/openapi/v1/` 冻结版本为准。
2. **HTTPS mTLS 与 DIMSE TLS 身份独立**：Guide §5/§6 的 mTLS 指 HTTPS 机器通道；N-ACTION 与 N-EVENT-REPORT 走独立 DICOM TLS（PS3.15），证书可同 CA 但连接、端口、AE 绑定和指纹校验规则独立，Guide 未展开 DICOM TLS 证书指纹 + Calling AE 校验细节，需补充进 Connector 实现约束。
3. **Role Selection 与反向 Association 参数**：Guide §7.4 提到 Role Selection PoC，但未写明 SCU 在正向关联如何请求 SCP 角色，以及反向关联作为新 Requestor 时 Role Selection `SCU-role=0, SCP-role=1`、Calling AE=CloudVNA 注册 AE、Called AE=Gateway 回调 AE、AC `SCP-role=1` 才发送的规则。本基线已固定，需同步至 Guide/SCU DCS。
4. **HTTPS 状态拉取与“非标准回执替代”边界**：Guide §7.3 允许经单独架构决策采用自定义应用层回执替代并明确标记；本基线 V1.0 **不采用非标准回执替代 SC**，`GET commitment-intents/...` 严格限运维镜像。Guide 后续修订应写明 Cloud VNA 官方 Connector 不实现“HTTP 拉取置 Committed”分支。
5. **ManifestFinalized 条件与 `Acknowledged` 类歧义**：Guide §8 第 5 步写“TransferClosed 且相关实例 Commitment 结果已收敛后，才允许 ManifestFinalized”，未排除“全部失败也算收敛”与“仅索引未检查”的误读。本基线要求 `isComplete=true` + 期望非空 + 100% `Available + Indexed + SC 成功`，其余异常终结为 `ClosedWithExceptions`。
6. **整包发布门禁与站点 `G-SC-SITE` 的解耦**：Guide §12 Phase 4/5 与 §14 把“Storage Commitment 回调网络 PoC 通过”列为 Gateway V1.1.0 整包发布准入，可能与“Connector 可选、未配置客户不受影响”产生张力。本基线建议：Gateway 代码发布门禁保留普通目标零回归与（若包含 SC 代码）实验室互操作通过；**真实医院现场网络 PoC/回调生产可用性**放在站点启用门禁 `G-SC-SITE` 与 Connector 启用配置中控制，未验证站点强制 `SC Disabled`。该调整需 Gateway 维护者裁决并修订 Guide §14 表述。
7. **共享 Spool 容量保护与通用 Delivery Job `Delivered` 的清理联锁**：Guide §4.3 同时保留通用 Delivery Job（`Delivered`）与 Cloud VNA 上传/SC 独立状态，§11 建议 `CloudVnaUploadJob`。必须明确通用 Spool 清理器在“Cloud VNA 目标已入队但尚未 SC 成功”时**不得仅因通用 Job 或其他目标 `Delivered`** 删除唯一 Spool 文件；Spool 删除判据应为“所有已启用且要求保留的目标均达其清理条件（Cloud VNA 目标为 SC 成功 + 宽限期/保留策略）”，并纳入 `XGW-007` 验收。
8. **任务 ID 号段表述**：Guide §12.1 建议 `V11-011` 起；本基线建议 `V11-CVNA-xxx` 或经维护者登记的确定号段，本仓侧统一 `XGW-001+`，避免跨仓口头引用冲突。

---

## 14. 风险、依赖与门禁退出规则汇总

- 全部技术、安全、网络、跨仓与运营风险登记在 [07 风险登记与 ADR 关闭计划](dev/07_风险登记与ADR关闭计划.md)，使用 `R-001` 起编号；每个里程碑 `E(n)` 评审必须检查其关联风险是否已有缓解措施落地或处于受控状态，未受控的高风险（影响多租户隔离、数据不丢、SC 真实性）直接阻断准入。
- 每个里程碑的**产物细目、验证命令/套件 ID、量化阈值、证据目录 `docs/verification/artifacts/<milestone>/`（如 `m0`、`m1`，与 SC §11.1 一致）、Evidence Manifest 字段、不可豁免红线**以 [03 里程碑产物验证与输出文档规范](dev/03_里程碑产物验证与输出文档规范.md) 为权威细表；本路线图与其保持一致，若需变更必须同步修改两份文件并走 `CR-Gate`。
- **不可豁免红线（任何角色不得以豁免单放行）**：跨租户隔离失效或 RLS 被关闭绕过；虚假 `UploadReceipt`/虚假 SC `Committed`/虚假 `ManifestFinalized`；私钥离院或服务端明文存密钥；未审批/未过 Burned-in 复核导出疑似含 PHI 数据；已处于法律保全对象被物理删除；测试或文档伪造完成证据。
- **进度口径**：台账中任务 `Done` 只代表任务自身验收完成，不等于里程碑准出；里程碑进度区分“任务执行进度（加权）”与“门禁确认进度（仅 `Pass` 记 100%，其余按规则展示未完成）”，详见 [05 进度跟踪与变更控制](dev/05_进度跟踪与变更控制.md)。


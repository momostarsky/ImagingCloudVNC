# ImagingFlow Gateway V1.1.0 升级开发指南

- **产品：** ImagingFlow Gateway
- **目标版本：** V1.1.0
- **升级基线：** V1.0.0
- **指南状态：** Implementation Guide / Development Baseline
- **日期：** 2026-12-28
- **代码仓库：** https://github.com/momostarsky/ImagingFlowGateway
- **本地地址** /home/dhz/proj/ImagingFlowGateway
- **配套系统：** ImagingFlow Cloud VNA（可选目标，不是 Gateway 运行依赖）

---

## 1. 本次升级的核心结论

**ImagingFlow Gateway 是一个独立、通用的 DICOM Edge Gateway 产品。** 它必须在完全没有 Cloud VNA 的环境中独立安装、运行和交付。V1.1.0 不是将 Gateway 改造成 Cloud VNA 专用 Agent，而是在现有 V1.0.0 产品基础上增加一个可选的 Cloud VNA Connector。

### 1.1 唯一正确的条件规则

> **只有当用户配置并启用“推送到 ImagingFlow Cloud VNA”的目标时，才启用 Cloud VNA 专属的 mTLS、Storage Commitment 和 Study Manifest 协议流程。**

| 功能 | 普通 DICOM 目标（PACS / AI / 其他 VNA） | Cloud VNA 目标 |
|---|---|---|
| C-ECHO / C-STORE SCP 接收 | 使用现有能力 | 使用现有能力 |
| 本地 Spool、容量保护、持久化队列 | 使用现有能力 | 使用现有能力 |
| 路由、多目标、重试、审计 | 使用现有能力 | 使用现有能力 |
| DICOM C-STORE SCU | 使用现有能力 | 依据 Cloud VNA 接口设计；若使用 HTTPS 上传，不要误称为 C-STORE |
| Cloud VNA HTTPS 上传 API | 不启用 | 启用 |
| Cloud VNA mTLS 机器身份 | 不需要 | 必须 |
| DICOM Storage Commitment SCU | 不需要 | 必须 |
| Cloud VNA Storage Commitment SCP | 不涉及 | 云端实现 |
| StudyTransferClosed | 不需要 | 必须（Cloud VNA 完整性协议） |
| Cloud VNA Manifest Finalization | 不涉及 | 云端实现 |

普通目标若有自己的 TLS、证书或认证要求，仍可按该目标单独配置；这不等于 Cloud VNA mTLS，也不应共享 Cloud VNA 身份模型。

### 1.2 明确禁止的设计

- 不得要求所有 Gateway 实例都注册 Cloud VNA、配置 TenantId、GatewayId 或 Cloud VNA 客户端证书。
- 不得把 Storage Commitment 加入普通 DICOM 节点投递的默认状态机或成功条件。
- 不得让 Cloud VNA API、证书服务、网络可达性成为 Gateway 启动、C-STORE 接收或普通投递的依赖。
- 不得把普通 DICOM Node 强制改造成 Cloud VNA Destination 类型。
- 不得让一个 Cloud VNA 目标的故障阻塞同一对象的其他目标投递。
- 不得破坏 V1.0.0 冻结的 `/api/v1`、现有配置键、错误码、审计动作、数据库迁移链和导出契约。

---

## 2. V1.0.0 已有能力：必须复用，不重写

GitHub 仓库 README 将 V1.0.0 标记为 M0–M8 完成并完成本地发布归档。当前技术基线为 .NET 10、ASP.NET Core Minimal API、Worker Service、PostgreSQL 16 / EF Core 10、fo-dicom 5.2.6，以及模块化单体架构。API Host 和 Worker Host 分离，核心领域模块通过 Core 中的接口与 DTO 协作。

V1.1.0 应在实际代码中复用现有能力，尤其是：

1. `Dicom`：C-ECHO / C-STORE SCP/SCU、Association 与传输语法处理。
2. `Ingestion`：接收校验、实例登记、持久化前后状态。
3. `Storage`：Spool、原子写入、容量保护、存储生命周期。
4. `Routing`：路由规则、优先级、目标选择。
5. `Nodes`：现有 DICOM 节点注册与配置。
6. `Delivery`：持久化投递任务、Worker、重试、失败分类和 Dead Letter。
7. `Persistence`：EF Core、Repository、状态持久化和迁移。
8. `Security`：现有管理 API HTTPS / TLS、认证授权和密钥保护能力。
9. `Observability`、`Diagnostics`、`Jobs`：日志、指标、审计、后台任务和诊断。
10. `Licensing`：沿用既有授权边界，不允许 License 失效关闭数据安全核心能力。

README 中的模块依赖约束是：领域模块只引用 Core；跨模块协作通过 Core 中定义的接口和 DTO；ApiHost / WorkerHost 负责组合与依赖注入。新增 Cloud VNA 能力必须遵守这一规则，不允许 CloudVNA 模块反向污染 Core 或普通 DICOM 发送模块。

### 2.1 升级前代码审计（必须先做）

在开始编码前，从当前 `main` 分支和正式 `v1.0.0` tag 分别检查：

- 当前 Git SHA、版本 tag、工作区状态和未提交修改。
- `Core` 的接口/DTO、模块注册入口、Host DI 组合方式。
- `Nodes`、`Routing`、`Delivery` 中 Node / Route / DeliveryJob 的实际实体和状态机。
- `Storage`、`Ingestion` 的对象 ID、SOP Instance UID、SHA-256、Spool 路径和恢复语义。
- `Security` 的证书加载、TLS 配置、Secret 处理方式。
- EF Core 当前迁移链与 V1.0.0 schema。
- API / 配置 / 错误码 / 审计动作的契约快照。
- 现有测试夹具、Testcontainers、DCMTK 互操作测试和架构依赖测试。

不要根据本指南猜测类名或文件路径；先定位真实代码，再按既有命名和抽象风格实现。

---

## 3. V1.1.0 目标架构

### 3.1 逻辑结构

```text
                 ImagingFlow Gateway (standalone product)
+----------------------------------------------------------------+
| Gateway Core                                                   |
|                                                                |
| C-STORE SCP -> Validation -> Durable Spool -> Registry         |
|                                      |                         |
|                               Routing Engine                   |
|                                      |                         |
|                    +-----------------+----------------+        |
|                    |                                  |        |
|             DICOM Node Connector              Cloud VNA Connector|
|                    |                                  |        |
|             C-STORE SCU                       HTTPS + mTLS      |
|                    |                                  |        |
|             PACS / AI / VNA                 Cloud VNA Ingress    |
|                                                       |        |
|                                             Storage Commitment |
|                                             SCU (DIMSE-N)       |
+----------------------------------------------------------------+
```

Gateway Core 是产品基础。DICOM Node Connector 复用 V1.0.0 现有投递实现。Cloud VNA Connector 是可选扩展，只有存在启用状态的 Cloud VNA Destination 时才注册/执行对应任务。

### 3.2 模块建议

沿用现有模块化单体，不拆微服务。建议新增独立领域模块，例如 `CloudVna` 或 `CloudVnaConnector`（具体名称以仓库命名规则为准），职责包括：

- Cloud VNA Destination Profile / Settings。
- Enrollment 与 Gateway 证书身份生命周期（仅 Cloud VNA 模式）。
- Cloud VNA HTTPS API Client（mTLS）。
- Cloud VNA Upload Worker / Retry Policy。
- Cloud VNA Transfer Session / Batch Mapping。
- Storage Commitment SCU、事务持久化和 N-EVENT-REPORT 接收。
- StudyTransferClosed Publisher。
- Cloud VNA 专属健康状态、指标和审计动作。

模块依赖约束：

- Cloud VNA Connector 只依赖 Core 定义的抽象接口和 DTO，以及必要的基础设施实现。
- `Routing` / `Delivery` 不直接引用 Cloud VNA SDK、证书解析代码或 Cloud VNA API DTO。
- Core 不出现 `TenantId`、`CloudVnaCertificate`、`StorageCommitmentTransaction` 等云端专属强制字段。
- Cloud VNA 专属 DI 注册由配置决定；未启用时不启动 Cloud VNA Worker，不访问 Cloud VNA 网络。

---

## 4. 目标配置与兼容策略

### 4.1 目标类型

建议在现有目标模型上增加可扩展的目标类型识别，不要把现有 DICOM Node 的必填属性改成 Cloud VNA 属性：

- `DicomNodeDestination`：沿用当前 DICOM AE Title、Host、Port、TLS、Calling/Called AE、传输语法等配置。
- `CloudVnaDestination`：Cloud VNA Base URL、Gateway Enrollment/Identity、证书引用、上传策略、Storage Commitment 参数和回调网络配置。

可通过统一 `IDestinationConnector` / `IDeliveryHandler`（名称以现有接口为准）选择目标适配器。若现有架构已有 Connector / Delivery Handler 抽象，应复用，不要重复创造一套。

### 4.2 配置原则

- V1.0.0 现有配置键、默认值和行为保持不变。
- Cloud VNA 配置采用新增、可选的独立配置节或数据库 Profile。
- 未配置 Cloud VNA 时，Cloud VNA 功能状态为 `Disabled/NotConfigured`，不应导致启动失败。
- 配置了 Cloud VNA 但证书无效时，只将该 Cloud VNA Destination 标记为不可投递并告警；普通 DICOM Destination 不受影响。
- 私钥不得写入数据库明文、日志、诊断包或导出配置；优先使用系统 Secret Store / 文件权限保护的证书存储，数据库只存引用与非敏感元数据。
- 管理 UI 不得把 Cloud VNA 证书字段加入普通 DICOM Node 创建表单。

### 4.3 目标状态隔离

通用投递状态与 Cloud VNA 协议状态必须分离：

- 通用目标投递：沿用现有 Delivery Job 状态机（如 Pending / InProgress / Delivered / Failed / DeadLetter，以代码实际定义为准）。
- Cloud VNA 上传：独立记录 Upload Pending / Uploading / Uploaded / Upload Failed 等状态。
- Storage Commitment：独立记录 N-ACTION 请求、N-EVENT-REPORT 结果、逐实例 Success / Failed / Unknown。
- Study Finalization：独立记录 TransferOpen / TransferClosed / ManifestFinalized。

禁止把 `C-STORE Response Success`、HTTP 上传成功、N-ACTION 接受和 Storage Commitment 最终成功视为同一状态。

---

## 5. Cloud VNA 身份与 mTLS

### 5.1 适用范围

mTLS 只用于 Gateway → Cloud VNA 的机器身份认证和 Cloud VNA API/上传通道。它不是 Gateway 的全局身份，不是普通 DICOM 节点的默认安全要求，也不是医院用户登录方式。

### 5.2 Enrollment 生命周期

建议流程：

1. 管理员在 Cloud VNA 创建 Tenant 和 Gateway 注册记录。
2. Cloud VNA 生成一次性注册码或短期 Enrollment Token。
3. Gateway 管理员在本地 Cloud VNA Connector 配置中提交注册码及 Cloud VNA URL。
4. Gateway 在本地生成私钥和 CSR；私钥不离开 Gateway。
5. Gateway 通过受保护的 Enrollment 通道提交 CSR。
6. Cloud VNA 校验一次性凭据，签发或注册机器证书，并绑定 `Certificate → GatewayId → TenantId`。
7. 后续 API 请求由 mTLS 证书认证；服务端从证书映射租户，不信任请求体 TenantId。
8. 支持证书轮换、撤销、过期和泄露响应。

### 5.3 证书要求

- 每个 Gateway 使用独立证书和私钥；不得多个 Gateway 共用私钥。
- 证书生命周期、到期告警、轮换和撤销需要审计。
- 证书错误仅影响 Cloud VNA Connector，不得阻止 Gateway Core 启动。
- TLS 证书验证不得在生产默认关闭；测试绕过只能在明确标记的测试配置中使用。

---

## 6. Cloud VNA 数据上传

上传协议由 Cloud VNA API 契约决定。推荐通过 HTTPS/mTLS 上传 DICOM 对象或由 Gateway 推送对象流；不要求将医院 PACS 直接暴露到公网。

### 6.1 上传幂等键

至少使用以下信息建立稳定幂等标识：

- GatewayId（由证书身份确定）
- Cloud VNA TenantId（由服务端身份映射确定）
- StudyInstanceUID / SeriesInstanceUID / SOPInstanceUID
- 对象 SHA-256
- Gateway 本地 Instance / TransferBatch 标识

Cloud VNA 服务端必须执行租户归属校验和对象完整性校验。不要把对象存储 ETag 普遍视为 MD5；SHA-256 应独立计算和比对。

### 6.2 成功语义

- Gateway 本地 Spool 写入成功，只表示本地接收持久化完成。
- HTTPS 上传返回成功，只表示云端上传接口接受/完成了其定义的上传操作。
- Cloud VNA 对象完成 BYOS 持久化与核验后，才具备进入 Storage Commitment 验证的条件。
- N-ACTION 成功响应只表示请求被接受，不表示 Storage Commitment 已完成。
- 只有处理最终 N-EVENT-REPORT 后，Gateway 才能将实例记录为 Cloud VNA Storage Committed。

---

## 7. Storage Commitment SCU：仅 Cloud VNA 目标启用

### 7.1 标准

使用 DICOM Storage Commitment Push Model：

- SOP Class UID：`1.2.840.10008.1.20.1`
- N-ACTION 发起 Storage Commitment 请求。
- N-EVENT-REPORT 返回最终结果。

普通 DICOM 节点转发不调用此模块。不要假定目标 PACS 支持 Storage Commitment；也不要为普通节点创建无效的 N-ACTION 事务。

### 7.2 Gateway 侧处理

1. Cloud VNA 上传任务完成后，将本次请求的 SOP Class UID / SOP Instance UID 清单持久化。
2. 为该 Cloud VNA Transfer Session 生成唯一 Transaction UID。
3. 通过 DIMSE-N N-ACTION 向 Cloud VNA Storage Commitment SCP 发起请求。
4. 持久化 N-ACTION 请求结果；请求被接受后保持 Pending，不可标记 Commitment 成功。
5. 接收 N-EVENT-REPORT，验证 Transaction UID、实例清单和事件来源。
6. 幂等更新逐实例成功/失败状态；未知或不匹配事务进入隔离/告警。
7. 网络中断时从持久化事务恢复，不重复生成新事务掩盖旧状态。

### 7.3 回调可达性是发布门槛

N-EVENT-REPORT 是 DIMSE-N，不是 HTTP Webhook。标准模型可能要求 Cloud VNA 主动建立到 Gateway Storage Commitment SCP 的 Association。Gateway 主动建立的 HTTPS/mTLS 上传连接本身不等于 Cloud VNA 可以反向建立 DIMSE Association。

必须通过 PoC 确认以下方案之一可行：

- Gateway 回调 DICOM SCP 在受控网络中可被 Cloud VNA 到达（VPN / 专线 / 防火墙规则 / NAT 映射）。
- 使用经验证的持久反向隧道或专用网络代理承载 DICOM 回调。
- 若决定采用非标准应用层回执替代，必须明确标记为产品自定义协议，不得称为标准 DICOM Storage Commitment；且需单独进行架构决策与互操作评估。

不能在网络回调方案未验证前宣称 Storage Commitment 已端到端完成。

### 7.4 fo-dicom 技术 PoC

独立验证当前锁定 fo-dicom 版本对以下能力的支持，不以普通 C-STORE 测试代替：

- Storage Commitment SOP Class 与 SOP Class Role Selection 协商。
- N-ACTION-RQ / N-ACTION-RSP。
- N-EVENT-REPORT-RQ / N-EVENT-REPORT-RSP。
- 不同 Association 上的异步 N-EVENT-REPORT。
- 并发事务、重试、重复事件、未知 Transaction UID。
- 超时、连接断开、Gateway 重启后的恢复。

---

## 8. StudyTransferClosed 与 Manifest

Storage Commitment 只确认请求清单中列出的 SOP Instance，不证明整个 Study 已完整发送。

只有 Cloud VNA 目标启用此流程：

1. Gateway 路由/传输工作单元确认该 Study 的本次 Cloud VNA 推送任务结束。
2. Gateway 发布应用层 `StudyTransferClosed`，携带 Tenant/Gateway 身份（服务端可信映射）、StudyInstanceUID、TransferSessionId、BatchId、结束时间、发送实例数和关联事务。
3. Cloud VNA 等待所有相关 Storage Commitment 事务达到最终状态。
4. Cloud VNA 生成新的 ManifestRevision，并通过数据库乐观锁或 Study 级串行化更新当前指针。
5. 只有 TransferClosed 且相关实例 Commitment 结果已收敛后，才允许 ManifestFinalized。

Gateway 对普通 DICOM 目标无需发布该事件，也无需维护 Cloud VNA Manifest 状态。

---

## 9. 多目标投递和故障隔离

一个接收对象可以按规则发送到多个目标。每个目标拥有独立任务和结果：

- `Destination A: DICOM PACS` 正常发送，不依赖 Cloud VNA。
- `Destination B: DICOM AI` 正常发送，不依赖 Cloud VNA。
- `Destination C: Cloud VNA` 走 mTLS、上传、Storage Commitment 和 Study Finalization。

任何目标失败不得覆盖其他目标状态。Cloud VNA 证书过期、云端维护、BYOS 不可用或 Commitment 回调中断，只影响 Cloud VNA 对应的投递任务。接收端 C-STORE 成功语义仍以本地持久化完成为准，不得因 Cloud VNA 临时不可用而虚假拒绝已经可安全落盘的对象；除非客户明确配置了接收准入策略并理解其影响。

---

## 10. 管理 API / UI / 诊断

新增 Cloud VNA Destination 管理能力时：

- 单独的 Cloud VNA 配置向导：URL、Enrollment、证书状态、目标 Tenant 展示（Tenant 信息以云端映射为准）。
- Cloud VNA Connector 启用/停用；停用后停止新任务，不删除未完成事务。
- 显示证书有效期、最近成功连接、上传队列、Commitment Pending/Failed 数量。
- 显示 Cloud VNA 目标状态，不把 Cloud VNA 运行状况并入普通 DICOM 节点健康状态。
- 诊断包可包含证书指纹、有效期和错误码，不包含私钥、注册码、访问令牌或证书敏感材料。
- 新 API 和配置键写入 `api-changelog.md`，更新 OpenAPI / 配置契约快照；不得静默改变 V1.0.0 契约。

---

## 11. 数据库与迁移策略

新增表/字段必须服务于 Cloud VNA Connector，且在未配置 Cloud VNA 时可为空、无副作用。建议逻辑实体（名称以现有模型规范为准）：

- `CloudVnaDestinationProfile`
- `CloudVnaGatewayIdentity`（非私钥材料）
- `CloudVnaUploadJob` / `CloudVnaTransferSession`
- `CloudVnaCommitmentTransaction`
- `CloudVnaCommitmentInstance`
- `CloudVnaCommitmentEventReport`
- `CloudVnaStudyTransferClosure`

要求：

1. 不改变现有 Delivery Job 的语义。
2. 所有云端协议记录通过现有对象/投递标识关联。
3. 迁移只向前；失败回滚以恢复升级前数据库和配置备份为准。
4. 不把私钥或可复用 Enrollment Token 存入数据库。
5. 迁移后 V1.0.0 数据仍能正常读取、普通 DICOM 任务仍能继续投递。

---

## 12. 分阶段开发任务

### Phase 0 — V1.0.0 基线冻结与差异审计

**任务**
- 固定 V1.0.0 tag / Git SHA。
- 复核契约快照、数据库迁移、现有目标模型和 Delivery 状态机。
- 列出 Core 接口、模块注册、Worker 启动和配置绑定入口。
- 形成 `v1.1.0-architecture-diff.md`，明确新增项和不改动项。

**验收**
- 不修改现有普通 DICOM 流程即可构建、测试。
- 所有新增接口有依赖方向图和状态机设计。

### Phase 1 — Destination Connector 抽象与配置

**任务**
- 复用或补齐现有目标类型/投递处理器抽象。
- 新增 Cloud VNA Destination Profile，保持普通 DICOM Node 配置兼容。
- Cloud VNA Connector 默认 Disabled。
- 多目标独立任务、独立重试和故障隔离。

**验收**
- 无 Cloud VNA 配置时启动日志不出现 Cloud VNA 网络请求。
- 现有 DICOM 节点配置无需修改。
- 普通 DICOM 多目标回归测试通过。

### Phase 2 — Cloud VNA Enrollment 与 mTLS

**任务**
- 一次性 Enrollment Token / CSR / 证书签发流程。
- 本地私钥安全存储与证书引用。
- mTLS HttpClient / 连接池 / 超时 / 证书轮换 / 撤销处理。
- Cloud VNA 身份错误只隔离 Cloud VNA Destination。

**验收**
- 有效证书成功；无效、过期、撤销证书失败关闭。
- 证书不进入日志、诊断包或配置导出。
- 普通 DICOM 目标不需要证书也能正常工作。

### Phase 3 — Cloud VNA Upload Worker

**任务**
- 按 Cloud VNA API 契约上传对象流。
- 计算/传递 SHA-256，处理幂等键。
- 上传状态持久化、重试、断点/重复请求处理。
- 不将 HTTP 200/202 直接标记为 Storage Commitment 成功。

**验收**
- 重复上传不会产生不受控重复对象。
- 云端对象字节数和 SHA-256 可核验。
- 断网后 Cloud VNA 任务恢复，其他目标不受影响。

### Phase 4 — Storage Commitment SCU

**任务**
- Storage Commitment Push Model DIMSE-N PoC。
- N-ACTION、Transaction UID、逐实例清单持久化。
- N-EVENT-REPORT 接收、验证、幂等和恢复。
- 回调网络方案与安全设计。

**验收**
- N-ACTION accepted 不等于 committed。
- 收到 N-EVENT-REPORT 后逐实例状态正确。
- 进程重启、重复回调、回调延迟、未知事务均可处理。
- 回调网络可达性真实验证通过；否则不得将功能标为生产就绪。

### Phase 5 — StudyTransferClosed 与发布

**任务**
- Cloud VNA Transfer Session 关闭事件。
- 云端 Manifest Finalization 契约联调。
- Dashboard、指标、审计、运维文档。
- 发布包、SBOM、迁移、回滚、兼容性和长稳验证。

**验收**
- ManifestFinalized 仅在 TransferClosed 且 Commitment 结果收敛后发生。
- 普通 DICOM 目标不生成云端事件。
- V1.0.0 → V1.1.0 升级和恢复演练通过。

---

## 12.1 与仓库现有 V1.1 规划基线的关系（保留，不覆盖）

仓库当前 `docs/v1.1-planning-baseline.md` 已列出 V11-001 至 V11-010 的现场互操作、24h/72h 长稳、断电/数据库故障恢复、压缩 Transfer Syntax、Windows 原生部署（按客户需要）、systemd 安装升级回滚、证书热轮换评估、试用反馈、xUnit 迁移评估和可复现构建等事项。本指南增加 Cloud VNA Connector 的产品边界和实现工作，**不自动删除或取代这些既有 V1.1 工作项**。

建议发布计划采用以下合并规则：

- V11-001、V11-002、V11-003、V11-006 作为现场准入/生产化门槛继续跟踪。
- V11-004、V11-005 按真实客户设备、传输语法和部署环境决定是否进入本次发布候选；未执行项必须记录限制。
- V11-007、V11-008、V11-009、V11-010 按原规划优先级继续评估，不得因新增 Cloud VNA 功能而静默丢弃。
- 本指南 Phase 1–5 新增的 Cloud VNA Connector 工作项应登记为独立的新任务 ID（建议 V11-011 起），并与原 V11-001–010 分开验收。

因此，V1.1.0 的最终范围是“原有 V1.1 质量/现场工作 + 可选 Cloud VNA Connector”，但 Cloud VNA Connector 不应成为所有 Gateway 客户必须启用的功能。

## 13. 测试与回归矩阵

| 场景 | 预期结果 |
|---|---|
| 全新安装，不配置 Cloud VNA | Gateway 完整独立运行 |
| V1.0.0 升级，不配置 Cloud VNA | 现有 DICOM 接收/转发行为不变 |
| 普通 PACS DICOM C-STORE 转发 | 不发起 mTLS / Storage Commitment |
| 普通 AI 节点暂时不可用 | 走现有 Delivery Retry，不等待 Cloud VNA |
| 配置 Cloud VNA，证书有效 | 仅 Cloud VNA 目标启用 mTLS 上传 |
| Cloud VNA 证书过期 | Cloud VNA 目标失败/告警；普通目标继续 |
| Cloud VNA 上传成功，N-ACTION accepted | Commitment 仍为 Pending |
| N-EVENT-REPORT 成功 | 对应实例标记 committed |
| N-EVENT-REPORT 失败 | 失败实例明确记录，可重试/人工处理 |
| Gateway 重启 | Cloud VNA 上传与 Commitment 状态恢复 |
| 一个对象有普通 DICOM + Cloud VNA 两个目标 | 两个目标状态完全独立 |
| Cloud VNA Connector Disabled | 不启动其 Worker，不建立云端连接 |
| 证书轮换 | 无私钥泄漏，轮换过程有审计 |
| 回调不可达 | 明确阻断生产准入，不伪造成功 |

必须继续执行 V1.0.0 已有门禁：Release 构建 0 警告/错误、单元/集成测试、Testcontainers + DCMTK、格式检查、架构依赖测试、契约快照、安全/许可证扫描、SBOM 和发布包可复现性。

---

## 14. V1.1.0 发布准入与回滚

### 发布准入

- P0/P1 缺陷为 0。
- 普通 DICOM 功能回归全通过。
- 无 Cloud VNA 配置时独立运行验证通过。
- Cloud VNA mTLS / Upload / Storage Commitment / TransferClosed 端到端测试通过。
- Storage Commitment 回调网络 PoC 通过。
- 迁移、备份、升级、回滚、恢复演练通过。
- API、配置、错误码、审计、数据库迁移与导出契约已更新并有变更说明。

### 升级步骤

1. 记录当前版本、Git SHA、镜像 digest / 原生包校验和。
2. 停止写入并等待/记录当前投递任务状态。
3. 执行数据库、配置、Spool 和必要证书材料备份。
4. 部署 V1.1.0 发布包并执行向前迁移。
5. 启动 API Host / Worker Host，检查 `/health/ready`。
6. 首先验证普通 DICOM C-ECHO / C-STORE / 路由转发。
7. 若客户购买/启用 Cloud VNA Connector，再执行 Enrollment、mTLS、上传和 Storage Commitment 验证。
8. 观察队列、错误、磁盘容量和目标状态后恢复生产流量。

### 回滚

- 停止 V1.1.0 服务。
- 若数据库迁移已执行，不要直接用 V1.0.0 二进制连接新 schema；按 V1.0.0 迁移指南恢复升级前数据库备份与配置。
- 切回 V1.0.0 发布包。
- 保留升级期间新增的原始 Spool 文件，按恢复策略重新扫描/投递；不得因回滚删除唯一影像副本。
- Cloud VNA 未完成事务应在云端和 Gateway 两端核对，避免回滚后重复或遗漏。

---

## 15. Definition of Done

V1.1.0 只有同时满足以下条件才算完成：

1. ImagingFlow Gateway 仍是独立产品，不依赖 Cloud VNA。
2. 普通 DICOM 转发不需要 Cloud VNA mTLS、Storage Commitment 或 Manifest。
3. Cloud VNA 专属能力仅在 Cloud VNA Destination 启用时运行。
4. 普通目标与 Cloud VNA 目标多目标并行且状态隔离。
5. Cloud VNA mTLS、上传、Storage Commitment、StudyTransferClosed 和 Manifest 联调真实通过。
6. V1.0.0 已冻结契约向后兼容，所有新增契约有变更记录。
7. 升级、备份、回滚和现场互操作验证有可审计证据。

**产品原则最终表述：ImagingFlow Gateway is standalone by default; Cloud VNA integration is optional. mTLS and DICOM Storage Commitment are required only for the Gateway-to-Cloud-VNA delivery path.**

---

## 16. 依据与仓库入口

- GitHub 仓库：[ImagingFlowGateway](https://github.com/momostarsky/ImagingFlowGateway)
- README：V1.0.0 发布状态、技术栈、模块清单、构建和测试入口。
- `docs/v1.1-planning-baseline.md`：V1.0.0 契约冻结、延期项与 V1.1 规划基线。
- `docs/release-notes-1.0.md`：V1.0.0 已交付能力和发布产物。
- `docs/migration-guide.md`：现有备份、配置迁移、EF Core 迁移和回滚边界。
- `docs/ImagingFlowGatway技术方案.md`：产品边界、模块划分、持久化、路由、TLS 与运维设计。

本指南是 V1.1.0 的目标架构和升级开发约束，不声称仓库当前已经实现这些 Cloud VNA 功能。实现状态必须以代码、测试和发布证据为准。

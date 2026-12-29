# ImagingFlow Cloud VNA — DICOM 入库实现方案（DICOM Ingestion Implementation Plan）

- **内部版本：** V1.2.1（文件名保留 V1.2.0；架构基线 `CVNA-ARCH-1.2.1`）
- **修订日期：** 2026-12-29
- **状态：** Implementation Design（设计基线，未编码）
- **上位文档：** [PRD V1.2.1](ImagingFlow_Cloud_VNA_Architecture_PRD_V1.2.0.md)（ADR-006~010、015~018）
- **相关文档：** [多租户专项](CloudVNA_MultiTenant_Implementation_Plan_V1.2.0.md)、[SC 专项](CloudVNA_Storage_Commitment_Design_V1.2.0.md)、[03 产物与验证规范](dev/03_里程碑产物验证与输出文档规范.md)

> 本文件废止 V1.2.0 正文中“Message Broker 依赖”以及末尾“V1.2.0 补充：双传输路径与职责分离”追加附录，将双路径边界与全部规则收敛进正文。V1.0 异步可靠投递**仅使用 PostgreSQL Outbox/Inbox**，不以 RabbitMQ/Kafka 等外部消息 Broker 作为必依赖。

---

## 1. 目标、边界与双路径职责分离

### 1.1 两条传输路径（不得混淆）

| 路径 | 方向与协议 | 身份与安全 | 状态与完整性语义 | 是否属于 Cloud VNA 入库主路径 |
|---|---|---|---|---|
| **路径 A：普通 DICOM 节点转发** | 设备/PACS → Gateway（C-STORE）→ 其他 DICOM 节点 PACS/AI/VNA（C-STORE SCU） | 按 Gateway 既有目标配置（普通 TLS 或无 TLS），**不需要 Cloud VNA mTLS、不调用 Cloud VNA API** | 沿用 Gateway 本地 Spool、Delivery Job 与目标重试；不生成 `StudyTransferClosed`，不做 Cloud VNA Storage Commitment 或 Manifest | 否（Gateway 独立产品核心能力） |
| **路径 B：Cloud VNA 云端归档** | Gateway 可选 `CloudVnaDestination` → Cloud VNA `IngestionHost`（HTTPS mTLS 流式上传）→ 医院 BYOS + 中心 PG 元数据；后续 SC 走 DIMSE（见 SC 专项） | Gateway 专属 mTLS 客户端证书（指纹精确匹配），服务端解析 `GatewayId → TenantId`；SC 另有 DICOM TLS 身份 | 正交状态（对象/索引/承诺分离）；会话关闭冻结期望集合；`ManifestFinalized` 严格要求 100% 成功 | **是（V1.0 Must）** |

路径 B 是路径 A 之外**并存**的可选目标：同一对象可同时投递给普通 PACS 与 Cloud VNA，二者任务、重试、错误与状态互不覆盖。Cloud VNA 暂时不可用或证书过期时，**只影响 Cloud VNA Destination 任务**，普通 DICOM 转发继续正常执行；Gateway 对 PACS 的 C-STORE 成功响应仍以 Gateway 本地持久化 Spool 成功为准（与 Gateway V1.0 行为一致），绝不因云端不可用而虚假确认云端已存。

### 1.2 Cloud VNA 侧 Host 与模块职责

- `IngestionHost`：承载全部 `/api/v1/gateway/*` 路由（含传输会话、批次、实例上传、关闭、状态查询、SC Intent 预登记/镜像查询、证书轮换与激活探测）。**`ApiHost` 不注册这些路由**（防止用户门户进程暴露机器上传攻击面，架构测试 `TC-SEC-001` 与路由扫描验证）。
- `Storage`：提供 `IObjectStorageProvider`（流式写/读/Head/Exists/Multipart/Abort/版本控制/服务端加密或信封加密支持），业务模块只面向抽象接口与 `StorageProfile` 路由接口编程。
- `Ingestion`：拥有 `TransferSession`、`TransferBatch`、`TransferBatchItem`、`IngestionInstance`、`IdempotencyRecord` 表与状态机；负责上传事务与关闭冻结。
- `DicomMetadata`：消费 PG Outbox 的 `InstanceObjectStored` 事件，读取对象（或读取上传阶段已安全提取并随事件/暂存记录传递的元数据投影——**权威元数据以 BYOS 中已验证 Part 10 对象解析为准**，防止传输阶段预读与最终字节不一致；优化方案：上传阶段流式解析头部标签写入 `IngestionInstance` 的暂存元数据 JSONB，索引 Worker 核对对象哈希一致后直接物化索引，若对账不一致则从 BYOS 重解析），维护 Study/Series/Instance/Device 索引。
- `StorageCommitment` 与 `Manifest`：通过 `Application` 契约接口读取 `Ingestion` 的会话状态与冻结期望集合，**不直接写 `ingestion` schema 的表**；`ingestion_instance.commitment_status` 投影由 SC 模块通过 `Ingestion.Application` 暴露的状态回写接口更新（保证单一写者或明确投影字段归属，基线规定：`IngestionInstance.commitment_status` 是只读投影，仅由 `Ingestion` 模块内部消费 SC 模块发布的 `CommitmentInstanceResultRecorded` 事件更新；业务权威 SC 结果存于 `sc` schema）。

---

## 2. Gateway 侧接收、Canonical Part 10 字节与 Spool 语义

> 本节规定 Gateway 的 `CloudVnaDestination` 连接器在跨仓联调时必须满足的行为（外部任务 `XGW-005`~`XGW-007`，见 [04](dev/04_工作台账与任务分解.md)）。Gateway 私有实现细节（内部类名）由 Gateway 仓决定，但下列对外可观察契约是硬约束。

### 2.1 C-STORE 落盘与规范 Part 10 字节

1. Gateway 通过 C-STORE SCP 接收对象，先写本地持久化 Spool 与 Registry，落盘成功后才向 PACS 返回 C-STORE 成功（与 V1.0 一致）。
2. 在 Spool 落盘时一次性生成**规范 DICOM PS3.10 文件字节**：
   - 128 字节前导（`0x00` 填充）+ `DICM` 前缀；
   - 正确的 File Meta Information 组（组号 `0002`）：`FileMetaInformationGroupLength (0002,0000)`、`MediaStorageSOPClassUID (0002,0002)`、`MediaStorageSOPInstanceUID (0002,0003)`、`TransferSyntaxUID (0002,0010)`、`ImplementationClassUID (0002,0012)`、`ImplementationVersionName (0002,0013)`（可选）等按 PS3.10 生成且 Group Length 准确；`(0002,0002)/(0002,0003)/(0002,0010)` 必须与数据集实际 `SOPClassUID (0008,0016)`、`SOPInstanceUID (0008,0018)` 与实际编码 Transfer Syntax 一致。
   - 数据集部分保留接收对象的全部公共与**私有属性**（含私有组与私有 Creator 项）、序列嵌套与原始 Pixel Data 编码（若接收时已协商无损/压缩语法并原样保存则保持该 Transfer Syntax；若 Gateway 内部做过规范化解码再编码，必须保证 `TransferSyntaxUID` 与实际字节编码一致且像素值无损，并在 Spool 固定后**不再变动字节**）。V1.0 基线优先**原编码直存**：接收不改像素、不重压缩，避免哈希因重复序列化抖动。
3. Spool 文件生成完毕后计算其完整字节流的 `SHA-256`（32 字节原始摘要）并记录字节数 `byteSize` 与 `SOPInstanceUID`/`SOPClassUID`/`StudyInstanceUID`/`SeriesInstanceUID` 到持久化记录；此后上传重试、批次构造、SC 清单**全部复用这份固定文件的相同字节与哈希**，不得在每次重试时重新序列化导致字节漂移。
4. 本地副本删除红线（`XGW-007`）：只有同时满足 ①对应实例已收到验证通过的标准 SC 成功结果（N-EVENT-REPORT 将其列入 `Referenced SOP Sequence` 或 EventType=1 全集成功）②完成 N-EVENT-REPORT `0x0000` 回执处理 ③达到站点配置的 Spool 保留宽限期（默认建议 **24h**，可配）④无本地法律保全/人工锁定/其他仍需该文件的目标未完成投递，才允许清理 Spool。HTTPS 上传成功或通用 Delivery Job `Delivered` **单独绝不构成删除条件**。共享磁盘低水位容量保护触发时，按策略对新接收做准入限流/背压告警，绝不删除未满足上述清理条件的唯一文件来腾空间。

### 2.2 SHA-256 与 RFC 9530 `Digest` 头

- HTTP 完整性头统一采用 **RFC 9530 `Digest`** 字段，算法标识 `sha-256`，值为 Base64 编码的 32 字节原始摘要并用冒号包围（Structured Field Byte Sequence 语法）：
  - 格式：`Digest: sha-256=:<base64-of-32-byte-sha256>:`
  - 真实示例（对 3 字节 ASCII 串 `abc` 的 SHA-256）：
    - Hex：`ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad`
    - Base64：`ungWv48Bz+pBQUDeXa4iI7ADYaOWF3qctBD/YfIAFa0=`
    - HTTP 头：`Digest: sha-256=:ungWv48Bz+pBQUDeXa4iI7ADYaOWF3qctBD/YfIAFa0=:`
- 服务端解析规则：使用兼容 RFC 9530 Structured Fields 的解析器，接受算法字典中含 `sha-256` 键（若含其他附加键如 `sha-512` 不影响提取 `sha-256`；若同时提供旧的 `Content-MD5` 可忽略但不作完整性依据）；`sha-256` 必须存在、解码后**恰好 32 字节**、与流式计算的原始摘要按常量时间比较（防时序侧信道，虽非密钥但统一安全写法）。缺失、格式错、Base64 非规范或长度不等于 32 字节 → `400`（错误码 `ING_DIGEST_INVALID`）；解码合法但与内容不符 → `400`（错误码 `ING_DIGEST_MISMATCH`）。
- **禁止**用 S3 `ETag`、MD5 或 `Content-Length` 替代 SHA-256 校验；`Content-Length` 仅用于预检大小上限和辅助核对，分块传输（`Transfer-Encoding: chunked`）或无 `Content-Length` 流同样支持（以流结束实际字节计数为准）。

---

## 3. 领域模型与数据库表设计

所有表位于 `ingestion` schema（`DicomMetadata` 位于 `dicom_meta`），带 `tenant_id uuid NOT NULL`，启用 RLS 与 `FORCE RLS` 并配置 `TO cvna_app, cvna_worker` 的隔离策略；外键使用 `(tenant_id, id)` 复合外键。

| 表 | 核心列（省略统一审计列 `created_at`/`updated_at`） | 约束与索引 |
|---|---|---|
| `transfer_session` | `id uuid PK`、`tenant_id`、`gateway_id`、`gateway_session_uid text`（Gateway 本地会话标识）、`study_instance_uid varchar(64)`、`status text`（`Open`/`Closed`）、`row_version bigint`（乐观锁）、`closed_at timestamptz?`、`expected_sop_count int?`、`expected_set_sha256 char(64)?`、`closed_by_request_hash char(64)?`（关闭幂等比对）、`close_idempotency_key text?` | 唯一 `(tenant_id, gateway_id, id)`；索引 `(tenant_id, gateway_id, study_instance_uid, created_at DESC)`；部分索引 `(tenant_id, status) WHERE status='Open'`；`Closed` 时 `closed_at`、`expected_sop_count`、`expected_set_sha256` 非空（CHECK 约束） |
| `transfer_batch` | `id uuid PK`、`tenant_id`、`gateway_id`、`session_id uuid`、`batch_client_ref text?`（Gateway 批次标识）、`declared_count int`、`expected_batch_sha256 char(64)?`、`create_idempotency_key text`、`create_request_hash char(64)`、`status text`（`Open`/`Closed`） | FK `(tenant_id, gateway_id, session_id)` → `transfer_session`（需对应三元组唯一约束）；唯一 `(tenant_id, session_id, id)`；唯一 `(tenant_id, session_id, create_idempotency_key)`；唯一 `(tenant_id, session_id, batch_client_ref)`（当非空） |
| `transfer_batch_item` | `tenant_id`、`batch_id`、`session_id`、`sop_class_uid varchar(64)`、`sop_instance_uid varchar(64)`、`declared_byte_size bigint`、`declared_sha256 char(64)`、`received_instance_record_id uuid?` | PK/唯一 `(tenant_id, batch_id, sop_instance_uid)`；`declared_byte_size >= 0` 且 `declared_sha256 ~ '^[0-9a-f]{64}$'` CHECK；FK `(tenant_id, session_id, batch_id)` 到 Batch |
| `ingestion_instance` | `instance_record_id uuid PK`（API 暴露名 `instanceRecordId`）、`tenant_id`、`gateway_id`、`session_id`、`batch_id`、`sop_class_uid`、`sop_instance_uid`、`object_id uuid`、`object_status text`（`Receiving`/`Verifying`/`Available`/`ConflictQuarantined`/`Failed`）、`index_status text`（`Pending`/`Indexed`/`Failed`）、`commitment_status text`（`NotRequested`/`Requested`/`Verifying`/`Committed`/`Failed`，只读投影由 Ingestion 消费 SC 事件更新）、`failure_code text?`、`staging_metadata_json jsonb?`、`lease_owner text?`、`lease_expires_at timestamptz?` | 唯一 `(tenant_id, gateway_id, batch_id, sop_instance_uid)`（业务幂等主键）；`object_id` 在 `Available` 时必须指向同租户有效 `StorageObject`（建 `(tenant_id, object_id)` 索引）；索引 `(tenant_id, session_id, object_status)`、`(tenant_id, object_status, index_status)` |
| `idempotency_record` | `tenant_id`、`gateway_id`、`scope text`（如 `create_session`/`create_batch`/`close_session`）、`idempotency_key text`、`request_hash char(64)`、`status text`（`InProgress`/`Completed`）、`response_status int?`、`response_body jsonb?`、`lease_expires_at timestamptz?`、`expires_at timestamptz` | 唯一 `(tenant_id, gateway_id, scope, idempotency_key)`；定期清理超过保留期（默认 7 天可配，必须大于 Gateway 最大重试窗口）的记录；`create_session` 保留期需覆盖跨天重试场景 |

关于“同一 SOPInstanceUID 跨批次/跨会话重复上传”的归属规则（明确避免歧义）：

- 业务幂等主键 `(tenant_id, gateway_id, batch_id, sop_instance_uid)` 保证同一批次内重复 PUT 幂等。
- 同一 Session 内若不同 Batch 声明了同一 `sopInstanceUid`：在创建 Batch 时检查与本 Session 已有 Batch 声明是否重复，若重复返回 `400`（错误码 `ING_DUPLICATE_SOP_IN_SESSION`，要求 Gateway 将同一实例只放入一个批次），从而使会话冻结期望集合天然是**不重复集合**。
- 同一 Study 在新 Session（补传场景）再次上传同一 SOPInstanceUID：
  - **同字节（`sha256` 相同）**：允许创建新的 `ingestion_instance` 接收记录并**复用**该 Tenant 已有 `Available` 的同一 `StorageObject.object_id`（查询 `ingestion_instance` 中同 `tenant_id, sop_instance_uid, sha256, object_status='Available'` 的有效记录并 `HeadObject` 确认对应版本存在；并发复用通过阶段③行锁/唯一冲突重试保证不产生重复 BYOS 写入），不重复消耗 BYOS 空间，`instance_index` 仍按 `(tenant_id, sop_instance_uid)` 唯一映射到该有效对象。
  - **不同字节（`sha256` 不同）**：无论在同一 Batch、同一 Session 不同 Batch（已在 Batch 声明阶段拦截）还是跨 Session，**一律不覆盖原有效对象**。新字节不进入正式可用索引；上传流程将其判定为冲突，在 BYOS 写入阶段产生的对象不置为可用（`object_status='ConflictQuarantined'`，保留证据供对账），返回 `409`（`SOP_INSTANCE_CONFLICT`）并写安全/数据审计；如需替换因源端错误产生的内容，必须走受控人工冲突处置流程（保留原对象版本审计，经 Hospital Admin 双人/审批确认后归档旧引用并建立新的受控关联，V1.0 默认不开放自动覆盖 API）。

---

## 4. Cloud VNA 入库 API 规范（v1）

### 4.1 通用约定

- 所有端点位于 `IngestionHost`，BasePath = `/api/v1/gateway`。除第 5.1 节 Enrollment/证书轮换特例外的所有端点均要求有效 mTLS 客户端证书（`GatewayTenantContext`）。
- 请求与响应 JSON 默认 `application/json`（实例上传 Body 为 `application/octet-stream`）。错误响应统一 RFC 9457 `application/problem+json`（含 `type`、`title`、`status`、`detail`（不含敏感内部栈）、`instance`（请求路径）、`code`（稳定业务错误码，供客户端 `switch`）、`subCode`（可选细分错误码字符串，如 `ING_UNCLOSED_BATCHES`/`CLOSE_PARAMS_MISMATCH`/`SESSION_NOT_CLOSED`/`SC_ITEM_ALREADY_COMMITTED`/`SC_ITEM_IN_FLIGHT`，仅在有稳定细分语义时返回）、`correlationId`、`retryable`（布尔））。`subCode` 属于 Problem Details 扩展字段，客户端不得仅依赖 `subCode` 判断主分支。
- 写接口 JSON Schema 默认 `additionalProperties: false`，服务端校验未知字段与客户端误传的 `tenantId`/`objectKey` 字段（直接返回 `400` 并在 `detail` 中提示移除客户端自报租户/存储路径字段，帮助尽早发现错误实现）。
- 分页查询参数：`limit`（默认 100，最大 500）、`offset`（默认 0）或游标；响应列表结构为统一的分页对象（仅 REST 管理/机器状态查询接口使用分页包装；**DICOMweb QIDO 不适用此包装，见 PRD 11.3**）。
- `Idempotency-Key` 头：ASCII 可见字符，长度 `1..128`；`create_session`/`create_batch`/`close` 接口**必带**（缺失返回 `400` `ING_IDEMPOTENCY_KEY_REQUIRED`），实例 PUT 建议携带（服务端业务幂等键 `(tenant_id, gateway_id, batch_id, sop_instance_uid)` 始终生效，不依赖该头存在）。幂等保留期默认 7 天，Gateway 的最大重试窗口必须 ≤ 该保留期（默认 Gateway 上传重试窗口配置 72h，SC 补传走新会话）。

### 4.2 业务错误码目录（稳定字符串，入 OpenAPI 枚举与契约测试）

| HTTP 状态 | `code` | 触发条件 | `retryable` | Gateway 正确动作 |
|---:|---|---|---|---|
| `400` | `ING_REQUEST_INVALID` | JSON/字段缺失、未知字段、客户端传 `tenantId`/`objectKey`、close 参数互斥或都不传 | `false` | 修正请求，不盲目重试 |
| `400` | `ING_IDEMPOTENCY_KEY_REQUIRED` | 必带 `Idempotency-Key` 的接口缺头 | `false` | 生成稳定幂等键重发（同一次逻辑操作复用同一键） |
| `400` | `ING_UID_INVALID` | Study/Series/SOP/Transaction UID 不符合 DICOM UID 格式（`1.2.840...` 点分数字、长度 ≤ 64、无非法字符/前后点） | `false` | 检查本地对象 |
| `400` | `ING_DIGEST_INVALID` | `Digest` 缺失、`sha-256` 缺失、Base64 格式错或解码非 32 字节 | `false` | 计算正确摘要后重发 |
| `400` | `ING_DIGEST_MISMATCH` | 流式字节 SHA-256 与 `Digest` 不符 | `false`（需先查本地文件） | 核对本地 Spool 文件是否损坏；确认本地哈希后重发 |
| `400` | `ING_SIZE_MISMATCH` | 实际字节数与声明 `byteSize` 不符 | `false` | 核对声明与 Spool 文件大小 |
| `400` | `ING_NOT_PS310` | 字节流非合法 PS3.10（缺前导/`DICM`/File Meta 组/Transfer Syntax 与数据不匹配等） | `false` | 检查 Spool 规范化写入 |
| `400` | `ING_SOP_UID_MISMATCH` | 文件内 `SOPInstanceUID`/`SOPClassUID` 与路径参数或 Batch 声明不符 | `false` | 停止错配上传并告警（本地映射异常） |
| `400` | `ING_BATCH_ITEM_INVALID` | 批次清单含重复 SOP UID、字段非法、声明哈希格式错、`closedBatchIds` 多报不存在/非本会话批次等 | `false` | 修正批次清单或关闭批次列表 |
| `400` | `ING_DUPLICATE_SOP_IN_SESSION` | 新批次声明了本 Session 其他批次已声明过的 SOPInstanceUID | `false` | 调整批次去重（同一实例在一个 Session 只声明一次） |
| `400` | `ING_SOP_CLASS_UNSUPPORTED` | 批次声明的 `sopClassUid` 不在 Cloud VNA 声明支持的入库 Storage SOP Class 白名单内（与 SC DCS 支持类表同源） | `false` | 确认该实例不经 Cloud VNA SC 承诺路径或走普通转发；核对 DCS 白名单 |
| `400` | `ING_SOP_NOT_IN_BATCH` | 实例 PUT 路径中的 `sopInstanceUid` 未在该 `batchId` 的 `transfer_batch_item` 声明清单中 | `false` | 先将该实例纳入新批次声明再上传；不要未声明直传 |
| `400` | `ING_SESSION_EMPTY` | 会话没有任何已声明 SOP 期望项，拒绝关闭 | `false` | 先建批次并声明实例，或废弃该空会话新建正确会话 |
| `400` | `SC_INTENT_EMPTY` | SC Intent 解析后的候选 SOP 集合为空（全部已承诺或全部在途且未显式指定有效未承诺子集） | `false` | 无需重复承诺或等待在途承诺闭环后再对剩余未承诺项建 Intent |
| `401` | `AUTH_CERT_INVALID` | 证书链/有效期/EKU/吊销/未登记指纹失败（通常在 TLS 握手即拒绝；HTTP 层二次检查失败时返回） | `false` | 停止上传，检查本地证书，走续期/重注册，**不删 Spool** |
| `403` | `CERTIFICATE_NOT_ACTIVATED` | 证书处于 `PendingActivation` 调用业务上传 | `false`（先激活） | 调用激活检查完成首次握手后重试 |
| `403` | `GATEWAY_SUSPENDED` | Gateway 或 Tenant 处于暂停/非 Active 状态 | `true`（条件恢复后） | 退避重试并告警管理员；保留 Spool |
| `403` | `QUOTA_EXCEEDED` | Tenant 存储配额或会话配额超限 | `true`（扩容/清理后） | 告警并退避；保留 Spool |
| `404` | `ING_RESOURCE_NOT_FOUND` | Session/Batch 不存在或不属于当前证书解析出的 `TenantId+GatewayId`（防枚举） | `false` | 核对本地会话映射；若是本地状态错乱，新建 Session 重传 |
| `409` | `IDEMPOTENCY_KEY_REUSED` | 同 `Idempotency-Key` 但请求体规范化哈希不同 | `false` | 检查客户端幂等键生成 bug；新业务操作用新键 |
| `409` | `ING_UPLOAD_IN_PROGRESS` | 同一实例已有持有有效租约的上传正在进行（并发重复） | `true` | 按 `Retry-After` 稍后查询或重试 |
| `409` | `SESSION_CLOSED` | 向 `Closed` Session 上传实例或新增 Batch | `false`（针对该 Session） | 本地补传/未传项改入**新 Session** 上传 |
| `409` | `SOP_INSTANCE_CONFLICT` | 同 SOPInstanceUID 已存在不同 SHA-256 的有效对象，或本请求冲突隔离 | `false` | 标记本地冲突告警，禁止覆盖云端对象；走对账/人工处理 |
| `409` | `ING_SESSION_DRAINING` | `close` 时 Session 仍有租约未过期的在途 `Receiving` 上传（Session 保持 `Open` 未关闭） | `true` | 按 `Retry-After` 等待在途实例完成上传后，用**相同** `Idempotency-Key` 重试 `close` |
| `409` | `SESSION_CLOSE_CONFLICT` | `subCode=ING_UNCLOSED_BATCHES`：传 `closedBatchIds` 未覆盖 Session 全部已建批次；`subCode=CLOSE_PARAMS_MISMATCH`：Session 已 `Closed` 且本次 `close` 集合与首次关闭不同 | `false` | 未覆盖时改传 `closeAllBatches: true` 或列全批次（首次成功前）；已关闭后参数不一致则核对批次记录，差异项走新 Session |
| `409` | `INTENT_CONFLICT` | 同 `TransactionUID` 已登记 Intent 但内容/清单不同；Session 未关闭（`subCode=SESSION_NOT_CLOSED`）；显式请求已 `Committed` 实例（`subCode=SC_ITEM_ALREADY_COMMITTED`） | `false` | Session 未关闭先 `close`；UID/清单冲突生成全新 `Transaction UID` 重新预登记（严禁同 UID 换清单）；已承诺项无需重复承诺 |
| `413` | `ING_INSTANCE_TOO_LARGE` | 单实例字节超过配置上限（默认 2 GiB 可配）或租户单实例硬上限 | `false` | 记录超限并告警（不静默丢弃；需管理员调整上限或单独流程） |
| `422` | `SC_INTENT_SOP_NOT_IN_SESSION` | SC Intent 中 `sopInstanceUids` 不属于该 Session 冻结期望集合 | `false` | 修正 Intent 列表 |
| `429` | `RATE_LIMITED` | 超租户/Gateway 限流阈值 | `true` | 按 `Retry-After` 指数退避 |
| `503` | `SERVICE_UNAVAILABLE` | PG 暂不可用、BYOS 暂不可用（含超时/5xx/网络中断）、阶段②/③瞬时故障、租约存储异常 | `true` | **保留 Spool**，按 `Retry-After`（秒数或 HTTP-date）退避重试 |

任何 `5xx` 或网络超时场景下，Gateway 一律视为“云端结果未知”：**绝不删除本地 Spool、绝不把实例标为已上传完成**，恢复后按幂等键/业务键重发或查询确认。

### 4.3 各端点字段级契约

#### 4.3.1 创建传输会话 `POST /api/v1/gateway/transfer-sessions`

请求 Body：

| 字段 | 类型 | 必填 | 规则 |
|---|---|---|---|
| `gatewaySessionUid` | string (DICOM UI 或 UUID 字符串，长度 ≤ 64) | 是 | Gateway 生成的本地会话唯一标识；同一 `(tenant_id, gateway_id, gateway_session_uid)` 重复创建同 Study 时返回原会话（与 `Idempotency-Key` 双重保障：若同 `gatewaySessionUid` 同 `studyInstanceUid` 已存在则返回 `200` 原会话；若同 `gatewaySessionUid` 对应不同 `studyInstanceUid` 则 `409`） |
| `studyInstanceUid` | string | 是 | 合法 DICOM UID |
| `clientCreatedAt` | string (date-time, ISO 8601) | 否 | 仅审计参考，服务端 `created_at` 用服务器时钟 |
| `metadata` | object（键白名单 `pacsSourceHint` 非 PHI 字符串等） | 否 | 禁止传患者姓名/ID；服务端过滤未知键 |

响应 `201`（新会话）或 `200`（幂等命中）：`{ "transferSessionId": "<uuid>", "status": "Open", "studyInstanceUid": "...", "createdAt": "..." }`。初始 `expectedSopCount` 与 `expectedSetSha256` 为空。

#### 4.3.2 创建批次 `POST /api/v1/gateway/transfer-sessions/{sessionId}/batches`

请求 Body：`batchClientRef`（可选 string，Gateway 批次引用）、`items`（数组，长度 `1..batchMaxItems`，默认单批最大 2000 项可配）。每个 `items[i]`：

| 字段 | 类型 | 必填 | 规则 |
|---|---|---|---|
| `sopClassUid` | string | 是 | 合法 SOP Class UID（且在 Cloud VNA 声明支持的入库 SOP Class 白名单内；不在白名单的基线固定返回 **`400` + `ING_SOP_CLASS_UNSUPPORTED`**（见 §4.2 表），避免 SC 收到注定失败的承诺；DCS 与配置同步白名单） |
| `sopInstanceUid` | string | 是 | 合法 UID；本批次及本 Session 其他批次内不可重复 |
| `byteSize` | integer (int64) | 是 | `> 0` 且 `<= maxInstanceBytes`；否则 `400` 或单实例上限 `413`（建批阶段对超大声明直接 `400` 提示单批声明超限，PUT 实际超限用 `413`；统一建批大小超限返回 `400` `ING_SIZE_MISMATCH` 不合理——固定建批超单实例上限返回 **`413`** 与 PUT 一致，契约测试断言一致） |
| `sha256` | string | 是 | 64 位小写十六进制正则 `^[0-9a-f]{64}$`；不符返回 `400` `ING_BATCH_ITEM_INVALID` |

服务端行为：校验 Session 归属（非本 Gateway `404`）、Session `Open`（`Closed` 则 `409`）、清单无重复、声明项落库。返回 `201`（或 `Idempotency-Key` 命中 `200`）：`batchId`、`status="Open"`、`declaredCount`、`createdAt`。声明项作为关闭时期望集合的一部分（见第 6.2 节）。

#### 4.3.3 上传单个实例 `PUT /api/v1/gateway/transfer-sessions/{sessionId}/batches/{batchId}/instances/{sopInstanceUid}`

- 路径约束：`sessionId` 必须是该 Gateway 的 `Open` Session，`batchId` 必须是该 `sessionId` 下的 Batch，`sopInstanceUid` 必须出现在该 `batchId` 的 `transfer_batch_item` 声明清单中（若路径 UID 不在声明清单 → 基线固定返回 **`400` + `ING_SOP_NOT_IN_BATCH`**，`retryable=false`，已收录于 §4.2 表，提示 Gateway 先将该实例纳入新批次声明再上传，防止“未声明实例悄悄入库导致期望集合失真”；关闭时未声明实例不属于期望集合）。
- Headers：`Content-Type: application/octet-stream`（其他 Content-Type 返回 `415 Unsupported Media Type`）、`Digest: sha-256=:<base64>:`（必填）、`Content-Length`（建议，分块可省）。
- 成功响应：
  - `201 Created`（首次写入或内容复用新关联记录）：`UploadReceipt` JSON：`instanceRecordId`、`objectId`、`objectVersionId`（字符串，若 Provider 返回版本）、`byteSize`、`sha256`（hex）、`objectStatus="Available"`、`indexStatus`（`"Pending"`，若同请求内极快完成索引亦可能 `"Indexed"`，以数据库当时值为准）、`commitmentStatus="NotRequested"`、`receivedAt`。
  - `200 OK`（幂等命中：本 `(tenant_id, gateway_id, batch_id, sop_instance_uid)` 已 `Available` 且 `sha256` 相同）：返回原 `UploadReceipt`（最新状态快照）并带响应头 `X-CloudVNA-Idempotent-Replay: true`；不重复写 BYOS、不重复发 `InstanceObjectStored` Outbox（若上次 Outbox 因故失败仅重发原 Outbox 行，绝不新建第二个业务事件）。
  - `409 Conflict`（同批次同 SOP UID 不同哈希，或跨会话冲突按策略标记冲突）：返回 Problem Details（`code="SOP_INSTANCE_CONFLICT"`），本地原有效对象保持不动。
  - 其余错误按 4.2 表；`503` 必带 `Retry-After`（整数秒，默认建议值如 `5`–`30` 秒由服务端按负载给出）。

#### 4.3.4 关闭会话 `POST /api/v1/gateway/transfer-sessions/{sessionId}/close`

- 请求 Body（二选一，严格互斥）：
  - `{ "closedBatchIds": ["<uuid1>", "<uuid2>"] }`：数组非空、无重复元素，且全部属于该 `sessionId`；或
  - `{ "closeAllBatches": true }`（值为 `false` 视为未指定，若另一个参数也未给有效值则 `400`）。
- 语义：关闭的是整个 TransferSession（成功提交后 `status` 变 `Closed`）。`closedBatchIds` 语义为“本次明确关闭的批次集合”，服务端仍要求 Session 下所有已创建 Batch 均被纳入关闭：若传 `closedBatchIds` 未覆盖该 Session 全部已创建 Batch，返回 `409`（`code="SESSION_CLOSE_CONFLICT"`、`subCode="ING_UNCLOSED_BATCHES"`、`retryable=false`，`detail` 说明存在未包含批次），引导 Gateway 直接传 `closeAllBatches: true` 或列全批次。**这一规则简化心智模型：Session 一旦成功 `Closed` 就不再接受任何新批次与新实例上传**，不会出现“Session 已 Closed 但部分 Batch 还继续传”的状态撕裂。`closedBatchIds` 同时充当乐观并发核对：提交集合与服务端当前 Session 下批次全集不一致（少报或多报，多报引用不存在/不属于该 Session 的批次 ID 时按 `400 ING_BATCH_ITEM_INVALID` 拒绝）均返回失败，防止 Gateway 漏建批次却误以为已关闭全部批次。
- **在途排空守卫（`DRAINING`）**：`close` 事务锁 Session 行后检查本 Session 是否仍有租约未过期（`leaseExpiresAt > now()`）且 `objectStatus = Receiving` 的在途上传记录；若存在，**不修改 Session 状态（保持 `Open`）**，返回 `409`（`code="ING_SESSION_DRAINING"`、`retryable=true`）并设置响应头 `Retry-After`（整数秒，建议 `2`–`10` 秒）。在途上传正常提交阶段③后 Gateway 用同一 `Idempotency-Key` 重试 `close` 即可成功。
- **空期望守卫（`EMPTY`）**：Session 冻结候选 SOP 集合（全部已建批次声明项去重结果）为空时返回 `400`（`code="ING_SESSION_EMPTY"`、`retryable=false`），杜绝“0 实例会话”进入后续完整性判断。
- 成功 `200` 响应：`transferSessionId`、`status="Closed"`、`closedAt`、`closedBatchIds`（服务端全集排序）、`expectedSopCount`、`expectedSetSha256`、`manifestState="TransferClosed"`。重复 `close` 幂等：相同 `Idempotency-Key` 或虽换键但 `closedBatchIds` 规范化集合一致 → 返回 `200` 原关闭回执；不同集合 → `409 SESSION_CLOSE_CONFLICT`。

#### 4.3.5 查询、清单与 SC Intent 端点

- `GET /api/v1/gateway/transfer-sessions/{sessionId}`：`200` 返回 `transferSessionId`、`studyInstanceUid`、`status`、`createdAt`、`closedAt`、`expectedSopCount`、`expectedSetSha256`、各 Batch 摘要（`batchId`、声明数、已接收可用数、失败数）与实例分页明细（支持 `?limit=&offset=&objectStatus=` 过滤，每项含 `sopInstanceUid`、`objectStatus`、`indexStatus`、`commitmentStatus`、`failureCode`）。跨 Gateway/跨租户一律 `404`。
- `GET /api/v1/gateway/studies/{studyInstanceUid}/manifest`：按当前 `TenantId` 查该 Study 最新 Manifest 当前指针（若存在多个 Session 分别关闭聚合：V1.0 当前指针定位键为 `(tenant_id, study_instance_uid)` 的最新有效 `revision`，其快照内 `sourceTransferSessionIds` 列出纳入该快照的全部已关闭会话，并保证纳入快照的会话均 `Closed` 且全部期望项 100% 成功才进入 `ManifestFinalized`）。响应含 `state`、`revision`、`isFinal`、`isComplete`、`expectedSopCount`、`committedCount`、`failedCount`、`pendingCount`、`manifestObjectId`（下载清单内容使用用户授权接口或返回带哈希的对象元数据；机器只读接口可返回内联的清单 JSON 或受控内容引用，V1.0 在响应中包含 `manifestSha256` 与按权限拉取的路径说明）。无清单时返回 `404`。
- `PUT /api/v1/gateway/commitment-intents/{transactionUid}`：
  - 路径 `{transactionUid}` 必须是合法 DICOM UID（非法返回 `400 ING_UID_INVALID`）。`additionalProperties: false`，客户端传 `tenantId`/`gatewayId` 等归属字段返回 `400`。
  - Body：`sessionId`（必填 uuid）、`sopInstanceUids`（可选 `string[]`：省略或 `null` 表示取该会话冻结期望集合中当前 `commitmentStatus ∈ {NotRequested, Failed}` **且当前无未终结活跃 SC 执行项**的全部实例；显式给出时必须为非空数组、无重复元素、每个元素都属于该 Session 的冻结期望 SOP 集合——不属于返回 `422 SC_INTENT_SOP_NOT_IN_SESSION`）、`expiresInSeconds`（可选整数，默认 `86400` 秒，允许范围 `60`–`86400` 秒；越界返回 `400`，过期未收到匹配 N-ACTION 的 Intent 标记 `Expired`，之后到达的 N-ACTION 拒绝）。若省略/默认解析后候选集合为空（例如全部已 `Committed` 或全部正处于在途承诺中），返回 `400`（`code="SC_INTENT_EMPTY"`、`retryable=false`）。显式 `sopInstanceUids` 含当前 `commitmentStatus = Committed` 的实例返回 `409 INTENT_CONFLICT`（`subCode="SC_ITEM_ALREADY_COMMITTED"`）。默认及显式集合均过滤/拒绝当前有未终结活跃 SC 执行项的实例（显式包含在途项时返回 `409 INTENT_CONFLICT`，`subCode="SC_ITEM_IN_FLIGHT"`），保证同一 Tenant 同一 SOPInstanceUID 同时最多一个非终结活跃 SC 执行项。
  - 幂等与冲突：同 `transactionUid` + 同 `GatewayId` + 同规范化请求体哈希重放返回 `200` 原 Intent；同 `transactionUid` 不同内容/不同 `sessionId` 返回 `409` `INTENT_CONFLICT`。跨 Gateway/跨 Tenant 访问该 `transactionUid` 统一返回 `404`（防枚举；若全局唯一约束检测到全局 UID 被他租户占用也返回 `409` 通用 `INTENT_CONFLICT` 而不泄露归属，且绝不返回对方信息）。`transaction_uid` 全局唯一约束兜底。
  - 成功 `201`（新建）/`200`（幂等重放）返回统一字段（不再混用 `status` 别名，避免双字段歧义）：`transactionUid`、`sessionId`、`gatewayId`、`intentStatus`（取值固定 `Registered` / `ConsumedByAction` / `Expired` / `Cancelled` 四态，新建/幂等未消费时返回 `"Registered"`）、`sopCount`、`sopSetSha256`（对本 Intent 内 SOP UID 按 Ordinal 排序、`\n` 连接无尾换行 UTF-8 的 SHA-256 小写 hex，同 `expectedSetSha256` 算法）、`expiresAt`（ISO-8601 UTC）。预登记成功**不改变**实例 `commitmentStatus`。
  - 前置 `sessionId` 不存在或不属于本 Gateway → `404 ING_RESOURCE_NOT_FOUND`；`sessionId` 对应 Session 未 `Closed` → 固定返回 `409`（`code="INTENT_CONFLICT"`、`subCode="SESSION_NOT_CLOSED"`、`retryable=false`）。统一通过 Problem Details 的 `code`（主错误码，供客户端 switch）与 `subCode`（可选细分子码）区分细因。
- `GET /api/v1/gateway/commitment-intents/{transactionUid}`：`200` 返回 `transactionUid`、`intentStatus`（`Registered`/`ConsumedByAction`/`Expired`/`Cancelled`）、关联 `transactionId` 与 `transactionExecutionStatus`（若 N-ACTION 已受理：`Accepted`/`Verifying`/`Verified`）、`notificationStatus`（`PendingValidation`/`Validated`/`NotifyPending`/`NotifyRetrying`/`Reported`/`null`——未认领时为 `null`）、`aggregateOutcome`（`AllCommitted`/`FailuresExist`/null）、`attemptCount`、`lastAttemptAt`、`reportedAt`、逐项镜像列表 `items[]`（每项含 `sopInstanceUid`、`success`（`true`/`false`/`null`，结果未冻结为 `null`）、`failureReason`（int?，仅失败冻结后非空））。**响应体顶层固定字段 `"forOperationalReconciliationOnly": true`（不可关闭、不可配置省略）**：该接口仅用于运维对账与超时排查，Gateway 不得用其替代 N-EVENT-REPORT 将本地实例置为 `Committed`。

---

## 5. 两阶段流式上传实现时序与一致性

### 5.1 时序步骤（无长 DB 事务）

```text
Gateway                              IngestionHost                            BYOS (S3)                    PostgreSQL
   |  PUT .../instances/{sopi}         |                                          |                              |
   |  Digest + mTLS                   |                                          |                              |
   | -------------------------------->| 1) 验 mTLS -> GatewayTenantContext       |                              |
   |                                  | 2) 短事务 TX1 开始 (SET LOCAL tenant)     |                              |
   |                                  |---------------------------------------- | ---------------------------->|
   |                                  |  锁 Session 行 FOR UPDATE                |                              |
   |                                  |  校验 Open / 批次归属 / SOP 已声明        |                              |
   |                                  |  校验配额与大小 / 查业务幂等与冲突        |                              |
   |                                  |  创建/更新 IngestionInstance(Receiving)  |                              |
   |                                  |  固定 objectId 与租约(lease_expires_at)   |                              |
   |                                  |  TX1 COMMIT                              |                              |
   |                                  |<-----------------------------------------|------------------------------
   |                                  | 3) 事务外：流式读取 Body -> 缓冲块        |                              |
   |                                  |    - 计算 SHA-256 与字节计数             |                              |
   |                                  |    - 流式解析 PS3.10 File Meta 与头标签   |                              |
   |                                  |    - 写 BYOS (PutObject 或 Multipart)    |                              |
   |                                  |---------------------------------------->| Initiate/UploadPart/Complete |
   |                                  |                                          |  (失败 -> AbortMultipart)    |
   |                                  | 4) 核对实际 SHA-256 == Digest、Size、UID  |                              |
   |                                  |    不符 -> 清理已写对象/Abort -> 标 Failed|                              |
   |                                  |    -> 返回 400                           |                              |
   |                                  | 5) 短事务 TX2 开始 (SET LOCAL tenant)     |                              |
   |                                  |---------------------------------------- | ---------------------------->|
   |                                  |  锁 IngestionInstance / Session 行       |                              |
   |                                  |  复核 Session 仍 Open、无冲突            |                              |
   |                                  |  写 StorageObject(Available)             |                              |
   |                                  |  更新 IngestionInstance(objectStatus=    |                              |
   |                                  |     Available, indexStatus=Pending)      |                              |
   |                                  |  INSERT events.outbox(InstanceObject     |                              |
   |                                  |     Stored)  -- 同一事务!                |                              |
   |                                  |  TX2 COMMIT                              |                              |
   |                                  |<-----------------------------------------|------------------------------
   |  201 + UploadReceipt             |                                          |                              |
   |<---------------------------------|                                          |                              |
```

### 5.2 内存与流式解析边界

- 网络读取使用有界管道（`System.IO.Pipelines` / 固定 1–4 MiB 分块缓冲），同时把同一份流分发给哈希计算器、PS3.10 解析器与 S3 Multipart 上传器（使用 Tee/多路消费流或先流式写临时缓冲再哈希——**禁止为分发给三个消费者而把整个对象读入内存**）。
- 推荐实现方式：流式写入 BYOS Multipart 分块缓冲（每块固定大小如 8 MiB）的同时更新 `IncrementalHash` 与字节计数，并把解析所需的元数据区域限制在前部非 Pixel Data 字节窗口 + 跳转策略。由于 DICOM 像素数据 `(7FE0,0010)` 通常位于数据集末尾，流式解析器只需读取到 `PixelData` Tag 即可停止详细解析（记录已读头部字节，后续仅哈希与转发），**不需要把像素字节反序列化成数据集对象**。若某对象 `PixelData` 出现在非尾部或含大量嵌套序列元数据，解析器设最大头部扫描上限（如 64 MiB 元数据窗口，超过则索引 Worker 走独立受控解析器流式二次扫描）且一旦流进入像素数据区即只哈希与转发。
- 只有阶段④全部校验通过才调用 `CompleteMultipartUpload`；任何中途校验失败或客户端断连（`OperationCanceledException`）必须 `AbortMultipartUpload`（或尽力异步清理未完成分片，并由 S3 生命周期规则兜底清理超过 N 天的 Incomplete Multipart Upload——Bucket 运维配置强制设置 7 天自动清理未完整分片）。若对象存储不支持 Multipart 的小对象（如 < 8 MiB 走单次 `PutObject`），客户端断连或哈希不符时直接放弃本次上传并在失败路径 `DeleteObject`（受 Delete 权限配置约束；若无 Delete 权限则依赖下次同 Key 前清理任务——**由于 Key 含 `objectId` 不复用，失败残留对象 DB 无引用或标记非 Available，Orphan GC 会在宽限期后清理**，因此不依赖上传凭证具备 DeleteObject 权限也能保证最终一致）。

### 5.3 故障点矩阵（故障注入测试基线）

| 故障注入点 | 期望 DB 状态 | 期望 BYOS 状态 | 客户端响应 | 后续恢复机制 | 验证用例 |
|---|---|---|---|---|---|
| TX1 前 PG 连接拒绝 | 无变化 | 无写入 | `503` + `Retry-After` | Gateway 退避重试 | `TC-ING-015` |
| TX1 提交前异常 | TX1 回滚，无残留接收行 | 未写 | `503` | Gateway 重试重新执行 TX1 | `TC-ING-015` |
| 阶段②客户端中途断连 | `Receiving` 记录租约到期后由对账标 `Failed`/可回收 | Multipart 已 Abort（或失败清理） | 连接断开 | Gateway 重试（业务幂等键相同，原 `Receiving` 记录租约过期后接管复用同一 `objectId`） | `TC-ING-016` |
| 阶段②哈希/Size/UID 校验不符 | `object_status='Failed'`（或冲突标 `ConflictQuarantined`）并写 `failure_code`，不置 `Available` | 未 Complete / 已 Abort，不产生有效对象 | `400`（具体码） | Gateway 修正本地源或隔离告警，不删本地证据 | `TC-ING-008`~`010` |
| 阶段② BYOS Put 返回 500/网络超时 | TX1 已提交的 `Receiving` 记录租约到期，后续对账清理 | Multipart Abort / 未完整 | `503` | Gateway 重试；孤儿由 GC 回收 | `TC-ING-016` |
| TX2 锁行时发现 Session 已 `Closed` | TX2 回滚；另起补偿事务将本 `Receiving` 标 `ConflictQuarantined`/`Failed`（不挂入关闭后集合） | 已写但未引用的对象成为孤儿（或指向其记录但非 Available） | `409` `SESSION_CLOSED` | 孤儿由 GC 回收；Gateway 用**新 Session** 补传 | `TC-ING-013`、`TC-ING-023` |
| TX2 发现同 SOP 不同字节冲突 | TX2 回滚本次可用写入；冲突记录隔离标记 | 原有效对象**完全不动**；新写残留为孤儿/隔离对象 | `409` `SOP_INSTANCE_CONFLICT` | 人工对账；原对象继续可检索 | `TC-ING-012` |
| TX2 提交瞬间 PG 宕机/事务回滚 | 无 StorageObject/实例完成/Outbox（全回滚）；原 TX1 `Receiving` 租约到期 | 可能存在已 Complete 的完整对象，但 DB 无 `Available` 引用 | `503`（无法确认提交时**绝不**返回 201） | Orphan GC 超过宽限期后清理；PG 恢复后 Gateway 重传成功并返回 `201` | `TC-ING-017` |
| TX2 提交成功但响应回写时网络断 | `Available` + Outbox **已提交** | 有效对象已写入 | Gateway 侧读超时（未知） | Gateway 用同幂等键/业务键重试 → 命中幂等返回 `200` 与 `UploadReceipt`，**不重复写对象、不重复触发 Outbox** | `TC-ING-011` |
| Outbox 已提交但 Worker 未消费即崩溃 | Outbox 行 `Pending`（或锁租约过期） | 有效对象在库 | 已返回 `201` | 其他 Worker 按 `FOR UPDATE SKIP LOCKED` + 租约接管投递，Inbox 保证幂等，最终索引完成 | `TC-ING-019` |

关于“无 `Available` DB 引用但 BYOS 已 Complete 的对象在重传时如何处理”：重传时该 `ingestion_instance` 行仍处于 `Receiving`（租约过期）状态且保留了同一 `objectId`，客户端重传会再次以相同内容写入该服务端固定的 `objectId`（新对象版本或覆盖同一未生效草稿键——因该 `objectId` 从未对任何其他业务公开可用，重新写入同哈希内容不会产生冲突；若桶开启版本控制会产生一个旧未引用版本，随 Orphan GC 一并按版本清理）。Orphan GC 判定“孤儿”的标准是：该 `(bucket, object_key, version_id)` 不被**任何状态为 `Available` 或 `Receiving`（未过租约宽限）**的 DB 记录引用且 `lastModified` 早于 `now - orphanGracePeriod`（默认 24h）。有 DB `Available` 引用的版本**永不删除**。

---

## 6. 会话关闭并发控制与集合摘要算法

### 6.1 `close` 与并发 `PUT` 的线性化保证

线性化点定义：对同一 `transfer_session.id` 的行级排他锁（`SELECT ... FOR UPDATE`）是 `PUT` 阶段①、`PUT` 阶段③、`close`、`create_batch` 的共同临界区入口。

- `PUT` 阶段①：锁 Session 行 → 若 `status != 'Open'` 立即回滚并返回 `409 SESSION_CLOSED` → 否则创建/接管 `Receiving` 接收行 → 提交 TX1（释放锁）。
- `close`：锁 Session 行 → 若已 `Closed` 检查参数幂等 → 否则读取该 Session 全部 `transfer_batch`（确认参数匹配）→ 读取全部 `transfer_batch_item` 计算期望集合 → **检查是否存在未完成的 `Receiving` 状态实例**：
  - 处理规则（V1.0 固定、防“已声明但正在传”误判）：若存在处于 `Receiving` 且租约未过期（或最近宽限期内活跃）的上传项，默认 `close` 返回 **`409` + 可重试标记（`retryable: true`，建议 `code` 用 `ING_SESSION_DRAINING`，`Retry-After: 2`）**，要求 Gateway 等待在途上传完成（或租约超时）后再关闭。
  - 为什么这样设计：如果把正在流式上传的已声明项直接冻结为“期望集合”并拒绝它在阶段③提交，虽然数据不会错标完整，但会制造大量因时序竞争导致的 409 补传和异常清单。采用 `ING_SESSION_DRAINING` 后，`close` 只在**没有在途上传**的稳定点冻结（在持 Session 锁的同一事务中执行，阶段③也要先锁 Session 行，因此持锁期间不会有阶段③并发提交），实现干净的线性化关闭。对已经 `Failed` 的声明项则正常纳入冻结集合，并在后续 SC/Manifest 中如实体现为缺失（阻止 `ManifestFinalized`，避免漏传静默通过）。
  - 新错误码登记：`ING_SESSION_DRAINING`（HTTP `409`，`retryable=true`，表示会话有在途上传尚未收敛，Gateway 退避后重试 `close`；Gateway 不需要新建 Session，原 Session 仍 `Open`）。
- `close` 在临界区内执行：冻结批次 `status='Closed'`、计算 `expected_sop_count` 与 `expected_set_sha256`、更新 `transfer_session`（`status='Closed'`、`closed_at=now()`、`expected_*`、`close_idempotency_key`、`closed_by_request_hash`、`row_version+1`）、写入 PG Outbox 事件 `StudyTransferClosed`（payload 含冻结字段）→ 提交事务 → 返回 `200`。
- `PUT` 阶段③：先锁 Session 行（`FOR UPDATE`）再锁实例行 → 若 Session `status != 'Open'`（说明在阶段②期间其他已越过阶段①的请求完成并触发了 close，本请求若在阶段②开始前未开始则不会遇到，但严格保留此防线以抵御租约超时/人工后台关闭）→ 回滚本次写入并拒绝（`409 SESSION_CLOSED`），残留对象交 Orphan GC。由于默认 `close` 遇活跃 `Receiving` 会返回 `ING_SESSION_DRAINING`，正常流程不会触发阶段③事后拒绝，双层防护确保**绝不会把实例在关闭后追加进已冻结的期望集合**。

### 6.2 冻结期望集合与 `expectedSetSha256` 精确定义

- 冻结期望 SOP 集合 `E` = 该 Session 下所有 `transfer_batch_item` 的 `sop_instance_uid` **去重集合**（建批时已禁止同 Session 跨批重复，因此天然不重复；集合基数即 `expectedSopCount`）。
- `expectedSopCount` = `|E|`（要求 `close` 时 `|E| > 0`；**空会话不允许关闭**，空批次/空 Session 调 `close` 返回 `400` `ING_SESSION_EMPTY`，防止产生“0 个实例的完整检查”）。登记该错误码：HTTP `400`，`code="ING_SESSION_EMPTY"`，`retryable=false`。
- `expectedSetSha256` 规范计算（跨 C#/Java/Python 可 100% 复算）：
  1. 取 `E` 中所有字符串（保持原 DICOM UID 字符串形式，不做数值改写），按 **Ordinal（UTF-8 字节码逐字节字典序，即 `StringComparer.Ordinal`）升序排序**。
  2. 将排序后的 UID 用单个 LF 字符 `"\n"`（U+000A，无 BOM）连接，**末尾不附加换行符**；UTF-8 编码为字节序列（空集不会产生此计算，因已拒绝空集）。
  3. 计算该字节序列的 SHA-256，输出 **64 位小写十六进制字符串**。
- 同一 `expectedSetSha256` 计算函数用于：`close` 冻结、SC Intent 集合哈希（Intent 的 `sopSetSha256` 若为其 `sopInstanceUids` 子集，则**同样用该子集排序 LF 拼接的哈希**，避免“子集哈希与全集哈希混用”）、N-ACTION 到达时集合相等性核对（直接比对排序后 SOPInstanceUID 列表及集合哈希双校验，并逐项核对 SOPClassUID 映射）。
- `close` 之后产生的 `StudyTransferClosed` 事件（PG Outbox 同事务写入）Payload 严格符合 `contracts/json-schema/v1/study-transfer-closed.schema.json`：
  - `eventId`（uuid）、`occurredAt`（RFC 3339 UTC）、`tenantId`（uuid）、`gatewayId`（uuid）、`studyInstanceUid`（string）、`transferSessionId`（uuid）、`batchIds`（uuid 数组，Ordinal 排序）、`expectedSopCount`（int）、`expectedSetSha256`（64 hex）、`schemaVersion`（`"1.0"`）。
  - 再次强调：消费者看到该事件只代表“某 Gateway 的一个传输会话已关闭并冻结期望集合”，不代表 DICOM 标准 Study 完整，也不代表云端已经收到了全部字节（在途项在 close 前已完成接收或已被拒，`Failed` 声明项可能缺字节，缺项将由后续状态体现并阻止 `ManifestFinalized`）。

---

## 7. 元数据索引、Device 投影与正交状态推进

### 7.1 事件与索引流程

- `TX2` 提交时写入 Outbox 事件 `InstanceObjectStored`（`schemaVersion="1.0"`），Payload 字段：`eventId`、`occurredAt`、`tenantId`、`gatewayId`、`sessionId`、`batchId`、`instanceRecordId`、`objectId`、`storageProfileId`、`sopInstanceUid`、`sopClassUid`、`studyInstanceUid`、`sha256`、`byteSize`、`objectVersionId`、`schemaVersion`。
  - 注意：Outbox Payload **不含 PatientName/PatientID 等 PHI 字段**（PHI 在中心库 `dicom_meta` 加密/受控表中由索引 Worker 解析落库并受 RLS 保护；Outbox 行虽也受 RLS 与权限保护，但保持最小化原则，只传定位引用与哈希）。
- `WorkerHost` 的 `DicomMetadata` 消费者处理 `InstanceObjectStored`：
  1. 验证 Envelope `tenantId` 与 `instanceRecordId` 对应行 `tenant_id` 一致（不一致写安全审计并丢弃进 DLQ）。
  2. 在 DB 事务内写 Inbox（幂等）；查 `IngestionInstance` 确认当前 `objectStatus='Available'`（若已因后续冲突处置改变状态则按当前状态处理，绝不把已隔离对象标 `Indexed`）。
  3. 校验 BYOS 对象（读取对象或校验上传暂存元数据与对象版本一致；MVP 基线为确保 Storage Level 2 与索引完全一致，**索引 Worker 直接从 BYOS 读取该版本对象并流式解析标签**，增加一次内网读取换取强一致性，性能在 NFR-01 30s 指标下验证）→ 流式提取公共索引标签（见 7.2）并关联/更新 `study_index`、`series_index`、`instance_index`、`device_index`。
  4. 同 `ingestion` 模块协作通过 `Ingestion.Application` 命令接口在**同一物理事务**中更新 `ingestion_instance.index_status = 'Indexed'` 与 `dicom_meta.instance_index` 写入 + Inbox 完成标记一起提交（因为共享同一 `CloudVnaDbContext` 与数据库，跨模块 Application 调用在调用方已开启的事务中通过 `IDbContextTransaction` 共享连接执行，满足“不跨模块直接改表”——即 `DicomMetadata` 只写 `dicom_meta` 表，`Ingestion` 状态更新调用 `Ingestion` 自己的仓储接口写 `ingestion` 表）。若解析失败：事务回滚 Inbox 外记录失败次数，达到重试上限后将 `index_status` 置 `Failed` 并告警（不阻塞其他实例索引；该实例因未 `Indexed` 自动对检索/WADO 不可见，也阻止 `ManifestFinalized`）。

### 7.2 索引字段与 Device 规则

| 表 | 主键/唯一约束 | 索引标签来源（DICOM Tag）与说明 |
|---|---|---|
| `study_index` | 唯一 `(tenant_id, study_instance_uid)` | Study Instance UID `(0020,000D)`；Study ID `(0020,0010)`、Accession Number `(0008,0050)`、Study Date `(0008,0020)`、Study Time `(0008,0030)`、Study Description `(0008,1030)`、Patient Name `(0010,0010)`、Patient ID `(0010,0020)`、Patient Birth Date `(0010,0030)`、Patient Sex `(0010,0040)`（仅按需列存储）、Referring Physician Name `(0008,0090)`、Modalities In Study（派生聚合）、Instance/Series 计数（由实例事务聚合维护，不依赖 pre-count）、机构名 `InstitutionName (0008,0080)`（仅元数据展示，**不作租户依据**） |
| `series_index` | 唯一 `(tenant_id, series_instance_uid)`，外键指向同 `tenant_id` Study | Series Instance UID `(0020,000E)`、Series Number `(0020,0011)`、Modality `(0008,0060)`、Series Description `(0008,103E)`、Protocol Name `(0018,1030)`、Body Part Examined `(0018,0015)`、Laterality `(0020,0062)`、Manufacturer `(0008,0070)`、Manufacturer Model Name `(0008,1090)`、Station Name `(0008,1010)`；Instance Count、首末实例时间 |
| `instance_index` | 唯一 `(tenant_id, sop_instance_uid)`，外键同 `tenant_id` Series/Study | SOP Instance UID `(0008,0018)`、SOP Class UID `(0008,0016)`、Instance Number `(0020,0013)`、Content Date/Time `(0008,0023)/(0008,0033)`、Number of Frames `(0028,0008)`、Rows/Columns `(0028,0010)/(0028,0011)`、`ingestion_instance` 关联引用与 `object_id`、选中可用对象版本与哈希（用于授权 WADO/Q/R 读取时直接定位） |
| `device_index` | 唯一 `(tenant_id, device_fingerprint_hash)`（按规则规范化字段计算哈希） | 设备标识来源：Manufacturer `(0008,0070)`、Manufacturer Model Name `(0008,1090)`、Device Serial Number `(0018,1000)`、Station Name `(0008,1010)`、Institution Name `(0008,0080)`、AETitle（若设备写入 `(0008,0054)`/`(0018,...)` 不作认证，仅索引展示）。同一设备序列号/站名多字段规范化生成内部 `deviceId`，聚合其产生过的 Study 数/最近 Study Date/模态集合，供 M5 Device Search 快速查询（**Device Search 只查 PG `device_index`，绝不扫描 BYOS Bucket**） |

- **PHI 存储与索引保护**：`PatientName`、`PatientID` 等属 PHI 的列只在 `dicom_meta` 中受 RLS 与列级加密/最小权限保护（磁盘/TDE 或托管 PG 加密 + 应用列级可选加密，M2 安全基线确定；PatientName 检索如支持按全名搜索需权衡加密与索引，V1.0 门户检索默认按 StudyDate/Modality/AccessionNumber/受控 PatientID 精确查询，PatientName 模糊检索若启用需专用脱敏/安全方案并经评审）。
- **重复 Study/Series 更新并发**：多个实例并发索引同一 Study 时通过 `(tenant_id, study_instance_uid)` 唯一约束 + `INSERT ... ON CONFLICT DO UPDATE`（仅更新非空字段/计数或行锁聚合）避免插入冲突与计数漂移；计数修正由定期对账 Job 用 `COUNT(*)` 精确重算校准。

### 7.3 正交状态推进表（单一事实来源）

| 对象/实例事实 | 状态字段与取值 | 允许的迁移 | 禁止的捷径 |
|---|---|---|---|
| BYOS 对象接收与校验 | `objectStatus`：`Receiving` → `Verifying`（流式写后校验中，可作为瞬态） → `Available`；异常分支 `Failed`；冲突分支 `ConflictQuarantined` | 只有阶段③事务提交成功才进入 `Available`；`Failed` 可在重试时回到 `Receiving`（复用租约）；`ConflictQuarantined` 不得自动回到 `Available`（需受控人工处置新建记录） | 不允许未经哈希与 PS3.10 校验直接置 `Available` |
| 元数据索引 | `indexStatus`：`Pending` → `Indexed`；失败重试耗尽 → `Failed`（修复数据/重放 DLQ 后可从 `Failed` → `Pending` 重试） | 进入 `Indexed` 时强制前置条件 `objectStatus == Available`（CHECK/触发器或同事务校验） | 不允许先 `Indexed` 再写 BYOS，不允许对 `ConflictQuarantined` 建可检索索引 |
| SC 承诺投影 | `commitmentStatus`：`NotRequested` → `Requested`（N-ACTION 成功受理） → `Verifying`（后台校验中） → `Committed` 或 `Failed` | 由 SC 模块基于真实验证结果发事件，`Ingestion` 消费更新；**`Committed` 的实例级云端状态表示 SCP 已完成承诺验证并纳入对应结果**（Gateway 本地的“已承诺”状态另由 N-EVENT-REPORT 驱动，两者作用域不同、不得混写） | 严禁在 `UploadReceipt`、会话 `close` 或 HTTP GET 镜像后直接把 `commitmentStatus` 改成 `Committed` |
| 检索可见性 | 计算属性，非存储字段：`objectStatus == Available && indexStatus == Indexed` | 所有 QIDO、WADO、门户检索、下载、Q/R 强制带此过滤（SQL `JOIN`/条件双重保证） | 不允许为调试方便在 API 加 `includeUnverified=true` 对普通用户开放（仅内部诊断视图可显示隔离记录但不可下载像素） |

---

## 8. PG Outbox/Inbox 可靠投递、DLQ 与对账

### 8.1 Outbox 领取与退避参数

- 表：`events.outbox`（结构见 PRD 9.1）。领取 SQL 语义：在短事务内 `SELECT ... WHERE status IN ('Pending','Failed') AND available_at <= now() AND (locked_until IS NULL OR locked_until < now()) ORDER BY available_at, occurred_at LIMIT @batch FOR UPDATE SKIP LOCKED`，更新 `status='Locked'`（或用 `locked_until` 判断，保持 `status` 枚举稳定为 `Pending/Dispatched/Failed/DeadLetter` 更简单：`Pending`/`Failed` 均可领取，锁由 `locked_by`/`locked_until` 字段表达），`locked_until = now() + leaseDuration`（默认 30s），提交领取事务后由 Worker 在事务外执行内部 Handler（索引等 Handler 自身再开业务事务并写 Inbox）。
- 完成与重试：
  - Handler 成功 → 更新 Outbox `status='Dispatched'`、`locked_until=NULL`（`Dispatched` 行定期归档/清理，默认保留 7 天审计窗口，已归档至分区/历史表便于排查）。
  - Handler 失败 → `attempt_count + 1`、`locked_until=NULL`、`available_at = now() + backoff(attempt_count)`，退避序列带 ±20% 抖动：建议基准 `5s, 15s, 45s, 2m, 5m, 15m`（封顶 15m）；超过 `maxAttempts`（默认 8 次或按事件类型配置，SC 通知重试独立走自己的 `notificationStatus` 策略）则 `status='DeadLetter'` 并触发告警。
- DLQ 重放：仅 `Platform Admin`（平台级且需 `PlatformTenantContext` 工单审计）或授权运维角色可调用 `POST /api/v1/admin/dlq/{eventId}/replay`（`ApiHost` 或内部运维端点，挂载策略在部署层限制内网可达）；重放将状态重置 `Pending`、`attempt_count=0`、写审计（含重放原因），Inbox 保证已消费过的事件重放不会重复执行业务副作用（若重放目的是修复因数据异常跳过的处理，重放工具提供显式 `forceReprocess` 标志并强制审计，仅限运维流程使用）。
- Inbox 清理：保留期必须 ≥ 业务可能重放的最大窗口（默认 ≥ 30 天）；清理过期 Inbox 时确保对应 Outbox 早已 `Dispatched` 并归档，避免“Outbox 重发但 Inbox 已删”导致重复副作用。

### 8.2 对账（Reconciliation）三类任务

1. **上传会话对账（高频，Worker 每 5 分钟）**：扫描 `Open` 且 `lastActivityAt` 超过阈值（如 30 分钟）或租约过期的 `Receiving` 实例：核对 `lease_expires_at`，过期则标记 `Failed`（`failure_code=ING_UPLOAD_LEASE_EXPIRED`）释放配额预留，使后续重传可干净执行；同时核对 BYOS 中对应 `objectId` 是否已存在完整对象且 DB 未引用，超过宽限期则清理或标记孤儿。
2. **BYOS ↔ PG 双向对账（周期任务，低频 + 抽样）**：
   - DB → BYOS：对所有 `Available` 对象（先增量后周期全量）执行 `HeadObject`（按记录的 `objectVersionId`）验证存在、大小一致、（SSE-C/特殊模式外）可读取；失败计数告警，连续确认失败的对象进入受控保护流程（**在 BYOS 短暂故障期间不能把网络抖动误判为对象丢失**——要求连续 N 次（默认 3 次，跨 ≥ 15 分钟）确认 404/NoSuchVersion 才标数据缺失 P1 告警并阻断其检索暴露，5xx 只标临时不可用重试）。
   - BYOS → DB：分页列举各 Bucket 受管前缀 `tenants/{tenantId}/objects/` 下对象（在 Hospital 配置允许 List 权限时执行；若无 List 权限则降级为仅 DB→BYOS 对账并在 DCS/运维手册说明），与 `storage_object` 引用比对生成 Orphan 清单。
3. **索引与 Manifest 对账**：核对 `objectStatus='Available'` 但 `indexStatus='Failed'` 超阈值的对象清单、已 `close` 超过时间阈值仍处于 `TransferClosed` 的会话与 Manifest 状态计数一致性（`expectedSopCount` 与冻结项数量、`Committed` 成功计数等由 SQL 聚合实时核对，不信缓存数字）。

### 8.3 配额与用量一致性

- 配额计数维度：`tenant.storage_used_bytes`（已 `Available` 物理对象逻辑字节汇总，若内容复用同一 `StorageObject` 则按物理去重或逻辑配额口径在 Profile/租户策略中固定一种，V1.0 固定**逻辑字节口径：按有效 `Available` 的 `IngestionInstance` 唯一 `(tenant_id, object_id)` 去重汇总**）+ `reserved_bytes`（阶段①预登记 `byteSize` 预留）。
- 阶段①预留配额：`used + reserved + newByteSize <= quotaBytes`，超额返回 `403 QUOTA_EXCEEDED`；阶段③提交后把预留转为已用；失败/关闭会话未传项的超额预留由会话对账释放（`closedBatchIds` 关闭后未上传的声明项预留自动释放——只对实际 `Receiving` 项预留，纯 `transfer_batch_item` 声明只记声明字节不锁配额，避免声明大量未传项锁死配额）。
- 物理删除完成后才扣减 `used`；索引删除或软删除 `PendingDeletion` 宽限期内仍计物理占用配额（防止宽限期内删了又传打爆存储）。

---

## 9. 安全、可观测、测试与验收

### 9.1 安全与隐私检查清单

- mTLS 证书校验在 `IngestionHost` 内强制完成，不信任外部请求头；`X-Forwarded-For` 仅记录为网络审计辅助，从不参与 Tenant 判定。
- 上传流式接口禁用 ASP.NET Core 默认的大模型自动缓冲到磁盘/内存（显式 `HttpContext.Request.Body` 流式读取，配置 `RequestSizeLimit` 与 `MultipartBodyLengthLimit` 上限、连接 `RequestHeadersTimeout`/`MinRequestBodyDataRate` 防慢速攻击——Slowloris 最小速率阈值在 LAN/VPN 正常医院带宽下设定合理下限并压测不误杀）。
- 实例上传 Body 不是 ZIP/压缩炸弹，PS3.10 解析器使用白名单标签读取与嵌套深度限制（最大 SQ 嵌套深度建议 32、单属性最大长度上限保护，防畸形 dataset 导致解析器 OOM 或无限循环——`TC-ING-010` 扩展畸形 fuzz 样本测试）。
- 所有日志只记内部 ID（`instanceRecordId`、`sessionId`、`tenantId`）、`correlationId`、错误码与字节数/耗时；**严禁记录解析出的 `PatientName`、`PatientID` 或完整 dataset dump**。`TC-SEC-003` 自动抓取测试期间 stdout/stderr/结构化日志并扫描合成 PHI 标记串（如 `SYNTHETIC_PATIENT_XYZ`），命中即失败。

### 9.2 入库与索引监控指标（低基数 Label）

| 指标名 | 类型 | Label（严格白名单） | 告警建议阈值（可调） |
|---|---|---|---|
| `cvna_ingest_put_requests_total` | Counter | `host`、`result_class`（`2xx`/`4xx`/`5xx`）、`code`（稳定错误码） | 5xx 比例 5 分钟内 > 2% 告警 |
| `cvna_ingest_put_duration_seconds` | Histogram | `host` | 视大小桶分析，不设全局一刀切告警 |
| `cvna_ingest_bytes_total` | Counter | `host`、`provider_type`（S3） | 吞吐基线骤降告警 |
| `cvna_ingest_inprogress_receiving` | Gauge | `host`（聚合） | 大量 `Receiving` 超租约告警 |
| `cvna_outbox_pending_count` / `cvna_outbox_oldest_pending_seconds` | Gauge | `event_type`（低基数固定枚举） | 最老 `InstanceObjectStored` 超 60s 告警 |
| `cvna_index_lag_seconds` | Histogram | `host`（分桶观测 p95/p99） | p95 > 30s 持续 10 分钟告警 |
| `cvna_ingest_conflicts_total` | Counter | `host` | > 0 进入值班通知（业务冲突排查） |
| `cvna_dlq_messages` | Gauge | `consumer_name`（固定内部常量） | > 0 持续 5 分钟告警 |

### 9.3 测试矩阵与里程碑验收（M3）

| 测试域 | 用例范围（详见 [02](dev/02_测试与验证总体计划.md)） | 核心覆盖 | 准出门槛 |
|---|---|---|---|
| Session/Batch/Idempotency | `TC-ING-001`~`TC-ING-005` | 创建会话/批次、幂等重放与同键不同体 409、UID 格式、清单校验 | 100% 通过 |
| PUT 流式与 Digest | `TC-ING-006`~`TC-ING-010` | 201/200、`Digest` 真实 RFC 9530 格式、大小/哈希/PS3.10/UID 校验、私有属性保留 | 100% 通过 |
| 幂等、冲突与关闭 | `TC-ING-011`~`TC-ING-014`、`TC-ING-022`~`TC-ING-024` | 同字节重放、不同字节 409 不覆盖、关闭后拒写与跨会话补传、413/503 Retry-After、close 互斥与并发线性化、`StudyTransferClosed` Schema 与字段 | 100% 通过 |
| 故障注入与恢复 | `TC-ING-015`~`TC-ING-021` | PG 故障、BYOS 失败、两阶段各点崩溃、Orphan GC 宽限期、Outbox/Inbox 幂等与 DLQ、BYOS 原字节 100% 一致 | 100% 通过；零已确认回执丢失 |
| 租户与日志安全 | `TC-MT-011`、`TC-MT-012`、`TC-MT-017`、`TC-MT-020`、`TC-SEC-003` | Gateway 上下文限制、Envelope 隔离、Profile 单租户归属、PHI 日志零泄漏 | 100% 通过 |
| NFR 与内存 | NFR-01（p95 ≤ 30s 索引）、NFR-02（≥ 150 MB/s，≥ 20 会话/100 PUT）、NFR-03（1 GiB RSS 增量 < 256 MiB） | 基准压测环境实测（方法见 [02](dev/02_测试与验证总体计划.md) 性能章节） | 全部达标并附原始数据与配置快照 |

M3 准出额外要求：

- `contracts/openapi/v1/ingestion-openapi-v1.json` 通过 OpenAPI 规范校验（如 Redocly/Swagger Parser），所有 4.2/4.3 节状态码、错误码、Header（`Digest`、`Idempotency-Key`、`Retry-After`）、`subCode` 与 Schema 完整声明；`contracts/json-schema/v1/study-transfer-closed.schema.json`、`contracts/json-schema/v1/instance-object-stored.schema.json`、`contracts/json-schema/v1/transfer-manifest.schema.json` 三个 Schema 各自通过 JSON Schema Draft 2020-12 校验器测试（正/反样本各 ≥ 10 例）。
- Gateway 真实 Connector（`XGW-005`/`XGW-006`）在独立进程/容器中完成端到端联调：含 PACS 模拟 `storescu` 推送 → Gateway Spool → HTTPS mTLS 上传 → 断网恢复重传 → 会话关闭 → 元数据索引可查，且普通 DICOM 转发目标同时配置时不受 Cloud VNA 故障影响（与 `XGW-012` 普通目标回归联测）。
- 输出 `M3` 全部规定文档（见 [03](dev/03_里程碑产物验证与输出文档规范.md) M3 节）并由指定签署角色签字，台账 10 项任务全部 `Done` 且无 P0/P1 缺陷。

### 9.4 逐条测试用例权威定义（`TC-ING-001`–`024` 与 `TC-MAN-001`–`012`）

以下两张表是 `TC-ING` 与 `TC-MAN` 两个编号族的**唯一步骤/预期权威定义**（9.3 汇总表负责分组映射，本节展开到每一条具体 ID）。[02](dev/02_测试与验证总体计划.md) 与 [03](dev/03_里程碑产物验证与输出文档规范.md) 仅索引引用本表，不重复维护第二份步骤。所有测试在真实 PostgreSQL 16（启用 RLS 非超级用户角色连接）与真实 S3 兼容存储（MinIO 必跑）上执行；故障注入用例允许在隔离测试命名空间通过代理/进程控制注入，禁止在测试替身（纯内存 Mock DB）上通过代替真实并发与事务测试。

#### 9.4.1 入库接口与故障恢复用例（`TC-ING-001`–`TC-ING-024`，M3 准出要求 100% 通过）

| 用例 ID | 场景与前置构造 | 执行步骤要点 | 必须满足的精确预期断言 | 层级 / 里程碑 |
|---|---|---|---|---|
| `TC-ING-001` | 合法 Gateway mTLS 证书已激活，创建会话 Body `{"gatewaySessionUid":"1.2.826...","studyInstanceUid":"1.2.840..."}` | `POST /transfer-sessions` 带 `Idempotency-Key`；随后以同键同体重放 3 次 | 首次 `201`，`status="Open"`、`expectedSopCount=0`；重放均 `200` 返回相同 `sessionId` 与同一行，数据库仅 1 个 Session | IT / M3 |
| `TC-ING-002` | `TC-ING-001` 会话 Open，构造合法 `batches` Body（声明 `batchUid`、`items` 含 `sopInstanceUid/sopClassUid/byteSize/sha256`） | 创建批次；同键重放；再提交同批次内重复 `sopInstanceUid` 的不同请求 | 正常创建 `201` 且冻结项记录 `transfer_batch_item` 生成；同键同体重放 `200`；单请求内或跨批重复 SOP 声明按契约规则处理（同 Session 重复 SOP UID 声明返回 `400 ING_DUPLICATE_SOP_IN_SESSION`，绝不产生期望集多算） | IT / M3 |
| `TC-ING-003` | 两个 Gateway A、B 属于同一 Tenant | A 用 `Idempotency-Key = K` 建 Session；A 再用 `K` 换不同 `studyInstanceUid`；B 用同一 `K` 建自己的 Session | 第二次 A 请求返回 `409` `IDEMPOTENCY_KEY_REUSED`（同键不同体）；B 的请求成功（幂等键作用域至少含 `tenant_id + principal_id + 端点`），且 A 不能通过响应看出 B 的资源 | IT / M3 |
| `TC-ING-004` | 构造 8 类非法 DICOM UID（含字母、长度 65、前导 `.`、尾部 `.`、连续 `..`、空串、纯数字无点以外的非法分隔、非数字字符） | 分别用于 `studyInstanceUid`、`sopInstanceUid`、路径 SOP UID 调用建会话/批次/PUT | 全部返回 `400` `code="ING_UID_INVALID"`，0 条业务行写入、0 个 BYOS 对象写入 | IT / M3 |
| `TC-ING-005` | 批次声明项 `byteSize` 为 `-1`、`0`、超单实例上限；`sha256` 含大写、长度 63、非 hex；Body 含未知字段 `tenantId` | 分别调用 `POST .../batches` | 全部按表返回 `400`（`ING_BATCH_ITEM_INVALID` 或参数校验码；携带 `tenantId` 返回 `400`），错误为 RFC 9457 Problem Details 且含 `code`/`correlationId`/`retryable` | IT+CT / M3 |
| `TC-ING-006` | 合法 Canonical Part 10 文件（含私有 Tag 块，文件 Meta Transfer Syntax 明确） | `PUT .../instances/{sop}` 带合法 `Digest: sha-256=:<base64-of-32B>:` 与 `Idempotency-Key` | `201` 返回 `UploadReceipt`：`objectStatus="Available"`、`indexStatus="Pending"`、`commitmentStatus="NotRequested"`、非空 `objectId`；BYOS Key 严格等于 `{profileKeyPrefix}tenants/{tenantId}/objects/{objectId}`，BYOS 字节与上传文件 byte-for-byte 一致 | IT / M3 |
| `TC-ING-007` | 已知摘要向量与合规上传后再次 PUT | ①校验测试库对规范文件计算 `Digest` 格式；②对 `TC-ING-006` 实例换一个新的 `Idempotency-Key` 重传完全相同字节；③在另一个新 Session 上传同字节同 SOP | `Digest` 正则 `^sha-256=:[A-Za-z0-9+/]{43}=:$`（32 字节 SHA-256 的标准 Base64 为 44 字符：43 个 Base64 字符 + 末尾 1 个 `=`，外层由 RFC 9530 sf-binary 的冒号包裹，总长 54 字符）校验正确，缺任一侧冒号、使用十六进制串或使用 MD5 均判格式错误；重传返回 `200` 且响应头 `X-CloudVNA-Idempotent-Replay: true`；跨会话同字节复用已有 `Available` 的同一 `object_id`（`StorageObject` 引用计数/业务实例映射正确，`IngestionInstance` 按 `(tenant_id, session_id, sop_instance_uid)` 各自归属正确，不重复写 BYOS 新物理对象、不重复发送同对象写入 Outbox） | IT / M3 |
| `TC-ING-008` | 真实 SOP 文件 A，但在 `Digest` 中放文件 B 的合法 Base64 SHA-256 | 执行流式 `PUT`（观察流式 `IncrementalHash` 与实际读取字节） | 返回 `400` `ING_DIGEST_MISMATCH`；Multipart 已 Abort（无完整未完成对象残留），实例记录非 `Available`（`object_status='Failed'` 并写 `failure_code`），原对象不受影响 | IT / M3 |
| `TC-ING-009` | `Digest` 为正确文件 A 的哈希，但声明项 `byteSize` 比文件 A 多 1 字节或少 1 字节 | 分别执行流式 `PUT`（测试流尾字节计数器准确性） | 均返回 `400` `ING_SIZE_MISMATCH`；Multipart Abort；响应与 DB 中绝不出现 `byteLength` 被谎报匹配的情况 | IT / M3 |
| `TC-ING-010` | ①非 PS3.10 文件（缺 File Meta 或前 128 字节 + `DICM` 非法）；②数据集中 SOPInstanceUID 与路径 `{sopInstanceUid}` 不一致；③SQ 嵌套深度 40 层的畸形样本、声明长度 4GiB 的超大私有 OB 属性头但流短截断 fuzz 样本 200 个 | 依次 `PUT` 并监控进程 RSS 与超时 | 分别返回 `400` `ING_NOT_PS310` 或 `ING_SOP_UID_MISMATCH` 或对应解析拒绝码；私有属性（正常样本内的非私有协议保留私有 Tag）在 BYOS 原字节中 100% 保留；200 个 fuzz 样本不导致进程崩溃、不导致 OOM（RSS 峰值符合流式上限）、不发生无限循环，解析器嵌套深度上限 32 生效 | IT+Fuzz / M3 |
| `TC-ING-011` | 正常上传链路，在网络代理层配置：当云端 TX2 已提交后、HTTP `201` 响应到达客户端前主动断开连接（对客户端表现为读超时） | Gateway 客户端首次收到超时后用相同业务键/幂等键重试 5 次 | 数据库始终只有 1 个 `Available` 实例记录指向同一 `object_id`，`Outbox` 中 `InstanceObjectStored` 对该业务事件仅 1 条；重试全部返回 `200` 与内容完全相同的 `UploadReceipt` | IT-Chaos / M3 |
| `TC-ING-012` | 同一 Tenant 内 SOPInstanceUID `S` 已成功上传字节 `A`（`Available`）。随后构造同 SOPInstanceUID 但修改了 `StudyDescription` 私有标签值导致字节变为 `B`（SHA-256 不同）的文件 | ①在同一 Session 上传 `B`；②另开一个新 Session 上传 `B` | 两次均返回 `409` `SOP_INSTANCE_CONFLICT`（`retryable=false`）；BYOS 中原 `A` 对象的 Key 与 SHA-256 完全不变；`StorageObject`/`IngestionInstance` 有效引用仍指向 `A`；冲突事件写入审计与冲突隔离记录（`ConflictQuarantined`），QIDO/WADO 仍只返回 `A` | IT / M3 |
| `TC-ING-013` | 某 Session 已成功 `close`（`status=Closed`），期望集含 SOP1；本地另有尚未上传的 SOP2 | ①向该已 `Closed` Session 新建 Batch；②向该 Session `PUT` 已在期望集的 SOP1 或新 SOP2；③新建 Session2 上传 SOP2 并 `close` | ①②均返回 `409` `SESSION_CLOSED`，冻结期望集与 `expectedSetSha256` 不变；③成功，新 Session 独立冻结其自身期望集，不污染已关闭 Session 的 Manifest 当前指针 | IT / M3 |
| `TC-ING-014` | ①声明并流式发送超过单实例上限（默认 2 GiB，测试配置可调小至 5 MiB 以便快速触发）的对象；②通过故障代理让 BYOS Multipart Complete 返回 503 或 PG 短暂不可用 | 执行 `PUT` 并检查所有响应头 | 超限返回 `413` `ING_INSTANCE_TOO_LARGE` 且连接流被妥善终止/清理、临时分块 Abort；服务暂不可用返回 `503` `SERVICE_UNAVAILABLE` 且 **100% 携带非空整数 `Retry-After` 头**与 JSON `retryable: true`，绝不返回 `201` | IT-Chaos / M3 |
| `TC-ING-015` | ①事务 TX1 开始前 PG 拒绝连接（代理 RST）；②TX1 内写 `Receiving` 后提交前注入 SQL 异常触发回滚 | 分别执行 `PUT` 并查询 DB 记录与 BYOS Multipart 列表 | 均返回 `503` + `Retry-After`；TX1 回滚后 `ingestion_instance` 无半残留 `Receiving` 行（若 PG 拒绝在语句前则无新行）；BYOS 未残留未完成 Multipart；恢复后 Gateway 重试返回 `201` | IT-Chaos / M3 |
| `TC-ING-016` | ①阶段②流式上传中途由客户端主动断开 TCP；②阶段② BYOS `UploadPart` 注入一次 HTTP 500 与一次网络超时 | 等待超过 `Receiving` 租约 TTL（测试缩短至 5s），Gateway 以同一业务键/相同 SOP 重新 `PUT` | 未完成 Multipart 被 Abort 或被生命周期/对账清理；过期的 `Receiving` 租约由对账/重试接管并**复用同一固定 `objectId`**（防止每次重试无限产生新孤儿对象 Key）；第二次完整上传成功返回 `201` 或首次未完成前状态正确可见；失败路径不产生 `Available` | IT-Chaos / M3 |
| `TC-ING-017` | 在 TX2 提交指令发往 PG 瞬间用 `pg_terminate_backend` 或代理 DROP 连接模拟“提交结果未知/宕机回滚” | 执行 `PUT`，随后重启/恢复 PG 并检查全表一致性，最后客户端重试 | 宕机期间客户端收不到 `201`（返回 `503` 或连接错误）；PG 恢复后 DB 中**不存在**只有 BYOS 引用而无 `StorageObject` 有效记录、或只有实例 `Available` 却无 Outbox 的半提交状态（数据库事务原子性保证要么全有要么全无）；若 BYOS 已 Complete 但 DB 无引用则对象处于“孤儿候选”清单且超宽限期前不被误删有效对象；客户端重传后返回 `201` 且字节 SHA-256 100% 一致 | IT-Chaos / M3 |
| `TC-ING-018` | 分别在 TX1 提交后、阶段② Multipart 上传 50% 时、TX2 开始前三个断点用 `SIGKILL -9` 强杀 `IngestionHost` 进程 | 杀进程后重启宿主（或由新的实例接管），Gateway 自动重试未完成上传，并跑孤儿对象对账扫描 | 被杀进程的未提交事务自动回滚、上传租约到期后释放；重试最终全部 `201`；所有 `Available` 对象都能在 BYOS 读到完整对象且 SHA-256 匹配；未引用完整对象均被对账识别为孤儿候选，宽限期（默认 ≥24h，测试配置缩短但断言逻辑一致）内不被物理删除，过期后由 GC 删除 | Chaos / M3 |
| `TC-ING-019` | Outbox 行写入后、消费者处理前杀掉 Worker 实例；恢复后向同一消费者的 Inbox 重放同一 `event_id` 共 5 次，并注入一条 Envelope `tenant_id` 与业务实体实际所属 `tenant_id` 不一致的事件 | 多 Worker 并发 `FOR UPDATE SKIP LOCKED` 消费恢复；检查索引队列任务数、业务索引更新次数与 DLQ | Outbox 消息不丢失；Inbox 按 `(consumer_name, event_id)` 去重，副作用（如索引任务创建、元数据写入）对同一 `event_id` **只发生 1 次**；Envelope `tenantId` 与加载实体归属不符时拒绝处理并直接进入 DLQ（不跨租户执行 `SET LOCAL` 业务写入），产生告警 | IT-Chaos / M3 |
| `TC-ING-020` | 准备 4 类 BYOS 对象：①无任何 DB 引用且创建时间超宽限期；②无 DB 引用但在宽限期内；③被 `Available` 引用但旧记录软删标记存在；④带法律保全标记对象关联的对象 | 以最小权限 GC 凭证运行孤儿 GC 任务；同时用上传凭证尝试直接 `DeleteObject` 对象① | 仅删除①；②③④ 0 删除；上传凭证执行 `DeleteObject` 返回权限拒绝（验证 IAM 策略未授上传/读取凭证删除权）；所有实际删除写审计（含对象 Key 哈希、`objectId`、字节数、判定依据） | IT / M3 |
| `TC-ING-021` | 混合 100 个 DICOM 文件（覆盖 Explicit VR LE、Implicit VR LE、JPEG Lossless 1.2.840.10008.1.2.4.70、含私有属性、含多值 SQ），在随机网络抖动/断网重连下多轮重试直至会话关闭 | 从 BYOS 按 `StorageObject` 记录逐一拉取对象流，与 Gateway Spool 落盘时的 Canonical Part 10 原始文件流做流式逐字节比对 | 100% 对象的 `byteLength` 与实际 SHA-256 与 Spool 规范原文件 **byte-for-byte 完全一致**（云端入库绝不重新序列化 DICOM 数据集）；所有重试上传的字节流不发生变化（Spool 生成一次后只读发送） | IT-E2E / M3 |
| `TC-ING-022` | 已建批次 B1、B2、B3 的 Session | ①`close` 同时传 `closedBatchIds` 与 `closeAllBatches:true`（或都不传）；②传 `closedBatchIds=[B1,B2]` 漏 B3；③传全 `[B1,B2,B3]` 关闭成功；④再次 `close` 传相同 `[B3,B1,B2]` 与传不同集合 `[B1]` | ①返回 `400`（参数互斥）；②返回 `409` `SESSION_CLOSE_CONFLICT`（`subCode="ING_UNCLOSED_BATCHES"`），Session 保持 `Open`；③返回 `200` `status="Closed"`，写入 `closedAt`、`expectedSopCount`、`expectedSetSha256`；④同集合乱序幂等返回 `200` 且关闭回执/冻结值不变，不同集合返回 `409`（`subCode="CLOSE_PARAMS_MISMATCH"`） | IT / M3 |
| `TC-ING-023` | ①Session 有 1 个实例已声明但仍在途 `PUT`（租约未过期，流上传至 30% 挂起）；②并发 20 个 `PUT` 与 1 个 `close` 同时竞争；③0 声明项的空 Session | 对①调用 `close`；随后让在途 `PUT` 完成并携同 `Idempotency-Key` 重试 `close`；②直接并发发 `close` 与 `PUT` 并统计成功集合；③调用 `close` | ①首次 `close` 返回 `409` `ING_SESSION_DRAINING`（`retryable=true` + `Retry-After` 头），Session **仍为 `Open`**；在途上传正常完成提交后，同键重试 `close` 返回 `200` 且该在途实例已计入冻结期望集；②所有在 `close` 线性化点之前未提交且之后到达的 `PUT` 要么全部在 `close` 前已提交并纳入期望集，要么收到 `409 SESSION_CLOSED` 不进入期望集（绝无“返回了 201 却不在冻结期望集”的实例）；③返回 `400` `ING_SESSION_EMPTY` | IT-Chaos / M3 |
| `TC-ING-024` | 构造 3 个批次共声明 10 个 SOP（其中 7 个上传成功，3 个仅声明未传/上传失败），SOP UID 顺序故意打乱且包含多段数字前缀差异（如 `1.2.3.10` 与 `1.2.3.2`） | 执行 `close` 后读取 PG Outbox 中 `StudyTransferClosed` 原始行与投递到消息消费者的反序列化对象，并用独立 Python 脚本重算哈希 | Outbox 行与业务写在同一事务提交（`close` 回滚时无 Outbox）；载荷符合 `study-transfer-closed.schema.json`（`additionalProperties: false`），`schemaVersion == "1.0"`，`batchIds` 含全部 3 个批次，**`expectedSopCount == 10`（含未上传项）**，`expectedSetSha256` 与独立脚本对 10 个 UID 按 **Ordinal（字典序）排序、单个 `\n` 连接、末尾无换行、UTF-8 编码**计算出的 SHA-256 小写 hex **100% 相等**（`1.2.3.10` 排在 `1.2.3.2` 之前）；消费者能解析为字符串数组而非单个拼接字符串 | IT+CT / M3 |

#### 9.4.2 Manifest 状态机与严格终结用例（`TC-MAN-001`–`TC-MAN-012`，M4 准出要求 100% 通过）

Manifest 模块代码位于 `src/modules/Manifest/*`，清单持久化表位于独立 schema（如 `manifest.transfer_manifest`），Manifest 文件写入该 Tenant 的 BYOS `StorageProfile`。以下测试中“SC 承诺成功”严格按 PRD §8.5/§8.7：实例 `objectStatus='Available'`、`indexStatus='Indexed'`、`commitmentStatus='Committed'` **且** 对应成功结果所在 SC 执行单 `notificationStatus='Reported'`。所有终结动作生成的不可变清单均写 BYOS 并在 DB 落 `sha256` 与 `revision` 乐观锁指针。

| 用例 ID | 场景与前置构造 | 执行步骤要点 | 必须满足的精确预期断言 | 层级 / 里程碑 |
|---|---|---|---|---|
| `TC-MAN-001` | 已上传部分实例的 `Open` Session（初始 `study_manifest` 当前状态 `TransferOpen`） | 执行 `close` 成功关闭；随后用相同参数重复 `close` 5 次 | 首次关闭后当前状态变为 `TransferClosed`（非任何最终态），`isFinal` 对应快照标记为非终态运行态；`StudyTransferClosed` Outbox 仅 1 条；重复关闭不修改 `closedAt`、不改变冻结 `expectedSopCount`/`expectedSetSha256`、不伪造 `ManifestFinalized` | IT / M4 |
| `TC-MAN-002` | Session 已 `TransferClosed`，120 个期望项中仅 60 个 SC 结果已冻结成功、60 个仍 `PendingValidation` | 触发 Manifest 快照聚合（定时或手动触发非终结快照构建） | 生成历史快照记录 `state=Snapshot`、`isFinal=false`，清单 JSON 中如实标注成功/待验证项；**DB 当前运行状态仍保持 `TransferClosed`**，当前指针可指向最新快照 revision 但绝不可带有 `ManifestFinalized` 或 `isFinal=true` 标志；BYOS 快照文件与 DB `sha256` 一致 | IT / M4 |
| `TC-MAN-003` | 120 个期望实例全部满足 `Available` + `Indexed` + `commitmentStatus=Committed` 且 `notificationStatus=Reported`，Session 为 `Closed` | 触发 `ManifestFinalized` 聚合，并在写 BYOS 成功后模拟进程即将提交指针前做一次故障演练（分两半：正常路径验证 + BYOS 写失败回滚路径验证） | 正常路径：生成唯一新 `revision` 终态 `ManifestFinalized`，`isFinal=true`、`isComplete=true`，不可变清单写入 BYOS，实拉 BYOS 文件计算 SHA-256 与 DB 记录 **100% 一致**；BYOS 写失败时：整个事务回滚，当前运行状态仍为 `TransferClosed`，DB 不出现指向不存在 BYOS 文件的 `ManifestFinalized` 指针 | IT-Chaos / M4 |
| `TC-MAN-004` | **120 期望 118 成功**（精确复现 Roadmap M4 指定反例）：120 个冻结期望 SOP 中 118 个全部满足 SC+索引+存储条件，第 119 个对象未 SC（`commitmentStatus != Committed`），第 120 个 `indexStatus` 仍为 `Pending` | 连续触发自动聚合 50 次 + 手动刷新聚合 20 次 | `ManifestFinalized` 状态记录产生次数 **= 0**；当前运行状态只能保持 `TransferClosed`（若未授权异常终结）或显式授权异常终结后的 `ClosedWithExceptions` 且 `isComplete=false`；`isComplete=true` 的记录数恒为 **0** | IT / M4 |
| `TC-MAN-005` | 分别单独构造三组 100% SC 成功但索引或存储状态不达标的场景：组 A 全部 `indexStatus=Indexing`；组 B 全部 `indexStatus=Failed`；组 C 某实例 BYOS 原对象被对账标记不可用导致 `objectStatus != Available` | 逐组触发聚合评估 | 三组均**绝不进入 `ManifestFinalized`**（0 次命中）；保持 `TransferClosed`；当组 A 后续全部索引变为 `Indexed` 后，下一次聚合立即推进为 `ManifestFinalized`（证明 SC 成功与索引解耦但清单定稿严格收口） | IT / M4 |
| `TC-MAN-006` | `TransferClosed` 状态下有缺失/失败项（如 100 期望仅 95 成功） | ①普通用户 / Auditor / 未授权角色调用异常终结 API；②授权 Tenant Admin 携带合法原因码与审批工单号（审批人与操作人不同人）调用 `ClosedWithExceptions` 终结 | ①返回 `403`（或防枚举 `404`），状态不变，写越权审计；②成功进入 `ClosedWithExceptions`，`isFinal=true`、`isComplete=false`，BYOS 清单 JSON 与 DB `sha256` 一致，JSON 内包含 `exceptionReasonCode`、`approvalTicketId`（或操作工单引用）、明确的成功项列表与未成功项（SOP UID）列表及各项原因，当前 DB 指针指向该新 `revision` | IT / M4 |
| `TC-MAN-007` | 模拟“补传/SC 请求业务重试预算耗尽”策略任务到期（配置的策略阈值达到），仍有 2 个实例失败 | 触发策略评估作业；同时验证云端 SC SCP 的长尾 N-EVENT-REPORT 通知重试本身不受此影响 | 若站点策略配置允许自动异常终结，则聚合结果为 `ClosedWithExceptions` 且 `isComplete=false`（绝不进入 `ManifestFinalized`）；若配置为保持人工确认，则维持 `TransferClosed` 并发出待处理告警。云端 `notificationStatus` 未达 `Reported` 的通知任务继续保持重试或已 `Reported` 原结论不变，**绝不因业务策略耗尽而把实例改为 `Committed`** | IT / M4 |
| `TC-MAN-008` | 某会话已产生终态 `ManifestFinalized`（revision `R`）或 `ClosedWithExceptions`（revision `R`） | ①在终态后注入迟到索引完成事件/重复 SC 结果事件；②通过新 TransferSession 补传缺失实例并推进新清单 revision | ①旧 `revision` 的 DB 行字段、BYOS 文件内容与 `sha256` 100% 不变（BYOS 对象 Key 以 revision/内容寻址，写入采用 `If-None-Match` 防覆盖条件）；②新清单生成 `revision > R` 的新版本记录，当前指针切到新版本；历史 revision 仍可通过版本列表查询读取且内容未变 | IT / M4 |
| `TC-MAN-009` | 120 个实例恰好全部满足 `ManifestFinalized` 条件的瞬间，同时并发投递 20 个聚合触发请求（Outbox 多消费者重复、API 手动触发 5 路、定时任务 14 路同时到达） | 用 20 线程并发屏障同时发起聚合事务（`SELECT ... FOR UPDATE` / 乐观锁 `revision` CAS） | 串行化后：若每次触发均基于最新快照独立成版，则 `revision` 严格单调递增且无重复号（无分叉、无唯一约束冲突导致的半成品指针）；若相同输入内容指纹去重，则同输入快照只产生 1 个新 revision，其余幂等返回已有 revision；最终当前指针指向的 BYOS 文件存在且哈希 100% 匹配，无 DB 指针悬空 | IT-Concurrency / M4 |
| `TC-MAN-010` | `transfer_batch_item` 声明 100 个 SOP，实际 `IngestionInstance` 仅存在 85 条（15 个声明了但从未开始 PUT） | 对 Session `close` 后检查冻结字段与 Manifest 清单内容，再检查剩余 85 个全部 SC 成功后的聚合结果 | `close` 冻结的 `expectedSopCount == 100`、`expectedSetSha256` 覆盖全部 100 个 SOP（含 15 个未建 `IngestionInstance` 行的 UID）；15 个缺失项在 Manifest 评估中计为缺失，绝不因“实例表查不到行”而被漏算分母——85/100 ≠ 100%，绝不 `ManifestFinalized` | IT / M4 |
| `TC-MAN-011` | 期望集中某 SOP `S` 存在历史有效版本 `V1`（`Available`，字节哈希 `H1`），随后尝试上传不同字节 `V2` 触发 `409 SOP_INSTANCE_CONFLICT` 进入冲突隔离记录 | 触发 Manifest 快照与终态评估（在 SC 对 `V1` 成功承诺后） | 清单中该 SOP 引用的 `objectId`、`sha256` 恒等于权威 `V1`（`H1`），绝不引用冲突隔离或未采用的 `V2` 对象；冲突隔离记录只作为审计/告警数据存在，不改变冻结期望 SOP 集合，也不把未经承诺的对象标为成功 | IT / M4 |
| `TC-MAN-012` | 两个不同 Tenant T1、T2 各有已生成清单 revision；普通用户、Auditor、跨 Gateway 证书分别尝试读取 T2 的清单元数据与 BYOS 清单文件下载凭证 | 通过 API 越权查询/下载；下载合法授权范围内的清单 JSON 并用 `transfer-manifest.schema.json` 与 JSON Schema Draft 2020-12 校验器校验 | 跨租户访问 100% 返回 `404` 且 0 字段泄漏、审计 100% 记录；T2 清单文件写入在 T2 的 BYOS `StorageProfile` 与 Key 前缀下，T1 凭证 IAM 直接访问被拒；合法清单 JSON 100% 通过 Schema 校验（含 `additionalProperties` 约束、必填 `schemaVersion/state/isFinal/isComplete/expectedSopCount/expectedSetSha256/revision` 与实例条目结构） | IT+CT+Sec / M4 |

---

## 附录 A：旧草案接口映射（与 PRD 附录 A 一致）

| 旧写法 | 本基线路径 | 备注 |
|---|---|---|
| `/api/v1/gateway/sessions` | `POST /api/v1/gateway/transfer-sessions` | 会话资源 |
| 无 session 的 `/batches/{batchId}/instances/{uid}` | `/api/v1/gateway/transfer-sessions/{sessionId}/batches/{batchId}/instances/{sopInstanceUid}` | 双层级归属校验 |
| `POST .../close` 仅传单个 `batchId` | Body 传 `closedBatchIds`（全集）或 `closeAllBatches: true` | 互斥校验 + 空会话拒绝 |
| `IngestReceipt` | `UploadReceipt` | 明确只代表云端存储与校验成功，非 SC 承诺 |
| `Delivered` 代表已归档 | 通用 Delivery 投递完成只代表 HTTPS 传输完成 | 本地 `Committed` 仅由 N-EVENT-REPORT 驱动 |

## 附录 B：参考标准

- RFC 9530（HTTP Digest Fields，`Digest: sha-256=:<base64>:` Structured Field Byte Sequence）：<https://www.rfc-editor.org/rfc/rfc9530>
- RFC 9457（Problem Details for HTTP APIs）：<https://www.rfc-editor.org/rfc/rfc9457>
- DICOM PS3.5（数据元素与 UID/私有属性结构）、PS3.10（Media Storage 与 Part 10 文件格式/File Meta）：<https://dicom.nema.org/medical/dicom/current/output/chtml/part05/chapter_7.html>、<https://dicom.nema.org/medical/dicom/current/output/chtml/part10/chapter_7.html>
- DICOM PS3.4 Annex J（Storage Commitment，详见 [SC 专项](CloudVNA_Storage_Commitment_Design_V1.2.0.md)）。


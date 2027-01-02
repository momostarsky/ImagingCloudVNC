# M1 准入评审 `E1`（已举行并签署：`Pass`）

- 文档版本：`V1.0.0`
- 评审日期：`2026-12-31`
- 评审基线 commit：`c4a51f590683b81ef96bd566c832e36ebc5db090`（X0 评审合入后的 `main`）
- 关联 CR：`CR-Gate-2026-0001`（`docs/changes/CR-Gate-2026-0001.md`，`Approved`）
- 证据环境：**本地等价环境（`LOCAL_EQUIVALENT_NOT_AWS`）**，不是真实 AWS

## 1. 结论与阶段状态

| 字段 | 值 |
|---|---|
| gateId | `E1` |
| gateConclusion | `Pass` |
| milestone | `M1` |
| milestoneStageAfter | `执行中` |
| GateDone(1) | `0`（`X1` 尚未评审） |
| 全路线门禁节点通过数 | `3 / 20 = 15%`（`E0`、`X0`、`E1`） |
| 证据目录 | `docs/verification/artifacts/m1/e1/` |

## 2. E1 前置条件核对表（按 CR-Gate-2026-0001 调整后口径）

- [x] **E1-1 `X0 = Pass`**：`docs/verification/m0-gate-review.md#x0-signoff` 已签署，`GateDone(0)=1`。
- [x] **E1-2 正式 CR 批准**：`CR-Gate-2026-0001` 已按个人开发者角色帽权签署 `Approved`，明确本地替代仅用于 M1 开发/测试期、真实 AWS 保留为生产发布前强制验证（`R-022`）。
- [x] **E1-3 S3 等价资源**：两个独立 MinIO 实例（`minio/minio:RELEASE.2025-07-23T15-54-02Z`）分别提供 `cvna-e1-primary`、`cvna-e1-secondary`，独立数据目录/端口/凭据，Bucket Versioning 均 `Enabled`。
- [x] **E1-4 IAM 等价隔离**：两实例独立根凭据；跨实例凭据访问对方 Bucket 均返回 `403`（2/2 拒绝，拒绝率 100%）；无真实 AWS 长期密钥，运行期凭据仅内存/临时目录（600），未写入 Git 或日志。
- [x] **E1-5 KMS 等价信封密钥源**：本地 AES-256-GCM 信封密钥源（运行期 32 字节 KEK，仅内存，AAD 绑定）验证：密文不含明文标记 `true`、AAD 认证成功、密文篡改被拒 `true`、回环一致 `true`；原 03 条款允许“合规信封密钥源”。
- [x] **E1-6 预算与清理策略**：本地容器/临时数据无云费用；探针 `finally` 自动删除容器与临时目录；运维/SRE 负责人已在 CR 审批栏确认；真实 AWS 采购与补证在预算具备后执行。

## 3. 证据清单

| 证据 | 路径 | 核验点 |
|---|---|---|
| 探针程序 | `scripts/probe-e1-local-equivalent.py` | 双独立 MinIO 实例、版本化、跨凭据拒绝、信封加密/篡改检测、脱敏输出、自动清理 |
| 探针结果 JSON | `docs/verification/artifacts/m1/e1/e1-local-equivalent-probe.json` | `environment=LOCAL_EQUIVALENT_NOT_AWS`、`crossCredentialDeniedCount=2`、`passed=true`、`secretsLogged=false` |
| 探针运行日志 | `docs/verification/artifacts/m1/e1/e1-local-equivalent-probe.log` | 命令、退出码 0、JSON SHA-256、完整脱敏输出 |

### 3.1 探针核心结果摘要（脱敏）

| 检查 | 结果 |
|---|---|
| MinIO 镜像 | `minio/minio:RELEASE.2025-07-23T15-54-02Z` |
| 双 Bucket 版本化 | `cvna-e1-primary` = Enabled；`cvna-e1-secondary` = Enabled |
| 跨实例凭据访问 | primary←other 403；secondary←other 403（2/2 拒绝） |
| 信封加密 | Put/Get/Head = 200；密文 SHA-256 `71124d1d...`；明文标记缺失 `true`；篡改拒绝 `true`；回环一致 `true` |
| Secret 泄漏 | `secretsLogged=false`；JSON 不含账号/口令/KEK |
| 综合 | `passed=true`，exitCode 0 |

## 4. 限制与遗留（不掩盖）

1. 本证据为 MinIO/本地信封密钥源的**本地等价环境**，不得在任何报告、矩阵或门户中表述为“已通过真实 AWS 验证”。
2. 真实 AWS S3 双桶 + 独立 IAM + 云 KMS 实测仍为生产发布前强制项，已登记 `docs/dev/07_风险登记与ADR关闭计划.md` `R-022`（`Open`）；预算具备后须重跑 M1 双后端契约矩阵并补证，未补证不得宣称生产就绪。
3. `X1` 仍未评审（`GateDone(1)=0`）；M1 业务编码自本评审通过后可按 `docs/dev/08` 启动，首个任务 `CVNA-M1-T01-S01`。

## 5. 签署（个人开发者角色帽权模式）

> 个人开发者模式声明：签署均由同一自然人 `Hansen` 按角色帽权分别作出（[04 §4.2](../dev/04_工作台账与任务分解.md)），不虚构第二评审人或外部角色代签。

| 签署角色 | 姓名 | 结论 | 日期 | 声明 |
|---|---|---|---|---|
| 架构负责人（R01） | `Hansen` | [x] `Pass` | 2026-12-31 | 无架构红线降级；Provider 抽象与 E1 前置满足 |
| 产品负责人（R02） | `Hansen` | [x] `Pass` | 2026-12-31 | M1 范围不缩减；本地替代不构成功能豁免 |
| QA 负责人（R25） | `Hansen` | [x] `Pass` | 2026-12-31 | 证据标注诚实；真实 AWS 补证登记 R-022 |
| 安全负责人（R08） | `Hansen` | [x] `Pass` | 2026-12-31 | 隔离/加密/Secret/防越权红线保持；跨凭据 403 2/2 |
| 运维/SRE 负责人（R20，E1 验收主责） | `Hansen` | [x] `Pass` | 2026-12-31 | 清理策略与本地资源无云费用已确认 |
| 存储验收角色（R04） | `Hansen` | [x] `Pass` | 2026-12-31 | MinIO 双实例与本地信封密钥源满足 M1 开发验收 |

> 虚拟签署禁令：以上为真实签署行（已由本人以个人开发者模式确认）；不虚构其他评审人。

---

# M1 准出评审 `X1`（已举行并签署：`Pass`）<a id="x1-signoff"></a>

- 文档版本：`V1.0.0`
- 评审日期：`2027-01-02`
- 评审基线：工作树基于 commit `b84a09e90d7da40a667c3180efae37575d99284f`（当前分支 `feat/m1-t05-s01-encryption-contracts`，未提交工作树含 M1 全部实现与证据）
- 关联 CR：`CR-Gate-2026-0001`（`Approved`，M1 开发/测试期以本地等价环境替代真实 AWS/KMS，真实 AWS 保留为生产发布前强制补证 `R-022` Open）
- 证据环境：**本地等价环境（`LOCAL_EQUIVALENT_NOT_AWS`）**；真实 AWS S3 未执行（[aws-s3-request-evidence.json](artifacts/m1/aws-s3-request-evidence.json) `status=NOT_EXECUTED`）

## 1. 结论与阶段状态

| 字段 | 值 |
|---|---|
| gateId | `X1` |
| gateConclusion | `Pass`（按 `CR-Gate-2026-0001` 本地等价口径；真实 AWS 补证 `R-022` Open） |
| milestone | `M1` |
| milestoneStageAfter | `通过(Pass)` |
| GateDone(1) | `1` |
| 全路线门禁节点通过数 | `4 / 20 = 20%`（`E0`、`X0`、`E1`、`X1`） |
| 证据目录 | `docs/verification/artifacts/m1/`（`SHA256SUMS`、`manifest/`、`test-results/test-summary.json`、`chaos/`、`security/`、`perf/`、`e1/`） |

## 2. X1 准出核对表（按 `03` §4.2 ④ 与 `CR-Gate-2026-0001` 调整口径）

- [x] **X1-1 前置 `E1`**：`E1 = Pass` 留档（[#e1-signoff](#e1-signoff)）；本地等价双独立 MinIO 实例/独立凭据/跨凭据 403 2/2（E1 探针）与本任务 T10-S01 跨租户 8/8 拒绝一致；本地信封密钥源实测通过；凭据仅运行期注入、探针/日志 `secretsLogged=false`；真实 AWS 双桶与云 KMS 登记 `R-022` Open（未以 MinIO 结果冒充 AWS）。
- [x] **X1-2 M1 10 项主任务全部 `Done`**：`CVNA-M1-T01`–`CVNA-M1-T10` 全部 `Done`/`100%`，34/34 子任务 `Done`；无跨里程碑越权合入（M2 业务代码未合入）。
- [x] **X1-3 TC-STO-001–018 与 TC-MT-020**：按 `CR-Gate-2026-0001` 以本地等价环境 100% 通过（`Must` 无 Skip），逐项映射见 [m1-byos-contract-matrix.md](m1-byos-contract-matrix.md) §3 与 [test-summary.json](artifacts/m1/test-results/test-summary.json)（19/19 `Pass`，`LOCAL_EQUIVALENT_NOT_AWS`）；真实 AWS 双后端复跑作为生产发布前强制补证（`R-022` Open）。
- [x] **X1-4 量化阈值**：跨租户 IAM 拒绝率 `8/8=100%`、非法前缀拒绝 100%、ETag 误作 SHA-256 代码路径 0 命中、加密密文不含 `SYNTHETIC_PATIENT_XYZ`、1 GiB 流式 RSS 增量 `37.91 MiB`（单并发）/`57.53 MiB`（10 并发）< 256 MiB（[s3-streaming-rss.csv](artifacts/m1/perf/s3-streaming-rss.csv)）、Orphan GC 误删数 0 且 dry-run/实跑一致（[orphan-gc-reconciliation.csv](artifacts/m1/chaos/orphan-gc-reconciliation.csv)）。
- [x] **X1-5 双后端差异矩阵**：[m1-byos-contract-matrix.md](m1-byos-contract-matrix.md) 已记录 MinIO 与真实 AWS S3 在版本 ID、ETag/Multipart ETag、SSE-KMS 加密头、条件写上的差异与适配策略；明确标注 MinIO 为 `LOCAL_EQUIVALENT_NOT_AWS`、真实 AWS `NotExecuted`，`R-022` Open。
- [x] **X1-6 G2–G7 通用底线**：DoD/覆盖率/测试（单元 265、架构 52、RLS 53、S3 契约 40、X0 回归 12/0）、P0/P1=0、P2 限制书面记录（真实 AWS 补证 `R-022`；非编写者人工 BYOS 开通演练 `TC-OPS-001` 待安排）、Evidence Manifest（[m1-evidence-manifest.json](m1-evidence-manifest.json) 与 `manifest/` 11 批次）与 `SHA256SUMS`（`4ab3673f0da1e7ead7b444a99f882b6416c92d7a47fd0c60b7c4cee8ef5688e1`）可复核、无伪造、签署见 §4。

## 3. 证据清单

| 证据 | 路径 | 核验点 |
|---|---|---|
| 证据清单 | [m1-evidence-manifest.json](m1-evidence-manifest.json) | 基线 commit、环境、11 批次 manifest 文件计数与 SHA-256 |
| 哈希清单 | [SHA256SUMS](artifacts/m1/SHA256SUMS) | 390 个证据/报告/手册文件逐文件 SHA-256，可 `sha256sum -c` 复核 |
| 测试汇总 | [test-summary.json](artifacts/m1/test-results/test-summary.json) | TC-STO-001–018 + TC-MT-020 共 19 项 `Pass`、各套件计数与限制声明 |
| 双后端矩阵 | [m1-byos-contract-matrix.md](m1-byos-contract-matrix.md) | MinIO 40/40、AWS `NotExecuted`、差异与适配策略、TC 映射 |
| 安全/混沌报告 | [m1-security-storage-test.md](m1-security-storage-test.md) | 跨租户 8/8 拒绝、加密/内存、Orphan GC、PG-BYS 对账 6/6、限制 |
| BYOS 手册 | [byos-provisioning-guide.md](../ops/byos-provisioning-guide.md) | 凭据/Bucket/最小 IAM/轮换/清理/开通步骤/非编写者验证记录 |
| AWS 请求证据 | [aws-s3-request-evidence.json](artifacts/m1/aws-s3-request-evidence.json) | 诚实标注 `NOT_EXECUTED`，未伪造请求 ID，登记 `R-022` |
| 性能 RSS | [s3-streaming-rss.csv](artifacts/m1/perf/s3-streaming-rss.csv) | 433 行采样；单并发/10 并发 RSS 增量与 cgroup 峰值 |
| 混沌/对账 | [chaos/](artifacts/m1/chaos/) | 对账探针 JSON、注入时间线、Orphan GC 对账 CSV |
| 安全负向 | [security/](artifacts/m1/security/) | 跨租户探针 JSON（8/8 拒绝、跨租户读取 0 字节） |
| 子任务产物 | `docs/verification/artifacts/m1/t01-*.md` … `t10-*.md` | 34 份子任务产物，每份含 10 项日志链接、断言证据与哈希表 |

## 4. 限制与遗留（不掩盖）

1. **真实 AWS S3/云 KMS 未实测**：`R-022` Open；X1 的 `Pass` 仅按 `CR-Gate-2026-0001` 本地等价口径成立，不得表述为生产就绪；生产发布前必须执行 `bash scripts/storage/run-s3-dual-backend-matrix.sh --backend aws` 并更新矩阵、AWS 请求证据与 X1 复核。
2. **非编写者人工 BYOS 开通演练（`TC-OPS-001`）未完成**：当前环境仅单执行者，未伪造第二执行人签字；手册与程序化校验/本地等价演练已就绪，登记为 P2 待安排项。
3. **M2 准入 `E2`**：`X1 = Pass` 已满足其一；OIDC 测试 IdP 与测试 PKI 可在 M2-T02/T06 内以本地等价方式建设；外部协同任务 `XGW-001`/`XGW-002`/`XGW-003` 尚未完成，未伪造外部签署，`E2` 需在外部任务就绪后另行评审。
4. 本评审不修改任何原始测试结果；所有首跑失败记录保留在对应子任务产物中。

## 5. 签署（个人开发者角色帽权模式）

> 个人开发者模式声明：沿用 `E1` 约定，签署均由同一自然人 `Hansen` 按角色帽权分别作出（[04 §4.2](../dev/04_工作台账与任务分解.md)），不虚构第二评审人或外部角色代签。

| 签署角色 | 签署要求 | 姓名 | 结论 | 日期（UTC） | 证据包 `SHA256SUMS` SHA-256 确认 | 意见 |
|---|---|---|---|---|---|---|
| 架构负责人（R01） | 必签 | `Hansen` | [x] `Pass` | 2027-01-02 | `4ab3673f0da1e7ead7b444a99f882b6416c92d7a47fd0c60b7c4cee8ef5688e1` | Provider 抽象/双后端适配策略清晰；本地等价口径不冒充 AWS |
| 存储/后端负责人（R04） | 必签（主责汇报） | `Hansen` | [x] `Pass` | 2027-01-02 | `4ab3673f0da1e7ead7b444a99f882b6416c92d7a47fd0c60b7c4cee8ef5688e1` | M1 34/34 子任务 Done；Orphan GC/对账/跨租户证据齐全；R-022 保留 |
| QA 负责人（R25） | 必签 | `Hansen` | [x] `Pass` | 2027-01-02 | `4ab3673f0da1e7ead7b444a99f882b6416c92d7a47fd0c60b7c4cee8ef5688e1` | 测试计数与产物/日志哈希可复核；首跑失败记录保留；无 Skip |
| 安全负责人（R08） | 必签（凭据/加密/跨租户一票否决） | `Hansen` | [x] `Pass` | 2027-01-02 | `4ab3673f0da1e7ead7b444a99f882b6416c92d7a47fd0c60b7c4cee8ef5688e1` | 跨租户 8/8 拒绝、加密/Secret 红线保持；无 P0/P1 安全缺陷 |

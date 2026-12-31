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

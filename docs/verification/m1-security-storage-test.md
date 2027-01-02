# M1 存储安全与混沌测试报告（`m1-security-storage-test`）

- 版本：`V1.0.0`
- 日期：`2027-01-02`
- 范围：`CVNA-M1-T08`（Orphan GC）、`CVNA-M1-T09`（双后端矩阵）、`CVNA-M1-T10`（跨租户负向、故障/对账、BYOS 手册与报告）
- 环境声明：**全部实测在本地等价环境（`LOCAL_EQUIVALENT_NOT_AWS`）完成；真实 AWS S3 与云 KMS 未执行，登记 `R-022` Open（`CR-Gate-2026-0001`），本报告不将其表述为已通过。**

## 1. 跨租户与权限隔离

| 验证项 | 结果 | 原始证据 |
|---|---|---|
| 双独立 MinIO 实例/独立凭据/Bucket：跨租户 GET/PUT/DELETE/LIST | 拒绝 `8/8`（拒绝率 100%，跨租户读取对象字节 `0`） | [t10-s01-cross-tenant-negative.log](artifacts/m1/test-results/t10-s01-cross-tenant-negative.log)、[t10-s01-cross-tenant-negative.json](artifacts/m1/security/t10-s01-cross-tenant-negative.json) |
| 本租户授权前缀内 PUT/GET/LIST/DELETE | 成功 `2/2`（成功率 100%） | 同上 |
| 跨租户 StorageProfile/ObjectKey 防护（`TC-MT-020`、`TC-STO-001/002`） | 单元与 RLS 测试通过；跨租户引用返回不存在/拒绝；非法前缀 `..`/前导 `/`/控制字符/空段 100% 拒绝 | [t03-s02-prefix-guard.md](artifacts/m1/t03-s02-prefix-guard.md)、`StorageSecurityReconciliationTests`（`T10_S01_CROSS_TENANT=PASS`） |
| Secret 不入库/不入日志 | 凭据 AES-256-GCM 密文存储，Profile 矩阵仅环境变量名；探针与对账脚本 `secretsLogged=false`；跨租户探针日志不含凭据值 | `t06-s02`/`t06-s03` 产物、`t09-s02-matrix-aws.log`、`t10-s02-reconciliation-probe.log` |

## 2. 加密与密文检查

- 信封 AES-256-GCM（`AesGcmObjectEnvelopeEncryptor`）与 AAD 绑定：`TC-STO-004` 往返、跨对象/篡改 100% 失败、密钥清零，见 [t05-s03-envelope-aad.md](artifacts/m1/t05-s03-envelope-aad.md)。
- SSE-KMS 加密头与错误映射：`TC-STO-012`，见 [t05-s02-sse-kms.md](artifacts/m1/t05-s02-sse-kms.md)。
- 密文裸字节抽样不含明文标记 `SYNTHETIC_PATIENT_XYZ`（0 命中）：见 [t02-s04-s3-contract-evidence.md](artifacts/m1/t02-s04-s3-contract-evidence.md) 与 `S3ProviderContractTests` 加密/明文隔离断言。
- 1 GiB 流式上传/下载 RSS 增量 `< 256 MiB`（固定 cgroup 限额本地等价）：见 [t02-s04-s3-contract-evidence.md](artifacts/m1/t02-s04-s3-contract-evidence.md) 与 `docs/verification/artifacts/m1/perf/s3-streaming-rss.csv`。

## 3. Orphan GC 安全与对账

| 验证项 | 结果 | 证据 |
|---|---|---|
| 候选差集（宽限期、引用、保护、授权前缀） | 仅超宽限期无引用对象入选；宽限期内/已引用/受保护/前缀外 0 选中 | [t08-s01-orphan-candidates.md](artifacts/m1/t08-s01-orphan-candidates.md) |
| dry-run 确定性与删除守卫 | 输入乱序两次 JSON 逐字节相等；保护/引用/宽限期内/越界对象 4/4 被拦截，允许集=候选集 | [t08-s02-dryrun-guard.md](artifacts/m1/t08-s02-dryrun-guard.md) |
| Worker GC 与批次审计 | dry-run 与执行报告一致；仅删当次候选；审计 `storage.orphan_gc.batch`；租户 B 无法访问租户 A Profile | [t08-s03-gc-worker.md](artifacts/m1/t08-s03-gc-worker.md) |
| 中断恢复与误删防护 | 首跑删除 1 失败 1（`Timeout`）并写 `Failure` 审计；重跑只删剩余 1 个；误删数 0；并集=dry-run 清单 | [t08-s04-fault-consistency.md](artifacts/m1/t08-s04-fault-consistency.md) |
| dry-run 与实际 GC 对账 CSV | 误删数 0，预测集合与实际集合 100% 一致 | [orphan-gc-reconciliation.csv](artifacts/m1/chaos/orphan-gc-reconciliation.csv) |

## 4. 故障注入与 PG-BYS 对账

- 既有 S3 故障注入（503/504/超时/429/连接重置）与重试幂等：`S3ErrorRetryContractTests`、`S3MultipartContractTests`（Abort 清理无残留），见 [t02-s02-s3-multipart.md](artifacts/m1/t02-s02-s3-multipart.md)、[t02-s03-error-retry.md](artifacts/m1/t02-s03-error-retry.md)。
- PG-BYS 对账脚本：[reconcile-pg-bys.py](../../scripts/storage/reconcile-pg-bys.py)，比较 PostgreSQL `storage.storage_object` 与 BYOS `ListObjectsV2`/`Head`/抽样 `GET SHA-256`，输出确定性 JSON 与可解释差异（`MissingInBucket`/`SizeMismatch`/`HashMismatch`/`OrphanInBucket`），差异退出 4。
- 真实 PostgreSQL 16 + MinIO 探针（EF 迁移后真实表结构）：6 个场景 `6/6` 通过——缺失+孤儿检出 → 修复后零差异 → 截断部分写入检出 `SizeMismatch` → 恢复零差异 → 同长度损坏检出 `HashMismatch` → 恢复零差异；`secrets_logged=false`。证据：[t10-s02-reconciliation-probe.log](artifacts/m1/test-results/t10-s02-reconciliation-probe.log)、[t10-s02-reconciliation-probe.json](artifacts/m1/chaos/t10-s02-reconciliation-probe.json)、[t10-s02-fault-injection-timeline.json](artifacts/m1/chaos/t10-s02-fault-injection-timeline.json)。

## 5. 双后端契约矩阵结论

- MinIO 本地等价环境：契约测试 `40/40` 通过（`t09-s02-matrix-minio.log`）。
- 真实 AWS S3：`NotExecuted`（缺凭据，退出码 3，未伪造），差异与适配策略见 [m1-byos-contract-matrix.md](m1-byos-contract-matrix.md)；`R-022` 保持 Open。
- TC-STO-001–018 覆盖：`001`–`012`、`014`、`017`、`018` 已通过本地等价/单元证据；`013` 由本任务跨租户双凭据探针 `8/8` 拒绝覆盖；`015`/`016` 由本任务 PG-BYS 对账探针与既有重试/部分写入故障注入覆盖。逐项映射见 [m1-byos-contract-matrix.md](m1-byos-contract-matrix.md) §3。

## 6. 限制与未关闭项（诚实声明）

1. **真实 AWS S3/云 KMS 未实测**：`R-022` Open；必须在生产发布前以 `run-s3-dual-backend-matrix.sh --backend aws` 补证并更新矩阵与 X1。
2. **非编写者人工 BYOS 开通演练（TC-OPS-001）未完成**：当前环境仅单执行者，未伪造他人签字；手册与程序化校验已就绪，需团队安排第二执行人按 [byos-provisioning-guide.md](../ops/byos-provisioning-guide.md) 演练并签字。
3. **X1 正式签署栏留空**：各角色签署必须由本人填写，本报告不代替门禁签署。
4. 故障注入证据为本地等价环境与确定性探针场景，不含真实云厂商故障；生产发布前结合 AWS 补证扩展。

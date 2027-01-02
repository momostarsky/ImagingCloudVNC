# CVNA-M1-T10-S02 存储故障注入与 PG-BYS 对账工具

- 父任务：`CVNA-M1-T10`（跨租户负向、故障/对账、BYOS 手册与安全报告）
- 子任务：`CVNA-M1-T10-S02`（注入 S3 503/超时/部分写入，实现 PG-BYS 对账脚本与恢复验证）
- 完成判据：故障恢复后无数据丢失/错配；对账差异可解释
- 完成日期：`2027-01-02`

## 1. 任务定义与范围

依据 `08`：验证 S3 503/超时/部分写入故障下的重试与恢复，实现 PG-BYS 对账脚本并验证恢复后无数据丢失/错配、差异可解释。

实现与证据范围：
- [StorageReconciliation.cs](../../../../src/modules/Storage/CloudVNA.Modules.Storage.Application/Reconciliation/StorageReconciliation.cs)：对账模型与算法 `StorageReconciliationPlanner.Reconcile`，比较 DB `storage_object` 记录与 BYOS 列举/Head/抽样 SHA-256 观测，输出 `MissingInBucket`/`SizeMismatch`/`HashMismatch`/`OrphanInBucket` 四类可解释差异，确定性 JSON 与告警级别（缺失/长度/哈希为 `High`，仅孤儿为 `Medium`）。
- [reconcile-pg-bys.py](../../../../scripts/storage/reconcile-pg-bys.py)：PG-BYS 对账脚本；从 PostgreSQL `storage.storage_object`（经 dockerized `psql`）读取记录，通过 SigV4 调用 BYOS `ListObjectsV2`、`Head` 长度与可选 `--check-hashes` 抽样 `GET SHA-256`，输出确定性 JSON 报告；无差异退出 0、存在差异退出 4、配置错误退出 2；不打印凭据值。
- [reconciliation-probe.py](../../../../scripts/storage/reconciliation-probe.py)：真实 PostgreSQL 16（bootstrap 角色 + EF 迁移真实表结构）+ MinIO 探针，覆盖 6 个场景：缺失+孤儿检出 → 修复后零差异 → 截断部分写入 `SizeMismatch` → 恢复零差异 → 同长度损坏 `HashMismatch` → 恢复零差异。
- 既有 S3 503/504/超时/429/连接重置重试幂等与 Multipart Abort 清理证据：`S3ErrorRetryContractTests`、`S3MultipartContractTests`（见 [t02-s02-s3-multipart.md](t02-s02-s3-multipart.md)、[t02-s03-error-retry.md](t02-s03-error-retry.md)）。
- 单元证据 [StorageSecurityReconciliationTests.cs](../../../../tests/unit/CloudVNA.UnitTests/StorageSecurityReconciliationTests.cs)（`Requirement=CVNA-M1-T10-S02`，1 个用例）：一次对账同时检出 4 类差异，恢复后零差异且 `AlertSeverity=None`，JSON 确定性且不含凭据值。

## 2. 验证记录

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁定还原 | `dotnet restore CloudVNA.sln --locked-mode` → [t10-s02-restore.log](test-results/t10-s02-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t10-s02-build.log](test-results/t10-s02-build.log) | Pass（0 Warning / 0 Error） |
| 格式检查 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t10-s02-format.log](test-results/t10-s02-format.log) | Pass（`FORMAT_EXIT=0`） |
| 聚焦单元测试 | `dotnet test ... --filter "Requirement=CVNA-M1-T10-S02"` → [t10-s02-unit-focused.log](test-results/t10-s02-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `dotnet test tests/unit/CloudVNA.UnitTests/...` → [t10-s02-unit-full.log](test-results/t10-s02-unit-full.log) | Pass（265/265） |
| 架构测试 | `dotnet test tests/architecture/CloudVNA.ArchitectureTests/...` → [t10-s02-architecture.log](test-results/t10-s02-architecture.log) | Pass（52/52） |
| RLS 原语回归 | `bash scripts/postgres/run-rls-primitive-tests.sh` → [t10-s02-rls.log](test-results/t10-s02-rls.log) | Pass（53/53） |
| S3 契约测试 | `bash scripts/storage/run-s3-provider-contract-tests.sh` → [t10-s02-s3-contract.log](test-results/t10-s02-s3-contract.log) | Pass（40/40） |
| X0 门禁回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t10-s02-x0-regression.log](test-results/t10-s02-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`，`SRC_DIFF_STAT: 0 lines`） |
| 治理配置检查 | `python3 scripts/ci/check-governance-config.py` → [t10-s02-governance.log](test-results/t10-s02-governance.log) | Pass（`result: PASS`，`findings: []`） |
| PG-BYS 对账探针 | `python3 scripts/storage/reconciliation-probe.py ...` → [t10-s02-reconciliation-probe.log](test-results/t10-s02-reconciliation-probe.log) | Pass（`scenarios=6/6`，退出码 0） |

原始证据：[t10-s02-reconciliation-probe.json](chaos/t10-s02-reconciliation-probe.json)、[t10-s02-fault-injection-timeline.json](chaos/t10-s02-fault-injection-timeline.json)、[orphan-gc-reconciliation.csv](chaos/orphan-gc-reconciliation.csv)。

首跑失败记录（真实保留）：
- 对账探针首跑即通过 `6/6`（真实 PostgreSQL 16 + EF 迁移 + MinIO，`secrets_logged=false`），无本子任务失败重试。
- 探针脚本共用 SigV4 查询串规范化问题在 `T10-S01` 首跑暴露并已修复（先解码再规范化），修复后对账探针一次通过；详见 [t10-s01-cross-tenant-negative.md](t10-s01-cross-tenant-negative.md)。

## 3. 断言与判据证据

- 单元断言输出：`T10_S02_RECONCILIATION=PASS detected=4 missing=1 size_mismatch=1 hash_mismatch=1 orphan=1 alert=High recovered_diff=0 deterministic=true`。
- 探针断言输出：`T10_S02_RECONCILIATION_PROBE=PASS scenarios=6/6 missing_detected=true orphan_detected=true size_mismatch_detected=true hash_mismatch_detected=true recovered_zero_diff=true secrets_logged=false`。
- 恢复后无数据丢失/错配：修复缺失对象、恢复截断/损坏对象并移除孤儿后，对账均返回退出码 0、`hasDifferences=false`、`alertSeverity=None`；差异类型与 `issues[].detail` 可解释（DB 字节数 vs BYOS 字节数、缺失、哈希不一致、无 DB 引用）。

## 4. 结论与后续

- `CVNA-M1-T10-S02` 完成判据满足：故障/部分写入/损坏均可被对账发现并解释，恢复后零差异、零误删；PG-BYS 对账脚本在真实 PG+MinIO 本地等价环境 6/6 场景通过。
- 下一子任务：`CVNA-M1-T10-S03`（BYOS 运维手册）。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `src/modules/Storage/CloudVNA.Modules.Storage.Application/Reconciliation/StorageReconciliation.cs` | 193 | `d5f4e823b5c0b8ce8bb0dbe23e6f1ae17d69229fe8afe8f608cbd92e6a479d39` |
| `scripts/storage/reconcile-pg-bys.py` | 251 | `fbfb7fb3526405e7ece78d9a8153d70aa81fa7d078c6c4fd5c25689e913c0444` |
| `scripts/storage/reconciliation-probe.py` | 260 | `71a274e70479f7b0736c587cd4e92e331e1fe33f7d4023840d674a7344916fa6` |
| `tests/unit/CloudVNA.UnitTests/StorageSecurityReconciliationTests.cs` | 185 | `315c46a0fb1f29e694e20f3851415dcbe3ae539cb732d77ad80954bbaf83bade` |
| `docs/verification/artifacts/m1/test-results/t10-s02-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m1/test-results/t10-s02-build.log` | 74 | `1d5cb15a5bd81eba1b38cdc1186b2f63a7ce3d32980a40a4709042a2887f0df0` |
| `docs/verification/artifacts/m1/test-results/t10-s02-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m1/test-results/t10-s02-unit-focused.log` | 5 | `5b88396e1d5a8393bb0890d71339c039b318a56a7db1731364f277ba6e6f6fda` |
| `docs/verification/artifacts/m1/test-results/t10-s02-unit-full.log` | 5 | `3b32205548a223c74dbb0d10c560a71e4d309c725b503959cb47d264bd605cc7` |
| `docs/verification/artifacts/m1/test-results/t10-s02-architecture.log` | 5 | `03296540e770eacc932699910f2e6a57390da08b1384ad1581cd2600bde54174` |
| `docs/verification/artifacts/m1/test-results/t10-s02-rls.log` | 18 | `1d12aa37dc813d555700f4d254cecf601702e388ed66b28dfed7e0a057fdc7b8` |
| `docs/verification/artifacts/m1/test-results/t10-s02-s3-contract.log` | 19 | `822c3c352eb94c6f89ddd1f2d3c25912c676adce04896a2913896fafa2b6b2b7` |
| `docs/verification/artifacts/m1/test-results/t10-s02-x0-regression.log` | 32 | `0b96b51b1a1dd62233ef74154ddb07340b07a50289937092523daf352f8c34e8` |
| `docs/verification/artifacts/m1/test-results/t10-s02-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |
| `docs/verification/artifacts/m1/test-results/t10-s02-reconciliation-probe.log` | 3 | `c97f8daecd72d80c036b1466d7ca0e671db67aefd3021b3358ce13b345390f9f` |
| `docs/verification/artifacts/m1/chaos/t10-s02-reconciliation-probe.json` | 90 | `969f0ac522e31f207f2b2909549185db7a1b8f895e6ef94a3a29675cdcc2f2b8` |
| `docs/verification/artifacts/m1/chaos/t10-s02-fault-injection-timeline.json` | 12 | `90a298835661716b0f48c8c588a11c3e7d7705d8ad932276c0eaef8744b80f15` |
| `docs/verification/artifacts/m1/chaos/orphan-gc-reconciliation.csv` | 3 | `5e06ffa943bdb7a3a90f59576e3909d52c2a253b72b4d6b15caa32431d799bec` |

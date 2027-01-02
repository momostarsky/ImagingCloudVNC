# CVNA-M1-T09-S03 矩阵报告与证据

- 父任务：`CVNA-M1-T09`（双后端契约矩阵与真实 AWS 差异报告）
- 子任务：`CVNA-M1-T09-S03`（输出 m1-byos-contract-matrix 报告与性能/日志证据）
- 完成判据：报告结论与原始数据一致；证据哈希可复核
- 完成日期：`2027-01-02`

## 1. 任务定义与范围

依据 `08` 与 `03`：输出 `docs/verification/m1-byos-contract-matrix.md` 报告及性能/日志证据，保证报告结论与原始数据一致且证据哈希可复核。

交付范围：
- [m1-byos-contract-matrix.md](../../../m1-byos-contract-matrix.md)：MinIO 与真实 AWS S3 差异矩阵（版本 ID、ETag/Multipart ETag、SSE-KMS 加密头、条件写、受控列举/删除、重试错误映射）、矩阵执行结果摘要、TC-STO-001~018 覆盖映射、限制声明（`LOCAL_EQUIVALENT_NOT_AWS`、`R-022` Open、AWS `NotExecuted`）。
- 性能证据引用：TC-STO-017 1 GiB 流式 RSS 证据（[t02-s04-s3-contract-evidence.md](t02-s04-s3-contract-evidence.md) 与 `S3StreamingMemoryContractTests`，固定 cgroup 限额本地等价环境）；本子任务未重复伪造性能数据。
- 单元证据 [StorageS3MatrixTests.cs](../../../../tests/unit/CloudVNA.UnitTests/StorageS3MatrixTests.cs)（`Requirement=CVNA-M1-T09-S03`，1 个用例）：`S3MatrixEvidence.BuildCanonicalJson` 顺序无关确定性输出，含 `LOCAL_EQUIVALENT_NOT_AWS`/`AWS_S3` 标签、MinIO `Executed` 与 AWS `NotExecuted`/`AWS_CREDENTIALS_NOT_PROVIDED` 状态，`secretsPersisted=false` 且不含凭据值。

## 2. 验证记录

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁定还原 | `dotnet restore CloudVNA.sln --locked-mode` → [t09-s03-restore.log](test-results/t09-s03-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t09-s03-build.log](test-results/t09-s03-build.log) | Pass（0 Warning / 0 Error） |
| 格式检查 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t09-s03-format.log](test-results/t09-s03-format.log) | Pass（`FORMAT_EXIT=0`） |
| 聚焦单元测试 | `dotnet test ... --filter "Requirement=CVNA-M1-T09-S03"` → [t09-s03-unit-focused.log](test-results/t09-s03-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `dotnet test tests/unit/CloudVNA.UnitTests/...` → [t09-s03-unit-full.log](test-results/t09-s03-unit-full.log) | Pass（261/261） |
| 架构测试 | `dotnet test tests/architecture/CloudVNA.ArchitectureTests/...` → [t09-s03-architecture.log](test-results/t09-s03-architecture.log) | Pass（52/52） |
| RLS 原语回归 | `bash scripts/postgres/run-rls-primitive-tests.sh` → [t09-s03-rls.log](test-results/t09-s03-rls.log) | Pass（53/53） |
| S3 契约测试 | `bash scripts/storage/run-s3-provider-contract-tests.sh` → [t09-s03-s3-contract.log](test-results/t09-s03-s3-contract.log) | Pass（40/40） |
| X0 门禁回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t09-s03-x0-regression.log](test-results/t09-s03-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`，`SRC_DIFF_STAT: 0 lines`） |
| 治理配置检查 | `python3 scripts/ci/check-governance-config.py` → [t09-s03-governance.log](test-results/t09-s03-governance.log) | Pass（`result: PASS`，`findings: []`） |

首跑失败记录（真实保留）：
- 本子任务聚焦单元测试首次运行即通过（1/1）；无失败重试。

## 3. 断言与判据证据

- 单元断言输出：`T09_S03_MATRIX_EVIDENCE=PASS deterministic=true minio=Executed aws=NotExecuted secrets_persisted=false`。
- 报告与原始数据一致性：报告中 MinIO `40/40`、退出码 `0` 与 [t09-s02-matrix-minio.log](test-results/t09-s02-matrix-minio.log) 一致；AWS `NotExecuted`、退出码 `3`、缺失变量列表与 [t09-s02-matrix-aws.log](test-results/t09-s02-matrix-aws.log) 一致；未将本地等价结果表述为真实 AWS 验证。
- 证据哈希：本产物 §5 列出报告、脚本、代码、测试与全部原始日志的 SHA-256/行数，可逐文件复核。

## 4. 结论与后续

- `CVNA-M1-T09-S03` 完成判据满足：矩阵报告结论与原始数据一致、证据哈希可复核、真实 AWS 未执行限制诚实声明。
- 父任务 `CVNA-M1-T09` 的 `S01`–`S03` 全部 `Done`，按全量 AND roll-up 为 `Done`/`100%`。
- 下一子任务：`CVNA-M1-T10-S01`（跨租户存储负向测试）。
## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `docs/verification/m1-byos-contract-matrix.md` | 59 | `e87280345f3d95a5d7e5b7859e227a6cafe2709c3282d7b4799a085b7d752fa9` |
| `src/modules/Storage/CloudVNA.Modules.Storage.Application/S3/S3BackendMatrixProfile.cs` | 217 | `3898c406a48046a15d14e82ed1022b1f965b5ea517afb938f8d1bb126c516324` |
| `tests/unit/CloudVNA.UnitTests/StorageS3MatrixTests.cs` | 121 | `be09bc79da881e0f03ef2999fb3972b98c8f8cc27336efc2f2bd78091597cff7` |
| `scripts/storage/run-s3-dual-backend-matrix.sh` | 62 | `1437dd17643471f87e681ae321b0ef8781cada6478be8c70ae12d2b459dc9868` |
| `docs/verification/artifacts/m1/test-results/t09-s03-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m1/test-results/t09-s03-build.log` | 74 | `6609aa1311f58f2b5679ccc8a19e6c8b653bc4f7f12fcfe1287c53013b49d5ba` |
| `docs/verification/artifacts/m1/test-results/t09-s03-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m1/test-results/t09-s03-unit-focused.log` | 5 | `2196a7cd99e3c416198750d8d3c6396a65ff3a7b13dd29ef34b02ba1baccfec1` |
| `docs/verification/artifacts/m1/test-results/t09-s03-unit-full.log` | 5 | `960c6ae609c7956cbe963b88f178caa40a01f2420073bd58cd2a8e911468e69c` |
| `docs/verification/artifacts/m1/test-results/t09-s03-architecture.log` | 5 | `a05aab45598726efa1d7429b01780df2753bbb37856c15803f3b0a53a0aee103` |
| `docs/verification/artifacts/m1/test-results/t09-s03-rls.log` | 18 | `56d2ec9d0ca905207e6063afc8bb17f9e29cf56320b0925dde0450bfe935bedd` |
| `docs/verification/artifacts/m1/test-results/t09-s03-s3-contract.log` | 19 | `b7d8034b733485d5a9ed430290733afc693dab25bb71597fbe18c87698da5ece` |
| `docs/verification/artifacts/m1/test-results/t09-s03-x0-regression.log` | 32 | `a488481e9636488b3e8d17ba8abed7a0ad18b9d4e48c930d18bf4942c3b0bb34` |
| `docs/verification/artifacts/m1/test-results/t09-s03-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |
| `docs/verification/artifacts/m1/test-results/t09-s02-matrix-minio.log` | 22 | `b5cb18f97a41ea4c7eaaf247ccd0eaa3ceba0824edf6e31ca13138856454420d` |
| `docs/verification/artifacts/m1/test-results/t09-s02-matrix-aws.log` | 3 | `365b43766842283709a6753a20b9d5407ceb78bc7c8be4bd44cb4ec44d06664c` |

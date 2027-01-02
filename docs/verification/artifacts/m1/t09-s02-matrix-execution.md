# CVNA-M1-T09-S02 执行 TC-STO-001~018 矩阵

- 父任务：`CVNA-M1-T09`（双后端契约矩阵与真实 AWS 差异报告）
- 子任务：`CVNA-M1-T09-S02`（在 MinIO 与真实 AWS S3 上运行契约测试并记录首跑/重跑）
- 完成判据：结果差异有适配说明；首跑失败记录保留
- 完成日期：`2027-01-02`

## 1. 任务定义与范围

依据 `08`：在 MinIO 与真实 AWS S3 上运行契约测试矩阵并记录首跑/重跑与差异说明。

执行结果（诚实记录）：
- **MinIO 本地等价环境（`LOCAL_EQUIVALENT_NOT_AWS`）**：`bash scripts/storage/run-s3-dual-backend-matrix.sh --backend minio` 执行成功，契约测试 `40/40` 通过，`MATRIX_MINIO_EXIT=0` → [t09-s02-matrix-minio.log](test-results/t09-s02-matrix-minio.log)。
- **真实 AWS S3（`AWS_S3`）**：当前环境未提供 `CLOUDVNA_S3_AWS_*` 凭据，脚本按设计输出 `STATUS=NOT_EXECUTED REASON=AWS_CREDENTIALS_NOT_PROVIDED` 并退出 `3`，仅列出缺失变量名且 `SECRETS_LOGGED=false` → [t09-s02-matrix-aws.log](test-results/t09-s02-matrix-aws.log)。**不伪造 AWS 通过结果**；真实 AWS 补证登记 `R-022` Open（`CR-Gate-2026-0001`）。
- **TC-STO-001~018 覆盖**：MinIO/RLS/单元证据已覆盖 `001`–`012`、`014`、`017`、`018`；`013`/`015`/`016` 按 `08` 依赖归属 `CVNA-M1-T10-S01/S02`，本子任务不越界伪造，逐项映射见 [m1-byos-contract-matrix.md](../../../m1-byos-contract-matrix.md) §3。
- 差异说明与适配策略见 [m1-byos-contract-matrix.md](../../../m1-byos-contract-matrix.md) §2（版本 ID、ETag/Multipart ETag、SSE-KMS 加密头、条件写、受控列举/删除、错误重试映射）。

## 2. 验证记录

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁定还原 | `dotnet restore CloudVNA.sln --locked-mode` → [t09-s02-restore.log](test-results/t09-s02-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t09-s02-build.log](test-results/t09-s02-build.log) | Pass（0 Warning / 0 Error） |
| 格式检查 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t09-s02-format.log](test-results/t09-s02-format.log) | Pass（`FORMAT_EXIT=0`） |
| 聚焦单元测试 | `dotnet test ... --filter "Requirement=CVNA-M1-T09-S02"` → [t09-s02-unit-focused.log](test-results/t09-s02-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `dotnet test tests/unit/CloudVNA.UnitTests/...` → [t09-s02-unit-full.log](test-results/t09-s02-unit-full.log) | Pass（261/261） |
| 架构测试 | `dotnet test tests/architecture/CloudVNA.ArchitectureTests/...` → [t09-s02-architecture.log](test-results/t09-s02-architecture.log) | Pass（52/52） |
| RLS 原语回归 | `bash scripts/postgres/run-rls-primitive-tests.sh` → [t09-s02-rls.log](test-results/t09-s02-rls.log) | Pass（53/53） |
| S3 契约测试 | `bash scripts/storage/run-s3-provider-contract-tests.sh` → [t09-s02-s3-contract.log](test-results/t09-s02-s3-contract.log) | Pass（40/40） |
| X0 门禁回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t09-s02-x0-regression.log](test-results/t09-s02-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`，`SRC_DIFF_STAT: 0 lines`） |
| 治理配置检查 | `python3 scripts/ci/check-governance-config.py` → [t09-s02-governance.log](test-results/t09-s02-governance.log) | Pass（`result: PASS`，`findings: []`） |
| 双后端矩阵（MinIO） | `bash scripts/storage/run-s3-dual-backend-matrix.sh --backend minio` → [t09-s02-matrix-minio.log](test-results/t09-s02-matrix-minio.log) | Pass（`40/40`，`MATRIX_MINIO_EXIT=0`，`LOCAL_EQUIVALENT_NOT_AWS`） |
| 双后端矩阵（AWS） | `bash scripts/storage/run-s3-dual-backend-matrix.sh --backend aws` → [t09-s02-matrix-aws.log](test-results/t09-s02-matrix-aws.log) | `NotExecuted`（缺凭据，`MATRIX_AWS_EXIT=3`，不伪造） |

首跑失败记录（真实保留）：
- 本子任务矩阵首跑 MinIO 契约测试 40/40 通过；AWS 首跑即因环境无 `CLOUDVNA_S3_AWS_*` 凭据返回 `NOT_EXECUTED`（退出码 3），该结果原样保留于日志。
- 开发期 T08 集成测试首跑失败与修正（引用键 objectId 不一致、审计行数未过滤凭据创建事件）保留在 [t08-s03-gc-worker.md](t08-s03-gc-worker.md) 与 [t08-s04-fault-consistency.md](t08-s04-fault-consistency.md)；本子任务回归均通过。

## 3. 断言与判据证据

- 单元断言输出：`T09_S02_ENV_CREDENTIALS=PASS missing_names_reported=true values_redacted=true session_token_supported=true`。
- MinIO 矩阵日志断言：`Passed! - Failed: 0, Passed: 40, Skipped: 0, Total: 40`、`MATRIX_BACKEND=minio ENVIRONMENT=LOCAL_EQUIVALENT_NOT_AWS STATUS=EXECUTED EXIT=0`。
- AWS 矩阵日志断言：`MATRIX_BACKEND=aws ENVIRONMENT=AWS_S3 STATUS=NOT_EXECUTED REASON=AWS_CREDENTIALS_NOT_PROVIDED MISSING_ENV=CLOUDVNA_S3_AWS_ENDPOINT,CLOUDVNA_S3_AWS_REGION,CLOUDVNA_S3_AWS_BUCKET,CLOUDVNA_S3_AWS_ACCESS_KEY,CLOUDVNA_S3_AWS_SECRET_KEY SECRETS_LOGGED=false`、`MATRIX_AWS_EXIT=3`；日志中不含任何凭据值。

## 4. 结论与后续

- `CVNA-M1-T09-S02` 完成判据满足：MinIO 矩阵首跑/重跑均 40/40 通过，AWS 未执行原因与缺失变量诚实记录，差异有适配说明，TC-STO 覆盖映射无遗漏（013/015/016 明确归属 T10 待执行）。
- 下一子任务：`CVNA-M1-T09-S03`（矩阵报告与证据）。
## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `src/modules/Storage/CloudVNA.Modules.Storage.Application/S3/S3BackendMatrixProfile.cs` | 217 | `3898c406a48046a15d14e82ed1022b1f965b5ea517afb938f8d1bb126c516324` |
| `tests/unit/CloudVNA.UnitTests/StorageS3MatrixTests.cs` | 121 | `be09bc79da881e0f03ef2999fb3972b98c8f8cc27336efc2f2bd78091597cff7` |
| `scripts/storage/run-s3-dual-backend-matrix.sh` | 62 | `1437dd17643471f87e681ae321b0ef8781cada6478be8c70ae12d2b459dc9868` |
| `docs/verification/artifacts/m1/test-results/t09-s02-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m1/test-results/t09-s02-build.log` | 74 | `b4b90923f9aa866a5e7316fb26f8987460351ec3d22d6dbba06e7362df9c0d95` |
| `docs/verification/artifacts/m1/test-results/t09-s02-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m1/test-results/t09-s02-unit-focused.log` | 5 | `026db761f15e9641408c09ebd6498bab1ce87b4d25d6f945ab4366d67de5f9f1` |
| `docs/verification/artifacts/m1/test-results/t09-s02-unit-full.log` | 5 | `c2ef248b7a897ecc68d62d02a2cbe34cc7411017f9116884c353f92569d3c95d` |
| `docs/verification/artifacts/m1/test-results/t09-s02-architecture.log` | 5 | `54c4f90879cb78ae579987b73c0b02619baf83be57753dadc27db2ec677a701b` |
| `docs/verification/artifacts/m1/test-results/t09-s02-rls.log` | 18 | `c147a53c12f5207835cdf9db8e55d034a6cf065df8956dcce47d1b2b86a63a88` |
| `docs/verification/artifacts/m1/test-results/t09-s02-s3-contract.log` | 19 | `118a83c3260aecf48853e39b9d9d4fd0080ddd6645f9166a1aa255909a4ac8aa` |
| `docs/verification/artifacts/m1/test-results/t09-s02-x0-regression.log` | 32 | `32c2b6b5ad04597e85b655db2c2c75b5482e055506fc01e8b3b1f5cddef6bd0a` |
| `docs/verification/artifacts/m1/test-results/t09-s02-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |
| `docs/verification/artifacts/m1/test-results/t09-s02-matrix-minio.log` | 22 | `b5cb18f97a41ea4c7eaaf247ccd0eaa3ceba0824edf6e31ca13138856454420d` |
| `docs/verification/artifacts/m1/test-results/t09-s02-matrix-aws.log` | 3 | `365b43766842283709a6753a20b9d5407ceb78bc7c8be4bd44cb4ec44d06664c` |

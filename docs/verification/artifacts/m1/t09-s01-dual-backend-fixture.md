# CVNA-M1-T09-S01 双后端契约测试基座

- 父任务：`CVNA-M1-T09`（双后端契约矩阵与真实 AWS 差异报告）
- 子任务：`CVNA-M1-T09-S01`（搭建 MinIO/AWS S3 双后端矩阵夹具与测试数据，凭据环境注入）
- 完成判据：矩阵可按 profile 切换后端；无密钥入库
- 完成日期：`2027-01-02`

## 1. 任务定义与范围

依据 `08`：搭建 MinIO/AWS S3 双后端矩阵夹具与测试数据，凭据仅从环境变量注入，矩阵按 profile 切换后端且无密钥入库。

实现范围：
- [S3BackendMatrixProfile.cs](../../../../src/modules/Storage/CloudVNA.Modules.Storage.Application/S3/S3BackendMatrixProfile.cs)：按 `CLOUDVNA_S3_TEST_BACKEND`（`minio|aws`，默认 `minio`）解析后端与对应环境变量名（MinIO：`CLOUDVNA_S3_TEST_*`；AWS：`CLOUDVNA_S3_AWS_*`），校验端点/桶名；`ToRedactedJson()` 与 `ToString()` 仅含后端、环境标签（`LOCAL_EQUIVALENT_NOT_AWS`/`AWS_S3`）、非敏感地址与变量名，`credentialsPersisted=false`；未知后端抛 `S3MatrixConfigurationException`。
- [run-s3-dual-backend-matrix.sh](../../../../scripts/storage/run-s3-dual-backend-matrix.sh)：矩阵入口，`--backend minio|aws` 切换后端；MinIO 走一次性本地容器等价环境；AWS 仅在 `CLOUDVNA_S3_AWS_*` 齐全时映射到测试环境变量执行，缺失时输出 `NOT_EXECUTED` 并退出 3，不打印任何凭据值。
- 单元证据 [StorageS3MatrixTests.cs](../../../../tests/unit/CloudVNA.UnitTests/StorageS3MatrixTests.cs)（`Requirement=CVNA-M1-T09-S01`，1 个用例）：minio/aws 切换得到不同后端、环境标签与凭据变量名；Profile JSON/`ToString()` 不含凭据值；非法后端被拒。

## 2. 验证记录

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁定还原 | `dotnet restore CloudVNA.sln --locked-mode` → [t09-s01-restore.log](test-results/t09-s01-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t09-s01-build.log](test-results/t09-s01-build.log) | Pass（0 Warning / 0 Error） |
| 格式检查 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t09-s01-format.log](test-results/t09-s01-format.log) | Pass（`FORMAT_EXIT=0`） |
| 聚焦单元测试 | `dotnet test ... --filter "Requirement=CVNA-M1-T09-S01"` → [t09-s01-unit-focused.log](test-results/t09-s01-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `dotnet test tests/unit/CloudVNA.UnitTests/...` → [t09-s01-unit-full.log](test-results/t09-s01-unit-full.log) | Pass（261/261） |
| 架构测试 | `dotnet test tests/architecture/CloudVNA.ArchitectureTests/...` → [t09-s01-architecture.log](test-results/t09-s01-architecture.log) | Pass（52/52） |
| RLS 原语回归 | `bash scripts/postgres/run-rls-primitive-tests.sh` → [t09-s01-rls.log](test-results/t09-s01-rls.log) | Pass（53/53） |
| S3 契约测试 | `bash scripts/storage/run-s3-provider-contract-tests.sh` → [t09-s01-s3-contract.log](test-results/t09-s01-s3-contract.log) | Pass（40/40） |
| X0 门禁回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t09-s01-x0-regression.log](test-results/t09-s01-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`，`SRC_DIFF_STAT: 0 lines`） |
| 治理配置检查 | `python3 scripts/ci/check-governance-config.py` → [t09-s01-governance.log](test-results/t09-s01-governance.log) | Pass（`result: PASS`，`findings: []`） |

首跑失败记录（真实保留）：
- 本子任务聚焦单元测试首次运行即通过（1/1）；无失败重试。

## 3. 断言与判据证据

- 单元断言输出：`T09_S01_MATRIX_PROFILE=PASS backends=minio,aws labels=LOCAL_EQUIVALENT_NOT_AWS,AWS_S3 secret_in_profile=false invalid_backend_rejected=true`。
- 无密钥入库：Profile 仅保存环境变量名与脱敏端点/桶；序列化断言不含测试注入的 AccessKey/SecretKey 值；脚本不 `echo` 任何凭据值（`SECRETS_LOGGED=false`）。

## 4. 结论与后续

- `CVNA-M1-T09-S01` 完成判据满足：矩阵夹具可按 profile 切换 MinIO/AWS 后端，凭据仅环境注入且无密钥入库。
- 下一子任务：`CVNA-M1-T09-S02`（执行 TC-STO-001~018 矩阵）。
## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `src/modules/Storage/CloudVNA.Modules.Storage.Application/S3/S3BackendMatrixProfile.cs` | 217 | `3898c406a48046a15d14e82ed1022b1f965b5ea517afb938f8d1bb126c516324` |
| `tests/unit/CloudVNA.UnitTests/StorageS3MatrixTests.cs` | 121 | `be09bc79da881e0f03ef2999fb3972b98c8f8cc27336efc2f2bd78091597cff7` |
| `scripts/storage/run-s3-dual-backend-matrix.sh` | 62 | `1437dd17643471f87e681ae321b0ef8781cada6478be8c70ae12d2b459dc9868` |
| `docs/verification/artifacts/m1/test-results/t09-s01-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m1/test-results/t09-s01-build.log` | 74 | `4af42b5670732a73455d141e70f282ccc42932ce08916d07b2a995eaeb144a88` |
| `docs/verification/artifacts/m1/test-results/t09-s01-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m1/test-results/t09-s01-unit-focused.log` | 5 | `d7bb5cff9488f2c15a04eade8a02d375405b58e611b4071dc8dba5bd8651edc2` |
| `docs/verification/artifacts/m1/test-results/t09-s01-unit-full.log` | 5 | `e4499050c522f1c0ccb85f4ccc8091896340389b4628c69106076c8142e8d09f` |
| `docs/verification/artifacts/m1/test-results/t09-s01-architecture.log` | 5 | `eb94c1dce4ea1691c4c221f0982f5db22ffdde3fced01cf3770dc70016baca6d` |
| `docs/verification/artifacts/m1/test-results/t09-s01-rls.log` | 18 | `34dfffec8ce4ecca009507ad77fd0a1c9ec3fac00788a5de7cec78aea904945f` |
| `docs/verification/artifacts/m1/test-results/t09-s01-s3-contract.log` | 19 | `67807f7836bc3697832dd72dc090a48b05e93419368a4e4f9241805281e0aa02` |
| `docs/verification/artifacts/m1/test-results/t09-s01-x0-regression.log` | 32 | `83af6167da99dd2b57416f3ff953ee53a6c15293521d9fe2bb680c688fdb0eb2` |
| `docs/verification/artifacts/m1/test-results/t09-s01-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

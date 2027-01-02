# CVNA-M1-T10-S03 BYOS 运维手册

- 父任务：`CVNA-M1-T10`（跨租户负向、故障/对账、BYOS 手册与安全报告）
- 子任务：`CVNA-M1-T10-S03`（编写 BYOS 开通手册：凭据、bucket、权限、轮换、清理）
- 完成判据：非编写者按手册可完成开通并记录验证
- 完成日期：`2027-01-02`

## 1. 任务定义与范围

依据 `08` 与 `03`（`D-OPS-DOC`）：编写医院 BYOS 开通与最小 IAM 权限手册初版，覆盖凭据、Bucket、权限、轮换与清理，并记录验证。

交付范围：
- [byos-provisioning-guide.md](../../../ops/byos-provisioning-guide.md)：开通前检查清单、租户独占 Bucket 与版本化、最小 IAM 策略（仅授权前缀，禁止 `ListAllMyBuckets`/跨桶）、凭据只写登记与脱敏要求、可复现开通步骤（矩阵/跨租户探针/Orphan GC/PG-BYS 对账命令）、凭据轮换重叠与回退点、Orphan GC 宽限期与批次审计、非编写者验证记录。
- [ByosProvisioningChecklist.cs](../../../../src/modules/Storage/CloudVNA.Modules.Storage.Application/Provisioning/ByosProvisioningChecklist.cs)：复用 `StorageProfile.Create` 校验端点/桶/前缀/凭据引用/加密引用，强制轮换重叠窗口 `(0, 7 天]`、清理宽限期非负、首次清理默认 `dry-run`，生成 6 步开通清单；不接受明文密钥作为凭据引用。
- 单元证据 [StorageSecurityReconciliationTests.cs](../../../../tests/unit/CloudVNA.UnitTests/StorageSecurityReconciliationTests.cs)（`Requirement=CVNA-M1-T10-S03`，1 个用例）：合法请求生成 6 步清单（含轮换与 dry-run 步骤且不含密钥标记）；轮换窗口为 0、关闭默认 dry-run、明文密钥引用、路径穿越前缀均被拒绝。
- 本地等价演练证据（供非编写者复跑）：MinIO 矩阵 [t09-s02-matrix-minio.log](test-results/t09-s02-matrix-minio.log)、跨租户负向 [t10-s01-cross-tenant-negative.log](test-results/t10-s01-cross-tenant-negative.log)、PG-BYS 对账 [t10-s02-reconciliation-probe.log](test-results/t10-s02-reconciliation-probe.log)。

## 2. 验证记录

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁定还原 | `dotnet restore CloudVNA.sln --locked-mode` → [t10-s03-restore.log](test-results/t10-s03-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t10-s03-build.log](test-results/t10-s03-build.log) | Pass（0 Warning / 0 Error） |
| 格式检查 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t10-s03-format.log](test-results/t10-s03-format.log) | Pass（`FORMAT_EXIT=0`） |
| 聚焦单元测试 | `dotnet test ... --filter "Requirement=CVNA-M1-T10-S03"` → [t10-s03-unit-focused.log](test-results/t10-s03-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `dotnet test tests/unit/CloudVNA.UnitTests/...` → [t10-s03-unit-full.log](test-results/t10-s03-unit-full.log) | Pass（265/265） |
| 架构测试 | `dotnet test tests/architecture/CloudVNA.ArchitectureTests/...` → [t10-s03-architecture.log](test-results/t10-s03-architecture.log) | Pass（52/52） |
| RLS 原语回归 | `bash scripts/postgres/run-rls-primitive-tests.sh` → [t10-s03-rls.log](test-results/t10-s03-rls.log) | Pass（53/53） |
| S3 契约测试 | `bash scripts/storage/run-s3-provider-contract-tests.sh` → [t10-s03-s3-contract.log](test-results/t10-s03-s3-contract.log) | Pass（40/40） |
| X0 门禁回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t10-s03-x0-regression.log](test-results/t10-s03-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`，`SRC_DIFF_STAT: 0 lines`） |
| 治理配置检查 | `python3 scripts/ci/check-governance-config.py` → [t10-s03-governance.log](test-results/t10-s03-governance.log) | Pass（`result: PASS`，`findings: []`） |

首跑失败记录（真实保留）：
- 本子任务聚焦单元测试首次运行即通过（1/1）；无失败重试。

## 3. 断言与判据证据

- 单元断言输出：`T10_S03_PROVISIONING_CHECKLIST=PASS steps=6 dryrun_default_enforced=true rotation_window_validated=true secret_ref_required=true prefix_traversal_rejected=true`。
- 手册与实现一致性：手册 §1–§6 的校验项与 `ByosProvisioningChecklist` 及 `StorageProfile.Create` 校验一致；§4 命令均指向仓库现有脚本且已在 T09/T10 证据中实际执行；手册与仓库文件不含真实 Secret（凭据仅以变量名/引用表示）。

## 4. 结论与后续

- `CVNA-M1-T10-S03` 交付完成：BYOS 开通手册初版与程序化校验、可复现演练命令均已就绪。
- **诚实限制**：判据中“非编写者按手册完成开通并记录验证（`TC-OPS-001`）”需第二名执行人在真实环境独立执行并签字；当前环境仅单执行者，未伪造他人签字。已在手册 §7 与本产物登记为 `TC-OPS-001` 待安排项（P2 限制），需在团队内安排非编写者演练后补记执行人、UTC 时间与结果。
- 下一子任务：`CVNA-M1-T10-S04`（安全/混沌报告与证据）。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `docs/ops/byos-provisioning-guide.md` | 106 | `9296ab4a5e0ce265eef64d0e16a2663821e5768d8b39a7f6f468076729991dbe` |
| `src/modules/Storage/CloudVNA.Modules.Storage.Application/Provisioning/ByosProvisioningChecklist.cs` | 94 | `fad7fadbb02bdd932411f1b8fa9277df89464ce442726075b43813c51199f67b` |
| `tests/unit/CloudVNA.UnitTests/StorageSecurityReconciliationTests.cs` | 185 | `315c46a0fb1f29e694e20f3851415dcbe3ae539cb732d77ad80954bbaf83bade` |
| `docs/verification/artifacts/m1/test-results/t10-s03-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m1/test-results/t10-s03-build.log` | 74 | `d3a6f2f0034ed25ddc3db764a8963bfd8c573d992b03a8a10948643fd6db2d23` |
| `docs/verification/artifacts/m1/test-results/t10-s03-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m1/test-results/t10-s03-unit-focused.log` | 5 | `0b1900e7fd4f8800fb1f0916a60c298236fdb52e2f8b511aad5d107457aa2e24` |
| `docs/verification/artifacts/m1/test-results/t10-s03-unit-full.log` | 5 | `d3bc813d8619a9c677b725c7583571026f45ef6f8e22c6f5945cb11ff81f1b7b` |
| `docs/verification/artifacts/m1/test-results/t10-s03-architecture.log` | 5 | `fcb56504b5d6ebe9c3b639e26d6c67977bdc13a7e0711d0e1f95f371a614ddae` |
| `docs/verification/artifacts/m1/test-results/t10-s03-rls.log` | 18 | `268ad2e1a83f4e2d401d60cc0d72458e98afe8009762f476a6460108ff2afb40` |
| `docs/verification/artifacts/m1/test-results/t10-s03-s3-contract.log` | 19 | `ab439b0c759bc810f5b2feb09081407e50edaec6ead9794b32e4e905b54eec65` |
| `docs/verification/artifacts/m1/test-results/t10-s03-x0-regression.log` | 32 | `a79dad9bfb1ccae23ef13c9975f8dd628cec475c88352836f83e4df757c2d480` |
| `docs/verification/artifacts/m1/test-results/t10-s03-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

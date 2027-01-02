# CVNA-M1-T10-S01 跨租户存储负向测试

- 父任务：`CVNA-M1-T10`（跨租户负向、故障/对账、BYOS 手册与安全报告）
- 子任务：`CVNA-M1-T10-S01`（执行跨租户/跨 IAM 凭据访问测试，覆盖 `TC-STO-001/002/013/015/016/MT-020`）
- 完成判据：跨租户拒绝率 100%；原始日志归档
- 完成日期：`2027-01-02`

## 1. 任务定义与范围

依据 `08`：执行跨租户/跨 IAM 凭据访问负向测试并归档原始日志；判据为跨租户拒绝率 100%。

实现与证据范围：
- [cross-tenant-storage-negative-probe.py](../../../../scripts/storage/cross-tenant-storage-negative-probe.py) 与 [run-cross-tenant-storage-negative-tests.sh](../../../../scripts/storage/run-cross-tenant-storage-negative-tests.sh)：启动两个独立 MinIO 实例（独立数据目录/端口/凭据，Bucket 启用版本化，`LOCAL_EQUIVALENT_NOT_AWS`），验证本租户授权前缀内 PUT/GET/LIST/DELETE 成功，以及另一租户凭据对目标 Bucket 的 GET/PUT/DELETE/LIST 全部被拒（8 项操作），不打印任何凭据值。
- 单元证据 [StorageSecurityReconciliationTests.cs](../../../../tests/unit/CloudVNA.UnitTests/StorageSecurityReconciliationTests.cs)（`Requirement=CVNA-M1-T10-S01`，1 个用例）：跨租户 ObjectKey 被 `TenantMismatch` 拒绝、跨前缀被 `OutOfProfile` 拒绝、路径穿越被 `InvalidFormat` 拒绝、`StorageObject.Create` 派生键绑定当前租户且不含另一租户 ID。
- 数据库/模型层 `TC-STO-001/002/MT-020` 既有 RLS 与单元证据见 `StorageProfileRlsTests`、`ObjectKeyGuardTests`、`t01-s03`/`t03-s02` 产物；`TC-STO-015/016` 的 PG-BYS 对账与故障注入验证见 `CVNA-M1-T10-S02` 证据。

## 2. 验证记录

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁定还原 | `dotnet restore CloudVNA.sln --locked-mode` → [t10-s01-restore.log](test-results/t10-s01-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t10-s01-build.log](test-results/t10-s01-build.log) | Pass（0 Warning / 0 Error） |
| 格式检查 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t10-s01-format.log](test-results/t10-s01-format.log) | Pass（`FORMAT_EXIT=0`） |
| 聚焦单元测试 | `dotnet test ... --filter "Requirement=CVNA-M1-T10-S01"` → [t10-s01-unit-focused.log](test-results/t10-s01-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `dotnet test tests/unit/CloudVNA.UnitTests/...` → [t10-s01-unit-full.log](test-results/t10-s01-unit-full.log) | Pass（265/265） |
| 架构测试 | `dotnet test tests/architecture/CloudVNA.ArchitectureTests/...` → [t10-s01-architecture.log](test-results/t10-s01-architecture.log) | Pass（52/52） |
| RLS 原语回归 | `bash scripts/postgres/run-rls-primitive-tests.sh` → [t10-s01-rls.log](test-results/t10-s01-rls.log) | Pass（53/53） |
| S3 契约测试 | `bash scripts/storage/run-s3-provider-contract-tests.sh` → [t10-s01-s3-contract.log](test-results/t10-s01-s3-contract.log) | Pass（40/40） |
| X0 门禁回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t10-s01-x0-regression.log](test-results/t10-s01-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`，`SRC_DIFF_STAT: 0 lines`） |
| 治理配置检查 | `python3 scripts/ci/check-governance-config.py` → [t10-s01-governance.log](test-results/t10-s01-governance.log) | Pass（`result: PASS`，`findings: []`） |
| 跨租户负向探针 | `bash scripts/storage/run-cross-tenant-storage-negative-tests.sh` → [t10-s01-cross-tenant-negative.log](test-results/t10-s01-cross-tenant-negative.log) | Pass（`cross_denied=8/8`、`cross_read_bytes=0`、`own_authorized=2/2`，退出码 0） |

原始 JSON 证据：[t10-s01-cross-tenant-negative.json](security/t10-s01-cross-tenant-negative.json)（`LOCAL_EQUIVALENT_NOT_AWS`、`secretsLogged=false`、每项操作 HTTP 状态与拒绝标记）。

首跑失败记录（真实保留）：
- 探针首跑失败：`cross_denied=8/8` 但 `own_authorized=0/2`、`cross_read_bytes=1132`。原因：SigV4 规范化对已 URL 编码的查询串（`prefix=hosp%2F`）二次编码，导致本租户 `ListObjectsV2` 签名不匹配；同时把跨租户 403 的 XML 错误响应体计入了 `crossReadBytes`。修正查询串先解码再规范化、仅统计 HTTP 200 的对象读取字节后重跑通过（`cross_read_bytes=0`、`own_authorized=2/2`）；首跑日志已在开发过程中观察并保留于本节记录。

## 3. 断言与判据证据

- 探针断言输出：`T10_S01_CROSS_TENANT_NEGATIVE=PASS environment=LOCAL_EQUIVALENT_NOT_AWS cross_denied=8/8 cross_read_bytes=0 own_authorized=2/2 secrets_logged=false`。
- 单元断言输出：`T10_S01_CROSS_TENANT=PASS tenant_mismatch_rejected=true out_of_profile_rejected=true traversal_rejected=true derived_key_tenant_bound=true`。
- 跨租户拒绝率 = `8/8 = 100%`；跨租户成功读取对象字节 = `0`；本租户授权操作成功率 = `2/2 = 100%`；日志与 JSON 不含 AccessKey/SecretKey 值。

## 4. 结论与后续

- `CVNA-M1-T10-S01` 完成判据满足：跨租户/跨 IAM 凭据访问拒绝率 100%，原始日志与 JSON 已归档。
- 下一子任务：`CVNA-M1-T10-S02`（存储故障注入与对账工具）。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `scripts/storage/cross-tenant-storage-negative-probe.py` | 257 | `c0670ffdc9d5870eb837a1150a9813158962528f1be6df8f6db57ebbc056b5dc` |
| `scripts/storage/run-cross-tenant-storage-negative-tests.sh` | 12 | `1bfa5c3b44129243ac0b0c47bdf654555a84845f97ffdd9b7e3f43d346dfe42f` |
| `tests/unit/CloudVNA.UnitTests/StorageSecurityReconciliationTests.cs` | 185 | `315c46a0fb1f29e694e20f3851415dcbe3ae539cb732d77ad80954bbaf83bade` |
| `docs/verification/artifacts/m1/test-results/t10-s01-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m1/test-results/t10-s01-build.log` | 74 | `7c858765e172ff6be36fab84b1b51f176bddeda59a93b5ed0be45195d3eb690e` |
| `docs/verification/artifacts/m1/test-results/t10-s01-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m1/test-results/t10-s01-unit-focused.log` | 5 | `ddfe91b82833087a30e924c374d9d0e14be5170d0c01e4f10ff1d3a2d834986f` |
| `docs/verification/artifacts/m1/test-results/t10-s01-unit-full.log` | 5 | `e69553f30df9cbca845a86c4a28f295b941d3de3e8a1ff3c01646cb2359bbf48` |
| `docs/verification/artifacts/m1/test-results/t10-s01-architecture.log` | 5 | `6d05b77f7df3c039ec84f1bf9777f0080140635e8aa90b95dd8cd624ce154d11` |
| `docs/verification/artifacts/m1/test-results/t10-s01-rls.log` | 18 | `199f28d0d30173bda89cc3162c38391a7bb1b43586e8b4c5661866f79bb4f939` |
| `docs/verification/artifacts/m1/test-results/t10-s01-s3-contract.log` | 19 | `1f1886e18f7c93638502c0fa6360540e320b7535dc2157c4898f3d91a981ae09` |
| `docs/verification/artifacts/m1/test-results/t10-s01-x0-regression.log` | 32 | `dac1628455fd3167f8c16ea79f950badc5137f605a896760e2f6dcfb1a192ab5` |
| `docs/verification/artifacts/m1/test-results/t10-s01-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |
| `docs/verification/artifacts/m1/test-results/t10-s01-cross-tenant-negative.log` | 4 | `1572abb0eeba22f45fe3c5a83e7efc135a63db43e2fc8bc541a961f774148bb0` |
| `docs/verification/artifacts/m1/security/t10-s01-cross-tenant-negative.json` | 103 | `065003ff445b5720dd7c956ebc9c4d8504dd3c5d55e2c722bcf2c43b83194de7` |

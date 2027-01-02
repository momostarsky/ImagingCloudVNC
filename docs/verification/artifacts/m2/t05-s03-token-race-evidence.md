# CVNA-M2-T05-S03 并发/竞态测试与证据

- 日期：2027-01-02
- 分支：`feat/m1-t05-s01-encryption-contracts`（工作区未提交）
- 任务定义：[08_里程碑子任务分解与依赖关系.md](../../../dev/08_里程碑子任务分解与依赖关系.md) `CVNA-M2-T05-S03`（并发/竞态测试与证据：执行并发消费/重放/过期竞态测试并归档；判据：TC-PKI-003/004 通过、证据可核验）
- 关联用例：`TC-PKI-003`（50 并发消费仅 1 成功）、`TC-PKI-004`（重放/过期/吊销拒绝）
- 依赖：`CVNA-M2-T05-S02` 已完成

## 1. 实现范围与设计

1. 新增 S03 聚焦用例 `Enrollment_token_race_50_concurrency_single_success_and_writes_evidence`（`Requirement=CVNA-M2-T05-S03`）：以 50 个并发任务消费同一令牌，断言恰 1 成功/49 拒绝并输出单元级证据 `token-race-50-unit.json`。
2. 真实 PostgreSQL 并发证据由 `EnrollmentTokenRlsTests` 生成 [token-race-50-result.json](../security/token-race-50-result.json)：记录 50 次尝试、1 成功、49 拒绝、墙钟耗时、UTC 时间、数据库/角色与令牌哈希短码（不含明文令牌）。
3. 证据由测试运行时在 `CLOUDVNA_M2_EVIDENCE_DIR` 指向目录自动写入，非手工伪造。

## 2. 测试与验证结果

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁文件恢复 | `dotnet restore CloudVNA.sln --locked-mode` → [t05-s03-restore.log](test-results/t05-s03-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t05-s03-build.log](test-results/t05-s03-build.log) | Pass（`BUILD_EXIT=0`，0 Warning / 0 Error） |
| 代码格式 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t05-s03-format.log](test-results/t05-s03-format.log) | Pass（`FORMAT_EXIT=0`） |
| S03 聚焦单元测试 | `--filter "Requirement=CVNA-M2-T05-S03"` → [t05-s03-unit-focused.log](test-results/t05-s03-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `CloudVNA.UnitTests` → [t05-s03-unit-full.log](test-results/t05-s03-unit-full.log) | Pass（282/282） |
| 架构测试 | `CloudVNA.ArchitectureTests` → [t05-s03-architecture.log](test-results/t05-s03-architecture.log) | Pass（52/52） |
| RLS 集成回归 | `scripts/postgres/run-rls-primitive-tests.sh` → [t05-s03-rls.log](test-results/t05-s03-rls.log) | Pass（56/56） |
| S3 契约回归 | `scripts/storage/run-s3-provider-contract-tests.sh` → [t05-s03-s3-contract.log](test-results/t05-s03-s3-contract.log) | Pass（40/40） |
| X0 回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t05-s03-x0-regression.log](test-results/t05-s03-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`） |
| 治理检查 | `python3 scripts/ci/check-governance-config.py` → [t05-s03-governance.log](test-results/t05-s03-governance.log) | Pass（`result: PASS`） |

首跑记录：本子任务流水线首次执行全绿；证据 JSON 由真实测试运行生成。

## 3. 用例与断言证据

- **单元并发证据**（`Enrollment_token_race_50_concurrency_single_success_and_writes_evidence`，`Requirement=CVNA-M2-T05-S03`）：`successes=1`、`rejectedAlreadyConsumed=49`、`attempts=50`；输出 [token-race-50-unit.json](../security/token-race-50-unit.json)。
- **真实 PG 并发证据**：`T05_TOKEN_RACE=PASS attempts=50 successes=1 rejected=49 elapsed_ms≈29`；[token-race-50-result.json](../security/token-race-50-result.json) 记录 `database=PostgreSQL 16 local container`、`role=cvna_app`、`successes=1`、`rejectedAlreadyConsumedOrExpired=49`、`recordedAtUtc`、`tokenHashPrefix`；同时验证 Tenant A 令牌已消费、Tenant B 未受影响。
- **重放/过期/吊销**：单元测试断言重放 `AlreadyConsumed`、过期 `Expired`、吊销 `Revoked`、未知 `NotFound`。

## 4. 结论与后续

- `CVNA-M2-T05-S03` 完成判据满足：并发/竞态/重放/过期/吊销测试通过并归档机器可读证据；父任务 `CVNA-M2-T05` 三子任务全部 `Done`，按全量 AND roll-up 记为 `Done`/`100%`。
- 证据边界：证据来自本地 PostgreSQL 16 容器与内存原子存储并发测试；不含真实外部 Gateway 网络并发与生产数据库负载。
- 下一子任务：`CVNA-M2-T06-S01`（CSR 解析与校验）。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `tests/unit/CloudVNA.UnitTests/EnrollmentTokenTests.cs` | 173 | `6897e49c81c664691197636f477dfef5bd3e46793bf0ccd926f2c8be9c6e8aa6` |
| `tests/integration/CloudVNA.RlsPrimitiveTests/EnrollmentTokenRlsTests.cs` | 148 | `fd0b6f6f205c0e749229c74fa4eba8b95fb2e50943a0787c7ec35820293b7d10` |
| `docs/verification/artifacts/m2/security/token-race-50-result.json` | 12 | `a743f7d8a230037e920347976919f336bc1bae060b89347b9089b283bcae8746` |
| `docs/verification/artifacts/m2/security/token-race-50-unit.json` | 10 | `9cff81339d35eb725811836fb63551083cf8e7ce4c41c8750c27b7ba6e8de5eb` |
| `docs/verification/artifacts/m2/test-results/t05-s03-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m2/test-results/t05-s03-build.log` | 74 | `d07ce905f4ec26380aa2598db942be6ec339b3ce9d611275828e7b2f15e40fb3` |
| `docs/verification/artifacts/m2/test-results/t05-s03-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m2/test-results/t05-s03-unit-focused.log` | 5 | `0ca6010c917328a090bd8bfc56308ef43ec9cd13b781aab14dc91f57aabb09aa` |
| `docs/verification/artifacts/m2/test-results/t05-s03-unit-full.log` | 5 | `28eca3a0474e0756e1cfb52627592d5ff8cf90ab92e7e0d9d9090d8cb286abcf` |
| `docs/verification/artifacts/m2/test-results/t05-s03-architecture.log` | 5 | `e101d2c9aae8184f459bbe4408e3dd8993c2c08a3ac6b84517619499d37d2f35` |
| `docs/verification/artifacts/m2/test-results/t05-s03-rls.log` | 22 | `6b3e21afc37e4a630f92b9bb2684ac8534e93f55f4a6f590f4195c2c9db18810` |
| `docs/verification/artifacts/m2/test-results/t05-s03-s3-contract.log` | 23 | `a1ad77762cadc73b131d5974810957230079e87227e8600cd039895f6bdef136` |
| `docs/verification/artifacts/m2/test-results/t05-s03-x0-regression.log` | 32 | `8cc670534fd37b27de64e2ca9781e93a7c356b34bf4e26653f7cb36ca1c1002d` |
| `docs/verification/artifacts/m2/test-results/t05-s03-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

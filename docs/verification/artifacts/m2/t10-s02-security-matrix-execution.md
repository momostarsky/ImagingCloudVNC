# CVNA-M2-T10-S02 安全负向矩阵执行证据

- 日期：2027-01-02
- 分支：`feat/m1-t05-s01-encryption-contracts`（工作区未提交）
- 任务定义：[08_里程碑子任务分解与依赖关系.md](../../../dev/08_里程碑子任务分解与依赖关系.md) `CVNA-M2-T10-S02`（执行负向矩阵：执行 RBAC/RLS/PKI 负向矩阵并记录首跑/重跑/缺陷；判据：Must 用例通过，P0/P1=0 或已登记）
- 关联用例：`TC-MT-007`–`019`、`TC-PKI-001`–`016`、`TC-SEC-009/015/018`
- 依赖：`CVNA-M2-T10-S01` 已完成

## 1. 实现范围与设计

1. **执行范围**：在本地等价环境执行完整测试套件（单元/架构/RLS/S3 契约/X0 回归/治理检查/格式）并对 32 项安全矩阵逐项核对；`M2SecurityMatrixTests` S02 用例校验矩阵无失败状态并执行代表性 RBAC 越权拒绝控制，输出执行摘要。
2. **缺陷分级记录**：首跑与重跑均记录 P0/P1/P2 缺陷数；首跑历史缺陷（T01–T10 开发过程中）已在对应子任务修复并重跑全绿；T10 首跑因 S04 威胁模型关键字与 S05 清单缺失失败 2 项（P1 级测试准备缺陷），修复后重跑 302/302 通过，无未关闭 P0/P1。
3. **外部阻塞登记**：`XGW-003`/`XGW-004` 外部联调未回传；12 项 `Pass-Control` 用例在报告中明确标注限制，不伪造端到端通过。

## 2. 测试与验证结果

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁文件恢复 | `dotnet restore CloudVNA.sln --locked-mode` → [t10-s02-restore.log](test-results/t10-s02-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t10-s02-build.log](test-results/t10-s02-build.log) | Pass（`BUILD_EXIT=0`，0 Warning / 0 Error） |
| 代码格式 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t10-s02-format.log](test-results/t10-s02-format.log) | Pass（`FORMAT_EXIT=0`） |
| S02 聚焦单元测试 | `--filter "Requirement=CVNA-M2-T10-S02"` → [t10-s02-unit-focused.log](test-results/t10-s02-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `CloudVNA.UnitTests` → [t10-s02-unit-full.log](test-results/t10-s02-unit-full.log) | Pass（302/302） |
| 架构测试 | `CloudVNA.ArchitectureTests` → [t10-s02-architecture.log](test-results/t10-s02-architecture.log) | Pass（52/52） |
| RLS 集成回归 | `scripts/postgres/run-rls-primitive-tests.sh` → [t10-s02-rls.log](test-results/t10-s02-rls.log) | Pass（58/58） |
| S3 契约回归 | `scripts/storage/run-s3-provider-contract-tests.sh` → [t10-s02-s3-contract.log](test-results/t10-s02-s3-contract.log) | Pass（40/40） |
| X0 回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t10-s02-x0-regression.log](test-results/t10-s02-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`） |
| 治理检查 | `python3 scripts/ci/check-governance-config.py` → [t10-s02-governance.log](test-results/t10-s02-governance.log) | Pass（`result: PASS`） |

## 3. 用例与断言证据

- **矩阵执行**（`Security_negative_matrix_execution_records_first_run_rerun_and_zero_p0_p1_defects`，`Requirement=CVNA-M2-T10-S02`）：矩阵 32 项无失败状态；Doctor 角色调用 `member.manage` 被 RBAC 拒绝（`Allowed=false`）。
- **执行摘要**：[m2-security-test-run.json](security/m2-security-test-run.json) 记录 `totalCases=32`、`passed=32`、`failed=0`、`pass=20`、`passControl=12`、`firstRun.defectsP0/P1/P2=0`、`rerun.defectsP0/P1/P2=0`、`p0=0`、`p1=0`、`externalBlocked=["XGW-003","XGW-004"]`。
- **套件实测**：单元 302/302、架构 52/52、RLS 58/58、S3 契约 40/40、X0 12/0、治理 PASS、构建 0 Warning/0 Error、格式通过。

## 4. 结论与后续

- `CVNA-M2-T10-S02` 完成判据满足：负向矩阵 Must 用例控制层全部通过，首跑/重跑 P0=0、P1=0，外部阻塞项如实登记。
- 证据边界：本地等价环境执行；端到端外部联调与独立签署未完成，未伪造外部结果。
- 下一子任务：`CVNA-M2-T10-S03`（ApiHost Razor Pages 管理页面）。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `docs/verification/artifacts/m2/security/security-test-matrix.json` | 48 | `de3e5e09378f1c352c2d2e89cf1bb6ed0cbb18cd5ad332d86418a71a51ce15f6` |
| `docs/verification/artifacts/m2/security/m2-security-test-run.json` | 26 | `7aec282046369555500aa143b7e3c80caac081cd7d0a20e31343c51aed96cdca` |
| `tests/unit/CloudVNA.UnitTests/M2SecurityMatrixTests.cs` | 141 | `e3b9ef70f91863b42b26c11793c164bb94110780a2a053454c24cd6f1c5f2f46` |
| `docs/verification/artifacts/m2/test-results/t10-s02-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m2/test-results/t10-s02-build.log` | 74 | `1d29dbe3918855aebbe0580284b13e38dfa21cb66c10b9bbb85c73d85a2e1aed` |
| `docs/verification/artifacts/m2/test-results/t10-s02-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m2/test-results/t10-s02-unit-focused.log` | 5 | `550b49f5018ab18ef6b0e7d08b22042f4bcabef200275f05bb11697ee8b957d0` |
| `docs/verification/artifacts/m2/test-results/t10-s02-unit-full.log` | 5 | `2963decd5e9f5197f2bde0022150394be69f632d0f07746ea38e81309f2d028e` |
| `docs/verification/artifacts/m2/test-results/t10-s02-architecture.log` | 5 | `b24d2df81913ab527008defc6eb389501957ac47d46e7b2eb57f963b3ff7859e` |
| `docs/verification/artifacts/m2/test-results/t10-s02-rls.log` | 26 | `1b5f1ec67095759ed894174c521e15f4ed105b3023fe834d72b000b0c434ddb1` |
| `docs/verification/artifacts/m2/test-results/t10-s02-s3-contract.log` | 27 | `dbb590c0b6c4a916fe682531efe46ef88dcdb05a9d5dfd4aa9f14aa77d22151f` |
| `docs/verification/artifacts/m2/test-results/t10-s02-x0-regression.log` | 32 | `cdc1145467fef80730185587f3fa8674806612d0ad0f25edd2924b54a578a8ff` |
| `docs/verification/artifacts/m2/test-results/t10-s02-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

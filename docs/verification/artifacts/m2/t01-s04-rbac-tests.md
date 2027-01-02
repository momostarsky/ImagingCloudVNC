# CVNA-M2-T01-S04 模型/RBAC 测试与证据

- 日期：2027-01-02
- 分支：`feat/m1-t05-s01-encryption-contracts`（工作区未提交）
- 任务定义：[08_里程碑子任务分解与依赖关系.md](../../../dev/08_里程碑子任务分解与依赖关系.md) `CVNA-M2-T01-S04`（模型/RBAC 测试与证据：执行 TC-MT-007/008/010 基础测试并归档；判据：测试通过、证据可核验）
- 关联用例：`TC-MT-007`（tenantId 篡改拒绝基础）、`TC-MT-008`（Body tenantId/归属篡改拒绝基础）、`TC-MT-010`（六角色权限矩阵与停用收敛基础）
- 依赖：`CVNA-M2-T01-S03` 已完成

## 1. 实现范围与设计

1. **RBAC 基础测试**：[TenancyRbacModelTests.cs](../../../../tests/unit/CloudVNA.UnitTests/TenancyRbacModelTests.cs) 的 `CVNA-M2-T01-S04` 用例逐格验证六角色代表允许/禁止项、`RbacAuthorizationService` 跨租户资源拒绝（`CROSS_TENANT_NOT_FOUND`）、停用 Membership 权限解析为空集、伪造角色编码不提升权限。
2. **真实 PG 隔离验证**：[TenancyRbacRlsTests.cs](../../../../tests/integration/CloudVNA.RlsPrimitiveTests/TenancyRbacRlsTests.cs) 覆盖 tenancy 新增表无上下文 fail-closed 与跨租户读写 0 成功。
3. **迁移回归**：`MigrationRegressionTests` 覆盖新增迁移链重复/回滚/前滚与 RLS 策略一致性。
4. **证据边界**：本子任务完成 `T01` 范围基础测试；完整 `TC-MT-007`–`019` 与 `TC-PKI-*` 负向矩阵在 `T02`–`T10` 实现并最终由 `T10-S02` 汇总执行。

## 2. 测试与验证结果

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁文件恢复 | `dotnet restore CloudVNA.sln --locked-mode` → [t01-s04-restore.log](test-results/t01-s04-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t01-s04-build.log](test-results/t01-s04-build.log) | Pass（`BUILD_EXIT=0`，0 Warning / 0 Error） |
| 代码格式 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t01-s04-format.log](test-results/t01-s04-format.log) | Pass（`FORMAT_EXIT=0`） |
| S04 聚焦单元测试 | `--filter "Requirement=CVNA-M2-T01-S04"` → [t01-s04-unit-focused.log](test-results/t01-s04-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `CloudVNA.UnitTests` → [t01-s04-unit-full.log](test-results/t01-s04-unit-full.log) | Pass（269/269） |
| 架构测试 | `CloudVNA.ArchitectureTests` → [t01-s04-architecture.log](test-results/t01-s04-architecture.log) | Pass（52/52） |
| RLS 集成回归 | `scripts/postgres/run-rls-primitive-tests.sh` → [t01-s04-rls.log](test-results/t01-s04-rls.log) | Pass（54/54） |
| S3 契约回归 | `scripts/storage/run-s3-provider-contract-tests.sh` → [t01-s04-s3-contract.log](test-results/t01-s04-s3-contract.log) | Pass（40/40） |
| X0 回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t01-s04-x0-regression.log](test-results/t01-s04-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`） |
| 治理检查 | `python3 scripts/ci/check-governance-config.py` → [t01-s04-governance.log](test-results/t01-s04-governance.log) | Pass（`result: PASS`） |

首跑记录：S04 聚焦测试与全部门禁回归首次执行通过，无失败重试。

## 3. 用例与断言证据

- **TC-MT-010 矩阵基础**（`Rbac_baseline_matrix_and_anti_tamper_checks_cover_tc_mt_007_008_010`，`Requirement=CVNA-M2-T01-S04`）：六角色代表允许项（`PlatformAdmin/platform.operate`、`HospitalAdmin/gateway.manage`、`Doctor/study.download`、`Technician/manifest.verify`、`Researcher/export.create`、`Auditor/audit.read`）全部为真；六项越权/禁止项全部为假。
- **TC-MT-007/008 基础**：同一 `UserTenantContext` 对自身租户资源 `study.read` 允许，对随机其他租户资源返回 `Allowed=false`/`CROSS_TENANT_NOT_FOUND`；`member.manage` 对 Doctor 拒绝；停用成员解析权限为空；伪造角色被忽略且不提升权限。
- **数据层**：真实 PG `Tenancy_role_tables_enforce_rls...` 断言无上下文 0 行/写入 42501、跨租户读 0 行/写 42501（`T01_S03_RLS=PASS`）。

## 4. 结论与后续

- `CVNA-M2-T01-S04` 完成判据满足：TC-MT-007/008/010 基础测试通过、证据可核验；父任务 `CVNA-M2-T01` 四子任务全部 `Done`，按全量 AND roll-up 记为 `Done`/`100%`。
- 证据边界：完整 HTTP 层 `TC-MT-007`/`008`/`009` 与全量 RBAC 负向矩阵由 `T02`/`T03`/`T10` 补充。
- 下一子任务：`CVNA-M2-T02-S01`（OIDC 适配与令牌校验）。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `tests/unit/CloudVNA.UnitTests/TenancyRbacModelTests.cs` | 133 | `74ed7993f9f2d562dc6d2bb99dd008b5ec758e7d7080915442bace5004c8bbd3` |
| `tests/integration/CloudVNA.RlsPrimitiveTests/TenancyRbacRlsTests.cs` | 91 | `46a4591bece436e9d8deb3eb8e2109e00e13d2e54016e234f8d4b0438f7e6f57` |
| `docs/verification/artifacts/m2/test-results/t01-s04-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m2/test-results/t01-s04-build.log` | 74 | `e7dabd29e2efa9209e105fef48cc439191631a0203f326507efbf68fdd8e51f8` |
| `docs/verification/artifacts/m2/test-results/t01-s04-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m2/test-results/t01-s04-unit-focused.log` | 5 | `dc1c4a4b3478bcbcd325a7a8413f3775d435082ec82202c4347e71cf6a9162ba` |
| `docs/verification/artifacts/m2/test-results/t01-s04-unit-full.log` | 5 | `40e0f83e85bdcd1163035ef5bf01f454fe3694602e4121f69b61a9d734097485` |
| `docs/verification/artifacts/m2/test-results/t01-s04-architecture.log` | 5 | `bb9286c242351f797c352c77e1d5e18988596e097aeb61d74f877bb977ae5d13` |
| `docs/verification/artifacts/m2/test-results/t01-s04-rls.log` | 18 | `05bc098dd0236e063b6da79f5bc1082702203e77adff1f070172131e25d3204f` |
| `docs/verification/artifacts/m2/test-results/t01-s04-s3-contract.log` | 19 | `3c365855a92739de7f7ac7c41e9a8c87cd54e8af20d1fc5c4e709f109664b356` |
| `docs/verification/artifacts/m2/test-results/t01-s04-x0-regression.log` | 32 | `4443f25314cc15daf1c172a4173a2423d8acc360047b88e54e67a2edf8ada94b` |
| `docs/verification/artifacts/m2/test-results/t01-s04-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

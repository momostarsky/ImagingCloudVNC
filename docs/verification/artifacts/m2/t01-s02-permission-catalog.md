# CVNA-M2-T01-S02 权限点目录与角色映射证据

- 日期：2027-01-02
- 分支：`feat/m1-t05-s01-encryption-contracts`（工作区未提交）
- 任务定义：[08_里程碑子任务分解与依赖关系.md](../../../dev/08_里程碑子任务分解与依赖关系.md) `CVNA-M2-T01-S02`（权限点目录：建立权限点目录（含检索/下载/审计/管理域）与角色映射；判据：权限点无重复且与 02/04 所需能力对齐）
- 关联用例：`TC-MT-010`（六用户角色 RBAC 权限矩阵）、`TC-MT-019`（角色级最小化基础）
- 依赖：`CVNA-M2-T01-S01` 已完成

## 1. 实现范围与设计

新增 [PermissionCatalog.cs](../../../../src/modules/Tenancy/CloudVNA.Modules.Tenancy.Application/Rbac/PermissionCatalog.cs)（应用层，无框架依赖）：

1. **权限点目录**：`PermissionCatalog.All` 定义 26 个权限点，按 `PermissionDomain` 分为检索（`study.search`/`study.read`/`instance.read`/`manifest.read`/`manifest.verify`）、下载（`study.download`/`instance.download`/`series.download`/`export.create`/`export.download`/`export.approve`）、审计（`audit.read`/`audit.export`）、管理（`member.*`/`gateway.*`/`certificate.*`/`storage.*`/`sc.manage`/`tenant.manage`）与平台（`platform.operate`）五域；`AllCodes` 去重集合与 `Contains`/`CodesInDomain` 查询。
2. **六角色映射**：`RolePermissionMatrix` 以 `RoleCodes` 六角色为键，冻结每角色权限集合；`PermissionsFor` 拒绝未知角色，`PermissionsForRoles` 忽略未知角色编码（防止伪造角色提权）。
3. **权限判定**：`PermissionEvaluator.IsAllowed` 要求权限点存在于目录且属于角色集合；`RbacAuthorizationService` 提供 `ResolvePermissions(membershipActive, roles)`（停用成员返回空集）、`Authorize(context, permission, resourceTenantId)`（跨租户统一 `CROSS_TENANT_NOT_FOUND`，未知权限 `UNKNOWN_PERMISSION`，缺权限 `FORBIDDEN`）。
4. **边界约束**：权限点编码全局唯一、无重复；所有权限点至少分配给一个角色；`Auditor`/`Technician`/`Researcher` 不包含像素下载权限，`PlatformAdmin` 不包含影像下载权限，`platform.operate` 仅授予 `PlatformAdmin` 且仍需 `T09` 双人审批工单。

## 2. 测试与验证结果

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁文件恢复 | `dotnet restore CloudVNA.sln --locked-mode` → [t01-s02-restore.log](test-results/t01-s02-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t01-s02-build.log](test-results/t01-s02-build.log) | Pass（`BUILD_EXIT=0`，0 Warning / 0 Error） |
| 代码格式 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t01-s02-format.log](test-results/t01-s02-format.log) | Pass（`FORMAT_EXIT=0`） |
| S02 聚焦单元测试 | `--filter "Requirement=CVNA-M2-T01-S02"` → [t01-s02-unit-focused.log](test-results/t01-s02-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `CloudVNA.UnitTests` → [t01-s02-unit-full.log](test-results/t01-s02-unit-full.log) | Pass（269/269） |
| 架构测试 | `CloudVNA.ArchitectureTests` → [t01-s02-architecture.log](test-results/t01-s02-architecture.log) | Pass（52/52） |
| RLS 集成回归 | `scripts/postgres/run-rls-primitive-tests.sh` → [t01-s02-rls.log](test-results/t01-s02-rls.log) | Pass（54/54） |
| S3 契约回归 | `scripts/storage/run-s3-provider-contract-tests.sh` → [t01-s02-s3-contract.log](test-results/t01-s02-s3-contract.log) | Pass（40/40） |
| X0 回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t01-s02-x0-regression.log](test-results/t01-s02-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`） |
| 治理检查 | `python3 scripts/ci/check-governance-config.py` → [t01-s02-governance.log](test-results/t01-s02-governance.log) | Pass（`result: PASS`） |

首跑记录：S02 聚焦与全量回归首次执行全绿（`UNIT_FOCUSED_EXIT=0`、`RLS_EXIT=0`），无失败重试。

## 3. 用例与断言证据

- **目录完整性与无重复**（`Permission_catalog_has_unique_codes_covering_all_domains_and_six_role_mapping`，`Requirement=CVNA-M2-T01-S02`）：
  - 断言权限点数量与去重集合数量一致、`PermissionCatalog.Contains` 对全部编码为真；五个 `PermissionDomain` 均非空。
  - 断言角色矩阵恰为 6 个角色且与 `RoleCodes.All` 集合一致；每个角色权限非空且全部编码存在于目录；全部目录权限至少被一个角色引用。
  - 断言关键矩阵格：`Doctor` 允许 `study.download`；`Auditor` 拒绝 `study.download`/`instance.download`；`Researcher` 拒绝 `member.manage`；`Doctor` 拒绝 `platform.operate`；`HospitalAdmin` 允许 `member.manage`；`PlatformAdmin` 允许 `platform.operate`；未知角色查询抛出 `ArgumentException`。

## 4. 结论与后续

- `CVNA-M2-T01-S02` 完成判据满足：权限点目录覆盖检索/下载/审计/管理/平台域且无重复，六角色映射与 02/04 能力基线对齐；全部门禁回归通过。
- 证据边界：本子任务交付目录与映射，不包含数据库角色表种子与 API 层鉴权（分别由 `T01-S03`/`T10-S03` 承担）；外部 `XGW` 项未完成。
- 下一子任务：`CVNA-M2-T01-S03`（RLS/全局过滤器实现与验证）。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `src/modules/Tenancy/CloudVNA.Modules.Tenancy.Application/Rbac/PermissionCatalog.cs` | 171 | `b0e40d6e3a13a3415a28ce9ae818c1b973367b19ac9b48526d74bcdcc474df2b` |
| `tests/unit/CloudVNA.UnitTests/TenancyRbacModelTests.cs` | 133 | `74ed7993f9f2d562dc6d2bb99dd008b5ec758e7d7080915442bace5004c8bbd3` |
| `docs/verification/artifacts/m2/test-results/t01-s02-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m2/test-results/t01-s02-build.log` | 74 | `c688197ea2f88d90f59f1e17593584cafefd95a9b86ede384631ab98a16f532b` |
| `docs/verification/artifacts/m2/test-results/t01-s02-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m2/test-results/t01-s02-unit-focused.log` | 5 | `be3d1c0c4b95b138fdbb8d2a933fd3958e6c563b4f245d51d0dab5196e5c3652` |
| `docs/verification/artifacts/m2/test-results/t01-s02-unit-full.log` | 5 | `5828595c56c2745f3b5a29536c35a8b3b2388679239f86b9d3834fd5a1e9beb6` |
| `docs/verification/artifacts/m2/test-results/t01-s02-architecture.log` | 5 | `905edd51a604efe09a9afa20385f963bfdb690410821f5f627987d2108d359a4` |
| `docs/verification/artifacts/m2/test-results/t01-s02-rls.log` | 18 | `c15bb42ee604de7508c1c95981865ce69e3963780beb2fa48572a02d80bceeb7` |
| `docs/verification/artifacts/m2/test-results/t01-s02-s3-contract.log` | 19 | `54a0b5896e8a11060fa9c8b720621b7f68a5906df071d8f0a1c925e6c74280ef` |
| `docs/verification/artifacts/m2/test-results/t01-s02-x0-regression.log` | 32 | `38d3c3f57c7cbaf320939af5a1dc1e814f50b470f22b9f4e54d2e2965a261569` |
| `docs/verification/artifacts/m2/test-results/t01-s02-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

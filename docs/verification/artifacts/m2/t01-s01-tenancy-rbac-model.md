# CVNA-M2-T01-S01 Tenant/Membership/RBAC 数据模型证据

- 日期：2027-01-02
- 分支：`feat/m1-t05-s01-encryption-contracts`（工作区未提交）
- 任务定义：[08_里程碑子任务分解与依赖关系.md](../../../dev/08_里程碑子任务分解与依赖关系.md) `CVNA-M2-T01-S01`（Tenant/Membership/RBAC 数据模型：设计 tenancy schema 的 Tenant/Membership/Role/Permission 实体与迁移；判据：模型覆盖多租户成员关系，唯一约束与租户字段齐全）
- 关联用例：`TC-MT-008`、`TC-MT-010` 基础模型支撑（完整 RBAC 矩阵与负向测试在 `T01-S04`/`T10` 执行）
- 依赖：`X1 = Pass`（2027-01-02，本地等价口径）；`E2` 外部协同项 `XGW-001`/`XGW-002`/`XGW-003` 仍待外部回传（本子任务仅本地模型与迁移实现，不声明外部联调完成）

## 1. 实现范围与设计

1. **领域模型**（`tenancy` schema）：
   - 新增 [Role.cs](../../../../src/modules/Tenancy/CloudVNA.Modules.Tenancy.Domain/Role.cs)：租户内角色定义（`tenant_id` + `id` 复合主键、`code`/`display_name`/`is_system`），构造校验空 Guid、角色编码格式（`^[A-Za-z0-9_]{1,64}$`）与显示名非空。
   - 新增 [RolePermission.cs](../../../../src/modules/Tenancy/CloudVNA.Modules.Tenancy.Domain/RolePermission.cs)：角色-权限点映射（`tenant_id` + `id` 复合主键、`role_id`/`permission_code`），构造校验权限点编码格式（`^[A-Za-z0-9._-]{1,128}$`）。
   - 新增 [RoleCodes.cs](../../../../src/modules/Tenancy/CloudVNA.Modules.Tenancy.Domain/RoleCodes.cs)：冻结六角色编码（`PlatformAdmin`/`HospitalAdmin`/`Doctor`/`Technician`/`Researcher`/`Auditor`）。
   - 扩展 [Membership.cs](../../../../src/modules/Tenancy/CloudVNA.Modules.Tenancy.Domain/Membership.cs)：增加 `Disable()`/`Reactivate()` 状态迁移方法，保留既有 `tenant_id` + `id` 复合主键与 `(tenant_id,user_id)` 活跃唯一索引。
2. **EF 配置**：
   - 新增 [RoleConfiguration.cs](../../../../src/modules/Tenancy/CloudVNA.Modules.Tenancy.Infrastructure/Persistence/Configurations/RoleConfiguration.cs) 与 [RolePermissionConfiguration.cs](../../../../src/modules/Tenancy/CloudVNA.Modules.Tenancy.Infrastructure/Persistence/Configurations/RolePermissionConfiguration.cs)：复合主键 `(tenant_id,id)`、租户外键 `fk_role_tenant`、角色复合外键 `fk_role_permission_role`、唯一索引 `ux_role_tenant_code` 与 `ux_role_permission_tenant_role_code`、CHECK 约束 `ck_role_code`/`ck_role_permission_code`。
   - [CloudVnaDbContext.cs](../../../../src/infrastructure/CloudVNA.Infrastructure/Persistence/CloudVnaDbContext.cs) 注册 `Roles`/`RolePermissions` DbSet；`ITenantScoped` 自动全局查询过滤器覆盖新实体。
3. **迁移**：新增 [20270102063322_AddTenancyRbacRoles.cs](../../../../src/infrastructure/CloudVNA.Infrastructure/Migrations/20270102063322_AddTenancyRbacRoles.cs)，创建 `tenancy.role`/`tenancy.role_permission` 并调用 `RlsPolicySql.EnableForTenantTable` 启用 `ENABLE+FORCE ROW LEVEL SECURITY` 与 `tenant_isolation_policy`；`Down` 先撤销 RLS 再删表。
4. **测试**：新增 [TenancyRbacModelTests.cs](../../../../tests/unit/CloudVNA.UnitTests/TenancyRbacModelTests.cs) 的 `CVNA-M2-T01-S01` 聚焦用例，覆盖实体租户作用域、唯一性输入校验、成员停用/恢复与六角色编码集合；新增 [TenancyRbacRlsTests.cs](../../../../tests/integration/CloudVNA.RlsPrimitiveTests/TenancyRbacRlsTests.cs) 在真实 PostgreSQL 16 验证新表 RLS 与跨租户隔离。

## 2. 测试与验证结果

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁文件恢复 | `dotnet restore CloudVNA.sln --locked-mode` → [t01-s01-restore.log](test-results/t01-s01-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建（warnings-as-errors） | `dotnet build CloudVNA.sln -c Release --no-restore` → [t01-s01-build.log](test-results/t01-s01-build.log) | Pass（`BUILD_EXIT=0`，0 Warning / 0 Error） |
| 代码格式 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t01-s01-format.log](test-results/t01-s01-format.log) | Pass（`FORMAT_EXIT=0`） |
| S01 聚焦单元测试 | `dotnet test ... --filter "Requirement=CVNA-M2-T01-S01"` → [t01-s01-unit-focused.log](test-results/t01-s01-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `CloudVNA.UnitTests` → [t01-s01-unit-full.log](test-results/t01-s01-unit-full.log) | Pass（269/269） |
| 架构测试 | `CloudVNA.ArchitectureTests` → [t01-s01-architecture.log](test-results/t01-s01-architecture.log) | Pass（52/52） |
| RLS 集成回归 | `scripts/postgres/run-rls-primitive-tests.sh` → [t01-s01-rls.log](test-results/t01-s01-rls.log) | Pass（54/54，含新增 tenancy role RLS 用例） |
| S3 Provider 契约回归 | `scripts/storage/run-s3-provider-contract-tests.sh` → [t01-s01-s3-contract.log](test-results/t01-s01-s3-contract.log) | Pass（40/40） |
| X0 门禁评审回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t01-s01-x0-regression.log](test-results/t01-s01-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`） |
| 治理配置检查 | `python3 scripts/ci/check-governance-config.py` → [t01-s01-governance.log](test-results/t01-s01-governance.log) | Pass（`result: PASS`，`findings: []`） |

首跑记录（诚实留痕）：首次流水线 RLS 回归 40 项失败，根因是测试夹具 `ResetStateAsync` 未按外键顺序清理新增 `tenancy.role` 表（`fk_role_tenant`）；同时新增单元测试一条断言误判“忽略伪造角色”的返回集合，以及 `docs/dev/05` 历史 X0 计数 token 被 M1 同步脚本改写导致 X0 回归检查失败。已修复夹具清理顺序、断言与文档 token 后重跑全绿；`RLS_EXIT=0`、`UNIT_FULL_EXIT=0`、`X0_EXIT=0`。

## 3. 用例与断言证据

- **模型与唯一性输入**（`Role_role_permission_and_membership_models_enforce_tenant_scope_and_uniqueness_inputs`）：断言 `Role`/`RolePermission` 实现 `ITenantScoped` 且 `TenantId` 落库；空租户/空 Guid/非法编码/空显示名被拒绝；`Membership.Disable()`/`Reactivate()` 状态迁移正确；六角色编码无重复。
- **迁移与 RLS**（`Tenancy_role_tables_enforce_rls_cross_tenant_isolation_and_fail_closed_without_context`，`Requirement=CVNA-M2-T01-S03`）：真实 PostgreSQL 验证 `tenancy.role`/`role_permission` 两张表 `relrowsecurity=true` 且 `relforcerowsecurity=true`、`tenant_isolation_policy` 同时包含 `USING`/`WITH CHECK` 的 `app.tenant_id` 谓词、`RlsReadinessCheck` 健康；`cvna_app` 无上下文查询 0 行且写入 42501 拒绝；Tenant A 上下文仅见 A 数据，跨租户读 0 行、跨租户写 42501 拒绝。
- **迁移回归**：`MigrationRegressionTests` 已更新为 9 个迁移并校验 tenancy 四张租户表 RLS 强制与策略合规，重复迁移/部分回滚/零回滚/前滚一致。

## 4. 结论与后续

- `CVNA-M2-T01-S01` 完成判据满足：Tenant/Membership/Role/Permission 模型、复合主键/外键、唯一索引与 RLS 迁移落地；聚焦 1/1、全量单元 269/269、架构 52/52、RLS 54/54、S3 契约 40/40、X0 12/0 全通过。
- 证据边界：本子任务仅交付数据模型与迁移，不含权限点目录（`S02`）、RBAC 授权服务与完整矩阵测试（`S02`/`S04`）；外部 `XGW-001`/`002`/`003` 未回传，不影响本地模型验证但不构成 `E2` 外部准入完成。
- 下一子任务：`CVNA-M2-T01-S02`（权限点目录与角色映射）。
## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `src/modules/Tenancy/CloudVNA.Modules.Tenancy.Domain/Role.cs` | 47 | `9566f46f977886589488cce007143f7f1b2d4c2468771f7f69d9e2561e16c031` |
| `src/modules/Tenancy/CloudVNA.Modules.Tenancy.Domain/RolePermission.cs` | 44 | `af39f75b47848687ebae7c64dfd31b7b22b1baa02a91a5585c8ec39adb5a3231` |
| `src/modules/Tenancy/CloudVNA.Modules.Tenancy.Domain/RoleCodes.cs` | 25 | `7dbd6efd76ac90d952c71cfeb5e04b4f0efc6c84a4a4460e768c66da88c8b08a` |
| `src/modules/Tenancy/CloudVNA.Modules.Tenancy.Domain/Membership.cs` | 43 | `75c7bb43a355249e29e08d301ac6850875479efe34dc8e32287cf13572c3d92e` |
| `src/modules/Tenancy/CloudVNA.Modules.Tenancy.Infrastructure/Persistence/Configurations/RoleConfiguration.cs` | 47 | `35e04efee073f5a98f14e8616d818c075ed95f842f28b5009614a1631836ba86` |
| `src/modules/Tenancy/CloudVNA.Modules.Tenancy.Infrastructure/Persistence/Configurations/RolePermissionConfiguration.cs` | 44 | `75c63bdf93eaef5b06c022b45f3ec33dfc1f2f93a0249dd1c7c8bfe3fc4e3d89` |
| `src/infrastructure/CloudVNA.Infrastructure/Persistence/CloudVnaDbContext.cs` | 98 | `b0f73f66d9666b41b8ca55f80845aad185259f8139aaee143b0c16fcbf2718f6` |
| `src/infrastructure/CloudVNA.Infrastructure/Migrations/20270102063322_AddTenancyRbacRoles.cs` | 94 | `aa45e0533c5f1620ecde36c274df16412438d486179d77d5a082dcebe8e655c6` |
| `tests/unit/CloudVNA.UnitTests/TenancyRbacModelTests.cs` | 133 | `74ed7993f9f2d562dc6d2bb99dd008b5ec758e7d7080915442bace5004c8bbd3` |
| `tests/integration/CloudVNA.RlsPrimitiveTests/TenancyRbacRlsTests.cs` | 91 | `46a4591bece436e9d8deb3eb8e2109e00e13d2e54016e234f8d4b0438f7e6f57` |
| `docs/verification/artifacts/m2/test-results/t01-s01-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m2/test-results/t01-s01-build.log` | 74 | `b85d42f438a88431194dd57aae911ed0c30777a142a61ac5c415351f76ff02cf` |
| `docs/verification/artifacts/m2/test-results/t01-s01-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m2/test-results/t01-s01-unit-focused.log` | 5 | `b31cf50ae1d4c022d746783f176fe74a7bbe2405e45aa8b8ebc1f08b18d95bf4` |
| `docs/verification/artifacts/m2/test-results/t01-s01-unit-full.log` | 5 | `c9757ba6df15941eb9394cb7bfa81185b227901377ee1f128ee5c5f46cdea97c` |
| `docs/verification/artifacts/m2/test-results/t01-s01-architecture.log` | 5 | `0d2ce96f56368bd006a4514b7c4d0cb62656562c63aed49c60b6f77b1ec04c91` |
| `docs/verification/artifacts/m2/test-results/t01-s01-rls.log` | 18 | `fcba2631ad45b0277bbc645b446fb7e45bde4470afe3e1a858b829be8e27ad95` |
| `docs/verification/artifacts/m2/test-results/t01-s01-s3-contract.log` | 19 | `9b3a7173db2df13d3b97390ff299bb9a355e86ae11686a091b9b64135d928223` |
| `docs/verification/artifacts/m2/test-results/t01-s01-x0-regression.log` | 32 | `17d18cc98fafd3dda28dc5d66c4230a01a4e5a05ca321731df679c69ffa739be` |
| `docs/verification/artifacts/m2/test-results/t01-s01-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

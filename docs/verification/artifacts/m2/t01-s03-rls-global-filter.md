# CVNA-M2-T01-S03 RLS 与 EF 全局过滤器实现证据

- 日期：2027-01-02
- 分支：`feat/m1-t05-s01-encryption-contracts`（工作区未提交）
- 任务定义：[08_里程碑子任务分解与依赖关系.md](../../../dev/08_里程碑子任务分解与依赖关系.md) `CVNA-M2-T01-S03`（RLS/全局过滤器实现：实现 tenancy 相关表 RLS 策略与 EF 全局过滤器；判据：跨租户访问被拒；未设上下文 fail-closed）
- 关联用例：`TC-MT-002` 扩展（新租户表 RLS 覆盖）、`TC-MT-007`/`TC-MT-008` 数据层隔离
- 依赖：`CVNA-M2-T01-S02` 已完成

## 1. 实现范围与设计

1. **RLS 策略落库**：[20270102063322_AddTenancyRbacRoles.cs](../../../../src/infrastructure/CloudVNA.Infrastructure/Migrations/20270102063322_AddTenancyRbacRoles.cs) 对 `tenancy.role`、`tenancy.role_permission` 调用 `RlsPolicySql.EnableForTenantTable`，生成 `ENABLE ROW LEVEL SECURITY`、`FORCE ROW LEVEL SECURITY`、`tenant_isolation_policy`（`USING`/`WITH CHECK` 均绑定 `app.tenant_id`，仅授予 `cvna_app`/`cvna_worker`）与表级权限；`Down` 对称撤销策略并删表。
2. **EF 全局查询过滤器**：`Role`/`RolePermission` 继承 `TenantScopedEntity` 并实现 `ITenantScoped`；[CloudVnaDbContext.cs](../../../../src/infrastructure/CloudVNA.Infrastructure/Persistence/CloudVnaDbContext.cs) 的 `OnModelCreating` 通过反射自动为全部 `ITenantScoped` 实体挂载 `HasQueryFilter(entity => entity.TenantId == CurrentTenantId)`；`CurrentTenantId` 在缺少上下文时为 `Guid.Empty`（无数据可见），不回退默认租户。
3. **上下文缺失 fail-closed**：`TenantRlsCommandInterceptor` 拦截会话级 `SET app.tenant_id`；`TenantContextRlsInterceptor`/`RequireTenantId` 在无上下文时抛出 `TenantContextMissingException`；数据库层无 `app.tenant_id` 时策略谓词为 NULL，读写均拒绝。
4. **验证**：新增 [TenancyRbacRlsTests.cs](../../../../tests/integration/CloudVNA.RlsPrimitiveTests/TenancyRbacRlsTests.cs) 在真实 PostgreSQL 16 + 非 Owner/NOBYPASSRLS 角色 `cvna_app` 上验证表结构、RLS 强制、策略谓词、`RlsReadinessCheck` 健康、无上下文 0 行与写入 42501、跨租户读 0 行/跨租户写 42501。

## 2. 测试与验证结果

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁文件恢复 | `dotnet restore CloudVNA.sln --locked-mode` → [t01-s03-restore.log](test-results/t01-s03-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t01-s03-build.log](test-results/t01-s03-build.log) | Pass（`BUILD_EXIT=0`，0 Warning / 0 Error） |
| 代码格式 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t01-s03-format.log](test-results/t01-s03-format.log) | Pass（`FORMAT_EXIT=0`） |
| S03 聚焦单元测试 | `--filter "Requirement=CVNA-M2-T01-S03"` → [t01-s03-unit-focused.log](test-results/t01-s03-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `CloudVNA.UnitTests` → [t01-s03-unit-full.log](test-results/t01-s03-unit-full.log) | Pass（269/269） |
| 架构测试 | `CloudVNA.ArchitectureTests` → [t01-s03-architecture.log](test-results/t01-s03-architecture.log) | Pass（52/52） |
| RLS 集成回归 | `scripts/postgres/run-rls-primitive-tests.sh` → [t01-s03-rls.log](test-results/t01-s03-rls.log) | Pass（54/54，含 `Tenancy_role_tables_enforce_rls...`） |
| S3 契约回归 | `scripts/storage/run-s3-provider-contract-tests.sh` → [t01-s03-s3-contract.log](test-results/t01-s03-s3-contract.log) | Pass（40/40） |
| X0 回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t01-s03-x0-regression.log](test-results/t01-s03-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`） |
| 治理检查 | `python3 scripts/ci/check-governance-config.py` → [t01-s03-governance.log](test-results/t01-s03-governance.log) | Pass（`result: PASS`） |

首跑记录：本子任务首次流水线执行全绿（`UNIT_FOCUSED_EXIT=0`、`RLS_EXIT=0`），无失败重试；真实 PostgreSQL 输出 `T01_S03_RLS=PASS rls_forced_tables=2 policies=2 no_context_rows=0/0 cross_tenant_reads=0 cross_tenant_writes_denied=2 readiness_healthy=true`。

## 3. 用例与断言证据

- **实体租户作用域**（`Tenancy_entities_are_tenant_scoped_and_require_non_empty_tenant_id`，`Requirement=CVNA-M2-T01-S03`）：断言 `Role`/`RolePermission`/`Membership`/`RoleAssignment` 均实现 `ITenantScoped`，空 `TenantId` 构造抛出 `ArgumentException`。
- **真实 PG RLS**（`Tenancy_role_tables_enforce_rls_cross_tenant_isolation_and_fail_closed_without_context`）：断言 `pg_tables` 存在 2 张新表、`pg_class.relrowsecurity/relforcerowsecurity` 均为真、`pg_policies` 策略 2 条且 `qual`/`with_check` 均含 `app.tenant_id`；`RlsReadinessCheck.EvaluateAsync` 健康；无上下文 `cvna_app` 查询 0 行、插入抛 `42501`；Tenant A 上下文跨租户查询 0 行、跨租户插入 `42501`；切换 Tenant B 后仅见 B 数据。
- **迁移回归**：`MigrationRegressionTests` 校验 9 个迁移下 tenancy 4 张租户表 `RlsForcedTables=4`、`Policies=4`、`CompliantPolicyCount=4`，回滚/重放一致。

## 4. 结论与后续

- `CVNA-M2-T01-S03` 完成判据满足：tenancy 新增表 RLS ENABLE+FORCE 与 EF 全局过滤器生效，无上下文 fail-closed、跨租户读写被拒；全部门禁回归通过。
- 证据边界：本地 PostgreSQL 16 容器证据；未使用真实外部数据库/云环境。
- 下一子任务：`CVNA-M2-T01-S04`（模型/RBAC 测试与证据）。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `src/modules/Tenancy/CloudVNA.Modules.Tenancy.Domain/Role.cs` | 47 | `9566f46f977886589488cce007143f7f1b2d4c2468771f7f69d9e2561e16c031` |
| `src/modules/Tenancy/CloudVNA.Modules.Tenancy.Domain/RolePermission.cs` | 44 | `af39f75b47848687ebae7c64dfd31b7b22b1baa02a91a5585c8ec39adb5a3231` |
| `src/modules/Tenancy/CloudVNA.Modules.Tenancy.Infrastructure/Persistence/Configurations/RoleConfiguration.cs` | 47 | `35e04efee073f5a98f14e8616d818c075ed95f842f28b5009614a1631836ba86` |
| `src/modules/Tenancy/CloudVNA.Modules.Tenancy.Infrastructure/Persistence/Configurations/RolePermissionConfiguration.cs` | 44 | `75c63bdf93eaef5b06c022b45f3ec33dfc1f2f93a0249dd1c7c8bfe3fc4e3d89` |
| `src/infrastructure/CloudVNA.Infrastructure/Persistence/CloudVnaDbContext.cs` | 98 | `b0f73f66d9666b41b8ca55f80845aad185259f8139aaee143b0c16fcbf2718f6` |
| `src/infrastructure/CloudVNA.Infrastructure/Migrations/20270102063322_AddTenancyRbacRoles.cs` | 94 | `aa45e0533c5f1620ecde36c274df16412438d486179d77d5a082dcebe8e655c6` |
| `tests/integration/CloudVNA.RlsPrimitiveTests/TenancyRbacRlsTests.cs` | 91 | `46a4591bece436e9d8deb3eb8e2109e00e13d2e54016e234f8d4b0438f7e6f57` |
| `tests/unit/CloudVNA.UnitTests/TenancyRbacModelTests.cs` | 133 | `74ed7993f9f2d562dc6d2bb99dd008b5ec758e7d7080915442bace5004c8bbd3` |
| `docs/verification/artifacts/m2/test-results/t01-s03-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m2/test-results/t01-s03-build.log` | 74 | `2c25d04a78733da91c9fb37ac02ea420ff164c177b2c84e4b95e023303ff49ff` |
| `docs/verification/artifacts/m2/test-results/t01-s03-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m2/test-results/t01-s03-unit-focused.log` | 5 | `5b88396e1d5a8393bb0890d71339c039b318a56a7db1731364f277ba6e6f6fda` |
| `docs/verification/artifacts/m2/test-results/t01-s03-unit-full.log` | 5 | `a36db5c7d76dce9a266e4828527ff9c2f76958854d244f89a168cd4ccd85f3ed` |
| `docs/verification/artifacts/m2/test-results/t01-s03-architecture.log` | 5 | `905edd51a604efe09a9afa20385f963bfdb690410821f5f627987d2108d359a4` |
| `docs/verification/artifacts/m2/test-results/t01-s03-rls.log` | 18 | `ce558b2ec6eaa3525783d0925537ce05f34f57d1ce78af56cf644fb4430aece9` |
| `docs/verification/artifacts/m2/test-results/t01-s03-s3-contract.log` | 19 | `1b32e6322e116168fd5de0b60de426276cc2283c6156c62dd1719ec40cad001b` |
| `docs/verification/artifacts/m2/test-results/t01-s03-x0-regression.log` | 32 | `73d54c85eafdbfe5fcad64fa6b55b1e8d166910841e063d01c30bd218876b569` |
| `docs/verification/artifacts/m2/test-results/t01-s03-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

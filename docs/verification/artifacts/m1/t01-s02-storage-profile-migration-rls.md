# CVNA-M1-T01-S02 交付与验证证据：StorageProfile 迁移、租户 RLS 与全局过滤器

## 1. 元数据

| 字段 | 值 |
|---|---|
| 需求编号 | `CVNA-M1-T01-S02` |
| 所属主任务 | `CVNA-M1-T01`（Profile 模型与密钥引用，保持 `进行中`，按全量 AND roll-up 仍为 `0%`） |
| 里程碑 / 阶段 | `M1`（`执行中`，`E1 = Pass` 2026-12-31，按 `CR-Gate-2026-0001` 本地等价环境） |
| 架构基线 | `CVNA-ARCH-1.2.1` |
| 基线提交 | `6ab3963`（`main`，S01 合入后） |
| 取证日期（UTC） | `2026-12-31` |
| 验收范围 | `TC-MT-020` 单租户归属/跨租户拒绝；`TC-STO-001` Profile RLS/隔离；迁移在真实 PostgreSQL 可重复执行并回滚 |
| 生产依赖边界 | 本子任务不连接 S3/MinIO/KMS；仅在本地 PostgreSQL 16 验证数据库 schema、RLS 与 EF Core 查询过滤器；真实 AWS 补证仍登记 `R-022`（Open） |
| 个人开发者签署 | `Hansen`（个人开发者模式，按角色帽权自评；无第二独立评审人，不冒签任何外部角色） |

## 2. 产物清单与 SHA-256

| 产物 | SHA-256 |
|---|---|
| `src/modules/Storage/CloudVNA.Modules.Storage.Infrastructure/Persistence/Configurations/StorageProfileConfiguration.cs` | `b1daaa36f7f905c1e9856a20c9f4aa31e77e081ee9d90d1f20f1c48662089005` |
| `src/infrastructure/CloudVNA.Infrastructure/Migrations/20261231120003_AddStorageProfile.cs` | `76e8b5c8280eb7d382696a82f03fac62dd6e597d6877d0d5aba2c1bd9b8494cc` |
| `src/infrastructure/CloudVNA.Infrastructure/Migrations/20261231120003_AddStorageProfile.Designer.cs` | `dda2752f2eb7c921daf81dd7939c739e453f289df36287b08430220401beb757` |
| `src/infrastructure/CloudVNA.Infrastructure/Migrations/CloudVnaDbContextModelSnapshot.cs` | `c389d23950bacb760400127e560bf739e874b7db044d43679fa70768990b6032` |
| `src/infrastructure/CloudVNA.Infrastructure/Persistence/CloudVnaDbContext.cs` | `3a5f148720708b47f7bd8880dab1b32f254c432e4388f1095ade9aaa70384eb5` |
| `src/modules/Storage/CloudVNA.Modules.Storage.Infrastructure/CloudVNA.Modules.Storage.Infrastructure.csproj` | `f14321f7bf07f1b905815e59c32188fc239f08ef7974bc31dbb929569d3ad8b` |
| `src/infrastructure/CloudVNA.Infrastructure/CloudVNA.Infrastructure.csproj` | `c4cd172ee84b80433e169810a01976fc85d64e2eeb36f26cbc4b7f313fd969cf` |
| `tests/integration/CloudVNA.RlsPrimitiveTests/StorageProfileRlsTests.cs` | `3f217aa810bf558c102ea16c4b96a607f4f5a2805bc3ad6d01597a8769ecf24e` |
| `tests/integration/CloudVNA.RlsPrimitiveTests/MigrationRegressionTests.cs` | `bd3b4f92bf17a06a1ebb3c9172f5ef57b5822581e88352b816c560213331ef22` |
| `tests/integration/CloudVNA.RlsPrimitiveTests/RlsTestFixture.cs` | `6fed0186919a90b1b2119de7d6e34d743fed0efea59951d626d27630630b71f3` |
| `docs/verification/artifacts/m1/test-results/t01-s02-restore.log` | `40d104602671164ab3958225da3e1c8cabd55f0251d6df6bc911d9d5a24f44ce` |
| `docs/verification/artifacts/m1/test-results/t01-s02-build.log` | `241247df998feca3c0dba1509a3d32cb508391e109de47b11e069995c9569827` |
| `docs/verification/artifacts/m1/test-results/t01-s02-rls-postgres.log` | `956e7531c6eb4fae37730bd52c49afb4ca4145583e6a6daf5a23348ba8ac31283` |
| `docs/verification/artifacts/m1/test-results/t01-s02-architecture.log` | `1984b38323fe94ea5161c41182469f2b9b2a43a9643d5be9f5c34b8c94d0371f` |
| `docs/verification/artifacts/m1/test-results/t01-s02-unit.log` | `a9363b08768fa7663f16a3c77327a6e8d2e69a2b5455252a7a4fa175c52ffa97` |
| `docs/verification/artifacts/m1/test-results/t01-s02-static-checks.log` | `029076a33eac430c9ffd5036de2f207029eb68f64778de14ba3b108e170dc2eb` |
| `docs/verification/artifacts/m1/test-results/t01-s02-x0-regression.log` | `05d00cbc302e69d27f787c53a858dae01ec9e4513c69527667f48e16af8a00d8` |
| `scripts/verify-x0-gate-t10-review.sh`（仅将第 4 项“源码零变更”核对固定到历史评审区间 `d0e8529..c4a51f5`，避免 M1 合理源码变更造成误报；未改冻结 M0 证据） | `eb608019996e973d77b24a2607258fdc3473ddaa16ea4f3cc9670a597640ce4c` |

> 上表哈希按提交前内容计算；本证据文档自身不列入哈希。迁移与快照由 EF Core 模型生成后手工补齐租户外键与 RLS 原语调用。

## 3. 实现摘要与 S01 设计映射

| 设计项（S01） | 实现位置与结果 |
|---|---|
| `storage.storage_profile` 18 列、无明文凭据列 | `StorageProfileConfiguration` 显式映射 18 列；`t01-s02-static-checks.log` 与迁移结构测试确认无 `access_key`/`secret_key`/`password`/`session_token` 等列 |
| 复合主键 `(tenant_id, id)` | EF 生成实际主键名 `PK_storage_profile`（与 S01 设计草稿中的小写名称存在大小写差异，实际数据库约束名以本迁移为准） |
| 租户外键 `ON DELETE RESTRICT` | 迁移内补齐命名外键 `fk_storage_profile_tenant` → `tenancy.tenant(id) ON DELETE RESTRICT` |
| 唯一 `(tenant_id, name)` | 唯一索引 `ux_storage_profile_tenant_name` |
| 每租户最多 1 个 Active 默认 Profile | 部分唯一索引 `ux_storage_profile_tenant_default_active`，过滤条件 `"default_for_new_objects" AND "status" = 'Active'` |
| 8 项 CHECK 约束 | provider=S3、encryption、lifecycle、status、active read/write、default 必须可写、容量上限、对象数上限均落库并由迁移结构测试核对计数 8 |
| 租户 RLS ENABLE + FORCE 与 schema USAGE | `storage` schema 授权给 `cvna_app`/`cvna_worker` 并调用 `RlsPolicySql.EnableForTenantTable("storage", "storage_profile")`；策略 `tenant_isolation_policy` 的 `USING`/`WITH CHECK` 均使用 `app.tenant_id` |
| EF Core 全局查询过滤器 | `StorageProfile` 继承 `ITenantScoped`，由 `CloudVnaDbContext` 自动注入 `TenantId == CurrentTenantId`；无上下文返回 `Guid.Empty`，查询 0 行（fail-closed） |
| 迁移回归 | `MigrationRegressionTests` 由 4 迁移更新为 5 迁移，加入 Storage 表/RLS/策略/外键初始化断言及 partial down、down-to-zero 清空断言 |

## 4. 验证执行记录（本地真实 PostgreSQL 16）

| 验证项 | 命令/夹具 | 结果 |
|---|---|---|
| 锁定依赖还原 | `dotnet restore CloudVNA.sln --locked-mode` | 退出码 0（`t01-s02-restore.log`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` | 0 Warning / 0 Error（`t01-s02-build.log`） |
| PostgreSQL 16 容器 + 引导 RLS 角色 + 全量集成测试 | `scripts/postgres/run-rls-primitive-tests.sh --logger "console;verbosity=normal"` | 41/41 通过（`t01-s02-rls-postgres.log`），含 3 项 S02 专项测试与既有迁移/RLS/Outbox/Audit 回归 |
| StorageProfile 专项测试 1 | `Migration_creates_storage_profile_constraints_rls_and_indexes` | 18 列、1 外键、8 CHECK、RLS FORCE=1、兼容策略=1、schema USAGE=true、2 唯一索引、1 状态索引、0 禁用凭据列 |
| StorageProfile 专项测试 2 | `Ef_query_filter_and_rls_isolate_profiles_by_tenant` | 租户 A 仅见 A（1 行）、租户 B 仅见 B（1 行）、无上下文 EF 查询 0 行、原始连接未设置 `app.tenant_id` 查询 0 行、设置后各见 1 行 |
| StorageProfile 专项测试 3 | `Rls_denies_cross_tenant_insert_and_db_constraints_enforce_default_and_uniqueness` | 跨租户 INSERT `42501` 拒绝；同租户第二个默认 Active Profile `23505`；同租户重名 `23505`；不同租户同名允许 |
| 迁移可逆/幂等回归 | `MigrationRegressionTests`（随全量测试运行） | 5 迁移初始快照、重复迁移与回滚到部分/零迁移通过，`storage` 表与策略清零且 schema USAGE=false |
| 架构测试 | `dotnet test tests/architecture/CloudVNA.ArchitectureTests/... -c Release --no-build` | 52/52 通过（`t01-s02-architecture.log`） |
| 单元测试 | `dotnet test tests/unit/CloudVNA.UnitTests/... -c Release --no-build` | 3/3 通过（`t01-s02-unit.log`） |
| 静态检查 | S02 静态检查脚本（迁移/配置/DbContext/无明文凭据/DSL 谓词） | `STATIC_CHECKS_PASS= True`（`t01-s02-static-checks.log`） |

> 本轮集成测试使用真实本地 PostgreSQL 16 容器（`cvna_app` 最小权限角色 + RLS FORCE）；不涉及 S3/MinIO/KMS 外部服务，不引用也不冒充真实 AWS 资源验证。

## 5. 验收判据对照

| 判据 | 证据 | 结论 |
|---|---|---|
| StorageProfile 迁移创建表、约束、唯一/部分唯一索引、外键 | `StorageProfileRlsTests.Migration_*` + 静态检查日志 | Pass |
| 租户 RLS 与 EF 全局过滤器均单租户归属、跨租户不可见/拒绝 | `Ef_query_filter_and_rls_isolate_profiles_by_tenant`、`Rls_denies_cross_tenant_insert_*` | Pass |
| 迁移可重复执行并可回滚 | `MigrationRegressionTests.Repeated_migrations_and_rollback_cycles_are_reversible_and_idempotent` | Pass |
| 无明文凭据列 | 迁移结构断言 0 命中 + 静态检查 0 命中 | Pass |
| 未提前宣称 S03 模型测试完成 | S03 仍为 `未开始`；本证据仅覆盖 schema/迁移/RLS/全局过滤器 | 如实标注 |

## 6. 评审与残余事项

- **评审结论**：`CVNA-M1-T01-S02` 满足本子任务验收判据，标记 `Done`（C1–C4 = `1/1/1/1`，`100%`）；证据均可由仓库内文件与日志复核。
- **父任务 `CVNA-M1-T01`**：`S01`/`S02` 完成，`S03`（模型测试与最终证据）未开始；按全量 AND roll-up 父任务 `C1–C4` 仍为 `0/0/0/0`、进度保持 `0%`，状态保持 `进行中`，不得手工抬高。
- **残余/后续**：`CVNA-M1-T01-S03` 需补齐领域层模型测试与最终证据；真实 AWS S3/IAM/KMS 验证按 `CR-Gate-2026-0001` 仍为研发期本地等价口径，`R-022` 保持 `Open` 待生产发布前补证。
- **约束核对**：未改写冻结的 M0/X0 证据；未虚构第二评审人或外部角色；已保留 `05` 中 X0 历史快照文本，`scripts/verify-x0-gate-t10-review.sh` 复核 `PASS_COUNT=12 FAIL_COUNT=0`（`t01-s02-x0-regression.log`）。

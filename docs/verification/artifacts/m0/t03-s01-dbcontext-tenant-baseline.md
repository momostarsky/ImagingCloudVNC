# CVNA-M0-T03-S01 证据：DbContext 与租户实体基线模型

## 1. 元数据

| 字段 | 值 |
| --- | --- |
| 需求编号 | `CVNA-M0-T03-S01` |
| 所属主任务 | `CVNA-M0-T03`（持久化存储与多租户强制执行底座） |
| 架构基线 | `CVNA-ARCH-1.2.1` |
| 取证日期（UTC） | `2026-12-29T12:09:56Z` |
| 取证基态 | `12802d0f54f61c65449c238a7796104313222575`（`CVNA-M0-T02-S04` 提交）+ 本子任务工作树变更 |
| 验收判据 | 模型可编译、迁移可生成；仅一个 DbContext 入口 |
| 个人开发者签署 | `Hansen`（个人开发者自评，无独立复核人；本证据不冒签任何其他角色） |

## 2. 产物清单与 SHA-256

| 产物 | SHA-256 |
| --- | --- |
| `src/infrastructure/CloudVNA.Infrastructure/CloudVNA.Infrastructure.csproj` | `41a8d85054a7755a81365f8ed6c76243bce719f276f74c23e85b07c7d58f69bd` |
| `src/infrastructure/CloudVNA.Infrastructure/packages.lock.json` | `a36c032eaa4c0a7d9a5d4412ecd76201ddc5fd60447368ce28b269aa13985aa3` |
| `src/infrastructure/CloudVNA.Infrastructure/Persistence/CloudVnaDbContext.cs` | `c7400792c60ff963be930f94d751ac3384c061f065121c83cabe5256d4677032` |
| `src/infrastructure/CloudVNA.Infrastructure/Persistence/CloudVnaDbContextFactory.cs` | `75638c88424a0d7e6b481a95a6cfd9e76358420c678b66e224a12192fc436027` |
| `src/infrastructure/CloudVNA.Infrastructure/Migrations/20261229120728_InitialTenancyBaseline.cs` | `68bd092dfe2434616f67b8568480a041b22685a9838dda33a02f5f2db4a70239` |
| `src/infrastructure/CloudVNA.Infrastructure/Migrations/20261229120728_InitialTenancyBaseline.Designer.cs` | `47283b39c6f21d4874db8416e72f7be3f28302633d761151271e13fd99d2012d` |
| `src/infrastructure/CloudVNA.Infrastructure/Migrations/CloudVnaDbContextModelSnapshot.cs` | `852467aeba327fd8603c00dd5e22e2b2b012bf07727578a84ef1f3e3f24c3c64` |
| `src/modules/BuildingBlocks/CloudVNA.Modules.BuildingBlocks.Domain/ITenantScoped.cs` | `18e2acfe4ec5b824e3a72f2cfe0a6632942faa70ef4483f7a4e7fdc322cd3762` |
| `src/modules/BuildingBlocks/CloudVNA.Modules.BuildingBlocks.Domain/TenantScopedEntity.cs` | `c2b18a2e5f13f25bca2faed5ed4136e087b62ad53d6def54f2161b9cc6275c96` |
| `src/modules/Tenancy/CloudVNA.Modules.Tenancy.Domain/Tenant.cs` | `ab72b445e79ac46dc941bd83ef3d3ab3f5bfc71042a073ebcdf8f32a0dfe235f` |
| `src/modules/Tenancy/CloudVNA.Modules.Tenancy.Domain/TenantStatus.cs` | `d17e993a749939f9436ab74ef9afda23a2280802c15381ebcccb1afb51ba12b5` |
| `src/modules/Tenancy/CloudVNA.Modules.Tenancy.Domain/Membership.cs` | `de769c46830092c4235db45fa51692deb86ffecdf4912c24c68287eb5bf76647` |
| `src/modules/Tenancy/CloudVNA.Modules.Tenancy.Domain/MembershipStatus.cs` | `c270e92fb38bcda136bd0a9c8465751d7497dd4cadf374d78a285194b164cd7b` |
| `src/modules/Tenancy/CloudVNA.Modules.Tenancy.Domain/RoleAssignment.cs` | `1f1ad1f2e850b61aa568e499003f18f5b0e9b44d59c5c64e6065de9f38361770` |
| `src/modules/Tenancy/CloudVNA.Modules.Tenancy.Infrastructure/CloudVNA.Modules.Tenancy.Infrastructure.csproj` | `91f12d8a66ffef9c8ce8ff001a8b4ab2f8ee56dafdb1bcf08c264820142c045c` |
| `src/modules/Tenancy/CloudVNA.Modules.Tenancy.Infrastructure/Persistence/Configurations/TenantConfiguration.cs` | `7268d8f9e5b0d89ccf42d61005ef4e78907856e1ebdcbcf10a509e8be6ce502b` |
| `src/modules/Tenancy/CloudVNA.Modules.Tenancy.Infrastructure/Persistence/Configurations/MembershipConfiguration.cs` | `c0468370b38c2e577c7335f49c3726749114144145d9b7a447457f42c19851d1` |
| `src/modules/Tenancy/CloudVNA.Modules.Tenancy.Infrastructure/Persistence/Configurations/RoleAssignmentConfiguration.cs` | `d25a0ec879d12260a1d17f7bf8e111479c211f14aef072b5a065d9de8892be29` |
| `tests/architecture/CloudVNA.ArchitectureTests/PersistenceArchitectureTests.cs` | `81ff1cc74ab82345a308acfe05e6e19a5516eaf2ee7af78308991d51d40c2858` |
| `tests/architecture/CloudVNA.ArchitectureTests/ArchitecturePolicy.cs` | `47d8c4bf10c7178bb6377639679c02c2101f5fd2e4278faebe3aadb519895d3d` |
| `tests/architecture/CloudVNA.ArchitectureTests/SourceTableAccessRule.cs` | `43ce20cc0ead9a04475b4af8c5b9184cb2b29ddb858c2bb0af49e3d11689b26a` |
| `docs/verification/artifacts/m0/test-results/t03-s01-architecture.trx` | `79a4773924e9f1a6f8534d3648f52a9f084d3a63407e620c0ec6a227103503f4` |
| `Directory.Packages.props` | `5b3ee6d48b2e8d731075e3d214533c37f48b3b3d5dff31251ebba94130ef4ed8` |
| `CloudVNA.sln` | `2db596897d419bdeea3304547031228e111e5494511d26942bffd1a447232ecf` |

## 3. 实现说明

- **单一 DbContext 入口**：`CloudVnaDbContext` 位于 `src/infrastructure/CloudVNA.Infrastructure/Persistence/CloudVnaDbContext.cs`，`sealed` 且仅暴露一个构造函数；`CloudVNA.Infrastructure` 是仓库唯一包含 `DbContext` 派生类的项目。
- **租户公共字段**：`BuildingBlocks.Domain` 定义 `ITenantScoped`（仅 `Guid TenantId { get; }`）与 `TenantScopedEntity`（`tenant_id` 公共列、`protected set` 防止租户归属被外部任意改写）。`Membership` 与 `RoleAssignment` 继承该基类并映射 `tenant_id`；`tenant` 为全局租户注册表，使用 `id` 标识租户实例。
- **基线实体与表映射**：
  - `tenancy.tenant`：`id` 主键、`status`（`Active`/`Disabled`）、`country`、`time_zone`；
  - `tenancy.membership`：复合主键 `(tenant_id, id)`、`user_id`、`status`，带租户外键与活跃成员唯一过滤索引 `ux_membership_tenant_user_active`；
  - `tenancy.role_assignment`：复合主键 `(tenant_id, id)`、`membership_id`、`role_code`，带租户安全复合外键 `(tenant_id, membership_id)` 与唯一索引 `ux_role_assignment_tenant_membership_role`。
- **配置组合方式**：`CloudVnaDbContext` 通过显式登记的模块配置程序集清单应用 `IEntityTypeConfiguration`，当前登记 `Tenancy.Infrastructure`；`Tenancy.Infrastructure` 只引用本模块 `Application`/`Domain` 与 EF Core 包，未跨模块引用。
- **设计时工厂**：`CloudVnaDbContextFactory` 设置 PostgreSQL 16 兼容版本与迁移程序集；仅在未设置环境变量 `CLOUDVNA_DESIGN_CONNECTION` 时使用无密码本地占位连接串，仅用于生成迁移，不用于运行时连接。
- **首个基线迁移**：`20261229120728_InitialTenancyBaseline` 由 EF Core 10 实际生成，包含 `tenancy` schema、3 张表、`tenant_id` 列、复合主键/外键/索引/约束；`CloudVnaDbContextModelSnapshot` 与之匹配。

## 4. 实测结果与验收判据对照

| 验收判据 | 实测证据 | 结论 |
| --- | --- | --- |
| 模型可编译 | `dotnet restore CloudVNA.sln --locked-mode` 成功；`dotnet build CloudVNA.sln -c Release --no-restore` 输出 `Build succeeded. 0 Warning(s) 0 Error(s)` | **Pass** |
| 迁移可生成 | `dotnet ef migrations add InitialTenancyBaseline ... --output-dir Migrations` 退出码 0 并生成迁移与快照；`dotnet ef migrations has-pending-model-changes ... --configuration Release --no-build` 输出 `No changes have been made to the model since the last migration.`；`dotnet ef migrations script ... --idempotent` 退出码 0 并生成 3 张 `tenancy` 表 DDL | **Pass** |
| 仅一个 DbContext 入口 | 架构测试 `Repository_has_exactly_one_DbContext_entry_point` 通过（源码扫描仅命中 `src/infrastructure/CloudVNA.Infrastructure/Persistence/CloudVnaDbContext.cs`）；负向测试 `DbContext_rule_detects_additional_DbContext_declarations` 证明出现第二个派生类会被识别；架构测试总计 `48/48 Passed`（TRX 已归档） | **Pass** |

`migration script` 关键 DDL 摘要（离线生成，未连接数据库）：

```sql
CREATE TABLE tenancy.tenant (id uuid NOT NULL, status ..., country ..., time_zone ..., CONSTRAINT "PK_tenant" PRIMARY KEY (id));
CREATE TABLE tenancy.membership (tenant_id uuid NOT NULL, id uuid NOT NULL, ..., CONSTRAINT "PK_membership" PRIMARY KEY (tenant_id, id));
CREATE TABLE tenancy.role_assignment (tenant_id uuid NOT NULL, id uuid NOT NULL, membership_id uuid NOT NULL, ..., CONSTRAINT "PK_role_assignment" PRIMARY KEY (tenant_id, id));
```

## 5. 复现命令

```bash
dotnet restore CloudVNA.sln --locked-mode
dotnet build CloudVNA.sln -c Release --no-restore -v minimal
dotnet ef migrations has-pending-model-changes \
  --project src/infrastructure/CloudVNA.Infrastructure/CloudVNA.Infrastructure.csproj \
  --startup-project src/infrastructure/CloudVNA.Infrastructure/CloudVNA.Infrastructure.csproj \
  --configuration Release --no-build
dotnet ef migrations script \
  --project src/infrastructure/CloudVNA.Infrastructure/CloudVNA.Infrastructure.csproj \
  --startup-project src/infrastructure/CloudVNA.Infrastructure/CloudVNA.Infrastructure.csproj \
  --configuration Release --no-build --idempotent -o /tmp/cvna-initial-baseline.sql
dotnet test tests/architecture/CloudVNA.ArchitectureTests/CloudVNA.ArchitectureTests.csproj \
  -c Release --no-build \
  --logger "trx;LogFileName=t03-s01-architecture.trx" \
  --results-directory "$(pwd)/docs/verification/artifacts/m0/test-results"
```

## 6. 范围边界声明

- 本证据仅覆盖 `CVNA-M0-T03-S01`：`CloudVnaDbContext`、租户公共字段模型与首个基线迁移骨架。
- **未**实现或声称完成：RLS 策略与 `SET LOCAL` 上下文机制（`S02`）、RLS 原语级测试与 `TC-MT-001`–`006`（`S03`）、迁移回归与证据归档（`S04`）、`events`/`audit` schema、`M0-T03` 父任务 `C1–C4` 准出、`X0` 全量准出。
- 本证据中迁移脚本仅离线生成验证，未对真实数据库执行；数据库连接与 RLS 行为待后续子任务及 CI 环境验证。
- 未修改或预填 `X0` 门禁结论、未虚构测试结果或复核人。

## 7. 个人开发者评审结论

| 项目 | 结果 |
| --- | --- |
| `CVNA-M0-T03-S01` 子任务评审 | `Pass`（个人开发者自评，`Hansen`） |
| 评审日期 | `2026-12-29` |
| 复核方式 | `dotnet restore --locked-mode`、`dotnet build -c Release`、`dotnet ef` 迁移/模型一致性检查、`dotnet test`（48/48）与 TRX/哈希核验 |
| 备注 | 本次修复既有架构规则对 `BuildingBlocks` 共享内核引用的误报（`SourceTableAccessRule`），并新增单 DbContext 防护测试；全部测试通过后方归档证据。 |

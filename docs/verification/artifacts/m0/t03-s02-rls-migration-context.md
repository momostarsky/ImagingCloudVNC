# CVNA-M0-T03-S02 证据：迁移链与 RLS 策略落库

## 1. 元数据

| 字段 | 值 |
| --- | --- |
| 需求编号 | `CVNA-M0-T03-S02` |
| 所属主任务 | `CVNA-M0-T03`（持久化存储与多租户强制执行底座） |
| 架构基线 | `CVNA-ARCH-1.2.1` |
| 取证日期（UTC） | `2026-12-29T12:25:30Z` |
| 取证基态 | `5fc806239c9c105de9317f5a164d6b90c5e5dad0`（`CVNA-M0-T03-S01` 提交）+ 本子任务工作树变更 |
| 验收判据 | 迁移 up/down 可执行；缺失上下文时 fail-closed |
| 个人开发者签署 | `Hansen`（个人开发者自评，无独立复核人；本证据不冒签任何其他角色） |

## 2. 产物清单与 SHA-256

| 产物 | SHA-256 |
| --- | --- |
| `src/infrastructure/CloudVNA.Infrastructure/Migrations/20261229122143_AddTenantRlsPolicies.cs` | `352930f5b899fcde5eefc31b372f194ac2e4f4c9f6f5f9d1713ca93ee9f71c6d` |
| `src/infrastructure/CloudVNA.Infrastructure/Migrations/20261229122143_AddTenantRlsPolicies.Designer.cs` | `04ee21841ae91a86d05522a33ef69a2e53e27a8cf9bef917b4b13da27d5ff56c` |
| `src/infrastructure/CloudVNA.Infrastructure/Persistence/Rls/RlsPolicySql.cs` | `ad78a1bcc68bade9110b38bfad2b27e38eef820a5380006afd25ea88eb6e91d8` |
| `src/infrastructure/CloudVNA.Infrastructure/Persistence/Rls/TenantRlsSession.cs` | `a3620d13e24c51fe88e93ee633c5a43f9f2a821e9895d0cd7ee9edddcf0c4f89` |
| `scripts/postgres/bootstrap-rls-roles.sql` | `6316bf6884ddf18120529abb03de9ee4080126c213bf027bebfeb771315ab995` |
| `docs/verification/artifacts/m0/test-results/t03-s02-architecture.trx` | `3026bac89bc152d1b8519ecfda25d9feaa1c8f09a0ebc39df7a54281f01ac594` |

## 3. 实现说明

- **PG 迁移链**：在 `20261229120728_InitialTenancyBaseline` 之后新增 `20261229122143_AddTenantRlsPolicies`，由统一 `CloudVnaDbContext` 迁移链执行；`Up` 对当前全部带 `tenant_id` 的租户表（`tenancy.membership`、`tenancy.role_assignment`）启用并强制 RLS，`Down` 对称撤销权限、删除 Policy、关闭 FORCE/ENABLE RLS。
- **RLS Policy**：每张租户表创建 `tenant_isolation_policy`，显式限定 `TO cvna_app, cvna_worker`（避免 `PUBLIC` 宽松策略），并使用：
  ```sql
  tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid
  ```
  作为 `USING` 与 `WITH CHECK`。`NULLIF(..., '')` 用于 PostgreSQL 在事务级 `SET LOCAL` 结束后保留空字符串 GUC 的场景：空值按缺失上下文处理，返回 0 行/拒绝写入，而不是触发类型转换错误；非法非 UUID 字符串仍转换失败（fail-closed）。
- **角色与授权**：`scripts/postgres/bootstrap-rls-roles.sql` 幂等创建 `cvna_migrator`、`cvna_app`、`cvna_worker`，三者均 `NOSUPERUSER NOBYPASSRLS` 且不可建库/建角色；迁移为 `cvna_app, cvna_worker` 授予 `tenancy` schema `USAGE` 与两张租户表 DML 权限，不向 `cvna_app` 开放 `tenancy.tenant` 表权限。
- **SET LOCAL 上下文机制**：`TenantRlsSession.SetLocalAsync` 仅允许在显式事务内调用，使用参数化 `SELECT set_config('app.tenant_id', @tenantId, true)`（事务级作用域，等价于 `SET LOCAL`），并在 `tenantId == Guid.Empty` 或未开启事务时直接拒绝执行。正式 `ITenantContext`/拦截器集成留待 `CVNA-M0-T04`。

## 4. 实测结果与验收判据对照

测试环境：本机 Docker `postgres:16`（`PostgreSQL 16.16`，临时容器 `cvna-m0-t03-s02-pg`，本地 trust 认证仅用于测试），数据库 `cloudvna` Owner 为 `cvna_migrator`；取证结束后容器已删除。

| 验收判据 | 实测证据 | 结论 |
| --- | --- | --- |
| 迁移 up 可执行 | 空库执行 `dotnet ef database update` 退出码 0，应用 `InitialTenancyBaseline` 与 `AddTenantRlsPolicies`；得到 3 张 `tenancy` 表、2 条 `tenant_isolation_policy`、两张租户表 `relrowsecurity=t` 且 `relforcerowsecurity=t` | **Pass** |
| 迁移 down 可执行 | 回退到 `InitialTenancyBaseline` 退出码 0，Policy 数 0 且 `relrowsecurity=f/relforcerowsecurity=f`；回退到 `0` 退出码 0，`tenancy` 表数 0、迁移历史 0；再次 up 退出码 0，恢复 3 表/2 Policy/2 条迁移记录 | **Pass** |
| 缺失上下文 fail-closed | 以非 Owner/`NOBYPASSRLS` 的 `cvna_app` 连接：无上下文 `SELECT` 两张租户表均返回 `0` 行；无上下文 `INSERT` 报 `new row violates row-level security policy`（非 0 退出）；设置 `app.tenant_id = Tenant A` 后事务内仅见 Tenant A 的 1 行 membership/1 行 role_assignment；跨租户 `INSERT` 被 `WITH CHECK` 拒绝；`COMMIT` 后同一事务结束连接上再次无上下文查询返回 `0` 行且无类型转换错误 | **Pass** |

补充核验：

- `dotnet restore CloudVNA.sln --locked-mode` 成功；`dotnet build CloudVNA.sln -c Release --no-restore`：`0 Warning(s) / 0 Error(s)`。
- `dotnet ef migrations has-pending-model-changes ... --configuration Release --no-build`：`No changes have been made to the model since the last migration.`。
- `cvna_migrator`/`cvna_app`/`cvna_worker` 角色属性核验：`rolsuper=false`、`rolbypassrls=false`。
- 架构测试 `48/48 Passed`（TRX 已归档；本子任务未新增架构源码，仅新增持久化迁移与 RLS 辅助代码）。

## 5. 复现命令

```bash
# 1) 启动临时 PostgreSQL 16（本地/CI trust 认证）
docker run -d --rm --name cvna-m0-t03-s02-pg \
  -e POSTGRES_HOST_AUTH_METHOD=trust -e POSTGRES_USER=postgres \
  -p 127.0.0.1:55442:5432 postgres:16
docker exec -i cvna-m0-t03-s02-pg psql -v ON_ERROR_STOP=1 -U postgres -d postgres \
  < scripts/postgres/bootstrap-rls-roles.sql
docker exec cvna-m0-t03-s02-pg createdb -U postgres -O cvna_migrator cloudvna

# 2) 构建并执行迁移 up
dotnet restore CloudVNA.sln --locked-mode
dotnet build CloudVNA.sln -c Release --no-restore
CONN="Host=127.0.0.1;Port=55442;Database=cloudvna;Username=cvna_migrator"
PROJ="src/infrastructure/CloudVNA.Infrastructure/CloudVNA.Infrastructure.csproj"
dotnet ef database update --project "$PROJ" --startup-project "$PROJ" \
  --configuration Release --no-build --connection "$CONN"

# 3) 写入合成 fixture（以超级用户/关闭 RLS 校验用的测试行）后验证 fail-closed
docker exec cvna-m0-t03-s02-pg psql -U postgres -d cloudvna -v ON_ERROR_STOP=1 -c "
  INSERT INTO tenancy.tenant(id,status,country,time_zone) VALUES
    ('11111111-1111-1111-1111-111111111111','Active','US','UTC'),
    ('22222222-2222-2222-2222-222222222222','Active','GB','Europe/London');
  INSERT INTO tenancy.membership(tenant_id,id,user_id,status) VALUES
    ('11111111-1111-1111-1111-111111111111','aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa','aaaaaaaa-1111-1111-1111-aaaaaaaaaaaa','Active'),
    ('22222222-2222-2222-2222-222222222222','bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb','bbbbbbbb-2222-2222-2222-bbbbbbbbbbbb','Active');
  INSERT INTO tenancy.role_assignment(tenant_id,id,membership_id,role_code) VALUES
    ('11111111-1111-1111-1111-111111111111','dddddddd-dddd-dddd-dddd-dddddddddddd','aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa','Doctor'),
    ('22222222-2222-2222-2222-222222222222','eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee','bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb','Doctor');"
docker exec cvna-m0-t03-s02-pg psql -U cvna_app -d cloudvna -P pager=off -c \
  "SELECT (SELECT count(*) FROM tenancy.membership) AS membership_rows, (SELECT count(*) FROM tenancy.role_assignment) AS role_rows;"
docker exec cvna-m0-t03-s02-pg psql -U cvna_app -d cloudvna -P pager=off -c \
  "BEGIN; SELECT set_config('app.tenant_id','11111111-1111-1111-1111-111111111111',true); SELECT count(*) FROM tenancy.membership; COMMIT; SELECT (SELECT count(*) FROM tenancy.membership) AS post_commit_rows;"

# 4) 迁移 down / down-to-zero / up 回归
dotnet ef database update 20261229120728_InitialTenancyBaseline --project "$PROJ" --startup-project "$PROJ" \
  --configuration Release --no-build --connection "$CONN"
dotnet ef database update 0 --project "$PROJ" --startup-project "$PROJ" \
  --configuration Release --no-build --connection "$CONN"
dotnet ef database update --project "$PROJ" --startup-project "$PROJ" \
  --configuration Release --no-build --connection "$CONN"
docker rm -f cvna-m0-t03-s02-pg
```

## 6. 范围边界声明

- 本证据仅覆盖 `CVNA-M0-T03-S02`：PG 迁移链（目录与迁移脚本）、RLS Policy 落库、`TenantRlsSession` 事务级 `SET LOCAL` 原语及角色 bootstrap 脚本。
- **未**声明或完成：`TC-MT-001`–`TC-MT-006` 正式自动化原语测试套件与首跑留痕（`S03`）、迁移重复/回滚/空上下文启动回归汇总（`S04`）、`ITenantContext` 分型上下文与 DbContext 拦截器/EF 全局过滤器（`M0-T04`）。
- 本次以临时 Docker PostgreSQL 16.16 验证迁移 up/down 与直接 SQL fail-closed 行为；`TenantRlsSession` 的 C# 运行时集成测试留待 `S03` 接入。未对共享/生产数据库执行任何操作，未预填 `X0` 结论。
- 角色 bootstrap 脚本不包含任何生产密码或集群凭据；生产角色由部署密钥管理与 DBA 脚本创建。

## 7. 个人开发者评审结论

| 项目 | 结果 |
| --- | --- |
| `CVNA-M0-T03-S02` 子任务评审 | `Pass`（个人开发者自评，`Hansen`） |
| 评审日期 | `2026-12-29` |
| 复核方式 | locked restore + Release build（0/0）、EF 模型一致性检查、临时 PostgreSQL 16 上 up/down 迁移与 `cvna_app` 直接 SQL fail-closed 探针、48/48 架构测试 TRX/哈希核验 |
| 备注 | 发现并规避了 PostgreSQL `SET LOCAL` 结束后的空字符串 GUC 类型转换风险，Policy 使用 `NULLIF(..., '')::uuid` 保持缺失上下文 0 行/拒绝写入；未发现未解决失败。 |

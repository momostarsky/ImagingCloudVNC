# CVNA-M0-T03-S03 证据：TC-MT-001–006 RLS 原语级正/负向测试与首跑留痕

## 1. 元数据

| 字段 | 值 |
| --- | --- |
| 需求编号 | `CVNA-M0-T03-S03` |
| 所属主任务 | `CVNA-M0-T03`（RLS 与 `CloudVnaDbContext`/迁移链） |
| 架构基线 | `CVNA-ARCH-1.2.1` |
| 取证日期（UTC） | `2026-12-29T12:43:30Z` |
| 取证基态 | `d0841d3a94b64a70c7983112efefe7840e29609f`（`CVNA-M0-T03-S02` 提交）+ 本子任务工作树变更 |
| 验收判据 | `TC-MT-001`–`TC-MT-006` 原语级正/负向测试覆盖跨租户读写与上下文缺失；跨租户访问成功数 `0`；首跑记录留痕且不覆盖首跑失败/重跑失败记录 |
| 直接前置 | `CVNA-M0-T03-S02`（迁移链与 RLS 策略落库，已完成） |
| 个人开发者签署 | `Hansen`（个人开发者自评，无独立复核人；本证据不冒签任何其他角色） |

## 2. 产物清单与 SHA-256

| 产物 | SHA-256 |
| --- | --- |
| `src/infrastructure/CloudVNA.Infrastructure/Persistence/Rls/RlsReadinessCheck.cs` | `7480d19178e1dffee123c95fbbfacb12d7c2f8b6637f3a3489891edce725264c` |
| `src/infrastructure/CloudVNA.Infrastructure/Persistence/Rls/TenantRlsCommandInterceptor.cs` | `0ca982961179a967ba17853e05508d15ddf179f7351156dd5b633854ebb064fa` |
| `tests/integration/CloudVNA.RlsPrimitiveTests/CloudVNA.RlsPrimitiveTests.csproj` | `f447402e94d360c998cd113c27805b3780031ab4b75f26cb5806545fef68bd85` |
| `tests/integration/CloudVNA.RlsPrimitiveTests/RlsTestFixture.cs` | `9d0201903f8b636fefb79950e3e53fc4c4298a63daff623134fcb9794be633b4` |
| `tests/integration/CloudVNA.RlsPrimitiveTests/SessionGucSourceScanner.cs` | `9339ab0be92d5c2634aa80017f829b3842b81d1c4482a86f33ac535774e7693b` |
| `tests/integration/CloudVNA.RlsPrimitiveTests/RlsPrimitiveTcTests.cs` | `bef7fceb8264081c5f439a4458ac983634b2ac97a1646b7f89aace9c9c701592` |
| `tests/integration/CloudVNA.RlsPrimitiveTests/packages.lock.json` | `59fd4f5674d57e63b65af5cea3c494f2396ddd4e9acd41c7f04b02b04cc4478c` |
| `scripts/postgres/run-rls-primitive-tests.sh` | `853db7e65e4475bd559bbb9b15b964515c20a90f496423428dc940beea1813a6` |
| `CloudVNA.sln` | `be1bd8238e2677480fbcb6005abcf02190ab31a585d138823fafb1255f36ac13` |
| `docs/verification/artifacts/m0/test-results/t03-s03-rls-primitive-first-run.trx` | `42daf4a09c00d58534639eeac3dc55cb185749f99fb7bdeb43d280e4939067b7` |
| `docs/verification/artifacts/m0/test-results/t03-s03-rls-primitive-first-run.log` | `89948923c45b5ac67e1525343ce5a4707ca3f88ef40af10516d45856d264dc40` |
| `docs/verification/artifacts/m0/test-results/t03-s03-rls-primitive-rerun-failed.trx` | `84495184d7752de6a826e4898b7a2c40dcbc181e922dec898ce228fbe63f402a` |
| `docs/verification/artifacts/m0/test-results/t03-s03-rls-primitive-rerun-failed.log` | `be702df2e01c0aee52a8321c7a73b6dd4bea9b2dcc3218e8a10f98e07e1ad8cc` |
| `docs/verification/artifacts/m0/test-results/t03-s03-rls-primitive-final.trx` | `d7fbbc549d43bc4735fb24ce427352043a7bef2d7d9594486ad201c517a6597b` |
| `docs/verification/artifacts/m0/test-results/t03-s03-rls-primitive-final.log` | `f4a772e95706508c73b39e73b27cdac5779791dd8541357a12403a9af09984d7` |
| `docs/verification/artifacts/m0/test-results/t03-s03-architecture-regression.trx` | `56578354442c6feb4be25bd33172bb9f21c1cfa6aa3a63e264c881478412adbb` |
| `docs/verification/artifacts/m0/test-results/t03-s03-architecture-regression.log` | `5f55a3b0dcf2b1333a6afc7d649d1218102e739ddeeb8891a14130bd72c6576c` |

## 3. 实现说明与测试设计

- **最小生产原语（合计 273 行，满足 `08` 单子任务生产代码 ≤300 行约束）**：
  - `RlsReadinessCheck`（203 行）：对真实 PostgreSQL 执行角色与 Policy 自检（`TC-MT-001`/`TC-MT-002`）。角色侧校验运行角色存在、`rolsuper/rolbypassrls/rolcreaterole/rolcreatedb` 全为 `false`、且不拥有任何业务表；策略侧枚举用户 schema 表，要求含 `tenant_id` 的租户表启用并 `FORCE ROW LEVEL SECURITY`、禁止 `PUBLIC` 宽松 Policy、对全部运行角色具备 `PERMISSIVE FOR ALL` 且 `USING` 与 `WITH CHECK` 同时引用 `app.tenant_id` 的 Policy；未登记平台表白名单的新表一律判失败并阻断健康判定。
  - `TenantRlsCommandInterceptor`（70 行）：EF Core `DbCommandInterceptor`，在 `Reader/Scalar/NonQuery` 同步与异步执行前拦截非事务级 `SET [SESSION] app.tenant_id` 与 `set_config('app.tenant_id', ..., false)`，抛出固定违规消息，仅放行事务级 `SET LOCAL` / `set_config(..., true)`。
- **测试夹具与隔离**：`RlsDatabaseFixture` 连接真实 PostgreSQL 16（由脚本启动一次性 `postgres:16` 容器），以 `cvna_migrator` 执行正式 EF 迁移链；SUT 连接使用 `cvna_app`/`cvna_worker`（非表 Owner、`NOBYPASSRLS`、`NOSUPERUSER`）；仅 fixture 造数与最终核验使用临时容器超级用户。每个测试通过 `RunIsolatedAsync` 前后清空合成业务数据、临时漂移表与 `cvna_tc_*` 角色；测试间禁用并行。
- **`TC-MT-004` 连接池压力**：使用 `Pooling=true;MinPoolSize=0;MaxPoolSize=4;NoResetOnClose=true` 与 32 个合成租户、16 个并发任务执行 1000 次事务（每次 `OpenConnection → BeginTransaction → TenantRlsSession.SetLocalAsync → 租户查询/跨租户计数 → INSERT membership → Commit → 同连接无上下文校验 → CloseConnection`），同时在事务提交后同一物理连接上检查 `current_setting('app.tenant_id', true)` 与无上下文可见行数。
- **`TC-MT-005` 会话级设置防护**：池大小固定 1 且关闭归还重置；依次尝试 `SET app.tenant_id`、`SET SESSION app.tenant_id`、`set_config('app.tenant_id', ..., false)` 均应被拦截器拒绝；`SET LOCAL` 事务内允许；归还后重新借用确认复用同一 `pg_backend_pid`，GUC 为空/空串且无上下文查询 0 行，新事务只见 Tenant B。另以源码扫描器核对仓库 `src/**/*.cs`（排除 `bin/obj`）0 条非 LOCAL 设置，并自测正/负样本正则。
- **`TC-MT-006` 双防线边界**：本子任务仅落地并实测 **PostgreSQL RLS 独立防线**（EF 常规 LINQ、`IgnoreQueryFilters`、原生 SQL 跨租户读、跨租户写入与修改 `tenant_id`）；EF 全局查询过滤器与 `SaveChanges` 写拦截器属 `M0-T04-S02`，其与 RLS 的完整双防线复核留待 `M0-T04-S03`，本证据不提前声明该部分完成。

## 4. 实测结果与验收判据对照

测试环境：本机 Docker `postgres:16`（`PostgreSQL 16.16 (Debian 16.16-1.pgdg13+1)`，镜像 digest `sha256:8c56a5f8982cf54400049fdfa1887ac6c3894f9a3c2e1c96646a69a7b9751084`），一次性临时容器（本地 trust 认证仅用于测试，脚本退出自动删除；未触碰任何共享/预置数据库或 staging 容器）；`dotnet 10.0.405`。

| 验收判据 | 实测证据 | 结论 |
| --- | --- | --- |
| `TC-MT-001` 角色属性自检：运行角色合规且违规角色 100% 拒绝 | 2 条测试通过：正常 `cvna_app`/`cvna_worker` 自检健康，`rolsuper/rolbypassrls` 计数 `0`、拥有业务表计数 `0`；对 `SUPERUSER`、`BYPASSRLS`、`CREATEROLE`、`CREATEDB`、不存在角色、以及 `cvna_app` 拥有业务表 `tenancy.tc_mt_t1_owner_probe` 共 6 类违规全部返回非健康并命中预期失败项 | **Pass** |
| `TC-MT-002` RLS ENABLE+FORCE 与 Policy 完备性：漏配策略新表 100% 发现并阻断 | 2 条测试通过：`tenancy.membership`/`role_assignment` 均 `relrowsecurity=t` 且 `relforcerowsecurity=t`，2 条 `PERMISSIVE FOR ALL` 完整 Policy 均限定 `cvna_app, cvna_worker` 且 `qual/with_check` 引用 `app.tenant_id`；构造 6 张漂移表（未启用 RLS、未 FORCE、无 Policy、`WITH CHECK (true)`、`PUBLIC` Policy、缺 `tenant_id` 列）全部被自检识别，检测数 `6/6` 且整体非健康 | **Pass** |
| `TC-MT-003` 无上下文 Fail-Closed：无上下文 SELECT 0 行、INSERT 拒绝、0 写入 | 1 条测试通过：`cvna_app` 未设置上下文时 `current_setting` 为空，两张租户表 `SELECT count(*)` 均为 `0`；两表 `INSERT` 均抛 `PostgresException` SQLSTATE `42501`（`row-level security`）；超级用户核验失败写入行存在数 `0`，初始 2 行 membership/2 行 role_assignment 未被改写 | **Pass** |
| `TC-MT-004` 连接池 4 并发 × 16 任务 × 32 租户 × 1000 事务：跨租户 0、复位无泄漏 | 1 条测试通过；TRX metrics：`loops=1000, distinctBackendPids=4, crossTenantRows=0, settingLeaks=0, postCommitVisibleRows=0, failures=0`；物理后端 PID 数 `4`（上限 `4`）；最终超级用户核验 membership 总行 `1032`（32 合成 + 1000 写入）、role_assignment `32`、distinct `tenant_id=32`；提交后同物理连接 GUC 为空且无上下文 0 行 | **Pass** |
| `TC-MT-005` 会话级设置拦截/复位：泄漏 0、源码扫描违规 0 | 2 条测试通过：3 种会话级设置形式全部被拦截并返回固定 `ViolationMessage`，`SET LOCAL` 事务内正常生效；归还后复用同一 backend PID，GUC 空、无上下文 0 行、Tenant B 事务只见 B；`src/**/*.cs` 非 LOCAL 设置扫描 `0` 条命中，负向样本 3/3 检出、允许样本 3/3 不误报 | **Pass** |
| `TC-MT-006` RLS 侧跨租户读写独立防线（范围见 §6） | 2 条测试通过：Tenant A 事务下普通 EF 查询、`IgnoreQueryFilters` 与原生 SQL 均只见 A，查 Tenant B 计数 `0`；跨租户 `INSERT` 与 `ExecuteUpdate` 修改 `tenant_id` 均被 RLS 拒绝（`42501`）；EF 变更跟踪对 key 属性修改同步抛 `InvalidOperationException`（`part of a key`）；超级用户确认 A/B 各 `1` 行且目标 membership 的 `tenant_id` 未变 | **Pass** |
| 首跑记录留痕且失败记录不覆盖 | `t03-s03-rls-primitive-first-run.trx/.log`：10/10 通过（3 s）；`t03-s03-rls-primitive-rerun-failed.trx/.log`：加固 `TC-MT-006` 断言后重跑 9/10，唯一失败为测试错误预期 `PostgresException` 而 EF 先抛 `InvalidOperationException`（`part of a key`），已原样保留；修正测试断言后 `t03-s03-rls-primitive-final.trx/.log`：10/10 通过（1 s）；`TC-MT-004` metrics 最终与首跑一致 | **Pass** |
| 回归与构建门禁 | `dotnet restore CloudVNA.sln --locked-mode` 成功；`dotnet build CloudVNA.sln -c Release --no-restore`：`0 Warning(s) / 0 Error(s)`；架构回归 `48/48 Passed`（221 ms，TRX 已归档） | **Pass** |

## 5. 复现命令

```bash
# 1) 锁定还原与全解决方案 Release 构建（0 Warning / 0 Error）
dotnet restore CloudVNA.sln --locked-mode
dotnet build CloudVNA.sln -c Release --no-restore

# 2) 执行 TC-MT-001–006 原语测试（脚本自动起停一次性 postgres:16，
#    应用 scripts/postgres/bootstrap-rls-roles.sql、创建 cloudvna_rls_test，
#    运行完成后通过 trap 删除临时容器；可用 CLOUDVNA_RLS_TEST_PORT 覆盖默认 55443）
scripts/postgres/run-rls-primitive-tests.sh --no-build \
  --logger "trx;LogFileName=t03-s03-rls-primitive-final.trx" \
  --results-directory "$PWD/docs/verification/artifacts/m0/test-results"

# 3) 架构回归
dotnet test tests/architecture/CloudVNA.ArchitectureTests/CloudVNA.ArchitectureTests.csproj \
  -c Release --no-build \
  --logger "trx;LogFileName=t03-s03-architecture-regression.trx" \
  --results-directory "$PWD/docs/verification/artifacts/m0/test-results"

# 4) 复算产物哈希（示例）
sha256sum src/infrastructure/CloudVNA.Infrastructure/Persistence/Rls/RlsReadinessCheck.cs \
  src/infrastructure/CloudVNA.Infrastructure/Persistence/Rls/TenantRlsCommandInterceptor.cs \
  scripts/postgres/run-rls-primitive-tests.sh \
  docs/verification/artifacts/m0/test-results/t03-s03-rls-primitive-final.trx
```

## 6. 范围边界声明

- 本证据仅覆盖 `CVNA-M0-T03-S03`：`TC-MT-001`–`TC-MT-006` 原语级正/负向自动化测试、对应最小生产原语（`RlsReadinessCheck`、`TenantRlsCommandInterceptor`）、一次性 PostgreSQL 16 测试脚本与首跑/失败重跑/最终/架构回归证据留痕。
- **未**声明或完成：`CVNA-M0-T03-S04` 重复迁移/回滚/空上下文启动回归汇总与 `X0` 证据归档；`CVNA-M0-T04-S02` EF 全局查询过滤器与 `SaveChanges` 写拦截器完整实现及 `M0-T04-S03` 双防线复核；`RlsReadinessCheck` 接入 Host 启动管线/健康检查端点与分型 `ITenantContext` 集成；`X0` 准出结论与任何 `SP0` 业务协议结论。
- 本次验证仅使用合成 GUID/租户/数据与一次性本地容器，未对共享或生产数据库执行任何操作；测试结束容器已清理。失败重跑记录与首跑记录均按原样保留，未覆盖/删除。

## 7. 个人开发者评审结论

| 项目 | 结果 |
| --- | --- |
| `CVNA-M0-T03-S03` 子任务评审 | `Pass`（个人开发者自评，`Hansen`） |
| 评审日期 | `2026-12-29` |
| 复核方式 | `--locked-mode` 还原 + 全解决方案 Release 构建（0/0）、真实 PostgreSQL 16.16 上 10/10 原语测试 TRX/log 与 SHA-256 核验、`TC-MT-004` 1000 事务 metrics 核验、`src/**/*.cs` 源码扫描、48/48 架构回归 |
| 备注 | 首跑 10/10 通过；加固 `TC-MT-006` 断言后曾因测试异常类型预期错误出现 1 项失败，已保留失败重跑记录并把断言修正为 EF key 保护实际行为（生产代码无需改动），最终 10/10 通过，无未解决失败；`TC-MT-006` 的 EF 侧双防线按 §6 边界留待后续子任务复核。 |

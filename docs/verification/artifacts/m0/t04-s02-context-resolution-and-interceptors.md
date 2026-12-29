# CVNA-M0-T04-S02 证据：上下文解析与 DbContext 租户拦截器

## 1. 元数据

| 字段 | 值 |
| --- | --- |
| 需求编号 | `CVNA-M0-T04-S02` |
| 所属主任务 | `CVNA-M0-T04`（分型上下文与拦截器） |
| 架构基线 | `CVNA-ARCH-1.2.1` |
| 取证日期（UTC） | `2026-12-29T13:27:28Z` |
| 取证基态 | `3c64ec62c92e464fc6a90c9b5c0ed0ff5a631f44`（`CVNA-M0-T04-S01` 提交）+ 本子任务工作树变更 |
| 验收判据 | 伪造 Header `tenantId` 不生效；上下文缺失拒绝执行 |
| 直接前置 | `CVNA-M0-T04-S01`（分型租户上下文接口与 fail-closed 契约，已完成） |
| 生产代码变更 | 新增/修改新增行合计 **297 行**（新文件 253 行 + 既有文件新增 44 行；≤ `docs/dev/08`/`docs/dev/03` 的 300 行上限）；测试代码不计入该上限 |
| 个人开发者签署 | `Hansen`（个人开发者自评，无独立复核人；不冒签其他角色） |

## 2. 产物清单与 SHA-256

| 产物 | SHA-256 |
| --- | --- |
| `src/infrastructure/CloudVNA.Infrastructure/Tenancy/TenantContextAccessor.cs` | `24c800ac06a119e995cec827e5a5036c612f3433f935e30b951ecb175369c0af` |
| `src/infrastructure/CloudVNA.Infrastructure/Tenancy/TenantContextResolvers.cs` | `8cfd9a4da04f774b4941cfc144312e5fbb210276a1117c7a7aae22511e81993d` |
| `src/infrastructure/CloudVNA.Infrastructure/Tenancy/TenantContextRlsInterceptor.cs` | `861dd804941bd340edc65c2cbde494ac2596fb32719fdba2cc93d40b56177b5e` |
| `src/infrastructure/CloudVNA.Infrastructure/Persistence/CloudVnaDbContext.cs` | `dab6e152fb9761475812e1a76df9b0771237ea35229fd6510ce226f3102902b2` |
| `src/infrastructure/CloudVNA.Infrastructure/Persistence/Rls/TenantRlsSession.cs` | `d1d9a6b4170323f78e59af04eff962e078f3bd8b3894cb47100c54821f06251e` |
| `tests/integration/CloudVNA.RlsPrimitiveTests/TenantContextEnforcementTests.cs` | `967c44f7e5901a2512dee10dc14a926088c565a6e879a3f8aed0fa2e8f89c4a8` |
| `tests/integration/CloudVNA.RlsPrimitiveTests/TenantContextRlsIntegrationTests.cs` | `07167529ff7f50661d9d182965c77dc6d6fcd6070268ce193af8dce0777fbe6c` |
| `docs/verification/artifacts/m0/test-results/t04-s02-restore.log` | `40d104602671164ab3958225da3e1c8cabd55f0251d6df6bc911d9d5a24f44ce` |
| `docs/verification/artifacts/m0/test-results/t04-s02-build.log` | `0e5e14106d480b765dc67ece7c5710d8282d2eb40e585ae9515766f28d3b4906` |
| `docs/verification/artifacts/m0/test-results/t04-s02-architecture-regression.trx` | `254310a6f2742a586e7ec36417bcc26b02ae898816f71421eece82fa220e2bb9` |
| `docs/verification/artifacts/m0/test-results/t04-s02-architecture-regression.log` | `846bedaf02a61ee4bc2be501f65aac3a8544ce3a460f4a7d794a5d30f853222c` |
| `docs/verification/artifacts/m0/test-results/t04-s02-tenant-context-unit.trx` | `0361acac7652612dc2bc5c49b320e136bda0bc258f6e6bdbb6d47e5bc18786f7` |
| `docs/verification/artifacts/m0/test-results/t04-s02-tenant-context-unit.log` | `3bdde9f4f6a2a684121baf25542404819fb27d99e99e0aadc75d860391197f6d` |
| `docs/verification/artifacts/m0/test-results/t04-s02-full-suite-first-run.trx` | `67622249100cfc0afc51b39002fc258bf4836596c5f3ccdcaa4bfc06481e2c97` |
| `docs/verification/artifacts/m0/test-results/t04-s02-full-suite-first-run.log` | `e70053f96954e75b1b09f42322af92deb861e287c0dd3e2fdef484ec8a7441e2` |
| `docs/verification/artifacts/m0/test-results/t04-s02-full-suite-regression.trx` | `35e4bce611a95fc85a8674ae42c052709d65a5232c9921d4468d043a363914e7` |
| `docs/verification/artifacts/m0/test-results/t04-s02-full-suite-regression.log` | `c8ecd83f03110764401dcc5c090aa5e1d24349897e5f6b01853f862d1bc0c3ae` |

> 首跑日志归档名说明：首跑 `dotnet test` 输出文件生成时名为 `t04-s02-full-suite.{log,trx}`，归档时重命名为 `t04-s02-full-suite-first-run.{log,trx}` 以保留失败留痕；日志内 `Results File` 仍记录旧名，其 `trx` 内容与哈希见上表。

## 3. 实现说明

### 3.1 上下文访问器与解析器

| 组件 | 实现要点 | 对应约束 |
| --- | --- | --- |
| `TenantContextAccessor` | 基于 `AsyncLocal<ITenantContext?>` 的 `Current`/`RequireCurrent()`/`Push()`；`RequireCurrent()` 经 `TenantContextGuard.Require` 缺失即抛 `TenantContextMissingException`；`Push` 返回作用域并在释放时恢复前值（含嵌套） | 无上下文不执行、不回退默认租户 |
| `HttpTenantContextResolver` | `AuthenticatedUser.UserId` 只来自服务端认证主体；服务端 `ActiveMembership` 集合提供 TenantId/MembershipId/权限；`X-Tenant-Id`（大小写不敏感）与 `Body.tenantId` 仅作为候选，必须与当前用户**同一有效 Membership** 唯一匹配；不匹配、0/多 Membership 无候选、Header/Body 冲突、非法 Guid 均抛 `TenantContextResolutionException` | 伪造 Header/Body `tenantId` 不生效；不能仅凭请求参数决定租户 |
| `WorkerTenantContextResolver` | 仅接收持久化作业记录 `PersistedWorkerJob`（TenantId/JobId/SourceEventId/GatewayId/Permissions），TenantId 为空拒绝；返回 `SystemJobTenantContext`（`PrincipalType=SystemJob`、`UserId=null`） | Worker 从持久化记录恢复归属，不信任消息体自报 tenantId |
| `PlatformTenantContextResolver` | 依赖 `IPlatformApprovalVerifier` 校验真实审批；校验失败、禁止自审批（Approver=Operator）均拒绝；构造 `PlatformTenantContext`（Kind=`Platform`）；该类仅供专用平台运维服务使用，普通 HTTP/Worker 中间件不得调用 | 平台上下文受审批与审计约束，不绕过 RLS/审计 |

### 3.2 DbContext 拦截器与查询过滤

| 机制 | 实现要点 | Fail-Closed 行为 |
| --- | --- | --- |
| EF 全局查询过滤器 | `CloudVnaDbContext.OnModelCreating` 对全部 `ITenantScoped` 实体应用 `HasQueryFilter(entity => entity.TenantId == CurrentTenantId)`；`CurrentTenantId` 优先取访问器当前上下文，其次兼容原语 `SetLocalAsync` 会话租户，缺失为 `Guid.Empty` | 无上下文/非当前租户查询返回 0 行（不允许默认租户或空上下文数据泄露） |
| `TenantContextRlsInterceptor`（`SaveChangesInterceptor`） | `SavingChanges(Sync/Async)` 先校验当前租户非空；遍历 `ChangeTracker.Entries<ITenantScoped>()`：`Added` 的 `TenantId` 为空时赋予当前租户，非空且不等于当前租户抛 `TenantContextViolationException`；`Modified`/`Deleted` 的原值与当前值都必须等于当前租户，否则拒绝；无显式事务时自动 `BeginTransactionAsync` 并在 `SavedChanges` 提交、`SaveChangesFailed` 回滚（同步/异步路径均覆盖） | 缺失上下文/跨租户写入在访问数据库前抛 `TenantContextMissingException`/`TenantContextViolationException`；`SaveChanges` 自动事务内先设置 `SET LOCAL` 再执行写入 |
| `TenantContextRlsInterceptor`（`IDbTransactionInterceptor`） | `TransactionStarted`/`TransactionStartedAsync` 在当前 `DbTransaction` 上以参数化 `SELECT set_config('app.tenant_id', @tenant_id, true)` 设置事务级 GUC 并同步会话租户；`AddTenantContextEnforcement()` 一并注册既有 `TenantRlsCommandInterceptor` 与本拦截器 | 缺上下文开启事务抛 `TenantContextMissingException`；会话级 GUC 仍被原命令守卫拦截 |
| `TenantRlsSession.SetLocalAsync`（既有原语） | `SetLocalAsync` 成功后同步 `CloudVnaDbContext.ApplySessionTenant(tenantId)`，使 EF 查询过滤器与数据库 RLS 事务态在既有原语测试路径保持一致 | 兼容 T03-S03/S04 原语与迁移回归；不改变原 SQL `SET LOCAL` 语义 |

### 3.3 关键验收对应

| 验收判据 | 证据 |
| --- | --- |
| 伪造 Header `tenantId` 不生效 | `HttpResolver_RejectsForgedHeaderTenant_WhenMembershipDoesNotMatch`：用户仅属于 TenantA，Header `x-tenant-id: TenantB` 被拒绝（`TenantContextResolutionException`），不会构造 TenantB 上下文；`HttpResolver_RejectsForgedBodyTenant_AndConflictingCandidates` 同时覆盖 Body `tenantId` 伪造与 Header/Body 冲突 |
| 上下文缺失拒绝执行 | `Accessor_MissingContextIsFailClosed_AndScopesRestorePrevious` 验证 `RequireCurrent` 抛 `TenantContextMissingException`；`SaveChanges_MissingContextOrMismatchedTenant_IsRejectedBeforeDatabaseAccess` 验证无上下文 `SaveChangesAsync` 在连接数据库前拒绝、租户不匹配抛 `TenantContextViolationException`；真实 PG 测试验证无上下文开启事务抛 `TenantContextMissingException`、`SaveChanges` 抛 `TenantContextMissingException`、查询返回 0 行 |
| 真实 PG 双防线 | `SaveChanges_AutoTransactionAndQueryFilter_AreBackedByRlsAndFailClosed`：自动事务 `SaveChanges` 成功插入（依赖 `SET LOCAL app.tenant_id` 通过 RLS `WITH CHECK`）；TenantA 事务内 `current_setting` 断言为 TenantA 且可查询 1 行；TenantB 事务内查询 0 行；缺失上下文查询 0 行 |

## 4. 首跑失败留痕与根因修复

| 阶段 | 结果 | 事实说明 |
| --- | --- | --- |
| 首跑全量（`t04-s02-full-suite-first-run.*`） | **19/20 通过，1/20 失败** | 失败用例：`TenantContextRlsIntegrationTests.SaveChanges_AutoTransactionAndQueryFilter_AreBackedByRlsAndFailClosed`；错误：`Npgsql.PostgresException 42501: new row violates row-level security policy for table "membership"`（`SaveChanges` 自动事务内未成功设置本地租户 GUC） |
| 根因 | EF Core 10 `IDbTransactionInterceptor` 签名差异 | 初版方法签名为 `Task TransactionStartedAsync(DbConnection, TransactionEndEventData, CancellationToken)`，与 EF Core 10 接口要求的 `ValueTask<DbTransaction> TransactionStartedAsync(DbConnection, TransactionEndEventData, DbTransaction, CancellationToken)` 不一致，默认接口实现使拦截器方法未被调用；修正为正确签名并返回传入事务后，`TransactionStarted` 正常执行 `set_config` |
| 测试夹具补充 | 集成测试增加 `tenancy.tenant` 种子行 | 修正拦截器后，显式验证发现 Membership 外键要求先存在 Tenant 行；测试使用 `fixture.ExecuteSuperuserAsync` 插入 TenantA 记录后复验 |
| 最终全量回归（`t04-s02-full-suite-regression.*`） | **20/20 通过** | 组合：既有 T03 RLS 原语与迁移回归 12 条 + S02 合同单元测试 7 条 + S02 真实 PG 集成测试 1 条；首跑失败记录未删除、未覆盖 |

## 5. 实测结果与门禁

| 项目 | 实测证据 | 结果 |
| --- | --- | --- |
| 生产代码规模 | 新文件 `TenantContextAccessor.cs` 37 行 + `TenantContextResolvers.cs` 93 行 + `TenantContextRlsInterceptor.cs` 123 行 = 253 行；既有文件新增 `CloudVnaDbContext.cs` 40 行 + `TenantRlsSession.cs` 4 行 = 44 行；合计 **297 行 ≤300** | **Pass** |
| 锁定还原 | `dotnet restore CloudVNA.sln --locked-mode`：`All projects are up-to-date for restore.` | **Pass** |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore -v minimal`：`0 Warning(s) / 0 Error(s)` | **Pass** |
| 架构回归 | `CloudVNA.ArchitectureTests`：`48/48 Passed` | **Pass** |
| S02 合同单元测试（无 PG） | `dotnet test ... --filter "FullyQualifiedName~TenantContextEnforcementTests"`：`7/7 Passed` | **Pass** |
| 全量集成回归（真实 PostgreSQL 16） | `scripts/postgres/run-rls-primitive-tests.sh --no-build`：`20/20 Passed`（含既有 12 条零回归） | **Pass** |
| 伪造 Header/Body 约束 | §3.3 单元测试与代码评审 | **Pass** |
| 上下文缺失拒绝 | §3.3 单元测试 + 真实 PG 事务/SaveChanges/查询断言 | **Pass** |

## 6. 复现命令

```bash
# 1) 锁定还原、Release 构建与架构回归
dotnet restore CloudVNA.sln --locked-mode | tee docs/verification/artifacts/m0/test-results/t04-s02-restore.log
dotnet build CloudVNA.sln -c Release --no-restore -v minimal | tee docs/verification/artifacts/m0/test-results/t04-s02-build.log
dotnet test tests/architecture/CloudVNA.ArchitectureTests/CloudVNA.ArchitectureTests.csproj \
  -c Release --no-build \
  --logger "trx;LogFileName=t04-s02-architecture-regression.trx" \
  --results-directory "$PWD/docs/verification/artifacts/m0/test-results"

# 2) S02 契约单元测试（7 条，不需要 PostgreSQL）
dotnet test tests/integration/CloudVNA.RlsPrimitiveTests/CloudVNA.RlsPrimitiveTests.csproj \
  -c Release --no-build --filter "FullyQualifiedName~TenantContextEnforcementTests" \
  --logger "trx;LogFileName=t04-s02-tenant-context-unit.trx" \
  --results-directory "$PWD/docs/verification/artifacts/m0/test-results"

# 3) 全量集成回归（一次性 PostgreSQL 16 容器，20 条）
scripts/postgres/run-rls-primitive-tests.sh --no-build \
  --logger "trx;LogFileName=t04-s02-full-suite-regression.trx" \
  --results-directory "$PWD/docs/verification/artifacts/m0/test-results"

# 4) 生产代码行数核对（297/300）
wc -l \
  src/infrastructure/CloudVNA.Infrastructure/Tenancy/TenantContextAccessor.cs \
  src/infrastructure/CloudVNA.Infrastructure/Tenancy/TenantContextResolvers.cs \
  src/infrastructure/CloudVNA.Infrastructure/Tenancy/TenantContextRlsInterceptor.cs
git show --numstat --format= HEAD -- \
  src/infrastructure/CloudVNA.Infrastructure/Persistence/CloudVnaDbContext.cs \
  src/infrastructure/CloudVNA.Infrastructure/Persistence/Rls/TenantRlsSession.cs

# 5) 复算产物哈希
sha256sum \
  src/infrastructure/CloudVNA.Infrastructure/Tenancy/TenantContextAccessor.cs \
  src/infrastructure/CloudVNA.Infrastructure/Tenancy/TenantContextResolvers.cs \
  src/infrastructure/CloudVNA.Infrastructure/Tenancy/TenantContextRlsInterceptor.cs \
  src/infrastructure/CloudVNA.Infrastructure/Persistence/CloudVnaDbContext.cs \
  src/infrastructure/CloudVNA.Infrastructure/Persistence/Rls/TenantRlsSession.cs \
  tests/integration/CloudVNA.RlsPrimitiveTests/TenantContextEnforcementTests.cs \
  tests/integration/CloudVNA.RlsPrimitiveTests/TenantContextRlsIntegrationTests.cs \
  docs/verification/artifacts/m0/test-results/t04-s02-*.{log,trx}
```

## 7. 范围边界声明

- 本证据仅覆盖 `CVNA-M0-T04-S02`：上下文访问器、HTTP/Worker/Platform 上下文解析/构建、DbContext 查询过滤与事务/SaveChanges 租户拦截器、相关自动化测试与首跑/回归留痕。
- **未**声明或完成：`CVNA-M0-T04-S03`（`TC-MT-003`–`TC-MT-005` 原语级拦截器验证与 X0 ④/上下文证据闭环）；`CVNA-M0-T04` 父任务仍为 `进行中`/`0%`（`S01`、`S02` 已完成，AND roll-up 待 `S03` 后达成；父任务未 `Done`）。
- 未实现真实 OIDC/会话认证、Membership/审批工单持久化查询端点或 Host 启动 DI 接线；`IPlatformApprovalVerifier` 为端口抽象，普通请求路径不调用平台解析器；上述完整授权/业务实现属后续里程碑。
- 未新增项目引用、NuGet 依赖、数据库迁移或业务功能；未改变架构依赖图（61 节点/111 边）；`X0` 保持 `未启动`，不预填 `X0` 结论。

## 8. 个人开发者评审结论

| 项目 | 结果 |
| --- | --- |
| `CVNA-M0-T04-S02` 子任务评审 | `Pass`（个人开发者自评，`Hansen`） |
| 评审日期 | `2026-12-29` |
| 复核方式 | 源码评审、首跑失败留痕与根因修复核对、锁定还原与 Release 全解决方案构建（0 Warning/0 Error）、生产代码 297/300 行核对、S02 单元 7/7、真实 PG 全量 20/20（含既有 12 条零回归）、架构 48/48、产物 SHA-256 核验 |
| 备注 | 伪造 Header/Body `tenantId` 不生效与上下文缺失拒绝执行均有代码契约与自动化证据；`CVNA-M0-T04-S03` 尚未执行，父任务 `进行中`/`0%`，`X0` 保持 `未启动`。 |

**签署（个人开发者模式）**：`Hansen` ｜ 结论：`Pass`（`CVNA-M0-T04-S02` 范围） ｜ UTC 日期：`2026-12-29` ｜ 自评声明：个人开发者自评，无独立复核人；不含虚构复核人或代签。

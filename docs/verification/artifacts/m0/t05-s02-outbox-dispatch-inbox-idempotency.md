# CVNA-M0-T05-S02 证据：Outbox 轮询分发、Inbox 幂等消费与租户上下文恢复

## 1. 元数据

| 字段 | 值 |
| --- | --- |
| 需求编号 | `CVNA-M0-T05-S02` |
| 所属主任务 | `CVNA-M0-T05`（PG Outbox/Inbox 与 Audit 只追加原语；共 4 个子任务） |
| 架构基线 | `CVNA-ARCH-1.2.1` |
| 取证日期（UTC） | `2026-12-29T14:02:09Z` |
| 取证基态 | `927c32d`（`CVNA-M0-T05-S01` 提交）+ 本子任务工作树变更 |
| 验收判据 | 重复投递零重复副作用；崩溃恢复后消息不丢失 |
| 直接前置 | `CVNA-M0-T05-S01`（events Outbox/Inbox 表与事务写入原语）、`CVNA-M0-T04-S02`（租户上下文解析与拦截器），均已完成 |
| 范围边界 | 仅 Outbox 轮询/租约分发、Inbox 幂等消费与持久化作业租户上下文恢复；不含具体业务消费者、Audit 只追加原语与并发/崩溃压测 |
| 生产代码变更 | **291 行**（`≤300`；3 个新增生产文件，均为原语代码；测试与证据日志不计） |
| 个人开发者签署 | `Hansen`（个人开发者自评，无独立复核人；不冒签其他角色） |

## 2. 产物清单与 SHA-256

| 产物 | SHA-256 |
| --- | --- |
| `src/infrastructure/CloudVNA.Infrastructure/Persistence/Events/OutboxEnvelope.cs`（16 行） | `774fbf525d67ee5e3a452cb9dc0bdbbf49a86310caa7cf8fd33938086ab409bd` |
| `src/infrastructure/CloudVNA.Infrastructure/Persistence/Events/InboxConsumer.cs`（52 行） | `84ff76165f209d53fb53074b9d042edb01601026c3c63d1febc0be318a0464fa` |
| `src/infrastructure/CloudVNA.Infrastructure/Persistence/Events/OutboxDispatcher.cs`（223 行） | `a922291a117ce23e4bfd6c32571a1a4268a0acb5da3eac9ac97d2cee5a39c648` |
| `tests/integration/CloudVNA.RlsPrimitiveTests/OutboxDispatchInboxTests.cs`（S02 新增 4 条测试） | `aab20444bd6e8d55feefe381043eb308927d8ddf3154302401dbab0d3e084bb4` |
| `docs/verification/artifacts/m0/test-results/t05-s02-build.log` | `6d0e0dd1910fc29c3dcaf62bfabee4335bca5b111f73b0f5686e6faabda37112` |
| `docs/verification/artifacts/m0/test-results/t05-s02-solution-build.log`（全解决方案 Release 构建） | `0ac45a07e4f452abf3dd6e1a3a20b4151c9a2fd9f670b4069f4c6e5214d14a32` |
| `docs/verification/artifacts/m0/test-results/t05-s02-first.log`（首跑失败留痕） | `38b2df2e2b15e63184cf72713a56ff8bd8c30ee23df519c28f790ee97b8d0c71` |
| `docs/verification/artifacts/m0/test-results/t05-s02-first.trx`（首跑失败留痕） | `ff4f04f315081eb87d8a0709e198af2623a97c1c8e657656f5287a998136031f` |
| `docs/verification/artifacts/m0/test-results/t05-s02.log` | `54af5df2b3b2662e573360e1542c5e704b107784c5b514ef9c528121f330d337` |
| `docs/verification/artifacts/m0/test-results/t05-s02.trx` | `894a4474f9bc32de4adf2505a954c3416b014b37a02caea333d989a966fe85ae` |
| `docs/verification/artifacts/m0/test-results/t05-s02-full-suite-regression.log` | `bd501e95e9055c95a42a403090fc4a0a989ef36168e84ceb0425b17a8c4c27f9` |
| `docs/verification/artifacts/m0/test-results/t05-s02-full-suite-regression.trx` | `d1553f74c20e1f4e4a23dbfdc359fe34a6bf1bec59de698d90069dde9c454847` |
| `docs/verification/artifacts/m0/test-results/t05-s02-architecture-regression.log` | `8fc1edb8d15995883c9f86cf330177a17931ac37b77df33ee47a745df3fe27f4` |
| `docs/verification/artifacts/m0/test-results/t05-s02-architecture-regression.trx` | `8b43e09394057c74163cd8a4e252fe423bfd83ef9a24aa85d051527490e07fb5` |

## 3. 实现说明

- **持久化作业租户上下文恢复**：`OutboxDispatcher.DispatchDueAsync(PersistedWorkerJob, OutboxDispatchOptions, handler, ct)` 经 `WorkerTenantContextResolver.Resolve(job)` 构造 `SystemJobTenantContext`（`Kind=System`、`PrincipalType=SystemJob`、`UserId=null`，租户仅取自持久化作业 `job.TenantId`），通过 `ITenantContextAccessor.Push` 恢复上下文；分发结束 `Dispose` 还原先前上下文。无上下文或非法作业在解析阶段 fail-closed。
- **Outbox 轮询与租约抢占**：在恢复租户上下文后开启显式租户事务（拦截器事务开始执行 `SELECT set_config('app.tenant_id', @tenant_id, true)`），通过参数化 CTE `FOR UPDATE SKIP LOCKED` 仅认领 `tenant_id=@tenant_id` 且 `status IN ('Pending','Failed')`、`available_at<=now`、`(locked_until IS NULL OR locked_until<now)` 的前 `BatchSize` 条消息，置 `locked_by=WorkerName`、`locked_until=now+LeaseDuration`、`attempt_count=attempt_count+1` 并提交认领租约。认领 SQL 额外显式过滤租户，与 events 强制 RLS 形成双重隔离。
- **Inbox 幂等消费**：`InboxConsumer.ConsumeAsync` 校验事件 `tenant_id` 必须等于当前上下文租户，然后在与业务处理相同的显式事务中以参数化 `INSERT INTO events.inbox_message (...) VALUES (...) ON CONFLICT (consumer_name, event_id) DO NOTHING` 抢占；影响行数为 0 时回滚并返回 `Duplicate`，不调用处理器、无业务副作用；抢占成功才调用处理器、`SaveChangesAsync` 并提交，处理器异常时整事务回滚（Inbox 行与业务写入均不落库）。
- **成功确认、崩溃恢复与失败退避**：处理器成功后以独立租户事务按 `event_id + tenant_id + locked_by` 条件回写 `status='Dispatched'`、清空租约，重复消费（`Duplicate`）同样补确认并计入 `Duplicates`；若在确认前崩溃，租约到期后可被重新认领（消息仍在 Outbox 不丢失），重投命中 Inbox 唯一键不再产生重复副作用。处理器异常按 `attempt_count >= MaxAttempts` 置 `DeadLetter`，否则置 `Failed` 并设置 `available_at=now+backoff`（默认指数退避、上限 60 秒），清空租约；消息保留在 Outbox。
- **不含业务消费者**：本子任务仅提供分发/消费原语与测试用处理器，不实现 Tenancy/Ingestion 等具体业务事件处理器、不注册 BackgroundService、不新增项目引用或数据库迁移。

## 4. 首跑失败留痕与修复

| 阶段 | 结果 | 事实说明 |
| --- | --- | --- |
| 开发期增量编译（终端即时修复，未落盘独立日志） | **失败 2 次后修复** | 首次因 `InboxConsumer.cs` 缺少 `Microsoft.EntityFrameworkCore` using 报 `CS0246`；第二次因对 `DbCommand/DbDataReader` 直接调用 Npgsql 扩展方法 `AddWithValue`/`GetDateTimeOffset` 报 8 个 `CS1061`；随后显式使用 `NpgsqlCommand`/`NpgsqlDataReader`（`GetFieldValue<DateTimeOffset>`）并通过编译。最终构建日志 `t05-s02-build.log` 保留为 0 Warning(s) / 0 Error(s) |
| S02 专项首跑（`t05-s02-first.log/.trx`） | **3/4 通过，1 条失败** | `Expired_worker_lease_is_reclaimed_while_active_lease_is_not_double_claimed` 断言会员总数预期 3 实际 4：测试初始化租户 A/B 各 1 条（2 条）+ 两条事件处理器各新增 1 条（2 条）= 4，属测试期望值笔误；生产代码未改动，失败日志与 TRX 原样归档 |
| 修正测试期望后专项重跑（`t05-s02.log/.trx`） | **4/4 通过** | 4 条 S02 专项测试全部通过，保留首次失败与重跑成功记录 |
| 全量回归（`t05-s02-full-suite-regression.*`） | **30/30 通过** | 既有 26 条 + S02 新增 4 条；全部基于一次性真实 PostgreSQL 16 容器 |
| 架构回归（`t05-s02-architecture-regression.*`） | **48/48 通过** | 未新增项目引用/依赖，依赖规则保持通过 |

## 5. 实测结果与验收判据对照

测试环境：本机 Docker `postgres:16` 一次性容器（脚本 `scripts/postgres/run-rls-primitive-tests.sh`），`dotnet 10.0.x` .NET 10 Release 配置。

| 门禁/验收项 | 实测证据 | 结论 |
| --- | --- | --- |
| Outbox 轮询分发与上下文恢复 | `Dispatcher_restores_system_job_tenant_and_processes_outbox_with_inbox_side_effect` 通过：以 `PersistedWorkerJob(TenantA)` 派发，处理器观测到 `Kind=System`、`PrincipalType=SystemJob`、`UserId=null`、`TenantId=TenantA`；返回 `Claimed=1, Dispatched=1, Duplicates=0, Failed=0, DeadLettered=0`，Outbox `status=Dispatched`、`attempt_count=1`、租约清空，Inbox 1 行且 `consumer_name=tenancy-consumer`、`processed_at` 等于注入时钟；处理器新增业务 Membership 1 行；派发结束外部 `Current=null` | **Pass** |
| 重复投递零重复副作用 | `Crash_before_ack_redelivery_is_deduplicated_and_acked_without_repeating_side_effect` 通过：首次分发处理器调用 1 次并新增 Membership 1 行；超级用户模拟确认前崩溃状态（`Pending` + 过期租约 + `attempt_count=1`）后推进时钟重投，结果 `Claimed=1, Dispatched=1, Duplicates=1`，处理器调用次数仍为 1，Membership 仍仅 1 条业务新增，Inbox 仍 1 行，Outbox 最终 `Dispatched`、`attempt_count=2`；`redelivery metrics` 指标落 TRX | **Pass** |
| 崩溃恢复后消息不丢失 | `Expired_worker_lease_is_reclaimed_while_active_lease_is_not_double_claimed` 通过：过期租约 `dead-worker` 事件被重新认领并成功处理；未到期租约 `other-worker` 事件不被抢占，推进时钟超过租期后成功认领处理；租户 B 的 Pending 消息对租户 A 派发始终不可见且保持 `Pending`；最终两租户消息均已处理、其他租户消息仍在 Outbox 等待对应租户作业，无消息丢失；`lease metrics` 指标落 TRX | **Pass** |
| 失败退避与死信不产生半提交副作用 | `Handler_failure_backs_off_then_dead_letters_without_leaving_inbox_row` 通过：处理器抛异常时返回 `Failed=1`、Outbox `status=Failed, attempt_count=1, available_at=now+30s`、Inbox 0 行、业务 Membership 不增加；未到退避时间认领 0 条；到点再次失败达到 `MaxAttempts=2` 转 `DeadLetter`，Inbox 仍 0；继续推进时钟不再重复认领，处理器总调用 2 次 | **Pass** |
| S02 专项测试 | `t05-s02.trx`：`total="4" executed="4" passed="4" failed="0"`；首跑失败 `t05-s02-first.trx` 已保留 | **Pass** |
| 全量回归 | `t05-s02-full-suite-regression.trx`：`total="30" executed="30" passed="30" failed="0"` | **Pass** |
| 架构回归 | `t05-s02-architecture-regression.trx`：`total="48" executed="48" passed="48" failed="0"` | **Pass** |
| 生产代码规模门禁 | 本子任务生产新增 291/300 行（`OutboxEnvelope.cs` 16 + `InboxConsumer.cs` 52 + `OutboxDispatcher.cs` 223），新增/修改生产文件 3 个（≤12）；测试与证据日志不计 | **Pass** |
| 范围边界 | 未实现具体业务消费者、Audit 只追加原语（`CVNA-M0-T05-S03`）与并发故障注入测试（`CVNA-M0-T05-S04`）；无新迁移/依赖；`X0` 保持未启动 | **Pass** |
| 证据可核验性 | 本文件记录产物 SHA-256、TRX 计数/实测指标、复现命令及首跑失败留痕（`t05-s02-first.*`）；终端即时编译错误如实说明未单独落盘 | **Pass** |

## 6. 复现命令

```bash
# 1) Release 构建（全解决方案与测试项目均为 0 Warning / 0 Error）
dotnet build CloudVNA.sln -c Release --no-restore -v minimal \
  | tee docs/verification/artifacts/m0/test-results/t05-s02-solution-build.log
dotnet build tests/integration/CloudVNA.RlsPrimitiveTests/CloudVNA.RlsPrimitiveTests.csproj \
  -c Release --no-restore -v minimal \
  | tee docs/verification/artifacts/m0/test-results/t05-s02-build.log

# 2) S02 专项测试（4 条，一次性 PostgreSQL 16 容器）
scripts/postgres/run-rls-primitive-tests.sh --no-build \
  --filter "FullyQualifiedName~OutboxDispatchInboxTests" \
  --logger "trx;LogFileName=t05-s02.trx" \
  --logger "console;verbosity=normal" \
  --results-directory "$PWD/docs/verification/artifacts/m0/test-results"

# 3) 全量集成回归（30 条 = 既有 26 条 + S02 新增 4 条）
scripts/postgres/run-rls-primitive-tests.sh --no-build \
  --logger "trx;LogFileName=t05-s02-full-suite-regression.trx" \
  --logger "console;verbosity=normal" \
  --results-directory "$PWD/docs/verification/artifacts/m0/test-results"

# 4) 架构回归（48 条）
dotnet test tests/architecture/CloudVNA.ArchitectureTests/CloudVNA.ArchitectureTests.csproj \
  -c Release --no-restore \
  --logger "trx;LogFileName=t05-s02-architecture-regression.trx" \
  --logger "console;verbosity=normal" \
  --results-directory "$PWD/docs/verification/artifacts/m0/test-results"

# 5) 复算哈希与指标
sha256sum src/infrastructure/CloudVNA.Infrastructure/Persistence/Events/OutboxEnvelope.cs \
  src/infrastructure/CloudVNA.Infrastructure/Persistence/Events/InboxConsumer.cs \
  src/infrastructure/CloudVNA.Infrastructure/Persistence/Events/OutboxDispatcher.cs \
  tests/integration/CloudVNA.RlsPrimitiveTests/OutboxDispatchInboxTests.cs \
  docs/verification/artifacts/m0/test-results/t05-s02*.{log,trx}
grep -o 'T05-S02 [^<]*' docs/verification/artifacts/m0/test-results/t05-s02-full-suite-regression.trx
```

## 7. 范围边界声明

- 本证据仅覆盖 `CVNA-M0-T05-S02`：Outbox 轮询/租约分发、Inbox 幂等消费与持久化作业租户上下文恢复，以及“重复投递零重复副作用”“崩溃恢复后消息不丢失”验收判据。
- 采用按持久化作业租户轮询模型，不引入跨租户白名单/平台特权；租户隔离继续由强制 RLS、全局查询过滤、显式租户 Condition 与上下文守卫共同保障；未修改 S01 已提交表结构/迁移与写入原语。
- 本子任务未实现具体业务消费者，未实现 Audit 只追加表/触发器/权限（`CVNA-M0-T05-S03`），未执行并发与真实进程崩溃故障注入测试（`CVNA-M0-T05-S04`）。
- `CVNA-M0-T05` 仅 `S01`、`S02` 完成（2/4），父任务按 AND roll-up 仍为 `进行中`/`0%`；`X0` 保持 `未启动`，不预填门禁结论。

## 8. 个人开发者评审结论

| 项目 | 结果 |
| --- | --- |
| `CVNA-M0-T05-S02` 子任务评审 | `Pass`（个人开发者自评，`Hansen`） |
| 评审日期 | `2026-12-29` |
| 复核方式 | 生产代码与 SQL 事务边界评审、Release 构建（0 Warning/0 Error）、S02 专项 4/4、真实 PostgreSQL 16 全量回归 30/30、架构 48/48、TRX 指标与产物 SHA-256 核验 |
| 备注 | 开发期编译错误已即时修复，最终构建成功；S02 首跑 1 条测试期望值笔误已留痕并仅修改测试后 4/4 通过；生产代码 291/300 行；父任务 T05 仍进行中，`X0` 未启动。 |

**签署（个人开发者模式）**：`Hansen` ｜ 结论：`Pass`（`CVNA-M0-T05-S02` 范围） ｜ UTC 日期：`2026-12-29` ｜ 自评声明：个人开发者自评，无独立复核人；不含虚构复核人或代签。

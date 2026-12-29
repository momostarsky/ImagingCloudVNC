# CVNA-M0-T05-S01 证据：events schema Outbox/Inbox 表、租约状态字段与事务写入原语

## 1. 元数据

| 字段 | 值 |
| --- | --- |
| 需求编号 | `CVNA-M0-T05-S01` |
| 所属主任务 | `CVNA-M0-T05`（PG Outbox/Inbox 与 Audit 只追加原语；共 4 个子任务） |
| 架构基线 | `CVNA-ARCH-1.2.1` |
| 取证日期（UTC） | `2026-12-29T13:45:00Z` |
| 取证基态 | `13e0a91ac9733300268bfe6a399e61300df0546e`（`CVNA-M0-T04-S03` 提交）+ 本子任务工作树变更 |
| 验收判据 | 迁移可执行；与业务同事务写入样本测试通过 |
| 直接前置 | `CVNA-M0-T03`（RLS 策略与迁移基线）、`CVNA-M0-T04`（租户上下文与 DbContext 拦截器），均已完成 |
| 生产代码变更 | **234 行**（`≤300`；不含 EF 自动生成/框架迁移文件与测试代码；文件数 ≤12） |
| 个人开发者签署 | `Hansen`（个人开发者自评，无独立复核人；不冒签其他角色） |

## 2. 产物清单与 SHA-256

| 产物 | SHA-256 |
| --- | --- |
| `src/infrastructure/CloudVNA.Infrastructure/Persistence/Events/OutboxMessage.cs`（114 行） | `9fc88210a457a3dc5699cec42ebd981e83700e73febc9eb6c2c914cddfe0a68b` |
| `src/infrastructure/CloudVNA.Infrastructure/Persistence/Events/EventsConfiguration.cs`（73 行） | `a811ca4a176a4d9b3fdaea99b80f26f7dcc200316437bcdfb574c969fa2c4746` |
| `src/infrastructure/CloudVNA.Infrastructure/Persistence/Events/TransactionalEventWriter.cs`（41 行） | `916f76e62e2073cd4370f236c1d37b520ea714120cbda8b4b5ece9418b216e11` |
| `src/infrastructure/CloudVNA.Infrastructure/Persistence/CloudVnaDbContext.cs`（+6 行） | `529b9296ec468e225c8a75ae1b487ae9d6ac35506d22fcf284ea9e59d549e43b` |
| `src/infrastructure/CloudVNA.Infrastructure/Migrations/20261229134016_AddEventsOutboxInbox.cs`（迁移，不计生产行数） | `e958b6297fe848fe2d17adb49266906a9a84b9596fae093b6f3275eacbb6e287` |
| `src/infrastructure/CloudVNA.Infrastructure/Migrations/20261229134016_AddEventsOutboxInbox.Designer.cs`（EF 自动生成） | `46763fa58682355d80d4e001c9938a3e85b822616ee8778c4fce12c83c7df701` |
| `src/infrastructure/CloudVNA.Infrastructure/Migrations/CloudVnaDbContextModelSnapshot.cs`（EF 自动生成） | `021b7f70c7b13b5071b6fbfa882d55d51f42018db1ff5f54f6643c2e9b8156` |
| `tests/integration/CloudVNA.RlsPrimitiveTests/EventsOutboxPrimitiveTests.cs`（S01 新增测试） | `6765a2c281ee8d91387462d02aa18cdda2d15e37c21995097edd840a5b52d80b` |
| `tests/integration/CloudVNA.RlsPrimitiveTests/MigrationRegressionTests.cs`（追加 events 迁移回归断言） | `ec3c71cc31b477fdd2e4c998be093d5b7144cb7f582d9fb1a68fead8814be21f` |
| `tests/integration/CloudVNA.RlsPrimitiveTests/RlsTestFixture.cs`（重置清空 `events.*`） | `364e1c89b4009cfc8f0615b892681ba1122b2be2d9ec63e1f7c7bc3bc9693d1a` |
| `docs/verification/artifacts/m0/test-results/t05-s01-restore.log` | `40d104602671164ab3958225da3e1c8cabd55f0251d6df6bc911d9d5a24f44ce` |
| `docs/verification/artifacts/m0/test-results/t05-s01-build-first-failed.log` | `7400c92bfe7e35ddf1a5e8f1fdf8d896a5b00a7ed6a34b4ca725d537c15aed0b` |
| `docs/verification/artifacts/m0/test-results/t05-s01-build-after-fix.log` | `7cc011f343dbb2c9c9688f1a35738af66736f9639afb2ee9eb781e2f55a1b956` |
| `docs/verification/artifacts/m0/test-results/t05-s01-events-first-run.log` | `27468ed183ad2a74cdcc363b7b3b92e3536ce7743dffd39c7cccc6cff3ac7247` |
| `docs/verification/artifacts/m0/test-results/t05-s01-events-first-run.trx` | `a5cc914c54e13c8c2a9f05b0c6f25149da8699f725d86c1a187ddf953edcbbac` |
| `docs/verification/artifacts/m0/test-results/t05-s01-full-suite-first-failed.log` | `e8ff4a3ff1b08e634ba1f34ee9e3356bf769cde0d70de4ec305034456cdbf293` |
| `docs/verification/artifacts/m0/test-results/t05-s01-full-suite-first-failed.trx` | `b5149ed4426f6765a641dba57e28aac77eaf5c92fc3df362c9d70a5450a5aad7` |
| `docs/verification/artifacts/m0/test-results/t05-s01-full-suite-regression.log` | `2ca27c82c1b7b678f24e8f8017b033408bab35e6d1c87afd17d357c414c312da` |
| `docs/verification/artifacts/m0/test-results/t05-s01-full-suite-regression.trx` | `f8f7cd3f20bef1945ed37c9e94c9254268433f14652ea3a439b5c61395f512d0` |
| `docs/verification/artifacts/m0/test-results/t05-s01-architecture-regression.log` | `b9cd384a25cd38ea6182888985214676230cc43c73b534e3a33d728ff60f69b0` |
| `docs/verification/artifacts/m0/test-results/t05-s01-architecture-regression.trx` | `2cbfeac5c004dd95526db01a8a1de3ede25c91e63d6f2c0d24941c3ffda5df0e` |

## 3. 实现说明

- **`events` schema 与表**：新增迁移 `20261229134016_AddEventsOutboxInbox`（`EnsureSchema("events")`）建立 `events.outbox_message` 与 `events.inbox_message`。
  - `outbox_message` 15 列：`event_id`（PK）、`tenant_id`、`aggregate_type`、`aggregate_id`、`event_type`、`schema_version`、`payload`（`jsonb`）、`payload_sha256`（`char(64)`）、`correlation_id`、`occurred_at`、`available_at`、`locked_by`、`locked_until`、`attempt_count`（默认 0）、`status`；含 3 个 CHECK 约束（状态闭集 `Pending/Dispatched/Failed/DeadLetter`、`attempt_count >= 0`、`locked_by` 与 `locked_until` 成对出现）、索引 `ix_outbox_message_status_available_at(status, available_at)`。
  - `inbox_message` 4 列：`consumer_name`、`event_id`、`tenant_id`、`processed_at`；复合主键 `(consumer_name, event_id)` 满足消费幂等唯一键；索引 `ix_inbox_message_tenant_processed_at(tenant_id, processed_at)`。
  - 迁移同时调用 `RlsPolicySql.GrantSchemaUsage("events")` 与 `EnableForTenantTable`，对两表启用并强制 RLS、生成 `tenant_isolation_policy`；Down 路径按策略禁用 → 撤权 → 删表 → 删 schema 可逆回滚。
- **持久化映射**：`OutboxMessage`/`InboxMessage` 继承 `TenantScopedEntity`，由 DbContext 统一注册 `DbSet` 并纳入既有全局租户查询过滤与租户拦截器；`CloudVnaDbContext` 将自身程序集加入配置扫描以加载两表映射。
- **事务写入原语**：`TransactionalEventWriter` 提供 `EnqueueOutbox`/`RecordInbox`，只向当前 `CloudVnaDbContext` 追加记录、不自行 `SaveChanges`，并要求调用点位于与业务共享的显式事务内且 `tenant_id == RequireTenantId()`；由 S02 拦截器的事务 `SET LOCAL` 与 `SaveChanges` 守卫保障原子提交/Rollback 与跨租户拒绝。

## 4. 首跑失败留痕与修复

| 阶段 | 结果 | 事实说明 |
| --- | --- | --- |
| 首次构建（`t05-s01-build-first-failed.log`） | **失败（7 个编译错误）** | 新测试初版 `RlsDatabaseFixture.RunReadinessCheckAsync` 缺少 `username` 实参；3 处 `DbTransaction` 未显式转为 `NpgsqlTransaction` 传入事务重载。失败日志原样归档 |
| 测试修复与重新构建（`t05-s01-build-after-fix.log`） | **成功，0 Warning(s) / 0 Error(s)** | 仅修改测试代码：传入 `"cvna_app"` 并将 `transaction.GetDbTransaction()` 显式转换为 `NpgsqlTransaction`；源码/迁移未因此修改 |
| S01 专项首跑（`t05-s01-events-first-run.*`） | **3/3 通过** | 迁移结构/约束/RLS、业务+Outbox/Inbox 同事务提交与回滚、事务/跨租户守卫与隔离全部通过，首跑记录保留 |
| 全量回归首跑（`t05-s01-full-suite-first-failed.*`） | **25/26，1 条失败** | 更新后的 `MigrationRegressionTests` 在回滚到 Baseline 后仍调用 `has_schema_privilege('cvna_app','events','USAGE')`，因 `events` schema 已被 Down 删除而报 SQLSTATE `3F000`；证明新增迁移 Down 已真正移除 schema。修复仅限测试快照查询增加 `pg_namespace` 存在性判断 |
| 全量回归重跑（`t05-s01-full-suite-regression.*`） | **26/26 通过** | 既有 23 条 + S01 新增 3 条；迁移回归含 3 条迁移、initial 2 张 events 表/2 条策略、partial down 后 events 表与 schema 均为 0、重复前滚/全回滚/再前滚快照一致 |
| 架构回归（`t05-s01-architecture-regression.*`） | **48/48 通过** | 无新增项目引用/依赖，依赖关系约束未破坏 |

## 5. 实测结果与验收判据对照

测试环境：本机 Docker `postgres:16` 一次性容器（脚本 `scripts/postgres/run-rls-primitive-tests.sh`），`dotnet 10.0.405`，Release 配置。

| 门禁/验收项 | 实测证据 | 结论 |
| --- | --- | --- |
| 迁移可执行 | 锁定还原成功；Release 全解决方案 `0 Warning(s) / 0 Error(s)`；全量测试夹具 `MigrateAsync()` 成功；`MigrationRegressionTests` 重复迁移/部分回滚/全量回滚/再次前滚均通过；S01 专项断言 outbox 15 列、inbox 4 列、5 个租约/状态字段、3 个 CHECK、2 个 RLS 强制表、2 条策略、2 个索引，非法状态/租约配对/负重试均为 SQLSTATE `23514` 且 0 行落库 | **Pass** |
| 与业务同事务写入样本测试 | `Business_write_and_outbox_inbox_commit_or_rollback_atomically_in_same_transaction` 通过：同一显式事务与同一 `SaveChangesAsync` 内写入新 Membership + Outbox Pending 记录 + Inbox 记录并提交，超级用户核验业务行 2、Outbox 1、Inbox 1，`payload->>'kind'='IngestionCommitted'`、`status=Pending`、`attempt_count=0`、`locked_by/locked_until=null`；第二个事务写入业务+Outbox+Inbox 后回滚，三类增量均为 0 | **Pass** |
| 事务守卫与基础上下文隔离 | `Writer_guards_transaction_and_tenant_and_events_are_rls_isolated` 通过：无显式事务调用抛出“显式数据库事务”错误；租户不匹配抛出“当前租户上下文”错误；租户 B 事务内 EF/原生查询 Outbox/Inbox 均 0；租户 B 事务内插入租户 A Outbox 被 RLS 拒绝 SQLSTATE `42501`；无上下文 EF/原生查询均 0；超级用户可见 1 行 | **Pass** |
| S01 专项测试 | `t05-s01-events-first-run.trx`：`total="3" executed="3" passed="3" failed="0"` | **Pass** |
| 全量回归 | `t05-s01-full-suite-regression.trx`：`total="26" executed="26" passed="26" failed="0"`；迁移回归指标：`migrations=3 ... eventTables=2 eventRlsForcedTables=2 eventPolicies=2 ... partialDownEventTables=0 ... zeroDownEventTables=0` | **Pass** |
| 架构回归 | `t05-s01-architecture-regression.trx`：`total="48" executed="48" passed="48" failed="0"` | **Pass** |
| 生产代码规模门禁 | 生产代码 234/300 行（实体 114 + 配置 73 + 写入原语 41 + DbContext +6）；迁移/Snapshot/Designer 不计；改动生产文件 4 个（≤12），新增测试 1 个 | **Pass** |
| 证据可核验性 | 本文件记录产物 SHA-256、TRX 计数/指标、复现命令及首次构建失败/全量首跑失败留痕 | **Pass** |

## 6. 复现命令

```bash
# 1) 锁定还原与 Release 构建
dotnet restore CloudVNA.sln --locked-mode \
  | tee docs/verification/artifacts/m0/test-results/t05-s01-restore.log
dotnet build CloudVNA.sln -c Release --no-restore -v minimal \
  | tee docs/verification/artifacts/m0/test-results/t05-s01-build-after-fix.log

# 2) 仅运行 S01 Outbox/Inbox 迁移与原语测试（3 条，一次性 PostgreSQL 16 容器）
scripts/postgres/run-rls-primitive-tests.sh --no-build \
  --filter "FullyQualifiedName~EventsOutboxPrimitiveTests" \
  --logger "trx;LogFileName=t05-s01-events-first-run.trx" \
  --results-directory "$PWD/docs/verification/artifacts/m0/test-results"

# 3) 全量集成回归（26 条，含迁移回归与 S01 新增 3 条）
scripts/postgres/run-rls-primitive-tests.sh --no-build \
  --logger "trx;LogFileName=t05-s01-full-suite-regression.trx" \
  --results-directory "$PWD/docs/verification/artifacts/m0/test-results"

# 4) 架构回归（48 条）
dotnet test tests/architecture/CloudVNA.ArchitectureTests/CloudVNA.ArchitectureTests.csproj \
  -c Release --no-build \
  --logger "trx;LogFileName=t05-s01-architecture-regression.trx" \
  --results-directory "$PWD/docs/verification/artifacts/m0/test-results"

# 5) 复算产物哈希与指标
sha256sum src/infrastructure/CloudVNA.Infrastructure/Persistence/Events/*.cs \
  src/infrastructure/CloudVNA.Infrastructure/Persistence/CloudVnaDbContext.cs \
  src/infrastructure/CloudVNA.Infrastructure/Migrations/20261229134016_AddEventsOutboxInbox*.cs \
  tests/integration/CloudVNA.RlsPrimitiveTests/EventsOutboxPrimitiveTests.cs \
  docs/verification/artifacts/m0/test-results/t05-s01-*.{log,trx}
grep -o 'T05-S01 [^<]*' docs/verification/artifacts/m0/test-results/t05-s01-full-suite-regression.trx
```

## 7. 范围边界声明

- 本证据仅覆盖 `CVNA-M0-T05-S01`：`events` schema 中 Outbox/Inbox 表、租约状态字段、迁移与同事务写入原语，以及迁移可执行/同事务原子性/基础隔离样本测试。
- 本子任务未实现 Outbox 分发租约抢占与 worker 状态机、消费幂等 `ON CONFLICT`、DLQ 重试（`CVNA-M0-T05-S02`），未实现 Audit 只追加 trigger/权限/哈希链（`CVNA-M0-T05-S03`），未执行并发失败注入（`CVNA-M0-T05-S04`）；未新增项目引用或依赖包。
- 新增迁移经 `dotnet ef` 生成并追加手写 RLS/授权 SQL；EF Snapshot/Designer 已同步，主干依赖图仍为 61 节点/111 边。
- `CVNA-M0-T05` 仅 `S01` 完成（1/4），父任务按 AND roll-up 仍为 `进行中`/`0%`；`X0` 保持 `未启动`，不预填门禁结论。

## 8. 个人开发者评审结论

| 项目 | 结果 |
| --- | --- |
| `CVNA-M0-T05-S01` 子任务评审 | `Pass`（个人开发者自评，`Hansen`） |
| 评审日期 | `2026-12-29` |
| 复核方式 | 生产代码与迁移 SQL 评审、EF Snapshot 对照、锁定还原与 Release 全解决方案构建（0 Warning/0 Error）、S01 专项 3/3、真实 PostgreSQL 16 全量回归 26/26、迁移重复/回滚/前滚回归、架构 48/48、TRX 指标与产物 SHA-256 核验 |
| 备注 | 首次构建错误与全量回归首跑 `events schema does not exist` 失败均已原样留痕，仅修复测试代码后通过；S01 专项首跑 3/3 通过；生产代码 234/300 行；父任务 T05 仍进行中，`X0` 未启动。 |

**签署（个人开发者模式）**：`Hansen` ｜ 结论：`Pass`（`CVNA-M0-T05-S01` 范围） ｜ UTC 日期：`2026-12-29` ｜ 自评声明：个人开发者自评，无独立复核人；不含虚构复核人或代签。

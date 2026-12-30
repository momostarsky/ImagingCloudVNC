# CVNA-M0-T05-S04 证据：TC-MT-017、Outbox/Audit 并发与崩溃恢复测试及 X0 证据链接

## 1. 元数据

| 字段 | 值 |
| --- | --- |
| 需求编号 | `CVNA-M0-T05-S04` |
| 所属主任务 | `CVNA-M0-T05`（PG Outbox/Inbox 与 Audit 只追加原语；共 4 个子任务） |
| 架构基线 | `CVNA-ARCH-1.2.1` |
| 取证日期（UTC） | `2026-12-30T02:50:51Z` |
| 取证基态 | `006adba`（`CVNA-M0-T05-S03` 完成）+ 本子任务工作树变更 |
| 验收判据 | 测试通过并保留首跑日志；证据链接有效 |
| 直接前置 | `CVNA-M0-T05-S03`（已完成） |
| 范围边界 | `TC-MT-017` 原语级断言、Outbox 并发认领/业务中途崩溃恢复、Audit 并发哈希链连续性及当前 `T05` 证据链接归档；不含具体业务 Consumer、真实进程级 kill、完整 `X0` 准出评审与 `M0-T06`–`T10` |
| 生产代码变更 | **79 行**（`OutboxDispatcher.cs` +78/-1；`≤300`；1 个生产文件 `≤12`；测试、日志不计） |
| 个人开发者签署 | `Hansen`（个人开发者自评，无独立复核人；不冒签其他角色） |

## 2. 产物清单与 SHA-256

| 产物 | SHA-256 |
| --- | --- |
| `src/infrastructure/CloudVNA.Infrastructure/Persistence/Events/OutboxDispatcher.cs`（TC-MT-017 安全校验/死信告警，生产变更 79 行） | `76166537d6030c9ea38f92ed2e9eb965fe2d4c66befb9e96043161403afdfc19` |
| `tests/integration/CloudVNA.RlsPrimitiveTests/OutboxAuditConcurrencyCrashTests.cs`（S04 新增 4 条测试） | `d9ef84f2af5829363d4ea3518724b5113cf212879badd7de11d08da067f445d8` |
| `docs/verification/artifacts/m0/test-results/t05-s04-build.log` | `55404d4c41978bb4ed2475c8cbbdd27cd1c1691017267048f5892f65dd7cfaec` |
| `docs/verification/artifacts/m0/test-results/t05-s04-solution-build.log`（全解决方案 Release 构建） | `55f6b89a718938bedc9289c8ce2bc0931407701c973a0e0ada0974a141633d91` |
| `docs/verification/artifacts/m0/test-results/t05-s04-first.log`（首跑 4/4 通过） | `9c1a48461b0f027717dc431d6f5e3f6bdf2f847bf02800fc5ac5ad342534b12e` |
| `docs/verification/artifacts/m0/test-results/t05-s04-first.trx`（首跑 4/4 通过） | `dd04b442ed9490a820f179fe0dc0135122c6cf93d6481a469be17955d21d5ec6` |
| `docs/verification/artifacts/m0/test-results/t05-s04-full-suite-regression.log`（全量 38/38） | `ad996297d46554bdc2317ff06217a5900b081d52392b5994cc7668ff8fbbfacf` |
| `docs/verification/artifacts/m0/test-results/t05-s04-full-suite-regression.trx`（全量 38/38） | `04eb25ef9b5406d632c823c3ef8fd1af5085851aa95ba26e7ac563c8274a73fc` |
| `docs/verification/artifacts/m0/test-results/t05-s04-architecture-regression.log`（架构 48/48） | `c4fcd434e440eace01a8c2b14b8a578fa565dc89118e47aea59cd6784e282a06` |
| `docs/verification/artifacts/m0/test-results/t05-s04-architecture-regression.trx`（架构 48/48） | `4ff453acdb3109a8b7cc4ab1f30c6cbd91c5047e7c5de83fa1622f51fdf8d6d9` |

## 3. 实现与测试说明

- **`TC-MT-017` 生产最小补齐（`OutboxDispatcher.cs`）**：
  - `OutboxDispatchOptions` 增补可选回调 `OnSecurityViolation(OutboxEnvelope, string reason)`；
  - 新增 `OutboxEnvelopeGuard.Validate(envelope, expectedTenantId)`：空 `Envelope.TenantId` 返回 `empty_tenant_id`，与恢复的持久化作业租户不一致返回 `tenant_context_mismatch`，载荷 JSON 无法解析返回 `invalid_payload`，载荷根对象若携带 `tenantId`/`tenant_id` 则校验其为非空且与信封租户一致，否则返回 `invalid_payload_tenant`/`empty_payload_tenant`/`payload_tenant_mismatch`；
  - `OutboxDispatcher` 在认领后、进入 `InboxConsumer`/调用任何业务 Handler 之前执行守卫；命中异常时不执行 Handler、不写 Inbox/业务表，使用带 `event_id + tenant_id + locked_by` 条件的 `UPDATE` 将消息置为 `DeadLetter` 并清空租约，随后调用 `OnSecurityViolation` 触发安全告警回调；告警回调不改变 `OutboxDispatchResult` 的 `DeadLettered` 计数语义。
- **S04 新增 4 条集成测试（`OutboxAuditConcurrencyCrashTests`，真实一次性 PostgreSQL 16 容器）**：
  1. `Envelope_tenant_mismatch_is_dead_lettered_with_security_alert_and_zero_cross_tenant_writes`（`[Trait("Case","TC-MT-017")]`）：租户 A 合法入队但载荷内记录归属租户 B；分发结果 `Claimed=1 / DeadLettered=1`，安全告警 1 次且原因为 `payload_tenant_mismatch`，Handler 0 次，消息状态 `DeadLetter` 且 `attempt_count=1`，Inbox 0 行，租户 membership 总行数保持 2（仅两租户种子），跨租户误写 0；另外直接向 `InboxConsumer` 投递篡改 `Envelope.TenantId=租户B` 与 `Guid.Empty` 的伪造信封均在 SQL 执行前抛 `InvalidOperationException`，Handler 仍 0 次、Inbox 0 行、业务行不增。
  2. `Concurrent_dispatchers_claim_once_and_apply_single_side_effect`：两个独立 `OutboxDispatcher`（不同 Worker 名/上下文/连接）并发处理同一租户单条 Outbox，汇总 `Claimed=1 / Dispatched=1 / Duplicates=0`，Handler 1 次，业务副作用 1 行，Inbox 1 行，消息最终 `Dispatched` 且 `attempt_count=1`。
  3. `Crash_mid_handler_rolls_back_inbox_and_business_then_retry_succeeds_once`：首轮 Handler 在 `DbSet.Add` 后抛异常模拟事务提交前崩溃；Outbox 置 `Failed`、`attempt_count=1`、`available_at=BaseTime+10s` 且清空租约，Inbox 与业务新增均回滚（0 残留、membership 仍 1 行）；推进时钟越过退避后重投成功一次，`Dispatched / attempt_count=2`，业务行 +1、Inbox 1 行，Handler 总计 2 次但仅 1 次提交副作用。
  4. `Concurrent_audit_appends_are_serialized_into_contiguous_hash_chain`：6 个并发写事务同时以 `AuditWriter.AppendAsync` 追加租户 A 审计；事务级 advisory lock 串行化后 `sequence_no` 恰为 `1..6` 无重复无缺口，`AuditIntegrityVerifier` 返回 `IsValid=true / RecordCount=6`，尾部 `entry_hash` 为 64 位小写十六进制，全表 `sequence_no` 去重计数 6。
- **不改既有行为**：正常载荷未携带 `tenantId` 字段时守卫放行，既有 S01–S03 测试与迁移回归全部保持通过；`OutboxDispatchOptions` 以可选命名参数方式扩展，原调用编译兼容。

## 4. 首次运行与历史留痕

| 阶段 | 结果 | 事实说明 |
| --- | --- | --- |
| Release 构建（`t05-s04-build.log` / `t05-s04-solution-build.log`） | **首次即通过** | 测试项目与全解决方案均 0 Warning(s) / 0 Error(s)，未产生构建失败日志 |
| S04 专项首跑（`t05-s04-first.log/.trx`） | **4/4 通过** | 首跑即全绿，无失败/重跑日志需要留痕；`t05-s04-first.*` 原样保留作为首跑证据 |
| 全量回归（`t05-s04-full-suite-regression.*`） | **38/38 通过** | 既有 34 条 + S04 新增 4 条；一次性真实 PostgreSQL 16 容器自启自毁 |
| 架构回归（`t05-s04-architecture-regression.*`） | **48/48 通过** | 无新项目引用/依赖漂移 |

## 5. 实测结果与验收判据对照

| 门禁/验收项 | 实测证据 | 结论 |
| --- | --- | --- |
| `TC-MT-017` 跨租户/空 `Envelope.TenantId` 拒绝与零误写 | 首跑 TRX metrics：`poisonClaimed=1 deadLettered=1 securityAlerts=1 alertReason=payload_tenant_mismatch handlerCalls=0 inboxRows=0 crossTenantWriteRows=0 forgedTenantRejected=true emptyTenantRejected=true`；载荷归属另一方租户的消息进 `DeadLetter` 并触发告警，直接伪造 `tenantId=租户B` / `Guid.Empty` 信封被 `InboxConsumer` 在写入前拒绝 | **Pass** |
| Outbox 并发认领与恰好一次副作用 | TRX metrics：`workers=2 totalClaimed=1 totalDispatched=1 handlerCalls=1 inboxRows=1 businessSideEffectRows=1 outboxStatus=Dispatched attemptCount=1`；`FOR UPDATE SKIP LOCKED` + 租约 + Inbox 幂等共同保证无重复消费 | **Pass** |
| 业务中途崩溃回滚与重投恢复 | TRX metrics：`firstFailed=1 partialBusinessRows=0 partialInboxRows=0 backoffSeconds=10 retryDispatched=1 handlerCallsTotal=2 businessRowsFinal=1 inboxRowsFinal=1 outboxStatus=Dispatched attemptCount=2`；消息不丢失且崩溃回滚不留半写 | **Pass** |
| Audit 并发追加哈希链连续无缺口 | TRX metrics：`writers=6 serializedSequences=1..6 uniqueSequences=6 verifierValid=true recordCount=6 entryHashFormatValid=true`；advisory lock 串行化在真实 PG 并发事务下保持连续序号与哈希链 | **Pass** |
| 测试通过与首跑日志保留 | 专项首跑 `4/4 Passed`（TRX `total=4 executed=4 passed=4 failed=0`）；全量 `38/38 Passed`（`total=38 executed=38 passed=38 failed=0`）；架构 `48/48 Passed`；构建 `0 Warning / 0 Error`；首跑 `t05-s04-first.log/.trx` 与构建/全量/架构日志均已归档 | **Pass** |
| 生产代码规模门禁 | 本子任务生产变更 79/300 行（1 个生产文件 `OutboxDispatcher.cs` +78/-1），新增/修改非生成文件 1 个（≤12）；测试与日志不计 | **Pass** |
| 证据链接有效与 X0 证据归档 | §2 产物 SHA-256 可复算；§6 汇总 `CVNA-M0-T05` 全部子任务与 X0 ④ 相关证据相对链接，目标文件在工作区真实存在；`X0` 保持 `未启动`，未预填结论 | **Pass** |

## 6. `X0` 证据链接归档（`CVNA-M0-T05` 及已完成的 X0 ④ 相关子集）

> 本节仅归档可访问的真实证据链接，供后续 `X0` 全量核对与 Evidence Manifest 编制引用；**不改变 `X0` 状态（仍为 `未启动`）**，不代替 `docs/verification/m0-evidence-manifest.json`、`docs/verification/artifacts/m0/SHA256SUMS` 与 `m0-gate-review.md` 的正式准出评审。

### 6.1 `CVNA-M0-T05`（PG Outbox/Inbox 与 Audit 只追加原语）四子任务证据

| 子任务 | 范围与关键结果 | 证据链接 |
|---|---|---|
| `CVNA-M0-T05-S01` | `events.outbox_message` 15 列/`events.inbox_message` 强制 RLS、租约状态约束、同事务写入原语与业务+事件原子提交/回滚 | [t05-s01-outbox-inbox-schema-writer.md](t05-s01-outbox-inbox-schema-writer.md) |
| `CVNA-M0-T05-S02` | Outbox 轮询/租约分发、`FOR UPDATE SKIP LOCKED`、退避与死信、Inbox 幂等消费、持久化作业租户上下文恢复 | [t05-s02-outbox-dispatch-inbox-idempotency.md](t05-s02-outbox-dispatch-inbox-idempotency.md) |
| `CVNA-M0-T05-S03` | `audit.audit_log` 17 列/强制 RLS/最小权限、DB 禁改触发器、哈希链写入与完整性校验、`TC-SEC-010` 全角色 42501 拒绝 | [t05-s03-audit-append-only-hash-chain.md](t05-s03-audit-append-only-hash-chain.md) |
| `CVNA-M0-T05-S04` | `TC-MT-017` 跨租户/空信封拒绝+DLQ+安全告警+零误写、并发认领恰好一次、业务中途崩溃回滚重投、Audit 并发哈希链；全量 38/38、架构 48/48 | 本文 |

### 6.2 已完成 `X0 ④` 相关证据总览（T01–T05 当前子集）

| 证据主题 | 已覆盖结果 | 证据链接 |
|---|---|---|
| 工具链与包版本锁定 | .NET 10 / PostgreSQL 16 镜像 / DCMTK 清点；`Directory.Packages.props` 精确版本与 `packages.lock.json` 锁定 | [toolchain-inventory.md](toolchain-inventory.md)、[t01-s02-solution-package-lock.md](t01-s02-solution-package-lock.md) |
| 干净克隆还原与构建 | `--locked-mode` 还原与 Release 构建 0 Warning/0 Error | [t01-s03-cleanroom-restore-build.md](t01-s03-cleanroom-restore-build.md) |
| 5 Host 与 14 模块骨架 | 5 个 Host 骨架、56 个模块层项目入 Solution、分层引用铁律 | [t02-s01-host-skeleton.md](t02-s01-host-skeleton.md)、[t02-s02-module-skeleton.md](t02-s02-module-skeleton.md) |
| 架构依赖测试与依赖图 | 48/48 架构规则测试；61 节点/111 边、无环、跨模块私有层越界 0 | [t02-s03-architecture-tests.md](t02-s03-architecture-tests.md)、[t02-s04-dependency-graph-x0-evidence.md](t02-s04-dependency-graph-x0-evidence.md)、[dependency-graph.json](dependency-graph.json) |
| RLS 与迁移链 | `TC-MT-001`–`TC-MT-006` 原语、迁移重复/回滚、空上下文启动、`SET LOCAL` 与会话级设置拦截 | [t03-s01-dbcontext-tenant-baseline.md](t03-s01-dbcontext-tenant-baseline.md)、[t03-s02-rls-migration-context.md](t03-s02-rls-migration-context.md)、[t03-s03-rls-primitive-tests.md](t03-s03-rls-primitive-tests.md)、[t03-s04-migration-regression-x0-evidence.md](t03-s04-migration-regression-x0-evidence.md) |
| 分型上下文与拦截器 | fail-closed 契约、HTTP/Worker/Platform 解析、DbContext 全局过滤/事务/SaveChanges 拦截 | [t04-s01-tenant-context-contracts.md](t04-s01-tenant-context-contracts.md)、[t04-s02-context-resolution-and-interceptors.md](t04-s02-context-resolution-and-interceptors.md)、[t04-s03-interceptor-primitive-tests.md](t04-s03-interceptor-primitive-tests.md) |
| Outbox/Inbox 与 Audit 原语 | 同事务原子写入、分发/幂等/崩溃恢复、Audit 只追加与哈希链、`TC-SEC-010`、`TC-MT-017` 并发/崩溃与跨租户零误写 | 本文 §6.1 |

### 6.3 仍未完成、不得提前声明的 `X0` 项

- `CVNA-M0-T06`（CI 质量/安全/SBOM/契约门禁与 `TC-SEC-016` 自证）、`CVNA-M0-T07`–`T09`（`SP0-A`–`SP0-D`）、`CVNA-M0-T10`（Compose、`SP0` 汇总、ADR-011~021 签署、`m0-conformance-baseline.md`、`m0-sp0-spike-report.md`、Evidence Manifest 与 `SHA256SUMS`）均未完成；
- `X0` 仍为 `未启动`，本证据不构成 `X0` 准出结论；正式核对表、证据清单哈希与签署待 `M0` 全部主任务完成后按 [03 §4.1 ④](../../../dev/03_里程碑产物验证与输出文档规范.md) 与 [m0-gate-review.md](../../m0-gate-review.md) 流程生成。

## 7. 复现命令

```bash
# 1) Release 构建（均为 0 Warning / 0 Error）
dotnet build tests/integration/CloudVNA.RlsPrimitiveTests/CloudVNA.RlsPrimitiveTests.csproj \
  -c Release --no-restore -v minimal \
  | tee docs/verification/artifacts/m0/test-results/t05-s04-build.log
dotnet build CloudVNA.sln -c Release --no-restore -v minimal \
  | tee docs/verification/artifacts/m0/test-results/t05-s04-solution-build.log

# 2) S04 专项测试（4 条，一次性 PostgreSQL 16 容器）
scripts/postgres/run-rls-primitive-tests.sh --no-build \
  --filter "FullyQualifiedName~OutboxAuditConcurrencyCrashTests" \
  --logger "trx;LogFileName=t05-s04-first.trx" \
  --logger "console;verbosity=normal" \
  --results-directory "$PWD/docs/verification/artifacts/m0/test-results"

# 3) 全量集成回归（38 条 = 既有 34 条 + S04 新增 4 条）
scripts/postgres/run-rls-primitive-tests.sh --no-build \
  --logger "trx;LogFileName=t05-s04-full-suite-regression.trx" \
  --logger "console;verbosity=normal" \
  --results-directory "$PWD/docs/verification/artifacts/m0/test-results"

# 4) 架构回归（48 条）
dotnet test tests/architecture/CloudVNA.ArchitectureTests/CloudVNA.ArchitectureTests.csproj \
  -c Release --no-restore --no-build \
  --logger "trx;LogFileName=t05-s04-architecture-regression.trx" \
  --logger "console;verbosity=normal" \
  --results-directory "$PWD/docs/verification/artifacts/m0/test-results"

# 5) 复算哈希与测试计数
sha256sum src/infrastructure/CloudVNA.Infrastructure/Persistence/Events/OutboxDispatcher.cs \
  tests/integration/CloudVNA.RlsPrimitiveTests/OutboxAuditConcurrencyCrashTests.cs \
  docs/verification/artifacts/m0/test-results/t05-s04*.{log,trx}
grep -o 'total="[0-9]*" executed="[0-9]*" passed="[0-9]*" failed="[0-9]*"' \
  docs/verification/artifacts/m0/test-results/t05-s04*.trx
```

## 8. 范围边界声明

- 本证据仅覆盖 `CVNA-M0-T05-S04`：`TC-MT-017` 原语级拒绝/死信/告警/零误写、Outbox 并发认领、业务中途崩溃回滚与重投、Audit 并发哈希链连续性，以及 `T05` 证据链接归档。
- “安全告警”在本原语阶段以 `OnSecurityViolation` 回调为可观测接入点，由上层运维告警/审计适配器承接；本任务不建设生产告警通道，不将回调触发冒充为外部告警系统已集成。“崩溃恢复”以事务提交前抛异常回滚 + 租约/退避重投验证，未执行真实 `WorkerHost` 进程 `SIGKILL` 注入（完整进程级故障注入属后续集成/运维验证）。
- 本子任务未实现具体业务 Consumer/审计埋点、未改 `events`/`audit` schema 或迁移、未声明 `X0` 准出、未提前推进 `M0-T06`–`T10`；`X0` 保持 `未启动`。

## 9. 个人开发者评审结论

| 项目 | 结果 |
| --- | --- |
| `CVNA-M0-T05-S04` 子任务评审 | `Pass`（个人开发者自评，`Hansen`） |
| 评审日期 | `2026-12-30` |
| 复核方式 | 生产守卫代码评审、4 条真实 PostgreSQL 16 集成测试首跑与全量回归、Release 全解决方案构建（0 Warning/0 Error）、架构 48/48、TRX 计数与产物 SHA-256 核验、证据链接机械核对 |
| 备注 | S04 专项首跑即 4/4 全绿（无失败日志）；全量 38/38；`CVNA-M0-T05` 四个子任务全部 `Done`，父任务按 AND roll-up 达成 `Done`/`100%`；`X0` 仍为 `未启动`。 |

**签署（个人开发者模式）**：`Hansen` ｜ 结论：`Pass`（`CVNA-M0-T05-S04` 范围） ｜ UTC 日期：`2026-12-30` ｜ 自评声明：个人开发者自评，无独立复核人；不含虚构复核人或代签。

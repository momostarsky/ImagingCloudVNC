# CVNA-M0-T05-S03 证据：Audit 只追加表、DB 禁改触发器/权限与写入原语

## 1. 元数据

| 字段 | 值 |
| --- | --- |
| 需求编号 | `CVNA-M0-T05-S03` |
| 所属主任务 | `CVNA-M0-T05`（PG Outbox/Inbox 与 Audit 只追加原语；共 4 个子任务） |
| 架构基线 | `CVNA-ARCH-1.2.1` |
| 取证日期（UTC） | `2026-12-30T02:39:27Z` |
| 取证基态 | `f891c9b`（`CVNA-M0-T05-S02` 完成）+ 本子任务工作树变更 |
| 验收判据 | `UPDATE`/`DELETE` 被拒绝；`TC-SEC-010` 原语断言通过 |
| 直接前置 | `CVNA-M0-T05-S02`、`CVNA-M0-T03-S02`（迁移与 RLS Context）均已完成 |
| 范围边界 | 仅 `audit.audit_log` 只追加表结构/RLS/权限/DB 禁改触发器、哈希链写入与完整性校验原语；不含具体业务审计埋点、并发/崩溃故障注入与 X0/V1 完整审计查询 |
| 生产代码变更 | **282 行**（`≤300`；4 个新增生产文件 270 行 + `RlsPolicySql.cs` +9 行 + `CloudVnaDbContext.cs` +3 行；迁移、测试与证据日志不计） |
| 个人开发者签署 | `Hansen`（个人开发者自评，无独立复核人；不冒签其他角色） |

## 2. 产物清单与 SHA-256

| 产物 | SHA-256 |
| --- | --- |
| `src/infrastructure/CloudVNA.Infrastructure/Persistence/Audit/AuditLog.cs`（105 行） | `3c6535af3e8201558374a4e87c858789acf0ecfc1f5159768eb9e8570b8b25f8` |
| `src/infrastructure/CloudVNA.Infrastructure/Persistence/Audit/AuditLogConfiguration.cs`（44 行） | `ff8103ded46f75e6ef6fcfb009e617c5102192c0320f032d472a75900871099a` |
| `src/infrastructure/CloudVNA.Infrastructure/Persistence/Audit/AuditWriter.cs`（47 行） | `dcbcd9713b52b5268ae5aca8a307b7014038832d1d9489280dc80dc89baa6a82` |
| `src/infrastructure/CloudVNA.Infrastructure/Persistence/Audit/AuditIntegrityVerifier.cs`（74 行） | `6e2771d9624defd3caf4c0621b5cf43fe8a7a1c064a741b4c8d6057154d2ce17` |
| `src/infrastructure/CloudVNA.Infrastructure/Persistence/Rls/RlsPolicySql.cs`（+9 行） | `ef323dc6f87f506bec6b283d41b695fd3067798f6b709a1726a2bf9fd4942b4b` |
| `src/infrastructure/CloudVNA.Infrastructure/Persistence/CloudVnaDbContext.cs`（+3 行） | `f9678be1673de7eb8dcf6f61b6af474c5124b52c8d07c58bfe32ed1a77a8059d` |
| `src/infrastructure/CloudVNA.Infrastructure/Migrations/20261229142445_AddAuditLogAppendOnly.cs`（迁移） | `142da156a71e227b2b2fb046b33e2076afde1d3a561899f72122169550a86b3e` |
| `src/infrastructure/CloudVNA.Infrastructure/Migrations/20261229142445_AddAuditLogAppendOnly.Designer.cs`（自动生成） | `378c6d1e07c721781879683d26cef7c7da6aa3ec2dc8613f2108ce761dbf81ac` |
| `src/infrastructure/CloudVNA.Infrastructure/Migrations/CloudVnaDbContextModelSnapshot.cs`（自动生成） | `0cf3ceb4d31f9ad76ff0588db8a08a86595b892ac7fde9f954af6f4480177108` |
| `tests/integration/CloudVNA.RlsPrimitiveTests/AuditAppendOnlyTests.cs`（S03 新增 4 条测试） | `c26bd2e81a3f6384eabd7f7e3652afbac15c11f5a437fd8057e8eb5cbef1a773` |
| `tests/integration/CloudVNA.RlsPrimitiveTests/MigrationRegressionTests.cs`（迁移/回滚断言扩展） | `a965bb4612d5c2d4904783f696dc22095300829a120dbec3d8649a6d1ff0f9c7` |
| `tests/integration/CloudVNA.RlsPrimitiveTests/RlsTestFixture.cs`（隔离清理 Audit） | `151fa3fa3bb2a91699d76ec4482552d8a0de8b5fe950646b31616b4899f2c5aa` |
| `docs/verification/artifacts/m0/test-results/t05-s03-build.log` | `252fdf11e9ccad6529d939ac941b5a508de7b251160cfcc037bf0d7102c7a071` |
| `docs/verification/artifacts/m0/test-results/t05-s03-solution-build.log`（全解决方案 Release 构建） | `cbad56cd4e4c9f8441c5744143c6ad38d821a15bf1c1613e10fb5499b241b3cc` |
| `docs/verification/artifacts/m0/test-results/t05-s03-first.log`（首跑 0/4 失败留痕） | `8453e3b1eca94141cdcf3086cc92e04c5cd11167fd6008559670fed43f3db8b5` |
| `docs/verification/artifacts/m0/test-results/t05-s03-first.trx`（首跑 0/4 失败留痕） | `948aa13aa85b8ba61476d2559860f5f55127470acb3a3e51ca2df87ed96e573d` |
| `docs/verification/artifacts/m0/test-results/t05-s03-second.log`（第二轮 0/4 失败留痕） | `f8e41f63e970801cbc656e804b751b270e312fffde7263a716b0af147ccafacf` |
| `docs/verification/artifacts/m0/test-results/t05-s03-second.trx`（第二轮 0/4 失败留痕） | `a6ecac988836f4f3a3d636a66166a77663c780abc89dd79faf82b65ea65ea30f` |
| `docs/verification/artifacts/m0/test-results/t05-s03.log` | `7105e4711edac0e45afae59598570fc4ee52c43f975e527be0fdc42f6a711706` |
| `docs/verification/artifacts/m0/test-results/t05-s03.trx` | `0448132f267097954d7ad13153b48644e32fc9eb970a7e8ea5cc0af0a007db71` |
| `docs/verification/artifacts/m0/test-results/t05-s03-full-suite-regression.log` | `7ef5d4c338ab9fd00eb6f348ecfff333cc9856ad94d8f13ae726e4411c35ba7e` |
| `docs/verification/artifacts/m0/test-results/t05-s03-full-suite-regression.trx` | `b9885ba8abd3ca105b43b14eecf0f59129a2c9b0ea954b18e09a27d10883eda7` |
| `docs/verification/artifacts/m0/test-results/t05-s03-architecture-regression.log` | `b2bb002c2819408f9eda001eabf1f383e3852e315c49ea106bee1d7cc89af66b` |
| `docs/verification/artifacts/m0/test-results/t05-s03-architecture-regression.trx` | `92553a96e7c8e85098247ed4b6f837a9dd346376ba588ad35af06825313e8657` |

## 3. 实现说明

- **只追加表 `audit.audit_log`**：17 列（`audit_id` PK、`sequence_no`、`occurred_at`、`principal_type/principal_id`、`credential_fingerprint`、`action`、`target_type/target_id`、`outcome`、`reason_code`、`ip_hash`、`correlation_id`、`metadata json`、`previous_hash`、`entry_hash`、`tenant_id`）；4 项 CHECK（`sequence_no > 0`、`outcome IN ('Success','Denied','Failure')`、`metadata` 为 JSON object、哈希为 64 位小写十六进制）；唯一索引 `ux_audit_log_tenant_sequence_no(tenant_id, sequence_no)` + 3 个查询索引（租户时间、主体时间、租户动作），共 4 个非 PK 索引。
- **RLS 与最小权限**：表 `ENABLE/FORCE ROW LEVEL SECURITY`，`tenant_isolation_policy` 对 `cvna_app`、`cvna_worker` 生效，`USING/WITH CHECK` 均为 `tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid`；`GrantSchemaUsage("audit")` 授予 schema USAGE；仅授予 `cvna_app`、`cvna_worker` `SELECT + INSERT`，显式 `REVOKE ALL FROM PUBLIC` 并撤销 `UPDATE/DELETE/TRUNCATE`。`cvna_migrator` 作为表 Owner 保留更新权限，因此额外由 DB 触发器兜底。
- **DB 禁改双层防线**：`audit.reject_audit_log_mutation()` 触发器函数对 `UPDATE`/`DELETE`（`BEFORE ... FOR EACH STATEMENT`）与 `TRUNCATE`（`BEFORE TRUNCATE FOR EACH STATEMENT`）一律以 SQLSTATE `42501` 拒绝；语句级触发器确保即便迁移 Owner 因 RLS 看不到行或执行无匹配行的 UPDATE/DELETE，也在语句入口被拒绝。迁移维护窗口仅允许表 Owner 显式 `DISABLE TRIGGER` 并留痕，测试夹具清理与篡改模拟亦仅通过该显式维护路径进行。
- **写入原语 `AuditWriter.AppendAsync`**：要求调用方已有显式事务且当前租户上下文与 `entry.TenantId` 一致；在事务内执行 `pg_advisory_xact_lock(hashtextextended('audit:'||tenant_id, 0))` 串行化同租户追加；按数据库最新记录与当前上下文未保存的本地挂起记录取最大 `sequence_no`，生成 `sequence_no + 1` 与 `previous_hash`（首条为 64 个 `0`），按 canonical v1 字段串（含规范化到微秒的 UTC `occurred_at`）计算 SHA-256 `entry_hash`，构造 `AuditLog` 追加到上下文但不自行 `SaveChanges`，与业务写入共享事务。
- **链完整性校验 `AuditIntegrityVerifier.VerifyAsync`**：在调用方事务内复用事务，无当前事务时自行开启只读事务确保本地 `SET LOCAL app.tenant_id` 已注入；按 `sequence_no` 顺序校验从 1 连续、逐条 `previous_hash` 衔接、根据存储字段重算 `entry_hash`，并支持传入 `expectedLatestHash` 校验尾部完整性；返回 `IsValid/RecordCount/FailedSequence/Expected/Actual`。
- **无上下文/无事务拒绝**：无上下文查询被全局过滤与 RLS 双重收敛为 0 行，`RequireTenantId` 抛 `TenantContextMissingException`；写入缺事务、无上下文或跨租户在 SQL 执行前拒绝，不产生部分写入。

## 4. 首次失败与修复留痕

| 阶段 | 结果 | 事实说明 |
| --- | --- | --- |
| Release 构建（`t05-s03-build.log` / `t05-s03-solution-build.log`） | **首次即通过** | 0 Warning(s) / 0 Error(s)；未产生构建失败日志 |
| S03 专项首跑（`t05-s03-first.log/.trx`） | **0/4 失败** | 全部失败于 `42501: permission denied for schema audit`：`EnableAppendOnlyForTenantTable` 调用了表级授权与 RLS SQL，但遗漏 schema USAGE 授权；在 `RlsPolicySql.EnableAppendOnlyForTenantTable` 前置 `GrantSchemaUsage(schema)` 修复，失败日志与 TRX 保留 |
| S03 专项第二轮（`t05-s03-second.log/.trx`） | **0/4 失败** | 发现 3 类问题：① 测试期望 PostgreSQL bool 文本为 `true/false`，实际 `concat_ws` 输出 `t/f`；② 审计校验查询在无显式事务时未触发拦截器 `SET LOCAL`，RLS 下误见 0 行，已将 `AuditIntegrityVerifier` 改为无当前事务时自启只读事务，并在测试读取处包显式事务；③ `UPDATE/DELETE` 触发器原为 `FOR EACH ROW`，迁移 Owner 不在策略适用角色时无可见行导致 0 行更新不触发触发器，改为 `FOR EACH STATEMENT` 保证语句级拒绝；失败日志与 TRX 保留 |
| S03 专项重跑（`t05-s03.log/.trx`） | **4/4 通过** | 4 条 S03 专项测试全部通过，保留三次运行记录 |
| 全量回归（`t05-s03-full-suite-regression.*`） | **34/34 通过** | 既有 30 条（含迁移 4 迁移链/回滚与 Audit 新增迁移断言）+ S03 新增 4 条；一次性真实 PostgreSQL 16 容器 |
| 架构回归（`t05-s03-architecture-regression.*`） | **48/48 通过** | 无新项目引用/依赖，依赖规则保持通过 |

## 5. 实测结果与验收判据对照

| 门禁/验收项 | 实测证据 | 结论 |
| --- | --- | --- |
| Migration 结构/RLS/权限/触发器 | `Migration_creates_append_only_audit_log_with_constraints_triggers_permissions_and_rls` 通过：17 列顺序一致、4 个 CHECK、FORCE RLS 1 张、合规 `tenant_isolation_policy` 1 条、禁改触发器 2 个、非 PK 索引 4 个；权限矩阵实测 `cvna_app`=`USAGE:SELECT:INSERT` 且无 `UPDATE/DELETE/TRUNCATE`，`cvna_worker` 无直接写改权限，`cvna_migrator` 保留 Owner UPDATE/DELETE 权限（表明由触发器而非仅权限兜底） | **Pass** |
| 哈希链写入与顺序连续性 | `Audit_writer_builds_per_tenant_hash_chain_and_verifier_accepts_untampered_chain` 通过：租户 A 3 条 `sequence_no=1,2,3`，首条 `previous_hash` 为 64 个 `0`，后条 `previous_hash` 严格等于前条 `entry_hash`；所有 `entry_hash` 匹配 `^[0-9a-f]{64}$`；租户 B 独立从 `sequence_no=1` 起链；`AuditIntegrityVerifier` 对 A/B 均返回 `IsValid=true` 且 `RecordCount` 与尾部哈希正确；超级用户在库内核对每条哈希链一致；无上下文查询 0 行并抛 `TenantContextMissingException`；跨租户/无事务写入均在 SQL 执行前拒绝，无新增行 | **Pass** |
| 篡改检测与序列缺口检测 | `Verifier_detects_tampered_metadata_and_deleted_middle_sequence_after_trigger_bypass` 通过：仅在显式维护路径禁用触发器后执行非法篡改模拟；租户 A 修改 `sequence_no=2` 的 `metadata`，校验器返回 `IsValid=false, FailedSequence=2` 且 `Expected != Actual`；租户 B 删除 `sequence_no=2` 后仅余 1、3 两条，校验器返回 `IsValid=false, RecordCount=2, FailedSequence=2`（检测到序列缺口） | **Pass** |
| `TC-SEC-010`：非法 UPDATE/DELETE/TRUNCATE 被拒绝 | `Append_only_permissions_and_triggers_reject_update_delete_truncate_for_all_roles` 通过：对 `cvna_app`、`cvna_worker`、`cvna_migrator`、`postgres` 四类角色各执行 UPDATE/DELETE/TRUNCATE 共 12 次操作，全部以 SQLSTATE `42501` 拒绝；`cvna_app`/`cvna_worker` 由权限撤销拒绝，`cvna_migrator`（Owner 有权限）与 `postgres` 超级用户均由语句级触发器拒绝且错误信息含“只追加表”；12 次尝试后表内仍为 1 条原记录且 `action` 未变，校验器仍返回 `IsValid=true` | **Pass** |
| 迁移回归与回滚 | `MigrationRegressionTests`（全量 34 条内）通过：4 个迁移 ID 包含 `20261229142445_AddAuditLogAppendOnly`；重复迁移一致；回滚到 `20261229134016_AddEventsOutboxInbox` 后 audit 表/策略/触发器/schema 全部移除，空上下文启动仍 fail-closed；回滚到基线再重放与重复执行快照一致 | **Pass** |
| 生产代码规模门禁 | 本子任务生产 282/300 行（4 个新文件 270 行 + `RlsPolicySql.cs` +9 + `CloudVnaDbContext.cs` +3），新增/修改生产文件 6 个（≤12）；迁移/测试/日志不计 | **Pass** |
| 范围边界 | 未实现具体业务审计埋点、并发写入/进程崩溃故障注入（`CVNA-M0-T05-S04`）与 X0/V1 审计查询；未改既有 S01/S02 表结构与行为；`X0` 保持未启动 | **Pass** |
| 证据可核验性 | 记录全部生产/测试/迁移/日志/TRX 的 SHA-256、三次专项运行与两次失败留痕、复现命令、TRX 计数与实测指标 | **Pass** |

## 6. 复现命令

```bash
# 1) Release 构建（均为 0 Warning / 0 Error）
dotnet build CloudVNA.sln -c Release --no-restore -v minimal \
  | tee docs/verification/artifacts/m0/test-results/t05-s03-solution-build.log
dotnet build tests/integration/CloudVNA.RlsPrimitiveTests/CloudVNA.RlsPrimitiveTests.csproj \
  -c Release --no-restore -v minimal \
  | tee docs/verification/artifacts/m0/test-results/t05-s03-build.log

# 2) S03 专项测试（4 条，一次性 PostgreSQL 16 容器）
scripts/postgres/run-rls-primitive-tests.sh --no-build \
  --filter "FullyQualifiedName~AuditAppendOnlyTests" \
  --logger "trx;LogFileName=t05-s03.trx" \
  --logger "console;verbosity=normal" \
  --results-directory "$PWD/docs/verification/artifacts/m0/test-results"

# 3) 全量集成回归（34 条 = 既有 30 条 + S03 新增 4 条）
scripts/postgres/run-rls-primitive-tests.sh --no-build \
  --logger "trx;LogFileName=t05-s03-full-suite-regression.trx" \
  --logger "console;verbosity=normal" \
  --results-directory "$PWD/docs/verification/artifacts/m0/test-results"

# 4) 架构回归（48 条）
dotnet test tests/architecture/CloudVNA.ArchitectureTests/CloudVNA.ArchitectureTests.csproj \
  -c Release --no-restore --no-build \
  --logger "trx;LogFileName=t05-s03-architecture-regression.trx" \
  --logger "console;verbosity=normal" \
  --results-directory "$PWD/docs/verification/artifacts/m0/test-results"

# 5) 复算哈希与测试计数
sha256sum src/infrastructure/CloudVNA.Infrastructure/Persistence/Audit/*.cs \
  src/infrastructure/CloudVNA.Infrastructure/Persistence/Rls/RlsPolicySql.cs \
  src/infrastructure/CloudVNA.Infrastructure/Persistence/CloudVnaDbContext.cs \
  src/infrastructure/CloudVNA.Infrastructure/Migrations/20261229142445_AddAuditLogAppendOnly*.cs \
  tests/integration/CloudVNA.RlsPrimitiveTests/AuditAppendOnlyTests.cs \
  docs/verification/artifacts/m0/test-results/t05-s03*.{log,trx}
grep -o 'total="[0-9]*" executed="[0-9]*" passed="[0-9]*" failed="[0-9]*"' \
  docs/verification/artifacts/m0/test-results/t05-s03*.trx
```

## 7. 范围边界声明

- 本证据仅覆盖 `CVNA-M0-T05-S03`：`audit.audit_log` 只追加表、DB 禁改触发器/权限、RLS、哈希链写入与校验原语及 `TC-SEC-010` 原语断言。
- 采用标准 `audit.audit_log` 表名；`TC-SEC-010` 原语断言在本表上执行，覆盖 `UPDATE`/`DELETE`/`TRUNCATE` 拒绝与哈希链/序列连续性校验。
- 本子任务未实现具体业务审计埋点、并发/崩溃故障注入测试与 `TC-MT-017` 组合测试（`CVNA-M0-T05-S04`）；未修改 S01/S02 已提交表结构、迁移或分发消费行为。
- `CVNA-M0-T05` 仅 `S01`–`S03` 完成（3/4），父任务按 AND roll-up 仍为 `进行中`/`0%`；`X0` 保持 `未启动`，不预填门禁结论。

## 8. 个人开发者评审结论

| 项目 | 结果 |
| --- | --- |
| `CVNA-M0-T05-S03` 子任务评审 | `Pass`（个人开发者自评，`Hansen`） |
| 评审日期 | `2026-12-30` |
| 复核方式 | 表/约束/RLS/权限/触发器评审、事务与哈希链代码评审、Release 全解决方案构建（0 Warning/0 Error）、S03 专项 4/4、真实 PostgreSQL 16 全量回归 34/34、架构 48/48、TRX 指标与产物 SHA-256 核验 |
| 备注 | 首跑与第二轮失败日志及 TRX 均保留；修复仅涉及生产 schema USAGE 授权与语句级触发器/校验事务边界、以及测试期望，最终全部通过；生产代码 282/300 行；父任务 T05 仍进行中 3/4，`X0` 未启动。 |

**签署（个人开发者模式）**：`Hansen` ｜ 结论：`Pass`（`CVNA-M0-T05-S03` 范围） ｜ UTC 日期：`2026-12-30` ｜ 自评声明：个人开发者自评，无独立复核人；不含虚构复核人或代签。

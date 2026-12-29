# CVNA-M0-T03-S04 证据：迁移回归（重复迁移/回滚/空上下文启动）与 X0 证据链接汇总

## 1. 元数据

| 字段 | 值 |
| --- | --- |
| 需求编号 | `CVNA-M0-T03-S04` |
| 所属主任务 | `CVNA-M0-T03`（RLS 与 `CloudVnaDbContext`/迁移链） |
| 架构基线 | `CVNA-ARCH-1.2.1` |
| 取证日期（UTC） | `2026-12-29T12:56:56Z` |
| 取证基态 | `2998d0a8a94fb84e4885086edca2a1a9f47ad448`（`CVNA-M0-T03-S03` 提交）+ 本子任务工作树变更 |
| 验收判据 | 迁移回归全绿（重复迁移、回滚、空上下文启动）；证据真实可访问并填入台账；汇总 `X0` 证据链接 |
| 直接前置 | `CVNA-M0-T03-S03`（`TC-MT-001`–`TC-MT-006` 原语测试，已完成） |
| 生产代码变更 | 0 行（仅新增迁移回归测试与证据；复用既有迁移链、`CloudVnaDbContext`、`RlsReadinessCheck`、`TenantRlsCommandInterceptor` 与一次性 PostgreSQL 16 脚本） |
| 个人开发者签署 | `Hansen`（个人开发者自评，无独立复核人；本证据不冒签任何其他角色） |

## 2. 产物清单与 SHA-256

| 产物 | SHA-256 |
| --- | --- |
| `tests/integration/CloudVNA.RlsPrimitiveTests/MigrationRegressionTests.cs` | `f00862fbafe4090eb23d0f593b3360bbb17551f843c440164379b9fc654565b6` |
| `docs/verification/artifacts/m0/test-results/t03-s04-migration-regression-first-run.trx` | `62ddce3616b1a407a3775f591cb6a2a7689cbbbd34ded20241ef78ae9e282459` |
| `docs/verification/artifacts/m0/test-results/t03-s04-migration-regression-first-run.log` | `0cc898a94c01d2aaf7bc392e4f6e88fde744d1ce686b3600f5bb6269e0851f60` |
| `docs/verification/artifacts/m0/test-results/t03-s04-rls-full-suite-regression.trx` | `58041440d1e8ea55fff2088fb8a5d933c082be43c71cb6ac113a24add7a98e96` |
| `docs/verification/artifacts/m0/test-results/t03-s04-rls-full-suite-regression.log` | `0300fa5fa13070cdcd0adc9dcbcf37c2f343a621b6295d1899560a6fe54a9211` |
| `docs/verification/artifacts/m0/test-results/t03-s04-architecture-regression.trx` | `cd173e5edbab8c7e6ccb2148f0cc14a79bfcf8f45b6cddd57354b24cae7f00c5` |
| `docs/verification/artifacts/m0/test-results/t03-s04-architecture-regression.log` | `ee6adb4f19e5f1d0ce3249e06dc430af883af2ece1a90a0032416dc87e4b6cc3` |

## 3. 回归设计与实现说明

本子任务在既有集成测试项目 `CloudVNA.RlsPrimitiveTests` 中新增 `MigrationRegressionTests`（2 条 `[Fact]`，`Trait Requirement=CVNA-M0-T03-S04`），不改生产代码。测试仍由 `scripts/postgres/run-rls-primitive-tests.sh` 启动一次性 `postgres:16` 容器、引导 `cvna_app`/`cvna_worker`/`cvna_migrator` 角色并创建测试库；每条测试在独立临时库 `cloudvna_migration_s04`（Owner `cvna_migrator`）执行，`finally` 中 `ClearAllPools()` 后 `DROP DATABASE ... WITH (FORCE)`，脚本 `trap` 删除临时容器。

- **重复迁移与回滚回归（`Repeated_migrations_and_rollback_cycles_are_reversible_and_idempotent`）**：
  1. 全新临时库执行 `Database.MigrateAsync()`，应用 `InitialTenancyBaseline` 与 `AddTenantRlsPolicies` 两条迁移；
  2. 再次执行 `MigrateAsync()`（重复迁移），核对迁移历史仍为 2 条、3 张 `tenancy` 表、2 张 `ENABLE+FORCE RLS` 租户表、2 条 `tenant_isolation_policy`、Policy 角色覆盖 `cvna_app, cvna_worker` 且 `PERMISSIVE FOR ALL`、`USING` 与 `WITH CHECK` 均引用 `app.tenant_id`、`cvna_app` 对 `tenancy` schema 的 `USAGE` 权限、以及 `pg_policies` 聚合定义文本与首次迁移快照完全一致；
  3. 回滚到 `20261229120728_InitialTenancyBaseline`（局部回滚）：迁移历史 1 条、3 张表保留、RLS/FORCE 生效表 0、Policy 0、schema `USAGE` 撤销；重新前滚后快照与初始完全一致；
  4. 回滚到 `0`（全量回滚）：迁移历史 0、租户表 0、RLS/FORCE 0、Policy 0、schema `USAGE` 撤销；重新前滚后快照与初始完全一致；
  5. 再重复执行一次 `MigrateAsync()`，快照仍与初始一致（整轮 down/up 后重复迁移仍幂等）。
- **空上下文启动回归（`Empty_context_startup_passes_readiness_and_remains_fail_closed`）**：
  1. 迁移完成且尚未写入业务数据时，以 `cvna_app` 连接执行 `RlsReadinessCheck.EvaluateAsync`，启动自检健康（`failures=0`）、`current_setting('app.tenant_id', true)` 为空、两张租户表可见行 `0/0`；
  2. 以临时库超级用户写入 Tenant A/B 合成数据（2 行 membership、2 行 role_assignment）后，新借用 `cvna_app` 连接（模拟进程空上下文启动）再次执行自检仍健康，GUC 仍为空；
  3. 无上下文 `INSERT` membership 与 role_assignment 均被 RLS 拒绝，SQLSTATE 均为 `42501`；
  4. 以 `cvna_app` 创建 `CloudVnaDbContext`（附加 `TenantRlsCommandInterceptor`、未执行 `SetLocalAsync`）模拟空上下文启动的应用上下文，EF 查询 `Memberships`/`RoleAssignments` 均返回 `0` 行；超级用户复核写入 0、两表仍为 `2/2` 行；
  5. 再次新建 `cvna_app` 连接验证“新启动连接”自检仍健康且 GUC 为空。

## 4. 实测结果与验收判据对照

测试环境：本机 Docker `postgres:16`（`PostgreSQL 16.16 (Debian 16.16-1.pgdg13+1)`，镜像 digest `sha256:8c56a5f8982cf54400049fdfa1887ac6c3894f9a3c2e1c96646a69a7b9751084`），一次性临时容器（本地 trust 认证仅用于测试，退出自动删除）；临时数据库已删除；未触碰共享/生产数据库或既有 staging 容器。

| 验收判据 | 实测证据 | 结论 |
| --- | --- | --- |
| 重复迁移幂等 | 首跑过滤运行 `2/2 Passed`（1 s）；TRX 输出 metrics：`S04 migration regression metrics: migrations=2 tenantTables=3 rlsForcedTables=2 policies=2 compliantPolicies=2 schemaUsage=true repeatedUpIdentical=true ... reUpIdentical=true repeatedAfterCycleIdentical=true`；重复前滚/局部回滚再前滚/全量回滚再前滚后，迁移 ID、表、RLS/FORCE、Policy 角色与谓词定义文本、schema 权限快照完全一致 | **Pass** |
| 回滚可执行且可恢复 | 同上 metrics：`partialDownMigrations=1 partialDownPolicies=0 partialDownRlsForced=0 zeroDownMigrations=0 zeroDownTenantTables=0`，且两轮回滚后的重新前滚快照与初始一致 | **Pass** |
| 空上下文启动自检通过且 fail-closed | TRX 输出 metrics：`S04 empty-context startup metrics: readinessHealthy=true failures=0 preSeedRows=0/0 seededRows=2/2 postSeedNoContextRows=0/0 deniedInserts=2 sqlStates=42501/42501 writes=0 efNoContextRows=0/0 freshStartupReadinessHealthy=true currentSetting=empty` | **Pass** |
| 迁移回归全绿（全量回归） | `scripts/postgres/run-rls-primitive-tests.sh --no-build` 全量运行 `12/12 Passed`（2 s），即 `TC-MT-001`–`TC-MT-006` 10 条 + 迁移回归 2 条全部通过（TRX/log 已归档） | **Pass** |
| 构建与模型一致性门禁 | `dotnet restore CloudVNA.sln --locked-mode` 成功（`All projects are up-to-date`）；`dotnet build CloudVNA.sln -c Release --no-restore`：`0 Warning(s) / 0 Error(s)`；`dotnet ef migrations has-pending-model-changes ... --configuration Release --no-build`：`No changes have been made to the model since the last migration.` | **Pass** |
| 架构回归 | `CloudVNA.ArchitectureTests`：`48/48 Passed`（62 ms，TRX/log 已归档） | **Pass** |
| 证据真实可访问并填入台账 | 本文件 §2 已列产物 SHA-256；§5 汇总 `X0` 相关证据相对链接；`09`/`04`/`05`/README/PRD 同步填入本证据链接与计数，所有链接在仓库内实际存在（收尾时机械核对） | **Pass** |

首跑记录：本子任务迁移回归首次运行即 `2/2 Passed`，未出现失败或需保留的 `rerun-failed` 记录；`t03-s04-migration-regression-first-run.*` 与全量/架构回归记录均原样归档，未覆盖历史 `t03-s03-*` 首跑/失败重跑记录。

## 5. `X0` 证据链接汇总（`CVNA-M0-T03` 及当前已完成 `X0 ④` 相关证据）

> 本节仅汇总可访问的真实证据链接，供后续 `X0` 全量核对与 Evidence Manifest 编制引用；**不改变 `X0` 状态（仍为 `未启动`）**，不代替 `docs/verification/m0-evidence-manifest.json`、`SHA256SUMS` 与 `m0-gate-review.md` 的正式准出评审。

### 5.1 `CVNA-M0-T03`（RLS 与 `CloudVnaDbContext`/迁移链）四子任务证据

| 子任务 | 范围与关键结果 | 证据链接 |
|---|---|---|
| `CVNA-M0-T03-S01` | 单一 `CloudVnaDbContext` 入口、租户实体与 `(tenant_id, id)` 复合键、首个基线迁移生成、48/48 架构测试 | [t03-s01-dbcontext-tenant-baseline.md](t03-s01-dbcontext-tenant-baseline.md) |
| `CVNA-M0-T03-S02` | PG 迁移链、RLS `ENABLE+FORCE` 与 Policy 落库、`TenantRlsSession` 事务级 `SET LOCAL`、`cvna_app` 缺失上下文 fail-closed 探针 | [t03-s02-rls-migration-context.md](t03-s02-rls-migration-context.md) |
| `CVNA-M0-T03-S03` | `TC-MT-001`–`TC-MT-006` 10/10 原语测试、角色/Policy 漂移自检、4 连接池 1000 事务跨租户 0 泄漏、会话级设置拦截与源码扫描、RLS 跨租户读写拒绝 | [t03-s03-rls-primitive-tests.md](t03-s03-rls-primitive-tests.md) |
| `CVNA-M0-T03-S04` | 重复迁移幂等、局部/全量回滚与恢复、空上下文启动自检健康且 fail-closed；全量 12/12 回归通过 | 本文 |

### 5.2 已完成的 `X0 ④` 关联证据（T01/T02 + T03 本批）

| 证据主题 | 已覆盖结果 | 证据链接 |
|---|---|---|
| 工具链与包版本锁定 | .NET 10 / PG16 镜像 / DCMTK 等清点；`Directory.Packages.props` 精确版本与 `packages.lock.json` 锁定 | [toolchain-inventory.md](toolchain-inventory.md)、[t01-s02-solution-package-lock.md](t01-s02-solution-package-lock.md) |
| 干净克隆还原与构建 | `--locked-mode` 还原与 Release 构建 0 Warning/0 Error（M0-T01-S03 基线） | [t01-s03-cleanroom-restore-build.md](t01-s03-cleanroom-restore-build.md) |
| 5 Host 骨架 | 5 个 Host 项目骨架与命名/目标框架核对 | [t02-s01-host-skeleton.md](t02-s01-host-skeleton.md) |
| 14 模块 × 4 层骨架 | 56 个模块层项目进入 Solution，引用方向符合分层铁律 | [t02-s02-module-skeleton.md](t02-s02-module-skeleton.md) |
| 架构依赖测试 | 架构规则测试（当前回归 48/48 Passed）与负向自证 | [t02-s03-architecture-tests.md](t02-s03-architecture-tests.md) |
| 依赖图与无环校验 | 61 节点/111 边、拓扑排序 61/61、跨模块越界边 0；原始图文件 [dependency-graph.json](dependency-graph.json)、[dependency-graph.mmd](dependency-graph.mmd) | [t02-s04-dependency-graph-x0-evidence.md](t02-s04-dependency-graph-x0-evidence.md) |
| RLS 机制原语验证（`X0 ④` 核对项子集） | 角色属性/Policy 完备性自检、RLS 独立防线跨租户 0 泄漏、连接池上下文清理、会话级设置拦截、迁移链重复/回滚与空上下文启动 | [t03-s02-rls-migration-context.md](t03-s02-rls-migration-context.md)、[t03-s03-rls-primitive-tests.md](t03-s03-rls-primitive-tests.md)、本文 §4 |

### 5.3 仍未完成、不得由本汇总提前声明的 `X0` 项

- `CVNA-M0-T04`（分型 `ITenantContext`、EF 全局过滤器与 `SaveChanges` 写拦截器及双防线复核）、`CVNA-M0-T05`（`events` Outbox/Inbox 与 Audit 只追加原语，含 `events` 表 RLS 约束确认）、`CVNA-M0-T06`（CI 质量/安全/SBOM/契约门禁与 `TC-SEC-016` 自证）、`CVNA-M0-T07`–`T09`（`SP0-A`–`SP0-D`）、`CVNA-M0-T10`（Compose、`SP0` 汇总、ADR-011~021 签署、`m0-conformance-baseline.md`、`m0-sp0-spike-report.md`、Evidence Manifest 与 `SHA256SUMS`）仍未完成；
- 因此 `X0` 仍为 `未启动`，本证据不构成 `X0` 准出结论；完整 `X0` 证据索引与签署待 `M0` 全部主任务完成后按 [03 §4.1 ④](../../../dev/03_里程碑产物验证与输出文档规范.md) 与 [m0-gate-review.md](../../m0-gate-review.md) 流程生成。

## 6. 复现命令

```bash
# 1) 锁定还原、Release 构建与迁移模型一致性
dotnet restore CloudVNA.sln --locked-mode
dotnet build CloudVNA.sln -c Release --no-restore
dotnet ef migrations has-pending-model-changes \
  --project src/infrastructure/CloudVNA.Infrastructure/CloudVNA.Infrastructure.csproj \
  --startup-project src/infrastructure/CloudVNA.Infrastructure/CloudVNA.Infrastructure.csproj \
  --configuration Release --no-build

# 2) 迁移回归（2 条测试；脚本自动起停一次性 postgres:16 并清理）
scripts/postgres/run-rls-primitive-tests.sh --no-build \
  --filter "FullyQualifiedName~MigrationRegressionTests" \
  --logger "trx;LogFileName=t03-s04-migration-regression-first-run.trx" \
  --results-directory "$PWD/docs/verification/artifacts/m0/test-results"

# 3) 全量原语+迁移回归（TC-MT-001–006 10 条 + 迁移回归 2 条 = 12 条）
scripts/postgres/run-rls-primitive-tests.sh --no-build \
  --logger "trx;LogFileName=t03-s04-rls-full-suite-regression.trx" \
  --results-directory "$PWD/docs/verification/artifacts/m0/test-results"

# 4) 架构回归
dotnet test tests/architecture/CloudVNA.ArchitectureTests/CloudVNA.ArchitectureTests.csproj \
  -c Release --no-build \
  --logger "trx;LogFileName=t03-s04-architecture-regression.trx" \
  --results-directory "$PWD/docs/verification/artifacts/m0/test-results"

# 5) 复算产物哈希（示例）
sha256sum tests/integration/CloudVNA.RlsPrimitiveTests/MigrationRegressionTests.cs \
  docs/verification/artifacts/m0/test-results/t03-s04-migration-regression-first-run.trx
```

## 7. 范围边界声明

- 本证据仅覆盖 `CVNA-M0-T03-S04`：迁移重复前滚、局部/全量回滚与恢复、迁移后空上下文启动自检与 fail-closed 数据访问回归，以及当前已完成 `X0 ④`/`T03` 证据链接汇总。
- **未**声明或完成：`CVNA-M0-T04`–`T10` 任何子任务；EF 全局查询过滤器与写拦截器完整双防线（`M0-T04-S02`/`S03`）；`X0` 正式准出评审、`m0-evidence-manifest.json`/`SHA256SUMS` 最终证据包（`M0-T10-S04`/门禁评审）；`SP0` 结论。`X0` 当前状态保持 `未启动`。
- “空上下文启动”在本任务中限定为：迁移完成后以 `cvna_app`（无租户上下文）执行 `RlsReadinessCheck` 启动自检及 `CloudVnaDbContext`/原生 SQL 数据访问 fail-closed 回归；完整 Host 进程接入 DB 健康检查与 `ITenantContext` 启动管线属 `M0-T04` 后续范围。
- 所有验证使用合成 GUID/数据与一次性本地容器，未修改共享/生产数据；历史首跑/失败重跑记录未被覆盖或删除。

## 8. 个人开发者评审结论

| 项目 | 结果 |
|---|---|
| `CVNA-M0-T03-S04` 子任务评审 | `Pass`（个人开发者自评，`Hansen`） |
| 评审日期 | `2026-12-29` |
| 复核方式 | `--locked-mode` 还原与全解决方案 Release 构建（0 Warning/0 Error）、EF 模型无漂移检查、真实 PostgreSQL 16.16 一次性容器上 2/2 迁移回归 TRX/log 与 SHA-256 核验、全量 12/12 回归、48/48 架构回归、证据链接可访问性核对 |
| 备注 | 迁移回归首次运行即全绿，无未解决失败；`CVNA-M0-T03` 四个子任务（`S01`–`S04`）全部 `Done`，父任务按 `09 §2.2` AND roll-up 达成 `Done`/`100%`；`X0` 仍为 `未启动`，不随子任务 `Done` 提前改动门禁结论。 |

**签署（个人开发者模式）**：`Hansen` ｜ 结论：`Pass`（`CVNA-M0-T03-S04` 范围） ｜ UTC 日期：`2026-12-29` ｜ 自评声明：个人开发者自评，无独立复核人；不含虚构复核人或代签。

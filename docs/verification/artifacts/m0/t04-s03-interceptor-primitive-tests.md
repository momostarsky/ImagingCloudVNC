# CVNA-M0-T04-S03 证据：TC-MT-003–005 原语级拦截器测试与上下文隔离验证

## 1. 元数据

| 字段 | 值 |
| --- | --- |
| 需求编号 | `CVNA-M0-T04-S03` |
| 所属主任务 | `CVNA-M0-T04`（分型上下文与拦截器） |
| 架构基线 | `CVNA-ARCH-1.2.1` |
| 取证日期（UTC） | `2026-12-29T13:33:38Z` |
| 取证基态 | `fec0478ecbde02a9dfa704c2e93a66cde30ee78e`（`CVNA-M0-T04-S02` 提交）+ 本子任务工作树变更 |
| 验收判据 | 拦截器测试通过；证据链接可核验 |
| 直接前置 | `CVNA-M0-T04-S02`（上下文解析与 DbContext 租户拦截器，已完成） |
| 生产代码变更 | **0 行**（本子任务仅新增原语级自动化测试与验证证据；测试代码不计入 300 行上限） |
| 个人开发者签署 | `Hansen`（个人开发者自评，无独立复核人；不冒签其他角色） |

## 2. 产物清单与 SHA-256

| 产物 | SHA-256 |
| --- | --- |
| `tests/integration/CloudVNA.RlsPrimitiveTests/TenantContextPrimitiveTcTests.cs` | `e73b165bf4220e6135917bbe536e98e64aa1f6f9dcf6ffe4d405772393b33389` |
| `docs/verification/artifacts/m0/test-results/t04-s03-restore.log` | `40d104602671164ab3958225da3e1c8cabd55f0251d6df6bc911d9d5a24f44ce` |
| `docs/verification/artifacts/m0/test-results/t04-s03-build-first-failed.log` | `55dc5d7024d940016050cc4765c5786ca6a3ce6bd0218afc121895dac5a3dcf6` |
| `docs/verification/artifacts/m0/test-results/t04-s03-build.log` | `3fb97587734aa65e82cc893bba1ea1b9f658d4efc9a9705c89405ec63c4ddd0b` |
| `docs/verification/artifacts/m0/test-results/t04-s03-primitive-first-run.trx` | `5a46210658d00e5090c1298390f59bbcbbe1e45026c586677aa445c127b066ad` |
| `docs/verification/artifacts/m0/test-results/t04-s03-primitive-first-run.log` | `681af5d166f4bae9ead7e5eff5b19a7dc44b461c91ba16837bda3d646ff95406` |
| `docs/verification/artifacts/m0/test-results/t04-s03-full-suite-regression.trx` | `761b5c04ea0857e27c52836b556ca0484643c8030e34b530e8ad93d32002c0b1` |
| `docs/verification/artifacts/m0/test-results/t04-s03-full-suite-regression.log` | `60500b047a80b1de1640657d3f25846652e57f4077abac2243b6ef4158f06d94` |
| `docs/verification/artifacts/m0/test-results/t04-s03-architecture-regression.trx` | `41bd877bd547131af260f9334e3f8ae5fa1a400afcdb96101a2fdff3e5d3b7a0` |
| `docs/verification/artifacts/m0/test-results/t04-s03-architecture-regression.log` | `131c6e049a1fe28c82f8970d4164d4f1f70c131e2dff4b8b95420d1c335c1645` |

## 3. 原语级拦截器测试设计

新增 `TenantContextPrimitiveTcTests`，与既有原语测试同属 `rls-primitive` 非并行集合与 `RlsDatabaseFixture`，在真实 PostgreSQL 16 上使用非 Owner/`NOBYPASSRLS` 的 `cvna_app`，DbContext 统一通过 `TenantContextAccessor` + `AddTenantContextEnforcement()` 装配（同时注册 `TenantRlsCommandInterceptor` 与 `TenantContextRlsInterceptor`）。

| 用例 | 测试方法 | 关键步骤与断言 | 对应验收 |
| --- | --- | --- | --- |
| `TC-MT-003` 无上下文 Fail-Closed（拦截器路径） | `TC_MT_003_No_context_interceptor_fails_closed_for_queries_transactions_and_writes` | 无上下文时：EF `Memberships/ RoleAssignments` 查询均返回 `0`；绕过 EF 过滤的原生 SQL 计数均为 `0`；EF `SaveChangesAsync` 新增 `Membership` 抛 `TenantContextMissingException` 且超级用户核验未写入；带合法字段值的原生 `INSERT` 被 RLS 拒绝（SQLSTATE `42501`、`row-level security`）；`BeginTransactionAsync` 抛 `TenantContextMissingException`；初始 2 行 membership / 2 行 role_assignment 未被改写 | 上下文缺失拒绝执行、0 行无上下文数据写入成功 |
| `TC-MT-004` 连接池跨租户 1000 次切换（拦截器路径） | `TC_MT_004_Interceptor_pool_1000_switches_leave_zero_cross_tenant_residue` | `Pooling=true;MinPoolSize=0;MaxPoolSize=4;NoResetOnClose=true`；32 合成租户、16 并发任务、1000 个事务循环；每循环以 `accessor.Push` 建立租户上下文并开启显式事务（拦截器在真实事务上设置 `SET LOCAL app.tenant_id`），断言 GUC 等于当前租户、EF 查询与 `IgnoreQueryFilters` 及原生 SQL 跨租户行均为 `0`、在事务内 EF `SaveChanges` 写入 1 行并提交；上下文退出后在同一物理连接校验 `current_setting` 为空、原生计数与 EF `IgnoreQueryFilters` 查询均为 `0` | 连接池切换 1000 次零跨租户残留、事务后无 GUC 残留 |
| `TC-MT-005` 会话级 SET 误用拦截与连接复用零泄漏（拦截器路径） | `TC_MT_005_Interceptor_blocks_session_setting_and_pool_reuse_has_zero_leak` | `Pooling=true;MaxPoolSize=1;NoResetOnClose=true`；在已推入 Tenant A 上下文下尝试 `SET app.tenant_id`、`SET SESSION app.tenant_id`、`set_config('app.tenant_id', ..., false)`，均抛固定 `TenantRlsCommandInterceptor.ViolationMessage`；事务级 `SET LOCAL` 与拦截器事务上下文均允许且 GUC 为 A；退出上下文后同一物理连接 GUC 为空、原生无上下文计数 `0`、EF 无上下文查询 `0`；再次借用校验 `pg_backend_pid` 相同并切入 Tenant B 事务，只见 Tenant B 行且看不到 Tenant A 的 membership | 会话级设置被拒绝、下一借用连接零泄漏 |

> 既有 `RlsPrimitiveTcTests.TC_MT_005_Source_scan_rejects_non_local_session_setting` 继续对 `src/**/*.cs` 扫描非 LOCAL 设置（0 条命中，正/负样本自测通过），与新增拦截器路径测试共同覆盖 `TC-MT-005`。

## 4. 首跑失败留痕与修复

| 阶段 | 结果 | 事实说明 |
| --- | --- | --- |
| 首次构建（`t04-s03-build-first-failed.log`） | **失败（5 个编译错误）** | 新测试文件初版存在两类测试代码问题：`IDbContextTransaction.GetDbTransaction()` 缺少 `Microsoft.EntityFrameworkCore.Storage` 扩展命名空间；EF Core 分析器 `EF1002` 对 4 处使用插值字符串调用 `ExecuteSqlRawAsync`/`SqlQueryRaw` 报错（`TreatWarningsAsErrors`）。失败构建日志原样归档，未覆盖 |
| 修复 | 仅修改测试代码 | 补充 `using Microsoft.EntityFrameworkCore.Storage;`；将会话级/事务级测试 SQL 改为字符串拼接（不引入参数化语义变化），保留 `SET/SET SESSION/SET LOCAL/set_config` 原样文本以防测试目标被改写 |
| 重新构建（`t04-s03-build.log`） | **成功，0 Warning(s) / 0 Error(s)** | `dotnet build CloudVNA.sln -c Release --no-restore -v minimal` |
| 测试首跑（`t04-s03-primitive-first-run.*`） | **3/3 通过** | `TC-MT-003`、`TC-MT-004`、`TC-MT-005` 拦截器路径全部通过；无测试失败需修复，首跑记录原样保留 |
| 全量回归（`t04-s03-full-suite-regression.*`） | **23/23 通过** | 既有 20 条（12 条 T03 原语/迁移回归 + 7 条 S02 合同单元测试 + 1 条 S02 真实 PG 集成测试）+ S03 新增 3 条拦截器原语测试，无回归 |

## 5. 实测结果与验收判据对照

测试环境：本机 Docker `postgres:16` 一次性容器（脚本 `scripts/postgres/run-rls-primitive-tests.sh` 自动启动并通过 trap 删除），`dotnet 10.0.405`，Release 配置。

| 门禁/验收项 | 实测证据 | 结论 |
| --- | --- | --- |
| `TC-MT-003` 拦截器路径无上下文 Fail-Closed | `t04-s03-primitive-first-run.trx` 中该用例通过；无上下文 EF/原生查询 0 行、`SaveChanges`/`BeginTransaction` 拒绝、原生插入 SQLSTATE `42501`、超级用户核验 0 写入 | **Pass** |
| `TC-MT-004` 拦截器路径连接池 1000 次切换 | 首跑与全量回归 TRX 均记录指标：`TC-MT-004 interceptor metrics: loops=1000, distinctBackendPids=4, crossTenantRows=0, settingLeaks=0, postCommitVisibleRows=0, failures=0`；超级用户核验 membership `32+1000=1032` 行、role_assignment `32` 行、distinct tenant_id `32` | **Pass** |
| `TC-MT-005` 拦截器路径会话级设置拦截与零泄漏 | 3 种会话级设置全部被拦截并返回固定违规消息；池大小 1 复用同一 `pg_backend_pid`，无上下文 GUC 空/查询 0 行，Tenant B 事务只见 B；既有源码扫描 0 命中 | **Pass** |
| S03 原语测试（3 条） | `t04-s03-primitive-first-run.trx`：`total="3" executed="3" passed="3" failed="0"` | **Pass** |
| 全量回归（23 条） | `t04-s03-full-suite-regression.trx`：`total="23" executed="23" passed="23" failed="0"` | **Pass** |
| 架构回归（48 条） | `t04-s03-architecture-regression.trx`：`total="48" executed="48" passed="48" failed="0"` | **Pass** |
| 锁定还原 / Release 构建 | `dotnet restore CloudVNA.sln --locked-mode` 成功；`dotnet build CloudVNA.sln -c Release --no-restore -v minimal`：`0 Warning(s) / 0 Error(s)` | **Pass** |
| 生产代码规模门禁 | 本子任务生产代码变更 0 行（≤300）；新增测试文件 379 行，不计入生产代码上限 | **Pass** |
| 证据可核验性 | 所有产物 SHA-256、TRX 计数/指标与复现命令见 §2、§5、§6；首跑构建失败日志与测试首跑/全量回归记录均保留 | **Pass** |

## 6. 复现命令

```bash
# 1) 锁定还原与 Release 构建
dotnet restore CloudVNA.sln --locked-mode \
  | tee docs/verification/artifacts/m0/test-results/t04-s03-restore.log
dotnet build CloudVNA.sln -c Release --no-restore -v minimal \
  | tee docs/verification/artifacts/m0/test-results/t04-s03-build.log

# 2) 仅运行 S03 TC-MT-003–005 拦截器原语测试（3 条，一次性 PostgreSQL 16 容器）
scripts/postgres/run-rls-primitive-tests.sh --no-build \
  --filter "FullyQualifiedName~TenantContextPrimitiveTcTests" \
  --logger "trx;LogFileName=t04-s03-primitive-first-run.trx" \
  --results-directory "$PWD/docs/verification/artifacts/m0/test-results"

# 3) 全量集成回归（23 条，一次性 PostgreSQL 16 容器）
scripts/postgres/run-rls-primitive-tests.sh --no-build \
  --logger "trx;LogFileName=t04-s03-full-suite-regression.trx" \
  --results-directory "$PWD/docs/verification/artifacts/m0/test-results"

# 4) 架构回归（48 条）
dotnet test tests/architecture/CloudVNA.ArchitectureTests/CloudVNA.ArchitectureTests.csproj \
  -c Release --no-build \
  --logger "trx;LogFileName=t04-s03-architecture-regression.trx" \
  --results-directory "$PWD/docs/verification/artifacts/m0/test-results"

# 5) 复算产物哈希与指标
sha256sum tests/integration/CloudVNA.RlsPrimitiveTests/TenantContextPrimitiveTcTests.cs \
  docs/verification/artifacts/m0/test-results/t04-s03-*.{log,trx}
grep -o 'TC-MT-004 interceptor metrics[^<]*' \
  docs/verification/artifacts/m0/test-results/t04-s03-full-suite-regression.trx
```

## 7. 范围边界声明

- 本证据仅覆盖 `CVNA-M0-T04-S03`：`TC-MT-003`–`TC-MT-005` 在真实 PostgreSQL 16 与 `TenantContextAccessor` + `AddTenantContextEnforcement` 拦截器路径下的原语级验证，以及构建失败/首跑/全量回归/架构回归证据归档。
- 本子任务未修改生产代码、未新增项目引用、NuGet 依赖、数据库迁移或业务功能；架构依赖图仍为 61 节点/111 边。
- `CVNA-M0-T04` 的 3 个子任务（`S01`、`S02`、`S03`）至此全部完成，`04`/`09` 按机械 roll-up 记为 `Done`/`100%`；该状态仅表示任务自身 DoD 达成，**不等于 `X0 = Pass`**，`X0` 仍保持 `未启动`，不预填门禁结论。
- 未实现真实 OIDC/会话认证、Host 启动 DI 接线、平台审批工单持久化或业务授权端点；上述内容属后续里程碑/任务范围。本次验证仅使用合成 GUID 与一次性本地容器，未触碰共享或生产数据库。

## 8. 个人开发者评审结论

| 项目 | 结果 |
| --- | --- |
| `CVNA-M0-T04-S03` 子任务评审 | `Pass`（个人开发者自评，`Hansen`） |
| 评审日期 | `2026-12-29` |
| 复核方式 | 测试源码评审、首次构建失败日志与修复核对、锁定还原与 Release 全解决方案构建（0 Warning/0 Error）、S03 拦截器原语测试 3/3、真实 PostgreSQL 16 全量回归 23/23、架构回归 48/48、TRX 指标与产物 SHA-256 核验 |
| 备注 | 首次构建因测试代码编译错误失败（已原样留痕，仅修正测试文件后通过）；拦截器测试首跑 3/3 通过；`TC-MT-004` 指标显示 4 个物理后端、1000 次循环、跨租户 0 行、GUC 与提交后可见行泄漏均为 0；`CVNA-M0-T04` 三子任务完成，但 `X0` 仍未启动。 |

**签署（个人开发者模式）**：`Hansen` ｜ 结论：`Pass`（`CVNA-M0-T04-S03` 范围） ｜ UTC 日期：`2026-12-29` ｜ 自评声明：个人开发者自评，无独立复核人；不含虚构复核人或代签。

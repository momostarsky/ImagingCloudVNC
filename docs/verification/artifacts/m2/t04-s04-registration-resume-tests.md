# CVNA-M2-T04-S04 注册/恢复测试与证据

- 日期：2027-01-02
- 分支：`feat/m1-t05-s01-encryption-contracts`（工作区未提交）
- 任务定义：[08_里程碑子任务分解与依赖关系.md](../../../dev/08_里程碑子任务分解与依赖关系.md) `CVNA-M2-T04-S04`（注册/恢复测试与证据：执行 Gateway 注册/暂停/恢复与隔离测试并归档；判据：TC-PKI-016 通过；测试全绿）
- 关联用例：`TC-PKI-016`（同 Tenant 重复 Calling AE 冲突配置拒绝/跨租户隔离）、`TC-MT-011`/`TC-MT-012`/`TC-MT-013`
- 依赖：`CVNA-M2-T04-S03` 已完成

## 1. 实现范围与设计

1. 新增 S04 聚焦用例 `Registration_resume_and_tc_pki_016_cross_tenant_ae_and_callback_isolation_hold`：组合验证 Gateway 注册、暂停保留绑定/回调 Profile、未授权角色恢复被拒（403）、授权管理员恢复成功、同租户重复 Calling AE 拒绝、跨租户 Gateway/绑定/Profile 不可见且不可操作。
2. 真实 PostgreSQL RLS 用例 [GatewaysRlsTests.cs](../../../../tests/integration/CloudVNA.RlsPrimitiveTests/GatewaysRlsTests.cs) 验证 3 张表 RLS ENABLE+FORCE、策略谓词、无上下文 0 行、跨租户读写拒绝、同租户 AE 唯一约束与跨租户同 AE 允许。
3. 迁移回归 `MigrationRegressionTests` 更新为 10 个迁移并覆盖 Gateways 迁移回滚/重放一致。

## 2. 测试与验证结果

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁文件恢复 | `dotnet restore CloudVNA.sln --locked-mode` → [t04-s04-restore.log](test-results/t04-s04-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t04-s04-build.log](test-results/t04-s04-build.log) | Pass（`BUILD_EXIT=0`，0 Warning / 0 Error） |
| 代码格式 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t04-s04-format.log](test-results/t04-s04-format.log) | Pass（`FORMAT_EXIT=0`） |
| S04 聚焦单元测试 | `--filter "Requirement=CVNA-M2-T04-S04"` → [t04-s04-unit-focused.log](test-results/t04-s04-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `CloudVNA.UnitTests` → [t04-s04-unit-full.log](test-results/t04-s04-unit-full.log) | Pass（279/279） |
| 架构测试 | `CloudVNA.ArchitectureTests` → [t04-s04-architecture.log](test-results/t04-s04-architecture.log) | Pass（52/52） |
| RLS 集成回归 | `scripts/postgres/run-rls-primitive-tests.sh` → [t04-s04-rls.log](test-results/t04-s04-rls.log) | Pass（55/55） |
| S3 契约回归 | `scripts/storage/run-s3-provider-contract-tests.sh` → [t04-s04-s3-contract.log](test-results/t04-s04-s3-contract.log) | Pass（40/40） |
| X0 回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t04-s04-x0-regression.log](test-results/t04-s04-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`） |
| 治理检查 | `python3 scripts/ci/check-governance-config.py` → [t04-s04-governance.log](test-results/t04-s04-governance.log) | Pass（`result: PASS`） |

首跑记录：本子任务流水线首次执行通过；真实 PG 输出 `T04_GATEWAYS_RLS=PASS rls_forced_tables=3 policies=3 no_context_rows=0 cross_tenant_reads=0 duplicate_ae_same_tenant_denied=1 same_ae_cross_tenant_allowed=2 readiness_healthy=true`。

## 3. 用例与断言证据

- **暂停/恢复保留**（`Registration_resume_and_tc_pki_016_cross_tenant_ae_and_callback_isolation_hold`，`Requirement=CVNA-M2-T04-S04`）：Tenant A Gateway 暂停后状态 `Suspended`，绑定仍 1 条、回调 Profile 仍可读；Doctor 恢复抛 `GatewayAuthorizationException`；管理员恢复后状态 `Active`。
- **TC-PKI-016 AE 冲突/隔离**：同租户重复绑定 `ae_hosp_a` 抛 `CallingAeConflictException`；Tenant B 对 Tenant A Gateway 查询返回 null、Profile 返回 null、绑定列表不含 A Gateway、Gateway 列表不含 A Gateway；Tenant B 以同 AE 解析得到自己的 Gateway。
- **真实 PG**：3 表 RLS 强制、3 条策略、`RlsReadinessCheck` 健康；无上下文 0 行；同租户 AE 重复 `23505`；跨租户写 `42501`；跨租户同 AE 2 行允许且隔离。

## 4. 结论与后续

- `CVNA-M2-T04-S04` 完成判据满足：注册/暂停/恢复与隔离测试全绿，TC-PKI-016 的 AE 绑定/冲突配置部分通过；父任务 `CVNA-M2-T04` 四子任务全部 `Done`，按全量 AND roll-up 记为 `Done`/`100%`。
- 证据边界：TC-PKI-016 中与机器证书注册/凭证绑定的剩余部分将在 `T06`/`T07` 完成；外部 `XGW-003`/`XGW-004` 联调仍待外部回传。
- 下一子任务：`CVNA-M2-T05-S01`（Enrollment Token 哈希存储）。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `src/modules/Gateways/CloudVNA.Modules.Gateways.Domain/Gateway.cs` | 55 | `2ae29718a0b5d1efc6640da66691f62ffe9ae14276c915925ff6f321411384fb` |
| `src/modules/Gateways/CloudVNA.Modules.Gateways.Domain/CallingAeBinding.cs` | 48 | `306812c97e91c535396abfa2d5e79d4117cb41d0d15c608140dd3e9a4513d59d` |
| `src/modules/Gateways/CloudVNA.Modules.Gateways.Domain/GatewayCallbackProfile.cs` | 102 | `61849666b9206929a773ee3f6b42fd506635323aa865a5adda4d13667374ad5d` |
| `src/modules/Gateways/CloudVNA.Modules.Gateways.Application/GatewayRegistrationServices.cs` | 300 | `914a5a14f8030f5cae7320d3dcbfcc8460dad63593a41c9bd0410faf09e74e1b` |
| `tests/unit/CloudVNA.UnitTests/GatewayRegistrationTests.cs` | 200 | `1f5b09de7d42871358193d0e354239a0db04cda5fc1ad512a235ac75ff76c26d` |
| `tests/integration/CloudVNA.RlsPrimitiveTests/GatewaysRlsTests.cs` | 86 | `cf84296ea8713dfac22334efa7647910e6ad17630808ed79d8a8772f8981130d` |
| `docs/verification/artifacts/m2/test-results/t04-s04-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m2/test-results/t04-s04-build.log` | 74 | `41dd0271ed47b109a0618c1c2fa93bce82bb144568773cb5b87d6b75d1ac2ed7` |
| `docs/verification/artifacts/m2/test-results/t04-s04-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m2/test-results/t04-s04-unit-focused.log` | 5 | `972cece192cfb598d4e6b08aed933b4c88774f73a2fe58fc97464d095d7d352c` |
| `docs/verification/artifacts/m2/test-results/t04-s04-unit-full.log` | 5 | `1cf46c6407ebff0022a8029255078152daa694f93b4ec63d85982dbe63a1567f` |
| `docs/verification/artifacts/m2/test-results/t04-s04-architecture.log` | 5 | `58fba969b3a72dbfaf30160731e62b55c41485ccf970c359d704bdd7832d398e` |
| `docs/verification/artifacts/m2/test-results/t04-s04-rls.log` | 22 | `1ca0f11426dc9a6374b6f71d10a3605673ed365e77c63b47fb795beed69153a7` |
| `docs/verification/artifacts/m2/test-results/t04-s04-s3-contract.log` | 23 | `35130425ba18317c9a85b6a5813e1445b496b6aa4e36d690d4a21c8cd5f911b0` |
| `docs/verification/artifacts/m2/test-results/t04-s04-x0-regression.log` | 32 | `a79ca80dc97bea2aa3a903415ba188c85d2df2e051a6c0c103af4a5e4fea8dcf` |
| `docs/verification/artifacts/m2/test-results/t04-s04-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

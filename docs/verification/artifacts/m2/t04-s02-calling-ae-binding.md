# CVNA-M2-T04-S02 Calling AE 绑定与隔离证据

- 日期：2027-01-02
- 分支：`feat/m1-t05-s01-encryption-contracts`（工作区未提交）
- 任务定义：[08_里程碑子任务分解与依赖关系.md](../../../dev/08_里程碑子任务分解与依赖关系.md) `CVNA-M2-T04-S02`（Calling AE 绑定与隔离：实现 Calling AE Title 绑定与唯一性/租户隔离；判据：TC-MT-012/013 通过；跨租户不可见）
- 关联用例：`TC-MT-012`、`TC-MT-013`、`TC-PKI-016`（AE 绑定部分）
- 依赖：`CVNA-M2-T04-S01` 已完成

## 1. 实现范围与设计

1. **领域模型**：新增 [CallingAeBinding.cs](../../../../src/modules/Gateways/CloudVNA.Modules.Gateways.Domain/CallingAeBinding.cs)：`TenantId` + `Id` 复合主键、`GatewayId`、`CallingAeTitle`；`AeTitleRules.Normalize` 去首尾空白、转大写并校验 1–16 位 ASCII 字母/数字/空格/下划线/连字符。
2. **应用服务**：`CallingAeBindingService.BindAsync/ListAsync/ResolveGatewayIdByAeAsync`：要求 `gateway.manage`/`gateway.read`；Gateway 必须属于当前租户否则 `GatewayNotFoundException`(404)；同租户 AE 重复抛 `CallingAeConflictException`(409)；跨租户同 AE 允许且列表/解析按租户隔离。
3. **持久化**：`gateways.calling_ae_binding` 迁移含唯一索引 `ux_calling_ae_binding_tenant_title`、`ix_calling_ae_binding_tenant_gateway`、复合外键 `fk_calling_ae_binding_gateway`、AE 格式 CHECK 与 RLS ENABLE+FORCE。
4. **测试**：[GatewayRegistrationTests.cs](../../../../tests/unit/CloudVNA.UnitTests/GatewayRegistrationTests.cs) S02 聚焦用例 + [GatewaysRlsTests.cs](../../../../tests/integration/CloudVNA.RlsPrimitiveTests/GatewaysRlsTests.cs) 真实 PG 唯一约束/跨租户隔离验证。

## 2. 测试与验证结果

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁文件恢复 | `dotnet restore CloudVNA.sln --locked-mode` → [t04-s02-restore.log](test-results/t04-s02-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t04-s02-build.log](test-results/t04-s02-build.log) | Pass（`BUILD_EXIT=0`，0 Warning / 0 Error） |
| 代码格式 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t04-s02-format.log](test-results/t04-s02-format.log) | Pass（`FORMAT_EXIT=0`） |
| S02 聚焦单元测试 | `--filter "Requirement=CVNA-M2-T04-S02"` → [t04-s02-unit-focused.log](test-results/t04-s02-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `CloudVNA.UnitTests` → [t04-s02-unit-full.log](test-results/t04-s02-unit-full.log) | Pass（279/279） |
| 架构测试 | `CloudVNA.ArchitectureTests` → [t04-s02-architecture.log](test-results/t04-s02-architecture.log) | Pass（52/52） |
| RLS 集成回归 | `scripts/postgres/run-rls-primitive-tests.sh` → [t04-s02-rls.log](test-results/t04-s02-rls.log) | Pass（55/55） |
| S3 契约回归 | `scripts/storage/run-s3-provider-contract-tests.sh` → [t04-s02-s3-contract.log](test-results/t04-s02-s3-contract.log) | Pass（40/40） |
| X0 回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t04-s02-x0-regression.log](test-results/t04-s02-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`） |
| 治理检查 | `python3 scripts/ci/check-governance-config.py` → [t04-s02-governance.log](test-results/t04-s02-governance.log) | Pass（`result: PASS`） |

首跑记录：本子任务流水线首次执行即通过（`RLS_EXIT=0`、`UNIT_FOCUSED_EXIT=0`）。

## 3. 用例与断言证据

- **同租户唯一**（`Calling_ae_binding_is_unique_per_tenant_isolated_across_tenants_and_rejects_foreign_gateway`，`Requirement=CVNA-M2-T04-S02`）：绑定 `" gateway_a "` 规范化为 `GATEWAY_A`；同租户其他 Gateway 再绑 `gateway_a` 抛 `CallingAeConflictException`（409，标题 `GATEWAY_A`）。
- **授权/跨租户**：Doctor 绑定被 `GatewayAuthorizationException` 拒绝；Tenant B 绑定 Tenant A 的 Gateway 抛 `GatewayNotFoundException`；跨租户写/读不可见。
- **跨租户同 AE**：Tenant B 成功绑定 `GATEWAY_A` 至其自有 Gateway；Tenant A 列表仅 1 条、Tenant B 列表仅 1 条；各自按 AE 解析得到各自 GatewayId。
- **非法输入**：空、超过 16 位、非法字符 `$` 均抛 `ArgumentException`。
- **真实 PG**：`ux_calling_ae_binding_tenant_title` 对同租户重复 AE 抛 `23505`；跨租户同 AE 允许（2 行）且 RLS 隔离。

## 4. 结论与后续

- `CVNA-M2-T04-S02` 完成判据满足：Calling AE 绑定唯一性/租户隔离、非法值拒绝与真实 PG 约束验证通过。
- 证据边界：TC-MT-012/013 的 HTTP 层与 DIMSE 实际 Calling AE 来源校验由 `T08`/后续 M3 联调补充；本子任务验证绑定模型与持久化约束。
- 下一子任务：`CVNA-M2-T04-S03`（回调 Profile 预登记与白名单校验）。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `src/modules/Gateways/CloudVNA.Modules.Gateways.Domain/CallingAeBinding.cs` | 48 | `306812c97e91c535396abfa2d5e79d4117cb41d0d15c608140dd3e9a4513d59d` |
| `src/modules/Gateways/CloudVNA.Modules.Gateways.Application/GatewayRegistrationServices.cs` | 300 | `914a5a14f8030f5cae7320d3dcbfcc8460dad63593a41c9bd0410faf09e74e1b` |
| `src/modules/Gateways/CloudVNA.Modules.Gateways.Infrastructure/Persistence/Configurations/GatewayConfigurations.cs` | 107 | `455367e0c49c8f1e634f790d1f38b23d1a3c13b158cac76b0517cd4cfcbc7464` |
| `src/infrastructure/CloudVNA.Infrastructure/Migrations/20270102072524_AddGatewaysRegistration.cs` | 146 | `ab9fbae05ca93d9bab52373a7c4a9b8555fba225f830b7139f75812daa36fe79` |
| `tests/unit/CloudVNA.UnitTests/GatewayRegistrationTests.cs` | 200 | `1f5b09de7d42871358193d0e354239a0db04cda5fc1ad512a235ac75ff76c26d` |
| `tests/integration/CloudVNA.RlsPrimitiveTests/GatewaysRlsTests.cs` | 86 | `cf84296ea8713dfac22334efa7647910e6ad17630808ed79d8a8772f8981130d` |
| `docs/verification/artifacts/m2/test-results/t04-s02-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m2/test-results/t04-s02-build.log` | 74 | `29c32d65edab0205aa2151abb533c389517a4dea6292ac65c93bd56efdc10ddc` |
| `docs/verification/artifacts/m2/test-results/t04-s02-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m2/test-results/t04-s02-unit-focused.log` | 5 | `124e6d39213c1bc5b629058dcc9cf7f1579a2b7d9a15a34dde1d192c9ac11132` |
| `docs/verification/artifacts/m2/test-results/t04-s02-unit-full.log` | 5 | `94307a985dc38098b09299e3134662df92fbcad76a6072adc2772ae48e752cdd` |
| `docs/verification/artifacts/m2/test-results/t04-s02-architecture.log` | 5 | `4f2868cfe6df39b1e8d2aee8dfa33ada08f7c2d9ec7baea552d9e06f5352a01c` |
| `docs/verification/artifacts/m2/test-results/t04-s02-rls.log` | 22 | `b9239dd86e14ebe81f5ec7fd5d0fda676875dc759969b016558f8e5e254a9683` |
| `docs/verification/artifacts/m2/test-results/t04-s02-s3-contract.log` | 23 | `14f1c85caf99ded8ed886c7223ab00be68c2197029f00ff4dc5327b03f3c7bc9` |
| `docs/verification/artifacts/m2/test-results/t04-s02-x0-regression.log` | 32 | `dd857f3c1c5fde00b5e80ecac4e0c98364665a589e354d16f446b295126d23f3` |
| `docs/verification/artifacts/m2/test-results/t04-s02-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

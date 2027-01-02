# CVNA-M2-T04-S01 Gateway 注册模型与 API 证据

- 日期：2027-01-02
- 分支：`feat/m1-t05-s01-encryption-contracts`（工作区未提交）
- 任务定义：[08_里程碑子任务分解与依赖关系.md](../../../dev/08_里程碑子任务分解与依赖关系.md) `CVNA-M2-T04-S01`（Gateway 注册模型与 API：设计 Gateway 注册、暂停/恢复状态与租户关联模型/API；判据：状态流转合法；跨租户不可见）
- 关联用例：`TC-MT-011`（Gateway 注册/暂停/恢复与授权）
- 依赖：`CVNA-M2-T03-S03` 已完成

## 1. 实现范围与设计

1. **领域模型**：新增 [Gateway.cs](../../../../src/modules/Gateways/CloudVNA.Modules.Gateways.Domain/Gateway.cs)（`Active`/`Suspended` 状态机，仅允许 `Active→Suspended→Active`，非法重复暂停/恢复抛 `InvalidOperationException`）、[GatewayContracts.cs](../../../../src/modules/Gateways/CloudVNA.Modules.Gateways.Contracts/GatewayContracts.cs)（请求/响应契约不含 `tenantId`/密钥字段）。
2. **应用服务**：新增 [GatewayRegistrationServices.cs](../../../../src/modules/Gateways/CloudVNA.Modules.Gateways.Application/GatewayRegistrationServices.cs) 的 `GatewayRegistrationService`：注册/暂停/恢复要求上下文具备 `gateway.manage`，查询要求 `gateway.read`（缺失抛 `GatewayAuthorizationException` 403）；租户仅取自 `ITenantContext`，跨租户查询返回 `null`、修改抛 `GatewayNotFoundException`（404）。
3. **持久化**：新增 [GatewayConfigurations.cs](../../../../src/modules/Gateways/CloudVNA.Modules.Gateways.Infrastructure/Persistence/Configurations/GatewayConfigurations.cs)、[EfGatewayStore.cs](../../../../src/infrastructure/CloudVNA.Infrastructure/Gateways/EfGatewayStore.cs) 与迁移 [20270102072524_AddGatewaysRegistration.cs](../../../../src/infrastructure/CloudVNA.Infrastructure/Migrations/20270102072524_AddGatewaysRegistration.cs)：创建 `gateways.gateway`（复合主键、`ux_gateway_tenant_name`、状态/名称 CHECK、RLS ENABLE+FORCE 与 schema USAGE 授权）。
4. **测试**：新增 [GatewayRegistrationTests.cs](../../../../tests/unit/CloudVNA.UnitTests/GatewayRegistrationTests.cs)（S01 聚焦用例）与 [GatewaysRlsTests.cs](../../../../tests/integration/CloudVNA.RlsPrimitiveTests/GatewaysRlsTests.cs)（真实 PG RLS/隔离验证）。

## 2. 测试与验证结果

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁文件恢复 | `dotnet restore CloudVNA.sln --locked-mode` → [t04-s01-restore.log](test-results/t04-s01-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t04-s01-build.log](test-results/t04-s01-build.log) | Pass（`BUILD_EXIT=0`，0 Warning / 0 Error） |
| 代码格式 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t04-s01-format.log](test-results/t04-s01-format.log) | Pass（`FORMAT_EXIT=0`） |
| S01 聚焦单元测试 | `--filter "Requirement=CVNA-M2-T04-S01"` → [t04-s01-unit-focused.log](test-results/t04-s01-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `CloudVNA.UnitTests` → [t04-s01-unit-full.log](test-results/t04-s01-unit-full.log) | Pass（279/279） |
| 架构测试 | `CloudVNA.ArchitectureTests` → [t04-s01-architecture.log](test-results/t04-s01-architecture.log) | Pass（52/52） |
| RLS 集成回归 | `scripts/postgres/run-rls-primitive-tests.sh` → [t04-s01-rls.log](test-results/t04-s01-rls.log) | Pass（55/55） |
| S3 契约回归 | `scripts/storage/run-s3-provider-contract-tests.sh` → [t04-s01-s3-contract.log](test-results/t04-s01-s3-contract.log) | Pass（40/40） |
| X0 回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t04-s01-x0-regression.log](test-results/t04-s01-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`） |
| 治理检查 | `python3 scripts/ci/check-governance-config.py` → [t04-s01-governance.log](test-results/t04-s01-governance.log) | Pass（`result: PASS`） |

首跑记录（诚实留痕）：T04 首次流水线 RLS 48/55 失败，根因是 Gateways 迁移缺少 `GRANT USAGE ON SCHEMA gateways`（`cvna_app` 报 42501 permission denied for schema gateways）；同时快照未同步导致 `PendingModelChangesWarning`。已补齐 schema USAGE 授权并同步模型快照，重跑 RLS 55/55 全绿（`RLS_EXIT=0`）。

## 3. 用例与断言证据

- **授权与状态机**（`Gateway_registration_state_machine_requires_manage_permission_and_is_tenant_scoped`，`Requirement=CVNA-M2-T04-S01`）：Doctor 无 `gateway.manage` 注册被拒绝；HospitalAdmin 注册返回 `Active` 且名称去空白；暂停→`Suspended`，重复暂停拒绝；恢复→`Active`，重复恢复拒绝；Tenant B 查询返回 null、暂停抛 `GatewayNotFoundException`、列表为空；契约无 `TenantId` 属性。
- **真实 PG**（`Gateways_tables_enforce_rls_cross_tenant_isolation_and_per_tenant_ae_uniqueness`，`Requirement=CVNA-M2-T04-S01`）：`gateways` schema 3 表 RLS ENABLE+FORCE、策略 3 条含 `app.tenant_id`、`RlsReadinessCheck` 健康；`cvna_app` 无上下文 0 行；跨租户写入 42501 拒绝。

## 4. 结论与后续

- `CVNA-M2-T04-S01` 完成判据满足：Gateway 注册/暂停/恢复状态机、授权与租户隔离落地，迁移与 RLS 验证通过。
- 证据边界：应用层内存存储与 EF 适配均已实现；API HTTP 路由/控制器在 `T10-S03` 管理页面与后续 Host 集成中装配。
- 下一子任务：`CVNA-M2-T04-S02`（Calling AE 绑定与隔离）。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `src/modules/Gateways/CloudVNA.Modules.Gateways.Domain/Gateway.cs` | 55 | `2ae29718a0b5d1efc6640da66691f62ffe9ae14276c915925ff6f321411384fb` |
| `src/modules/Gateways/CloudVNA.Modules.Gateways.Contracts/GatewayContracts.cs` | 37 | `6449be1c3c247119c48ca7e49ca3d3c92ed946699ae23edbb4556424605523d7` |
| `src/modules/Gateways/CloudVNA.Modules.Gateways.Application/GatewayRegistrationServices.cs` | 300 | `914a5a14f8030f5cae7320d3dcbfcc8460dad63593a41c9bd0410faf09e74e1b` |
| `src/modules/Gateways/CloudVNA.Modules.Gateways.Infrastructure/Persistence/Configurations/GatewayConfigurations.cs` | 107 | `455367e0c49c8f1e634f790d1f38b23d1a3c13b158cac76b0517cd4cfcbc7464` |
| `src/infrastructure/CloudVNA.Infrastructure/Gateways/EfGatewayStore.cs` | 79 | `89cda05f7137707a1f6461629ddf9491f02085600056e35dd8a071dd59782907` |
| `src/infrastructure/CloudVNA.Infrastructure/Migrations/20270102072524_AddGatewaysRegistration.cs` | 146 | `ab9fbae05ca93d9bab52373a7c4a9b8555fba225f830b7139f75812daa36fe79` |
| `tests/unit/CloudVNA.UnitTests/GatewayRegistrationTests.cs` | 200 | `1f5b09de7d42871358193d0e354239a0db04cda5fc1ad512a235ac75ff76c26d` |
| `tests/integration/CloudVNA.RlsPrimitiveTests/GatewaysRlsTests.cs` | 86 | `cf84296ea8713dfac22334efa7647910e6ad17630808ed79d8a8772f8981130d` |
| `docs/verification/artifacts/m2/test-results/t04-s01-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m2/test-results/t04-s01-build.log` | 74 | `e095629f425ddfb23172498b65d2f4610107e549b8caedcc0f3472e850eab6a7` |
| `docs/verification/artifacts/m2/test-results/t04-s01-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m2/test-results/t04-s01-unit-focused.log` | 5 | `f22bf68dfc902c92b7568f9e63e391a03826dd46092090b77a196a405b864992` |
| `docs/verification/artifacts/m2/test-results/t04-s01-unit-full.log` | 5 | `888dcb3dba8a4d532217529eeb73866281ecde4ead96893ef7a9750d142d3622` |
| `docs/verification/artifacts/m2/test-results/t04-s01-architecture.log` | 5 | `c3d1aca623dcaaa24ed84ec347a0495b83fe96277d6acc8a58ebb846122cbcdb` |
| `docs/verification/artifacts/m2/test-results/t04-s01-rls.log` | 22 | `0ae0d375b4892796c9cc6c58a83f7c0660afd8e0e082f9a0bf54456ef57559fa` |
| `docs/verification/artifacts/m2/test-results/t04-s01-s3-contract.log` | 23 | `35ff5df0e808981cb138884c459a4daf72e365184f83bfc478b083746a998295` |
| `docs/verification/artifacts/m2/test-results/t04-s01-x0-regression.log` | 32 | `996b5318c88ddbf331b27998e4db287c996662f212a39effb8be799d5aded0e3` |
| `docs/verification/artifacts/m2/test-results/t04-s01-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

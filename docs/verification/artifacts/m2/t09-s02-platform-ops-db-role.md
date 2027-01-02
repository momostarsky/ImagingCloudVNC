# CVNA-M2-T09-S02 独立运维 DB 角色与最小权限证据

- 日期：2027-01-02
- 分支：`feat/m1-t05-s01-encryption-contracts`（工作区未提交）
- 任务定义：[08_里程碑子任务分解与依赖关系.md](../../../dev/08_里程碑子任务分解与依赖关系.md) `CVNA-M2-T09-S02`（独立运维 DB 角色与最小权限：配置独立 DB 角色、NOBYPASSRLS/最小表权限与迁移；判据：角色权限最小化、平台上下文需受控绑定）
- 关联用例：`TC-MT-015`、`TC-SEC-018`
- 依赖：`CVNA-M2-T09-S01` 已完成

## 1. 实现范围与设计

1. **独立角色引导**：更新 [bootstrap-rls-roles.sql](../../../../scripts/postgres/bootstrap-rls-roles.sql)，幂等创建 `cvna_platform_ops LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS`，与 `cvna_app`/`cvna_worker` 物理隔离。
2. **平台 RLS 策略**：扩展 [RlsPolicySql.cs](../../../../src/infrastructure/CloudVNA.Infrastructure/Persistence/Rls/RlsPolicySql.cs)，新增 `platform_ops_policy`（仅 `TO cvna_platform_ops`），谓词同时要求 `app.tenant_id` 目标租户、`app.platform_ops='on'` 与 `app.platform_ticket` 非空，USING/WITH CHECK 同时约束，不对 `PUBLIC` 开放。
3. **最小表权限**：迁移 [20270102093243_AddPlatformAccessTickets.cs](../../../../src/infrastructure/CloudVNA.Infrastructure/Migrations/20270102093243_AddPlatformAccessTickets.cs) 仅授予 `cvna_platform_ops`：`tenancy`/`identity` schema USAGE、`tenancy.platform_access_ticket` 的 `SELECT, INSERT, UPDATE`、`identity.certificate_credential` 的 `SELECT, UPDATE`；不授予 `DELETE`、其他业务表、`storage` schema 或任何 `BYPASSRLS` 能力。
4. **受控会话绑定**：`PlatformOpsSessionSettings.Create(PlatformTenantContext)` 仅在上下文含独立审批人、有效工单号与目标租户时生成 `app.platform_ops='on'`、`app.platform_ticket`、`app.tenant_id` 设置，缺失审批人/工单/租户均抛 `PlatformAccessDeniedException`。

## 2. 测试与验证结果

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁文件恢复 | `dotnet restore CloudVNA.sln --locked-mode` → [t09-s02-restore.log](test-results/t09-s02-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t09-s02-build.log](test-results/t09-s02-build.log) | Pass（`BUILD_EXIT=0`，0 Warning / 0 Error） |
| 代码格式 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t09-s02-format.log](test-results/t09-s02-format.log) | Pass（`FORMAT_EXIT=0`） |
| S02 聚焦单元测试 | `--filter "Requirement=CVNA-M2-T09-S02"` → [t09-s02-unit-focused.log](test-results/t09-s02-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `CloudVNA.UnitTests` → [t09-s02-unit-full.log](test-results/t09-s02-unit-full.log) | Pass（297/297） |
| 架构测试 | `CloudVNA.ArchitectureTests` → [t09-s02-architecture.log](test-results/t09-s02-architecture.log) | Pass（52/52） |
| RLS 集成回归（含平台角色用例） | `scripts/postgres/run-rls-primitive-tests.sh` → [t09-s02-rls.log](test-results/t09-s02-rls.log) | Pass（58/58） |
| S3 契约回归 | `scripts/storage/run-s3-provider-contract-tests.sh` → [t09-s02-s3-contract.log](test-results/t09-s02-s3-contract.log) | Pass（40/40） |
| X0 回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t09-s02-x0-regression.log](test-results/t09-s02-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`） |
| 治理检查 | `python3 scripts/ci/check-governance-config.py` → [t09-s02-governance.log](test-results/t09-s02-governance.log) | Pass（`result: PASS`） |

## 3. 用例与断言证据

- **角色与最小权限**（`PlatformAccessRlsTests.Platform_ops_role_is_least_privilege_no_bypass_and_rls_requires_ticket_binding`，`Requirement=CVNA-M2-T09-S02`）：真实 PostgreSQL 16 中 `RlsReadinessCheck.CheckRolesAsync(["cvna_platform_ops"])` 健康；`rolsuper/rolbypassrls/rolcreatedb/rolcreaterole` 均为 false；拥有业务表数量 0。
- **权限矩阵**：`tenancy.platform_access_ticket` `SELECT/INSERT/UPDATE=true`、`DELETE=false`；`identity.certificate_credential` `SELECT/UPDATE=true`、`DELETE=false`；`tenancy.membership`/`storage.storage_profile` `SELECT=false`；`storage` schema `USAGE=false`；以平台角色向 `tenancy.membership` 写入返回 `42501`。
- **RLS 绑定**：`platform_access_ticket` 存在 `tenant_isolation_policy` 与 `platform_ops_policy`（角色 `cvna_platform_ops`，qual/with_check 含 `app.platform_ops`/`app.platform_ticket`）；无 GUC 0 行；仅租户+平台标志无工单号 0 行；租户 A + 平台标志 + 工单号可见 1 行；切换租户 B 后 0 行；`cvna_app` 租户内可见、跨租户 0 行且写平台工单被 `42501` 拒绝。
- **会话绑定**：单元测试断言 `PlatformOpsSessionSettings.Create` 输出三项设置；无独立审批人上下文抛 `PlatformAccessDeniedException`；静态契约断言角色引导 `NOBYPASSRLS`、迁移无 `GRANT ALL`/`BYPASSRLS`。

## 4. 结论与后续

- `CVNA-M2-T09-S02` 完成判据满足：`cvna_platform_ops` 为独立 NOBYPASSRLS 角色且最小表权限，平台策略强制租户+平台标志+工单号绑定，平台上下文受控生成会话设置。
- 证据边界：本地 PostgreSQL 16 容器验证角色/权限/RLS；生产密码管理、独立连接池实例与 `pg_stat_activity` 运行态检查需部署环境与 `TC-SEC-018` 运行态复核，未伪造生产证据。
- 下一子任务：`CVNA-M2-T09-S03`（双人审批与审计）。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `scripts/postgres/bootstrap-rls-roles.sql` | 23 | `5819f9f993b993a4bcea151983adcc47d4099290e935cc5745319bb72527ba43` |
| `src/infrastructure/CloudVNA.Infrastructure/Persistence/Rls/RlsPolicySql.cs` | 73 | `1f6b031bfc83105423129c95633e6087103614ca35274e7ab2abf7d39e855859` |
| `src/infrastructure/CloudVNA.Infrastructure/Migrations/20270102093243_AddPlatformAccessTickets.cs` | 93 | `58478e6fabcaa3df81dda5f466a60207fde74dc0b85c59fe4db6ac4132cace4f` |
| `tests/integration/CloudVNA.RlsPrimitiveTests/PlatformAccessRlsTests.cs` | 130 | `35d8bd03c854d49963317722213021e43dc2dcae5b0e434eaad43c64684cbf47` |
| `tests/unit/CloudVNA.UnitTests/PlatformAccessTests.cs` | 330 | `11af33dfdb47324fc53f38a9b8c2d7ee44d27fe3cfd092be63b750e549a3f679` |
| `docs/verification/artifacts/m2/test-results/t09-s02-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m2/test-results/t09-s02-build.log` | 74 | `bd531ca63859c0c2f91a4295c55fbec073e7c8834c1b02bd739932857f086ae4` |
| `docs/verification/artifacts/m2/test-results/t09-s02-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m2/test-results/t09-s02-unit-focused.log` | 5 | `f69323f7b871f46fc4518a94a40878d3bf52b22973d4e09df8650faecc7e6aa5` |
| `docs/verification/artifacts/m2/test-results/t09-s02-unit-full.log` | 5 | `7f9a873cafa514e55520137e58987634c54795c31bfc34a67c90b6cabe6104d3` |
| `docs/verification/artifacts/m2/test-results/t09-s02-architecture.log` | 5 | `d5605e46fbe12b518115618c528f7695ee7c112a7bd16c8760b9699eb30f382d` |
| `docs/verification/artifacts/m2/test-results/t09-s02-rls.log` | 26 | `957a8d67b83339c26c8fe6a49bbff6c7c7de5b7012c9a6e7913af9ddf91d02a4` |
| `docs/verification/artifacts/m2/test-results/t09-s02-s3-contract.log` | 27 | `f7d7e305f41e0d96d9949ff7a3925cdc1417b51d0d0e9016dad652d519b2c068` |
| `docs/verification/artifacts/m2/test-results/t09-s02-x0-regression.log` | 32 | `312f10360f2f8f4d44a222dc83ffa05464c7d4f6fcd473a9872212feb9cb6d3e` |
| `docs/verification/artifacts/m2/test-results/t09-s02-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

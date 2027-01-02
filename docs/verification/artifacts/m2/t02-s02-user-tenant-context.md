# CVNA-M2-T02-S02 UserTenantContext 构建与防伪造证据

- 日期：2027-01-02
- 分支：`feat/m1-t05-s01-encryption-contracts`（工作区未提交）
- 任务定义：[08_里程碑子任务分解与依赖关系.md](../../../dev/08_里程碑子任务分解与依赖关系.md) `CVNA-M2-T02-S02`（UserTenantContext 构建与防伪造：从受信令牌声明解析用户与租户构建 UserTenantContext，禁止 Header/Body 覆盖；判据：TC-MT-009/007/008 通过；伪造租户参数无效）
- 关联用例：`TC-MT-007`、`TC-MT-008`、`TC-MT-009`
- 依赖：`CVNA-M2-T02-S01` 已完成

## 1. 实现范围与设计

新增 [UserTenantContextFactory.cs](../../../../src/modules/Identity/CloudVNA.Modules.Identity.Application/Authentication/UserTenantContextFactory.cs) 与 [IdentityModels.cs](../../../../src/modules/Identity/CloudVNA.Modules.Identity.Application/Identity/IdentityModels.cs)：

1. **租户来源唯一**：仅从已验证令牌 `sub` 对应 `UserId` 的服务端 `IdentityMembership`（`IsActive=true`）解析 `TenantId/MembershipId`；客户端 Header `X-Tenant-Id`、Query `tenantId`、Body `tenantId` 只作为候选值参与核对，任何候选与有效 Membership 不匹配或彼此不一致即拒绝（`TENANT_TAMPERED`），绝不用于构造上下文。
2. **伪造 MembershipId 拒绝**：请求指定 `MembershipId` 时必须属于该用户当前有效成员关系，否则 `FORGED_MEMBERSHIP`；不存在/已停用 Membership 返回 `MEMBERSHIP_REQUIRED`。
3. **权限解析**：通过注入的 `permissionResolver`（生产装配为 `RolePermissionMatrix.PermissionsForRoles`）将角色编码解析为不可变权限集；未知/伪造角色编码被忽略，不提升权限。
4. **错误与事件脱敏**：`IdentityAuthenticationException` 仅暴露稳定错误码；事件记录不含令牌明文。

## 2. 测试与验证结果

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁文件恢复 | `dotnet restore CloudVNA.sln --locked-mode` → [t02-s02-restore.log](test-results/t02-s02-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t02-s02-build.log](test-results/t02-s02-build.log) | Pass（`BUILD_EXIT=0`，0 Warning / 0 Error） |
| 代码格式 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t02-s02-format.log](test-results/t02-s02-format.log) | Pass（`FORMAT_EXIT=0`） |
| S02 聚焦单元测试 | `--filter "Requirement=CVNA-M2-T02-S02"` → [t02-s02-unit-focused.log](test-results/t02-s02-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `CloudVNA.UnitTests` → [t02-s02-unit-full.log](test-results/t02-s02-unit-full.log) | Pass（272/272） |
| 架构测试 | `CloudVNA.ArchitectureTests` → [t02-s02-architecture.log](test-results/t02-s02-architecture.log) | Pass（52/52） |
| RLS 集成回归 | `scripts/postgres/run-rls-primitive-tests.sh` → [t02-s02-rls.log](test-results/t02-s02-rls.log) | Pass（54/54） |
| S3 契约回归 | `scripts/storage/run-s3-provider-contract-tests.sh` → [t02-s02-s3-contract.log](test-results/t02-s02-s3-contract.log) | Pass（40/40） |
| X0 回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t02-s02-x0-regression.log](test-results/t02-s02-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`） |
| 治理检查 | `python3 scripts/ci/check-governance-config.py` → [t02-s02-governance.log](test-results/t02-s02-governance.log) | Pass（`result: PASS`） |

首跑记录：S02 聚焦测试与门禁回归通过；全量测试重跑后全绿。

## 3. 用例与断言证据

- **正常解析**（`User_tenant_context_factory_resolves_from_membership_and_rejects_forged_or_disabled_memberships`，`Requirement=CVNA-M2-T02-S02`）：Active Membership A 构建 `UserTenantContext`，`TenantId/UserId/MembershipId` 与 Membership 一致，权限含 `study.read`、不含 `member.manage`。
- **候选租户**：Header/Query/Body 任一候选等于 A 时正常解析；候选为 Tenant B（无有效 Membership）、候选互相冲突或非法 Guid 时抛出 `TENANT_TAMPERED`。
- **伪造 MembershipId**：随机 `MembershipId` 抛出 `FORGED_MEMBERSHIP`。
- **停用/无成员关系**：仅 Disabled Membership 抛出 `MEMBERSHIP_REQUIRED`。
- **伪造角色**：`Doctor` + `ForgedSuperRole` 解析权限与纯 `Doctor` 完全一致。

## 4. 结论与后续

- `CVNA-M2-T02-S02` 完成判据满足：TC-MT-007/008/009 基础防伪造路径通过，Header/Body/Query 伪造租户参数无效；全部门禁回归通过。
- 证据边界：本子任务覆盖应用层上下文工厂与单元级防伪造；HTTP 管道中间件集成与全量矩阵由 `T02-S03`/`T08`/`T10` 补充。
- 下一子任务：`CVNA-M2-T02-S03`（认证测试与证据）。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `src/modules/Identity/CloudVNA.Modules.Identity.Application/Authentication/UserTenantContextFactory.cs` | 91 | `b343e30a9e284cfe689804f72fc582e7d560cedfea162af58e31eb37a95afeaa` |
| `src/modules/Identity/CloudVNA.Modules.Identity.Application/Identity/IdentityModels.cs` | 73 | `27fafb05867e5def2776045caf1445cf11bd8ce25ee45a9ce0dfd815b241e8eb` |
| `tests/unit/CloudVNA.UnitTests/IdentityOidcTests.cs` | 197 | `ce0413d1acdf35ddf04664e5b2abc5f35665ecc91cc0418531f07cfd2ff38d2f` |
| `docs/verification/artifacts/m2/test-results/t02-s02-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m2/test-results/t02-s02-build.log` | 74 | `e8e459c1c253e698735e29904807c0c4e4630fc92fb343f1bc92018269032b11` |
| `docs/verification/artifacts/m2/test-results/t02-s02-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m2/test-results/t02-s02-unit-focused.log` | 5 | `b6797a910375b2aebbabe74e66035344af172354cd65cee572de6678e240bcee` |
| `docs/verification/artifacts/m2/test-results/t02-s02-unit-full.log` | 5 | `d2b276eacc5ef69f6d9605d64c62eb136b96456e84260513f2e2771bf94bcfc0` |
| `docs/verification/artifacts/m2/test-results/t02-s02-architecture.log` | 5 | `29644230a371170a5f70f10920864a7c0ca78b021acfd6148bc5ed628dc7e236` |
| `docs/verification/artifacts/m2/test-results/t02-s02-rls.log` | 18 | `fab77102629fb5542cf08100001083782d8c6cb40ce718139e216d6e10f9f94e` |
| `docs/verification/artifacts/m2/test-results/t02-s02-s3-contract.log` | 19 | `ad1ffe6959a3be8cab9282e2d5d6ea20af4a8325bf30afa4adfe6c47f30e68ad` |
| `docs/verification/artifacts/m2/test-results/t02-s02-x0-regression.log` | 32 | `a601a3a8058400a75cb7a083dd4ca64c4c1f5c15f7f0955eab78c0f6b66064f7` |
| `docs/verification/artifacts/m2/test-results/t02-s02-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

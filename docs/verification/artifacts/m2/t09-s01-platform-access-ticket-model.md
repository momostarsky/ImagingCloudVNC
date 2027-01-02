# CVNA-M2-T09-S01 PlatformTenantContext 审批工单模型证据

- 日期：2027-01-02
- 分支：`feat/m1-t05-s01-encryption-contracts`（工作区未提交）
- 任务定义：[08_里程碑子任务分解与依赖关系.md](../../../dev/08_里程碑子任务分解与依赖关系.md) `CVNA-M2-T09-S01`（PlatformTenantContext 审批工单模型：实现平台跨租户访问申请/审批工单与状态机；判据：无审批不可获得上下文、工单字段完整）
- 关联用例：`TC-MT-014`、`TC-MT-015`
- 依赖：`CVNA-M2-T01-S04`、`CVNA-M2-T02-S03` 已完成

## 1. 实现范围与设计

新增 [PlatformAccessTicket.cs](../../../../src/modules/Tenancy/CloudVNA.Modules.Tenancy.Domain/PlatformAccessTicket.cs)、[PlatformAccessServices.cs](../../../../src/modules/Tenancy/CloudVNA.Modules.Tenancy.Application/Platform/PlatformAccessServices.cs) 与持久化配置：

1. **工单模型**：`PlatformAccessTicket` 绑定目标 `TenantId`、申请人 `RequestedBy`、原因码（1–128）、权限集合（非空、去重排序）与 `ExpiresAt`（有效期 >0 且 ≤4 小时），初始 `Pending`，字段完整。
2. **状态机**：`Pending → Approved/Rejected`，`Approved → Revoked/Expired`；`Approve/Reject` 禁止 `Approver == Requester`（自批拒绝），非 `Pending` 或已过期拒绝；`Revoke` 仅允许 `Pending/Approved`；`Expire` 将已到期 `Approved` 置为 `Expired`。
3. **无审批不可获得上下文**：`PlatformAccessTicketService.VerifyAsync` 仅对 `Approved`、未过期、目标租户/操作人/审批人/权限全部匹配的工单返回 true；未审批、过期、撤销、拒绝、跨租户、权限越权均返回 false，`PlatformTenantContextResolver` 因此拒绝构造上下文。
4. **持久化**：新增 `PlatformAccessTicketConfiguration`（表 `tenancy.platform_access_ticket`，含状态/原因/权限/禁止自批 CHECK 与索引）、`EfPlatformAccessTicketStore`、`CloudVnaDbContext.PlatformAccessTickets`；迁移 `20270102093243_AddPlatformAccessTickets`（含租户 FK、RLS ENABLE+FORCE 与租户策略）。

## 2. 测试与验证结果

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁文件恢复 | `dotnet restore CloudVNA.sln --locked-mode` → [t09-s01-restore.log](test-results/t09-s01-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t09-s01-build.log](test-results/t09-s01-build.log) | Pass（`BUILD_EXIT=0`，0 Warning / 0 Error） |
| 代码格式 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t09-s01-format.log](test-results/t09-s01-format.log) | Pass（`FORMAT_EXIT=0`） |
| S01 聚焦单元测试 | `--filter "Requirement=CVNA-M2-T09-S01"` → [t09-s01-unit-focused.log](test-results/t09-s01-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `CloudVNA.UnitTests` → [t09-s01-unit-full.log](test-results/t09-s01-unit-full.log) | Pass（297/297） |
| 架构测试 | `CloudVNA.ArchitectureTests` → [t09-s01-architecture.log](test-results/t09-s01-architecture.log) | Pass（52/52） |
| RLS 集成回归 | `scripts/postgres/run-rls-primitive-tests.sh` → [t09-s01-rls.log](test-results/t09-s01-rls.log) | Pass（58/58） |
| S3 契约回归 | `scripts/storage/run-s3-provider-contract-tests.sh` → [t09-s01-s3-contract.log](test-results/t09-s01-s3-contract.log) | Pass（40/40） |
| X0 回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t09-s01-x0-regression.log](test-results/t09-s01-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`） |
| 治理检查 | `python3 scripts/ci/check-governance-config.py` → [t09-s01-governance.log](test-results/t09-s01-governance.log) | Pass（`result: PASS`） |

首跑记录：T09 新增迁移时同步了模型快照并通过 `has-pending-model-changes` 检查；RlsPrimitiveTests 新增平台角色测试后全量 58/58 通过，T09 四个子任务流水线首跑均一次通过（无新增缺陷）。

## 3. 用例与断言证据

- **字段与校验**（`Platform_access_ticket_enforces_state_machine_fields_independent_approval_and_expiry`，`Requirement=CVNA-M2-T09-S01`）：空租户/空 Id/空申请人/空原因/空权限抛 `ArgumentException`，有效期 5 小时抛 `ArgumentOutOfRangeException`；正常工单 `Pending`、权限去重排序为 `["certificate.read","certificate.rotate"]`、`ExpiresAt = RequestedAt + 30m`、`ApprovedBy == null`。
- **状态机与审批**：未审批时 `PlatformTenantContextResolver.ResolveAsync` 抛 `TenantContextResolutionException` 且 `VerifyAsync=false`；自批抛 `PlatformAccessDeniedException` 且状态保持 `Pending`；独立审批后 `Approved`、`ApprovedBy=Approver`、`ApprovedAt` 正确；重复审批拒绝；到期 `Expire` 后 `Expired`；`Revoke` 后 `Revoked`；`Reject` 后 `Rejected` 并记录 `DecisionReason`；过期申请审批拒绝并转 `Expired`。

## 4. 结论与后续

- `CVNA-M2-T09-S01` 完成判据满足：审批工单字段完整、状态机与禁止自批生效、无有效审批不可获得平台上下文。
- 证据边界：应用层与内存存储/真实 PG 迁移+RLS 验证；真实平台运维工单系统与外部审批流集成待后续环境，未伪造外部审批。
- 下一子任务：`CVNA-M2-T09-S02`（独立运维 DB 角色与最小权限）。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `src/modules/Tenancy/CloudVNA.Modules.Tenancy.Domain/PlatformAccessTicket.cs` | 149 | `74deaed79ed08632488f4f83da9dbd288f7492c270bf3b7c6e6955249ed0d651` |
| `src/modules/Tenancy/CloudVNA.Modules.Tenancy.Application/Platform/PlatformAccessServices.cs` | 406 | `9d7a037e6a8fedfb7e0e0a5acfdd14c8e19310a0a844166149232717c2d72ebc` |
| `src/modules/Tenancy/CloudVNA.Modules.Tenancy.Infrastructure/Persistence/Configurations/PlatformAccessTicketConfiguration.cs` | 50 | `6a2da00910e71d436817295e51627a4c4faabe95def6078955563a8311cf2021` |
| `src/infrastructure/CloudVNA.Infrastructure/Tenancy/EfPlatformAccessTicketStore.cs` | 33 | `91cc2ef091df86bf7977e6ef35451bbbef38cd176d5a22bbdcc5c6c8b4c0574e` |
| `tests/unit/CloudVNA.UnitTests/PlatformAccessTests.cs` | 330 | `11af33dfdb47324fc53f38a9b8c2d7ee44d27fe3cfd092be63b750e549a3f679` |
| `docs/verification/artifacts/m2/test-results/t09-s01-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m2/test-results/t09-s01-build.log` | 74 | `67b2bc1477c152e8ec928b9bc6c0a1c6c97995d0424842c8fd7d342c3188ac46` |
| `docs/verification/artifacts/m2/test-results/t09-s01-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m2/test-results/t09-s01-unit-focused.log` | 5 | `8c5260441b40bbcb6b9afb42f26b78713c0eb87aaeee8559ec4788f45a25d3fd` |
| `docs/verification/artifacts/m2/test-results/t09-s01-unit-full.log` | 5 | `f0a5714fcfaadfd3727d6399ccc14bad2777c77ee5359c65a265abd57c129783` |
| `docs/verification/artifacts/m2/test-results/t09-s01-architecture.log` | 5 | `29644230a371170a5f70f10920864a7c0ca78b021acfd6148bc5ed628dc7e236` |
| `docs/verification/artifacts/m2/test-results/t09-s01-rls.log` | 26 | `0d52360c4b82e48718b30916a86042641cce282be21a564f23a162642f57e75d` |
| `docs/verification/artifacts/m2/test-results/t09-s01-s3-contract.log` | 27 | `c687ef91ce371354d08240563ebe0514fbe16ee54d89b5c7847a377f31d9efed` |
| `docs/verification/artifacts/m2/test-results/t09-s01-x0-regression.log` | 32 | `23dfa3ef06d38aa25310284dfef386ee6ae28b35c2cd0ee653482e13ca8540e9` |
| `docs/verification/artifacts/m2/test-results/t09-s01-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

# CVNA-M2-T09-S03 双人审批与审计证据

- 日期：2027-01-02
- 分支：`feat/m1-t05-s01-encryption-contracts`（工作区未提交）
- 任务定义：[08_里程碑子任务分解与依赖关系.md](../../../dev/08_里程碑子任务分解与依赖关系.md) `CVNA-M2-T09-S03`（双人审批与审计：实现双人审批（防自批）与全量审计事件；判据：自批被拒、`TC-MT-014`/`015`/`SEC-009`/`018` 通过）
- 关联用例：`TC-MT-014`、`TC-MT-015`、`TC-SEC-009`、`TC-SEC-018`
- 依赖：`CVNA-M2-T09-S02` 已完成

## 1. 实现范围与设计

在 [PlatformAccessServices.cs](../../../../src/modules/Tenancy/CloudVNA.Modules.Tenancy.Application/Platform/PlatformAccessServices.cs) 与 [PlatformApprovalVerifier.cs](../../../../src/infrastructure/CloudVNA.Infrastructure/Tenancy/PlatformApprovalVerifier.cs) 实现：

1. **双人审批防自批**：申请/审批/拒绝均记录操作人与审批人；`ApproveAsync`/`RejectAsync` 与领域方法双重拒绝 `Approver == Requester`；`PlatformTenantContextResolver` 仍执行自审批拒绝与工单校验。
2. **受控上下文构造**：新增 `PlatformApprovalVerifier : IPlatformApprovalVerifier`，将 M0 `PlatformTenantContextResolver` 的校验请求映射到 `PlatformAccessTicketService.VerifyAsync`；源码静态规则断言 `new PlatformTenantContext` 仅存在于 `TenantContextResolvers.cs`，普通 HTTP/Worker 解析器无法产出平台上下文。
3. **全量审计事件**：`IPlatformAccessAuditSink` 记录每次 `ticket.request`/`ticket.approve`/`ticket.reject`/`ticket.revoke`/`context.verify` 的成功与拒绝；事件字段含时间、工单号、目标租户、操作人、审批人、动作、结果、原因码与 `SecurityAlert` 标记；拒绝尝试（自批、过期、撤销、目标/操作人/审批人不匹配、权限越权、无效工单）均写安全告警审计。
4. **安全绕过拒绝**：租户不匹配、过期/撤销/拒绝工单、权限升级、无效工单号均拒绝；普通用户上下文解析器仅产生 `UserTenantContext`。

## 2. 测试与验证结果

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁文件恢复 | `dotnet restore CloudVNA.sln --locked-mode` → [t09-s03-restore.log](test-results/t09-s03-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t09-s03-build.log](test-results/t09-s03-build.log) | Pass（`BUILD_EXIT=0`，0 Warning / 0 Error） |
| 代码格式 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t09-s03-format.log](test-results/t09-s03-format.log) | Pass（`FORMAT_EXIT=0`） |
| S03 聚焦单元测试 | `--filter "Requirement=CVNA-M2-T09-S03"` → [t09-s03-unit-focused.log](test-results/t09-s03-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `CloudVNA.UnitTests` → [t09-s03-unit-full.log](test-results/t09-s03-unit-full.log) | Pass（297/297） |
| 架构测试 | `CloudVNA.ArchitectureTests` → [t09-s03-architecture.log](test-results/t09-s03-architecture.log) | Pass（52/52） |
| RLS 集成回归（含平台角色用例） | `scripts/postgres/run-rls-primitive-tests.sh` → [t09-s03-rls.log](test-results/t09-s03-rls.log) | Pass（58/58） |
| S3 契约回归 | `scripts/storage/run-s3-provider-contract-tests.sh` → [t09-s03-s3-contract.log](test-results/t09-s03-s3-contract.log) | Pass（40/40） |
| X0 回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t09-s03-x0-regression.log](test-results/t09-s03-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`） |
| 治理检查 | `python3 scripts/ci/check-governance-config.py` → [t09-s03-governance.log](test-results/t09-s03-governance.log) | Pass（`result: PASS`） |

## 3. 用例与断言证据

- **合法双人审批**（`Platform_approval_enforces_dual_control_binding_and_writes_complete_audit_for_every_attempt`，`Requirement=CVNA-M2-T09-S03`）：独立审批后 `PlatformTenantContextResolver.ResolveAsync` 返回 `Platform` 上下文，`TenantId`/`OperatorUserId`/`ApprovalTicketId`/`ApproverUserId`/权限与工单一致。
- **拒绝矩阵**：目标租户切换 B、操作人替换、权限升级为 `certificate.revoke`、审批人替换、无效工单号、过期（31 分钟后）、撤销工单均抛 `TenantContextResolutionException`；自批审批/拒绝抛 `PlatformAccessDeniedException`；过期后工单状态转 `Expired`。
- **审计完整性**：事件总数 ≥16，包含 `ticket.request`/`ticket.approve`/`context.verify` 成功事件，以及 `SELF_APPROVAL_DENIED`/`TICKET_EXPIRED`/`TICKET_REVOKED`/`OPERATOR_MISMATCH`/`PERMISSION_NOT_GRANTED`/`APPROVER_MISMATCH`/`TICKET_NOT_FOUND` 拒绝事件且 `SecurityAlert=true`；所有事件目标租户非空、动作与原因码非空、时间不早于基准时间。
- **工厂白名单**：扫描 `src/` 全部 `.cs`，`new PlatformTenantContext` 仅出现在 `src/infrastructure/CloudVNA.Infrastructure/Tenancy/TenantContextResolvers.cs`；普通 `HttpTenantContextResolver` 产出 `UserTenantContext` 而非平台上下文。

## 4. 结论与后续

- `CVNA-M2-T09-S03` 完成判据满足：双人审批与防自批生效，平台上下文受控构造，成功/拒绝尝试全量写审计，绕过尝试 100% 拒绝并带安全告警。
- 证据边界：应用层审计 sink 为内存实现，真实数据库 append-only 审计表接入与生产告警通道联调需部署环境验证；外部审批流/工单系统未接入，未伪造外部审计。
- 下一子任务：`CVNA-M2-T09-S04`（审批/权限测试与证据）。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `src/modules/Tenancy/CloudVNA.Modules.Tenancy.Application/Platform/PlatformAccessServices.cs` | 406 | `9d7a037e6a8fedfb7e0e0a5acfdd14c8e19310a0a844166149232717c2d72ebc` |
| `src/infrastructure/CloudVNA.Infrastructure/Tenancy/PlatformApprovalVerifier.cs` | 28 | `0c48dfa5a6a7747b05828359c589d48ada26f3d872d6b6c6d24204f45542b185` |
| `tests/unit/CloudVNA.UnitTests/PlatformAccessTests.cs` | 330 | `11af33dfdb47324fc53f38a9b8c2d7ee44d27fe3cfd092be63b750e549a3f679` |
| `docs/verification/artifacts/m2/test-results/t09-s03-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m2/test-results/t09-s03-build.log` | 74 | `4a1f8fc75e3958cc80208422531c835df2d9282cfeb70290b4c13463b97b7877` |
| `docs/verification/artifacts/m2/test-results/t09-s03-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m2/test-results/t09-s03-unit-focused.log` | 5 | `3c06efabb3cdffe8cdcc404791f25686d248b3184b10ed568caf7b67efe02e4a` |
| `docs/verification/artifacts/m2/test-results/t09-s03-unit-full.log` | 5 | `3482c019fd55d0914d6e25ad7ad520cbe5f2d397a3a51cc7e7e777b4149a4d75` |
| `docs/verification/artifacts/m2/test-results/t09-s03-architecture.log` | 5 | `83ace7648e2142a4a09d0b9b09154d1ae531072dc78509fece0149af81b49150` |
| `docs/verification/artifacts/m2/test-results/t09-s03-rls.log` | 26 | `da09e204e67026e26f318cc7c18c29534f42d8b2ba7ae058e1193bf93eded299` |
| `docs/verification/artifacts/m2/test-results/t09-s03-s3-contract.log` | 27 | `efea073e8ca9d817d46e32ba67757a7e0dfaa947395bdeedcac05fffe603adba` |
| `docs/verification/artifacts/m2/test-results/t09-s03-x0-regression.log` | 32 | `e6a15de102f4e77f9f9155b424a1c656c2ece4ac33b2b4933d8470449793b36a` |
| `docs/verification/artifacts/m2/test-results/t09-s03-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

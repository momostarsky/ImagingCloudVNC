# CVNA-M0-T04-S01 证据：分型租户上下文接口与 Fail-Closed 契约

## 1. 元数据

| 字段 | 值 |
| --- | --- |
| 需求编号 | `CVNA-M0-T04-S01` |
| 所属主任务 | `CVNA-M0-T04`（分型上下文与拦截器） |
| 架构基线 | `CVNA-ARCH-1.2.1` |
| 取证日期（UTC） | `2026-12-29T13:07:45Z` |
| 取证基态 | `eaf4b31527a082aa4cffebb430941bbe41f79797`（`CVNA-M0-T03-S04` 提交）+ 本子任务工作树变更 |
| 验收判据 | 接口评审通过；无上下文访问约束明确 |
| 直接前置 | `CVNA-M0-T03-S04`（迁移回归与 X0 证据链接汇总，已完成） |
| 生产代码变更 | 新增 300 行（`ITenantContext.cs` 89 行 + `TenantContextModels.cs` 211 行，未修改既有生产文件；≤ `docs/dev/08`/`docs/dev/03` 的 300 行上限） |
| 个人开发者签署 | `Hansen`（个人开发者自评，无独立复核人；本证据不冒签任何其他角色） |

## 2. 产物清单与 SHA-256

| 产物 | SHA-256 |
| --- | --- |
| `src/modules/BuildingBlocks/CloudVNA.Modules.BuildingBlocks.Domain/ITenantContext.cs` | `7076835161d6072ace4f62232d7e47cb211693d4328103a8eaeca805136a7b7b` |
| `src/modules/BuildingBlocks/CloudVNA.Modules.BuildingBlocks.Domain/TenantContextModels.cs` | `ab8c08202e58972732efe22f2e5da58efb5a040ffb0ae306963cc30226bc18fe` |
| `docs/verification/artifacts/m0/test-results/t04-s01-restore.log` | `40d104602671164ab3958225da3e1c8cabd55f0251d6df6bc911d9d5a24f44ce` |
| `docs/verification/artifacts/m0/test-results/t04-s01-build.log` | `fce607580e2ce8505d5aee3e825818d729574f72a80ea0c3f3284c875ea0d3f0` |
| `docs/verification/artifacts/m0/test-results/t04-s01-architecture-regression.trx` | `f92a252550b41a01acbe55dcdbf750a3d8c4d65cc202b86a513d04ceaff70bbf` |
| `docs/verification/artifacts/m0/test-results/t04-s01-architecture-regression.log` | `6d4d1aa739e89cc21cfbbafa0469c9d0233e79dd378f538e2be723c306ddef02` |

## 3. 接口设计与评审

### 3.1 三大接口与具体上下文映射

`ITenantContext` 定义于 `ITenantContext.cs`（`CloudVNA.Modules.BuildingBlocks.Domain`），统一暴露 `TenantId`、`Kind`（`User`/`System`/`Platform`）、`PrincipalType`（`User`/`Gateway`/`SystemJob`/`Platform` 稳定审计标识）与不可变 `Permissions`；三类子接口及 `TenantContextModels.cs` 中的具体 `sealed record` 与其一一对应：

| 接口 | 具体类型 | Kind / PrincipalType | 必填与可选字段 | 构造期校验 | 评审结论 |
| --- | --- | --- | --- | --- | --- |
| `IUserTenantContext` | `UserTenantContext` | `User` / `User` | 必填 `TenantId`、`UserId`、`MembershipId`、`Permissions`；可选 `GatewayId` | Tenant/User/Membership 非空 Guid；`GatewayId` 传入时不得为空 Guid；权限集合非空校验（逐项）并冻结 | **通过** |
| `ISystemTenantContext` | `GatewayTenantContext` | `System` / `Gateway` | 必填 `TenantId`、`GatewayId`、`CredentialId`、`CertificateSha256`、`Permissions` | Tenant/Gateway/Credential 非空 Guid；证书指纹必须为 64 位十六进制并规范化为小写；权限冻结；`UserId` 恒为 `null` | **通过** |
| `ISystemTenantContext` | `SystemJobTenantContext` | `System` / `SystemJob` | 必填 `TenantId`；可选 `JobId`、`SourceEventId`、`GatewayId`、`Permissions` | 仅强制 `TenantId` 非空；所有可选 Guid 传入时不得为空；权限缺失时为空 `FrozenSet`，传入时逐项校验并冻结；`UserId` 恒为 `null` | **通过** |
| `IPlatformTenantContext` | `PlatformTenantContext` | `Platform` / `Platform` | 必填 `TenantId`（单一目标租户）、`OperatorUserId`、`ApprovalTicketId`、`ReasonCode`、`Permissions`；可选 `ApproverUserId` | Tenant/Operator 非空 Guid；审批工单与原因码非空白；`ApproverUserId` 传入时不得为空且不得等于 `OperatorUserId`（禁止自审批）；权限冻结 | **通过** |

- `ISystemTenantContext` 显式声明 `Guid? UserId { get; }`，两个具体系统上下文均实现为 `null`，从类型契约上防止机器主体/后台任务伪造用户身份；Gateway 特有字段（`GatewayId`/`CredentialId`/`CertificateSha256`）只在具体类型 `GatewayTenantContext` 暴露，SystemJob 特有字段也在具体类型上，避免把无关凭据字段带入通用接口。
- `IPlatformTenantContext` 仅表示“单一目标租户受控运维”，不提供跨租户查询能力，也不表示绕过 RLS/审计；S02 的普通 HTTP/Worker 中间件不得自动构造该上下文。

### 3.2 Fail-Closed 约定（无上下文访问约束）

| 约束 | 契约落实 | 评审结论 |
| --- | --- | --- |
| 缺少上下文必须拒绝执行 | `TenantContextGuard.Require(ITenantContext? context)` 在 `null` 时抛出 `TenantContextMissingException`（继承 `InvalidOperationException`），消息明确“缺少经过认证的租户上下文，已按 fail-closed 约定拒绝执行” | **明确** |
| 禁止回退 | 不回退到 `Guid.Empty`、默认租户或 `PlatformTenantContext`；不允许以“系统/平台”兜底；访问租户数据与租户用例前必须调用 `TenantContextGuard.Require`，S02 的 DbContext 拦截器亦须以缺失上下文拒绝执行为前提 | **明确** |
| `tenantId` 来源不可伪造 | `TenantId` 只能来自服务端认证与归属校验结果；Header/Body/Query/URL 声明的 `tenantId` 不得单独决定租户；该约束写入 `ITenantContext` XML 契约并由 S02 解析器/拦截器强制执行 | **明确** |
| 非法构造拒绝 | 空 Guid 字段在构造期抛 `ArgumentException`；空白权限点、空白审批工单/原因码、非法 SHA-256 指纹均抛 `ArgumentException`；不允许生成带无效字段的上下文对象 | **明确** |
| 权限不可变快照 | `FreezePermissions` 使用 `HashSet<string>(StringComparer.Ordinal)` 去重后 `ToFrozenSet(StringComparer.Ordinal)`；调用方后续修改原集合不影响上下文；权限为空的系统任务仅得到空集合，不表示授权放行 | **明确** |
| 平台上下文受控 | `PlatformTenantContext` 必须携带 `ApprovalTicketId` 与 `ReasonCode` 且禁止自审批；普通中间件永不自动构造；仍受 `TenantId` 对应 RLS 策略与审计约束 | **明确** |

### 3.3 文档术语映射说明

| 来源口径 | 名称 | 本子任务实现 |
| --- | --- | --- |
| PRD §5.1、`CloudVNA_MultiTenant_Implementation_Plan_V1.2.0.md` §3.1 | `UserTenantContext` | 具体类型 `UserTenantContext`，实现 `IUserTenantContext` |
| 同上 | `GatewayTenantContext` | 具体类型 `GatewayTenantContext`，实现 `ISystemTenantContext` |
| 同上 | `SystemJobTenantContext`（后台任务） | 具体类型 `SystemJobTenantContext`，实现 `ISystemTenantContext` |
| 同上 | `PlatformTenantContext` | 具体类型 `PlatformTenantContext`，实现 `IPlatformTenantContext` |
| `docs/dev/08` `CVNA-M0-T04-S01` | User / System / Platform 三类上下文接口 | `IUserTenantContext` / `ISystemTenantContext` / `IPlatformTenantContext` |
| `docs/dev/03` D-CODE（旧称） | `MachineTenantContext` | 不新增该旧名类型；由 `ISystemTenantContext` 及 `GatewayTenantContext`/`SystemJobTenantContext` 覆盖，文档口径差异在本证据记录，不改写既有规范 |

### 3.4 接口评审记录（个人开发者模式）

| 评审项 | 结果 | 说明 |
| --- | --- | --- |
| 三类接口职责与字段边界 | 通过 | User/System/Platform 分离；Gateway/SystemJob 同属 System 但保留具体主体类型标识与专属字段 |
| 系统主体不伪造用户 | 通过 | 两个系统具体类型 `UserId` 均为 `null`；`ISystemTenantContext` 显式暴露只读 `UserId` |
| 证书/审批/空值校验 | 通过 | SHA-256 64 位 hex 校验并规范化；自审批被拒绝；空 Guid/空白文本/空权限项被拒绝 |
| 不变性与 fail-closed 访问约束 | 通过 | FrozenSet 权限快照；`TenantContextMissingException` + `TenantContextGuard.Require` 统一拒绝缺失上下文 |
| 分层与范围纪律 | 通过 | 仅修改 `BuildingBlocks.Domain`（零 PackageReference/FrameworkReference），未新增项目/引用/迁移，未提前实现 S02/S03 内容 |
| 评审方式 | 个人开发者自评 | `Hansen`；无独立复核人 |

## 4. 实测结果与验收判据对照

| 验收判据/门禁 | 实测证据 | 结论 |
| --- | --- | --- |
| 生产代码规模 ≤300 行 | `wc -l`：`ITenantContext.cs` 89 行 + `TenantContextModels.cs` 211 行 = **300 行**；未修改既有生产文件 | **Pass** |
| 锁定还原 | `dotnet restore CloudVNA.sln --locked-mode`：`All projects are up-to-date for restore.`（`t04-s01-restore.log`） | **Pass** |
| Release 全解决方案构建 | `dotnet build CloudVNA.sln -c Release --no-restore -v minimal`：`0 Warning(s) / 0 Error(s)`（`t04-s01-build.log`） | **Pass** |
| 架构回归 | `CloudVNA.ArchitectureTests`：`48/48 Passed`（`t04-s01-architecture-regression.trx/.log`） | **Pass** |
| 接口评审通过 | §3.1–§3.4 设计/字段/校验/术语映射评审表；源文件 SHA-256 已归档 | **Pass** |
| 无上下文访问约束明确 | §3.2 fail-closed 矩阵（缺失上下文拒绝、禁止回退、tenantId 不可由 Header/Body 决定、非法构造拒绝、权限快照、平台受控）；由 `TenantContextGuard` 与 XML 契约显式承载 | **Pass** |

> 本子任务为接口与契约定义：契约编译、架构门禁与接口评审已通过；上下文构造运行时边界用例及 `TC-MT-003`–`TC-MT-005` 拦截器/原语测试属 `CVNA-M0-T04-S02`/`S03` 范围，本证据不提前宣称完成。

## 5. 复现命令

```bash
# 1) 锁定还原与 Release 构建（归档日志）
dotnet restore CloudVNA.sln --locked-mode | tee docs/verification/artifacts/m0/test-results/t04-s01-restore.log
dotnet build CloudVNA.sln -c Release --no-restore -v minimal | tee docs/verification/artifacts/m0/test-results/t04-s01-build.log

# 2) 生产代码行数核对（≤300 行）
wc -l \
  src/modules/BuildingBlocks/CloudVNA.Modules.BuildingBlocks.Domain/ITenantContext.cs \
  src/modules/BuildingBlocks/CloudVNA.Modules.BuildingBlocks.Domain/TenantContextModels.cs

# 3) 架构回归
dotnet test tests/architecture/CloudVNA.ArchitectureTests/CloudVNA.ArchitectureTests.csproj \
  -c Release --no-build \
  --logger "trx;LogFileName=t04-s01-architecture-regression.trx" \
  --results-directory "$PWD/docs/verification/artifacts/m0/test-results"

# 4) 复算产物哈希
sha256sum \
  src/modules/BuildingBlocks/CloudVNA.Modules.BuildingBlocks.Domain/ITenantContext.cs \
  src/modules/BuildingBlocks/CloudVNA.Modules.BuildingBlocks.Domain/TenantContextModels.cs \
  docs/verification/artifacts/m0/test-results/t04-s01-restore.log \
  docs/verification/artifacts/m0/test-results/t04-s01-build.log \
  docs/verification/artifacts/m0/test-results/t04-s01-architecture-regression.trx \
  docs/verification/artifacts/m0/test-results/t04-s01-architecture-regression.log
```

## 6. 范围边界声明

- 本证据仅覆盖 `CVNA-M0-T04-S01`：分型租户上下文接口（`ITenantContext`/`IUserTenantContext`/`ISystemTenantContext`/`IPlatformTenantContext`）、四个具体上下文模型及 fail-closed 守卫/异常契约。
- **未**声明或完成：`CVNA-M0-T04-S02`（HTTP/Worker/Platform 上下文解析器、`tenantId` Header/Body 防伪造接线、DbContext 拦截器、EF 全局过滤器与 `SaveChanges` 写拦截器）、`CVNA-M0-T04-S03`（`TC-MT-003`–`TC-MT-005` 原语测试与证据）；`CVNA-M0-T04` 父任务仍为 `进行中`/`0%`（仅 S01 Done，AND roll-up 未达成）。
- `X0` 仍为 `未启动`；本证据不构成 `X0` 准出结论，也不改变 `m0-gate-review.md` 的未预填状态。
- 未新增测试项目、NuGet 包引用、数据库迁移或业务功能代码；所有验证使用本机工作树与既有架构测试项目，未触碰共享/生产数据库。

## 7. 个人开发者评审结论

| 项目 | 结果 |
|---|---|
| `CVNA-M0-T04-S01` 子任务评审 | `Pass`（个人开发者自评，`Hansen`） |
| 评审日期 | `2026-12-29` |
| 复核方式 | 接口/契约源码逐项评审、`--locked-mode` 还原与全解决方案 Release 构建（0 Warning/0 Error）、生产代码行数统计（300/300）、48/48 架构回归、产物 SHA-256 核验 |
| 备注 | 接口评审通过且无上下文访问约束明确；`CVNA-M0-T03-S04` 前置已完成；`CVNA-M0-T04` 仅 `S01` 完成，父任务 `进行中`/`0%`；`X0` 保持 `未启动`。 |

**签署（个人开发者模式）**：`Hansen` ｜ 结论：`Pass`（`CVNA-M0-T04-S01` 范围） ｜ UTC 日期：`2026-12-29` ｜ 自评声明：个人开发者自评，无独立复核人；不含虚构复核人或代签。

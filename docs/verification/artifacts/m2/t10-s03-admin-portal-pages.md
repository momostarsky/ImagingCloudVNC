# CVNA-M2-T10-S03 管理基础页面与权限校验证据

- 日期：2027-01-02
- 分支：`feat/m1-t05-s01-encryption-contracts`（工作区未提交）
- 任务定义：[08_里程碑子任务分解与依赖关系.md](../../../dev/08_里程碑子任务分解与依赖关系.md) `CVNA-M2-T10-S03`（管理基础页实现：实现成员/Gateway/证书管理基础页面与权限校验；判据：页面仅授权角色可见，跨租户访问 404）
- 关联用例：`TC-MT-016`、`TC-MT-019`、`TC-SEC-009`
- 依赖：`CVNA-M2-T10-S02` 已完成

## 1. 实现范围与设计

1. **数据服务**：[AdminPortalService.cs](../../../../src/infrastructure/CloudVNA.Infrastructure/Admin/AdminPortalService.cs) 实现 `IAdminPortalQuery`，成员/Gateway/证书查询分别要求 `member.read`/`gateway.read`/`certificate.read` 权限（缺失抛 `AdminPortalAuthorizationException` 403）；所有查询强制 `TenantId == context.TenantId`，跨租户资源详情返回 null；`GetCapabilities` 返回 `member.manage`/`gateway.manage`/`certificate.issue`/`certificate.revoke` 能力标志。
2. **Razor Pages**：新增 [Members.cshtml](../../../../src/hosts/CloudVNA.ApiHost/Pages/Admin/Members.cshtml)（含详情 `?id=` 路由）、[Gateways.cshtml](../../../../src/hosts/CloudVNA.ApiHost/Pages/Admin/Gateways.cshtml)、[Certificates.cshtml](../../../../src/hosts/CloudVNA.ApiHost/Pages/Admin/Certificates.cshtml) 及对应 PageModel；`Program.cs` 注册 Razor Pages、`CloudVnaDbContext`、`TenantContextAccessor` 与 `AdminPortalService`。
3. **授权与 404 语义**：无认证上下文 `Forbid`（403）；无读权限 `Forbid`（403）；同租户资源详情返回 `PageResult`；跨租户或不存在的资源详情统一 `NotFoundResult`（404），不泄露存在性；操作按钮仅在 `Capabilities` 允许时渲染，且 POST 处理器（Disable/Pause/Revoke）独立校验权限，前端隐藏不代替服务端鉴权。
4. **组合根边界**：`ApiHost` 新增 `CloudVNA.Infrastructure` 引用承载管理查询服务，未新增模块直接引用，保持 Host 组合根模块映射（架构测试 52/52 通过）。

## 2. 测试与验证结果

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁文件恢复 | `dotnet restore CloudVNA.sln --locked-mode` → [t10-s03-restore.log](test-results/t10-s03-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t10-s03-build.log](test-results/t10-s03-build.log) | Pass（`BUILD_EXIT=0`，0 Warning / 0 Error） |
| 代码格式 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t10-s03-format.log](test-results/t10-s03-format.log) | Pass（`FORMAT_EXIT=0`） |
| S03 聚焦单元测试 | `--filter "Requirement=CVNA-M2-T10-S03"` → [t10-s03-unit-focused.log](test-results/t10-s03-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `CloudVNA.UnitTests` → [t10-s03-unit-full.log](test-results/t10-s03-unit-full.log) | Pass（302/302） |
| 架构测试 | `CloudVNA.ArchitectureTests` → [t10-s03-architecture.log](test-results/t10-s03-architecture.log) | Pass（52/52） |
| RLS 集成回归 | `scripts/postgres/run-rls-primitive-tests.sh` → [t10-s03-rls.log](test-results/t10-s03-rls.log) | Pass（58/58） |
| S3 契约回归 | `scripts/storage/run-s3-provider-contract-tests.sh` → [t10-s03-s3-contract.log](test-results/t10-s03-s3-contract.log) | Pass（40/40） |
| X0 回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t10-s03-x0-regression.log](test-results/t10-s03-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`） |
| 治理检查 | `python3 scripts/ci/check-governance-config.py` → [t10-s03-governance.log](test-results/t10-s03-governance.log) | Pass（`result: PASS`） |

## 3. 用例与断言证据

- **授权可见性**（`Admin_pages_are_visible_only_to_authorized_roles_and_cross_tenant_resources_return_not_found`，`Requirement=CVNA-M2-T10-S03`）：`HospitalAdmin` 访问三页均返回 `PageResult`，成员列表 1 条，能力标志四项全 true；`Doctor` 访问三页均返回 `ForbidResult`，POST Disable/Pause/Revoke 处理器均 `ForbidResult`；无认证上下文访问返回 `ForbidResult`。
- **跨租户 404**：同租户成员/Gateway/证书详情返回 `PageResult`；跨租户 `MemberB`/`GatewayB`/`CertB` 详情均返回 `NotFoundResult`。
- **按钮隐藏静态断言**：三个 `.cshtml` 页面均包含 `Model.Capabilities.` 条件渲染管理按钮；POST 处理器独立检查 `CanManageMembers`/`CanManageGateways`/`CanRevokeCertificates`。

## 4. 结论与后续

- `CVNA-M2-T10-S03` 完成判据满足：成员/Gateway/证书管理基础页面仅授权角色可见，跨租户访问统一 404，操作按钮按 RBAC 隐藏且服务端独立鉴权。
- 证据边界：页面模型与权限语义通过单元测试验证；真实浏览器登录态/OIDC BFF 中间件接入与端到端渲染属后续 API 认证集成任务，未伪造浏览器联调结果。
- 下一子任务：`CVNA-M2-T10-S04`（威胁模型文档）。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `src/infrastructure/CloudVNA.Infrastructure/Admin/AdminPortalService.cs` | 182 | `8c813589e99c3e3175eb3bc95dd9bc60eebd22afc2cbb1c5c8034a59755e74dc` |
| `src/hosts/CloudVNA.ApiHost/Pages/Admin/Members.cshtml` | 45 | `3ae3b01dd7cfbafb29d4a0a727cd5b980c1105a08093c637468d05e2fd612a14` |
| `src/hosts/CloudVNA.ApiHost/Pages/Admin/Gateways.cshtml` | 44 | `4e4260384a6ea9b0e7544a913dfe7d34c092d61ae97004f2017e1545d4940b8c` |
| `src/hosts/CloudVNA.ApiHost/Pages/Admin/Certificates.cshtml` | 47 | `0ed0e05fc1df331c9206159a9d2d660953fd31b40cd98c35bc6662a486eb184b` |
| `src/hosts/CloudVNA.ApiHost/Pages/Admin/Members.cshtml.cs` | 51 | `51f5631fc1747f066c964070f8d9727a62b7990a1e22f7ff99c7411ad428885f` |
| `src/hosts/CloudVNA.ApiHost/Pages/Admin/Gateways.cshtml.cs` | 51 | `60be1ea492eb3abad5d2604d63eeafc8197db5c292feb3f8f37cb34899af79f1` |
| `src/hosts/CloudVNA.ApiHost/Pages/Admin/Certificates.cshtml.cs` | 51 | `15acabe485d06cb15161098b1b21a034471ca441648062f7f0395b089d5ea220` |
| `src/hosts/CloudVNA.ApiHost/Program.cs` | 17 | `949e11ae3ba70821cba87ea7d1932da378737f262f8aa64569bc15d65d46e7ad` |
| `tests/unit/CloudVNA.UnitTests/AdminPortalTests.cs` | 183 | `c646ca51e361a2079513ec20279271455626d3bbf279bd23e9e06216d3ec1451` |
| `docs/verification/artifacts/m2/test-results/t10-s03-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m2/test-results/t10-s03-build.log` | 74 | `b4f839518f0505458930b0f0addbf26800f65e79df5ceb53d554f52289732234` |
| `docs/verification/artifacts/m2/test-results/t10-s03-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m2/test-results/t10-s03-unit-focused.log` | 5 | `f9983d581e06f91f3ccdf299dd30e7433cf90ea29cf21a848812f76967720023` |
| `docs/verification/artifacts/m2/test-results/t10-s03-unit-full.log` | 5 | `baee740013b19137f5a25adf1986f857e4e062bd0ed316675dde362bf62e8b70` |
| `docs/verification/artifacts/m2/test-results/t10-s03-architecture.log` | 5 | `0c3de343a8eb30655e61aa04965a5738b8b1970a97d56145a159d8375c328b33` |
| `docs/verification/artifacts/m2/test-results/t10-s03-rls.log` | 26 | `7d8a3f530998478795fe3a0ad07485225009e8e132946c16552603597344dd88` |
| `docs/verification/artifacts/m2/test-results/t10-s03-s3-contract.log` | 27 | `ffbcbb1adeb707d5fdb03c7ffaa10dd63164b5bdaec442a718f78b1cee3292e9` |
| `docs/verification/artifacts/m2/test-results/t10-s03-x0-regression.log` | 32 | `59d354474996ed7a2be8f8dd0c8c8bd82b4642d5d8dbd9345af56f2241a7699f` |
| `docs/verification/artifacts/m2/test-results/t10-s03-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

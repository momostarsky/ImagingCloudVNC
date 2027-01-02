# CVNA-M2-T02-S03 认证测试与证据

- 日期：2027-01-02
- 分支：`feat/m1-t05-s01-encryption-contracts`（工作区未提交）
- 任务定义：[08_里程碑子任务分解与依赖关系.md](../../../dev/08_里程碑子任务分解与依赖关系.md) `CVNA-M2-T02-S03`（认证测试与证据：执行 OIDC/上下文集成测试并归档；判据：测试全绿且日志无令牌明文）
- 关联用例：`TC-MT-009`（OIDC 登录、Membership 解析与伪造拒绝）、`TC-MT-007`/`TC-MT-008` 认证链路基础
- 依赖：`CVNA-M2-T02-S02` 已完成

## 1. 实现范围与设计

新增 [IdentityAuthenticationService.cs](../../../../src/modules/Identity/CloudVNA.Modules.Identity.Application/Authentication/IdentityAuthenticationService.cs)：编排“验签 → 查询 Membership 目录 → 构建 `UserTenantContext`”完整认证链路；成功与拒绝事件通过 `IAuthenticationEventSink` 记录，仅包含时间、结果、原因码、UserId/TenantId/MembershipId，不含令牌原文、签名或声明载荷。认证测试在 [IdentityOidcTests.cs](../../../../tests/unit/CloudVNA.UnitTests/IdentityOidcTests.cs) 以本地 OIDC 等价提供方 + 内存目录端到端执行。

## 2. 测试与验证结果

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁文件恢复 | `dotnet restore CloudVNA.sln --locked-mode` → [t02-s03-restore.log](test-results/t02-s03-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t02-s03-build.log](test-results/t02-s03-build.log) | Pass（`BUILD_EXIT=0`，0 Warning / 0 Error） |
| 代码格式 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t02-s03-format.log](test-results/t02-s03-format.log) | Pass（`FORMAT_EXIT=0`） |
| S03 聚焦单元测试 | `--filter "Requirement=CVNA-M2-T02-S03"` → [t02-s03-unit-focused.log](test-results/t02-s03-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `CloudVNA.UnitTests` → [t02-s03-unit-full.log](test-results/t02-s03-unit-full.log) | Pass（272/272） |
| 架构测试 | `CloudVNA.ArchitectureTests` → [t02-s03-architecture.log](test-results/t02-s03-architecture.log) | Pass（52/52） |
| RLS 集成回归 | `scripts/postgres/run-rls-primitive-tests.sh` → [t02-s03-rls.log](test-results/t02-s03-rls.log) | Pass（54/54） |
| S3 契约回归 | `scripts/storage/run-s3-provider-contract-tests.sh` → [t02-s03-s3-contract.log](test-results/t02-s03-s3-contract.log) | Pass（40/40） |
| X0 回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t02-s03-x0-regression.log](test-results/t02-s03-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`） |
| 治理检查 | `python3 scripts/ci/check-governance-config.py` → [t02-s03-governance.log](test-results/t02-s03-governance.log) | Pass（`result: PASS`） |

首跑记录：S03 聚焦测试首次执行通过；全量回归全绿。

## 3. 用例与断言证据

- **端到端认证**（`Identity_authentication_service_authenticates_end_to_end_without_logging_token_plaintext`，`Requirement=CVNA-M2-T02-S03`）：合法令牌经本地 IdP 签发与验签后返回 `UserTenantContext`（Tenant A、Membership A、含 `study.download`）；伪造 Header tenantId=Tenant B 被拒绝且错误码 `TENANT_TAMPERED`；过期令牌拒绝 `INVALID_TOKEN`；无 Membership 用户拒绝 `MEMBERSHIP_REQUIRED`。
- **日志/异常无令牌明文**：序列化全部认证事件与异常消息后断言不包含有效/过期令牌原文及签名片段（`DoesNotContain` 3 类 × 多条路径）；事件仅记录 `AUTHENTICATED`/`TENANT_TAMPERED` 等原因码。
- **拒绝事件留痕**：成功与拒绝事件均写入 `InMemoryAuthenticationEventSink`，验证非空并含预期结果码。

## 4. 结论与后续

- `CVNA-M2-T02-S03` 完成判据满足：OIDC/上下文集成测试全绿、事件与异常日志均无令牌明文；父任务 `CVNA-M2-T02` 三子任务全部 `Done`，按全量 AND roll-up 记为 `Done`/`100%`。
- 证据边界：本地 OIDC 等价测试提供方与内存 Membership 目录；真实 Keycloak 容器/生产 IdP 与数据库 Membership 查询适配由后续环境验证补充。
- 下一子任务：`CVNA-M2-T03-S01`（角色/成员变更缓存失效）。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `src/modules/Identity/CloudVNA.Modules.Identity.Application/Authentication/IdentityAuthenticationService.cs` | 63 | `aa392e191c4a5173d8b9397a482252642b0655b3471f30f7c96fa360cda320c7` |
| `src/modules/Identity/CloudVNA.Modules.Identity.Application/Authentication/UserTenantContextFactory.cs` | 91 | `b343e30a9e284cfe689804f72fc582e7d560cedfea162af58e31eb37a95afeaa` |
| `src/modules/Identity/CloudVNA.Modules.Identity.Application/Oidc/OidcJwtValidator.cs` | 285 | `b2b1a8e73855635063e6b32fded264743a9e5c32b8ca7946dd63395f6d75ddaf` |
| `src/modules/Identity/CloudVNA.Modules.Identity.Application/Oidc/LocalOidcTestProvider.cs` | 103 | `8d1af2b52ddf0755f5e195314d0ef07cff2d7b4baf8a4557a381aa7899e85edf` |
| `src/modules/Identity/CloudVNA.Modules.Identity.Application/Identity/IdentityModels.cs` | 73 | `27fafb05867e5def2776045caf1445cf11bd8ce25ee45a9ce0dfd815b241e8eb` |
| `tests/unit/CloudVNA.UnitTests/IdentityOidcTests.cs` | 197 | `ce0413d1acdf35ddf04664e5b2abc5f35665ecc91cc0418531f07cfd2ff38d2f` |
| `docs/verification/artifacts/m2/test-results/t02-s03-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m2/test-results/t02-s03-build.log` | 74 | `ac7cc6933f4cf96411d05c53c25497a0ee17ffc266e8835ca64f64db11fbf9a6` |
| `docs/verification/artifacts/m2/test-results/t02-s03-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m2/test-results/t02-s03-unit-focused.log` | 5 | `03d2e8e9b31d8dfacf9e982de0886a0865f99541a6d4d5072a7102c06e39e8ad` |
| `docs/verification/artifacts/m2/test-results/t02-s03-unit-full.log` | 5 | `ab5cdf776f52c47c73124f16ed4fbeec9856b40f7ea1b5c0dc4eb46bcc8bf7be` |
| `docs/verification/artifacts/m2/test-results/t02-s03-architecture.log` | 5 | `6c73df6c63f82da955b6922e14d5ef5fd7704cb18975fe59e9b1a9556107d28f` |
| `docs/verification/artifacts/m2/test-results/t02-s03-rls.log` | 18 | `fd825108953b116690df5e9e289f548949d8647affa493772c53b3a33ded0cb2` |
| `docs/verification/artifacts/m2/test-results/t02-s03-s3-contract.log` | 19 | `52bab51b0c3293f0406b8d6c9f326f29a76723d990ee5e24806a86b1a5001db6` |
| `docs/verification/artifacts/m2/test-results/t02-s03-x0-regression.log` | 32 | `b81e00f86f29d9ba7eb4588d6df053ae7ddfcd2a804307f2451ee7b4e47d3972` |
| `docs/verification/artifacts/m2/test-results/t02-s03-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

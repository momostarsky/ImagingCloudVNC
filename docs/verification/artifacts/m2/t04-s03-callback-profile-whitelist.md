# CVNA-M2-T04-S03 回调 Profile 预登记与白名单校验证据

- 日期：2027-01-02
- 分支：`feat/m1-t05-s01-encryption-contracts`（工作区未提交）
- 任务定义：[08_里程碑子任务分解与依赖关系.md](../../../dev/08_里程碑子任务分解与依赖关系.md) `CVNA-M2-T04-S03`（回调 Profile 预登记与白名单校验：实现 GatewayCallbackProfile 预登记与字段白名单校验；判据：非法值拒绝；无明文密钥）
- 关联用例：`TC-PKI-006`/`TC-PKI-007`（Callback Profile 预登记白名单部分）
- 依赖：`CVNA-M2-T04-S02` 已完成

## 1. 实现范围与设计

1. **领域模型**：新增 [GatewayCallbackProfile.cs](../../../../src/modules/Gateways/CloudVNA.Modules.Gateways.Domain/GatewayCallbackProfile.cs)，仅含白名单字段：`GatewayId`、`CallbackAeTitle`、`Host`、`Port`、`TlsFingerprintSha256`、`MaxConcurrency`、`RegisteredAt`；校验 AE Title、DNS/IP Host（拒绝空白/协议/非法主机名）、端口 1–65535、64 位小写十六进制 SHA-256 指纹、并发上限 1–1024；不含任何密钥/口令/私钥字段。
2. **契约**：`GatewayCallbackProfileRequest`/`Response` 仅暴露白名单字段；服务层通过 `GatewayCallbackProfileService.SaveAsync/GetAsync` 预登记与更新，要求 `gateway.manage`/`gateway.read` 且 Gateway 属于当前租户。
3. **持久化**：`gateways.gateway_callback_profile` 表含 `ux_gateway_callback_profile_tenant_gateway`、复合外键、端口/指纹/并发/AE CHECK 约束与 RLS ENABLE+FORCE。
4. **测试**：[GatewayRegistrationTests.cs](../../../../tests/unit/CloudVNA.UnitTests/GatewayRegistrationTests.cs) S03 聚焦用例验证合法保存/更新、非法值矩阵、跨租户 404、契约与实体无敏感字段。

## 2. 测试与验证结果

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁文件恢复 | `dotnet restore CloudVNA.sln --locked-mode` → [t04-s03-restore.log](test-results/t04-s03-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t04-s03-build.log](test-results/t04-s03-build.log) | Pass（`BUILD_EXIT=0`，0 Warning / 0 Error） |
| 代码格式 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t04-s03-format.log](test-results/t04-s03-format.log) | Pass（`FORMAT_EXIT=0`） |
| S03 聚焦单元测试 | `--filter "Requirement=CVNA-M2-T04-S03"` → [t04-s03-unit-focused.log](test-results/t04-s03-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `CloudVNA.UnitTests` → [t04-s03-unit-full.log](test-results/t04-s03-unit-full.log) | Pass（279/279） |
| 架构测试 | `CloudVNA.ArchitectureTests` → [t04-s03-architecture.log](test-results/t04-s03-architecture.log) | Pass（52/52） |
| RLS 集成回归 | `scripts/postgres/run-rls-primitive-tests.sh` → [t04-s03-rls.log](test-results/t04-s03-rls.log) | Pass（55/55） |
| S3 契约回归 | `scripts/storage/run-s3-provider-contract-tests.sh` → [t04-s03-s3-contract.log](test-results/t04-s03-s3-contract.log) | Pass（40/40） |
| X0 回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t04-s03-x0-regression.log](test-results/t04-s03-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`） |
| 治理检查 | `python3 scripts/ci/check-governance-config.py` → [t04-s03-governance.log](test-results/t04-s03-governance.log) | Pass（`result: PASS`） |

首跑记录：本子任务流水线首次执行通过；无失败重试。

## 3. 用例与断言证据

- **合法保存与更新**（`Callback_profile_whitelist_validation_rejects_illegal_values_and_stores_no_secret_fields`，`Requirement=CVNA-M2-T04-S03`）：保存 `cb_ae` 规范化 `CB_AE`、主机名小写、指纹大写输入归一为小写 64 hex；再次保存更新同一 Profile（Id 不变），Host 支持 IP `10.20.30.40`。
- **跨租户**：Tenant B 保存 Tenant A Gateway 的回调 Profile 抛 `GatewayNotFoundException`；读取返回 null。
- **非法值矩阵**：`http://bad-host`、含空格主机、端口 0/65536、非 64 hex 指纹、并发 0/1025 均抛出 `ArgumentException`/`ArgumentOutOfRangeException`。
- **无敏感字段**：反射断言 4 个契约/实体类型属性名不含 `secret/password/privatekey/token/credential`；请求契约不含 `Tenant` 属性。

## 4. 结论与后续

- `CVNA-M2-T04-S03` 完成判据满足：回调 Profile 白名单字段校验、非法值拒绝、无明文密钥字段；全部门禁回归通过。
- 证据边界：预登记模型与校验落地；真实 Gateway 回调网络连通与 TLS 指纹握手联调依赖 `XGW-003`/`XGW-004` 外部构建（未回传，不在本子任务伪造）。
- 下一子任务：`CVNA-M2-T04-S04`（注册/恢复测试与证据）。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `src/modules/Gateways/CloudVNA.Modules.Gateways.Domain/GatewayCallbackProfile.cs` | 102 | `61849666b9206929a773ee3f6b42fd506635323aa865a5adda4d13667374ad5d` |
| `src/modules/Gateways/CloudVNA.Modules.Gateways.Contracts/GatewayContracts.cs` | 37 | `6449be1c3c247119c48ca7e49ca3d3c92ed946699ae23edbb4556424605523d7` |
| `src/modules/Gateways/CloudVNA.Modules.Gateways.Application/GatewayRegistrationServices.cs` | 300 | `914a5a14f8030f5cae7320d3dcbfcc8460dad63593a41c9bd0410faf09e74e1b` |
| `src/modules/Gateways/CloudVNA.Modules.Gateways.Infrastructure/Persistence/Configurations/GatewayConfigurations.cs` | 107 | `455367e0c49c8f1e634f790d1f38b23d1a3c13b158cac76b0517cd4cfcbc7464` |
| `src/infrastructure/CloudVNA.Infrastructure/Migrations/20270102072524_AddGatewaysRegistration.cs` | 146 | `ab9fbae05ca93d9bab52373a7c4a9b8555fba225f830b7139f75812daa36fe79` |
| `tests/unit/CloudVNA.UnitTests/GatewayRegistrationTests.cs` | 200 | `1f5b09de7d42871358193d0e354239a0db04cda5fc1ad512a235ac75ff76c26d` |
| `docs/verification/artifacts/m2/test-results/t04-s03-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m2/test-results/t04-s03-build.log` | 74 | `9d980c5fc63dde7833d61180a37d96f03b65246cc5f5c8765294a8f1236ea8bd` |
| `docs/verification/artifacts/m2/test-results/t04-s03-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m2/test-results/t04-s03-unit-focused.log` | 5 | `0b1900e7fd4f8800fb1f0916a60c298236fdb52e2f8b511aad5d107457aa2e24` |
| `docs/verification/artifacts/m2/test-results/t04-s03-unit-full.log` | 5 | `35e50d5c2f9c6a1b995d087ea20e34a2b03c1c97dd2e3f50700e3d4dd5b0dbe5` |
| `docs/verification/artifacts/m2/test-results/t04-s03-architecture.log` | 5 | `f46e294fa5d1e552d8d97c8570231e47e6b4ddb6a2b47149b8ff1414570f4ef5` |
| `docs/verification/artifacts/m2/test-results/t04-s03-rls.log` | 22 | `685d1c5006d4ff6dbe12827e3ec3974bb2436ede72d2e20b09bd7e65b2255ec9` |
| `docs/verification/artifacts/m2/test-results/t04-s03-s3-contract.log` | 23 | `744d1fb97ba4ea32f1d8f9728249faf770fde8c6925f76af7e457898ba8eb523` |
| `docs/verification/artifacts/m2/test-results/t04-s03-x0-regression.log` | 32 | `d76011956f5d877513dc5bcdd6c011986624b7c7085b621207bd5ba888af3315` |
| `docs/verification/artifacts/m2/test-results/t04-s03-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

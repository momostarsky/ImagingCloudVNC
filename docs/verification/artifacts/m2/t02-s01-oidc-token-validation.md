# CVNA-M2-T02-S01 OIDC 适配与令牌校验证据

- 日期：2027-01-02
- 分支：`feat/m1-t05-s01-encryption-contracts`（工作区未提交）
- 任务定义：[08_里程碑子任务分解与依赖关系.md](../../../dev/08_里程碑子任务分解与依赖关系.md) `CVNA-M2-T02-S01`（OIDC 适配与令牌校验：实现 OIDC 认证适配、issuer/audience/签名/时效校验；判据：合法令牌通过、过期/伪造令牌拒绝）
- 关联用例：`TC-MT-009` 令牌校验基础
- 依赖：`CVNA-M2-T01-S04` 已完成

## 1. 实现范围与设计

新增 [OidcJwtValidator.cs](../../../../src/modules/Identity/CloudVNA.Modules.Identity.Application/Oidc/OidcJwtValidator.cs) 与 [LocalOidcTestProvider.cs](../../../../src/modules/Identity/CloudVNA.Modules.Identity.Application/Oidc/LocalOidcTestProvider.cs)：

1. **严格 JWS 校验**：仅接受 `RS256`/`ES256`；拒绝 `alg=none`、未知 `kid`、`crit` 扩展、非法 Base64Url、非 JSON 头/载荷；按 `kid` 从 `IOidcSigningKeyProvider` 取公钥（仅公钥参数，无私钥），`RS256` 使用 RSA-PKCS1-SHA256、`ES256` 使用 ECDSA P1363-SHA256 验签。
2. **声明校验**：`iss` 精确匹配、`aud` 字符串或数组必须包含预期 audience、`exp` 必填且按可配置时钟偏移（默认 30s，范围 0–5 分钟）判断过期、`nbf` 未生效拒绝、`iat` 不得晚于当前时间、`sub` 必须为合法非空用户 Guid。
3. **错误脱敏**：所有失败统一转换为 `IdentityAuthenticationException("INVALID_TOKEN", ...)`，消息仅含稳定原因，不包含令牌原文、签名或声明内容。
4. **本地 OIDC 等价测试提供方**：`LocalOidcTestProvider` 运行期生成 2048 位 RSA 密钥并仅在内存持有，签发标准 RS256 JWT 并导出仅含公钥参数的 JWKS JSON（不含 `d/p/q` 等私钥字段，不落盘/不写日志）。诚实边界：按 `CR-Gate-2026-0001` 本地等价口径使用本地 OIDC 等价测试 IdP，未启动外部 Keycloak 容器；外部 IdP 联调留待真实环境。

## 2. 测试与验证结果

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁文件恢复 | `dotnet restore CloudVNA.sln --locked-mode` → [t02-s01-restore.log](test-results/t02-s01-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t02-s01-build.log](test-results/t02-s01-build.log) | Pass（`BUILD_EXIT=0`，0 Warning / 0 Error） |
| 代码格式 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t02-s01-format.log](test-results/t02-s01-format.log) | Pass（`FORMAT_EXIT=0`） |
| S01 聚焦单元测试 | `--filter "Requirement=CVNA-M2-T02-S01"` → [t02-s01-unit-focused.log](test-results/t02-s01-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `CloudVNA.UnitTests` → [t02-s01-unit-full.log](test-results/t02-s01-unit-full.log) | Pass（272/272） |
| 架构测试 | `CloudVNA.ArchitectureTests` → [t02-s01-architecture.log](test-results/t02-s01-architecture.log) | Pass（52/52） |
| RLS 集成回归 | `scripts/postgres/run-rls-primitive-tests.sh` → [t02-s01-rls.log](test-results/t02-s01-rls.log) | Pass（54/54） |
| S3 契约回归 | `scripts/storage/run-s3-provider-contract-tests.sh` → [t02-s01-s3-contract.log](test-results/t02-s01-s3-contract.log) | Pass（40/40） |
| X0 回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t02-s01-x0-regression.log](test-results/t02-s01-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`） |
| 治理检查 | `python3 scripts/ci/check-governance-config.py` → [t02-s01-governance.log](test-results/t02-s01-governance.log) | Pass（`result: PASS`） |

首跑记录（诚实留痕）：首次流水线全量单元测试 1 项失败——篡改测试仅翻转 Base64Url 签名最后一个字符，因填充位未变导致解码字节未变，测试未触发拒绝；已改为翻转签名中部字符并新增载荷篡改断言后重跑全绿（`UNIT_FULL_EXIT=0`）。

## 3. 用例与断言证据

- **合法令牌**（`Oidc_validator_accepts_valid_token_and_rejects_expired_forged_wrong_issuer_audience_and_alg_none`，`Requirement=CVNA-M2-T02-S01`）：断言 `UserId/Issuer/Audience/JwtId/Algorithm/KeyId` 解析正确。
- **拒绝矩阵**：过期令牌、错误 issuer、错误 audience、未来 `nbf`、`alg=none`、签名中部篡改、载荷篡改、未知 `kid`、非 JWT 字符串、空令牌全部抛出 `IdentityAuthenticationException`；异常消息不含令牌明文。
- **公钥边界**：JWKS 导出含 `"kty":"RSA"` 且不含 `PRIVATE KEY`/`"d"` 私钥字段。

## 4. 结论与后续

- `CVNA-M2-T02-S01` 完成判据满足：合法令牌通过、过期/伪造/错配令牌 100% 拒绝；全部门禁回归通过。
- 证据边界：本地 OIDC 等价测试提供方，不声明外部 Keycloak/生产 IdP 联调完成。
- 下一子任务：`CVNA-M2-T02-S02`（UserTenantContext 构建与防伪造）。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `src/modules/Identity/CloudVNA.Modules.Identity.Application/Oidc/OidcJwtValidator.cs` | 285 | `b2b1a8e73855635063e6b32fded264743a9e5c32b8ca7946dd63395f6d75ddaf` |
| `src/modules/Identity/CloudVNA.Modules.Identity.Application/Oidc/LocalOidcTestProvider.cs` | 103 | `8d1af2b52ddf0755f5e195314d0ef07cff2d7b4baf8a4557a381aa7899e85edf` |
| `src/modules/Identity/CloudVNA.Modules.Identity.Application/Identity/IdentityModels.cs` | 73 | `27fafb05867e5def2776045caf1445cf11bd8ce25ee45a9ce0dfd815b241e8eb` |
| `tests/unit/CloudVNA.UnitTests/IdentityOidcTests.cs` | 197 | `ce0413d1acdf35ddf04664e5b2abc5f35665ecc91cc0418531f07cfd2ff38d2f` |
| `docs/verification/artifacts/m2/test-results/t02-s01-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m2/test-results/t02-s01-build.log` | 74 | `8ca86a5baf536ec7d35704d5693f00079883bf5cfe3bd43051b5d6a4dac50941` |
| `docs/verification/artifacts/m2/test-results/t02-s01-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m2/test-results/t02-s01-unit-focused.log` | 5 | `c0c22a19c56168bd4bb61b34af6cdb30ce1fc04f2543f256c3dd55fb9eb6349b` |
| `docs/verification/artifacts/m2/test-results/t02-s01-unit-full.log` | 5 | `603454fa34d9274a20e5bf408f80035ab456b4e49237440e9493d1d215a2d494` |
| `docs/verification/artifacts/m2/test-results/t02-s01-architecture.log` | 5 | `173a111bdb9f1b1b9ef19eba0253ca8b6263cb957ce4ea5d89bc1aed078b23c2` |
| `docs/verification/artifacts/m2/test-results/t02-s01-rls.log` | 18 | `fcba2631ad45b0277bbc645b446fb7e45bde4470afe3e1a858b829be8e27ad95` |
| `docs/verification/artifacts/m2/test-results/t02-s01-s3-contract.log` | 19 | `50088edc5e1e414f5a77ee26cbaee1582f20a4da23e77d2a8e68f49708f0ea1e` |
| `docs/verification/artifacts/m2/test-results/t02-s01-x0-regression.log` | 32 | `fd58e2a8d3995e1877f5b50d4c2310f84798e17fffc6ae2acdf033b2e73d524e` |
| `docs/verification/artifacts/m2/test-results/t02-s01-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

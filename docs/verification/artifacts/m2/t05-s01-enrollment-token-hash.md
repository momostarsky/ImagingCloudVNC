# CVNA-M2-T05-S01 Enrollment Token 哈希存储证据

- 日期：2027-01-02
- 分支：`feat/m1-t05-s01-encryption-contracts`（工作区未提交）
- 任务定义：[08_里程碑子任务分解与依赖关系.md](../../../dev/08_里程碑子任务分解与依赖关系.md) `CVNA-M2-T05-S01`（Enrollment Token 哈希存储：设计 Enrollment Token 哈希存储模型与签发接口；判据：明文不落库；TC-PKI-001 通过）
- 关联用例：`TC-PKI-001`（Token 仅存哈希、明文仅返回一次）
- 依赖：`CVNA-M2-T04-S04` 已完成

## 1. 实现范围与设计

1. **领域模型**：新增 [EnrollmentToken.cs](../../../../src/modules/Gateways/CloudVNA.Modules.Gateways.Domain/EnrollmentToken.cs)：`TenantId` + `Id` 复合主键、`GatewayId`、`TokenHash`（64 位小写 hex 校验）、`Purpose`、`CreatedAt`/`ExpiresAt`/`ConsumedAt`/`RevokedAt`；`EnrollmentTokenFormat` 生成明文 `cvna_enr_v1.<tenantId>.<base64url(32 random bytes)>`，仅计算 SHA-256 哈希入库；明文不持久化、不写日志、仅在签发响应返回一次。
2. **应用服务**：新增 [EnrollmentTokenServices.cs](../../../../src/modules/Gateways/CloudVNA.Modules.Gateways.Application/EnrollmentTokenServices.cs)：`IssueAsync` 要求 `gateway.manage` 且 Gateway 属于当前租户，校验有效期 0–7 天；`RevokeAsync` 支持吊销；`IEnrollmentTokenStore` 抽象存储，提供内存原子实现与 EF 适配 [EfEnrollmentTokenStore.cs](../../../../src/infrastructure/CloudVNA.Infrastructure/Gateways/EfEnrollmentTokenStore.cs)。
3. **持久化**：新增配置 [EnrollmentTokenConfiguration.cs](../../../../src/modules/Gateways/CloudVNA.Modules.Gateways.Infrastructure/Persistence/Configurations/EnrollmentTokenConfiguration.cs) 与迁移 [20270102075801_AddEnrollmentTokens.cs](../../../../src/infrastructure/CloudVNA.Infrastructure/Migrations/20270102075801_AddEnrollmentTokens.cs)：`gateways.enrollment_token` 表含 `ux_enrollment_token_tenant_hash` 唯一索引、哈希/有效期/用途 CHECK、复合外键与 RLS ENABLE+FORCE。
4. **测试**：[EnrollmentTokenTests.cs](../../../../tests/unit/CloudVNA.UnitTests/EnrollmentTokenTests.cs) S01 聚焦用例验证签发、哈希、租户隔离、授权、吊销与无明文属性。

## 2. 测试与验证结果

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁文件恢复 | `dotnet restore CloudVNA.sln --locked-mode` → [t05-s01-restore.log](test-results/t05-s01-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t05-s01-build.log](test-results/t05-s01-build.log) | Pass（`BUILD_EXIT=0`，0 Warning / 0 Error） |
| 代码格式 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t05-s01-format.log](test-results/t05-s01-format.log) | Pass（`FORMAT_EXIT=0`） |
| S01 聚焦单元测试 | `--filter "Requirement=CVNA-M2-T05-S01"` → [t05-s01-unit-focused.log](test-results/t05-s01-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `CloudVNA.UnitTests` → [t05-s01-unit-full.log](test-results/t05-s01-unit-full.log) | Pass（282/282） |
| 架构测试 | `CloudVNA.ArchitectureTests` → [t05-s01-architecture.log](test-results/t05-s01-architecture.log) | Pass（52/52） |
| RLS 集成回归 | `scripts/postgres/run-rls-primitive-tests.sh` → [t05-s01-rls.log](test-results/t05-s01-rls.log) | Pass（56/56） |
| S3 契约回归 | `scripts/storage/run-s3-provider-contract-tests.sh` → [t05-s01-s3-contract.log](test-results/t05-s01-s3-contract.log) | Pass（40/40） |
| X0 回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t05-s01-x0-regression.log](test-results/t05-s01-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`） |
| 治理检查 | `python3 scripts/ci/check-governance-config.py` → [t05-s01-governance.log](test-results/t05-s01-governance.log) | Pass（`result: PASS`） |

首跑记录（诚实留痕）：T05 首轮流水线 RLS 56 项中 1 项失败——`TC-MT-005` 源码扫描检出 `EfEnrollmentTokenStore` 使用 `set_config(..., false)` 会话级 GUC；已改为显式事务 + `TenantRlsSession.SetLocalAsync`（`set_config(..., true)` 事务级）并重跑全绿（`RLS_EXIT=0`）。

## 3. 用例与断言证据

- **签发与哈希**（`Enrollment_token_issue_stores_only_sha256_hash_and_returns_plaintext_once`，`Requirement=CVNA-M2-T05-S01`）：明文前缀 `cvna_enr_v1.<TenantA>.<43 字符>`；解析租户为 Tenant A；`SHA256(plaintext)` 等于 `issued.TokenHash` 且匹配 `^[0-9a-f]{64}$`；明文 != 哈希；存储实体 `TokenHash/GatewayId/Purpose` 正确且 `ConsumedAt/RevokedAt` 为空。
- **租户与授权**：Doctor 签发抛 `GatewayAuthorizationException`；Tenant B 对 A Gateway 签发抛 `GatewayNotFoundException`；Tenant B 按哈希查询返回 null；非法有效期 0/8 天抛 `ArgumentOutOfRangeException`。
- **无明文落库**：`EnrollmentToken` 属性名不含 `Plaintext`/`Secret`；吊销后实体 `IsRevoked=true`，跨租户吊销返回 false。

## 4. 结论与后续

- `CVNA-M2-T05-S01` 完成判据满足：Enrollment Token 仅保存 SHA-256 哈希、明文仅签发返回一次；TC-PKI-001 基础通过。
- 证据边界：Token 明文格式含租户前缀仅用于 RLS 下定位候选租户，不构成授权；真实安全依赖 256-bit 随机熵与哈希匹配。
- 下一子任务：`CVNA-M2-T05-S02`（原子消费状态机）。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `src/modules/Gateways/CloudVNA.Modules.Gateways.Domain/EnrollmentToken.cs` | 126 | `26faa89d97f51f621a7cf2dcce8c8a3da82fd1fce724385d0f361cf54d812a5f` |
| `src/modules/Gateways/CloudVNA.Modules.Gateways.Application/EnrollmentTokenServices.cs` | 179 | `5ce4156ce5436fde77c9e589ba9e0f4ac8316a8e787c5b2e6eec44fc8975b2ad` |
| `src/modules/Gateways/CloudVNA.Modules.Gateways.Infrastructure/Persistence/Configurations/EnrollmentTokenConfiguration.cs` | 50 | `6e4f857d183c99f1cace4dbce075d5a89355c4a240ae18e2135276eb1326e1b8` |
| `src/infrastructure/CloudVNA.Infrastructure/Gateways/EfEnrollmentTokenStore.cs` | 154 | `60ffcee63a7376049b37c0484495238485610486494d0b3932a336d33ec407cb` |
| `src/infrastructure/CloudVNA.Infrastructure/Migrations/20270102075801_AddEnrollmentTokens.cs` | 70 | `10043b0d4d3f5a6d02a57aa674bda9ff7e468d8eb8f4c42866442ba7911b80c4` |
| `tests/unit/CloudVNA.UnitTests/EnrollmentTokenTests.cs` | 173 | `6897e49c81c664691197636f477dfef5bd3e46793bf0ccd926f2c8be9c6e8aa6` |
| `tests/integration/CloudVNA.RlsPrimitiveTests/EnrollmentTokenRlsTests.cs` | 148 | `fd0b6f6f205c0e749229c74fa4eba8b95fb2e50943a0787c7ec35820293b7d10` |
| `docs/verification/artifacts/m2/test-results/t05-s01-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m2/test-results/t05-s01-build.log` | 74 | `9b65ca9132fcbf6af593bc08ce4225ae72afb37caad5d3ad7e69c988c6268c00` |
| `docs/verification/artifacts/m2/test-results/t05-s01-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m2/test-results/t05-s01-unit-focused.log` | 5 | `0847615f44f9014af046056b8ad3d54a2785ee5377f7b7a5c5e06a8a8caa406f` |
| `docs/verification/artifacts/m2/test-results/t05-s01-unit-full.log` | 5 | `62daf21590a2dadd694f7ae3a0094ddfa495e0cf2906cb63bc69c46200f7c39d` |
| `docs/verification/artifacts/m2/test-results/t05-s01-architecture.log` | 5 | `a05aab45598726efa1d7429b01780df2753bbb37856c15803f3b0a53a0aee103` |
| `docs/verification/artifacts/m2/test-results/t05-s01-rls.log` | 22 | `0f87ddc18c5779a59f7a0c10813aab5d2131a110f9072483d8f96bafb7803575` |
| `docs/verification/artifacts/m2/test-results/t05-s01-s3-contract.log` | 23 | `13aafe7c2f8d25a5480d1add7ebe611c0b9f88c6762180e01ed60a3bdb30f597` |
| `docs/verification/artifacts/m2/test-results/t05-s01-x0-regression.log` | 32 | `6573dc503f6b8b7eb7120bb9108996d98f4fa2c64cdb761712a5dec542d8c397` |
| `docs/verification/artifacts/m2/test-results/t05-s01-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

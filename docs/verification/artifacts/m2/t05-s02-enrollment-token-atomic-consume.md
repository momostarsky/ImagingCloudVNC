# CVNA-M2-T05-S02 Enrollment Token 原子消费状态机证据

- 日期：2027-01-02
- 分支：`feat/m1-t05-s01-encryption-contracts`（工作区未提交）
- 任务定义：[08_里程碑子任务分解与依赖关系.md](../../../dev/08_里程碑子任务分解与依赖关系.md) `CVNA-M2-T05-S02`（原子消费状态机：实现 PostgreSQL 原子条件更新消费状态机；判据：TC-PKI-002/003 通过；50 并发仅 1 成功）
- 关联用例：`TC-PKI-002`（重复使用/过期/已吊销拒绝）、`TC-PKI-003`（50 并发消费仅 1 成功）
- 依赖：`CVNA-M2-T05-S01` 已完成

## 1. 实现范围与设计

1. **状态机与原子语义**：`IEnrollmentTokenStore.TryConsumeAtomicAsync(tenantId, tokenHash, now)` 在单条 SQL 条件更新中同时校验 `tenant_id`、`token_hash`、`consumed_at IS NULL`、`revoked_at IS NULL`、`expires_at > now`；仅当 affected=1 返回 `Consumed`，否则按同一事务内查询结果分类 `NotFound`/`Expired`/`AlreadyConsumed`/`Revoked`。
2. **PostgreSQL 实现**：`EfEnrollmentTokenStore` 使用显式事务 + `TenantRlsSession.SetLocalAsync` 绑定事务级 `app.tenant_id`，通过 `UPDATE ... RETURNING` 原子消费；未命中在同一事务内查询分类；事务结束自动清除 GUC（满足 `TC-MT-005` 源码扫描约束）。
3. **应用层**：`EnrollmentTokenService.ConsumeAsync` 从明文令牌解析租户前缀（仅定位候选租户，不构成授权）并计算 SHA-256 后调用存储原子消费；非法/未知令牌返回 `NotFound` 且不泄露细节。
4. **测试**：[EnrollmentTokenTests.cs](../../../../tests/unit/CloudVNA.UnitTests/EnrollmentTokenTests.cs) S02 用例（内存原子存储 50 并发 + 过期/吊销/重放）；[EnrollmentTokenRlsTests.cs](../../../../tests/integration/CloudVNA.RlsPrimitiveTests/EnrollmentTokenRlsTests.cs) 真实 PostgreSQL 16 `cvna_app` 角色 50 并发消费。

## 2. 测试与验证结果

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁文件恢复 | `dotnet restore CloudVNA.sln --locked-mode` → [t05-s02-restore.log](test-results/t05-s02-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t05-s02-build.log](test-results/t05-s02-build.log) | Pass（`BUILD_EXIT=0`，0 Warning / 0 Error） |
| 代码格式 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t05-s02-format.log](test-results/t05-s02-format.log) | Pass（`FORMAT_EXIT=0`） |
| S02 聚焦单元测试 | `--filter "Requirement=CVNA-M2-T05-S02"` → [t05-s02-unit-focused.log](test-results/t05-s02-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `CloudVNA.UnitTests` → [t05-s02-unit-full.log](test-results/t05-s02-unit-full.log) | Pass（282/282） |
| 架构测试 | `CloudVNA.ArchitectureTests` → [t05-s02-architecture.log](test-results/t05-s02-architecture.log) | Pass（52/52） |
| RLS 集成回归 | `scripts/postgres/run-rls-primitive-tests.sh` → [t05-s02-rls.log](test-results/t05-s02-rls.log) | Pass（56/56，含真实 PG 50 并发消费） |
| S3 契约回归 | `scripts/storage/run-s3-provider-contract-tests.sh` → [t05-s02-s3-contract.log](test-results/t05-s02-s3-contract.log) | Pass（40/40） |
| X0 回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t05-s02-x0-regression.log](test-results/t05-s02-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`） |
| 治理检查 | `python3 scripts/ci/check-governance-config.py` → [t05-s02-governance.log](test-results/t05-s02-governance.log) | Pass（`result: PASS`） |

首跑记录：修复 `TC-MT-005` 会话级 GUC 扫描问题后流水线全绿；真实 PG 输出 `T05_TOKEN_RACE=PASS attempts=50 successes=1 rejected=49`。

## 3. 用例与断言证据

- **50 并发单胜者**（`Enrollment_token_atomic_consume_allows_single_success_and_rejects_replay_expired_revoked`，`Requirement=CVNA-M2-T05-S02`）：50 个并发 `ConsumeAsync` 结果恰 1 个 `Consumed`、49 个 `AlreadyConsumed`；仅 1 个成功结果带 `ConsumedAt`；GatewayId 正确；重放返回 `AlreadyConsumed`。
- **过期/吊销/未知**：假时钟推进超过有效期返回 `Expired`；吊销后返回 `Revoked`；非法/空/随机未知令牌返回 `NotFound`。
- **真实 PG 并发**（`Enrollment_token_pg_atomic_consume_race_50_has_exactly_one_winner_and_rls_isolation`，`Requirement=CVNA-M2-T05-S02`）：`cvna_app` 50 个独立连接事务级 `SET LOCAL` 后并发条件更新，恰 1 个 affected=1、49 个 0；无上下文与错误租户均 affected=0；Tenant A 令牌 `consumed_at` 非空、Tenant B 令牌仍为空；表 RLS ENABLE+FORCE 与策略谓词断言通过；证据 JSON 见 [token-race-50-result.json](../security/token-race-50-result.json)（`successes=1`、`rejectedAlreadyConsumedOrExpired=49`、`attempts=50`）。

## 4. 结论与后续

- `CVNA-M2-T05-S02` 完成判据满足：原子消费状态机在内存与真实 PostgreSQL 16 并发下均仅 1 次成功，重放/过期/吊销/跨租户均拒绝；TC-PKI-002/003 通过。
- 证据边界：本地 PostgreSQL 容器与本地并发连接；不含外部网关实际注册请求流量（依赖 `XGW-003`/`XGW-004`）。
- 下一子任务：`CVNA-M2-T05-S03`（并发/竞态测试与证据）。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `src/modules/Gateways/CloudVNA.Modules.Gateways.Application/EnrollmentTokenServices.cs` | 179 | `5ce4156ce5436fde77c9e589ba9e0f4ac8316a8e787c5b2e6eec44fc8975b2ad` |
| `src/infrastructure/CloudVNA.Infrastructure/Gateways/EfEnrollmentTokenStore.cs` | 154 | `60ffcee63a7376049b37c0484495238485610486494d0b3932a336d33ec407cb` |
| `src/infrastructure/CloudVNA.Infrastructure/Migrations/20270102075801_AddEnrollmentTokens.cs` | 70 | `10043b0d4d3f5a6d02a57aa674bda9ff7e468d8eb8f4c42866442ba7911b80c4` |
| `tests/unit/CloudVNA.UnitTests/EnrollmentTokenTests.cs` | 173 | `6897e49c81c664691197636f477dfef5bd3e46793bf0ccd926f2c8be9c6e8aa6` |
| `tests/integration/CloudVNA.RlsPrimitiveTests/EnrollmentTokenRlsTests.cs` | 148 | `fd0b6f6f205c0e749229c74fa4eba8b95fb2e50943a0787c7ec35820293b7d10` |
| `docs/verification/artifacts/m2/security/token-race-50-result.json` | 12 | `a743f7d8a230037e920347976919f336bc1bae060b89347b9089b283bcae8746` |
| `docs/verification/artifacts/m2/test-results/t05-s02-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m2/test-results/t05-s02-build.log` | 74 | `4d4df5c80a93d37fc5da5eaec9e0a2ef9c3adb5046202689788404bd65cf1b53` |
| `docs/verification/artifacts/m2/test-results/t05-s02-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m2/test-results/t05-s02-unit-focused.log` | 5 | `7bfcfb0209d9a5c6abc497927a1b2aa6387909a28ac50c59a88fdeb421b109b3` |
| `docs/verification/artifacts/m2/test-results/t05-s02-unit-full.log` | 5 | `35d246b8da6281b96aa6e71f500b3693d00da06cbeddb6bc6bc60257bbdb1ddc` |
| `docs/verification/artifacts/m2/test-results/t05-s02-architecture.log` | 5 | `c6796250e38d7165941a11e1b9c21ff9587ce68c7854d636748832a10d79ad6b` |
| `docs/verification/artifacts/m2/test-results/t05-s02-rls.log` | 22 | `4ce09932e3dc771f278aad30494be30c5366cc42f33485a80a5d5ac467e493ad` |
| `docs/verification/artifacts/m2/test-results/t05-s02-s3-contract.log` | 23 | `be50aca0e36d26d12ae84076ebbad322db58da957479ea98777933cd6a5e646a` |
| `docs/verification/artifacts/m2/test-results/t05-s02-x0-regression.log` | 32 | `2605f1da96dc2eca7d97a9a38e4e99a22eee6af638f76b9df296fb3e96811afc` |
| `docs/verification/artifacts/m2/test-results/t05-s02-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

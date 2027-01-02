# CVNA-M2-T03-S02 令牌吊销机制证据

- 日期：2027-01-02
- 分支：`feat/m1-t05-s01-encryption-contracts`（工作区未提交）
- 任务定义：[08_里程碑子任务分解与依赖关系.md](../../../dev/08_里程碑子任务分解与依赖关系.md) `CVNA-M2-T03-S02`（令牌吊销机制：实现访问令牌撤销/版本校验与鉴权联动；判据：TC-MT-018 通过；吊销后令牌不可用）
- 关联用例：`TC-MT-018`
- 依赖：`CVNA-M2-T03-S01` 已完成

## 1. 实现范围与设计

新增 [TokenRevocationStore.cs](../../../../src/modules/Identity/CloudVNA.Modules.Identity.Application/Revocation/TokenRevocationStore.cs)，并扩展 [IdentityAuthenticationService.cs](../../../../src/modules/Identity/CloudVNA.Modules.Identity.Application/Authentication/IdentityAuthenticationService.cs)：

1. **jti 精确吊销**：`RevokeToken(jti, expiresAt)` 写入黑名单，`IsRevoked` 仅在 `expiresAt > now` 时生效；`PurgeExpired` 清理过期条目。
2. **用户吊销版本（epoch）**：`RevokeAllForUser(userId)` 递增用户版本并记录 `RevokedBefore`；`iat <= RevokedBefore` 的旧令牌全部拒绝，吊销后新签发令牌（`iat > RevokedBefore`）可正常使用；其他用户不受影响。
3. **鉴权联动**：`IdentityAuthenticationService` 在验签成功后、Membership 解析前调用 `ITokenRevocationChecker.IsRevoked`，命中即拒绝并记录 `TOKEN_REVOKED` 事件，不返回任何租户数据。
4. **测试**：[IdentityCacheRevocationTests.cs](../../../../tests/unit/CloudVNA.UnitTests/IdentityCacheRevocationTests.cs) 覆盖 jti 吊销、用户全量吊销、新令牌恢复、其他用户隔离、过期清理与认证服务联动。

## 2. 测试与验证结果

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁文件恢复 | `dotnet restore CloudVNA.sln --locked-mode` → [t03-s02-restore.log](test-results/t03-s02-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t03-s02-build.log](test-results/t03-s02-build.log) | Pass（`BUILD_EXIT=0`，0 Warning / 0 Error） |
| 代码格式 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t03-s02-format.log](test-results/t03-s02-format.log) | Pass（`FORMAT_EXIT=0`） |
| S02 聚焦单元测试 | `--filter "Requirement=CVNA-M2-T03-S02"` → [t03-s02-unit-focused.log](test-results/t03-s02-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `CloudVNA.UnitTests` → [t03-s02-unit-full.log](test-results/t03-s02-unit-full.log) | Pass（275/275） |
| 架构测试 | `CloudVNA.ArchitectureTests` → [t03-s02-architecture.log](test-results/t03-s02-architecture.log) | Pass（52/52） |
| RLS 集成回归 | `scripts/postgres/run-rls-primitive-tests.sh` → [t03-s02-rls.log](test-results/t03-s02-rls.log) | Pass（54/54） |
| S3 契约回归 | `scripts/storage/run-s3-provider-contract-tests.sh` → [t03-s02-s3-contract.log](test-results/t03-s02-s3-contract.log) | Pass（40/40） |
| X0 回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t03-s02-x0-regression.log](test-results/t03-s02-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`） |
| 治理检查 | `python3 scripts/ci/check-governance-config.py` → [t03-s02-governance.log](test-results/t03-s02-governance.log) | Pass（`result: PASS`） |

首跑记录：修复测试夹具后聚焦测试与流水线首跑全绿（`UNIT_FOCUSED_EXIT=0`、`UNIT_FULL_EXIT=0`）。

## 3. 用例与断言证据

- **jti 吊销**（`Token_revocation_rejects_revoked_jti_and_user_epoch_while_allowing_new_tokens_and_other_users`，`Requirement=CVNA-M2-T03-S02`）：吊销 `jti-001` 后认证抛 `IdentityAuthenticationException("TOKEN_REVOKED")`；同用户其他 jti 仍可用；其他用户令牌不受影响。
- **用户版本吊销**：`RevokeAllForUser` 返回版本 1，旧令牌拒绝；假时钟推进 2s 后新签发令牌认证成功；再次全量吊销版本递增为 2。
- **过期清理**：其他用户 jti 吊销条目过期后 `PurgeExpired` 清理，`IsRevoked` 返回 false；被用户 epoch 覆盖的旧令牌仍保持吊销。
- **事件**：认证事件含 `Outcome=Denied`、`ReasonCode=TOKEN_REVOKED`。

## 4. 结论与后续

- `CVNA-M2-T03-S02` 完成判据满足：令牌吊销与鉴权联动生效，吊销后令牌不可用且不误伤其他用户/新令牌。
- 证据边界：吊销存储为进程内实现；生产分布式存储与跨实例传播由后续环境适配。
- 下一子任务：`CVNA-M2-T03-S03`（时延与失效测试证据）。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `src/modules/Identity/CloudVNA.Modules.Identity.Application/Revocation/TokenRevocationStore.cs` | 98 | `68db0e032f0c8d55283271638d59a451d0ab13982d9ed3f0addfeb0c3cf589e5` |
| `src/modules/Identity/CloudVNA.Modules.Identity.Application/Authentication/IdentityAuthenticationService.cs` | 74 | `7d71ec021d4df6f989c8a67e5438c3b1450f1a8d626c817890490c1b6990968e` |
| `tests/unit/CloudVNA.UnitTests/IdentityCacheRevocationTests.cs` | 208 | `a22c99001020aa2d6e8075bacf484e2f43f623e69d75cca6e7cfc7470bf897fa` |
| `docs/verification/artifacts/m2/test-results/t03-s02-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m2/test-results/t03-s02-build.log` | 74 | `af6918b629f5fd7fc7ea9f843710b5a3e3727207952211711c1a14cc29f6480e` |
| `docs/verification/artifacts/m2/test-results/t03-s02-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m2/test-results/t03-s02-unit-focused.log` | 5 | `979e4d91b006e9568cfdb14d6ae410ecee1633c2f62e93c9c7b78a054eecf25c` |
| `docs/verification/artifacts/m2/test-results/t03-s02-unit-full.log` | 5 | `00e9d737b85dd63dccbb139bbe6909cca02d6e202a65838ba400a72fc70e08f4` |
| `docs/verification/artifacts/m2/test-results/t03-s02-architecture.log` | 5 | `d5605e46fbe12b518115618c528f7695ee7c112a7bd16c8760b9699eb30f382d` |
| `docs/verification/artifacts/m2/test-results/t03-s02-rls.log` | 18 | `205478e64e16e1bdb61060564078d6bdafdeec3c9ba6272f786c3fd18f8dcd9b` |
| `docs/verification/artifacts/m2/test-results/t03-s02-s3-contract.log` | 19 | `8cbf393c75684a97e5f221260058e4b89a48d75e659ba32c218b130c16a8808c` |
| `docs/verification/artifacts/m2/test-results/t03-s02-x0-regression.log` | 32 | `5bf3ba06c2465290a3bcda7b4f16c4e57d7671817e7402ce4792704e146b8408` |
| `docs/verification/artifacts/m2/test-results/t03-s02-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

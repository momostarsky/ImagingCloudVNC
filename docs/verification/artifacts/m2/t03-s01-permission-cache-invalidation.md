# CVNA-M2-T03-S01 角色/成员变更缓存失效证据

- 日期：2027-01-02
- 分支：`feat/m1-t05-s01-encryption-contracts`（工作区未提交）
- 任务定义：[08_里程碑子任务分解与依赖关系.md](../../../dev/08_里程碑子任务分解与依赖关系.md) `CVNA-M2-T03-S01`（角色/成员变更缓存失效：实现成员停用/角色变更时权限缓存主动失效与 TTL 上限；判据：TC-MT-010 通过；变更收敛满足设计 ≤5s/TTL≤30s）
- 关联用例：`TC-MT-010`、`TC-MT-018`
- 依赖：`CVNA-M2-T01-S04`、`CVNA-M2-T02-S03` 已完成

## 1. 实现范围与设计

新增 [PermissionCache.cs](../../../../src/modules/Identity/CloudVNA.Modules.Identity.Application/Caching/PermissionCache.cs)：

1. **TTL 硬上限**：`PermissionCache` 构造时校验 `0 < TTL ≤ 30s`（`MaxAllowedTtl`），超过 30s 或非正抛出 `ArgumentOutOfRangeException`，从配置入口保证 TTL 兜底上限。
2. **主动失效**：`InMemoryPermissionCacheInvalidationBus` 发布 `MembershipChangedEvent`；`PermissionCache.Invalidate` 递增 Membership 版本并立即移除匹配 `MembershipId` 或 `(TenantId,UserId)` 的缓存条目；`MembershipPermissionService.ApplyChange` 更新成员状态/角色并发布事件，实现角色变更/停用立即生效（目标 ≤5s）。
3. **TTL 兜底**：缓存条目带 `ExpiresAt` 与 `MembershipVersion`；主动通道未投递时旧权限最多保留至 TTL 到期（≤30s），到期后重新按最新成员状态/角色解析。
4. **测试**：[IdentityCacheRevocationTests.cs](../../../../tests/unit/CloudVNA.UnitTests/IdentityCacheRevocationTests.cs) 覆盖主动失效、TTL 上限校验、通知丢失后的 29s 仍缓存/31s 收敛。

## 2. 测试与验证结果

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁文件恢复 | `dotnet restore CloudVNA.sln --locked-mode` → [t03-s01-restore.log](test-results/t03-s01-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t03-s01-build.log](test-results/t03-s01-build.log) | Pass（`BUILD_EXIT=0`，0 Warning / 0 Error） |
| 代码格式 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t03-s01-format.log](test-results/t03-s01-format.log) | Pass（`FORMAT_EXIT=0`） |
| S01 聚焦单元测试 | `--filter "Requirement=CVNA-M2-T03-S01"` → [t03-s01-unit-focused.log](test-results/t03-s01-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `CloudVNA.UnitTests` → [t03-s01-unit-full.log](test-results/t03-s01-unit-full.log) | Pass（275/275） |
| 架构测试 | `CloudVNA.ArchitectureTests` → [t03-s01-architecture.log](test-results/t03-s01-architecture.log) | Pass（52/52） |
| RLS 集成回归 | `scripts/postgres/run-rls-primitive-tests.sh` → [t03-s01-rls.log](test-results/t03-s01-rls.log) | Pass（54/54） |
| S3 契约回归 | `scripts/storage/run-s3-provider-contract-tests.sh` → [t03-s01-s3-contract.log](test-results/t03-s01-s3-contract.log) | Pass（40/40） |
| X0 回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t03-s01-x0-regression.log](test-results/t03-s01-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`） |
| 治理检查 | `python3 scripts/ci/check-governance-config.py` → [t03-s01-governance.log](test-results/t03-s01-governance.log) | Pass（`result: PASS`） |

首跑记录（诚实留痕）：T03 新增测试首次本地执行因测试夹具状态设置顺序（先切 Auditor 再关闭通知通道）与断言预期不一致导致 3 项失败；修正测试状态准备后全部通过，流水线首跑全绿。

## 3. 用例与断言证据

- **主动失效**（`Membership_role_change_invalidates_cache_actively_and_ttl_fallback_converges_within_30s`，`Requirement=CVNA-M2-T03-S01`）：注册 Active Doctor 后缓存含 `study.download`；`ApplyChange` 为 Auditor 后立即返回 `audit.read` 且不含 `study.download`；发布计数 1。
- **TTL 约束**：构造 TTL=31s/0s 均抛 `ArgumentOutOfRangeException`；默认 TTL=30s 且 `<= MaxAllowedTtl`。
- **TTL 兜底**：关闭总线投递后停用成员，29s 时旧缓存仍在（设计允许的兜底窗口），再推进 2s 后返回空权限集，收敛 ≤30s。

## 4. 结论与后续

- `CVNA-M2-T03-S01` 完成判据满足：主动失效立即生效、TTL 硬上限 30s 与兜底收敛验证通过。
- 证据边界：缓存与通知总线为进程内实现；生产分布式缓存/总线适配与真实 HTTP 收敛时延在 `T03-S03` 记录（本地等价测量）。
- 下一子任务：`CVNA-M2-T03-S02`（令牌吊销机制）。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `src/modules/Identity/CloudVNA.Modules.Identity.Application/Caching/PermissionCache.cs` | 250 | `97e0c95f48446b144f1f343e0abda69d468532f09d1295cda8f55598299c6c5a` |
| `tests/unit/CloudVNA.UnitTests/IdentityCacheRevocationTests.cs` | 208 | `a22c99001020aa2d6e8075bacf484e2f43f623e69d75cca6e7cfc7470bf897fa` |
| `docs/verification/artifacts/m2/test-results/t03-s01-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m2/test-results/t03-s01-build.log` | 74 | `24a7adb1bce6ad3b02b639633fa4a93e1828ebf892d6533a69edd7e069669b20` |
| `docs/verification/artifacts/m2/test-results/t03-s01-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m2/test-results/t03-s01-unit-focused.log` | 5 | `0c4baf64fc9d135a99dea93eccb20efe135fbbb07facd537bab59cad57002710` |
| `docs/verification/artifacts/m2/test-results/t03-s01-unit-full.log` | 5 | `b82a27fe15dfe1b199c8f2aa3237b3061c9dca97a5349ce4bd68dad3f51cbb49` |
| `docs/verification/artifacts/m2/test-results/t03-s01-architecture.log` | 5 | `d5605e46fbe12b518115618c528f7695ee7c112a7bd16c8760b9699eb30f382d` |
| `docs/verification/artifacts/m2/test-results/t03-s01-rls.log` | 18 | `205478e64e16e1bdb61060564078d6bdafdeec3c9ba6272f786c3fd18f8dcd9b` |
| `docs/verification/artifacts/m2/test-results/t03-s01-s3-contract.log` | 19 | `bd60f55e42e0325155832a5da14e0b48fcf8c4fe61d0659d032cedc23e1e937d` |
| `docs/verification/artifacts/m2/test-results/t03-s01-x0-regression.log` | 32 | `a7ca3cd76040d3100e5ca87124750ff949269ae1ad3398264cc35ea46866bf31` |
| `docs/verification/artifacts/m2/test-results/t03-s01-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

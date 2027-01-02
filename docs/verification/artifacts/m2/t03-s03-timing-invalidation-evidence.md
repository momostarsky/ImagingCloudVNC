# CVNA-M2-T03-S03 时延与失效测试证据

- 日期：2027-01-02
- 分支：`feat/m1-t05-s01-encryption-contracts`（工作区未提交）
- 任务定义：[08_里程碑子任务分解与依赖关系.md](../../../dev/08_里程碑子任务分解与依赖关系.md) `CVNA-M2-T03-S03`（时延与失效测试证据：测试权限收敛时延与令牌吊销并归档；判据：结果满足设计阈值并记录证据）
- 关联用例：`TC-MT-010`、`TC-MT-018`
- 依赖：`CVNA-M2-T03-S02` 已完成

## 1. 实现范围与设计

1. 新增时延证据用例 `Cache_invalidation_and_revocation_timing_meets_sla_and_writes_evidence`（`Requirement=CVNA-M2-T03-S03`），以 `Stopwatch` 实测主动失效与吊销拒绝耗时并断言均 `< 5s`；关闭主动通知通道后以注入时钟推进 30s 验证 TTL 兜底收敛。
2. 测试在设置 `CLOUDVNA_M2_EVIDENCE_DIR` 时输出 [revocation-timing.csv](../security/revocation-timing.csv)：记录操作、路径、实测毫秒、阈值、是否达标、测量方式（墙钟 Stopwatch / 模拟时钟推进）与 UTC 时间；明确区分真实墙钟测量与模拟 TTL 推进，不把 30s 模拟值冒充墙钟等待。
3. 证据文件由真实测试运行生成，非手工填写。

## 2. 测试与验证结果

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁文件恢复 | `dotnet restore CloudVNA.sln --locked-mode` → [t03-s03-restore.log](test-results/t03-s03-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t03-s03-build.log](test-results/t03-s03-build.log) | Pass（`BUILD_EXIT=0`，0 Warning / 0 Error） |
| 代码格式 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t03-s03-format.log](test-results/t03-s03-format.log) | Pass（`FORMAT_EXIT=0`） |
| S03 聚焦单元测试 | `--filter "Requirement=CVNA-M2-T03-S03"` → [t03-s03-unit-focused.log](test-results/t03-s03-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `CloudVNA.UnitTests` → [t03-s03-unit-full.log](test-results/t03-s03-unit-full.log) | Pass（275/275） |
| 架构测试 | `CloudVNA.ArchitectureTests` → [t03-s03-architecture.log](test-results/t03-s03-architecture.log) | Pass（52/52） |
| RLS 集成回归 | `scripts/postgres/run-rls-primitive-tests.sh` → [t03-s03-rls.log](test-results/t03-s03-rls.log) | Pass（54/54） |
| S3 契约回归 | `scripts/storage/run-s3-provider-contract-tests.sh` → [t03-s03-s3-contract.log](test-results/t03-s03-s3-contract.log) | Pass（40/40） |
| X0 回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t03-s03-x0-regression.log](test-results/t03-s03-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`） |
| 治理检查 | `python3 scripts/ci/check-governance-config.py` → [t03-s03-governance.log](test-results/t03-s03-governance.log) | Pass（`result: PASS`） |

首跑记录：聚焦测试首次执行通过并生成 CSV；门禁回归全绿。

## 3. 用例与断言证据

- **主动路径时延**（`Cache_invalidation_and_revocation_timing_meets_sla_and_writes_evidence`）：角色降级后重新取权限耗时 < 5s；吊销后拒绝判定耗时 < 5s；CSV 实测值 `role_change_to_new_permission=0.0089ms`、`token_revocation_to_deny=0.0041ms`（单次墙钟样本，仅证明本地实现远低于阈值）。
- **TTL 兜底**：关闭主动通道后停用成员，旧权限在 30s 模拟推进前可见、推进至 30s 后返回空集；CSV `ttl_fallback_convergence=30000.0000ms`、`measurement_kind=simulated_clock_advance`、`within_sla=true`。
- **CSV 真实生成**：文件由测试代码在 `CLOUDVNA_M2_EVIDENCE_DIR` 指向的 `docs/verification/artifacts/m2/security/` 下写入。

## 4. 结论与后续

- `CVNA-M2-T03-S03` 完成判据满足：权限收敛与令牌吊销时延满足 ≤5s 阈值，TTL 兜底 ≤30s 验证通过并归档 CSV；父任务 `CVNA-M2-T03` 三子任务全部 `Done`，按全量 AND roll-up 记为 `Done`/`100%`。
- 证据边界：时延为本地单进程实测/模拟时钟验证，不含网络、分布式缓存与真实 HTTP 网关延迟；生产级压测与真实部署时延留待后续环境/性能验证。
- 下一子任务：`CVNA-M2-T04-S01`（Gateway 注册模型与 API）。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `src/modules/Identity/CloudVNA.Modules.Identity.Application/Caching/PermissionCache.cs` | 250 | `97e0c95f48446b144f1f343e0abda69d468532f09d1295cda8f55598299c6c5a` |
| `src/modules/Identity/CloudVNA.Modules.Identity.Application/Revocation/TokenRevocationStore.cs` | 98 | `68db0e032f0c8d55283271638d59a451d0ab13982d9ed3f0addfeb0c3cf589e5` |
| `tests/unit/CloudVNA.UnitTests/IdentityCacheRevocationTests.cs` | 208 | `a22c99001020aa2d6e8075bacf484e2f43f623e69d75cca6e7cfc7470bf897fa` |
| `docs/verification/artifacts/m2/security/revocation-timing.csv` | 4 | `680f57b6a706d3943822d8ad90f619dfe1ca4a15d92e90d1131cb27b4620a425` |
| `docs/verification/artifacts/m2/test-results/t03-s03-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m2/test-results/t03-s03-build.log` | 74 | `208f343bd086e99620b509192e620b7629d6edccf2a9b81b3fb1542aab720955` |
| `docs/verification/artifacts/m2/test-results/t03-s03-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m2/test-results/t03-s03-unit-focused.log` | 5 | `a7b86eaeea5f8bada035addaeedef09a5bb0f646c6270bb5a5ab0930a727fb8c` |
| `docs/verification/artifacts/m2/test-results/t03-s03-unit-full.log` | 5 | `81d126cfd474d6c23ca7f0eb72ab553f982dd3505932946e1f222d7356617c94` |
| `docs/verification/artifacts/m2/test-results/t03-s03-architecture.log` | 5 | `d8f4656a4680fd3c90e7d3f2fdb98a47e5085020b8c9f4ff0e01fc95472e8706` |
| `docs/verification/artifacts/m2/test-results/t03-s03-rls.log` | 18 | `137079e6692aecaa9c06220d800f25c52fce5a40b3254d783c070a4c79836d5f` |
| `docs/verification/artifacts/m2/test-results/t03-s03-s3-contract.log` | 19 | `f07354425edbfbd3162548601f144eedecb11dafed6fcfbc10b801946cc63e05` |
| `docs/verification/artifacts/m2/test-results/t03-s03-x0-regression.log` | 32 | `eca599293be78be856cf70f5d61b12ca097f6cab99ca29517e00c8791ce44376` |
| `docs/verification/artifacts/m2/test-results/t03-s03-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

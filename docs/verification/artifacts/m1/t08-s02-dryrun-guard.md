# CVNA-M1-T08-S02 dry-run 报告与删除防护

- 父任务：`CVNA-M1-T08`（Orphan GC、双后端契约矩阵与存储安全验证）
- 子任务：`CVNA-M1-T08-S02`（输出 dry-run 清单并实现禁止删除已引用/受保护对象的守卫）
- 完成判据：dry-run 与引用数据一致；保护对象删除数为 0
- 完成日期：`2027-01-02`

## 1. 任务定义与范围

依据 `08`：输出 dry-run 清单，并实现删除守卫，保证已引用对象、受保护对象（Manifest/导出临时引用或保留保护）、宽限期内对象及授权前缀外对象不会进入删除允许集。

实现范围：
- [OrphanDryRunReport.cs](../../../../src/modules/Storage/CloudVNA.Modules.Storage.Application/Orphans/OrphanDryRunReport.cs)：`OrphanDryRunReport` 记录租户/Profile/桶/前缀/宽限期/生成时间/将删除清单/各排除原因计数，`ToCanonicalJson()` 输出键序固定、条目按键排序的确定性 JSON；`OrphanDeleteGuard.Filter` 对拟删除清单按当前引用快照逐项重判，非法项 100% 进入 `Blocked` 并给出稳定原因。
- 单元证据 [StorageOrphanGcTests.cs](../../../../tests/unit/CloudVNA.UnitTests/StorageOrphanGcTests.cs)（`Requirement=CVNA-M1-T08-S02`，1 个用例）：输入顺序打乱两次生成报告 JSON 逐字节相等；拟删除清单包含已引用/受保护/宽限期内/前缀外对象时，仅有效候选进入 `Allowed`，4 项被拦截且原因精确。

## 2. 验证记录

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁定还原 | `dotnet restore CloudVNA.sln --locked-mode` → [t08-s02-restore.log](test-results/t08-s02-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t08-s02-build.log](test-results/t08-s02-build.log) | Pass（0 Warning / 0 Error） |
| 格式检查 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t08-s02-format.log](test-results/t08-s02-format.log) | Pass（`FORMAT_EXIT=0`） |
| 聚焦单元测试 | `dotnet test ... --filter "Requirement=CVNA-M1-T08-S02"` → [t08-s02-unit-focused.log](test-results/t08-s02-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `dotnet test tests/unit/CloudVNA.UnitTests/...` → [t08-s02-unit-full.log](test-results/t08-s02-unit-full.log) | Pass（258/258） |
| 架构测试 | `dotnet test tests/architecture/CloudVNA.ArchitectureTests/...` → [t08-s02-architecture.log](test-results/t08-s02-architecture.log) | Pass（52/52） |
| RLS 原语回归 | `bash scripts/postgres/run-rls-primitive-tests.sh` → [t08-s02-rls.log](test-results/t08-s02-rls.log) | Pass（53/53） |
| S3 契约测试 | `bash scripts/storage/run-s3-provider-contract-tests.sh` → [t08-s02-s3-contract.log](test-results/t08-s02-s3-contract.log) | Pass（40/40） |
| X0 门禁回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t08-s02-x0-regression.log](test-results/t08-s02-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`，`SRC_DIFF_STAT: 0 lines`） |
| 治理配置检查 | `python3 scripts/ci/check-governance-config.py` → [t08-s02-governance.log](test-results/t08-s02-governance.log) | Pass（`result: PASS`，`findings: []`） |

首跑失败记录（真实保留）：
- 本子任务聚焦单元测试首次运行即通过（1/1）；无失败重试。

## 3. 断言与判据证据

- 单元断言输出：`T08_S02_DRYRUN_GUARD=PASS deterministic=true would_delete=1 blocked=4 protected_deleted=0 referenced_deleted=0`。
- 一致性证据：`WouldDelete` 与 `OrphanDeleteGuard.Filter` 的 `Allowed` 键集合相等；`Blocked` 原因分别为 `Referenced`/`Protected`/`WithinGracePeriod`/`OutsideProfilePrefix`；受保护对象删除数 = 0、已引用对象删除数 = 0。

## 4. 结论与后续

- `CVNA-M1-T08-S02` 完成判据满足：dry-run 清单确定性可复核，删除守卫 100% 拦截已引用/受保护/宽限期内/越界对象。
- 下一子任务：`CVNA-M1-T08-S03`（GC Worker 与宽限期执行）。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `src/modules/Storage/CloudVNA.Modules.Storage.Application/Orphans/OrphanDryRunReport.cs` | 170 | `a3eee764259a8ff6f8947f31a564b7861668ff49fcc24c129ccd704349b177c1` |
| `tests/unit/CloudVNA.UnitTests/StorageOrphanGcTests.cs` | 210 | `41696f239382a7919885e2f0d46f1e4de37a5eabfbbf08793386bcaad0981ad9` |
| `docs/verification/artifacts/m1/test-results/t08-s02-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m1/test-results/t08-s02-build.log` | 74 | `9ec8a92b1e4294016aed9a5a8b80980eaf703d670cebcf3744a5a48dea094c02` |
| `docs/verification/artifacts/m1/test-results/t08-s02-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m1/test-results/t08-s02-unit-focused.log` | 5 | `7f7695af9a24bcf244ac0051ceb8816a18f07091610515c6775939cceae0a9ee` |
| `docs/verification/artifacts/m1/test-results/t08-s02-unit-full.log` | 5 | `f503fbe7df97c32eb137cdb3c3c6bad039f93dcb81a48e59c5cfa611c26b8db1` |
| `docs/verification/artifacts/m1/test-results/t08-s02-architecture.log` | 5 | `5fc03fcf5701c304eb389b2b9a3d196173353fdcea3c84aa57e3bc9a78cf49bb` |
| `docs/verification/artifacts/m1/test-results/t08-s02-rls.log` | 18 | `c147a53c12f5207835cdf9db8e55d034a6cf065df8956dcce47d1b2b86a63a88` |
| `docs/verification/artifacts/m1/test-results/t08-s02-s3-contract.log` | 19 | `c98cdaf589990090ed03e8c865c5bc306094d7b85690fbce7795c313f18ab0f4` |
| `docs/verification/artifacts/m1/test-results/t08-s02-x0-regression.log` | 32 | `c227fa3cf2603053235c5a1d442ddd61a866ad8ee2291434dd3a4dbed6bc950d` |
| `docs/verification/artifacts/m1/test-results/t08-s02-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

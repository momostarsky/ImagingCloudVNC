# CVNA-M1-T02-S04 交付与验证证据：S3 契约与集成测试（TC-STO-007~009/017）

## 1. 元数据

| 字段 | 值 |
|---|---|
| 需求编号 | `CVNA-M1-T02-S04` |
| 所属主任务 | `CVNA-M1-T02`（S01/S02/S03/S04 全部完成，按全量 AND 为 `Done`/`100%`） |
| 里程碑 / 阶段 | `M1`（`执行中`，`E1 = Pass` 2026-12-31，按 `CR-Gate-2026-0001` 本地等价环境；`X1` 未启动） |
| 架构基线 | `CVNA-ARCH-1.2.1` |
| 基线提交 | `3706c66`（`main`，`CVNA-M1-T02-S03` 合入后） |
| 取证日期（UTC） | `2026-12-31` |
| 依赖/契约依据 | PRD §7.1、§8.3（Must）；NFR-03（1 GiB 流式对象单实例 RSS 增量 <256 MiB）；ADR-002、ADR-017；`CVNA-M1-T02-S04` 任务验收“执行 TC-STO-007~009/017 相关测试并归档；测试报告与原始日志可核验” |
| 验收范围 | 新增 TC-STO-007 多尺寸流式 Put/Get/Head/Exists 契约测试；在固定 cgroup 内存限额下执行 TC-STO-017 1 GiB 流式 Put/Get 单并发与 10 并发 RSS 预算、SHA-256 一致性测试；复跑 TC-STO-008/009（Multipart）与 S01/S02/S03 全量回归；归档测试日志、RSS 原始采样 CSV 与静态检查 |
| 非本子任务范围 | 真实 AWS S3 契约矩阵与真实 AWS 补证 `R-022`（保持 Open）；`M1-T09` 双后端矩阵；`M3` 系统测试 S2（5 轮、512 MiB 与 1 GiB 对比）在后续阶段复验；应用层对象状态机/GC/加密不在本子任务 |
| 生产代码变更 | 无（`src/` 零改动；本子任务仅新增测试、测试支撑文件、运行脚本与证据/进度文档） |
| 个人开发者签署 | `Hansen`（个人开发者模式，按角色帽权自评；无第二独立评审人，不冒签外部角色） |

## 2. 产物清单与 SHA-256

| 产物 | SHA-256 |
|---|---|
| `tests/integration/CloudVNA.S3ProviderContractTests/S3ContractEvidenceTests.cs` | `478b7d769febfb3a07576262e60ff6754ff39ae3e19b0939b31767081eb118df` |
| `tests/integration/CloudVNA.S3ProviderContractTests/S3StreamingTestSupport.cs` | `7dc98e9fc8dee7f13ac6ce74a68675423fae12d4baee48f00d993f24a1c4b117` |
| `tests/integration/CloudVNA.S3ProviderContractTests/S3StreamingMemoryContractTests.cs` | `3c745c63d35c91ff8ac67119198c852ea966982d68cab591b40281460be74dc3` |
| `tests/integration/CloudVNA.S3ProviderContractTests/CloudVNA.S3ProviderContractTests.csproj` | `7a6063448e780d5e635fa2b3d139daf55477509ed5a350a2d34c10bd0c501264` |
| `tests/integration/CloudVNA.S3ProviderContractTests/packages.lock.json` | `b41383beea9a0fb0de5b8a5daa9058805dc04193f1c3d6eea2b7564f8eddae93` |
| `scripts/storage/run-s3-provider-contract-tests.sh` | `820961c4b4e70916400537202679a7bf1f16c1148d0ffdb61394a2f0b0c71eaf` |
| `scripts/storage/run-s3-streaming-memory-tests.sh` | `cf71b45dfa55af0c9acc3d31a559ed4fa2386c321ac54b3d89008db5783c628b` |
| `docs/verification/artifacts/m1/perf/s3-streaming-rss.csv` | `8fa1ca18182c17c56cf728c5b32d7bc18af245c6116ba3ed1a5c05f007c84f38` |
| `docs/verification/artifacts/m1/test-results/t02-s04-restore.log` | `40d104602671164ab3958225da3e1c8cabd55f0251d6df6bc911d9d5a24f44ce` |
| `docs/verification/artifacts/m1/test-results/t02-s04-build.log` | `79b74c7c4169d797b4e7a78a75c1c8354c93834f5d363aa4c585c4231c5fee54` |
| `docs/verification/artifacts/m1/test-results/t02-s04-s3-contract.log` | `5330e583c69b9383b83f1986f09e2d3ad2a3a2290dfd82a90a479e558f350909` |
| `docs/verification/artifacts/m1/test-results/t02-s04-s3-memory.log` | `45dd6991da029d7a4dd8d2b869bcee647065ae7923321792b5f437d7abce4fa7` |
| `docs/verification/artifacts/m1/test-results/t02-s04-unit.log` | `9e52db7f750cdef8abcba6622b6ee826834f0885c6b26f6ac242c8b87aff2092` |
| `docs/verification/artifacts/m1/test-results/t02-s04-architecture.log` | `8f62cc58f82c0303419856bd8eb81963cdaa5674d0a570f1cd60160f1785a569` |
| `docs/verification/artifacts/m1/test-results/t02-s04-rls-regression.log` | `7ea801ed1f50dd1191ac54c8efef43cb172b2e35c1eabc025ddc65985a8fa3fe` |
| `docs/verification/artifacts/m1/test-results/t02-s04-static-checks.log` | `e38c0f935026b8817be58207fccde695770a4c478a6c9701afd7c63bd71370c8` |
| `docs/verification/artifacts/m1/test-results/t02-s04-x0-regression.log` | `e2ccec1febfc2fd4d0e7463f79752d8bb872cafde2c7b5156633d7a9c522fde3` |

> 测试工程新增 3 个源文件（契约测试 1、内存预算测试 1、测试支撑 1），未新增 NuGet 包；`packages.lock.json` 未变更且经 `--locked-mode` 复核。S01/S02/S03 历史证据日志与产物哈希保持不变。

## 3. 测试与证据实现摘要

| 测试项 | 实现与边界 |
|---|---|
| `TC-STO-007` 多尺寸流式 Put/Get/Head/Exists | 使用不可寻址（`CanSeek=false`、禁止 `Length/Position`）的确定性高熵流，依次上传 `1 KiB`、`64 KiB`、`4 MiB`、`32 MiB`；`PutAsync` 源流边读边增量计算 SHA-256（无整对象缓冲），随后校验 `Head` 元数据/长度/ContentType、`Exists=true`、`GetAsync` 流式读取长度与 SHA-256 一致；缺失对象断言 `Exists=false`、`Head=null`、`Get=null`（Provider 契约的 NotFound 非 500 语义，与 S01/S02/S03 保持一致），不抛通用 500 |
| `TC-STO-017` 单并发 1 GiB | 16 MiB Multipart 热身后采集基线；`1 GiB = 1073741824` 字节按默认 8 MiB 分片上传（128 片），校验 Multipart ETag 后缀 `-128` 与长度；随后流式下载并校验 SHA-256 全等；采样间隔 50ms 读取 `/proc/self/status` `VmRSS` 与 cgroup `memory.current`；进程运行在 `systemd-run --user --scope -p MemoryMax=1G -p MemorySwapMax=0` 固定 cgroup 限额下 |
| `TC-STO-017` 10 并发 1 GiB | 单进程创建 10 个独立 Provider/客户端，热身并采样基线；10 路并发各自上传 1 GiB（合计 10 GiB、每对象 128 片），再 10 路并发下载并校验 SHA-256 一致（10/10）；同一 50ms RSS/cgroup 采样器记录峰值，断言 `RSS 增量 < 256 MiB`、cgroup 峰值不超过固定限额且无 OOM |
| `RSS` 原始 CSV | 单场景独立测试进程（`process_isolation=per_scenario`），写入 `docs/verification/artifacts/m1/perf/s3-streaming-rss.csv`（433 条采样数据行 + 表头），字段含 `scenario,phase,elapsed_ms,rss_mib,cgroup_memory_current_mib,cgroup_memory_limit_mib,managed_heap_mib`；静态检查校验 CSV 重算增量与日志标记一致 |
| `TC-STO-008`/`009` 回归 | 复跑 S02 Multipart 5 项：默认 8 MiB 分片 103 MiB、最小 5 MiB 分片 103 MiB、Abort 清理、源流失败中断清理、非法参数/键校验；全部通过 |
| S01/S03 回归 | 复跑 S01 流式/隔离/2 MiB 往返、S03 错误映射/超时/重试边界 10 项故障注入；全部通过 |
| 运行分工 | `run-s3-provider-contract-tests.sh` 默认过滤 `S3StreamingMemoryContractTests`，保持 S01–S04 快速契约套件 21 项；`run-s3-streaming-memory-tests.sh` 负责固定限额下的 TC-STO-017 2 项重测试；旧 S01/S02/S03 日志不重写 |

## 4. 验证执行记录（本地等价 MinIO + 本地固定 cgroup，`LOCAL_EQUIVALENT_NOT_AWS`）

| 验证项 | 命令/夹具 | 结果 |
|---|---|---|
| 锁定依赖还原 | `dotnet restore CloudVNA.sln --locked-mode` | 退出码 0（`t02-s04-restore.log`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` | 0 Warning / 0 Error（`t02-s04-build.log`） |
| S3 快速契约套件 | `scripts/storage/run-s3-provider-contract-tests.sh --logger "console;verbosity=detailed"` | 21/21 通过（`t02-s04-s3-contract.log`）：S01 5 + S02 5 + S03 10 + S04 TC-STO-007 1 |
| TC-STO-007 输出 | 多尺寸流式对象 + 缺对象语义断言 | `TC_STO_007=PASS sizes=1024,65536,4194304,33554432 head_lengths_match=true sha256_all_match=true exists_true=true missing_exists=false missing_head=null missing_get=null missing_no_500=true source_seekable=false` |
| TC-STO-017 单并发 1 GiB | `systemd-run --user --scope -p MemoryMax=1G -p MemorySwapMax=0` 独立进程 | `TC_STO_017_SINGLE=PASS object_size_bytes=1073741824 parts=128 upload_ms=6135 download_ms=653 sha256_match=true rss_baseline_mib=110.71 rss_peak_mib=148.62 rss_delta_mib=37.91 threshold_mib=256.00 cgroup_limit_mib=1024.00 cgroup_peak_mib=642.52 oom=false` |
| TC-STO-017 10 并发 1 GiB | 同上，独立进程/固定限额 | `TC_STO_017_CONCURRENCY_10=PASS workers=10 object_size_bytes=1073741824 total_bytes=10737418240 parts_per_object=128 upload_ms=12172 download_ms=2764 sha256_match_count=10/10 rss_baseline_mib=199.88 rss_peak_mib=257.41 rss_delta_mib=57.53 threshold_mib=256.00 cgroup_limit_mib=1024.00 cgroup_peak_mib=777.75 oom=false` |
| TC-STO-017 原始采样 | `docs/verification/artifacts/m1/perf/s3-streaming-rss.csv`（433 采样行；两场景；50ms 间隔） | 单并发增量 37.91 MiB（基线 110.71 / 峰值 148.62）；10 并发增量 57.53 MiB（基线 199.88 / 峰值 257.41）；cgroup 峰值分别 642.52 / 777.75 MiB，均 <1024 MiB 固定限额；CSV 重算与日志标记一致 |
| 内存套件日志 | `scripts/storage/run-s3-streaming-memory-tests.sh --logger "console;verbosity=detailed"` | 2 个场景进程各 1/1 通过（`t02-s04-s3-memory.log`）；两场景均 `sha256_match=true`/`10/10`、`oom=false` |
| 单元测试回归 | `dotnet test tests/unit/CloudVNA.UnitTests/... -c Release --no-build` | 91/91 通过（`t02-s04-unit.log`） |
| 架构测试回归 | `dotnet test tests/architecture/CloudVNA.ArchitectureTests/... -c Release --no-build` | 52/52 通过（`t02-s04-architecture.log`） |
| PostgreSQL RLS 回归 | `scripts/postgres/run-rls-primitive-tests.sh` | 41/41 通过（`t02-s04-rls-regression.log`） |
| 格式检查 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` | 退出码 0（无输出） |
| 静态检查 | 测试边界/固定限额/50ms 采样/CSV 一致性/生产代码零改动/回归计数/进度文档同步/凭证样本零出现 | `STATIC_CHECKS_PASS= True`（`t02-s04-static-checks.log`） |
| X0 冻结证据回归 | `scripts/verify-x0-gate-t10-review.sh` | `PASS_COUNT=12 FAIL_COUNT=0`（`t02-s04-x0-regression.log`） |

> 固定内存限额基线：`systemd-run --user --scope -p MemoryMax=1G -p MemorySwapMax=0`，两场景分别以独立 `dotnet test` 进程运行；测试进程读取自身 cgroup v2 `memory.max` 并断言其为有限值（1024 MiB）且 `memory.current` 峰值未超限。MinIO 使用一次性本地镜像 `cvna-sp0b-minio:release-2025-07-23t15-54-02z`（镜像摘要 `official-minio-release-mirror-eef6581f6509f43ece007a6f2eb4c5e3ce41498c8956e919a7ac7b4b170fa431`），临时数据目录在脚本退出时清理；测试日志不输出凭据，静态检查确认凭据样本出现次数为 0。上述结果均为本地等价环境，不代表真实 AWS 验证，`R-022` 保持 `Open`。

## 5. 验收判据对照与残余事项

| 判据 | 证据 | 结论 |
|---|---|---|
| 执行 `TC-STO-007~009/017` 相关测试 | `TC_STO_007=PASS`；`TC_STO_008_DEFAULT/MIN_PART=PASS`；`TC_STO_009_ABORT/STREAM_FAILURE=PASS`；`TC_STO_017_SINGLE/CONCURRENCY_10=PASS`；21 项快速契约 + 2 项内存场景全部通过 | Pass（本地等价） |
| 测试报告与原始日志可核验 | 本证据文档 + 8 份 `t02-s04-*.log` + `s3-streaming-rss.csv`；SHA-256 均按仓库当前文件计算；`STATIC_CHECKS_PASS= True` | Pass |
| NFR-03 单实例 RSS 增量 <256 MiB | 单并发增量 37.91 MiB、10 并发增量 57.53 MiB，均远低于 256 MiB；固定 cgroup 1 GiB/无 Swap 下无 OOM；cgroup 峰值 642.52 / 777.75 MiB | Pass（本地等价） |
| 1 GiB 不可压缩数据流式 SHA-256 100% 一致 | 单并发 `sha256_match=true`；10 并发 `sha256_match_count=10/10`；使用确定性高熵 SplitMix64 流边生成边摘要，无整对象内存缓冲 | Pass |
| 既有契约回归 | S01 5/5、S02 5/5、S03 10/10、单元 91/91、架构 52/52、RLS 41/41、X0 12/12 全部通过 | Pass |
| 不越界、不伪造 | 未改动生产源代码；未宣称真实 AWS、`M1-T09` 双后端矩阵、`M3` S2 完整压测或 `X1=Pass`；真实 AWS 补证 `R-022` 保持 Open；无第二独立评审人 | 已标注 |

- **个人开发者签署**：`Hansen` 以角色帽权审阅测试范围、固定 cgroup 限额执行、1 GiB 单/10 并发 RSS 数据、SHA-256 一致性、CSV 原始采样与回归日志，确认 `CVNA-M1-T02-S04` 完成。
- **父任务与进度**：`CVNA-M1-T02` 四子项（S01–S04）全部 `Done`，按全量 AND 父任务为 `Done`/`100%`；`M1` 子任务 `Done` 7/34（`20.59%`）、主任务 `2/10`（`CVNA-M1-T01`、`CVNA-M1-T02`）、加权进度 `20%`；全项目子任务 `Done` 45/366（`12.30%`）、主任务 `12/100`、父任务层加权进度 `12.0%`。历史 X0 快照 `10.0%` 短语保留；未修改 M0/X0 冻结证据。
- **残余事项**：`R-022` 真实 AWS 补证 Open；`M1-T09` 将在后续完成 MinIO 与真实 AWS 双后端矩阵；`M3` 系统测试 S2（5 轮、512 MiB 对比）在后续阶段执行；`X1` 未评审。

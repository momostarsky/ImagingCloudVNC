# CVNA-M1-T04-S03 并发覆盖与版本竞争验证证据

- 日期：2027-01-01
- 分支：`feat/m1-t04-s03-concurrency-evidence`
- 任务定义：[08_里程碑子任务分解与依赖关系.md](../../../dev/08_里程碑子任务分解与依赖关系.md) `CVNA-M1-T04-S03`（并发测试与证据：执行并发覆盖/版本竞争测试并归档；判据：无静默覆盖；测试报告可核验）
- 关联用例：`TC-STO-010`（条件写与不可变防覆盖保护）、`TC-STO-011`（版本读取与定点 `objectVersionId` 校验）
- 依赖：`CVNA-M1-T04-S02`（条件写与不可变保护实现，证据见 [t04-s02-conditional-immutability.md](t04-s02-conditional-immutability.md)）

## 1. 范围与实现摘要

1. **纯测试与证据子任务**：`src/` 生产代码 0 行变更（`StorageObjectStore.cs`、`S3WriteConditions.cs` 与 S02 证据哈希完全一致）；本次仅新增并发单元测试、MinIO 并发契约测试与本证据文档，并同步 `04`/`05`/`09`。
2. **并发单元测试**（`StorageObjectConcurrencyTests`，4 个 `[Fact]`，Trait `CVNA-M1-T04-S03`）：使用线程安全的内存 S3 Provider 替身，在锁内原子执行条件判定与提交，覆盖并发写一次、版本化 `If-Match` 竞争、固定版本并发读与多 Key 并发隔离。
3. **MinIO 并发契约测试**（`S3ConcurrencyContractTests`，4 个 `[Fact]`，Trait `CVNA-M1-T04-S03`）：对真实 MinIO 并行发起 16 路 `WriteOnceAsync`、16 路版本化 `If-Match`、读 80 次 + 写 8 路的混合竞争及 4 路 Multipart `WriteOnce`。
4. **并发对齐方式**：各普通并发用例通过 `TaskCompletionSource<bool>` 栅栏同时放行全部任务，以真实并行请求触发竞争；两个版本竞争混合读取用例另设受控双向握手（读取 v1 前 1024 字节未到 EOF → 信号 `readBeforeCommit` → 放行写者 → 胜者提交 v2 信号 `v2Committed` → 读取剩余字节并校验），双向均设 20s 超时并断言 `handshakeInterleaved=true`，确定性覆盖“v1 读取未到 EOF 时 v2 已提交”交错；不使用基于 sleep 的时序断言。

## 2. 测试与验证结果

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁文件恢复 | `dotnet restore CloudVNA.sln --locked-mode` → [t04-s03-restore.log](test-results/t04-s03-restore.log) | Pass（`All projects are up-to-date for restore.`） |
| Release 构建（warnings-as-errors） | `dotnet build CloudVNA.sln -c Release --no-restore` → [t04-s03-build.log](test-results/t04-s03-build.log) | Pass（0 Warning / 0 Error） |
| 代码格式 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t04-s03-static-checks.log](test-results/t04-s03-static-checks.log) | Pass（`FORMAT_VERIFY_NO_CHANGES= True`） |
| S03 聚焦单元测试 | `Requirement=CVNA-M1-T04-S03` → [t04-s03-unit-focused.log](test-results/t04-s03-unit-focused.log) | Pass（4/4：并发 WriteOnce、版本化 `If-Match` 竞争、版本竞争下固定读取、多 Key 并发隔离） |
| 全量单元测试 | `CloudVNA.UnitTests` → [t04-s03-unit.log](test-results/t04-s03-unit.log) | Pass（174/174，较 S02 新增 4 项并发测试） |
| 架构测试 | `CloudVNA.ArchitectureTests` → [t04-s03-architecture.log](test-results/t04-s03-architecture.log) | Pass（52/52） |
| RLS 集成回归 | `scripts/postgres/run-rls-primitive-tests.sh` → [t04-s03-rls-regression.log](test-results/t04-s03-rls-regression.log) | Pass（45/45） |
| S3 Provider 契约（MinIO） | `scripts/storage/run-s3-provider-contract-tests.sh` → [t04-s03-s3-contract.log](test-results/t04-s03-s3-contract.log) | Pass（30/30，26 项既有回归 + 4 项新增并发契约） |
| X0 门禁评审回归 | `scripts/verify-x0-gate-t10-review.sh` → [t04-s03-x0-regression.log](test-results/t04-s03-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`，`SRC_DIFF_STAT: 0 lines`） |
| 治理配置检查 | `python3 scripts/ci/check-governance-config.py` → [t04-s03-static-checks.log](test-results/t04-s03-static-checks.log) | Pass（`result: PASS`，`findings: []`，9 个 requiredChecks） |
| 静态校验 | 源码不变性/并发断言/测试计数/文档同步/格式/治理 → [t04-s03-static-checks.log](test-results/t04-s03-static-checks.log) | Pass（`S04_STATIC_CHECKS_PASS= True`，`S04_FAILED_CHECKS= 0`） |

## 3. 并发用例证据

### 3.1 单元级并发（TC-STO-010 / TC-STO-011）

- `Concurrent_write_once_same_object_allows_exactly_one_winner_and_no_silent_overwrite`：每轮 24 个并发写者竞争同一对象，共 3 轮。每轮恰好 1 个成功、23 个抛出 `STORAGE_OBJECT_CONFLICT`（内嵌 `S3ProviderException` 为 `Conflict`、非重试、HTTP 412），Provider 提交计数每轮仅 +1；落盘字节与成功者负载一致、SHA-256 一致、ETag 等于成功者记录；固定版本读取 `IntegrityVerified=true` 且字节一致；竞争结束后追加 sentinel 覆盖写仍被拒绝，已提交字节与 ETag 不变（静默覆盖 0）。
- `Concurrent_versioned_if_match_updates_allow_exactly_one_v2_and_preserve_v1`：先写 v1（版本 `v-1`），24 个写者以 `If-Match: ETag(v1)` 并发写不同负载；恰好 1 个成功生成 `v-2`，其余 23 个返回 `Conflict`/412/非重试；使用已过期 v1 ETag 再写入返回 `Conflict`；v1 与 v2 定点读取分别得到各自字节、`IntegrityVerified=true`、版本 ID 与元数据一致。
- `Concurrent_fixed_version_reads_stay_consistent_while_version_race_commits_v2`：8 个读者各循环 10 次固定读取 v1（合计 80 次），与 8 个 `If-Match(v1)` 写者并发；读者完成 80/80、字节错配 0、完整性校验失败 0；写者 1 成功、7 冲突；竞争结束后 v1 仍为原始字节、v2 为胜者字节。另设受控握手读者：先读 v1 前 1024 字节（未到 EOF，`IntegrityVerified` 仍为 false）并信号 `readBeforeCommit`，主流程收到后（20s 超时）才放行写者；胜者提交 v2 并信号 `v2Committed` 后，握手读者确认 Provider 最新 ETag 已非 v1 ETag，再读完剩余字节，断言 `IntegrityVerified=true`、全量字节等于 v1 且 `handshakeInterleaved=true`。
- `Concurrent_write_once_across_multiple_keys_has_one_winner_per_key_without_cross_key_conflicts`：8 个对象 × 6 个写者 = 48 个并发任务；每个对象恰好 1 成功/5 冲突、总提交 8 次；各 Key 落盘字节与各自胜者一致，无跨 Key 误冲突。

### 3.2 真实 MinIO 并发契约（TC-STO-010 / TC-STO-011）

- `TcSto010_concurrent_write_once_race_allows_exactly_one_winner_and_no_silent_overwrite`：16 路并发 `StorageObjectStore.WriteOnceAsync` 写同一新对象，结果 1 成功、15 个 `STORAGE_OBJECT_CONFLICT`（内层 `S3ProviderException` 为 `Conflict`、非重试、HTTP 409/412）、非预期异常 0；HEAD 的 ETag/长度等于胜者记录，固定版本读取 `IntegrityVerified=true` 且字节与胜者一致，SHA-256 等于真实字节摘要且与 ETag 不相等；再次 sentinel 写入被拒绝后 HEAD 与读取仍保持原始字节与 ETag 不变（静默覆盖 0）。
- `TcSto010_concurrent_versioned_if_match_race_allows_single_v2_and_preserves_v1`：版本控制 Bucket 先写 v1（真实版本 ID），16 路并发 `PutAsync` 携带 `If-Match: ETag(v1)` 写不同负载；恰好 1 个成功生成新版本 v2，15 个冲突（409/412、非重试）；过期 v1 ETag 补充条件写仍冲突；最新 HEAD 的 ETag/长度等于 v2 胜者；v1、v2 固定版本读取均 `IntegrityVerified=true` 且字节各自匹配、`Info.VersionId` 精确对应。
- `TcSto011_concurrent_fixed_version_reads_remain_consistent_during_version_race`：8 个读者 × 10 次固定读取 v1（80 次）与 8 个版本化 `If-Match(v1)` 写者并发；读者错配 0、完整性失败 0、读取异常 0；写者 1 成功/7 冲突；竞争结束后 v1 保持原字节、v2 为胜者字节且完整性校验通过（撕裂读 0）。另设真实 MinIO 流受控握手读者：读取 v1 响应流前 1024 字节（未到 EOF，`IntegrityVerified=false`）并信号 `readBeforeCommit`，收到确认后才放行写者（20s 超时）；胜者提交 v2 信号 `v2Committed` 后，握手读者先 HEAD 确认最新 ETag 已非 v1 ETag 且长度为 v2 的 4096 字节，再读完剩余 v1 字节并断言 `IntegrityVerified=true`、全量字节等于 v1 且 `handshakeInterleaved=true`。
- `TcSto010_concurrent_multipart_write_once_race_allows_exactly_one_winner`：4 路并发 5 MiB + 2 KiB（2 分片）`PutMultipartAsync` 携带 `S3WriteConditions.WriteOnce`；恰好 1 个成功，ETag 形如 `<32位十六进制>-2`，其余 3 个在完成分片时返回 `Conflict`（409/412、非重试）；HEAD 与固定读取确认胜者字节、SHA-256 与完整性，ETag 未被当作 SHA-256。

### 3.3 审查反馈闭环

- PR 审查意见指出原并发读取用例虽并行放行任务，但仍可能读者与写者在时序上未真正交错。已在单元与 MinIO 契约两个版本竞争用例中加入带 20s 超时的受控双向握手（`readBeforeCommit` / `v2Committed`）并断言 `handshakeInterleaved=true`，确定性覆盖「v1 读取尚未到 EOF 时 v2 已提交、随后继续读取仍得到完整 v1 原始字节」；修复后全量门禁日志已重新生成并归档。

### 3.4 边界与后续移交

- 本任务在本地 MinIO 等价环境验证真实 HTTP 条件写与版本竞争的原子性；真实 AWS S3 双后端（MinIO + AWS S3）并发矩阵与跨后端差异仍按计划由 `CVNA-M1-T09` 承接。
- 数据库层的“重复完成同一幂等上传返回同一 `StorageObject` 记录”依赖入库/Manifest 与持久化记录流水线，属于后续里程碑任务；本任务已验证存储层失败方不产生新元数据且不会覆盖已提交字节。
- 本地 MinIO 未启用 KMS，真实 SSE-KMS 对象与 KMS 故障并发仍是 `CVNA-M1-T05`/`CVNA-M1-T09` 的验证范围（与 S02 边界一致）。

## 4. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `src/modules/Storage/CloudVNA.Modules.Storage.Application/Objects/StorageObjectStore.cs`（未改动） | 293 | `47728fea8557580d31a5e434853e722245595aef0dce3e5bb4f6eede499ecc39` |
| `src/modules/Storage/CloudVNA.Modules.Storage.Application/S3/S3WriteConditions.cs`（未改动） | 76 | `b2c469f925836789a7286194fc75ffa6158966136d6e2f9705e1dbd628035188` |
| `tests/unit/CloudVNA.UnitTests/StorageObjectConcurrencyTests.cs` | 695 | `401df727e2bb49e44519796afcb564a90fbfec4b01c3144719e40a06f6ba10ba` |
| `tests/integration/CloudVNA.S3ProviderContractTests/S3ConcurrencyContractTests.cs` | 639 | `52136e0fc2f71daf9afa89b88ec1552d06434fd08318d90cd4323139fa502998` |
| `docs/verification/artifacts/m1/test-results/t04-s03-restore.log` | 2 | `40d104602671164ab3958225da3e1c8cabd55f0251d6df6bc911d9d5a24f44ce` |
| `docs/verification/artifacts/m1/test-results/t04-s03-build.log` | 73 | `39665d55284d9656c8e5910ed857f67b819599da48db256ff818e0a3c13f4466` |
| `docs/verification/artifacts/m1/test-results/t04-s03-unit-focused.log` | 16 | `a4c8d4c2d702698063daf2d4d3a2961fa5713af95c60c2d69316a5e20262261a` |
| `docs/verification/artifacts/m1/test-results/t04-s03-unit.log` | 186 | `73b26516e144043512ff0ca2e1082d0e02225c4a506b0d5b135f68370d6e1ef4` |
| `docs/verification/artifacts/m1/test-results/t04-s03-architecture.log` | 64 | `d713e6b58ee0ab96b8e3477bc1f940970b239720de3f329335be30dc15042c0b` |
| `docs/verification/artifacts/m1/test-results/t04-s03-rls-regression.log` | 70 | `f98d5221367ad2f600604aedd256cf5697d4c78a253299fc6199520eaec7a6be` |
| `docs/verification/artifacts/m1/test-results/t04-s03-s3-contract.log` | 55 | `13b8353435f617e0c50499e232cc933b9e2833ff14185be7fb3e4824c74a20e4` |
| `docs/verification/artifacts/m1/test-results/t04-s03-x0-regression.log` | 31 | `5a0a74d3355850ca7ebfa00167da7e0b4bee265303b3627987f56d8c03d96b70` |
| `docs/verification/artifacts/m1/test-results/t04-s03-static-checks.log` | 30 | `261781b34c94d631948de213a5b01660378e018e87e64adec8242408dcaa195e` |

## 5. 结论与后续

- `CVNA-M1-T04-S03` 完成判据已满足：并发覆盖与版本竞争在单元测试和真实 MinIO 契约测试中均为「恰好一个成功、失败方稳定冲突、已提交对象静默覆盖 0、固定版本读取撕裂 0」，测试报告与日志真实可核验。
- 父任务 `CVNA-M1-T04` 三个子任务（`S01`/`S02`/`S03`）全部 `Done`，按 AND roll-up 父任务 `Done`/`100%`；M1 其余任务 `CVNA-M1-T05`–`T10` 仍 `未开始`，`X1` 未启动（子任务 `Done` 不触发里程碑准出）。
- 下一子任务：`CVNA-M1-T05-S01`（KMS/SSE-KMS 或信封加密与 AAD）。

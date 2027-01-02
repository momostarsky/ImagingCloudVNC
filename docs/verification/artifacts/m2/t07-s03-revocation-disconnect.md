# CVNA-M2-T07-S03 吊销与连接断开证据

- 日期：2027-01-02
- 分支：`feat/m1-t05-s01-encryption-contracts`（工作区未提交）
- 任务定义：[08_里程碑子任务分解与依赖关系.md](../../../dev/08_里程碑子任务分解与依赖关系.md) `CVNA-M2-T07-S03`（吊销与连接断开：吊销凭证并立即断开现有连接，新连接拒绝 ≤5s、TTL 兜底 ≤30s；判据：仅受影响连接断开）
- 关联用例：`TC-PKI-014`、`TC-PKI-015`
- 依赖：`CVNA-M2-T07-S02` 已完成

## 1. 实现范围与设计

新增 [CertificateLifecycleServices.cs](../../../../src/modules/Identity/CloudVNA.Modules.Identity.Application/Pki/CertificateLifecycleServices.cs) 中的 `CertificateRevocationService`、`ManagedConnection`/`InMemoryConnectionRegistry` 与 `CertificateStatusCache`：

1. **吊销**：要求 `certificate.revoke` 权限；按当前租户查找凭证（跨租户不可见抛 `KeyNotFoundException`）；调用 `Revoke(now, reason)` 持久化吊销时间与原因。
2. **连接断开**：按 `(tenantId, credentialId)` 精确断开受影响连接并记录 `Aborted`；其他租户/其他凭证连接不受影响。
3. **状态缓存与 SLA**：缓存 TTL 硬上限 30s（超过拒绝构造），吊销时主动失效（`InvalidationEnabled` 可模拟通知丢失），新连接校验立即回源存储拒绝吊销证书，满足 ≤5s；通知丢失时 TTL ≤30s 兜底收敛。

## 2. 测试与验证结果

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁文件恢复 | `dotnet restore CloudVNA.sln --locked-mode` → [t07-s03-restore.log](test-results/t07-s03-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t07-s03-build.log](test-results/t07-s03-build.log) | Pass（`BUILD_EXIT=0`，0 Warning / 0 Error） |
| 代码格式 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t07-s03-format.log](test-results/t07-s03-format.log) | Pass（`FORMAT_EXIT=0`） |
| S03 聚焦单元测试 | `--filter "Requirement=CVNA-M2-T07-S03"` → [t07-s03-unit-focused.log](test-results/t07-s03-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `CloudVNA.UnitTests` → [t07-s03-unit-full.log](test-results/t07-s03-unit-full.log) | Pass（290/290） |
| 架构测试 | `CloudVNA.ArchitectureTests` → [t07-s03-architecture.log](test-results/t07-s03-architecture.log) | Pass（52/52） |
| RLS 集成回归 | `scripts/postgres/run-rls-primitive-tests.sh` → [t07-s03-rls.log](test-results/t07-s03-rls.log) | Pass（57/57） |
| S3 契约回归 | `scripts/storage/run-s3-provider-contract-tests.sh` → [t07-s03-s3-contract.log](test-results/t07-s03-s3-contract.log) | Pass（40/40） |
| X0 回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t07-s03-x0-regression.log](test-results/t07-s03-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`） |
| 治理检查 | `python3 scripts/ci/check-governance-config.py` → [t07-s03-governance.log](test-results/t07-s03-governance.log) | Pass（`result: PASS`） |

## 3. 用例与断言证据

- **吊销与断开**（`Certificate_revocation_disconnects_only_affected_connections_and_rejects_new_connections_within_sla`，`Requirement=CVNA-M2-T07-S03`）：租户 A 凭证 1 的 4 条连接全部断开、`Aborted` 记录 4 条、耗时 `<5s`；凭证状态 `Revoked`、原因 `key-compromise`、`IsUsable=false`；租户 A 另一凭证连接与租户 B 的 4 条连接均未断开，`ActiveCount=5`。
- **权限与隔离**：Doctor 吊销抛 `CertificateLifecycleAuthorizationException`；租户 B 管理员吊销租户 A 凭证抛 `KeyNotFoundException`。
- **新连接与 TTL**：主动失效后缓存无条目，回源存储判定 `Revoked`；模拟通知丢失时缓存陈旧，推进 29s 仍命中，推进至 31s（超过 30s TTL）后失效并回源判定 `Revoked`；缓存 TTL 等于 30s 硬上限；吊销凭证 2 时仅断开其 1 条连接，`ActiveCount=4`。

## 4. 结论与后续

- `CVNA-M2-T07-S03` 完成判据满足：吊销立即断开受影响连接、跨租户/其他凭证隔离、新连接拒绝满足 ≤5s 与 TTL ≤30s 兜底。
- 证据边界：内存连接注册表与可控时钟验证；真实 Gateway VNC 连接断开联调依赖 `XGW-003`/`XGW-004`（未回传）。
- 下一子任务：`CVNA-M2-T07-S04`（证书生命周期负向测试与证据）。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `src/modules/Identity/CloudVNA.Modules.Identity.Application/Pki/CertificateLifecycleServices.cs` | 495 | `4d21b546b42736cc37e437136dd6a95933a9e4e98d0c7e0762cd785e640e6d10` |
| `tests/unit/CloudVNA.UnitTests/PkiLifecycleTests.cs` | 331 | `fd4236d7f86caeebdfed8f5f61c00e91e51e6bea3698bb2e7d456c40f6244b99` |
| `docs/verification/artifacts/m2/test-results/t07-s03-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m2/test-results/t07-s03-build.log` | 74 | `11c1f4f90107e7ce8937a46d96509a3f15f0537ead77b9133e9961a254638998` |
| `docs/verification/artifacts/m2/test-results/t07-s03-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m2/test-results/t07-s03-unit-focused.log` | 5 | `e330252e6647a0bdd4057e22bdf939ca8d13f79b378a9bba05977e6acd0552bd` |
| `docs/verification/artifacts/m2/test-results/t07-s03-unit-full.log` | 5 | `a1bdd9eab5408c1f21d5ec587ee702082547905c2cb3b94710579de4c0c7bbe8` |
| `docs/verification/artifacts/m2/test-results/t07-s03-architecture.log` | 5 | `3ba3cd35c2a1336830fb9bc26ef61f8abc441a77eb999a3a6e48d2604044006e` |
| `docs/verification/artifacts/m2/test-results/t07-s03-rls.log` | 26 | `2e38f85ce73d8132ac569da107545ad1bd9c507f38c456e25a8404167f3ce05a` |
| `docs/verification/artifacts/m2/test-results/t07-s03-s3-contract.log` | 27 | `123c8dcb477ccd7076248517882d9226df4f48b5965fe663b76f33fee9f35fee` |
| `docs/verification/artifacts/m2/test-results/t07-s03-x0-regression.log` | 32 | `393ea57d81b91243ce2d850ffa270a5ebb0e3a7eb7a778fe17c9d236e8c2d185` |
| `docs/verification/artifacts/m2/test-results/t07-s03-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

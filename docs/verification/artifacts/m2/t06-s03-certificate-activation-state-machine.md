# CVNA-M2-T06-S03 PendingActivation→Active 状态机与激活审计证据

- 日期：2027-01-02
- 分支：`feat/m1-t05-s01-encryption-contracts`（工作区未提交）
- 任务定义：[08_里程碑子任务分解与依赖关系.md](../../../dev/08_里程碑子任务分解与依赖关系.md) `CVNA-M2-T06-S03`（PendingActivation→Active 状态机与审计：实现证书状态机与激活审计；判据：TC-PKI-010 通过；未激活/已吊销/过期拒绝；幂等并发仅一次迁移）
- 关联用例：`TC-PKI-010`（PendingActivation 未激活拒绝/首次 mTLS 激活/幂等并发一次迁移审计）、`TC-PKI-012`（过期拒绝基础）
- 依赖：`CVNA-M2-T06-S02` 已完成

## 1. 实现范围与设计

1. **原子激活状态机**：`ICertificateCredentialStore.TryActivateAtomicAsync(tenantId, derSha256, now)` 仅当 `status='PendingActivation' AND not_before <= now AND not_after > now` 时以单条条件 UPDATE 迁移为 `Active` 并写 `activated_at`；并发/重复调用返回 `AlreadyActive` 且不产生第二次迁移。
2. **PostgreSQL 实现**：`EfCertificateCredentialStore` 在显式事务 + 事务级 `app.tenant_id` 内执行条件更新并读取结果，事务结束自动清除 GUC；其余读写走 EF Core 受租户过滤器与 RLS 约束。
3. **激活审计**：新增 `CertificateActivationService` 与 `ICertificateActivationAuditSink`：仅在本次真正发生 `PendingActivation→Active` 迁移时写入一条审计（时间、租户、凭证/ Gateway、序列号、指纹、结果、操作 MembershipId）；重复激活不追加审计。
4. **拒绝矩阵**：已吊销/已替代返回 `Revoked`；过期返回 `Expired`；尚未生效返回 `PendingButNotYetValid`；未知指纹返回 `NotFound`；凭证在激活前 `IsUsable(now)=false`。

## 2. 测试与验证结果

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁文件恢复 | `dotnet restore CloudVNA.sln --locked-mode` → [t06-s03-restore.log](test-results/t06-s03-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t06-s03-build.log](test-results/t06-s03-build.log) | Pass（`BUILD_EXIT=0`，0 Warning / 0 Error） |
| 代码格式 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t06-s03-format.log](test-results/t06-s03-format.log) | Pass（`FORMAT_EXIT=0`） |
| S03 聚焦单元测试 | `--filter "Requirement=CVNA-M2-T06-S03"` → [t06-s03-unit-focused.log](test-results/t06-s03-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `CloudVNA.UnitTests` → [t06-s03-unit-full.log](test-results/t06-s03-unit-full.log) | Pass（286/286） |
| 架构测试 | `CloudVNA.ArchitectureTests` → [t06-s03-architecture.log](test-results/t06-s03-architecture.log) | Pass（52/52） |
| RLS 集成回归 | `scripts/postgres/run-rls-primitive-tests.sh` → [t06-s03-rls.log](test-results/t06-s03-rls.log) | Pass（57/57） |
| S3 契约回归 | `scripts/storage/run-s3-provider-contract-tests.sh` → [t06-s03-s3-contract.log](test-results/t06-s03-s3-contract.log) | Pass（40/40） |
| X0 回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t06-s03-x0-regression.log](test-results/t06-s03-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`） |
| 治理检查 | `python3 scripts/ci/check-governance-config.py` → [t06-s03-governance.log](test-results/t06-s03-governance.log) | Pass（`result: PASS`） |

首跑记录：修复 CA 签名 API 用法后聚焦测试与门禁回归全绿；无额外失败重试。

## 3. 用例与断言证据

- **10 并发仅一次迁移**（`Certificate_activation_moves_pending_to_active_once_with_single_audit_and_rejects_revoked_expired`，`Requirement=CVNA-M2-T06-S03`）：10 个并发 `ActivateAsync` 恰 1 个 `Activated`、9 个 `AlreadyActive`；审计恰 1 条且 `Outcome=Activated`、`CredentialId/DerSha256` 匹配；状态变为 `Active`、`ActivatedAt` 非空、`IsUsable(BaseTime)=true`。
- **幂等**：已激活后再次调用返回 `AlreadyActive`，审计仍 1 条。
- **吊销/过期/未知**：吊销凭证返回 `Revoked` 且保持 `Revoked`；假时钟推进超过有效期返回 `Expired` 且保持 `PendingActivation`；未知指纹返回 `NotFound`；空租户/非法指纹抛 `ArgumentException`。

## 4. 结论与后续

- `CVNA-M2-T06-S03` 完成判据满足：PendingActivation 未激活不可用、首次激活迁移原子且审计唯一、吊销/过期拒绝；TC-PKI-010 通过。
- 证据边界：mTLS 握手层证书指纹传递与拒绝在 `T08-S01` 实现；本地内存存储并发验证，真实 PG 表 RLS/约束在 `T06-S02` 的 RLS 用例验证。
- 下一子任务：`CVNA-M2-T06-S04`（PKI 运维 Runbook 草案与证据）。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `src/modules/Identity/CloudVNA.Modules.Identity.Domain/CertificateCredential.cs` | 155 | `106524834d4c49bc84bb80c90987ece7a99835632f619e87fbc726a6cfefd292` |
| `src/modules/Identity/CloudVNA.Modules.Identity.Application/Pki/CertificateAuthorityService.cs` | 169 | `50c2e6d25284bb6c09190e557df652f823c15057cc260f6c8c633493f39b2df5` |
| `src/modules/Identity/CloudVNA.Modules.Identity.Application/Pki/TestMachineCertificateAuthority.cs` | 243 | `948ed9132d9cf5b52d584317b535dfb244286f594c19ea6b9ae4cc06b4179e13` |
| `src/infrastructure/CloudVNA.Infrastructure/Identity/EfCertificateCredentialStore.cs` | 108 | `4af5626dc2d00df07dead71908f9c663b0adad00711d80deac21828c884ac03b` |
| `tests/unit/CloudVNA.UnitTests/PkiCertificateTests.cs` | 239 | `3d70decde727a6f79012bbf183b9137a83ac57f944bdadb2099a47d019b088e6` |
| `docs/verification/artifacts/m2/test-results/t06-s03-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m2/test-results/t06-s03-build.log` | 74 | `7e2a75fda76dc088b18964e32538d48c5653cf37a9fc4967cb782d34f92143f3` |
| `docs/verification/artifacts/m2/test-results/t06-s03-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m2/test-results/t06-s03-unit-focused.log` | 5 | `a6d9423af814ce48411b7b8b6d68e5bf0662260738e99ce207b2edece9b84c85` |
| `docs/verification/artifacts/m2/test-results/t06-s03-unit-full.log` | 5 | `d105c1b938cef5d9c1aedc09db1398f1ff98d5fe97569cd1bb8b6667fb264c99` |
| `docs/verification/artifacts/m2/test-results/t06-s03-architecture.log` | 5 | `2d90d4745fc54e9a2b8839c7c74635b530de184a791f1effa4d5db249fe087e3` |
| `docs/verification/artifacts/m2/test-results/t06-s03-rls.log` | 26 | `9061f6c670befa720d813260bea8bc803915ded40ccda896fcfd8bb70095b9d8` |
| `docs/verification/artifacts/m2/test-results/t06-s03-s3-contract.log` | 27 | `290b26a57466b8e36baaa69bd33a4cc82554b35164eb0be1fe32a69371ac6889` |
| `docs/verification/artifacts/m2/test-results/t06-s03-x0-regression.log` | 32 | `3efdfbf75da9c309afc0554b6d9f7f0ff458107e9e168d71e348344264f0c514` |
| `docs/verification/artifacts/m2/test-results/t06-s03-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

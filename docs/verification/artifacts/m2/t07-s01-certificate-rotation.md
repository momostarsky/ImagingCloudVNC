# CVNA-M2-T07-S01 证书轮换证据

- 日期：2027-01-02
- 分支：`feat/m1-t05-s01-encryption-contracts`（工作区未提交）
- 任务定义：[08_里程碑子任务分解与依赖关系.md](../../../dev/08_里程碑子任务分解与依赖关系.md) `CVNA-M2-T07-S01`（证书轮换：实现 Gateway 证书轮换流程并保持重叠窗口；判据：轮换可完成且历史保留）
- 关联用例：`TC-PKI-011`
- 依赖：`CVNA-M2-T06-S04` 已完成

## 1. 实现范围与设计

新增 [CertificateLifecycleServices.cs](../../../../src/modules/Identity/CloudVNA.Modules.Identity.Application/Pki/CertificateLifecycleServices.cs) 中的 `CertificateRotationService`：

1. **权限校验**：要求 `certificate.rotate` 权限，未授权抛 `CertificateLifecycleAuthorizationException`（403）。
2. **前置校验**：旧凭证必须为 `Active` 且属于当前租户；CSR 经 `CsrValidator` 严格校验且 SAN 必须绑定旧凭证的同一 `GatewayId`；重叠窗口限定 0–30 天，默认 7 天。
3. **重叠窗口**：旧凭证设置 `OverlapUntil = min(now + overlap, old.NotAfter)`，窗口内旧证书仍可用；新凭证为 `PendingActivation` 且 `SupersedesCredentialId = old.Id`，不覆盖旧记录，历史可追溯。
4. **激活与窗口收敛**：新凭证激活后新旧可并存至窗口结束，窗口结束后旧证书 `IsUsable(now)` 为 false，新证书继续可用。

## 2. 测试与验证结果

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁文件恢复 | `dotnet restore CloudVNA.sln --locked-mode` → [t07-s01-restore.log](test-results/t07-s01-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t07-s01-build.log](test-results/t07-s01-build.log) | Pass（`BUILD_EXIT=0`，0 Warning / 0 Error） |
| 代码格式 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t07-s01-format.log](test-results/t07-s01-format.log) | Pass（`FORMAT_EXIT=0`） |
| S01 聚焦单元测试 | `--filter "Requirement=CVNA-M2-T07-S01"` → [t07-s01-unit-focused.log](test-results/t07-s01-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `CloudVNA.UnitTests` → [t07-s01-unit-full.log](test-results/t07-s01-unit-full.log) | Pass（290/290） |
| 架构测试 | `CloudVNA.ArchitectureTests` → [t07-s01-architecture.log](test-results/t07-s01-architecture.log) | Pass（52/52） |
| RLS 集成回归 | `scripts/postgres/run-rls-primitive-tests.sh` → [t07-s01-rls.log](test-results/t07-s01-rls.log) | Pass（57/57） |
| S3 契约回归 | `scripts/storage/run-s3-provider-contract-tests.sh` → [t07-s01-s3-contract.log](test-results/t07-s01-s3-contract.log) | Pass（40/40） |
| X0 回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t07-s01-x0-regression.log](test-results/t07-s01-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`） |
| 治理检查 | `python3 scripts/ci/check-governance-config.py` → [t07-s01-governance.log](test-results/t07-s01-governance.log) | Pass（`result: PASS`） |

首跑记录（诚实留痕）：T07 首轮 RLS 集成因新增实体后模型快照未同步触发 `PendingModelChangesWarning` 失败 50 项；已从迁移 Designer 同步 `CloudVnaDbContextModelSnapshot` 并验证 `has-pending-model-changes` 无变更，重跑全绿。

## 3. 用例与断言证据

- **轮换成功**（`Certificate_rotation_keeps_overlap_window_links_history_and_rejects_unauthorized_and_wrong_csr`，`Requirement=CVNA-M2-T07-S01`）：新凭证 `PendingActivation`、`SupersedesCredentialId == old.Id`、同 Gateway、指纹不同；`old.OverlapUntil == BaseTime + 7d`；窗口内旧证书可用，新证书激活后窗口结束旧证书不可用、新证书可用；旧记录仍在存储且指纹不变。
- **负向断言**：Doctor 无权限抛 `CertificateLifecycleAuthorizationException`；重叠 31 天抛 `ArgumentOutOfRangeException`；错误 Gateway 的 CSR 抛 `CsrValidationException`；不存在的凭证抛 `KeyNotFoundException`。
- **迁移与 RLS**：新增 `identity.certificate_recovery_request` 迁移（`20270102084830_AddCertificateRecoveryRequests`），启用并强制 RLS、租户策略与跨模块原生外键；迁移回归断言 13 个迁移且包含该迁移。

## 4. 结论与后续

- `CVNA-M2-T07-S01` 完成判据满足：证书轮换、重叠窗口与历史保留生效，权限/CSR/参数边界均拒绝。
- 证据边界：本地测试 CA 与内存存储验证；生产 HSM/外部 CA 与真实 Gateway 轮换联调依赖 `XGW-003`/`XGW-004`（未回传）。
- 下一子任务：`CVNA-M2-T07-S02`（过期恢复申请与独立审批）。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `src/modules/Identity/CloudVNA.Modules.Identity.Application/Pki/CertificateLifecycleServices.cs` | 495 | `4d21b546b42736cc37e437136dd6a95933a9e4e98d0c7e0762cd785e640e6d10` |
| `src/modules/Identity/CloudVNA.Modules.Identity.Domain/CertificateRecoveryRequest.cs` | 99 | `2db628c260e30540af5bf5c1bff750966ff9fa2b68bd1ce558f972dfdb88dc91` |
| `tests/unit/CloudVNA.UnitTests/PkiLifecycleTests.cs` | 331 | `fd4236d7f86caeebdfed8f5f61c00e91e51e6bea3698bb2e7d456c40f6244b99` |
| `docs/verification/artifacts/m2/test-results/t07-s01-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m2/test-results/t07-s01-build.log` | 74 | `d0da9c2a614bc1ba12635bc27d132752900829dbe80dfc46320c4fa4ff5e2194` |
| `docs/verification/artifacts/m2/test-results/t07-s01-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m2/test-results/t07-s01-unit-focused.log` | 5 | `0e06533a09ae936b321bfc7e6e515dfdac694ec553900259a791ea0f81a7c3ad` |
| `docs/verification/artifacts/m2/test-results/t07-s01-unit-full.log` | 5 | `c21c70f9c24602d8ae6cae8e151c9fe341083ce76eadc06b3e50f2d682d231ff` |
| `docs/verification/artifacts/m2/test-results/t07-s01-architecture.log` | 5 | `58fba969b3a72dbfaf30160731e62b55c41485ccf970c359d704bdd7832d398e` |
| `docs/verification/artifacts/m2/test-results/t07-s01-rls.log` | 26 | `0c88050187c7f08d83bf8aa39e15a1f3721dd08c108d4a63e5e37c0465b3620f` |
| `docs/verification/artifacts/m2/test-results/t07-s01-s3-contract.log` | 27 | `ae0e6b3bfabc2daa4c47857e6aaa776707c535b69013bea70864613354bad26b` |
| `docs/verification/artifacts/m2/test-results/t07-s01-x0-regression.log` | 32 | `5642e11262d9da83d3848a7f29ae0811a3765d0df3c3c0bd1755612928ca9cf5` |
| `docs/verification/artifacts/m2/test-results/t07-s01-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

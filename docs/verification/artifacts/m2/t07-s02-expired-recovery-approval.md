# CVNA-M2-T07-S02 过期恢复审批证据

- 日期：2027-01-02
- 分支：`feat/m1-t05-s01-encryption-contracts`（工作区未提交）
- 任务定义：[08_里程碑子任务分解与依赖关系.md](../../../dev/08_里程碑子任务分解与依赖关系.md) `CVNA-M2-T07-S02`（过期恢复审批：实现过期证书恢复申请与双人审批，签发新证书；判据：自批拒绝、审批后签发新证书且旧有效期不变）
- 关联用例：`TC-PKI-012`、`TC-PKI-013`
- 依赖：`CVNA-M2-T07-S01` 已完成

## 1. 实现范围与设计

新增 [CertificateRecoveryRequest.cs](../../../../src/modules/Identity/CloudVNA.Modules.Identity.Domain/CertificateRecoveryRequest.cs) 与 [CertificateLifecycleServices.cs](../../../../src/modules/Identity/CloudVNA.Modules.Identity.Application/Pki/CertificateLifecycleServices.cs) 中的 `CertificateRecoveryService`：

1. **申请**：要求 `certificate.rotate` 权限；仅 `IsExpired(now)` 的证书可申请；记录申请人 `MembershipId`、原因、时间，状态 `Pending`。
2. **独立审批**：要求 `certificate.issue` 权限；禁止 `ApprovedBy == RequestedBy`（抛 `CertificateRecoverySelfApprovalException`）；申请必须为 `Pending`；CSR 经严格校验且绑定旧凭证 Gateway。
3. **重新签发**：审批后签发新凭证 `PendingActivation`，`SupersedesCredentialId = old.Id`；旧凭证标记 `Superseded`，不延长旧 `NotAfter`；请求记录 `Approved/Rejected`、审批人、时间、决策原因与新凭证 ID。
4. **持久化**：新增 `ICertificateRecoveryRequestStore`/`InMemoryCertificateRecoveryRequestStore` 及 EF 配置 `CertificateRecoveryRequestConfiguration`、`EfCertificateRecoveryRequestStore`；表 `identity.certificate_recovery_request` 启用 RLS 与状态/原因 CHECK，含租户-凭证-状态与租户-Gateway 索引及原生外键。

## 2. 测试与验证结果

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁文件恢复 | `dotnet restore CloudVNA.sln --locked-mode` → [t07-s02-restore.log](test-results/t07-s02-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t07-s02-build.log](test-results/t07-s02-build.log) | Pass（`BUILD_EXIT=0`，0 Warning / 0 Error） |
| 代码格式 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t07-s02-format.log](test-results/t07-s02-format.log) | Pass（`FORMAT_EXIT=0`） |
| S02 聚焦单元测试 | `--filter "Requirement=CVNA-M2-T07-S02"` → [t07-s02-unit-focused.log](test-results/t07-s02-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `CloudVNA.UnitTests` → [t07-s02-unit-full.log](test-results/t07-s02-unit-full.log) | Pass（290/290） |
| 架构测试 | `CloudVNA.ArchitectureTests` → [t07-s02-architecture.log](test-results/t07-s02-architecture.log) | Pass（52/52） |
| RLS 集成回归 | `scripts/postgres/run-rls-primitive-tests.sh` → [t07-s02-rls.log](test-results/t07-s02-rls.log) | Pass（57/57） |
| S3 契约回归 | `scripts/storage/run-s3-provider-contract-tests.sh` → [t07-s02-s3-contract.log](test-results/t07-s02-s3-contract.log) | Pass（40/40） |
| X0 回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t07-s02-x0-regression.log](test-results/t07-s02-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`） |
| 治理检查 | `python3 scripts/ci/check-governance-config.py` → [t07-s02-governance.log](test-results/t07-s02-governance.log) | Pass（`result: PASS`） |

## 3. 用例与断言证据

- **恢复与审批**（`Certificate_recovery_requires_independent_approval_reissues_new_cert_and_never_extends_old_validity`，`Requirement=CVNA-M2-T07-S02`）：未过期申请抛 `InvalidOperationException`；Doctor 申请抛 `CertificateLifecycleAuthorizationException`；申请人为 `RequestedBy`、状态 `Pending`；申请人自批/自拒抛 `CertificateRecoverySelfApprovalException`；Doctor 审批抛授权异常。
- **审批结果**：独立审批人批准后新凭证 `PendingActivation`、`SupersedesCredentialId == old.Id`；旧凭证 `Superseded` 且 `NotAfter` 保持原值；请求状态 `Approved`、`ApprovedBy == approver.MembershipId`、`ApprovedAt` 非空、`IssuedCredentialId == new.Id`、审批人与申请人不同。
- **重复处理与拒绝**：重复批准抛 `InvalidOperationException`；历史列表仅保留 1 条原申请；第二次申请可由审批人拒绝并记录 `Rejected`。

## 4. 结论与后续

- `CVNA-M2-T07-S02` 完成判据满足：过期恢复需独立双人审批，自批拒绝，审批后签发新证书且不延长旧有效期。
- 证据边界：应用层与单元/RLS 回归验证；生产工单系统与外部 CA 审批集成依赖外部环境，未伪造外部签署。
- 下一子任务：`CVNA-M2-T07-S03`（吊销与现有连接断开）。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `src/modules/Identity/CloudVNA.Modules.Identity.Domain/CertificateRecoveryRequest.cs` | 99 | `2db628c260e30540af5bf5c1bff750966ff9fa2b68bd1ce558f972dfdb88dc91` |
| `src/modules/Identity/CloudVNA.Modules.Identity.Infrastructure/Persistence/Configurations/CertificateRecoveryRequestConfiguration.cs` | 41 | `8170572247abe0f9a778d8da0fcf90ec670df0dec26baeab58236672831bf00f` |
| `src/infrastructure/CloudVNA.Infrastructure/Identity/EfCertificateRecoveryRequestStore.cs` | 40 | `a0592cb1cab21f66099f0dc4d97252b1d16b5dec96bc965dcf8a61491a888e4d` |
| `tests/unit/CloudVNA.UnitTests/PkiLifecycleTests.cs` | 331 | `fd4236d7f86caeebdfed8f5f61c00e91e51e6bea3698bb2e7d456c40f6244b99` |
| `docs/verification/artifacts/m2/test-results/t07-s02-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m2/test-results/t07-s02-build.log` | 74 | `ee18e0995f1e93c46e22e1e8ca1d2bab0739867683ae2d8fa2e6285727304bec` |
| `docs/verification/artifacts/m2/test-results/t07-s02-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m2/test-results/t07-s02-unit-focused.log` | 5 | `e330252e6647a0bdd4057e22bdf939ca8d13f79b378a9bba05977e6acd0552bd` |
| `docs/verification/artifacts/m2/test-results/t07-s02-unit-full.log` | 5 | `c21c70f9c24602d8ae6cae8e151c9fe341083ce76eadc06b3e50f2d682d231ff` |
| `docs/verification/artifacts/m2/test-results/t07-s02-architecture.log` | 5 | `255e695fb52f330fda2eded3bbf0dbe7ee6cc50bf0eeb64b00dd266b5ed74d01` |
| `docs/verification/artifacts/m2/test-results/t07-s02-rls.log` | 26 | `e57ae6c480618c553c27099430e5bebb6d0d16159bf1bf2501dba1001e95db12` |
| `docs/verification/artifacts/m2/test-results/t07-s02-s3-contract.log` | 27 | `85b295a3765abfd0cede06e545dfe3a779eea83b2774b7697957bb06b4b216bc` |
| `docs/verification/artifacts/m2/test-results/t07-s02-x0-regression.log` | 32 | `13c3b1d7d59292dbc1bd2efc93812ccf499d63c6da7ff45dc1d7221dcf33be86` |
| `docs/verification/artifacts/m2/test-results/t07-s02-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

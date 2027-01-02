# CVNA-M2-T07-S04 证书生命周期负向测试与证据

- 日期：2027-01-02
- 分支：`feat/m1-t05-s01-encryption-contracts`（工作区未提交）
- 任务定义：[08_里程碑子任务分解与依赖关系.md](../../../dev/08_里程碑子任务分解与依赖关系.md) `CVNA-M2-T07-S04`（负向测试与证据：覆盖轮换/恢复/吊销未授权、跨租户、自批、错误 CSR 与吊销后不可用；判据：负向场景全部拒绝且无 P0/P1）
- 关联用例：`TC-PKI-011`–`TC-PKI-015`
- 依赖：`CVNA-M2-T07-S03` 已完成

## 1. 实现范围与设计

新增 [PkiLifecycleTests.cs](../../../../tests/unit/CloudVNA.UnitTests/PkiLifecycleTests.cs) 的 S04 负向矩阵测试，并将结果写入 `docs/verification/artifacts/m2/security/pki-lifecycle-negative-summary.json`：

1. **负向场景**：未授权轮换、未授权恢复申请、跨租户吊销、申请人自批、错误 Gateway CSR、重签凭证待激活、旧凭证历史保留、吊销后不可用共 8 项。
2. **证据输出**：测试断言全部场景通过且 `p0=0`、`p1=0`，当 `CLOUDVNA_M2_EVIDENCE_DIR` 存在时输出结构化 JSON 证据文件（真实测试运行生成）。
3. **缺陷记录**：首跑缺陷为模型快照未同步（已修复，见 S01 首跑记录），当前负向矩阵无新增 P0/P1 缺陷。

## 2. 测试与验证结果

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁文件恢复 | `dotnet restore CloudVNA.sln --locked-mode` → [t07-s04-restore.log](test-results/t07-s04-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t07-s04-build.log](test-results/t07-s04-build.log) | Pass（`BUILD_EXIT=0`，0 Warning / 0 Error） |
| 代码格式 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t07-s04-format.log](test-results/t07-s04-format.log) | Pass（`FORMAT_EXIT=0`） |
| S04 聚焦单元测试 | `--filter "Requirement=CVNA-M2-T07-S04"` → [t07-s04-unit-focused.log](test-results/t07-s04-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `CloudVNA.UnitTests` → [t07-s04-unit-full.log](test-results/t07-s04-unit-full.log) | Pass（290/290） |
| 架构测试 | `CloudVNA.ArchitectureTests` → [t07-s04-architecture.log](test-results/t07-s04-architecture.log) | Pass（52/52） |
| RLS 集成回归 | `scripts/postgres/run-rls-primitive-tests.sh` → [t07-s04-rls.log](test-results/t07-s04-rls.log) | Pass（57/57） |
| S3 契约回归 | `scripts/storage/run-s3-provider-contract-tests.sh` → [t07-s04-s3-contract.log](test-results/t07-s04-s3-contract.log) | Pass（40/40） |
| X0 回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t07-s04-x0-regression.log](test-results/t07-s04-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`） |
| 治理检查 | `python3 scripts/ci/check-governance-config.py` → [t07-s04-governance.log](test-results/t07-s04-governance.log) | Pass（`result: PASS`） |

## 3. 用例与断言证据

- **负向矩阵**（`Pki_lifecycle_negative_matrix_records_evidence_and_keeps_p0_p1_zero`，`Requirement=CVNA-M2-T07-S04`）：`unauthorized_rotation`、`unauthorized_recovery_request`、`cross_tenant_revocation`、`self_approval_denied`、`wrong_gateway_csr`、`reissued_pending_activation`、`old_history_preserved`、`revoked_not_usable` 全部 `Passed=true`，共 8/8，`failed=0`、`p0=0`、`p1=0`。
- **JSON 证据**：[pki-lifecycle-negative-summary.json](security/pki-lifecycle-negative-summary.json) 记录 `scenariosChecked=8`、`passed=8`、`failed=0`、`p0=0`、`p1=0` 与逐项结果。
- **权限/租户/状态边界**：未授权抛 `CertificateLifecycleAuthorizationException`；跨租户抛 `KeyNotFoundException`；自批抛 `CertificateRecoverySelfApprovalException`；错误 Gateway CSR 抛 `CsrValidationException`。

## 4. 结论与后续

- `CVNA-M2-T07-S04` 完成判据满足：证书生命周期负向场景全部按预期拒绝/保持安全状态，P0/P1 为 0，证据文件已归档。
- 证据边界：单元测试与本地测试 CA/内存存储；外部 CA/HSM 与真实 Gateway 生命周期联调仍受 `XGW-003`/`XGW-004` 未回传阻塞，未伪造外部结果。
- 下一子任务：`CVNA-M2-T08-S01`（mTLS 指纹精确匹配中间件）。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `tests/unit/CloudVNA.UnitTests/PkiLifecycleTests.cs` | 331 | `fd4236d7f86caeebdfed8f5f61c00e91e51e6bea3698bb2e7d456c40f6244b99` |
| `docs/verification/artifacts/m2/security/pki-lifecycle-negative-summary.json` | 44 | `37aaa2ebeae31239a3716ac8a3c685d03d17feb9e3ca11e5dc208c1b6be38d39` |
| `docs/verification/artifacts/m2/test-results/t07-s04-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m2/test-results/t07-s04-build.log` | 74 | `d2c28fcc491c18eb4ba00bc5225d7ef3a54ad461d582723074bf3f6132bd0c88` |
| `docs/verification/artifacts/m2/test-results/t07-s04-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m2/test-results/t07-s04-unit-focused.log` | 5 | `e330252e6647a0bdd4057e22bdf939ca8d13f79b378a9bba05977e6acd0552bd` |
| `docs/verification/artifacts/m2/test-results/t07-s04-unit-full.log` | 5 | `04fdedf9827e69e1367d526711a26db83c32d930d9bc5b80fc5789f699896f97` |
| `docs/verification/artifacts/m2/test-results/t07-s04-architecture.log` | 5 | `a05aab45598726efa1d7429b01780df2753bbb37856c15803f3b0a53a0aee103` |
| `docs/verification/artifacts/m2/test-results/t07-s04-rls.log` | 26 | `acdac574a966021b20304506c1b7e5eef3c19f4ae6b3e6c40fb70d3cfe132b02` |
| `docs/verification/artifacts/m2/test-results/t07-s04-s3-contract.log` | 27 | `0905915b063a7c8bc611cb524fb8c5261e6b67a5213395cf934defbc94172450` |
| `docs/verification/artifacts/m2/test-results/t07-s04-x0-regression.log` | 32 | `8ce74f1e24aaa3e939a8b6220f264ce87decf675e155ceda745436a744bc83a3` |
| `docs/verification/artifacts/m2/test-results/t07-s04-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

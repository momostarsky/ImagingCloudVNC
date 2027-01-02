# CVNA-M2-T09-S04 审批/权限测试与证据

- 日期：2027-01-02
- 分支：`feat/m1-t05-s01-encryption-contracts`（工作区未提交）
- 任务定义：[08_里程碑子任务分解与依赖关系.md](../../../dev/08_里程碑子任务分解与依赖关系.md) `CVNA-M2-T09-S04`（审批/权限测试与证据：执行平台上下文越权/审计测试并归档；判据：测试全绿、证据可核验）
- 关联用例：`TC-MT-014`、`TC-MT-015`、`TC-SEC-009`、`TC-SEC-018`
- 依赖：`CVNA-M2-T09-S03` 已完成

## 1. 实现范围与设计

新增 [PlatformAccessTests.cs](../../../../tests/unit/CloudVNA.UnitTests/PlatformAccessTests.cs) 的 S04 负向矩阵测试，并将结果写入 `docs/verification/artifacts/m2/security/platform-access-negative-summary.json`：

1. **负向矩阵**：未审批无上下文、自批拒绝、合法审批可获上下文、目标租户不匹配、权限越权、无效工单号、过期工单、撤销工单共 8 项。
2. **审计证据**：记录 `auditEvents`、`securityAlertEvents`、`auditMissing=0`，断言拒绝尝试均写安全告警审计。
3. **缺陷记录**：T09 首跑流水线全部通过，无新增 P0/P1 缺陷。

## 2. 测试与验证结果

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁文件恢复 | `dotnet restore CloudVNA.sln --locked-mode` → [t09-s04-restore.log](test-results/t09-s04-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t09-s04-build.log](test-results/t09-s04-build.log) | Pass（`BUILD_EXIT=0`，0 Warning / 0 Error） |
| 代码格式 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t09-s04-format.log](test-results/t09-s04-format.log) | Pass（`FORMAT_EXIT=0`） |
| S04 聚焦单元测试 | `--filter "Requirement=CVNA-M2-T09-S04"` → [t09-s04-unit-focused.log](test-results/t09-s04-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `CloudVNA.UnitTests` → [t09-s04-unit-full.log](test-results/t09-s04-unit-full.log) | Pass（297/297） |
| 架构测试 | `CloudVNA.ArchitectureTests` → [t09-s04-architecture.log](test-results/t09-s04-architecture.log) | Pass（52/52） |
| RLS 集成回归（含平台角色用例） | `scripts/postgres/run-rls-primitive-tests.sh` → [t09-s04-rls.log](test-results/t09-s04-rls.log) | Pass（58/58） |
| S3 契约回归 | `scripts/storage/run-s3-provider-contract-tests.sh` → [t09-s04-s3-contract.log](test-results/t09-s04-s3-contract.log) | Pass（40/40） |
| X0 回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t09-s04-x0-regression.log](test-results/t09-s04-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`） |
| 治理检查 | `python3 scripts/ci/check-governance-config.py` → [t09-s04-governance.log](test-results/t09-s04-governance.log) | Pass（`result: PASS`） |

## 3. 用例与断言证据

- **负向矩阵**（`Platform_access_negative_matrix_records_audit_evidence_and_keeps_p0_p1_zero`，`Requirement=CVNA-M2-T09-S04`）：`pending_ticket_no_context`、`self_approval_denied`、`approved_ticket_grants_context`、`tenant_mismatch_denied`、`permission_escalation_denied`、`invalid_ticket_denied`、`expired_ticket_denied`、`revoked_ticket_denied` 全部 `Passed=true`（8/8），`failed=0`、`p0=0`、`p1=0`。
- **JSON 证据**：[platform-access-negative-summary.json](security/platform-access-negative-summary.json) 记录 `scenariosChecked=8`、`passed=8`、`failed=0`、`auditEvents=13`、`securityAlertEvents=7`、`auditMissing=0`、`p0=0`、`p1=0`。
- **越权/审计断言**：未审批/过期/撤销/无效工单/跨租户/权限越权均无法获得平台上下文；自批被拒；所有拒绝尝试写安全告警审计；普通用户上下文保持 `UserTenantContext`。

## 4. 结论与后续

- `CVNA-M2-T09-S04` 完成判据满足：平台上下文越权/审计测试全绿，证据文件可核验，P0/P1 为 0。
- 证据边界：本地应用层与真实 PostgreSQL 16 角色/RLS 验证；生产连接池隔离与运行态 `pg_stat_activity` 验证依赖部署环境，未伪造生产证据。
- 下一子任务：`CVNA-M2-T10-S01`（RBAC/RLS/PKI 安全测试矩阵与合成数据）。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `tests/unit/CloudVNA.UnitTests/PlatformAccessTests.cs` | 330 | `11af33dfdb47324fc53f38a9b8c2d7ee44d27fe3cfd092be63b750e549a3f679` |
| `docs/verification/artifacts/m2/security/platform-access-negative-summary.json` | 47 | `773fc12200e87daf054761aa56ee93e15597b6ff697997ba46e5938746915dfd` |
| `docs/verification/artifacts/m2/test-results/t09-s04-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m2/test-results/t09-s04-build.log` | 74 | `90d16899dddaa3b5695a330c90e209b2815f7dcca436ddd99cdfb6ebbe4f3556` |
| `docs/verification/artifacts/m2/test-results/t09-s04-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m2/test-results/t09-s04-unit-focused.log` | 5 | `6c59beb5a421de41a9227edb78bd4f4e375a0eea3dc4b2553173f983f2afb7c0` |
| `docs/verification/artifacts/m2/test-results/t09-s04-unit-full.log` | 5 | `2a9a83e81f43328c224ab29d7e538b62ee95f34dc631df1f4b0e73814fc74440` |
| `docs/verification/artifacts/m2/test-results/t09-s04-architecture.log` | 5 | `4f2868cfe6df39b1e8d2aee8dfa33ada08f7c2d9ec7baea552d9e06f5352a01c` |
| `docs/verification/artifacts/m2/test-results/t09-s04-rls.log` | 26 | `fbb0f8754140e9a88e85d6d112ebed2d0b80cd91ed3fdf5b157291871955e852` |
| `docs/verification/artifacts/m2/test-results/t09-s04-s3-contract.log` | 27 | `019c7c8b577e23cb3c3c466de21834436e2b0361de7aae6044352833b5d8d882` |
| `docs/verification/artifacts/m2/test-results/t09-s04-x0-regression.log` | 32 | `0181866f0cabdfd795819418e4f7ce1713d18138d7c1227a7f1a44870e5f7126` |
| `docs/verification/artifacts/m2/test-results/t09-s04-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

# CVNA-M2-T06-S04 PKI 运维 Runbook 草案与证据

- 日期：2027-01-02
- 分支：`feat/m1-t05-s01-encryption-contracts`（工作区未提交）
- 任务定义：[08_里程碑子任务分解与依赖关系.md](../../../dev/08_里程碑子任务分解与依赖关系.md) `CVNA-M2-T06-S04`（PKI 运维 Runbook 草案：编写 CA 私钥保护、签发、轮换、吊销、过期恢复操作手册与可执行命令；判据：命令可执行、无私钥入库）
- 关联用例：`TC-PKI-014` 基础（吊销流程）、`TC-OPS-001` 文档可执行性（本地命令验证）
- 依赖：`CVNA-M2-T06-S03` 已完成

## 1. 交付物与设计

1. **Runbook 草案**：[docs/ops/pki-operations-runbook.md](../../../ops/pki-operations-runbook.md)，覆盖角色职责、CA 私钥保护、签发流程、轮换重叠窗口、过期恢复（禁止直接延长有效期，须双人审批）、吊销与应急响应、审计要求、本地测试命令与签署栏。
2. **可执行脚本**（均 `chmod +x`、`set -euo pipefail`、支持 `--help`）：
   - [generate-test-ca.sh](../../../../tools/pki/generate-test-ca.sh)：仅在 Git 工作树外生成测试 CA，私钥 `0600`、目录 `0700`，拒绝覆盖已有私钥。
   - [issue-gateway-cert.sh](../../../../tools/pki/issue-gateway-cert.sh)：校验 CSR 签名后签发 leaf 证书与公开链。
   - [revoke-gateway-cert.sh](../../../../tools/pki/revoke-gateway-cert.sh)：登记吊销记录并提示同步 DB 状态/CRL/审计。
   - [check-cert-expiry.sh](../../../../tools/pki/check-cert-expiry.sh)：输出证书信息与到期状态（OK/临期退出码 10/过期退出码 11）。
3. **诚实边界**：Runbook 状态为 `Draft`，签署栏中独立安全负责人/平台运维负责人均为 `____`/待评审，执行人未代签；未完成独立评审前不得作为生产 CA 操作依据。

## 2. 测试与验证结果

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁文件恢复 | `dotnet restore CloudVNA.sln --locked-mode` → [t06-s04-restore.log](test-results/t06-s04-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t06-s04-build.log](test-results/t06-s04-build.log) | Pass（`BUILD_EXIT=0`，0 Warning / 0 Error） |
| 代码格式 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t06-s04-format.log](test-results/t06-s04-format.log) | Pass（`FORMAT_EXIT=0`） |
| S04 聚焦单元测试 | `--filter "Requirement=CVNA-M2-T06-S04"` → [t06-s04-unit-focused.log](test-results/t06-s04-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `CloudVNA.UnitTests` → [t06-s04-unit-full.log](test-results/t06-s04-unit-full.log) | Pass（286/286） |
| 架构测试 | `CloudVNA.ArchitectureTests` → [t06-s04-architecture.log](test-results/t06-s04-architecture.log) | Pass（52/52） |
| RLS 集成回归 | `scripts/postgres/run-rls-primitive-tests.sh` → [t06-s04-rls.log](test-results/t06-s04-rls.log) | Pass（57/57） |
| S3 契约回归 | `scripts/storage/run-s3-provider-contract-tests.sh` → [t06-s04-s3-contract.log](test-results/t06-s04-s3-contract.log) | Pass（40/40） |
| X0 回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t06-s04-x0-regression.log](test-results/t06-s04-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`） |
| 治理检查 | `python3 scripts/ci/check-governance-config.py` → [t06-s04-governance.log](test-results/t06-s04-governance.log) | Pass（`result: PASS`） |

首跑记录（诚实留痕）：Runbook 测试首次执行失败 1 项——文档使用“双人复核/双人双控”未包含测试断言的“双人审批”关键字；补充“须执行双人审批”后重跑通过。

## 3. 用例与断言证据

- **文档与脚本一致性**（`Pki_runbook_and_scripts_are_syntax_valid_executable_and_contain_no_private_keys`，`Requirement=CVNA-M2-T06-S04`）：断言 Runbook 含 CA 私钥保护/吊销/轮换/过期/双人审批/审计/PendingActivation/Active 关键字与 4 个脚本文件名；含 `状态：\`Draft\``、`独立安全负责人评审`、`未签署，执行人不得代签`；Runbook 与脚本均不含 PEM 私钥标记。
- **脚本可执行性**：4 个脚本存在、具备 `UserExecute` 权限、含 `set -euo pipefail` 与 `--help`；`bash -n` 语法检查退出码 0；`--help` 输出含 `Usage:`。
- **真实执行**：在 `/tmp/cloudvna-pki-test-*` 仓库外目录执行 `generate-test-ca.sh` 生成 CA，`ca.key` 权限无组/其他读位；`check-cert-expiry.sh` 对 `ca.crt` 输出 `STATUS=OK`；测试结束删除临时目录销毁私钥。

## 4. 结论与后续

- `CVNA-M2-T06-S04` 完成判据满足：PKI Runbook 草案与可执行脚本交付、语法/执行/无私钥入库验证通过；父任务 `CVNA-M2-T06` 四子任务全部 `Done`，按全量 AND roll-up 记为 `Done`/`100%`。
- 证据边界：Runbook 为 Draft，独立安全负责人/平台运维负责人签署待完成（未代签）；脚本仅本地等价测试 CA，生产 HSM/KMS/离线 CA 运维需在真实环境复核。
- 下一子任务：`CVNA-M2-T07-S01`（证书轮换）。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `docs/ops/pki-operations-runbook.md` | 99 | `e2f10c4b732f1dd11203467a7602dacc068592494c53711c29281fdb12558b1c` |
| `tools/pki/generate-test-ca.sh` | 53 | `a3f340925d503abaf94ce876b34a7a258863aae06792e54e6097346e79affdb1` |
| `tools/pki/issue-gateway-cert.sh` | 42 | `7026f372a8603b392b7ba2ba86e7087ac38b365bf31a81cbcf52b85285fd1b3a` |
| `tools/pki/revoke-gateway-cert.sh` | 37 | `aabdde1b5b439bb4013c005b3270916cb429634c38e50b302b275f8f65f49174` |
| `tools/pki/check-cert-expiry.sh` | 39 | `6033da3ef2066423f286036dbd8ef987d958a9cc223a107db88b152608480d2d` |
| `tests/unit/CloudVNA.UnitTests/PkiRunbookTests.cs` | 115 | `91e0cdae4ed7507d16434ce677dfd1c18313a6bf848640a8d706085649789555` |
| `docs/verification/artifacts/m2/test-results/t06-s04-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m2/test-results/t06-s04-build.log` | 74 | `360dd89ff83c9688e29546403e4d58d96dbae333438c0b05626717ad01c88040` |
| `docs/verification/artifacts/m2/test-results/t06-s04-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m2/test-results/t06-s04-unit-focused.log` | 5 | `63d765d5aa5588407c975289eb9ba34e20819b30d84de1e57f9cd8fcbf6ee885` |
| `docs/verification/artifacts/m2/test-results/t06-s04-unit-full.log` | 5 | `d105c1b938cef5d9c1aedc09db1398f1ff98d5fe97569cd1bb8b6667fb264c99` |
| `docs/verification/artifacts/m2/test-results/t06-s04-architecture.log` | 5 | `cc978aff8224d2008e38654e7b7cb57bef4db5f371c1b989934550ca86ea806b` |
| `docs/verification/artifacts/m2/test-results/t06-s04-rls.log` | 26 | `3362c117b120c97ba565da85a1c442d45cb0515022c4e0366aa958c487c64d4f` |
| `docs/verification/artifacts/m2/test-results/t06-s04-s3-contract.log` | 27 | `dd4d89593b3b532050b17c1b6a1e2f3633d08f5014bf57a17cd3f767338f3c69` |
| `docs/verification/artifacts/m2/test-results/t06-s04-x0-regression.log` | 32 | `52f96b640bcd7cfdd997f529b39bab7e97d42742d8245e28de69e5db146fae5c` |
| `docs/verification/artifacts/m2/test-results/t06-s04-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

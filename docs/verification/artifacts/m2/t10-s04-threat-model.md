# CVNA-M2-T10-S04 威胁模型文档证据

- 日期：2027-01-02
- 分支：`feat/m1-t05-s01-encryption-contracts`（工作区未提交）
- 任务定义：[08_里程碑子任务分解与依赖关系.md](../../../dev/08_里程碑子任务分解与依赖关系.md) `CVNA-M2-T10-S04`（威胁模型：产出身份/租户隔离/PKI 威胁模型并映射控制；判据：六类威胁覆盖、控制映射、签署栏如实留空）
- 关联用例：`TC-MT-007`–`019`、`TC-PKI-001`–`016`、`TC-SEC-009/015/018`
- 依赖：`CVNA-M2-T10-S03` 已完成

## 1. 实现范围与设计

1. **威胁模型文档**：[threat-model-identity-rls.md](../../../security/threat-model-identity-rls.md) 覆盖资产与信任边界、STRIDE 六类威胁（Spoofing/Tampering/Repudiation/Information Disclosure/Denial of Service/Elevation of Privilege）、控制映射到源码/迁移/测试证据、残余风险与外部阻塞。
2. **控制映射**：逐项关联 `OidcJwtValidator`、`UserTenantContextFactory`、RLS/全局过滤、`GatewayMtlsAuthenticator`/`GatewayMtlsMiddleware`、`PlatformAccessTicketService`、`GatewayRateLimiter`、证书生命周期服务与对应子任务证据。
3. **签署诚实性**：独立安全负责人/平台运维负责人/架构负责人签署栏保持 `____` 空白；文档明确“单执行人限制、不得由执行人自签或伪造签署”，未伪造外部评审或签署结论。
4. **残余风险与外部阻塞**：明确 `XGW-003`/`XGW-004` 未回传、真实 TLS 握手/CRL/OCSP、生产平台角色连接池隔离与外部渗透、M3/M4/M5 后续接口面需复测。

## 2. 测试与验证结果

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁文件恢复 | `dotnet restore CloudVNA.sln --locked-mode` → [t10-s04-restore.log](test-results/t10-s04-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t10-s04-build.log](test-results/t10-s04-build.log) | Pass（`BUILD_EXIT=0`，0 Warning / 0 Error） |
| 代码格式 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t10-s04-format.log](test-results/t10-s04-format.log) | Pass（`FORMAT_EXIT=0`） |
| S04 聚焦单元测试 | `--filter "Requirement=CVNA-M2-T10-S04"` → [t10-s04-unit-focused.log](test-results/t10-s04-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `CloudVNA.UnitTests` → [t10-s04-unit-full.log](test-results/t10-s04-unit-full.log) | Pass（302/302） |
| 架构测试 | `CloudVNA.ArchitectureTests` → [t10-s04-architecture.log](test-results/t10-s04-architecture.log) | Pass（52/52） |
| RLS 集成回归 | `scripts/postgres/run-rls-primitive-tests.sh` → [t10-s04-rls.log](test-results/t10-s04-rls.log) | Pass（58/58） |
| S3 契约回归 | `scripts/storage/run-s3-provider-contract-tests.sh` → [t10-s04-s3-contract.log](test-results/t10-s04-s3-contract.log) | Pass（40/40） |
| X0 回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t10-s04-x0-regression.log](test-results/t10-s04-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`） |
| 治理检查 | `python3 scripts/ci/check-governance-config.py` → [t10-s04-governance.log](test-results/t10-s04-governance.log) | Pass（`result: PASS`） |

首跑记录（诚实留痕）：S04 测试首跑因文档控制映射缺少 `PlatformAccessTicketService` 关键字及测试对“已签署”的朴素否定误伤说明文本失败，已补齐控制映射与精确断言后重跑通过。

## 3. 用例与断言证据

- **威胁覆盖**（`Threat_model_covers_six_stride_threats_maps_controls_and_keeps_signatures_blank`，`Requirement=CVNA-M2-T10-S04`）：文档包含 STRIDE 六类威胁、`OIDC`/`Membership`/`RLS`/`GatewayMtlsAuthenticator`/`PlatformAccessTicketService`/`GatewayRateLimiter` 控制映射、`XGW-003`/`XGW-004` 外部阻塞与 `Pass-Control` 说明。
- **签署诚实性**：断言签署栏文本为 `独立安全负责人 | ____ | ____ | ____`，包含“不得由执行人自签或伪造签署”与“单执行人限制”，不存在伪造的 `| 独立安全负责人 | 已签署`。

## 4. 结论与后续

- `CVNA-M2-T10-S04` 完成判据满足：六类 STRIDE 威胁与控制映射完整，残余风险与外部阻塞如实记录，签署栏保持空白未代签。
- 证据边界：威胁模型为单执行人编制，独立安全负责人/平台运维负责人/架构负责人签署待外部评审完成；未伪造签署。
- 下一子任务：`CVNA-M2-T10-S05`（报告与 X2 门禁评审）。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `docs/security/threat-model-identity-rls.md` | 49 | `8094fecd2cf88b082f089d60fd0d51df2bed6402f72b8f19b247fe3bc8613a5b` |
| `tests/unit/CloudVNA.UnitTests/M2ThreatModelTests.cs` | 119 | `b9e1466323ada6340a653e4e7edd87d486ec513b226168cd283e6e1caef58af5` |
| `docs/verification/artifacts/m2/test-results/t10-s04-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m2/test-results/t10-s04-build.log` | 74 | `7af9cf0f7f8ec2a87218fa4f060114f43ac365ce3ccc687995a72e3f3973a4ce` |
| `docs/verification/artifacts/m2/test-results/t10-s04-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m2/test-results/t10-s04-unit-focused.log` | 5 | `dc7065604643c943a3a8ded3b41ccd371761c9f5d800f1a513b78da0e93bcfeb` |
| `docs/verification/artifacts/m2/test-results/t10-s04-unit-full.log` | 5 | `b3ed719b42b515c49649d232300b4217dab964ba8cb728992863572683674550` |
| `docs/verification/artifacts/m2/test-results/t10-s04-architecture.log` | 5 | `6c73df6c63f82da955b6922e14d5ef5fd7704cb18975fe59e9b1a9556107d28f` |
| `docs/verification/artifacts/m2/test-results/t10-s04-rls.log` | 26 | `cde7f965cad928eef4ce41569c78b36d6a7a854885486da2c01ded54000d806d` |
| `docs/verification/artifacts/m2/test-results/t10-s04-s3-contract.log` | 27 | `7e9115302fb5c7612dd1e1afeebd418c7bde82eef11cb30673498053a5778fc4` |
| `docs/verification/artifacts/m2/test-results/t10-s04-x0-regression.log` | 32 | `86d93fa030f165aa06151fd0cbeb78f7df762be64e06d4e1acd3a6d2146868a9` |
| `docs/verification/artifacts/m2/test-results/t10-s04-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

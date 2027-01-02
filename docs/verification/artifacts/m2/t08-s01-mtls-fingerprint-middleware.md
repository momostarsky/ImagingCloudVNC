# CVNA-M2-T08-S01 mTLS 指纹精确匹配中间件证据

- 日期：2027-01-02
- 分支：`feat/m1-t05-s01-encryption-contracts`（工作区未提交）
- 任务定义：[08_里程碑子任务分解与依赖关系.md](../../../dev/08_里程碑子任务分解与依赖关系.md) `CVNA-M2-T08-S01`（mTLS 指纹精确匹配中间件：实现 IngestionHost 客户端证书 DER 指纹与 Gateway 绑定精确匹配；判据：合法证书通过、错误/未知指纹拒绝，`TC-PKI-008`/`009` 通过）
- 关联用例：`TC-PKI-008`、`TC-PKI-009`、`TC-SEC-019`
- 依赖：`CVNA-M2-T06-S04` 已完成

## 1. 实现范围与设计

新增 [IngestionSecurity.cs](../../../../src/modules/Ingestion/CloudVNA.Modules.Ingestion.Application/Security/IngestionSecurity.cs) 与 [GatewayMtlsMiddleware.cs](../../../../src/hosts/CloudVNA.IngestionHost/GatewayMtlsMiddleware.cs)，并在 [Program.cs](../../../../src/hosts/CloudVNA.IngestionHost/Program.cs) 组合根注册：

1. **精确指纹匹配**：`GatewayMtlsAuthenticator` 仅对客户端证书原始 DER 计算小写 SHA-256，通过 `IGatewayCertificateDirectory.FindByFingerprintAsync` 做 64 位十六进制指纹精确匹配；目录键仅指纹，不提供任何 Issuer/Serial 回退入口。
2. **绑定解析**：认证成功返回 `TenantId`/`GatewayId`/`CredentialId`/`DerSha256` 并写入 `HttpContext.Items`；证书状态检查覆盖 `PendingActivation`、`Revoked`、`Superseded`、未生效、过期与轮换重叠窗口。
3. **不信任伪造头**：中间件仅读取真实 TLS 连接的客户端证书（`Connection.GetClientCertificateAsync`），移除 `X-Client-Cert` 头，不读取外部代理证书头；明文 HTTP 直接拒绝。
4. **组合根边界**：`IngestionHost` 仅引用既有 `Ingestion`/`StorageCommitment` 模块，不引入 `Identity` 跨模块引用，符合 Host 组合根映射；生产数据库凭证目录适配留待后续平台上下文能力（见 §4 边界）。

## 2. 测试与验证结果

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁文件恢复 | `dotnet restore CloudVNA.sln --locked-mode` → [t08-s01-restore.log](test-results/t08-s01-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t08-s01-build.log](test-results/t08-s01-build.log) | Pass（`BUILD_EXIT=0`，0 Warning / 0 Error） |
| 代码格式 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t08-s01-format.log](test-results/t08-s01-format.log) | Pass（`FORMAT_EXIT=0`） |
| S01 聚焦单元测试 | `--filter "Requirement=CVNA-M2-T08-S01"` → [t08-s01-unit-focused.log](test-results/t08-s01-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `CloudVNA.UnitTests` → [t08-s01-unit-full.log](test-results/t08-s01-unit-full.log) | Pass（293/293） |
| 架构测试 | `CloudVNA.ArchitectureTests` → [t08-s01-architecture.log](test-results/t08-s01-architecture.log) | Pass（52/52） |
| RLS 集成回归 | `scripts/postgres/run-rls-primitive-tests.sh` → [t08-s01-rls.log](test-results/t08-s01-rls.log) | Pass（57/57） |
| S3 契约回归 | `scripts/storage/run-s3-provider-contract-tests.sh` → [t08-s01-s3-contract.log](test-results/t08-s01-s3-contract.log) | Pass（40/40） |
| X0 回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t08-s01-x0-regression.log](test-results/t08-s01-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`） |
| 治理检查 | `python3 scripts/ci/check-governance-config.py` → [t08-s01-governance.log](test-results/t08-s01-governance.log) | Pass（`result: PASS`） |

首跑记录（诚实留痕）：T08 实现中因测试引用已过时 `SslProtocols` 枚举名触发分析器错误、以及新增测试项目引用需更新锁文件，已改为底层枚举值断言并通过 `CI=false dotnet restore --force-evaluate` 更新锁文件；S02 首跑 Retry-After 断言预期 1 实为 60 秒，已修正后重跑全绿。

## 3. 用例与断言证据

- **合法/未知证书**（`Gateway_mtls_requires_exact_der_fingerprint_binding_and_rejects_unknown_issuer_serial_and_state`，`Requirement=CVNA-M2-T08-S01`）：同一测试 CA 签发的已登记 C1 认证通过并解析 `TenantId=TenantA`、`GatewayId=GatewayA`、`CredentialId` 与 64 位指纹；未登记 C2/C3 均返回 `403 MTLS_UNKNOWN_FINGERPRINT`。
- **`TC-PKI-009`**：同一 Issuer 且同一 Serial（`1234`）但不同公钥/DER 的克隆证书认证被拒（`MTLS_UNKNOWN_FINGERPRINT`）；静态规则断言安全认证源码不含 `SerialNumber`/`IssuerDn`/`FindBySerial` 回退，中间件不读取 `Headers["X-Client-Cert"]`。
- **状态与边界**：缺证书 `401 MTLS_CERT_REQUIRED`；`PendingActivation`/`Revoked`/`Superseded`/过期/未生效/重叠窗口结束分别返回对应 `403` 错误码；重叠窗口内允许；非法指纹格式被拒绝且目录注册拒绝非法指纹。

## 4. 结论与后续

- `CVNA-M2-T08-S01` 完成判据满足：DER SHA-256 指纹精确匹配、Gateway 绑定解析、未知/克隆证书与状态异常 100% 拒绝。
- 证据边界：使用本地测试 CA 与内存目录 + ASP.NET Core 中间件单元验证；真实 TLS 握手联调与数据库凭证目录接线依赖 `XGW-003`/`XGW-004` 外部回传及后续平台上下文适配（未伪造外部联调结果）。
- 下一子任务：`CVNA-M2-T08-S02`（限流与标准错误响应）。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `src/modules/Ingestion/CloudVNA.Modules.Ingestion.Application/Security/IngestionSecurity.cs` | 351 | `6efff37920c16562d98c72b9881a2a7ebd015550b170e35882be83e842a40755` |
| `src/hosts/CloudVNA.IngestionHost/GatewayMtlsMiddleware.cs` | 120 | `fa371edeeab44d78066e37b8b09e8acfbc61739291e843c1f681a5a77905dff3` |
| `src/hosts/CloudVNA.IngestionHost/Program.cs` | 22 | `50686adf66327a71d05fa63056aa8c08a7fef6242d2458af77fd60b994e21e9c` |
| `tests/unit/CloudVNA.UnitTests/IngestionSecurityTests.cs` | 455 | `abc92a93f5a076bcf2c6da4505acef90cb7998d0c756d01171e6df74e733ee4b` |
| `docs/verification/artifacts/m2/test-results/t08-s01-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m2/test-results/t08-s01-build.log` | 74 | `abed4862acd5488d13c88a3822ce2f50fad650e0b1bb346b1030ca9fec4e29be` |
| `docs/verification/artifacts/m2/test-results/t08-s01-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m2/test-results/t08-s01-unit-focused.log` | 5 | `53d8922f42e0b7bd065d678a6cd08f27f45385e4279dcd5b22f8e786f2219fc1` |
| `docs/verification/artifacts/m2/test-results/t08-s01-unit-full.log` | 5 | `fea159ff1bb4748260986c10d7340cec8cf72a16fd8ed91018ac49d2141942ad` |
| `docs/verification/artifacts/m2/test-results/t08-s01-architecture.log` | 5 | `48e5cc6bac5abefc8c805d49df1b10387ce5aa442f50f9f4ee3397454e7ed05c` |
| `docs/verification/artifacts/m2/test-results/t08-s01-rls.log` | 26 | `cdd7c33d95963438b3da2a59385170e9f0a98e0ba380231a68dba751da4f79d1` |
| `docs/verification/artifacts/m2/test-results/t08-s01-s3-contract.log` | 27 | `0998eb991eab66ca6e0f9a8d9dd681690587f86d31c5153bac407c62eae27203` |
| `docs/verification/artifacts/m2/test-results/t08-s01-x0-regression.log` | 32 | `7423bff96fff094de31e4347f6c168a5ac2060a479351384d2a0fc36a9ce49fc` |
| `docs/verification/artifacts/m2/test-results/t08-s01-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

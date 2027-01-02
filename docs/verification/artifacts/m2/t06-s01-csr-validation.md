# CVNA-M2-T06-S01 CSR 解析与校验证据

- 日期：2027-01-02
- 分支：`feat/m1-t05-s01-encryption-contracts`（工作区未提交）
- 任务定义：[08_里程碑子任务分解与依赖关系.md](../../../dev/08_里程碑子任务分解与依赖关系.md) `CVNA-M2-T06-S01`（CSR 解析与校验：实现 Gateway 机器 CSR 解析与签名/密钥强度/扩展校验；判据：非法 CSR 拒绝、合法 CSR 通过）
- 关联用例：`TC-PKI-005`、`TC-PKI-006`
- 依赖：`CVNA-M2-T05-S03` 已完成

## 1. 实现范围与设计

新增 [CsrValidator.cs](../../../../src/modules/Identity/CloudVNA.Modules.Identity.Application/Pki/CsrValidator.cs)：

1. **严格解析与验签**：解析 PKCS#10 DER；先以 `SkipSignatureValidation` 检查公钥算法，再按密钥类型（RSA PKCS#1-SHA256 / ECDSA-SHA256）重新加载并强制验签；任何异常统一为 `CsrValidationException("INVALID_CSR", ...)`，不泄露密钥/签名内容。
2. **密钥强度**：仅接受 RSA 3072–8192 位与 ECDSA P-256/P-384/P-521（256/384/521 位）；RSA 2048 等弱密钥拒绝。
3. **扩展约束**：要求 `ExtendedKeyUsage` 含 `clientAuth`（1.3.6.1.5.5.7.3.2）；要求 SAN 扩展包含且仅包含一个 URI `urn:cloudvna:gateway:<gatewayId>`，且解析出的 gatewayId 与待绑定 Gateway 一致；额外 URI 拒绝。
4. **Subject 与指纹**：从 CSR 顶层 ASN.1 解析 Subject DN 并要求非空；输出 `DerSha256` 供审计/凭证关联。

## 2. 测试与验证结果

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁文件恢复 | `dotnet restore CloudVNA.sln --locked-mode` → [t06-s01-restore.log](test-results/t06-s01-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t06-s01-build.log](test-results/t06-s01-build.log) | Pass（`BUILD_EXIT=0`，0 Warning / 0 Error） |
| 代码格式 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t06-s01-format.log](test-results/t06-s01-format.log) | Pass（`FORMAT_EXIT=0`） |
| S01 聚焦单元测试 | `--filter "Requirement=CVNA-M2-T06-S01"` → [t06-s01-unit-focused.log](test-results/t06-s01-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `CloudVNA.UnitTests` → [t06-s01-unit-full.log](test-results/t06-s01-unit-full.log) | Pass（286/286） |
| 架构测试 | `CloudVNA.ArchitectureTests` → [t06-s01-architecture.log](test-results/t06-s01-architecture.log) | Pass（52/52） |
| RLS 集成回归 | `scripts/postgres/run-rls-primitive-tests.sh` → [t06-s01-rls.log](test-results/t06-s01-rls.log) | Pass（57/57） |
| S3 契约回归 | `scripts/storage/run-s3-provider-contract-tests.sh` → [t06-s01-s3-contract.log](test-results/t06-s01-s3-contract.log) | Pass（40/40） |
| X0 回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t06-s01-x0-regression.log](test-results/t06-s01-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`） |
| 治理检查 | `python3 scripts/ci/check-governance-config.py` → [t06-s01-governance.log](test-results/t06-s01-governance.log) | Pass（`result: PASS`） |

首跑记录（诚实留痕）：T06 首轮本地测试因 `CertificateRequest.Create` 需要显式 `X509SignatureGenerator`（从 CSR 加载后无 RSA padding）失败 2 项；已改用 `X509SignatureGenerator.CreateForRSA` 并重跑通过。

## 3. 用例与断言证据

- **合法 CSR**（`Csr_validator_accepts_strong_rsa_and_ecdsa_and_rejects_weak_missing_eku_wrong_san_and_tampered`，`Requirement=CVNA-M2-T06-S01`）：RSA 3072 CSR 通过，`GatewayId` 一致、`KeyAlgorithm=RSA`、`KeySizeBits=3072`、`SignatureAlgorithm=SHA256`、SAN URI 含 gateway 标识、DER 指纹 64 hex、Subject 含 `CN=gateway-test`；ECDSA P-256 通过，`KeyAlgorithm=ECDSA`、`KeySizeBits=256`。
- **拒绝矩阵**：RSA 2048 抛 `INVALID_CSR`；缺 `clientAuth` EKU、SAN Gateway 不一致、SAN URI 非 `urn:cloudvna:gateway:`、DER 末字节篡改、空字节数组、随机字节、null 均抛 `CsrValidationException`；`expectedGatewayId=Guid.Empty` 抛 `ArgumentException`。

## 4. 结论与后续

- `CVNA-M2-T06-S01` 完成判据满足：CSR 严格验签、密钥强度、EKU/SAN 与 Gateway 绑定校验生效，非法 CSR 全部拒绝。
- 证据边界：本地生成 CSR 单元测试；真实 Gateway/HSM 生成的 CSR 兼容性联调依赖 `XGW-003`/`XGW-004`（未回传）。
- 下一子任务：`CVNA-M2-T06-S02`（CA 签发适配与证书凭证存储）。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `src/modules/Identity/CloudVNA.Modules.Identity.Application/Pki/CsrValidator.cs` | 222 | `82ddee7ad952262388998c3981b4aa36565115f4bb168d72b021bfed9b00b425` |
| `tests/unit/CloudVNA.UnitTests/PkiCertificateTests.cs` | 239 | `3d70decde727a6f79012bbf183b9137a83ac57f944bdadb2099a47d019b088e6` |
| `docs/verification/artifacts/m2/test-results/t06-s01-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m2/test-results/t06-s01-build.log` | 74 | `05568b8e391e887d306385e6e621d10664226c045644e3b91d87e3b8259f2866` |
| `docs/verification/artifacts/m2/test-results/t06-s01-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m2/test-results/t06-s01-unit-focused.log` | 5 | `53d8922f42e0b7bd065d678a6cd08f27f45385e4279dcd5b22f8e786f2219fc1` |
| `docs/verification/artifacts/m2/test-results/t06-s01-unit-full.log` | 5 | `9019df075006ded1c8c646f4347783d48c9f6ac2bc7c7be1bdca916827657922` |
| `docs/verification/artifacts/m2/test-results/t06-s01-architecture.log` | 5 | `905edd51a604efe09a9afa20385f963bfdb690410821f5f627987d2108d359a4` |
| `docs/verification/artifacts/m2/test-results/t06-s01-rls.log` | 26 | `c1d97acd725fbe4334ef9bc455d6ca7ea9caf4bd63efeec9ed36f0e7605c39e4` |
| `docs/verification/artifacts/m2/test-results/t06-s01-s3-contract.log` | 27 | `9c7f13ce899851a27de837db4ce8fb019aab64dc07cd62f1390256301fdb8637` |
| `docs/verification/artifacts/m2/test-results/t06-s01-x0-regression.log` | 32 | `91f9ff8b00275cebbeaa2b3a6dcba7e7e39fec2cb3ddc700894525acf2334728` |
| `docs/verification/artifacts/m2/test-results/t06-s01-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

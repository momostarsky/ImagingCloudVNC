# CVNA-M2-T08-S03 安全负向测试与证据

- 日期：2027-01-02
- 分支：`feat/m1-t05-s01-encryption-contracts`（工作区未提交）
- 任务定义：[08_里程碑子任务分解与依赖关系.md](../../../dev/08_里程碑子任务分解与依赖关系.md) `CVNA-M2-T08-S03`（安全负向测试与证据：执行 mTLS/限流集成测试并归档；判据：测试通过且日志脱敏）
- 关联用例：`TC-PKI-008`、`TC-PKI-009`、`TC-SEC-015`、`TC-SEC-019`
- 依赖：`CVNA-M2-T08-S02` 已完成

## 1. 实现范围与设计

新增 [IngestionSecurityTests.cs](../../../../tests/unit/CloudVNA.UnitTests/IngestionSecurityTests.cs) 的 S03 负向集成矩阵，并将结果写入 `docs/verification/artifacts/m2/security/ingestion-mtls-rate-limit-negative-summary.json`：

1. **负向场景**：缺失证书、伪造 `X-Client-Cert` 头、明文 HTTP、同 CA 未登记指纹、合法证书首请求、超过限流、非 Gateway 路径放行共 7 项。
2. **日志脱敏校验**：逐项检查响应体不含 `Exception`/`Npgsql`/`BEGIN CERTIFICATE`/`PRIVATE KEY`/`derSha256`/`.cs` 等敏感或内部细节，证据 JSON 仅记录状态码与稳定错误码，不记录证书或指纹。
3. **缺陷记录**：首跑无新增安全缺陷；此前 S01/S02 的构建/断言问题已修复并留痕，当前 P0/P1 为 0。

## 2. 测试与验证结果

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁文件恢复 | `dotnet restore CloudVNA.sln --locked-mode` → [t08-s03-restore.log](test-results/t08-s03-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t08-s03-build.log](test-results/t08-s03-build.log) | Pass（`BUILD_EXIT=0`，0 Warning / 0 Error） |
| 代码格式 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t08-s03-format.log](test-results/t08-s03-format.log) | Pass（`FORMAT_EXIT=0`） |
| S03 聚焦单元测试 | `--filter "Requirement=CVNA-M2-T08-S03"` → [t08-s03-unit-focused.log](test-results/t08-s03-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `CloudVNA.UnitTests` → [t08-s03-unit-full.log](test-results/t08-s03-unit-full.log) | Pass（293/293） |
| 架构测试 | `CloudVNA.ArchitectureTests` → [t08-s03-architecture.log](test-results/t08-s03-architecture.log) | Pass（52/52） |
| RLS 集成回归 | `scripts/postgres/run-rls-primitive-tests.sh` → [t08-s03-rls.log](test-results/t08-s03-rls.log) | Pass（57/57） |
| S3 契约回归 | `scripts/storage/run-s3-provider-contract-tests.sh` → [t08-s03-s3-contract.log](test-results/t08-s03-s3-contract.log) | Pass（40/40） |
| X0 回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t08-s03-x0-regression.log](test-results/t08-s03-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`） |
| 治理检查 | `python3 scripts/ci/check-governance-config.py` → [t08-s03-governance.log](test-results/t08-s03-governance.log) | Pass（`result: PASS`） |

## 3. 用例与断言证据

- **负向集成矩阵**（`Gateway_mtls_and_rate_limit_negative_integration_is_redacted_and_archives_evidence`，`Requirement=CVNA-M2-T08-S03`）：`missing_certificate`→401 `MTLS_CERT_REQUIRED`；`spoofed_x_client_cert_header`→401；`plain_http_rejected`→403 `TLS_REQUIRED`；`unknown_fingerprint_same_ca`→403 `MTLS_UNKNOWN_FINGERPRINT`；`valid_certificate_first_request`→200；`rate_limit_exceeded`→429 `RATE_LIMIT_EXCEEDED`；`non_gateway_path_bypass`→200。7/7 通过。
- **JSON 证据**：[ingestion-mtls-rate-limit-negative-summary.json](security/ingestion-mtls-rate-limit-negative-summary.json) 记录 `scenariosChecked=7`、`passed=7`、`failed=0`、`p0=0`、`p1=0`、`logRedactionVerified=true`，仅含场景名/状态码/错误码。
- **脱敏断言**：所有响应体通过敏感 token 检查，无证书 DER、指纹、异常栈、SQL 或源码路径。

## 4. 结论与后续

- `CVNA-M2-T08-S03` 完成判据满足：mTLS/限流/错误响应负向集成测试 7/7 通过且日志脱敏，证据文件已归档。
- 证据边界：本地测试 CA、内存目录与 ASP.NET Core 中间件管线；真实 TLS 握手、OpenSSL 对端与外部 Gateway 联调受 `XGW-003`/`XGW-004` 未回传限制，未伪造外部证据。
- 下一子任务：`CVNA-M2-T09-S01`（PlatformTenantContext 审批工单模型）。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `tests/unit/CloudVNA.UnitTests/IngestionSecurityTests.cs` | 455 | `abc92a93f5a076bcf2c6da4505acef90cb7998d0c756d01171e6df74e733ee4b` |
| `docs/verification/artifacts/m2/security/ingestion-mtls-rate-limit-negative-summary.json` | 55 | `b0230bb27803d56774cec3183a88fc86d610a42bff2941914358757fb7b1585a` |
| `docs/verification/artifacts/m2/test-results/t08-s03-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m2/test-results/t08-s03-build.log` | 74 | `16a7e58626db6733b3c94ae860f60dabe39ab7530d4ab08d2beae052d3af20f3` |
| `docs/verification/artifacts/m2/test-results/t08-s03-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m2/test-results/t08-s03-unit-focused.log` | 5 | `b28fb1007a52fda7e0becd685a3ff217c2829f356b295202a4831b6b1444c8c3` |
| `docs/verification/artifacts/m2/test-results/t08-s03-unit-full.log` | 5 | `5efe5dce87803f7e09c9d40cdfefc8a299fe97200fc84c8035e42e7344c48cd7` |
| `docs/verification/artifacts/m2/test-results/t08-s03-architecture.log` | 5 | `0c3de343a8eb30655e61aa04965a5738b8b1970a97d56145a159d8375c328b33` |
| `docs/verification/artifacts/m2/test-results/t08-s03-rls.log` | 26 | `69d5426a4187b8a3c661ebdf2c6363bf6af13d48751f7eb2c6904ecf6f79ee42` |
| `docs/verification/artifacts/m2/test-results/t08-s03-s3-contract.log` | 27 | `7385726c7bfc2496f3341fbd147a5001dae41cc4fcb3a086a28d1c0c8c4aa571` |
| `docs/verification/artifacts/m2/test-results/t08-s03-x0-regression.log` | 32 | `9e20fa8b84fa62cf4a3de352c92c1d43afa50113c5bf63bf89a6eeefc3c671ce` |
| `docs/verification/artifacts/m2/test-results/t08-s03-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

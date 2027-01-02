# CVNA-M2-T08-S02 限流与标准错误响应证据

- 日期：2027-01-02
- 分支：`feat/m1-t05-s01-encryption-contracts`（工作区未提交）
- 任务定义：[08_里程碑子任务分解与依赖关系.md](../../../dev/08_里程碑子任务分解与依赖关系.md) `CVNA-M2-T08-S02`（限流与错误响应：实现按租户/Gateway 限流及标准错误响应；判据：`TC-SEC-015` 与限流断言通过、不泄漏内部细节）
- 关联用例：`TC-SEC-015`、`TC-SEC-019`
- 依赖：`CVNA-M2-T08-S01` 已完成

## 1. 实现范围与设计

在 [IngestionSecurity.cs](../../../../src/modules/Ingestion/CloudVNA.Modules.Ingestion.Application/Security/IngestionSecurity.cs) 与 [GatewayMtlsMiddleware.cs](../../../../src/hosts/CloudVNA.IngestionHost/GatewayMtlsMiddleware.cs) 实现：

1. **两级限流**：`GatewayRateLimiter` 按租户与 `(租户, Gateway)` 两级固定窗口计数，超限返回 `429 RATE_LIMIT_EXCEEDED`、`Retry-After` 秒数与 `RateLimit-Limit`/`RateLimit-Remaining` 响应头；其他租户/其他 Gateway 互不影响，窗口滑动后恢复。
2. **标准错误响应**：`IngestionProblemFactory` 输出 `application/problem+json`，包含 `type`/`title`/`status`/`detail`/`code`/`traceId`；错误文案统一通用描述，不包含异常栈、SQL、文件路径、证书 DER/指纹或内部实现细节。
3. **TLS 安全基线**：`TlsSecurityPolicy` 仅允许 TLS 1.2（要求 ECDHE 前向保密）与 TLS 1.3，拒绝 SSLv3/TLS1.0/TLS1.1、RC4/3DES/DES/NULL/匿名等弱套件；`IngestionHost` Kestrel 配置 `SslProtocols = Tls12 | Tls13`，中间件在存在 `ITlsHandshakeFeature` 时校验协商协议与套件。
4. **伪造转发头**：中间件移除外部 `X-Client-Cert` 头且不将其用于认证。

## 2. 测试与验证结果

| 验证项 | 命令/日志 | 结果 |
|---|---|---|
| 锁文件恢复 | `dotnet restore CloudVNA.sln --locked-mode` → [t08-s02-restore.log](test-results/t08-s02-restore.log) | Pass（`RESTORE_EXIT=0`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` → [t08-s02-build.log](test-results/t08-s02-build.log) | Pass（`BUILD_EXIT=0`，0 Warning / 0 Error） |
| 代码格式 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` → [t08-s02-format.log](test-results/t08-s02-format.log) | Pass（`FORMAT_EXIT=0`） |
| S02 聚焦单元测试 | `--filter "Requirement=CVNA-M2-T08-S02"` → [t08-s02-unit-focused.log](test-results/t08-s02-unit-focused.log) | Pass（1/1） |
| 全量单元测试 | `CloudVNA.UnitTests` → [t08-s02-unit-full.log](test-results/t08-s02-unit-full.log) | Pass（293/293） |
| 架构测试 | `CloudVNA.ArchitectureTests` → [t08-s02-architecture.log](test-results/t08-s02-architecture.log) | Pass（52/52） |
| RLS 集成回归 | `scripts/postgres/run-rls-primitive-tests.sh` → [t08-s02-rls.log](test-results/t08-s02-rls.log) | Pass（57/57） |
| S3 契约回归 | `scripts/storage/run-s3-provider-contract-tests.sh` → [t08-s02-s3-contract.log](test-results/t08-s02-s3-contract.log) | Pass（40/40） |
| X0 回归 | `bash scripts/verify-x0-gate-t10-review.sh` → [t08-s02-x0-regression.log](test-results/t08-s02-x0-regression.log) | Pass（`PASS_COUNT=12 FAIL_COUNT=0`） |
| 治理检查 | `python3 scripts/ci/check-governance-config.py` → [t08-s02-governance.log](test-results/t08-s02-governance.log) | Pass（`result: PASS`） |

## 3. 用例与断言证据

- **限流断言**（`Gateway_rate_limit_and_problem_responses_are_standard_redacted_and_enforced_per_tenant_and_gateway`，`Requirement=CVNA-M2-T08-S02`）：租户 A/Gateway A 阈值 2 时第 1/2 次允许且 `Remaining=1/0`，第 3 次 `429` 且 `Scope=gateway`、`RetryAfter ∈ (0, 60s]`；租户 A/Gateway A2 首请求允许后触发 `Scope=tenant` 租户级拒绝；租户 B 独立允许；推进 61s 后恢复。
- **标准错误响应**：错误载荷序列化包含 `status=403`、`code=MTLS_UNKNOWN_FINGERPRINT`、`traceId`；限流载荷 `status=429`、`code=RATE_LIMIT_EXCEEDED`；断言不含 `Exception`/`StackTrace`/`Npgsql`/`SELECT`/`at CloudVNA`/`.cs`/`BEGIN CERTIFICATE`/`derSha256`。
- **TLS 基线**：`AllowedProtocols == Tls12 | Tls13`；TLS1.2 ECDHE AES-GCM 与 TLS1.3 AES-GCM 允许；SSLv3/TLS1.0/TLS1.1 返回 `TLS_VERSION_REJECTED`；3DES 返回 `TLS_CIPHER_REJECTED`；TLS1.2 纯 RSA 密钥交换返回 `TLS_KEY_EXCHANGE_REJECTED`；含 NULL 套件拒绝。
- **中间件适配器**：缺证书 `401` problem+json；伪造 `X-Client-Cert` 仍 `401`；明文 HTTP `403 TLS_REQUIRED`；合法证书通过并写入 `TenantId`/`GatewayId` 上下文项；连续请求超过限流返回 `429`、`Retry-After=60` 与 `RATE_LIMIT_EXCEEDED`；非 Gateway 路径不拦截。

## 4. 结论与后续

- `CVNA-M2-T08-S02` 完成判据满足：按租户/Gateway 限流与标准 `problem+json` 错误响应生效且不泄漏内部细节，TLS 安全基线策略已实现并配置到 `IngestionHost`。
- 证据边界：TLS 策略与中间件行为通过单元/适配器测试与配置验证；真实 OpenSSL 对端 `s_client` 握手矩阵与外部 Gateway 联调需在可运行 HTTPS 监听环境及 `XGW-003`/`XGW-004` 回传后补充，未伪造外部握手结果。
- 下一子任务：`CVNA-M2-T08-S03`（安全负向测试与证据）。

## 5. 证据文件哈希与行数

| 文件 | 行数 | SHA-256 |
|---|---:|---|
| `src/modules/Ingestion/CloudVNA.Modules.Ingestion.Application/Security/IngestionSecurity.cs` | 351 | `6efff37920c16562d98c72b9881a2a7ebd015550b170e35882be83e842a40755` |
| `src/hosts/CloudVNA.IngestionHost/GatewayMtlsMiddleware.cs` | 120 | `fa371edeeab44d78066e37b8b09e8acfbc61739291e843c1f681a5a77905dff3` |
| `src/hosts/CloudVNA.IngestionHost/Program.cs` | 22 | `50686adf66327a71d05fa63056aa8c08a7fef6242d2458af77fd60b994e21e9c` |
| `tests/unit/CloudVNA.UnitTests/IngestionSecurityTests.cs` | 455 | `abc92a93f5a076bcf2c6da4505acef90cb7998d0c756d01171e6df74e733ee4b` |
| `docs/verification/artifacts/m2/test-results/t08-s02-restore.log` | 3 | `d7f51b782e567e65c55dfb13390c6804a137656cbfdc8818bf9ad2738ae55b2e` |
| `docs/verification/artifacts/m2/test-results/t08-s02-build.log` | 74 | `28fbeecbbdb912b047c1608205cc30e74353a03c39067d6bd9e11d92cf8161c0` |
| `docs/verification/artifacts/m2/test-results/t08-s02-format.log` | 2 | `ac84fc6cdfcec3be32a1294f01796af69293229ce94d154a6946056aeacda3aa` |
| `docs/verification/artifacts/m2/test-results/t08-s02-unit-focused.log` | 5 | `63d765d5aa5588407c975289eb9ba34e20819b30d84de1e57f9cd8fcbf6ee885` |
| `docs/verification/artifacts/m2/test-results/t08-s02-unit-full.log` | 5 | `5efe5dce87803f7e09c9d40cdfefc8a299fe97200fc84c8035e42e7344c48cd7` |
| `docs/verification/artifacts/m2/test-results/t08-s02-architecture.log` | 5 | `ae5eded01c588af77f7de125057deebfb69d87a992667ab7c23d77e6552e0c24` |
| `docs/verification/artifacts/m2/test-results/t08-s02-rls.log` | 26 | `005f80c741358d60fd96a1a2b56aee8bb48a6ae1e6cbeb472718bff93e7810cc` |
| `docs/verification/artifacts/m2/test-results/t08-s02-s3-contract.log` | 27 | `91bb22ea03e3a86537d7be6996d6e3a40ffff75ea4156edd337363221ce70ba9` |
| `docs/verification/artifacts/m2/test-results/t08-s02-x0-regression.log` | 32 | `d7ff53e0095970bfb0581c302a29ea1f994c7cd0abe0b1e6dc2ef83d460b41d7` |
| `docs/verification/artifacts/m2/test-results/t08-s02-governance.log` | 13 | `6eb2bd5d200bbcb0d51e0586896c1eda218497707bb631232906e722db0853f0` |

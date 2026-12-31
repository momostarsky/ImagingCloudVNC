# CVNA-M1-T02-S03 交付与验证证据：统一 S3 错误映射、超时与可重试边界

## 1. 元数据

| 字段 | 值 |
|---|---|
| 需求编号 | `CVNA-M1-T02-S03` |
| 所属主任务 | `CVNA-M1-T02`（S3 Provider 流式 Put/Get/Head/Exists/Multipart；4 子项中 `S01`/`S02`/`S03` 已完成，仍非全量 AND，保持 `进行中`、`0%`） |
| 里程碑 / 阶段 | `M1`（`执行中`，`E1 = Pass` 2026-12-31，按 `CR-Gate-2026-0001` 本地等价环境） |
| 架构基线 | `CVNA-ARCH-1.2.1` |
| 基线提交 | `d752818`（`main`，`CVNA-M1-T02-S02` 合入后） |
| 取证日期（UTC） | `2026-12-31` |
| 依赖/契约依据 | PRD §7.1、§8.3（Must）；ADR-002、ADR-017；`CVNA-M1-T02` 任务验收“统一 S3 错误映射、超时与可重试边界，保留幂等语义；异常场景测试覆盖且不重复副作用” |
| 验收范围 | 标准化 `S3ProviderException`/`S3ErrorCategory` 与 `S3ProviderOptions`；错误分类映射；单次调用超时与最大重试边界；按幂等性白名单重试；SDK 隐式重试关闭；故障注入测试验证重试次数、超时映射、调用方取消、非幂等操作不重试、UploadPart 可寻址流回放、Abort 幂等与凭证不泄漏 |
| 非本子任务范围 | 真实 AWS 故障矩阵与补证 `R-022`（Open）；`objectStatus` 数据库状态机/两阶段入库（`M1-T03`/`M1-T04`/`M3`）；应用层重试调度与死信策略（后续编排/任务层）；SSE-KMS/信封加密（`M1-T05`）；MinIO/AWS 双后端矩阵（`M1-T09`）；本子任务未改变 S01/S02 已约定的 `Get/Head` 404 返回 null、`Exists` false 语义 |
| 个人开发者签署 | `Hansen`（个人开发者模式，按角色帽权自评；无第二独立评审人，不冒签外部角色） |

## 2. 产物清单与 SHA-256

| 产物 | SHA-256 |
|---|---|
| `src/modules/Storage/CloudVNA.Modules.Storage.Application/S3/IS3Provider.cs` | `b7abda7fd52c760c8fc40ee0f206ec817410b6ea15cc16a774bf9a4593117c5d` |
| `src/modules/Storage/CloudVNA.Modules.Storage.Application/S3/S3MultipartModels.cs` | `439509eb7d11490fc63040b236e0ff9dcf2fc272c78c0ae11e5c9e7f6b60f796` |
| `src/modules/Storage/CloudVNA.Modules.Storage.Application/S3/S3Errors.cs` | `84f91b8dd584938d32c2862ab4171d7e502d791cd575f0b768365ef36cffb5cf` |
| `src/infrastructure/CloudVNA.Infrastructure/S3/AmazonS3ProviderFactory.cs` | `5bfe239ccb4b6d0f8e85397357925891abbdfe8e0dac4a90b301bcdda317ff5f` |
| `src/infrastructure/CloudVNA.Infrastructure/S3/S3ErrorMapper.cs` | `bc3afdfaab6d0e888d2b471e9f64eecff6646d070445ced081bee2707889e98a` |
| `src/infrastructure/CloudVNA.Infrastructure/CloudVNA.Infrastructure.csproj` | `a72b4afba96943535ef9cf733642169c1030b330973b105fb11e0b83d7fabee6` |
| `src/infrastructure/CloudVNA.Infrastructure/packages.lock.json` | `a322e3ac63df065cc78344ac6d843fc0bc8d8527c25edf85d2b0c75169e8a7fc` |
| `tests/integration/CloudVNA.S3ProviderContractTests/S3ProviderContractTests.cs` | `bc17ddfa56b790ef3c7be462b9d7ba4c6a1cbf9d93f5ee9b38cbfc64ab03f15c` |
| `tests/integration/CloudVNA.S3ProviderContractTests/S3MultipartContractTests.cs` | `8f3a2d0649cba282560d090db16e6488e73887209c891a2d16545786e467bb3b` |
| `tests/integration/CloudVNA.S3ProviderContractTests/S3ErrorRetryContractTests.cs` | `75bee00fc008a83092ce833ec5eff5bc3924234701a94e3e3c6598aae1f50c46` |
| `tests/integration/CloudVNA.S3ProviderContractTests/CloudVNA.S3ProviderContractTests.csproj` | `7a6063448e780d5e635fa2b3d139daf55477509ed5a350a2d34c10bd0c501264` |
| `tests/integration/CloudVNA.S3ProviderContractTests/packages.lock.json` | `b41383beea9a0fb0de5b8a5daa9058805dc04193f1c3d6eea2b7564f8eddae93` |
| `scripts/storage/run-s3-provider-contract-tests.sh` | `2d312f2da7f3d123a16df56725503e079645bf0b30c749ba19ba0d9b1ad1771a` |
| `docs/verification/artifacts/m1/test-results/t02-s03-restore.log` | `40d104602671164ab3958225da3e1c8cabd55f0251d6df6bc911d9d5a24f44ce` |
| `docs/verification/artifacts/m1/test-results/t02-s03-build.log` | `46c5fe385f846cd0e077e177d98cbb052b1a10e95cd0e8ae6ff1b25095bb7346` |
| `docs/verification/artifacts/m1/test-results/t02-s03-s3-contract.log` | `ba96ac3c795f7d02ee9faacf389999aab59f100f9846f0f8b445af6e7e5f32de` |
| `docs/verification/artifacts/m1/test-results/t02-s03-unit.log` | `3b98f3b1ac6c4cec15b68a811f52fd9e60ada810514c9645bbd7b08b25632fda` |
| `docs/verification/artifacts/m1/test-results/t02-s03-architecture.log` | `7fdacc3832b61da7ba16a24dfd6533036d04950412b91473a5726ba76e67e33b` |
| `docs/verification/artifacts/m1/test-results/t02-s03-rls-regression.log` | `e92c50072bc52db159e7d65dc8872e71b11ddd6f1b95ae1a7ed17f6783a7bb92` |
| `docs/verification/artifacts/m1/test-results/t02-s03-static-checks.log` | `bf1caab6fcf123341840bdd62142d70818cddd5971c628fba9394955afb3c285` |
| `docs/verification/artifacts/m1/test-results/t02-s03-x0-regression.log` | `8a4783466eea9d7a24e2dd624678bceeaf22523bc3683171a6f3d338ec965a6b` |

> 生产实现当前共 5 个文件、1064 行（含 XML 注释与空行；S02 基线 706 行 + S03 增量 358 行），其中非空非注释有效代码 888 行（S02 基线 576 行 + S03 增量 312 行）；新增 `S3Errors.cs` 与 `S3ErrorMapper.cs` 保持错误模型在 Application、AWS 映射在 Infrastructure 的分层边界。无新增 NuGet 包，`packages.lock.json` 未变更并经 `--locked-mode` 复核。

## 3. 契约与实现摘要

| 设计项 | 实现结果 |
|---|---|
| 标准化错误模型（Application） | 新增 `S3ErrorCategory`（`NotFound`/`AccessDenied`/`Throttled`/`Timeout`/`Transient`/`Conflict`/`InvalidRequest`/`Unknown`）与 `S3ProviderException`（`Operation`、`Category`、`IsRetryable`、`Attempts`、`StatusCode`、`ErrorCode`）；消息仅含操作名、分类、尝试次数、状态码与错误码，不包含凭据/签名 |
| 超时与重试配置 | `S3ProviderOptions` 默认 `MaxRetries=2`、`OperationTimeout=100s`、`RetryBaseDelay=200ms`；硬上限 `MaxRetries` 0–5、`OperationTimeout` (0,10m]、`RetryBaseDelay` [0,30s]，越界 `ArgumentOutOfRangeException`；`IS3ProviderFactory.Create` 增加可选 `options` 参数并保持既有调用兼容 |
| SDK 隐式重试关闭 | `AmazonS3Config.MaxErrorRetry = 0`，所有重试由 Provider 显式策略控制并计入 `Attempts`；SDK 超时设置为 `OperationTimeout + 1s`，由每次调用的 linked `CancellationTokenSource` 执行实际超时 |
| 每次尝试超时与取消语义 | 每次尝试创建 linked CTS 并 `CancelAfter(OperationTimeout)`；调用方取消优先保留 `OperationCanceledException` 且不重试；非调用方取消的超时统一映射 `Category=Timeout`、`IsRetryable=true` 并按重试策略处理 |
| 错误映射（Infrastructure） | `S3ErrorMapper` 将 `AmazonS3Exception`/`AmazonServiceException`/超时/网络 `HttpRequestException`/`IOException` 映射为标准分类：404/`NoSuch*`→`NotFound`（不可重试）；401/403/鉴权错误→`AccessDenied`（不可重试）；429/`SlowDown`/`Throttling*`→`Throttled`（可重试）；408/`RequestTimeout`→`Timeout`（可重试）；5xx/`InternalError`/`ServiceUnavailable`/`OperationAborted`→`Transient`（可重试）；409/412→`Conflict`；其余 4xx→`InvalidRequest`；未识别→`Unknown` |
| 幂等重试白名单 | 允许自动重试：`GetObject`、`HeadObject`/`Exists`、`UploadPart`（要求可寻址分片流并重置到初始位置后重放）、`AbortMultipartUpload`；禁止自动重试：`PutObject`、`InitiateMultipartUpload`、`CompleteMultipartUpload`，避免重复对象版本、重复上传会话或重复完成副作用 |
| 退避边界 | 指数退避 `RetryBaseDelay × 2^(attempt-1)`，单次等待上限 30s；达到 `MaxRetries` 后抛出最终 `S3ProviderException`（保留实际 `Attempts`） |
| 幂等语义 | `AbortMultipartUploadAsync` 对 404/`NoSuchUpload` 幂等成功，并按可重试操作参与有限重试；`PutMultipartAsync` 失败清理仍调用 Abort（独立重试边界），保持 S02 已实现的失败自动清理语义 |
| 既有语义保持 | S01/S02 已约定的 `Get/Head` 404→null、`Exists`→false、对象键校验、分片约束与库内回放/清理行为不变；应用层仍不引用任何 AWSSDK 类型 |

## 4. 验证执行记录（本地等价 MinIO + 本地故障注入 HTTP 端点，`LOCAL_EQUIVALENT_NOT_AWS`）

| 验证项 | 命令/夹具 | 结果 |
|---|---|---|
| 锁定依赖还原 | `dotnet restore CloudVNA.sln --locked-mode` | 退出码 0（`t02-s03-restore.log`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` | 0 Warning / 0 Error（`t02-s03-build.log`） |
| S3 契约测试（含 S01/S02 回归） | `scripts/storage/run-s3-provider-contract-tests.sh --logger "console;verbosity=detailed"`：S01/S02 走本地 MinIO 容器；S03 走本地 `FaultInjectingS3Server` HTTP 端点 | 20/20 通过（`t02-s03-s3-contract.log`）：S01 5/5 + S02 5/5 回归 + S03 10/10 新增 |
| 重试预算耗尽与映射 | `GetObject` 始终 503 `SlowDown`，`MaxRetries=2`、退避 10ms | `S03_RETRY_EXHAUSTED=PASS attempts=3 server_requests=3 category=Throttled retryable=True`；恰好 3 次尝试后抛出标准化异常 |
| 幂等读重试后恢复 | `GetObject` 前 2 次 503 `SlowDown`，第 3 次 200 返回对象 | `S03_RETRY_RECOVERED=PASS attempts=3 server_requests=3 etag=recovered-etag`；内容与 ETag 正确 |
| 权限错误不重试且不泄漏凭证 | `GetObject` 403 `AccessDenied` | `S03_ACCESS_DENIED=PASS attempts=1 server_requests=1 credentials_in_exception=false`；`Category=AccessDenied`、`IsRetryable=false`、异常字符串不含测试 Access/Secret Key |
| 超时映射与重试 | 服务端延迟 2000ms，`OperationTimeout=120ms`、`MaxRetries=1` | `S03_TIMEOUT_RETRY=PASS attempts=2 server_requests=2 elapsed_ms≈280 category=Timeout`；耗时远低于服务端延迟，重试次数受限 |
| 调用方取消保留且不重试 | 服务端延迟 2000ms，调用方 120ms 取消 | `S03_CALLER_CANCELLATION=PASS server_requests=1 exception=OperationCanceledException` |
| 非幂等操作不重试 | 始终 503 `SlowDown` 下调用 InitiateMultipartUpload 与 PutObject，`MaxRetries=2` | `S03_NON_IDEMPOTENT_NO_RETRY=PASS initiate_attempts=1 put_attempts=1 server_requests_per_operation=1`；`IsRetryable=true` 但受操作语义约束不自动重试 |
| UploadPart 重试回放分片载荷 | 第 1 次 503 `SlowDown`，第 2 次 200 返回 ETag；捕获两次请求体 | `S03_UPLOADPART_REWIND=PASS attempts=2 server_requests=2 bodies_captured=2 payload_present_in_both=true`；分片流回到初始位置后两次请求体均含完整分片载荷 |
| Abort 幂等与重试 | 第 1 次 503 `SlowDown`，第 2 次 404 `NoSuchUpload` | `S03_ABORT_IDEMPOTENT=PASS server_requests=2 attempt1=503 SlowDown attempt2=404 NoSuchUpload swallowed=true`；无异常且仅重试 1 次 |
| Complete 缺上传映射 | `CompleteMultipartUpload` 404 `NoSuchUpload`，`MaxRetries=2` | `S03_COMPLETE_NOT_FOUND=PASS attempts=1 server_requests=1 category=NotFound retryable=False`；不重试 |
| 配置边界校验 | 6 组非法参数 + 自定义参数 + 默认值 | `S03_OPTIONS_VALIDATION=PASS invalid_cases=6 default_max_retries=2 max_allowed_retries=5` |
| 单元测试回归 | `dotnet test tests/unit/CloudVNA.UnitTests/... -c Release --no-build` | 91/91 通过（`t02-s03-unit.log`） |
| 架构测试 | `dotnet test tests/architecture/CloudVNA.ArchitectureTests/... -c Release --no-build` | 52/52 通过（`t02-s03-architecture.log`） |
| PostgreSQL RLS 回归 | `scripts/postgres/run-rls-primitive-tests.sh` | 41/41 通过（`t02-s03-rls-regression.log`） |
| 格式检查 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` | 退出码 0（无输出） |
| 静态检查 | 分层无 AWS 类型泄漏、无静态客户端、重试白名单/禁止项、SDK 隐式重试关闭、每次超时、取消保留、退避上限、Abort 幂等、流回放、凭证样本零出现、日志计数 | `STATIC_CHECKS_PASS= True`（`t02-s03-static-checks.log`） |
| X0 冻结证据回归 | `scripts/verify-x0-gate-t10-review.sh` | `PASS_COUNT=12 FAIL_COUNT=0`（`t02-s03-x0-regression.log`） |

> 故障注入 HTTP 端点为测试进程内一次性 `HttpListener`（随机 loopback 端口、无外部网络/无持久化数据），S01/S02 仍使用本地 MinIO 镜像 `official-minio-release-mirror-eef6581f6509f43ece007a6f2eb4c5e3ce41498c8956e919a7ac7b4b170fa431`。契约日志不打印凭据，静态检查确认测试凭据样本与 MinIO 凭据赋值模式出现次数为 0。上述验证均为本地等价环境结果，不冒充真实 AWS S3；`R-022` 保持 `Open`。

## 5. 验收判据对照与残余事项

| 判据 | 证据 | 结论 |
|---|---|---|
| 统一 S3 错误映射 | `S3ErrorMapper` 覆盖 8 类分类；403/503/超时/404 `NoSuchUpload` 等故障注入断言 `Category`/`StatusCode`/`ErrorCode`/`Operation`/`Attempts`；异常不泄漏凭据 | Pass（本地等价） |
| 超时边界 | 每次尝试 linked CTS 超时；`MaxRetries` 0–5 上限；超时场景两次尝试后在约 0.28s 内返回映射 Timeout，而非等待 2s 服务端延迟 | Pass |
| 可重试边界与不重复副作用 | 幂等读/Abort/UploadPart（可寻址流回放）允许有限重试；Put/Initiate/Complete 明确不自动重试；重试次数与请求计数逐一断言；退避上限与最大尝试次数明确 | Pass |
| 保留幂等语义 | Abort 对 404 `NoSuchUpload` 幂等成功且可安全重试；UploadPart 重放前重置流位置且两次请求体均含完整载荷；调用方取消不被当作瞬态错误重试 | Pass |
| 异常场景测试覆盖 | 新增 10 项 S03 测试全部通过；S01/S02 既有 10 项契约测试回归通过；单元/架构/RLS/X0 回归通过 | Pass |
| 不伪造/不越界 | 未宣称真实 AWS 验证、`objectStatus` 状态机、应用层重试编排或加密完成；所有日志与哈希均对应本次真实执行与仓库文件 | 已标注 |

- **个人开发者签署**：`Hansen` 以角色帽权审阅错误模型、映射规则、重试白名单、超时/退避边界、10 项故障注入测试与回归日志及凭证不泄漏检查，确认 `CVNA-M1-T02-S03` 完成。
- **父任务与进度**：`CVNA-M1-T02` 已完成 3/4（`S01`/`S02`/`S03`），因 `S04` 未完成，父任务保持 `进行中`、按全量 AND roll-up 仍 `0%`；`M1` 子任务 `Done` 6/34（`17.65%`，加权 `8%` 不变），总子任务 `Done` 44/366（`12.02%`）；未同步修改冻结 M0/X0 证据。
- **未伪造项**：无第二独立评审人、无真实 AWS 验证、无数据库状态机/应用层重试/加密越界声明；`R-022` 保持 Open。

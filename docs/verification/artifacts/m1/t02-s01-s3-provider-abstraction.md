# CVNA-M1-T02-S01 交付与验证证据：S3 Provider 抽象与流式 Put/Get/Head/Exists

## 1. 元数据

| 字段 | 值 |
|---|---|
| 需求编号 | `CVNA-M1-T02-S01` |
| 所属主任务 | `CVNA-M1-T02`（S3 Provider 流式 Put/Get/Head/Exists/Multipart；父任务 4 子项仅 S01 完成，保持 `进行中`，全量 AND roll-up 仍 `0%`） |
| 里程碑 / 阶段 | `M1`（`执行中`，`E1 = Pass` 2026-12-31，按 `CR-Gate-2026-0001` 本地等价环境） |
| 架构基线 | `CVNA-ARCH-1.2.1` |
| 基线提交 | `8030663`（`main`，`CVNA-M1-T01-S03` 合入后） |
| 取证日期（UTC） | `2026-12-31` |
| 依赖/契约依据 | PRD §7.1、§8.3（Must）；ADR-002、ADR-017；SP0-B 本地 MinIO 验证口径 |
| 验收范围 | 定义 `IS3Provider`/`IS3ProviderFactory` 契约；在 `CloudVNA.Infrastructure` 实现流式 Put/Get/Head/Exists 最小闭环；契约测试基于本地 MinIO 等价环境通过 |
| 非本子任务范围 | Multipart/分片、错误映射与重试边界（`S02/S03` 等）、完整对象键规范 `M1-T03`、SSE-KMS/信封加密与 AAD `M1-T05`、真实 AWS 补证 `R-022`（Open） |
| 个人开发者签署 | `Hansen`（个人开发者模式，按角色帽权自评；无第二独立评审人，不冒签任何外部角色） |

## 2. 产物清单与 SHA-256

| 产物 | SHA-256 |
|---|---|
| `src/modules/Storage/CloudVNA.Modules.Storage.Application/S3/IS3Provider.cs` | `bb772350699b744dfd082f5aa78eb51b5ef323965f9670413bc6a4a500acde7c` |
| `src/infrastructure/CloudVNA.Infrastructure/S3/AmazonS3ProviderFactory.cs` | `1f15e10e6c77fd46cbbe1495c197a08e31de6ee39f555a0b067a75eec97e6471` |
| `src/infrastructure/CloudVNA.Infrastructure/CloudVNA.Infrastructure.csproj` | `a72b4afba96943535ef9cf733642169c1030b330973b105fb11e0b83d7fabee6` |
| `src/infrastructure/CloudVNA.Infrastructure/packages.lock.json` | `a322e3ac63df065cc78344ac6d843fc0bc8d8527c25edf85d2b0c75169e8a7fc` |
| `tests/integration/CloudVNA.S3ProviderContractTests/CloudVNA.S3ProviderContractTests.csproj` | `7a6063448e780d5e635fa2b3d139daf55477509ed5a350a2d34c10bd0c501264` |
| `tests/integration/CloudVNA.S3ProviderContractTests/S3ProviderContractTests.cs` | `f9c3e134e6607e5716acde2e9269258b8b220fd883c8c1c2126a7d23cfe179c7` |
| `tests/integration/CloudVNA.S3ProviderContractTests/packages.lock.json` | `b41383beea9a0fb0de5b8a5daa9058805dc04193f1c3d6eea2b7564f8eddae93` |
| `scripts/storage/run-s3-provider-contract-tests.sh` | `e969f332e84fed8df0799a939b2f0f05d6e573fff091caebb01b8a65e7dbc7c7` |
| `docs/verification/artifacts/m1/test-results/t02-s01-restore.log` | `40d104602671164ab3958225da3e1c8cabd55f0251d6df6bc911d9d5a24f44ce` |
| `docs/verification/artifacts/m1/test-results/t02-s01-build.log` | `2deabc4263ee7809b2778f5a8bcaeb4dfd64c6472ab3015b8ca48cbb30905b24` |
| `docs/verification/artifacts/m1/test-results/t02-s01-s3-contract.log` | `bead1ae74b1302711cebab082704192a38d3ad8ba84541a210d9dd9ace2fa665` |
| `docs/verification/artifacts/m1/test-results/t02-s01-unit.log` | `cd42aad530374f68d8e2afc39c3701af1f72b797e1c1eedd4dc628f7b0f0e5e2` |
| `docs/verification/artifacts/m1/test-results/t02-s01-architecture.log` | `2d2053fc4e0b95bde022d546c3ae71a54fb8bd3a2059bdabb077a7f9ce261c11` |
| `docs/verification/artifacts/m1/test-results/t02-s01-rls-regression.log` | `b96ef8d6965af0c52f2dc6d5fcf4918e97bbc8aafa57137b1d1bddd7dfb245e7` |
| `docs/verification/artifacts/m1/test-results/t02-s01-static-checks.log` | `09f3fefff64f253165617f8811508b2a60e733ed100a797d646affac4dcf805f` |
| `docs/verification/artifacts/m1/test-results/t02-s01-x0-regression.log` | `154a8f2d4699cba5be9c6ae46cd262c81dc13d6dbfbb0811cc151b8aef92adb0` |

> 上表哈希按提交前内容计算；本证据文档自身不列入哈希。生产实现共 2 个文件、322 行（含 XML 注释与空行），其中非空非注释有效代码 259 行，符合单子任务“可复核、不过度设计（参考约 300 行）”约束。锁文件由 `dotnet restore --force-evaluate` 更新后经 `--locked-mode` 复核。

## 3. 契约与实现摘要

| 设计项 | 实现结果 |
|---|---|
| 端口抽象 | `CloudVNA.Modules.Storage.Application.S3` 定义 `IS3Provider`（`PutAsync`/`GetAsync`/`HeadAsync`/`ExistsAsync`）与 `IS3ProviderFactory`；不引用 AWSSDK 类型，流式契约仅使用 `System.IO.Stream` |
| 凭据边界 | `S3ProviderCredentials` 运行时注入、仅驻留内存；`ToString()` 固定返回 `S3ProviderCredentials(REDACTED)`，不序列化、不写日志、不落库；不新增任何明文凭据存储字段 |
| 客户端隔离 | `AmazonS3ProviderFactory.Create(profile, credentials)` 每次创建独立 `AmazonS3Client`，无静态客户端/全局缓存；`IS3Provider` 实现 `IAsyncDisposable` |
| 流式 Put | 传入调用方 `InputStream` 与已知 `ContentLength`，设置 `UseChunkEncoding=true`、内容类型与用户元数据；不把对象整体读入 `MemoryStream`/`byte[]`；零字节对象显式使用空只读流；ETag 去除引号规范化 |
| 流式 Get | 返回 `S3ObjectContent`，直接暴露底层响应流并在 `DisposeAsync` 释放响应资源；不整对象缓冲；404 返回 `null` |
| Head / Exists | Head 返回长度、ETag、ContentType、VersionId与用户元数据，404 返回 `null`；Exists 复用 Head 语义返回 bool；用户元数据键将 MinIO/S3 的 `x-amz-meta-` 前缀规范化为业务键（大小写不敏感） |
| 对象键与前缀 | 相对 `profile.KeyPrefix` 组合完整键；拒绝空键、起止斜线、反斜线、控制字符、空段/`.`/`..` 及超过 1024 字节的完整键；前缀隔离在同一 Bucket 内生效；完整键规范化规则仍由 `M1-T03` 补全 |
| 明确未做项 | 本子任务仅最小闭环，不实现 Multipart、S3 错误分类映射/重试、SSE-KMS/信封加密与 AAD；这些分别由 `M1-T02-S02/S03`、`M1-T05` 承接，不在本证据中提前宣称 |

## 4. 验证执行记录（本地等价 MinIO，`LOCAL_EQUIVALENT_NOT_AWS`）

| 验证项 | 命令/夹具 | 结果 |
|---|---|---|
| 锁定依赖还原 | `dotnet restore CloudVNA.sln --locked-mode` | 退出码 0（`t02-s01-restore.log`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` | 0 Warning / 0 Error（`t02-s01-build.log`） |
| 流式契约测试 | `scripts/storage/run-s3-provider-contract-tests.sh --logger "console;verbosity=detailed"`（一次性本地 MinIO 容器 `cvna-sp0b-minio:release-2025-07-23t15-54-02z`，随机本地端口/临时目录/运行期随机凭据，fixture 建 Bucket） | 5/5 通过（`t02-s01-s3-contract.log`） |
| 契约测试 1：往返 | 2 MiB 非可寻址流 Put → Head/Exists/Get → 分块读取对比 SHA-256；ETag 一致、ContentType/用户元数据往返、零字节对象往返 | Pass（`S3_ROUNDTRIP=PASS`） |
| 契约测试 2：缺失对象 | 缺失键 Get=`null`、Head=`null`、Exists=`false` | Pass |
| 契约测试 3：大对象流式 | 64 MiB 非可寻址生成流 Put/Get；禁止 `Length`/`Seek`/`Position` 的流成功；Put 分配 `4,526,056` 字节、Get 读取分派 `76,904` 字节（阈值 `33,554,432` 字节），SHA-256 一致 | Pass（`S3_STREAMING=PASS`，未整文件入内存） |
| 契约测试 4：前缀隔离 | 同 Bucket 两个 Profile（`hospital-a/isolated/`、`hospital-b/isolated/`）同相对键互不覆盖、各读回自身内容 | Pass（`S3_PREFIX_ISOLATION=PASS`） |
| 契约测试 5：参数/键校验 | 8 类非法对象键在 Put/Get/Head/Exists 均 `ArgumentException`；空键/空流/负长度/空 ContentType/空凭据拒绝；凭据 `ToString()` 脱敏且不泄漏示例值 | Pass |
| 单元测试回归 | `dotnet test tests/unit/CloudVNA.UnitTests/... -c Release --no-build` | 91/91 通过（`t02-s01-unit.log`） |
| 架构测试 | `dotnet test tests/architecture/CloudVNA.ArchitectureTests/... -c Release --no-build` | 52/52 通过（`t02-s01-architecture.log`） |
| PostgreSQL RLS 回归 | `scripts/postgres/run-rls-primitive-tests.sh` | 41/41 通过（`t02-s01-rls-regression.log`） |
| 格式检查 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` | 退出码 0 |
| 静态检查 | 契约/实现接口、无静态客户端、包版本、日志无凭据、流式阈值与本地边界标记 | `STATIC_CHECKS_PASS= True`（`t02-s01-static-checks.log`） |
| X0 冻结证据回归 | `scripts/verify-x0-gate-t10-review.sh` | `PASS_COUNT=12 FAIL_COUNT=0`（`t02-s01-x0-regression.log`） |

> 本地 MinIO 镜像 SHA-256：`official-minio-release-mirror-eef6581f6509f43ece007a6f2eb4c5e3ce41498c8956e919a7ac7b4b170fa431`（同 SP0-B 夹具）；测试日志仅记录随机端口/临时桶且不打印任何凭据值，检查 `S01_SECRET_MATERIAL_IN_LOG= 0`。

## 5. 验收判据对照与残余事项

| 判据 | 证据 | 结论 |
|---|---|---|
| `IS3Provider` 抽象契约落地且不泄漏 AWS 类型到 Application | `IS3Provider.cs` 仅含流式/记录/凭据内存模型；架构测试 52/52 | Pass |
| 流式 Put/Get/Head/Exists 最小闭环可用 | MinIO 契约 5/5；2 MiB/64 MiB/零字节对象往返；缺失语义正确 | Pass |
| 大对象不整文件入内存 | 64 MiB 非可寻址源流成功；Put/Get 分配远低于对象大小 | Pass |
| 不共享全局客户端/凭据、多租户前缀隔离 | 工厂每 Profile 新建客户端；同 Bucket 双前缀隔离测试通过；凭据脱敏断言通过 | Pass |
| 契约测试基于本地等价环境通过且不冒充 AWS | 日志标记 `LOCAL_EQUIVALENT_NOT_AWS`、本地镜像/随机端口、无真实 AWS 调用；`R-022` 保持 `Open` | Pass |
| 残留事项如实登记 | Multipart/错误映射重试/完整键规范/SSE-KMS 与信封加密、AWS 补证均未宣称完成 | 已标注 |

- **个人开发者签署**：`Hansen` 以角色帽权审阅契约、流式实现、MinIO 契约日志与无凭据泄漏检查，确认 `CVNA-M1-T02-S01` 完成。
- **父任务与进度**：`CVNA-M1-T02` 仅 `S01` 完成，父任务保持 `进行中`、按全量 AND roll-up 仍 `0%`；`M1` 子任务 `Done` 4/34（`11.76%`），总子任务 `Done` 42/366（`11.48%`）；未同步修改冻结 M0/X0 证据。
- **未伪造项**：无第二独立评审人、无真实 AWS 验证、无 Multipart/加密能力越界声明；所有测试结果与哈希均对应仓库真实文件与本次执行的本地日志。

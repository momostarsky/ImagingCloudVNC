# CloudVNA M0 符合性基线与版本冻结（X0 材料）

| 元数据 | 值 |
|---|---|
| 里程碑 | `M0` |
| 门禁 ID | `X0` |
| 报告版本 | `V1.0.0` |
| 架构基线 | `CVNA-ARCH-1.2.1` |
| 对应 Git Commit | `d0e85294066a850d3f5e671dd27fe0e075db73e5`（生成基态 `main`；本基线的提交与 PR 见证据文档记录） |
| 契约 Tag 与 SHA-256 | 契约 Tag：**未发布**（`M0` 仅内部骨架快照，对外契约包 tag 按 `M3`/`M4` 节点发布）；内部快照 `contracts/openapi/v1/SHA256SUMS` 文件 SHA-256：`7a255c8df3706285b9efeb68e474f53d1bc9afc8c3c065a876ca0b4b66c37a66` |
| 生成时间（UTC） | `2026-12-31T10:12:00Z` |
| 编制角色 | 平台/后端架构师（`Hansen`，个人开发者模式） |
| 状态 | `Final`（M0 基线冻结；后续变更须按 `05` 走 `CR-Baseline` 并递增版本） |

> 本文件按 `03 §4.1 ③ A` 冻结框架/fo-dicom/OHIF/DCMTK/容器镜像版本、NFR 基准硬件规格、`NFR-04` 索引规模与 PITR RPO/RTO 目标、CI 平台选择与依赖锁基线，作为 `X0` 准出核对与后续 `M1`–`M9` 符合性比较的唯一基准。所有数值来自真实环境采集日志与仓库锁定文件，采集命令与输出见 [t10-s04-environment-probe.log](artifacts/m0/test-results/t10-s04-environment-probe.log)、[t10-s04-dcm4che-probe.log](artifacts/m0/test-results/t10-s04-dcm4che-probe.log) 与 [t10-s04-contract-gate.log](artifacts/m0/test-results/t10-s04-contract-gate.log)。

## 1. 框架与语言版本冻结

| 组件 | 冻结版本/约束 | 冻结依据与证据 |
|---|---|---|
| .NET SDK | `10.0.405`（`global.json` `rollForward=disable`、`allowPrerelease=false`） | `global.json`；本机另装 `8.0.428` 不受项目引用 |
| .NET Runtime | `Microsoft.NETCore.App 10.0.16`、`Microsoft.AspNetCore.App 10.0.16` | `t10-s04-environment-probe.log`；所有工程 `TargetFramework=net10.0` |
| 目标框架与构建属性 | `net10.0`；`LangVersion=14.0`、`Nullable=enable`、`ImplicitUsings=enable`、`TreatWarningsAsErrors=true`、`Deterministic=true`、`DebugType=portable`、`RestorePackagesWithLockFile=true`、CI 下 `RestoreLockedMode=true`/`ContinuousIntegrationBuild=true`、`NuGetAudit=true`（`NuGetAuditMode=all`） | `Directory.Build.props`（`M0-T01-S02` 已锁定） |
| EF Core | `Microsoft.EntityFrameworkCore` / `.Design` / `.Relational` = `10.0.16` | `Directory.Packages.props` |
| PostgreSQL 访问 | `Npgsql` = `10.0.4`、`Npgsql.EntityFrameworkCore.PostgreSQL` = `10.0.4` | `Directory.Packages.props` |
| DICOM（DIMSE/DICOMweb 基础库） | `fo-dicom` = `5.2.6`；`fo-dicom.Codecs` = `6.1.3` | `Directory.Packages.props`；`SP0-A` 反射与线级 PoC 实测结论见 [m0-sp0-spike-report.md](m0-sp0-spike-report.md) §5–§6 |
| 对象存储 SDK | `AWSSDK.S3` = `4.1.100.2` | `Directory.Packages.props`；`SP0-B` 实测见 `m0-sp0-spike-report.md` §7 |
| 可观测性 | `OpenTelemetry` / `.Extensions.Hosting` / `.Instrumentation.AspNetCore` = `1.22.0` | `Directory.Packages.props` |
| 测试框架 | `Microsoft.NET.Test.Sdk` = `18.13.0`、`xunit` = `2.9.3`、`xunit.runner.visualstudio` = `3.1.5`、`Testcontainers.PostgreSql` = `4.17.0` | `Directory.Packages.props` |
| 包管理策略 | Central Package Management（`ManagePackageVersionsCentrally=true`）；禁止浮动版本（`*`/范围）；仓库全部 `70` 个 `packages.lock.json` 锁定还原（`dotnet restore --locked-mode`） | `M0-T01-S02`/`S03` 证据；本基线 §7 聚合哈希 |
| 前端依赖（OHIF） | `@ohif/app@3.14.0`（官方预构建发行包，tarball SHA-256 `4e68a6d1008198b144131c1816d9747a278e2504f767bd46c98cc72aa6dce396`，dist 292 个文件树摘要 `069dcefb4f6f1ce74db597aa26d296d41f37a9c93aecbcf3bd7c60a1dbaf57c3`，两次复算一致）；构建/运行 `Node v24.24.0`、`npm 11.21.3` | `SP0-C` 证据 [t09-s02-sp0c-datasource-request-matrix.md](artifacts/m0/t09-s02-sp0c-datasource-request-matrix.md)；`m0-sp0-spike-report.md` §8 |
| DICOM 标准 | DICOM PS3.18 `2026e`（QIDO-RS / WADO-RS / Capabilities 语义参照） | PRD §11、`03`；`SP0-C` 声明矩阵对照 |

> 说明：本机同时存在 `Node v26.15.0`（助手进程自带）与 `v24.24.0`（`fnm` 默认）；`SP0-C` 实测与本节基线均以 `v24.24.0` 为准，未对 `v26` 作兼容性声明。

## 2. 容器镜像 digest 锁定

`M0` 起所有 `M0`–`M9` 测试/部署引用的容器镜像必须以 `name:tag@sha256:<64hex>` 固定引用；禁止 `:latest` 等浮动标签；新增镜像须先在证据日志登记 digest 后方可在测试/清单中使用。本地构建镜像无远端 registry digest 时，记录 Docker content ID 与固定基础镜像 digest，并在证据文档说明。

| 镜像引用 | 登记 digest（`sha256:` 值） | 用途与证据 |
|---|---|---|
| `postgres:16` | `8c56a5f8982cf54400049fdfa1887ac6c3894f9a3c2e1c96646a69a7b9751084` | Compose 与 Testcontainers 统一 PG 16（`M0-T10-S01`、`M0-T03` 测试；`M0-T01-S01` 盘点） |
| `minio/minio:RELEASE.2025-07-23T15-54-02Z` | `cbefcb479b0653c82bcafd1ff742b0ac45e0f48bf5daa683f999c1cc23ffaedb` | `SP0-B` 与 Compose BYOS（本机别名 `cvna-sp0b-minio` 为同一镜像 ID `cbefcb479b06…`） |
| `mcr.m.daocloud.io/dotnet/aspnet:10.0` | `48d998547a4ababd526e52f9d11420393ca8671648025978813ec7f46feae8b4` | Hosts 运行时基础镜像（`deploy/compose/Dockerfile.hosts` 唯一 `FROM`；Hosts 发布物由宿主 .NET SDK `10.0.405` 构建，不经由 SDK 容器） |
| `cloudvna-hosts:local` | `43241b3a740a971068d811aad4d17e9e8a5aec2e9d6d45de90d417457c9c912e`（本地构建镜像 ID；无远端 registry digest） | `M0-T10-S01` 本机构建产物，来源为上述固定 aspnet 基础镜像与锁定源码；不使用 `:latest` |
| `dcm4che/dcm4che-tools:5.33.0` | `299502b872f26da686b1ca210621d3124a9da99c3cc930adf376d79d11c8dea1` | `SP0-A` 互操作用 dcm4che 官方容器；`M0-T10-S04` 补测并关闭 `SP0A-L01`，见 [dcm4che-container-record.md](artifacts/m0/sp0/dcm4che-container-record.md) |

## 3. DCMTK 与 DICOM 互操作基线

| 项目 | 冻结值 | 说明 |
|---|---|---|
| DCMTK 版本 | `3.6.6-5ubuntu0.1~esm3`（Ubuntu 包 `dcmtk`） | 本机二进制：`storescu`/`storescp`/`findscu`/`getscu`/`movescu`/`echoscu`/`dcmqrscp`（`/usr/bin`）；真实版本采集见环境日志 |
| `stgcmtscu`/`stgcmtscp` | **不可用作 M4 门禁实测工具** | E0 环境限制 `E0-R06`：Ubuntu DCMTK 3.6.6 包不提供 `stgcmtscu`/`stgcmtscp`，M4 必须用 dcm4che 容器或真实 SCP 实测；禁止伪造 DCMTK `stgcmts` 证据 |
| TLS/传输基线 | `SP0-D` 实测矩阵结论：TLS 1.2/1.3 与 Q/R 认证、Calling AE、User Identity 的支持边界以 [m0-sp0-spike-report.md](m0-sp0-spike-report.md) §9 与 `SP0-D` 证据为准；桌面客户端互操作标记 `unverified`，列入 `M7` 前置 | 不因 `X0` 基线而扩展 `SP0-D` 未验证项 |
| dcm4che 互操作工具 | `dcm4che/dcm4che-tools:5.33.0@sha256:2995…`（容器内 127 个工具入口，`storescu`/`storescp`/`findscu`/`getscu`/`movescu`/`dcm2json`/`dcmdump` 可用；无 `echoscu`） | S04 容器实测见 [dcm4che-container-record.md](artifacts/m0/sp0/dcm4che-container-record.md) |

## 4. NFR 基准硬件与验收目标冻结

### 4.1 本地联调与后续 NFR 性能测试基准硬件

| 项 | 冻结基线 |
|---|---|
| 基准硬件规格（后续性能/长稳测试参考下限） | x86_64，≥16 逻辑 CPU（支持 AVX2），≥32 GiB RAM，NVMe SSD，Linux 6.x |
| `ENV-DEV` 实测（本基线采集机） | `Intel(R) Core(TM) Ultra 7 255H`，16 逻辑 CPU；`30.84 GiB` RAM；`UMIS RPJYJ1T24RLS1QWY 953.9G` NVMe（`/home` 938G 可用 705G）；`Ubuntu 22.04.5 LTS`（kernel `6.8.0-163-generic`）；Docker `29.10.2` |
| 使用规则 | 后续 NFR/压测/长稳若使用不同规格（如高配压力机或更大 CI runner），必须在对应报告与 Evidence Manifest `environmentFingerprint.hardwareProfile` 中记录实际 CPU 型号/核数/RAM/磁盘，并按 `05` 登记规格差异；**禁止用高配机器的结果替代本基线规格下的验收结论**，也禁止用 ENV-DEV 结果外推生产容量 |

### 4.2 `NFR-04` 检索性能索引规模

- 冻结目标规模：**`2,000,000` Study / `10,000,000` Instance**（对应 PRD `NFR-04` 的默认表述）。
- 试点调整规则：若试点预估最大规模 × 2 大于上述规模，则须在 `M5` 小规模验证前按 `05` 的 `CR-Baseline` 重新冻结目标规模并记录版本递增；`M5` 做小规模验证（Roadmap 要求 ≥ 20 万 Study / 100 万 Instance 预演子集），`M9` 做全量规模验证。
- 验收指标：常用检索查询 `p95 ≤ 500ms`（不含大像素下载），查询模板见 PRD `NFR-04`（`limit=50` 等 5 个标准模板）；索引数据集由 `test-data-gen` 合成生成，生成器版本与 seed 见 §8。

### 4.3 备份/PITR 设计目标（`M9` 演练实测验证，非无条件承诺）

| 指标 | 冻结目标 | 验证节点 |
|---|---|---|
| PostgreSQL 元数据/索引中心库 RPO | ≤ 5 分钟（WAL 连续归档正常条件） | `M9` `TC-OPS-*` PITR 恢复演练实测 |
| PostgreSQL RTO | ≤ 60 分钟（含元数据校验与抽样对象哈希核对） | `M9` 同上 |
| BYOS 持久性 | 由客户所选云桶的持久性/跨区域复制策略决定；平台在 DCS/运维手册中说明 | `M4`/`M9` 文档与演练 |

## 5. CI 平台选择与门禁工具链

按 `03 §4.1 ③ A`，`M0` 选定并冻结源码托管与 CI 平台为 **GitHub Actions**（`ubuntu-24.04` 托管 runner），`main` 受保护分支与 9 个必需检查已生效：

| 工作流 | 9 个必需检查 job | 关键工具版本（固定） |
|---|---|---|
| `.github/workflows/ci.yml` | `build`、`format`、`unit-tests`、`architecture-tests` | `.NET SDK 10.0.405`、`dotnet format` |
| `.github/workflows/security.yml` | `secret-scan`、`sast`、`dependency-vulnerability` | `Gitleaks v8.30.1`（release 校验和 `551f6fc8…`）、`Semgrep 1.190.0`、NuGet 漏洞审计（.NET SDK 内置） |
| `.github/workflows/sbom-contracts.yml` | `sbom`、`contract-validation` | `dotnet-CycloneDX 6.1.0`、`Microsoft.SBOM.DotNetTool 4.1.13`、`python 3.12`、`openapi-spec-validator 0.9.0`、`jsonschema 4.26.0`、Draft 2020-12 |

- 分支保护与 9 检查证据：[t06-s04-branch-protection-evidence.md](artifacts/m0/t06-s04-branch-protection-evidence.md)；安全门禁与阻断负向控制：[t06-s02-security-scan-gates.md](artifacts/m0/t06-s02-security-scan-gates.md)；SBOM/契约门禁：[t06-s03-sbom-contract-gates.md](artifacts/m0/t06-s03-sbom-contract-gates.md)。
- 注：`M0` 阶段尚无 `contracts/` 正式业务契约；`M0-T10-S04` 已按 `03` 建立公共骨架（`contracts/openapi/v1/openapi.yaml`、`contracts/json-schema/v1/*.schema.json` 与 `contracts/openapi/v1/SHA256SUMS`），并通过 `check-contracts.py` 与 `sha256sum -c`（见 [t10-s04-contract-gate.log](artifacts/m0/test-results/t10-s04-contract-gate.log)）。

## 6. 契约骨架基线（M0 内部快照，不是正式 tag）

- 目录：`contracts/openapi/v1/`（OpenAPI `3.1.0` 公共错误/分页/UID 约束骨架 + `README.md` + `SHA256SUMS`）与 `contracts/json-schema/v1/`（Draft 2020-12：`error-problem.schema.json`、`pagination-envelope.schema.json`、`dicom-uid.schema.json` + `README.md`）。
- 语义：RFC 9457 `application/problem+json` 公共错误模型（`type`/`title`/`status`/`detail`/`code`/`correlationId`/`retryable`/`subCode`）；分页包装 `items + page{limit≤500,offset≥0,total}`；DICOM UID 正则与 64 字符上限；`additionalProperties: false`。
- 快照哈希：`contracts/openapi/v1/SHA256SUMS` 文件 SHA-256 = `7a255c8df3706285b9efeb68e474f53d1bc9afc8c3c065a876ca0b4b66c37a66`；覆盖 `README.md`、`openapi.yaml` 与 `../../json-schema/v1/*`（`sha256sum -c` 6/6 OK，`check-contracts.py` exit 0）。
- 约束：`contractTag` 保持 `null`，不得将内部快照误用为对外契约包发布；正式契约 tag（`contracts/v<major>.<minor>.<patch>`）与 DCS 发布按 `M3`/`M4` 执行。

## 7. 依赖锁与可复现性基线

- `global.json` 与 `Directory.Packages.props` 固定全部直接/传递 NuGet 版本（`packages.lock.json` 共 `70` 个，含测试与 `spikes/` 隔离工程）。
- 依赖锁聚合哈希算法（可复现）：收集仓库内全部 `packages.lock.json`（排除 `.git`/`bin`/`obj`），按 POSIX 路径字典序排列，每行 `<该文件 sha256><两个空格><相对路径>`，以 LF 连接并补末尾换行后整体取 SHA-256：
  - `LOCK_FILE_COUNT=70`
  - `lockFileSha256 = 81eb460e2d4f510be623d7fa87c59c1bac7719344d51d363a783aebc97914cf7`
  - 复现脚本/输出见 [t10-s04-environment-probe.log](artifacts/m0/test-results/t10-s04-environment-probe.log)（`/tmp/cvna_s04_env_probe.py` 逻辑：按上述规则直接计算）。
- 干净环境锁还原与构建证据：`M0-T01-S03` [t01-s03-cleanroom-restore-build.md](artifacts/m0/t01-s03-cleanroom-restore-build.md)；`M0` 全量测试/架构回归见 [t10-s04-static-checks.log](artifacts/m0/test-results/t10-s04-static-checks.log) 与 [t10-s04-architecture-tests.log](artifacts/m0/test-results/t10-s04-architecture-tests.log)。

## 8. 测试数据生成器与环境指纹定义（供 Evidence Manifest 复核）

- 合成 DICOM 生成器基线：`test-data-gen@1.0.0+seed=20261231`（无压测档位开关，`S1`/`S2`/`S3` 负载档位按 `T10S02-L02` 延后至 NFR 压测阶段实现；当前样本输出见 `artifacts/m0/test-results/t10-s02-samples/`，可凭该串重生成相同 CT/MR 样本哈希）。
- `SP0` 各子 Spike 未使用 `TestDataGenerator`，其夹具版本串与复现方式在对应子 Spike 证据与各批次 Evidence Manifest `testDataVersion` 中逐批记录；`X0` 批次使用上述生成器基线串。
- Evidence Manifest `environmentFingerprint` 统一采集口径（`ENV-DEV`）：
  - `envName`: `ENV-DEV`
  - `hardwareProfile`: `Intel(R) Core(TM) Ultra 7 255H x16 vCPU / 30.84 GiB RAM / UMIS RPJYJ1T24RLS1QWY 953.9G NVMe / Ubuntu 22.04.5 LTS (kernel 6.8.0-163-generic x86_64)`
  - `pgVersion`: `PostgreSQL 16.16 (Debian 16.16-1.pgdg13+1)`（`postgres:16@sha256:8c56…`）
  - `pgSettingsHash`: `45ee92f490c196f9c517f751b0355115945df0c4cf53d54d67866502b48c8d31` = SHA-256（对 `pg_settings` 14 个基线参数按名排序的 `name=value` 行文本；采集 SQL 与输出见环境日志）
  - `byosType`: `minio`；`byosRegion`: `local-compose-127.0.0.1`
  - `networkRttMs`: `0.040`（`ENV-DEV` 本地 loopback 到 BYOS 端点，`ping -c 3 127.0.0.1` 平均 RTT；非跨院生产链路 RTT，生产实测将在 `M6`/`M9` 记录）
  - `osImageDigest`: `sha256:5c6284d7fd8424cdb890f440f54469af1f9e7359d3d3e21cca7b06f0b1c33249`（`ENV-DEV` 为主机非容器运行；规范化定义：`PRETTY_NAME=<v>\nVERSION_ID=<v>\nUNAME=<uname -srm>\n` 的 SHA-256；CI 容器的 `osImageDigest` 以 runner 镜像实际 digest 记录）

## 9. 基线冻结与变更控制

1. 本文件是 `X0` 核对表第 1 项的基线输入；冻结后任何版本/镜像/NFR 基准/CI 平台变更必须走 `CR-Baseline`，递增本文件版本并保留旧版证据快照。
2. 未实测项（`KMS 真实密钥`、`AWS 真实桶`、`桌面 DICOM 客户端`、`stgcmts`、`OHIF 14 项未触发资源` 等）在本基线中保持 `unverified`/未声明，不得因 `X0` 核对而视作已满足；它们分别由 `M4`/`M6`/`M7` 的真实互操作与门禁证据闭环。
3. 证据与哈希：本文件的 SHA-256 及配套 Evidence Manifest、`SHA256SUMS` 见 `artifacts/m0/SHA256SUMS` 与 [t10-s04-conformance-x0-evidence.md](artifacts/m0/t10-s04-conformance-x0-evidence.md)。

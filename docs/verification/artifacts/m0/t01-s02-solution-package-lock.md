# CloudVNA M0 Solution 与包版本锁定证据（CVNA-M0-T01-S02）

- **文档版本：** `V1.0.0`
- **架构基线：** `CVNA-ARCH-1.2.1`
- **归属子任务：** `CVNA-M0-T01-S02`（父任务 `CVNA-M0-T01`「Solution 与包版本锁定」）
- **直接前置：** `CVNA-M0-T01-S01`（已 `Done`，工具链盘点见 [toolchain-inventory.md](toolchain-inventory.md)）
- **记录日期（UTC）：** `2026-12-29`
- **取证时仓库 HEAD：** `b427bfa`（本证据与配置同批提交）
- **执行与签署：** `Hansen`（个人开发者模式：个人开发者自评，无独立复核人；见 [04 §4.2](../../../dev/04_工作台账与任务分解.md#L155-L190)）
- **结论：** `Pass`——`global.json`、`Directory.Build.props`、`Directory.Packages.props`、`NuGet.Config`、`CloudVNA.sln` 与 `.gitignore` 已落盘；全部包版本为精确版本（无浮动区间）；`dotnet restore --locked-mode` 退出码 0；临时探针验证 CPM + 锁文件 + `--locked-mode` + Release 构建均通过。

> **范围边界**：本子任务只做工程级 Solution 与包版本治理配置，**不创建**任何 Host/模块业务项目或业务源码（属 `CVNA-M0-T02`）；`CloudVNA.sln` 当前为空 Solution，项目在 `M0-T02` 创建后加入；包锁文件 `packages.lock.json` 将随各项目创建由 `RestorePackagesWithLockFile=true` 自动生成并纳入版本控制（策略已在本子任务生效）。

---

## 1. 产物清单与 SHA-256

| 文件 | 作用 | SHA-256（取证时） |
|---|---|---|
| [global.json](../../../../global.json) | 锁定 `.NET SDK 10.0.405`：`rollForward=disable`、`allowPrerelease=false` | `75ac2a5aef483d8bea93d9e39c4aa7645a609626987b8197a6864f676e8431c8` |
| [Directory.Build.props](../../../../Directory.Build.props) | 全局构建属性：`net10.0`、`LangVersion 14.0`、`Nullable=enable`、`ImplicitUsings=enable`、`TreatWarningsAsErrors=true`、确定性构建、`RestorePackagesWithLockFile=true`、CI 下 `RestoreLockedMode=true`、`NuGetAudit=true (all)` | `63d93f01353ef1cb508a6f81f53046b70004c3482b3f1887b319755eab233cd7` |
| [Directory.Packages.props](../../../../Directory.Packages.props) | Central Package Management 唯一包版本源，14 个精确版本（无 `*`/区间/浮动） | `4ed0df04539993fa1b361e54648b654b527f2743f4e2e65b28f9c2176b0c3f5d` |
| [NuGet.Config](../../../../NuGet.Config) | `<clear />` 官方源、仅保留 `https://api.nuget.org/v3/index.json`、`packageSourceMapping` 全部映射到该源、清空 `fallbackPackageFolders` | `debabaf17bc21ff17261cdbd9e56603d3d3afd3fb5d94b6d00d873ef012c98f8` |
| [CloudVNA.sln](../../../../CloudVNA.sln) | 经典 `.sln` 根 Solution，当前无项目（项目由 `CVNA-M0-T02` 创建后加入） | `0c38ee3e472660758f618b4f98afc5869647123d3e957c98b0de97bf26b74718` |
| [.gitignore](../../../../.gitignore) | 忽略 `bin/`、`obj/`、`TestResults/`、覆盖率、IDE/OS 杂项与包产物 | `2e76cd1f5175c16efb175b9381593cd382a9b7dc5eff5543b524ee507288d7bd` |

## 2. 包版本锁定清单（全部精确版本）

| 分组 | 包 ID | 版本 | 说明 |
|---|---|---|---|
| 数据与持久化 | `Microsoft.EntityFrameworkCore` | `10.0.16` | 与 .NET 10 / EF Core 10 基线一致 |
| 数据与持久化 | `Microsoft.EntityFrameworkCore.Design` | `10.0.16` | 仅设计时/迁移工具使用 |
| 数据与持久化 | `Npgsql` | `10.0.4` | 与 EF Provider 对齐 |
| 数据与持久化 | `Npgsql.EntityFrameworkCore.PostgreSQL` | `10.0.4` | PostgreSQL 16 数据访问 |
| DICOM | `fo-dicom` | `5.2.6` | SP0-A 候选基线（与 Gateway 对齐）；最终以 `SP0-A` 结论为准，变更须走 `CR` 流程 |
| DICOM | `fo-dicom.Codecs` | `6.1.3` | DICOM 文件编解码（RLE/JPEG/JPEG-LS/JPEG2000 等）；依赖 `fo-dicom 5.2.6` |
| 对象存储 | `AWSSDK.S3` | `4.1.100.2` | S3 兼容 BYOS Provider |
| 可观测性 | `OpenTelemetry` | `1.22.0` | OpenTelemetry API/核心 |
| 可观测性 | `OpenTelemetry.Extensions.Hosting` | `1.22.0` | Host 集成 |
| 可观测性 | `OpenTelemetry.Instrumentation.AspNetCore` | `1.22.0` | ASP.NET Core 自动埋点 |
| 测试 | `Microsoft.NET.Test.Sdk` | `18.13.0` | 测试宿主 |
| 测试 | `xunit` | `2.9.3` | 单元/集成测试框架 |
| 测试 | `xunit.runner.visualstudio` | `3.1.5` | 测试适配器 |
| 测试 | `Testcontainers.PostgreSql` | `4.17.0` | 集成测试 PG16 容器化（镜像按 S01 记录 digest 固定） |

**规则**：新增第三方包必须先在该文件声明精确版本（禁止在 `.csproj` 中写 `Version=`）；依赖升级单独变更并记录到 `04`/`05` 对应任务证据；`fo-dicom` 最终版本以 `SP0-A` 结论锁定。

## 3. 验证记录（命令与真实输出摘要）

| 检查 | 命令 | 结果 |
|---|---|---|
| `global.json` 生效 | `dotnet --version`（仓库根目录） | `10.0.405` |
| Solution 锁定还原 | `dotnet restore CloudVNA.sln --locked-mode` | 退出码 `0`；因当前空 Solution 无项目，输出 `warning : Unable to find a project to restore!`（已知且如实记录：项目在 `M0-T02` 创建后该告警消失） |
| 精确版本检查 | 正则核对 `Directory.Packages.props` 全部 `PackageVersion` | 14 个条目，非法版本 `0`（无 `*`、无区间） |
| 源清空与映射 | 人工核对 `NuGet.Config` | `packageSources` 仅 `nuget.org`；`packageSourceMapping` 全部映射到 `nuget.org`；`fallbackPackageFolders` 清空 |
| CPM + 锁文件 + 锁定还原 + Release 构建（临时探针，未入库已删除） | 在仓库内建临时 `_probe/Probe.csproj`（引用上述几乎全部包版本，CPM 无 `Version`），执行 `dotnet restore`、`dotnet restore --locked-mode`、`dotnet build -c Release --no-restore` | `Restored ... (in 228 ms)`；`All projects are up-to-date for restore.`；`Build succeeded. 0 Warning(s) 0 Error(s)`；验证后删除 `_probe/`，未写入 git |

> 说明：临时探针证明仓库级 `Directory.Build.props` / `Directory.Packages.props` 与锁文件机制在 `net10.0` 下实际可用；正式项目级 `packages.lock.json` 随 `CVNA-M0-T02` 项目创建生成并提交入库。

## 4. 验收判据对照

| 判据（[08 §4](../../../dev/08_里程碑子任务分解与依赖关系.md#L115)） | 结果 | 证据 |
|---|---|---|
| `dotnet restore --locked-mode` 成功 | ✅ 退出码 0；临时探针同样通过 | §3 第 2、5 行 |
| 包版本无浮动区间 | ✅ 14 个 `PackageVersion` 全部精确 SemVer，无 `*`/区间 | §2、§3 第 3 行 |

## 5. 移交与已知限制

1. `CloudVNA.sln` 为空 Solution：`M0-T02` 创建 5 Host、14 模块×4 层与测试项目时加入；届时 `dotnet restore --locked-mode` 将首次产生并校验各项目 `packages.lock.json`（`CVNA-M0-T01-S03` 可先对当前 Solution 做干净环境基线验证，项目级锁文件校验随 `T02` 项目出现自动生效）。
2. CI 流水线尚未建立（`E0-R01`）：`RestoreLockedMode` 在 `CI=true` 或 `ContinuousIntegrationBuild=true` 时自动启用；`M0-T06` 建立流水线时必须调用 `dotnet restore --locked-mode`。
3. `fo-dicom 5.2.6` 为 `SP0-A` 候选基线；`fo-dicom.Codecs 6.1.3`（依赖 `fo-dicom 5.2.6`）用于 DICOM 文件编解码，客户端/服务端按需加载其原生编解码器；如 `SP0-A` 结论要求变更版本，按 [05 §6](../../../dev/05_进度跟踪与变更控制.md) `CR` 流程更新本文件与 `Directory.Packages.props`、`04` 证据。

## 6. 复现命令

```bash
cd /home/dhz/proj/ImagingCloudVNC
dotnet --version
dotnet restore CloudVNA.sln --locked-mode
python3 - <<'PY'
import re
s=open('Directory.Packages.props',encoding='utf-8').read()
vers=re.findall(r'PackageVersion Include="([^"]+)" Version="([^"]+)"',s)
bad=[(p,v) for p,v in vers if not re.fullmatch(r'\d+\.\d+\.\d+(?:\.\d+)?',v)]
print('pinned_count=',len(vers),'bad=',bad)
PY
```

**签署（个人开发者模式）**：`Hansen` ｜ 结论：`Pass` ｜ UTC 日期：`2026-12-29` ｜ 自评声明：个人开发者自评，无独立复核人；不含虚构复核人或代签。

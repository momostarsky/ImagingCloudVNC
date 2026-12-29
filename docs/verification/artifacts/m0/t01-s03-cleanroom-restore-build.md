# CloudVNA M0 干净环境锁定还原与构建基线证据（CVNA-M0-T01-S03）

- **文档版本：** `V1.0.0`
- **架构基线：** `CVNA-ARCH-1.2.1`
- **归属子任务：** `CVNA-M0-T01-S03`（父任务 `CVNA-M0-T01`「Solution 与包版本锁定」）
- **直接前置：** `CVNA-M0-T01-S02`（已 `Done`，配置证据见 [t01-s02-solution-package-lock.md](t01-s02-solution-package-lock.md)）
- **记录日期（UTC）：** `2026-12-29`
- **取证时仓库基态：** 工作树快照（HEAD `b427bfa` + 本批尚未提交的 M0-T01 配置与证据；提交后将与本证据一致）
- **执行与签署：** `Hansen`（个人开发者模式：个人开发者自评，无独立复核人；见 [04 §4.2](../../../dev/04_工作台账与任务分解.md#L155-L190)）
- **结论：** `Pass`——在无 `bin/`/`obj/`、无 `.git`、全新空 NuGet 包缓存（`NUGET_PACKAGES=/tmp/cvna-s03-nuget`）的干净目录中，`dotnet restore CloudVNA.sln --locked-mode` 连续两次退出码 `0`、`dotnet build CloudVNA.sln -c Release` 退出码 `0`；配置文件执行前后 SHA-256 完全一致；全部 14 个锁定包在干净缓存下完成 CPM 还原、生成锁文件、`--locked-mode` 复验与 Release 构建，两次从零构建的 `Probe.dll` SHA-256 完全一致；无产物漂移。

> **范围与诚实说明**：`CVNA-M0-T01` 阶段尚未创建任何 Host/模块项目（项目属 `CVNA-M0-T02`），因此 `CloudVNA.sln` 当前为空 Solution，`dotnet restore/build` 输出 `warning : Unable to find a project to restore!` 属预期且如实记录。为实际验证“锁定还原与构建/产物无漂移”，本证据在干净目录中额外使用一个**未入库、验证后删除**的临时探针项目引用全部 14 个锁定包；正式项目的 `packages.lock.json` 随 `CVNA-M0-T02` 创建自动生成并入库。本子任务不创建任何业务源码。

---

## 1. 干净环境构造方法

由于本批改动尚未提交，无法直接 `git clone` 包含它们的提交；故以**工作树快照**构造干净环境，并在执行后清理临时目录：

1. 复制工作树到 `/tmp/cvna-s03-clean`，**排除** `.git`、`.screenshots`、`bin`、`obj`；
2. 设置 `NUGET_PACKAGES=/tmp/cvna-s03-nuget` 为**全新的空目录**（不复用本机包缓存，验证可从 `NuGet.Config` 指定的 `nuget.org` 完整还原全部锁定包）；
3. 在 `/tmp/cvna-s03-clean` 目录中执行以下 4–10 节命令；所有命令均在 `DOTNET_CLI_TELEMETRY_OPTOUT=1`、`DOTNET_NOLOGO=1` 下运行；
4. 验证完成后删除 `/tmp/cvna-s03-clean` 与 `/tmp/cvna-s03-nuget`（临时探针项目未进入仓库）。

## 2. 配置文件 SHA-256（执行前后一致，无漂移）

| 文件 | 执行前 SHA-256 | 执行后 SHA-256 | 一致性 |
|---|---|---|---|
| `global.json` | `75ac2a5aef483d8bea93d9e39c4aa7645a609626987b8197a6864f676e8431c8` | `75ac2a5aef483d8bea93d9e39c4aa7645a609626987b8197a6864f676e8431c8` | ✅ 一致 |
| `NuGet.Config` | `debabaf17bc21ff17261cdbd9e56603d3d3afd3fb5d94b6d00d873ef012c98f8` | `debabaf17bc21ff17261cdbd9e56603d3d3afd3fb5d94b6d00d873ef012c98f8` | ✅ 一致 |
| `Directory.Build.props` | `63d93f01353ef1cb508a6f81f53046b70004c3482b3f1887b319755eab233cd7` | `63d93f01353ef1cb508a6f81f53046b70004c3482b3f1887b319755eab233cd7` | ✅ 一致 |
| `Directory.Packages.props` | `4ed0df04539993fa1b361e54648b654b527f2743f4e2e65b28f9c2176b0c3f5d` | `4ed0df04539993fa1b361e54648b654b527f2743f4e2e65b28f9c2176b0c3f5d` | ✅ 一致（含 `fo-dicom.Codecs 6.1.3`，14 个锁定包） |
| `CloudVNA.sln` | `0c38ee3e472660758f618b4f98afc5869647123d3e957c98b0de97bf26b74718` | `0c38ee3e472660758f618b4f98afc5869647123d3e957c98b0de97bf26b74718` | ✅ 一致 |
| `.gitignore` | `2e76cd1f5175c16efb175b9381593cd382a9b7dc5eff5543b524ee507288d7bd` | `2e76cd1f5175c16efb175b9381593cd382a9b7dc5eff5543b524ee507288d7bd` | ✅ 一致 |

## 3. 干净环境命令与真实输出摘要

| 序号 | 命令 | 关键输出 | 退出码 |
|---|---|---|---|
| 1 | `find . \( -name bin -o -name obj \)` | 无输出（干净目录无历史构建产物） | `0` |
| 2 | `dotnet --version` | `10.0.405`（`global.json` 生效） | `0` |
| 3 | `dotnet restore CloudVNA.sln --locked-mode`（第 1 次） | `warning : Unable to find a project to restore!`（空 Solution，预期） | `0` |
| 4 | `dotnet restore CloudVNA.sln --locked-mode`（第 2 次） | 同上，输出一致 | `0` |
| 5 | `dotnet build CloudVNA.sln -c Release` | `Build succeeded.`、`1 Warning(s)`（空 Solution 提示）、`0 Error(s)` | `0` |

## 4. 锁定包还原 / 锁文件 / 构建可复现性（干净缓存 + 临时探针）

探针 `_probe/Probe.csproj`（未入库、已删除）通过 CPM 无 `Version=` 引用全部 14 个 `Directory.Packages.props` 锁定包：`fo-dicom`、`fo-dicom.Codecs`、`Microsoft.EntityFrameworkCore`、`Microsoft.EntityFrameworkCore.Design`、`Npgsql`、`Npgsql.EntityFrameworkCore.PostgreSQL`、`AWSSDK.S3`、`OpenTelemetry`、`OpenTelemetry.Extensions.Hosting`、`OpenTelemetry.Instrumentation.AspNetCore`、`Microsoft.NET.Test.Sdk`、`xunit`、`xunit.runner.visualstudio`、`Testcontainers.PostgreSql`。

| 序号 | 操作 | 真实输出 / 结果 |
|---|---|---|
| 1 | 空缓存 `dotnet restore _probe/Probe.csproj` | `Restored /tmp/cvna-s03-clean/_probe/Probe.csproj (in 2.31 sec).`，退出码 `0` |
| 2 | 检查生成的 `_probe/packages.lock.json` | 大小 `30200` 字节；SHA-256 = `fb59984f503901983aabd4aee054e36942cfd17866696a3e59c524984bfc2563` |
| 3 | `dotnet restore _probe/Probe.csproj --locked-mode` | `All projects are up-to-date for restore.`，退出码 `0` |
| 4 | `dotnet build _probe/Probe.csproj -c Release --no-restore`（第 1 次） | `Build succeeded. 0 Warning(s) 0 Error(s)`，退出码 `0`；`Probe.dll` SHA-256 = `6c4eb7ef9fd40449a889e0ff9e001d678566f67e73f48eb79a405dad073a8035` |
| 5 | 删除 `_probe/bin`、`_probe/obj` 后重新 `dotnet restore --locked-mode` + `dotnet build -c Release --no-restore`（第 2 次） | `Restored ... (in 246 ms)`；`Build succeeded. 0 Warning(s) 0 Error(s)`；`Probe.dll` SHA-256 = `6c4eb7ef9fd40449a889e0ff9e001d678566f67e73f48eb79a405dad073a8035`（与第 1 次一致） |
| 6 | 再次校验 `_probe/packages.lock.json` | SHA-256 仍为 `fb59984f503901983aabd4aee054e36942cfd17866696a3e59c524984bfc2563`（锁文件无漂移） |
| 7 | 再次校验仓库根 6 个配置文件 SHA-256 | 与执行前完全一致（见 §2） |

**结论**：空缓存下全部 14 个锁定包可从 `nuget.org` 正常还原；`--locked-mode` 通过；两次从零构建产物哈希一致（`Deterministic=true` 生效）；执行过程未改写任何仓库文件。

## 5. 验收判据对照

| 判据（[08 §4](../../../dev/08_里程碑子任务分解与依赖关系.md#L116)） | 结果 | 证据 |
|---|---|---|
| 干净环境可重复还原且产物无漂移 | ✅ 连续两次 `dotnet restore --locked-mode` / `build` 成功；两次构建 DLL SHA-256 与锁文件 SHA-256 一致；配置 SHA-256 前后一致 | §2、§3、§4 |
| 证据归档并填链接 | ✅ 本文件归档于 `docs/verification/artifacts/m0/`，并在 [09 §4.1](../../../dev/09_子任务进度表.md) 回填真实链接 | 本文件、`09` |

## 6. 已知限制与后续自动校验

1. `M0-T01` 无正式项目，`CloudVNA.sln` 为空 Solution，项目级 `packages.lock.json` 将在 `CVNA-M0-T02` 创建项目时生成并入库；届时 `dotnet restore --locked-mode` 的首个 Warning 将消失，`X0` 重新生成 `D-CODE` 证据时须再次执行完整锁定还原与构建。
2. CI 流水线尚未建立（`E0-R01`）：`CVNA-M0-T06` 必须执行 `dotnet restore --locked-mode`、`dotnet build -c Release`（0 warning/0 error，含全部项目后）与锁文件漂移检查。
3. `fo-dicom 5.2.6` / `fo-dicom.Codecs 6.1.3` 为 `SP0-A` 候选基线；如 `SP0-A` 结论要求变更版本，按 [05 §6](../../../dev/05_进度跟踪与变更控制.md) `CR` 流程更新 `Directory.Packages.props`、本文件、S02 证据与 `04`。

## 7. 复现命令

```bash
cd /home/dhz/proj/ImagingCloudVNC
rm -rf /tmp/cvna-s03-clean /tmp/cvna-s03-nuget
mkdir -p /tmp/cvna-s03-clean
tar --exclude=.git --exclude=.screenshots --exclude=bin --exclude=obj -cf - . | tar -xf - -C /tmp/cvna-s03-clean
export NUGET_PACKAGES=/tmp/cvna-s03-nuget DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
cd /tmp/cvna-s03-clean
dotnet --version
dotnet restore CloudVNA.sln --locked-mode
dotnet restore CloudVNA.sln --locked-mode
dotnet build CloudVNA.sln -c Release
sha256sum global.json NuGet.Config Directory.Build.props Directory.Packages.props CloudVNA.sln .gitignore
```

**签署（个人开发者模式）**：`Hansen` ｜ 结论：`Pass` ｜ UTC 日期：`2026-12-29` ｜ 自评声明：个人开发者自评，无独立复核人；不含虚构复核人或代签。

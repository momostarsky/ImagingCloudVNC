# CloudVNA M0 5 Host 骨架与公共构建配置证据（CVNA-M0-T02-S01）

- **文档版本：** `V1.0.0`
- **架构基线：** `CVNA-ARCH-1.2.1`
- **归属子任务：** `CVNA-M0-T02-S01`（父任务 `CVNA-M0-T02`「5 Host 与 14 模块骨架和依赖规则」）
- **直接前置：** `CVNA-M0-T01-S03`（已 `Done`，见 [t01-s03-cleanroom-restore-build.md](t01-s03-cleanroom-restore-build.md)）
- **记录日期（UTC）：** `2026-12-29`
- **取证时仓库基态：** HEAD `e7fcd44` + 本子任务新增 `src/hosts/` 与 `CloudVNA.sln` 变更（未提交）
- **执行与签署：** `Hansen`（个人开发者模式：个人开发者自评，无独立复核人）
- **结论：** `Pass`——5 个 Host 项目（`CloudVNA.ApiHost`、`CloudVNA.IngestionHost`、`CloudVNA.DicomWebHost`、`CloudVNA.DimseHost`、`CloudVNA.WorkerHost`）已创建并加入 `CloudVNA.sln`，共享 Host 构建属性已配置；`dotnet restore --locked-mode` 与 `dotnet build -c Release` 均成功（0 Warning / 0 Error）；无 `ViewerHost`；五个 Host 的构建属性实测完全一致；无任何业务实现或模块引用。

---

## 1. 产物清单与 SHA-256

| 产物 | 路径 | SHA-256 |
|---|---|---|
| Host 公共构建属性 | [src/hosts/Directory.Build.props](../../../../src/hosts/Directory.Build.props) | `3f7de8071d712de27f768d014aae2b2e5fbb38bc4385cf3bf94e142403cb02e0` |
| ApiHost 项目 | [CloudVNA.ApiHost.csproj](../../../../src/hosts/CloudVNA.ApiHost/CloudVNA.ApiHost.csproj) | `a1bfb5de69d37850f62bf8164409e40246567c2fd81fbe7faef5ba84a98d0921` |
| IngestionHost 项目 | [CloudVNA.IngestionHost.csproj](../../../../src/hosts/CloudVNA.IngestionHost/CloudVNA.IngestionHost.csproj) | `a1bfb5de69d37850f62bf8164409e40246567c2fd81fbe7faef5ba84a98d0921` |
| DicomWebHost 项目 | [CloudVNA.DicomWebHost.csproj](../../../../src/hosts/CloudVNA.DicomWebHost/CloudVNA.DicomWebHost.csproj) | `a1bfb5de69d37850f62bf8164409e40246567c2fd81fbe7faef5ba84a98d0921` |
| DimseHost 项目 | [CloudVNA.DimseHost.csproj](../../../../src/hosts/CloudVNA.DimseHost/CloudVNA.DimseHost.csproj) | `a1bfb5de69d37850f62bf8164409e40246567c2fd81fbe7faef5ba84a98d0921` |
| WorkerHost 项目 | [CloudVNA.WorkerHost.csproj](../../../../src/hosts/CloudVNA.WorkerHost/CloudVNA.WorkerHost.csproj) | `a1bfb5de69d37850f62bf8164409e40246567c2fd81fbe7faef5ba84a98d0921` |
| 最小入口占位（5 份内容一致） | `src/hosts/CloudVNA.*/Program.cs` | `c559cc0e0c7f046577987f1280df477fd807afe1fe24b154be878eeaadb6470b` |
| 锁文件（5 份内容一致，均无包依赖） | `src/hosts/CloudVNA.*/packages.lock.json` | `03eeadc5ef377c17f787ab65f41fb4c8a9c936bb7f7f4171111fdeec8a81cb46` |
| Solution（含 5 Host） | [CloudVNA.sln](../../../../CloudVNA.sln) | `35ddf087df980078dc574e6b7a8d77fb92454b57091c16b5f7530e297aa7710f` |

**边界说明**：
- 5 个 Host 均使用 `Microsoft.NET.Sdk.Web`，仅含最小可编译入口 `WebApplication.CreateBuilder(args)` / `Build()` / `Run()` 占位；**不含任何业务端点、认证、DICOM、存储或模块引用**（模块在 `CVNA-M0-T02-S02` 创建）。
- `src/hosts/Directory.Build.props` 仅补充 `OutputType=Exe`、`IsPackable=false`，并显式导入仓库根 `Directory.Build.props`，其余编译属性统一继承根配置。
- 未创建 `ViewerHost`（按 [01 §3.2](../../../dev/01_研发总体计划与工程规范.md) / PRD §4.2：OHIF 无独立后端进程）。
- 5 个 `packages.lock.json` 由锁定还原策略自动生成并入库存档，当前 `dependencies.net10.0 = {}`（尚未引用 NuGet 包）。

## 2. 实测命令与输出摘要

| 序号 | 命令 | 关键输出 | 退出码 |
|---|---|---|---|
| 1 | `find src/hosts -mindepth 1 -maxdepth 1 -type d` | 仅 5 个目录：`CloudVNA.ApiHost`、`CloudVNA.DicomWebHost`、`CloudVNA.DimseHost`、`CloudVNA.IngestionHost`、`CloudVNA.WorkerHost`（无 `ViewerHost`） | `0` |
| 2 | `dotnet restore CloudVNA.sln --locked-mode -v minimal` | `All projects are up-to-date for restore.`（空 Solution 警告已消失，5 个项目锁文件就绪） | `0` |
| 3 | `dotnet build CloudVNA.sln -c Release --no-restore -v minimal` | 5 个 Host 均输出 `bin/Release/net10.0/CloudVNA.*Host.dll`；`Build succeeded. 0 Warning(s) 0 Error(s)` | `0` |
| 4 | 对 5 个 Host 执行 `dotnet msbuild ... -getProperty:` 查询 8 项构建属性 | 五个项目完全一致（见 §3） | `0` |

## 3. 5 Host 构建属性一致性（`dotnet msbuild -getProperty` 实测）

| 属性 | ApiHost | IngestionHost | DicomWebHost | DimseHost | WorkerHost |
|---|---|---|---|---|---|
| `TargetFramework` | `net10.0` | `net10.0` | `net10.0` | `net10.0` | `net10.0` |
| `LangVersion` | `14.0` | `14.0` | `14.0` | `14.0` | `14.0` |
| `Nullable` | `enable` | `enable` | `enable` | `enable` | `enable` |
| `ImplicitUsings` | `enable` | `enable` | `enable` | `enable` | `enable` |
| `TreatWarningsAsErrors` | `true` | `true` | `true` | `true` | `true` |
| `OutputType` | `Exe` | `Exe` | `Exe` | `Exe` | `Exe` |
| `IsPackable` | `false` | `false` | `false` | `false` | `false` |
| `Deterministic` | `true` | `true` | `true` | `true` | `true` |

## 4. 验收判据对照

| 判据（[08 §4](../../../dev/08_里程碑子任务分解与依赖关系.md#L117)） | 结果 | 证据 |
|---|---|---|
| 5 Host 编译通过 | ✅ `dotnet build CloudVNA.sln -c Release` 成功，5 个 Host DLL 均产出，0 Warning / 0 Error | §2 第 2–3 行 |
| 无 `ViewerHost` | ✅ `src/hosts/` 仅 5 个规定目录，无 `ViewerHost` | §2 第 1 行、§1 |
| 构建属性一致 | ✅ 5 个 Host 的 8 项关键属性实测完全相同，且继承根 `Directory.Build.props` 的 `TreatWarningsAsErrors` / `Deterministic` 等约束 | §3 |

## 5. 复现命令

```bash
cd /home/dhz/proj/ImagingCloudVNC
find src/hosts -mindepth 1 -maxdepth 1 -type d -exec basename {} \; | sort
dotnet restore CloudVNA.sln --locked-mode -v minimal
dotnet build CloudVNA.sln -c Release --no-restore -v minimal
for p in ApiHost IngestionHost DicomWebHost DimseHost WorkerHost; do
  dotnet msbuild "src/hosts/CloudVNA.$p/CloudVNA.$p.csproj" -nologo \
    -getProperty:TargetFramework -getProperty:LangVersion -getProperty:Nullable \
    -getProperty:ImplicitUsings -getProperty:TreatWarningsAsErrors \
    -getProperty:OutputType -getProperty:IsPackable -getProperty:Deterministic
done
sha256sum src/hosts/Directory.Build.props src/hosts/CloudVNA.*/CloudVNA.*.csproj \
  src/hosts/CloudVNA.*/Program.cs src/hosts/CloudVNA.*/packages.lock.json CloudVNA.sln
```

## 6. 后续任务衔接

- `CVNA-M0-T02-S02`：在 `src/modules/` 创建 14 模块 × 4 层项目，并评估 Host 到模块的引用骨架；本子任务未添加任何模块引用。
- `CVNA-M0-T02-S03`：架构依赖测试需覆盖 Host→Application→Domain/Infrastructure 方向、禁止反向引用与跨模块私有表直写；本骨架的 5 个 Host 为后续依赖测试的固定入口集合。

**签署（个人开发者模式）**：`Hansen` ｜ 结论：`Pass` ｜ UTC 日期：`2026-12-29` ｜ 自评声明：个人开发者自评，无独立复核人；不含虚构复核人或代签。

# CloudVNA M0 模块依赖方向与架构测试证据（CVNA-M0-T02-S03）

- **文档版本：** `V1.0.0`
- **架构基线：** `CVNA-ARCH-1.2.1`
- **归属子任务：** `CVNA-M0-T02-S03`（父任务 `CVNA-M0-T02`「5 Host 与 14 模块骨架和依赖规则」）
- **直接前置：** `CVNA-M0-T02-S02`（已 `Done`，见 [t02-s02-module-skeleton.md](t02-s02-module-skeleton.md)）
- **记录日期（UTC）：** `2026-12-29`
- **取证时仓库基态：** HEAD `085c56d4f65b15ff1133e5dbec19ca55326a6787` + 本子任务新增 `tests/architecture/`、Host 组合根引用接线与测试结果归档变更（未提交）
- **执行与签署：** `Hansen`（个人开发者模式：个人开发者自评，无独立复核人）
- **结论：** `Pass`——已按 [01 §3.2/§3.4](../../../dev/01_研发总体计划与工程规范.md) 为 5 个 Host 落实 42 条 `Host → 模块 Application/Contracts` 组合根引用；建立 `tests/architecture/CloudVNA.ArchitectureTests` 架构测试项目（46 项测试全部通过，0 失败、0 跳过），覆盖 14 模块×4 层与 5 Host 的依赖方向、Domain/Contracts 框架隔离、无环依赖校验及跨模块私有表直写扫描；18 条反向/越界引用负向用例、3 条跨模块私有层源码访问负向用例、1 条跨模块 SQL/1 条 EF `ToTable` 负向用例均被同一规则引擎拦截。

---

## 1. 产物清单与 SHA-256

| 产物 | 路径 | SHA-256 |
|---|---|---|
| 测试结果入库白名单（保持本地 `TestResults/` 忽略，仅放行 milestone 证据目录原始 TRX） | [.gitignore](../../../../.gitignore) | `36286f80671bc3ae5e4cb0cf67148025ec1033b27f295671a09e96058f599d5d` |
| Solution（新增 `tests/architecture` 项目） | [CloudVNA.sln](../../../../CloudVNA.sln) | `87103891a3dd5a94bbed674fa85f930002d3b8179212b69c39cdda94be3de098` |
| 测试公共属性 | [tests/Directory.Build.props](../../../../tests/Directory.Build.props) | `4760e8d7c6e614e008ed1053567806263422ce69b66c9a836126333d412a02f6` |
| 架构测试项目 | [CloudVNA.ArchitectureTests.csproj](../../../../tests/architecture/CloudVNA.ArchitectureTests/CloudVNA.ArchitectureTests.csproj) | `3f42f0ddfc8dae45fee590ad45e3d6df5db93caa655c767ce45bd0fc40dc873d` |
| 架构测试锁文件 | [packages.lock.json](../../../../tests/architecture/CloudVNA.ArchitectureTests/packages.lock.json) | `6f807a037fc3454e648c6370cb910c9928fb761e32af6376c182389c5439a803` |
| 规则策略与项目图加载 | [ArchitecturePolicy.cs](../../../../tests/architecture/CloudVNA.ArchitectureTests/ArchitecturePolicy.cs)、[ProjectGraph.cs](../../../../tests/architecture/CloudVNA.ArchitectureTests/ProjectGraph.cs)、[RepoLayout.cs](../../../../tests/architecture/CloudVNA.ArchitectureTests/RepoLayout.cs) | `21627785215defa877814fcec991f0c610785f4a109854d6ac0dff7200e787c3`、`3e1810d19a591b7f6bf7ab28fa6e885c89b1b5f144a9a6926f9cf2fc0b3f1c32`、`2c0c89451fec38f9b286b8927c2033073aa52c76a2b63dd944694e037dbfb7c1` |
| 跨模块私有表直写扫描器 | [SourceTableAccessRule.cs](../../../../tests/architecture/CloudVNA.ArchitectureTests/SourceTableAccessRule.cs) | `97dc36385768b9e3739ec0624db41350471f12f68ebf40f73cf887019c8bf6c5` |
| 正向测试 | [ModuleArchitectureTests.cs](../../../../tests/architecture/CloudVNA.ArchitectureTests/ModuleArchitectureTests.cs)、[HostArchitectureTests.cs](../../../../tests/architecture/CloudVNA.ArchitectureTests/HostArchitectureTests.cs) | `e27a9fc32e89c4d1db3878ee7a914243e9e5c079c236494b5ac8de7c4116a949`、`7a00e11c9c0f0058d4f0bae95b325785212c65621828b33038dc0efd5012a039` |
| 负向拦截测试 | [NegativeInterceptionTests.cs](../../../../tests/architecture/CloudVNA.ArchitectureTests/NegativeInterceptionTests.cs) | `2327cc342607fa711f2c9bbfb1a0fe659dc58f047756c134ceba679e129239cd` |
| 原始测试报告（TRX，46/46 Passed） | [t02-s03-architecture.trx](test-results/t02-s03-architecture.trx) | `3b9b7bca8b72b6e54f0bd2ab79abc98574ae936e5c8257e9e39848b3fe6c22a1` |

### 1.1 Host 组合根引用接线与锁文件

| Host | 模块引用范围（每模块 Application + Contracts） | 引用条数 | `.csproj` SHA-256 | `packages.lock.json` SHA-256 |
|---|---|---:|---|---|
| `CloudVNA.ApiHost` | Tenancy、Identity、Gateways、Storage、Manifest、DicomMetadata、ResearchExport、Lifecycle、Audit（9 模块） | 18 | `6ed8dc3ff10477ae0e48a386395c4f129431223e67fe7374f915ce10c089e1f9` | `8c3ecbb149b02efa7c94c613a457329a1650f2e1fda7beec564c4056d44f0c8c` |
| `CloudVNA.IngestionHost` | Ingestion、StorageCommitment（2 模块） | 4 | `c25833c4ba2f949edd8171cbd5c951939e3e66b6dd83d49ddafb87cb7d5404ef` | `24510f625422eaf63b049fb5ddd30f9081adcf60b9bac796b44411253cc98b70` |
| `CloudVNA.DicomWebHost` | DicomWeb（1 模块） | 2 | `a879f04ebc18edd76b5f2b1c766714b86743daa45a7194d6d67ed0f27534dfbe` | `49503f1e556da91893ca272d295382a81658c26083b2e206604760c5b92f83ea` |
| `CloudVNA.DimseHost` | StorageCommitment、DicomQueryRetrieve（2 模块） | 4 | `9dcb94f41af3d3ebf3c5c49f674aa618e84adcc8aab28e19d11533b99f938734` | `4769c8fde6f2c0dc0a38a214344ee1e9d31f2e842141ba6836d949f9b1df6cac` |
| `CloudVNA.WorkerHost` | DicomMetadata、StorageCommitment、Manifest、Storage、Lifecycle、ResearchExport、Audit（7 模块） | 14 | `757f354a37194783a157edc6021bcab53cec05b107a99d6d951dcd74a82d75e9` | `b4f923a36e0c825c89fc0ed240a4a0e5c2e97304a41bc73a5a27c82610513d48` |
| **合计** | 21 个「Host→模块」组合根映射 | **42** | — | — |

- Host 引用**仅指向模块 `Application` 与 `Contracts`**，不引用任何模块 `Domain`/`Infrastructure`、不引用其他 Host、不引用 `spikes`；`CloudVNA.Infrastructure` 尚未创建，规则预留允许 Host 引用（由后续基础设施任务创建）。
- 测试项目仅引用 14 个 `Domain` 项目以获取 Release 编译产物做程序集元数据校验；测试框架沿用 [Directory.Packages.props](../../../../Directory.Packages.props) 既有中央版本 `Microsoft.NET.Test.Sdk 18.13.0`、`xunit 2.9.3`、`xunit.runner.visualstudio 3.1.5`，未新增/变更包版本。
- `.gitignore` 仅增加一行对 `docs/verification/artifacts/*/test-results/*.trx` 的放行例外，以符合 [03 §2.4](../../../dev/03_里程碑产物验证与输出文档规范.md) 原始报告归档要求；本地 `TestResults/`、其他目录 `*.trx` 继续忽略。

## 2. 架构规则与测试覆盖

| 规则 | 约束内容（依据 [01 §3.4](../../../dev/01_研发总体计划与工程规范.md)） | 测试 |
|---|---|---|
| R1 结构完整 | 14 模块 × 4 层 = 56 个模块项目；5 个 Host；命名与目录一致 | `ModuleArchitectureTests.Graph_contains_exactly_14_modules_with_four_layers_and_five_hosts` |
| R2 Domain 依赖 | `Domain` 仅可引用 `BuildingBlocks.Domain`；零 `PackageReference`、零 `FrameworkReference`；程序集不得引用 ASP.NET Core/EF Core/fo-dicom/AWSSDK/Amazon/Npgsql | `Module_project_references_follow_dependency_rules`、`Domain_and_Contracts_have_no_forbidden_framework_dependencies`、`Domain_assemblies_do_not_reference_forbidden_framework_assemblies` |
| R3 Contracts 依赖 | `Contracts` 仅可引用 `BuildingBlocks.Contracts`；禁止 ASP.NET/EF 等框架包与 `FrameworkReference` | 同上两条 |
| R4 Application 依赖 | 仅本模块 `Domain`/`Contracts`；跨模块仅允许**已登记 ADR 许可**的 `*.Contracts`；禁止 `Infrastructure`（本模块与其他模块） | `Module_project_references_follow_dependency_rules`、`NegativeInterceptionTests` |
| R5 Infrastructure 依赖 | 仅本模块 `Application`/`Domain` 或 `BuildingBlocks` 共享内核（`Application`/`Domain`/`Contracts`）；禁止其他模块任意层、禁止 `BuildingBlocks.Infrastructure`、禁止 `CloudVNA.Infrastructure` | 同上 |
| R6 Host 依赖 | Host 仅可引用模块 `Application`/`Contracts`（及未来 `CloudVNA.Infrastructure`）；禁止模块 `Domain`/`Infrastructure`、禁止 Host→Host、禁止模块→Host | `HostArchitectureTests`、`Module_project_references_follow_dependency_rules`、`NegativeInterceptionTests` |
| R7 无环依赖 | 5 Host + 56 模块整图拓扑排序无环（Kahn 算法计数 = 节点数 61） | `ModuleArchitectureTests.Whole_source_graph_is_acyclic` |
| R8 跨模块私有表直写 | 扫描模块源码：禁止 `using`/全限定引用其他模块 `Domain`/`Infrastructure`；禁止 SQL 直写其他模块 schema（含 `FROM/JOIN/INTO/UPDATE/DELETE/TRUNCATE/TABLE` 与 schema 前缀）；禁止 EF `ToTable("...", "<其他模块schema>")`；注释不参与判定 | `Repository_sources_have_no_cross_module_private_table_access`、`SourceTableAccessRule.Evaluate` 负向用例 |

**M0 阶段 ADR 允许清单**：`ArchitecturePolicy.ApprovedCrossModuleContractReferences` 为空集合；任何跨模块 `Application → Contracts` 引用都会失败，直至对应 ADR 将目标项目加入允许清单（负向用例已证明未登记时被拒绝、登记后放行）。

## 3. 执行实测

| 序号 | 命令 | 关键输出 | 退出码 |
|---|---|---|---|
| 1 | `dotnet restore CloudVNA.sln --force-evaluate -v minimal` | 生成/更新 5 个 Host 与测试项目锁文件（含 xunit 既有中央版本），无新增包版本 | `0` |
| 2 | `dotnet restore CloudVNA.sln --locked-mode -v minimal` | `All projects are up-to-date for restore.` | `0` |
| 3 | `dotnet build CloudVNA.sln -c Release --no-restore -v minimal` | `0 Warning(s)`、`0 Error(s)`（61 个源码项目 + 1 个测试项目） | `0` |
| 4 | `dotnet test CloudVNA.sln -c Release --no-build -v minimal --logger "trx;LogFileName=t02-s03-architecture.trx" --results-directory docs/verification/artifacts/m0/test-results` | `Passed! - Failed: 0, Passed: 46, Skipped: 0, Total: 46`；TRX `outcome="Passed"` 46 条、`outcome="Completed"` 1 条 | `0` |

| 测试类 | 通过数 | 说明 |
|---|---:|---|
| `ModuleArchitectureTests` | 6 | 结构、全部模块依赖边、整图无环、Domain/Contracts 框架禁令、Domain 程序集元数据、仓库源码私有表扫描 |
| `HostArchitectureTests` | 2 | 5 Host 引用方向、5 Host 实际引用与文档映射逐模块核对 |
| `NegativeInterceptionTests` | 38 | 18 条禁止引用、11 条允许引用正向对照、ADR 允许清单正反例、2 条程序集框架违规、3 条私有层源码访问、1 条跨模块 SQL、1 条 EF ToTable、1 条自有模块访问放行 |
| **合计** | **46** | 0 失败 / 0 跳过；原始 TRX 见 [t02-s03-architecture.trx](test-results/t02-s03-architecture.trx) |

**负向拦截覆盖明细（与正向用例共用同一 `ArchitecturePolicy`/`SourceTableAccessRule` 引擎）**：
- 18 条禁止引用：Domain→本模块 Application/Infrastructure、Domain→其他模块 Domain/Infrastructure、Contracts→Domain、Application→Infrastructure、Application→其他模块 Domain/Infrastructure/未登记 Contracts、Infrastructure→其他模块 Domain/Infrastructure、Infrastructure→`BuildingBlocks.Infrastructure`、Infrastructure→`CloudVNA.Infrastructure`、Host→Domain/Infrastructure、Host→Host、Application→Host、Application→`CloudVNA.Spike.Foo`。
- 3 条跨模块私有层源码：`using CloudVNA.Modules.Audit.Domain`（Storage）、`DbSet<CloudVNA.Modules.Identity.Domain.User>`（Storage）、`using CloudVNA.Modules.Storage.Infrastructure`（DicomWeb）。
- 跨模块私有表写：`DELETE FROM audit.audit_event`（Ingestion）、`ToTable("audit_event", "audit")`（Storage）；对照正向：本模块 schema `storage.storage_object` 与注释内 `FROM audit.audit_event` 不误报。

## 4. 验收判据对照

| 判据（[08 §4](../../../dev/08_里程碑子任务分解与依赖关系.md#L108)） | 结果 | 证据 |
|---|---|---|
| 架构依赖测试通过 | ✅ `dotnet test` 46/46 通过，0 失败/0 跳过；`restore --locked-mode` 与 Release 构建 0 Warning/0 Error | §3、TRX |
| 反向引用负向用例被拦截 | ✅ 18 条禁止项目引用 + 3 条私有层访问 + 2 条跨模块私有表写 + 2 条程序集框架引用负向用例全部得到非空违规列表并被断言拒绝；正向对照与允许清单放行用例通过 | §2、§3 |

## 5. 复现命令

```bash
cd /home/dhz/proj/ImagingCloudVNC
dotnet restore CloudVNA.sln --locked-mode -v minimal
dotnet build CloudVNA.sln -c Release --no-restore -v minimal
dotnet test CloudVNA.sln -c Release --no-build -v minimal \
  --logger "trx;LogFileName=t02-s03-architecture.trx" \
  --results-directory docs/verification/artifacts/m0/test-results
```

## 6. 后续任务衔接

- `CVNA-M0-T02-S04`：基于本任务已落地的 61 项目依赖图（5 Host + 56 模块 + 42 条 Host 组合根引用 + 69 条模块层间引用），导出依赖图并归档 `X0 ④` 架构骨架证据。
- 后续新增跨模块 `Application → Contracts` 引用前，必须先在 ADR 中登记并更新 `ArchitecturePolicy.ApprovedCrossModuleContractReferences`，否则 CI 架构测试失败。

**签署（个人开发者模式）**：`Hansen` ｜ 结论：`Pass` ｜ UTC 日期：`2026-12-29` ｜ 自评声明：个人开发者自评，无独立复核人；不含虚构复核人或代签。

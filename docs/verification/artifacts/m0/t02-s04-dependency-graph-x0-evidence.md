# CloudVNA M0 模块/项目依赖图导出与 X0 ④ 架构骨架证据（CVNA-M0-T02-S04）

- **文档版本：** `V1.0.0`
- **架构基线：** `CVNA-ARCH-1.2.1`
- **归属子任务：** `CVNA-M0-T02-S04`（父任务 `CVNA-M0-T02`「5 Host 与 14 模块骨架和依赖规则」最后一个子任务）
- **直接前置：** `CVNA-M0-T02-S01`、`S02`、`S03`（均已 `Done`，见 [t02-s01-host-skeleton.md](t02-s01-host-skeleton.md)、[t02-s02-module-skeleton.md](t02-s02-module-skeleton.md)、[t02-s03-architecture-tests.md](t02-s03-architecture-tests.md)）
- **记录日期（UTC）：** `2026-12-29`
- **取证时仓库基态：** HEAD `d8f20f953f2078046b817ad68e3afe9d2f9827a2` + 本子任务新增依赖图导出脚本、依赖图产物与本证据（未提交）
- **执行与签署：** `Hansen`（个人开发者模式：个人开发者自评，无独立复核人）
- **结论：** `Pass`（**仅限 `CVNA-M0-T02` 架构骨架与 `X0 ④` 相关架构证据范围**；不代表 `X0` 里程碑准出通过）——已从 61 个真实 `.csproj` 导出机器可读项目依赖图（61 节点、111 条边）与 Mermaid 图；整图拓扑排序 61/61、无环、跨模块私有层越界边 0 条；架构测试原始 TRX 已归档且 SHA-256 与 `T02-S03` 证据一致（46/46 Passed）；`X0 ④` 中归属于本任务架构骨架的核对项已逐项核对并评审。

---

## 1. 产物清单与 SHA-256

| 产物 | 路径 | SHA-256 |
|---|---|---|
| 依赖图导出/无环校验脚本（仅用 Python 标准库，输出确定性可复现） | [scripts/export-dependency-graph.py](../../../../scripts/export-dependency-graph.py) | `c46ce5f9ec605fdf88b379d54256d13a67a09b7d8c84c9ad1e6086e72495acf4` |
| 项目依赖图（JSON，机器可读，已通过严格 JSON 解析） | [dependency-graph.json](dependency-graph.json) | `23b09e343d3e3a937ef90ad264143cb54625eaf7fb2a3ad757bf38055d74361a` |
| 项目依赖图（Mermaid `flowchart LR`，人工审查用） | [dependency-graph.mmd](dependency-graph.mmd) | `48ece6d73dced59b2b7726c0ecf184afd71853d560e0c3b2b9d321c9fee24230` |
| 架构测试原始报告（TRX，复用 `T02-S03` 归档，46/46 Passed） | [t02-s03-architecture.trx](test-results/t02-s03-architecture.trx) | `3b9b7bca8b72b6e54f0bd2ab79abc98574ae936e5c8257e9e39848b3fe6c22a1` |

- 依赖图 JSON **不含运行时间戳**，输入仅来自仓库 `.csproj`，同一仓库状态下重复执行生成逐字节一致产物（复现见 §4）。
- JSON 结构：`schemaVersion`、`kind`、`baseline`、`nodes`（每个项目含 `name`/`kind`/`module`/`layer`/`projectPath`/`projectReferences`）、`edges`（`from`/`to`/`fromKind`/`toKind`/`category`）、`summary`、`cycleCheck`（`acyclic`/`cycles`/`topologicalOrder`）。
- 脚本对项目集合、命名、重复引用、悬空引用做硬校验（不符合基线直接非 0 退出），并检测依赖环（有环则退出码 1）。

## 2. 依赖图摘要

| 指标 | 实测值 |
|---|---:|
| 项目总数（节点） | **61** |
| Host 项目 | 5（`ApiHost`、`IngestionHost`、`DicomWebHost`、`DimseHost`、`WorkerHost`） |
| 模块项目 | 56（14 模块 × 4 层，模块含 `BuildingBlocks`） |
| `ProjectReference` 边总数 | **111** |
| Host 组合根边（`Host → 模块 Application/Contracts`） | 42（Application 21 + Contracts 21） |
| 模块层间边 | 69（`Domain → BuildingBlocks.Domain` 13；`Application → Domain` 14；`Application → Contracts` 14；`Infrastructure → Application` 14；`Infrastructure → Domain` 14） |
| 跨模块边 | 13（全部为 13 个业务模块 `Domain → BuildingBlocks.Domain` 共享内核引用） |
| 越界跨模块私有层边（非 `BuildingBlocks` 的 `Domain`/`Infrastructure` 目标，或 `BuildingBlocks.Infrastructure` 目标） | **0** |
| 拓扑排序节点数 | 61 / 61 |
| 依赖环 | **0**（`acyclic = true`，`cycles = []`） |

- 机器可读汇总（见 [dependency-graph.json](dependency-graph.json) `summary`）：`totalProjects=61`、`hostProjects=5`、`moduleProjects=56`、`modules=14`、`layersPerModule=4`、`hostReferenceEdges=42`、`moduleReferenceEdges=69`、`totalEdges=111`、`crossModuleEdges=13`、`sharedKernelEdges=13`、`forbiddenCrossModulePrivateLayerEdges=0`、`acyclic=true`。
- 与 `T02-S03` 架构测试交叉一致：`T02-S03` 的 46 条测试从同一批 `.csproj` 加载项目图并验证引用方向、组合根映射、无环与跨模块私有表规则全部通过；本任务导出图节点/边数与测试加载结果一致。

## 3. 测试报告归档与核验

| 核验项 | 结果 |
|---|---|
| 归档路径 | [docs/verification/artifacts/m0/test-results/t02-s03-architecture.trx](test-results/t02-s03-architecture.trx)（已通过 `.gitignore` 例外纳入版本控制） |
| SHA-256 与 `T02-S03` 证据登记值比对 | `3b9b7bca8b72b6e54f0bd2ab79abc98574ae936e5c8257e9e39848b3fe6c22a1` 与 [t02-s03-architecture-tests.md](t02-s03-architecture-tests.md) 登记值**逐字符一致** |
| TRX 结果解析 | 46 条 `UnitTestResult`，`outcome=Passed` 46、Failed 0、Skipped 0 |
| 归档状态 | 已在仓库 `HEAD` 中跟踪（`docs/verification/artifacts/m0/test-results/`），非本地产物 |

## 4. 生成与核验命令

```bash
cd /home/dhz/proj/ImagingCloudVNC
python3 scripts/export-dependency-graph.py --output-dir docs/verification/artifacts/m0
sha256sum docs/verification/artifacts/m0/dependency-graph.json \
  docs/verification/artifacts/m0/dependency-graph.mmd \
  docs/verification/artifacts/m0/test-results/t02-s03-architecture.trx
```

实测输出：

```text
dependency-graph: nodes=61 edges=111 (host=42 module=69) acyclic=true cycles=0 topoOrder=61
json: docs/verification/artifacts/m0/dependency-graph.json
mermaid: docs/verification/artifacts/m0/dependency-graph.mmd
```

- 重复执行导出脚本两次，`dependency-graph.json` 与 `dependency-graph.mmd` 的 SHA-256 完全一致（确定性复现）。
- `python3 -m json.tool` 等严格 JSON 解析通过；`summary` 与 `cycleCheck` 字段与 §2 表格一致。
- TRX 以 Python XML 解析核验：`total 46 outcomes {'Passed': 46}`。

## 5. `X0 ④` 架构骨架证据核对与评审（本任务范围）

| 核对项（本任务可负责的架构骨架子集） | 结果 | 证据 |
|---|---|---|
| 5 Host 项目骨架完整且命名/目标框架符合规范 | ✅ Done | [t02-s01-host-skeleton.md](t02-s01-host-skeleton.md) |
| 14 模块 × 4 层（56 个项目）骨架完整、命名符合 PRD §4.3、全部进入 `CloudVNA.sln` | ✅ Done | [t02-s02-module-skeleton.md](t02-s02-module-skeleton.md)、[dependency-graph.json](dependency-graph.json) |
| Host→模块 `Application`/`Contracts` 引用方向落实；模块层间依赖铁律、Domain/Contracts 框架隔离、跨模块私有表禁令测试通过 | ✅ 46/46 Passed | [t02-s03-architecture-tests.md](t02-s03-architecture-tests.md)、归档 TRX |
| 模块/项目依赖图已导出且无环（拓扑排序 61/61、跨模块私有层越界边 0） | ✅ Pass | 本文 §2、§4 |
| 架构测试报告已归档、哈希可核验 | ✅ Pass | 本文 §3 |

**不在本任务范围、仍待后续 M0 任务完成的 `X0 ④`/`X0` 项（不提前勾选、不伪造通过）**：
- `src/infrastructure/CloudVNA.Infrastructure/` 与 `CloudVnaDbContext`、EF 迁移、RLS 原语（`CVNA-M0-T03`–`T05`）尚未实现；
- CI 阻断门禁、`TC-SEC-016` 自证与 SBOM、Compose、`SP0-A`–`SP0-D`、`m0-conformance-baseline.md`、`m0-sp0-spike-report.md`、Evidence Manifest 与 `SHA256SUMS`、ADR-011~021 关闭及六方/个人开发者模式签署等尚未完成；
- `X0` 准出结论保持 `未启动`，待 `CVNA-M0-T01`–`T10` 全部完成后按 [03 §4.1](../../../dev/03_里程碑产物验证与输出文档规范.md) 全量核对表与 [m0-gate-review.md](../../m0-gate-review.md) §3 签署流程评审。

**评审记录（本子任务范围）**：评审人 `Hansen`（个人开发者模式，自评），评审日期 UTC `2026-12-29`，评审结论 `Pass`。评审方式：核对依赖图 JSON 与源 `.csproj` 一致性、拓扑排序无环计数、跨模块越界边统计、归档 TRX 哈希及 46 条通过结果；未对超出本任务范围的 `X0` 条目作通过声明。无未决问题、无 Rework/Blocked 项。

## 6. 后续任务衔接

- 父任务 `CVNA-M0-T02` 四个子任务（`S01`–`S04`）全部 `Done`，按 [09 §2.2](../../../dev/09_子任务进度表.md) AND roll-up 记父任务 `Done`/`100%`。
- 下一个 `M0` 子任务为 `CVNA-M0-T03-S01`（RLS 与 `CloudVnaDbContext`/迁移链）；`M0-T07`/`T08`/`T09` 依赖 `CVNA-M0-T02` 已完成，可按序推进。
- 后续新增/调整 `ProjectReference` 后，应重新执行 [scripts/export-dependency-graph.py](../../../../scripts/export-dependency-graph.py) 更新依赖图，并确保架构测试与依赖图保持 0 漂移。

**签署（个人开发者模式）**：`Hansen` ｜ 结论：`Pass`（仅 `CVNA-M0-T02-S04` 架构骨架证据范围） ｜ UTC 日期：`2026-12-29` ｜ 自评声明：个人开发者自评，无独立复核人；不含虚构复核人或代签。

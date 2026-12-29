# CloudVNA M0 工具链与版本约束盘点（CVNA-M0-T01-S01）

- **文档版本：** `V1.0.0`
- **架构基线：** `CVNA-ARCH-1.2.1`
- **归属子任务：** `CVNA-M0-T01-S01`（父任务 `CVNA-M0-T01`「Solution 与包版本锁定」）
- **盘点日期（UTC）：** `2026-12-29`
- **实测时间戳：** `2026-12-29T10:58:33Z`
- **取证时仓库 commit：** `b427bfa`（`docs: 完成 E0 准入评审（E0=Pass）并同步门禁状态`）
- **执行与签署：** `Hansen`（个人开发者模式：个人开发者自评，无独立复核人；见 [04 §4.2](../../../dev/04_工作台账与任务分解.md#L155-L190)）
- **结论：** `Pass`——`E0` 环境条件要求的 4 类工具链均已实测核对通过；已知缺口（`stgcmts` 未安装、CI 尚未建立、Node 版本）均如实记录，无缺失项未记录。

> **范围边界**：本子任务只做“盘点与记录”，**不创建** `global.json`、Solution、项目文件、NuGet 包锁定或容器编排；这些属于 `CVNA-M0-T01-S02`、`CVNA-M0-T01-S03` 与后续 M0 子任务。本文件所列“约束”是给下游子任务的输入，不是本子任务已完成下游工作。

---

## 1. 实测环境与方法

| 项 | 实测值 | 取证命令 |
|---|---|---|
| 操作系统 / 内核 | Ubuntu 22.04.5 LTS；`Linux 6.8.0-163-generic x86_64` | `uname -srm`；`/etc/os-release` |
| 执行主机 | 本机开发机（个人开发者环境） | — |
| 采集时间 | `2026-12-29T10:58:33Z` | `date -u +%Y-%m-%dT%H:%M:%SZ` |

## 2. 工具链版本约束清单（与 `E0` 环境条件逐项对照）

| 编号 | 工具链项 | `E0` 环境要求（来源） | 实测值 | 核验结论 | 下游约束 / 备注 |
|---|---|---|---|---|---|
| ENV-01 | .NET SDK | `.NET 10 SDK`（[m0-gate-review.md E0-03](../../m0-gate-review.md#e0-signoff)） | `10.0.405`，SDK 路径 `/home/dhz/.dotnet/sdk`；运行环境 `Microsoft.NETCore.App 10.0.16`、`Microsoft.AspNetCore.App 10.0.16` | ✅ `Pass` | 本机同时存在 `.NET 8 SDK 8.0.428`（同一 SDK 根目录）；`CVNA-M0-T01-S02` 必须以 `global.json` 锁定 `10.0.405` 并设明确 `rollForward` 策略，防止误用 `net8.0` 目标框架或隐式升级 |
| ENV-02 | Docker | 本机/CI 具备 Docker | 客户端与服务端均为 `Docker 29.10.2`（client build `57d3ebd`；Server `OSType=linux`、`Architecture=x86_64`） | ✅ `Pass` | `CVNA-M0-T01-S03` 可在干净环境复现；容器镜像须按 digest 固定（见 ENV-03） |
| ENV-03 | PostgreSQL 16 镜像 | `PostgreSQL 16` 镜像可用 | `postgres:16@sha256:8c56a5f8982cf54400049fdfa1887ac6c3894f9a3c2e1c96646a69a7b9751084`；另有 `postgres:16-alpine@sha256:e7642ac3e515e24afb33f63eb6a21f3326e4c0ae6110129f5ef206ee48502c93`（均为 `linux/amd64`） | ✅ `Pass` | 集成测试/Testcontainers 与本地 compose 统一使用 `postgres:16` 的上述 digest（非浮动 tag）；不使用 `postgres:17+` |
| ENV-04 | DCMTK | `DCMTK 3.6.6` 可用 | 包版本 `3.6.6-5ubuntu0.1~esm3`；可执行文件位于 `/usr/bin/`：`storescu`、`storescp`、`findscu`、`getscu`、`movescu`、`echoscu`、`dcmqrscp`、`dcmdump` | ✅ `Pass`（附已知缺口） | **已知缺口**：`stgcmts` 未安装（`command -v stgcmts` 返回 `NOT FOUND`）。该缺口与 PRD §1.2、`E0` 评审单 `E0-R06` 记录一致；`M0` 原语验证与 `SP0-A` 不得依赖 `stgcmts`，`M4` 互操作验证若需该工具须在其前置阶段单独评估并记录，不在本子任务伪造可用性 |
| ENV-05 | Node（辅助记录，非 `E0` 环境条件） | 无（`E0` 未要求） | `v24.24.0`（当前 `node`） | ℹ️ 已记录 | 仅登记当前实测值，用于修正 PRD §1.2 旧记录；OHIF 所需 Node/`pnpm` 版本在 `SP0-C` 结论后锁定并写入 `docs/verification/m0-conformance-baseline.md`，不在本子任务固化 |
| ENV-06 | CI 环境（辅助记录） | “本机/CI”二选一；`E0` 已由本机满足 | 仓库无 `.github/` 目录，**CI 尚未建立** | ⚠️ 已记录，不阻断 S01 | 按 `E0-R01` 由 `CVNA-M0-T06` 建立流水线（构建、架构测试、SAST/依赖/密钥扫描、SBOM、契约门禁）；建立前以本机实测为准 |

## 3. 与 `E0` 环境条件对照结论

| `E0` 相关项 | 状态 | 对应证据 |
|---|---|---|
| 本机具备 `.NET 10 SDK` | 已满足 | §2 ENV-01 |
| 本机具备 Docker | 已满足 | §2 ENV-02 |
| 本机具备 PostgreSQL 16 镜像 | 已满足 | §2 ENV-03 |
| 本机具备 DCMTK 3.6.6 | 已满足（`stgcmts` 缺失已记录） | §2 ENV-04；[m0-gate-review.md E0-R06](../../m0-gate-review.md#e0-signoff) |
| CI 具备同等工具链 | 未建立，已记录并排期 `M0-T06` | §2 ENV-06；[m0-gate-review.md E0-R01](../../m0-gate-review.md#e0-signoff) |

**缺失项检查**：`E0` 要求的 4 类工具链（.NET 10 SDK、Docker、PostgreSQL 16 镜像、DCMTK 3.6.6）均已实测并在 §2 登记；未发现“缺失但未记录”的项。`stgcmts` 缺失、CI 未建立、Node 版本差异均有明确记录与处理归属。

## 4. 复现命令（证据采集脚本）

```bash
# 操作系统
uname -srm; grep -E '^(PRETTY_NAME|VERSION_ID)=' /etc/os-release

# .NET 10 SDK / 运行时
dotnet --version
dotnet --list-sdks
dotnet --list-runtimes

# Docker
docker --version
docker info --format 'ServerVersion={{.ServerVersion}} OSType={{.OSType}} Architecture={{.Architecture}}'

# PostgreSQL 16 镜像（digest）
docker images --digests --format '{{.Repository}}:{{.Tag}}@{{.Digest}}' | grep -E '^postgres:16'

# DCMTK
dpkg-query -W -f='${Package} ${Version}\n' dcmtk
for b in storescu storescp findscu getscu movescu echoscu dcmqrscp dcmdump; do command -v "$b"; done
command -v stgcmts || echo "stgcmts: NOT FOUND"

# 辅助记录
node --version
ls -1 .github 2>/dev/null || echo "no .github (CI config absent)"
date -u +%Y-%m-%dT%H:%M:%SZ
```

## 5. 验收判据与签署

| 判据（来自 [08 §4](../../../dev/08_里程碑子任务分解与依赖关系.md#L114) 对应行） | 结果 | 证据 |
|---|---|---|
| 逐项核对 `.NET 10 SDK`、`Docker`、`PostgreSQL 16` 镜像、`DCMTK 3.6.6` | ✅ 全部完成 | §2 ENV-01–ENV-04 |
| 版本清单与 `E0` 环境条件逐项对照 | ✅ 完成 | §3 对照表 |
| 无缺失项未记录 | ✅ 全部缺失/差异项均有记录与归属（`stgcmts`、CI、Node） | §2、§3 |

**签署（个人开发者模式）**：`Hansen` ｜ 结论：`Pass` ｜ UTC 日期：`2026-12-29` ｜ 自评声明：个人开发者自评，无独立复核人；不含虚构复核人或代签。

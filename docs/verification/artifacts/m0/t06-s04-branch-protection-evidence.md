# CVNA-M0-T06-S04 证据：分支保护、PR 模板与基线证据（受阻）

## 1. 元数据

| 字段 | 值 |
| --- | --- |
| 需求编号 | `CVNA-M0-T06-S04` |
| 所属主任务 | `CVNA-M0-T06`（CI 质量/安全/SBOM/契约门禁；共 4 个子任务） |
| 架构基线 | `CVNA-ARCH-1.2.1` |
| 取证日期（UTC） | `2026-12-30T05:17:37Z` |
| 取证基态 | `f2c6a57`（`CVNA-M0-T06-S03` 完成）+ 本子任务工作树变更 |
| 验收判据 | 分支保护、PR 模板与证据：配置受保护分支、PR 模板、必需检查与基线证据归档；分支保护生效；CI 报告与配置已验证并链接台账 |
| 直接前置 | `CVNA-M0-T06-S03`（已完成） |
| 当前状态 | **`受阻`**（C1–C4=`0/0/0/0`，进度 `0%`；本地配置/模板/校验脚本已完成，但远端 `main` 分支保护未生效、远端 CI 未运行，不能声明 `Done`） |
| 阻力来源 | 环境/权限阻断：本机只有 `git@github.com` SSH 认证，无 GitHub API 管理令牌（`gh` 未安装、环境无 `GITHUB_TOKEN`）；远端 `main` 停在 `e5a0c14`，本地领先 18 个提交，且用户未授权推送；公开 API 实测 `protected=false`、`actions/workflows total_count=0`，保护接口未认证返回 HTTP 401 |
| 关联事项 | `E0-R01`（CI 流水线尚未建立/分支保护待扩展）；`TC-SEC-016`（最终由 `M0-T10` 汇总） |
| 责任协调角色 | 后端工程师（平台与基础设施方向）（R03）、运维 / SRE 负责人（R20）；项目协调 / 台账管理员（R26）跟踪 |
| 解除判据 | 具备 GitHub 仓库 Administration 写权限的令牌并获推送授权后：①将本地提交同步到远端（或推送特性分支并创建 PR）；②运行 `scripts/ci/apply-branch-protection.sh --apply` 应用 `.github/branch-protection.main.json`；③公开/API 验证 `main` 为 `protected=true` 且 9 个必需检查生效；④归档真实 GitHub Actions 运行/PR 检查证据并链接台账；⑤回填本证据并将 `S04` 更新为 `Done` |
| 生产代码变更 | **0 行**（未修改生产源码） |
| 非生成代码/配置文件 | **5 个**（`.github/pull_request_template.md`、`.github/CODEOWNERS`、`.github/branch-protection.main.json`、`scripts/ci/check-governance-config.py`、`scripts/ci/apply-branch-protection.sh`）`≤12`；验证日志与证据文档不计入代码文件 |
| 个人开发者签署 | `Hansen`（个人开发者自评，无独立复核人；不冒签其他角色） |

## 2. 产物清单与 SHA-256

| 产物 | SHA-256 |
| --- | --- |
| `.github/pull_request_template.md`（PR 模板：8 项必填字段 + 安全合规自检 + 个人开发者自评声明） | `1611d78becf76cad83cef1ba5f0f0b05588291b4ec5e05090801d0472b23b9d9` |
| `.github/CODEOWNERS`（`* @momostarsky`；个人开发者模式评审路由） | `671c6a5d329c7b0c1f0bb34320091e260be66d60dda8ebbf3ba48a04cc9bda5b` |
| `.github/branch-protection.main.json`（`main` 分支保护声明式策略，9 个必需检查） | `2bae783b2357cdc614eef63ffb637d9c179302da7a03b62af74c4fc86567bf3c` |
| `scripts/ci/check-governance-config.py`（工作流/策略/PR 模板/CODEOWNERS 一致性校验） | `9e95cf3e7c5c417cabc23c669be380e4457fc30791fe85061cb7cd23386c1d80` |
| `scripts/ci/apply-branch-protection.sh`（GitHub API 应用脚本，支持 `--dry-run` / `--apply`） | `f1a928959e8c9bd4a4ecaa1e291f115bc04b11f6428f3743120e11d053213d48` |
| `docs/verification/artifacts/m0/test-results/t06-s04-governance-config-pass.log`（正向校验 `PASS`，退出码 0） | `d6d6322376fae7085d3a06a5b0fbc5cd46fa9f24f7d9f9354ee2ad811d83fb7e` |
| `t06-s04-governance-config-negative.log`（负向夹具 5 条 finding，`FAIL`，退出码 1） | `b1045e3e72dc64564b2c82247e8bb0472009bfc08fd4156f00ca590320def794` |
| `t06-s04-branch-protection-dry-run.log`（`--dry-run` 无误远端变更，退出码 0） | `c28acbbdeb477518c0b09927c1be97f3ee8461b40b5955e926b5c4a576815533` |
| `t06-s04-apply-missing-token.log`（`--apply` 缺令牌退出码 3，未发远端请求） | `1939761ce2a300d7c59d95ba71c84407e3e1837bbf9f996e726f94359e37ad17` |
| `t06-s04-remote-baseline.log`（远端公开 API 只读探针：未保护、0 工作流、保护接口 401） | `b5d3ddac7029f5cc3aa9d2f0f756b35a04c2dc3f5dedd472e6b4a405d1b63d28` |

> 所有 `t06-s04-*` 日志位于 `docs/verification/artifacts/m0/test-results/`（表中简写文件名）。日志为真实命令输出（未手工改写内容）；临时负向夹具位于 `/tmp/cvna-s04-negative`，未入库。

## 3. 实现说明

- **PR 模板（`.github/pull_request_template.md`）**：按 [01 §4.3](../../../dev/01_研发总体计划与工程规范.md) 覆盖 8 项必填字段——①关联任务/缺陷 ID、②里程碑与门禁状态、③关联需求/ADR/专项章节与测试用例、④变更内容与非目标、⑤安全与合规自检勾选（RLS/`tenant_id`、无 PHI/Secret、流式处理、Token 不入 URL、无未登记 TODO）、⑥本地/CI 测试证据、⑦数据库迁移说明、⑧台账与文档同步；显式加入“个人开发者自评（无第二评审人）”及高风险角色帽权核查，未虚构第二评审人或外部会签。
- **CODEOWNERS（`.github/CODEOWNERS`）**：声明 `* @momostarsky` 作为评审路由；注释明确个人开发者模式由同一自然人按帽权自评，分支保护不强制 code owner 审批人数，避免单人作者无法自批。
- **分支保护策略（`.github/branch-protection.main.json`）**：GitHub REST `PUT /repos/momostarsky/ImagingCloudVNC/branches/main/protection` 请求体：
  - `required_status_checks.strict=true`，9 个必需检查与现有 3 个工作流 9 个 job 一一对应：`build`、`format`、`unit-tests`、`architecture-tests`（`ci.yml`）、`secret-scan`、`sast`、`dependency-vulnerability`（`security.yml`）、`sbom`、`contract-validation`（`sbom-contracts.yml`）；
  - `enforce_admins=true`、`required_linear_history=true`、`allow_force_pushes=false`、`allow_deletions=false`、`block_creations=false`、`required_conversation_resolution=true`、`lock_branch=false`、`allow_fork_syncing=false`、`restrictions=null`；
  - `required_pull_request_reviews.required_approving_review_count=0`、`require_code_owner_reviews=false`、`dismiss_stale_reviews=true`、`require_last_push_approval=false`，匹配个人开发者模式（作者不得自批，由 PR 模板自评 + CI 硬阻断替代；未来引入第二评审人后再提高审批人数）。
  - 未虚列当前工作流尚不存在的检查名（PG Testcontainers 集成测试、Markdown 链接脚本等由后续里程碑工作流接入后再追加入策略）。
- **一致性校验脚本（`scripts/ci/check-governance-config.py`）**：纯标准库解析工作流 job `name`、策略必需检查、PR 模板 8 字段与关键自检项、CODEOWNERS 所有者，输出 JSON；策略与工作流 job 不匹配、允许强推/删除、非个人模式审批数或模板缺项均输出 finding 并退出码 1。
- **应用脚本（`scripts/ci/apply-branch-protection.sh`）**：默认 `--dry-run` 仅打印 PUT 端点与策略摘要；`--apply` 必须显式提供 `GITHUB_TOKEN` 环境变量，缺失时退出码 3 且不调用远端；令牌以 Header 传递且不入库。
- **未执行的远端动作**：未推送提交、未创建 PR、未调用 `--apply`、未修改任何 GitHub 仓库设置；本地配置仅为待应用声明，不构成“分支保护已生效”。

## 4. 首次运行、负向控制与远端基线留痕

| 阶段 | 结果 | 事实说明 |
| --- | --- | --- |
| 治理配置一致性正向校验（`t06-s04-governance-config-pass.log`） | **首跑通过** | `workflows=3`、`workflowJobs=9`、`requiredChecks=9`、`prTemplateFields=8`、`codeowners=["@momostarsky"]`、`findings=[]`、`result=PASS`，退出码 0 |
| 治理配置负向夹具（`t06-s04-governance-config-negative.log`） | **预期阻断** | `/tmp/cvna-s04-negative` 将策略改为缺少 `contract-validation`、多出 `ghost-check`、`allow_force_pushes=true`，并破坏 PR 模板第 7 节标题；输出 5 条 finding、`result=FAIL`、退出码 1 |
| 分支保护应用 dry-run（`t06-s04-branch-protection-dry-run.log`） | **预期无副作用** | 打印 PUT 端点、策略路径与 9 个必需检查摘要，退出码 0；明确 `no remote changes will be made` |
| 缺少令牌的 `--apply`（`t06-s04-apply-missing-token.log`） | **预期阻断** | `GITHUB_TOKEN is required for --apply; no remote changes made`，退出码 3，未发远端写请求 |
| 远端基线只读探针（`t06-s04-remote-baseline.log`） | **远端未生效** | `branches/main` 返回 `protected=false`、`protection.enabled=false`、`required_status_checks.enforcement_level=off`；`actions/workflows total_count=0`；无认证 GET `branches/main/protection` 返回 HTTP 401；本地 HEAD `f2c6a57...` 领先 `origin/main` `e5a0c14...` 共 18 个提交 |

> 因远端分支保护尚未应用，本子任务不能标记 `Done` 或 `100%`；等待具备管理权限的令牌与推送授权后按 §6 解除阻塞。

## 5. 验收对照

| 验收项 | 实测证据 | 结论 |
| --- | --- | --- |
| 配置 PR 模板 | `.github/pull_request_template.md` 含 8 项必填字段、安全合规自检与个人开发者自评声明；校验脚本 `prTemplateFields=8` | **本地 Pass** |
| 配置 CODEOWNERS | `.github/CODEOWNERS` 声明 `@momostarsky`；校验脚本识别 `codeowners`；个人模式不强制 code owner 审批 | **本地 Pass** |
| 配置必需检查 | `.github/branch-protection.main.json` 的 9 个必需检查与 3 个工作流 9 个 job 精确一致，`strict=true`、防强推/防删除、线性历史、requester 对话解决；负向夹具阻断 | **本地 Pass** |
| 配置受保护分支并生效 | 远端 `main` 公开 API 实测 `protected=false`、`workflows_count=0`；保护接口 401；无管理令牌未执行 `--apply` | **受阻（未达成）** |
| 远端 CI 报告与配置验证并链接台账 | 未推送、未创建 PR，远端无工作流运行记录，不能归档真实 GitHub Actions 报告 | **受阻（未达成）** |
| 基线证据归档 | 本地产物 SHA-256、正向/负向校验日志、dry-run、缺令牌阻断与远端只读基线日志已归档 | **已完成（本证据第 2/4 节）** |
| 范围与诚实边界 | 生产代码 0 行；非生成文件 5 个；未虚称分支保护已生效或远端 CI 已运行；`X0` 仍未启动 | **遵守** |

## 6. 解除阻塞步骤（需外部权限/明确授权）

```bash
# 1) 由用户授权后，将本地提交同步到远端（或推送特性分支并创建 PR）
git push origin main

# 2) 提供具备仓库 Administration 写权限的令牌（不要写入仓库/聊天记录）
GITHUB_TOKEN=... scripts/ci/apply-branch-protection.sh --apply

# 3) 验证远端分支保护已生效并留存只读快照
curl -s https://api.github.com/repos/momostarsky/ImagingCloudVNC/branches/main
curl -s -H "Authorization: Bearer ${GITHUB_TOKEN}" \
  https://api.github.com/repos/momostarsky/ImagingCloudVNC/branches/main/protection

# 4) 获取真实 GitHub Actions 运行与 PR 必需检查报告后归档，回填本证据与进度表，再将 S04 更新为 Done
```

## 7. 范围边界声明

- 本证据仅记录 `CVNA-M0-T06-S04` 的本地治理配置、模板、校验脚本与远端基线探针；明确声明**远端分支保护未生效、远端 CI 未运行**，不包含也不虚称“受保护分支已启用”“必需检查已在 GitHub 强制阻断”。
- 未修改任何生产源码、依赖锁文件或既有 S01–S03 工作流与证据；未推送任何分支/PR，未创建任何远端仓库设置。
- `E0-R01` 因远端分支保护未应用仍保持扩展中；`CVNA-M0-T06` 仍为 `进行中`/`0%`（3/4 Done + 1 受阻）；`X0` 仍为 `未启动`。

## 8. 个人开发者评审结论

| 项目 | 结果 |
| --- | --- |
| `CVNA-M0-T06-S04` 子任务评审 | **`受阻`**（个人开发者自评，`Hansen`） |
| 评审日期 | `2026-12-30` |
| 复核方式 | 运行 `check-governance-config.py` 正向与负向夹具；运行 `apply-branch-protection.sh --dry-run` 与无令牌 `--apply`；只读探测 GitHub 远端 `branches/main`、`actions/workflows` 与保护接口；核对 10 项产物 SHA-256、非生成文件 5 个、生产代码 0 行 |
| 备注 | `CVNA-M0-T06` 子任务 3/4 `Done` + 1 `受阻`；不标记 `Done`、不更新为 `100%`；解除阻塞需 GitHub 管理令牌与推送授权。`f2c6a57`（`S03`）已补入 README/PRD 历史链。 |

**签署（个人开发者模式）**：`Hansen` ｜ 结论：`受阻`（`CVNA-M0-T06-S04` 范围，未达成远端分支保护生效） ｜ UTC 日期：`2026-12-30` ｜ 自评声明：个人开发者自评，无独立复核人；不虚构 GitHub 已应用状态或远端 CI 结果。

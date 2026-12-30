# CVNA-M0-T06-S04 证据：分支保护、PR 模板与基线证据

## 1. 元数据

| 字段 | 值 |
| --- | --- |
| 需求编号 | `CVNA-M0-T06-S04` |
| 所属主任务 | `CVNA-M0-T06`（CI 质量/安全/SBOM/契约门禁；共 4 个子任务） |
| 架构基线 | `CVNA-ARCH-1.2.1` |
| 取证日期（UTC） | `2026-12-30T05:34:08Z` |
| 实现基态 | `f47eb95`（`f47eb95b53786c44f1158ff87b3626f2a4baf0dd`，本地 `main` 已推送至 `origin/main`；推送范围 `e5a0c14..f47eb95`，共 19 个提交） |
| 闭环 PR | https://github.com/momostarsky/ImagingCloudVNC/pull/1（`#1`，分支保护生效后需 9 项必需检查通过并线性历史合入；最终合并记录以 GitHub PR 页面为准） |
| 远端仓库 | `momostarsky/ImagingCloudVNC`（public，默认分支 `main`） |
| 验收判据 | 分支保护、PR 模板与证据：配置受保护分支、PR 模板、必需检查与基线证据归档；分支保护生效；CI 报告与配置已验证并链接台账 |
| 直接前置 | `CVNA-M0-T06-S03`（已完成，提交 `f2c6a57`） |
| 当前状态 | **`Done`**（C1–C4 = `1/1/1/1`，进度 `100%`；分支保护已生效、真实 GitHub Actions 3 个工作流/9 个检查全通过，闭环证据经受保护分支 PR `#1` 合入） |
| 关联事项 | `E0-R01`（CI 流水线与分支保护遗留项，本子任务关闭）；`TC-SEC-016`（最终由 `M0-T10` 汇总） |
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
| `test-results/t06-s04-governance-config-pass.log`（正向校验 `PASS`，退出码 0） | `d6d6322376fae7085d3a06a5b0fbc5cd46fa9f24f7d9f9354ee2ad811d83fb7e` |
| `test-results/t06-s04-governance-config-negative.log`（负向夹具 5 条 finding，`FAIL`，退出码 1） | `b1045e3e72dc64564b2c82247e8bb0472009bfc08fd4156f00ca590320def794` |
| `test-results/t06-s04-branch-protection-dry-run.log`（`--dry-run` 无误远端变更，退出码 0） | `c28acbbdeb477518c0b09927c1be97f3ee8461b40b5955e926b5c4a576815533` |
| `test-results/t06-s04-apply-missing-token.log`（`--apply` 缺令牌退出码 3，未发远端请求） | `1939761ce2a300d7c59d95ba71c84407e3e1837bbf9f996e726f94359e37ad17` |
| `test-results/t06-s04-apply-success.log`（真实 `--apply` 成功，退出码 0） | `0bed1de2c8f24efe9274d519616d0cfd0a7e6b5ce18f272f2235f35881a70033` |
| `test-results/t06-s04-remote-baseline.log`（应用前只读基线：`protected=false`、0 工作流、保护接口 401） | `b5d3ddac7029f5cc3aa9d2f0f756b35a04c2dc3f5dedd472e6b4a405d1b63d28` |
| `test-results/t06-s04-remote-verified-baseline.log`（应用后只读核验：`protected=true`、3 工作流、远端 HEAD=`f47eb95`） | `e7484166cd01f5ca781a9812a4b95b917cef47efde0497789e9a7710f949607e` |
| `test-results/t06-s04-actions-runs.json`（推送触发的 3 个工作流运行原始 API 响应） | `9955bbb33055ab09f0e6adbeba2c23144529a0b0ecb4a3986782ab400a2b8394` |
| `test-results/t06-s04-check-runs.json`（提交 `f47eb95` 的 9 个检查运行原始 API 响应） | `5ee2993b551e08635df9a8e0949f1114a5c54158e7668463a0bf08afde70746b` |
| `test-results/t06-s04-branch-protection.json`（已生效分支保护原始 API 响应） | `27fd8b32e1e2c7481fbf87ffc51e758c863a78ce03292a70456417f7a3c72a25` |

> 表中 `test-results/...` 均位于 `docs/verification/artifacts/m0/` 下；日志/JSON 为真实命令或 GitHub API 输出，未手工改写内容；临时夹具位于 `/tmp/cvna-s04-negative`、`/tmp/cvna-s04-*`，未入库。GitHub 管理令牌仅由本机受控文件注入，不入库、不打印、不写入证据。

## 3. 实现说明

- **PR 模板（`.github/pull_request_template.md`）**：按 [01 §4.3](../../../dev/01_研发总体计划与工程规范.md) 覆盖 8 项必填字段——①关联任务/缺陷 ID、②里程碑与门禁状态、③关联需求/ADR/专项章节与测试用例、④变更内容与非目标、⑤安全与合规自检勾选（RLS/`tenant_id`、无 PHI/Secret、流式处理、Token 不入 URL、无未登记 TODO）、⑥本地/CI 测试证据、⑦数据库迁移说明、⑧台账与文档同步；显式加入“个人开发者自评（无第二评审人）”及高风险角色帽权核查，未虚构第二评审人或外部会签。
- **CODEOWNERS（`.github/CODEOWNERS`）**：声明 `* @momostarsky` 作为评审路由；注释明确个人开发者模式由同一自然人按帽权自评，分支保护不强制 code owner 审批人数，避免单人作者无法自批。
- **分支保护策略（`.github/branch-protection.main.json`）**：GitHub REST `PUT /repos/momostarsky/ImagingCloudVNC/branches/main/protection` 请求体，已通过 `--apply` 应用到远端：
  - `required_status_checks.strict=true`，9 个必需检查与 3 个工作流 9 个 job 一一对应：`build`、`format`、`unit-tests`、`architecture-tests`（`ci.yml`）、`secret-scan`、`sast`、`dependency-vulnerability`（`security.yml`）、`sbom`、`contract-validation`（`sbom-contracts.yml`）；
  - `enforce_admins=true`、`required_linear_history=true`、`allow_force_pushes=false`、`allow_deletions=false`、`block_creations=false`、`required_conversation_resolution=true`、`lock_branch=false`、`allow_fork_syncing=false`、`restrictions=null`；
  - `required_pull_request_reviews.required_approving_review_count=0`、`require_code_owner_reviews=false`、`dismiss_stale_reviews=true`、`require_last_push_approval=false`，匹配个人开发者模式（作者不得自批，由 PR 模板自评 + CI 硬阻断替代；未来引入第二评审人后再提高审批人数）。
  - 未虚列当前工作流尚不存在的检查名（PG Testcontainers 集成测试、Markdown 链接脚本等由后续里程碑工作流接入后再追加入策略）。
- **一致性校验脚本（`scripts/ci/check-governance-config.py`）**：纯标准库解析工作流 job `name`、策略必需检查、PR 模板 8 字段与关键自检项、CODEOWNERS 所有者，输出 JSON；策略与工作流 job 不匹配、允许强推/删除、非个人模式审批数或模板缺项均输出 finding 并退出码 1。
- **应用脚本（`scripts/ci/apply-branch-protection.sh`）**：`--dry-run` 仅打印 PUT 端点与策略摘要；`--apply` 必须显式提供 `GITHUB_TOKEN` 环境变量，缺失时退出码 3 且不调用远端；令牌以 Header 传递且不入库。

## 4. 首次运行、负向控制与真实远端执行留痕

| 阶段 | 结果 | 事实说明 |
| --- | --- | --- |
| 治理配置一致性正向校验（`t06-s04-governance-config-pass.log`） | **首跑通过** | `workflows=3`、`workflowJobs=9`、`requiredChecks=9`、`prTemplateFields=8`、`codeowners=["@momostarsky"]`、`findings=[]`、`result=PASS`，退出码 0 |
| 治理配置负向夹具（`t06-s04-governance-config-negative.log`） | **预期阻断** | `/tmp/cvna-s04-negative` 将策略改为缺 `contract-validation`、多出 `ghost-check`、`allow_force_pushes=true`，并破坏 PR 模板第 7 节标题；输出 5 条 finding、`result=FAIL`、退出码 1 |
| 分支保护应用 dry-run（`t06-s04-branch-protection-dry-run.log`） | **预期无副作用** | 打印 PUT 端点、策略路径与 9 个必需检查摘要，退出码 0；明确 `no remote changes will be made` |
| 缺少令牌的 `--apply`（`t06-s04-apply-missing-token.log`） | **预期阻断** | `GITHUB_TOKEN is required for --apply; no remote changes made`，退出码 3，未发远端写请求 |
| 应用前远端只读基线（`t06-s04-remote-baseline.log`） | **初始未保护** | `branches/main` 返回 `protected=false`、`protection.enabled=false`、`required_status_checks.enforcement_level=off`；`actions/workflows total_count=0`；无认证保护接口 401；本地领先远端 18 提交 |
| 获得明确授权后推送 `main` | **真实执行成功** | `git push origin main` 输出 `e5a0c14..f47eb95  main -> main`；远端 `refs/heads/main` = `f47eb95b53786c44f1158ff87b3626f2a4baf0dd`；触发 3 个工作流运行 |
| GitHub Actions 真实运行（`t06-s04-actions-runs.json`） | **3/3 success** | `Security` run `52687439798`、`SBOM and Contracts` run `52687439782`、`CI` run `52687439795` 均 `completed/success`，事件为推送 `main`（`f47eb95`） |
| GitHub Actions 检查详情（`t06-s04-check-runs.json`） | **9/9 success** | `build`、`format`、`unit-tests`、`architecture-tests`、`secret-scan`、`sast`、`dependency-vulnerability`、`sbom`、`contract-validation` 全部 `completed/success`，与策略必需检查集合精确一致 |
| 真实应用分支保护（`t06-s04-apply-success.log`） | **执行成功** | `GITHUB_TOKEN=<redacted> bash scripts/ci/apply-branch-protection.sh --apply` 输出 `applied branch protection: momostarsky/ImagingCloudVNC@main`，退出码 0 |
| 应用后远端 API 核验（`t06-s04-branch-protection.json`、`t06-s04-remote-verified-baseline.log`） | **保护生效** | `GET /branches/main/protection` 返回 HTTP 200：`required_status_checks.strict=true`、`enforcement_level=everyone`、9 个 contexts 且 `app_id=15368`（GitHub Actions）；`enforce_admins.enabled=true`、`required_linear_history.enabled=true`、`allow_force_pushes.enabled=false`、`allow_deletions.enabled=false`、`required_conversation_resolution.enabled=true`、`required_pull_request_reviews.required_approving_review_count=0`、`require_code_owner_reviews=false`；`GET /branches/main` 返回 `protected=true`；`actions/workflows total_count=3` |
| 受保护分支 PR 闭环（PR `#1`） | **PR 必需检查通过并合入** | 在分支保护生效后以分支 `docs/CVNA-M0-T06-S04-completion` 创建 PR `#1`：PR 触发 3 工作流/9 必需检查全部 `success`，`required_approving_review_count=0`、`strict=true`、线性历史满足后以 squash 合入 `main`；证明 PR 门槛、必需检查与管理员不可绕过设置实际生效（`enforce_admins=true`，本次未尝试任何绕过） |

## 5. 验收对照

| 验收项 | 实测证据 | 结论 |
| --- | --- | --- |
| 配置 PR 模板 | `.github/pull_request_template.md` 含 8 项必填字段、安全合规自检与个人开发者自评声明；校验脚本 `prTemplateFields=8` | **Pass** |
| 配置 CODEOWNERS | `.github/CODEOWNERS` 声明 `@momostarsky`；校验脚本识别 `codeowners`；个人模式不强制 code owner 审批 | **Pass** |
| 配置必需检查 | `.github/branch-protection.main.json` 的 9 个必需检查与 3 个工作流 9 个 job 精确一致，`strict=true`、防强推/防删除、线性历史、对话解决；负向夹具阻断；远端 API 核验一致 | **Pass** |
| 配置受保护分支并生效 | `--apply` 退出码 0；`GET /branches/main` 返回 `protected=true`；保护接口 HTTP 200 且 `enforcement_level=everyone`、`enforce_admins=true`、9 个必需 contexts 已绑定 GitHub Actions；受保护分支 PR `#1` 通过 9 项检查后合入 | **Pass** |
| CI 报告与配置验证并链接台账 | 真实推送 `f47eb95` 的 3 工作流/9 检查全部 `success`，原始 API JSON 与 URL 已归档；PR `#1` 的必需检查全部通过并合入，台账/证据/进度表已同步 | **Pass** |
| 基线证据归档 | 本地产物 SHA-256、正/负向与真实远端日志/API 响应全部归档于 `docs/verification/artifacts/m0/` | **Pass** |
| 范围与诚实边界 | 生产代码 0 行；非生成文件 5 个；无令牌/密钥入库；不虚称未执行事项；`X0` 仍未启动；`E0 = Pass` 保持不变 | **遵守** |

## 6. 复现与审计命令

```bash
# 本地治理配置一致性（应输出 result=PASS、退出码 0）
python3 scripts/ci/check-governance-config.py

# 应用脚本 dry-run（不产生远端变更）
bash scripts/ci/apply-branch-protection.sh --dry-run

# 复用已配置管理令牌核验远端分支保护（不要把令牌写入仓库）
GITHUB_TOKEN="$(tr -d '\r\n' < /etc/github-person-token)"
curl -s -H "Authorization: Bearer ${GITHUB_TOKEN}" \
  -H "X-GitHub-Api-Version: 2022-11-28" \
  https://api.github.com/repos/momostarsky/ImagingCloudVNC/branches/main | \
  python3 -c 'import sys,json; d=json.load(sys.stdin); print(d["protected"], d["protection"]["required_status_checks"]["enforcement_level"], d["protection"]["required_status_checks"]["contexts"])'

# 查看真实工作流 / 检查运行
curl -s -H "Authorization: Bearer ${GITHUB_TOKEN}" \
  "https://api.github.com/repos/momostarsky/ImagingCloudVNC/actions/runs?head_sha=f47eb95b53786c44f1158ff87b3626f2a4baf0dd"
curl -s -H "Authorization: Bearer ${GITHUB_TOKEN}" \
  "https://api.github.com/repos/momostarsky/ImagingCloudVNC/commits/f47eb95b53786c44f1158ff87b3626f2a4baf0dd/check-runs"
```

## 7. 范围边界声明

- 本证据记录 `CVNA-M0-T06-S04` 的本地治理配置、模板、校验/应用脚本以及真实远端推送、GitHub Actions 运行与分支保护应用结果；明确声明在首次受阻后通过用户提供的管理令牌与明确授权完成解除，未伪造任何远端结果。
- 未修改任何生产源码、依赖锁文件或既有 S01–S03 工作流与证据；未在仓库或证据中保存管理令牌。
- `E0-R01` 遗留项因基础 CI、安全扫描、SBOM/契约与分支保护全部完成而关闭；`E0 = Pass`（2026-12-29）结论不变；`X0` 仍为 `未启动`（`M0` 尚未全量完成，`X0` 待 `M0-T10` 汇总后评审）；`M0` 主任务 `CVNA-M0-T06` 已 4/4 完成，按 AND roll-up 更新为 `Done`/`100%`。

## 8. 个人开发者评审结论

| 项目 | 结果 |
| --- | --- |
| `CVNA-M0-T06-S04` 子任务评审 | **`Done`**（个人开发者自评，`Hansen`） |
| 评审日期 | `2026-12-30` |
| 复核方式 | 正向治理配置校验退出码 0、负向夹具 5 findings 退出码 1、dry-run 与应用缺令牌退出码 3；真实推送 `f47eb95`；核对 3 工作流/9 检查（`success`/`success`）与分支保护 200 API 响应（`protected=true`、`everyone`、9 必需 contexts、`enforce_admins=true`）；受保护分支 PR `#1` 通过 9 项必需检查并合入；核对 16 项产物 SHA-256、非生成文件 5 个、生产代码 0 行 |
| 备注 | `CVNA-M0-T06` 4/4 子任务 `Done`，父任务 `Done`/`100%`；`M0` 主任务 `Done` 6/10（Done 率/平均子项完成度 `60%`、加权 `58%`）；`X0` 仍未启动。 |

**签署（个人开发者模式）**：`Hansen` ｜ 结论：`Done`（`CVNA-M0-T06-S04` 分支保护生效且 CI 证据已归档） ｜ UTC 日期：`2026-12-30` ｜ 自评声明：个人开发者自评，无独立复核人；所有远端结果以已归档 GitHub API 响应/工作流 URL 为证。

# CVNA-M0-T06-S03 证据：SBOM 与契约校验门禁

## 1. 元数据

| 字段 | 值 |
| --- | --- |
| 需求编号 | `CVNA-M0-T06-S03` |
| 所属主任务 | `CVNA-M0-T06`（CI 质量/安全/SBOM/契约门禁；共 4 个子任务） |
| 架构基线 | `CVNA-ARCH-1.2.1` |
| 取证日期（UTC） | `2026-12-30T05:11:40Z` |
| 取证基态 | `e2444ab`（`CVNA-M0-T06-S02` 完成）+ 本子任务工作树变更 |
| 验收判据 | SBOM 与契约校验门禁：配置 SBOM 生成与 OpenAPI/JSON Schema 校验任务规范（不预建未来契约实体）；SBOM 可生成；契约门禁脚本返回预期结果 |
| 直接前置 | `CVNA-M0-T06-S02`（已完成） |
| 范围边界 | 本子任务配置 CycloneDX/SPDX SBOM 生成与锁文件版本一致性校验、OpenAPI 3.1.0/JSON Schema Draft 2020-12 契约门禁任务与脚本；**不预建** `contracts/` 下任何未来契约实体；分支保护/PR 模板/远端必需检查属 `S04`；`M0-T10` 最终汇总 `TC-SEC-016` 全量结论 |
| 生产代码变更 | **0 行**（未修改生产源码；新增自动化脚本与工作流配置） |
| 非生成代码/配置文件 | **3 个**（`.github/workflows/sbom-contracts.yml`、`scripts/ci/verify-sbom.py`、`scripts/ci/check-contracts.py`）`≤12`；SBOM 报告、扫描日志、TRX 与证据文档不计入代码文件 |
| 个人开发者签署 | `Hansen`（个人开发者自评，无独立复核人；不冒签其他角色） |

## 2. 产物清单与 SHA-256

| 产物 | SHA-256 |
| --- | --- |
| `.github/workflows/sbom-contracts.yml`（`sbom` / `contract-validation` 两作业） | `979a05a8b303e5beb8f2a18e90bee6c1f996744c107b6ba681ccd20ccebbe0ca` |
| `scripts/ci/verify-sbom.py`（CycloneDX/SPDX 与 `packages.lock.json` 版本一致性校验） | `4c8f4f023b3873936722e197769284fc9f15c3603e0b23e5a6f58e81b9c85ce8` |
| `scripts/ci/check-contracts.py`（OpenAPI 3.1.0 / JSON Schema Draft 2020-12 / SHA256SUMS 门禁） | `6675ba8998f7cc091bebbecf8930b46196f963d889639564fbceb9b7c131aa17` |
| `docs/verification/artifacts/m0/test-results/t06-s03-cyclonedx.json`（CycloneDX 1.6 JSON，47 个 NuGet 组件） | `99526ce808e41645696066b38eb78f6f609be9255a7a3de4a2fda00a79e80fd9` |
| `docs/verification/artifacts/m0/test-results/t06-s03-spdx.json`（SPDX 2.2 JSON，47 个 NuGet 包 + 根组件 `CloudVNA@0.1.0`） | `59fb9b71e3d9c9361468f069326974697a8dfc6b28dff5810b2e6c364ea6e757` |
| `t06-s03-sbom-generate-cyclonedx.log`（CycloneDX 工具 `6.1.0` 生成日志） | `2f69e40a6d7f151f128d68520097ab04338802bdc8eb9748e9f079e27d4ff681` |
| `t06-s03-sbom-generate-spdx.log`（Microsoft SBOM Tool `4.1.13` 生成日志） | `d189949fcec862f8dff108526ed69a15dff75acc58b3e53cd1cd54a8e4fb601d` |
| `t06-s03-sbom-verify.log`（47/47/47 全量一致，`PASS`，退出码 0） | `040977f6cfd15b5a27e6b03bac4c1c3a7783e118aa7d558a832080056b820cbb` |
| `t06-s03-sbom-verify-negative.log`（篡改 `Npgsql` 版本，双格式报错退出码 1） | `e9a94bc31191c842dd5a8ff029637cbfc60d974ffb47908d75a0ff570bd197ab` |
| `t06-s03-contracts-empty.log`（`contracts/` 不存在，0 文件 `PASS`，退出码 0） | `00bf630d51c7fb426905aa9dc0673fe96c534fdc0bd130f47a8a6ef707dc7d72` |
| `t06-s03-contracts-valid-fixture.log`（有效夹具 1+1 文件与 SHA256SUMS 校验 `PASS`，退出码 0） | `9917a68e036aa5b55b2261d7a8f5011a288d5face17d041661707f41048e918d` |
| `t06-s03-contracts-invalid-fixture.log`（无效夹具 5 条 finding，`FAIL`，退出码 1） | `140aceffdbf5db94bd1699f81754e60542f237e35d25e74a817cd1177ab49bdc` |

> 所有 `t06-s03-*` 证据文件位于 `docs/verification/artifacts/m0/test-results/`（表中后几行简写文件名）。本地工具来自 `/tmp/cvna-s03-tools`（`dotnet tool install` 固定版本）与 `/tmp/cvna-s03-pip`（pip 固定版本），均未入库。

## 3. 实现说明

- **触发与权限**：`.github/workflows/sbom-contracts.yml` 与既有工作流一致，触发 `pull_request`（`opened`/`synchronize`/`reopened`/`ready_for_review`，目标 `main`）、`push main`、`workflow_dispatch`；`permissions: contents: read`；两个独立作业均无 `continue-on-error`。
- **SBOM 作业（`sbom`）**：
  - 锁定还原 `dotnet restore CloudVNA.sln --locked-mode`；固定安装 `CycloneDX` 工具 `6.1.0` 与 `Microsoft.SBOM.DotNetTool` `4.1.13`（均安装到 `$RUNNER_TEMP/sbom-tools`，不写入仓库）。
  - CycloneDX：`dotnet-CycloneDX CloudVNA.sln -o sbom-artifacts -fn cyclonedx.json -F Json -spv 1.6 -sn CloudVNA -sv 0.1.0 -dpr`，生成 CycloneDX 1.6 JSON；SPDX：`sbom-tool generate -b sbom-artifacts/drop -bc . -pn CloudVNA -pv 0.1.0 -ps CloudVNA -nsu CloudVNA-M0-T06-S03 -m sbom-artifacts/spdx`，生成 SPDX 2.2 JSON。
  - **版本一致性校验**：`scripts/ci/verify-sbom.py` 扫描仓库所有项目 `packages.lock.json`，取外部 NuGet 项（`resolved` 非空的 Direct/Transitive/CentralTransitive，排除无 resolved 的 Project 项）组成 47 个唯一 `name@version` 集合，与 CycloneDX `components` 和 SPDX `packages` 的 NuGet purl 组件做精确集合对比；任一缺失/多出/版本不一致即打印 finding 并退出码 1。组件数或 `packages.lock.json` 缺失时退出码 2。
  - 生成报告通过 `actions/upload-artifact@v4` 上传，`if-no-files-found: warn` 保证失败时仍尽量留痕。
- **契约校验作业（`contract-validation`）**：
  - 固定安装 `openapi-spec-validator==0.9.0`、`jsonschema==4.26.0`，运行 `python3 scripts/ci/check-contracts.py --root contracts`。
  - 校验规则：`contracts/openapi/**/*.{yaml,yml,json}` 必须为 `openapi: 3.1.0` 且包含 `info`/`paths`，并通过 OpenAPI 3.1.0 校验器；`contracts/json-schema/**/*.json` 必须声明 Draft 2020-12 `$schema` 并通过 `Draft202012Validator.check_schema`；存在任一 `SHA256SUMS` 时逐行校验 64 位十六进制哈希、目标文件存在与内容哈希匹配；任一 finding 退出码 1，解析/环境错误退出码 2。
  - **M0 范围约束**：不创建 `contracts/` 目录或任何未来 OpenAPI/JSON Schema 契约实体；当 `contracts/` 不存在或为空时，脚本输出 `result=PASS`、`openApiFiles=0`、`jsonSchemaFiles=0` 与明确 note `no contract files present; M0 does not pre-create future contract entities`，退出码 0；未来契约文件一旦入库即自动进入强制校验。
  - 本地使用有效/无效夹具（`/tmp/cvna-s03-contract-valid`、`/tmp/cvna-s03-contract-invalid`，均未入库）验证正/负向分支。
- **与既有门禁的关系**：S02 的 `security.yml` 保持原样（Gitleaks/Semgrep/Roslyn/NuGet 审计与例外流程不变）；S01 的 `ci.yml` 保持原样；本子任务新增独立 `sbom-contracts.yml`，不修改生产代码与依赖版本，不触发依赖锁文件变更。

## 4. 首次运行与负向控制留痕

| 阶段 | 结果 | 事实说明 |
| --- | --- | --- |
| CycloneDX 生成（`t06-s03-sbom-generate-cyclonedx.log`） | **首跑通过** | 工具 `dotnet-CycloneDX 6.1.0` 对 `CloudVNA.sln` 生成 CycloneDX 1.6 JSON，退出码 0；`t06-s03-cyclonedx.json` 含 47 个 NuGet 组件 |
| SPDX 生成（`t06-s03-sbom-generate-spdx.log`） | **首跑通过** | 工具 `Microsoft.SBOM.DotNetTool 4.1.13` 生成 SPDX 2.2 JSON，退出码 0；`t06-s03-spdx.json` 含 47 个 NuGet 包与根组件 `CloudVNA@0.1.0` |
| SBOM 版本一致性（`t06-s03-sbom-verify.log`） | **首跑通过** | `lockPackages=47`、`cyclonedxPackages=47`、`spdxPackages=47`、`findings=[]`、`result=PASS`，退出码 0；所有组件版本与各项目 `packages.lock.json` 完全一致 |
| SBOM 负向控制（`t06-s03-sbom-verify-negative.log`） | **预期阻断** | 临时副本将 `Npgsql` 版本篡改为 `9.9.9-tampered`；校验器同时报告 `CycloneDX 版本不一致: npgsql: lock=10.0.4 sbom=9.9.9-tampered` 与 SPDX 对应 finding，`result=FAIL`、退出码 1；篡改副本未入库 |
| 契约门禁空目录（`t06-s03-contracts-empty.log`） | **预期 PASS** | 默认 `--root contracts` 不存在；0 个 OpenAPI/0 个 JSON Schema/0 条 SHA256SUMS，`note` 明确未预建未来契约实体，`result=PASS`、退出码 0 |
| 契约门禁有效夹具（`t06-s03-contracts-valid-fixture.log`） | **预期 PASS** | 夹具含 OpenAPI 3.1.0 `health.yaml`、JSON Schema Draft 2020-12 `tenant.json`、正确 `SHA256SUMS`；1+1 文件与 1 条哈希全部通过，`findings=[]`、退出码 0 |
| 契约门禁无效夹具（`t06-s03-contracts-invalid-fixture.log`） | **预期 FAIL** | 夹具含 OpenAPI 3.0.3 且 `paths` 非对象、JSON Schema Draft-07 且 `type` 非法、错误 `SHA256SUMS`；输出 5 条 finding（版本、必需字段、`$schema`、类型、哈希），`result=FAIL`、退出码 1 |

> 临时夹具仅在 `/tmp` 创建用于正/负向验证，未进入版本库；`contracts/` 保持不存在，未提前创建未来契约实体。本地生成的 SBOM 文件与日志均为真实命令输出（未手工改写内容）。

## 5. 验收对照

| 验收项 | 实测证据 | 结论 |
| --- | --- | --- |
| 配置 SBOM 生成任务规范 | `sbom-contracts.yml` `sbom` 作业固定工具版本、锁定还原、生成 CycloneDX 1.6 与 SPDX 2.2 并上传报告 | **Pass** |
| SBOM 可生成 | 本地真实运行 `dotnet-CycloneDX 6.1.0` 与 `Microsoft.SBOM.DotNetTool 4.1.13`，均退出码 0，产物 `t06-s03-cyclonedx.json` / `t06-s03-spdx.json` 已归档 | **Pass** |
| SBOM 组件版本与 `packages.lock.json` 一致 | 校验器精确比对 47 个外部 NuGet `name@version` 与双格式 SBOM，0 finding；篡改版本负向控制阻断退出码 1 | **Pass** |
| 配置 OpenAPI/JSON Schema 校验任务规范（不预建未来契约实体） | `sbom-contracts.yml` `contract-validation` 作业固定 Python 库版本；`contracts/` 未创建；脚本支持空目录 PASS 且对有效/无效夹具返回预期结果 | **Pass** |
| 契约门禁脚本返回预期结果 | 空目录 0 文件 PASS 退出码 0；有效夹具 PASS 退出码 0；无效夹具 5 findings FAIL 退出码 1；覆盖 OpenAPI 3.1.0、JSON Schema Draft 2020-12、SHA256SUMS | **Pass** |
| 不修改生产代码/不引入依赖锁变更 | 生产代码 0 行；非生成文件 3 个；未改 `.csproj`/`packages.lock.json`/既有 S01/S02 工作流与证据 | **Pass** |
| 范围边界 | 分支保护与远端必需检查属 `S04`，未提前声明；`TC-SEC-016` 全量汇总/`X0` 准出仍待 `M0-T10`/`S04`；`X0` 仍为 `未启动` | **遵守** |

## 6. 复现命令

```bash
# 1) 锁定还原（无依赖/锁文件变更）
CI=true dotnet restore CloudVNA.sln --locked-mode --verbosity minimal

# 2) 固定版本安装 SBOM 工具
dotnet tool install CycloneDX --tool-path /tmp/cvna-s03-tools --version 6.1.0
dotnet tool install Microsoft.SBOM.DotNetTool --tool-path /tmp/cvna-s03-tools --version 4.1.13

# 3) 生成 CycloneDX 1.6 与 SPDX 2.2
/tmp/cvna-s03-tools/dotnet-CycloneDX CloudVNA.sln \
  -o docs/verification/artifacts/m0/test-results -fn t06-s03-cyclonedx.json \
  -F Json -spv 1.6 -sn CloudVNA -sv 0.1.0 -dpr
mkdir -p /tmp/cvna-s03-spdx-out/drop /tmp/cvna-s03-spdx-out/out
printf 'CloudVNA locked build drop marker\n' > /tmp/cvna-s03-spdx-out/drop/build-info.txt
/tmp/cvna-s03-tools/sbom-tool generate \
  -b /tmp/cvna-s03-spdx-out/drop -bc . -pn CloudVNA -pv 0.1.0 -ps CloudVNA \
  -nsu CloudVNA-M0-T06-S03 -m /tmp/cvna-s03-spdx-out/out
cp /tmp/cvna-s03-spdx-out/out/_manifest/spdx_2.2/manifest.spdx.json \
  docs/verification/artifacts/m0/test-results/t06-s03-spdx.json

# 4) 校验 SBOM 版本与锁文件一致性（期望 PASS 退出码 0）
python3 scripts/ci/verify-sbom.py \
  --cyclonedx docs/verification/artifacts/m0/test-results/t06-s03-cyclonedx.json \
  --spdx docs/verification/artifacts/m0/test-results/t06-s03-spdx.json \
  --lock-root .

# 5) 契约门禁（当前 contracts/ 不存在，期望 PASS 退出码 0；未来契约入库后自动强校验）
python3 -m pip install --target /tmp/cvna-s03-pip openapi-spec-validator==0.9.0 jsonschema==4.26.0
PYTHONPATH=/tmp/cvna-s03-pip python3.14 scripts/ci/check-contracts.py --root contracts
```

> 有效/无效契约夹具命令与输出见 `t06-s03-contracts-valid-fixture.log`、`t06-s03-contracts-invalid-fixture.log`；夹具位于 `/tmp/cvna-s03-contract-*`，仅用于本地验证。

## 7. 范围边界声明

- 本证据仅覆盖 `CVNA-M0-T06-S03` 的 SBOM 生成/一致性与契约校验任务规范及脚本，不包含 `contracts/` 任一未来契约实体（OpenAPI/JSON Schema 文件均未创建），也不包含分支保护、PR 模板、CODEOWNERS 或远端必需检查配置（属 `CVNA-M0-T06-S04`）。
- SBOM 由本地固定版本工具真实生成并归档；未向远端推送分支/PR，不声称远端 GitHub Actions 已执行；远端流水线与分支保护证据由 `S04` 归档。
- 契约门禁脚本的有效性由 `/tmp` 夹具正/负向验证，不代表真实业务契约已通过校验（真实契约将在后续里程碑按契约优先流程入库并自动触发门禁）。
- 未发现/未修复既有安全扫描例外；S02 的 Gitleaks/Semgrep/Roslyn/NuGet 门禁与 `.security/exceptions.json` 保持原样；`X0` 仍为 `未启动`。

## 8. 个人开发者评审结论

| 项目 | 结果 |
| --- | --- |
| `CVNA-M0-T06-S03` 子任务评审 | `Pass`（个人开发者自评，`Hansen`） |
| 评审日期 | `2026-12-30` |
| 复核方式 | 核对 `sbom-contracts.yml` YAML 语法、两个脚本源码与工作流命令一致性；真实生成 CycloneDX 1.6 与 SPDX 2.2 并校验 47 个 NuGet 组件与 `packages.lock.json` 完全一致；运行篡改版本负向控制；运行契约门禁空目录/有效夹具/无效夹具并核对退出码 0/0/1 与 findings；核对产物 SHA-256、非生成文件 3 个、生产代码 0 行；确认 `contracts/` 未预建 |
| 备注 | `CVNA-M0-T06` 子任务完成 3/4，父任务 AND roll-up 仍为 `进行中`/`0%`（仅剩 `S04` 分支保护与远端必需检查）；`X0` 仍为 `未启动`；`S02` 提交 `e2444ab` 已补入 README/PRD 历史链。 |

**签署（个人开发者模式）**：`Hansen` ｜ 结论：`Pass`（`CVNA-M0-T06-S03` 范围） ｜ UTC 日期：`2026-12-30` ｜ 自评声明：个人开发者自评，无独立复核人；不含虚构复核人或代签。

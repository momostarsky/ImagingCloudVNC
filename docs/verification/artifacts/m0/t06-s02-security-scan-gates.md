# CVNA-M0-T06-S02 证据：CI 安全扫描与依赖漏洞/密钥门禁

## 1. 元数据

| 字段 | 值 |
| --- | --- |
| 需求编号 | `CVNA-M0-T06-S02` |
| 所属主任务 | `CVNA-M0-T06`（CI 质量/安全/SBOM/契约门禁；共 4 个子任务） |
| 架构基线 | `CVNA-ARCH-1.2.1` |
| 取证日期（UTC） | `2026-12-30T04:50:01Z` |
| 取证基态 | `a1ab8ef`（`CVNA-M0-T06-S01` 完成）+ 本子任务工作树变更 |
| 验收判据 | 安全扫描与依赖门禁接入：TC-SEC-016 自检通过；故意引入密钥或漏洞时被阻断 |
| 直接前置 | `CVNA-M0-T06-S01`（已完成） |
| 范围边界 | 本子任务负责 SAST、密钥扫描、依赖漏洞扫描、阻断阈值与例外流程；`TC-SEC-016` 的 SBOM（CycloneDX/SPDX）与契约门禁属 `S03`，分支保护/PR 模板属 `S04`；本文件只声明 `S02` 范围自检通过，不提前声明全量 `TC-SEC-016` 或 `X0` 已关闭 |
| 生产代码变更 | **3 行新增**（`OutboxDispatcher.cs` 1 行 `using` + 2 行定向 `SuppressMessage`）；修改生产文件 1/1，仍 `≤300` 行 |
| 非生成代码/配置文件 | **7 个**（`security.yml`、`.gitleaks.toml`、`.semgrep/security.yml`、`.security/exceptions.json`、`evaluate-security-findings.py`、`tests/.editorconfig`、`OutboxDispatcher.cs`）`≤12`；证据文档、日志、报告、TRX 不计入代码文件 |
| 个人开发者签署 | `Hansen`（个人开发者自评，无独立复核人；不冒签其他角色） |

## 2. 产物清单与 SHA-256

| 产物 | SHA-256 |
| --- | --- |
| `.github/workflows/security.yml`（secret-scan / sast / dependency-vulnerability 3 作业） | `e7c9d9f018f5b8f073e6af60bc3ca1a6c4e997d25534fb622529691b83691d19` |
| `.gitleaks.toml`（继承 Gitleaks 默认规则，无路径/正则白名单） | `c8130d32a7b8a4f1fc50890ac62edccf459c56094553776850fd4af379db09e8` |
| `.semgrep/security.yml`（3 条 C# 安全规则） | `85dcd87291d0c6bf5144a4dd1e3f037386fe680a250413ef8def4b7d433e26f1` |
| `.security/exceptions.json`（例外台账，当前为空） | `af779c1dea4c6b472330c33e22f55b6e880c3973478e0a3639ed3e4a9fa62ac4` |
| `scripts/ci/evaluate-security-findings.py`（统一阈值/例外评估器） | `8103bef242fd62e63a5b6363101dff56d0db4e857e099700ce907341b60ce449` |
| `tests/.editorconfig`（仅对 tests 关闭 CA2100/CA5394 的理由登记） | `a1db5bdaeacee05147e61afc2eea5441377158e7ee96e2b82c66eac7fdeb17f2` |
| `src/infrastructure/CloudVNA.Infrastructure/Persistence/Events/OutboxDispatcher.cs`（CA2100 定向抑制） | `516c508ffabd50030cd0bdf7025faea485ba35e967945bd33808c45233d03646` |
| `docs/verification/artifacts/m0/test-results/t06-s02-gitleaks-clean.json`（密钥基线报告 `[]`） | `37517e5f3dc66819f61f5a7bb8ace1921282415f10551d2defa5c3eb0985b570` |
| `t06-s02-gitleaks-clean.log`（基线无泄漏 + 评估 PASS） | `8350acc5a18a41036468ec848b4835bc5f3fb0689a357df54a5b02f33721fa6b` |
| `t06-s02-gitleaks-negative.json`（合成密钥命中且已脱敏） | `1437f44f97af9bafcfe5dcf38294b2098bd18e596d03ed547158de546c0d07da` |
| `t06-s02-gitleaks-negative.log`（`private-key` 阻断退出码 1） | `c2a9cbbc4cefbde0804b991624102dadeceffdf8a508d67b8112290655f1d323` |
| `t06-s02-exception-flow.log`（Gitleaks 有效例外 PASS / 过期例外阻断） | `7b0f8f7ec3a919de9577fe86e0a66c1aa498f12c183b65432a0803abc7703865` |
| `t06-s02-semgrep-clean.json`（Semgrep 基线 0 发现） | `1a51107d13c50c9424d90aaf2a039585c182f7f90110631e66802de4e9be458f` |
| `t06-s02-semgrep-clean.log`（3 规则 / 45 文件 / 0 发现 + PASS） | `8d501a494c6e0c8d9a9f2d3f68d223c09b726c8b5cd7d6071d31e8264d421015` |
| `t06-s02-semgrep-negative.json`（MD5 负向控制命中） | `e27f86107297f612dad76b750bbc3349093dfb5414195a96ff296fd6725a11a9` |
| `t06-s02-semgrep-negative.log`（Semgrep 1 发现 / 评估退出码 1） | `ee6f523b9bc066d531f1168eb36c1d7cb1efc2842ddb964c1817aa8d3e15b8b3` |
| `t06-s02-sast-clean.log`（Roslyn 安全分析器 0 Warning / 0 Error） | `b1129aea90cc883b7a592a078cd04633dbbfdaf423ee4c33c4f66aa271da90ba` |
| `t06-s02-sast-negative.log`（CA5394/CA5351 负向控制构建失败） | `de9b23ec0874618ba3a437bf59c05c82110c105ba40e177f79c455d22fbca16b` |
| `t06-s02-nuget-vulnerabilities.json`（解决方案依赖漏洞基线） | `61c9e5146eae73ae3f2b7a87ace9773075ac4b358159d9a877e994d477d3863d` |
| `t06-s02-nuget-clean.log`（0 发现 + PASS） | `2594f6bb5e2dff610852fb1acceb6cdf5f4a360255d2fb11cedd4959aac36a7e` |
| `t06-s02-nuget-negative.json`（`Newtonsoft.Json 12.0.1` 漏洞报告） | `ee80a43f9de0e679d7d00f06616674c0b862fc05a1da8f4389fbf6bd6b559ddf` |
| `t06-s02-nuget-negative.log`（GHSA-5crp-9r3c-p9vr High 阻断退出码 1） | `3a07d4470a1e2fbd2a4839b3a8ba0851f47490088dfe9dec1596984fa6b1a12a` |
| `t06-s02-nuget-exception-flow.log`（NuGet 有效例外 PASS / 过期阻断） | `e58c282f779f1c624d7cbf06ad8776aabffedd4aed9be6ed57d3e3fde4f7c030` |
| `t06-s02-cpm-bypass-negative.log`（显式 Version 触发 `NU1008`，退出码 1） | `c3cb5f1acff1fa17c6018cdb8e2fabdac941fc51678d5ebad037a53c4fbc0a52` |
| `t06-s02-format.log`（格式门禁退出码 0） | `b3b8afc8f43b34d4a123a621658642be629571c160f0fbe2372ee060ddd7b3f0` |
| `t06-s02-build.log`（Release 构建 0 Warning / 0 Error；本地沙箱参数见 §3） | `6276d13f1097f5e35cb2725411ca50f9194fdf5a95e58eac6ca8ffd4f099bf0b` |
| `t06-s02-unit-tests.log` / `.trx`（3/3 通过） | `c4fad1c0b6ae708c04696ced6980c1d2f4eef0195e53229f3594654ff7798ac0` / `deeb03fd5ee1a1def53af04700e506e7763dffb965786c579f88f1793fae09f8` |
| `t06-s02-architecture-tests.log` / `.trx`（48/48 通过） | `30af65ca8ec16c6f4ba73d5fc9e61ad805677be6603870582f86b076091a90f1` / `02f2ae1a62f01b1a0c91ff6e03b36087261e95ee2db77aba51be8e1c69ae742a` |
| `t06-s02-integration-regression.log` / `.trx`（38/38 通过） | `a462370f701231d51e7c48a79c5d6912ab4c197d1f1db8fad386035afef384a2` / `fbb28c7dd74aa30e6fb26fa98e7ef0779b43ad20605c838654c2567a8b191da1` |

> 以上路径除本表前 7 行外均位于 `docs/verification/artifacts/m0/test-results/`（表中简写文件名）。本地 Gitleaks 由源码构建 `v8.30.1`；CI 下载官方 release 二进制并用校验和固定；本地 Semgrep 由 pip 安装 `1.190.0`；Roslyn 分析器来自 `global.json` 锁定的 .NET SDK `10.0.405`。

## 3. 实现说明

- **触发与权限**：`.github/workflows/security.yml` 与既有 `ci.yml` 一致，触发 `pull_request`（`opened`/`synchronize`/`reopened`/`ready_for_review`，目标 `main`）、`push main`、`workflow_dispatch`；`permissions: contents: read`；并发组取消旧运行；三个独立作业均为阻断式，无 `continue-on-error`。
- **密钥扫描（`secret-scan`）**：下载固定 `gitleaks_8.30.1_linux_x64.tar.gz`，执行 `sha256sum -c` 校验 `551f6fc83ea457d62a0d98237cbad105af8d557003051f41f3e7ca7b3f2470eb`；以仓库 `.gitleaks.toml`（`[extend] useDefault = true`，未配置任何 path/regex allowlist）扫描 `dir .`，报告 JSON 经 `evaluate-security-findings.py --tool gitleaks` 评估。**阈值：任意未豁免发现即阻断**。
- **SAST（`sast`）**：
  - **Semgrep `1.190.0`（pip 固定版本）**加载仓库规则 `.semgrep/security.yml`：C# SQL 字符串拼接构造 `NpgsqlCommand`、`BinaryFormatter` 反序列化、MD5/SHA1 弱散列；`ERROR` 级发现经评估器阻断。当前仅运行仓库内 3 条规则，未使用或声称运行 Semgrep 官方 registry/CodeQL。
  - **Roslyn 安全分析器**：`dotnet build CloudVNA.sln -c Release --no-restore -p:AnalysisModeSecurity=All -p:TreatWarningsAsErrors=true -p:ContinuousIntegrationBuild=true`，任何安全分析器警告即错误。
  - **发现处理**：启用后既有生产代码命中 `CA2100`（`OutboxDispatcher.ExecuteAsync` 将本类内部常量 SQL 赋给 `NpgsqlCommand.CommandText`，所有外部值均走 `NpgsqlParameter`），已在该方法添加带理由的定向 `[SuppressMessage]`；测试夹具中 `Random`（CA5394）与动态 SQL（CA2100）仅用于确定性测试隔离，已在 `tests/.editorconfig` 中限定于 `tests/**/*.cs` 并登记理由。未对生产全局关闭任何安全规则。
- **依赖漏洞与 CPM（`dependency-vulnerability`）**：先执行 `dotnet restore CloudVNA.sln --locked-mode`（锁定模式与 CPM 违规如 `NU1008` 直接使作业失败），再执行 `dotnet list CloudVNA.sln package --vulnerable --include-transitive --format json`，经评估器按 **`High,Critical` 阻断**、其余严重级别仅报告。扫描范围包含直接与传递依赖；本仓当前 0 漏洞（含传递依赖）。
- **阻断阈值与例外流程**：
  - 例外登记文件 `.security/exceptions.json`，`schemaVersion=1`，每条必须含 `tool`（`gitleaks`/`semgrep`/`nuget`）、`rule`、`subject`、`reason`、`owner`、`approvedBy`、`approvedOn`、`expiresOn`；`subject` 对 gitleaks 为 `Fingerprint`、对 nuget 为 `包ID@解析版本`、对 semgrep 为 `路径:行号`；`rule` 对 nuget 为 advisory URL。
  - 匹配规则必须 `tool+rule+subject` 精确匹配才豁免；缺失字段、非法日期、任意条目 `expiresOn < 当前日期`（即使无对应发现）均使评估器退出码 2 阻断；未匹配发现按阈值阻断。豁免不隐藏原始扫描报告，评估输出保留 `excepted` 与 `exceptionExpiresOn` 审计信息。
  - 当前 `.security/exceptions.json` 为空数组（0 条例外）；个人开发者模式下 `owner`/`approvedBy` 均登记为 `Hansen`，例外到期前必须复核，过期由脚本自动阻断。
- **本地与 CI 执行环境差异**：本地沙箱对重新链接 Host apphost 所需的 `memfd_create` 限制导致 `CreateAppHost` 失败，因此本地构建/测试命令附加 `-p:UseAppHost=false`（不影响编译、分析器、测试程序集与 NuGet 审计；`security.yml`/`ci.yml` 在 GitHub Linux runner 不设置该参数）。本地 Gitleaks 为 `go install github.com/zricethezav/gitleaks/v8@v8.30.1` 源码构建（版本 v8.30.1），CI 使用官方 release 校验和固定二进制；二者规则引擎同版本。
- **既有 S01 记录回填**：`docs/README.md` 与 PRD 的 Git 历史链补入 `a1ab8ef`（S01 基础 CI 流水线），当前 S02 提交哈希在提交后由下一任务/文档同步时自然成为历史。

## 4. 首次运行与负向控制留痕

| 阶段 | 结果 | 事实说明 |
| --- | --- | --- |
| 密钥扫描基线（`t06-s02-gitleaks-clean.log`） | **首跑通过** | 扫描约 18.76 MB，`no leaks found`；评估器 `totalFindings=0`、`result=PASS` 退出码 0 |
| Semgrep 基线（`t06-s02-semgrep-clean.log`） | **首跑通过** | 3 条规则扫描 45 个 C# 文件，0 发现；评估器 PASS 退出码 0 |
| Roslyn 安全分析器基线（`t06-s02-sast-clean.log`） | **首跑通过** | 全解决方案 `AnalysisModeSecurity=All` + `TreatWarningsAsErrors=true`，0 Warning / 0 Error，退出码 0 |
| NuGet 依赖漏洞基线（`t06-s02-nuget-clean.log`） | **首跑通过** | 锁定还原后目录/传递依赖审计 0 发现；评估器 PASS 退出码 0 |
| 负向控制①：合成假凭据（`t06-s02-gitleaks-negative.log`） | **预期阻断** | 临时文件放置合成的 `GITHUB_TOKEN` 与假 RSA 私钥（非真实凭据；扫描后已删除）；Gitleaks 命中 `private-key`（报告脱敏为 `REDACTED`），评估器退出码 1（`blockingFindings=1`） |
| 例外流程①：Gitleaks 有效/过期例外（`t06-s02-exception-flow.log`） | 有效 PASS / 过期阻断 | 临时例外精确匹配 `private-key` 指纹且未过期时 `exceptedFindings=1`、退出码 0；`--today 2027-01-01` 时 `SECURITY_GATE_ERROR: 例外已过期`、退出码 2 |
| 负向控制②：隔离依赖夹具（`t06-s02-nuget-negative.log`） | **预期阻断** | `/tmp/cvna-sec-vuln-fixture` 引用 `Newtonsoft.Json 12.0.1`，`dotnet list` 报告 `High` 漏洞 `GHSA-5crp-9r3c-p9vr`；评估器按 High/Critical 阈值退出码 1（`blockingFindings=1`） |
| 例外流程②：NuGet 有效/过期例外（`t06-s02-nuget-exception-flow.log`） | 有效 PASS / 过期阻断 | 临时例外精确匹配该 advisory 与 `Newtonsoft.Json@12.0.1` 时退出码 0；`--today 2027-01-16` 时过期报错退出码 2 |
| 负向控制③：绕过 CPM（`t06-s02-cpm-bypass-negative.log`） | **预期阻断** | 临时 csproj 在 `PackageReference` 上显式写 `Version="13.0.3"`，`dotnet restore` 报 `NU1008` 并返回退出码 1；临时夹具已删除 |
| 负向控制④：SAST 夹具（`t06-s02-semgrep-negative.log` / `t06-s02-sast-negative.log`） | **预期阻断** | 临时生产目录文件包含 `new Random()` 与 `MD5.Create()`；Semgrep 命中 `weak-hash` 1 条且评估器退出码 1；Roslyn 报 `CA5394`/`CA5351` 错误且构建退出码 1；临时文件已删除 |
| 负向控制后洁净复跑（`semgrep-clean` / `sast-clean`） | 通过 | 删除夹具后 Semgrep 0 发现、Roslyn 0 Warning / 0 Error 恢复全绿 |
| 回归：格式/Release 构建/单测/架构/集成 | 全部通过 | `dotnet format --verify-no-changes` 退出码 0；Release 构建 0 Warning/0 Error；单元测试 3/3、架构 48/48、真实 PostgreSQL 集成回归 38/38（TRX 计数一致） |

> 临时负向夹具均未进入最终版本库；合成密钥与临时例外仅用于本地验证，`.security/exceptions.json` 保持空台账。

## 5. 验收对照（含 TC-SEC-016 预演）

| 验收项 | 实测证据 | 结论 |
| --- | --- | --- |
| 接入 SAST | `security.yml` `sast` 作业运行 Semgrep 1.190.0（3 条仓库规则）+ Roslyn 安全分析器；基线与夹具负向均留痕 | **Pass** |
| 接入依赖漏洞扫描 | `security.yml` `dependency-vulnerability` 作业锁定还原 + `dotnet list package --vulnerable --include-transitive --format json`；基线 0 发现 | **Pass** |
| 接入密钥扫描 | `security.yml` `secret-scan` 作业固定 Gitleaks v8.30.1 + 校验和 + `.gitleaks.toml`；基线 clean | **Pass** |
| 阻断阈值与例外流程 | 评估器实现 Gitleaks 任意阻断、Semgrep ERROR 阻断、NuGet High/Critical 阻断；缺字段/过期自动阻断；有效/过期例外双向验证留痕 | **Pass** |
| TC-SEC-016 ①：合成假私钥/AccessKey 格式串 | 合成假凭据测试块被 Gitleaks 检出 `private-key`，评估器阻断退出码 1；夹具已删除、报告脱敏；无真实凭据 | **Pass（样本阻断；CI 任意发现即阻断）** |
| TC-SEC-016 ②：已知高危/Critical CVE 测试包（隔离验证） | 隔离夹具 `Newtonsoft.Json 12.0.1` 命中 `High` 漏洞 `GHSA-5crp-9r3c-p9vr`，评估器 High/Critical 阈值阻断退出码 1；有效例外可由流程放行、过期即阻断；未使用真实漏洞包污染仓库 | **Pass（High 实测；Critical 与 High 同阈值阻断）** |
| TC-SEC-016 ③：未声明版本直接写 `.csproj` 绕过 CPM | 临时 csproj 显式 `Version` 还原报 `NU1008`、退出码 1 | **Pass** |
| TC-SEC-016 SBOM / 组件版本一致 / 契约门禁 | 属 `CVNA-M0-T06-S03`，本子任务未提前实现或声明；`M0-T10` 最终汇总 `TC-SEC-016` 全量结论 | **不在 S02 范围（待 S03）** |
| 回归不被破坏 | 格式 0、构建 0 Warning/0 Error、单元 3/3、架构 48/48、集成回归 38/38 | **Pass** |
| 生产代码规模与非生成文件约束 | 生产代码 3 行新增（`≤300`）；非生成代码/配置文件 7 个（`≤12`）；证据日志/报告/TRX 属证据产物 | **Pass** |

## 6. 复现命令

```bash
# 密钥扫描（CI 使用官方 release 二进制 + sha256sum -c；本地用同版本源码构建可等价执行）
gitleaks dir . --config .gitleaks.toml --redact --no-banner --exit-code 0 \
  --report-format json --report-path docs/verification/artifacts/m0/test-results/t06-s02-gitleaks-clean.json
python3 scripts/ci/evaluate-security-findings.py --tool gitleaks \
  --report docs/verification/artifacts/m0/test-results/t06-s02-gitleaks-clean.json \
  --exceptions .security/exceptions.json

# Semgrep SAST（pip 安装 semgrep==1.190.0 后）
semgrep scan --config .semgrep/security.yml --json --metrics=off --disable-version-check \
  --output docs/verification/artifacts/m0/test-results/t06-s02-semgrep-clean.json src tests
python3 scripts/ci/evaluate-security-findings.py --tool semgrep \
  --report docs/verification/artifacts/m0/test-results/t06-s02-semgrep-clean.json \
  --exceptions .security/exceptions.json

# Roslyn 安全分析器（CI 命令；本地沙箱受限时附加 -p:UseAppHost=false）
CI=true dotnet build CloudVNA.sln -c Release --no-restore --verbosity minimal \
  -p:AnalysisModeSecurity=All -p:TreatWarningsAsErrors=true -p:ContinuousIntegrationBuild=true

# 依赖漏洞与 CPM 锁定
CI=true dotnet restore CloudVNA.sln --locked-mode --verbosity minimal
dotnet list CloudVNA.sln package --vulnerable --include-transitive --format json \
  > docs/verification/artifacts/m0/test-results/t06-s02-nuget-vulnerabilities.json
python3 scripts/ci/evaluate-security-findings.py --tool nuget \
  --report docs/verification/artifacts/m0/test-results/t06-s02-nuget-vulnerabilities.json \
  --exceptions .security/exceptions.json --block-severities High,Critical

# 格式/单元/架构/集成回归（本地沿用 S01 命令；沙箱受限时构建加 -p:UseAppHost=false 并 --no-build）
CI=true dotnet format CloudVNA.sln --verify-no-changes --no-restore --verbosity minimal
scripts/postgres/run-rls-primitive-tests.sh --no-build \
  --logger "trx;LogFileName=t06-s02-integration-regression.trx" \
  --logger "console;verbosity=normal" \
  --results-directory "$PWD/docs/verification/artifacts/m0/test-results"
```

## 7. 范围边界声明

- 本证据覆盖 `CVNA-M0-T06-S02` 的 SAST、密钥扫描、依赖漏洞扫描、阻断阈值与例外流程，以及 `TC-SEC-016` 中密钥/高危依赖/CPM 绕过三项前置预演；**不包含** CycloneDX/SPDX SBOM 产物与组件版本一致性校验、契约门禁（属 `CVNA-M0-T06-S03`），也不包含分支保护、PR 模板与远端必需检查配置（属 `CVNA-M0-T06-S04`）。
- 本子任务在本地按与 `.github/workflows/security.yml` 相同命令完成真实执行与负向控制，但未向远端推送分支/PR，不伪称远端 GitHub Actions 已运行；远端流水线与分支保护证据由 `S04` 归档。
- Semgrep 仅运行仓库内 3 条自定义 C# 规则，不宣称覆盖全部 OWASP/CWE；Roslyn 安全分析器按 .NET SDK 10.0.405 内置规则集执行；Gitleaks 使用 v8.30.1 默认规则集。发现的既有测试夹具分析器告警已按最小范围豁免并登记理由。
- 例外台账当前无生效例外；任何新例外须走 `.security/exceptions.json` 登记并经评估器到期/字段校验，不得在 `.gitleaks.toml`、`.semgrepignore` 或源码中静默规避。
- `X0` 仍为 `未启动`；本子任务不更新 `X0` 准出结论，仅补充 `X0 ④` CI 阻断门禁就绪链条中的安全扫描证据。

## 8. 个人开发者评审结论

| 项目 | 结果 |
| --- | --- |
| `CVNA-M0-T06-S02` 子任务评审 | `Pass`（个人开发者自评，`Hansen`） |
| 评审日期 | `2026-12-30` |
| 复核方式 | 核对 `security.yml`/`.gitleaks.toml`/`.semgrep/security.yml`/`exceptions.json`/评估器脚本与 YAML/JSON/Python 语法；本地执行密钥/Semgrep/Roslyn/NuGet 基线与 TC-SEC-016 合成凭据、漏洞夹具、CPM 绕过、SAST 夹具负向控制；验证有效例外放行与过期例外阻断；核对回归日志与 TRX 计数；核验产物 SHA-256 与生产变更 3 行 |
| 备注 | `CVNA-M0-T06` 子任务完成 2/4，父任务 AND roll-up 保持 `进行中`/`0%`；`X0` 仍为 `未启动`；SBOM/契约（`S03`）与分支保护（`S04`）未提前声明完成。 |

**签署（个人开发者模式）**：`Hansen` ｜ 结论：`Pass`（`CVNA-M0-T06-S02` 范围） ｜ UTC 日期：`2026-12-30` ｜ 自评声明：个人开发者自评，无独立复核人；不含虚构复核人或代签。

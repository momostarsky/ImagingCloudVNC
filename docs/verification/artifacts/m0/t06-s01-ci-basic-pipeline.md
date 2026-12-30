# CVNA-M0-T06-S01 证据：CI 基础构建、格式、单元测试与架构依赖测试流水线

## 1. 元数据

| 字段 | 值 |
| --- | --- |
| 需求编号 | `CVNA-M0-T06-S01` |
| 所属主任务 | `CVNA-M0-T06`（CI 质量/安全/SBOM/契约门禁；共 4 个子任务） |
| 架构基线 | `CVNA-ARCH-1.2.1` |
| 取证日期（UTC） | `2026-12-30T04:20:15Z` |
| 取证基态 | `3eeb216`（`CVNA-M0-T05-S04` 完成）+ 本子任务工作树变更 |
| 验收判据 | 示例 PR 上流水线通过且失败可阻断合并 |
| 直接前置 | `CVNA-M0-T01-S03`（已完成） |
| 范围边界 | 本仓 CI 平台 GitHub Actions（依据仓库 `origin` 为 GitHub 仓库）；本子任务仅建立 build / format / 单元测试 / 架构依赖测试及 PR 触发；安全扫描与依赖门禁属 `S02`，SBOM 与契约门禁属 `S03`，分支保护/PR 模板实际远端配置属 `S04` |
| 生产代码变更 | **0 行**（`≤300`）；新增/修改配置、锁文件与测试文件 5 个（`≤12`，测试/SQL/自动生成文件不计） |
| 个人开发者签署 | `Hansen`（个人开发者自评，无独立复核人；不冒签其他角色） |

## 2. 产物清单与 SHA-256

| 产物 | SHA-256 |
| --- | --- |
| `.github/workflows/ci.yml`（GitHub Actions 4 作业流水线） | `7b5aaf0fa813d9737a46e3a242f95c73b6370109ea8da0af6631462318a12bd6` |
| `tests/unit/CloudVNA.UnitTests/CloudVNA.UnitTests.csproj`（单元测试项目） | `dcdbf438a3f879df7e433d29db8cc4aa6499c3e9ebfa5f00ed71f21edf503cb6` |
| `tests/unit/CloudVNA.UnitTests/TenantContextTests.cs`（3 条纯领域单元测试） | `18e704312febac65a510566c9b9082efa5671b8aba03c78635c159a43284b78d` |
| `tests/unit/CloudVNA.UnitTests/packages.lock.json`（NuGet 锁定文件） | `1d80b91a1cb8957ec282797fb8640f35568e110ca2734af4f502a7bfbc6853e4` |
| `CloudVNA.sln`（加入 `CloudVNA.UnitTests`） | `7e794259019bfa25a8efe18bd1c24ca47d8ec8aa3b08fa256236695bc5142ab4` |
| `docs/verification/artifacts/m0/test-results/t06-s01-restore-locked.log` | `40d104602671164ab3958225da3e1c8cabd55f0251d6df6bc911d9d5a24f44ce` |
| `docs/verification/artifacts/m0/test-results/t06-s01-build.log`（Release 构建，0 Warning / 0 Error） | `8e1dfcca908959d5a9ab717b7094a9ac90ee64a1a50b3e0de75d53a798a1f2c1` |
| `docs/verification/artifacts/m0/test-results/t06-s01-format.log`（`FORMAT_EXIT_CODE=0`） | `837bf660a51e6bc6cc58f46e2504564e884831675e0d37d8d97723e9225a5e0b` |
| `docs/verification/artifacts/m0/test-results/t06-s01-unit-tests.log`（3/3 通过） | `bbd2ebb98fa2f2540dfc6a730ac877025ede05826fbbe4542b9929fc803f4ff4` |
| `docs/verification/artifacts/m0/test-results/t06-s01-unit-tests.trx`（3/3 通过） | `5e1256c4e659e9b392542eaad6b5fa431f91db916d0ddf2d248b65453643b3e2` |
| `docs/verification/artifacts/m0/test-results/t06-s01-architecture-tests.log`（48/48 通过） | `6d78700ed5de0c6cd268156ffd9867183e055cdf31f3421247f2556879165136` |
| `docs/verification/artifacts/m0/test-results/t06-s01-architecture-tests.trx`（48/48 通过） | `eece9d6bf9d548ceea6463e0e34d462bb97208ba0caeb793d2dbad43c9098b08` |
| `docs/verification/artifacts/m0/test-results/t06-s01-negative-compile-failure.log`（负向控制：编译/分析器失败退出码 1） | `f8af72365faefe0e3b5b0be3166f2326204507f5bfa95b31f74c23bf2c200f15` |
| `docs/verification/artifacts/m0/test-results/t06-s01-negative-unit-failure.log`（负向控制：单测失败退出码 1） | `cbe861c2e57776643a0b9252d0da2f6a5b2a763fe585ca2c57bf3af9be16dd6b` |
| `docs/verification/artifacts/m0/test-results/t06-s01-negative-unit-failure.trx`（1 条执行/1 条失败） | `f2b0f105d71804f48efe8564ded2c32242af41640ab00828a765883552d30deb` |
| `docs/verification/artifacts/m0/test-results/t06-s01-integration-regression.log`（集成回归 38/38） | `cbcaf77a47b5bf696ffea560857006b81aeea971c920b711bd9f3a74a59362e1` |
| `docs/verification/artifacts/m0/test-results/t06-s01-integration-regression.trx`（38/38） | `f47853b37d6c69e6ac174592d228f475aa758e6b89e4cc0086dd5832bfba23c1` |

## 3. 实现说明

- **CI 平台与触发**：`.github/workflows/ci.yml` 采用 GitHub Actions（仓库远端为 `github.com`），在 `pull_request`（`opened`/`synchronize`/`reopened`/`ready_for_review`，目标 `main`）、`push`（`main`）及 `workflow_dispatch` 触发；`permissions: contents: read`，并发组按 PR 号/ref 取消旧运行，作业超时 15–20 分钟，未配置 `continue-on-error`，任一阶段失败作业退出非零即置红。
- **`build` 作业**：`actions/setup-dotnet` 按 `global.json` 固定 SDK `10.0.405` 并缓存 `**/packages.lock.json`；执行 `dotnet restore CloudVNA.sln --locked-mode`、`dotnet build CloudVNA.sln -c Release --no-restore`（继承 `TreatWarningsAsErrors=true`，0 warning/error），并用 `git diff --exit-code -- '**/packages.lock.json'` 校验锁文件无漂移。
- **`format` 作业**：锁定还原后执行 `dotnet format CloudVNA.sln --verify-no-changes --no-restore`，当前全解决方案格式零差异（退出码 0）。
- **`unit-tests` 作业**：新增 `tests/unit/CloudVNA.UnitTests` 单元测试项目并纳入 Solution 与锁文件，3 条纯领域测试覆盖 `TenantContextGuard` fail-closed、`PlatformTenantContext` 禁止自审批、`UserTenantContext` 权限快照不可变；CI 执行 `dotnet test ... -c Release --no-restore` 并上传 TRX artifact。
- **`architecture-tests` 作业**：执行共享架构依赖测试项目全部 48 条测试（模块/分层依赖、Host 组合、契约/领域依赖禁止、单一 DbContext、跨模块表访问等）并上传 TRX artifact；新增单元测试项目位于 `tests/unit/`，不影响 `src/` 依赖图与 14 模块/4 层/5 Host 断言。
- **失败阻断**：所有 `run` 步骤未设置容错；已用两轮本地负向控制验证流水线核心命令在编译/分析器错误与单测断言失败时均返回退出码 1（对应日志与 TRX 已归档），分支保护必需检查与“禁止失败状态合并”的仓库设置由 `CVNA-M0-T06-S04` 配置复核。

## 4. 首次运行与负向控制留痕

| 阶段 | 结果 | 事实说明 |
| --- | --- | --- |
| 锁定还原（`t06-s01-restore-locked.log`） | 通过 | `dotnet restore CloudVNA.sln --locked-mode` 输出 `All projects are up-to-date for restore.`，未改动既有锁文件 |
| Release 构建（`t06-s01-build.log`） | **首跑通过** | 解决方案全部项目（含新增 `CloudVNA.UnitTests`）编译成功，`0 Warning(s) / 0 Error(s)` |
| 格式门禁（`t06-s01-format.log`） | **首跑通过** | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` 退出码 0，无格式差异输出 |
| 单元测试（`t06-s01-unit-tests.log/.trx`） | **首跑 3/3 通过** | 3 条纯领域测试全绿，TRX `total=3 executed=3 passed=3 failed=0` |
| 架构依赖测试（`t06-s01-architecture-tests.log/.trx`） | **首跑 48/48 通过** | 既有全部架构规则通过，TRX `total=48 executed=48 passed=48 failed=0` |
| 负向控制 1（`t06-s01-negative-compile-failure.log`） | 预期失败：退出码 1 | 临时加入 `Assert.True(false, ...)` 触发 xUnit2020 分析器错误（`TreatWarningsAsErrors` 生效），验证构建/门禁会失败；临时文件已删除，未入库 |
| 负向控制 2（`t06-s01-negative-unit-failure.log/.trx`） | 预期失败：退出码 1 | 临时加入 `Assert.Fail` 失败用例，TRX `total=1 executed=1 passed=0 failed=1`，进程退出码 1；临时文件已删除，未入库 |
| 负向控制后洁净复跑（`t06-s01-build.log` / `t06-s01-unit-tests.log/.trx`） | 通过 | 删除临时夹具后再次 Release 构建 0 Warning/0 Error、单元测试恢复 3/3 通过（最终归档日志即洁净状态） |
| 既有集成回归（`t06-s01-integration-regression.log/.trx`） | 38/38 通过 | 确认新增测试项目与 Solution 调整未影响真实 PostgreSQL 16 原语测试套件 |

> 负向控制的临时测试文件仅存在于验证过程，编译产物已由最终洁净构建覆盖；仓库源文件最终只含 3 条正常单元测试。

## 5. 验收对照

| 验收项 | 实测证据 | 结论 |
| --- | --- | --- |
| PR 触发 | `.github/workflows/ci.yml` 配置 `pull_request` 四类活动 + 目标 `main`，同时保留 `push main` 与 `workflow_dispatch`；YAML 经 PyYAML 解析校验，含 `build`/`format`/`unit-tests`/`architecture-tests` 4 个独立作业 | **Pass（配置就绪）** |
| 基础构建 | `dotnet restore --locked-mode` 通过；`dotnet build CloudVNA.sln -c Release --no-restore` 全项目 **0 Warning / 0 Error** | **Pass** |
| 格式检查 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` 退出码 0 | **Pass** |
| 单元测试 | 新增 `CloudVNA.UnitTests` 3 条测试首跑 3/3 通过，TRX 计数一致 | **Pass** |
| 架构依赖测试 | 48/48 通过；新增测试项目未改变 `src/` 14 模块/4 层/5 Host 依赖断言 | **Pass** |
| 失败阻断 | 负向控制：分析器/编译失败退出码 1；单测失败退出码 1（TRX `failed=1`）；工作流步骤无 `continue-on-error`，GitHub 作业为失败状态 | **Pass（命令层阻断已实证）** |
| 示例 PR 流水线通过与合并阻断 | 本地按与 CI 作业相同命令完成全绿等效运行（`build`/`format`/`unit-tests`/`architecture-tests` 日志齐全）；实际远端 GitHub Actions 运行、PR 必需检查与受保护分支由 `CVNA-M0-T06-S04` 配置并在其证据中归档（本地交付未向远端推送分支/PR，不伪称远端已执行） | **Pass（本地等效验证；远端绑定证据见 S04）** |
| 生产代码规模 | 0/300 行；非生成新增/修改文件 4 个（`ci.yml`、单元测试 csproj/cs、`CloudVNA.sln`；`packages.lock.json` 为工具生成）≤12 | **Pass** |

## 6. 复现命令

```bash
# 与 .github/workflows/ci.yml 各作业一致的本地等效命令
CI=true dotnet restore CloudVNA.sln --locked-mode --verbosity minimal
CI=true dotnet build CloudVNA.sln -c Release --no-restore --verbosity minimal
git diff --exit-code -- '**/packages.lock.json'
CI=true dotnet format CloudVNA.sln --verify-no-changes --no-restore --verbosity minimal

CI=true dotnet test tests/unit/CloudVNA.UnitTests/CloudVNA.UnitTests.csproj \
  -c Release --no-restore \
  --logger "console;verbosity=normal" \
  --logger "trx;LogFileName=t06-s01-unit-tests.trx" \
  --results-directory "$PWD/docs/verification/artifacts/m0/test-results"

CI=true dotnet test tests/architecture/CloudVNA.ArchitectureTests/CloudVNA.ArchitectureTests.csproj \
  -c Release --no-restore \
  --logger "console;verbosity=normal" \
  --logger "trx;LogFileName=t06-s01-architecture-tests.trx" \
  --results-directory "$PWD/docs/verification/artifacts/m0/test-results"

# 既有真实 PostgreSQL 16 原语回归
scripts/postgres/run-rls-primitive-tests.sh --no-build \
  --logger "trx;LogFileName=t06-s01-integration-regression.trx" \
  --logger "console;verbosity=normal" \
  --results-directory "$PWD/docs/verification/artifacts/m0/test-results"
```

## 7. 范围边界声明

- 本证据仅覆盖 `CVNA-M0-T06-S01` 的 CI 基础构建、格式、单元测试、架构依赖测试与 PR 触发配置；新增 3 条纯领域单元测试作为可执行单测阶段的最小真实载体，不新增任何业务功能或生产代码。
- 安全扫描（SAST/密钥扫描/依赖漏洞与阻断阈值）属 `S02`；SBOM 与契约门禁属 `S03`；分支保护规则、PR 模板与远端必需检查配置属 `S04`。本子任务不提前声明这些能力已完成，也不伪称已在远端 GitHub Actions 实际运行 PR。
- 本地负向控制验证了流水线核心命令“失败即非零退出”，但实际“阻断合并”依赖 GitHub 分支保护必需检查；该配置与截图/API 证据将在 `S04` 归档。
- `X0` 仍为 `未启动`；本子任务不更新 `X0` 准出结论，仅补充 `X0 ④` CI 阻断门禁就绪链条中的基础流水线证据。

## 8. 个人开发者评审结论

| 项目 | 结果 |
| --- | --- |
| `CVNA-M0-T06-S01` 子任务评审 | `Pass`（个人开发者自评，`Hansen`） |
| 评审日期 | `2026-12-30` |
| 复核方式 | `.github/workflows/ci.yml` 配置与 YAML 解析核对、锁定还原/Release 构建/格式门禁/3 条单元测试/48 条架构测试本地等效执行留痕、两轮负向控制确认失败退出码 1、后向集成回归 38/38、产物 SHA-256 与 TRX 计数核验 |
| 备注 | `CVNA-M0-T06` 子任务完成 1/4，父任务 AND roll-up 保持 `进行中`/`0%`；`X0` 仍为 `未启动`。 |

**签署（个人开发者模式）**：`Hansen` ｜ 结论：`Pass`（`CVNA-M0-T06-S01` 范围） ｜ UTC 日期：`2026-12-30` ｜ 自评声明：个人开发者自评，无独立复核人；不含虚构复核人或代签。

# CVNA-M1-T01-S03 模型测试与最终证据：StorageProfile 单租户归属与密钥引用

## 1. 元数据

| 字段 | 值 |
|---|---|
| 需求编号 | `CVNA-M1-T01-S03` |
| 所属主任务 | `CVNA-M1-T01`（Profile 模型与密钥引用；本子任务完成后父任务三子项全 `Done`，按 AND roll-up 为 `Done`/`100%`） |
| 里程碑 / 阶段 | `M1`（`执行中`，`E1 = Pass` 2026-12-31，按 `CR-Gate-2026-0001` 本地等价环境） |
| 架构基线 | `CVNA-ARCH-1.2.1` |
| 基线提交 | `b497fb1`（`main`，S02 合入后） |
| 取证日期（UTC） | `2026-12-31` |
| 验收范围 | 执行单租户归属与密钥引用字段模型测试；补全 M1-T01 最终证据；不冒充 `TC-STO-001`–`018` 全量 MinIO/AWS 契约矩阵（由 M1-T09 执行） |
| 生产源码变更 | `0` 行（仅新增测试与测试工程引用/锁文件；`t01-s03-static-checks.log` 记录 `S03_PRODUCTION_SRC_DIFF= 0 lines`） |
| 个人开发者签署 | `Hansen`（个人开发者模式，按角色帽权自评；无第二独立评审人，不冒签任何外部角色） |

## 2. 产物清单与 SHA-256

| 产物 | SHA-256 |
|---|---|
| `tests/unit/CloudVNA.UnitTests/StorageProfileModelTests.cs` | `ded09073497f1a54019f152a0f5443c8b254ff84cd890d8c9a8086457cd36ad8` |
| `tests/unit/CloudVNA.UnitTests/CloudVNA.UnitTests.csproj` | `fac584938153916b70672961f1a8deb1799afba7c6ca7375bcb53f33606cc1f3` |
| `tests/unit/CloudVNA.UnitTests/packages.lock.json` | `5b655e2372ae08f5f4414cc4cdecd53e350bb0a3234adbbc5c8107e7d105cac1` |
| `docs/verification/artifacts/m1/test-results/t01-s03-restore.log` | `40d104602671164ab3958225da3e1c8cabd55f0251d6df6bc911d9d5a24f44ce` |
| `docs/verification/artifacts/m1/test-results/t01-s03-build.log` | `5254b4ab56a5a245c05d5f306365e66129a68e04396d517f9ccfaf1647bfaacd` |
| `docs/verification/artifacts/m1/test-results/t01-s03-unit.log` | `c836d584e699ecf17fe4fa7562b158379812bed2e00364e64928058bc2e374ca` |
| `docs/verification/artifacts/m1/test-results/t01-s03-architecture.log` | `66c9b8f37d3af90450bc13ead4ec5249a135d211eefd2a69ed4abd3bec293045` |
| `docs/verification/artifacts/m1/test-results/t01-s03-rls-regression.log` | `9a7976352df63b041dc5d0fecee005a6846f285d9394349c4a727ed34f48a17f` |
| `docs/verification/artifacts/m1/test-results/t01-s03-static-checks.log` | `2dbbd9a3265f31117291adbeb39dabef5d14fe9256e9356f0ef0468a4638e043` |
| `docs/verification/artifacts/m1/test-results/t01-s03-x0-regression.log` | `6500d64d0f13f8c65200d6b80772f18cae88275e58c57f30d36861b2507cd612` |

> 上表哈希按提交前内容计算；本证据文档自身不列入哈希。新增模型测试 88 个用例（`StorageProfileModelTests`，375 行源码），仅依赖既有 `Storage.Domain` 模型，不修改生产实现。

## 3. 测试覆盖摘要（模型级）

| 测试主题 | 覆盖点 | 结果 |
|---|---|---|
| 单租户归属 | `TenantId` 保持创建租户、实现 `ITenantScoped`、`TenantId` 无公共 setter、不同租户 Profile 实例互不串属；空租户/空 ProfileId 拒绝 | Pass |
| V1.0 Provider 与状态 | 仅 `S3` 允许，`AzureBlob`/`Gcs`/未定义枚举拒绝；加密模式两种枚举合法、未定义拒绝；生命周期三类合法、未定义拒绝；新建状态为 `Active` | Pass |
| 凭据引用字段 | `vault://`/`secret://`/`env://` 引用合法；原始 AKIA、明文 Secret、https 凭据 URL、query/userinfo/fragment、空/控制字符/超长拒绝 | Pass |
| 密钥引用字段 | AWS KMS key/alias ARN、`alias/...`、`local-kek://...` 合法；明文密钥、非法 KMS ARN/账号位数、未定义/超长/控制字符拒绝 | Pass |
| 明文凭据面防护 | 反射核对公共属性集合恰为 18 项且无 `AccessKey`/`SecretKey`/`Password`/`SessionToken`/`byte[]` 等明文字段，全部属性无公共 setter | Pass |
| Endpoint/命名/配额校验 | https 与回环 http 允许且规范化 authority；非回环 http/path/query/fragment/userinfo 拒绝；Name/Region/Bucket/KeyPrefix/limits/read-write 组合边界断言 | Pass |

> 范围声明：本子任务为模型级单元测试与最终证据；`TC-STO-001`/`TC-MT-020` 涉及 API、SQL 直插与双后端契约矩阵的完整执行仍由 `CVNA-M1-T09`/`T10` 承接，不提前宣称完成。S02 已对数据库 RLS/全局过滤器与跨租户拒绝进行真实 PostgreSQL 验证，本证据仅补充领域模型归属与引用字段断言。

## 4. 验证执行记录

| 验证项 | 命令/夹具 | 结果 |
|---|---|---|
| 锁定依赖还原 | `dotnet restore CloudVNA.sln --locked-mode` | 退出码 0（`t01-s03-restore.log`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` | 0 Warning / 0 Error（`t01-s03-build.log`） |
| 单元测试（含 S03 新增） | `dotnet test tests/unit/CloudVNA.UnitTests/... -c Release --no-build --logger "console;verbosity=normal"` | 91/91 通过，其中 `StorageProfileModelTests` 88/88 用例通过（`t01-s03-unit.log`） |
| 架构测试 | `dotnet test tests/architecture/CloudVNA.ArchitectureTests/... -c Release --no-build` | 52/52 通过（`t01-s03-architecture.log`） |
| PostgreSQL RLS 回归 | `scripts/postgres/run-rls-primitive-tests.sh` | 41/41 通过，含 S02 3 项专项与迁移回归（`t01-s03-rls-regression.log`） |
| 格式检查 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` | 退出码 0 |
| 静态/边界检查 | 生产源码零变更、测试 trait/用例计数与明文属性扫描 | `STATIC_CHECKS_PASS= True`（`t01-s03-static-checks.log`） |
| X0 冻结证据回归 | `scripts/verify-x0-gate-t10-review.sh` | `PASS_COUNT=12 FAIL_COUNT=0`（`t01-s03-x0-regression.log`） |

## 5. 验收判据与父任务最终汇总

| 判据 | 证据 | 结论 |
|---|---|---|
| 单租户归属模型测试 | `StorageProfileModelTests` 归属/空值/跨租户实例断言 + S02 数据库隔离回归 | Pass |
| 密钥引用字段测试 | KMS key/alias ARN、`alias/*`、`local-kek://` 正向与明文/非法引用负向全通过；反射检查无明文凭据面 | Pass |
| 测试全绿 | 单元 91/91（S03 88/88）、架构 52/52、RLS 回归 41/41 | Pass |
| 证据链接有效且可复核 | 本文件及哈希表所列日志均位于仓库真实路径 | Pass |
| `CVNA-M1-T01` 最终证据 | S01 设计、S02 迁移/RLS、S03 模型测试三段证据齐备，父任务三子项全部 `Done`；按全量 AND roll-up 父任务 `Done`/`100%` | Pass |

## 6. 评审与边界

- **个人开发者签署**：`Hansen` 以角色帽权审阅测试范围、断言与日志，确认 `CVNA-M1-T01-S03` 完成并可合入；无第二独立评审人，不冒签任何外部角色。
- **父任务达成**：`CVNA-M1-T01` 三子任务（`S01`/`S02`/`S03`）C1–C4 均为 `1/1/1/1`，父任务机械 roll-up 更新为 `Done`/`100%`；同步 `04/05/09` 计数。
- **里程碑门禁边界**：`M1` 仍为 `执行中`，`X1` 未评审；本子任务完成不改动任何门禁状态，不提前宣称 M1 准出。
- **外部资源边界**：按 `CR-Gate-2026-0001`，M1 开发期以本地等价 PostgreSQL/MinIO/本地 KMS 口径推进，真实 AWS 补证仍登记 `R-022`（Open）；证据不冒充真实 AWS 验证。
- **未改写冻结证据**：M0/X0 证据哈希与 `scripts/verify-x0-gate-t10-review.sh` 复核 12/12 PASS；无虚构日期、链接或测试结果。

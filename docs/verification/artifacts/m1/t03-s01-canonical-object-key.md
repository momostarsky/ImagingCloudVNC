# CVNA-M1-T03-S01 交付与验证证据：Canonical ObjectKey 规范化纯函数

## 1. 元数据

| 字段 | 值 |
|---|---|
| 需求编号 | `CVNA-M1-T03-S01` |
| 所属主任务 | `CVNA-M1-T03`（ObjectKey 规范化与前缀校验；`S01` 完成，`S02`/`S03` 未开始，父任务仍 `进行中`、按全量 AND `0%`） |
| 里程碑 / 阶段 | `M1`（`执行中`，`E1 = Pass` 2026-12-31，按 `CR-Gate-2026-0001` 本地等价环境；`X1` 未启动） |
| 架构基线 | `CVNA-ARCH-1.2.1` |
| 基线提交 | `c622a83`（`main`，`CVNA-M1-T02-S04` 合入后） |
| 取证日期（UTC） | `2026-12-31` |
| 依赖/契约依据 | PRD §7.2（Must）；ADR-002；`CVNA-M1-T03-S01` 验收“等价输入规范化结果一致；规则与 PRD §7.2 一致；`TC-STO-002`/`TC-STO-003` 覆盖” |
| 验收范围 | 新增 `ObjectKeyRules` 纯函数：profileKeyPrefix 命名空间前缀校验与规范化、UUID 等价输入规范化为小写 D 格式、Canonical ObjectKey 生成公式与字节上限；`StorageProfile` 复用同一前缀规则；等价输入属性/边界测试；回归验证 |
| 非本子任务范围 | Storage Gateway 外部传入完整 objectKey 的前缀守卫与 `ObjectKeyBuilder` 出站构建（`S02`）；`TC-MT-020` 边界/交叉矩阵与 100% 非法 key 拒绝证据（`S03`）；SHA-256/版本/ETag 元数据（`T04`）；真实 AWS 补证 `R-022` 保持 Open |
| 个人开发者签署 | `Hansen`（个人开发者模式，按角色帽权自评；无第二独立评审人，不冒签外部角色） |

## 2. 产物清单与 SHA-256

| 产物 | SHA-256 |
|---|---|
| `src/modules/Storage/CloudVNA.Modules.Storage.Domain/ObjectKeyRules.cs` | `11bc9590db05239698935a8af70f20f4fc9f9b1b97df6015425574d56d39bc57` |
| `src/modules/Storage/CloudVNA.Modules.Storage.Domain/StorageProfile.cs` | `c39730c7f028adb9c25da98bef0f16a68940ae9a425c5923ec6f608769f56231` |
| `tests/unit/CloudVNA.UnitTests/ObjectKeyRulesTests.cs` | `0da309a9c0391be46fd295a9fa63347cb975bdd1b5bd502e5f5bc4b5cb334342` |
| `docs/verification/artifacts/m1/test-results/t03-s01-restore.log` | `40d104602671164ab3958225da3e1c8cabd55f0251d6df6bc911d9d5a24f44ce` |
| `docs/verification/artifacts/m1/test-results/t03-s01-build.log` | `3b21cc1b2d3d8fba9a5c1fcd15d775ba18d7632047447b0358bb92c37ab726f5` |
| `docs/verification/artifacts/m1/test-results/t03-s01-unit.log` | `bdb9be5b872d73bb398d55e33c76f1f89c520d1b6b921ed1a5f8a48a9c972036` |
| `docs/verification/artifacts/m1/test-results/t03-s01-unit-focused.log` | `6310dee10a122bab3d9f2f3c25a843878969ea51cba50864bb3bf0666d6c1ef3` |
| `docs/verification/artifacts/m1/test-results/t03-s01-architecture.log` | `62e50fe21cf546c64dc76d8e25636448364b2d0061c56bf8dd97495fc4410364` |
| `docs/verification/artifacts/m1/test-results/t03-s01-rls-regression.log` | `17023f858cc8bd33f6d3048df6de9ce69bca17a75e3ed4e4af3879df48baa743` |
| `docs/verification/artifacts/m1/test-results/t03-s01-s3-contract.log` | `d92a83125ae4fba67bbef48e12a45259aa740adb8b6b551dba8dcb0ac3156737` |
| `docs/verification/artifacts/m1/test-results/t03-s01-static-checks.log` | `ffb7f9a23612b59af4cfa7fe7d1f4bc40ce131a6b250aadc338972062cb06906` |
| `docs/verification/artifacts/m1/test-results/t03-s01-x0-regression.log` | `47e03f52b1d8f49ce23eaf6288824bc65d5763dde76f46649a121cb6235bc9c9` |

> `ObjectKeyRules.cs` 共 131 行，其中非空非注释有效代码 103 行；`StorageProfile.cs` 仅将 `ValidateKeyPrefix` 委托给共享纯函数并移除重复私有常量，原有行为测试全部保持通过。无新增 NuGet 包。

## 3. 规则与实现摘要

| 规则 | 实现结果 |
|---|---|
| Canonical ObjectKey 公式 | `Build(tenantId, objectId, profileKeyPrefix = "")` 输出 `{profileKeyPrefix}tenants/{tenantId}/objects/{objectId}`；`tenantId`/`objectId` 为 36 字符小写 D 格式 UUID，不含患者/姓名等 PHI 字段 |
| profileKeyPrefix 允许形态 | 空字符串，或以单个 `/` 结尾的相对前缀；必须以 ASCII 字母或数字起始；每字符仅允许 ASCII 字母、数字、`/`、`_`、`-`；最大 128 字符 |
| profileKeyPrefix 拒绝形态 | `null`、前导 `/`、缺少尾 `/`、`//`、`..`、反斜杠 `\`、空白、控制字符、`%`/非 ASCII 字符、`_`/`-`/`.` 起始、超长（129+ 字符）等均抛 `ArgumentException`；**不静默 trim、不解码 `%2e%2e`、不折叠斜杠、不清理 `..`** |
| UUID 等价输入规范化 | 接受标准 `D`、无连字符 `N`、花括号 `B`、圆括号 `P` 以及大小写等价形式，统一输出小写 D 格式；`Guid.Empty`、空白、控制字符、长度不完整/格式错误均拒绝 |
| 长度边界 | 前缀 127 字符 + `/` = 128 字符合法；128 字符 + `/` = 129 字符非法；Canonical ObjectKey 全程 UTF-8 字节数强制 ≤256（极限合法 key 为 `128 + 8 + 36 + 9 + 36 = 217` 字节） |
| 架构集成 | `StorageProfile.ValidateKeyPrefix` 直接调用 `ObjectKeyRules.NormalizeProfileKeyPrefix`，领域模型与 Canonical Key 规则同源，不引入 I/O、时间、随机数或环境依赖 |
| `TC-STO-002`/`TC-STO-003` 规则层覆盖 | 覆盖受控前缀生成到 `tenants/{tenantId}/objects/{objectId}` 路径、非 ASCII/空白/超长/越界前缀 100% 拒绝、等价 UUID 输入输出一致；外部完整 objectKey 守卫和 `TC-MT-020` 边界矩阵按任务拆分在 `S02`/`S03` 完成，本证据不越界宣称其已完成 |

## 4. 验证执行记录

| 验证项 | 命令/夹具 | 结果 |
|---|---|---|
| 锁定依赖还原 | `dotnet restore CloudVNA.sln --locked-mode` | 退出码 0（`t03-s01-restore.log`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` | 0 Warning / 0 Error（`t03-s01-build.log`） |
| 聚焦 S01 测试 | `dotnet test ... --no-build --filter "Requirement=CVNA-M1-T03-S01"` | 37/37 通过（`t03-s01-unit-focused.log`） |
| 全量单元回归 | `dotnet test tests/unit/CloudVNA.UnitTests/... -c Release --no-build` | 128/128 通过（原 91 + 新增 37；`t03-s01-unit.log`） |
| 架构测试回归 | `dotnet test tests/architecture/CloudVNA.ArchitectureTests/... -c Release --no-build` | 52/52 通过（`t03-s01-architecture.log`） |
| PostgreSQL RLS 回归 | `scripts/postgres/run-rls-primitive-tests.sh` | 41/41 通过（`t03-s01-rls-regression.log`） |
| S3 契约回归 | `scripts/storage/run-s3-provider-contract-tests.sh --logger "console;verbosity=detailed"` | 21/21 通过（`t03-s01-s3-contract.log`；不含单独运行的 TC-STO-017 内存场景） |
| 格式检查 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` | 退出码 0（无输出） |
| 静态检查 | 纯函数无 I/O、前缀字符集/长度/穿越守卫、不静默改写、UUID D/N/B/P 等价、空 UUID/字节预算、StorageProfile 委托、属性循环与计数、文档同步 | `STATIC_CHECKS_PASS= True`（`t03-s01-static-checks.log`） |
| X0 冻结证据回归 | `scripts/verify-x0-gate-t10-review.sh` | `PASS_COUNT=12 FAIL_COUNT=0`（`t03-s01-x0-regression.log`） |

### 属性与边界测试明细

- **等价输入属性**：`Identifier_normalizes_equivalent_uuid_forms_to_lowercase_d` 覆盖固定 UUID 的 D/D-upper/N/N-upper/B/B-upper/P 7 种形式，并用固定种子 `20261231` 随机生成 200 个非空 UUID 逐一验证 5 种文本形式规范化一致；`Build_matches_prd_formula_and_equivalent_inputs_produce_identical_key` 验证 Guid 重载与大小写/无连字符/花括号/圆括号字符串输入生成同一 key；`Build_property_loop...` 用固定种子 `303` 生成 250 组随机 TenantId/ObjectId 与前缀，验证公式、无 `..`/`//`/反斜杠、无 `patient`/`name` 字样、字节上限 256 与等价输入一致。
- **拒绝矩阵**：18 项非法前缀（null、前导/尾随/内部空白、制表符、反斜杠、`//`、`..`、`%2e%2e`、非 ASCII、`_`/`-`/`.` 起始、控制字符等），前缀长度边界 128/129 及 258 字符，8 项非法 UUID（null/空/空白/非 UUID/长度不足/前导空白/花括号不匹配/空 UUID）。
- **参数名与集成**：空 TenantId/ObjectId/非法前缀/非法字符串 UUID 均抛出带对应 `ParamName` 的 `ArgumentException`；`StorageProfile` 使用共享规则且保留既有 KeyPrefix 测试行为。

## 5. 验收判据对照与残余事项

| 判据 | 证据 | 结论 |
|---|---|---|
| 规范化纯函数与等价输入一致 | `ObjectKeyRules` 无 I/O/随机/时间依赖；37 项聚焦测试包含 200/250 轮属性循环与多形态 UUID 等价断言 | Pass |
| 规则与 PRD §7.2 一致 | `{prefix}tenants/{tenantId}/objects/{objectId}` 公式；服务端生成 UUID 规范化；无 PHI；前缀受控、非法输入显式拒绝而非静默清洗 | Pass |
| `TC-STO-002`/`TC-STO-003` 覆盖 | 规则层覆盖前缀路径约束与非法前缀 100% 拒绝（含空白/穿越/编码/非 ASCII/超长边界）；`S02`/`S03` 继续完成外部 key 守卫与 `TC-MT-020` 矩阵 | 规则层 Pass，边界矩阵按后续子任务留待 |
| 回归与冻结证据 | 单元 128/128、架构 52/52、RLS 41/41、S3 契约 21/21、格式通过、X0 12/12、构建 0 Warning/0 Error | Pass |
| 不越界、不伪造 | 未宣称 `T03` 已完成或 `TC-MT-020` 已覆盖、未宣称真实 AWS（`R-022` 仍 Open）、未修改 M0/X0 冻结证据、无第二独立评审人 | 已标注 |

- **个人开发者签署**：`Hansen` 以角色帽权审阅纯函数规则、拒绝矩阵、属性循环、回归与静态检查，确认 `CVNA-M1-T03-S01` 完成。
- **父任务与进度**：`CVNA-M1-T03` 子任务 1/3 Done，父任务仍 `进行中`、按全量 AND `0%`；`M1` 子任务 `Done` 8/34（`23.53%`）、主任务 `2/10`、加权仍 `20%`；全项目子任务 `Done` 46/366（`12.57%`）、主任务 `12/100`、父任务层加权 `12.0%`；历史 X0 `10.0%` 短语保留。
- **残余事项**：`CVNA-M1-T03-S02` 外部 objectKey 前缀守卫与 `ObjectKeyBuilder`、`S03` `TC-MT-020` 边界测试矩阵；`R-022` Open；`X1` 未评审。

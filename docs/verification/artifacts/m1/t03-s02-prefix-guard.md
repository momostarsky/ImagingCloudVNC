# CVNA-M1-T03-S02 交付与验证证据：ObjectKeyBuilder 前缀强校验与越界守卫

## 1. 元数据

| 字段 | 值 |
|---|---|
| 需求编号 | `CVNA-M1-T03-S02` |
| 所属主任务 | `CVNA-M1-T03`（ObjectKey 规范化与前缀校验；`S01`/`S02` 完成、`S03` 未开始，父任务仍 `进行中`、按全量 AND `0%`） |
| 里程碑 / 阶段 | `M1`（`执行中`，`E1 = Pass` 2026-12-31，按 `CR-Gate-2026-0001` 本地等价环境；`X1` 未启动） |
| 架构基线 | `CVNA-ARCH-1.2.1` |
| 基线提交 | `9588bd6`（`main`，`CVNA-M1-T03-S01` 合入后） |
| 取证日期（UTC） | `2026-12-31` |
| 依赖/契约依据 | PRD §7.2（Must）；ADR-002；`CVNA-M1-T03-S02` 验收“`TC-STO-002`/`TC-STO-003` 通过；非法前缀拒绝率 100%” |
| 验收范围 | 新增 `ObjectKeyBuilder`（绑定 `TenantId` 与 `profileKeyPrefix` 的受控 Key 构建与越界守卫）、`ObjectKeyErrorCodes` 与 `ObjectKeyGuardException`；构造期复用 `S01` 的 `ObjectKeyRules.NormalizeProfileKeyPrefix` 并对非法前缀包装稳定配置错误码；`Build` 委托 `ObjectKeyRules.Build`；`EnsureWithinProfile` 对外部显式传入的完整 `objectKey` 做严格规范形式、前缀、租户与 UUID 校验并 100% 拒绝非法 key；20 项聚焦测试（含 200 轮属性循环）；全量回归与静态检查 |
| 非本子任务范围 | `S03` `TC-MT-020` 边界/跨租户交叉矩阵与最终越权路径零命中证据；`ObjectKeyBuilder` 在 Storage Gateway / 上层应用命令中的接线（后续入库链路任务）；SHA-256/版本/ETag 元数据（`T04`）；真实 AWS 补证 `R-022` 保持 Open |
| 个人开发者签署 | `Hansen`（个人开发者模式，按角色帽权自评；无第二独立评审人，不冒签外部角色） |

## 2. 产物清单与 SHA-256

| 产物 | SHA-256 |
|---|---|
| `src/modules/Storage/CloudVNA.Modules.Storage.Domain/ObjectKeyBuilder.cs` | `4536da8f0ab26762d59da30933550bbc2ce910bd7424bbeec6c661989c70b6b0` |
| `tests/unit/CloudVNA.UnitTests/ObjectKeyGuardTests.cs` | `d5cf678c85f1917a8d1d6d9da471417169a01396f19915e55542bfbe65681ecf` |
| `docs/verification/artifacts/m1/test-results/t03-s02-restore.log` | `40d104602671164ab3958225da3e1c8cabd55f0251d6df6bc911d9d5a24f44ce` |
| `docs/verification/artifacts/m1/test-results/t03-s02-build.log` | `358a42c9221636080f9616afcdba68bf4d95050bd15c7ec0cded8b78d769267d` |
| `docs/verification/artifacts/m1/test-results/t03-s02-unit.log` | `655ddba152bf35d7b6f6b89da950b28354476acb0d7180ff7bd3fc6fb61874b2` |
| `docs/verification/artifacts/m1/test-results/t03-s02-unit-focused.log` | `312385074c45fc2364e3e4919ef4fdbda6e1b4a23d64a6f41a065b4dcf55be8e` |
| `docs/verification/artifacts/m1/test-results/t03-s02-architecture.log` | `3bde3b35e51d58ccafed40efd4eac373d3fcacf0de9708831bf0a1bcebe1cb3c` |
| `docs/verification/artifacts/m1/test-results/t03-s02-rls-regression.log` | `61454a2fadc130c027d84dab5b50dd6a11ee99520d39b6e71bc3f32e0dc35eac` |
| `docs/verification/artifacts/m1/test-results/t03-s02-s3-contract.log` | `bccd0ab73a67f2d43faa58496ff9528cc95db886b1dc115be90d496f208a9706` |
| `docs/verification/artifacts/m1/test-results/t03-s02-static-checks.log` | `919d91e218882ccbbae4b0c48d92cd2f2db0d024f68fcd7f361f6ecc3d8985a2` |
| `docs/verification/artifacts/m1/test-results/t03-s02-x0-regression.log` | `b11048cdf430fef3a987c844c82cbf72570eba23e2066d0d35a36f87263a2c88` |

> `ObjectKeyBuilder.cs` 共 127 行，其中非空非注释有效代码 95 行；`ObjectKeyGuardTests.cs` 共 198 行。`S01` 产物（`ObjectKeyRules.cs`、`StorageProfile.cs`、`ObjectKeyRulesTests.cs`）哈希与 `t03-s01-canonical-object-key.md` 记录一致、未改动；无新增 NuGet 包。

## 3. 规则与实现摘要

| 规则 | 实现结果 |
|---|---|
| 稳定错误码 | `ObjectKeyErrorCodes` 提供 `OBJECT_KEY_PREFIX_INVALID`、`OBJECT_KEY_INVALID_FORMAT`、`OBJECT_KEY_OUT_OF_PROFILE`、`OBJECT_KEY_TENANT_MISMATCH`；`ObjectKeyGuardException` 继承 `ArgumentException`，携带 `ErrorCode` 与 `ParamName`，异常消息不包含原始对象路径中的 PHI |
| 构造期前缀强校验 | `new ObjectKeyBuilder(tenantId, profileKeyPrefix)`：`TenantId` 为空 UUID 抛 `ArgumentException`；`profileKeyPrefix` 统一委托 `S01` 的 `ObjectKeyRules.NormalizeProfileKeyPrefix`，非法时包装为 `ObjectKeyGuardException`（`ErrorCode = OBJECT_KEY_PREFIX_INVALID`、`ParamName = profileKeyPrefix`，`InnerException` 为原始 `ArgumentException`），不复制或放宽前缀规则 |
| 只生成受控路径 | `Build(Guid objectId)` 直接委托 `ObjectKeyRules.Build(TenantId, objectId, ProfileKeyPrefix)`，输出 `{profileKeyPrefix}tenants/{tenantId}/objects/{objectId}`，不接收外部路径片段；空 UUID / 超 256 字节按 `S01` 纯函数规则拒绝 |
| 外部完整 key 规范形式守卫 | `EnsureWithinProfile(string? objectKey)`：null/空串、UTF-8 超过 256 字节、前导或尾随 `/`、`..`、`//`、反斜杠、空白、控制字符、非 ASCII 字符（含 `%2e%2e` 编码穿越）一律 `OBJECT_KEY_INVALID_FORMAT` 拒绝；随后要求严格匹配 `^(?<prefix>([A-Za-z0-9_-]+/)*)tenants/{小写 D 格式 UUID}/objects/{小写 D 格式 UUID}$`，大写 UUID、无连字符 `N` 格式、附加段、尾随 `/`、空（全零）`objectId` 均拒绝，且不静默 trim/改写 |
| 归属与前缀越界守卫 | 规范结构匹配后：提取前缀段必须与 `ProfileKeyPrefix` **完全相等**（`hospital-a/prod2/` 不得冒充 `hospital-a/prod/`；带前缀 Builder 拒绝无前缀 key，空前缀 Builder 拒绝带前缀 key），否则 `OBJECT_KEY_OUT_OF_PROFILE`；租户段必须等于 `TenantId` 小写 D 格式，否则 `OBJECT_KEY_TENANT_MISMATCH`；通过时原样返回该 key |
| 纯函数与零依赖 | `ObjectKeyBuilder` 无 I/O、无时间/随机/环境依赖，仅依赖 `ObjectKeyRules` 与编译期静态正则；无静默规范化或"纠正后放行"分支 |

## 4. 验证执行记录

| 验证项 | 命令/夹具 | 结果 |
|---|---|---|
| 锁定依赖还原 | `dotnet restore CloudVNA.sln --locked-mode` | 退出码 0（`t03-s02-restore.log`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` | 0 Warning / 0 Error（`t03-s02-build.log`） |
| 聚焦 S02 测试 | `dotnet test ... --no-build --filter "Requirement=CVNA-M1-T03-S02"` | 20/20 通过（`t03-s02-unit-focused.log`） |
| 全量单元回归 | `dotnet test tests/unit/CloudVNA.UnitTests/... -c Release --no-build` | 148/148 通过（原 128 + 新增 20；`t03-s02-unit.log`） |
| 架构测试回归 | `dotnet test tests/architecture/CloudVNA.ArchitectureTests/... -c Release --no-build` | 52/52 通过（`t03-s02-architecture.log`） |
| PostgreSQL RLS 回归 | `scripts/postgres/run-rls-primitive-tests.sh` | 41/41 通过（`t03-s02-rls-regression.log`） |
| S3 契约回归 | `scripts/storage/run-s3-provider-contract-tests.sh --logger "console;verbosity=detailed"` | 21/21 通过（`t03-s02-s3-contract.log`；不含单独运行的 TC-STO-017 内存场景） |
| 格式检查 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` | 退出码 0（无输出） |
| 静态检查 | Builder 存在性、错误码、复用 S01 前缀规则与公式、构造期包装配置错误码、穿越/斜杠/空白/控制/非 ASCII 拒绝、前缀/租户/对象三段校验、256 字节预算、无 I/O、测试 Trait 与属性循环、进度文档 04/05/09 同步 | `STATIC_CHECKS_PASS= True`（`t03-s02-static-checks.log`：`S02_BUILDER_TOTAL_LINES=127`、`S02_BUILDER_EFFECTIVE_LINES=95`、`S02_UNIT_FOCUSED_TOTAL_TESTS=20`、`S02_UNIT_TOTAL_TESTS=148`、`S02_DOC04_SYNC/S02_DOC05_SYNC/S02_DOC09_SYNC=True`） |
| X0 冻结证据回归 | `scripts/verify-x0-gate-t10-review.sh` | `PASS_COUNT=12 FAIL_COUNT=0`（`t03-s02-x0-regression.log`） |

### 聚焦测试明细（20 项 = 15 Theory 用例 + 5 Fact）

- **非法前缀拒绝矩阵（`TC-STO-003`，15 项 `Theory`）**：`null`、`../evil/`、`a/../../b/`、`/leading/`、`a\b/`、控制字符 `a/\u0001b/`、`a//b/`、纯空格、`bad space/`、缺尾 `/`、编码穿越 `%2e%2e/`、非 ASCII `a/\u00e9/`、`.hidden/`、`_leading/`、`-leading/` 全部抛 `ObjectKeyGuardException`，断言错误码 `OBJECT_KEY_PREFIX_INVALID`、参数名 `profileKeyPrefix` 与内层 `ArgumentException`。
- **前缀长度边界与合法形态**：127 字符 + `/` 合法并用 `ObjectKeyRules.Build` 交叉比对；128 字符 + `/` 与 300 字符 + `/` 均按 `OBJECT_KEY_PREFIX_INVALID` 拒绝；空字符串前缀按 PRD §7.2 合法并生成无前缀公式 key；合法多级前缀 `hospitals/h1/` 保留且无 `..`/`//`，`Build` 与 `EnsureWithinProfile` 结果一致。
- **`TC-STO-002` 伪造/越界 key 矩阵**：跨租户 key → `OBJECT_KEY_TENANT_MISMATCH`；他人前缀、前缀前缀伪造（`hospital-a/prod2/`）、带前缀 Builder 收无前缀 key、空前缀 Builder 收带前缀 key → `OBJECT_KEY_OUT_OF_PROFILE`；20 项伪造 key（null、空串、`../` 前导、`/` 前导、`//`、`\`、跨前缀 `..` 穿越、附加段、尾随 `/`、大写 UUID、`N` 格式 UUID、全零 `objectId`、空白、控制字符、非 ASCII、`%2e%2e` 尾段、超长 key）全部 `OBJECT_KEY_INVALID_FORMAT`；原合法 key 原样返回。
- **属性循环**：固定种子 `404` 生成 200 轮随机 `TenantId`/`ObjectId` 与 4 类前缀（空、`a/`、`hospital-a/prod/`、`tenant_01/region-1/`），断言本 Builder 的 `Build` 结果可被 `EnsureWithinProfile` 原样接受（接受数 `190–200`），跨租户 key 一律 `OBJECT_KEY_TENANT_MISMATCH`，6 类变异（`//`、追加 `/..`、前导 `/`、反斜杠、追加 `/extra`、大写 objectId）一律拒绝。

## 5. 验收判据对照与残余事项

| 判据 | 证据 | 结论 |
|---|---|---|
| `TC-STO-003` 前缀校验与非法输入拒绝 | 15 项非法前缀矩阵 + 长度边界 + `EnsureWithinProfile` 内 `..`/`//`/反斜杠/空白/控制/非 ASCII/编码穿越拒绝；非法前缀拒绝率 100%，不静默改写 | Pass（模块层） |
| `TC-STO-002` 伪造完整 ObjectKey 拒绝 | `ObjectKeyBuilder` 只按 `S01` 公式生成受控前缀路径；外部传入 key 必须严格等于本 Builder 可生成的规范形式，跨租户/跨前缀/非规范/穿越 key 100% 拒绝并返回稳定错误码 | Pass（模块层） |
| `S01` 规则复用与回归 | 构造期与 `Build` 均委托 `ObjectKeyRules`，`S01` 文件哈希未变；聚焦 20/20、单元 148/148、架构 52/52、RLS 41/41、S3 契约 21/21、格式通过、X0 12/12、构建 0 Warning / 0 Error | Pass |
| 不越界、不伪造 | 未宣称 `CVNA-M1-T03` 已完成或 `S03` `TC-MT-020` 矩阵已覆盖；未宣称 `ObjectKeyBuilder` 已接入 Gateway/应用命令层；未宣称真实 AWS（`R-022` 仍 Open）；未修改 M0/X0 冻结证据；无第二独立评审人 | 已标注 |

- **个人开发者签署**：`Hansen` 以角色帽权审阅 `ObjectKeyBuilder` 守卫规则、错误码语义、非法前缀/伪造 key 拒绝矩阵、200 轮属性循环、回归与静态检查，确认 `CVNA-M1-T03-S02` 完成。
- **父任务与进度**：`CVNA-M1-T03` 子任务 2/3 Done（`S01`/`S02`），父任务仍 `进行中`、按全量 AND `0%`；`M1` 子任务 `Done` 9/34（`26.47%`）、主任务 `2/10`、加权仍 `20%`；全项目子任务 `Done` 47/366（`12.84%`）、主任务 `12/100`、父任务层加权 `12.0%`；历史 X0 `10.0%` 短语保留。
- **残余事项**：`CVNA-M1-T03-S03` `TC-MT-020` 边界/跨租户交叉测试矩阵与最终证据；`ObjectKeyBuilder` 后续在入库链路/网关命令的接线；`R-022` Open；`X1` 未评审。

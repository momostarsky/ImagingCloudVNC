# CVNA-M1-T03-S03 交付与验证证据：ObjectKey 边界与跨租户交叉测试

## 1. 元数据

| 字段 | 值 |
|---|---|
| 需求编号 | `CVNA-M1-T03-S03` |
| 所属主任务 | `CVNA-M1-T03`（`S01`/`S02`/`S03` 全部 `Done`，父任务按全量 AND 为 `Done`/`100%`） |
| 里程碑 / 阶段 | `M1`（`执行中`，`E1 = Pass` 2026-12-31，按 `CR-Gate-2026-0001` 本地等价环境；`X1` 未启动） |
| 架构基线 | `CVNA-ARCH-1.2.1` |
| 基线提交 | `abc59e8`（`main`，`CVNA-M1-T03-S02` 合入后） |
| 取证日期（UTC） | `2027-01-01` |
| 依赖/契约依据 | PRD §7.2（Must）；ADR-002；`TC-MT-020`（边界与跨租户场景）；`CVNA-M1-T03-S03` 验收“测试全绿且无越权路径” |
| 验收范围 | 新增 `ObjectKeyBoundaryTests`（6 项聚焦测试：字节长度边界、前缀互为前缀矩阵、4×4×3 跨租户/跨 Profile 交叉矩阵、公共 API 无外部完整 key 覆盖入口反射证明、允许字符与 UUID 极值边界、250 轮 34 类病理变异/编码绕过拒绝）；新增 `StorageProfileObjectKeyIsolationTests`（真实 PostgreSQL RLS + `StorageProfile` + `ObjectKeyBuilder` 跨租户端到端联动，1 项集成测试）；不修改任何生产代码；归档 9 份日志与全量回归证据 |
| 非本子任务范围 | 新的 API/网关入参接线（后续入库与网关任务）；DB 复合外键 `(tenant_id, storage_profile_id)`（需等到引用 `storage_profile` 的业务表在后续里程碑建立后方可落地，`T01-S02` 已登记）；真实 AWS 补证 `R-022` 保持 Open；`X1` 未评审 |
| 个人开发者签署 | `Hansen`（个人开发者模式，按角色帽权自评；无第二独立评审人，不冒签外部角色） |

## 2. 产物清单与 SHA-256

| 产物 | SHA-256 |
|---|---|
| `tests/unit/CloudVNA.UnitTests/ObjectKeyBoundaryTests.cs` | `8f76774554a61d0acffcebbc76de47e820485e641e831fefb2ce60a34e5660f1` |
| `tests/integration/CloudVNA.RlsPrimitiveTests/StorageProfileObjectKeyIsolationTests.cs` | `e7e868bc2182503aba711930105827410c8e78df8114dd6befdd486e2e9131aa` |
| `docs/verification/artifacts/m1/test-results/t03-s03-restore.log` | `40d104602671164ab3958225da3e1c8cabd55f0251d6df6bc911d9d5a24f44ce` |
| `docs/verification/artifacts/m1/test-results/t03-s03-build.log` | `cabf1d3557fc75a697fd6e512c40d778d9130e1ece539c346a6c0920b8ea2322` |
| `docs/verification/artifacts/m1/test-results/t03-s03-unit-focused.log` | `7eaae2d324383e6e76460ff4fffa4244cff4417b37bb4c9825678debc260dc3f` |
| `docs/verification/artifacts/m1/test-results/t03-s03-unit.log` | `973b664deeadb71e3fca1b4ab1f8a924114d5825949a41c069488444ae07296c` |
| `docs/verification/artifacts/m1/test-results/t03-s03-architecture.log` | `9e1ae207f4d941d7649c7db37de65f60bb2acf9803853ddcc5557fed6d7ebcb7` |
| `docs/verification/artifacts/m1/test-results/t03-s03-rls-regression.log` | `a26980544ea53a424dc1cfbe99803fdaac4483081a57a76356371060f5fd6551` |
| `docs/verification/artifacts/m1/test-results/t03-s03-s3-contract.log` | `9ca59317ac23ef4321ab0a3c093680eedc1c0aaa63cef649b394100946ad0074` |
| `docs/verification/artifacts/m1/test-results/t03-s03-static-checks.log` | `de8fb71808206269fb78e3ee84422deed54e4376fec1bb7b6d4724508e9a4dcb` |
| `docs/verification/artifacts/m1/test-results/t03-s03-x0-regression.log` | `2d70917a09e4b683916a1d93529fa6f1df3358ee7d85d337915ec720c4642cb2` |

> `ObjectKeyBoundaryTests.cs` 共 413 行（6 项 `[Fact]`）；`StorageProfileObjectKeyIsolationTests.cs` 共 147 行（1 项 `[Fact]`）。生产代码未改动：`ObjectKeyRules.cs`（`11bc9590…`）、`ObjectKeyBuilder.cs`（`4536da8f…`）、`StorageProfile.cs`（`c39730c7…`）哈希与 `S01`/`S02` 产物一致，`git status --porcelain src` 为空；无新增 NuGet 包。

## 3. 测试覆盖摘要

| 测试 | 覆盖点 | 结果 |
|---|---|---|
| `Key_byte_length_boundary_accepts_only_canonical_keys_within_ownership_and_budget` | 最小合法 key 89 字节（空前缀）、Builder 最大合法 key 217 字节（128 字节前缀）均被原样接受；256 字节规范形状但归属其他前缀的 key → `OBJECT_KEY_OUT_OF_PROFILE`；257 字节 → `OBJECT_KEY_INVALID_FORMAT`；追加尾巴超 256 字节 → `OBJECT_KEY_INVALID_FORMAT`；`MaxObjectKeyBytes=256` | 通过 |
| `Prefixes_that_are_prefixes_of_each_other_never_cross_accept` | 10 个互为前缀/共享前缀段的前缀（`""`、`a/`、`a/b/`、`a/b/c/`、`a/bc/`、`ab/`、`ab/c/`、`hospital-a/prod/`、`hospital-a/prod/x/`、`hospital-a/prod2/`）两两交叉 90 次 + 跨租户 10 次 = 100 次探测；不同前缀 100% `OUT_OF_PROFILE`，同前缀跨租户 `TENANT_MISMATCH` | 通过 |
| `Cross_tenant_and_cross_profile_matrix_has_zero_unauthorized_accepts` | 4 租户 × 4 前缀 × 3 对象 = 48 个候选 key；16 个 Builder × 48 = 768 次探测：合法归属 48 次全部接受，跨前缀 576 次 `OUT_OF_PROFILE`，同前缀跨租户 144 次 `TENANT_MISMATCH`，未授权接受 = 0 | 通过 |
| `Public_builder_surface_has_no_external_object_key_override_entry` | 反射证明：`ObjectKeyBuilder` 仅有 `(Guid tenantId, string profileKeyPrefix)` 构造器、`Build` 仅接受 `Guid`、`EnsureWithinProfile` 仅接受单个 string 且原样返回、属性只读（`ProfileKeyPrefix`/`TenantId`），且 Builder 无公共静态方法（`Assert.Empty(publicStatic)`，覆盖 `FromKey(string objectKey)` 等静态覆盖入口）；不存在名为 `objectKey`/`fullKey`/`rawKey`/`storageKey`/`externalKey`/`path`/`key` 的参数入口；`ObjectKeyRules.Build` 仅 2 个重载且无单参数 `Build` | 通过 |
| `Prefix_character_boundaries_and_uuid_extremes_follow_canonical_rules` | 合法字符边界（`a_1-Z/`、数字开头 `1/2/`、128 字节混合允许字符前缀）被接受；11 类非法边界前缀（`.`/`+`/`@`/`:`/非 ASCII/制表/控制/空格/缺尾斜杠/双斜杠/129 字节）全部 `OBJECT_KEY_PREFIX_INVALID`；最小非空/最大 GUID 组合生成并接受；大写、`N`/`B`/`P` 格式 UUID、全零 `objectId` 被拒（对应 `INVALID_FORMAT`），全零租户 → `TENANT_MISMATCH` | 通过 |
| `Pathological_mutations_and_encoding_bypasses_are_all_rejected` | 固定种子 `503` 250 轮随机租户/对象/4 类前缀，每轮 34 类变异（`../`、前导/尾随斜杠、`//`、反斜杠、路径段注入、大小写/`N` 格式/全零 UUID 替换、空白/控制/非 ASCII、`%2e%2e`/`%2f`/`..%2f`、查询串/片段、`s3://`、全大写、前缀冒充、跨租户 key、多前缀段注入）>7,500 次探测：未授权接受 = 0，所有拒绝均返回稳定错误码集合内错误码 | 通过 |
| `StorageProfileObjectKeyIsolationTests.Profiles_loaded_from_db_and_their_object_keys_remain_tenant_and_profile_scoped` | 真实 PostgreSQL + RLS：租户 A 两个 Profile（`shared/prod/`、`hospital-a/prod/`，含跨租户同前缀）、租户 B 一个 Profile（`shared/prod/`）；EF 隔离读取 A=2、B=1；原表无租户上下文 0 行、A=2、B=1；3 个自有 key 全部接受，6 次跨租户/跨 Profile 探测全部按预期错误码拒绝（2 次 `TENANT_MISMATCH`、4 次 `OUT_OF_PROFILE`），未授权接受 = 0（日志指标 `tenantAProfiles=2 tenantBProfiles=1 rawNoContext=0 rawA=2 rawB=1 acceptedOwn=3 acceptedUnauthorized=0 crossTenantRejected=2 crossProfileRejected=4`） | 通过 |

## 4. 验证执行记录

| 验证项 | 命令/夹具 | 结果 |
|---|---|---|
| 锁定依赖还原 | `dotnet restore CloudVNA.sln --locked-mode` | 退出码 0（`t03-s03-restore.log`） |
| Release 构建 | `dotnet build CloudVNA.sln -c Release --no-restore` | 0 Warning / 0 Error（`t03-s03-build.log`） |
| 聚焦 S03 单元测试 | `dotnet test tests/unit/... --no-build --filter "Requirement=CVNA-M1-T03-S03" --logger "console;verbosity=normal"` | 6/6 通过（`t03-s03-unit-focused.log`） |
| 全量单元回归 | `dotnet test tests/unit/... -c Release --no-build` | 154/154 通过（原 148 + 新增 6；`t03-s03-unit.log`） |
| 架构测试回归 | `dotnet test tests/architecture/... -c Release --no-build` | 52/52 通过（`t03-s03-architecture.log`） |
| PostgreSQL RLS 回归（含新增 S03 集成测试） | `scripts/postgres/run-rls-primitive-tests.sh` | 42/42 通过（原 41 + 新增 1；`t03-s03-rls-regression.log`） |
| S3 契约回归 | `scripts/storage/run-s3-provider-contract-tests.sh --logger "console;verbosity=detailed"` | 21/21 通过（`t03-s03-s3-contract.log`） |
| 格式检查 | `dotnet format CloudVNA.sln --verify-no-changes --no-restore` | 退出码 0 |
| 静态检查 | 测试 Trait/6 项 Fact、边界/矩阵/反射/变异断言、集成联动、生产源码哈希未变、日志计数、文档 04/05/09 同步、治理配置检查 | `STATIC_CHECKS_PASS= True`（`t03-s03-static-checks.log`：`S03_UNIT_FACT_COUNT= 6`、`S03_UNIT_FOCUSED_PASSED_TESTS= 6`、`S03_UNIT_TOTAL_TESTS= 154`、`S03_ARCH_TESTS_PASSED= 52`、`S03_RLS_TESTS_PASSED= 42`、`S03_S3_CONTRACT_REGRESSION_PASSED= 21`、`S03_PUBLIC_STATIC_SURFACE_EMPTY= True`、`S03_PROD_SOURCE_UNCHANGED= True`、`S03_DOC04_SYNC/S03_DOC05_SYNC/S03_DOC09_SYNC= True`） |
| 治理配置检查 | `python3 scripts/ci/check-governance-config.py` | `result: PASS`、`findings: []` |
| X0 冻结证据回归 | `bash scripts/verify-x0-gate-t10-review.sh` | `PASS_COUNT=12 FAIL_COUNT=0`（`t03-s03-x0-regression.log`） |

## 5. 验收判据对照与残余事项

| 判据 | 证据 | 结论 |
|---|---|---|
| `TC-MT-020` ObjectKey 边界与跨租户场景测试全绿 | 6 项聚焦单测 + 1 项 PostgreSQL RLS 端到端集成测试；聚焦 6/6、单元 154/154、架构 52/52、RLS 42/42 全绿 | Pass |
| 无越权路径（ObjectKey 侧） | 768 次交叉矩阵探测未授权接受 = 0；100 次前缀互为前缀探测越界接受 = 0；>7,500 次病理变异未授权接受 = 0；反射证明无外部完整 key 覆盖入口；真实 DB + RLS 与 ObjectKeyBuilder 联动未授权接受 = 0 | Pass（模块与数据库联动层） |
| 测试不改变生产行为 | 生产源码哈希与 `S01`/`S02` 一致、`src/` 0 行变更；`S01`/`S02` 全部测试回归通过 | Pass |
| 不越界、不伪造 | 未宣称 DB 复合外键 `(tenant_id, storage_profile_id)` 已建立（引用表尚未建立）；未宣称 API/Gateway 入参接线完成；未宣称真实 AWS 补证完成（`R-022` 保持 Open）；未宣称 `X1` 通过；无第二独立评审人 | 已标注 |

- **个人开发者签署**：`Hansen` 以角色帽权审阅边界矩阵、交叉矩阵样本空间、病理变异清单、反射入口断言、RLS 端到端联动与全量回归，确认 `CVNA-M1-T03-S03` 完成。
- **父任务与进度**：`CVNA-M1-T03` 三子项全 `Done`，父任务按全量 AND 记 `Done`/`100%`；`M1` 子任务 `Done` 10/34（`29.41%`）、主任务 `3/10`（Done 率/平均子项 `30%`、加权 `32%`）；全项目子任务 `Done` 48/366（`13.11%`）、主任务 `13/100`、父任务层加权 `13.2%`；历史 X0 `10.0%` 保留；`M1` 阶段仍 `执行中`（`E1 = Pass`、`X1` 未评审、`GateDone(1)=0`）。
- **残余事项**：`TC-MT-020` 的 DB 复合外键 `(tenant_id, storage_profile_id)` 需待引用表落地后补建；`ObjectKeyBuilder` 在入库链路/网关命令的接线；`R-022` Open；`X1` 未评审。

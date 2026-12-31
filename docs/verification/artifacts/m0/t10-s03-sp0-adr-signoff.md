# `CVNA-M0-T10-S03` SP0 汇总与 ADR-011～021 签署材料证据

- 任务：`CVNA-M0-T10-S03`（`M0`，`CVNA-M0-T10` 第 3 个子任务）
- 关联验收：`docs/dev/08`（SP0 汇总与 ADR-011～021 签署材料）；`docs/dev/03 §4.1`（SP0 判定与硬门禁）；`docs/dev/07 §3.1/§4.5/§4.6`（ADR 状态与裁决记录）
- 评审基线：`main` `086f518400b92dbfd2e287ecd9bf947740596d99`（`CVNA-M0-T10-S02` 合并提交）
- 执行日期：2026-12-31（UTC）
- 执行与自评人：`Hansen`（个人开发者，按角色帽权自评签署）
- 结论：`CVNA-M0-T10-S03 = Done`；`SP0 = Pass（带条件）`；`ADR-011`～`ADR-021` 共 11/11 项为 `Accepted`；`E0 = Pass`；`X0` 仍为 `未启动`（本子任务不预填 `X0`）

## 1. 验收口径对照

| `docs/dev/08` 验收要求 | 实测结果 | 证据 |
|---|---|---|
| 汇总 SP0-A～D 结论与 M0 材料 | `m0-sp0-spike-report.md` 升版 `V1.0.0`，新增 §11 `SP0` 总门禁汇总与裁决：SP0-A `Pass`、SP0-B/C/D 有明确结论（`Go`/`Go（带环境限制）`/`Go（带适配条件）`），无 Must/Should 假设被证伪；环境限制按 `03 §4.1` 保留至 `M1 E1`/`M7 E7`；裁定 `SP0 = Pass（带条件）` | [m0-sp0-spike-report.md](../../../verification/m0-sp0-spike-report.md)、[t10-s03-verification.log](test-results/t10-s03-verification.log) |
| 汇总 ADR 评审卡与 M0 材料并组织签署（不代签） | 11 项 `ADR-011`～`ADR-021` 全部由 `Proposed` 裁决为 `Accepted`（采纳原默认方案，无红线项，无需 `CR-ADR`）；新增 11 份独立决策记录 `docs/decisions/ADR-011`～`ADR-021`，`07 §4.6` 签署纪要、PRD §3 状态表与 `m0-gate-review.md §2` 同步 | [07 §4.6](../../../dev/07_风险登记与ADR关闭计划.md)、[PRD §3](../../../ImagingFlow_Cloud_VNA_Architecture_PRD_V1.2.0.md)、[m0-gate-review.md](../../m0-gate-review.md#sp0-signoff)、[ADR 独立记录](../../../decisions/) |
| `SP0 = Pass` 或按结论处置 | SP0-A `Pass`；SP0-B/C/D 均未出现 Must/Should 假设被证伪；`SP0C-A01`–`A06` 由本子任务确认作为 `M6` 必须落地验证条件；环境限制为 `03` 明文允许。总门禁结论 `SP0 = Pass（带条件）`，未判 `Blocked`/`Rework` | [m0-sp0-spike-report.md §11](../../../verification/m0-sp0-spike-report.md)、[m0-gate-review.md §2](../../m0-gate-review.md#sp0-signoff) |
| ADR 状态与签署记录一致、无代签 | 11/11 状态在 PRD §3、`07` 卡片与 `07 §4.6` 裁决表均为 `Accepted`；每份独立决策记录含 `Hansen` 本人电子签署、日期 `2026-12-31` UTC 与评审基线 commit，与文件 SHA-256 一致；`ADR-018` 外部 Gateway 侧（R27）确认栏留空未代签，记为 `T10S03-L01`；`R27`/`R28` 在 SP0 与 ADR 均未代签 | [t10-s03-verification.log](test-results/t10-s03-verification.log)、[07 §4.6](../../../dev/07_风险登记与ADR关闭计划.md)、[ADR-018](../../../decisions/ADR-018-cross-repo-contract-truth.md) |
| 不预填 `X0` | `m0-gate-review.md §3` 明确 `X0` 尚未举行、不预填结论；`S04` 的 `m0-conformance-baseline.md`、`docs/dcs/dicomweb-capabilities-draft.json`、`m0-evidence-manifest.json`、`SHA256SUMS` 等不在本子任务生成 | [m0-gate-review.md §3](../../m0-gate-review.md)、[t10-s03-verification.log](test-results/t10-s03-verification.log) |
| 生产业务代码不夹带下一里程碑逻辑 | 相对评审基线 `086f5184...` 生产 `src/` 变更 0 个文件/0 行；未出现 `ShareGrant`/`share_grant` 红线实现 | [t10-s03-verification.log](test-results/t10-s03-verification.log)、[t10-s03-static-checks.log](test-results/t10-s03-static-checks.log) |

## 2. SP0 总门禁汇总结论

- **总结论**：`SP0 = Pass（带条件）`（2026-12-31，`CVNA-M0-T10-S03`）。
- **子项汇总**：

| 子项 | 分项结论 | `03 §4.1` 判定与条件 | 证据 |
|---|---|---|---|
| `SP0-A` | `Pass`（fo-dicom `5.2.6` 反向 N-EVENT-REPORT 6/6 PDU 断言、反射 18/18） | 核心可行性证明通过；夹具级验证边界与全链路/站点部署继续在 `M4`/`M6` 核验（`SP0A-L01`–`L06`） | [m0-sp0-spike-report.md](../../../verification/m0-sp0-spike-report.md) |
| `SP0-B` | `Go（带环境限制）`（MinIO 实测连通、AWS S3 夹具就绪） | 真实 AWS S3/KMS 凭据不可得属 `03` 允许环境限制；列为 `M1 E1` 硬门禁（`SP0B-L01`），未以 MinIO 冒充 AWS | [m0-sp0-spike-report.md](../../../verification/m0-sp0-spike-report.md)、[t10-s03-verification.log](test-results/t10-s03-verification.log) |
| `SP0-C` | `Go（带适配条件）`（首屏触发 4/18 DICOMweb 声明矩阵） | 无 Must/Should 假设被证伪；`SP0C-A01`–`A06` 确认并转 `M6` 必须落地验证，剩余 14 项声明留待 `M6` 补测（`SP0C-L01`–`L04`） | [t09-s04-sp0cd-conclusion-report.md](../../../verification/artifacts/m0/t09-s04-sp0cd-conclusion-report.md)、[m0-sp0-spike-report.md](../../../verification/m0-sp0-spike-report.md) |
| `SP0-D` | `Go（带环境限制）`（TLS 1.3 双向认证、证书指纹 + Calling AE 绑定、7 模式 User Identity 矩阵） | `M7-ID-01` 为 Must 默认底座；RadiAnt/MicroDicom 在 Linux headless 下 `unverified` 属 `03` 允许环境限制，保留限制模板并列为 `M7/E7` 补测（`SP0D-L01`） | [t09-s04-sp0cd-conclusion-report.md](../../../verification/artifacts/m0/t09-s04-sp0cd-conclusion-report.md)、[m0-sp0-spike-report.md](../../../verification/m0-sp0-spike-report.md) |

- **`SP0C-A01`–`A06` 确认（本子任务不改变 PRD §11.3–§11.4 声明矩阵，无需 CR）**：

| 编号 | 确认内容 | 落地里程碑 | 验收追踪 |
|---|---|---|---|
| `SP0C-A01` | `strict` 匹配按诚实能力声明保留，不夸大跨 Study/Series 模糊语义 | `M6` | `TC-DWEB-*` |
| `SP0C-A02` | `fuzzymatching=false` 接受并声明；`true` 行为契约测试固定（不做跨租户模糊匹配） | `M6` | `TC-DWEB-*` |
| `SP0C-A03` | 8 位 DICOM 标签查询键白名单/键名形式与租户隔离契约测试 | `M6` | `TC-DWEB-*` |
| `SP0C-A04` | studies/series `includefield` 逗号列表解析与样例标签契约测试 | `M6` | `TC-DWEB-*` |
| `SP0C-A05` | 分页默认/最大 `limit` 策略声明与契约测试 | `M6` | `TC-DWEB-*` |
| `SP0C-A06` | `frames` 的 `multipart/related; type=application/octet-stream; transfer-syntax=*` 协商纳入契约与 DCS 声明 | `M6` | `TC-DWEB-*` |

- **门禁状态边界**：`E0 = Pass`（2026-12-29 已通过）；`SP0 = Pass（带条件）`（本次 S03 评审）；`X0 = 未启动`（尚未举行、不预填）；`M0` 阶段仍 `执行中`，`M0` 准出 `0/10`。

## 3. `ADR-011`～`ADR-021` 裁决记录（11/11 `Accepted`）

- 依据 `07 §3.1` 第 4 条：11 项全部采纳原默认方案、核心结论不变、无红线项，一次性批量签署，无需另开 11 张 `CR-ADR`。
- 每份独立决策记录包含 `adrId`、标题、`status`、评审基线 commit、背景/决策/备选/后果、证据链接、遗留条件、PRD §3 同步确认与 `Hansen` 本人电子签署；完整字段以独立文件与 `07 §4.6` 为准。

| ADR | 标题 | 状态 | 独立决策记录（路径 / SHA-256） | 签署角色（均为 `Hansen`） | 证据与遗留条件 |
|---|---|---|---|---|---|
| `ADR-011` | 跨医院共享（V1.0 移出实现） | `Accepted` | [ADR-011-no-cross-hospital-sharing.md](../../../decisions/ADR-011-no-cross-hospital-sharing.md) / `c46302ad410dc3bae6fef41d06dec76ce5996a30299c5783ea9d357bddee3807` | R01、R08、R25 | [07 §4.6](../../../dev/07_风险登记与ADR关闭计划.md)；不建 `ShareGrant`/共享 API、不放宽 RLS 跨租户；无遗留 |
| `ADR-012` | 医疗级合规表述与 PHI 边界 | `Accepted` | [ADR-012-compliance-and-phi-boundary.md](../../../decisions/ADR-012-compliance-and-phi-boundary.md) / `2c6a7c7e75eaf84efea5f68eeb70dda9508b8868c77897e59e3cf5208bfeef79` | R24、R08、R01 | [07 §4.6](../../../dev/07_风险登记与ADR关闭计划.md)；不宣称 HIPAA 认证/绝对匿名；`M5`/`M8` 继续核验 |
| `ADR-013` | 5 薄 Host + 14 模块模块化单体 | `Accepted` | [ADR-013-hosts-and-modular-monolith.md](../../../decisions/ADR-013-hosts-and-modular-monolith.md) / `39e9d699baf1168a3a3e9a015fca5127208ff08fe327ef9c2abfa7345d40d03b` | R02、R01、R22 | [07 §4.6](../../../dev/07_风险登记与ADR关闭计划.md)；变更 Host 数须 `CR-ADR` |
| `ADR-014` | 共享 PostgreSQL + 强制 RLS + 分型上下文 | `Accepted` | [ADR-014-postgresql-rls-tenant-context.md](../../../decisions/ADR-014-postgresql-rls-tenant-context.md) / `1c241614f34d639634e388ef90b8b42397b87ff331ea484fc6f7b0fa86bd3331` | R02、R08、R01、R22 | [07 §4.6](../../../dev/07_风险登记与ADR关闭计划.md)；`M2` 双人审批、`M8` 生命周期联动继续核验 |
| `ADR-015` | 纯 PostgreSQL Outbox（无消息 Broker） | `Accepted` | [ADR-015-postgresql-outbox.md](../../../decisions/ADR-015-postgresql-outbox.md) / `9b95a5f5883acf4c14b3e48dc6cfa4ca9dc67406d0cf198f69bbce49484bb13d` | R02、R01、R20、R22 | [07 §4.6](../../../dev/07_风险登记与ADR关闭计划.md)；后续业务模块须使用原语 |
| `ADR-016` | Canonical Part 10 字节与 RFC 9530 Digest | `Accepted` | [ADR-016-canonical-part10-digest.md](../../../decisions/ADR-016-canonical-part10-digest.md) / `c2682a075626d6c61ca72750b6fffc7d8d71ebd5409137063db0f1d734b6119f` | R09、R04、R01、R08 | [07 §4.6](../../../dev/07_风险登记与ADR关闭计划.md)；真实 AWS/KMS 与契约细节在 `M1 E1`/`M3` 验证 |
| `ADR-017` | 两阶段流式上传（DB 事务不包对象写入） | `Accepted` | [ADR-017-two-phase-streaming-upload.md](../../../decisions/ADR-017-two-phase-streaming-upload.md) / `53e41808f9ce8bab718bebf29962c43081fbb5d86d0d7b119e3037c11fa99d36` | R09、R04、R01、R03 | [07 §4.6](../../../dev/07_风险登记与ADR关闭计划.md)；`M1` 孤儿 GC、`M3` 状态机与崩溃恢复 |
| `ADR-018` | 跨仓契约唯一真源与消费方式 | `Accepted` | [ADR-018-cross-repo-contract-truth.md](../../../decisions/ADR-018-cross-repo-contract-truth.md) / `3fed106fff13b0640b2868c6f6a9f6f1d0db2d1122658dbea60ad6c5cb39c9d6` | R01、R02、R22 | [07 §4.6](../../../dev/07_风险登记与ADR关闭计划.md)；外部 Gateway 维护者 R27 跨仓确认栏**未代签**、待本人填写，保留 `T10S03-L01`；`S04` 补契约快照 |
| `ADR-019` | SC 反向关联与 `G-SC-SITE` 站点门禁 | `Accepted` | [ADR-019-sc-reverse-association-g-sc-site.md](../../../decisions/ADR-019-sc-reverse-association-g-sc-site.md) / `34c97e2e301d3a3f117ca86229311b47a06eb2247714a7caf8feb6934b41155d` | R11、R08、R20、R01、R22 | [07 §4.6](../../../dev/07_风险登记与ADR关闭计划.md)；`M4` `TC-SC-*` 闭环与逐站点 `G-SC-SITE` 核验 |
| `ADR-020` | DICOMweb 完整声明与受控 STOW | `Accepted` | [ADR-020-dicomweb-declaration-controlled-stow.md](../../../decisions/ADR-020-dicomweb-declaration-controlled-stow.md) / `96c8ea5f528d3c2404928367fea48dba4aa3fef7b2f2a0bc89da10abce7d9d45` | R15、R01、R22、R08 | [07 §4.6](../../../dev/07_风险登记与ADR关闭计划.md)；`SP0C-A01`–`A06` 与剩余 14 项声明留待 `M6`；`S04` 冻结基线与 capabilities 草案 |
| `ADR-021` | Q/R 机器主体与受控 Retrieve 目标 | `Accepted` | [ADR-021-qr-machine-principal-retrieve-target.md](../../../decisions/ADR-021-qr-machine-principal-retrieve-target.md) / `713c16a7c32ed68adfad4a72e328c9dfdbda1536365cb8f6ae82e8d2b5d6244f` | R17、R07、R08、R01 | [07 §4.6](../../../dev/07_风险登记与ADR关闭计划.md)；RadiAnt/MicroDicom 未实测 `unverified`（`SP0D-L01`）留待 `M7/E7` 补测 |

- **状态与文档同步核对**：PRD ADR 总表 `ADR-011`–`ADR-021` 共 11 行均已为 `Accepted`；`07` 的 11 个 ADR 卡片当前 `status` 均为 `Accepted` 且 `reviewProgress=已签署`；`07 §4.6` 11 行独立记录路径/SHA-256 与本次 `sha256sum` 一致；`m0-sp0-spike-report.md` 与 `m0-gate-review.md` 已引用本证据与 `docs/decisions/`。

## 4. 签署记录与不代签声明

- **SP0 总门禁（`m0-gate-review.md §2.5`，9 个内管角色）**：`R01`、`R08`、`R22`、`R20`、`R11`、`R04`、`R15`、`R17`、`R25` 均由个人开发者 `Hansen` 按角色帽权本人电子签署，结论 `Pass（带条件）`，日期 `2026-12-31` UTC。
- **ADR 签署（`docs/decisions/ADR-011`～`ADR-021` 与 `07 §4.6`）**：必签内部角色均由 `Hansen` 按角色帽权本人电子签署，日期 `2026-12-31` UTC，无 `____`/空白占位符。
- **不代签声明**：外部角色 `R27`（Gateway 仓维护者代表）与 `R28`（院方代表）**未在本次 SP0 或 ADR 签署中代签**；`ADR-018` 的外部消费侧确认栏由 R27 本人填写，当前留待确认，记为 `T10S03-L01`。个人开发者模式无第二人独立复核，不虚构第二评审人。
- **`X0` 签署**：本子任务不举行 `X0`，不预填 `X0` 结论与签署表，留待 `CVNA-M0-T10-S04` 完成 `m0-conformance-baseline.md`、Evidence Manifest、`SHA256SUMS` 后再履行 `X0`。

## 5. 正式验证结果

- 执行命令：
  ```bash
  bash scripts/verify-sp0-adr-t10-s03.sh \
    > docs/verification/artifacts/m0/test-results/t10-s03-verification.log 2>&1
  ```
- 结果摘要（[完整日志](test-results/t10-s03-verification.log)）：
  - `SP0_SUMMARY_AND_GATE=PASS`：报告版本 `V1.0.0`、`SP0 = Pass（带条件）`、§11 汇总与 11.2 签署存在；`m0-gate-review.md` §2 已评审且 `X0` 仍为尚未举行、不预填。
  - `PRD_ADR_STATUS=PASS accepted=11/11`；`PLAN_ADR_STATUS=PASS accepted=11/11`。
  - `ADR_DECISION_FILES=PASS count=11 links=ok signatures=present blanks=0`。
  - `NO_PROXY_SIGN_STATEMENT=PASS external_R27=not_signed`；`REDLINE_NO_SHARE_GRANT=PASS`。
  - `ADR_ADJUDICATION_TABLE=PASS rows=11 signatures=present commit=086f5184...`；`SP0_DOCS_ADR_REFERENCES=PASS`。
  - `SRC_CHANGE_FILES=0`、`SRC_ZERO_CHANGE=PASS`。
  - 末行：`TC_T10_S03_VERIFICATION=PASS sp0=Pass_with_conditions adrs=11/11_Accepted internal_signatures=present external_R27=not_signed src_changes=0`。

## 6. 静态、构建与回归校验

- `dotnet restore CloudVNA.sln --locked-mode`、`dotnet build CloudVNA.sln -c Release --no-restore`、`dotnet format CloudVNA.sln --verify-no-changes --no-restore`：全部通过；`src/` 相对基线 0 行变更 — [t10-s03-static-checks.log](test-results/t10-s03-static-checks.log)
- 架构依赖测试：`52/52` 通过 — [t10-s03-architecture-tests.log](test-results/t10-s03-architecture-tests.log)
- 本次未修改任何生产 `src/` 或测试代码；仅新增 ADR 独立记录、同步文档与验证脚本。
- **CI 兼容性修复（PR #16 `sbom` 首次失败后）**：`scripts/ci/verify-sbom.py` 原实现以 `name` 为键覆盖版本，当解决方案中同一 NuGet 包存在多版本（`CloudVNA.TestDataGenerator` 的 `Microsoft.Extensions.Primitives 8.0.0` 与其余项目 `10.0.16`）时，校验结果依赖集合遍历顺序。已改为按 `name@version` 集合精确比较：同包多版本共存且与 lock 一致时 PASS，单版本不一致仍报 `版本不一致`，缺失/多出/版本集合不一致仍 FAIL；已用 CI 归档 SBOM 工件正向复验 PASS，并用篡改 `Npgsql` 锁副本负向复验退出码 1。不改变 `src/` 与生成器样本。

## 7. 复现命令

```bash
# 运行 S03 汇总与 ADR 签署一致性验证
bash scripts/verify-sp0-adr-t10-s03.sh

# 核对独立决策记录哈希与 07 §4.6 一致
sha256sum docs/decisions/ADR-*.md

# 复核工作区生产代码 0 变更
git diff --numstat 086f518400b92dbfd2e287ecd9bf947740596d99 -- src

# 静态与架构回归
dotnet restore CloudVNA.sln --locked-mode
dotnet build CloudVNA.sln -c Release --no-restore
dotnet format CloudVNA.sln --verify-no-changes --no-restore
dotnet test tests/CloudVNA.Architecture.Tests/CloudVNA.Architecture.Tests.csproj -c Release --no-build
```

## 8. 失败/限制项（如实保留）

- `T10S03-L01`：`ADR-018` 跨仓消费侧确认栏须由外部 Gateway 维护者代表（`R27`）本人填写；当前外部自然人未到位，**未代签**，不伪造外部已确认；该项不改变本仓内部 `Accepted` 裁决，但须在外部 `XGW-*`/契约消费确认时补齐。
- `T10S03-L02`：`SP0-B` 真实 AWS S3 测试桶与 AWS KMS 未实测（无凭据），按 `03 §4.1` 作为允许环境限制保留，列入 `M1 E1` 硬门禁；`SP0-D` RadiAnt/MicroDicom 在 Linux headless 下未实测（`unverified`），留待 `M7/E7` 补测。不得以 MinIO 或模拟结果替代上游真实验证。
- `T10S03-L03`：本次为个人开发者 `Hansen` 按角色帽权自评签署（无第二人独立复核、无外部人员会签），以及 `SP0C-A01`–`A06`、`SP0C-L01`–`L04`、`SP0B-L01`、`SP0D-L01`、`SP0A-L01`–`L06` 均继续作为后续里程碑（`M1`/`M4`/`M6`/`M7 E7`）必须核验的遗留条件；签署仅代表当前设计与 M0 证据状态。
- `T10S03-L04`：本子任务只完成 `SP0` 汇总与 ADR 签署材料，不生成 `CVNA-M0-T10-S04` 的 `m0-conformance-baseline.md`、`docs/dcs/dicomweb-capabilities-draft.json`、`m0-evidence-manifest.json`、`docs/verification/artifacts/m0/SHA256SUMS` 与 `contracts/openapi/v1/SHA256SUMS`；`X0` 尚未举行、未预填。
- `T10S03-L05`：`ADR-011`～`ADR-021` 均为设计/决策签署与约束确认，除已在现有 `src/`/Compose/Spike 工程中存在的原语外，不表示下游业务能力（多租户业务表、RLS 策略、SC 反向链路、DICOMweb 端点、Q/R 服务等）已实现；下游实现验收仍按对应 `M2`–`M8` 门禁执行。

## 9. 产物与日志 SHA-256

| 文件 | SHA-256 |
|---|---|
| `docs/decisions/ADR-011-no-cross-hospital-sharing.md` | `c46302ad410dc3bae6fef41d06dec76ce5996a30299c5783ea9d357bddee3807` |
| `docs/decisions/ADR-012-compliance-and-phi-boundary.md` | `2c6a7c7e75eaf84efea5f68eeb70dda9508b8868c77897e59e3cf5208bfeef79` |
| `docs/decisions/ADR-013-hosts-and-modular-monolith.md` | `39e9d699baf1168a3a3e9a015fca5127208ff08fe327ef9c2abfa7345d40d03b` |
| `docs/decisions/ADR-014-postgresql-rls-tenant-context.md` | `1c241614f34d639634e388ef90b8b42397b87ff331ea484fc6f7b0fa86bd3331` |
| `docs/decisions/ADR-015-postgresql-outbox.md` | `9b95a5f5883acf4c14b3e48dc6cfa4ca9dc67406d0cf198f69bbce49484bb13d` |
| `docs/decisions/ADR-016-canonical-part10-digest.md` | `c2682a075626d6c61ca72750b6fffc7d8d71ebd5409137063db0f1d734b6119f` |
| `docs/decisions/ADR-017-two-phase-streaming-upload.md` | `53e41808f9ce8bab718bebf29962c43081fbb5d86d0d7b119e3037c11fa99d36` |
| `docs/decisions/ADR-018-cross-repo-contract-truth.md` | `3fed106fff13b0640b2868c6f6a9f6f1d0db2d1122658dbea60ad6c5cb39c9d6` |
| `docs/decisions/ADR-019-sc-reverse-association-g-sc-site.md` | `34c97e2e301d3a3f117ca86229311b47a06eb2247714a7caf8feb6934b41155d` |
| `docs/decisions/ADR-020-dicomweb-declaration-controlled-stow.md` | `96c8ea5f528d3c2404928367fea48dba4aa3fef7b2f2a0bc89da10abce7d9d45` |
| `docs/decisions/ADR-021-qr-machine-principal-retrieve-target.md` | `713c16a7c32ed68adfad4a72e328c9dfdbda1536365cb8f6ae82e8d2b5d6244f` |
| `scripts/ci/verify-sbom.py` | `08cf82f09784fec96b705d36ca62da4f1de4d18c16020d8302c77757fd8adcaa` |
| `scripts/verify-sp0-adr-t10-s03.sh` | `390046b21d3dd7c16c8e91843dda7c8ca60b1911fa1e9fd71b51ab70ab6983c6` |
| `docs/dev/07_风险登记与ADR关闭计划.md` | `c85b0e3563d47aa7674c608c7851387cc6beb132406aaf531b0aeec8e8820ab0` |
| `docs/verification/m0-sp0-spike-report.md` | `bb9443f5e94cbfe17b8490294f63ea618f6656b5518b8a2f3581fd764acf70c0` |
| `docs/verification/m0-gate-review.md` | `9f5393a6e015e94c4705153ae683dd6ddc49d17bd2a1c95ad5c9c19887884abd` |
| `docs/ImagingFlow_Cloud_VNA_Architecture_PRD_V1.2.0.md` | `3557e8787e161f81fed72aed696b54ff91283384f5bdea63f1059fe5f97b26e5` |
| `test-results/t10-s03-verification.log` | `71d797cabcc688d2250a84a05ee67df856859403e2057ee10bf80c9a41fd241e` |
| `test-results/t10-s03-static-checks.log` | `2eec0132fab6375a728690648c45b9283d737858e8da640c5073e8a3f5fc92db` |
| `test-results/t10-s03-architecture-tests.log` | `8acd60bec25110e6f4f0315eccad04edad7e0b3d6920b256a63fd597bdc4a2e9` |

> 本证据文件自身不计入上表（避免循环哈希）。

## 10. C1–C4 自评与签署

- `C1`（设计与验收确认）：`1` — 按 `docs/dev/08` 汇总 `SP0-A`～`D`、确认 `SP0C-A01`–`A06`、`SP0 = Pass（带条件）`，并形成 11 份 ADR 独立决策记录与签署汇总。
- `C2`（实现合入受保护分支且构建通过）：`1` — 文档/验证脚本/ADR 记录变更经 PR 合入 `main`（PR 号与合并提交见进度同步记录）；`dotnet restore/build/format` 通过，生产 `src/` 0 行变更。
- `C3`（关联测试与质量门禁通过）：`1` — 汇总/门禁/ADR 状态/哈希/无代签/红线/`src` 零变更校验脚本 PASS，架构依赖测试 `52/52` 通过。
- `C4`（DoD 核验与证据归档）：`1` — 本证据、日志与 SHA-256 已归档；`X0` 未预填、外部 R27 未代签、限制项如实保留。

- 签署：`Hansen`（个人开发者，按角色帽权自评；不虚构第二评审人或外部代签），2026-12-31

# CVNA-M0-T10-S04 符合性基线、X0 准出材料与证据汇总

- **任务：** `CVNA-M0-T10-S04`
- **里程碑 / 门禁：** `M0` / `X0`（准出材料提交与核对表材料自检；`X0` 评审尚未举行，不预填结论与签署）
- **架构基线：** `CVNA-ARCH-1.2.1`
- **基线 commit：** `d0e85294066a850d3f5e671dd27fe0e075db73e5`（S04 工作分支 `feat/t10-s04-conformance-x0` 基于此提交；合入后以 `main` 合并提交为准）
- **生成时间（UTC）：** `2026-12-31T10:25:00Z`
- **编制角色：** 平台/后端架构师（个人开发者代号 `Hansen`，个人开发者模式按角色帽权自评）
- **状态：** `Final`（证据与材料提交件；`X0` 评审结论与签署留白）

> **事实诚实声明**：本文件汇总 `CVNA-M0-T10-S04` 真实产出的符合性基线、契约骨架、X0 准出材料与验证记录；所有数值来自本仓库真实文件、命令输出与原始日志。`X0` 评审尚未举行，本文件与 [m0-gate-review.md](../../m0-gate-review.md) §3 均不预填 `X0` 结论或任何角色签署；`M0` 仅按 `05 §3.2` 转入 `待准出评审`。个人开发者模式下无第二人独立复核，所有角色帽权签署均由 `Hansen` 本人完成或留白待后续评审。

---

## 1. 本子任务交付清单

| 类别 | 路径 | 说明 |
|---|---|---|
| A 类（符合性基线） | [m0-conformance-baseline.md](../../m0-conformance-baseline.md) | 框架/运行时/OHIF 版本冻结、镜像 digest、DCMTK/dcm4che 基线、NFR 基准硬件、`NFR-04` 索引规模、PITR RPO/RTO、CI 平台与依赖锁聚合哈希、测试数据版本与环境指纹、契约骨架摘要 |
| A 类（X0 材料核对表） | [m0-gate-review.md](../../m0-gate-review.md) §3 | `X0` 准出材料清单、`03 §4.1 ④` 8 项核对表逐项真实证据、通用底线 `G1`–`G7` 复选框行、`E1` 外部依赖责任人与到位确认方式、空白签署表（`#x0-signoff`） |
| A 类（契约骨架） | [openapi.yaml](../../../../contracts/openapi/v1/openapi.yaml)、[README.md](../../../../contracts/openapi/v1/README.md)、[json-schema](../../../../contracts/json-schema/v1/README.md) | OpenAPI 3.1.0 + JSON Schema Draft 2020-12 公共骨架（内部快照，非正式契约包 tag）；`check-contracts.py` 退出码 0、`sha256sum -c` 6/6 OK |
| A 类（SP0-C 声明矩阵） | [dicomweb-capabilities-draft.json](../../../dcs/dicomweb-capabilities-draft.json) | 仅声明 `SP0-C` 已证实的 4 个资源模板 / 5 个请求模式；`18` 项 PRD 矩阵中 `4` 项已证实、`14` 项未验证保持未声明 |
| B 类（Evidence Manifest） | [manifest/evidence-manifest-sp0-a.json](manifest/evidence-manifest-sp0-a.json)、[sp0-b.json](manifest/evidence-manifest-sp0-b.json)、[sp0-c.json](manifest/evidence-manifest-sp0-c.json)、[sp0-d.json](manifest/evidence-manifest-sp0-d.json)、[sp0.json](manifest/evidence-manifest-sp0.json)、[x0.json](manifest/evidence-manifest-x0.json) | 6 份批次 Manifest；索引见 [m0-evidence-manifest.json](../../m0-evidence-manifest.json) |
| B 类（测试汇总） | [test-summary.json](test-summary.json)、[test-results/test-summary.json](test-results/test-summary.json) | 两份字节一致；汇总 `M0` 关联 Must 用例 9 个、执行子测试 26 个、通过 26、失败 0、跳过 0 |
| B 类（哈希清单） | [SHA256SUMS](SHA256SUMS)、[contracts/openapi/v1/SHA256SUMS](../../../../contracts/openapi/v1/SHA256SUMS) | GNU `sha256sum` 清单；分别覆盖 `docs/verification/artifacts/m0/` 与契约骨架目录 |
| B 类（SP0 原始证据） | [sp0/](sp0/) | 18 个原始日志/JSON/JSONL 逐字节副本、`dcm4che-container-record.md`、`sp0-evidence-index.md` |
| B 类（环境与工具证据） | [t10-s04-environment-probe.log](test-results/t10-s04-environment-probe.log)、[t10-s04-dcm4che-probe.log](test-results/t10-s04-dcm4che-probe.log)、[t10-s04-static-checks.log](test-results/t10-s04-static-checks.log)、[t10-s04-contract-gate.log](test-results/t10-s04-contract-gate.log)、[t10-s04-architecture-tests.log](test-results/t10-s04-architecture-tests.log)、[t10-s04-architecture-tests.trx](test-results/t10-s04-architecture-tests.trx) | 环境指纹、dcm4che 容器 digest 探针、锁定还原/构建/格式/`src` 0 变更、契约门禁、架构测试 52/52 |
| B 类（覆盖率适用性探针） | [t10-s04-coverage-tool-probe.log](test-results/t10-s04-coverage-tool-probe.log) | 真实探针记录：`coverlet.collector 6.0.4` 在 .NET 10 上输出 0 模块空覆盖率；不作为正式覆盖率报告，见 §5 |
| B 类（验证日志） | [t10-s04-verification.log](test-results/t10-s04-verification.log) | `scripts/verify-conformance-x0-t10-s04.sh` 自检输出；验证脚本不修改仓库内容 |

---

## 2. 关键基线与哈希摘要

| 项 | 实测值 | 证据 |
|---|---|---|
| 依赖锁聚合哈希（排除 `.git`/`bin`/`obj`，70 个 `packages.lock.json`） | `81eb460e2d4f510be623d7fa87c59c1bac7719344d51d363a783aebc97914cf7` | [t10-s04-environment-probe.log](test-results/t10-s04-environment-probe.log) |
| PG 设置哈希（14 个参数排序文本） | `45ee92f490c196f9c517f751b0355115945df0c4cf53d54d67866502b48c8d31` | 同上 |
| 主机 OS 指纹（非容器；`PRETTY_NAME`/`VERSION_ID`/`uname -srm` 规范化 SHA-256） | `sha256:5c6284d7fd8424cdb890f440f54469af1f9e7359d3d3e21cca7b06f0b1c33249` | 同上 |
| 合同骨架内部快照（`contracts/openapi/v1/SHA256SUMS` 文件 SHA-256） | `7a255c8df3706285b9efeb68e474f53d1bc9afc8c3c065a876ca0b4b66c37a66` | [t10-s04-contract-gate.log](test-results/t10-s04-contract-gate.log)、[t10-s04-environment-probe.log](test-results/t10-s04-environment-probe.log) |
| dcm4che 镜像 | `dcm4che/dcm4che-tools:5.33.0@sha256:299502b872f26da686b1ca210621d3124a9da99c3cc930adf376d79d11c8dea1`（127 个工具入口；无 `echoscu`） | [t10-s04-dcm4che-probe.log](test-results/t10-s04-dcm4che-probe.log)、[sp0/dcm4che-container-record.md](sp0/dcm4che-container-record.md) |
| postgres 镜像 | `postgres:16@sha256:8c56a5f8982cf54400049fdfa1887ac6c3894f9a3c2e1c96646a69a7b9751084` | [t10-s04-environment-probe.log](test-results/t10-s04-environment-probe.log) |
| MinIO 镜像 | `minio/minio:RELEASE.2025-07-23T15-54-02Z@sha256:cbefcb479b0653c82bcafd1ff742b0ac45e0f48bf5daa683f999c1cc23ffaedb` | 同上 |
| ASP.NET 运行时镜像 | `mcr.m.daocloud.io/dotnet/aspnet:10.0@sha256:48d998547a4ababd526e52f9d11420393ca8671648025978813ec7f46feae8b4` | 同上 |
| 本地 Hosts 镜像 | `cloudvna-hosts:local`（本地构建镜像 ID `sha256:43241b3a740a971068d811aad4d17e9e8a5aec2e9d6d45de90d417457c9c912e`；无远端 registry digest） | 同上 |
| 测试数据版本 | `test-data-gen@1.0.0+seed=20261231` | [test-summary.json](test-summary.json) |
| 环境指纹 | `ENV-DEV`；16 vCPU Intel Ultra 7 255H / 30.84 GiB RAM / UMIS NVMe 953.9 GiB；`byosType=minio`（`SP0-B`/`SP0`/`X0`；未使用 BYOS 的批次如实记 `none`）；`byosRegion=local-compose`；`networkRttMs=0.040`；`pgVersion=16.16` | [t10-s04-environment-probe.log](test-results/t10-s04-environment-probe.log)、各 Manifest |

> 未纳入 `X0` Manifest `imageDigests` 的宿主镜像说明：本机另存 `postgres:16-alpine`、`postgres:19-alpine`、`mcr.m.daocloud.io/dotnet/sdk:10.0` 仅用于探索/宿主 SDK 环境，仓库的 M0 测试、Compose 与构建证链未使用这些镜像；按 `03 §3.2` 只登记实际使用的镜像，并在基线 §2 注记，避免“登记了但未使用”与“使用了但未登记”两类不一致。

---

## 3. 测试汇总与 20% 独立抽查记录

`test-summary.json` 汇总 `M0` 关联的 Must 用例（均来自 `02 §3.1` 权威集合，口径说明：`M0` 任务直接覆盖/承重的 9 个 Must TC）：

| TC | 类型 | 原始报告 | 执行/通过/失败/跳过 |
|---|---|---|---|
| `TC-MT-001` | Must | `test-results/t06-s02-integration-regression.trx` | 2 / 2 / 0 / 0 |
| `TC-MT-002` | Must | 同上 | 2 / 2 / 0 / 0 |
| `TC-MT-003` | Must | 同上 | 2 / 2 / 0 / 0 |
| `TC-MT-004` | Must | 同上 | 2 / 2 / 0 / 0 |
| `TC-MT-005` | Must | 同上 | 3 / 3 / 0 / 0 |
| `TC-MT-006` | Must | 同上 | 2 / 2 / 0 / 0 |
| `TC-SEC-010` | Must | 同上（`AuditAppendOnlyTests` 4 方法） | 4 / 4 / 0 / 0 |
| `TC-OPS-001` | Must | `test-results/t10-s01-compose-tc-ops-001.log` | 5 / 5 / 0 / 0 |
| `TC-SEC-016` | Must | `test-results/t06-s02-gitleaks-negative.log` 等 13 个日志/JSON（见 summary `rawReportPaths`） | 4 / 4 / 0 / 0 |
| **合计** | — | — | **26 / 26 / 0 / 0**（9 个用例全部通过） |

**独立抽查（`03 §3.3 G5`：QA 独立抽查 ≥20%）**：个人开发者模式下由 `Hansen` 以 QA 帽权执行机械抽查，抽查 `TC-MT-004`（原始 TRX 2 个方法）与 `TC-OPS-001`（原始日志 5 次运行），共 `2/9 ≈ 22.2%` 用例。抽查结果：
- `TC-MT-004`：`TenantContextPrimitiveTcTests.TC_MT_004_Interceptor_pool_1000_switches_leave_zero_cross_tenant_residue` 与 `RlsPrimitiveTests.TC_MT_004_Connection_pool_1000_switches_leave_zero_cross_tenant_residue` 在 TRX 中均为 `Passed`，与 `test-summary.json` 的 `2/2` 一致；
- `TC-OPS-001`：`t10-s01-compose-tc-ops-001.log` 明确记录 5 次 `TC_OPS_001_RUN ... PASS` 且 `TC_OPS_001_RESULT=PASS runs=5/5`，与 `5/5` 一致。
上述抽查记录由验证脚本自动断言（`G5_SPOTCHECK=PASS`）。

---

## 4. Evidence Manifest 生成与校验说明

- 6 份批次 Evidence Manifest 位于 `docs/verification/artifacts/m0/manifest/`，`schemaVersion="1.0"`、`milestone="M0"`、`evidenceId` 依次 `EV-M0-001`–`EV-M0-006`，无重复；
- 每份均含 `03 §3.2` 全部必填字段：`commitSha` 为已存在对象的 40 位全哈希（`git cat-file -t` 逐一验证）；`contractTag=null`、`contractSha256` 指向内部快照 `7a255c…`；`lockFileSha256`、`imageDigests`、`testDataVersion`、`environmentFingerprint`、UTC 时间窗（`startedAtUtc < finishedAtUtc`）、`taskIds` 符合 `^CVNA-M[0-9]-T(0[1-9]|10)$`；
- `SP0-A`–`SP0-D` 与 `SP0` 为探索性 Spike 证据，无正式 `TC-*` 执行断言，`caseIds=[]`、`passCount=failCount=skipCount=0`，并写入 `exploratoryNotes` 说明探索范围；`X0` 批次 `caseIds` 为 9 个 Must TC，`passCount=9`、`failCount=0`、`skipCount=0`（按 `03 §3.2` 的“去重用例数”口径，26 为子测试执行次数，明细在 `test-summary.json`）；
- `artifactPaths` 仅引用 `docs/verification/artifacts/m0/` 下由该目录 `SHA256SUMS` 覆盖的文件；`artifactSha256` 等长同序并与实际文件 SHA-256 完全一致；0 字节文件 `test-results/t09-s02-browser-failed-requests.jsonl`（负向断言“失败请求 0 条”的合法空产物）未放入 `artifactPaths`，但由 `SHA256SUMS` 覆盖并在本文件说明；
- `signOffRefs`：`SP0-A`–`SP0-D` 与 `SP0` 指向已签署的 `docs/verification/m0-gate-review.md#sp0-signoff`；`X0` 批次当前为 `[]`（`03 §3.2` 要求未签署前为空数组），待 `X0` 正式评审签署后由后续任务更新 Manifest、重算哈希并填入 `docs/verification/m0-gate-review.md#x0-signoff`；
- 顶层索引 [m0-evidence-manifest.json](../../m0-evidence-manifest.json) 汇总 6 份 Manifest 的路径与文件 SHA-256、顶层 A 类文档哈希、`SHA256SUMS` 哈希与版本绑定信息；索引自身不写自身哈希（由 `X0` 评审记录与 PR 描述确认）。

---

## 5. 覆盖率适用性与工具探针（诚实缺口）

- `M0` 真实业务代码现状：`src/modules/**/Application` 下 `0` 个真实 `.cs` 文件；`Domain` 下仅 `9` 个骨架/租户原语实体文件（含 `TenantContextModels.cs` 等，`CVNA-M0-T05` 前无业务功能），`M0` 的可执行断言主要落在 `Infrastructure` 原语与架构依赖测试；`M0` 不含业务 `Domain/Application` 实现；
- 本机 NuGet 缓存存在 `coverlet.collector 6.0.4`，已用真实命令探针尝试以 `--test-adapter-path` 采集；在 `.NET 10.0.405` 上产出空模块集（`line-rate="0" lines-valid="0"`），见 [t10-s04-coverage-tool-probe.log](test-results/t10-s04-coverage-tool-probe.log)。该结果**不作为正式覆盖率报告**，也未写入任何“覆盖率达标”结论；
- 仓库当前未在测试工程中引用覆盖率采集包，`M0` 各阶段未产出覆盖率报告；因此 `03 §3.3 G3` 的“Domain ≥80% / Application ≥80% / 分支 ≥70% / 核心状态机 ≥90%”在 `M0` 的适用性属于 `X0` 评审需明确裁决的事项：若 `X0` 要求 `M0` 也出覆盖率报告，需先补覆盖率采集工程配置与正式报告（将改变 `packages.lock.json` 聚合哈希并需更新基线 Manifest），本 S04 不擅自改锁文件、不伪造覆盖率数字。该项已作为 `m0-gate-review.md` §3 的未闭环/待评审确认项记录。

---

## 6. 限制与未决事项（`T10S04-L01`–`L08`）

| 编号 | 事项 | 当前事实与处理 |
|---|---|---|
| `T10S04-L01` | `M0` 无正式覆盖率报告 | 见 §5；以真实探针日志记录适用性缺口，`G3` 是否需补报告由 `X0` 评审裁决，本子任务不伪造数字 |
| `T10S04-L02` | `X0` 尚未举行 | 按 `05 §3.2`，本子任务只提交材料并完成核对表材料自检；`M0` 进入 `待准出评审`，不预填 `X0` 结论与 5 角色签署；Manifest `signOffRefs=[]` |
| `T10S04-L03` | 外部角色签署留白 | `R27`（Gateway 维护者代表）、`R28`（院方代表）未登记真实姓名、未代签；`T10S03-L01` 的 `ADR-018` 外部 `R27` 签署仍留白，`X0` 项 6“无空白待签项”须如实披露为待评审确认 |
| `T10S04-L04` | `E1` 外部依赖未就绪 | 真实 AWS S3 测试桶 ×2、独立 IAM、KMS Key 尚未提供；责任人与到位确认方式见 `m0-gate-review.md` §3；到位前 `E1` 不放行，不得以 MinIO 冒充 AWS |
| `T10S04-L05` | `SP0` 结论为 `Pass（带条件）` | `SP0` §2.1 结论为 `Pass（带条件）`，条件项（`SP0B-L01`、`SP0C-A01`–`A06`、`SP0D-L01`–`L04` 等）均有 MR/CR 或后续任务承接；`X0` 项 3 要求的 `SP0 = Pass` 与带条件结论的关系由 `X0` 评审确认，本文件不擅自改写 `SP0` 结论 |
| `T10S04-L06` | 0 字节负向断言文件 | `test-results/t09-s02-browser-failed-requests.jsonl` 为 0 字节合法负向断言产物，由 `SHA256SUMS` 覆盖但不进入 Manifest `artifactPaths` |
| `T10S04-L07` | 无正式契约包 tag | `M0` 无业务契约，`contractTag=null`；契约骨架以内部快照 `contracts/openapi/v1/SHA256SUMS` 摘要 `7a255c…` 绑定，正式 `contracts/v1.0.0` tag 留待 M1 按契约发布流程创建 |
| `T10S04-L08` | 本地构建镜像无远端 digest | `cloudvna-hosts:local` 记为 Docker 镜像 ID `sha256:43241b…` 与固定基础镜像 digest，不冒充 registry digest；已在基线与 Manifest `notes` 说明 |

---

## 7. 复核命令

```bash
# 1) 证据目录哈希全量复核（在 docs/verification/artifacts/m0 下执行）
cd docs/verification/artifacts/m0 && sha256sum -c SHA256SUMS

# 2) 契约骨架哈希与结构门禁
cd contracts/openapi/v1 && sha256sum -c SHA256SUMS
PYTHONPATH=/tmp/cvna-s04-pip310 /usr/bin/python3.10 scripts/ci/check-contracts.py --root contracts

# 3) S04 自动化自检（Manifest 字段/测试汇总/核对表/进度快照/src 0 变更）
bash scripts/verify-conformance-x0-t10-s04.sh

# 4) 生产源码 0 行变更
git diff --stat d0e85294066a850d3f5e671dd27fe0e075db73e5 -- src
```

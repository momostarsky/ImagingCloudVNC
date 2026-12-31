# CVNA-M0-T09-S04 — SP0-C/SP0-D 结论与报告汇总证据

- **子任务：** `CVNA-M0-T09-S04`（父任务 `CVNA-M0-T09`，`SP0-C` OHIF 版本与 DICOMweb 兼容 PoC + `SP0-D` Q/R over DICOM TLS 与桌面客户端 User Identity 调研）
- **执行日期：** `2026-12-31`（UTC）
- **执行基态：** 分支 `spike/sp0cd-t09-s04` 基于 `main` = `bbb4296555194cc98830d12072d20df308b15450`（`CVNA-M0-T09-S03` squash 合并提交）
- **子任务状态：** `Done`（`C1/C2/C3/C4 = 1/1/1/1`，`100%`）
- **执行与自评签署：** `Hansen`（个人开发者模式，按角色帽权自评，无第二人独立复核）
- **范围声明：** 本文件汇总 `SP0-C`（`CVNA-M0-T09-S01`、`S02`）与 `SP0-D`（`CVNA-M0-T09-S03`）的版本锁定、兼容结论、Go/No-Go、失败/限制项与 M7 身份模式矩阵，并将结论写入 [m0-sp0-spike-report.md](../../m0-sp0-spike-report.md) §7–§8（报告版本 `V0.3.0`）。本文件**不预填** `SP0` 总门禁结论、`X0` 准出结论或 `ADR-020`/`ADR-021` 的 `Accepted` 裁决（均属后续任务）。

---

## 1. 验收对照

| 验收项（`08` L147、`04 §3.4`） | 要求 | 实测/落实结果 | 证据 |
|---|---|---|---|
| 汇总版本锁定 | 汇总 OHIF 与协议栈版本锁定并保证可复核 | OHIF `@ohif/app@3.14.0`（commit `3d8d09ec...`、tarball SHA-256 `4e68a6d1...`、`dist` 292 文件/树摘要 `069dcefb...`、`official-prebuilt-dist-in-npm-tarball`）；fo-dicom `5.2.6`（assembly `5.2.6.0`，无 `Anonymous` 枚举）；DCMTK `3.6.6`（`getscu` 无 TLS 选项如实记录）；Node `v24.24.0`、npm `11.21.3` | [m0-sp0-spike-report.md](../../m0-sp0-spike-report.md) §7.2、§8.2；`t09-s04-summary.log` 的 `ohif_version_lock_matches_report=PASS`、`toolchain_and_user_identity_enum=PASS` |
| 汇总兼容结论 | 将 `SP0-C`/`SP0-D` 实测结论写入报告章节 | `SP0-C = Go（带适配条件）`：CT/MR 首屏非空像素、窗宽窗位交互、16 条同源请求无令牌、5 组在矩阵内全 `200`、1 组 `/thumbnail` 越界、14 项未触发与 `SP0C-A01`–`A06`；`SP0-D = Go（带环境限制）`：TLS 1.3 双向认证、证书指纹 + Calling AE 绑定、C-ECHO/C-FIND/C-GET、端口并行、DCMTK 交叉、User Identity 7 模式 | [m0-sp0-spike-report.md](../../m0-sp0-spike-report.md) §7.3–§7.5、§8.3–§8.7；`t09-s04-summary.log` 的 `report_sections_and_conclusions=PASS` |
| Go/No-Go 结论 | 给出分项 Go/No-Go 与条件/回退路径，且不预填总门禁 | 报告写明 `SP0-C = Go（带适配条件）`、`SP0-D = Go（带环境限制）` 及默认/回退/红线；`SP0 = 未举行`、`X0 = 未启动`；脚本断言报告不出现 `SP0 = Pass`/`X0 = Pass` | `t09-s04-summary.log` 的 `report_does_not_prefill_sp0_or_x0_gate=PASS` |
| M7 身份模式矩阵 | 将 M7 身份模式矩阵写入报告章节 | `M7-ID-01`–`M7-ID-07` 共 7 行（默认底座/可选增强/不支持需替代/禁止默认）与支持矩阵逐行一致；`RadiAnt`/`MicroDicom` 保持 `not-measured-environment-unavailable`、`unverified`，模板未预填 | [m0-sp0-spike-report.md](../../m0-sp0-spike-report.md) §8.5；`t09-s04-summary.log` 的 `m7_subject_identity_matrix_7_rows=PASS`、`desktop_clients_unmeasured_truthful=PASS` |
| 结论可复核且含失败/限制项 | 所有证据哈希与关键输出可复核；记录失败与限制 | 26 份 S01–S03 证据文件 SHA-256 逐项一致；S01/S02 失败 attempt 日志全部保留；限制项 `SP0C-L01`–`L04`、`SP0D-L01`–`L04` 已登记；S03 证据指纹表勘误以正式 manifest/log 更正 | `t09-s04-summary.log` 的 `prior_evidence_sha256_match=PASS`；报告 §7.6、§8.8；[t09-s03-sp0d-qr-tls-user-identity.md](t09-s03-sp0d-qr-tls-user-identity.md) 勘误注 |
| 报告链接有效 | 报告与证据文档中的相对链接全部指向真实文件 | 脚本解析报告与本文件全部 Markdown 相对链接并检查存在性，均无缺失 | `t09-s04-summary.log` 的 `report_links_resolve=PASS`、`s04_evidence_links_resolve=PASS` |
| ADR 回写（`04 §3.4` C4） | 两份 Spike 结论报告与 ADR 回写完成且证据链接落盘 | 已将 `SP0-C`/`SP0-D` 实证回写至 [07](../../../dev/07_风险登记与ADR关闭计划.md) 的 `ADR-020`/`ADR-021` 卡片（附报告与证据链接），**不改变 `Proposed` 状态**；`ADR-004` 映射在报告 §8 说明；最终裁决仍由 `CVNA-M0-T10-S03` 完成 | `t09-s04-summary.log` 的 `adr020_021_backwrite_keeps_proposed=PASS` |
| 生产代码红线 | `src/` 变更 0 行 | `src/` 工作树与相对 `main` 差异 0 行；两个 Spike 隔离检查与架构测试通过 | `t09-s04-isolation-check.log`；`t09-s04-architecture-tests.log` |

---

## 2. SP0-C 汇总结论依据

- **版本锁定（S01）：** `@ohif/app@3.14.0`，Git tag `v3.14.0` → `3d8d09ec78f62426782da4d8f1f7d3e9595dcdb4`；tarball SHA-256 `4e68a6d1008198b144131c1816d9747a278e2504f767bd46c98cc72aa6dce396`（二次下载复算一致）；`dist` 文件 `292`、树摘要 `069dcefb4f6f1ce74db597aa26d296d41f37a9c93aecbcf3bd7c60a1dbaf57c3`（二次解包复算一致）；构建方式 `official-prebuilt-dist-in-npm-tarball`。
- **首屏渲染与交互（S02）：** CT `nonBlackFraction=0.3422`/中心 `0.9769`、MR `0.7622`/中心 `1.0`；窗宽窗位拖拽改变像素 CT `218477`（`0.2327`）、MR `208409`（`0.222`），拖拽期请求数均为 `0`；overlay 与夹具一致（CT `W:400 L:40`、MR `W:1600 L:800`）。
- **请求矩阵（S02）：** 浏览器抓取 `16` 条 DICOMweb 请求（CT 8 + MR 8）与 mock 侧 `16` 条一一对应；全部同源、浏览器无 `Authorization`、无外部请求、无未捕获异常；PRD 声明 `18` 项中实际触发 `4` 个模板（`5` 组模式）且全部 `200`；`1` 组越界：`GET .../thumbnail?viewport=256,256`（`Accept: image/jpeg`，`404`，共 `2` 次）；`14` 项声明未被首屏触发。
- **适配清单：** `SP0C-A01`（`/thumbnail` 越界：改 `rendered`/`wadors` 或显式声明 `404`）、`SP0C-A02`（`fuzzymatching=false`）、`SP0C-A03`（8 位标签查询键）、`SP0C-A04`（`includefield` 逗号列表）、`SP0C-A05`（`limit=101` 分页策略）、`SP0C-A06`（`frames` 的 `multipart/related` Accept 形态），均为 `待 M6 实施确认`，S04 不擅选实现。
- **分项结论：** `SP0-C = Go（带适配条件）`；条件为 M6 落地 `SP0C-A01`–`A06`、在 DCS/Capabilities 与契约测试固定参数/媒体类型、补测未触发的 `14` 项声明；不得宣称矩阵全覆盖。

### 2.1 SP0-C 失败/限制项

| 编号 | 限制/失败项 | 影响 | 关闭计划 |
|---|---|---|---|
| `SP0C-L01` | 仅 npm 官方预构建 `dist/`，未源码重构建 | 生产可重复源码构建未验证 | M6 容器化锁定构建 + SBOM |
| `SP0C-L02` | 仅触发 `4/18` 声明资源，`14` 项未触发 | 不能宣称矩阵全覆盖 | M6 `TC-DWEB-*` 逐项补测 |
| `SP0C-L03` | `/thumbnail` 越界（`404`，2 次）且 `SP0C-A01`–`A06` 待定稿 | 越界/参数行为未在生产固定 | M6 选定并回归 |
| `SP0C-L04` | mock 为传输层桩、合成夹具；仅 Chrome Headless + SwiftShader | 不能替代 `TC-DWEB-*` 与真实环境 | 生产实现与 M6 真实夹具/浏览器矩阵复验 |
| 失败留痕 | S01 两次失败（网络停滞、mock CLI 缺陷）、S02 三次失败（直方图序列化、矩阵归一化、适配生成语法） | 均为脚本自身缺陷，已修复重跑 `PASS` | 5 份 attempt 日志全部保留，未覆盖/删除 |

---

## 3. SP0-D 汇总结论依据

- **版本与 API（S03）：** fo-dicom `5.2.6`（assembly `5.2.6.0`）；`DicomUserIdentityType` 枚举为 `Username`、`UsernameAndPasscode`、`Kerberos`、`Saml`、`Jwt`，**无 `Anonymous`**；DCMTK `3.6.6`；`.NET` `net10.0`。
- **TLS 与绑定（S03）：** 实测 `TLS 1.3` / `TLS_AES_256_GCM_SHA384`；`18` 次握手事件 = `15` 次可信 + rogue 拒绝 + 无证书拒绝 + 明文探测失败；注册客户端证书 SHA-256 指纹 + Calling AE 精确匹配接受；错误 Calling AE、未登记证书、rogue 证书、无客户端证书、明文探测均拒绝；证书指纹以 [t09-s03-fixture-manifest.json](test-results/t09-s03-fixture-manifest.json) 与 [t09-s03-support-matrix.json](test-results/t09-s03-support-matrix.json) 为准。
- **Q/R 操作（S03）：** `C-ECHO`（`Success`，服务端 `c_echo_request=5`）、`C-FIND` Study Root（返回 `1` 个 Study，`Pending`→`Success`）、`C-GET`（`2` 个实例，`2/2` 个 `C-STORE` 子操作 `Success`）；SC `:11113` 与 Q/R `:11112` 端口并行通过；DCMTK `echoscu`/`findscu` 退出码 `0`；`getscu` 本机构建无 TLS 选项已如实记录。
- **User Identity 7 模式：** 设备证书缺失模式（`allowDeviceCertOnly` 策略控制）、`Username`（策略拒绝）、`UsernameAndPasscode`（正确接受/错误拒绝，生产需凭据保管轮换）、`Kerberos`/`SAML`（可接收但无校验实现，策略拒绝，需替代）、`JWT`（HS256 校验通过、无效签名拒绝，生产需非对称/JWKS/轮换）。
- **M7 身份模式矩阵：** `M7-ID-01` 为 Must 默认底座（TLS 设备证书 SHA-256 指纹 + Calling AE，`principal_type=Device`）；`M7-ID-02/03` 为可选增强（需生产加固）；`M7-ID-04` 不得单独认证；`M7-ID-05/06` 不支持需替代；`M7-ID-07` 禁止默认。
- **桌面客户端：** `RadiAnt`/`MicroDicom` 为 `not-measured-environment-unavailable`、`versionMeasured=null`、各能力 `unverified`；不得虚构版本号或支持结论；`adr021KnownLimitationRecordTemplate`（`template-not-filled-until-client-measured`）与 `restrictedPrivateNetworkExceptionCrGateTemplate`（`template-not-approved`，含安全负责人书面批准条件）留待 `M7/E7` 实测回填。
- **分项结论：** `SP0-D = Go（带环境限制）`；环境限制为桌面客户端实测留待 `M7/E7`，其余限制见下表。

### 3.1 SP0-D 失败/限制项

| 编号 | 限制/未决项 | 影响 | 关闭计划 |
|---|---|---|---|
| `SP0D-L01` | `RadiAnt`/`MicroDicom` 未实测（Linux headless），字段均 `unverified` | 桌面客户端直连兼容性无实测结论 | `M7/E7` 合法授权 Windows 环境实测回填 |
| `SP0D-L02` | 本机 DCMTK `3.6.6` `getscu` 无 TLS 选项 | C-GET over TLS 仅由 fo-dicom 客户端验证 | 具备 TLS 支持的 DCMTK 构建复测（如需） |
| `SP0D-L03` | User Identity 生产化缺口（凭据保管/轮换/审计、JWT 仅 HS256、Kerberos/SAML 无实现） | 当前不等于生产身份方案 | M7 前完成加固或明确不支持声明 |
| `SP0D-L04` | 合成小夹具、单 Study、TLS 1.3 实测；未覆盖并发、传输语法矩阵、存储承诺、PACS 级联、生产 KMS/PKI | 仅验证关键路径 | M1/M7 后续测试补齐 |
| 失败留痕 | S03 正式首跑一次通过（`75/75`），无正式首跑失败 attempt | — | 15 份 S03 证据文件保留，S04 汇总日志留痕 |

---

## 4. 证据哈希复核与 S03 勘误

- S04 脚本对 S01–S03 共 `26` 份已入库证据文件逐项复算 SHA-256 并与历史证据文档登记值一致（`prior_evidence_sha256_match=PASS`），同时核对关键日志输出与请求矩阵/支持矩阵 JSON 结构（详见 `t09-s04-summary.log`）。
- **勘误：** [t09-s03-sp0d-qr-tls-user-identity.md](t09-s03-sp0d-qr-tls-user-identity.md) 的证书指纹表在入库时误抄预演阶段值；S04 复核时已按正式运行 `t09-s03-fixture-manifest.json` 与 `t09-s03-support-matrix.json` 更正并加勘误注，原始日志未改动。

---

## 5. ADR 回写映射

| ADR | 当前状态 | S04 处置 | 证据 |
|---|---|---|---|
| `ADR-004` | `Accepted（细化）` | 桌面客户端直连 DIMSE SCP、设备证书主体 + 可选 User Identity over DICOM TLS 的核心结论与 `SP0-D` 实测一致，无需 `CR-ADR`；X0 核验所需的 `SP0-D` 身份模式矩阵已落盘，`X7` 前复验 `TC-QR-001/002` | 报告 §8.5；[t09-s03-sp0d-qr-tls-user-identity.md](t09-s03-sp0d-qr-tls-user-identity.md)；`t09-s03-support-matrix.json` |
| `ADR-020` | `Proposed` | 实证回写至 [07](../../../dev/07_风险登记与ADR关闭计划.md) 卡片（`SP0-C` 结论与 `SP0C-A01`–`A06`、`SP0C-L01`–`L04` 链接）；**不改变 `Proposed` 状态**，`Accepted` 裁决由 `CVNA-M0-T10-S03` 完成 | 报告 §7；本文件；[07](../../../dev/07_风险登记与ADR关闭计划.md) |
| `ADR-021` | `Proposed` | 实证回写至 [07](../../../dev/07_风险登记与ADR关闭计划.md) 卡片（`SP0-D` 结论、`M7-ID-01`–`07`、桌面客户端未实测与两份模板链接）；**不改变 `Proposed` 状态**，`Accepted` 裁决与 `ADR-011`–`ADR-021` 最终签署由 `CVNA-M0-T10-S03` 完成 | 报告 §8；本文件；[07](../../../dev/07_风险登记与ADR关闭计划.md) |

---

## 6. 复现命令

```bash
# 1) 汇总校验（哈希、关键输出、报告/证据内容与链接、ADR/进度文档同步）
python3 spikes/sp0-c-ohif/scripts/check_t09_s04_summary.py \
  > docs/verification/artifacts/m0/test-results/t09-s04-summary.log 2>&1
# 2) 隔离检查（SP0-C 9 项 + SP0-D 11 项）
{
  bash spikes/sp0-c-ohif/scripts/verify-isolation.sh
  bash spikes/sp0-d-qr/scripts/verify-isolation.sh
} > docs/verification/artifacts/m0/test-results/t09-s04-isolation-check.log 2>&1
# 3) 架构测试
dotnet test tests/architecture/CloudVNA.ArchitectureTests/CloudVNA.ArchitectureTests.csproj --nologo -v:minimal \
  > docs/verification/artifacts/m0/test-results/t09-s04-architecture-tests.log 2>&1
```

---

## 7. S04 产物与日志 SHA-256

| 文件 | SHA-256 |
|---|---|
| `spikes/sp0-c-ohif/scripts/check_t09_s04_summary.py` | `2da00aada72cfca6523e0e689387bddcc1cb5b48554b9c0d9a6bcc0873e782f0` |
| `docs/verification/m0-sp0-spike-report.md` | `68de73372b3669f3c23fe6df5314458e6abfcba0a5e33e898b79a52678f881cc` |
| `docs/verification/artifacts/m0/t09-s04-sp0cd-conclusion-report.md` | 本文件自身不计入（避免循环哈希） |
| `docs/verification/artifacts/m0/test-results/t09-s04-summary.log` | `79a0b667875930eebed5db1a7cdb25bfa261121d4f0426d8c89daadabb74b5ee` |
| `docs/verification/artifacts/m0/test-results/t09-s04-isolation-check.log` | `3f1bf5e2b4a321a4b461f045fb3d61c4a2116dd851c55da0a2367565ea650bfc` |
| `docs/verification/artifacts/m0/test-results/t09-s04-architecture-tests.log` | `879a76a76a0ca4b8b2777fb81288d5bc94db0b08473eec07bf8013bdcb16b27e` |

---

## 8. 门禁口径与子任务自评

- **门禁口径：** `E0 = Pass`（不变）；`SP0 = 未举行`（`SP0-A`–`SP0-D` 分项结论均已建立，总门禁与 ADR 最终签署留待 `CVNA-M0-T10`）；`X0 = 未启动`。本文件不预填任何总门禁或准出结论。
- `C1`（方案/问题清单与测试夹具）：`1` — 汇总 `SP0-C`/`SP0-D` 已验证夹具、版本锁与限制项。
- `C2`（真实抓取/验证脚本实现）：`1` — 新增 `check_t09_s04_summary.py` 独立复核哈希、日志、矩阵 JSON、报告内容与链接，生产 `src/` 0 行变更。
- `C3`（可复现验证结果）：`1` — 汇总校验（`5/5 PASS`）、隔离检查（9+11 项）、架构测试（52/52）均真实执行并归档日志；失败 attempt 与限制项如实保留。
- `C4`（证据链接真实落盘）：`1` — 报告 `V0.3.0`、本证据文档、ADR 回写与全部相对链接已落盘并经脚本校验有效。
- **签署：** `Hansen`（个人开发者自评，2026-12-31 UTC；无第二评审人，不代签）。

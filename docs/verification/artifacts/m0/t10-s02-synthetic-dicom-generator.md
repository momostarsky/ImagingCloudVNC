# `CVNA-M0-T10-S02` 合成 DICOM 数据生成器证据

- 任务：`CVNA-M0-T10-S02`（`M0`，`CVNA-M0-T10` 第 2 个子任务）
- 关联验收：`docs/dev/08` 合成 DICOM 数据生成器；`docs/dev/02 §14` 合成样本约定
- 执行基态：`main` `957f51489e7858c6b81658cfa4f68ab7d6494e04`
- 执行日期：2026-12-31（UTC）
- 执行与自评人：`Hansen`（个人开发者）
- 结论：`CVNA-M0-T10-S02 = Done`（C1–C4 全满足；不预填 `SP0`/`X0`）

## 1. 验收口径对照

| `docs/dev/08` 验收要求 | 实测结果 | 证据 |
|---|---|---|
| 在测试工具项目内实现合成数据生成器 | 新增 `tests/tools/CloudVNA.TestDataGenerator`（.NET 10 控制台工具，纳入 `CloudVNA.sln`，不引用/不修改生产 `src/`） | [CloudVNA.TestDataGenerator.csproj](../../../../tests/tools/CloudVNA.TestDataGenerator/CloudVNA.TestDataGenerator.csproj)、[SyntheticDicomGenerator.cs](../../../../tests/tools/CloudVNA.TestDataGenerator/SyntheticDicomGenerator.cs) |
| 覆盖私有 Tag | `private-tag-nested.dcm` 同时含顶层私有 Creator/元素 `(0011,0010)/(0011,1001)`、嵌套 `RequestAttributesSequence` 内私有 Creator/元素 `(0013,0010)/(0013,1001)`，哨兵值 `SYNTHETIC_PHI_MARKER_S02_PRIVATE` 与 `SYNTHETIC_PHI_MARKER_NESTED_S02` | [t10-s02-verification.log](test-results/t10-s02-verification.log) dcmdump 输出与 `DCMDUMP_ASSERT` |
| 覆盖多帧 | `ct-multiframe.dcm`（CT，4 帧）与 `mr-multiframe.dcm`（MR，3 帧），均含 `NumberOfFrames`、`PerFrameFunctionalGroupsSequence (5200,9230)` 及确定性像素；dcmdump 断言 `IS [4]`、`IS [3]` | [t10-s02-verification.log](test-results/t10-s02-verification.log)、[index.json](test-results/t10-s02-samples/index.json) |
| 覆盖已知哈希 | 生成器内建默认种子 `20261231` 的 7 个样本预期 SHA-256 常量；生成时逐样本校验并输出 `KNOWN_HASH_CHECK=PASS`、`knownHashVerified=true`；不一致时工具以非零退出 | [SyntheticDicomGenerator.cs](../../../../tests/tools/CloudVNA.TestDataGenerator/SyntheticDicomGenerator.cs)、[manifest](test-results/t10-s02-samples/index.json) |
| 覆盖 Burned-in 样本 | `burned-in-yes.dcm`（CR，`YES` + 图像文字哨兵）、`burned-in-no.dcm`（CT，`NO`）、`burned-in-missing.dcm`（CR，缺失）；同时写入项目契约 Tag `(0012,0030)` 与 DICOM 标准 Tag `(0028,0301)`（缺失样本两者均不含） | [t10-s02-verification.log](test-results/t10-s02-verification.log) dcmdump 输出、见 §7 `T10S02-L01` |
| 样本可被 `dcmdump` 解析 | 7/7 样本 `dcmdump` 退出码 0；逐文件断言 PatientName 哨兵、PixelData、模态/帧数/私有 Tag/Burned-in Tag 全部通过 | [t10-s02-verification.log](test-results/t10-s02-verification.log)、[verify-synthetic-dicom-t10-s02.sh](../../../../scripts/verify-synthetic-dicom-t10-s02.sh) |
| 固定种子输出哈希可复现 | 同一默认种子 3 次独立生成（归档目录 + 2 个临时空目录），`diff -r` 两两零差异；另以 `--seed 20261232` 验证输出字节不同 | [t10-s02-verification.log](test-results/t10-s02-verification.log)、[index.json](test-results/t10-s02-samples/index.json) |
| 生产业务代码不夹带下一里程碑业务逻辑 | 生产 `src/` 变更 0 行；生成器仅位于 `tests/tools/` 测试工具项目 | [t10-s02-static-checks.log](test-results/t10-s02-static-checks.log) `SRC_CHANGE_LINES=0` |

## 2. 交付实现

### 2.1 工具与命令行

- 项目：`tests/tools/CloudVNA.TestDataGenerator/CloudVNA.TestDataGenerator.csproj`，`OutputType=Exe`、`IsTestProject=false`、`IsPackable=false`；fo-dicom 沿用根 `Directory.Packages.props` 锁定 `5.2.6`，锁文件为 `packages.lock.json`。
- 用法（必须显式传入种子与输出目录，避免隐式环境依赖）：
  ```bash
  dotnet run --project tests/tools/CloudVNA.TestDataGenerator -c Release -- \
    --seed 20261231 --output docs/verification/artifacts/m0/test-results/t10-s02-samples
  ```
- 输出：`index.json`（`schemaVersion=1`、生成器版本 `1.0.0`、seed、传输语法、哨兵与逐样本字节数/SHA-256/属性），以及 7 个 `.dcm` 文件。
- 自检：生成后立即重新打开每个文件校验传输语法（Explicit VR Little Endian）、SOP/PixelData 存在、多帧数、私有与嵌套私有 Tag、Burned-in 取值/缺失；任一失败退出码 1。默认种子下额外校验内置已知哈希，失败退出码 1。
- 确定性来源：固定日期/时间字段（`20260101`、`120000`）、确定性 `2.25.<decimal>` UID（由 `SHA-256("CloudVNA-S02|<seed>|<purpose>")` 派生）、确定性 SplitMix64 像素生成、无随机 Guid/当前时间/环境路径进入数据集；`DicomFile.Save` 生成完整 PS3.10 File Meta Information。

### 2.2 默认种子样本清单（`seed=20261231`）

| 样本 | 文件 | 字节 | SHA-256 | 模态 | 帧 | Burned-in | 顶层私有 Tag | 嵌套序列私有 Tag |
|---|---|---:|---|---|---:|---|---|---|
| `ct-single-frame` | `ct-single-frame.dcm` | 9440 | `90fcf73958eaf42544e7bb16d493d35b2ea86dbc0389f9d188295ada06b983bb` | CT | 1 | `NO` | 否 | 否 |
| `ct-multiframe` | `ct-multiframe.dcm` | 34342 | `63b5b586f0d0d1e9cc301669a4c437fa8e7666a947e88e7d713364ef61357c32` | CT | 4 | `NO` | 否 | 否 |
| `mr-multiframe` | `mr-multiframe.dcm` | 26066 | `74ff65b269e9b881a75d3f08dbba5d4bda4aaf41cc7ac681eb46c84b119ab429` | MR | 3 | `NO` | 否 | 否 |
| `private-tag-nested` | `private-tag-nested.dcm` | 9724 | `930734380df1d269f2ae757a2732692d57f6f07741825c3c9d9fa61be4364bce` | CT | 1 | `NO` | 是 | 是 |
| `burned-in-yes` | `burned-in-yes.dcm` | 9464 | `ef0c12fbd87e4dfe59287ad20d3cd1a2ba15bf6636f4511fcb531b14abcbc88a` | CR | 1 | `YES` | 否 | 否 |
| `burned-in-no` | `burned-in-no.dcm` | 9432 | `e00e9f4804286d4d29ea89f73d90cf03275a110d296a0ececc1d72307a8d3e57` | CT | 1 | `NO` | 否 | 否 |
| `burned-in-missing` | `burned-in-missing.dcm` | 9412 | `4f96097672aa2e16b3a1a04e7109af3390b2e7c54a4321f0e8e76cd00c3ee4dd` | CR | 1 | 缺失 | 否 | 否 |

所有样本均包含 `SYNTHETIC_PATIENT_XYZ^D_<01..07>` 患者名哨兵、`SYNTHPID_T01_<0001..0007>` 患者 ID、`SYNTHETIC_PHI_MARKER_S02_COMMENT` 患者注释哨兵、`SYNACC_S02_<0001..0007>` 检查号，以及 `64×64`、16 bit MONOCHROME2 未压缩像素；`burned-in-yes` 额外含 `ImageComments=SYNTHETIC_BURNED_IN_TEXT_S02`。

### 2.3 `dcmdump` 断言覆盖

- 全部 7 个文件：`dcmdump` 解析退出码 0；断言 `(0010,0010) PN [SYNTHETIC_PATIENT_XYZ^D_` 与 `(7fe0,0010) OW `。
- `ct-single-frame.dcm`：`(0008,0060) CS [CT]`、`(0012,0030) SH [NO]`、`(0028,0301) CS [NO]`。
- `ct-multiframe.dcm`：`(0028,0008) IS [4]`、`(5200,9230) SQ `。
- `mr-multiframe.dcm`：`(0008,0060) CS [MR]`、`(0028,0008) IS [3]`、`(5200,9230) SQ `。
- `private-tag-nested.dcm`：`(0011,0010) LO [CLOUDVNA_S02_TEST]`、`(0011,1001) LO [SYNTHETIC_PHI_MARKER_S02_PRIVATE]`、`(0040,0275) SQ `、`(0013,0010) LO [CLOUDVNA_S02_NESTED]`、`(0013,1001) LO [SYNTHETIC_PHI_MARKER_NESTED_S02]`。
- `burned-in-yes.dcm`：`(0008,0060) CS [CR]`、`(0012,0030) SH [YES]`、`(0028,0301) CS [YES]`、`(0020,4000) LT [SYNTHETIC_BURNED_IN_TEXT_S02]`。
- `burned-in-no.dcm`：`(0012,0030) SH [NO]`、`(0028,0301) CS [NO]`。
- `burned-in-missing.dcm`：`(0008,0060) CS [CR]`，且不含 `(0012,0030)` 与 `(0028,0301)`。

## 3. 运行环境与版本

- 主机：Linux，工作目录 `/home/dhz/proj/ImagingCloudVNC`
- 生成器版本：`1.0.0`（`GENERATOR_VERSION=1.0.0`）
- .NET SDK：`10.0.405`
- `dcmdump`：`v3.6.6 2021-01-14`（DCMTK）
- `fo-dicom`：`5.2.6`（中央包版本管理，锁文件已入库）
- 默认种子：`20261231`

## 4. 正式验证结果

执行命令：
```bash
bash scripts/verify-synthetic-dicom-t10-s02.sh \
  > docs/verification/artifacts/m0/test-results/t10-s02-verification.log 2>&1
```

结果摘要（[完整日志](test-results/t10-s02-verification.log)）：
- 归档生成：`SYNTHETIC_DICOM_GENERATOR=PASS`、`SAMPLES=7`、`KNOWN_HASH_CHECK=PASS`、`KNOWN_HASH_VERIFY_ALL=PASS`、`SYNTHETIC_DICOM_SELF_CHECK=PASS`。
- 三次独立生成复现：`REPRO_RUN1_VS_RUN2_ZERO_DIFF=PASS`、`REPRO_RUN2_VS_RUN3_ZERO_DIFF=PASS`。
- 种子敏感性：`SEED_SENSITIVITY=PASS seed=20261232_bytes_differ_from_20261231`，非默认种子输出 `KNOWN_HASH_CHECK=SKIPPED_NON_DEFAULT_SEED`。
- `dcmdump`：7/7 `DCMDUMP_PARSE ... result=PASS`，全部 Tag 断言通过。
- 末行：`TC_T10_S02_VERIFICATION=PASS samples=7 seeds=20261231 dcmdump=PASS reproducible=PASS known_hashes=PASS`。

## 5. 静态与回归校验

- `dotnet restore CloudVNA.sln --locked-mode`：通过；生成器 `dotnet build -c Release`：0 warning / 0 error；`dotnet format ... --verify-no-changes`：通过 — [t10-s02-static-checks.log](test-results/t10-s02-static-checks.log)
- 架构依赖测试：`52/52` 通过 — [t10-s02-architecture-tests.log](test-results/t10-s02-architecture-tests.log)
- `src/` 生产代码变更：0 行

## 6. 复现命令

```bash
# 生成默认种子样本并执行内置已知哈希/结构自检
dotnet run --project tests/tools/CloudVNA.TestDataGenerator -c Release -- \
  --seed 20261231 --output /tmp/cvna-s02-samples

# 执行完整验证（三次生成字节级对比 + dcmdump 解析与 Tag 断言）并归档日志
bash scripts/verify-synthetic-dicom-t10-s02.sh \
  > docs/verification/artifacts/m0/test-results/t10-s02-verification.log 2>&1

# 单独用 dcmdump 查看样本
for f in docs/verification/artifacts/m0/test-results/t10-s02-samples/*.dcm; do dcmdump "$f"; done
```

前置条件：.NET 10 SDK（含锁定依赖还原环境）与 DCMTK `dcmdump`；无需数据库、Docker 或网络服务。

## 7. 失败/限制项（如实保留）

- `T10S02-L01`：项目文档（`02 TC-EXP-007`、`03`/`04`/PRD）将 Burned In Annotation 记为 `(0012,0030)`，而 DICOM 标准中 `(0012,0030)` 为 `ClinicalTrialSiteID`，标准 Burned In Annotation 为 `(0028,0301)`。为同时满足项目契约与标准解析：Burned-in 非缺失样本在两个 Tag 写入相同 `YES`/`NO` 字符串（`(0012,0030)` 使用 SH VR、`(0028,0301)` 使用 CS VR）；缺失样本两者均不包含。`dcmdump` 将 `(0012,0030)` 显示为 `ClinicalTrialSiteID`（见验证日志）。`M8` 去标识/复核规则引擎实现前需明确采用的标准 Tag 或映射口径，本子任务不擅自改写规格。
- `T10S02-L02`：本次生成器覆盖 `M0-T10-S02` 要求的私有 Tag、嵌套序列私有 Tag、多帧、已知哈希与 Burned-in 样本；`docs/dev/02 §14` 中的压缩传输语法（JPEG Lossless 等）、非尾部 PixelData 合法/错误对照构造、非 ASCII 字符集（GB18030/ISO_IR 192 专项对照）、多帧引用序列完整性夹具、1 GiB 流式生成及 `S1`/`S2`/`S3` 负载档案（`--profile`/`--count`）不在本子任务交付范围，保留至对应后续里程碑实现。
- `T10S02-L03`：样本尺寸为 `64×64`、16 bit 的确定性小夹具（7 个文件合计约 132 KB），用于功能/哈希/解析校验，不代表真实临床规模或吞吐负载；全部内容为合成哨兵，不含真实 PHI。
- `T10S02-L04`：三次复现与 `dcmdump` 验证在本地 Linux/.NET 10.0.405/DCMTK 3.6.6 环境完成；跨平台（Windows/macOS）和不同 fo-dicom/字节序环境下的字节级一致性未在本子任务实测，按固定种子约定归档。

## 8. 产物与日志 SHA-256

| 文件 | SHA-256 |
|---|---|
| `tests/tools/CloudVNA.TestDataGenerator/CloudVNA.TestDataGenerator.csproj` | `203fa2bcd5b24deb2d64d2c314eaa3fac0edfd6ff5844dc1db57bf862a736f16` |
| `tests/tools/CloudVNA.TestDataGenerator/Program.cs` | `fe365e83143bc373f2dee6f6015bad9b8ef3571fc3ad1af5abbe650c2f7e8f79` |
| `tests/tools/CloudVNA.TestDataGenerator/SyntheticDicomGenerator.cs` | `080d98e1a3f73ff1dc2d672bcc2343fe506e5ce1c35187d6cb89e9c6e5da37da` |
| `tests/tools/CloudVNA.TestDataGenerator/packages.lock.json` | `ba25a5532c584a4c43176761347748f6a1aa3852061472f9d086c2e0a3404fd6` |
| `scripts/verify-synthetic-dicom-t10-s02.sh` | `cd7f53399534c319a3d2cde5259c1fcc2271fdadb1a6b67b1254b8b2888f1958` |
| `test-results/t10-s02-samples/index.json` | `6c648bdc143a4cb52a4779673d6e02400c795a9ef79ca1aa14410bbf48a72423` |
| `test-results/t10-s02-samples/ct-single-frame.dcm` | `90fcf73958eaf42544e7bb16d493d35b2ea86dbc0389f9d188295ada06b983bb` |
| `test-results/t10-s02-samples/ct-multiframe.dcm` | `63b5b586f0d0d1e9cc301669a4c437fa8e7666a947e88e7d713364ef61357c32` |
| `test-results/t10-s02-samples/mr-multiframe.dcm` | `74ff65b269e9b881a75d3f08dbba5d4bda4aaf41cc7ac681eb46c84b119ab429` |
| `test-results/t10-s02-samples/private-tag-nested.dcm` | `930734380df1d269f2ae757a2732692d57f6f07741825c3c9d9fa61be4364bce` |
| `test-results/t10-s02-samples/burned-in-yes.dcm` | `ef0c12fbd87e4dfe59287ad20d3cd1a2ba15bf6636f4511fcb531b14abcbc88a` |
| `test-results/t10-s02-samples/burned-in-no.dcm` | `e00e9f4804286d4d29ea89f73d90cf03275a110d296a0ececc1d72307a8d3e57` |
| `test-results/t10-s02-samples/burned-in-missing.dcm` | `4f96097672aa2e16b3a1a04e7109af3390b2e7c54a4321f0e8e76cd00c3ee4dd` |
| `test-results/t10-s02-verification.log` | `841bd48f75e38fb884ba961f3bfe5e2b4e247007db8156cdfa66f44acec01555` |
| `test-results/t10-s02-static-checks.log` | `706aae4b5326edd68d83c77a6ec0662a3016d64c2d9c45a61a588f9e7f47c871` |
| `test-results/t10-s02-architecture-tests.log` | `f5d892cc75192c4dc09954381625767683d3b5d4cde074750c0211972a498b24` |

> 本证据文件自身不计入上表（避免循环哈希）。

## 9. C1–C4 自评与签署

- `C1`（设计与验收确认）：`1` — 生成器限定在 `tests/tools/` 工具项目内，覆盖私有/嵌套私有 Tag、多帧、已知哈希、Burned-in 样本与 `dcmdump` 解析/固定种子复现验收。
- `C2`（实现合入受保护分支且构建通过）：`1` — 经 PR 检查合入 `main`（随后 PR 号与提交见进度同步记录）。
- `C3`（关联测试与质量门禁通过）：`1` — 7 个样本 `dcmdump` 解析及 Tag 断言通过、三次固定种子生成字节零差异、已知哈希 PASS、工具构建 0 warning、解决方案构建/格式通过、架构测试 52/52。
- `C4`（DoD 核验与证据归档）：`1` — 样本、清单、日志与哈希已归档；`src/` 0 行变更；未预填 `SP0`/`X0`。

- 签署：`Hansen`（个人开发者，主责自评；不虚构第二评审人），2026-12-31

# CVNA-M0-T09-S02 — SP0-C OHIF 数据源兼容与请求矩阵验证证据

- **子任务：** `CVNA-M0-T09-S02`（父任务 `CVNA-M0-T09`，`SP0-C` OHIF 版本与 DICOMweb 兼容 PoC）
- **执行日期：** `2026-12-31`（UTC）
- **执行基态：** 分支 `spike/sp0c-t09-s02` 基于 `main` = `c48c7639ca64aae4ec3068183fd121268fe65de6`（`CVNA-M0-T09-S01` squash 合并提交）
- **子任务状态：** `Done`（`C1/C2/C3/C4 = 1/1/1/1`，`100%`）
- **执行与自评签署：** `Hansen`（个人开发者模式，按角色帽自评，无第二人独立复核）
- **范围声明：** 本证据仅覆盖 `CVNA-M0-T09-S02`：OHIF `@ohif/app@3.14.0` 加载合成 CT/MR 序列、首屏非空像素、窗宽窗位交互、真实浏览器请求抓取与 PRD §11.3–11.4 声明矩阵比对及超出矩阵适配清单。`SP0-D` 属于 `CVNA-M0-T09-S03`；`SP0-C`/`SP0-D` 汇总结论属于 `CVNA-M0-T09-S04`。本文件**不预填** `SP0-C`/`SP0-D` 结论、`SP0` 总门禁结论或 `X0` 准出结论。

---

## 1. 验收对照

| 验收项 | 要求（`04` L435、`08` L143） | 实测结果 | 证据 |
|---|---|---|---|
| 合成 CT/MR 首屏渲染 | OHIF 打开合成 CT/MR 测试序列并渲染出非空像素 | 两个 Study 均加载成功（`/viewer?StudyInstanceUIDs=...`），4 张 frames 均 `200`；首屏视口 canvas 像素统计：CT `nonBlackFraction=0.3422`、中心裁剪 `0.9769`、`distinctLuminance=256`、亮度范围 `0–255`；MR `nonBlackFraction=0.7622`、中心裁剪 `1.0`、`distinctLuminance=201`、亮度范围 `0–238`；两张首屏截图 SHA-256 不同（`84c41daf…` / `34d240c2…`） | `t09-s02-run.log`（`ct_first_screen_nonempty_pixels=PASS`、`mr_first_screen_nonempty_pixels=PASS`、`ct_mr_first_screen_distinct=PASS`）；`t09-s02-render-stats.json`；`t09-s02-ct-first-screen.png`、`t09-s02-mr-first-screen.png` |
| 窗宽窗位交互 | 窗宽窗位交互正常 | 在视口 canvas 中心左键拖拽 (90,55)px 后截图：CT 改变像素 `218477`（`changedFraction=0.2327`，`maxLuminanceDelta=197`），MR 改变像素 `208409`（`changedFraction=0.222`，`maxLuminanceDelta=197`）；拖拽期间 DICOMweb 请求数均为 `0`；界面 overlay 显示 CT `W:400 L:40`、MR `W:1600 L:800`（与合成夹具一致） | `t09-s02-run.log`（`*_window_level_changes_pixels=PASS`、`*_window_level_no_network_requests=PASS`、`*_modality_and_voi_overlay=PASS`）；`t09-s02-*-after-wl.png`；`t09-s02-render-stats.json` |
| 请求抓取与矩阵比对 | 抓取 OHIF 实际请求的资源与参数，逐项对照 PRD §11.3–11.4 声明矩阵 | Chrome CDP 抓取到 `16` 条 DICOMweb 请求（CT 8 + MR 8），与 mock 侧 `16` 条一一对应（`browser_mock_request_parity=PASS`），全部同源、浏览器侧无 `Authorization` 头、无外部请求、无未捕获异常；`5` 组落在声明矩阵内且全部 `200`，`1` 组超出矩阵：`GET .../instances/{instance}/thumbnail?viewport=256,256`（`Accept: image/jpeg`，`404`，每模态 1 次） | `t09-s02-browser-requests.jsonl`；`t09-s02-mock-requests.jsonl`；`t09-s02-static-requests.jsonl`；`t09-s02-request-matrix.json` |
| 超出矩阵适配清单 | 对超出矩阵的请求形成明确适配清单 | 机器生成 `SP0C-A01`–`SP0C-A06` 共 6 项适配建议（1 项越界资源 + 5 项参数/媒体类型需在 DCS/契约测试固定），`decisionStatus` 均为“待 M6 实施确认/待 S04 汇总”，未擅自选定最终方案 | `t09-s02-request-matrix.json` 的 `adaptationList`；本文件 §5 |
| 生产代码红线 | `src/` 变更 0 行 | `src/` 工作树与相对 `main` 差异均为 0 行；`CloudVNA.sln` 无 `sp0-c` 引用；隔离检查 `9/9` PASS；架构测试 `52/52` PASS | `t09-s02-isolation-check.log`；`t09-s02-architecture-tests.log` |

> **诚实边界：** 合成夹具与 `mock_dicomweb.py --profile s02` 是 Spike 传输层桩，不是 DICOMweb 符合性实现，也不能替代业务 `TC-DWEB-*` 证据；14 项 PRD 声明资源在本次首屏流程中未被 OHIF 触发（见 §5.2），不能据此宣称“矩阵全覆盖”。`SP0-C` 分项结论尚未形成。

---

## 2. 测试环境与合成数据

### 2.1 运行方式

- `spikes/sp0-c-ohif/scripts/run-sp0c-s02.sh` 一次运行完成：随机空闲端口启动 `mock_dicomweb.py --profile s02`（`127.0.0.1`，日志 `t09-s02-mock-requests.jsonl`）与 `static_server.py`（`127.0.0.1`，托管 `vendor/ohif-3.14.0/dist/`，`--app-config app-config.s02.js`，`--bff-proxy-base http://127.0.0.1:<mockPort>`，日志 `t09-s02-static-requests.jsonl`）。
- 运行脚本每次随机生成 `SP0C_MOCK_TOKEN`（仅悬停于进程环境变量，不落盘、不打印、不进入 URL）；`static_server.py` 仅转发 `/dicomweb*` 的 `GET/HEAD` 到 mock 并注入 `Authorization: Bearer <token>`，浏览器侧无令牌。
- `scripts/capture_s02.mjs` 使用本机 `google-chrome`（Headless，SwiftShader 软件 WebGL）通过 CDP `Network`/`Runtime`/`Input`/`Page` 加载 CT、MR 两个 viewer URL，抓取请求/响应/控制台/失败请求，关闭 OHIF 引导与横幅遮罩后截图，再模拟窗宽窗位拖拽并截图。
- `scripts/verify_s02.py` 只读取本次真实产物，零依赖解码 PNG（8-bit RGB/RGBA 非交错），完成像素/差异统计、声明矩阵模板匹配、参数分类与适配清单生成，共 `43` 项断言。

### 2.2 合成夹具（`mock_dicomweb.py --profile s02`）

| 项目 | CT Study | MR Study |
|---|---|---|
| StudyInstanceUID | `1.2.826.0.1.3680043.10.999.2.1` | `1.2.826.0.1.3680043.10.999.2.2` |
| SeriesInstanceUID | `1.2.826.0.1.3680043.10.999.2.1.1` | `1.2.826.0.1.3680043.10.999.2.2.1` |
| SOPClassUID | `1.2.840.10008.5.1.4.1.1.2`（CT） | `1.2.840.10008.5.1.4.1.1.4`（MR） |
| 实例数 / 帧尺寸 | 2 实例 × 128×128 16-bit 灰度 | 2 实例 × 128×128 16-bit 灰度 |
| Window Center / Width | `40` / `400` | `800` / `1600` |
| RescaleIntercept | `-1024` | `0` |
| 像素来源 | 确定性函数生成（非真实患者数据） | 确定性函数生成（非真实患者数据） |
| 帧响应 | `multipart/related; type="application/octet-stream"; boundary=sp0c-frame-boundary` | 同左 |

- mock 保留 S01 全部鉴权/CORS/日志脱敏行为；`--profile s02` 新增 QIDO 过滤与 `limit/offset`、WADO Series Metadata、Frames、Instance Rendered（64×64 JPEG）；`/thumbnail` 刻意**不实现**并返回 `404 SP0C_MOCK_NOT_IMPLEMENTED`，以如实暴露 OHIF 默认配置的越界请求。
- mock 侧 `17` 条日志 = `1` 条 `/healthz` + `16` 条 DICOMweb 请求；全部 DICOMweb 请求 `authorizationPresent=true`、`authorized=true`、`tokenRedacted=true`（`mock_authorization_injected_by_bff=PASS`）。令牌明文未出现在任何证据文件中（`token_not_in_evidence_files=PASS`）。

---

## 3. 真实浏览器渲染与窗宽窗位结果

```text
# 摘自 t09-s02-run.log
SP0C_S02_SERVERS_READY static=http://127.0.0.1:43597 mock=http://127.0.0.1:57871
{"ok":true,"studies":{"ct":{"frameSeen":true,..."requests":8},"mr":{"frameSeen":true,..."requests":8}},"requests":16,"failures":0}
SP0C_S02_CHECK ct_first_screen_nonempty_pixels=PASS detail=canvasStats nonBlackFraction=0.3422 distinctLum=256 nonBlackPixels=321259 centerNonBlackFraction=0.9769 minMax=0-255
SP0C_S02_CHECK ct_window_level_changes_pixels=PASS detail=changedFraction=0.2327 changedPixels=218477 maxLuminanceDelta=197 meanBefore=74.42 meanAfter=60.34
SP0C_S02_CHECK ct_window_level_no_network_requests=PASS detail=requestsDuringWindowLevel=0
SP0C_S02_CHECK mr_first_screen_nonempty_pixels=PASS detail=canvasStats nonBlackFraction=0.7622 distinctLum=201 nonBlackPixels=715593 centerNonBlackFraction=1.0 minMax=0-238
SP0C_S02_CHECK mr_window_level_changes_pixels=PASS detail=changedFraction=0.222 changedPixels=208409 maxLuminanceDelta=197 meanBefore=38.64 meanAfter=35.55
SP0C_S02_CHECK mr_window_level_no_network_requests=PASS detail=requestsDuringWindowLevel=0
```

| 指标 | CT | MR |
|---|---|---|
| 首屏截图（1440×900） | `t09-s02-ct-first-screen.png`（67,713 bytes） | `t09-s02-mr-first-screen.png`（75,037 bytes） |
| 首屏视口 canvas 区域 | `1115×842`（x=287,y=51） | `1115×842`（x=287,y=51） |
| 首屏 `nonBlackFraction` | `0.3422` | `0.7622` |
| 首屏中心裁剪 `nonBlackFraction` | `0.9769` | `1.0` |
| 首屏 `distinctLuminance` / `min–max` | `256` / `0–255` | `201` / `0–238` |
| 首屏 `meanLuminance` / `stdLuminance` | `74.42` / `107.23` | `38.64` / `52.1` |
| 拖拽后截图 | `t09-s02-ct-after-wl.png`（78,052 bytes） | `t09-s02-mr-after-wl.png`（74,765 bytes） |
| 拖拽改变像素 / 比例 | `218477` / `0.2327` | `208409` / `0.222` |
| 拖拽 `maxLuminanceDelta` | `197` | `197` |
| 拖拽期间请求数 | `0` | `0` |
| 首屏截图 SHA-256 | `84c41dafa5af2e53c3a7b7d58475bbd54edddd72d412a96134880b34f74ea89c` | `34d240c235375a9231279f723566db2025e1b8f60f6085a886b123e4fabd8cd9` |
| 拖拽后截图 SHA-256 | `6e961c243b6ae6c4a6a545bebdaf5e50a79c083ed7b53e8986e482ed187bea95` | `a26fe1baba6bbcac3f026c45e15e8182f44979033e78502bbe0eb0112bb7441d` |

- 浏览器控制台 `24` 条记录（`log:10`、`timeEnd:10`、`log:error:2`、`warning:2`），无未捕获异常（`exceptionCount=0`）；出现的 error/warning 为 `/thumbnail` 404（见 §5.1 `SP0C-A01`），不影响主视口渲染。
- 浏览器网络侧：`16` 条 DICOMweb 请求全部 `authorizationPresentBrowser=false`、`originBrowser=null`、`baseUrl` 同源；`loadingFailed=0`；`externalUrls=[]`；`browser_never_sends_authorization=PASS`、`no_external_browser_requests=PASS`。
- 静态服务侧 `16` 条 `route:"bff-proxy"` 转发与浏览器请求同路径（`static_bff_proxy_forwarded_all_dicomweb=PASS`）；`/app-config.js` 由静态服务返回 `app-config.s02.js`（`status=200`，`static_served_custom_app_config=PASS`）。

---

## 4. OHIF 实际请求矩阵（对照 PRD §11.3–§11.4）

### 4.1 观测模式（`t09-s02-request-matrix.json`）

| # | 方法/资源模板 | 参数样例 | Accept | 次数 | 状态 | PRD 对照 |
|---|---|---|---|---|---:|---|---|
| 1 | `GET /dicomweb/studies` | `00100020=SP0C-S02-001/002&limit=101&offset=0&fuzzymatching=false&includefield=00081030,00080061,00080090,00100030` | `application/dicom+json` | 2 | 200 | 在矩阵内（PRD §11.3 QIDO-1；参数见适配项） |
| 2 | `GET /dicomweb/studies` | `StudyInstanceUID=…&limit=101&offset=0&fuzzymatching=false&includefield=00081030,00080061,00080090,00100030` | `application/dicom+json` | 4 | 200 | 在矩阵内（PRD §11.3 QIDO-1） |
| 3 | `GET /dicomweb/studies/{study}/series` | `includefield=00080021,00080031,0008103E,00200011` | `application/dicom+json` | 2 | 200 | 在矩阵内（PRD §11.3 QIDO-4） |
| 4 | `GET /dicomweb/studies/{study}/series/{series}/metadata` | 无 | `application/dicom+json` | 2 | 200 | 在矩阵内（PRD §11.4 Series Metadata） |
| 5 | `GET /dicomweb/studies/{study}/series/{series}/instances/{instance}/frames/1` | 无 | `multipart/related; type=application/octet-stream; transfer-syntax=*` | 4 | 200 | 在矩阵内（PRD §11.4 Frames；Accept 形态见适配项） |
| 6 | `GET /dicomweb/studies/{study}/series/{series}/instances/{instance}/thumbnail` | `viewport=256,256` | `image/jpeg` | 2 | 404 | **超出矩阵**（PRD §11.3/§11.4 未声明；PS3.18 资源表无 Thumbnail 资源） |

### 4.2 声明矩阵覆盖情况

- 声明矩阵共 `18` 项（PRD §11.3 QIDO `6` + WADO-RS 资源/元数据/Rendered `11` + `OPTIONS /dicomweb` Capabilities `1`）。
- 本次首屏流程实际触发 `4` 个声明模板（`GET /dicomweb/studies`、`/studies/{study}/series`、`/studies/{study}/series/{series}/metadata`、`.../frames/{frames}`），全部 `200`：`matrix_in_matrix_all_status_200=PASS`、`matrix_core_in_matrix_routes_200=PASS`、`matrix_frames_200_both_modalities=PASS`。
- **未被首屏触发 `14` 项**（`declaredButNotTriggered`，`matrix_declared_not_triggered_reported=PASS`）：`/dicomweb/series`、`/dicomweb/instances`、`/studies/{study}/instances`、`/studies/{study}/series/{series}/instances`、`GET /studies/{study}`、`GET .../series/{series}`、`GET .../instances/{instance}`、`/studies/{study}/metadata`、`.../instances/{instance}/metadata`、`/studies/{study}/rendered`、`.../series/{series}/rendered`、`.../instances/{instance}/rendered`、`.../frames/{frames}/rendered`、`OPTIONS /dicomweb`。这些声明项需要由其他 OHIF 视图/交互或后续契约测试覆盖，本子任务不将其记为“已验证”。

### 4.3 参数与媒体类型观察

| 资源模板 | 参数键 | 分类（`verify_s02.py`） | 说明 |
|---|---|---|---|
| `/dicomweb/studies` | `includefield`、`limit`、`offset` | `declared` | PRD §11.3 明文点名（按 PS3.18 10.6 实现） |
| `/dicomweb/studies` | `00100020` | `attribute-filter` | OHIF 以 8 位 DICOM 标签作查询键；PRD 未限定键名形式，且患者历史检查查询必须叠加租户/RBAC 隔离 |
| `/dicomweb/studies` | `StudyInstanceUID` | `other-observed` | PRD §11.3 未逐字列出，需在 DCS 声明并实现 |
| `/dicomweb/studies` | `fuzzymatching=false` | `ps3.18-not-named-in-prd` | PS3.18 10.6 QIDO 参数；PRD 未逐字列出 |
| `/studies/{study}/series` | `includefield` | `declared` | 同上 |
| `.../instances/{instance}/thumbnail` | `viewport=256,256` | `other-observed` | 越界资源参数，随 `SP0C-A01` 处理 |

---

## 5. 超出矩阵请求与适配清单（`SP0C-A01`–`SP0C-A06`）

### 5.1 越界请求详述

- 唯一超出 PRD 声明矩阵的请求模式：`GET /dicomweb/studies/{study}/series/{series}/instances/{instance}/thumbnail?viewport=256,256`，`Accept: image/jpeg`，每模态 1 次（共 2 次），mock 按设计返回 `404 SP0C_MOCK_NOT_IMPLEMENTED`。
- 触发原因：`@ohif/app@3.14.0` 默认配置 `thumbnailRendering: 'thumbnail'` + `thumbnailRequestStrategy: 'fetch'`（`app-config.s02.js` 保持默认以暴露真实行为）；PS3.18 资源表并无 Thumbnail 资源（Rendered 为 `/rendered`）。
- 影响：仅 OHIF 左栏缩略图 404 警告/警告日志；主视口 Canvas 已通过 `frames/1` 正常渲染（CT/MR 首屏非空像素与窗宽窗位验证均 PASS）。`matrix_out_of_matrix_thumbnail_identified=PASS`，`outOfMatrixPatterns=1`。

### 5.2 适配清单（`adaptationList`，均未定稿）

| 编号 | 类型 | 观测 | PRD 依据 | 影响 | 备选方案（记录，不在本子任务定稿） | 建议 | 决策状态 |
|---|---|---|---|---|---|---|---|
| `SP0C-A01` | 越界资源 `/thumbnail` | 2 次，`viewport=256,256`，`image/jpeg`，404 | PRD §11.3/§11.4 未声明，PS3.18 无 Thumbnail 资源 | 左栏缩略图 404；主视口不受影响 | ① `thumbnailRendering:'rendered'` 指向已声明的 Rendered Instance；② `thumbnailRendering:'wadors'` 走已声明 Frames；③ 保留默认，但 DICOMwebHost 对 `/thumbnail` 显式 404、不扩路由并在 DCS/Capabilities 如实声明不支持 | M6 优先评估 ①/② 使浏览器请求全部落入声明矩阵 | 待 `CVNA-M0-T09-S04` 汇总与 M6 实施确认 |
| `SP0C-A02` | 未逐字声明参数 `fuzzymatching` | `fuzzymatching=false` | PRD §11.3 仅点名 `includefield`、`limit/offset` | 严格拒绝未声明参数会破坏 OHIF 默认 QIDO | ① 接受 `false` 并声明，`true` 行为在契约测试固定；② 按 PS3.18 10.6 实现模糊匹配并限制租户范围 | 接受 `false` 并在 DCS/OPTIONS 声明 | 待 M6 实施确认 |
| `SP0C-A03` | 属性查询键名形式 | `00100020`（8 位标签键）与 `StudyInstanceUID`（关键字）混用 | PRD §11.3 QIDO 属性集合按 PS3.18 10.6，未限定键名形式 | 仅支持一种键名会漏召回；`00100020` 历史检查查询存在跨租户风险 | ① 同时接受标签键与标准关键字并映射白名单；② 历史检查查询必须叠加 `TenantId` + RBAC | DCS 声明可查询属性白名单与键名形式，纳入契约测试 | 待 M6 实施确认 |
| `SP0C-A04` | `includefield` 逗号列表 | `00081030,00080061,00080090,00100030`（studies）；`00080021,00080031,0008103E,00200011`（series） | PRD §11.3 声明 `includefield` 按 10.6 实现 | 忽略会致 Study/Series 列表列缺失 | 解析逗号分隔标签集合并返回默认属性 + 指定属性；未知/非白名单标签忽略或 400 需一致并在 DCS 声明 | 实现逗号列表解析并补充契约测试 | 待 M6 实施确认 |
| `SP0C-A05` | 分页默认值 | `limit=101&offset=0` | PRD §11.3 声明 `limit/offset` 按 10.6 实现，未规定默认页大小 | 无上限放大查询成本；硬拒绝 101 破坏 OHIF 列表/历史检查 | 设置服务端最大 `limit` 上限（超限截断或 400，按 DCS 声明）；正确处理 `offset` 与无结果 `204` | DCS 声明默认/最大 `limit` 策略并覆盖 `limit=101` 测试 | 待 M6 实施确认 |
| `SP0C-A06` | Frames 媒体类型协商 | `Accept: multipart/related; type=application/octet-stream; transfer-syntax=*`（`type` 值无引号） | PRD §11.4 Frames 为 M，要求含 `application/octet-stream`；未逐字声明无引号 `type` 与 `transfer-syntax=*` 形态 | 严格 RFC 解析可能拒绝该头（OHIF `omitQuotationForMultipartRequest=true`） | ① 兼容无引号参数与 `transfer-syntax=*`，按未压缩 Explicit VR LE 返回 multipart/related；② 不支持的 transfer-syntax 按 PS3.18 返回 406 并列出可接受类型 | 纳入 M6 DICOMweb 契约测试与 DCS 媒体类型声明 | 待 M6 实施确认 |

> 以上清单由 `verify_s02.py` 基于真实抓取日志机器生成（`t09-s02-request-matrix.json` 的 `adaptationList`），本子任务只记录实测、影响与备选，不替代 `CVNA-M0-T09-S04` 的 `SP0-C` 结论，也不替代 M6 的 `DCS` 声明与契约测试。

---

## 6. 验证执行记录

```bash
# 1) S02 主验证（启动 mock+静态服务 → Chrome 抓取截图 → 43 项矩阵/像素验证）
SP0C_EVIDENCE_DIR="$PWD/docs/verification/artifacts/m0/test-results" \
  bash spikes/sp0-c-ohif/scripts/run-sp0c-s02.sh \
  > docs/verification/artifacts/m0/test-results/t09-s02-run.log 2>&1
# 2) 隔离与生产代码红线检查
bash spikes/sp0-c-ohif/scripts/verify-isolation.sh \
  > docs/verification/artifacts/m0/test-results/t09-s02-isolation-check.log 2>&1
# 3) 架构测试
dotnet test tests/architecture/CloudVNA.ArchitectureTests/CloudVNA.ArchitectureTests.csproj --nologo -v:minimal \
  > docs/verification/artifacts/m0/test-results/t09-s02-architecture-tests.log 2>&1
```

关键输出摘录（均来自上述真实日志）：

```text
SP0C_S02_SERVERS_READY static=http://127.0.0.1:43597 mock=http://127.0.0.1:57871
SP0C_S02_CHECK browser_requests_captured=PASS detail=count=16
SP0C_S02_CHECK browser_never_sends_authorization=PASS detail=recordsWithAuth=0
SP0C_S02_CHECK browser_requests_same_origin=PASS detail=baseUrl=http://127.0.0.1:43597 nonMatching=0
SP0C_S02_CHECK no_external_browser_requests=PASS detail=externalUrls=[]
SP0C_S02_CHECK no_failed_dicomweb_requests=PASS detail=loadingFailed=0
SP0C_S02_CHECK no_uncaught_browser_exceptions=PASS detail=exceptionCount=0
SP0C_S02_CHECK mock_authorization_injected_by_bff=PASS detail=entries=16 authorizedAll=True
SP0C_S02_CHECK mock_all_requests_token_redacted=PASS detail=mockEntries=17
SP0C_S02_CHECK browser_mock_request_parity=PASS detail=browser=16 mock=16 parity=True
SP0C_S02_CHECK static_bff_proxy_forwarded_all_dicomweb=PASS detail=bffEntries=16 browserEntries=16 samePaths=True
SP0C_S02_OUT_OF_MATRIX method=GET template=/dicomweb/studies/{uid}/series/{uid}/instances/{uid}/thumbnail queryKeys=['viewport'] statuses=[404] count=2 accept=image/jpeg
SP0C_S02_CHECK matrix_core_in_matrix_routes_200=PASS detail=missing=[]
SP0C_S02_CHECK matrix_frames_200_both_modalities=PASS detail=frames200Requests=4
SP0C_S02_CHECK matrix_in_matrix_all_status_200=PASS detail=non200=[]
SP0C_S02_CHECK matrix_out_of_matrix_thumbnail_identified=PASS detail=patterns=1 template=/dicomweb/studies/{uid}/series/{uid}/instances/{uid}/thumbnail
SP0C_S02_CHECK matrix_adaptation_list_generated=PASS detail=adaptations=['SP0C-A01', 'SP0C-A02', 'SP0C-A03', 'SP0C-A04', 'SP0C-A05', 'SP0C-A06']
SP0C_S02_CHECK matrix_declared_not_triggered_reported=PASS detail=notTriggered=14 includesRendered=True
SP0C_S02_CHECK token_not_in_evidence_files=PASS detail=leakedFiles=[]
SP0C_S02_CHECK app_config_uses_same_origin_dicomweb=PASS detail=config=app-config.s02.js
SP0C_S02_CHECK app_config_keeps_default_thumbnail_strategy=PASS detail=thumbnailRendering='thumbnail' imageRendering='wadors'
SP0C_S02_CHECK app_config_contains_no_token_or_authorization_header=PASS detail=length=1755
SP0C_S02_CHECKS=43/43
SP0C_S02_RESULT=PASS
SP0C_S02_RUN=PASS
```

```text
ISO_CHECK src_unchanged=PASS srcDiffLines=0
ISO_CHECK src_no_sp0c_refs=PASS matches=0
ISO_CHECK mock_and_static_only_in_spikes=PASS files=2 path=spikes/sp0-c-ohif
ISO_CHECK no_secret_literals=PASS matches=0
SP0C_S01_ISOLATION=PASS checks=9
Passed!  - Failed:     0, Passed:    52, Skipped:     0, Total:    52
```

---

## 7. 产物与日志 SHA-256

| 文件 | SHA-256 |
|---|---|
| `spikes/sp0-c-ohif/mock_dicomweb.py` | `4e75ba20ece46b6a5ae2d4df06cbd6d46e80f8b8d6047c4d89aa1ad7ed845e97` |
| `spikes/sp0-c-ohif/static_server.py` | `72110199990b5ab6616d877dbfea4efd3967926488d82ed19b5852674afbd3de` |
| `spikes/sp0-c-ohif/app-config.s02.js` | `7395f6563ae9561a4ae5fd6573486afeeec2ad6615041b75d2096f5d8c2f4352` |
| `spikes/sp0-c-ohif/scripts/capture_s02.mjs` | `5d081b82563eba90faf1229d03dabb2231c7d8eca0e154f75b8ee3d1113319fb` |
| `spikes/sp0-c-ohif/scripts/verify_s02.py` | `b5f700130f382cba2de62b85394bc789486c3590a14708f20df41b50030b45f4` |
| `spikes/sp0-c-ohif/scripts/run-sp0c-s02.sh` | `c648edd0f1f4f34ee7785184114be3616723f043768c7d561791aa5c0c537ade` |
| `docs/verification/artifacts/m0/test-results/t09-s02-run.log` | `0db46ec31a2a26cc948d69cd389f5feb9866d1a090cc28b63834783f3f181f61` |
| `docs/verification/artifacts/m0/test-results/t09-s02-mock-requests.jsonl` | `2e6ff1642119bc0bf111f6b57642c12a4321b297fed29a1c8271eade00025955` |
| `docs/verification/artifacts/m0/test-results/t09-s02-static-requests.jsonl` | `9b0e662f360bd4f21175bc27a55c649805f9a6a244b52f197efac15ed3f13b28` |
| `docs/verification/artifacts/m0/test-results/t09-s02-browser-requests.jsonl` | `40c493658f570c8cd181fa6c46450e990b9c6e94ac55880331475ab6f9c1967d` |
| `docs/verification/artifacts/m0/test-results/t09-s02-browser-console.jsonl` | `87b5ce192709c4626290735a056aa434d7ecfa3faba97162e60dcb3121920dc0` |
| `docs/verification/artifacts/m0/test-results/t09-s02-browser-failed-requests.jsonl` | `e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855` |
| `docs/verification/artifacts/m0/test-results/t09-s02-browser-summary.json` | `0d5ab4c58da4086c0b2e8a996219204338f0960f3e3996eea8ec0fc8be7617ac` |
| `docs/verification/artifacts/m0/test-results/t09-s02-chrome.log` | `5d360f291ed764e2a8287b16475af50dabe3f968ba0dbedd01065cc1f5141502` |
| `docs/verification/artifacts/m0/test-results/t09-s02-servers.log` | `03bffd46d963e0223a7cd0af68474a37ec77bb07eadc2ad3657a0feeb0cbc192` |
| `docs/verification/artifacts/m0/test-results/t09-s02-render-stats.json` | `056ae63bc0b9e673b3ac2298bec8b113998f6b5cd4af28ad1170ff291da08423` |
| `docs/verification/artifacts/m0/test-results/t09-s02-request-matrix.json` | `ec4653c7c9b31b41d471846ca95b8bb4953bb67cc0a1075d9a318c190db8023c` |
| `docs/verification/artifacts/m0/test-results/t09-s02-ct-first-screen.png` | `84c41dafa5af2e53c3a7b7d58475bbd54edddd72d412a96134880b34f74ea89c` |
| `docs/verification/artifacts/m0/test-results/t09-s02-ct-after-wl.png` | `6e961c243b6ae6c4a6a545bebdaf5e50a79c083ed7b53e8986e482ed187bea95` |
| `docs/verification/artifacts/m0/test-results/t09-s02-mr-first-screen.png` | `34d240c235375a9231279f723566db2025e1b8f60f6085a886b123e4fabd8cd9` |
| `docs/verification/artifacts/m0/test-results/t09-s02-mr-after-wl.png` | `a26fe1baba6bbcac3f026c45e15e8182f44979033e78502bbe0eb0112bb7441d` |
| `docs/verification/artifacts/m0/test-results/t09-s02-isolation-check.log` | `1b89faf5ca626d3b790f75c078df7a7ab29a18c1056d4d47ef634029399cfae5` |
| `docs/verification/artifacts/m0/test-results/t09-s02-architecture-tests.log` | `4d92ad26bc0d2a1f0405a21d8f295a03da95ff90857a07ee4ec5267b1fd0d5cb` |
| `docs/verification/artifacts/m0/test-results/t09-s02-run.attempt1-verify-bug.log`（首跑留痕） | `1bee36bc33257f2a87d15afab07b9eda188ba50a5cbfd31d6935ee0fdb84509f` |
| `docs/verification/artifacts/m0/test-results/t09-s02-run.attempt2-matrix-bug.log`（第二次留痕） | `c822705cd47fa98990b2afb1db703c90f3c8a62f53d9620f986026e8bf8a5a80` |
| `docs/verification/artifacts/m0/test-results/t09-s02-run.attempt3-adaptation-bug.log`（第三次留痕） | `ef708f481a2d0b0f1e1102e3fcb12d8e3e4128cdc25b3cc4b49c71f9cb58f4c2` |

---

## 8. 首跑失败留痕与处置

1. **attempt1（验证脚本直方图序列化缺陷）：** `verify_s02.py` 在像素统计阶段抛出 `ValueError: bytes must be in range(0, 256)`（直方图计数 >255 时 `bytes(hist)` 越界），`SP0C_S02_CHECKS` 未完成、`SP0C_S02_RUN=FAIL`；保留日志 `t09-s02-run.attempt1-verify-bug.log`。处置：改为 `hashlib.sha256(json.dumps(hist, separators=(",", ":")).encode("utf-8"))`。
2. **attempt2（矩阵模板与 query 归一化缺陷）：** `frames` 请求被误判为超出矩阵（模板生成重复 `frames/` 段），且 browser/mock 请求一致性因一侧 query 值为数组、一侧为标量而失败；`SP0C_S02_CHECKS=40/43`、`SP0C_S02_RESULT=FAIL`；保留日志 `t09-s02-run.attempt2-matrix-bug.log`。处置：`{frames}` 正则改为 `[0-9][0-9,]*`；新增 `normalize_query()` 折叠单元素数组。
3. **attempt3（适配清单生成语法缺陷）：** `verify_s02.py` 生成 `SP0C-A06` 时抛出 `NameError: name 'p' is not defined`（列表推导内变量误用）；保留日志 `t09-s02-run.attempt3-adaptation-bug.log`。处置：修正循环变量后重跑，最终 `43/43` PASS。
4. **结论：** 三次失败均为验证脚本自身缺陷，已修复并重跑真实通过；三次失败日志与最终成功日志均保留，未覆盖或删除。

---

## 9. 限制与后续任务

| 编号 | 限制/未决项 | 影响 | 关闭计划 |
|---|---|---|---|
| `SP0C-S02-L01` | 仅合成 CT/MR 首屏路径被实际触发；PRD 声明的 14 项资源未被 OHIF 触发（含所有 Rendered、Study/Series/Instance 元数据部分、QIDO 全局 series/instances、`OPTIONS /dicomweb` 等） | 不能宣称“OHIF 请求 100% 覆盖 PRD 声明矩阵”；本子任务只证明首屏路径内 `5` 组模式全部 200 且越界仅 `/thumbnail` | 在 M6 OHIF 集成与 `TC-DWEB-*` 契约测试中逐个覆盖声明资源与参数；必要时在 S04 补充其他视图触发实验 |
| `SP0C-S02-L02` | `SP0C-A01`–`SP0C-A06` 仅记录观测、影响与备选方案，尚未定稿实现策略 | `/thumbnail` 越界与参数/媒体类型行为尚未在生产 `DicomWebHost`/OHIF 配置中固定 | 由 `CVNA-M0-T09-S04` 汇总 `SP0-C` 结论，由 M6 在 DCS 声明与 OHIF `app-config` 中落地并补契约测试 |
| `SP0C-S02-L03` | mock 为 Spike 传输层桩，非 DICOMweb 符合性实现；合成像素由确定性函数生成 | 不能替代业务 `TC-DWEB-*` 证据，也不代表真实临床序列/压缩传输性能 | 业务实现与 M6 测试阶段使用生产 `DicomWebHost` 与真实测试夹具验证 |
| `SP0C-S02-L04` | 浏览器验证仅在本机 Chrome Headless + SwiftShader 软件 WebGL 下完成，未覆盖硬件 GPU/其他浏览器/高 DPI/触控 | 渲染像素统计结论限定于本次环境；窗宽窗位仅验证一种鼠标拖拽方式 | 生产前端验收在真实浏览器矩阵与硬件环境补充 UI 测试 |
| `SP0C-S02-L05` | `SP0-D`（Q/R over DICOM TLS 与桌面客户端 User Identity）未开始 | `CVNA-M0-T09` 父任务按 `04 §3.4` 双 Spike C1–C4 全量 AND 保持 `0/0/0/0`、`0%`，状态仍 `进行中` | `CVNA-M0-T09-S03` 执行 `SP0-D`；`CVNA-M0-T09-S04` 汇总 `SP0-C`/`SP0-D` 并更新 `m0-sp0-spike-report.md` |

**门禁口径：** `E0 = Pass` 不变；`SP0-C` 未出分项结论；`SP0` 总门禁未举行；`X0` 未启动。本子任务 `Done` 仅表示 `CVNA-M0-T09-S02` 验收项完成，不改变任何门禁结论或签署。

---

## 10. 子任务自评

- `C1`（方案/问题清单与测试夹具）：`1` — 在 S01 基础上扩展 `--profile s02` 合成 CT/MR 夹具与同源 BFF 配置，明确首屏路径与参数/媒体类型观察项。
- `C2`（真实浏览器抓取与验证脚本实现）：`1` — 全部 Spike 配置、CDP 抓取、PNG 解码/像素统计、矩阵比对与适配清单生成均位于 `spikes/sp0-c-ohif/`，生产 `src/` 0 行变更。
- `C3`（可复现验证结果）：`1` — 真实 Chrome Headless 加载 CT/MR 首屏非空像素与窗宽窗位变化；`16` 条请求与 mock 一一对应；`43/43` 断言 PASS；隔离 `9/9`；架构 `52/52`。
- `C4`（证据链接真实落盘）：`1` — 本文件、原始日志、截图、矩阵 JSON 与 SHA-256 清单均已入库；三次首跑失败日志保留。
- 签署：`Hansen`（个人开发者自评，2026-12-31 UTC；无第二评审人，不代签）。

# CVNA-M0-T09-S01 — SP0-C OHIF 版本锁定、隔离静态服务与最小 DICOMweb mock 证据

- **子任务：** `CVNA-M0-T09-S01`（父任务 `CVNA-M0-T09`，`SP0-C` OHIF 版本与 DICOMweb 兼容 PoC）
- **执行日期：** `2026-12-31`（UTC）
- **执行基态：** 分支 `spike/sp0c-t09-s01` 基于 `main` = `534c8410743ac314c20fc78aae92f119622a4f7f`（`CVNA-M0-T08-S04` squash 合并提交）
- **子任务状态：** `Done`（`C1/C2/C3/C4 = 1/1/1/1`，`100%`）
- **执行与自评签署：** `Hansen`（个人开发者模式，按角色帽自评，无第二人独立复核）
- **范围声明：** 本证据仅覆盖 `CVNA-M0-T09-S01`（版本/构建方式锁定、tarball SHA-256 可复现、隔离静态服务、最小只读 DICOMweb mock）。`SP0-C` 的真实 OHIF 渲染与请求矩阵属于 `CVNA-M0-T09-S02`；`SP0-D` 属于 `CVNA-M0-T09-S03`；`SP0-C`/`SP0-D` 汇总结论属于 `CVNA-M0-T09-S04`。本文件不预填 `SP0-C`/`SP0-D` 结论、`SP0` 总门禁结论或 `X0` 准出结论。

---

## 1. 验收对照

| 验收项 | 要求 | 实测结果 | 证据 |
|---|---|---|---|
| OHIF 版本锁定 | 精确版本、commit/tarball SHA-256 可复现 | `@ohif/app@3.14.0`，Git tag `v3.14.0` → commit `3d8d09ec78f62426782da4d8f1f7d3e9595dcdb4`；tarball SHA-256 `4e68a6d1008198b144131c1816d9747a278e2504f767bd46c98cc72aa6dce396`；二次真实下载 SHA-256 与 dist 树摘要均完全一致 | `t09-s01-static-mock.log`（`SP0C_OHIF_TARBALL_SHA256_REPRODUCIBLE=PASS`、`SP0C_OHIF_DIST_TREE_REPRODUCIBLE=PASS`）；[version.lock.json](../../../../spikes/sp0-c-ohif/version.lock.json) |
| 构建方式锁定 | 明确可复现构建/产物获取方式 | 锁定 `official-prebuilt-dist-in-npm-tarball`：直接使用 npm 官方预构建 `dist/`（292 文件，208 MiB 解包）；不修改 OHIF 源码、不源码重构建；生产可重复源码构建边界记录为 `SP0C-L01`（见 §7） | `version.lock.json` 的 `buildMethod`/`buildMethodNote`；`SP0C_OHIF_TARBALL_ENTRY_SAFETY=PASS`、`SP0C_OHIF_DIST_FILES=292` |
| 隔离静态服务 | 搭建 spike 静态服务 | `spikes/sp0-c-ohif/static_server.py` 仅绑定 `127.0.0.1`，托管 OHIF `dist/`；`/`、`/app-config.js`、30 个 index 引用资源、SPA 回退、404/405/健康检查均通过 | `t09-s01-static-mock.log`（`SP0C_CHECK static_*=PASS`） |
| 最小 DICOMweb mock | 搭建最小 DICOMweb mock 且仅位于 `spikes/` | `spikes/sp0-c-ohif/mock_dicomweb.py` 提供最小只读 QIDO/Metadata 桩、Bearer 鉴权、CORS 精确白名单、请求日志脱敏；仓库内同名文件仅位于 `spikes/sp0-c-ohif/` | `t09-s01-isolation-check.log`（`mock_and_static_only_in_spikes=PASS files=2`、`src_no_sp0c_refs=PASS matches=0`、`src_unchanged=PASS`） |
| 生产代码红线 | `src/` 变更 0 行 | `src/` 工作树与相对 `main` 差异均为 0 行；`CloudVNA.sln` 无 `sp0-c` 引用；架构测试 `52/52` 通过（新增 1 条 SP0-C 隔离/版本锁定测试） | `t09-s01-isolation-check.log`（`src_unchanged=PASS`、`architecture_test_guard=PASS`）；`t09-s01-architecture-tests.log` |

> **诚实边界：** 最小 mock 明确是 Spike 传输层桩，不是 DICOMweb 符合性实现，也不作为业务 `TC-DWEB-*` 证据；`SP0-C` 的渲染与请求矩阵结论尚未形成。

---

## 2. OHIF 版本与构建方式锁定

| 字段 | 锁定值 |
|---|---|
| npm 包 | `@ohif/app`（OHIF Viewers 官方应用包） |
| 版本 | `3.14.0`（探查时 npm `latest` = `3.14.0`；GitHub latest release 为 `v3.14.0`，其后为 `3.15.0-beta.1` 预发布，不采用 beta） |
| Git tag / commit | `v3.14.0` → `3d8d09ec78f62426782da4d8f1f7d3e9595dcdb4`（`git ls-remote https://github.com/OHIF/Viewers.git refs/tags/v3.14.0` 核对） |
| Tarball URL | `https://registry.npmjs.org/@ohif/app/-/app-3.14.0.tgz` |
| Tarball 字节数 | `51208202` |
| Tarball SHA-256 | `4e68a6d1008198b144131c1816d9747a278e2504f767bd46c98cc72aa6dce396` |
| Tarball SHA-1 | `eebc5e0bfc5e9fbb6dde7eca337486976fa688f4` |
| npm integrity | `sha512-9LYcCmsPHZe4kT2LgepHzmmvKiib0vlsiz7bk9pVCdjwW9WSqe+yMhG1puPock0FORto+vxIc1ycNkazDmRPVg==` |
| dist 文件数 | `292`（`package/dist/**` 文件计数） |
| dist 树确定性摘要 SHA-256 | `069dcefb4f6f1ce74db597aa26d296d41f37a9c93aecbcf3bd7c60a1dbaf57c3`（按相对路径排序后 `sha256(file) + 路径` 聚合） |
| 构建方式 | `official-prebuilt-dist-in-npm-tarball`（官方预构建 `dist/`，不在 Spike 内源码重构建） |
| 运行期配置入口 | `dist/app-config.js`（`window.config`；默认指向外部 OHIF 公共 DICOMweb，`SP0-C` 在 `S02` 通过静态服务 `--app-config` 覆盖指向本机 mock） |
| 工具链 | Node `v24.24.0`、npm `11.21.3`；满足 `@ohif/app@3.14.0` 的 `engines.node >= 24` |
| 产物存放与隔离 | tarball 与解包 `dist/` 位于 `spikes/sp0-c-ohif/vendor/`，由 `.gitignore` 忽略，不入库、不进入生产项目引用 |

**可复现含义：** `spikes/sp0-c-ohif/scripts/fetch-ohif.sh` 仅从 `version.lock.json` 读取 URL/版本/哈希；下载后同时校验 SHA-256、SHA-1、字节数、npm `sha512` integrity、tar 路径安全（全部以 `package/` 开头、无 `..`/绝对路径）、dist 文件数与 dist 树摘要。证据运行中强制二次真实下载，两次 SHA-256 与 dist 树摘要完全一致。

---

## 3. 隔离工程结构与边界

```text
spikes/sp0-c-ohif/
├── .gitignore                  # 忽略 vendor/、run/、.tmp/、__pycache__/
├── version.lock.json           # OHIF 版本/tarball SHA-256/dist 树摘要锁定（唯一事实源）
├── static_server.py            # 127.0.0.1 静态服务：托管 OHIF dist/、SPA 回退、可选 --app-config 覆盖
├── mock_dicomweb.py            # 127.0.0.1 最小 DICOMweb mock：只读 QIDO/Metadata 桩 + Bearer + CORS + JSONL 日志
└── scripts/
    ├── fetch-ohif.sh           # 按 lock 下载/校验/解包（幂等，支持强制重下载验证可复现）
    ├── run-sp0c-s01.sh         # S01 一键验证：二次下载复现 + 启动双服务 + HTTP 边界校验
    ├── verify_s01.py           # 30 项 HTTP 边界断言（静态服务 + mock）
    └── verify-isolation.sh     # 9 项隔离/版本锁定/无密钥/架构守卫检查
```

- **隔离执行结果（`t09-s01-isolation-check.log`）：** `SP0C_S01_ISOLATION=PASS checks=9`。
  - `src_unchanged=PASS srcDiffLines=0`
  - `src_no_sp0c_refs=PASS matches=0`
  - `mock_and_static_only_in_spikes=PASS files=2 path=spikes/sp0-c-ohif`
  - `vendor_ignored=PASS`、`vendor_not_tracked=PASS tracked=0`
  - `spike_no_large_tracked_files=PASS threshold=200k hits=0`
  - `version_lock=PASS package=@ohif/app version=3.14.0 gitCommit=3d8d09ec78f62426782da4d8f1f7d3e9595dcdb4 ... errors=none`
  - `no_secret_literals=PASS matches=0`
  - `architecture_test_guard=PASS`
- **架构测试：** [SpikeIsolationTests.cs](../../../../tests/architecture/CloudVNA.ArchitectureTests/SpikeIsolationTests.cs) 新增 `Sp0C_ohif_version_lock_is_pinned_and_isolated`（锁定 `@ohif/app@3.14.0`、tarball URL/SHA-256、buildMethod、mock/静态服务文件仅位于 `spikes/sp0-c-ohif/`、`src/` 与 `CloudVNA.sln` 无引用）；实测 `Passed! - Failed: 0, Passed: 52, Skipped: 0, Total: 52`。

---

## 4. 静态服务与最小 DICOMweb mock 行为边界

### 4.1 静态服务（`static_server.py`）

- 仅绑定 `127.0.0.1`（显式拒绝非 `127.0.0.1` 的 `--bind`）；仅 `GET`/`HEAD`，写方法返回 `405` 且 `Allow: GET, HEAD`。
- 托管 `spikes/sp0-c-ohif/vendor/ohif-3.14.0/dist/`：`/` 返回 OHIF `index.html`（`id="root"`、引用 `app-config.js`）；`index.html` 引用的 30 个本地资源（JS/CSS/manifest/图标等）全部 `200`；JS 返回 `text/javascript`；缺失静态资源 `404`；无扩展名前端路由回退 `index.html`；`/healthz` 返回 JSON。
- 目录穿越防护：解析路径经 `Path.resolve()` 后必须仍位于 `dist/` 内；不提供目录列表。
- 预留 `--app-config <file>` 可覆盖 `/app-config.js`，供 `S02` 将 OHIF 数据源指向本机 mock；S01 未修改 OHIF 源码或 dist 内置配置。

### 4.2 最小 DICOMweb mock（`mock_dicomweb.py`，`mock=sp0c-minimal-s01`）

| 路由/能力 | S01 行为 |
|---|---|
| `GET /healthz`、`GET /dicomweb/healthz` | `200` JSON `{"status":"ok","mock":"sp0c-minimal-s01"}`（不要求鉴权） |
| `OPTIONS /dicomweb/...` | 仅允许已配置精确 `Origin`；`204` + `Access-Control-Allow-Origin=<精确 origin>`（绝不 `*`）+ `Access-Control-Allow-Credentials: true` + `Access-Control-Allow-Headers: Authorization, Accept, Content-Type` + `Vary: Origin`；非白名单 Origin 返回 `403` `SP0C_MOCK_CORS_ORIGIN_DENIED` 且不带 ACAO |
| `GET /dicomweb/studies` | 需 `Authorization: Bearer <token>`；返回 `application/dicom+json` 顶层数组（1 个合成 CT Study，`StudyInstanceUID=1.2.826.0.1.3680043.10.999.1.1`）；支持 `StudyInstanceUID` 精确过滤，未命中返回 `204` |
| `GET /dicomweb/studies/{study}/series`、`.../instances`、`.../series/{series}/instances` | 返回对应最小 QIDO DICOM JSON 顶层数组；未知 study/series 返回 `204` |
| `GET .../metadata`（study/series/instance 级） | 返回最小 `application/dicom+json` 元数据桩；未知资源返回 `404` `SP0C_MOCK_RESOURCE_NOT_FOUND` |
| 未实现资源（如 `.../frames/1`） | `404` `SP0C_MOCK_NOT_IMPLEMENTED`（诚实返回未实现，不伪装成功） |
| 写方法 / STOW（`POST`/`PUT`/`DELETE`） | 需鉴权后返回 `404` `SP0C_MOCK_STOW_DISABLED`（STOW 默认关闭） |
| 非 `/dicomweb` 路径 | `404` `SP0C_MOCK_UNKNOWN_PATH` |
| 鉴权缺失/错误 | `401` `application/problem+json`（`type/title/status/code/correlationId/retryable`）+ `WWW-Authenticate: Bearer`；令牌比较使用 `hmac.compare_digest` |
| 请求日志 | 写入 JSONL：`method/path/query/accept/origin/authorizationPresent/authorized/status/responseBytes/route/tokenRedacted`；不记录 `Authorization` 值，证据校验令牌明文未出现在日志中（`16` 条请求记录） |
| 网络暴露面 | 仅绑定 `127.0.0.1`（显式拒绝其他 `--bind`）；令牌由运行脚本每次随机生成并通过环境变量注入，不落盘、不打印 |

**明确不在 S01 范围（留给 S02）：** WADO-RS 像素帧/压缩与未压缩渲染、Rendered、OHIF 真实首屏 CT/MR 渲染、窗宽窗位交互、`includefield`/`limit` 等查询参数矩阵、浏览器网络请求越界清单与 `dataSource` 适配。

---

## 5. 验证执行记录

```bash
# 1) 主验证（二次真实下载 + 静态服务 + 最小 mock 30 项断言）
SP0C_EVIDENCE_DIR="$PWD/docs/verification/artifacts/m0/test-results" \
  bash spikes/sp0-c-ohif/scripts/run-sp0c-s01.sh \
  > docs/verification/artifacts/m0/test-results/t09-s01-static-mock.log 2>&1
# 2) 隔离与版本锁定检查
bash spikes/sp0-c-ohif/scripts/verify-isolation.sh \
  > docs/verification/artifacts/m0/test-results/t09-s01-isolation-check.log 2>&1
# 3) 架构测试
dotnet test tests/architecture/CloudVNA.ArchitectureTests/CloudVNA.ArchitectureTests.csproj --nologo -v:minimal \
  > docs/verification/artifacts/m0/test-results/t09-s01-architecture-tests.log 2>&1
```

关键输出摘录（均来自上述真实日志）：

```text
SP0C_TOOLCHAIN_NODE=v24.24.0
SP0C_TOOLCHAIN_NPM=11.21.3
SP0C_NODE_ENGINE_CHECK=PASS engine=gte24 actual=v24.24.0
SP0C_OHIF_VERSION=3.14.0
SP0C_OHIF_TARBALL_SHA256=4e68a6d1008198b144131c1816d9747a278e2504f767bd46c98cc72aa6dce396
SP0C_OHIF_DIST_FILES=292
SP0C_OHIF_DIST_TREE_SHA256=069dcefb4f6f1ce74db597aa26d296d41f37a9c93aecbcf3bd7c60a1dbaf57c3
SP0C_OHIF_TARBALL_SHA256_REPRODUCIBLE=PASS
SP0C_OHIF_DIST_TREE_REPRODUCIBLE=PASS
SP0C_STATIC_READY bind=127.0.0.1 port=58553
SP0C_MOCK_READY bind=127.0.0.1 port=46409 mock=sp0c-minimal-s01 allowed_origins=http://127.0.0.1:58553
SP0C_CHECK static_index_assets=PASS detail=referenced=30 failed=0
SP0C_CHECK mock_preflight_allowed=PASS detail=status=204 acao=http://127.0.0.1:58553 acac=true
SP0C_CHECK mock_auth_missing_401=PASS detail=status=401 code=SP0C_MOCK_UNAUTHORIZED wwwAuthenticate=Bearer
SP0C_CHECK mock_qido_studies=PASS detail=status=200 count=1 studyUid=['1.2.826.0.1.3680043.10.999.1.1']
SP0C_CHECK mock_request_log_token_redacted=PASS detail=tokenLeaked=False rawHeaderKeyPresent=False entries=16
SP0C_S01_HTTP_CHECKS=30/30
SP0C_S01_HTTP_RESULT=PASS
SP0C_S01_RESULT=PASS
```

```text
SP0C_S01_ISOLATION=PASS checks=9
Passed!  - Failed:     0, Passed:    52, Skipped:     0, Total:    52
```

---

## 6. 产物与日志 SHA-256

| 文件 | SHA-256 |
|---|---|
| `spikes/sp0-c-ohif/version.lock.json` | `dd021001a07a87ccf3d0c69a62fff7cf853f78bbe6cbfdadca1b79bc0eb731b7` |
| `spikes/sp0-c-ohif/.gitignore` | `715cc3e3496ecbcf98f557b2898e3bf209364589fc79f291f5f3228f22ea67de` |
| `spikes/sp0-c-ohif/static_server.py` | `d1a87d76c72d4c31c9692c5129f7fb434e8bc8887cf233ff1f0ca15c80a57046` |
| `spikes/sp0-c-ohif/mock_dicomweb.py` | `95e09771204c128367d867acbc9767e2568e50c4d23fa7126f9db101aa77dfdd` |
| `spikes/sp0-c-ohif/scripts/fetch-ohif.sh` | `39b770ba1d62582cae04467c32a4c42c0e7634404c29bf670ef98581762da955` |
| `spikes/sp0-c-ohif/scripts/run-sp0c-s01.sh` | `d4eeb0fb1b6f7bd50e558fbaa21b237fff20123852aff392aac0bfddefb94dda` |
| `spikes/sp0-c-ohif/scripts/verify_s01.py` | `43b5ea08dbd2e589b8b7d7ca1930a1364e48547764a03a5a97069e607fce7e7b` |
| `spikes/sp0-c-ohif/scripts/verify-isolation.sh` | `e837d14eaaf2965c524c6d083e0571db34321b79932f14e85074b4762fdbbf06` |
| `tests/architecture/CloudVNA.ArchitectureTests/SpikeIsolationTests.cs` | `23f1d01f40b9a66929ddfbb6f341f32671e599db98cbb1b2e49ddd6645ef38b4` |
| `docs/verification/artifacts/m0/test-results/t09-s01-static-mock.log` | `4d0b47868bed18896b2ae7f70a337efdb0fa87fc9b234ce6128927ff73a0022d` |
| `docs/verification/artifacts/m0/test-results/t09-s01-mock-requests.jsonl` | `f8b46bc96d2a558c0cd738ac2be93ddb22fe7e795361a25135f489cdf180366a` |
| `docs/verification/artifacts/m0/test-results/t09-s01-isolation-check.log` | `1b89faf5ca626d3b790f75c078df7a7ab29a18c1056d4d47ef634029399cfae5` |
| `docs/verification/artifacts/m0/test-results/t09-s01-architecture-tests.log` | `f40444fceba085c1d85545c2e0a549bbbace916d6b746d18fb73b3b5ac352fa0` |
| `docs/verification/artifacts/m0/test-results/t09-s01-static-mock.attempt1-network-stall.log`（首跑留痕） | `aa8d2bbc927a8270805390e2d7f0eec624a45197cf9a5ff3ae06af0ec234ca10` |
| `docs/verification/artifacts/m0/test-results/t09-s01-static-mock.attempt2-mock-cli-bug.log`（第二次留痕） | `175c1eb61d50bf094a0e0c3f4a9e2e6e845e35637c460fddc4e31eb678f710e0` |

---

## 7. 首跑失败留痕与处置

1. **attempt1（网络中断）：** `run-sp0c-s01.sh` 第二次强制重下载时，`curl` 在网络抖动下停滞（临时文件停留在 28,151,808 / 51,208,202 字节）；未产生错误代码，人工终止后保留日志 `t09-s01-static-mock.attempt1-network-stall.log`。处置：`fetch-ohif.sh` 下载增加 `--speed-limit 10240 --speed-time 20` 与最多 5 次重试循环，每次重试仍受 lock 哈希校验约束。
2. **attempt2（mock 命令行参数缺陷）：** 修复下载后，`mock_dicomweb.py` 启动时抛出 `AttributeError: 'Namespace' object has no attribute 'allowed_origins'`（argparse 字段为 `allowed_origin`），导致 `SP0C_SERVICES_READY=FAIL`；保留日志 `t09-s01-static-mock.attempt2-mock-cli-bug.log`。处置：统一为 `args.allowed_origin` 后重跑，`30/30` HTTP 断言与隔离/架构测试全部通过。
3. **结论：** 两次失败均为工具链/脚本自身问题，已修复并重跑真实通过；第一次停滞的中断日志与第二次失败日志均保留，未覆盖或删除。

---

## 8. 限制与后续任务

| 编号 | 限制/未决项 | 影响 | 关闭计划 |
|---|---|---|---|
| `SP0C-L01` | 本 Spike 锁定的是 npm 官方预构建 `dist/`（`official-prebuilt-dist-in-npm-tarball`），未在隔离环境内完成 OHIF 源码可重复构建（含 pnpm/Node 容器化与依赖锁） | 生产可重复源码构建流程尚未验证；不影响当前版本锁定与 tarball 哈希可复现 | 在 `M6` OHIF 集成/构建流水线任务中补充容器化可重复构建与产物比对，结果写入 `m0-conformance-baseline.md`（本子任务不提前创建该文档） |
| `SP0C-L02` | 尚未进行真实浏览器渲染与网络请求矩阵验证 | `SP0-C` 未出结论，不能宣称 OHIF 兼容或请求 100% 落在 PRD §11.3–11.4 矩阵 | `CVNA-M0-T09-S02`：补齐 CT/MR 测试序列、WADO frames/rendered 与压缩/未压缩路径，执行首屏渲染/窗宽窗位/请求矩阵与 `dataSource` 适配清单 |
| `SP0C-L03` | `SP0-D`（Q/R over DICOM TLS 与桌面客户端 User Identity）未开始 | `CVNA-M0-T09` 父任务按 `04 §3.4` 的 C1–C4 全量 AND 不得勾选，当前父任务进度保持 `0%`，状态 `进行中` | `CVNA-M0-T09-S03` 执行 `SP0-D`，`CVNA-M0-T09-S04` 汇总 `SP0-C`/`SP0-D` 结论并写入 `m0-sp0-spike-report.md` |
| `SP0C-L04` | 最小 mock 仅覆盖 S01 静态/mock 边界，非 DICOMweb 符合性实现 | 不能替代 `TC-DWEB-*` 业务测试证据 | 业务实现与 `M6` 测试阶段使用生产 `DicomWebHost` 与真实测试夹具验证 |

**门禁口径：** `E0 = Pass` 不变；`SP0-C` 未出结论；`SP0` 总门禁未举行；`X0` 未启动。本子任务 `Done` 仅表示 `CVNA-M0-T09-S01` 验收项完成，不改变任何门禁结论或签署。

---

## 9. 子任务自评

- `C1`（方案/问题清单与版本基线）：`1` — 锁定 OHIF 目标版本/构建方式/可复现 tarball SHA-256，明确 `SP0-C` S01/S02 边界与后续问题清单。
- `C2`（隔离实验工程/脚本实现）：`1` — 全部静态服务、最小 mock 与校验脚本位于 `spikes/sp0-c-ohif/`，生产 `src/` 0 行变更。
- `C3`（可复现验证结果）：`1` — 二次真实下载 SHA-256 与 dist 树摘要一致；HTTP 边界 `30/30`；隔离 `9/9`；架构 `52/52`。
- `C4`（证据链接真实落盘）：`1` — 本文件、日志与 SHA-256 清单均已入库，首跑失败留痕保留。
- 签署：`Hansen`（个人开发者自评，2026-12-31 UTC；无第二评审人，不代签）。

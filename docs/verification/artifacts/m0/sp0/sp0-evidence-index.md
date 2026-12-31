# `docs/verification/artifacts/m0/sp0/` 原始证据索引（M0 / X0 材料）

- 生成时间（UTC）：`2026-12-31`
- 基线 commit：`d0e85294066a850d3f5e671dd27fe0e075db73e5`
- 说明：本目录按 `03 §4.1 ③ B` 汇总 `SP0-A`–`SP0-D` 四个子 Spike 的原始日志/抓包摘要/反射输出/dcm4che 容器记录。除 `dcm4che-container-record.md`、本索引与 `dcm4che-probe` 原始日志外，其余文件均为 `../test-results/` 同名原始文件的**逐字节副本**（`cmp -s` 校验一致），便于 X0 评审离线核验；原始文件路径与哈希见 `artifacts/m0/SHA256SUMS` 与各批次 Evidence Manifest。

## 1. 文件映射

| 本目录文件 | 对应子 Spike | 来源原始文件 | 说明 |
|---|---|---|---|
| `sp0-a-wire-poc-t07-s02.log` | `SP0-A` | `../test-results/t07-s02-wire-poc.log` | DIMSE 线级 POC 原始输出（第 2 阶段） |
| `sp0-a-wire-poc-t07-s03.log` | `SP0-A` | `../test-results/t07-s03-wire-poc.log` | DIMSE 线级 POC 原始输出（第 3 阶段） |
| `sp0-a-six-assertion-summary.log` | `SP0-A` | `../test-results/t07-s04-six-assertion-summary.log` | SP0-A 六项断言汇总 |
| `fo-dicom-reflection.txt` | `SP0-A` | `../test-results/t07-s04-reflection.log` | fo-dicom 5.2.6 反射输出文本（N-EVENT-REPORT / Role Selection / TLS 相关） |
| `dcm4che-container-record.md` | `SP0-A` | 本次 S04 新增 | dcm4che 官方容器 digest 与主类实测记录（关闭 `SP0A-L01`） |
| `sp0-b-streaming-multipart.log` | `SP0-B` | `../test-results/t08-s02-streaming-multipart.log` | 流式 Multipart 上传/下载原始日志 |
| `sp0-b-kms-envelope-conditional.log` | `SP0-B` | `../test-results/t08-s03-envelope-conditional.log` | SSE-KMS 信封与条件写原始日志 |
| `sp0-b-1gib-streaming.log` | `SP0-B` | `../test-results/t08-s04-minio-1gib-streaming.log` | 1 GiB 流式上传/下载 RSS 采样原始日志 |
| `sp0-b-aws-fixture.log` | `SP0-B` | `../test-results/t08-s04-aws-fixture.log` | AWS 真实桶/KMS 夹具未就绪留痕（`unverified`） |
| `sp0-c-run.log` | `SP0-C` | `../test-results/t09-s02-run.log` | OHIF 3.14.0 首屏与请求矩阵运行日志 |
| `sp0-c-browser-summary.json` | `SP0-C` | `../test-results/t09-s02-browser-summary.json` | OHIF 浏览器抓包**摘要**（请求数/状态码/失败请求/关键响应断言） |
| `sp0-c-browser-requests.jsonl` | `SP0-C` | `../test-results/t09-s02-browser-requests.jsonl` | OHIF 浏览器原始请求记录（JSONL，含 URL/方法/状态码/媒体类型/大小，不含 PHI） |
| `sp0-c-render-stats.json` | `SP0-C` | `../test-results/t09-s02-render-stats.json` | OHIF 视口渲染统计原始输出 |
| `sp0-c-request-matrix.json` | `SP0-C` | `../test-results/t09-s02-request-matrix.json` | 18 项声明矩阵逐项触发状态原始输出（4/18 已触发、14 未触发） |
| `sp0-d-run.log` | `SP0-D` | `../test-results/t09-s03-run.log` | Q/R TLS、Calling AE、User Identity 矩阵运行日志 |
| `sp0-d-support-matrix.json` | `SP0-D` | `../test-results/t09-s03-support-matrix.json` | SP0-D 全矩阵结果（含桌面客户端 `unverified`） |
| `sp0-d-client.jsonl` | `SP0-D` | `../test-results/t09-s03-client.jsonl` | 客户端原始交互记录 |
| `sp0-d-dcmtk-crosscheck.log` | `SP0-D` | `../test-results/t09-s03-dcmtk-crosscheck.log` | DCMTK 3.6.6 交叉核对原始日志 |
| `sp0-d-fixture-manifest.json` | `SP0-D` | `../test-results/t09-s03-fixture-manifest.json` | SP0-D 夹具清单（固定 CN/指纹/端口/AE 等） |

> 抓包说明：`SP0-C` 使用浏览器自动化采集请求；当时未导出标准 HAR 文件，故按 `03 §4.1 ③ B` 的“HAR/摘要”以**原始请求 JSONL + 浏览器摘要 JSON + 渲染统计**提供可复核摘要（不伪造 HAR）；原始截图与浏览器日志留在 `../test-results/t09-s02-*.png` / `*.jsonl`。

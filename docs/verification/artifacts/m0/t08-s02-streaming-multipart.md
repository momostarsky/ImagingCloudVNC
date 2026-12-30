# CVNA-M0-T08-S02 SP0-B 流式 Multipart 与 Digest/SHA-256 验证证据

- 任务：`CVNA-M0-T08-S02`（父任务 `CVNA-M0-T08`，`SP0-B`）
- 基线：`main = bb54ad7`（`CVNA-M0-T08-S01` 合并后）
- 日期：`2026-12-30`
- 执行与自评签署：`Hansen`（个人开发者，无第二评审人）

## 1. 验收项核对

| 验收项 | 结果 | 证据 |
|---|---|---|
| `≥100 MiB` 流式上传 | PASS：对象 `104,857,600` 字节（100 MiB），按 8 MiB 分片共 13 片（末片 4 MiB）流式 `UploadPart` + `CompleteMultipartUpload` | `t08-s02-streaming-multipart.log` |
| `Digest` 解析 | PASS：RFC 9530 `sha-256=:<base64>:` 解析自测 `valid_cases=2 invalid_cases=6 total=8`；上传前解析头摘要并回写比对 | `t08-s02-streaming-multipart.log` |
| 边传边算 SHA-256 与落盘一致率 100% | PASS：头摘要、上传流式 `IncrementalHash`、下载存储对象流式哈希三者一致（`header_vs_stream=equal stream_vs_stored=equal consistency=1/1`，`stored_size_bytes=104857600`） | `t08-s02-streaming-multipart.log` |
| Abort 中断验证 | PASS：①已传 2 片后显式 `AbortMultipartUpload`，`uploads_remaining=0`、`object_present=false`；②摘要不匹配时在上传 2 片后中止并清理，`error=ING_DIGEST_MISMATCH`、`uploads_remaining=0`、`object_present=false` | `t08-s02-streaming-multipart.log` |
| RSS 增量 `<256 MiB` | PASS：`SP0B_RSS_BASELINE_MIB=72.25`、`SP0B_RSS_PEAK_MIB=110.79`、`SP0B_RSS_DELTA_MIB=38.54`（阈值 `256`，20ms 采样 `/proc/self/status` `VmRSS`） | `t08-s02-streaming-multipart.log` |
| 隔离/密钥/回归 | PASS：无密钥入库扫描通过、锁定 restore/build 0 warning、S01 连通回归通过、架构测试 51/51；格式门禁由 PR 的 CI `format` 必需检查执行 | `t08-s02-isolation-check.log`、`t08-s02-s01-regression.log`、`t08-s02-architecture-tests.log` |

## 2. 产物与真实日志 SHA-256

| 文件 | SHA-256 |
|---|---|
| `spikes/sp0-b-s3/Program.cs` | `ef387e10f80e21db1ad09fb1b9e6bc16e0501bdb998e0bc5aae34259e30afe6d` |
| `spikes/sp0-b-s3/DigestHeader.cs` | `2106faa8d1bce0633e30dc02a9cf03e3e844e95625cc9b418ed82ebdcf6a79cb` |
| `spikes/sp0-b-s3/StreamingMultipartPoc.cs` | `c78d84c9ff44a629275636d76a0475b5a54df5d6fbd2d563d1f7f114495743c8` |
| `spikes/sp0-b-s3/scripts/run-streaming-multipart.sh` | `76486e7816c460ed8fe3383130cdfffb043c3ebb030d252c85392f01c3bf1131` |
| `docs/verification/artifacts/m0/test-results/t08-s02-streaming-multipart.log` | `5178b588f63d8cf609249c0e7cd91d7163a868663afa30bb3b3bc9a58c65c39d` |
| `docs/verification/artifacts/m0/test-results/t08-s02-isolation-check.log` | `cbfcc7d1f6dd5fe52bf9134c8a967799e700cb52cb6c5843d6b963f1e2f4b3b8` |
| `docs/verification/artifacts/m0/test-results/t08-s02-s01-regression.log` | `81304d6976174cce0e63e545c23110848f96e6a6d2fccfbe6f937f046c819d78` |
| `docs/verification/artifacts/m0/test-results/t08-s02-architecture-tests.log` | `86947b2a0d852ce41b7a047730dec18c2233db1d6927882a13c0c726dcd9a337` |

## 3. 真实日志摘录

```text
SP0B_SPIKE=sp0-b-s3 aws_sdk_s3=1.0.0+bb54ad786f3bba07e784092e016511c308f80eee
SP0B_DIGEST_SELFTEST=PASS valid_cases=2 invalid_cases=6 total=8
SP0B_MINIO_VERSION=minio version RELEASE.2025-07-23T15-54-02Z (commit-id=7ced9663e6a791fef9dc6be798ff24cda9c730ac)
SP0B_MINIO_HEALTH=PASS endpoint=http://127.0.0.1:53727/minio/health/live
SP0B_S02_ENV backend=minio bucket=cvna-sp0b-s02-770a12aa object_size_mib=100 part_size_mib=8
SP0B_DIGEST_PARSE=PASS algorithm=sha-256 bytes=32 header_roundtrip=true header=sha-256=:H4TBE8efWUeh183z5r3mpOUNXIlMpy9+ia++9f4Nehk=:
SP0B_MULTIPART_UPLOAD=PASS object_key=sp0b-s02/91a020683e7c40748bc9253fca95376c/success.bin object_size_bytes=104857600 part_size_bytes=8388608 parts=13 expected_parts=13 etag="798d48a752deffa8db9431586dc86848-13"
SP0B_SHA256_MATCH=PASS header_vs_stream=equal stream_vs_stored=equal stored_size_bytes=104857600 consistency=1/1 uploads_remaining=0
SP0B_ETAG_NOTE multipart_etag_is_content_sha256=false etag="798d48a752deffa8db9431586dc86848-13" sha256_base64=H4TBE8efWUeh183z5r3mpOUNXIlMpy9+ia++9f4Nehk=
SP0B_ABORT_PARTIAL=PASS parts_uploaded=2 uploads_remaining=0 object_present=false
SP0B_DIGEST_MISMATCH_ABORT=PASS error=ING_DIGEST_MISMATCH uploads_remaining=0 object_present=false parts_uploaded=2
SP0B_RSS_BASELINE_MIB=72.25
SP0B_RSS_PEAK_MIB=110.79
SP0B_RSS_DELTA_MIB=38.54 threshold_mib=256
SP0B_RSS_CHECK=PASS delta_mib=38.54 threshold_mib=256
SP0B_S02_STREAMING=PASS
SP0B_SECRET_REDACTION=PASS generated_secret_found_in_output=false
SP0B_S02_RESULT=PASS
```

说明：流式生成器为内存中确定性伪随机 `Stream`，不预生成整文件；上传使用单个 8 MiB 租用缓冲区复用分片，边读边 `IncrementalHash.AppendData`；下载校验亦按 1 MiB 缓冲区流式哈希。`SP0B_ETAG_NOTE` 仅记录 Multipart ETag 不等于内容 SHA-256 的观察，完整双后端差异对比在 `S04` 归档。

## 4. 复现命令

```bash
cd /home/dhz/proj/ImagingCloudVNC
bash spikes/sp0-b-s3/scripts/run-streaming-multipart.sh
bash spikes/sp0-b-s3/scripts/verify-isolation.sh
bash spikes/sp0-b-s3/scripts/run-minio-fixture.sh
dotnet test tests/architecture/CloudVNA.ArchitectureTests/CloudVNA.ArchitectureTests.csproj --no-restore --nologo --verbosity minimal
```

## 5. 首跑问题与修复留痕

1. 首次编译 `StreamingMultipartPoc.cs` 时 `AWSSDK.S3 4.1.100.2` 无 `HeadObjectAsync`/`HeadObjectRequest`，编译失败（`CS0246`/`CS1061`）；核对本地包 API 后改用 `GetObjectMetadataAsync(new GetObjectMetadataRequest ...)` 验证对象不存在，重编译 0 warning/0 error，重跑通过。该首跑问题在此留痕，未修改既有 S01 日志。

## 6. 限制与未决项

| 编号 | 限制/未决项 | 处置 |
|---|---|---|
| `SP0B-L01` | 当前环境仍无 AWS 测试账号/凭据，S02 的 100 MiB 流式 Multipart 与 SHA-256 实测仅在真实 MinIO 容器执行 | 真实 AWS S3 桶实测按 `03` 留待 `M1 E1`；同一套 `--backend aws --scenario streaming-multipart` 分支保留，待凭据具备后必须复测 |
| `SP0B-L04` | RSS 采样为 PoC 进程 `/proc/self/status` 20ms 间隔 `VmRSS` 峰值，不包含 MinIO 容器/宿主机缓存 RSS | 满足 S02 应用进程 RSS 增量验收；1 GiB 与并发宿主级 RSS 预验证在后续里程碑按 `03` 继续验证 |
| `SP0B-L05` | `S02` 仅覆盖 Multipart/SHA-256/Abort；SSE-KMS、`EnvelopeAesGcm` AAD、条件写与版本固定属于 `S03` | 由 `CVNA-M0-T08-S03` 逐项实测并归档证据 |

## 7. 签署

- 执行人：`Hansen`（存储后端负责人）
- 签署方式：个人开发者自评，无第二评审人
- 结论：S02 的 100 MiB 流式 Multipart、Digest 解析、边传边算 SHA-256 一致率 100%、Abort 中断清理与 RSS 增量 38.54 MiB < 256 MiB 均实测通过；AWS 真实桶仍按 `03` 留待 `M1 E1`，`SP0` 总门禁仍未举行。

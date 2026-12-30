# CVNA-M0-T08-S04 SP0-B 双后端差异与 Go/No-Go 报告证据

- 任务：`CVNA-M0-T08-S04`（父任务 `CVNA-M0-T08`，`SP0-B` 收尾）
- 基线：`main = 1310fab`（`CVNA-M0-T08-S03` 合并后）
- 日期：`2026-12-30`
- 执行与自评签署：`Hansen`（个人开发者，无第二评审人）

## 1. 验收项核对

| 验收项 | 结果 | 证据 |
|---|---|---|
| MinIO/AWS S3 的 ETag/版本/条件头差异均有适配结论 | PASS：报告 `m0-sp0-spike-report.md` §6.2 按 7 个维度列出 MinIO 实测、AWS 未实测口径与适配结论（ETag 不作内容哈希、`If-None-Match` 412 映射冲突、`objectVersionId` 不透明持久化、KMS keyId 接受后端规范化 ARN、Abort 清理、`Digest` 错误语义等） | `m0-sp0-spike-report.md`、`t08-s04-diff-summary.log` GROUP_4 8/8 |
| 报告写入 `m0-sp0-spike-report` | PASS：报告升级至 `V0.2.0`，新增 §6 `SP0-B 验证范围、差异适配与 Go/No-Go 结论`，登记 `SP0-B = Go（带环境限制）`、`SP0B-L01` 与 `M1 E1`，并更新 §7 证据清单与 §8 签署 | `m0-sp0-spike-report.md` |
| 03 的 `≥1 GiB` 流式指标补充实测 | PASS：在真实 MinIO 容器完成 `1 GiB`（`1,073,741,824` 字节，`128 × 8 MiB` 分片）流式上传；SHA-256 header/上传流/落盘对象一致 `1/1`；ETag `"51c857d8883325bd8706fd0fc73c5280-128"` 与内容 SHA-256 不同；RSS 增量 `42.11 MiB < 256 MiB`；Abort 双场景零残留 | `t08-s04-minio-1gib-streaming.log` |
| S01–S03 证据完整性 | PASS：汇总脚本校验 5 份关键日志 SHA-256 全部匹配，4 组共 33 项检查全部通过，`SP0B_SUMMARY=4/4 PASS` | `t08-s04-diff-summary.log` |
| AWS 真实环境诚实门控 | PASS：`run-aws-fixture.sh` 在无 AWS 凭据时输出 `SP0B_AWS_REAL=SKIPPED_NO_CREDENTIALS`，负向控制确认缺失凭据被拒绝；汇总脚本显式禁止 `SP0B_AWS_REAL=PASS` 伪造标记 | `t08-s04-aws-fixture.log`、`t08-s04-diff-summary.log` |
| 隔离/架构回归 | PASS：隔离/密钥扫描/锁定 restore/build 0 warning 通过；架构测试 `51/51` 通过；格式门禁由 PR CI `format` 检查执行 | `t08-s04-isolation-check.log`、`t08-s04-architecture-tests.log` |

## 2. 产物与真实日志 SHA-256

| 文件 | SHA-256 |
|---|---|
| `spikes/sp0-b-s3/scripts/check-sp04-summary.py` | `1784b05c715c9f0305ab3efb56aed19d5c8a0fe7346103e86bb35f5a3eeb3048` |
| `docs/verification/m0-sp0-spike-report.md` | `b2d177463167849c2a00a73086405cb0284d104446799f0c21fbd7e784fe6b1e` |
| `docs/verification/artifacts/m0/test-results/t08-s04-minio-1gib-streaming.log` | `220333e678392bd5b38cde8cd08a9635cb304187696368305728252f44509e08` |
| `docs/verification/artifacts/m0/test-results/t08-s04-aws-fixture.log` | `b8efee2525ca5529c1fdec9e9b8eec3c0e05e97d652f46056407c05854731a98` |
| `docs/verification/artifacts/m0/test-results/t08-s04-diff-summary.log` | `56c4c37b242121850ec05a0f43767ecaa249f599d7dff9420ce88acf9dec6bf1` |
| `docs/verification/artifacts/m0/test-results/t08-s04-isolation-check.log` | `450dcfda0246bc846983cefde2c0f239e5f020ed8cb4038b24bd16e846ef045c` |
| `docs/verification/artifacts/m0/test-results/t08-s04-architecture-tests.log` | `7b805c51f83ad91674e29baa547b8c4ca7417c878600ceaa57b85cc110812a9f` |

## 3. 真实日志摘录

### 3.1 1 GiB MinIO 流式验证

```text
SP0B_MINIO_IMAGE=cvna-sp0b-minio:release-2025-07-23t15-54-02z id=sha256:cbefcb479b0653c82bcafd1ff742b0ac45e0f48bf5daa683f999c1cc23ffaedb
SP0B_MINIO_VERSION=minio version RELEASE.2025-07-23T15-54-02Z (commit-id=7ced9663e6a791fef9dc6be798ff24cda9c730ac)
SP0B_S02_ENV backend=minio bucket=cvna-sp0b-s02-fe5daeb6 object_size_mib=1024 part_size_mib=8
SP0B_MULTIPART_UPLOAD=PASS object_key=sp0b-s02/5170f17d46864a10807c3bc0cf365d86/success.bin object_size_bytes=1073741824 part_size_bytes=8388608 parts=128 expected_parts=128 etag="51c857d8883325bd8706fd0fc73c5280-128"
SP0B_SHA256_MATCH=PASS header_vs_stream=equal stream_vs_stored=equal stored_size_bytes=1073741824 consistency=1/1 uploads_remaining=0
SP0B_ETAG_NOTE multipart_etag_is_content_sha256=false etag="51c857d8883325bd8706fd0fc73c5280-128" sha256_base64=LjEIfeztJdoabQ9BXyoevDC9fZSrp53v6fwbBP3qriw=
SP0B_ABORT_PARTIAL=PASS parts_uploaded=2 uploads_remaining=0 object_present=false
SP0B_DIGEST_MISMATCH_ABORT=PASS error=ING_DIGEST_MISMATCH uploads_remaining=0 object_present=false parts_uploaded=2
SP0B_RSS_DELTA_MIB=42.11 threshold_mib=256
SP0B_RSS_CHECK=PASS delta_mib=42.11 threshold_mib=256
SP0B_SECRET_REDACTION=PASS generated_secret_found_in_output=false
SP0B_S02_RESULT=PASS
```

### 3.2 汇总校验

```text
EVIDENCE_LOG path=t08-s01-isolation-check.log sha256=e1415f75a9be32405e8646c542da6de9eb417b68f83e21cfd65fa2800c054478 integrity=PASS
EVIDENCE_LOG path=t08-s02-streaming-multipart.log sha256=5178b588f63d8cf609249c0e7cd91d7163a868663afa30bb3b3bc9a58c65c39d integrity=PASS
EVIDENCE_LOG path=t08-s03-envelope-conditional.log sha256=19051696bf68e6972ce79d42ff334a46c16cb79959cc459414fd43601cefb38c integrity=PASS
EVIDENCE_LOG path=t08-s04-minio-1gib-streaming.log sha256=220333e678392bd5b38cde8cd08a9635cb304187696368305728252f44509e08 integrity=PASS
EVIDENCE_LOG path=t08-s04-aws-fixture.log sha256=b8efee2525ca5529c1fdec9e9b8eec3c0e05e97d652f46056407c05854731a98 integrity=PASS
GROUP_1_RESULT=PASS checks=5/5 name=S01 隔离、依赖锁定与无密钥入库 evidence=t08-s01-isolation-check.log
GROUP_2_RESULT=PASS checks=12/12 name=流式 Multipart、Digest/SHA-256 与 Abort（100 MiB + 1 GiB） evidence=t08-s02-streaming-multipart.log, t08-s04-minio-1gib-streaming.log
GROUP_3_RESULT=PASS checks=8/8 name=信封加密 AAD、条件写与版本固定读取 evidence=t08-s03-envelope-conditional.log
GROUP_4_RESULT=PASS checks=8/8 name=AWS 环境门控与双后端差异适配结论写入报告 evidence=t08-s04-aws-fixture.log, m0-sp0-spike-report.md
SP0B_BACKEND_NOTE minio=real_measured aws=SKIPPED_NO_CREDENTIALS deferred_to=M1_E1
SP0B_SUMMARY=4/4 PASS
```

### 3.3 AWS 无凭据负向门控

```text
SP0B_AWS_REAL=SKIPPED_NO_CREDENTIALS required_env=AWS_ACCESS_KEY_ID,AWS_SECRET_ACCESS_KEY note=no_aws_test_account_at_E0
SP0B_AWS_NEGATIVE_CONTROL=PASS missing_credentials_rejected=true
```

## 4. 复现命令

```bash
cd /home/dhz/proj/ImagingCloudVNC
SP0B_OBJECT_SIZE_MIB=1024 SP0B_PART_SIZE_MIB=8 bash spikes/sp0-b-s3/scripts/run-streaming-multipart.sh
bash spikes/sp0-b-s3/scripts/run-aws-fixture.sh
python3 -B spikes/sp0-b-s3/scripts/check-sp04-summary.py
bash spikes/sp0-b-s3/scripts/verify-isolation.sh
dotnet test tests/architecture/CloudVNA.ArchitectureTests/CloudVNA.ArchitectureTests.csproj --no-restore --nologo --verbosity minimal
```

## 5. Go/No-Go 与限制

| 编号 | 限制/未决项 | 处置 |
|---|---|---|
| `SP0B-L01` | 无 AWS 测试账号/凭据，真实 AWS S3 桶/AWS KMS 未实测；双后端差异表的 AWS 列基于协议口径，非实测 | 按 `03` 留待 `M1 E1` 必测；`SP0-B` 分项结论仅为带环境限制的 `Go`，不将其当作 AWS 实测通过 |
| `SP0B-L02` | MinIO 镜像由官方二进制本地构建（`alpine:3.22`），非 Docker Hub 直接拉取 | 保留镜像 ID/二进制 SHA-256 与构建脚本，环境恢复后可重建 |
| `SP0B-L05` | `1 GiB` 仅 MinIO 实测；并发上传与宿主机级 RSS 未纳入本 Spike | 在后续存储并发/资源验证中补测，不降低 256 MiB 应用进程阈值 |
| `SP0B-L06` | 本地 KMS 为进程内随机 KEK，非 HSM/外部 KES，真实 AWS KMS 密钥策略未验证 | M1/M2 生产 KMS 接入时补齐密钥生命周期、审计与 AWS KMS 实测 |

- **分项结论：** `SP0-B = Go（带环境限制）`；`SP0` 总门禁仍未举行（`SP0-C`/`SP0-D` 未执行），`X0` 保持未启动，未预填其结论或签署。

## 6. 签署

- 执行人：`Hansen`（存储后端负责人）
- 签署方式：个人开发者自评，无第二评审人
- 结论：S04 差异适配矩阵与报告归档完成；`1 GiB` MinIO 流式实测通过；S01–S03 证据哈希完整性校验 `4/4 PASS`；AWS 真实桶/KMS 保持未实测并明确留待 `M1 E1`。

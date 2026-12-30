# CVNA-M0-T08-S01 SP0-B 隔离工程与双后端夹具证据

- 任务：`CVNA-M0-T08-S01`（父任务 `CVNA-M0-T08`，`SP0-B` S3 流式 Multipart/SHA-256/信封加密与 KMS PoC）
- 基线：`main = 44cf61e`（`CVNA-M0-T07-S04` 合并后）
- 日期：`2026-12-30`
- 执行与自评签署：`Hansen`（个人开发者，无第二评审人）

## 1. 验收项核对

| 验收项 | 结果 | 证据 |
|---|---|---|
| 在 `spikes/` 建立 SP0-B 隔离工程 | PASS：新增 `spikes/sp0-b-s3/`，`CloudVNA.sln` 与 `src/` 零引用，`AWSSDK.S3` 走根 CPM 版本 `4.1.100.2` + `packages.lock.json` 锁定 | `t08-s01-isolation-check.log` |
| 无密钥入库 | PASS：仓库内无 `.env`/私钥/字面量凭据文件；MinIO 运行时由 `secrets.token_hex` 每次生成随机凭据并经环境变量注入，日志中未出现凭据值 | `t08-s01-isolation-check.log`、`t08-s01-minio-connectivity.log` |
| 双后端可连通 | PARTIAL（按 `03` 口径合法延期）：本地真实 MinIO 容器实测连通（健康检查、凭据鉴权 `ListBuckets`、建桶 `HeadBucket` 均 PASS）；AWS S3 夹具已完成环境变量注入与缺失凭据负向控制，但 E0 阶段无 AWS 测试账号/凭据，真实 AWS 桶连通按 `03` 明确留待 `M1 E1`，不以 MinIO 冒充 AWS | `t08-s01-minio-connectivity.log`、`t08-s01-aws-fixture.log` |
| 不影响生产代码与既有测试 | PASS：`src/` 0 行改动；架构测试 51/51（原 50 + 新增 SP0-B 依赖锁定测试）；`dotnet format --verify-no-changes` 退出码 0 | `t08-s01-architecture-tests.log` |

> 结论：`CVNA-M0-T08-S01` 的隔离工程、依赖锁定、无密钥入库与夹具可运行性均已实测；AWS 真实桶连通因环境无账号/凭据按 `docs/dev/03_里程碑产物验证与输出文档规范.md` L166–167 显式登记为 `SP0B-L01`（留待 `M1 E1`），不宣称已通过。

## 2. 产物与真实日志 SHA-256

| 文件 | SHA-256 |
|---|---|
| `spikes/sp0-b-s3/Sp0B.Spike.csproj` | `03787335a610a394a9b3b598440d9286d0b658fecd59dff1bee967019c2c8158` |
| `spikes/sp0-b-s3/Program.cs` | `925ae1efd6d9feab95ff9860d8bcb5ef8f8e966a0d7cdf527e2aac1ce8488e15` |
| `spikes/sp0-b-s3/packages.lock.json` | `53abc2252103ca01cf6e5fa554acaf6a36ece9977ad4bbbf2a0f65f6af056a07` |
| `spikes/sp0-b-s3/scripts/verify-isolation.sh` | `80d2cad17f0b8b664eaea74a5ae3b563431efb06f950174d0513b54c321e7456` |
| `spikes/sp0-b-s3/scripts/build-minio-fixture-image.sh` | `af97ff1061aca8d0bcbf4a1132dc4aa84cbdbecede1574ad4bbe430fadf67cf7` |
| `spikes/sp0-b-s3/scripts/run-minio-fixture.sh` | `e09d061bb8c9fcbff4a4cf6232784029d0b8b42fc5bdeaa13a0c6b2029ccdfe7` |
| `spikes/sp0-b-s3/scripts/run-aws-fixture.sh` | `f044c018be125b451a987d78001ebb29ff582999e920f8d8f63f60e2297069ac` |
| `tests/architecture/CloudVNA.ArchitectureTests/SpikeIsolationTests.cs` | `bf69d9b86b72f564523e8ed7e498a0dcbdce35cd33fb3d05b5e9905e656aedb0` |
| `docs/verification/artifacts/m0/test-results/t08-s01-isolation-check.log` | `e1415f75a9be32405e8646c542da6de9eb417b68f83e21cfd65fa2800c054478` |
| `docs/verification/artifacts/m0/test-results/t08-s01-minio-connectivity.log` | `023c80c1bedc255594fb6ea499f0671e89c7328dbff42bfe2d2278c63c75617b` |
| `docs/verification/artifacts/m0/test-results/t08-s01-aws-fixture.log` | `d9702f83f38a776c8d496d0f7698a6faf7b1af6e35cb88d5861437bb0412f97b` |
| `docs/verification/artifacts/m0/test-results/t08-s01-architecture-tests.log` | `0b7c9a09075b64604633a88026acbdc2130c064b754035e99d24382a3c8c98c0` |

## 3. 真实日志摘录

### 3.1 隔离、依赖锁定与密钥扫描

```text
SP0B_ISOLATION=PASS solution_has_spike=false src_references_spike=0
SP0B_SECRET_SCAN=PASS committed_credentials=0 forbidden_credential_files=0
SP0B_DEPENDENCY=PASS package=AWSSDK.S3 version=4.1.100.2 central_management=true lock_file=spikes/sp0-b-s3/packages.lock.json
SP0B_LOCKED_RESTORE=PASS
SP0B_BUILD=PASS warnings=0 errors=0
```

### 3.2 真实 MinIO 容器连通与负向控制

容器内 MinIO 版本 `RELEASE.2025-07-23T15-54-02Z`（commit `7ced9663e6a791fef9dc6be798ff24cda9c730ac`），官方二进制 SHA-256 `eef6581f6509f43ece007a6f2eb4c5e3ce41498c8956e919a7ac7b4b170fa431`。因 Docker Hub 镜像拉取在本机网络不可达，使用官方二进制 + 本地 `alpine:3.22` 构建隔离镜像并记录镜像 ID（`sha256:cbefcb479b0653c82bcafd1ff742b0ac45e0f48bf5daa683f999c1cc23ffaedb`）；该镜像仅用于测试夹具，不写入生产配置。

```text
SP0B_MINIO_VERSION=minio version RELEASE.2025-07-23T15-54-02Z (commit-id=7ced9663e6a791fef9dc6be798ff24cda9c730ac)
SP0B_MINIO_HEALTH=PASS endpoint=http://127.0.0.1:52323/minio/health/live
SP0B_CREDENTIAL_SOURCE=env_injection values_printed=0
SP0B_CONNECT=FAIL reason=missing_env_credentials required_env=AWS_ACCESS_KEY_ID,AWS_SECRET_ACCESS_KEY
SP0B_NEGATIVE_CONTROL=PASS missing_env_credentials_rejected=true
SP0B_ENV backend=minio endpoint=http://127.0.0.1:52323 region=us-east-1 bucket=cvna-sp0b-fixture-e14f0fbd access_key_present=true secret_key_present=true session_token_present=False credential_source=env
SP0B_CONNECT=PASS backend=minio buckets_visible=0 bucket=cvna-sp0b-fixture-e14f0fbd bucket_present=true
SP0B_SECRET_REDACTION=PASS generated_secret_found_in_output=false
SP0B_MINIO_CONNECT=PASS env_injected_credentials=accepted bucket_created=true
```

注：日志中 `buckets_visible=0` 为建桶前 `ListBuckets` 结果，随后 `bucket_present=true` 表示 `PutBucket` 后 `HeadBucket` 成功。

### 3.3 AWS S3 夹具（环境变量注入门控）

```text
SP0B_SPIKE=sp0-b-s3 aws_sdk_s3=1.0.0+44cf61e32fe44e7376790106fed53bb0a3b98fa7
SP0B_AWS_REAL=SKIPPED_NO_CREDENTIALS required_env=AWS_ACCESS_KEY_ID,AWS_SECRET_ACCESS_KEY note=no_aws_test_account_at_E0
SP0B_AWS_CREDENTIALS_PRESENT=0
SP0B_AWS_NEGATIVE_CONTROL=PASS missing_credentials_rejected=true
SP0B_AWS_FIXTURE=PASS env_gated=true real_connectivity=SKIPPED_NO_CREDENTIALS deferred_to=M1_E1 rule=docs/dev/03_里程碑产物验证与输出文档规范.md
```

### 3.4 架构测试回归

```text
Passed!  - Failed:     0, Passed:    51, Skipped:     0, Total:    51, Duration: 108 ms - CloudVNA.ArchitectureTests.dll (net10.0)
```

## 4. 复现命令

```bash
cd /home/dhz/proj/ImagingCloudVNC
bash spikes/sp0-b-s3/scripts/verify-isolation.sh
bash spikes/sp0-b-s3/scripts/run-minio-fixture.sh
bash spikes/sp0-b-s3/scripts/run-aws-fixture.sh
dotnet test tests/architecture/CloudVNA.ArchitectureTests/CloudVNA.ArchitectureTests.csproj --nologo --verbosity minimal
```

有真实 AWS 测试账号时，先设置 `AWS_ACCESS_KEY_ID`、`AWS_SECRET_ACCESS_KEY`、`AWS_REGION`、`SP0B_S3_BUCKET` 再运行 `run-aws-fixture.sh`，脚本会执行真实 AWS S3 鉴权连通并输出 `SP0B_AWS_REAL=PASS`；无凭据时只允许输出 `SKIPPED_NO_CREDENTIALS`，不得改判为通过。

## 5. 首跑问题与修复留痕

1. `verify-isolation.sh` 首跑时密钥扫描正则误报脚本内的运行时变量赋值（含 `$` 的占位符），随后改为跳过包含 shell 变量展开的行，重跑 PASS；首跑失败事实在本证据文档留痕，最终归档日志为修复后的真实重跑输出。
2. `run-minio-fixture.sh` 首跑时误将 `docker run` 输出重定向到 `/dev/null`，导致容器 ID 为空、`docker exec` 取版本失败并遗留容器/临时目录；已修复为捕获容器 ID、以当前用户 UID 运行容器并清理临时目录，重跑日志为修复后真实输出。

## 6. 限制与未决项

| 编号 | 限制/未决项 | 处置 |
|---|---|---|
| `SP0B-L01` | 当前环境无 AWS 测试账号/凭据，真实 AWS S3 测试桶连通未实测 | 按 `03` L166–167 显式留待 `M1 E1` 硬门禁；`run-aws-fixture.sh` 已提供环境变量注入与真实分支，禁止以 MinIO 冒充 AWS |
| `SP0B-L02` | MinIO 夹具镜像由官方二进制 + 本地 `alpine:3.22` 构建，非 Docker Hub 官方镜像 tag/digest（本机网络无法拉取） | 记录 MinIO 版本、commit 与二进制 SHA-256；后续网络可用时可在 `M1` 切换为官方镜像并更新记录 |
| `SP0B-L03` | S01 仅验证夹具连通、鉴权与建桶；1 GiB Multipart 流式/RSS、`Digest: sha-256`、SSE-KMS/信封加密、条件写与版本固定等属于 `S02`–`S04` | 由后续子任务逐项实测并写入 `SP0-B` 报告章节 |

## 7. 签署

- 执行人：`Hansen`（存储后端负责人）
- 签署方式：个人开发者自评，无第二评审人
- 结论：S01 隔离工程、依赖锁定、无密钥入库与 MinIO 真实连通达标；AWS 真实桶连通按 `03` 口径延期登记 `SP0B-L01`，不改变 `SP0` 总门禁仍未举行的状态。

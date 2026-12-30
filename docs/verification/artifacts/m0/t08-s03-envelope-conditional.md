# CVNA-M0-T08-S03 SP0-B KMS/信封加密 AAD、条件写与版本固定读取验证证据

- 任务：`CVNA-M0-T08-S03`（父任务 `CVNA-M0-T08`，`SP0-B`）
- 基线：`main = dd35feb`（`CVNA-M0-T08-S02` 合并后）
- 日期：`2026-12-30`
- 执行与自评签署：`Hansen`（个人开发者，无第二评审人）

## 1. 验收项核对

| 验收项 | 结果 | 证据 |
|---|---|---|
| AAD 篡改/跨对象搬运解密失败率 100% | PASS：`EnvelopeAesGcm` 以 `tenantId`、`storageProfileId`、`objectId` 长度前缀编码作为 AES-256-GCM AAD，并为每对象生成随机 256 位 DEK；租户、存储配置、对象 ID、密文翻转与跨对象搬运共 5 个负向用例全部被 `ING_ENVELOPE_AUTH_FAILED` 拒绝（`tamper_attempts=5 rejected=5 failure_rate=100%`）；相同密文写入真实 MinIO 另一对象键后，用目标对象 AAD 解密失败（`copied_envelope_decrypt_failed=true`） | `t08-s03-envelope-conditional.log` |
| 条件写防覆盖有效 | PASS：开启桶版本控制后，`If-None-Match: *` 首次写入 200、再次写入同键 412 `PreconditionFailed`，且原始内容校验保持不变（`original_preserved=true`） | `t08-s03-envelope-conditional.log` |
| KMS 与本地信封加密 AAD 绑定 | PASS：本地内存 KEK `sp0b-local-kek-v1` 包裹每对象 DEK，包装 AAD 同时绑定上下文；真实 MinIO 配置 `MINIO_KMS_SECRET_KEY` 后，`aws:kms` 请求往返成功（`response_method=aws:kms response_key_id=arn:aws:kms:sp0b-kms roundtrip=true`） | `t08-s03-envelope-conditional.log` |
| `objectVersionId` 固定读取 | PASS：版本控制 `Enabled`，写入两版本；`VersionId` 固定读取 v1/v2 均与对应明文一致，最新读取等于 v2，`ListVersions` 列出两版本，`GetObjectMetadata(VersionId=v1)` 字节长度正确 | `t08-s03-envelope-conditional.log` |
| 隔离/密钥/回归 | PASS：无密钥入库扫描通过、锁定 restore/build 0 warning、S02 100 MiB 流式 Multipart 回归通过、架构测试 51/51；格式门禁由 PR 的 CI `format` 必需检查执行 | `t08-s03-isolation-check.log`、`t08-s03-s02-regression.log`、`t08-s03-architecture-tests.log` |

## 2. 产物与真实日志 SHA-256

| 文件 | SHA-256 |
|---|---|
| `spikes/sp0-b-s3/Program.cs` | `30fb63333471603d9a7a9cfe164c0037253bdd14e4bc78baefda1d0fab2fb220` |
| `spikes/sp0-b-s3/EnvelopeEncryption.cs` | `e5967f30f94f4706ad8d585ebca5027ded5a7739716b9699ec2596bba95e23fd` |
| `spikes/sp0-b-s3/EnvelopeConditionalPoc.cs` | `51f8e47082731e7178a77a9da294dd617d962b5cbb9ff3316ff52b7f9eff8768` |
| `spikes/sp0-b-s3/scripts/run-envelope-conditional.sh` | `fb7f84cde49a92da8446b88aca1c85c44e67f8a5e76da5936aa6ac5350a328d1` |
| `docs/verification/artifacts/m0/test-results/t08-s03-envelope-conditional.log` | `19051696bf68e6972ce79d42ff334a46c16cb79959cc459414fd43601cefb38c` |
| `docs/verification/artifacts/m0/test-results/t08-s03-isolation-check.log` | `cbfcc7d1f6dd5fe52bf9134c8a967799e700cb52cb6c5843d6b963f1e2f4b3b8` |
| `docs/verification/artifacts/m0/test-results/t08-s03-s02-regression.log` | `9c21d5b777613a5c7af76d415a1e2d4a083ec23efa095065c890ee34855210a8` |
| `docs/verification/artifacts/m0/test-results/t08-s03-architecture-tests.log` | `a335bdbfd990caa3fe1cd665cf97bb091f8774de5278f0796fee988ef6c8d3b1` |

## 3. 真实日志摘录

```text
SP0B_S03_ENV backend=minio bucket=cvna-sp0b-s03-d2290ce8 prefix=sp0b-s03/560dd7fa7cb44c90b85a9372d37ed849
SP0B_KMS_PROVIDER=PASS mode=local_kek key_id=sp0b-local-kek-v1 dek_bits=256 envelope_version=1 aws_kms_deferred=true
SP0B_ENVELOPE_ROUNDTRIP=PASS payload_bytes=64 envelope_bytes=194
SP0B_ENVELOPE_AAD=PASS aad_fields=tenantId,storageProfileId,objectId tamper_attempts=5 rejected=5 failure_rate=100%
SP0B_CROSS_OBJECT_TRANSPLANT=PASS source_key=sp0b-s03/560dd7fa7cb44c90b85a9372d37ed849/envelope-a.bin target_key=sp0b-s03/560dd7fa7cb44c90b85a9372d37ed849/envelope-b-transplant.bin copied_envelope_decrypt_failed=true failure_rate=100%
SP0B_S3_SSE_KMS=PASS requested_method=aws:kms response_method=aws:kms response_key_id=arn:aws:kms:sp0b-kms roundtrip=true
SP0B_BUCKET_VERSIONING=PASS status=Enabled
SP0B_CONDITIONAL_WRITE=PASS create_if_none_match=200 overwrite_if_none_match=412 error_code=PreconditionFailed original_preserved=true
SP0B_VERSIONED_READ=PASS versions=2 fixed_v1_equal=true fixed_v2_equal=true latest_equal_v2=true version_ids_distinct=true listed_both=true
SP0B_S03_POC=PASS bucket_versioning=Enabled backend=minio
SP0B_SECRET_REDACTION=PASS generated_secret_found_in_output=false
SP0B_S03_RESULT=PASS
```

说明：负向用例包含 `tenant`、`storageProfile`、`objectId`、`crossObject`、`ciphertext` 五类；跨对象搬运使用真实 MinIO 对象读写完成复现。服务端 SSE-KMS 请求使用 MinIO `MINIO_KMS_SECRET_KEY` 本地密钥配置，MinIO 将密钥 ID 规范化为 `arn:aws:kms:sp0b-kms`，与请求键名展示不同但请求往返与密文读取均成功。

## 4. 复现命令

```bash
cd /home/dhz/proj/ImagingCloudVNC
bash spikes/sp0-b-s3/scripts/run-envelope-conditional.sh
bash spikes/sp0-b-s3/scripts/verify-isolation.sh
bash spikes/sp0-b-s3/scripts/run-streaming-multipart.sh
dotnet test tests/architecture/CloudVNA.ArchitectureTests/CloudVNA.ArchitectureTests.csproj --no-restore --nologo --verbosity minimal
```

## 5. 首跑问题与修复留痕

1. S03 首次运行 `EnvelopeEncryption.cs` 的本地 KEK 数据密钥包裹路径时，将 AES-GCM `Encrypt` 的密文/认证标签参数位置写反，触发 `SP0B_CONNECT=FAIL ... Plaintext and ciphertext must have the same length.`；调整参数顺序为 `(nonce, plaintext, ciphertext, tag, associatedData)` 后重编译并重跑，全部验收项通过。保留该首跑问题留痕，不修改既有 S01/S02 日志。

## 6. 限制与未决项

| 编号 | 限制/未决项 | 处置 |
|---|---|---|
| `SP0B-L01` | 当前仍无 AWS 测试账号/凭据，真实 AWS S3 桶连通、真实 AWS KMS 密钥策略与 SSE-KMS 响应尚未实测 | 按 `03` 留待 `M1 E1`，`--backend aws --scenario envelope-conditional` 分支已就绪；不得以 MinIO 结果冒充 AWS 实测 |
| `SP0B-L06` | 本地 KMS 提供者为进程内随机 KEK，仅用于 PoC 的信封包裹与 AAD 绑定验证，不具备 HSM/密钥轮换/审计能力；MinIO `MINIO_KMS_SECRET_KEY` 亦非外部 KES | 生产 KMS 接入与密钥生命周期在 M1/M2 存储适配层设计与验证；本证据仅声明本地信封与 MinIO SSE-KMS 实测 |
| `SP0B-L05` | 1 GiB 流式上传、并发宿主级 RSS 与双后端完整差异报告仍属 `CVNA-M0-T08-S04` | 由 S04 汇总 S01–S03 证据并逐项记录 MinIO 与 AWS 测试桶差异（AWS 真实桶受 `SP0B-L01` 限制） |

## 7. 签署

- 执行人：`Hansen`（存储后端负责人）
- 签署方式：个人开发者自评，无第二评审人
- 结论：S03 的 AAD 篡改/跨对象搬运解密失败率 100%、条件写防覆盖、`objectVersionId` 固定读取与本地 KMS 信封加密往返均实测通过；MinIO 本地 KMS SSE-KMS 往返通过，真实 AWS KMS/S3 仍按 `03` 留待 `M1 E1`，`SP0` 总门禁仍未举行。

# 医院 BYOS 开通与最小 IAM 权限手册（M1 初版）

- 版本：`V1.0.0`（与 M1 发布候选一致）
- 更新日期：`2027-01-02`
- 关联任务：`CVNA-M1-T06`（凭据加密与轮换）、`CVNA-M1-T08`（Orphan GC）、`CVNA-M1-T10-S03`（本手册）
- 适用范围：医院自备对象存储（BYOS，当前仅 AWS S3 兼容 S3 API；本地等价验证使用 MinIO `LOCAL_EQUIVALENT_NOT_AWS`）
- 安全红线：**本手册及仓库任何文件不得写入真实 AccessKey/SecretKey/KEK 明文；凭据仅通过运行期环境变量或 Secret Store 注入。**

## 1. 开通前检查清单

1. 已获得租户 ID（`tenantId`）与 `StorageProfile` ID（`profileId`）。
2. 医院已创建**租户独占** Bucket（不得与其他租户共用 Bucket 或 IAM 用户），并启用版本控制。
3. 已确定受控前缀 `profileKeyPrefix`（例如 `hosp/`；不得包含 `..`、前导 `/`、控制字符或空段）。
4. 已确定加密模式与密钥引用：
   - `SseKms`：`alias/<kms-key>` 或合规 KMS 引用；
   - `EnvelopeAesGcm`：本地/合规 KEK 引用（`local-kek://...`），应用层 AES-256-GCM 信封加密。
5. 已确定凭据轮换重叠窗口（必须 `> 0` 且 `≤ 7 天`）与 Orphan GC 宽限期（`≥ 0`，建议 `≥ 24h`），首次清理必须 `dry-run`。
6. 已确定非敏感凭据引用（例如 `vault://kv/cvna/byos`），用于凭据元数据登记；**引用不是密钥本身**。

以上 1–6 由 `ByosProvisioningChecklist.Build`（`src/modules/Storage/CloudVNA.Modules.Storage.Application/Provisioning/ByosProvisioningChecklist.cs`）进行程序化校验：非法端点/桶名/前缀、轮换窗口越界、未默认 dry-run、或凭据引用缺失/像明文密钥时均拒绝开通。

## 2. Bucket 与最小 IAM 权限

### 2.1 Bucket 配置

- 每租户独立 Bucket；开启版本控制（Versioning `Enabled`）。
- 服务端加密建议启用 SSE-KMS（`aws:kms`）并绑定专用 Key；若采用应用层信封加密，仍建议开启服务端加密作为纵深防御。
- 生命周期策略不得自动删除被 PG 引用的对象；归档/转换由生命周期任务显式管理。

### 2.2 最小 IAM 策略（仅允许授权前缀）

```json
{
  "Version": "2012-10-17",
  "Statement": [
    {
      "Sid": "CvnaBucketList",
      "Effect": "Allow",
      "Action": ["s3:ListBucket"],
      "Resource": ["arn:aws:s3:::<hospital-bucket>"],
      "Condition": {"StringLike": {"s3:prefix": ["<profileKeyPrefix>*"]}}
    },
    {
      "Sid": "CvnaObjectReadWrite",
      "Effect": "Allow",
      "Action": ["s3:GetObject", "s3:PutObject", "s3:DeleteObject", "s3:GetObjectVersion"],
      "Resource": ["arn:aws:s3:::<hospital-bucket>/<profileKeyPrefix>*"]
    },
    {
      "Sid": "CvnaKms",
      "Effect": "Allow",
      "Action": ["kms:GenerateDataKey", "kms:Decrypt", "kms:DescribeKey"],
      "Resource": ["arn:aws:kms:<region>:<account-id>:key/<key-id>"]
    }
  ]
}
```

- 禁止授予 `s3:ListAllMyBuckets`、`s3:*`、跨 Bucket 通配或 `iam:*`。
- 测试/生产凭据必须属于独立 IAM 用户；两个租户不得复用同一凭据（跨租户拒绝率必须 100%）。

## 3. 凭据登记（只写接口）

1. 运维将 AccessKey/SecretKey 写入 Secret Store（Vault/KMS 等），得到引用 `vault://...`。
2. 通过凭据只写接口登记到 `StorageProfile`：`StorageCredentialService.StoreCredentialAsync` 使用 KEK 以 AES-256-GCM 加密凭据载荷，数据库仅存密文、nonce、tag、密钥引用与版本；读取/日志均不返回明文。
3. 轮换凭据时使用同一接口写入新版本，服务在重叠窗口内支持新旧版本解析，完成后撤销旧凭据。
4. 严禁：将 Secret 写入 Git、工单、聊天、普通日志、镜像或文档；严禁在配置文件中填写真实值。

## 4. 开通步骤（可复现）

1. 准备环境变量（仅名称示意，值由运行环境注入）：`CLOUDVNA_S3_TEST_BACKEND`、`CLOUDVNA_S3_TEST_ENDPOINT`、`CLOUDVNA_S3_TEST_REGION`、`CLOUDVNA_S3_TEST_BUCKET`、`CLOUDVNA_S3_TEST_ACCESS_KEY`、`CLOUDVNA_S3_TEST_SECRET_KEY`；AWS 后端使用对应 `CLOUDVNA_S3_AWS_*`。
2. 创建 `StorageProfile`（`StorageProfile.Create`）并通过 `ByosProvisioningChecklist.Build` 校验，确认返回 6 步清单且无异常。
3. 写入凭据（只写接口）并验证 `ResolveAsync` 可在当前租户下解密；跨租户访问必须失败。
4. 运行存储契约矩阵（本地等价或真实 BYOS）：
   - 本地等价：`bash scripts/storage/run-s3-dual-backend-matrix.sh --backend minio`
   - 真实 AWS：`bash scripts/storage/run-s3-dual-backend-matrix.sh --backend aws`（需 `CLOUDVNA_S3_AWS_*`，无凭据时脚本诚实返回 `NOT_EXECUTED` 退出 3）
5. 运行跨租户负向探针（两个独立实例/凭据）：
   - `bash scripts/storage/run-cross-tenant-storage-negative-tests.sh`
   - 判据：`cross_denied=8/8`、`cross_read_bytes=0`、`own_authorized=2/2`。
6. 配置 Orphan GC（WorkerHost `Storage:Gc:*`）：
   - `Enabled=true`、`DryRun=true`（首次必须）、`GraceHours>=24`、`IntervalSeconds>0`；
   - 配置 `Storage:Credential:KeyBase64`（KEK，Base64 32 字节）与 `Storage:Credential:KeyId`；
   - 观察首批 dry-run 日志 `candidates=... deleted=0`，核对清单后经变更审批关闭 `DryRun`。
7. 执行 PG-BYS 对账（验证 DB 与 BYOS 一致）：
   - 设置 `CLOUDVNA_RECON_POSTGRES`、`CLOUDVNA_RECON_TENANT_ID`、`CLOUDVNA_RECON_PROFILE_ID`、`CLOUDVNA_RECON_S3_*`；
   - 运行 `python3 scripts/storage/reconcile-pg-bys.py --check-hashes`；
   - 退出码 0 表示零差异；4 表示存在差异（JSON 中 `issues[].kind` 可解释）；2 为配置错误。

## 5. 凭据轮换与回退

- 重叠窗口：在 `CredentialRotationOverlap`（≤7 天）内同时保留旧/新凭据；新凭据写入并验证成功后，再撤销旧凭据。
- 回退点：撤销旧凭据前，确认新凭据完成契约矩阵与至少一次读写验证；若新凭据失败，保留旧凭据并回滚 `credential_version` 指针（不删除密文记录，审计留痕）。
- 失效与缓存：凭据解析缓存 TTL ≤30s；吊销后新请求立即拒绝，存量连接在 SLA 内失效。

## 6. 清理（Orphan GC）

- 算法：`BYOS 列举对象（仅授权前缀） − DB 有效引用 − 临时/保留保护对象`，并叠加最小宽限期；dry-run 清单与执行允许集必须逐键一致。
- 宽限期默认 ≥24h；被 Manifest/导出临时引用或 LegalHold/保留保护的对象不得删除；授权前缀外对象不触碰。
- 批次审计写入 `audit.audit_log`（`storage.orphan_gc.batch`），包含批次 ID、候选数、删除数、失败数、被拦截数与删除键列表。
- 故障恢复：删除失败记录 `failedKeys` 并以 `Failure` 审计，下一批次只重试剩余候选；已引用/受保护对象误删数必须为 0。

## 7. 非编写者验证记录（TC-OPS-001）

- 程序化校验证据：`StorageSecurityReconciliationTests.Byos_provisioning_checklist_validates_references_rotation_and_dry_run_default`（`Requirement=CVNA-M1-T10-S03`）与 `docs/verification/artifacts/m1/t10-s03-byos-runbook.md`。
- 本地等价演练证据：跨租户负向探针（`docs/verification/artifacts/m1/security/t10-s01-cross-tenant-negative.json`）、PG-BYS 对账探针（`docs/verification/artifacts/m1/chaos/t10-s02-reconciliation-probe.json`）、MinIO 矩阵（`docs/verification/artifacts/m1/test-results/t09-s02-matrix-minio.log`）。
- **真实非编写者人工开通演练（另一名工程师按本手册独立执行并签字）尚未完成**：当前执行环境仅单执行者，未伪造他人签字；登记为 `TC-OPS-001` 待安排项（P2 限制），在真实医院/BYOS 环境演练时补记执行人、时间（UTC）与结果。

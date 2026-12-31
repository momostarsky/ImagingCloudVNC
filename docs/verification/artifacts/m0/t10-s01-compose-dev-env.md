# `CVNA-M0-T10-S01` Compose 一键开发环境与依赖服务自检证据

- 任务：`CVNA-M0-T10-S01`（`M0`，`CVNA-M0-T10` 第 1 个子任务）
- 关联验收：`TC-OPS-001`（Compose 一键启动）
- 执行基态：`main` `9ed94e5f417f1a103dd94a9fb84e9dcbb1c1351d`
- 执行日期：2026-12-31（UTC）
- 执行与自评人：`Hansen`（个人开发者）
- 结论：`CVNA-M0-T10-S01 = Done`（C1–C4 全满足；不预填 `SP0`/`X0`）

## 1. 验收口径对照

| `docs/dev/08` 验收要求 | 实测结果 | 证据 |
|---|---|---|
| 编写 `deploy/compose/` 与 `scripts/dev-up.sh` 启动 PG16/MinIO 等依赖服务并自检 | 已交付 `deploy/compose/compose.yaml`、`.env.example`、`Dockerfile.hosts`、`postgres-init.sh`、`scripts/dev-up.sh`、`scripts/verify-compose-tc-ops-001.sh` | [compose.yaml](../../../../deploy/compose/compose.yaml)、[dev-up.sh](../../../../scripts/dev-up.sh) |
| 干净环境无预置卷/本地数据库缓存下 5 次全新拉起全部成功（`TC-OPS-001`） | 5/5 PASS；每次唯一 Compose project 与全新命名卷，`down -v` 前后清理，耗时 16/16/15/16/16 秒 | [t10-s01-compose-tc-ops-001.log](test-results/t10-s01-compose-tc-ops-001.log)、[run1](test-results/t10-s01-compose-run1.log) |
| 5 Host 容器健康检查全部 `healthy` | 5/5 `healthy`（`ApiHost`、`IngestionHost`、`DicomWebHost`、`DimseHost`、`WorkerHost`） | 各 run 日志 `COMPOSE_HEALTH=7/7`、`COMPOSE_HOSTS_HEALTHY=5/5` |
| 迁移 Job 全部成功退出（exit code 0） | 5/5；`migrate` 容器 `Exited (0)`，`COMPOSE_MIGRATIONS=PASS applied=4 pending_before=4` | 各 run 日志、[t10-s01-compose-run1.log](test-results/t10-s01-compose-run1.log) |
| RLS 自检 | 5/5 PASS：`COMPOSE_RLS_CHECK=PASS runtime_roles=cvna_app,cvna_worker`（`RlsReadinessCheck.EvaluateAsync`） | 各 run 日志 |
| 合成种子校验 | 5/5 PASS：`COMPOSE_SYNTHETIC_SEED=PASS tenant_id=11111111-1111-4111-8111-111111111111 membership_rows=1 role_assignment_rows=1 rls_no_context_rows=0` | 各 run 日志 |
| 文档步骤无隐藏人工先验操作 | `scripts/dev-up.sh` 首次运行自动生成被忽略的 `.env` 凭据、校验/构建本地 Host 镜像、执行迁移与健康等待；`docs` 命令见 §6 | [scripts/dev-up.sh](../../../../scripts/dev-up.sh) |
| 生产业务代码不夹带下一里程碑业务逻辑 | 生产 `src/` 变更 0 行；仅新增 `tools/CloudVNA.Migrate` 迁移作业工具，无业务端点/业务表 | `git diff --stat -- src` 为空 |

## 2. 交付实现

### 2.1 Compose 拓扑与镜像锁定

- `postgres`：`postgres:16@sha256:8c56a5f8982cf54400049fdfa1887ac6c3894f9a3c2e1c96646a69a7b9751084`，挂载 `scripts/postgres/bootstrap-rls-roles.sql` 与 `deploy/compose/postgres-init.sh`，首次空卷初始化角色与 `cloudvna` 数据库。
- `minio`：`minio/minio:RELEASE.2025-07-23T15-54-02Z`，`/minio/health/live` 健康检查。
- `migrate`：一次性 Job（`restart: "no"`），以 `cvna_migrator` 执行 EF Core 迁移，随后以 `cvna_app` 执行 RLS 自检与合成种子校验。
- 5 个 Host：`api`、`ingestion`、`dicomweb`、`dimse`、`worker`，使用同一本地镜像 `cloudvna-hosts:local`（ASP.NET 运行镜像 + 5 个 Host 发布产物 + 迁移工具），均配置容器健康检查与 `depends_on: migrate service_completed_successfully`。
- 端口仅绑定 `127.0.0.1`：PG `15432`、MinIO `19000/19001`、API `28080`、Ingestion `28081`、DICOMweb `28082`、DIMSE `11112`、Worker `28083`（避开本机既有端口 `18081` 冲突）。

### 2.2 凭据与配置

- `.env.example` 只提供占位值（`__GENERATED__`）；真实 `deploy/compose/.env` 由 `scripts/dev-up.sh` 首次运行时用 `openssl rand -hex 24` 生成并被 `.gitignore` 忽略。
- 角色密码由容器内 `postgres-init.sh` 通过 psql 变量绑定设置，不落库到仓库；Compose 日志与证据文件无密码输出。
- 连接串：迁移使用 `cvna_migrator`，业务运行时 Host 使用 `cvna_app`/`cvna_worker`，合成种子使用本地 `postgres` 超级用户仅用于写入平台层测试租户，符合单租户 RLS fail-closed 语义。

### 2.3 迁移 Job 自检内容

1. `CloudVnaDbContext.Database.MigrateAsync()` 在全新数据库上应用全部 4 个迁移（`pending_before=4`）。
2. `RlsReadinessCheck.EvaluateAsync` 以 `cvna_app` 连接校验角色与全部 RLS 策略健康。
3. 以确定性 UUID 幂等写入合成租户/成员/角色分配；再以 `cvna_app` 在新事务中验证：
   - 未设置 `app.tenant_id` 时 `tenancy.membership` 可见行数 = `0`（RLS fail-closed）；
   - 设置 `app.tenant_id` 后 `membership_rows=1`、`role_assignment_rows=1`。

## 3. 运行环境与锁定镜像

- 主机：Linux，工作目录 `/home/dhz/proj/ImagingCloudVNC`
- Docker `29.10.2`（build `57d3ebd`），Docker Compose `v5.8.1`
- .NET SDK `10.0.405`
- 本地镜像：
  - `postgres:16@sha256:8c56a5f8982cf54400049fdfa1887ac6c3894f9a3c2e1c96646a69a7b9751084`
  - `minio/minio:RELEASE.2025-07-23T15-54-02Z`（`sha256:cbefcb479b0653c82bcafd1ff742b0ac45e0f48bf5daa683f999c1cc23ffaedb`；由 `SP0-B` 同源官方二进制镜像标记）
  - 基础运行时 `mcr.m.daocloud.io/dotnet/aspnet:10.0`（`sha256:48d998547a4ababd526e52f9d11420393ca8671648025978813ec7f46feae8b4`）
  - 本地构建产物 `cloudvna-hosts:local`（`sha256:43241b3a740a971068d811aad4d17e9e8a5aec2e9d6d45de90d417457c9c912e`）

## 4. `TC-OPS-001` 五次冷启动结果

| 轮次 | Compose project | 耗时 | 结果 | 健康服务 | 迁移 Job | RLS 自检 | 合成种子 |
|---|---|---|---|---|---|---|---|
| 1/5 | `cvna-tcops-20261231083811-run1` | 16s | PASS | 7/7（Host 5/5 + 依赖 2/2） | exit 0 | PASS | PASS |
| 2/5 | `cvna-tcops-20261231083811-run2` | 16s | PASS | 7/7 | exit 0 | PASS | PASS |
| 3/5 | `cvna-tcops-20261231083811-run3` | 15s | PASS | 7/7 | exit 0 | PASS | PASS |
| 4/5 | `cvna-tcops-20261231083811-run4` | 16s | PASS | 7/7 | exit 0 | PASS | PASS |
| 5/5 | `cvna-tcops-20261231083811-run5` | 16s | PASS | 7/7 | exit 0 | PASS | PASS |

汇总日志末尾：
`TC_OPS_001_RESULT=PASS runs=5/5 clean_start_volumes=5/5 hosts_healthy=5/5 dependencies_healthy=2/2 migrate_job_exit0=5/5 rls_self_check=5/5 synthetic_seed_check=5/5`

每轮均由脚本在启动前/结束后对唯一 project 执行 `docker compose down -v --remove-orphans`，并在启动后独立校验 `COMPOSE_HEALTH=7/7`、5 个 Host 健康标记与迁移日志四个 PASS 标记。

## 5. 静态与回归校验

- `bash -n` 脚本语法：PASS；`docker compose config -q`：PASS；`dotnet build tools/CloudVNA.Migrate`：0 warning / 0 error — [t10-s01-static-checks.log](test-results/t10-s01-static-checks.log)
- 架构依赖测试：`52/52` 通过 — [t10-s01-architecture-tests.log](test-results/t10-s01-architecture-tests.log)
- `src/` 生产代码变更：0 行

## 6. 复现命令

```bash
# 一、首次一键启动（自动生成 deploy/compose/.env 并构建 cloudvna-hosts:local）
./scripts/dev-up.sh

# 二、TC-OPS-001：5 次干净卷冷启动验证并归档日志
bash scripts/verify-compose-tc-ops-001.sh 5 \
  > docs/verification/artifacts/m0/test-results/t10-s01-compose-tc-ops-001.log 2>&1

# 三、清理本地栈（可选）
./scripts/dev-up.sh --down
```

前置条件：Linux + Docker Engine（含 Docker Compose v2）+ .NET 10 SDK + `openssl`；仓库外无需预置卷、数据库或 MinIO 数据。若本机不存在 `postgres`/`minio` 锁定镜像且无外网，`dev-up.sh` 会按 `T10S01-L01` 失败退出而不是静默切换镜像。

## 7. 失败/限制项（如实保留）

- `T10S01-L01`：5 次冷启动复用已构建的 `cloudvna-hosts:local` 与本地缓存镜像，未验证断网环境首次 `docker pull`；镜像拉取依赖主机网络，拉取失败时脚本显式失败退出。
- `T10S01-L02`：本次合成种子仅覆盖 `tenancy` 平台租户/成员/角色分配原语；`StorageProfile`/Gateway 证书等合成数据与生成器自检由 `CVNA-M0-T10-S02` 完成。
- `T10S01-L03`：为适配当前环境，`cloudvna-hosts:local` 使用本地已有 ASP.NET 基础镜像 `mcr.m.daocloud.io/dotnet/aspnet:10.0` 构建；`minio/minio:RELEASE.2025-07-23T15-54-02Z` 标签在本地由 `SP0-B` 同源官方二进制镜像赋予，干净主机需访问镜像仓库拉取同 tag。
- `T10S01-L04`：`migrate` 日志中存在 Npgsql 探测本机 Kerberos 库的诊断输出 `Cannot load library libgssapi_krb5.so.2`（非致命，不影响迁移/Rls/种子校验，Job exit 0）；未修改基础镜像，保留日志原始输出。
- `T10S01-L05`：本次仅验证 Compose 开发环境与依赖服务自检；`SP0` 汇总、`X0` 评审、ADR 签署与一致性基线仍待 `CVNA-M0-T10-S03`/`S04` 完成，不预填门禁结论。

## 8. 产物与日志 SHA-256

| 文件 | SHA-256 |
|---|---|
| `deploy/compose/compose.yaml` | `74a671d9d4e101ac29c6c6f9c8e038638ee37f571e842c7cd5e79b2068b402c2` |
| `deploy/compose/.env.example` | `f73dfb26dd025ff4c0e737af58b711f716ddae4701c89fb84dbd5fcbb075b841` |
| `deploy/compose/Dockerfile.hosts` | `a8c06fc24c5e951019d65ffd11342cd6357703ae976c14fe3b93f4247bbf943b` |
| `deploy/compose/postgres-init.sh` | `9b3346723ab2302c8806c1f545ade41fb5cddcd453f4172846127954880efb1e` |
| `scripts/dev-up.sh` | `cf5fbf4b8b814b6c4d63516e7c7d1bb6bd8bbca51f0f4ecd1e25df77775710f7` |
| `scripts/verify-compose-tc-ops-001.sh` | `9d548cd6c9b14d960b20201e22350e96d5ab59caefe6c51afc2eb2727d29b7f3` |
| `tools/CloudVNA.Migrate/CloudVNA.Migrate.csproj` | `1d042713933ccef43b8fa4ac318401ee31343b154356c9ed2f2fa85bddf173ad` |
| `tools/CloudVNA.Migrate/Program.cs` | `3f0a6514d1677432912989d4ce92ec71772bb54b19566d4fc0d3e07b17e3c95c` |
| `tools/CloudVNA.Migrate/packages.lock.json` | `e473e61beff8398228eb5fde62eec0b778067cb76d8ff2e7eb57cd020f9a6034` |
| `test-results/t10-s01-compose-tc-ops-001.log` | `89a1a9536068f7501d1d9f3641d2a6e34b6cc1fe6fb6fb5f590606302950f1a9` |
| `test-results/t10-s01-compose-run1.log` | `53971d64a1b66e53fd700d6c9c14dcf6399ca0e7ee7740f48edd234bceb97eaa` |
| `test-results/t10-s01-compose-run2.log` | `c25a0a1f971eec5fd27a09d3697d258aaa5e8ddd19d047fba9cb7c367e6918d3` |
| `test-results/t10-s01-compose-run3.log` | `42ca36d19ac1cdeb983d87ac54383296bfa764d55eb042b601160fa183bec08c` |
| `test-results/t10-s01-compose-run4.log` | `f2e4dd9bdbe237df3790772e466ce45ec78d121d085b72fccb13ea4eef9edb47` |
| `test-results/t10-s01-compose-run5.log` | `53e34bb7e17cdc6558a05cc5ac4baf5f1de008874eba119e5242a7fac1f69893` |
| `test-results/t10-s01-static-checks.log` | `f6be12d367ba77d99683e5d44894f492598a6799400d0dd5a3cd48de5404ca3e` |
| `test-results/t10-s01-architecture-tests.log` | `1b0e408f65f3accaf2a6f572b939cc8b3ce0e7b8323bc529e6bdd8d060e5e5eb` |

> 本证据文件自身不计入上表（避免循环哈希）。

## 9. C1–C4 自评与签署

- `C1`（设计与验收确认）：`1` — Compose 拓扑、5 Host/迁移 Job、健康检查、凭据与 `TC-OPS-001` 验证方案已按 `docs/dev/01 §8.2`、`docs/dev/02 TC-OPS-001` 落地。
- `C2`（实现合入受保护分支且构建通过）：`1` — 经 PR 检查合入 `main`（随后 PR 号与提交见进度同步记录）。
- `C3`（关联测试与质量门禁通过）：`1` — `TC-OPS-001` 5/5 PASS、隔离/配置/工具构建 0 警告、架构 52/52。
- `C4`（DoD 核验与证据归档）：`1` — 证据、日志与哈希已归档；`src/` 0 行变更；未预填 `SP0`/`X0`。

- 签署：`Hansen`（个人开发者，主责自评；不虚构第二评审人），2026-12-31

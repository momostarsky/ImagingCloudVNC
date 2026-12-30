# CVNA-M0-T07-S01 — SP0-A 隔离 PoC 工程、fo-dicom 锁定与 DICOM TLS 夹具证据

| 字段 | 值 |
|---|---|
| 证据编号 | `CVNA-M0-T07-S01` |
| 所属主任务 | `CVNA-M0-T07`（SP0-A fo-dicom SC 与反向 Association/TLS PoC；本子任务 1/4，父任务按 AND roll-up 保持 `进行中`/`0%`） |
| 架构基线 | `CVNA-ARCH-1.2.1` |
| 前置依赖 | `CVNA-M0-T02-S04`（`Done`）；隔离 spike 仅在 `spikes/` 内准备，不进入 `src/` 或主解决方案 |
| 执行日期 | `2026-12-30`（UTC） |
| 执行基态 | `main` = `0d941fbd44166ebfba0b1ea8a4bab9b9a222a943`（PR `#1` squash 合并提交，分支保护生效） |
| 个人开发者签署 | `Hansen`（个人开发者模式，按角色自评并留存真实命令日志） |

## 1. 验收判据与结论

| 验收判据（`docs/dev/08` `CVNA-M0-T07-S01`） | 实际结果 | 证据 |
|---|---|---|
| 在 `spikes/` 建立隔离 PoC 工程，不被 `src/` 引用 | `PASS`：`spikes/sp0-a-sc/Sp0A.Spike.csproj` 与 `Program.cs` 已建立；`CloudVNA.sln` 未包含 `spikes`；`src/` 全量扫描 0 条 `spikes/` / `CloudVNA.Spike.Sp0A` 引用；正向隔离脚本退出码 `0`，负向注入 `ProjectReference` 后退出码 `1` 并报告 2 条违规；架构测试新增隔离断言并全量 `50/50` 通过 | `t07-s01-isolation-check.log`、`t07-s01-isolation-negative.log`、`t07-s01-architecture-tests.log` |
| 锁定 `fo-dicom` 版本 | `PASS`：沿用根 `Directory.Packages.props` 中央版本 `fo-dicom 5.2.6`，spike 项目内不覆盖 `Version`；`packages.lock.json` 记录 `net10.0` 共 13 个 NuGet 包（直接 `fo-dicom 5.2.6` + 12 个传递依赖），`dotnet restore --locked-mode` 通过；运行输出 `fo-dicom-assembly-version=5.2.6.0` | `t07-s01-isolation-check.log`、`t07-s01-spike-build.log` |
| DICOM TLS 测试证书夹具 | `PASS`：提供可复现规格 `fixtures/tls-fixture.json` 与生成/校验脚本；生成 CA（序列 `1001`）、SCP 服务端证书（`sp0a-scp.local`，SAN `DNS:localhost, DNS:sp0a-scp.local, IP:127.0.0.1`，EKU `serverAuth`，序列 `1002`）、SCU 客户端证书（`sp0a-scu-client`，EKU `clientAuth`，序列 `1003`）；CA/叶证书 RSA-3072 + SHA-256；证书链与密钥匹配校验通过；双向 TLS 握手 `TLSv1.3` / `TLS_AES_256_GCM_SHA384` 且主机名校验 `localhost` 通过；私钥落入 `.gitignore` 目录且 `git ls-files` 计数为 0 | `t07-s01-tls-fixtures.log`、`t07-s01-tls-fixtures-negative.log` |
| 依赖与脚本可复现 | `PASS`：`verify-isolation.sh` 一条命令完成隔离边界、中央版本、锁文件版本与 `--locked-mode` 恢复校验；`generate-tls-fixtures.sh` 支持 `--force` 重新生成、默认复用已有夹具、`--verify-only` 只校验；负向篡改客户端证书后用于 `sslclient` 校验失败并退出码 `2`；SBOM 校验脚本排除隔离 spike 锁文件后，对 `CVNA-M0-T06-S03` 归档 SBOM 复核仍为 `47/47/47`、`findings=[]`、`PASS` | `t07-s01-isolation-check.log`、`t07-s01-tls-fixtures-negative.log`、`t07-s01-sbom-filter-check.log` |

**结论：`CVNA-M0-T07-S01` = `Done` / `100%`（C1-C4 = `1/1/1/1`）。** 本子任务仅完成 SP0-A 的隔离工程、依赖锁定与 TLS 夹具准备；不声明 S02–S04 的 DIMSE/反向关联/报告结论，不改变 `SP0=Pass`（未评审）与 `X0=未启动`。

## 2. 变更边界与规模

- 生产业务源码 `src/`：**0 行新增/修改**；未新增或修改业务功能实现。
- 非生成代码/配置/测试文件：**8 个**（`.gitignore`、`scripts/ci/verify-sbom.py`、spike 工程与程序、TLS 夹具规格、2 个脚本、`SpikeIsolationTests.cs`），满足 `≤12` 非生成文件限制；其中 `Program.cs` 12 行、`SpikeIsolationTests.cs` 79 行。
- 仅隔离 spike 的锁文件（`packages.lock.json`，由还原生成）与测试日志/证据文档为新增加生成产物；未将任何 `.key`/`.pem` 或 `.tls-fixtures/` 纳入版本控制。
- `scripts/ci/verify-sbom.py` 仅将 `spikes` 目录排除出主解决方案 SBOM 的锁文件集合，保持隔离原则并避免把 PoC 依赖冒充生产组件；`t07-s01-sbom-filter-check.log` 以归档主 SBOM 实测过滤后仍为 47 个组件。

## 3. 产物清单与 SHA-256

| 产物 | 类型 | SHA-256 |
|---|---|---|
| `.gitignore` | 配置 | `c052c2261cd3209343a83f530bebfd351c2cefb5be3c961454327449031cbd64` |
| `spikes/sp0-a-sc/Sp0A.Spike.csproj` | 工程 | `386954e802f31db483035637713195d0e0ce148027330e5a080d00667a3b93b4` |
| `spikes/sp0-a-sc/Program.cs` | 源码 | `f7b22e3ab68ac7ffe766eb14aefb4908e511c4f1a214f596ea63e8b26090abbf` |
| `spikes/sp0-a-sc/packages.lock.json` | 锁文件 | `ba25a5532c584a4c43176761347748f6a1aa3852061472f9d086c2e0a3404fd6` |
| `spikes/sp0-a-sc/fixtures/tls-fixture.json` | 夹具规格 | `7eee79f91631ebfc39bce4d298c141e2f890e88f01b362c1ec9c0745d5fe4e72` |
| `spikes/sp0-a-sc/scripts/generate-tls-fixtures.sh` | 脚本 | `5af036a28b934740d7a00fd53d30b97f6b8057fd41c7a2c62adf138683df7e7d` |
| `spikes/sp0-a-sc/scripts/verify-isolation.sh` | 脚本 | `f5f5b3273f1d6fe301afbb2424442df8f5395817e64ce7645707dc7a82d66f29` |
| `scripts/ci/verify-sbom.py` | CI 脚本 | `4504d6789acea81f017597f39d144b674f12141cafe2d53f1552846185f7a3f2` |
| `tests/architecture/CloudVNA.ArchitectureTests/SpikeIsolationTests.cs` | 测试 | `cf6465b757ee649be9a0449073423ab10ba211ea0ec5ea665b60e3d8cedbc3bc` |
| `docs/verification/artifacts/m0/test-results/t07-s01-isolation-check.log` | 日志 | `60c617fbe5289eef203ddd94cf52600a5ca578baa91e5beafd304041a9af58e0` |
| `docs/verification/artifacts/m0/test-results/t07-s01-isolation-negative.log` | 日志 | `db02f3fc9fed0163782f6a31e5e4bfac4ad0b8850bb6ec17cd7e373905eeb65d` |
| `docs/verification/artifacts/m0/test-results/t07-s01-spike-build.log` | 日志 | `113681301a283238ac231130d7dbc3dc7e1cccb5bff32a701072a99f56a66a23` |
| `docs/verification/artifacts/m0/test-results/t07-s01-tls-fixtures.log` | 日志 | `a078c483b430ece2c32c2ff67652cc83d99858ea04e6596f5d96fdf67a29bc31` |
| `docs/verification/artifacts/m0/test-results/t07-s01-tls-fixtures-negative.log` | 日志 | `ea2491a793044ae477a98ca16e61e693b14d855882feeec9c9dbf5fd1f449766` |
| `docs/verification/artifacts/m0/test-results/t07-s01-architecture-tests.log` | 日志 | `0d5f4d5bbe938d58a51c34aebe964a1275a36ea333e90e19b7101f3b98016b9d` |
| `docs/verification/artifacts/m0/test-results/t07-s01-sbom-filter-check.log` | 日志 | `3b3e380a513c016abd939b7684afd145cbae6d5825bea57a309b3b114453262f` |

## 4. 实现要点

1. **隔离工程**：`spikes/sp0-a-sc/Sp0A.Spike.csproj` 为 `net10.0` 控制台 PoC，AssemblyName 为 `CloudVNA.Spike.Sp0A`，仅引用中央版本管理的 `fo-dicom`；不加入 `CloudVNA.sln`，`src/` 无任何 `ProjectReference`/`Include` 指向 `spikes/`。`Program.cs` 打印 `spike=sp0-a-sc`、`fo-dicom` 程序集版本 `5.2.6.0`、信息版本 `5.2.6+fb8beee64a38290160c4a966a630a6724a5d54d7` 及 `DicomDataset` 类型，验证依赖可加载。
2. **依赖锁定与可复现**：根 `Directory.Packages.props` 为单一版本源；spike `packages.lock.json` 固化 `fo-dicom 5.2.6` 及 12 个传递依赖（共 13 个包）；`dotnet restore --locked-mode` 与 `dotnet build --no-restore` 均退出码 `0`，构建 `0 Warning(s)/0 Error(s)`。
3. **DICOM TLS 夹具**：`fixtures/tls-fixture.json` 定义 test-only CA/服务端/客户端参数；`generate-tls-fixtures.sh` 使用 OpenSSL 3 生成本地密钥与证书，要求：
   - CA：`basicConstraints=critical,CA:TRUE,pathlen:0`、`keyUsage=critical,keyCertSign,cRLSign`；
   - 服务端：`CN=sp0a-scp.local`、SAN 含 `DNS:localhost`、`DNS:sp0a-scp.local`、`IP:127.0.0.1`、EKU `serverAuth`；
   - 客户端：`CN=sp0a-scu-client`、EKU `clientAuth`；
   - 叶证书有效期 825 天、CA 3650 天，摘要 `sha256`，密钥 RSA 3072；
   - 脚本校验证书链、用途、有效期、证书/私钥公钥匹配、SAN/EKU，并通过 Python `ssl` 做真实双向 TLS 握手（要求客户端证书 `CERT_REQUIRED`、主机名 `localhost` 校验、TLS ≥ 1.2），输出仅含公钥指纹的 `fixture-manifest.json`；私钥默认写入被忽略的 `spikes/sp0-a-sc/.tls-fixtures/`，不提交。
4. **隔离防线**：新增 `SpikeIsolationTests` 两条架构测试（扫描解决方案与 `src/**/*.csproj` 引用；校验中央 `fo-dicom` 版本与锁文件解析版本一致）；`verify-sbom.py` 过滤 `spikes` 隔离锁文件，避免 PoC 依赖混入主解决方案 SBOM。

## 5. 真实验证记录

| 用例 | 预期 | 实际结果 | 日志 |
|---|---|---|---|
| 隔离正向 | 解决方案无 spike、`src` 0 引用、中央/锁版本一致、`--locked-mode` 恢复成功 | `SP0A_ISOLATION=PASS`、`SP0A_DEPENDENCY=PASS`、`SP0A_LOCKED_RESTORE=PASS`，退出码 `0` | `t07-s01-isolation-check.log` |
| 隔离负向 | 临时在 `src/hosts/CloudVNA.ApiHost/CloudVNA.ApiHost.csproj` 注入 spike `ProjectReference` 时阻断 | `SP0A_ISOLATION=FAIL`，报告 2 条违规，退出码 `1`；随后已恢复源文件且 `git diff` 为空 | `t07-s01-isolation-negative.log` |
| Spike 构建运行 | `fo-dicom 5.2.6` 可锁定恢复并运行 | `0 Warning(s)/0 Error(s)`；`fo-dicom-assembly-version=5.2.6.0`；退出码 `0` | `t07-s01-spike-build.log` |
| TLS 夹具生成/复用校验 | 证书链/用途/密钥匹配/mTLS 全部通过 | `TLS_CERT_CHAIN=PASS`、`TLS_MTLS_HANDSHAKE=PASS version=TLSv1.3 cipher=TLS_AES_256_GCM_SHA384 hostname=localhost`；`--force` 与 `--verify-only` 均退出码 `0`；私钥未入库 | `t07-s01-tls-fixtures.log` |
| TLS 夹具负向 | 客户端证书替换为服务端证书后拒绝 | `unsupported certificate purpose` / `verification failed`，退出码 `2` | `t07-s01-tls-fixtures-negative.log` |
| 架构测试全量 | 原 48 条 + 新增 2 条隔离测试通过 | `Failed: 0, Passed: 50, Total: 50` | `t07-s01-architecture-tests.log` |
| SBOM 过滤回归 | 隔离锁文件不影响主 SBOM 47 组件校验 | `lockPackages=47`、`cyclonedxPackages=47`、`spdxPackages=47`、`findings=[]`、`result=PASS`，退出码 `0` | `t07-s01-sbom-filter-check.log` |

## 6. 复现命令

```bash
cd /home/dhz/proj/ImagingCloudVNC

# 1) 隔离边界 + 依赖锁 + locked-mode 恢复（含负向夹具说明见日志）
./spikes/sp0-a-sc/scripts/verify-isolation.sh

# 2) 锁定恢复、构建并运行 spike 版本探针
dotnet restore spikes/sp0-a-sc/Sp0A.Spike.csproj --locked-mode --nologo --verbosity minimal
dotnet build spikes/sp0-a-sc/Sp0A.Spike.csproj --no-restore --nologo
dotnet run --project spikes/sp0-a-sc/Sp0A.Spike.csproj --no-build

# 3) 生成/校验 DICOM TLS 夹具（私钥仅落 .tls-fixtures/，已被 gitignore）
./spikes/sp0-a-sc/scripts/generate-tls-fixtures.sh --force
./spikes/sp0-a-sc/scripts/generate-tls-fixtures.sh --verify-only

# 4) 架构测试（含 SpikeIsolationTests）
dotnet test tests/architecture/CloudVNA.ArchitectureTests/CloudVNA.ArchitectureTests.csproj --no-restore --nologo --verbosity minimal

# 5) 隔离 spike 锁文件不被主 SBOM 校验误计
python3 scripts/ci/verify-sbom.py \
  --cyclonedx docs/verification/artifacts/m0/test-results/t06-s03-cyclonedx.json \
  --spdx docs/verification/artifacts/m0/test-results/t06-s03-spdx.json \
  --lock-root .
```

## 7. 范围边界与遗留

- 本子任务不实现 DIMSE C-STORE/Storage Commitment、Role Selection、N-ACTION/N-EVENT-REPORT 或反向关联行为（由 S02–S03 推进），不产出 SP0-A 综合报告（由 S04 汇总）；`SP0` 准入门禁仍待后续评审，`X0` 保持 `未启动`。
- TLS 夹具为 test-only 自签材料；重新运行 `--force` 会生成新的随机密钥/证书（结构、序列、SAN/EKU 约束固定，指纹随密钥材料变化），这是有意的安全边界；S02/S03 每次使用前调用脚本即可获得可复现夹具。
- `E0 = Pass` 结论与既有历史证据不变；无新增缺陷、无 CR；个人开发者 `Hansen` 自评：**`PASS`（C1/C2/C3/C4 全部满足）**。

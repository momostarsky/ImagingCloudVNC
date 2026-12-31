# CVNA-M0-T09-S03 SP0-D：Q/R over DICOM TLS 与桌面客户端 User Identity 兼容性 Spike 证据

## 1. 任务与执行元数据

| 项目 | 值 |
|---|---|
| 子任务 | `CVNA-M0-T09-S03`（SP0-D 子任务） |
| 验收依据 | [04_工作台账与任务分解.md](../../../dev/04_工作台账与任务分解.md)、[08_里程碑子任务分解与依赖关系.md](../../../dev/08_里程碑子任务分解与依赖关系.md) |
| 执行日期 | 2026-12-31 |
| 执行环境 | Linux（`Linux 6.8.0-163-generic x86_64`），无 Windows 桌面运行时/无 wine |
| 技术栈 | .NET SDK `net10.0`；`fo-dicom 5.2.6`（根 `Directory.Packages.props` 锁定）；DCMTK 3.6.6；OpenSSL + Python 3 |
| Spike 位置 | `spikes/sp0-d-qr/`（生产 `src/` 变更 **0 行**） |
| 执行方式 | `bash spikes/sp0-d-qr/scripts/run-sp0d-poc.sh`（日志见 [t09-s03-run.log](test-results/t09-s03-run.log)） |
| 校验结果 | `verify_s03.py` **75/75 PASS**；`verify-isolation.sh` **11/11 PASS**；架构测试 **52/52 PASS** |
| 自评状态 | 本子任务实测通过；**不预填 SP0-D 总结论、SP0 总门禁或 X0 结论**，留待 `CVNA-M0-T09-S04` |

### 验收项对照

| 序号 | S03 验收要求 | 实测结论 | 证据 |
|---|---|---|---|
| 1 | fo-dicom 作 Q/R SCP 在 DICOM TLS 上支持 `C-ECHO`、`C-FIND`、`C-GET` | `C-ECHO`、`C-FIND`（Study Root）、`C-GET`（2 个 CT 实例，反向 C-STORE 2/2 `Success`）均经真实 TLS 1.3 双向认证通过 | [t09-s03-client.jsonl](test-results/t09-s03-client.jsonl)、[t09-s03-qr-server.jsonl](test-results/t09-s03-qr-server.jsonl) |
| 2 | 客户端证书 + Calling AE 绑定校验钩子 | 已实现 TLS 层双向证书校验并抓取 SHA-256 指纹，在 A-ASSOCIATE-RQ 阶段按 `certSHA-256 -> callingAe` 绑定表校验；未登记证书、错误 Calling AE、rogue CA、无客户端证书、明文探测均被拒绝 | [t09-s03-qr-server.jsonl](test-results/t09-s03-qr-server.jsonl)、[t09-s03-client.jsonl](test-results/t09-s03-client.jsonl) |
| 3 | 以 fo-dicom 实际 API 实测记录 User Identity 支持模式，不得凭空假定 | 实测枚举仅 `Username / UsernameAndPasscode / Kerberos / Saml / Jwt`（**无 `Anonymous`**）；正/负向场景覆盖 5 类及缺失模式；正确凭据/JWT 接受且 `ServerResponse` 置空，错误凭据/篡改签名/不允许类型/强制要求时缺失均拒绝 | [t09-s03-runtime-probe.log](test-results/t09-s03-runtime-probe.log)、[t09-s03-client.jsonl](test-results/t09-s03-client.jsonl)、[t09-s03-support-matrix.json](test-results/t09-s03-support-matrix.json) |
| 4 | 输出 RadiAnt 与 MicroDicom 对 DICOM TLS 证书校验、User Identity 的实际支持矩阵（版本号与实测行为），明确不可直连客户端与替代路径 | **本环境无 Windows/wine，RadiAnt 与 MicroDicom 均未安装，未实测**；矩阵如实标 `not-measured-environment-unavailable`/`unverified`，不虚构版本与行为；给出 M7/E7 回填要求、ADR-021 已知限制模板、受限专网 CR-Gate 例外与安全负责人书面批准条件模板 | [t09-s03-desktop-client-env.log](test-results/t09-s03-desktop-client-env.log)、[t09-s03-support-matrix.json](test-results/t09-s03-support-matrix.json) |
| 5 | 验证 SC `:11113` 与 Q/R `:11112` 独立监听并行不冲突 | 同时启动 Q/R TLS SCP（`127.0.0.1:11112`）与 SP0-A SC SCP（`127.0.0.1:11113`）；`ss` 同快照显示双监听，SC 正向客户端与 Q/R TLS `C-ECHO` 分别 `PASS`，两进程均存活 | [t09-s03-port-parallel.log](test-results/t09-s03-port-parallel.log) |
| 6 | M7 主体身份支持模式矩阵以“TLS 设备证书指纹 + Calling AE”为 Must 底座，User Identity 按“实测支持 / 不支持需替代”逐项标注；兼容 ADR-021 默认设备证书方案，提供模板，绝不建议匿名无证书端口作为默认 | 已生成 7 行 M7 矩阵与 2 行桌面客户端矩阵；设备证书+Calling AE 为 Must 底座；UsernameAndPasscode/JWT 实测支持（注明生产加固项）；Username 单独不支持、Kerberos/SAML 不支持需替代；匿名无证书明文标禁止默认；模板中明确“绝不开放匿名无证书端口作为默认” | [t09-s03-support-matrix.json](test-results/t09-s03-support-matrix.json) §`m7SubjectIdentityMatrix`、§`adr021KnownLimitationRecordTemplate`、§`restrictedPrivateNetworkExceptionCrGateTemplate` |

---

## 2. 环境、版本与 API 依据

### 2.1 版本探针实测

`dotnet CloudVNA.Spike.Sp0D.dll`（无参数）输出（见 [t09-s03-runtime-probe.log](test-results/t09-s03-runtime-probe.log)）：

- `target-framework=net10.0`
- `fo-dicom-informational-version=5.2.6`、`fo-dicom-assembly-version=5.2.6.0`
- `fo-dicom-user-identity-types=Username,UsernameAndPasscode,Kerberos,Saml,Jwt`
- `fo-dicom-anonymous-enum-present=false`

结论：fo-dicom 5.2.6 的 `DicomUserIdentityType` 枚举**不存在 `Anonymous` 成员**；缺省不携带 User Identity 时，应按“设备证书主体模式”处理，不能等同“匿名开放”。

### 2.2 本 Spike 实际调用的 fo-dicom API（非文档假设）

| 能力 | 实测 API/类型 |
|---|---|
| 自定义 DICOM TLS 服务端接收器 | `ITlsAcceptor.AcceptTls(Stream encryptedStream, string remoteAddress, int localPort)` 返回 `INetworkStream`；配合 `SslStream` + `SslServerAuthenticationOptions`（证书、`ClientCertificateRequired` 等价双向 TLS、`RemoteCertificateValidationCallback`） |
| TLS 服务端启动 | `DicomServerFactory.Create<Sp0dScp>(host, port, ITlsAcceptor, Encoding, ILogger, object?, Action<DicomServerOptions>)`，支持 `port=0` 并返回 `server.Port` |
| 客户端 TLS 发起器 | `DicomClientFactory.Create(host, port, ITlsInitiator, callingAe, calledAe)`；`DefaultTlsInitiator` 的 `Certificates`、`CertificateValidationCallback`、`IgnoreSslPolicyErrors`、`Protocols`、`SslHandshakeTimeout`、`CheckCertificateRevocation` |
| User Identity 客户端携带 | `client.NegotiateUserIdentity(DicomUserIdentityNegotiation)`；`client.RequireSuccessfulUserIdentityNegotiation`（bool setter） |
| User Identity 服务端读取 | `association.UserIdentityNegotiation`：`UserIdentityType`、`PositiveResponseRequested`、`PrimaryField`、`SecondaryField`；接受且要求正响应时设置 `association.UserIdentityNegotiation.ServerResponse = string.Empty` |
| Q/R Provider 接口 | `IDicomCEchoProvider.OnCEchoRequestAsync -> Task<DicomCEchoResponse>`；`IDicomCFindProvider.OnCFindRequestAsync -> IAsyncEnumerable<DicomCFindResponse>`；`IDicomCGetProvider.OnCGetRequestAsync -> IAsyncEnumerable<DicomCGetResponse>` |
| 关联/角色/呈现上下文 | `DicomService.OnReceiveAssociationRequestAsync`；`DicomPresentationContext.SetResult(DicomPresentationContextResult.RejectAbstractSyntaxNotSupported)`；`AcceptTransferSyntaxes(...)`；`UserRole`/`ProviderRole`（C-GET 反向 C-STORE 要求 SCU 侧作为 SCP 角色） |
| C-GET 子操作 | `DicomService.SendRequestAsync(new DicomCStoreRequest(instance.File, DicomPriority.Medium))` 与 `OnResponseReceived` 记录 C-STORE 子操作响应；客户端 `DicomClientCStoreRequestHandler` 返回 `Task<DicomCStoreResponse>` |
| 状态 | `DicomStatus.Success`、`DicomStatus.Pending`、`DicomStatus.ProcessingFailure`；响应字段为 `Remaining`、`Completed`、`Warnings`、`Failures` |

### 2.3 测试夹具（仅参数入库，私钥/证书本地生成且被忽略）

`spikes/sp0-d-qr/fixtures/tls-fixture.json` 定义 RSA-3072、CA、服务端证书（SAN `DNS:localhost`、`DNS:sp0d-qr.local`、`IP:127.0.0.1`、EKU serverAuth）、已登记客户端证书（EKU clientAuth）、未登记客户端证书、rogue CA 与 rogue 客户端证书。`scripts/generate-tls-fixtures.sh` 在 `.tls-fixtures/` 生成 PEM 私钥/证书、绑定表与策略，均被 `.gitignore` 忽略；证据目录仅复制不含秘密的 `t09-s03-fixture-manifest.json`。本次正式运行证书指纹（SHA-256，大写十六进制）：

| 对象 | SHA-256 指纹 |
|---|---|
| CA | `5C0A5E9A7AE0072CA9BFEFB43EA5976E1A29F13BFB2EA6E3EA83E2A925AC1E57` |
| Server | `D3FDA58FDFAEAEDDCB93571413344F76E867ACE403354E278E85FF8330DBEF36` |
| Registered client | `32251414562FF542582FC1180BE4D7803D2995852D1EFC03B22D331F5901DFD4` |
| Unregistered client | `0EC4DADF183E35613A08B8A747D5B7BDB1148CF7DD5DE787D12681A4F3420DF3` |
| Rogue client | `E64C25BEE2119B051A9B27A3AAD5022F744B86DE3050AD0486DB12A7EE55C4ED` |

> **S04 汇总复核勘误（`CVNA-M0-T09-S04`）：** 上表指纹以正式运行产物 [t09-s03-fixture-manifest.json](test-results/t09-s03-fixture-manifest.json) 与 [t09-s03-support-matrix.json](test-results/t09-s03-support-matrix.json) 的 `tlsObserved` 为准；本文件入库时该表曾误抄预演阶段指纹，已在 S04 汇总复核时按正式运行日志更正，原始日志未改动。

---

## 3. DICOM TLS 与设备证书 + Calling AE 绑定实测

### 3.1 服务端 TLS 行为

服务端在 `SslStream` 握手阶段使用自定义测试 CA 校验证书链，并将客户端证书 DER 的 SHA-256 指纹与握手连接记录关联；随后在 `OnReceiveAssociationRequestAsync` 中执行：

1. 校验 Called AE = `CVNA_QR_SCP`；
2. 以客户端证书指纹查 `bindings.json`，未找到则拒绝 `client-cert-not-bound`；
3. 校验 Calling AE 与绑定项精确匹配，不匹配拒绝 `calling-ae-binding-mismatch`；
4. 按 `user-identity-policy.json` 判定 User Identity（允许 `UsernameAndPasscode`、`Jwt`；`allowDeviceCertOnly=true` 时不携带 User Identity 可作为设备证书模式；`--require-user-identity` 时缺失直接拒绝 `user-identity-required`）；
5. 通过后接受呈现上下文，写 `association_accepted` 审计事件（`principalId`、`tenantId`、`identityMode`、`identityType`、`identityReason`、`identityPrincipal`、`serverResponseSet`）。

### 3.2 负向/正向场景实测结果

| 场景 | 客户端证书 | Calling AE | User Identity | 服务端结果 | 客户端观察 |
|---|---|---|---|---|---|
| `echo-baseline` | registered | `SP0D_SCU_01` | 缺失（设备证书模式） | 接受，`principalId=sp0d-doctor-01`、`tenantId=tenant-sp0d`；`C-ECHO Success` | `echo-success` |
| `echo-wrong-ae` | registered | `SP0D_SCU_WRONG` | 缺失 | 拒绝 `calling-ae-binding-mismatch`（`bindingFound=true`、`bindingAeMatch=false`） | `association-rejected` |
| `echo-unregistered-cert` | unregistered | `SP0D_SCU_01` | 缺失 | TLS 握手成功但绑定未命中，拒绝 `client-cert-not-bound`（不回退到 AE/IP 白名单） | `association-rejected` |
| `echo-untrusted-cert` | rogue CA 签发 | `SP0D_SCU_01` | 缺失 | TLS 握手拒绝 `rejected-untrusted-client-certificate`（记录 rogue 指纹、`clientCertTrusted=false`） | `client-error:DicomNetworkException` |
| `echo-no-client-cert` | 无客户端证书 | `SP0D_SCU_01` | 缺失 | TLS 握手拒绝 `rejected-missing-client-certificate` | `client-error:DicomNetworkException` |
| `plain-probe` | 明文 TCP 发送 DICOM 字节 | — | — | TLS 握手失败 `handshake-failed` | `plaintext-rejected:DicomNetworkException` |

TLS 观测汇总（[t09-s03-qr-server.jsonl](test-results/t09-s03-qr-server.jsonl)）：`tls_handshake` 共 18 条＝15 条 `handshake-success`（全部 `clientCertTrusted=true`，协议 `Tls13`，密码套件 `TLS_AES_256_GCM_SHA384`）＋1 条 `rejected-untrusted-client-certificate`＋1 条 `rejected-missing-client-certificate`＋1 条 `handshake-failed`。`association_rq_observed` 共 15 条，全部 `clientCertTrusted=true`；**没有任何不可信 TLS 连接进入 DICOM 关联层**。

---

## 4. Q/R 操作实测（真实 DICOM TLS）

测试夹具为合成 Study：

- Study 1：`1.2.826.0.1.3680043.10.999.3.1.1`，PatientID `SP0D-P001`，Modality `CT`，2 个实例 `...3.1.1.1.1`、`...3.1.1.1.2`；
- Study 2：`1.2.826.0.1.3680043.10.999.3.2.1`，PatientID `SP0D-P002`，Modality `MR`，2 个实例。

| 操作 | 实测行为 | 结果 |
|---|---|---|
| `C-ECHO` | 接受关联后回 `Success`；服务端记录 `c_echo_request`（共 5 次：基线 2 次 + User Identity 正向 2 次 + DCMTK 1 次） | PASS |
| `C-FIND`（Study Root） | 客户端以 `PatientID=SP0D-P001` 查询，Study Root FIND 呈现上下文 `1.2.840.10008.5.1.4.1.2.2.1` 被接受；服务端返回 Pending 数据集（StudyInstanceUID=`...3.1.1`、PatientID=`SP0D-P001`、Modality=`CT` 等）并以 `Success` 结束；客户端 `matches=1`、`statuses=[Pending, Success]` | PASS |
| `C-GET`（Study Root） | 客户端添加存储呈现上下文 `CTImageStorage`（`1.2.840.10008.5.1.4.1.1.2`，SCU 作 SCP）；服务端接受 GET 上下文与反向存储角色（`userRole=false`、`providerRole=true`），匹配 2 个实例、排队 2 个，发送 2 个 C-STORE 子操作并收到 2 个 `Success`；客户端 `storedCount=2`、实例 UID 与夹具一致、最终 `statuses=[Pending, Pending, Pending, Success]` | PASS |

注：C-GET 服务端 `c_get_completed` 日志在异步 C-STORE 子操作响应到达前写入，故子操作响应在日志中晚于完成事件；`verify_s03.py` 分别断言最终响应 `Success` 与 2 条 `c_store_subop_response` 均为 `Success`，不以日志顺序代替结果。

---

## 5. User Identity Negotiation 实测矩阵（fo-dicom 5.2.6 API + 线协议）

策略文件 `user-identity-policy.json`：`allowedIdentityTypes=["UsernameAndPasscode","Jwt"]`、`allowDeviceCertOnly=true`；口令测试值运行时随机生成，JWT 为 HS256、`iss=https://idp.sp0d.test`、`aud=CVNA_QR_SCP`、`sub=sp0d-jwt-doctor`。凭据/JWT/密钥均不写入日志（`verify_s03.py` 对 server/client/evidence/matrix 做泄露扫描）。

| 模式 | fo-dicom 枚举/API | 服务端实际接收 | 本 Spike 校验实现 | 实测决策 | M7 标注 |
|---|---|---|---|---|---|
| 缺失（设备证书模式） | 无 `UserIdentityNegotiation`（枚举无 Anonymous） | 是，按设备证书+Calling AE 处理 | 指纹绑定 + Calling AE | 默认 `allowDeviceCertOnly=true` 时接受；`--require-user-identity` 时拒绝 `user-identity-required` | **实测支持**（作为设备证书模式缺省，非 User Identity 认证） |
| `Username` | `DicomUserIdentityType.Username` | 是（`primaryPresent=true`、`secondaryPresent=false`） | 无单独校验；策略不允许该类型 | 收到后拒绝 `user-identity-type-not-allowed` | **不支持需替代**（仅用户名不足以作为身份；改用 UsernameAndPasscode/JWT 或设备证书） |
| `UsernameAndPasscode` | `DicomUserIdentityType.UsernameAndPasscode` | 是 | 常量时间比较；接受时 `ServerResponse=string.Empty` 满足客户端 `RequireSuccessfulUserIdentityNegotiation` | 正确凭据接受（`identityMode=user-identity`、`identityPrincipal=sp0d-doctor`、C-ECHO Success）；错误凭据拒绝 `username-passcode-invalid` | **实测支持**（生产需凭据保管/轮换/审计，Spike 示例口令非生产方案） |
| `Kerberos` | `DicomUserIdentityType.Kerberos` | 是（线协议字段可达） | 无 Kerberos 校验实现；策略不允许 | 收到后拒绝 `user-identity-type-not-allowed` | **不支持需替代**（需外部 KDC/网关方案；不得宣称支持） |
| `SAML` | `DicomUserIdentityType.Saml` | 是（线协议字段可达） | 无 SAML 断言校验实现；策略不允许 | 收到后拒绝 `user-identity-type-not-allowed` | **不支持需替代**（需 IdP/断言校验方案；不得宣称支持） |
| `JWT` | `DicomUserIdentityType.Jwt` | 是 | HS256 签名校验 + `iss/aud/sub/exp/nbf` 校验 | 正确 token 接受（`identityMode=user-identity`、`identityPrincipal=sp0d-jwt-doctor`、`serverResponseSet=true`）；篡改签名拒绝 `jwt-signature-invalid` | **实测支持**（Spike 仅 HS256 对称密钥；生产需非对称/JWKS/密钥轮换与 IdP 集成） |

补充：`ui-required-absent` 场景对 `--require-user-identity` 第二服务实例（`127.0.0.1:11114`）发起仅设备证书的 `C-ECHO`，服务端拒绝 `user-identity-required`，客户端 `association-rejected` 通过。

---

## 6. M7 主体身份支持模式矩阵（证据输入，非最终裁决）

> 本节仅提供 S03 实测证据与建议标注；**M7 最终主体身份方案、ADR-021 验收裁决与 SP0-D 总结论由 `CVNA-M0-T09-S04` 汇总，不在本文件预填**。

| ID | 模式 | 要求等级 | S03 实测 | 与 ADR-021 兼容性 | 状态 |
|---|---|---|---|---|---|
| `M7-ID-01` | TLS 设备证书 SHA-256 指纹 + Calling AE 绑定 | **Must（默认底座）** | PASS（基线/查询/取回/负向） | ADR-021 方案 A 默认设备证书主体；`principal_type=Device`，不将设备主体伪造成医生 `UserId` | `spike-verified` |
| `M7-ID-02` | 设备证书 + User Identity `UsernameAndPasscode` | 可选增强（按客户端实测/策略开关） | 实测支持（正确接受/错误拒绝） | 兼容默认底座上的 User Identity 补充；策略逐项声明 | `spike-verified-production-hardening-needed` |
| `M7-ID-03` | 设备证书 + User Identity `JWT` | 可选增强（按客户端/IdP 实测） | 实测支持（HS256 校验，无效签名拒绝） | 兼容默认底座；生产需非对称/JWKS/轮换 | `spike-verified-production-hardening-needed` |
| `M7-ID-04` | 设备证书 + `Username` 仅用户名 | 不得单独认证 | fo-dicom 可接收，策略拒绝 | 不符合身份要求 | `not-supported-as-sufficient` |
| `M7-ID-05` | 设备证书 + `Kerberos` | 不支持需替代 | 可接收，Spike 无校验实现且策略拒绝 | 替代方案需 M7 评估写入 DCS | `not-supported-needs-alternative` |
| `M7-ID-06` | 设备证书 + `SAML` | 不支持需替代 | 可接收，Spike 无校验实现且策略拒绝 | 替代方案需 M7 评估写入 DCS | `not-supported-needs-alternative` |
| `M7-ID-07` | Anonymous / 仅 IP / 仅 Calling AE / 无证书明文 | **禁止默认** | 枚举无 Anonymous；无证书握手拒绝；明文握手失败 | 违反 ADR-004/ADR-021 红线；受限专网例外仅按模板走 CR-Gate + 安全负责人书面批准 | `prohibited-default` |

---

## 7. 桌面客户端（RadiAnt / MicroDicom）实测状态与替代路径

### 7.1 本环境未实测的事实记录

[t09-s03-desktop-client-env.log](test-results/t09-s03-desktop-client-env.log)：

- `os=Linux`、`arch=x86_64`、`desktop_gui_env=linux-headless-no-windows-runtime`；
- `RadiAnt`、`radiAnt`、`MicroDicom`、`microdicom`、`wine` 均为 `absent`。

因此 [t09-s03-support-matrix.json](test-results/t09-s03-support-matrix.json) 的 `desktopClientSupportMatrix` 对 RadiAnt 与 MicroDicom 均如实记录：

- `versionMeasured=null`；
- `measurementStatus=not-measured-environment-unavailable`；
- `tlsVersionCipher / clientCertificateValidation / userIdentityNegotiation / directConnectToDefaultModel = unverified`；
- 不虚构版本号、不宣称支持或不支持；要求在 `M7/E7` 使用合法授权的目标版本 Windows 测试环境实测并回填确切版本号与行为。

### 7.2 不可直连判定与替代路径（模板化，待实测回填）

- 若 M7 实测确认某桌面客户端支持独立客户端证书与所需 User Identity：纳入 ADR-021 默认设备证书模型（`证书指纹 + Calling AE`），按策略启用 User Identity（如客户端支持）。
- 若 M7 实测确认某桌面客户端不支持默认设备证书直连：按下方模板如实记录《已知限制》，**不得直接接入云端 Q/R 默认 DICOM TLS 端口**；仅评估经批准的安全网关或受限专网路径（走 CR-Gate 例外与安全负责人书面批准）。
- **绝不将开放匿名无证书 Q/R 端口作为默认配置**；网络 ACL/来源 IP 或仅 Calling AE 只能作为纵深防御，不能作为唯一身份凭据。

#### 7.2.1 ADR-021 已知限制记录模板（JSON 同见支持矩阵 `adr021KnownLimitationRecordTemplate`）

| 字段 | 待填内容（模板，非已填结论） |
|---|---|
| `clientProduct` | `<RadiAnt | MicroDicom>` |
| `clientVersionMeasured` | `<M7 实测确切版本号>` |
| `testDateAndEnvironment` | `<真实日期与 Windows/证书环境>` |
| `observedTlsBehavior` | `<实测 TLS 版本/密码套件/证书链与客户端证书校验结果>` |
| `observedUserIdentityBehavior` | `<实测支持的 User Identity 模式或“不支持”>` |
| `directDefaultConnectionAllowed` | `false` |
| `limitationStatement` | `<客户端在实测版本下无法满足默认设备证书直连模型；不得直接接入云端 Q/R 默认 DICOM TLS 端口>` |
| `dicomDeclaration` | `Q/R DCS 与《已知限制》如实声明不支持项，不宣称已验证能力` |
| `alternativePath` | `受控安全网关或经 CR-Gate + 安全负责人书面批准的受限专网路径；不得降级为匿名无证书端口` |
| `ownerRoles` | `R17 DICOM/SCP 负责人（Q/R）`、`R07 PKI/机器身份负责人`、`R08 安全工程师/安全负责人` |
| `decisionStatus` | `pending-M7-measurement-and-CRGate` |

#### 7.2.2 受限专网例外 CR-Gate 审批模板（JSON 同见支持矩阵 `restrictedPrivateNetworkExceptionCrGateTemplate`）

- 适用前提：仅针对已实测不支持默认设备证书直连的已登记桌面客户端；仅限极端受限场景，经 CR-Gate 单独审批；默认仍保持 ADR-021 设备证书指纹 + Calling AE 校验。
- 必备字段：
  1. CR 编号与变更类型（CR-Gate；涉及接口/基线同步时按需关联 CR-Scope/CR-Interface/CR-Baseline）；
  2. 受限客户端产品、确切版本号与实测失败证据链接；
  3. 受限网段/网关拓扑、目标端口（Q/R `:11112`）、允许的 Calling AE、租户与数据范围；
  4. 补偿控制清单：受控安全网关终结/代理、独立凭据、最小权限、限流、审计字段、吊销与断开机制；
  5. 生效期限、复核周期、撤销/回滚步骤；
  6. 剩余风险评估与验收证据（含负向测试与审计抽样）。
- 批准要求：CCB 核心 3 角色全签 + 安全工程师/安全负责人书面批准 + ADR-021 验收主责角色（`R17/R07/R01`）签署 + 涉及生产准出时运维/SRE 负责人签署。
- 安全负责人书面批准条件：
  - 书面明确批准范围（客户端版本、网段/网关、监听端口、有效期、对象/租户范围）；
  - 确认未开放匿名无证书端口，例外仅通过受控网关或隔离专网实施；
  - 确认审计可追溯（设备/主体标识、证书指纹（如有）、Calling AE、租户、拒绝/放行原因），不伪造医生 `UserId`；
  - 确认最小权限、限流、吊销/断开机制与到期复核；
  - 记录剩余风险接受与撤销条件，签署人签名与真实日期可核验；
  - 禁止口头批准、代签或把例外写成默认配置；
  - **禁止批准“开放匿名无证书 Q/R 端口”作为默认方案**。

---

## 8. SC `:11113` 与 Q/R `:11112` 并行监听

[t09-s03-port-parallel.log](test-results/t09-s03-port-parallel.log) 实证：

- 同时启动 SP0-A SC SCP（`--port 11113`）与 SP0-D Q/R TLS SCP（`--host 127.0.0.1 --port 11112`）；
- 两份服务启动标记均出现（`SERVER_LISTEN`、`SP0D_SERVER_READY`）；
- `ss -ltn` 在客户端压测前后均显示 `127.0.0.1:11112` 与 `127.0.0.1:11113` 同时监听；
- SP0-A 正向客户端 `--case positive` 输出 `result=PASS`、退出码 0；
- Q/R TLS 客户端 `echo-baseline` 输出 `SP0D_CLIENT_CASE scenario=echo-baseline expected=accept observed=echo-success result=PASS`、退出码 0；
- `PARALLEL_QR_PROCESS_ALIVE=true`、`PARALLEL_SC_PROCESS_ALIVE=true`。两服务独立进程、独立端口、独立协议栈，互不冲突。

---

## 9. DCMTK 3.6.6 TLS 交叉验证

完整日志见 [t09-s03-dcmtk-crosscheck.log](test-results/t09-s03-dcmtk-crosscheck.log)：

| 工具 | 命令参数（摘要） | 结果 | 说明 |
|---|---|---|---|
| `echoscu` 3.6.6 | `+tls registered-client.key registered-client.crt +cf ca.crt -aet SP0D_SCU_01 -aec CVNA_QR_SCP 127.0.0.1 11112` | `DCMTK_ECHOSCU_TLS_EXIT=0` | 独立 DCMTK 客户端完成双向 TLS、CA 校验、指纹绑定与 Calling AE 校验并 `C-ECHO` 成功 |
| `findscu` 3.6.6 | 同上 `+tls +cf`，`-S -k PatientID=SP0D-P001 -k StudyInstanceUID` | `DCMTK_FINDSCU_TLS_EXIT=0` | 输出返回 `SP0D-P001` 与 Study 1 UID |
| `getscu` 3.6.6 | `getscu --help \| grep -i tls` 为 0 匹配；直接传 `+tls` 返回 `error: Unknown option +tls`（非 0 退出） | 本机构建**不支持 TLS 选项** | 属 DCMTK 构建限制，已如实记录；**C-GET over DICOM TLS 由 fo-dicom 客户端验证通过**（2/2 C-STORE Success） |

DCMTK `echoscu`/`findscu` 的 TLS 握手均被服务端记录为 `handshake-success` 且客户端证书指纹等于 registered client 指纹，与 fo-dicom 客户端互通。

---

## 10. 证据产物与 SHA-256 清单

以下文件位于 `docs/verification/artifacts/m0/test-results/`，SHA-256 由 `sha256sum t09-s03-*` 实测生成（不含本证据文档自身）：

| 文件 | SHA-256 |
|---|---|
| `t09-s03-architecture-tests.log` | `93f95554129fe3a3688a783aedc1438d4bf44cb2f0d36ac1bf283449fd0c33e8` |
| `t09-s03-client.jsonl` | `f5f52fb86a9aa35f87c720750010e243c2100828e98723dbd43a4e29cdf00083` |
| `t09-s03-dcmtk-crosscheck.log` | `2db952207f598eddfa9487ac539b22c332b3a9767f4ca8416ad47bda12e4fb70` |
| `t09-s03-desktop-client-env.log` | `66d56e21e8e81c2d3faaab0b469edb3c5116ec8f2b11574d31070a2ce0e41239` |
| `t09-s03-fixture-manifest.json` | `1d10f767dead0fa527f59d279cfecd2a9d226e2f51da2ef88078bebee68faea2` |
| `t09-s03-isolation-check.log` | `cb9c2b500b2944a87c8fcc94a784c768a05a567d90a223c0903980162a211cc1` |
| `t09-s03-port-parallel.log` | `79a76df9d30515ec5ff25900d6a62261a839ca558054c57120f5584de35d8e8e` |
| `t09-s03-qr-server.jsonl` | `1a7942d027ef909349ad1e8524b650526cd3e31b0b8d463932a51412087c3f42` |
| `t09-s03-qr-server.stdout.log` | `233411457561437c29e5890a227e6a60d4ca8339365f739f0b2690c0bcba9295` |
| `t09-s03-run.log` | `794d317d99ec97079756cc7eacc5a3dbda340b02b843613718b937d9cc9975d0` |
| `t09-s03-runtime-probe.log` | `6d55ef820e40732ef30d0f3f8889f2a62fe64efb1ce488c8716e24be07b6579a` |
| `t09-s03-sc-server.stdout.log` | `ea5724c59ec059a37c73fc3763947bb3ac709e2f63a86122c10cb7884659c3cb` |
| `t09-s03-support-matrix.json` | `ae03aae8f6ac7b5261e4a370ea2bf8dacfc0b3d7fe4480e757577ba49b5e501f` |
| `t09-s03-ui-required-server.jsonl` | `d72495860b869766285e71ae86bab9a4be6b5b36725023123bc184fc859a7929` |
| `t09-s03-ui-required-server.stdout.log` | `04952f1b08ad5b5271c5d987b7e9e3fc98fc514d6d54043fbf5d4768cbdc160f` |

校验方式：`cd docs/verification/artifacts/m0/test-results && sha256sum -c` 对照上表逐项核对。

### 首跑与失败 attempt 留痕

- 正式首跑 `bash spikes/sp0-d-qr/scripts/run-sp0d-poc.sh > t09-s03-run.log 2>&1` **一次通过**（`SP0D_S03_RUN=PASS`、`SP0D_S03_CHECKS=75/75`），未产生正式首跑失败 attempt 日志；未删除或覆盖任何失败日志。
- 开发期在 `/tmp/sp0d-rehearsal*` 的预演用于校验脚本，不作为正式证据；正式产物仅取自上表列表中的本次运行日志。

### 隔离与生产红线

[t09-s03-isolation-check.log](test-results/t09-s03-isolation-check.log) 11/11 PASS：

- `src/` 相对 `main` 与工作树 **0 行变更**；`src` 与 `CloudVNA.sln` 无 `sp0-d|sp0d|Sp0D` 引用；SP0-D 4 个核心源文件仅位于 `spikes/sp0-d-qr/`；spike 未加入生产解决方案，未引用生产项目，根版本锁定文件相对 `main` 未变更；
- `.tls-fixtures/` 被忽略且未跟踪，待提交候选不含 `bin/obj/.tls-fixtures`、证书私钥或运行期日志；入库夹具定义仅 `fixtures/tls-fixture.json`，无私钥/证书/口令/密钥字面量；spike 无 >200 KB 文件；源文件与证据均未发现密钥/令牌字面量；
- `dotnet test tests/architecture/CloudVNA.ArchitectureTests/CloudVNA.ArchitectureTests.csproj --nologo -v:minimal` **52/52 PASS**（[t09-s03-architecture-tests.log](test-results/t09-s03-architecture-tests.log)）。

---

## 11. 限制、未决事项与后续

1. **桌面客户端未实测**：RadiAnt 与 MicroDicom 的确切版本、TLS 证书校验、User Identity 支持与直连可行性均为 `unverified`，需 `M7/E7` 在合法授权的 Windows 环境实测回填；在此之前任何“支持/不支持”判断都不得写成已证实事实。
2. **仅局部验证 Q/R 关键路径**：合成 64×64 16-bit CT/MR 夹具、单 Study 查询/取回、单客户端证书绑定策略；未覆盖大规模并发、传输语法协商矩阵、存储承诺、PACS 级联/转发与生产 KMS/PKI 集成。
3. **User Identity 生产化缺口**：`UsernameAndPasscode` 在 Spike 中使用命令行生成随机测试口令与常量时间比较，生产需凭据保管/轮换/防重放与审计；`JWT` 仅 HS256 对称密钥，生产需非对称签名、JWKS、`exp/nbf` 时钟偏移策略、密钥轮换与 IdP 集成；`Kerberos/SAML` 无校验实现，M7 需评估替代或明确不支持声明。
4. **DCMTK `getscu` 构建无 TLS 选项**：已诚实记录本机 3.6.6 构建不支持 `+tls`，C-GET over TLS 仅由 fo-dicom 客户端端到端验证；未用其他版本 DCMTK 复测。
5. **结论边界**：本文件只记录 `CVNA-M0-T09-S03` 本次实测证据；SP0-C 与 SP0-D 双 Spike 汇总、SP0 总门禁与 `X0` 结论留待 `CVNA-M0-T09-S04` 按流程评审，且 `SP0-D` 总结论须在 S04 汇总后才可填写。
6. 测试证书、私钥、口令与 JWT 密钥仅在本地夹具目录生成，未入库；`.tls-fixtures/` 不在证据中复制私钥。

---

## 12. 自评签署

| 项目 | 内容 |
|---|---|
| 自评人 | 个人开发者 `Hansen` |
| 签署日期 | 2026-12-31 |
| 自评结论 | `CVNA-M0-T09-S03` 子任务实测通过（`75/75` 验证检查、`11/11` 隔离检查、`52/52` 架构测试）；SP0-D 汇总结论与 SP0 总门禁不在此预填 |
| 第二评审人 | 不适用（本 Spike 采用个人开发者自评签署，未虚构第二评审人或代签） |

# CloudVNA M0 14 模块×4 层工程骨架证据（CVNA-M0-T02-S02）

- **文档版本：** `V1.0.0`
- **架构基线：** `CVNA-ARCH-1.2.1`
- **归属子任务：** `CVNA-M0-T02-S02`（父任务 `CVNA-M0-T02`「5 Host 与 14 模块骨架和依赖规则」）
- **直接前置：** `CVNA-M0-T02-S01`（已 `Done`，见 [t02-s01-host-skeleton.md](t02-s01-host-skeleton.md)）
- **记录日期（UTC）：** `2026-12-29`
- **取证时仓库基态：** HEAD `e5a0c14` + 本子任务新增 `src/modules/` 与 `CloudVNA.sln` 变更（未提交）
- **执行与签署：** `Hansen`（个人开发者模式：个人开发者自评，无独立复核人）
- **结论：** `Pass`——14 个模块目录（13 个业务模块 + `BuildingBlocks` 共享内核）各含 4 个层项目，共 56 个 `.csproj` 全部按 PRD §4.3 命名并加入 `CloudVNA.sln`；层间 `ProjectReference` 骨架共 69 条，全部符合 [01 §3.4](../../../dev/01_研发总体计划与工程规范.md) 依赖铁律；`dotnet restore --locked-mode` 与 `dotnet build -c Release` 均成功（0 Warning / 0 Error），56 个模块程序集全部产出。

---

## 1. 产物清单与 SHA-256

| 产物 | 路径 | SHA-256 |
|---|---|---|
| 模块公共构建属性 | [src/modules/Directory.Build.props](../../../../src/modules/Directory.Build.props) | `c6adb061ad2f4de5b0ff76cc51d48669b453c141d575646d4dd311e36a779f8f` |
| Solution（含 5 Host + 56 模块项目） | [CloudVNA.sln](../../../../CloudVNA.sln) | `4b43cef0e7b52baf4fa12a41d0c4cfa84749d6d0379e7c7e6259c80b100c8eb2` |

**边界说明**：
- 共 **14 个模块目录** × **4 层项目** = **56 个 `.csproj`**：`Domain`、`Application`、`Infrastructure`、`Contracts`；文件名为 `CloudVNA.Modules.<Module>.<Layer>.csproj`，程序集名与根命名空间均为 `CloudVNA.Modules.<Module>.<Layer>`（实测见 §4）。
- 未新增 `Events` 第 15 个模块项目（集成事件契约归属各模块 `.Contracts` / `BuildingBlocks.Contracts`，见 [01 §3.3](../../../dev/01_研发总体计划与工程规范.md)）。
- 本子任务仅创建**空实现可编译骨架与引用骨架**：不含业务实体、用例、EF 模型、端点、NuGet 包引用与 Host→模块引用（Host 到模块的引用方向与架构测试由 `CVNA-M0-T02-S03` 落实）。
- 每个项目仅含 `<Project Sdk="Microsoft.NET.Sdk">` 与必要的 `<ProjectReference>`；`src/modules/Directory.Build.props` 只补充 `IsPackable=false` 并显式导入仓库根 `Directory.Build.props`（继承 `net10.0`/`LangVersion 14.0`/`Nullable`/`TreatWarningsAsErrors` 等统一约束）。
- 56 份 `packages.lock.json` 由还原自动生成并入库存档，内容仅含 `type: Project` 的项目引用条目，**无任何 NuGet 直接/传递包依赖**（非 Project 条目实测 0 条）。

### 1.1 56 个模块项目与锁文件 SHA-256

| 模块 | 层 | 项目文件 | `.csproj` SHA-256 | `packages.lock.json` SHA-256 |
|---|---|---|---|---|
| `Tenancy` | `Domain` | [CloudVNA.Modules.Tenancy.Domain.csproj](../../../../src/modules/Tenancy/CloudVNA.Modules.Tenancy.Domain/CloudVNA.Modules.Tenancy.Domain.csproj) | `b2c1c9c18421b826833b1a00e122ecdddf02a6d192d2c4d5a4ed056cf1880a20` | `2d39ee7ee6eb8ffc9ab47cb1e9f417c4c2ec40ec365c021640daa69833457af4` |
| `Tenancy` | `Application` | [CloudVNA.Modules.Tenancy.Application.csproj](../../../../src/modules/Tenancy/CloudVNA.Modules.Tenancy.Application/CloudVNA.Modules.Tenancy.Application.csproj) | `5293bdd331c409aa5c5b1c7ea66ba34a4783df02dd861d1d51acf4cdde8f9c8b` | `d4d039b0db84735c73b228a5b02e209088f1b9291d19a103c778233eba05d775` |
| `Tenancy` | `Infrastructure` | [CloudVNA.Modules.Tenancy.Infrastructure.csproj](../../../../src/modules/Tenancy/CloudVNA.Modules.Tenancy.Infrastructure/CloudVNA.Modules.Tenancy.Infrastructure.csproj) | `5abd326f660c2017d61d63fb782fa982d1ee4f0f52ad7c241a79bcf5fd9d3b6c` | `a2a5deaece15ac324dffbbae6e5eca9b713cfb781e2ee1c7244efc52f413f3c4` |
| `Tenancy` | `Contracts` | [CloudVNA.Modules.Tenancy.Contracts.csproj](../../../../src/modules/Tenancy/CloudVNA.Modules.Tenancy.Contracts/CloudVNA.Modules.Tenancy.Contracts.csproj) | `3702bcd64b09004893c0afdb530b6b91249de567d2b8708f8ac16dab0c9dd561` | `03eeadc5ef377c17f787ab65f41fb4c8a9c936bb7f7f4171111fdeec8a81cb46` |
| `Identity` | `Domain` | [CloudVNA.Modules.Identity.Domain.csproj](../../../../src/modules/Identity/CloudVNA.Modules.Identity.Domain/CloudVNA.Modules.Identity.Domain.csproj) | `b2c1c9c18421b826833b1a00e122ecdddf02a6d192d2c4d5a4ed056cf1880a20` | `2d39ee7ee6eb8ffc9ab47cb1e9f417c4c2ec40ec365c021640daa69833457af4` |
| `Identity` | `Application` | [CloudVNA.Modules.Identity.Application.csproj](../../../../src/modules/Identity/CloudVNA.Modules.Identity.Application/CloudVNA.Modules.Identity.Application.csproj) | `999531fa5342fce167ef632719a746a38174e9aaabe72f49fcf6421df9ae52b2` | `38e5ba1d7f7b36d54cc000e3dce7c7374c1c101b9e4fe634e053673ac11877e8` |
| `Identity` | `Infrastructure` | [CloudVNA.Modules.Identity.Infrastructure.csproj](../../../../src/modules/Identity/CloudVNA.Modules.Identity.Infrastructure/CloudVNA.Modules.Identity.Infrastructure.csproj) | `5201e8a1d94454bfd159d8889bad0d13736d7bf5a2554635536670ebbf85ceaf` | `4ec00e5fb1110a3bc7afeead4ef83f095d0ef86f9169853836332552ae74fa01` |
| `Identity` | `Contracts` | [CloudVNA.Modules.Identity.Contracts.csproj](../../../../src/modules/Identity/CloudVNA.Modules.Identity.Contracts/CloudVNA.Modules.Identity.Contracts.csproj) | `3702bcd64b09004893c0afdb530b6b91249de567d2b8708f8ac16dab0c9dd561` | `03eeadc5ef377c17f787ab65f41fb4c8a9c936bb7f7f4171111fdeec8a81cb46` |
| `Gateways` | `Domain` | [CloudVNA.Modules.Gateways.Domain.csproj](../../../../src/modules/Gateways/CloudVNA.Modules.Gateways.Domain/CloudVNA.Modules.Gateways.Domain.csproj) | `b2c1c9c18421b826833b1a00e122ecdddf02a6d192d2c4d5a4ed056cf1880a20` | `2d39ee7ee6eb8ffc9ab47cb1e9f417c4c2ec40ec365c021640daa69833457af4` |
| `Gateways` | `Application` | [CloudVNA.Modules.Gateways.Application.csproj](../../../../src/modules/Gateways/CloudVNA.Modules.Gateways.Application/CloudVNA.Modules.Gateways.Application.csproj) | `f0e7666cebe9d8f53f626b00f0ac847c23545d0b9dcf44e1b1fbf77c95a664bf` | `8a9a5afd471f02c72f5eaa3aa1ad33ee02829fc582bba3ea0dc6426d1e3e0012` |
| `Gateways` | `Infrastructure` | [CloudVNA.Modules.Gateways.Infrastructure.csproj](../../../../src/modules/Gateways/CloudVNA.Modules.Gateways.Infrastructure/CloudVNA.Modules.Gateways.Infrastructure.csproj) | `12008bc8cbd9277c65e79c595d4ebb2402f4a763c4ad035e26421b945ddeb3ce` | `550d5b6fb7e097f2adaea16bb7a0eecabaf3bd007b7b0b0a0644e5a4d37af21a` |
| `Gateways` | `Contracts` | [CloudVNA.Modules.Gateways.Contracts.csproj](../../../../src/modules/Gateways/CloudVNA.Modules.Gateways.Contracts/CloudVNA.Modules.Gateways.Contracts.csproj) | `3702bcd64b09004893c0afdb530b6b91249de567d2b8708f8ac16dab0c9dd561` | `03eeadc5ef377c17f787ab65f41fb4c8a9c936bb7f7f4171111fdeec8a81cb46` |
| `Storage` | `Domain` | [CloudVNA.Modules.Storage.Domain.csproj](../../../../src/modules/Storage/CloudVNA.Modules.Storage.Domain/CloudVNA.Modules.Storage.Domain.csproj) | `b2c1c9c18421b826833b1a00e122ecdddf02a6d192d2c4d5a4ed056cf1880a20` | `2d39ee7ee6eb8ffc9ab47cb1e9f417c4c2ec40ec365c021640daa69833457af4` |
| `Storage` | `Application` | [CloudVNA.Modules.Storage.Application.csproj](../../../../src/modules/Storage/CloudVNA.Modules.Storage.Application/CloudVNA.Modules.Storage.Application.csproj) | `4a2c9d7b6ac736ca45c0787f67a2cfeeae9e1bbb2de2b84e11ad9251384f2275` | `7002af8812390889656c7d76df78c0b13e0f8e962a55650eb035dac229c7ff32` |
| `Storage` | `Infrastructure` | [CloudVNA.Modules.Storage.Infrastructure.csproj](../../../../src/modules/Storage/CloudVNA.Modules.Storage.Infrastructure/CloudVNA.Modules.Storage.Infrastructure.csproj) | `668cb272ffd9f53e420ee151b5d609982c88eff818f899d9e94da72cafae327e` | `10fb3f9adbe41aebbc89c2d29029374b8f2911c3b5bbdd943eba543003eeca98` |
| `Storage` | `Contracts` | [CloudVNA.Modules.Storage.Contracts.csproj](../../../../src/modules/Storage/CloudVNA.Modules.Storage.Contracts/CloudVNA.Modules.Storage.Contracts.csproj) | `3702bcd64b09004893c0afdb530b6b91249de567d2b8708f8ac16dab0c9dd561` | `03eeadc5ef377c17f787ab65f41fb4c8a9c936bb7f7f4171111fdeec8a81cb46` |
| `Ingestion` | `Domain` | [CloudVNA.Modules.Ingestion.Domain.csproj](../../../../src/modules/Ingestion/CloudVNA.Modules.Ingestion.Domain/CloudVNA.Modules.Ingestion.Domain.csproj) | `b2c1c9c18421b826833b1a00e122ecdddf02a6d192d2c4d5a4ed056cf1880a20` | `2d39ee7ee6eb8ffc9ab47cb1e9f417c4c2ec40ec365c021640daa69833457af4` |
| `Ingestion` | `Application` | [CloudVNA.Modules.Ingestion.Application.csproj](../../../../src/modules/Ingestion/CloudVNA.Modules.Ingestion.Application/CloudVNA.Modules.Ingestion.Application.csproj) | `d68340ae68e37cc07dd1a45ffe821c147f7a4d9a56434a00da945df31c30243a` | `45388ed73d258bf11cbf438303b383d43087c97520fbafc8466ccf603335c539` |
| `Ingestion` | `Infrastructure` | [CloudVNA.Modules.Ingestion.Infrastructure.csproj](../../../../src/modules/Ingestion/CloudVNA.Modules.Ingestion.Infrastructure/CloudVNA.Modules.Ingestion.Infrastructure.csproj) | `6e670b08baff4f5509f77b159ffa6c06d561f1275c43a8022918913b6b405a3a` | `f135ed8cdeedc4e709baba0c90c7a1354ee9660bfca9cf3c034d0f4c35de76e5` |
| `Ingestion` | `Contracts` | [CloudVNA.Modules.Ingestion.Contracts.csproj](../../../../src/modules/Ingestion/CloudVNA.Modules.Ingestion.Contracts/CloudVNA.Modules.Ingestion.Contracts.csproj) | `3702bcd64b09004893c0afdb530b6b91249de567d2b8708f8ac16dab0c9dd561` | `03eeadc5ef377c17f787ab65f41fb4c8a9c936bb7f7f4171111fdeec8a81cb46` |
| `DicomMetadata` | `Domain` | [CloudVNA.Modules.DicomMetadata.Domain.csproj](../../../../src/modules/DicomMetadata/CloudVNA.Modules.DicomMetadata.Domain/CloudVNA.Modules.DicomMetadata.Domain.csproj) | `b2c1c9c18421b826833b1a00e122ecdddf02a6d192d2c4d5a4ed056cf1880a20` | `2d39ee7ee6eb8ffc9ab47cb1e9f417c4c2ec40ec365c021640daa69833457af4` |
| `DicomMetadata` | `Application` | [CloudVNA.Modules.DicomMetadata.Application.csproj](../../../../src/modules/DicomMetadata/CloudVNA.Modules.DicomMetadata.Application/CloudVNA.Modules.DicomMetadata.Application.csproj) | `673cf3a41e59a15b130be61319f8fbfbe2bf5af9f1846652ffd7cd5d877873d0` | `9347f1f67aa1e32039760bfbea4fba310a02b6a194057f47589c7d08053784ea` |
| `DicomMetadata` | `Infrastructure` | [CloudVNA.Modules.DicomMetadata.Infrastructure.csproj](../../../../src/modules/DicomMetadata/CloudVNA.Modules.DicomMetadata.Infrastructure/CloudVNA.Modules.DicomMetadata.Infrastructure.csproj) | `b14f8dc4ca94d3661e052a4f69e15b9b240dd1d87dc497602e232b273717ef3a` | `7e14dfa43e891ac00cb0b35804cf5dccf16ab0594845ea1308e7c26f6d18c460` |
| `DicomMetadata` | `Contracts` | [CloudVNA.Modules.DicomMetadata.Contracts.csproj](../../../../src/modules/DicomMetadata/CloudVNA.Modules.DicomMetadata.Contracts/CloudVNA.Modules.DicomMetadata.Contracts.csproj) | `3702bcd64b09004893c0afdb530b6b91249de567d2b8708f8ac16dab0c9dd561` | `03eeadc5ef377c17f787ab65f41fb4c8a9c936bb7f7f4171111fdeec8a81cb46` |
| `StorageCommitment` | `Domain` | [CloudVNA.Modules.StorageCommitment.Domain.csproj](../../../../src/modules/StorageCommitment/CloudVNA.Modules.StorageCommitment.Domain/CloudVNA.Modules.StorageCommitment.Domain.csproj) | `b2c1c9c18421b826833b1a00e122ecdddf02a6d192d2c4d5a4ed056cf1880a20` | `2d39ee7ee6eb8ffc9ab47cb1e9f417c4c2ec40ec365c021640daa69833457af4` |
| `StorageCommitment` | `Application` | [CloudVNA.Modules.StorageCommitment.Application.csproj](../../../../src/modules/StorageCommitment/CloudVNA.Modules.StorageCommitment.Application/CloudVNA.Modules.StorageCommitment.Application.csproj) | `69c3c60d74012999b36d37c78e4d0b678095616123398c65e72e52b28e4e49f3` | `3c090fe12d911fdc8cd719b909578ab420d889097126431983c61191d5275220` |
| `StorageCommitment` | `Infrastructure` | [CloudVNA.Modules.StorageCommitment.Infrastructure.csproj](../../../../src/modules/StorageCommitment/CloudVNA.Modules.StorageCommitment.Infrastructure/CloudVNA.Modules.StorageCommitment.Infrastructure.csproj) | `ee6d66ea9bac4b30ca3b3846a872896680f0a52788fd381037632c67b85f1d67` | `6b87cb3d2397ce101c830d3e82301edfc97a0bbfa448480ae00a1e111acdad6a` |
| `StorageCommitment` | `Contracts` | [CloudVNA.Modules.StorageCommitment.Contracts.csproj](../../../../src/modules/StorageCommitment/CloudVNA.Modules.StorageCommitment.Contracts/CloudVNA.Modules.StorageCommitment.Contracts.csproj) | `3702bcd64b09004893c0afdb530b6b91249de567d2b8708f8ac16dab0c9dd561` | `03eeadc5ef377c17f787ab65f41fb4c8a9c936bb7f7f4171111fdeec8a81cb46` |
| `Manifest` | `Domain` | [CloudVNA.Modules.Manifest.Domain.csproj](../../../../src/modules/Manifest/CloudVNA.Modules.Manifest.Domain/CloudVNA.Modules.Manifest.Domain.csproj) | `b2c1c9c18421b826833b1a00e122ecdddf02a6d192d2c4d5a4ed056cf1880a20` | `2d39ee7ee6eb8ffc9ab47cb1e9f417c4c2ec40ec365c021640daa69833457af4` |
| `Manifest` | `Application` | [CloudVNA.Modules.Manifest.Application.csproj](../../../../src/modules/Manifest/CloudVNA.Modules.Manifest.Application/CloudVNA.Modules.Manifest.Application.csproj) | `d7e758b53a92531410e2fc6293d4f37b25c14fcd89267966823eaabdd322753a` | `ef568aec9b2bebbf2939170a0de0d44a693c170795dbe40a80cfb8516a733213` |
| `Manifest` | `Infrastructure` | [CloudVNA.Modules.Manifest.Infrastructure.csproj](../../../../src/modules/Manifest/CloudVNA.Modules.Manifest.Infrastructure/CloudVNA.Modules.Manifest.Infrastructure.csproj) | `b7be24c6d181eef187036dc4fab5990523b6d1d5e42e841076d7d2ec4e75229c` | `9ac6bc7a3228ba21b0dae2d6245156f376bd7c604eae5fbf5d33687b2fca8d9a` |
| `Manifest` | `Contracts` | [CloudVNA.Modules.Manifest.Contracts.csproj](../../../../src/modules/Manifest/CloudVNA.Modules.Manifest.Contracts/CloudVNA.Modules.Manifest.Contracts.csproj) | `3702bcd64b09004893c0afdb530b6b91249de567d2b8708f8ac16dab0c9dd561` | `03eeadc5ef377c17f787ab65f41fb4c8a9c936bb7f7f4171111fdeec8a81cb46` |
| `DicomWeb` | `Domain` | [CloudVNA.Modules.DicomWeb.Domain.csproj](../../../../src/modules/DicomWeb/CloudVNA.Modules.DicomWeb.Domain/CloudVNA.Modules.DicomWeb.Domain.csproj) | `b2c1c9c18421b826833b1a00e122ecdddf02a6d192d2c4d5a4ed056cf1880a20` | `2d39ee7ee6eb8ffc9ab47cb1e9f417c4c2ec40ec365c021640daa69833457af4` |
| `DicomWeb` | `Application` | [CloudVNA.Modules.DicomWeb.Application.csproj](../../../../src/modules/DicomWeb/CloudVNA.Modules.DicomWeb.Application/CloudVNA.Modules.DicomWeb.Application.csproj) | `cfc09291c699f3ee8c4ffd9e26f04889b3b9ff184d0a0faafc047022974ce909` | `3070eb6c3e30c44ac4b81901ebf293a4cff4ae9809d036e2a337a2d9b73ad562` |
| `DicomWeb` | `Infrastructure` | [CloudVNA.Modules.DicomWeb.Infrastructure.csproj](../../../../src/modules/DicomWeb/CloudVNA.Modules.DicomWeb.Infrastructure/CloudVNA.Modules.DicomWeb.Infrastructure.csproj) | `dc28edfc87058853d1e958d76e68b8a0482c7cedbb82255f6ee1d9aa51432750` | `49503f1e556da91893ca272d295382a81658c26083b2e206604760c5b92f83ea` |
| `DicomWeb` | `Contracts` | [CloudVNA.Modules.DicomWeb.Contracts.csproj](../../../../src/modules/DicomWeb/CloudVNA.Modules.DicomWeb.Contracts/CloudVNA.Modules.DicomWeb.Contracts.csproj) | `3702bcd64b09004893c0afdb530b6b91249de567d2b8708f8ac16dab0c9dd561` | `03eeadc5ef377c17f787ab65f41fb4c8a9c936bb7f7f4171111fdeec8a81cb46` |
| `DicomQueryRetrieve` | `Domain` | [CloudVNA.Modules.DicomQueryRetrieve.Domain.csproj](../../../../src/modules/DicomQueryRetrieve/CloudVNA.Modules.DicomQueryRetrieve.Domain/CloudVNA.Modules.DicomQueryRetrieve.Domain.csproj) | `b2c1c9c18421b826833b1a00e122ecdddf02a6d192d2c4d5a4ed056cf1880a20` | `2d39ee7ee6eb8ffc9ab47cb1e9f417c4c2ec40ec365c021640daa69833457af4` |
| `DicomQueryRetrieve` | `Application` | [CloudVNA.Modules.DicomQueryRetrieve.Application.csproj](../../../../src/modules/DicomQueryRetrieve/CloudVNA.Modules.DicomQueryRetrieve.Application/CloudVNA.Modules.DicomQueryRetrieve.Application.csproj) | `9beff84bfdaa16ebd55059e5c25bbd2f56be22dc7e077317122b62f49421959d` | `397ea34fe1e086a93b2224c0846e32a545a4a2402e5a8e9f8c572b134c63c247` |
| `DicomQueryRetrieve` | `Infrastructure` | [CloudVNA.Modules.DicomQueryRetrieve.Infrastructure.csproj](../../../../src/modules/DicomQueryRetrieve/CloudVNA.Modules.DicomQueryRetrieve.Infrastructure/CloudVNA.Modules.DicomQueryRetrieve.Infrastructure.csproj) | `0a07857554a9dbfd7f2a8b337298b4f6871f9e48eb9a0e6a2c63c6e4d9ea9a9c` | `aeea95f6c437a03c7f483ea4efdc52852da702ce21e36c123096dc7a515d785e` |
| `DicomQueryRetrieve` | `Contracts` | [CloudVNA.Modules.DicomQueryRetrieve.Contracts.csproj](../../../../src/modules/DicomQueryRetrieve/CloudVNA.Modules.DicomQueryRetrieve.Contracts/CloudVNA.Modules.DicomQueryRetrieve.Contracts.csproj) | `3702bcd64b09004893c0afdb530b6b91249de567d2b8708f8ac16dab0c9dd561` | `03eeadc5ef377c17f787ab65f41fb4c8a9c936bb7f7f4171111fdeec8a81cb46` |
| `ResearchExport` | `Domain` | [CloudVNA.Modules.ResearchExport.Domain.csproj](../../../../src/modules/ResearchExport/CloudVNA.Modules.ResearchExport.Domain/CloudVNA.Modules.ResearchExport.Domain.csproj) | `b2c1c9c18421b826833b1a00e122ecdddf02a6d192d2c4d5a4ed056cf1880a20` | `2d39ee7ee6eb8ffc9ab47cb1e9f417c4c2ec40ec365c021640daa69833457af4` |
| `ResearchExport` | `Application` | [CloudVNA.Modules.ResearchExport.Application.csproj](../../../../src/modules/ResearchExport/CloudVNA.Modules.ResearchExport.Application/CloudVNA.Modules.ResearchExport.Application.csproj) | `8117c4ddd59d03ea0d6ef1a687329e3b3ec8cb5c7d0d25d60ef4f32564544f77` | `d8999605d16b14b8207123fe18b975bb3d69a0d4de89d7451130486dd7cdacc4` |
| `ResearchExport` | `Infrastructure` | [CloudVNA.Modules.ResearchExport.Infrastructure.csproj](../../../../src/modules/ResearchExport/CloudVNA.Modules.ResearchExport.Infrastructure/CloudVNA.Modules.ResearchExport.Infrastructure.csproj) | `f6b21598f11264ccd67ea7786a2cfc21b9813789ea57ee29752015a92edbecca` | `4c2682ef551f847c4d5fa722578ff4cdd19499be6eb212b1d943bf08ffcfe522` |
| `ResearchExport` | `Contracts` | [CloudVNA.Modules.ResearchExport.Contracts.csproj](../../../../src/modules/ResearchExport/CloudVNA.Modules.ResearchExport.Contracts/CloudVNA.Modules.ResearchExport.Contracts.csproj) | `3702bcd64b09004893c0afdb530b6b91249de567d2b8708f8ac16dab0c9dd561` | `03eeadc5ef377c17f787ab65f41fb4c8a9c936bb7f7f4171111fdeec8a81cb46` |
| `Lifecycle` | `Domain` | [CloudVNA.Modules.Lifecycle.Domain.csproj](../../../../src/modules/Lifecycle/CloudVNA.Modules.Lifecycle.Domain/CloudVNA.Modules.Lifecycle.Domain.csproj) | `b2c1c9c18421b826833b1a00e122ecdddf02a6d192d2c4d5a4ed056cf1880a20` | `2d39ee7ee6eb8ffc9ab47cb1e9f417c4c2ec40ec365c021640daa69833457af4` |
| `Lifecycle` | `Application` | [CloudVNA.Modules.Lifecycle.Application.csproj](../../../../src/modules/Lifecycle/CloudVNA.Modules.Lifecycle.Application/CloudVNA.Modules.Lifecycle.Application.csproj) | `ebd56c1c017f8a739e4b117c5f7d1cfc739ed47777307888a61c76199c901af2` | `7f220347b244221dd3c9f28c7c74ad552981349da88bfe338db2b0d71143006e` |
| `Lifecycle` | `Infrastructure` | [CloudVNA.Modules.Lifecycle.Infrastructure.csproj](../../../../src/modules/Lifecycle/CloudVNA.Modules.Lifecycle.Infrastructure/CloudVNA.Modules.Lifecycle.Infrastructure.csproj) | `add1d7077ce78a3f672394a06b1d04f0848ce369317ce5ac3c585ac060ad3459` | `da60172b7399e5fb3286ecaf3ae4ab7fd0f9a4f318a9725d96f650caa4c443ce` |
| `Lifecycle` | `Contracts` | [CloudVNA.Modules.Lifecycle.Contracts.csproj](../../../../src/modules/Lifecycle/CloudVNA.Modules.Lifecycle.Contracts/CloudVNA.Modules.Lifecycle.Contracts.csproj) | `3702bcd64b09004893c0afdb530b6b91249de567d2b8708f8ac16dab0c9dd561` | `03eeadc5ef377c17f787ab65f41fb4c8a9c936bb7f7f4171111fdeec8a81cb46` |
| `Audit` | `Domain` | [CloudVNA.Modules.Audit.Domain.csproj](../../../../src/modules/Audit/CloudVNA.Modules.Audit.Domain/CloudVNA.Modules.Audit.Domain.csproj) | `b2c1c9c18421b826833b1a00e122ecdddf02a6d192d2c4d5a4ed056cf1880a20` | `2d39ee7ee6eb8ffc9ab47cb1e9f417c4c2ec40ec365c021640daa69833457af4` |
| `Audit` | `Application` | [CloudVNA.Modules.Audit.Application.csproj](../../../../src/modules/Audit/CloudVNA.Modules.Audit.Application/CloudVNA.Modules.Audit.Application.csproj) | `6a7c8771b3a5d4cd2daa0bc4bdd33d243b85497c472d22853b9313449794b2b1` | `5d373fffbc6e69c8f71342d9dfc1f501d2b3418f911b5012fa2f49dc8973752f` |
| `Audit` | `Infrastructure` | [CloudVNA.Modules.Audit.Infrastructure.csproj](../../../../src/modules/Audit/CloudVNA.Modules.Audit.Infrastructure/CloudVNA.Modules.Audit.Infrastructure.csproj) | `228d0750f6990291f90f616d468e39f8ce4f33b77014e7e53ab78dabd721dcee` | `354cf88cc0bc3198751c54895418e69627a0118451813a7e8be604da33e59469` |
| `Audit` | `Contracts` | [CloudVNA.Modules.Audit.Contracts.csproj](../../../../src/modules/Audit/CloudVNA.Modules.Audit.Contracts/CloudVNA.Modules.Audit.Contracts.csproj) | `3702bcd64b09004893c0afdb530b6b91249de567d2b8708f8ac16dab0c9dd561` | `03eeadc5ef377c17f787ab65f41fb4c8a9c936bb7f7f4171111fdeec8a81cb46` |
| `BuildingBlocks` | `Domain` | [CloudVNA.Modules.BuildingBlocks.Domain.csproj](../../../../src/modules/BuildingBlocks/CloudVNA.Modules.BuildingBlocks.Domain/CloudVNA.Modules.BuildingBlocks.Domain.csproj) | `3702bcd64b09004893c0afdb530b6b91249de567d2b8708f8ac16dab0c9dd561` | `03eeadc5ef377c17f787ab65f41fb4c8a9c936bb7f7f4171111fdeec8a81cb46` |
| `BuildingBlocks` | `Application` | [CloudVNA.Modules.BuildingBlocks.Application.csproj](../../../../src/modules/BuildingBlocks/CloudVNA.Modules.BuildingBlocks.Application/CloudVNA.Modules.BuildingBlocks.Application.csproj) | `2febae3f903f749a613aaa6c848368c0649241da66c940d95710e51e24e477a9` | `f119d68ba44da523f76c921811f8062130e4f0aef9db8f82aef7376f47a65708` |
| `BuildingBlocks` | `Infrastructure` | [CloudVNA.Modules.BuildingBlocks.Infrastructure.csproj](../../../../src/modules/BuildingBlocks/CloudVNA.Modules.BuildingBlocks.Infrastructure/CloudVNA.Modules.BuildingBlocks.Infrastructure.csproj) | `062e29cdbfa4cda59ecaf6c6e2fce3a055b1a19b226c8c49be1f3ca119523b6e` | `9bcd1e383097194d79e1931c074acaf451236697c853294c54e19b29ff78828c` |
| `BuildingBlocks` | `Contracts` | [CloudVNA.Modules.BuildingBlocks.Contracts.csproj](../../../../src/modules/BuildingBlocks/CloudVNA.Modules.BuildingBlocks.Contracts/CloudVNA.Modules.BuildingBlocks.Contracts.csproj) | `3702bcd64b09004893c0afdb530b6b91249de567d2b8708f8ac16dab0c9dd561` | `03eeadc5ef377c17f787ab65f41fb4c8a9c936bb7f7f4171111fdeec8a81cb46` |

## 2. 目录与项目清点实测

| 序号 | 命令 | 关键输出 | 退出码 |
|---|---|---|---|
| 1 | `find src/modules -mindepth 1 -maxdepth 1 -type d \| wc -l` | `14` | `0` |
| 2 | `find src/modules -name '*.csproj' \| wc -l` | `56` | `0` |
| 3 | 逐模块统计 `find src/modules/<Module> -name '*.csproj' \| wc -l` | 14 个模块全部为 `4` | `0` |
| 4 | `dotnet sln CloudVNA.sln list \| grep -c csproj` | `61`（5 Host + 56 模块） | `0` |

14 个模块目录：`Tenancy`、`Identity`、`Gateways`、`Storage`、`Ingestion`、`DicomMetadata`、`StorageCommitment`、`Manifest`、`DicomWeb`、`DicomQueryRetrieve`、`ResearchExport`、`Lifecycle`、`Audit`、`BuildingBlocks`；每个目录下按层建立独立项目目录 `CloudVNA.Modules.<Module>.<Layer>/`（保证各项目拥有独立 `obj/`、`bin/` 与锁文件路径，避免同目录多项目构建产物冲突）。

## 3. 引用骨架与依赖方向校验

| 层 | 模块范围 | ProjectReference 规则 | 条目数 |
|---|---|---|---:|
| `Domain` | `BuildingBlocks` | 无引用 | 0 |
| `Domain` | 其余 13 个模块 | 仅 `CloudVNA.Modules.BuildingBlocks.Domain` | 13 |
| `Contracts` | 全部 14 个模块 | 无引用（纯 DTO/接口/事件契约，不依赖框架与其他项目） | 0 |
| `Application` | 其余 13 个模块 | 仅本模块 `Domain` + 本模块 `Contracts` | 26 |
| `Application` | `BuildingBlocks` | `BuildingBlocks.Domain` + `BuildingBlocks.Contracts` | 2 |
| `Infrastructure` | 其余 13 个模块 | 仅本模块 `Application` + 本模块 `Domain` | 26 |
| `Infrastructure` | `BuildingBlocks` | `BuildingBlocks.Application` + `BuildingBlocks.Domain` | 2 |
| **合计** | 14 模块 | — | **69** |

- 自动化清点脚本（解析全部 56 个 `.csproj` 的 `ProjectReference` 并逐项比对白名单）输出：`OK: 14 modules x 4 layers = 56 projects; 69 ProjectReference entries strictly follow layer direction rules`、`OK: all 56 module projects registered in CloudVNA.sln`。
- 未建立任何跨模块 `Domain`/`Infrastructure` 引用，未建立跨模块 `Application` 引用；`Contracts` 零引用；`Domain` 无任何 NuGet/框架引用（且未引用 ASP.NET Core、EF Core、fo-dicom、AWSSDK）。

## 4. 还原、构建与属性实测

| 序号 | 命令 | 关键输出 | 退出码 |
|---|---|---|---|
| 1 | `dotnet restore CloudVNA.sln --locked-mode -v minimal` | `All projects are up-to-date for restore.` | `0` |
| 2 | `dotnet build CloudVNA.sln -c Release --no-restore -v minimal` | `Build succeeded. 0 Warning(s) 0 Error(s)` | `0` |
| 3 | 逐项目校验自身程序集输出 `bin/Release/net10.0/<AssemblyName>.dll` | 56 个模块程序集全部存在（`own module assemblies: 56, missing: 0`）；5 个 Host 程序集保持可构建 | `0` |
| 4 | `dotnet msbuild <csproj> -getProperty:...`（Tenancy 四层逐一查询） | 见下表，四层属性完全一致且符合命名规范 | `0` |

| 属性 | Tenancy.Domain | Tenancy.Contracts | Tenancy.Application | Tenancy.Infrastructure |
|---|---|---|---|---|
| `TargetFramework` | `net10.0` | `net10.0` | `net10.0` | `net10.0` |
| `AssemblyName` | `CloudVNA.Modules.Tenancy.Domain` | `CloudVNA.Modules.Tenancy.Contracts` | `CloudVNA.Modules.Tenancy.Application` | `CloudVNA.Modules.Tenancy.Infrastructure` |
| `RootNamespace` | `CloudVNA.Modules.Tenancy.Domain` | `CloudVNA.Modules.Tenancy.Contracts` | `CloudVNA.Modules.Tenancy.Application` | `CloudVNA.Modules.Tenancy.Infrastructure` |
| `IsPackable` | `false` | `false` | `false` | `false` |
| `OutputType` | `Library` | `Library` | `Library` | `Library` |

**过程记录（如实披露）**：首次生成引用骨架时，13 个非 `BuildingBlocks` 模块的 `Domain` 对 `BuildingBlocks.Domain` 使用了同级相对路径，导致首次 `dotnet restore`/`dotnet build` 出现 `MSB9008` 引用项目不存在警告（构建虽通过但非 0 Warning）。已修正为跨模块目录的正确相对路径 `../../BuildingBlocks/...`，使用 `dotnet restore --force-evaluate` 重新生成 56 份锁文件后复测：`--locked-mode` 还原与 Release 构建均 0 Warning / 0 Error。失败首跑记录保留于本说明，未删除或覆盖。

## 5. 验收判据对照

| 判据（[08 §4](../../../dev/08_里程碑子任务分解与依赖关系.md#L108)） | 结果 | 证据 |
|---|---|---|
| 14 模块目录/项目完整 | ✅ 14 个模块目录、每模块 4 层项目共 56 个 `.csproj`，全部按 `CloudVNA.Modules.<Module>.<Layer>.csproj` 命名并加入 `CloudVNA.sln` | §2、§1.1 |
| 空实现可编译 | ✅ 56 个项目无业务实现，`restore --locked-mode` 与 `build -c Release` 成功，0 Warning / 0 Error，56 个程序集产出 | §4 |
| 引用骨架与依赖方向（前置约束，供 `T02-S03` 架构测试固化） | ✅ 69 条 `ProjectReference` 全部符合 `Domain → BuildingBlocks.Domain`、`Application → 本模块 Domain/Contracts`、`Infrastructure → 本模块 Application/Domain` 规则 | §3 |

## 6. 复现命令

```bash
cd /home/dhz/proj/ImagingCloudVNC
find src/modules -mindepth 1 -maxdepth 1 -type d | wc -l
find src/modules -name '*.csproj' | wc -l
dotnet sln CloudVNA.sln list | grep -c csproj
dotnet restore CloudVNA.sln --locked-mode -v minimal
dotnet build CloudVNA.sln -c Release --no-restore -v minimal
sha256sum src/modules/Directory.Build.props CloudVNA.sln
```

## 7. 后续任务衔接

- `CVNA-M0-T02-S03`：在 `tests/architecture/` 建立架构依赖测试，落实 Host→模块 `Application`/`Contracts` 引用方向与反向引用负向用例，并固化 `Domain` 零框架依赖、禁止跨模块 `Domain`/`Infrastructure` 引用等断言。
- `CVNA-M0-T02-S04`：导出 5 Host + 14 模块依赖图并归档 X0 ④ 架构骨架证据。
- 业务实体、用例编排、EF 配置与 Host 模块挂载均留给对应后续里程碑任务，本骨架不预埋业务实现。

**签署（个人开发者模式）**：`Hansen` ｜ 结论：`Pass` ｜ UTC 日期：`2026-12-29` ｜ 自评声明：个人开发者自评，无独立复核人；不含虚构复核人或代签。

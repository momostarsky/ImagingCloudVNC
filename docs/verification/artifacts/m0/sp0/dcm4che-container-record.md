# dcm4che 官方容器实测命令与 digest 记录（SP0-A 补测，关闭 `SP0A-L01`）

| 字段 | 值 |
|---|---|
| 记录时间（UTC） | `2026-12-31T10:06:44Z` |
| 执行角色 | 平台/后端架构师（`Hansen`，个人开发者模式） |
| 执行环境 | `ENV-DEV`（Ubuntu 22.04.5，Docker 29.10.2，x86_64） |
| 镜像引用 | `dcm4che/dcm4che-tools:5.33.0@sha256:299502b872f26da686b1ca210621d3124a9da99c3cc930adf376d79d11c8dea1` |
| 镜像 ID | `sha256:299502b872f26da686b1ca210621d3124a9da99c3cc930adf376d79d11c8dea1` |
| 原始日志 | [t10-s04-dcm4che-probe.log](../test-results/t10-s04-dcm4che-probe.log) |
| 关闭的限制 | `SP0A-L01`（`SP0-A` 期间因 `docker pull` 网络超时未取得 dcm4che 官方容器与 digest） |

## 1. 实测命令与结果

```bash
docker image inspect dcm4che/dcm4che-tools:5.33.0 --format '{{.Id}} {{json .RepoDigests}}'
# sha256:299502b872f26da686b1ca210621d3124a9da99c3cc930adf376d79d11c8dea1
# ["dcm4che/dcm4che-tools@sha256:299502b872f26da686b1ca210621d3124a9da99c3cc930adf376d79d11c8dea1"]

docker run --rm dcm4che/dcm4che-tools:5.33.0 storescu --help
# usage: storescu [options] -c <aet>@<host>:<port> [<file>..][<directory>..]  (exit 0)

docker run --rm dcm4che/dcm4che-tools:5.33.0 dcm2json --version
# dcm2json: 5.33.0  (exit 0)

docker run --rm --entrypoint sh dcm4che/dcm4che-tools:5.33.0 -c \
  'ls /opt/dcm4che/bin | wc -l; ls /opt/dcm4che/bin | grep -E "^(storescu|storescp|findscu|getscu|movescu|echoscu|dcm2json|dcmdump)$" | sort'
# 127 个工具入口；实测存在 dcm2json/dcmdump/findscu/getscu/movescu/storescp/storescu（镜像内无 echoscu，Verification 由 storescu 的 Verification SOP Class 支持）
```

- 结论：镜像可按 digest 固定引用且主类入口（`storescu`、`dcm2json`）在容器内直接可运行，满足 `03`/`SP0-A` 对 dcm4che 官方容器“拉取并实测可运行主类、记录 tag+digest”的要求。
- 限制说明：本次仅执行容器与工具入口实测（`--help`/`--version`/工具清单），**未**在本子任务中新增 dcm4che 对 CloudVNA 服务的端到端互操作用例；端到端互操作按原计划在 `M4`/`M6`/`M7` 随 `XGW` 与 `G-SC-SITE` 执行，不因本补测扩大 `SP0-A` 原结论范围。

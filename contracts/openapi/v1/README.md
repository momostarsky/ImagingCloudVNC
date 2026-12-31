# CloudVNA 契约骨架（M0 内部基线快照）

- 文档版本：`V1.0.0`
- 架构基线：`CVNA-ARCH-1.2.1`
- 状态：`M0` 内部基线快照（`X0` 材料）；**不是**对外发布的正式契约包
- 正式契约包发布 tag（`contracts/v<major>.<minor>.<patch>`）按 `M3`/`M4` 节点执行，M0 仅冻结以下公共骨架约束：
  - OpenAPI `3.1.0` 语法基线（`openapi.yaml`）；
  - RFC 9457 `application/problem+json` 错误模型（`code`/`title`/`status`/`detail`/`correlationId`/`retryable`/`subCode`，关联 JSON Schema 见 `../../json-schema/v1/error-problem.schema.json`）；
  - 分页包装 `PagedResponse` 与 `PageInfo`（`limit` 默认上限 500、`offset >= 0`）；
  - DICOM UID 格式约束（`^(0|[1-9][0-9]*)(\.(0|[1-9][0-9]*)){0,63}$`，最长 64 字符）。

本骨架不声明任何业务端点契约、Gateway 契约或 DCS/SC 声明矩阵；业务契约待 `M3`/`M4` 按 `03` 规范正式建立并打不可变 tag。`M0` 阶段不对本目录打 tag；`contracts/openapi/v1/SHA256SUMS` 为内部基线哈希快照，不得被误用为对外契约包哈希清单。

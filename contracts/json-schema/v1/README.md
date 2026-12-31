# CloudVNA JSON Schema 骨架（v1）

- 状态：`M0` 内部基线快照（随 `contracts/openapi/v1/SHA256SUMS` 同批冻结；不是正式契约包 tag）
- 全部 Schema 使用 `$schema = https://json-schema.org/draft/2020-12/schema`，对象默认 `additionalProperties: false`。
- 当前仅包含公共骨架 Schema：`error-problem.schema.json`、`pagination-envelope.schema.json`、`dicom-uid.schema.json`；业务实体 Schema 在 `M3`/`M4` 按 `03` 规范建立。
- 本目录为 `contracts/openapi/v1/SHA256SUMS` 覆盖范围的一部分（相对路径 `../../json-schema/v1/...`），不单独设置第二份清单。

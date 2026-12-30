#!/usr/bin/env python3
"""契约校验门禁：OpenAPI 3.1.0 与 JSON Schema Draft 2020-12 校验。

M0 阶段不预建未来契约实体：默认根目录 `contracts/` 不存在或为空时返回 PASS（0 个文件），
并输出明确的 note 供流水线审计；一旦存在契约文件，则必须通过校验且校验和清单有效。

用法：
  python3 scripts/ci/check-contracts.py --root contracts
"""

import argparse
import hashlib
import json
import re
import sys
from pathlib import Path

SHA256_LINE = re.compile(r"^([0-9a-f]{64})  (.+)$")
OPENAPI_SUFFIXES = {".yaml", ".yml", ".json"}
JSON_SCHEMA_SUFFIX = ".json"


def fail(message: str, code: int = 2) -> "NoReturn":
    print(f"CONTRACT_GATE_ERROR: {message}", file=sys.stderr)
    raise SystemExit(code)


def parse_document(path: Path):
    text = path.read_text(encoding="utf-8")
    if path.suffix == ".json":
        return json.loads(text)
    import yaml

    return yaml.safe_load(text)


def validate_openapi(path: Path, findings: list[str]) -> None:
    try:
        document = parse_document(path)
    except Exception as exc:  # noqa: BLE001 - 门禁需将解析失败转为 finding
        findings.append(f"{path}: 无法解析 OpenAPI 文档: {exc}")
        return
    if not isinstance(document, dict):
        findings.append(f"{path}: OpenAPI 顶层必须为对象")
        return
    version = document.get("openapi")
    if version != "3.1.0":
        findings.append(f"{path}: openapi 版本必须为 3.1.0，实际为 {version!r}")
    if not document.get("info") or not document.get("paths"):
        findings.append(f"{path}: 缺少必需字段 info 或 paths")
        return
    try:
        from openapi_spec_validator import validate

        validate(document)
    except Exception as exc:  # noqa: BLE001
        findings.append(f"{path}: OpenAPI 3.1.0 校验失败: {str(exc).splitlines()[0]}")


def validate_json_schema(path: Path, findings: list[str]) -> None:
    try:
        schema = json.loads(path.read_text(encoding="utf-8"))
    except Exception as exc:  # noqa: BLE001
        findings.append(f"{path}: JSON 解析失败: {exc}")
        return
    if not isinstance(schema, (dict, bool)):
        findings.append(f"{path}: JSON Schema 顶层必须为对象或布尔值")
        return
    if not isinstance(schema, dict):
        findings.append(f"{path}: JSON Schema 顶层必须为对象")
        return
    schema_uri = str(schema.get("$schema", ""))
    if "2020-12" not in schema_uri:
        findings.append(f"{path}: $schema 必须声明 Draft 2020-12，实际为 {schema_uri!r}")
    try:
        from jsonschema import Draft202012Validator

        Draft202012Validator.check_schema(schema)
    except Exception as exc:  # noqa: BLE001
        findings.append(f"{path}: JSON Schema Draft 2020-12 校验失败: {str(exc).splitlines()[0]}")


def validate_sha256sums(path: Path, findings: list[str]) -> int:
    checked = 0
    for line_no, line in enumerate(path.read_text(encoding="utf-8").splitlines(), 1):
        if not line.strip():
            continue
        match = SHA256_LINE.match(line)
        if not match:
            findings.append(f"{path}:{line_no}: SHA256SUMS 行格式非法")
            continue
        expected, relative = match.groups()
        target = path.parent / relative
        if not target.is_file():
            findings.append(f"{path}:{line_no}: 被校验文件不存在: {relative}")
            continue
        actual = hashlib.sha256(target.read_bytes()).hexdigest()
        if actual != expected:
            findings.append(f"{path}:{line_no}: 哈希不匹配: {relative}")
        checked += 1
    return checked


def main() -> int:
    parser = argparse.ArgumentParser(description="Validate OpenAPI 3.1.0 and JSON Schema Draft 2020-12 contract files.")
    parser.add_argument("--root", default=Path("contracts"), type=Path)
    args = parser.parse_args()

    root = args.root
    openapi_files: list[Path] = []
    json_schema_files: list[Path] = []
    sums_files: list[Path] = []
    if root.exists():
        openapi_dir = root / "openapi"
        schema_dir = root / "json-schema"
        if openapi_dir.is_dir():
            openapi_files = sorted(p for p in openapi_dir.rglob("*") if p.is_file() and p.suffix in OPENAPI_SUFFIXES)
        if schema_dir.is_dir():
            json_schema_files = sorted(p for p in schema_dir.rglob(f"*{JSON_SCHEMA_SUFFIX}") if p.is_file())
        sums_files = sorted(p for p in root.rglob("SHA256SUMS") if p.is_file())

    findings: list[str] = []
    for path in openapi_files:
        validate_openapi(path, findings)
    for path in json_schema_files:
        validate_json_schema(path, findings)
    checked_sums = 0
    for path in sums_files:
        checked_sums += validate_sha256sums(path, findings)

    note = "no contract files present; M0 does not pre-create future contract entities"
    if openapi_files or json_schema_files:
        note = "contract files validated"
    summary = {
        "tool": "contract-gate",
        "root": str(root),
        "openApiFiles": len(openapi_files),
        "jsonSchemaFiles": len(json_schema_files),
        "sha256SumsChecked": checked_sums,
        "findings": findings,
        "note": note,
        "result": "PASS" if not findings else "FAIL",
    }
    print(json.dumps(summary, ensure_ascii=False, indent=2))
    return 0 if not findings else 1


if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except json.JSONDecodeError as exc:
        fail(f"JSON 解析失败: {exc}")

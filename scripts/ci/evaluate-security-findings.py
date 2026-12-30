#!/usr/bin/env python3
"""评估安全扫描报告并执行阻断阈值/例外流程（CVNA-M0-T06-S02）。

支持的扫描器：
- gitleaks：任意未获有效例外的发现均阻断（高危/泄漏零容忍）。
- semgrep：ERROR 级别 SAST 发现默认阻断，例外须登记在 .security/exceptions.json。
- nuget：High/Critical 漏洞默认阻断；例外必须登记在 .security/exceptions.json。

例外条目必须包含 tool/rule/subject/reason/owner/approvedBy/approvedOn/expiresOn，
过期例外（expiresOn < today）一律视为配置错误并阻断。
"""

import argparse
import json
import sys
from datetime import date
from pathlib import Path

REQUIRED_FIELDS = (
    "tool",
    "rule",
    "subject",
    "reason",
    "owner",
    "approvedBy",
    "approvedOn",
    "expiresOn",
)
SUPPORTED_TOOLS = {"gitleaks", "nuget", "semgrep"}


def fail(message: str, code: int = 2) -> "NoReturn":
    print(f"SECURITY_GATE_ERROR: {message}", file=sys.stderr)
    raise SystemExit(code)


def parse_date(value: str, field: str) -> date:
    try:
        return date.fromisoformat(value)
    except ValueError as exc:
        raise ValueError(f"{field} 不是合法 ISO 日期: {value!r}") from exc


def load_exceptions(path: Path, today: date) -> list[dict]:
    if not path.exists():
        fail(f"例外文件不存在: {path}")
    data = json.loads(path.read_text(encoding="utf-8"))
    if data.get("schemaVersion") != 1 or not isinstance(data.get("exceptions"), list):
        fail("例外文件 schema 必须为 {\"schemaVersion\":1,\"exceptions\":[...]}")
    valid: list[dict] = []
    for index, entry in enumerate(data["exceptions"]):
        missing = [field for field in REQUIRED_FIELDS if not str(entry.get(field, "")).strip()]
        if missing:
            fail(f"例外第 {index + 1} 条缺少字段: {', '.join(missing)}")
        if entry["tool"] not in SUPPORTED_TOOLS:
            fail(f"例外第 {index + 1} 条 tool 非法: {entry['tool']}")
        parse_date(entry["approvedOn"], "approvedOn")
        expires = parse_date(entry["expiresOn"], "expiresOn")
        if expires < today:
            fail(f"例外已过期: tool={entry['tool']} rule={entry['rule']} expiresOn={entry['expiresOn']}")
        valid.append(entry)
    return valid


def exception_matches(entry: dict, tool: str, rule: str, subject: str) -> bool:
    return entry["tool"] == tool and entry["rule"] == rule and entry["subject"] == subject


def parse_gitleaks(report_path: Path) -> list[dict]:
    findings = json.loads(report_path.read_text(encoding="utf-8"))
    if not isinstance(findings, list):
        fail("gitleaks 报告格式非法：顶层必须为数组")
    findings_out = []
    for item in findings:
        rule = str(item.get("RuleID") or "unknown-rule")
        fingerprint = str(item.get("Fingerprint") or "")
        file_path = str(item.get("File") or "")
        line = item.get("StartLine") or 0
        subject = fingerprint or f"{file_path}:{line}"
        findings_out.append({"rule": rule, "subject": subject, "file": file_path, "line": line})
    return findings_out


def parse_nuget(report_path: Path) -> list[dict]:
    report = json.loads(report_path.read_text(encoding="utf-8"))
    vulnerabilities: list[dict] = []
    for project in report.get("projects", []):
        project_path = project.get("path", "")
        for framework in project.get("frameworks", []):
            framework_name = framework.get("framework", "")
            for scope in ("topLevelPackages", "transitivePackages"):
                for package in framework.get(scope, []):
                    package_id = package.get("id", "")
                    version = package.get("resolvedVersion") or package.get("requestedVersion") or ""
                    for vuln in package.get("vulnerabilities", []) or []:
                        vulnerabilities.append(
                            {
                                "rule": vuln.get("advisoryurl", "unknown-advisory"),
                                "subject": f"{package_id}@{version}",
                                "severity": str(vuln.get("severity", "")),
                                "project": project_path,
                                "framework": framework_name,
                            }
                        )
    return vulnerabilities


def parse_semgrep(report_path: Path) -> list[dict]:
    report = json.loads(report_path.read_text(encoding="utf-8"))
    findings_out = []
    for item in report.get("results", []) or []:
        rule = str(item.get("check_id") or "unknown-rule")
        path = str(item.get("path") or "")
        start = item.get("start") or {}
        line = start.get("line") or 0
        extra = item.get("extra") or {}
        findings_out.append(
            {
                "rule": rule,
                "subject": f"{path}:{line}",
                "severity": str(extra.get("severity", "")),
                "file": path,
                "line": line,
            }
        )
    return findings_out


def main() -> int:
    parser = argparse.ArgumentParser(description="Evaluate security scan findings with blocking thresholds and exceptions.")
    parser.add_argument("--tool", required=True, choices=sorted(SUPPORTED_TOOLS))
    parser.add_argument("--report", required=True, type=Path)
    parser.add_argument("--exceptions", required=True, type=Path)
    parser.add_argument("--block-severities", default="High,Critical")
    parser.add_argument("--today", default=None, help="UTC YYYY-MM-DD（用于可复现验证）")
    args = parser.parse_args()

    today = parse_date(args.today, "today") if args.today else date.today()
    if not args.report.exists():
        fail(f"扫描报告不存在: {args.report}")
    exceptions = load_exceptions(args.exceptions, today)
    if args.tool == "gitleaks":
        findings = parse_gitleaks(args.report)
    elif args.tool == "semgrep":
        findings = parse_semgrep(args.report)
    else:
        findings = parse_nuget(args.report)
    block_severities = {item.strip().lower() for item in args.block_severities.split(",") if item.strip()}

    blocking: list[dict] = []
    excepted: list[dict] = []
    non_blocking: list[dict] = []
    for finding in findings:
        matched = next(
            (e for e in exceptions if exception_matches(e, args.tool, finding["rule"], finding["subject"])),
            None,
        )
        if matched is not None:
            excepted.append({**finding, "exceptionExpiresOn": matched["expiresOn"]})
            continue
        if args.tool == "gitleaks":
            blocking.append(finding)
        elif args.tool == "semgrep":
            if finding.get("severity", "").upper() == "ERROR":
                blocking.append(finding)
            else:
                non_blocking.append(finding)
        else:
            severity = finding.get("severity", "").lower()
            if severity in block_severities:
                blocking.append(finding)
            else:
                non_blocking.append(finding)

    summary = {
        "tool": args.tool,
        "totalFindings": len(findings),
        "blockingFindings": len(blocking),
        "exceptedFindings": len(excepted),
        "nonBlockingFindings": len(non_blocking),
        "expiredExceptions": 0,
        "blockSeverities": sorted(block_severities) if args.tool == "nuget" else ("error" if args.tool == "semgrep" else "all"),
        "result": "PASS" if not blocking else "FAIL",
        "blocking": blocking,
        "excepted": excepted,
        "nonBlocking": non_blocking,
    }
    print(json.dumps(summary, ensure_ascii=False, indent=2))
    return 0 if not blocking else 1


if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except json.JSONDecodeError as exc:
        fail(f"报告 JSON 解析失败: {exc}")
    except ValueError as exc:
        fail(str(exc))

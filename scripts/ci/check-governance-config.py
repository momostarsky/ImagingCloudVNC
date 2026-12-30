#!/usr/bin/env python3
"""Validate repository governance configuration for the CloudVNA main branch.

Checks that workflow job names match the required status checks in the
declarative branch-protection policy, that the PR template carries all eight
mandatory fields plus the solo-developer self-review declaration, and that
CODEOWNERS declares an owner.
"""

from __future__ import annotations

import argparse
import json
import re
import sys
from pathlib import Path


def read_text(path: Path) -> str:
    return path.read_text(encoding="utf-8")


def load_json(path: Path) -> dict:
    return json.loads(read_text(path))


def collect_workflow_jobs(workflows_dir: Path) -> tuple[list[str], list[dict]]:
    jobs: list[str] = []
    findings: list[dict] = []
    files = sorted(workflows_dir.glob("*.yml")) + sorted(workflows_dir.glob("*.yaml"))
    if not files:
        findings.append({"kind": "workflows", "file": str(workflows_dir), "message": "no workflow files found"})
        return jobs, findings
    for path in files:
        text = read_text(path)
        if "pull_request:" not in text:
            findings.append({"kind": "workflow-trigger", "file": str(path), "message": "missing pull_request trigger"})
        if not re.search(r"branches:\s*(?:\[\s*main\s*\]|(?:\n\s*-\s*main))", text):
            findings.append({"kind": "workflow-trigger", "file": str(path), "message": "missing main branch trigger"})
        lines = text.splitlines()
        try:
            jobs_idx = lines.index("jobs:")
        except ValueError:
            findings.append({"kind": "workflow-jobs", "file": str(path), "message": "missing jobs section"})
            continue
        current_job: str | None = None
        current_name: str | None = None
        for line in lines[jobs_idx + 1 :]:
            if line and not line.startswith(" "):
                break
            job_match = re.match(r"^  ([A-Za-z0-9_-]+):\s*$", line)
            if job_match:
                if current_job is not None:
                    jobs.append(current_name or current_job)
                current_job = job_match.group(1)
                current_name = None
                continue
            name_match = re.match(r"^    name:\s*(\S+)\s*$", line)
            if name_match and current_job is not None:
                current_name = name_match.group(1)
        if current_job is not None:
            jobs.append(current_name or current_job)
    if len(jobs) != len(set(jobs)):
        findings.append({"kind": "workflow-jobs", "file": str(workflows_dir), "message": "duplicate workflow job names"})
    return jobs, findings


def check_policy(policy_path: Path, workflow_jobs: list[str]) -> tuple[dict, list[dict]]:
    findings: list[dict] = []
    try:
        policy = load_json(policy_path)
    except (OSError, json.JSONDecodeError) as exc:
        return {}, [{"kind": "policy", "file": str(policy_path), "message": f"cannot parse policy: {exc}"}]
    status_checks = policy.get("required_status_checks")
    if not isinstance(status_checks, dict):
        findings.append({"kind": "policy", "file": str(policy_path), "message": "required_status_checks must be an object"})
    else:
        if status_checks.get("strict") is not True:
            findings.append({"kind": "policy", "file": str(policy_path), "message": "required_status_checks.strict must be true"})
        contexts = status_checks.get("contexts")
        if not isinstance(contexts, list) or not contexts:
            findings.append({"kind": "policy", "file": str(policy_path), "message": "required_status_checks.contexts must be a non-empty list"})
        else:
            duplicates = sorted({item for item in contexts if contexts.count(item) > 1})
            if duplicates:
                findings.append({"kind": "policy", "file": str(policy_path), "message": f"duplicate required contexts: {duplicates}"})
            missing = sorted(set(workflow_jobs) - set(contexts))
            extra = sorted(set(contexts) - set(workflow_jobs))
            if missing:
                findings.append({"kind": "policy", "file": str(policy_path), "message": f"required checks missing workflow jobs: {missing}"})
            if extra:
                findings.append({"kind": "policy", "file": str(policy_path), "message": f"required checks not backed by workflow jobs: {extra}"})
    expected_flags = {
        "enforce_admins": True,
        "required_linear_history": True,
        "allow_force_pushes": False,
        "allow_deletions": False,
        "required_conversation_resolution": True,
        "lock_branch": False,
    }
    for key, expected in expected_flags.items():
        if policy.get(key) is not expected:
            findings.append({"kind": "policy", "file": str(policy_path), "message": f"{key} must be {expected!r}"})
    if policy.get("restrictions") is not None:
        findings.append({"kind": "policy", "file": str(policy_path), "message": "restrictions must be null for solo developer mode"})
    reviews = policy.get("required_pull_request_reviews")
    if not isinstance(reviews, dict):
        findings.append({"kind": "policy", "file": str(policy_path), "message": "required_pull_request_reviews must require PR mode"})
    else:
        if reviews.get("required_approving_review_count") != 0:
            findings.append({"kind": "policy", "file": str(policy_path), "message": "solo developer mode requires required_approving_review_count=0"})
        if reviews.get("require_code_owner_reviews") is not False:
            findings.append({"kind": "policy", "file": str(policy_path), "message": "solo developer mode requires require_code_owner_reviews=false"})
    return policy, findings


def check_pr_template(template_path: Path) -> tuple[list[str], list[dict]]:
    findings: list[dict] = []
    try:
        text = read_text(template_path)
    except OSError as exc:
        return [], [{"kind": "pr-template", "file": str(template_path), "message": f"cannot read template: {exc}"}]
    required_fields = [
        ("1", "关联任务/缺陷 ID"),
        ("2", "里程碑与门禁状态"),
        ("3", "关联需求/ADR/专项章节与测试用例"),
        ("4", "变更内容与非目标"),
        ("5", "安全与合规自检"),
        ("6", "本地/CI 测试证据"),
        ("7", "数据库迁移说明"),
        ("8", "台账与文档同步"),
    ]
    found: list[str] = []
    for number, label in required_fields:
        heading = f"## {number}. {label}"
        if heading in text:
            found.append(heading)
        else:
            findings.append({"kind": "pr-template", "file": str(template_path), "message": f"missing required field heading: {heading}"})
    required_tokens = [
        "个人开发者自评（无第二评审人）",
        "RLS / `tenant_id`",
        "无 Secret",
        "整文件内存加载",
        "Token 未放入 URL",
        "数据库迁移说明",
        "台账与文档同步",
    ]
    for token in required_tokens:
        if token not in text:
            findings.append({"kind": "pr-template", "file": str(template_path), "message": f"missing required self-check token: {token}"})
    return found, findings


def check_codeowners(path: Path) -> tuple[list[str], list[dict]]:
    findings: list[dict] = []
    try:
        text = read_text(path)
    except OSError as exc:
        return [], [{"kind": "codeowners", "file": str(path), "message": f"cannot read CODEOWNERS: {exc}"}]
    owners = sorted({match for line in text.splitlines() if not line.lstrip().startswith("#") for match in re.findall(r"@[A-Za-z0-9_.-]+", line)})
    if not owners:
        findings.append({"kind": "codeowners", "file": str(path), "message": "no owner declared"})
    return owners, findings


def main() -> int:
    root = Path(__file__).resolve().parents[2]
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--policy", type=Path, default=root / ".github" / "branch-protection.main.json")
    parser.add_argument("--workflows-dir", type=Path, default=root / ".github" / "workflows")
    parser.add_argument("--template", type=Path, default=root / ".github" / "pull_request_template.md")
    parser.add_argument("--codeowners", type=Path, default=root / ".github" / "CODEOWNERS")
    args = parser.parse_args()

    workflow_jobs, workflow_findings = collect_workflow_jobs(args.workflows_dir)
    policy, policy_findings = check_policy(args.policy, workflow_jobs)
    pr_fields, template_findings = check_pr_template(args.template)
    owners, codeowners_findings = check_codeowners(args.codeowners)
    findings = workflow_findings + policy_findings + template_findings + codeowners_findings
    result = {
        "tool": "governance-config-check",
        "workflows": len(list(args.workflows_dir.glob("*.y*ml"))),
        "workflowJobs": len(workflow_jobs),
        "requiredChecks": len((policy.get("required_status_checks") or {}).get("contexts", [])),
        "prTemplateFields": len(pr_fields),
        "codeowners": owners,
        "findings": findings,
        "result": "PASS" if not findings else "FAIL",
    }
    print(json.dumps(result, ensure_ascii=False, indent=2))
    return 0 if not findings else 1


if __name__ == "__main__":
    sys.exit(main())

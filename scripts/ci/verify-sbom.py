#!/usr/bin/env python3
"""校验 CycloneDX/SPDX SBOM 的 NuGet 组件版本与 packages.lock.json 完全一致（TC-SEC-016）。

用法：
  python3 scripts/ci/verify-sbom.py \
    --cyclonedx cyclonedx.json \
    --spdx manifest.spdx.json \
    --lock-root .
"""

import argparse
import json
import sys
from pathlib import Path


def fail(message: str, code: int = 2) -> "NoReturn":
    print(f"SBOM_VERIFY_ERROR: {message}", file=sys.stderr)
    raise SystemExit(code)


def load_json(path: Path) -> dict:
    if not path.is_file():
        fail(f"文件不存在: {path}")
    try:
        return json.loads(path.read_text(encoding="utf-8"))
    except json.JSONDecodeError as exc:
        fail(f"JSON 解析失败 {path}: {exc}")


def load_lock_packages(lock_root: Path) -> set[tuple[str, str]]:
    if not lock_root.is_dir():
        fail(f"锁文件根目录不存在: {lock_root}")
    # 隔离 Spike 工程不进入主解决方案 SBOM，其锁文件仅用于本地/分项复现。
    lock_files = sorted(
        path
        for path in lock_root.rglob("packages.lock.json")
        if not any(part in {".git", "bin", "obj", "spikes"} for part in path.relative_to(lock_root).parts)
    )
    if not lock_files:
        fail(f"未找到 packages.lock.json: {lock_root}")
    packages: set[tuple[str, str]] = set()
    for lock_file in lock_files:
        data = load_json(lock_file)
        for dependencies in data.get("dependencies", {}).values():
            for name, info in dependencies.items():
                resolved = info.get("resolved")
                if resolved is None:
                    continue
                packages.add((str(name).lower(), str(resolved)))
    if not packages:
        fail(f"锁文件中没有外部 NuGet 包: {lock_root}")
    return packages


def compare(expected: set[tuple[str, str]], actual: set[tuple[str, str]], label: str) -> list[str]:
    errors: list[str] = []
    expected_by_name: dict[str, set[str]] = {}
    actual_by_name: dict[str, set[str]] = {}
    for name, version in expected:
        expected_by_name.setdefault(name, set()).add(version)
    for name, version in actual:
        actual_by_name.setdefault(name, set()).add(version)
    for name in sorted(set(expected_by_name) | set(actual_by_name)):
        exp = expected_by_name.get(name, set())
        act = actual_by_name.get(name, set())
        if not act:
            for version in sorted(exp):
                errors.append(f"{label} 缺少包: {name}@{version}")
        elif not exp:
            for version in sorted(act):
                errors.append(f"{label} 多出包: {name}@{version}")
        elif exp != act:
            if len(exp) == 1 and len(act) == 1:
                errors.append(f"{label} 版本不一致: {name}: lock={next(iter(exp))} sbom={next(iter(act))}")
            else:
                errors.append(f"{label} 版本集合不一致: {name}: lock={sorted(exp)} sbom={sorted(act)}")
    return errors


def parse_cyclonedx(path: Path) -> set[tuple[str, str]]:
    document = load_json(path)
    if document.get("bomFormat") != "CycloneDX":
        fail("CycloneDX 报告 bomFormat 不是 CycloneDX")
    if not str(document.get("specVersion", "")).startswith("1."):
        fail("CycloneDX 报告缺少有效 specVersion")
    packages: set[tuple[str, str]] = set()
    for component in document.get("components", []) or []:
        purl = str(component.get("purl", ""))
        name = component.get("name")
        version = component.get("version")
        if purl.startswith("pkg:nuget/") or (name and version and component.get("type") == "library"):
            if not name or not version:
                fail(f"CycloneDX 组件缺少 name/version: {purl}")
            packages.add((str(name).lower(), str(version)))
    if not packages:
        fail("CycloneDX 报告中未找到 NuGet 组件")
    return packages


def parse_spdx(path: Path) -> set[tuple[str, str]]:
    document = load_json(path)
    if not str(document.get("spdxVersion", "")).startswith("SPDX-"):
        fail("SPDX 报告缺少有效 spdxVersion")
    packages: set[tuple[str, str]] = set()
    for package in document.get("packages", []) or []:
        purls = [
            str(ref.get("referenceLocator", ""))
            for ref in package.get("externalRefs", []) or []
            if str(ref.get("referenceType", "")) == "purl"
        ]
        if not any(purl.startswith("pkg:nuget/") for purl in purls):
            continue
        name = package.get("name")
        version = package.get("versionInfo")
        if not name or not version:
            fail(f"SPDX NuGet 包缺少 name/versionInfo: {purls}")
        packages.add((str(name).lower(), str(version)))
    if not packages:
        fail("SPDX 报告中未找到 NuGet 包")
    return packages


def main() -> int:
    parser = argparse.ArgumentParser(description="Verify CycloneDX/SPDX SBOM NuGet components against packages.lock.json.")
    parser.add_argument("--cyclonedx", required=True, type=Path)
    parser.add_argument("--spdx", required=True, type=Path)
    parser.add_argument("--lock-root", default=Path("."), type=Path)
    args = parser.parse_args()

    expected = load_lock_packages(args.lock_root)
    cyclonedx_packages = parse_cyclonedx(args.cyclonedx)
    spdx_packages = parse_spdx(args.spdx)
    findings = compare(expected, cyclonedx_packages, "CycloneDX") + compare(expected, spdx_packages, "SPDX")
    summary = {
        "tool": "sbom-verify",
        "lockPackages": len(expected),
        "cyclonedxPackages": len(cyclonedx_packages),
        "spdxPackages": len(spdx_packages),
        "findings": findings,
        "result": "PASS" if not findings else "FAIL",
    }
    print(json.dumps(summary, ensure_ascii=False, indent=2))
    return 0 if not findings else 1


if __name__ == "__main__":
    raise SystemExit(main())

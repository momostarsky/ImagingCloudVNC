#!/usr/bin/env bash
# 验证 SP0-B spike 隔离边界、AWSSDK.S3 依赖锁定与无密钥入库（CVNA-M0-T08-S01）。
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
SPIKE_DIR="$(cd "${SCRIPT_DIR}/.." && pwd)"
ROOT="$(cd "${SPIKE_DIR}/../.." && pwd)"

python3 - "${ROOT}" <<'PY'
import json
import pathlib
import re
import sys
import xml.etree.ElementTree as ET

root = pathlib.Path(sys.argv[1]).resolve()
spike_dir = root / "spikes" / "sp0-b-s3"
spike_project = spike_dir / "Sp0B.Spike.csproj"
violations: list[str] = []

if not spike_project.is_file():
    violations.append(f"missing spike project: {spike_project.relative_to(root)}")

solution = root / "CloudVNA.sln"
if not solution.is_file():
    violations.append("missing CloudVNA.sln")
else:
    if "spikes" in solution.read_text(encoding="utf-8").lower():
        violations.append("CloudVNA.sln references spikes/")

for path in sorted((root / "src").rglob("*")):
    if not path.is_file() or path.suffix not in {".cs", ".csproj", ".props", ".targets", ".json"}:
        continue
    text = path.read_text(encoding="utf-8", errors="ignore").replace("\\", "/")
    if "spikes/" in text or "CloudVNA.Spike.Sp0B" in text:
        violations.append(f"src references spike: {path.relative_to(root)}")

for project in sorted((root / "src").rglob("*.csproj")):
    try:
        tree = ET.parse(project)
    except ET.ParseError as exc:
        violations.append(f"invalid csproj XML {project.relative_to(root)}: {exc}")
        continue
    for element in tree.iter():
        if "spikes" in element.attrib.get("Include", "").replace("\\", "/").lower():
            violations.append(f"src project Include references spikes: {project.relative_to(root)}")

secret_patterns = [
    re.compile(r"AKIA[0-9A-Z]{16}"),
    re.compile(r"(?i)aws_secret_access_key\s*[=:]\s*['\"][^'\"]{8,}['\"]"),
    re.compile(r"(?i)(access_key|secret_key|password)\s*[=:]\s*['\"](?!\$\{|\[redacted\]|env|redacted)[^'\"]{8,}['\"]"),
]
secret_hits: list[str] = []
for path in sorted(spike_dir.rglob("*")):
    if not path.is_file() or any(part in {"bin", "obj"} for part in path.parts):
        continue
    rel = path.relative_to(root).as_posix()
    if path.name == ".env" or path.suffix in {".pem", ".key", ".p12", ".pfx"}:
        secret_hits.append(f"forbidden credential file: {rel}")
        continue
    if path.suffix not in {".cs", ".csproj", ".json", ".sh", ".md", ".props", ".targets"}:
        continue
    text = path.read_text(encoding="utf-8", errors="ignore")
    for lineno, line in enumerate(text.splitlines(), 1):
        if "$" in line:
            continue
        for pattern in secret_patterns:
            if pattern.search(line):
                secret_hits.append(f"credential pattern match in {rel}:{lineno}")

if violations:
    print("SP0B_ISOLATION=FAIL")
    for item in violations:
        print(f" - {item}")
    raise SystemExit(1)
if secret_hits:
    print("SP0B_SECRET_SCAN=FAIL")
    for item in secret_hits:
        print(f" - {item}")
    raise SystemExit(1)

props = ET.parse(root / "Directory.Packages.props")
expected_version = None
for element in props.iter():
    if element.tag.endswith("PackageVersion") and element.attrib.get("Include") == "AWSSDK.S3":
        expected_version = element.attrib.get("Version")
if not expected_version:
    raise SystemExit("SP0B_DEPENDENCY=FAIL AWSSDK.S3 version missing in Directory.Packages.props")

project_tree = ET.parse(spike_project)
package_refs = [
    element
    for element in project_tree.iter()
    if element.tag.endswith("PackageReference") and element.attrib.get("Include") == "AWSSDK.S3"
]
if len(package_refs) != 1:
    raise SystemExit(f"SP0B_DEPENDENCY=FAIL expected single AWSSDK.S3 PackageReference, got {len(package_refs)}")
if package_refs[0].attrib.get("Version"):
    raise SystemExit("SP0B_DEPENDENCY=FAIL AWSSDK.S3 PackageReference must not override central Version")

lock_file = spike_dir / "packages.lock.json"
if not lock_file.is_file():
    raise SystemExit("SP0B_DEPENDENCY=FAIL packages.lock.json missing for spike project")
lock = json.loads(lock_file.read_text(encoding="utf-8"))
resolved: set[str] = set()
for framework_deps in lock.get("dependencies", {}).values():
    entry = framework_deps.get("AWSSDK.S3")
    if entry and entry.get("resolved"):
        resolved.add(str(entry["resolved"]))
if resolved != {expected_version}:
    raise SystemExit(
        f"SP0B_DEPENDENCY=FAIL lock resolved={sorted(resolved)} expected={expected_version}"
    )

print("SP0B_ISOLATION=PASS solution_has_spike=false src_references_spike=0")
print("SP0B_SECRET_SCAN=PASS committed_credentials=0 forbidden_credential_files=0")
print(
    "SP0B_DEPENDENCY=PASS "
    f"package=AWSSDK.S3 version={expected_version} central_management=true lock_file=spikes/sp0-b-s3/packages.lock.json"
)
PY

dotnet restore "${SPIKE_DIR}/Sp0B.Spike.csproj" --locked-mode --nologo --verbosity minimal
echo "SP0B_LOCKED_RESTORE=PASS"
dotnet build "${SPIKE_DIR}/Sp0B.Spike.csproj" --no-restore --nologo --verbosity minimal -warnaserror
echo "SP0B_BUILD=PASS warnings=0 errors=0"

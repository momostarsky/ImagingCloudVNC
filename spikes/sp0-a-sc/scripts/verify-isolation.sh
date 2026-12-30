#!/usr/bin/env bash
# 验证 SP0-A spike 隔离边界与 fo-dicom 依赖锁定（CVNA-M0-T07-S01）。
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
SPIKE_DIR="$(cd "${SCRIPT_DIR}/.." && pwd)"
ROOT="$(cd "${SPIKE_DIR}/../.." && pwd)"

python3 - "${ROOT}" <<'PY'
import json
import pathlib
import sys
import xml.etree.ElementTree as ET

root = pathlib.Path(sys.argv[1]).resolve()
spike_project = root / "spikes" / "sp0-a-sc" / "Sp0A.Spike.csproj"
violations: list[str] = []

if not spike_project.is_file():
    violations.append(f"missing spike project: {spike_project.relative_to(root)}")

solution = root / "CloudVNA.sln"
if not solution.is_file():
    violations.append("missing CloudVNA.sln")
else:
    solution_text = solution.read_text(encoding="utf-8")
    if "spikes" in solution_text.lower():
        violations.append("CloudVNA.sln references spikes/")

src_root = root / "src"
for path in sorted(src_root.rglob("*")):
    if not path.is_file() or path.suffix not in {".cs", ".csproj", ".props", ".targets", ".json"}:
        continue
    text = path.read_text(encoding="utf-8", errors="ignore")
    normalized = text.replace("\\", "/")
    if "spikes/" in normalized or "CloudVNA.Spike.Sp0A" in normalized:
        violations.append(f"src references spike: {path.relative_to(root)}")

for project in sorted(src_root.rglob("*.csproj")):
    try:
        tree = ET.parse(project)
    except ET.ParseError as exc:
        violations.append(f"invalid csproj XML {project.relative_to(root)}: {exc}")
        continue
    for element in tree.iter():
        include = element.attrib.get("Include", "")
        if "spikes" in include.replace("\\", "/").lower():
            violations.append(f"src project Include references spikes: {project.relative_to(root)} -> {include}")

if violations:
    print("SP0A_ISOLATION=FAIL")
    for item in violations:
        print(f" - {item}")
    raise SystemExit(1)

props = ET.parse(root / "Directory.Packages.props")
expected_version = None
for element in props.iter():
    if element.tag.endswith("PackageVersion") and element.attrib.get("Include") == "fo-dicom":
        expected_version = element.attrib.get("Version")
if not expected_version:
    raise SystemExit("SP0A_DEPENDENCY=FAIL fo-dicom version missing in Directory.Packages.props")

project_tree = ET.parse(spike_project)
package_refs = [
    element
    for element in project_tree.iter()
    if element.tag.endswith("PackageReference") and element.attrib.get("Include") == "fo-dicom"
]
if len(package_refs) != 1:
    raise SystemExit(f"SP0A_DEPENDENCY=FAIL expected single fo-dicom PackageReference, got {len(package_refs)}")
if package_refs[0].attrib.get("Version"):
    raise SystemExit("SP0A_DEPENDENCY=FAIL fo-dicom PackageReference must not override central Version")

lock_file = spike_project.parent / "packages.lock.json"
if not lock_file.is_file():
    raise SystemExit("SP0A_DEPENDENCY=FAIL packages.lock.json missing for spike project")
lock = json.loads(lock_file.read_text(encoding="utf-8"))
resolved: set[str] = set()
for framework_deps in lock.get("dependencies", {}).values():
    entry = framework_deps.get("fo-dicom")
    if entry and entry.get("resolved"):
        resolved.add(str(entry["resolved"]))
if resolved != {expected_version}:
    raise SystemExit(
        f"SP0A_DEPENDENCY=FAIL lock resolved={sorted(resolved)} expected={expected_version}"
    )

print("SP0A_ISOLATION=PASS solution_has_spike=false src_references_spike=0")
print(
    "SP0A_DEPENDENCY=PASS "
    f"package=fo-dicom version={expected_version} central_management=true lock_file=spikes/sp0-a-sc/packages.lock.json"
)
PY

dotnet restore "${SPIKE_DIR}/Sp0A.Spike.csproj" --locked-mode --nologo --verbosity minimal
echo "SP0A_LOCKED_RESTORE=PASS"

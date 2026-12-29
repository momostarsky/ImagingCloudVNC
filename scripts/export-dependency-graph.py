#!/usr/bin/env python3
"""导出 CloudVNA 项目依赖图（JSON + Mermaid），并校验无环与项目完整性。"""

from __future__ import annotations

import argparse
import heapq
import json
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

BASELINE = "CVNA-ARCH-1.2.1"
MODULE_NAMES = [
    "Tenancy",
    "Identity",
    "Gateways",
    "Storage",
    "Ingestion",
    "DicomMetadata",
    "StorageCommitment",
    "Manifest",
    "DicomWeb",
    "DicomQueryRetrieve",
    "ResearchExport",
    "Lifecycle",
    "Audit",
    "BuildingBlocks",
]
LAYERS = ["Domain", "Contracts", "Application", "Infrastructure"]
HOST_NAMES = [
    "CloudVNA.ApiHost",
    "CloudVNA.IngestionHost",
    "CloudVNA.DicomWebHost",
    "CloudVNA.DimseHost",
    "CloudVNA.WorkerHost",
]


def find_repo_root() -> Path:
    for candidate in Path(__file__).resolve().parents:
        if (candidate / "CloudVNA.sln").is_file():
            return candidate
    raise SystemExit("无法定位仓库根目录（缺少 CloudVNA.sln）")


def read_project_references(project_file: Path) -> list[str]:
    root = ET.parse(project_file).getroot()
    references: list[str] = []
    for element in root.iter("ProjectReference"):
        include = (element.attrib.get("Include") or "").strip()
        if not include:
            continue
        target = (project_file.parent / include.replace("\\", "/")).resolve()
        if not target.is_file():
            raise SystemExit(f"引用的项目不存在：{project_file} -> {include}")
        references.append(target.stem)
    if len(references) != len(set(references)):
        raise SystemExit(f"存在重复 ProjectReference：{project_file}")
    return sorted(references)


def parse_module_project(name: str) -> tuple[str, str] | None:
    prefix = "CloudVNA.Modules."
    if not name.startswith(prefix):
        return None
    parts = name[len(prefix):].split(".")
    if len(parts) != 2 or parts[0] not in MODULE_NAMES or parts[1] not in LAYERS:
        return None
    return parts[0], parts[1]


def collect_nodes(repo_root: Path) -> dict[str, dict]:
    nodes: dict[str, dict] = {}
    modules_root = repo_root / "src" / "modules"
    hosts_root = repo_root / "src" / "hosts"

    actual_modules = sorted(path.name for path in modules_root.iterdir() if path.is_dir())
    if actual_modules != sorted(MODULE_NAMES):
        raise SystemExit(f"模块目录集合不符合基线：{actual_modules}")

    for module in MODULE_NAMES:
        expected_layers = set(LAYERS)
        module_dir = modules_root / module
        for project_dir in sorted(path for path in module_dir.iterdir() if path.is_dir()):
            project_files = sorted(project_dir.glob("*.csproj"))
            if len(project_files) != 1:
                raise SystemExit(f"每个层项目目录应恰好包含 1 个 .csproj：{project_dir}")
            project_file = project_files[0]
            parsed = parse_module_project(project_file.stem)
            if parsed is None or parsed[0] != module:
                raise SystemExit(f"模块项目命名不符合规范：{project_file}")
            layer = parsed[1]
            expected_layers.discard(layer)
            nodes[project_file.stem] = {
                "name": project_file.stem,
                "kind": "Module",
                "module": module,
                "layer": layer,
                "projectPath": project_file.relative_to(repo_root).as_posix(),
                "projectReferences": read_project_references(project_file),
            }
        if expected_layers:
            raise SystemExit(f"模块 {module} 缺少层项目：{sorted(expected_layers)}")

    actual_host_dirs = sorted(path.name for path in hosts_root.iterdir() if path.is_dir())
    if actual_host_dirs != sorted(HOST_NAMES):
        raise SystemExit(f"Host 目录集合不符合基线：{actual_host_dirs}")
    for host_name in HOST_NAMES:
        project_file = hosts_root / host_name / f"{host_name}.csproj"
        if not project_file.is_file():
            raise SystemExit(f"缺少 Host 项目：{project_file}")
        nodes[host_name] = {
            "name": host_name,
            "kind": "Host",
            "module": None,
            "layer": None,
            "projectPath": project_file.relative_to(repo_root).as_posix(),
            "projectReferences": read_project_references(project_file),
        }

    for node in nodes.values():
        for reference in node["projectReferences"]:
            if reference not in nodes:
                raise SystemExit(f"引用了未纳入依赖图的项目：{node['name']} -> {reference}")
    return dict(sorted(nodes.items()))


def build_edges(nodes: dict[str, dict]) -> list[dict]:
    edges = []
    for source_name, node in sorted(nodes.items()):
        for target_name in node["projectReferences"]:
            target = nodes[target_name]
            edges.append(
                {
                    "from": source_name,
                    "to": target_name,
                    "fromKind": node["kind"],
                    "toKind": target["kind"],
                    "category": "host-composition"
                    if node["kind"] == "Host"
                    else "layer-dependency",
                }
            )
    return edges


def topological_check(nodes: dict[str, dict], edges: list[dict]) -> tuple[bool, list[str], list[str]]:
    indegree = {name: 0 for name in nodes}
    dependents: dict[str, list[str]] = {name: [] for name in nodes}
    for edge in edges:
        dependents[edge["to"]].append(edge["from"])
        indegree[edge["from"]] += 1
    heap = [name for name, value in indegree.items() if value == 0]
    heapq.heapify(heap)
    order: list[str] = []
    while heap:
        current = heapq.heappop(heap)
        order.append(current)
        for dependent in sorted(dependents[current]):
            indegree[dependent] -= 1
            if indegree[dependent] == 0:
                heapq.heappush(heap, dependent)
    cycles = sorted(name for name, value in indegree.items() if value > 0)
    return len(order) == len(nodes), order, cycles


def build_summary(nodes: dict[str, dict], edges: list[dict], acyclic: bool) -> dict:
    module_nodes = [node for node in nodes.values() if node["kind"] == "Module"]
    host_nodes = [node for node in nodes.values() if node["kind"] == "Host"]
    by_source_layer = {layer: 0 for layer in ["Host", *LAYERS]}
    cross_module_edges = []
    shared_kernel_edges = []
    forbidden_private_layer_edges = []
    for edge in edges:
        source = nodes[edge["from"]]
        target = nodes[edge["to"]]
        by_source_layer[source["layer"] or "Host"] += 1
        if source["kind"] == "Module" and target["kind"] == "Module" and source["module"] != target["module"]:
            cross_module_edges.append(edge)
            if target["module"] == "BuildingBlocks":
                shared_kernel_edges.append(edge)
                if target["layer"] == "Infrastructure":
                    forbidden_private_layer_edges.append(edge)
            elif target["layer"] in {"Domain", "Infrastructure"}:
                forbidden_private_layer_edges.append(edge)
    return {
        "totalProjects": len(nodes),
        "hostProjects": len(host_nodes),
        "moduleProjects": len(module_nodes),
        "modules": len(MODULE_NAMES),
        "layersPerModule": len(LAYERS),
        "hostReferenceEdges": sum(1 for edge in edges if edge["category"] == "host-composition"),
        "moduleReferenceEdges": sum(1 for edge in edges if edge["category"] == "layer-dependency"),
        "totalEdges": len(edges),
        "edgesBySourceLayer": by_source_layer,
        "crossModuleEdges": len(cross_module_edges),
        "sharedKernelEdges": len(shared_kernel_edges),
        "forbiddenCrossModulePrivateLayerEdges": len(forbidden_private_layer_edges),
        "acyclic": acyclic,
    }


def render_mermaid(nodes: dict[str, dict], edges: list[dict]) -> str:
    def node_id(name: str) -> str:
        return name.replace(".", "_")

    lines = ["flowchart LR", '  subgraph hosts["Hosts (5)"]']
    for host in HOST_NAMES:
        lines.append(f'    {node_id(host)}["{host}"]')
    lines.append("  end")
    lines.append('  subgraph modules["Modules (14 x 4 layers)"]')
    for module in sorted(MODULE_NAMES):
        lines.append(f'    subgraph module_{module}["{module}"]')
        for layer in LAYERS:
            name = f"CloudVNA.Modules.{module}.{layer}"
            lines.append(f'      {node_id(name)}["{module}.{layer}"]')
        lines.append("    end")
    lines.append("  end")
    for edge in edges:
        lines.append(f"  {node_id(edge['from'])} --> {node_id(edge['to'])}")
    return "\n".join(lines) + "\n"


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output-dir", default="docs/verification/artifacts/m0")
    args = parser.parse_args()

    repo_root = find_repo_root()
    output_dir = Path(args.output_dir)
    if not output_dir.is_absolute():
        output_dir = repo_root / output_dir
    output_dir.mkdir(parents=True, exist_ok=True)

    nodes = collect_nodes(repo_root)
    edges = build_edges(nodes)
    acyclic, order, cycles = topological_check(nodes, edges)
    summary = build_summary(nodes, edges, acyclic)
    graph = {
        "schemaVersion": "1.0",
        "kind": "cloudvna-project-dependency-graph",
        "baseline": BASELINE,
        "nodes": list(nodes.values()),
        "edges": edges,
        "summary": summary,
        "cycleCheck": {
            "acyclic": acyclic,
            "cycles": cycles,
            "topologicalOrder": order,
        },
    }
    json_path = output_dir / "dependency-graph.json"
    mermaid_path = output_dir / "dependency-graph.mmd"
    json_path.write_text(json.dumps(graph, ensure_ascii=False, indent=2) + "\n", encoding="utf-8", newline="\n")
    mermaid_path.write_text(render_mermaid(nodes, edges), encoding="utf-8", newline="\n")

    print(
        "dependency-graph: "
        f"nodes={summary['totalProjects']} edges={summary['totalEdges']} "
        f"(host={summary['hostReferenceEdges']} module={summary['moduleReferenceEdges']}) "
        f"acyclic={str(acyclic).lower()} cycles={len(cycles)} topoOrder={len(order)}"
    )
    print(f"json: {json_path.relative_to(repo_root).as_posix()}")
    print(f"mermaid: {mermaid_path.relative_to(repo_root).as_posix()}")
    if not acyclic:
        print(f"检测到依赖环：{cycles}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    raise SystemExit(main())

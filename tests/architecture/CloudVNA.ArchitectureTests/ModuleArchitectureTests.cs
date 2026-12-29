using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Xunit;

namespace CloudVNA.ArchitectureTests;

public sealed class ModuleArchitectureTests
{
    [Fact]
    public void Graph_contains_exactly_14_modules_with_four_layers_and_five_hosts()
    {
        var graph = ProjectGraph.Load();
        var moduleProjects = graph.Values.Where(node => node.Module is not null).ToArray();
        var expectedLayerCount = ArchitecturePolicy.ModuleNames.Length * ArchitecturePolicy.Layers.Length;
        Assert.Equal(expectedLayerCount, moduleProjects.Length);

        foreach (var module in ArchitecturePolicy.ModuleNames)
        {
            var actualLayers = moduleProjects
                .Where(node => string.Equals(node.Module, module, StringComparison.Ordinal))
                .Select(node => node.Layer!)
                .OrderBy(layer => layer, StringComparer.Ordinal)
                .ToArray();
            var expectedLayers = ArchitecturePolicy.Layers.OrderBy(layer => layer, StringComparer.Ordinal).ToArray();
            Assert.Equal(expectedLayers, actualLayers);
        }

        var actualHosts = graph.Values
            .Where(node => node.IsHost)
            .Select(node => node.Name)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();
        var expectedHosts = ArchitecturePolicy.HostNames.OrderBy(name => name, StringComparer.Ordinal).ToArray();
        Assert.Equal(expectedHosts, actualHosts);
    }

    [Fact]
    public void Module_project_references_follow_dependency_rules()
    {
        var graph = ProjectGraph.Load();
        var violations = new List<string>();
        foreach (var node in graph.Values.Where(node => node.Module is not null))
        {
            foreach (var reference in node.ProjectReferences)
            {
                violations.AddRange(ArchitecturePolicy.EvaluateReference(node.Name, reference));
            }
        }

        Assert.Empty(violations);
    }

    [Fact]
    public void Whole_source_graph_is_acyclic()
    {
        var graph = ProjectGraph.Load();
        var indegree = graph.Keys.ToDictionary(name => name, _ => 0, StringComparer.Ordinal);
        var dependents = graph.Keys.ToDictionary(name => name, _ => new List<string>(), StringComparer.Ordinal);

        foreach (var node in graph.Values)
        {
            foreach (var reference in node.ProjectReferences)
            {
                if (!graph.ContainsKey(reference))
                {
                    continue;
                }

                dependents[reference].Add(node.Name);
                indegree[node.Name]++;
            }
        }

        var queue = new Queue<string>(indegree.Where(pair => pair.Value == 0).Select(pair => pair.Key));
        var visited = 0;
        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            visited++;
            foreach (var dependent in dependents[current])
            {
                indegree[dependent]--;
                if (indegree[dependent] == 0)
                {
                    queue.Enqueue(dependent);
                }
            }
        }

        Assert.Equal(graph.Count, visited);
    }

    [Fact]
    public void Domain_and_Contracts_have_no_forbidden_framework_dependencies()
    {
        var graph = ProjectGraph.Load();
        var violations = new List<string>();
        foreach (var node in graph.Values.Where(node => node.Module is not null))
        {
            if (node.Layer == "Domain")
            {
                violations.AddRange(node.PackageReferences.Select(package => $"Domain 禁止 PackageReference：{node.Name} -> {package}"));
                violations.AddRange(node.FrameworkReferences.Select(framework => $"Domain 禁止 FrameworkReference：{node.Name} -> {framework}"));
            }

            if (node.Layer == "Contracts")
            {
                violations.AddRange(node.FrameworkReferences.Select(framework => $"Contracts 禁止 FrameworkReference：{node.Name} -> {framework}"));
                foreach (var package in node.PackageReferences)
                {
                    if (ArchitecturePolicy.ForbiddenFrameworkPrefixes.Any(prefix => package.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
                    {
                        violations.Add($"Contracts 禁止框架包：{node.Name} -> {package}");
                    }
                }
            }
        }

        Assert.Empty(violations);
    }

    [Fact]
    public void Domain_assemblies_do_not_reference_forbidden_framework_assemblies()
    {
        var domainAssemblies = Directory.GetFiles(AppContext.BaseDirectory, "CloudVNA.Modules.*.Domain.dll")
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(ArchitecturePolicy.ModuleNames.Length, domainAssemblies.Length);

        var violations = new List<string>();
        foreach (var assemblyPath in domainAssemblies)
        {
            var projectName = Path.GetFileNameWithoutExtension(assemblyPath);
            using var stream = File.OpenRead(assemblyPath);
            using var peReader = new PEReader(stream);
            var metadataReader = peReader.GetMetadataReader();
            var references = new List<string>();
            foreach (var handle in metadataReader.AssemblyReferences)
            {
                var reference = metadataReader.GetAssemblyReference(handle);
                references.Add(metadataReader.GetString(reference.Name));
            }

            violations.AddRange(ArchitecturePolicy.EvaluateAssemblyReferences(projectName, references));
        }

        Assert.Empty(violations);
    }

    [Fact]
    public void Repository_sources_have_no_cross_module_private_table_access()
    {
        Assert.Empty(SourceTableAccessRule.ScanRepositorySources());
    }
}

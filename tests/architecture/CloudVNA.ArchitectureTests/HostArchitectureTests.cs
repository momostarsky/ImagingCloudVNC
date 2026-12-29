using Xunit;

namespace CloudVNA.ArchitectureTests;

public sealed class HostArchitectureTests
{
    [Fact]
    public void Host_project_references_only_target_module_application_and_contracts()
    {
        var graph = ProjectGraph.Load();
        var violations = new List<string>();
        foreach (var host in graph.Values.Where(node => node.IsHost))
        {
            foreach (var reference in host.ProjectReferences)
            {
                violations.AddRange(ArchitecturePolicy.EvaluateReference(host.Name, reference));
            }
        }

        Assert.Empty(violations);
    }

    [Fact]
    public void Hosts_match_documented_composition_root_mapping()
    {
        var graph = ProjectGraph.Load();
        foreach (var (hostName, expectedModules) in ArchitecturePolicy.HostModuleMap)
        {
            var host = graph[hostName];
            var moduleReferences = host.ProjectReferences
                .Where(reference => reference.StartsWith(ArchitecturePolicy.ModulePrefix, StringComparison.Ordinal))
                .ToArray();

            var actualModules = moduleReferences
                .Select(reference =>
                {
                    if (!ArchitecturePolicy.TryParseModuleProject(reference, out var module, out _))
                    {
                        throw new InvalidOperationException($"无法解析模块项目：{reference}");
                    }

                    return module;
                })
                .Distinct(StringComparer.Ordinal)
                .OrderBy(module => module, StringComparer.Ordinal)
                .ToArray();
            var expectedOrdered = expectedModules.OrderBy(module => module, StringComparer.Ordinal).ToArray();

            Assert.Equal(expectedOrdered, actualModules);
            Assert.Equal(expectedModules.Length * 2, moduleReferences.Length);
            foreach (var module in expectedModules)
            {
                Assert.Contains($"CloudVNA.Modules.{module}.Application", moduleReferences);
                Assert.Contains($"CloudVNA.Modules.{module}.Contracts", moduleReferences);
            }
        }
    }
}

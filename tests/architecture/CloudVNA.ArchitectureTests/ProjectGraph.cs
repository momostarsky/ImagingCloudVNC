using System.Xml.Linq;

namespace CloudVNA.ArchitectureTests;

internal sealed record ProjectNode(
    string Name,
    string FilePath,
    string? Module,
    string? Layer,
    bool IsHost,
    IReadOnlyList<string> ProjectReferences,
    IReadOnlyList<string> PackageReferences,
    IReadOnlyList<string> FrameworkReferences);

internal static class ProjectGraph
{
    public static IReadOnlyDictionary<string, ProjectNode> Load()
    {
        var nodes = new Dictionary<string, ProjectNode>(StringComparer.Ordinal);

        foreach (var moduleDirectory in Directory.EnumerateDirectories(RepoLayout.ModulesRoot).OrderBy(path => path, StringComparer.Ordinal))
        {
            var moduleName = Path.GetFileName(moduleDirectory);
            foreach (var projectDirectory in Directory.EnumerateDirectories(moduleDirectory).OrderBy(path => path, StringComparer.Ordinal))
            {
                foreach (var projectFile in Directory.EnumerateFiles(projectDirectory, "*.csproj").OrderBy(path => path, StringComparer.Ordinal))
                {
                    var projectName = Path.GetFileNameWithoutExtension(projectFile);
                    var parsed = ArchitecturePolicy.TryParseModuleProject(projectName, out var module, out var layer);
                    if (!parsed || !string.Equals(module, moduleName, StringComparison.Ordinal))
                    {
                        throw new InvalidOperationException($"模块项目命名不符合 CloudVNA.Modules.<Module>.<Layer>：{projectFile}");
                    }

                    AddNode(nodes, ReadNode(projectFile, projectName, module, layer, isHost: false));
                }
            }
        }

        foreach (var hostDirectory in Directory.EnumerateDirectories(RepoLayout.HostsRoot).OrderBy(path => path, StringComparer.Ordinal))
        {
            foreach (var projectFile in Directory.EnumerateFiles(hostDirectory, "*.csproj").OrderBy(path => path, StringComparer.Ordinal))
            {
                var projectName = Path.GetFileNameWithoutExtension(projectFile);
                AddNode(nodes, ReadNode(projectFile, projectName, module: null, layer: null, isHost: true));
            }
        }

        return nodes;
    }

    private static void AddNode(Dictionary<string, ProjectNode> nodes, ProjectNode node)
    {
        if (!nodes.TryAdd(node.Name, node))
        {
            throw new InvalidOperationException($"发现重复项目名：{node.Name}");
        }
    }

    private static ProjectNode ReadNode(string projectFile, string projectName, string? module, string? layer, bool isHost)
    {
        var document = XDocument.Load(projectFile);
        var projectDirectory = Path.GetDirectoryName(projectFile)
            ?? throw new InvalidOperationException($"无法确定项目目录：{projectFile}");

        var projectReferences = ReadReferences(document, "ProjectReference", "Include", projectDirectory, projectFile);
        var packageReferences = ReadReferences(document, "PackageReference", "Include", baseDirectory: null, projectFile);
        var frameworkReferences = ReadReferences(document, "FrameworkReference", "Include", baseDirectory: null, projectFile);

        return new ProjectNode(
            projectName,
            projectFile,
            module,
            layer,
            isHost,
            projectReferences,
            packageReferences,
            frameworkReferences);
    }

    private static IReadOnlyList<string> ReadReferences(
        XDocument document,
        string elementName,
        string attributeName,
        string? baseDirectory,
        string projectFile)
    {
        var references = new List<string>();
        foreach (var element in document.Descendants(elementName))
        {
            var rawValue = element.Attribute(attributeName)?.Value;
            if (string.IsNullOrWhiteSpace(rawValue))
            {
                continue;
            }

            if (baseDirectory is null)
            {
                references.Add(rawValue.Trim());
                continue;
            }

            var normalized = rawValue.Replace('\\', Path.DirectorySeparatorChar);
            var fullPath = Path.GetFullPath(Path.Combine(baseDirectory, normalized));
            if (!File.Exists(fullPath))
            {
                throw new InvalidOperationException($"引用的项目文件不存在：{projectFile} -> {fullPath}");
            }

            references.Add(Path.GetFileNameWithoutExtension(fullPath));
        }

        return references;
    }
}

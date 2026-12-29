using System.Text.RegularExpressions;

namespace CloudVNA.ArchitectureTests;

internal static partial class SourceTableAccessRule
{
    [GeneratedRegex(@"/\*.*?\*/", RegexOptions.Singleline)]
    private static partial Regex BlockCommentPattern();

    [GeneratedRegex(@"//[^\r\n]*", RegexOptions.Multiline)]
    private static partial Regex LineCommentPattern();

    [GeneratedRegex(@"CloudVNA\.Modules\.(?<module>[A-Za-z0-9_]+)\.(?<layer>Domain|Infrastructure)\b")]
    private static partial Regex QualifiedPrivateLayerPattern();

    [GeneratedRegex(@"(?i)\b(?:FROM|JOIN|INTO|UPDATE|DELETE\s+FROM|TRUNCATE(?:\s+TABLE)?|TABLE)\s+[\[\]""]?(?<schema>[a-z_][a-z0-9_]*)[\]""]?\s*\.")]
    private static partial Regex SqlSchemaPattern();

    [GeneratedRegex(@"(?i)ToTable\s*\(\s*""[^""]+""\s*,\s*""(?<schema>[a-z_][a-z0-9_]*)""")]
    private static partial Regex EfToTableSchemaPattern();

    public static IReadOnlyList<string> Evaluate(string module, string sourceText)
    {
        var findings = new HashSet<string>(StringComparer.Ordinal);
        var code = LineCommentPattern().Replace(BlockCommentPattern().Replace(sourceText, " "), " ");

        foreach (Match match in QualifiedPrivateLayerPattern().Matches(code))
        {
            var referencedModule = match.Groups["module"].Value;
            if (!string.Equals(referencedModule, module, StringComparison.Ordinal)
                && !string.Equals(referencedModule, ArchitecturePolicy.SharedKernelModule, StringComparison.Ordinal))
            {
                findings.Add($"{module} 源码不得访问其他模块私有层：{match.Value}");
            }
        }

        foreach (Match match in SqlSchemaPattern().Matches(code))
        {
            var schema = match.Groups["schema"].Value;
            var owner = ArchitecturePolicy.ModuleSchemaMap
                .Where(pair => string.Equals(pair.Value, schema, StringComparison.OrdinalIgnoreCase))
                .Select(pair => pair.Key)
                .FirstOrDefault();
            if (owner is not null && !string.Equals(owner, module, StringComparison.Ordinal))
            {
                findings.Add($"{module} 源码不得直写其他模块 schema：{schema}");
            }
        }

        foreach (Match match in EfToTableSchemaPattern().Matches(code))
        {
            var schema = match.Groups["schema"].Value;
            var owner = ArchitecturePolicy.ModuleSchemaMap
                .Where(pair => string.Equals(pair.Value, schema, StringComparison.OrdinalIgnoreCase))
                .Select(pair => pair.Key)
                .FirstOrDefault();
            if (owner is not null && !string.Equals(owner, module, StringComparison.Ordinal))
            {
                findings.Add($"{module} 源码不得通过 EF ToTable 映射其他模块 schema：{schema}");
            }
        }

        return findings.OrderBy(item => item, StringComparer.Ordinal).ToArray();
    }

    public static IReadOnlyList<string> ScanRepositorySources()
    {
        var findings = new List<string>();
        foreach (var module in ArchitecturePolicy.ModuleNames)
        {
            var moduleDirectory = Path.Combine(RepoLayout.ModulesRoot, module);
            foreach (var sourceFile in Directory.EnumerateFiles(moduleDirectory, "*.cs", SearchOption.AllDirectories))
            {
                var normalizedPath = sourceFile.Replace('\\', '/');
                if (normalizedPath.Contains("/obj/", StringComparison.Ordinal)
                    || normalizedPath.Contains("/bin/", StringComparison.Ordinal))
                {
                    continue;
                }

                var relativePath = Path.GetRelativePath(RepoLayout.Root, sourceFile).Replace('\\', '/');
                foreach (var violation in Evaluate(module, File.ReadAllText(sourceFile)))
                {
                    findings.Add($"{relativePath}: {violation}");
                }
            }
        }

        return findings;
    }
}

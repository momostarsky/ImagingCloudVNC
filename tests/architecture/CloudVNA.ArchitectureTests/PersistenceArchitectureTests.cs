using System.Text.RegularExpressions;
using Xunit;

namespace CloudVNA.ArchitectureTests;

public sealed class PersistenceArchitectureTests
{
    private const string ExpectedDbContextPath = "src/infrastructure/CloudVNA.Infrastructure/Persistence/CloudVnaDbContext.cs";

    [Fact]
    public void Repository_has_exactly_one_DbContext_entry_point()
    {
        var declarations = FindDbContextDeclarations(Path.Combine(RepoLayout.Root, "src"));

        Assert.Single(declarations);
        Assert.Equal("CloudVnaDbContext", declarations[0].Name);
        Assert.Equal(ExpectedDbContextPath, declarations[0].RelativePath);
    }

    [Fact]
    public void DbContext_rule_detects_additional_DbContext_declarations()
    {
        var source = """
            public sealed class CloudVnaDbContext : DbContext { }
            public sealed class RogueDbContext : Microsoft.EntityFrameworkCore.DbContext { }
            """;

        var declarations = DbContextRule.FindDeclarations(source);

        Assert.Equal(new[] { "CloudVnaDbContext", "RogueDbContext" }, declarations);
    }

    private static IReadOnlyList<DbContextDeclaration> FindDbContextDeclarations(string directory)
    {
        var result = new List<DbContextDeclaration>();
        foreach (var file in Directory.EnumerateFiles(directory, "*.cs", SearchOption.AllDirectories))
        {
            var relativePath = Path.GetRelativePath(RepoLayout.Root, file).Replace('\\', '/');
            if (relativePath.Contains("/obj/", StringComparison.Ordinal) ||
                relativePath.Contains("/bin/", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var name in DbContextRule.FindDeclarations(File.ReadAllText(file)))
            {
                result.Add(new DbContextDeclaration(name, relativePath));
            }
        }

        return result;
    }

    private sealed record DbContextDeclaration(string Name, string RelativePath);
}

internal static class DbContextRule
{
    private static readonly Regex ClassDeclarationPattern = new(
        @"\bclass\s+(?<name>[A-Za-z_][A-Za-z0-9_]*)\s*:\s*(?<bases>[^{\r\n]+)",
        RegexOptions.Compiled);

    private static readonly Regex DbContextBasePattern = new(
        @"(?:^|[,\s])(?:global::)?(?:[A-Za-z_][A-Za-z0-9_]*\.)*DbContext\b",
        RegexOptions.Compiled);

    public static IReadOnlyList<string> FindDeclarations(string source)
    {
        var declarations = new List<string>();
        foreach (Match match in ClassDeclarationPattern.Matches(source))
        {
            if (DbContextBasePattern.IsMatch(match.Groups["bases"].Value))
            {
                declarations.Add(match.Groups["name"].Value);
            }
        }

        return declarations;
    }
}

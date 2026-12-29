using System.Text.RegularExpressions;

namespace CloudVNA.RlsPrimitiveTests;

/// <summary>
/// TC-MT-005 代码扫描：检出生产源码（src/）中会话级设置 app.tenant_id 的调用
/// （非 LOCAL 的 SET 或 set_config(..., false)）；若存在即判定失败。
/// </summary>
internal static partial class SessionGucSourceScanner
{
    public static string RepoRoot { get; } = FindRepoRoot();

    public static IReadOnlyList<string> ScanRepositorySources()
    {
        var findings = new List<string>();
        var sourceRoot = Path.Combine(RepoRoot, "src");
        foreach (var file in Directory.EnumerateFiles(sourceRoot, "*.cs", SearchOption.AllDirectories))
        {
            var normalized = file.Replace('\\', '/');
            if (normalized.Contains("/obj/", StringComparison.Ordinal)
                || normalized.Contains("/bin/", StringComparison.Ordinal))
            {
                continue;
            }

            var relativePath = Path.GetRelativePath(RepoRoot, file).Replace('\\', '/');
            if (ContainsViolation(File.ReadAllText(file)))
            {
                findings.Add(relativePath);
            }
        }

        return findings;
    }

    public static bool ContainsViolation(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return SessionTenantSetPattern().IsMatch(source)
            || SetConfigSessionPattern().IsMatch(source);
    }

    private static string FindRepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "CloudVNA.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException($"无法从测试输出目录定位仓库根目录：{AppContext.BaseDirectory}");
    }

    [GeneratedRegex(@"(?i)\bSET\s+(?!LOCAL\b)(?:SESSION\s+)?app\.tenant_id\b")]
    private static partial Regex SessionTenantSetPattern();

    [GeneratedRegex(@"(?i)\bset_config\s*\(\s*'app\.tenant_id'\s*,[^;)]*,\s*(?:false|'false')\s*\)")]
    private static partial Regex SetConfigSessionPattern();
}

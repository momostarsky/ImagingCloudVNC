namespace CloudVNA.ArchitectureTests;

internal static class RepoLayout
{
    public static string Root { get; } = FindRoot();

    public static string ModulesRoot => Path.Combine(Root, "src", "modules");

    public static string HostsRoot => Path.Combine(Root, "src", "hosts");

    private static string FindRoot()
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
}

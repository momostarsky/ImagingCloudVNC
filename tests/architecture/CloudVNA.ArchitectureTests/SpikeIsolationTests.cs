using System.Text.Json;
using System.Xml.Linq;
using Xunit;

namespace CloudVNA.ArchitectureTests;

public sealed class SpikeIsolationTests
{
    [Fact]
    public void Spike_projects_are_isolated_from_solution_and_src_references()
    {
        var spikesRoot = Path.Combine(RepoLayout.Root, "spikes");
        Assert.True(Directory.Exists(spikesRoot));
        var spikeProjects = Directory
            .EnumerateFiles(spikesRoot, "*.csproj", SearchOption.AllDirectories)
            .Select(Path.GetFullPath)
            .ToArray();
        Assert.NotEmpty(spikeProjects);
        Assert.True(File.Exists(Path.Combine(spikesRoot, "sp0-a-sc", "Sp0A.Spike.csproj")));

        var solutionLines = File.ReadAllLines(Path.Combine(RepoLayout.Root, "CloudVNA.sln"));
        Assert.DoesNotContain(solutionLines, line => line.Contains("spikes", StringComparison.OrdinalIgnoreCase));

        var srcRoot = Path.Combine(RepoLayout.Root, "src");
        foreach (var project in Directory.EnumerateFiles(srcRoot, "*.csproj", SearchOption.AllDirectories))
        {
            var document = XDocument.Load(project);
            foreach (var element in document.Descendants())
            {
                var include = element.Attribute("Include")?.Value;
                if (include is null)
                {
                    continue;
                }

                Assert.DoesNotContain("spikes", include.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase);
                if (element.Name.LocalName == "ProjectReference")
                {
                    var resolved = Path.GetFullPath(
                        Path.Combine(Path.GetDirectoryName(project)!, include.Replace('\\', Path.DirectorySeparatorChar)));
                    var relative = Path.GetRelativePath(RepoLayout.Root, resolved).Replace('\\', '/');
                    Assert.DoesNotContain("spikes", relative, StringComparison.OrdinalIgnoreCase);
                }
            }
        }
    }

    [Fact]
    public void Sp0A_spike_uses_central_fo_dicom_version_and_matching_lock_file()
    {
        var projectPath = Path.Combine(RepoLayout.Root, "spikes", "sp0-a-sc", "Sp0A.Spike.csproj");
        Assert.True(File.Exists(projectPath));

        var project = XDocument.Load(projectPath);
        var package = Assert.Single(
            project.Descendants("PackageReference"),
            element => element.Attribute("Include")?.Value == "fo-dicom");
        Assert.Null(package.Attribute("Version"));

        var props = XDocument.Load(Path.Combine(RepoLayout.Root, "Directory.Packages.props"));
        var expectedVersion = Assert.Single(
                props.Descendants("PackageVersion"),
                element => element.Attribute("Include")?.Value == "fo-dicom")
            .Attribute("Version")?.Value;
        Assert.False(string.IsNullOrWhiteSpace(expectedVersion));

        var lockPath = Path.Combine(Path.GetDirectoryName(projectPath)!, "packages.lock.json");
        Assert.True(File.Exists(lockPath));
        using var lockJson = JsonDocument.Parse(File.ReadAllText(lockPath));
        var resolvedVersions = lockJson.RootElement
            .GetProperty("dependencies")
            .EnumerateObject()
            .Select(framework => framework.Value.TryGetProperty("fo-dicom", out var entry) ? entry.GetProperty("resolved").GetString() : null)
            .Where(version => version is not null)
            .Distinct()
            .ToArray();
        Assert.Equal(new[] { expectedVersion }, resolvedVersions);
    }

    [Fact]
    public void Sp0B_spike_uses_central_aws_sdk_s3_version_and_matching_lock_file()
    {
        var projectPath = Path.Combine(RepoLayout.Root, "spikes", "sp0-b-s3", "Sp0B.Spike.csproj");
        Assert.True(File.Exists(projectPath));

        var project = XDocument.Load(projectPath);
        var package = Assert.Single(
            project.Descendants("PackageReference"),
            element => element.Attribute("Include")?.Value == "AWSSDK.S3");
        Assert.Null(package.Attribute("Version"));

        var props = XDocument.Load(Path.Combine(RepoLayout.Root, "Directory.Packages.props"));
        var expectedVersion = Assert.Single(
                props.Descendants("PackageVersion"),
                element => element.Attribute("Include")?.Value == "AWSSDK.S3")
            .Attribute("Version")?.Value;
        Assert.False(string.IsNullOrWhiteSpace(expectedVersion));

        var lockPath = Path.Combine(Path.GetDirectoryName(projectPath)!, "packages.lock.json");
        Assert.True(File.Exists(lockPath));
        using var lockJson = JsonDocument.Parse(File.ReadAllText(lockPath));
        var resolvedVersions = lockJson.RootElement
            .GetProperty("dependencies")
            .EnumerateObject()
            .Select(framework => framework.Value.TryGetProperty("AWSSDK.S3", out var entry) ? entry.GetProperty("resolved").GetString() : null)
            .Where(version => version is not null)
            .Distinct()
            .ToArray();
        Assert.Equal(new[] { expectedVersion }, resolvedVersions);
    }

    [Fact]
    public void Sp0C_ohif_version_lock_is_pinned_and_isolated()
    {
        var spikeDir = Path.Combine(RepoLayout.Root, "spikes", "sp0-c-ohif");
        var lockPath = Path.Combine(spikeDir, "version.lock.json");
        Assert.True(File.Exists(lockPath));

        using var lockJson = JsonDocument.Parse(File.ReadAllText(lockPath));
        var root = lockJson.RootElement;
        Assert.Equal("@ohif/app", root.GetProperty("package").GetString());
        Assert.Equal("3.14.0", root.GetProperty("version").GetString());
        Assert.Equal("v3.14.0", root.GetProperty("gitTag").GetString());
        Assert.Equal("https://registry.npmjs.org/@ohif/app/-/app-3.14.0.tgz", root.GetProperty("tarballUrl").GetString());
        Assert.Equal(
            "4e68a6d1008198b144131c1816d9747a278e2504f767bd46c98cc72aa6dce396",
            root.GetProperty("tarballSha256").GetString());
        Assert.Equal("official-prebuilt-dist-in-npm-tarball", root.GetProperty("buildMethod").GetString());

        Assert.True(File.Exists(Path.Combine(spikeDir, "mock_dicomweb.py")));
        Assert.True(File.Exists(Path.Combine(spikeDir, "static_server.py")));

        var srcRoot = Path.Combine(RepoLayout.Root, "src");
        Assert.Empty(Directory.EnumerateFiles(srcRoot, "mock_dicomweb.py", SearchOption.AllDirectories));
        Assert.Empty(Directory.EnumerateFiles(srcRoot, "static_server.py", SearchOption.AllDirectories));
        var solutionLines = File.ReadAllLines(Path.Combine(RepoLayout.Root, "CloudVNA.sln"));
        Assert.DoesNotContain(solutionLines, line => line.Contains("sp0-c", StringComparison.OrdinalIgnoreCase));
    }
}

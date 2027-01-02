using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using Xunit;

namespace CloudVNA.UnitTests;

[SupportedOSPlatform("linux")]
public sealed class PkiRunbookTests
{
    private static readonly string[] Scripts =
    [
        "tools/pki/generate-test-ca.sh",
        "tools/pki/issue-gateway-cert.sh",
        "tools/pki/revoke-gateway-cert.sh",
        "tools/pki/check-cert-expiry.sh",
    ];

    [Fact]
    [Trait("Requirement", "CVNA-M2-T06-S04")]
    public void Pki_runbook_and_scripts_are_syntax_valid_executable_and_contain_no_private_keys()
    {
        var root = FindRepoRoot();
        var runbookPath = Path.Combine(root, "docs/ops/pki-operations-runbook.md");
        Assert.True(File.Exists(runbookPath), $"缺少 Runbook: {runbookPath}");
        var runbook = File.ReadAllText(runbookPath);

        foreach (var keyword in new[]
                 {
                     "CA 私钥保护", "吊销", "轮换", "过期", "双人审批", "审计", "PendingActivation", "Active",
                     "generate-test-ca.sh", "issue-gateway-cert.sh", "revoke-gateway-cert.sh", "check-cert-expiry.sh",
                 })
        {
            Assert.Contains(keyword, runbook, StringComparison.Ordinal);
        }

        Assert.Contains("状态：`Draft`", runbook, StringComparison.Ordinal);
        Assert.Contains("独立安全负责人评审", runbook, StringComparison.Ordinal);
        Assert.Contains("未签署，执行人不得代签", runbook, StringComparison.Ordinal);
        Assert.DoesNotMatch(new Regex("-----BEGIN [A-Z ]*PRIVATE KEY-----"), runbook);

        foreach (var relative in Scripts)
        {
            var path = Path.Combine(root, relative);
            Assert.True(File.Exists(path), $"缺少脚本: {relative}");
            var mode = File.GetUnixFileMode(path);
            Assert.True(mode.HasFlag(UnixFileMode.UserExecute), $"脚本不可执行: {relative}");
            var content = File.ReadAllText(path);
            Assert.Contains("set -euo pipefail", content, StringComparison.Ordinal);
            Assert.Contains("--help", content, StringComparison.Ordinal);
            Assert.DoesNotMatch(new Regex("-----BEGIN [A-Z ]*PRIVATE KEY-----"), content);
            Assert.Contains(Path.GetFileName(relative), runbook, StringComparison.Ordinal);

            RunBash(root, $"-n {relative}", expectedExitCode: 0);
            var help = RunBash(root, $"{relative} --help", expectedExitCode: 0);
            Assert.Contains("Usage:", help, StringComparison.Ordinal);
        }

        // 脚本实际在仓库外临时目录生成测试 CA 时可正常执行（不触碰仓库）。
        var tempDir = Path.Combine(Path.GetTempPath(), "cloudvna-pki-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var output = RunBash(root, $"tools/pki/generate-test-ca.sh --output-dir \"{tempDir}/ca\"", expectedExitCode: 0);
            Assert.Contains("CA_CERT_PATH=", output, StringComparison.Ordinal);
            Assert.True(File.Exists(Path.Combine(tempDir, "ca", "ca.key")));
            Assert.True(File.Exists(Path.Combine(tempDir, "ca", "ca.crt")));
            var keyMode = File.GetUnixFileMode(Path.Combine(tempDir, "ca", "ca.key"));
            Assert.False(keyMode.HasFlag(UnixFileMode.GroupRead) || keyMode.HasFlag(UnixFileMode.OtherRead));
            var expiry = RunBash(root, $"tools/pki/check-cert-expiry.sh --cert \"{tempDir}/ca/ca.crt\" --warn-days 30", expectedExitCode: 0);
            Assert.Contains("STATUS=OK", expiry, StringComparison.Ordinal);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    private static string RunBash(string workingDirectory, string arguments, int expectedExitCode)
    {
        var startInfo = new ProcessStartInfo("bash", arguments)
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("无法启动 bash。");
        var stdout = process.StandardOutput.ReadToEnd();
        var stderr = process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.True(
            process.ExitCode == expectedExitCode,
            $"bash {arguments} 退出码 {process.ExitCode}，期望 {expectedExitCode}；stdout={stdout} stderr={stderr}");
        return stdout + stderr;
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

        throw new InvalidOperationException("未找到仓库根目录（CloudVNA.sln）。");
    }
}

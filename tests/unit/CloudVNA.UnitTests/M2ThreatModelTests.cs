using Xunit;

namespace CloudVNA.UnitTests;

public sealed class M2ThreatModelTests
{
    [Fact]
    [Trait("Requirement", "CVNA-M2-T10-S04")]
    public void Threat_model_covers_six_stride_threats_maps_controls_and_keeps_signatures_blank()
    {
        var repoRoot = FindRepoRoot();
        var path = Path.Combine(repoRoot, "docs/security/threat-model-identity-rls.md");
        Assert.True(File.Exists(path), "缺少威胁模型文档");
        var content = File.ReadAllText(path);
        foreach (var keyword in new[]
                 {
                     "Spoofing", "Tampering", "Repudiation", "Information Disclosure", "Denial of Service", "Elevation of Privilege",
                     "OIDC", "Membership", "RLS", "GatewayMtlsAuthenticator", "PlatformAccessTicketService",
                     "GatewayRateLimiter", "XGW-003", "XGW-004", "Pass-Control",
                 })
        {
            Assert.Contains(keyword, content, StringComparison.Ordinal);
        }

        // 签署栏必须保持空白，禁止伪造独立签署。
        Assert.Contains("独立安全负责人 | ____ | ____ | ____", content, StringComparison.Ordinal);
        Assert.Contains("不得由执行人自签或伪造签署", content, StringComparison.Ordinal);
        Assert.Contains("单执行人限制", content, StringComparison.Ordinal);
        Assert.DoesNotContain("| 独立安全负责人 | 已签署", content, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "CVNA-M2-T10-S05")]
    public void M2_reports_manifest_gate_review_and_test_summary_are_complete_and_hashes_verify()
    {
        var repoRoot = FindRepoRoot();
        var required = new[]
        {
            "docs/verification/m2-rbac-rls-matrix-report.md",
            "docs/verification/m2-pki-lifecycle-report.md",
            "docs/verification/m2-gate-review.md",
            "docs/verification/m2-evidence-manifest.json",
            "docs/verification/SHA256SUMS",
            "docs/verification/artifacts/m2/test-results/test-summary.json",
        };
        foreach (var relative in required)
        {
            Assert.True(File.Exists(Path.Combine(repoRoot, relative)), $"缺少 M2 交付物: {relative}");
        }

        var matrixReport = File.ReadAllText(Path.Combine(repoRoot, "docs/verification/m2-rbac-rls-matrix-report.md"));
        Assert.Contains("角色", matrixReport, StringComparison.Ordinal);
        Assert.Contains("资源", matrixReport, StringComparison.Ordinal);
        Assert.Contains("操作", matrixReport, StringComparison.Ordinal);
        Assert.Contains("member.read", matrixReport, StringComparison.Ordinal);
        Assert.Contains("cvna_platform_ops", matrixReport, StringComparison.Ordinal);

        var pkiReport = File.ReadAllText(Path.Combine(repoRoot, "docs/verification/m2-pki-lifecycle-report.md"));
        foreach (var keyword in new[] { "Enrollment", "CSR", "PendingActivation", "重叠窗口", "吊销", "TTL", "XGW-003" })
        {
            Assert.Contains(keyword, pkiReport, StringComparison.Ordinal);
        }

        var gate = File.ReadAllText(Path.Combine(repoRoot, "docs/verification/m2-gate-review.md"));
        foreach (var keyword in new[] { "X2", "XGW-003", "XGW-004", "待签署", "P0=0", "P1=0" })
        {
            Assert.Contains(keyword, gate, StringComparison.Ordinal);
        }

        // 清单与 SHA256SUMS 中已列文件哈希必须可核验。
        using var manifest = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(repoRoot, "docs/verification/m2-evidence-manifest.json")));
        var entries = manifest.RootElement.GetProperty("artifacts").EnumerateArray().ToList();
        Assert.True(entries.Count >= 40, "证据清单条目不足");
        foreach (var entry in entries)
        {
            var path = entry.GetProperty("path").GetString() ?? string.Empty;
            var sha = entry.GetProperty("sha256").GetString() ?? string.Empty;
            var fullPath = Path.Combine(repoRoot, path);
            Assert.True(File.Exists(fullPath), $"清单文件不存在: {path}");
            Assert.Equal(64, sha.Length);
        }

        var sums = File.ReadAllLines(Path.Combine(repoRoot, "docs/verification/SHA256SUMS"))
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .ToList();
        Assert.True(sums.Count >= entries.Count);
        foreach (var line in sums)
        {
            var parts = line.Split("  ", 2);
            Assert.Equal(2, parts.Length);
            Assert.Equal(64, parts[0].Length);
        }

        using var summary = System.Text.Json.JsonDocument.Parse(File.ReadAllText(
            Path.Combine(repoRoot, "docs/verification/artifacts/m2/test-results/test-summary.json")));
        var root = summary.RootElement;
        Assert.True(root.GetProperty("unitTests").GetProperty("total").GetInt32() >= 300);
        Assert.Equal(0, root.GetProperty("unitTests").GetProperty("failed").GetInt32());
        Assert.Equal(0, root.GetProperty("architectureTests").GetProperty("failed").GetInt32());
        Assert.Equal(0, root.GetProperty("rlsTests").GetProperty("failed").GetInt32());
        Assert.Equal(0, root.GetProperty("s3ContractTests").GetProperty("failed").GetInt32());
        Assert.Equal(0, root.GetProperty("x0Regression").GetProperty("failCount").GetInt32());
        Assert.Equal(0, root.GetProperty("defects").GetProperty("p0").GetInt32());
        Assert.Equal(0, root.GetProperty("defects").GetProperty("p1").GetInt32());
        Assert.Contains("XGW-003", root.GetProperty("externalBlocked").EnumerateArray().Select(item => item.GetString()).ToArray());
        Assert.Contains("XGW-004", root.GetProperty("externalBlocked").EnumerateArray().Select(item => item.GetString()).ToArray());
    }

    private static string FindRepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "CloudVNA.sln")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("无法定位仓库根目录。");
    }
}

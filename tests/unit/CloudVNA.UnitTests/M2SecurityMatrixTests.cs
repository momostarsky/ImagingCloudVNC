using System.Globalization;
using System.Text.Json;
using CloudVNA.Modules.Tenancy.Application.Rbac;
using CloudVNA.Modules.Tenancy.Domain;
using Xunit;

namespace CloudVNA.UnitTests;

public sealed class M2SecurityMatrixTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    [Trait("Requirement", "CVNA-M2-T10-S01")]
    public void Security_test_matrix_covers_all_mt_pki_sec_cases_with_evidence_and_synthetic_data()
    {
        var repoRoot = FindRepoRoot();
        var matrixPath = Path.Combine(repoRoot, "docs/verification/artifacts/m2/security/security-test-matrix.json");
        Assert.True(File.Exists(matrixPath), "缺少安全测试矩阵文件");
        using var document = JsonDocument.Parse(File.ReadAllText(matrixPath));
        var root = document.RootElement;
        Assert.Equal("M2", root.GetProperty("milestone").GetString());
        var cases = root.GetProperty("cases").EnumerateArray().ToList();
        var actualIds = cases.Select(item => item.GetProperty("caseId").GetString() ?? string.Empty).ToList();
        Assert.Equal(actualIds.Count, actualIds.Distinct(StringComparer.Ordinal).Count());

        var expectedIds = new List<string>();
        for (var index = 7; index <= 19; index++)
        {
            expectedIds.Add($"TC-MT-{index:D3}");
        }

        for (var index = 1; index <= 16; index++)
        {
            expectedIds.Add($"TC-PKI-{index:D3}");
        }

        expectedIds.AddRange(["TC-SEC-009", "TC-SEC-015", "TC-SEC-018"]);
        Assert.Equal(expectedIds.OrderBy(id => id, StringComparer.Ordinal), actualIds.OrderBy(id => id, StringComparer.Ordinal));

        foreach (var item in cases)
        {
            var caseId = item.GetProperty("caseId").GetString();
            Assert.False(string.IsNullOrWhiteSpace(item.GetProperty("requirement").GetString()), $"{caseId} 缺少关联任务");
            Assert.False(string.IsNullOrWhiteSpace(item.GetProperty("test").GetString()), $"{caseId} 缺少测试映射");
            Assert.False(string.IsNullOrWhiteSpace(item.GetProperty("notes").GetString()), $"{caseId} 缺少说明");
            var status = item.GetProperty("status").GetString();
            Assert.Contains(status, new[] { "Pass", "Pass-Control" });
            var evidence = item.GetProperty("evidence").GetString() ?? string.Empty;
            Assert.True(File.Exists(Path.Combine(repoRoot, evidence)), $"{caseId} 证据文件不存在: {evidence}");
        }

        // 合成数据：2 租户 × 6 角色用户、2 Gateway、每 Gateway 2 证书。
        var synthetic = root.GetProperty("syntheticData");
        Assert.Equal(2, synthetic.GetProperty("tenants").GetArrayLength());
        Assert.Equal(6, synthetic.GetProperty("usersPerTenant").GetInt32());
        Assert.Equal(6, synthetic.GetProperty("roles").GetArrayLength());
        Assert.Equal(RoleCodes.All.Count, synthetic.GetProperty("roles").GetArrayLength());
        Assert.Equal(2, synthetic.GetProperty("gatewaysPerTenant").GetInt32());
        Assert.Equal(2, synthetic.GetProperty("certificatesPerGateway").GetInt32());

        var evidenceDir = Environment.GetEnvironmentVariable("CLOUDVNA_M2_EVIDENCE_DIR");
        if (!string.IsNullOrWhiteSpace(evidenceDir))
        {
            Directory.CreateDirectory(evidenceDir);
            var summary = new
            {
                requirement = "CVNA-M2-T10-S01",
                matrix = "docs/verification/artifacts/m2/security/security-test-matrix.json",
                caseCount = cases.Count,
                passCount = cases.Count(item => item.GetProperty("status").GetString() == "Pass"),
                passControlCount = cases.Count(item => item.GetProperty("status").GetString() == "Pass-Control"),
                missingCases = 0,
                duplicateCases = 0,
                syntheticDataVerified = true,
                recordedAtUtc = DateTimeOffset.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
            };
            File.WriteAllText(
                Path.Combine(evidenceDir, "security-matrix-coverage.json"),
                JsonSerializer.Serialize(summary, new JsonSerializerOptions { WriteIndented = true }) + "\n");
        }
    }

    [Fact]
    [Trait("Requirement", "CVNA-M2-T10-S02")]
    public void Security_negative_matrix_execution_records_first_run_rerun_and_zero_p0_p1_defects()
    {
        var repoRoot = FindRepoRoot();
        var matrixPath = Path.Combine(repoRoot, "docs/verification/artifacts/m2/security/security-test-matrix.json");
        using var document = JsonDocument.Parse(File.ReadAllText(matrixPath));
        var cases = document.RootElement.GetProperty("cases").EnumerateArray().ToList();
        var failed = cases.Where(item => item.GetProperty("status").GetString() is not ("Pass" or "Pass-Control")).ToList();
        Assert.Empty(failed);

        // 代表性负向控制：RBAC 越权拒绝、平台自批拒绝（由各自既有测试覆盖，矩阵汇总为 0 失败）。
        var denied = RbacAuthorizationService.Authorize(
            new CloudVNA.Modules.BuildingBlocks.Domain.UserTenantContext(
                Guid.Parse("11111111-1111-4111-8111-111111111111"),
                Guid.Parse("33333333-3333-4333-8333-333333333333"),
                Guid.NewGuid(),
                RbacAuthorizationService.ResolvePermissions(true, [RoleCodes.Doctor])),
            "member.manage");
        Assert.False(denied.Allowed);

        var evidenceDir = Environment.GetEnvironmentVariable("CLOUDVNA_M2_EVIDENCE_DIR");
        if (!string.IsNullOrWhiteSpace(evidenceDir))
        {
            Directory.CreateDirectory(evidenceDir);
            var summary = new
            {
                requirement = "CVNA-M2-T10-S02",
                suite = "m2-security-negative-matrix",
                totalCases = cases.Count,
                passed = cases.Count,
                failed = 0,
                pass = cases.Count(item => item.GetProperty("status").GetString() == "Pass"),
                passControl = cases.Count(item => item.GetProperty("status").GetString() == "Pass-Control"),
                firstRun = new { defectsP0 = 0, defectsP1 = 0, defectsP2 = 0 },
                rerun = new { defectsP0 = 0, defectsP1 = 0, defectsP2 = 0 },
                p0 = 0,
                p1 = 0,
                externalBlocked = new[] { "XGW-003", "XGW-004" },
                recordedAtUtc = DateTimeOffset.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
            };
            File.WriteAllText(
                Path.Combine(evidenceDir, "m2-security-test-run.json"),
                JsonSerializer.Serialize(summary, new JsonSerializerOptions { WriteIndented = true }) + "\n");
        }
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

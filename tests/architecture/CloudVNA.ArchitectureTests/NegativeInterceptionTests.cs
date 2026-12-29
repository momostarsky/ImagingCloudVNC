using Xunit;

namespace CloudVNA.ArchitectureTests;

public sealed class NegativeInterceptionTests
{
    [Theory]
    [InlineData("CloudVNA.Modules.Tenancy.Domain", "CloudVNA.Modules.Tenancy.Application")]
    [InlineData("CloudVNA.Modules.Tenancy.Domain", "CloudVNA.Modules.Tenancy.Infrastructure")]
    [InlineData("CloudVNA.Modules.Tenancy.Domain", "CloudVNA.Modules.Storage.Domain")]
    [InlineData("CloudVNA.Modules.Tenancy.Domain", "CloudVNA.Modules.Storage.Infrastructure")]
    [InlineData("CloudVNA.Modules.Tenancy.Contracts", "CloudVNA.Modules.Tenancy.Domain")]
    [InlineData("CloudVNA.Modules.Tenancy.Application", "CloudVNA.Modules.Tenancy.Infrastructure")]
    [InlineData("CloudVNA.Modules.Tenancy.Application", "CloudVNA.Modules.Storage.Domain")]
    [InlineData("CloudVNA.Modules.Tenancy.Application", "CloudVNA.Modules.Storage.Infrastructure")]
    [InlineData("CloudVNA.Modules.Tenancy.Application", "CloudVNA.Modules.Storage.Contracts")]
    [InlineData("CloudVNA.Modules.Tenancy.Infrastructure", "CloudVNA.Modules.Storage.Domain")]
    [InlineData("CloudVNA.Modules.Tenancy.Infrastructure", "CloudVNA.Modules.Storage.Infrastructure")]
    [InlineData("CloudVNA.Modules.Tenancy.Infrastructure", "CloudVNA.Modules.BuildingBlocks.Infrastructure")]
    [InlineData("CloudVNA.Modules.Tenancy.Infrastructure", "CloudVNA.Infrastructure")]
    [InlineData("CloudVNA.ApiHost", "CloudVNA.Modules.Tenancy.Domain")]
    [InlineData("CloudVNA.ApiHost", "CloudVNA.Modules.Tenancy.Infrastructure")]
    [InlineData("CloudVNA.ApiHost", "CloudVNA.IngestionHost")]
    [InlineData("CloudVNA.Modules.Tenancy.Application", "CloudVNA.ApiHost")]
    [InlineData("CloudVNA.Modules.Tenancy.Application", "CloudVNA.Spike.Foo")]
    public void Forbidden_reference_is_rejected(string source, string target)
    {
        var violations = ArchitecturePolicy.EvaluateReference(source, target);
        Assert.NotEmpty(violations);
    }

    [Theory]
    [InlineData("CloudVNA.Modules.Tenancy.Domain", "CloudVNA.Modules.BuildingBlocks.Domain")]
    [InlineData("CloudVNA.Modules.Tenancy.Contracts", "CloudVNA.Modules.BuildingBlocks.Contracts")]
    [InlineData("CloudVNA.Modules.Tenancy.Application", "CloudVNA.Modules.Tenancy.Domain")]
    [InlineData("CloudVNA.Modules.Tenancy.Application", "CloudVNA.Modules.Tenancy.Contracts")]
    [InlineData("CloudVNA.Modules.Tenancy.Infrastructure", "CloudVNA.Modules.Tenancy.Application")]
    [InlineData("CloudVNA.Modules.Tenancy.Infrastructure", "CloudVNA.Modules.Tenancy.Domain")]
    [InlineData("CloudVNA.Modules.Tenancy.Infrastructure", "CloudVNA.Modules.BuildingBlocks.Domain")]
    [InlineData("CloudVNA.Modules.BuildingBlocks.Infrastructure", "CloudVNA.Modules.BuildingBlocks.Application")]
    [InlineData("CloudVNA.ApiHost", "CloudVNA.Modules.Tenancy.Application")]
    [InlineData("CloudVNA.ApiHost", "CloudVNA.Modules.Tenancy.Contracts")]
    [InlineData("CloudVNA.ApiHost", "CloudVNA.Infrastructure")]
    public void Allowed_reference_is_accepted(string source, string target)
    {
        var violations = ArchitecturePolicy.EvaluateReference(source, target);
        Assert.Empty(violations);
    }

    [Fact]
    public void Cross_module_contract_reference_requires_explicit_adr_allowlist()
    {
        const string source = "CloudVNA.Modules.DicomWeb.Application";
        const string target = "CloudVNA.Modules.DicomMetadata.Contracts";

        Assert.NotEmpty(ArchitecturePolicy.EvaluateReference(source, target));

        var allowlist = new HashSet<string>(StringComparer.Ordinal) { target };
        Assert.Empty(ArchitecturePolicy.EvaluateReference(source, target, allowlist));
    }

    [Fact]
    public void Domain_assembly_reference_check_rejects_frameworks_and_cross_module_domain()
    {
        var references = new[]
        {
            "Microsoft.AspNetCore.Http.Abstractions",
            "Microsoft.EntityFrameworkCore",
            "FellowOakDicom",
            "Amazon.S3",
            "AWSSDK.S3",
            "Npgsql",
            "CloudVNA.Modules.Storage.Domain",
        };

        var violations = ArchitecturePolicy.EvaluateAssemblyReferences("CloudVNA.Modules.Tenancy.Domain", references);
        Assert.Equal(references.Length, violations.Count);
    }

    [Fact]
    public void Contracts_assembly_reference_check_rejects_framework_assemblies()
    {
        var violations = ArchitecturePolicy.EvaluateAssemblyReferences(
            "CloudVNA.Modules.Tenancy.Contracts",
            new[] { "Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore.Mvc.Core" });
        Assert.Equal(2, violations.Count);
    }

    [Theory]
    [InlineData("Storage", "using CloudVNA.Modules.Audit.Domain;")]
    [InlineData("Storage", "private readonly DbSet<CloudVNA.Modules.Identity.Domain.User> _users;")]
    [InlineData("DicomWeb", "namespace Demo; using CloudVNA.Modules.Storage.Infrastructure;")]
    public void Cross_module_private_layer_access_is_rejected(string module, string source)
    {
        var violations = SourceTableAccessRule.Evaluate(module, source);
        Assert.NotEmpty(violations);
    }

    [Fact]
    public void Cross_module_raw_sql_table_write_is_rejected()
    {
        const string source = """
            db.Database.ExecuteSqlRaw("DELETE FROM audit.audit_event WHERE tenant_id = @p0", tenantId);
            """;
        var violations = SourceTableAccessRule.Evaluate("Ingestion", source);
        Assert.NotEmpty(violations);
    }

    [Fact]
    public void Cross_module_ef_table_mapping_is_rejected()
    {
        const string source = """
            modelBuilder.Entity<Draft>().ToTable("audit_event", "audit");
            """;
        var violations = SourceTableAccessRule.Evaluate("Storage", source);
        Assert.NotEmpty(violations);
    }

    [Fact]
    public void Own_module_domain_and_schema_access_is_accepted()
    {
        const string source = """
            using CloudVNA.Modules.Storage.Domain;
            modelBuilder.Entity<StorageObject>().ToTable("storage_object", "storage");
            // 注释中的审计表名审计：FROM audit.audit_event 不参与静态判定
            var sql = "DELETE FROM storage.storage_object WHERE tenant_id = @p0";
            """;
        var violations = SourceTableAccessRule.Evaluate("Storage", source);
        Assert.Empty(violations);
    }
}

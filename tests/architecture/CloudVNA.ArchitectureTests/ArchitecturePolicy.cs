namespace CloudVNA.ArchitectureTests;

internal static class ArchitecturePolicy
{
    public const string ModulePrefix = "CloudVNA.Modules.";

    public const string SharedKernelModule = "BuildingBlocks";

    public static readonly string[] ModuleNames =
    [
        "Tenancy",
        "Identity",
        "Gateways",
        "Storage",
        "Ingestion",
        "DicomMetadata",
        "StorageCommitment",
        "Manifest",
        "DicomWeb",
        "DicomQueryRetrieve",
        "ResearchExport",
        "Lifecycle",
        "Audit",
        "BuildingBlocks",
    ];

    public static readonly string[] BusinessModuleNames =
    [
        "Tenancy",
        "Identity",
        "Gateways",
        "Storage",
        "Ingestion",
        "DicomMetadata",
        "StorageCommitment",
        "Manifest",
        "DicomWeb",
        "DicomQueryRetrieve",
        "ResearchExport",
        "Lifecycle",
        "Audit",
    ];

    public static readonly string[] Layers = ["Domain", "Application", "Infrastructure", "Contracts"];

    public static readonly string[] HostNames =
    [
        "CloudVNA.ApiHost",
        "CloudVNA.IngestionHost",
        "CloudVNA.DicomWebHost",
        "CloudVNA.DimseHost",
        "CloudVNA.WorkerHost",
    ];

    public static readonly IReadOnlyDictionary<string, string[]> HostModuleMap = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["CloudVNA.ApiHost"] =
        [
            "Tenancy",
            "Identity",
            "Gateways",
            "Storage",
            "Manifest",
            "DicomMetadata",
            "ResearchExport",
            "Lifecycle",
            "Audit",
        ],
        ["CloudVNA.IngestionHost"] = ["Ingestion", "StorageCommitment"],
        ["CloudVNA.DicomWebHost"] = ["DicomWeb"],
        ["CloudVNA.DimseHost"] = ["StorageCommitment", "DicomQueryRetrieve"],
        ["CloudVNA.WorkerHost"] =
        [
            "DicomMetadata",
            "StorageCommitment",
            "Manifest",
            "Storage",
            "Lifecycle",
            "ResearchExport",
            "Audit",
        ],
    };

    // 跨模块 Application -> Contracts 引用必须先经 ADR 许可并显式登记；M0 阶段允许清单为空。
    public static readonly IReadOnlySet<string> ApprovedCrossModuleContractReferences =
        new HashSet<string>(StringComparer.Ordinal);

    public static readonly string[] ForbiddenFrameworkPrefixes =
    [
        "Microsoft.AspNetCore",
        "Microsoft.EntityFrameworkCore",
        "FellowOakDicom",
        "AWSSDK",
        "Amazon",
        "Npgsql",
    ];

    public static readonly IReadOnlyDictionary<string, string?> ModuleSchemaMap = new Dictionary<string, string?>(StringComparer.Ordinal)
    {
        ["Tenancy"] = "tenancy",
        ["Identity"] = "identity",
        ["Gateways"] = "gateways",
        ["Storage"] = "storage",
        ["Ingestion"] = "ingestion",
        ["DicomMetadata"] = "dicom_meta",
        ["StorageCommitment"] = "sc",
        ["Manifest"] = "manifest",
        ["DicomWeb"] = null,
        ["DicomQueryRetrieve"] = "qr",
        ["ResearchExport"] = "export",
        ["Lifecycle"] = "lifecycle",
        ["Audit"] = "audit",
        ["BuildingBlocks"] = null,
    };

    public static bool TryParseModuleProject(string projectName, out string module, out string layer)
    {
        module = string.Empty;
        layer = string.Empty;
        if (!projectName.StartsWith(ModulePrefix, StringComparison.Ordinal))
        {
            return false;
        }

        var parts = projectName[ModulePrefix.Length..].Split('.');
        if (parts.Length != 2
            || !ModuleNames.Contains(parts[0], StringComparer.Ordinal)
            || !Layers.Contains(parts[1], StringComparer.Ordinal))
        {
            return false;
        }

        module = parts[0];
        layer = parts[1];
        return true;
    }

    public static IReadOnlyList<string> EvaluateReference(
        string sourceProject,
        string targetProject,
        IReadOnlySet<string>? approvedCrossModuleContracts = null)
    {
        approvedCrossModuleContracts ??= ApprovedCrossModuleContractReferences;
        var errors = new List<string>();
        if (string.Equals(sourceProject, targetProject, StringComparison.Ordinal))
        {
            errors.Add($"项目不得引用自身：{sourceProject}");
            return errors;
        }

        if (HostNames.Contains(targetProject, StringComparer.Ordinal))
        {
            errors.Add($"禁止引用 Host 项目：{sourceProject} -> {targetProject}");
            return errors;
        }

        if (string.Equals(targetProject, "CloudVNA.Infrastructure", StringComparison.Ordinal))
        {
            if (!HostNames.Contains(sourceProject, StringComparer.Ordinal))
            {
                errors.Add($"仅 Host 可引用 CloudVNA.Infrastructure：{sourceProject} -> {targetProject}");
            }

            return errors;
        }

        if (!TryParseModuleProject(targetProject, out var targetModule, out var targetLayer))
        {
            errors.Add($"引用了架构白名单之外的项目：{sourceProject} -> {targetProject}");
            return errors;
        }

        if (HostNames.Contains(sourceProject, StringComparer.Ordinal))
        {
            if (targetLayer is not ("Application" or "Contracts"))
            {
                errors.Add($"Host 只允许引用模块 Application/Contracts：{sourceProject} -> {targetProject}");
            }

            return errors;
        }

        if (!TryParseModuleProject(sourceProject, out var sourceModule, out var sourceLayer))
        {
            errors.Add($"非 Host 项目不得引用模块：{sourceProject} -> {targetProject}");
            return errors;
        }

        switch (sourceLayer)
        {
            case "Domain":
                if (!string.Equals(targetProject, "CloudVNA.Modules.BuildingBlocks.Domain", StringComparison.Ordinal))
                {
                    errors.Add($"Domain 只能引用 CloudVNA.Modules.BuildingBlocks.Domain：{sourceProject} -> {targetProject}");
                }

                break;

            case "Contracts":
                if (!string.Equals(targetProject, "CloudVNA.Modules.BuildingBlocks.Contracts", StringComparison.Ordinal))
                {
                    errors.Add($"Contracts 只允许引用 CloudVNA.Modules.BuildingBlocks.Contracts：{sourceProject} -> {targetProject}");
                }

                break;

            case "Application":
                var allowedApplicationTarget = string.Equals(targetModule, sourceModule, StringComparison.Ordinal)
                    && targetLayer is "Domain" or "Contracts";
                if (!allowedApplicationTarget
                    && targetLayer == "Contracts"
                    && !string.Equals(targetModule, sourceModule, StringComparison.Ordinal)
                    && approvedCrossModuleContracts.Contains(targetProject))
                {
                    allowedApplicationTarget = true;
                }

                if (!allowedApplicationTarget)
                {
                    errors.Add($"Application 只允许引用本模块 Domain/Contracts 或已批准跨模块 Contracts：{sourceProject} -> {targetProject}");
                }

                break;

            case "Infrastructure":
                var allowedInfrastructureTarget = string.Equals(targetModule, sourceModule, StringComparison.Ordinal)
                    && targetLayer is "Application" or "Domain";
                if (!allowedInfrastructureTarget
                    && !string.Equals(sourceModule, "BuildingBlocks", StringComparison.Ordinal)
                    && string.Equals(targetModule, "BuildingBlocks", StringComparison.Ordinal)
                    && targetLayer is "Application" or "Domain" or "Contracts")
                {
                    allowedInfrastructureTarget = true;
                }

                if (!allowedInfrastructureTarget)
                {
                    errors.Add($"Infrastructure 只允许引用本模块 Application/Domain 或共享内核契约：{sourceProject} -> {targetProject}");
                }

                break;
        }

        return errors;
    }

    public static IReadOnlyList<string> EvaluateAssemblyReferences(string projectName, IEnumerable<string> referencedAssemblyNames)
    {
        var errors = new List<string>();
        if (!TryParseModuleProject(projectName, out _, out var layer))
        {
            errors.Add($"无法识别的模块程序集：{projectName}");
            return errors;
        }

        foreach (var assemblyName in referencedAssemblyNames)
        {
            if (layer is "Domain" or "Contracts"
                && ForbiddenFrameworkPrefixes.Any(prefix => assemblyName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
            {
                errors.Add($"{projectName} 禁止引用框架程序集：{assemblyName}");
            }

            if (TryParseModuleProject(assemblyName, out _, out _))
            {
                errors.AddRange(EvaluateReference(projectName, assemblyName));
            }
        }

        return errors;
    }
}

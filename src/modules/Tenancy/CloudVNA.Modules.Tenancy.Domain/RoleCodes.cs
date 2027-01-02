namespace CloudVNA.Modules.Tenancy.Domain;

/// <summary>系统预置六角色编码；与 PRD §5.2 / MT §2.2 权限矩阵保持一致。</summary>
public static class RoleCodes
{
    public const string PlatformAdmin = "PlatformAdmin";
    public const string HospitalAdmin = "HospitalAdmin";
    public const string Doctor = "Doctor";
    public const string Technician = "Technician";
    public const string Researcher = "Researcher";
    public const string Auditor = "Auditor";

    public static readonly IReadOnlyList<string> All =
    [
        PlatformAdmin,
        HospitalAdmin,
        Doctor,
        Technician,
        Researcher,
        Auditor,
    ];

    public static bool IsKnown(string? roleCode) =>
        roleCode is not null && All.Contains(roleCode, StringComparer.Ordinal);
}

using CloudVNA.Modules.Tenancy.Domain;

namespace CloudVNA.Modules.Tenancy.Application.Rbac;

public enum PermissionDomain
{
    Retrieval,
    Download,
    Audit,
    Administration,
    Platform,
}

public sealed record PermissionDefinition(string Code, PermissionDomain Domain, string Description);

/// <summary>权限点目录（检索/下载/审计/管理/平台域）；编码全局唯一，与 02/04 能力对齐。</summary>
public static class PermissionCatalog
{
    public static readonly IReadOnlyList<PermissionDefinition> All =
    [
        new("study.search", PermissionDomain.Retrieval, "检索 Study/Series 元数据"),
        new("study.read", PermissionDomain.Retrieval, "读取 Study 元数据与详情"),
        new("study.download", PermissionDomain.Download, "下载 Study 影像数据"),
        new("instance.read", PermissionDomain.Retrieval, "读取 Instance 元数据"),
        new("instance.download", PermissionDomain.Download, "下载 Instance 像素数据"),
        new("series.download", PermissionDomain.Download, "下载 Series 影像数据"),
        new("manifest.read", PermissionDomain.Retrieval, "读取 Manifest 清单"),
        new("manifest.verify", PermissionDomain.Retrieval, "校验 Manifest 完整性"),
        new("export.create", PermissionDomain.Download, "创建导出申请"),
        new("export.download", PermissionDomain.Download, "下载已批准导出包"),
        new("export.approve", PermissionDomain.Download, "审批导出申请"),
        new("audit.read", PermissionDomain.Audit, "查询审计记录"),
        new("audit.export", PermissionDomain.Audit, "导出审计记录"),
        new("member.read", PermissionDomain.Administration, "查看租户成员"),
        new("member.manage", PermissionDomain.Administration, "管理租户成员与角色"),
        new("gateway.read", PermissionDomain.Administration, "查看 Gateway 注册信息"),
        new("gateway.manage", PermissionDomain.Administration, "管理 Gateway 注册与暂停恢复"),
        new("certificate.read", PermissionDomain.Administration, "查看 Gateway 证书凭证"),
        new("certificate.issue", PermissionDomain.Administration, "签发 Gateway 证书"),
        new("certificate.rotate", PermissionDomain.Administration, "轮换 Gateway 证书"),
        new("certificate.revoke", PermissionDomain.Administration, "吊销 Gateway 证书"),
        new("storage.read", PermissionDomain.Administration, "查看存储配置"),
        new("storage.manage", PermissionDomain.Administration, "管理存储配置"),
        new("sc.manage", PermissionDomain.Administration, "管理存储承诺配置"),
        new("tenant.manage", PermissionDomain.Administration, "管理租户配置"),
        new("platform.operate", PermissionDomain.Platform, "平台受控跨租户运维（需双人审批工单）"),
    ];

    public static readonly IReadOnlySet<string> AllCodes =
        All.Select(item => item.Code).ToHashSet(StringComparer.Ordinal);

    public static bool Contains(string? code) => code is not null && AllCodes.Contains(code);

    public static IReadOnlySet<string> CodesInDomain(PermissionDomain domain) =>
        All.Where(item => item.Domain == domain).Select(item => item.Code).ToHashSet(StringComparer.Ordinal);
}

/// <summary>六角色权限矩阵（PRD §5.2 / MT §2.2 能力基线）；所有编码必须存在于权限点目录。</summary>
public static class RolePermissionMatrix
{
    private static readonly IReadOnlyDictionary<string, IReadOnlySet<string>> Matrix =
        new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal)
        {
            [RoleCodes.PlatformAdmin] = Set(
                "audit.read", "audit.export", "member.read", "member.manage",
                "gateway.read", "gateway.manage", "certificate.read", "certificate.issue",
                "certificate.rotate", "certificate.revoke", "storage.read", "storage.manage",
                "sc.manage", "tenant.manage", "manifest.read", "manifest.verify", "platform.operate"),
            [RoleCodes.HospitalAdmin] = Set(
                "study.search", "audit.read", "member.read", "member.manage",
                "gateway.read", "gateway.manage", "certificate.read", "certificate.issue",
                "certificate.rotate", "certificate.revoke", "storage.read", "storage.manage",
                "sc.manage", "manifest.read", "manifest.verify", "export.approve"),
            [RoleCodes.Doctor] = Set(
                "study.search", "study.read", "study.download", "instance.read",
                "instance.download", "series.download", "manifest.read", "export.create", "export.download"),
            [RoleCodes.Technician] = Set(
                "study.search", "study.read", "instance.read", "manifest.read", "manifest.verify", "gateway.read"),
            [RoleCodes.Researcher] = Set(
                "study.search", "study.read", "manifest.read", "export.create", "export.download"),
            [RoleCodes.Auditor] = Set(
                "study.search", "audit.read", "audit.export", "manifest.read", "manifest.verify"),
        };

    public static IReadOnlyList<string> Roles => RoleCodes.All;

    public static IReadOnlySet<string> PermissionsFor(string roleCode)
    {
        if (!RoleCodes.IsKnown(roleCode))
        {
            throw new ArgumentException($"未知角色编码：{roleCode}", nameof(roleCode));
        }

        return Matrix[roleCode];
    }

    public static IReadOnlySet<string> PermissionsForRoles(IEnumerable<string> roleCodes)
    {
        ArgumentNullException.ThrowIfNull(roleCodes);
        var result = new HashSet<string>(StringComparer.Ordinal);
        foreach (var roleCode in roleCodes)
        {
            if (!RoleCodes.IsKnown(roleCode))
            {
                continue;
            }

            result.UnionWith(Matrix[roleCode]);
        }

        return result;
    }

    private static IReadOnlySet<string> Set(params string[] codes) =>
        codes.ToHashSet(StringComparer.Ordinal);
}

public static class PermissionEvaluator
{
    public static bool IsAllowed(string roleCode, string permissionCode) =>
        RoleCodes.IsKnown(roleCode)
        && PermissionCatalog.Contains(permissionCode)
        && RolePermissionMatrix.PermissionsFor(roleCode).Contains(permissionCode);

    public static bool IsAllowed(IEnumerable<string> roleCodes, string permissionCode)
    {
        ArgumentNullException.ThrowIfNull(roleCodes);
        return PermissionCatalog.Contains(permissionCode)
            && RolePermissionMatrix.PermissionsForRoles(roleCodes).Contains(permissionCode);
    }
}

public sealed record RbacDecision(bool Allowed, string ReasonCode)
{
    public static RbacDecision Allow { get; } = new(true, "ALLOWED");

    public static RbacDecision Deny(string reasonCode) => new(false, reasonCode);
}

/// <summary>RBAC 授权判定：权限点来自已认证上下文；资源访问必须同时校验租户归属，跨租户统一拒绝且不泄露存在性。</summary>
public static class RbacAuthorizationService
{
    public static IReadOnlySet<string> ResolvePermissions(bool membershipActive, IEnumerable<string> roleCodes) =>
        membershipActive
            ? RolePermissionMatrix.PermissionsForRoles(roleCodes)
            : new HashSet<string>(StringComparer.Ordinal);

    public static RbacDecision Authorize(CloudVNA.Modules.BuildingBlocks.Domain.ITenantContext context, string permissionCode) =>
        Authorize(context, permissionCode, resourceTenantId: null);

    public static RbacDecision Authorize(
        CloudVNA.Modules.BuildingBlocks.Domain.ITenantContext context,
        string permissionCode,
        Guid? resourceTenantId)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (resourceTenantId.HasValue && context.TenantId != resourceTenantId.Value)
        {
            return RbacDecision.Deny("CROSS_TENANT_NOT_FOUND");
        }

        if (!PermissionCatalog.Contains(permissionCode))
        {
            return RbacDecision.Deny("UNKNOWN_PERMISSION");
        }

        return context.Permissions.Contains(permissionCode)
            ? RbacDecision.Allow
            : RbacDecision.Deny("FORBIDDEN");
    }
}

using CloudVNA.Modules.BuildingBlocks.Domain;
using CloudVNA.Modules.Gateways.Contracts;
using CloudVNA.Modules.Gateways.Domain;

namespace CloudVNA.Modules.Gateways.Application;

public sealed class GatewayNotFoundException : InvalidOperationException
{
    public GatewayNotFoundException(Guid gatewayId)
        : base("Gateway 不存在或不属于当前租户。")
    {
        GatewayId = gatewayId;
    }

    public Guid GatewayId { get; }

    public int StatusCode => 404;
}

public sealed class CallingAeConflictException : InvalidOperationException
{
    public CallingAeConflictException(string callingAeTitle)
        : base($"Calling AE Title 在当前租户内已被绑定：{callingAeTitle}")
    {
        CallingAeTitle = callingAeTitle;
    }

    public string CallingAeTitle { get; }

    public int StatusCode => 409;
}

public sealed class GatewayAuthorizationException : UnauthorizedAccessException
{
    public GatewayAuthorizationException(string permissionCode)
        : base($"缺少所需权限：{permissionCode}")
    {
        PermissionCode = permissionCode;
    }

    public string PermissionCode { get; }

    public int StatusCode => 403;
}

internal static class GatewayPermissionGuard
{
    public const string ReadPermission = "gateway.read";
    public const string ManagePermission = "gateway.manage";

    public static void Require(ITenantContext context, string permissionCode)
    {
        if (!context.Permissions.Contains(permissionCode))
            throw new GatewayAuthorizationException(permissionCode);
    }
}

/// <summary>Gateway 注册、暂停与恢复服务；租户归属仅取自服务端认证上下文。</summary>
public sealed class GatewayRegistrationService
{
    private readonly IGatewayStore _store;
    private readonly TimeProvider _timeProvider;

    public GatewayRegistrationService(IGatewayStore store, TimeProvider? timeProvider = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public async Task<GatewayResponse> RegisterAsync(
        ITenantContext context,
        GatewayRegistrationRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(request);
        GatewayPermissionGuard.Require(context, GatewayPermissionGuard.ManagePermission);
        var tenantId = RequireTenant(context);
        var now = _timeProvider.GetUtcNow();
        var gateway = new Gateway(tenantId, Guid.NewGuid(), request.Name, now);
        await _store.AddAsync(gateway, cancellationToken).ConfigureAwait(false);
        return ToResponse(gateway);
    }

    public async Task<GatewayResponse> SuspendAsync(
        ITenantContext context,
        Guid gatewayId,
        CancellationToken cancellationToken = default)
    {
        GatewayPermissionGuard.Require(context, GatewayPermissionGuard.ManagePermission);
        var gateway = await RequireGatewayAsync(context, gatewayId, cancellationToken).ConfigureAwait(false);
        gateway.Suspend(_timeProvider.GetUtcNow());
        await _store.SaveAsync(gateway, cancellationToken).ConfigureAwait(false);
        return ToResponse(gateway);
    }

    public async Task<GatewayResponse> ResumeAsync(
        ITenantContext context,
        Guid gatewayId,
        CancellationToken cancellationToken = default)
    {
        GatewayPermissionGuard.Require(context, GatewayPermissionGuard.ManagePermission);
        var gateway = await RequireGatewayAsync(context, gatewayId, cancellationToken).ConfigureAwait(false);
        gateway.Resume(_timeProvider.GetUtcNow());
        await _store.SaveAsync(gateway, cancellationToken).ConfigureAwait(false);
        return ToResponse(gateway);
    }

    public async Task<GatewayResponse?> GetAsync(
        ITenantContext context,
        Guid gatewayId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        GatewayPermissionGuard.Require(context, GatewayPermissionGuard.ReadPermission);
        var tenantId = RequireTenant(context);
        var gateway = await _store.FindAsync(tenantId, gatewayId, cancellationToken).ConfigureAwait(false);
        return gateway is null ? null : ToResponse(gateway);
    }

    public async Task<IReadOnlyList<GatewayResponse>> ListAsync(
        ITenantContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        GatewayPermissionGuard.Require(context, GatewayPermissionGuard.ReadPermission);
        var tenantId = RequireTenant(context);
        var gateways = await _store.ListAsync(tenantId, cancellationToken).ConfigureAwait(false);
        return gateways.Select(ToResponse).ToList();
    }

    private async Task<Gateway> RequireGatewayAsync(ITenantContext context, Guid gatewayId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var tenantId = RequireTenant(context);
        var gateway = await _store.FindAsync(tenantId, gatewayId, cancellationToken).ConfigureAwait(false);
        return gateway ?? throw new GatewayNotFoundException(gatewayId);
    }

    private static Guid RequireTenant(ITenantContext context)
    {
        if (context.TenantId == Guid.Empty)
            throw new InvalidOperationException("缺少有效租户上下文。");
        return context.TenantId;
    }

    private static GatewayResponse ToResponse(Gateway gateway) =>
        new(gateway.Id, gateway.Name, gateway.Status.ToString(), gateway.RegisteredAt, gateway.UpdatedAt);
}

/// <summary>Calling AE Title 绑定服务：同租户唯一、跨租户隔离；Gateway 必须属于当前租户（否则 404）。</summary>
public sealed class CallingAeBindingService
{
    private readonly IGatewayStore _store;
    private readonly TimeProvider _timeProvider;

    public CallingAeBindingService(IGatewayStore store, TimeProvider? timeProvider = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public async Task<CallingAeBindingResponse> BindAsync(
        ITenantContext context,
        CallingAeBindingRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(request);
        GatewayPermissionGuard.Require(context, GatewayPermissionGuard.ManagePermission);
        var tenantId = RequireTenant(context);
        var normalizedAe = AeTitleRules.Normalize(request.CallingAeTitle);
        var gateway = await _store.FindAsync(tenantId, request.GatewayId, cancellationToken).ConfigureAwait(false)
            ?? throw new GatewayNotFoundException(request.GatewayId);
        var existing = await _store.FindBindingByAeAsync(tenantId, normalizedAe, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
            throw new CallingAeConflictException(normalizedAe);

        var binding = new CallingAeBinding(tenantId, Guid.NewGuid(), gateway.Id, normalizedAe, _timeProvider.GetUtcNow());
        await _store.AddBindingAsync(binding, cancellationToken).ConfigureAwait(false);
        return new CallingAeBindingResponse(binding.Id, binding.GatewayId, binding.CallingAeTitle, binding.BoundAt);
    }

    public async Task<IReadOnlyList<CallingAeBindingResponse>> ListAsync(
        ITenantContext context,
        Guid? gatewayId = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        GatewayPermissionGuard.Require(context, GatewayPermissionGuard.ReadPermission);
        var tenantId = RequireTenant(context);
        var bindings = await _store.ListBindingsAsync(tenantId, cancellationToken).ConfigureAwait(false);
        return bindings
            .Where(b => !gatewayId.HasValue || b.GatewayId == gatewayId.Value)
            .Select(b => new CallingAeBindingResponse(b.Id, b.GatewayId, b.CallingAeTitle, b.BoundAt))
            .ToList();
    }

    public async Task<Guid?> ResolveGatewayIdByAeAsync(
        ITenantContext context,
        string callingAeTitle,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        GatewayPermissionGuard.Require(context, GatewayPermissionGuard.ReadPermission);
        var tenantId = RequireTenant(context);
        var normalized = AeTitleRules.Normalize(callingAeTitle);
        var binding = await _store.FindBindingByAeAsync(tenantId, normalized, cancellationToken).ConfigureAwait(false);
        return binding?.GatewayId;
    }

    private static Guid RequireTenant(ITenantContext context)
    {
        if (context.TenantId == Guid.Empty)
            throw new InvalidOperationException("缺少有效租户上下文。");
        return context.TenantId;
    }
}

/// <summary>Gateway 回调 Profile 预登记服务：仅白名单字段、非法值拒绝、无明文密钥。</summary>
public sealed class GatewayCallbackProfileService
{
    private readonly IGatewayStore _store;
    private readonly TimeProvider _timeProvider;

    public GatewayCallbackProfileService(IGatewayStore store, TimeProvider? timeProvider = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public async Task<GatewayCallbackProfileResponse> SaveAsync(
        ITenantContext context,
        GatewayCallbackProfileRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(request);
        GatewayPermissionGuard.Require(context, GatewayPermissionGuard.ManagePermission);
        var tenantId = RequireTenant(context);
        _ = await _store.FindAsync(tenantId, request.GatewayId, cancellationToken).ConfigureAwait(false)
            ?? throw new GatewayNotFoundException(request.GatewayId);

        var existing = await _store.FindCallbackProfileAsync(tenantId, request.GatewayId, cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            var created = new GatewayCallbackProfile(
                tenantId,
                Guid.NewGuid(),
                request.GatewayId,
                request.CallbackAeTitle,
                request.Host,
                request.Port,
                request.TlsFingerprintSha256,
                request.MaxConcurrency,
                _timeProvider.GetUtcNow());
            await _store.AddCallbackProfileAsync(created, cancellationToken).ConfigureAwait(false);
            return ToResponse(created);
        }

        existing.Update(
            request.CallbackAeTitle,
            request.Host,
            request.Port,
            request.TlsFingerprintSha256,
            request.MaxConcurrency);
        await _store.SaveCallbackProfileAsync(existing, cancellationToken).ConfigureAwait(false);
        return ToResponse(existing);
    }

    public async Task<GatewayCallbackProfileResponse?> GetAsync(
        ITenantContext context,
        Guid gatewayId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        GatewayPermissionGuard.Require(context, GatewayPermissionGuard.ReadPermission);
        var tenantId = RequireTenant(context);
        var profile = await _store.FindCallbackProfileAsync(tenantId, gatewayId, cancellationToken).ConfigureAwait(false);
        return profile is null ? null : ToResponse(profile);
    }

    private static Guid RequireTenant(ITenantContext context)
    {
        if (context.TenantId == Guid.Empty)
            throw new InvalidOperationException("缺少有效租户上下文。");
        return context.TenantId;
    }

    private static GatewayCallbackProfileResponse ToResponse(GatewayCallbackProfile profile) =>
        new(
            profile.Id,
            profile.GatewayId,
            profile.CallbackAeTitle,
            profile.Host,
            profile.Port,
            profile.TlsFingerprintSha256,
            profile.MaxConcurrency,
            profile.RegisteredAt);
}

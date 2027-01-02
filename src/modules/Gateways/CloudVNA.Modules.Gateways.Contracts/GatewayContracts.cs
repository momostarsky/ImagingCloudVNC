namespace CloudVNA.Modules.Gateways.Contracts;

/// <summary>
/// Gateway 注册请求契约：不包含 tenantId/凭据/私钥字段，租户归属仅由服务端认证上下文决定。
/// 生产 JSON 绑定启用 additionalProperties:false，未知字段（含 tenantId/privateKey）返回 400。
/// </summary>
public sealed record GatewayRegistrationRequest(string Name);

public sealed record GatewayResponse(
    Guid Id,
    string Name,
    string Status,
    DateTimeOffset RegisteredAt,
    DateTimeOffset UpdatedAt);

public sealed record CallingAeBindingRequest(Guid GatewayId, string CallingAeTitle);

public sealed record CallingAeBindingResponse(Guid Id, Guid GatewayId, string CallingAeTitle, DateTimeOffset BoundAt);

/// <summary>回调 Profile 白名单字段契约；不含任何密钥/口令/私钥字段。</summary>
public sealed record GatewayCallbackProfileRequest(
    Guid GatewayId,
    string CallbackAeTitle,
    string Host,
    int Port,
    string TlsFingerprintSha256,
    int MaxConcurrency);

public sealed record GatewayCallbackProfileResponse(
    Guid Id,
    Guid GatewayId,
    string CallbackAeTitle,
    string Host,
    int Port,
    string TlsFingerprintSha256,
    int MaxConcurrency,
    DateTimeOffset RegisteredAt);

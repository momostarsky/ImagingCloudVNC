using System.Text.Json;
using CloudVNA.Modules.Ingestion.Application.Security;
using Microsoft.AspNetCore.Connections.Features;

namespace CloudVNA.IngestionHost;

public sealed class GatewayMtlsMiddleware
{
    public const string TenantIdItemKey = "CloudVNA.Gateway.TenantId";
    public const string GatewayIdItemKey = "CloudVNA.Gateway.GatewayId";
    public const string CredentialIdItemKey = "CloudVNA.Gateway.CredentialId";
    public const string DerSha256ItemKey = "CloudVNA.Gateway.DerSha256";
    public const string GatewayPathPrefix = "/api/v1/gateway";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly RequestDelegate _next;
    private readonly GatewayMtlsAuthenticator _authenticator;
    private readonly GatewayRateLimiter _rateLimiter;

    public GatewayMtlsMiddleware(
        RequestDelegate next,
        GatewayMtlsAuthenticator authenticator,
        GatewayRateLimiter rateLimiter)
    {
        _next = next ?? throw new ArgumentNullException(nameof(next));
        _authenticator = authenticator ?? throw new ArgumentNullException(nameof(authenticator));
        _rateLimiter = rateLimiter ?? throw new ArgumentNullException(nameof(rateLimiter));
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (!context.Request.Path.StartsWithSegments(GatewayPathPrefix))
        {
            await _next(context).ConfigureAwait(false);
            return;
        }

        // 仅信任实际 TLS 连接上的客户端证书；外部伪造的证书/转发头不参与身份判定。
        context.Request.Headers.Remove("X-Client-Cert");

        if (!context.Request.IsHttps)
        {
            await WriteProblemAsync(
                context,
                IngestionProblemFactory.Create(
                    new GatewaySecurityError(403, "TLS_REQUIRED", "必须使用 HTTPS", "Gateway 接入仅允许通过 HTTPS TLS 连接。"),
                    context.TraceIdentifier)).ConfigureAwait(false);
            return;
        }

        var handshake = context.Features.Get<ITlsHandshakeFeature>();
        if (handshake is not null)
        {
            var negotiatedSuite = handshake.NegotiatedCipherSuite.ToString();
            var tlsDecision = TlsSecurityPolicy.Evaluate(
                handshake.Protocol.ToString(),
                negotiatedSuite,
                negotiatedSuite);
            if (!tlsDecision.Allowed)
            {
                await WriteProblemAsync(context, IngestionProblemFactory.TlsRejected(tlsDecision, context.TraceIdentifier)).ConfigureAwait(false);
                return;
            }
        }

        byte[]? certificateDer = null;
        var clientCertificate = await context.Connection.GetClientCertificateAsync(context.RequestAborted).ConfigureAwait(false);
        if (clientCertificate is not null)
        {
            certificateDer = clientCertificate.RawData;
        }

        var authentication = await _authenticator.AuthenticateAsync(certificateDer, context.RequestAborted).ConfigureAwait(false);
        if (!authentication.Allowed)
        {
            await WriteProblemAsync(
                context,
                IngestionProblemFactory.Create(
                    authentication.Error ?? new GatewaySecurityError(403, "MTLS_REJECTED", "客户端证书认证失败", "客户端证书未通过认证。"),
                    context.TraceIdentifier)).ConfigureAwait(false);
            return;
        }

        var rateLimit = _rateLimiter.TryAcquire(authentication.TenantId, authentication.GatewayId);
        context.Response.Headers["RateLimit-Limit"] = rateLimit.Limit.ToString(System.Globalization.CultureInfo.InvariantCulture);
        context.Response.Headers["RateLimit-Remaining"] = rateLimit.Remaining.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (!rateLimit.Allowed)
        {
            var retryAfterSeconds = Math.Max(1, (int)Math.Ceiling(rateLimit.RetryAfter.TotalSeconds));
            context.Response.Headers.RetryAfter = retryAfterSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
            await WriteProblemAsync(context, IngestionProblemFactory.RateLimited(rateLimit, context.TraceIdentifier)).ConfigureAwait(false);
            return;
        }

        context.Items[TenantIdItemKey] = authentication.TenantId;
        context.Items[GatewayIdItemKey] = authentication.GatewayId;
        context.Items[CredentialIdItemKey] = authentication.CredentialId;
        context.Items[DerSha256ItemKey] = authentication.DerSha256;
        await _next(context).ConfigureAwait(false);
    }

    private static async Task WriteProblemAsync(HttpContext context, IngestionProblemPayload payload)
    {
        context.Response.StatusCode = payload.Status;
        context.Response.ContentType = "application/problem+json; charset=utf-8";
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        await context.Response.WriteAsync(JsonSerializer.Serialize(payload, JsonOptions), context.RequestAborted).ConfigureAwait(false);
    }
}

public static class GatewayMtlsMiddlewareExtensions
{
    public static IApplicationBuilder UseGatewayMtlsSecurity(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        return app.UseMiddleware<GatewayMtlsMiddleware>();
    }
}

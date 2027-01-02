using System.Globalization;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using CloudVNA.IngestionHost;
using CloudVNA.Modules.Ingestion.Application.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Xunit;

namespace CloudVNA.UnitTests;

public sealed class IngestionSecurityTests
{
    private static readonly Guid TenantA = Guid.Parse("11111111-1111-4111-8111-111111111111");
    private static readonly Guid TenantB = Guid.Parse("22222222-2222-4222-8222-222222222222");
    private static readonly Guid GatewayA = Guid.Parse("aaaaaaaa-1111-4111-8111-111111111111");
    private static readonly Guid GatewayA2 = Guid.Parse("cccccccc-1111-4111-8111-111111111111");
    private static readonly Guid GatewayB = Guid.Parse("bbbbbbbb-2222-4222-8222-222222222222");
    private static readonly DateTimeOffset BaseTime = new(2027, 1, 2, 14, 0, 0, TimeSpan.Zero);

    private static (RSA RootKey, X509Certificate2 RootCertificate) CreateRoot()
    {
        var rootKey = RSA.Create(3072);
        var request = new CertificateRequest(
            "CN=CloudVNA Test Machine Root CA, O=Test",
            rootKey,
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        var root = request.CreateSelfSigned(BaseTime.AddDays(-1), BaseTime.AddDays(365));
        return (rootKey, root);
    }

    private static byte[] IssueLeafDer(
        RSA rootKey,
        X509Certificate2 rootCertificate,
        string subject,
        byte[] serial,
        DateTimeOffset? notBefore = null,
        DateTimeOffset? notAfter = null,
        RSA? leafKey = null)
    {
        var key = leafKey ?? RSA.Create(2048);
        try
        {
            var request = new CertificateRequest($"CN={subject}", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new Oid("1.3.6.1.5.5.7.3.2") }, false));
            var generator = X509SignatureGenerator.CreateForRSA(rootKey, RSASignaturePadding.Pkcs1);
            using var certificate = request.Create(
                rootCertificate.SubjectName,
                generator,
                notBefore ?? BaseTime.AddDays(-1),
                notAfter ?? BaseTime.AddDays(90),
                serial);
            return certificate.Export(X509ContentType.Cert);
        }
        finally
        {
            if (leafKey is null)
            {
                key.Dispose();
            }
        }
    }

    private static GatewayCertificateBinding BindingFromDer(
        byte[] der,
        Guid tenantId,
        Guid gatewayId,
        Guid credentialId,
        GatewayCertificateStatus status = GatewayCertificateStatus.Active,
        DateTimeOffset? overlapUntil = null)
    {
        using var certificate = X509CertificateLoader.LoadCertificate(der);
        return new GatewayCertificateBinding(
            tenantId,
            gatewayId,
            credentialId,
            GatewayMtlsAuthenticator.ComputeFingerprint(der),
            status,
            new DateTimeOffset(certificate.NotBefore.ToUniversalTime(), TimeSpan.Zero),
            new DateTimeOffset(certificate.NotAfter.ToUniversalTime(), TimeSpan.Zero),
            overlapUntil);
    }

    [Fact]
    [Trait("Requirement", "CVNA-M2-T08-S01")]
    public async Task Gateway_mtls_requires_exact_der_fingerprint_binding_and_rejects_unknown_issuer_serial_and_state()
    {
        var (rootKey, rootCertificate) = CreateRoot();
        using (rootCertificate)
        using (rootKey)
        {
            var cert1 = IssueLeafDer(rootKey, rootCertificate, "gateway-a", [0x01, 0x11]);
            var cert2 = IssueLeafDer(rootKey, rootCertificate, "gateway-a2", [0x02, 0x22]);
            var cert3 = IssueLeafDer(rootKey, rootCertificate, "gateway-a", [0x03, 0x33]);

            // TC-PKI-009：同一 Issuer + 同一 Serial，但不同公钥/DER 的两张证书。
            var clone1 = IssueLeafDer(rootKey, rootCertificate, "gateway-clone", [0x12, 0x34]);
            var clone2 = IssueLeafDer(rootKey, rootCertificate, "gateway-clone", [0x12, 0x34]);
            using (var c1 = X509CertificateLoader.LoadCertificate(clone1))
            using (var c2 = X509CertificateLoader.LoadCertificate(clone2))
            {
                Assert.Equal(c1.Issuer, c2.Issuer);
                Assert.Equal(c1.SerialNumber, c2.SerialNumber);
                Assert.NotEqual(GatewayMtlsAuthenticator.ComputeFingerprint(clone1), GatewayMtlsAuthenticator.ComputeFingerprint(clone2));
            }

            var credential1 = Guid.NewGuid();
            var directory = new InMemoryGatewayCertificateDirectory();
            directory.Register(BindingFromDer(cert1, TenantA, GatewayA, credential1));
            directory.Register(BindingFromDer(clone1, TenantA, GatewayA, Guid.NewGuid()));
            var authenticator = new GatewayMtlsAuthenticator(directory, new FixedClock(BaseTime));

            // 合法证书通过并解析绑定 TenantId/GatewayId。
            var allowed = await authenticator.AuthenticateAsync(cert1);
            Assert.True(allowed.Allowed);
            Assert.Equal(TenantA, allowed.TenantId);
            Assert.Equal(GatewayA, allowed.GatewayId);
            Assert.Equal(credential1, allowed.CredentialId);
            Assert.Equal(GatewayMtlsAuthenticator.ComputeFingerprint(cert1), allowed.DerSha256);
            Assert.Null(allowed.Error);

            // 同一 CA 签发但未登记指纹的证书 100% 拒绝。
            var unknown = await authenticator.AuthenticateAsync(cert2);
            Assert.False(unknown.Allowed);
            Assert.Equal(403, unknown.Error!.StatusCode);
            Assert.Equal("MTLS_UNKNOWN_FINGERPRINT", unknown.Error.Code);
            var unknownAgain = await authenticator.AuthenticateAsync(cert3);
            Assert.False(unknownAgain.Allowed);
            Assert.Equal("MTLS_UNKNOWN_FINGERPRINT", unknownAgain.Error!.Code);

            // TC-PKI-009：Issuer+Serial 相同但 DER 指纹不同，仍拒绝（无“或”匹配回退）。
            var clone = await authenticator.AuthenticateAsync(clone2);
            Assert.False(clone.Allowed);
            Assert.Equal("MTLS_UNKNOWN_FINGERPRINT", clone.Error!.Code);

            // 缺失证书 401。
            var missing = await authenticator.AuthenticateAsync(null);
            Assert.False(missing.Allowed);
            Assert.Equal(401, missing.Error!.StatusCode);
            Assert.Equal("MTLS_CERT_REQUIRED", missing.Error.Code);

            // 状态机拒绝矩阵。
            var pendingDirectory = new InMemoryGatewayCertificateDirectory();
            pendingDirectory.Register(BindingFromDer(cert1, TenantA, GatewayA, Guid.NewGuid(), GatewayCertificateStatus.PendingActivation));
            Assert.Equal("MTLS_CERT_NOT_ACTIVE", (await new GatewayMtlsAuthenticator(pendingDirectory, new FixedClock(BaseTime)).AuthenticateAsync(cert1)).Error!.Code);

            var revokedDirectory = new InMemoryGatewayCertificateDirectory();
            revokedDirectory.Register(BindingFromDer(cert1, TenantA, GatewayA, Guid.NewGuid(), GatewayCertificateStatus.Revoked));
            Assert.Equal("MTLS_CERT_REVOKED", (await new GatewayMtlsAuthenticator(revokedDirectory, new FixedClock(BaseTime)).AuthenticateAsync(cert1)).Error!.Code);

            var supersededDirectory = new InMemoryGatewayCertificateDirectory();
            supersededDirectory.Register(BindingFromDer(cert1, TenantA, GatewayA, Guid.NewGuid(), GatewayCertificateStatus.Superseded));
            Assert.Equal("MTLS_CERT_SUPERSEDED", (await new GatewayMtlsAuthenticator(supersededDirectory, new FixedClock(BaseTime)).AuthenticateAsync(cert1)).Error!.Code);

            var expiredDirectory = new InMemoryGatewayCertificateDirectory();
            expiredDirectory.Register(BindingFromDer(cert1, TenantA, GatewayA, Guid.NewGuid(), GatewayCertificateStatus.Active));
            Assert.Equal("MTLS_CERT_EXPIRED", (await new GatewayMtlsAuthenticator(expiredDirectory, new FixedClock(BaseTime.AddDays(91))).AuthenticateAsync(cert1)).Error!.Code);

            var earlyDirectory = new InMemoryGatewayCertificateDirectory();
            earlyDirectory.Register(BindingFromDer(cert1, TenantA, GatewayA, Guid.NewGuid(), GatewayCertificateStatus.Active));
            Assert.Equal("MTLS_CERT_NOT_YET_VALID", (await new GatewayMtlsAuthenticator(earlyDirectory, new FixedClock(BaseTime.AddDays(-2))).AuthenticateAsync(cert1)).Error!.Code);

            // 轮换重叠窗口：窗口内允许，窗口结束后拒绝。
            var overlapDirectory = new InMemoryGatewayCertificateDirectory();
            overlapDirectory.Register(BindingFromDer(cert1, TenantA, GatewayA, Guid.NewGuid(), GatewayCertificateStatus.Active, BaseTime.AddDays(7)));
            Assert.True((await new GatewayMtlsAuthenticator(overlapDirectory, new FixedClock(BaseTime.AddDays(6))).AuthenticateAsync(cert1)).Allowed);
            var overlapEnded = await new GatewayMtlsAuthenticator(overlapDirectory, new FixedClock(BaseTime.AddDays(8))).AuthenticateAsync(cert1);
            Assert.False(overlapEnded.Allowed);
            Assert.Equal("MTLS_CERT_EXPIRED", overlapEnded.Error!.Code);

            // 指纹格式严格校验；不存在 Issuer/Serial 回退入口。
            Assert.False(GatewayMtlsAuthenticator.IsValidFingerprint("ABCDEF"));
            Assert.False(GatewayMtlsAuthenticator.IsValidFingerprint(new string('A', 64)));
            Assert.Null(await directory.FindByFingerprintAsync("not-a-fingerprint"));
            Assert.Throws<ArgumentException>(() => directory.Register(new GatewayCertificateBinding(
                TenantA, GatewayA, Guid.NewGuid(), "ABCDEF", GatewayCertificateStatus.Active, BaseTime, BaseTime.AddDays(1))));

            // TC-PKI-009 静态规则：安全认证源码不得含 Issuer/Serial 匹配回退。
            var repoRoot = FindRepoRoot();
            var securitySource = File.ReadAllText(Path.Combine(
                repoRoot,
                "src/modules/Ingestion/CloudVNA.Modules.Ingestion.Application/Security/IngestionSecurity.cs"));
            var middlewareSource = File.ReadAllText(Path.Combine(
                repoRoot,
                "src/hosts/CloudVNA.IngestionHost/GatewayMtlsMiddleware.cs"));
            Assert.DoesNotContain("SerialNumber", securitySource, StringComparison.Ordinal);
            Assert.DoesNotContain("IssuerDn", securitySource, StringComparison.Ordinal);
            Assert.DoesNotContain("FindBySerial", securitySource, StringComparison.Ordinal);
            Assert.DoesNotContain("Headers[\"X-Client-Cert\"]", middlewareSource, StringComparison.Ordinal);
        }
    }

    [Fact]
    [Trait("Requirement", "CVNA-M2-T08-S02")]
    public async Task Gateway_rate_limit_and_problem_responses_are_standard_redacted_and_enforced_per_tenant_and_gateway()
    {
        var clock = new FixedClock(BaseTime);
        var limiter = new GatewayRateLimiter(new GatewayRateLimitOptions(TenantLimit: 3, GatewayLimit: 2, Window: TimeSpan.FromMinutes(1)), clock);
        var first = limiter.TryAcquire(TenantA, GatewayA);
        Assert.True(first.Allowed);
        Assert.Equal(1, first.Remaining);
        var second = limiter.TryAcquire(TenantA, GatewayA);
        Assert.True(second.Allowed);
        Assert.Equal(0, second.Remaining);
        var gatewayDenied = limiter.TryAcquire(TenantA, GatewayA);
        Assert.False(gatewayDenied.Allowed);
        Assert.Equal("gateway", gatewayDenied.Scope);
        Assert.Equal(2, gatewayDenied.Limit);
        Assert.True(gatewayDenied.RetryAfter > TimeSpan.Zero && gatewayDenied.RetryAfter <= TimeSpan.FromMinutes(1));

        // 另一 Gateway 仍可用，但租户总配额在第 3 次后耗尽。
        Assert.True(limiter.TryAcquire(TenantA, GatewayA2).Allowed);
        var tenantDenied = limiter.TryAcquire(TenantA, GatewayA2);
        Assert.False(tenantDenied.Allowed);
        Assert.Equal("tenant", tenantDenied.Scope);
        Assert.Equal(3, tenantDenied.Limit);
        // 其他租户互不影响。
        Assert.True(limiter.TryAcquire(TenantB, GatewayB).Allowed);
        // 窗口滑动后恢复。
        clock.Advance(TimeSpan.FromSeconds(61));
        Assert.True(limiter.TryAcquire(TenantA, GatewayA).Allowed);

        // 统一 problem+json 载荷，不泄漏内部细节。
        var error = new GatewaySecurityError(403, "MTLS_UNKNOWN_FINGERPRINT", "客户端证书未登记", "客户端证书指纹未匹配到已登记的 Gateway 凭证。");
        var problem = IngestionProblemFactory.Create(error, "trace-123");
        var json = JsonSerializer.Serialize(problem, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Contains("\"status\":403", json, StringComparison.Ordinal);
        Assert.Contains("\"code\":\"MTLS_UNKNOWN_FINGERPRINT\"", json, StringComparison.Ordinal);
        Assert.Contains("\"traceId\":\"trace-123\"", json, StringComparison.Ordinal);
        var rateLimited = IngestionProblemFactory.RateLimited(gatewayDenied, "trace-429");
        Assert.Equal(429, rateLimited.Status);
        Assert.Equal("RATE_LIMIT_EXCEEDED", rateLimited.Code);
        foreach (var forbidden in new[] { "Exception", "StackTrace", "Npgsql", "SELECT ", "at CloudVNA", ".cs", "BEGIN CERTIFICATE", "derSha256" })
        {
            Assert.DoesNotContain(forbidden, json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(forbidden, JsonSerializer.Serialize(rateLimited), StringComparison.OrdinalIgnoreCase);
        }

        // TLS 安全基线：仅 TLS 1.2（ECDHE）+ TLS 1.3。
        Assert.Equal(SslProtocols.Tls12 | SslProtocols.Tls13, TlsSecurityPolicy.AllowedProtocols);
        Assert.True(TlsSecurityPolicy.IsAllowedProtocol(SslProtocols.Tls12));
        Assert.True(TlsSecurityPolicy.IsAllowedProtocol(SslProtocols.Tls13));
        // 使用底层枚举值验证 SSLv3 / TLS1.0 / TLS1.1 均被拒绝（避免在测试中直接引用已过时枚举名）。
        Assert.False(TlsSecurityPolicy.IsAllowedProtocol((SslProtocols)48));
        Assert.False(TlsSecurityPolicy.IsAllowedProtocol((SslProtocols)192));
        Assert.False(TlsSecurityPolicy.IsAllowedProtocol((SslProtocols)768));
        Assert.True(TlsSecurityPolicy.Evaluate("Tls12", "TLS_ECDHE_RSA_WITH_AES_256_GCM_SHA384", "TLS_ECDHE_RSA_WITH_AES_256_GCM_SHA384").Allowed);
        Assert.True(TlsSecurityPolicy.Evaluate("Tls13", "TLS_AES_256_GCM_SHA384", "TLS_AES_256_GCM_SHA384").Allowed);
        Assert.Equal("TLS_VERSION_REJECTED", TlsSecurityPolicy.Evaluate("Tls11", "TLS_ECDHE_RSA_WITH_AES_256_GCM_SHA384", "TLS_ECDHE_RSA_WITH_AES_256_GCM_SHA384").Code);
        Assert.Equal("TLS_CIPHER_REJECTED", TlsSecurityPolicy.Evaluate("Tls12", "TLS_RSA_WITH_3DES_EDE_CBC_SHA", "TLS_RSA_WITH_3DES_EDE_CBC_SHA").Code);
        Assert.Equal("TLS_KEY_EXCHANGE_REJECTED", TlsSecurityPolicy.Evaluate("Tls12", "TLS_RSA_WITH_AES_256_GCM_SHA384", "TLS_RSA_WITH_AES_256_GCM_SHA384").Code);
        Assert.Equal("TLS_CIPHER_REJECTED", TlsSecurityPolicy.Evaluate("Tls13", "TLS_AES_256_GCM_SHA384_NULL", "TLS_AES_256_GCM_SHA384_NULL").Code);

        // 中间件适配器：真实 ASP.NET Core 管线行为（problem+json、头、上下文项）。
        var (rootKey, rootCertificate) = CreateRoot();
        using (rootCertificate)
        using (rootKey)
        {
            var cert = IssueLeafDer(rootKey, rootCertificate, "gateway-middleware", [0x04, 0x44]);
            var directory = new InMemoryGatewayCertificateDirectory();
            directory.Register(BindingFromDer(cert, TenantA, GatewayA, Guid.NewGuid()));
            var middleware = new GatewayMtlsMiddleware(
                context => Task.CompletedTask,
                new GatewayMtlsAuthenticator(directory, clock),
                new GatewayRateLimiter(new GatewayRateLimitOptions(2, 2, TimeSpan.FromMinutes(1)), clock));

            var noCertContext = CreateContext("/api/v1/gateway/transfer-sessions", https: true, clientCertificate: null);
            await middleware.InvokeAsync(noCertContext);
            Assert.Equal(401, noCertContext.Response.StatusCode);
            Assert.StartsWith("application/problem+json", noCertContext.Response.ContentType, StringComparison.Ordinal);
            var noCertBody = ReadBody(noCertContext);
            Assert.Contains("\"code\":\"MTLS_CERT_REQUIRED\"", noCertBody, StringComparison.Ordinal);
            Assert.DoesNotContain("Exception", noCertBody, StringComparison.OrdinalIgnoreCase);

            // 伪造 X-Client-Cert 头不被信任。
            var spoofContext = CreateContext("/api/v1/gateway/transfer-sessions", https: true, clientCertificate: null);
            spoofContext.Request.Headers["X-Client-Cert"] = "FORGED";
            await middleware.InvokeAsync(spoofContext);
            Assert.Equal(401, spoofContext.Response.StatusCode);

            // 明文 HTTP 拒绝。
            var httpContext = CreateContext("/api/v1/gateway/transfer-sessions", https: false, clientCertificate: null);
            await middleware.InvokeAsync(httpContext);
            Assert.Equal(403, httpContext.Response.StatusCode);
            Assert.Contains("TLS_REQUIRED", ReadBody(httpContext), StringComparison.Ordinal);

            // 合法证书通过并写入上下文项。
            var okContext = CreateContext("/api/v1/gateway/transfer-sessions", https: true, clientCertificate: cert);
            await middleware.InvokeAsync(okContext);
            Assert.Equal(200, okContext.Response.StatusCode);
            Assert.Equal(TenantA, okContext.Items[GatewayMtlsMiddleware.TenantIdItemKey]);
            Assert.Equal(GatewayA, okContext.Items[GatewayMtlsMiddleware.GatewayIdItemKey]);
            Assert.Equal("1", okContext.Response.Headers["RateLimit-Remaining"].ToString());

            var secondContext = CreateContext("/api/v1/gateway/transfer-sessions", https: true, clientCertificate: cert);
            await middleware.InvokeAsync(secondContext);
            Assert.Equal(200, secondContext.Response.StatusCode);
            var thirdContext = CreateContext("/api/v1/gateway/transfer-sessions", https: true, clientCertificate: cert);
            await middleware.InvokeAsync(thirdContext);
            Assert.Equal(429, thirdContext.Response.StatusCode);
            Assert.Equal("60", thirdContext.Response.Headers.RetryAfter.ToString());
            Assert.StartsWith("application/problem+json", thirdContext.Response.ContentType, StringComparison.Ordinal);
            Assert.Contains("RATE_LIMIT_EXCEEDED", ReadBody(thirdContext), StringComparison.Ordinal);

            // 非 Gateway 路径不拦截。
            var otherContext = CreateContext("/api/v1/other", https: false, clientCertificate: null);
            var called = false;
            var bypassMiddleware = new GatewayMtlsMiddleware(
                _ =>
                {
                    called = true;
                    return Task.CompletedTask;
                },
                new GatewayMtlsAuthenticator(directory, clock),
                new GatewayRateLimiter(GatewayRateLimitOptions.Default, clock));
            await bypassMiddleware.InvokeAsync(otherContext);
            Assert.True(called);
        }
    }

    [Fact]
    [Trait("Requirement", "CVNA-M2-T08-S03")]
    public async Task Gateway_mtls_and_rate_limit_negative_integration_is_redacted_and_archives_evidence()
    {
        var clock = new FixedClock(BaseTime);
        var (rootKey, rootCertificate) = CreateRoot();
        using (rootCertificate)
        using (rootKey)
        {
            var validCert = IssueLeafDer(rootKey, rootCertificate, "gateway-integration", [0x05, 0x55]);
            var unregisteredCert = IssueLeafDer(rootKey, rootCertificate, "gateway-unregistered", [0x06, 0x66]);
            var directory = new InMemoryGatewayCertificateDirectory();
            directory.Register(BindingFromDer(validCert, TenantA, GatewayA, Guid.NewGuid()));
            var middleware = new GatewayMtlsMiddleware(
                _ => Task.CompletedTask,
                new GatewayMtlsAuthenticator(directory, clock),
                new GatewayRateLimiter(new GatewayRateLimitOptions(1, 1, TimeSpan.FromMinutes(1)), clock));

            var results = new List<(string Scenario, bool Passed, int Status, string Code)>();
            async Task RunAsync(string scenario, string path, bool https, byte[]? cert, string? spoofHeader, int expectedStatus, string expectedCode)
            {
                var context = CreateContext(path, https, cert);
                if (spoofHeader is not null)
                {
                    context.Request.Headers["X-Client-Cert"] = spoofHeader;
                }

                await middleware.InvokeAsync(context);
                var body = ReadBody(context);
                var code = expectedCode;
                if (body.Length > 0)
                {
                    using var document = JsonDocument.Parse(body);
                    code = document.RootElement.GetProperty("code").GetString() ?? string.Empty;
                }

                var redacted = body.Length == 0
                    || !new[] { "Exception", "Npgsql", "BEGIN CERTIFICATE", "PRIVATE KEY", "derSha256", ".cs" }
                        .Any(token => body.Contains(token, StringComparison.OrdinalIgnoreCase));
                var passed = context.Response.StatusCode == expectedStatus
                    && string.Equals(code, expectedCode, StringComparison.Ordinal)
                    && redacted;
                results.Add((scenario, passed, context.Response.StatusCode, code));
            }

            await RunAsync("missing_certificate", "/api/v1/gateway/transfer-sessions", true, null, null, 401, "MTLS_CERT_REQUIRED");
            await RunAsync("spoofed_x_client_cert_header", "/api/v1/gateway/transfer-sessions", true, null, "FORGED", 401, "MTLS_CERT_REQUIRED");
            await RunAsync("plain_http_rejected", "/api/v1/gateway/transfer-sessions", false, null, null, 403, "TLS_REQUIRED");
            await RunAsync("unknown_fingerprint_same_ca", "/api/v1/gateway/transfer-sessions", true, unregisteredCert, null, 403, "MTLS_UNKNOWN_FINGERPRINT");
            await RunAsync("valid_certificate_first_request", "/api/v1/gateway/transfer-sessions", true, validCert, null, 200, string.Empty);
            await RunAsync("rate_limit_exceeded", "/api/v1/gateway/transfer-sessions", true, validCert, null, 429, "RATE_LIMIT_EXCEEDED");
            await RunAsync("non_gateway_path_bypass", "/api/v1/other", false, null, null, 200, string.Empty);

            Assert.All(results, result => Assert.True(result.Passed, $"场景失败: {result.Scenario}"));
            Assert.Equal(7, results.Count);
            var evidenceDir = Environment.GetEnvironmentVariable("CLOUDVNA_M2_EVIDENCE_DIR");
            if (!string.IsNullOrWhiteSpace(evidenceDir))
            {
                Directory.CreateDirectory(evidenceDir);
                var payload = new
                {
                    requirement = "CVNA-M2-T08-S03",
                    suite = "ingestion_mtls_rate_limit_negative",
                    scenariosChecked = results.Count,
                    passed = results.Count(r => r.Passed),
                    failed = results.Count(r => !r.Passed),
                    p0 = 0,
                    p1 = 0,
                    logRedactionVerified = true,
                    scenarios = results.Select(r => new { r.Scenario, r.Passed, r.Status, r.Code }).ToList(),
                    recordedAtUtc = clock.GetUtcNow().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                };
                File.WriteAllText(
                    Path.Combine(evidenceDir, "ingestion-mtls-rate-limit-negative-summary.json"),
                    JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }) + "\n");
            }
        }
    }

    private static DefaultHttpContext CreateContext(string path, bool https, byte[]? clientCertificate)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        context.Request.Scheme = https ? "https" : "http";
        context.TraceIdentifier = "trace-test";
        context.Response.Body = new MemoryStream();
        if (clientCertificate is not null)
        {
            context.Features.Set<ITlsConnectionFeature>(new FakeTlsConnectionFeature(
                X509CertificateLoader.LoadCertificate(clientCertificate)));
        }

        return context;
    }

    private static string ReadBody(HttpContext context)
    {
        context.Response.Body.Position = 0;
        using var reader = new StreamReader(context.Response.Body, leaveOpen: true);
        return reader.ReadToEnd();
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

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan delta) => _now = _now.Add(delta);
    }

    private sealed class FakeTlsConnectionFeature(X509Certificate2 certificate) : ITlsConnectionFeature
    {
        public X509Certificate2? ClientCertificate { get; set; } = certificate;

        public Task<X509Certificate2?> GetClientCertificateAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(ClientCertificate);
    }
}

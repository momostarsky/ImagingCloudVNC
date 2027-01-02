using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using CloudVNA.Modules.BuildingBlocks.Domain;
using CloudVNA.Modules.Identity.Application.Pki;
using CloudVNA.Modules.Identity.Domain;
using CloudVNA.Modules.Tenancy.Application.Rbac;
using CloudVNA.Modules.Tenancy.Domain;
using Xunit;

namespace CloudVNA.UnitTests;

public sealed class PkiCertificateTests
{
    private static readonly Guid TenantA = Guid.Parse("11111111-1111-4111-8111-111111111111");
    private static readonly Guid UserId = Guid.Parse("33333333-3333-4333-8333-333333333333");
    private static readonly Guid GatewayId = Guid.Parse("aaaaaaaa-1111-4111-8111-111111111111");
    private static readonly DateTimeOffset BaseTime = new(2027, 1, 2, 13, 0, 0, TimeSpan.Zero);

    private static UserTenantContext Context(params string[] roles) =>
        new(TenantA, UserId, Guid.NewGuid(), RbacAuthorizationService.ResolvePermissions(true, roles));

    private static byte[] CreateCsr(
        Guid gatewayId,
        int rsaBits = 3072,
        bool includeClientAuth = true,
        string? sanGateway = null,
        bool ecdsa = false,
        string? sanUriOverride = null)
    {
        CertificateRequest request;
        IDisposable key;
        if (ecdsa)
        {
            var ec = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            key = ec;
            request = new CertificateRequest("CN=gateway-test", ec, HashAlgorithmName.SHA256);
        }
        else
        {
            var rsa = RSA.Create(rsaBits);
            key = rsa;
            request = new CertificateRequest("CN=gateway-test", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        }

        using (key)
        {
            var san = new SubjectAlternativeNameBuilder();
            var uri = sanUriOverride ?? $"urn:cloudvna:gateway:{sanGateway ?? gatewayId.ToString("D")}";
            san.AddUri(new Uri(uri));
            request.CertificateExtensions.Add(san.Build());
            if (includeClientAuth)
            {
                request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(
                    new OidCollection { new Oid("1.3.6.1.5.5.7.3.2") }, false));
            }

            return request.CreateSigningRequest();
        }
    }

    [Fact]
    [Trait("Requirement", "CVNA-M2-T06-S01")]
    public void Csr_validator_accepts_strong_rsa_and_ecdsa_and_rejects_weak_missing_eku_wrong_san_and_tampered()
    {
        var validator = new CsrValidator();

        var rsaCsr = CreateCsr(GatewayId, rsaBits: 3072);
        var validated = validator.Validate(rsaCsr, GatewayId);
        Assert.Equal(GatewayId, validated.GatewayId);
        Assert.Equal("RSA", validated.KeyAlgorithm);
        Assert.Equal(3072, validated.KeySizeBits);
        Assert.Equal("SHA256", validated.SignatureAlgorithm);
        Assert.Contains($"urn:cloudvna:gateway:{GatewayId:D}", validated.SanUris);
        Assert.Matches("^[0-9a-f]{64}$", validated.DerSha256);
        Assert.Contains("CN=gateway-test", validated.Subject);

        var ecCsr = CreateCsr(GatewayId, ecdsa: true);
        var ecValidated = validator.Validate(ecCsr, GatewayId);
        Assert.Equal("ECDSA", ecValidated.KeyAlgorithm);
        Assert.Equal(256, ecValidated.KeySizeBits);

        var weakRsa = CreateCsr(GatewayId, rsaBits: 2048);
        Assert.Equal("INVALID_CSR", Assert.Throws<CsrValidationException>(() => validator.Validate(weakRsa, GatewayId)).Code);

        var missingEku = CreateCsr(GatewayId, includeClientAuth: false);
        Assert.Throws<CsrValidationException>(() => validator.Validate(missingEku, GatewayId));

        var wrongGateway = CreateCsr(GatewayId, sanGateway: Guid.NewGuid().ToString("D"));
        Assert.Throws<CsrValidationException>(() => validator.Validate(wrongGateway, GatewayId));

        var wrongUri = CreateCsr(GatewayId, sanUriOverride: "https://evil.example/gateway");
        Assert.Throws<CsrValidationException>(() => validator.Validate(wrongUri, GatewayId));

        var tampered = rsaCsr.ToArray();
        tampered[^1] ^= 0xFF;
        Assert.Throws<CsrValidationException>(() => validator.Validate(tampered, GatewayId));

        Assert.Throws<CsrValidationException>(() => validator.Validate([], GatewayId));
        Assert.Throws<CsrValidationException>(() => validator.Validate([1, 2, 3, 4], GatewayId));
        Assert.Throws<CsrValidationException>(() => validator.Validate(null, GatewayId));
        Assert.Throws<ArgumentException>(() => validator.Validate(rsaCsr, Guid.Empty));
    }

    [Fact]
    [Trait("Requirement", "CVNA-M2-T06-S02")]
    public async Task Machine_ca_signs_csr_creates_pending_credential_without_storing_private_key()
    {
        var clock = new FixedClock(BaseTime);
        using var authority = new TestMachineCertificateAuthority();
        var store = new InMemoryCertificateCredentialStore();
        var service = new CertificateAuthorityService(
            new CsrValidator(),
            authority,
            store,
            (_, gatewayId, _) => Task.FromResult(gatewayId == GatewayId),
            clock);
        var admin = Context(RoleCodes.HospitalAdmin);
        var doctor = Context(RoleCodes.Doctor);

        var csr = CreateCsr(GatewayId);
        await Assert.ThrowsAsync<CertificateAuthorizationException>(() =>
            service.IssueAsync(doctor, GatewayId, csr));
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            service.IssueAsync(admin, Guid.NewGuid(), csr));
        await Assert.ThrowsAsync<CsrValidationException>(() =>
            service.IssueAsync(admin, GatewayId, CreateCsr(GatewayId, rsaBits: 2048)));

        var issued = await service.IssueAsync(admin, GatewayId, csr, TimeSpan.FromDays(90));
        var credential = issued.Credential;
        Assert.Equal(TenantA, credential.TenantId);
        Assert.Equal(GatewayId, credential.GatewayId);
        Assert.Equal(CertificateStatus.PendingActivation, credential.Status);
        Assert.False(credential.IsUsable(BaseTime));
        Assert.Equal(Convert.ToHexString(SHA256.HashData(credential.CertificateDer)).ToLowerInvariant(), credential.DerSha256);
        Assert.Matches("^[0-9a-f]{64}$", credential.DerSha256);
        Assert.NotEmpty(credential.SerialNumber);
        Assert.NotEmpty(credential.SubjectDn);
        Assert.NotEmpty(credential.IssuerDn);
        Assert.True(credential.NotAfter > credential.NotBefore);
        Assert.Single(issued.ChainDer);
        using (var root = X509CertificateLoader.LoadCertificate(issued.ChainDer[0]))
        {
            Assert.False(root.HasPrivateKey);
            Assert.Contains("CloudVNA Local Test Machine Root CA", root.Subject, StringComparison.Ordinal);
        }

        using (var leaf = X509CertificateLoader.LoadCertificate(credential.CertificateDer))
        {
            Assert.False(leaf.HasPrivateKey);
            Assert.Equal(credential.SerialNumber, leaf.SerialNumber.ToLowerInvariant());
        }

        var found = await store.FindByDerSha256Async(TenantA, credential.DerSha256);
        Assert.NotNull(found);
        Assert.Equal(credential.Id, found!.Id);
        Assert.Single(await store.ListByGatewayAsync(TenantA, GatewayId));
        Assert.Null(await store.FindByDerSha256Async(Guid.NewGuid(), credential.DerSha256));
        var fetched = await service.GetAsync(admin, credential.Id);
        Assert.Equal(credential.Id, fetched!.Id);
        await Assert.ThrowsAsync<CertificateAuthorizationException>(() => service.GetAsync(doctor, credential.Id));

        // 服务端 CA/凭证模型不暴露私钥字段或私钥内容。
        Assert.DoesNotContain(typeof(TestMachineCertificateAuthority).GetProperties(), p =>
            p.Name.Contains("PrivateKey", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(typeof(CertificateCredential).GetProperties(), p =>
            p.Name.Contains("PrivateKey", StringComparison.OrdinalIgnoreCase) || p.Name.Contains("PrivateKeyPem", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain("PRIVATE KEY", Convert.ToBase64String(credential.CertificateDer), StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "CVNA-M2-T06-S03")]
    public async Task Certificate_activation_moves_pending_to_active_once_with_single_audit_and_rejects_revoked_expired()
    {
        var clock = new MutableClock(BaseTime);
        using var authority = new TestMachineCertificateAuthority();
        var store = new InMemoryCertificateCredentialStore();
        var service = new CertificateAuthorityService(
            new CsrValidator(), authority, store, (_, gatewayId, _) => Task.FromResult(gatewayId == GatewayId), clock);
        var admin = Context(RoleCodes.HospitalAdmin);
        var issued = await service.IssueAsync(admin, GatewayId, CreateCsr(GatewayId), TimeSpan.FromDays(30));
        var credential = issued.Credential;
        Assert.Equal(CertificateStatus.PendingActivation, credential.Status);
        Assert.False(credential.IsUsable(BaseTime));

        var audit = new InMemoryCertificateActivationAuditSink();
        var activation = new CertificateActivationService(store, audit, clock);
        var attempts = await Task.WhenAll(Enumerable.Range(0, 10)
            .Select(_ => Task.Run(() => activation.ActivateAsync(TenantA, credential.DerSha256))));
        Assert.Equal(1, attempts.Count(a => a.Outcome == CertificateActivationOutcome.Activated));
        Assert.Equal(9, attempts.Count(a => a.Outcome == CertificateActivationOutcome.AlreadyActive));
        Assert.Single(audit.Audits);
        Assert.Equal("Activated", audit.Audits[0].Outcome);
        Assert.Equal(credential.Id, audit.Audits[0].CredentialId);
        Assert.Equal(credential.DerSha256, audit.Audits[0].DerSha256);
        Assert.Equal(CertificateStatus.Active, credential.Status);
        Assert.NotNull(credential.ActivatedAt);
        Assert.True(credential.IsUsable(BaseTime));

        // 已激活后再次调用幂等，不新增审计。
        var again = await activation.ActivateAsync(TenantA, credential.DerSha256);
        Assert.Equal(CertificateActivationOutcome.AlreadyActive, again.Outcome);
        Assert.Single(audit.Audits);

        // 已吊销证书激活拒绝。
        var revokedIssued = await service.IssueAsync(admin, GatewayId, CreateCsr(GatewayId), TimeSpan.FromDays(30));
        revokedIssued.Credential.Revoke(BaseTime, "test revocation");
        await store.SaveAsync(revokedIssued.Credential);
        var revokedAttempt = await activation.ActivateAsync(TenantA, revokedIssued.Credential.DerSha256);
        Assert.Equal(CertificateActivationOutcome.Revoked, revokedAttempt.Outcome);
        Assert.Equal(CertificateStatus.Revoked, revokedIssued.Credential.Status);

        // 过期证书激活拒绝。
        var expiredIssued = await service.IssueAsync(admin, GatewayId, CreateCsr(GatewayId), TimeSpan.FromDays(1));
        clock.Advance(TimeSpan.FromDays(2));
        var expiredAttempt = await activation.ActivateAsync(TenantA, expiredIssued.Credential.DerSha256);
        Assert.Equal(CertificateActivationOutcome.Expired, expiredAttempt.Outcome);
        Assert.Equal(CertificateStatus.PendingActivation, expiredIssued.Credential.Status);

        var unknown = await activation.ActivateAsync(TenantA, new string('0', 64));
        Assert.Equal(CertificateActivationOutcome.NotFound, unknown.Outcome);
        Assert.Single(audit.Audits);
        await Assert.ThrowsAsync<ArgumentException>(() => activation.ActivateAsync(Guid.Empty, credential.DerSha256));
        await Assert.ThrowsAsync<ArgumentException>(() => activation.ActivateAsync(TenantA, "bad-hash"));
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class MutableClock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan delta) => _now = _now.Add(delta);
    }
}

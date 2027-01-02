using System.Text;
using System.Text.Json;
using CloudVNA.Modules.Storage.Application.Encryption;
using CloudVNA.Modules.Storage.Application.Security;
using CloudVNA.Modules.Storage.Domain;
using Xunit;
using Xunit.Abstractions;

namespace CloudVNA.UnitTests;

/// <summary>CVNA-M1-T06：凭据加密保护、零回显契约与轮换状态机单元测试。</summary>
public sealed class StorageCredentialProtectionTests(ITestOutputHelper output)
{
    private static readonly Guid TenantId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid ProfileId = Guid.Parse("22222222-2222-4222-8222-222222222222");
    private const string KeyId = "local-credential-kek:v1";
    private const string AccessKey = "AKIA-T06-ACCESS-KEY-0001";
    private const string SecretKey = "T06-SUPER-SECRET-KEY-VALUE";
    private static readonly byte[] Kek = Enumerable.Range(1, 32).Select(i => (byte)i).ToArray();

    [Fact]
    [Trait("Requirement", "CVNA-M1-T06-S01")]
    public async Task Credential_protector_roundtrips_and_never_echoes_plaintext()
    {
        var protector = new StorageCredentialProtector(new FixedKeyProvider(KeyId, Kek));
        var request = new CredentialWriteRequest(AccessKey, SecretKey, "session-token-t06");
        var payload = request.SerializePayload();
        var aad = new CredentialAad(TenantId, ProfileId, 1);

        var envelope = await protector.ProtectAsync(payload, aad, KeyId);
        Assert.Equal(StorageCredential.AlgorithmVersion, envelope.AlgorithmVersion);
        Assert.Equal(KeyId, envelope.KeyId);
        Assert.DoesNotContain(AccessKey, envelope.Ciphertext, StringComparison.Ordinal);
        Assert.DoesNotContain(SecretKey, envelope.Ciphertext, StringComparison.Ordinal);
        Assert.DoesNotContain(SecretKey, envelope.ToString(), StringComparison.Ordinal);

        var decrypted = await protector.UnprotectAsync(envelope, aad);
        Assert.Equal(payload, decrypted);

        var wrongAad = await Assert.ThrowsAsync<StorageEncryptionIntegrityException>(
            () => protector.UnprotectAsync(envelope, new CredentialAad(TenantId, ProfileId, 2)));
        Assert.Contains("AAD", wrongAad.Message, StringComparison.Ordinal);

        var tampered = envelope with
        {
            Ciphertext = Convert.ToBase64String(
                Convert.FromBase64String(envelope.Ciphertext).Select((b, i) => i == 0 ? (byte)(b ^ 0xff) : b).ToArray()),
        };
        await Assert.ThrowsAsync<StorageEncryptionIntegrityException>(
            () => protector.UnprotectAsync(tampered, aad));

        var second = await protector.ProtectAsync(payload, aad, KeyId);
        Assert.NotEqual(envelope.Nonce, second.Nonce);
        Assert.NotEqual(envelope.Ciphertext, second.Ciphertext);

        var requestJson = JsonSerializer.Serialize(request);
        Assert.Equal("{}", requestJson);
        Assert.Equal("CredentialWriteRequest { Redacted = true }", request.ToString());

        var summary = new CredentialSummary(
            Guid.NewGuid(), ProfileId, 1, CredentialStatus.Active, StorageCredential.AlgorithmVersion,
            DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, null, null, true);
        var summaryJson = JsonSerializer.Serialize(summary);
        Assert.DoesNotContain(AccessKey, summaryJson, StringComparison.Ordinal);
        Assert.DoesNotContain(SecretKey, summaryJson, StringComparison.Ordinal);
        Assert.DoesNotContain("session-token-t06", summaryJson, StringComparison.Ordinal);
        Assert.DoesNotContain("\"ciphertext\"", summaryJson, StringComparison.OrdinalIgnoreCase);
        output.WriteLine(
            $"T06_S01_ZERO_ECHO=PASS aad_binding=true tamper_rejected=true request_json_redacted=true " +
            $"summary_fields=9");
    }

    [Fact]
    [Trait("Requirement", "CVNA-M1-T06-S02")]
    public void Credential_rotation_state_machine_guards_transitions_and_window()
    {
        var createdAt = new DateTimeOffset(2027, 1, 2, 0, 0, 0, TimeSpan.Zero);
        var profile = StorageProfile.Create(
            TenantId, ProfileId, "t06-profile", StorageProviderType.S3,
            "https://s3.ap-southeast-1.amazonaws.com", "ap-southeast-1", "cvna-e1-primary", "tenant/t06/",
            "vault://kv/cvna/s3", StorageEncryptionMode.SseKms,
            "arn:aws:kms:ap-southeast-1:123456789012:key/11111111-2222-3333-4444-555555555555",
            false, true, true, StorageLifecycleClass.Standard);
        var credential = StorageCredential.Create(
            profile, Guid.NewGuid(), 1, KeyId,
            Convert.ToBase64String(Enumerable.Repeat((byte)7, 12).ToArray()),
            Convert.ToBase64String(Encoding.UTF8.GetBytes("opaque-ciphertext")),
            Convert.ToBase64String(Enumerable.Repeat((byte)9, 16).ToArray()),
            createdAt);

        Assert.Equal(CredentialStatus.Active, credential.Status);
        Assert.True(credential.IsUsableAt(createdAt));
        Assert.Throws<InvalidOperationException>(() => credential.MarkSuperseded(createdAt));

        var overlapUntil = createdAt.AddHours(24);
        credential.MarkDraining(overlapUntil);
        Assert.Equal(CredentialStatus.Draining, credential.Status);
        Assert.Equal(overlapUntil, credential.OverlapUntil);
        Assert.True(credential.IsUsableAt(overlapUntil.AddSeconds(-1)));
        Assert.False(credential.IsUsableAt(overlapUntil));
        Assert.Throws<InvalidOperationException>(() => credential.MarkDraining(overlapUntil.AddHours(1)));

        credential.MarkSuperseded(createdAt.AddHours(25));
        Assert.Equal(CredentialStatus.Superseded, credential.Status);
        Assert.False(credential.IsUsableAt(createdAt.AddHours(1)));
        Assert.Throws<InvalidOperationException>(() => credential.MarkRevoked(createdAt.AddHours(26)));
        Assert.Throws<InvalidOperationException>(() => credential.RestoreActiveFromDraining());

        var draining = StorageCredential.Create(
            profile, Guid.NewGuid(), 2, KeyId,
            Convert.ToBase64String(Enumerable.Repeat((byte)3, 12).ToArray()),
            Convert.ToBase64String(Encoding.UTF8.GetBytes("opaque-ciphertext-2")),
            Convert.ToBase64String(Enumerable.Repeat((byte)5, 16).ToArray()),
            createdAt);
        draining.MarkDraining(overlapUntil);
        draining.MarkRevoked(createdAt.AddMinutes(5));
        Assert.Equal(CredentialStatus.Revoked, draining.Status);
        Assert.Null(draining.OverlapUntil);
        Assert.NotNull(draining.RetiredAt);

        Assert.Throws<ArgumentException>(() => StorageCredential.Create(
            profile, Guid.NewGuid(), 3, KeyId, "bad", Convert.ToBase64String([1]), "bad", createdAt));
        output.WriteLine(
            "T06_S02_STATE_MACHINE=PASS active_to_draining=true window_enforced=true draining_to_superseded=true " +
            "revoked_clears_overlap=true invalid_transitions_rejected=true");
    }

    [Fact]
    [Trait("Requirement", "CVNA-M1-T06-S03")]
    public async Task Credential_evidence_shows_tenant_profile_version_aad_isolation()
    {
        var protector = new StorageCredentialProtector(new FixedKeyProvider(KeyId, Kek));
        var request = new CredentialWriteRequest(AccessKey, SecretKey);
        var payload = request.SerializePayload();
        var envelope = await protector.ProtectAsync(payload, new CredentialAad(TenantId, ProfileId, 1), KeyId);

        var otherTenant = Guid.Parse("33333333-3333-4333-8333-333333333333");
        var otherProfile = Guid.Parse("44444444-4444-4444-8444-444444444444");
        await Assert.ThrowsAsync<StorageEncryptionIntegrityException>(
            () => protector.UnprotectAsync(envelope, new CredentialAad(otherTenant, ProfileId, 1)));
        await Assert.ThrowsAsync<StorageEncryptionIntegrityException>(
            () => protector.UnprotectAsync(envelope, new CredentialAad(TenantId, otherProfile, 1)));
        await Assert.ThrowsAsync<StorageEncryptionIntegrityException>(
            () => protector.UnprotectAsync(envelope, new CredentialAad(TenantId, ProfileId, 2)));

        var crossTenant = await protector.ProtectAsync(payload, new CredentialAad(otherTenant, ProfileId, 1), KeyId);
        Assert.NotEqual(envelope.Ciphertext, crossTenant.Ciphertext);
        Assert.DoesNotContain(SecretKey, crossTenant.Ciphertext, StringComparison.Ordinal);
        output.WriteLine(
            "T06_S03_AAD_ISOLATION=PASS cross_tenant_rejected=true cross_profile_rejected=true " +
            "cross_version_rejected=true ciphertext_not_plaintext=true");
    }

    private sealed class FixedKeyProvider(string keyId, byte[] key) : ICredentialKeyProvider
    {
        public ValueTask<byte[]> GetKeyAsync(string requestedKeyId, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(
                string.Equals(requestedKeyId, keyId, StringComparison.Ordinal) ? key.ToArray() : []);
    }
}

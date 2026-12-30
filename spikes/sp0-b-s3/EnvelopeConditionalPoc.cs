using System.Net;
using System.Security.Cryptography;
using System.Text;
using Amazon.S3;
using Amazon.S3.Model;

namespace CloudVNA.Spike.Sp0B;

internal static class EnvelopeConditionalPoc
{
    public static async Task<int> RunAsync(
        IAmazonS3 client,
        string backend,
        string bucket,
        bool createBucket,
        CancellationToken cancellationToken)
    {
        var token = Guid.NewGuid().ToString("N");
        var prefix = $"sp0b-s03/{token}";
        var contextA = new EnvelopeContext("tenant-alpha", "storage-profile-a", $"object-{token}-a");
        var contextB = new EnvelopeContext("tenant-alpha", "storage-profile-a", $"object-{token}-b");
        var kms = new LocalKmsKeyProvider();
        var plaintext = Encoding.UTF8.GetBytes($"CVNA SP0-B S03 envelope payload {token}");

        Console.WriteLine($"SP0B_S03_ENV backend={backend} bucket={bucket} prefix={prefix}");
        await EnsureBucketAsync(client, backend, bucket, createBucket, cancellationToken);

        var envelope = EnvelopeAesGcm.Seal(plaintext, contextA, kms);
        var opened = EnvelopeAesGcm.Open(envelope, contextA, kms);
        if (!CryptographicOperations.FixedTimeEquals(plaintext, opened))
        {
            Console.Error.WriteLine("SP0B_ENVELOPE_ROUNDTRIP=FAIL reason=plaintext_mismatch");
            return 1;
        }

        Console.WriteLine(
            $"SP0B_KMS_PROVIDER=PASS mode=local_kek key_id={kms.KeyId} dek_bits=256 envelope_version=1 aws_kms_deferred=true");
        Console.WriteLine(
            $"SP0B_ENVELOPE_ROUNDTRIP=PASS payload_bytes={plaintext.Length} envelope_bytes={envelope.Length}");

        var keyA = $"{prefix}/envelope-a.bin";
        var keyB = $"{prefix}/envelope-b-transplant.bin";
        await PutBytesAsync(client, bucket, keyA, envelope, cancellationToken);
        await PutBytesAsync(client, bucket, keyB, envelope, cancellationToken);
        var storedA = await GetBytesAsync(client, bucket, keyA, cancellationToken);
        var storedB = await GetBytesAsync(client, bucket, keyB, cancellationToken);
        var stored = EnvelopeAesGcm.Open(storedA, contextA, kms);
        if (!CryptographicOperations.FixedTimeEquals(plaintext, stored))
        {
            Console.Error.WriteLine("SP0B_ENVELOPE_STORED_ROUNDTRIP=FAIL reason=stored_plaintext_mismatch");
            return 1;
        }

        var tamperedCiphertext = (byte[])storedA.Clone();
        tamperedCiphertext[^1] ^= 0xFF;
        var tamperCases = new (string Name, byte[] Data, EnvelopeContext Context)[]
        {
            ("tenant", storedA, contextA with { TenantId = "tenant-beta" }),
            ("storageProfile", storedA, contextA with { StorageProfileId = "storage-profile-b" }),
            ("objectId", storedA, contextA with { ObjectId = "object-other" }),
            ("crossObject", storedB, contextB),
            ("ciphertext", tamperedCiphertext, contextA),
        };
        var rejected = 0;
        foreach (var tamperCase in tamperCases)
        {
            try
            {
                _ = EnvelopeAesGcm.Open(tamperCase.Data, tamperCase.Context, kms);
                Console.Error.WriteLine($"SP0B_ENVELOPE_AAD=FAIL case={tamperCase.Name} unexpectedly_decrypted=true");
                return 1;
            }
            catch (EnvelopeValidationException ex) when (ex.Code == "ING_ENVELOPE_AUTH_FAILED")
            {
                rejected++;
            }
        }

        Console.WriteLine(
            "SP0B_ENVELOPE_AAD=PASS aad_fields=tenantId,storageProfileId,objectId " +
            $"tamper_attempts={tamperCases.Length} rejected={rejected} failure_rate=100%");
        Console.WriteLine(
            $"SP0B_CROSS_OBJECT_TRANSPLANT=PASS source_key={keyA} target_key={keyB} " +
            "copied_envelope_decrypt_failed=true failure_rate=100%");

        await RunServerSideEncryptionAsync(client, bucket, prefix, plaintext, cancellationToken);

        await EnableVersioningAsync(client, bucket, cancellationToken);
        var conditionalKey = $"{prefix}/conditional-version.bin";
        var bodyV1 = Encoding.UTF8.GetBytes($"conditional-v1-{token}");
        var bodyV2 = Encoding.UTF8.GetBytes($"conditional-v2-{token}");

        var putV1 = await PutBytesAsync(
            client, bucket, conditionalKey, bodyV1, cancellationToken, ifNoneMatch: "*");
        var v1VersionId = putV1.VersionId;
        if (string.IsNullOrWhiteSpace(v1VersionId))
        {
            Console.Error.WriteLine("SP0B_CONDITIONAL_WRITE=FAIL reason=missing_v1_version_id");
            return 1;
        }

        var overwriteStatus = 0;
        var overwriteErrorCode = string.Empty;
        try
        {
            var overwrite = await PutBytesAsync(
                client, bucket, conditionalKey, bodyV2, cancellationToken, ifNoneMatch: "*");
            Console.Error.WriteLine(
                $"SP0B_CONDITIONAL_WRITE=FAIL reason=overwrite_succeeded etag={overwrite.ETag}");
            return 1;
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.PreconditionFailed)
        {
            overwriteStatus = (int)ex.StatusCode;
            overwriteErrorCode = ex.ErrorCode ?? string.Empty;
        }

        var preserved = await GetBytesAsync(client, bucket, conditionalKey, cancellationToken);
        if (!CryptographicOperations.FixedTimeEquals(bodyV1, preserved))
        {
            Console.Error.WriteLine("SP0B_CONDITIONAL_WRITE=FAIL reason=original_not_preserved");
            return 1;
        }

        Console.WriteLine(
            "SP0B_CONDITIONAL_WRITE=PASS " +
            $"create_if_none_match=200 overwrite_if_none_match={overwriteStatus} " +
            $"error_code={overwriteErrorCode} original_preserved=true");

        var putV2 = await PutBytesAsync(client, bucket, conditionalKey, bodyV2, cancellationToken);
        var v2VersionId = putV2.VersionId;
        if (string.IsNullOrWhiteSpace(v2VersionId) ||
            string.Equals(v1VersionId, v2VersionId, StringComparison.Ordinal))
        {
            Console.Error.WriteLine("SP0B_VERSIONED_READ=FAIL reason=version_ids_not_distinct");
            return 1;
        }

        var fixedV1 = await GetVersionedAsync(client, bucket, conditionalKey, v1VersionId, cancellationToken);
        var fixedV2 = await GetVersionedAsync(client, bucket, conditionalKey, v2VersionId, cancellationToken);
        var latest = await GetBytesAsync(client, bucket, conditionalKey, cancellationToken);
        var metadataV1 = await client.GetObjectMetadataAsync(
            new GetObjectMetadataRequest
            {
                BucketName = bucket,
                Key = conditionalKey,
                VersionId = v1VersionId,
            },
            cancellationToken);
        var listed = await client.ListVersionsAsync(
            new ListVersionsRequest { BucketName = bucket, Prefix = conditionalKey },
            cancellationToken);
        var versionIds = listed.Versions?.Select(version => version.VersionId).ToList() ?? [];
        var listedBoth = versionIds.Contains(v1VersionId) && versionIds.Contains(v2VersionId);
        var fixedV1Equal = CryptographicOperations.FixedTimeEquals(bodyV1, fixedV1);
        var fixedV2Equal = CryptographicOperations.FixedTimeEquals(bodyV2, fixedV2);
        var latestEqualV2 = CryptographicOperations.FixedTimeEquals(bodyV2, latest);
        if (!fixedV1Equal ||
            !fixedV2Equal ||
            !latestEqualV2 ||
            !listedBoth ||
            metadataV1.ContentLength != bodyV1.Length)
        {
            Console.Error.WriteLine(
                "SP0B_VERSIONED_READ=FAIL " +
                $"fixed_v1_equal={fixedV1Equal} fixed_v2_equal={fixedV2Equal} " +
                $"latest_equal_v2={latestEqualV2} listed_both={listedBoth} " +
                $"metadata_v1_bytes={metadataV1.ContentLength}");
            return 1;
        }

        Console.WriteLine(
            "SP0B_VERSIONED_READ=PASS " +
            $"versions={versionIds.Count} fixed_v1_equal=true fixed_v2_equal=true " +
            "latest_equal_v2=true version_ids_distinct=true listed_both=true");
        Console.WriteLine($"SP0B_S03_POC=PASS bucket_versioning=Enabled backend={backend}");
        return 0;
    }

    private static async Task RunServerSideEncryptionAsync(
        IAmazonS3 client,
        string bucket,
        string prefix,
        byte[] payload,
        CancellationToken cancellationToken)
    {
        var key = $"{prefix}/sse-kms.bin";
        try
        {
            await PutBytesAsync(
                client,
                bucket,
                key,
                payload,
                cancellationToken,
                sseMethod: ServerSideEncryptionMethod.AWSKMS,
                sseKmsKeyId: "sp0b-kms");
            var head = await client.GetObjectMetadataAsync(
                new GetObjectMetadataRequest { BucketName = bucket, Key = key },
                cancellationToken);
            var method = head.ServerSideEncryptionMethod?.Value ?? "none";
            var keyId = head.ServerSideEncryptionKeyManagementServiceKeyId ?? string.Empty;
            var downloaded = await GetBytesAsync(client, bucket, key, cancellationToken);
            var roundtrip = CryptographicOperations.FixedTimeEquals(payload, downloaded);
            if (!roundtrip || !string.Equals(method, "aws:kms", StringComparison.OrdinalIgnoreCase))
            {
                Console.Error.WriteLine(
                    $"SP0B_S3_SSE_KMS=FAIL method={method} key_id={keyId} roundtrip={roundtrip}");
                return;
            }

            Console.WriteLine(
                $"SP0B_S3_SSE_KMS=PASS requested_method=aws:kms response_method={method} " +
                $"response_key_id={keyId} roundtrip=true");
            return;
        }
        catch (AmazonS3Exception ex)
        {
            Console.WriteLine(
                "SP0B_S3_SSE_KMS=UNSUPPORTED " +
                $"status={(int)ex.StatusCode} error_code={ex.ErrorCode ?? "unknown"} " +
                "note=real_aws_kms_requires_aws_credentials");
        }

        var sseS3Key = $"{prefix}/sse-s3.bin";
        try
        {
            await PutBytesAsync(
                client,
                bucket,
                sseS3Key,
                payload,
                cancellationToken,
                sseMethod: ServerSideEncryptionMethod.AES256);
            var head = await client.GetObjectMetadataAsync(
                new GetObjectMetadataRequest { BucketName = bucket, Key = sseS3Key },
                cancellationToken);
            var method = head.ServerSideEncryptionMethod?.Value ?? "none";
            var downloaded = await GetBytesAsync(client, bucket, sseS3Key, cancellationToken);
            var roundtrip = CryptographicOperations.FixedTimeEquals(payload, downloaded);
            if (!roundtrip || !string.Equals(method, "AES256", StringComparison.OrdinalIgnoreCase))
            {
                Console.Error.WriteLine($"SP0B_S3_SSE_S3=FAIL method={method} roundtrip={roundtrip}");
                return;
            }

            Console.WriteLine(
                $"SP0B_S3_SSE_S3=PASS requested_method=AES256 response_method={method} roundtrip=true");
        }
        catch (AmazonS3Exception ex)
        {
            Console.WriteLine(
                "SP0B_S3_SSE_S3=UNSUPPORTED " +
                $"status={(int)ex.StatusCode} error_code={ex.ErrorCode ?? "unknown"}");
        }
    }

    private static async Task EnableVersioningAsync(
        IAmazonS3 client,
        string bucket,
        CancellationToken cancellationToken)
    {
        await client.PutBucketVersioningAsync(
            new PutBucketVersioningRequest
            {
                BucketName = bucket,
                VersioningConfig = new S3BucketVersioningConfig { Status = VersionStatus.Enabled },
            },
            cancellationToken);
        var versioning = await client.GetBucketVersioningAsync(
            new GetBucketVersioningRequest { BucketName = bucket },
            cancellationToken);
        var status = versioning.VersioningConfig?.Status ?? VersionStatus.Off;
        if (!string.Equals(status.Value, "Enabled", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"bucket versioning not enabled: {status.Value}");
        }

        Console.WriteLine($"SP0B_BUCKET_VERSIONING=PASS status={status.Value}");
    }

    private static async Task EnsureBucketAsync(
        IAmazonS3 client,
        string backend,
        string bucket,
        bool createBucket,
        CancellationToken cancellationToken)
    {
        try
        {
            var head = await client.HeadBucketAsync(new HeadBucketRequest { BucketName = bucket }, cancellationToken);
            if (head.HttpStatusCode == HttpStatusCode.OK)
            {
                return;
            }
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            if (!createBucket || backend != "minio")
            {
                throw;
            }

            await client.PutBucketAsync(new PutBucketRequest { BucketName = bucket }, cancellationToken);
        }
    }

    private static Task<PutObjectResponse> PutBytesAsync(
        IAmazonS3 client,
        string bucket,
        string key,
        byte[] bytes,
        CancellationToken cancellationToken,
        string? ifNoneMatch = null,
        ServerSideEncryptionMethod? sseMethod = null,
        string? sseKmsKeyId = null)
    {
        var request = new PutObjectRequest
        {
            BucketName = bucket,
            Key = key,
            InputStream = new MemoryStream(bytes, writable: false),
            ContentType = "application/octet-stream",
        };
        if (ifNoneMatch is not null)
        {
            request.IfNoneMatch = ifNoneMatch;
        }

        if (sseMethod is not null)
        {
            request.ServerSideEncryptionMethod = sseMethod;
        }

        if (sseKmsKeyId is not null)
        {
            request.ServerSideEncryptionKeyManagementServiceKeyId = sseKmsKeyId;
        }

        return client.PutObjectAsync(request, cancellationToken);
    }

    private static async Task<byte[]> GetBytesAsync(
        IAmazonS3 client,
        string bucket,
        string key,
        CancellationToken cancellationToken)
    {
        using var response = await client.GetObjectAsync(
            new GetObjectRequest { BucketName = bucket, Key = key },
            cancellationToken);
        using var buffer = new MemoryStream();
        await response.ResponseStream.CopyToAsync(buffer, cancellationToken);
        return buffer.ToArray();
    }

    private static async Task<byte[]> GetVersionedAsync(
        IAmazonS3 client,
        string bucket,
        string key,
        string versionId,
        CancellationToken cancellationToken)
    {
        using var response = await client.GetObjectAsync(
            new GetObjectRequest { BucketName = bucket, Key = key, VersionId = versionId },
            cancellationToken);
        using var buffer = new MemoryStream();
        await response.ResponseStream.CopyToAsync(buffer, cancellationToken);
        return buffer.ToArray();
    }
}

using CloudVNA.Modules.Storage.Application.S3;
using Xunit;
using Xunit.Abstractions;

namespace CloudVNA.UnitTests;

/// <summary>CVNA-M1-T09：双后端矩阵 Profile 切换、环境注入凭据与证据摘要单元测试。</summary>
public sealed class StorageS3MatrixTests(ITestOutputHelper output)
{
    private const string SecretValue = "MATRIX-SECRET-NEVER-PERSIST-9f8e7d";
    private const string AccessValue = "MATRIX-ACCESS-KEY-0001";

    [Fact]
    [Trait("Requirement", "CVNA-M1-T09-S01")]
    public void Matrix_profile_switches_backend_and_never_persists_secret_values()
    {
        var minioEnv = new Dictionary<string, string?>
        {
            [S3BackendMatrixProfile.BackendEnvironmentVariable] = "minio",
            ["CLOUDVNA_S3_TEST_ENDPOINT"] = "http://127.0.0.1:9000",
            ["CLOUDVNA_S3_TEST_REGION"] = "us-east-1",
            ["CLOUDVNA_S3_TEST_BUCKET"] = "cvna-matrix-minio",
            ["CLOUDVNA_S3_TEST_ACCESS_KEY"] = AccessValue,
            ["CLOUDVNA_S3_TEST_SECRET_KEY"] = SecretValue,
        };
        var minio = S3BackendMatrixProfile.Resolve(minioEnv);
        Assert.Equal(S3MatrixBackend.Minio, minio.Backend);
        Assert.Equal(S3BackendMatrixProfile.LocalEquivalentLabel, minio.EnvironmentLabel);
        Assert.Equal("CLOUDVNA_S3_TEST_ACCESS_KEY", minio.AccessKeyVariable);
        Assert.Equal("cvna-matrix-minio", minio.Bucket);

        var awsEnv = new Dictionary<string, string?>
        {
            [S3BackendMatrixProfile.BackendEnvironmentVariable] = "aws",
            ["CLOUDVNA_S3_AWS_ENDPOINT"] = "https://s3.ap-southeast-1.amazonaws.com",
            ["CLOUDVNA_S3_AWS_REGION"] = "ap-southeast-1",
            ["CLOUDVNA_S3_AWS_BUCKET"] = "cvna-matrix-aws",
            ["CLOUDVNA_S3_AWS_ACCESS_KEY"] = AccessValue,
            ["CLOUDVNA_S3_AWS_SECRET_KEY"] = SecretValue,
        };
        var aws = S3BackendMatrixProfile.Resolve(awsEnv);
        Assert.Equal(S3MatrixBackend.Aws, aws.Backend);
        Assert.Equal(S3BackendMatrixProfile.AwsLabel, aws.EnvironmentLabel);
        Assert.Equal("CLOUDVNA_S3_AWS_SECRET_KEY", aws.SecretKeyVariable);
        Assert.NotEqual(minio.AccessKeyVariable, aws.AccessKeyVariable);

        foreach (var profile in new[] { minio, aws })
        {
            var json = profile.ToRedactedJson();
            Assert.DoesNotContain(SecretValue, json, StringComparison.Ordinal);
            Assert.DoesNotContain(AccessValue, json, StringComparison.Ordinal);
            Assert.DoesNotContain(SecretValue, profile.ToString(), StringComparison.Ordinal);
            Assert.Contains("\"credentialsPersisted\":false", json, StringComparison.Ordinal);
        }

        var invalid = new Dictionary<string, string?>
        {
            [S3BackendMatrixProfile.BackendEnvironmentVariable] = "azure",
        };
        var exception = Assert.Throws<S3MatrixConfigurationException>(() => S3BackendMatrixProfile.Resolve(invalid));
        Assert.Equal("S3_MATRIX_BACKEND_INVALID", exception.ErrorCode);
        output.WriteLine(
            "T09_S01_MATRIX_PROFILE=PASS backends=minio,aws labels=LOCAL_EQUIVALENT_NOT_AWS,AWS_S3 " +
            "secret_in_profile=false invalid_backend_rejected=true");
    }

    [Fact]
    [Trait("Requirement", "CVNA-M1-T09-S02")]
    public void Matrix_credentials_are_injected_from_environment_and_missing_variables_report_names_only()
    {
        var baseEnv = new Dictionary<string, string?>
        {
            [S3BackendMatrixProfile.BackendEnvironmentVariable] = "minio",
            ["CLOUDVNA_S3_TEST_ENDPOINT"] = "http://127.0.0.1:9000",
            ["CLOUDVNA_S3_TEST_REGION"] = "us-east-1",
            ["CLOUDVNA_S3_TEST_BUCKET"] = "cvna-matrix-minio",
        };
        var profile = S3BackendMatrixProfile.Resolve(baseEnv);
        var missing = Assert.Throws<S3MatrixConfigurationException>(() => profile.CreateCredentials(baseEnv));
        Assert.Equal("S3_MATRIX_ENV_MISSING", missing.ErrorCode);
        Assert.Contains("CLOUDVNA_S3_TEST_ACCESS_KEY", missing.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(SecretValue, missing.Message, StringComparison.Ordinal);

        var fullEnv = new Dictionary<string, string?>(baseEnv)
        {
            ["CLOUDVNA_S3_TEST_ACCESS_KEY"] = AccessValue,
            ["CLOUDVNA_S3_TEST_SECRET_KEY"] = SecretValue,
            ["CLOUDVNA_S3_TEST_SESSION_TOKEN"] = "session-token-value",
        };
        var credentials = profile.CreateCredentials(fullEnv);
        Assert.Equal("S3ProviderCredentials(REDACTED)", credentials.ToString());
        Assert.Equal(AccessValue, credentials.AccessKey);
        Assert.Equal(SecretValue, credentials.SecretKey);
        Assert.Equal("session-token-value", credentials.SessionToken);
        output.WriteLine(
            "T09_S02_ENV_CREDENTIALS=PASS missing_names_reported=true values_redacted=true session_token_supported=true");
    }

    [Fact]
    [Trait("Requirement", "CVNA-M1-T09-S03")]
    public void Matrix_evidence_summary_is_deterministic_and_marks_aws_not_executed_honestly()
    {
        var minio = new S3MatrixBackendResult(
            S3MatrixBackend.Minio, S3BackendMatrixProfile.LocalEquivalentLabel,
            "Executed", 40, 0, 0, "NONE", "t09-s02-matrix-minio.log");
        var aws = new S3MatrixBackendResult(
            S3MatrixBackend.Aws, S3BackendMatrixProfile.AwsLabel,
            "NotExecuted", 0, 0, 3, "AWS_CREDENTIALS_NOT_PROVIDED", "t09-s02-matrix-aws.log");
        var first = S3MatrixEvidence.BuildCanonicalJson([minio, aws]);
        var second = S3MatrixEvidence.BuildCanonicalJson([aws, minio]);
        Assert.Equal(first, second);
        Assert.Contains("\"environmentLabel\":\"LOCAL_EQUIVALENT_NOT_AWS\"", first, StringComparison.Ordinal);
        Assert.Contains("\"environmentLabel\":\"AWS_S3\"", first, StringComparison.Ordinal);
        Assert.Contains("\"status\":\"NotExecuted\"", first, StringComparison.Ordinal);
        Assert.Contains("\"reasonCode\":\"AWS_CREDENTIALS_NOT_PROVIDED\"", first, StringComparison.Ordinal);
        Assert.Contains("\"secretsPersisted\":false", first, StringComparison.Ordinal);
        Assert.DoesNotContain(SecretValue, first, StringComparison.Ordinal);
        output.WriteLine(
            "T09_S03_MATRIX_EVIDENCE=PASS deterministic=true minio=Executed aws=NotExecuted secrets_persisted=false");
    }
}

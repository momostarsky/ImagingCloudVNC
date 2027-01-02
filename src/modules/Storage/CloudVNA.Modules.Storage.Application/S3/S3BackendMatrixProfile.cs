using System.Text.Json;

namespace CloudVNA.Modules.Storage.Application.S3;

public enum S3MatrixBackend
{
    Minio,
    Aws,
}

/// <summary>矩阵环境配置错误：消息仅包含环境变量名，绝不包含任何凭据值。</summary>
public sealed class S3MatrixConfigurationException : Exception
{
    public S3MatrixConfigurationException(string errorCode, string message) : base(message)
    {
        ErrorCode = errorCode;
    }

    public string ErrorCode { get; }
}

/// <summary>
/// 双后端契约测试矩阵 Profile：按 CLOUDVNA_S3_TEST_BACKEND（minio|aws）选择后端与对应环境变量名；
/// 凭据仅从进程环境注入，Profile 自身不保存任何密钥值，序列化与日志均脱敏。
/// </summary>
public sealed class S3BackendMatrixProfile
{
    public const string BackendEnvironmentVariable = "CLOUDVNA_S3_TEST_BACKEND";
    public const string LocalEquivalentLabel = "LOCAL_EQUIVALENT_NOT_AWS";
    public const string AwsLabel = "AWS_S3";
    private const string MinioEndpointVariable = "CLOUDVNA_S3_TEST_ENDPOINT";
    private const string MinioRegionVariable = "CLOUDVNA_S3_TEST_REGION";
    private const string MinioBucketVariable = "CLOUDVNA_S3_TEST_BUCKET";
    private const string MinioAccessKeyVariable = "CLOUDVNA_S3_TEST_ACCESS_KEY";
    private const string MinioSecretKeyVariable = "CLOUDVNA_S3_TEST_SECRET_KEY";
    private const string MinioSessionTokenVariable = "CLOUDVNA_S3_TEST_SESSION_TOKEN";
    private const string AwsEndpointVariable = "CLOUDVNA_S3_AWS_ENDPOINT";
    private const string AwsRegionVariable = "CLOUDVNA_S3_AWS_REGION";
    private const string AwsBucketVariable = "CLOUDVNA_S3_AWS_BUCKET";
    private const string AwsAccessKeyVariable = "CLOUDVNA_S3_AWS_ACCESS_KEY";
    private const string AwsSecretKeyVariable = "CLOUDVNA_S3_AWS_SECRET_KEY";
    private const string AwsSessionTokenVariable = "CLOUDVNA_S3_AWS_SESSION_TOKEN";

    private S3BackendMatrixProfile(
        S3MatrixBackend backend,
        string endpoint,
        string region,
        string bucket,
        string endpointVariable,
        string regionVariable,
        string bucketVariable,
        string accessKeyVariable,
        string secretKeyVariable,
        string sessionTokenVariable)
    {
        Backend = backend;
        Endpoint = endpoint;
        Region = region;
        Bucket = bucket;
        EndpointVariable = endpointVariable;
        RegionVariable = regionVariable;
        BucketVariable = bucketVariable;
        AccessKeyVariable = accessKeyVariable;
        SecretKeyVariable = secretKeyVariable;
        SessionTokenVariable = sessionTokenVariable;
    }

    public S3MatrixBackend Backend { get; }

    public string EnvironmentLabel => Backend == S3MatrixBackend.Minio ? LocalEquivalentLabel : AwsLabel;

    public string Endpoint { get; }

    public string Region { get; }

    public string Bucket { get; }

    public string EndpointVariable { get; }

    public string RegionVariable { get; }

    public string BucketVariable { get; }

    public string AccessKeyVariable { get; }

    public string SecretKeyVariable { get; }

    public string SessionTokenVariable { get; }

    public static S3BackendMatrixProfile Resolve(IReadOnlyDictionary<string, string?> environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        var rawBackend = environment.TryGetValue(BackendEnvironmentVariable, out var configured) && !string.IsNullOrWhiteSpace(configured)
            ? configured.Trim().ToLowerInvariant()
            : "minio";
        var backend = rawBackend switch
        {
            "minio" => S3MatrixBackend.Minio,
            "aws" => S3MatrixBackend.Aws,
            _ => throw new S3MatrixConfigurationException(
                "S3_MATRIX_BACKEND_INVALID", $"不支持的 {BackendEnvironmentVariable} 值：{rawBackend}（仅允许 minio 或 aws）。"),
        };
        var (endpointVariable, regionVariable, bucketVariable, accessKeyVariable, secretKeyVariable, sessionTokenVariable) =
            backend == S3MatrixBackend.Minio
                ? (MinioEndpointVariable, MinioRegionVariable, MinioBucketVariable, MinioAccessKeyVariable, MinioSecretKeyVariable, MinioSessionTokenVariable)
                : (AwsEndpointVariable, AwsRegionVariable, AwsBucketVariable, AwsAccessKeyVariable, AwsSecretKeyVariable, AwsSessionTokenVariable);
        var endpoint = RequireValue(environment, endpointVariable);
        var region = RequireValue(environment, regionVariable);
        var bucket = RequireValue(environment, bucketVariable);
        ValidateEndpoint(endpoint, endpointVariable);
        ValidateBucket(bucket, bucketVariable);
        return new S3BackendMatrixProfile(
            backend, endpoint, region, bucket,
            endpointVariable, regionVariable, bucketVariable,
            accessKeyVariable, secretKeyVariable, sessionTokenVariable);
    }

    /// <summary>从环境注入凭据；缺失时仅报告变量名，不读取或回显任何其他变量值。</summary>
    public S3ProviderCredentials CreateCredentials(IReadOnlyDictionary<string, string?> environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        var accessKey = RequireValue(environment, AccessKeyVariable);
        var secretKey = RequireValue(environment, SecretKeyVariable);
        var sessionToken = environment.TryGetValue(SessionTokenVariable, out var token) && !string.IsNullOrWhiteSpace(token)
            ? token
            : null;
        return new S3ProviderCredentials(accessKey, secretKey, sessionToken);
    }

    /// <summary>脱敏描述：仅包含后端、环境标签、非敏感地址与变量名，绝不包含凭据值。</summary>
    public string ToRedactedJson() =>
        JsonSerializer.Serialize(new
        {
            backend = Backend.ToString(),
            environmentLabel = EnvironmentLabel,
            endpoint = Endpoint,
            region = Region,
            bucket = Bucket,
            credentialVariables = new[]
            {
                AccessKeyVariable, SecretKeyVariable, SessionTokenVariable,
            },
            credentialsPersisted = false,
        });

    public override string ToString() =>
        $"S3BackendMatrixProfile(backend={Backend}, environment={EnvironmentLabel}, bucket={Bucket}, credentials=env-only)";

    private static string RequireValue(IReadOnlyDictionary<string, string?> environment, string variable)
    {
        if (!environment.TryGetValue(variable, out var value) || string.IsNullOrWhiteSpace(value))
        {
            throw new S3MatrixConfigurationException(
                "S3_MATRIX_ENV_MISSING", $"缺少必需环境变量：{variable}");
        }

        return value.Trim();
    }

    private static void ValidateEndpoint(string endpoint, string variable)
    {
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            || !string.IsNullOrEmpty(uri.UserInfo))
        {
            throw new S3MatrixConfigurationException(
                "S3_MATRIX_ENDPOINT_INVALID", $"环境变量 {variable} 必须是合法的 http/https 端点且不得含用户信息。");
        }
    }

    private static void ValidateBucket(string bucket, string variable)
    {
        if (bucket.Length < 3 || bucket.Length > 63
            || bucket.Contains("..", StringComparison.Ordinal)
            || bucket.Any(c => !(char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '.' or '-')))
        {
            throw new S3MatrixConfigurationException(
                "S3_MATRIX_BUCKET_INVALID", $"环境变量 {variable} 不符合 S3 Bucket 命名规则。");
        }
    }
}

public sealed record S3MatrixBackendResult(
    S3MatrixBackend Backend,
    string EnvironmentLabel,
    string Status,
    int PassedCount,
    int FailedCount,
    int ExitCode,
    string ReasonCode,
    string EvidenceFile);

/// <summary>矩阵证据摘要：确定性 JSON（按后端名排序），仅含计数/状态/证据文件名，不含任何凭据值。</summary>
public static class S3MatrixEvidence
{
    public static string BuildCanonicalJson(IEnumerable<S3MatrixBackendResult> results)
    {
        ArgumentNullException.ThrowIfNull(results);
        var ordered = results.OrderBy(result => result.Backend.ToString(), StringComparer.Ordinal).ToArray();
        return JsonSerializer.Serialize(new
        {
            schema = "cvna-m1-byos-contract-matrix:v1",
            backends = ordered.Select(result => new
            {
                backend = result.Backend.ToString(),
                environmentLabel = result.EnvironmentLabel,
                status = result.Status,
                passedCount = result.PassedCount,
                failedCount = result.FailedCount,
                exitCode = result.ExitCode,
                reasonCode = result.ReasonCode,
                evidenceFile = result.EvidenceFile,
            }).ToArray(),
            secretsPersisted = false,
        });
    }
}

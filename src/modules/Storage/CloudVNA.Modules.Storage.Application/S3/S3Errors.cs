namespace CloudVNA.Modules.Storage.Application.S3;

/// <summary>S3 操作失败的标准分类；上层据此决定响应码、告警与是否交由调用方重试。</summary>
public enum S3ErrorCategory
{
    NotFound,
    AccessDenied,
    Throttled,
    Timeout,
    Transient,
    Conflict,
    InvalidRequest,
    KmsAccessDenied,
    KmsKeyNotFound,
    KmsKeyUnavailable,
    KmsKeyInvalid,
    Unknown,
}

/// <summary>S3 Provider 单次调用的超时与重试边界；限制最大重试次数，避免无限重试或重复副作用。</summary>
public sealed class S3ProviderOptions
{
    public const int MaxAllowedRetries = 5;

    public static S3ProviderOptions Default { get; } = new();

    public S3ProviderOptions(
        int maxRetries = 2,
        TimeSpan? operationTimeout = null,
        TimeSpan? retryBaseDelay = null)
    {
        if (maxRetries < 0 || maxRetries > MaxAllowedRetries)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxRetries),
                $"MaxRetries 必须在 0–{MaxAllowedRetries} 之间。");
        }

        var timeout = operationTimeout ?? TimeSpan.FromSeconds(100);
        if (timeout <= TimeSpan.Zero || timeout > TimeSpan.FromMinutes(10))
        {
            throw new ArgumentOutOfRangeException(nameof(operationTimeout), "OperationTimeout 必须在 (0, 10m] 之间。");
        }

        var delay = retryBaseDelay ?? TimeSpan.FromMilliseconds(200);
        if (delay < TimeSpan.Zero || delay > TimeSpan.FromSeconds(30))
        {
            throw new ArgumentOutOfRangeException(nameof(retryBaseDelay), "RetryBaseDelay 必须在 [0, 30s] 之间。");
        }

        MaxRetries = maxRetries;
        OperationTimeout = timeout;
        RetryBaseDelay = delay;
    }

    public int MaxRetries { get; }

    public TimeSpan OperationTimeout { get; }

    public TimeSpan RetryBaseDelay { get; }
}

/// <summary>标准化 S3 失败异常；不包含凭据或签名信息，保留分类、重试属性与已尝试次数。</summary>
public sealed class S3ProviderException : Exception
{
    public S3ProviderException(
        string operation,
        S3ErrorCategory category,
        bool isRetryable,
        int attempts,
        int? statusCode = null,
        string? errorCode = null,
        Exception? innerException = null)
        : base(BuildMessage(operation, category, attempts, statusCode, errorCode), innerException)
    {
        Operation = operation;
        Category = category;
        IsRetryable = isRetryable;
        Attempts = attempts;
        StatusCode = statusCode;
        ErrorCode = errorCode;
    }

    public string Operation { get; }

    public S3ErrorCategory Category { get; }

    /// <summary>该错误性质上是否可重试；实际是否重试还受操作幂等性与 MaxRetries 约束。</summary>
    public bool IsRetryable { get; }

    public int Attempts { get; }

    public int? StatusCode { get; }

    public string? ErrorCode { get; }

    private static string BuildMessage(
        string operation,
        S3ErrorCategory category,
        int attempts,
        int? statusCode,
        string? errorCode) =>
        $"S3 操作 {operation} 失败：{category}（Attempts={attempts}, Status={statusCode?.ToString() ?? "-"}, Code={errorCode ?? "-"}）。";
}

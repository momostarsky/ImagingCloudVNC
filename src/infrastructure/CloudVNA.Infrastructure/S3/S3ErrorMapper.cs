using System.Net;
using Amazon.Runtime;
using Amazon.S3;
using CloudVNA.Modules.Storage.Application.S3;

namespace CloudVNA.Infrastructure.S3;

/// <summary>将 AWS SDK/传输异常映射为标准化 S3 错误分类，不携带凭据与请求签名。</summary>
internal static class S3ErrorMapper
{
    public static bool TryMap(string operation, Exception exception, int attempts, out S3ProviderException mapped)
    {
        switch (exception)
        {
            case AmazonS3Exception s3Exception:
                mapped = MapS3Exception(operation, s3Exception, attempts);
                return true;
            case AmazonServiceException serviceException:
                mapped = MapServiceException(operation, serviceException, attempts);
                return true;
            case OperationCanceledException:
                mapped = new S3ProviderException(
                    operation, S3ErrorCategory.Timeout, isRetryable: true, attempts, innerException: exception);
                return true;
            case TimeoutException:
                mapped = new S3ProviderException(
                    operation, S3ErrorCategory.Timeout, isRetryable: true, attempts, innerException: exception);
                return true;
            case HttpRequestException:
            case IOException:
                mapped = new S3ProviderException(
                    operation, S3ErrorCategory.Transient, isRetryable: true, attempts, innerException: exception);
                return true;
            default:
                mapped = null!;
                return false;
        }
    }

    private static S3ProviderException MapS3Exception(string operation, AmazonS3Exception exception, int attempts) =>
        MapCore(operation, exception.ErrorCode, exception.StatusCode, exception.Message, attempts, exception);

    private static S3ProviderException MapServiceException(string operation, AmazonServiceException exception, int attempts) =>
        MapCore(operation, exception.ErrorCode, exception.StatusCode, exception.Message, attempts, exception);

    private static S3ProviderException MapCore(
        string operation,
        string? errorCode,
        HttpStatusCode statusCode,
        string? message,
        int attempts,
        Exception innerException)
    {
        var status = (int)statusCode;
        var category = Classify(errorCode, status, message, out var isRetryable);
        return new S3ProviderException(
            operation,
            category,
            isRetryable,
            attempts,
            status == 0 ? null : status,
            string.IsNullOrWhiteSpace(errorCode) ? null : errorCode,
            innerException);
    }

    private static S3ErrorCategory Classify(string? errorCode, int status, string? message, out bool isRetryable)
    {
        if (IsKmsError(errorCode, message))
        {
            if (CodeIs(errorCode, "KMS.ThrottlingException", "KMS.Throttling"))
            {
                isRetryable = true;
                return S3ErrorCategory.Throttled;
            }

            isRetryable = false;
            if (CodeIs(errorCode, "KMS.AccessDeniedException", "KMS.AccessDenied", "KMS.AuthorizationException") || status == 403)
            {
                return S3ErrorCategory.KmsAccessDenied;
            }

            if (CodeIs(errorCode, "KMS.NotFoundException", "KMS.KeyNotFoundException", "KMS.KeyNotFound") || status == 404)
            {
                return S3ErrorCategory.KmsKeyNotFound;
            }

            if (CodeIs(errorCode, "KMS.InvalidKeyUsageException", "KMS.InvalidAliasNameException", "InvalidKmsKeyId"))
            {
                return S3ErrorCategory.KmsKeyInvalid;
            }

            return S3ErrorCategory.KmsKeyUnavailable;
        }

        if (CodeIs(errorCode, "NoSuchKey", "NoSuchUpload", "NoSuchBucket", "NotFound") || status == 404)
        {
            isRetryable = false;
            return S3ErrorCategory.NotFound;
        }

        if (CodeIs(errorCode, "AccessDenied", "AllAccessDisabled", "InvalidAccessKeyId", "SignatureDoesNotMatch", "ExpiredToken")
            || status is 401 or 403)
        {
            isRetryable = false;
            return S3ErrorCategory.AccessDenied;
        }

        if (CodeIs(errorCode, "SlowDown", "Throttling", "ThrottlingException", "RequestThrottled", "TooManyRequests")
            || status == 429)
        {
            isRetryable = true;
            return S3ErrorCategory.Throttled;
        }

        if (CodeIs(errorCode, "RequestTimeout", "Timeout") || status == 408)
        {
            isRetryable = true;
            return S3ErrorCategory.Timeout;
        }

        if (CodeIs(errorCode, "OperationAborted")
            || CodeIs(errorCode, "InternalError", "ServiceUnavailable", "RequestAborted")
            || status is 500 or 502 or 503 or 504)
        {
            isRetryable = true;
            return S3ErrorCategory.Transient;
        }

        if (CodeIs(errorCode, "Conflict", "PreconditionFailed") || status is 409 or 412)
        {
            isRetryable = false;
            return S3ErrorCategory.Conflict;
        }

        if (status is >= 400 and < 500)
        {
            isRetryable = false;
            return S3ErrorCategory.InvalidRequest;
        }

        isRetryable = false;
        return S3ErrorCategory.Unknown;
    }

    private static bool CodeIs(string? errorCode, params string[] expected) =>
        expected.Any(item => string.Equals(errorCode, item, StringComparison.OrdinalIgnoreCase));

    private static bool IsKmsError(string? errorCode, string? message) =>
        (errorCode?.StartsWith("KMS.", StringComparison.OrdinalIgnoreCase) ?? false)
        || CodeIs(errorCode, "KmsKeyNotAvailable", "KMSKeyNotAvailable", "InvalidKmsKeyId")
        || (message?.Contains("kms:", StringComparison.OrdinalIgnoreCase) ?? false)
        || (message?.Contains("KMS key", StringComparison.OrdinalIgnoreCase) ?? false);
}

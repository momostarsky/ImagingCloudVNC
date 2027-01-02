using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using CloudVNA.Infrastructure.S3;
using CloudVNA.Modules.Storage.Application.S3;
using CloudVNA.Modules.Storage.Domain;
using Xunit;
using Xunit.Abstractions;

namespace CloudVNA.S3ProviderContractTests;

/// <summary>CVNA-M1-T02-S03：统一错误映射、超时/重试边界与幂等语义异常场景测试（本地故障注入 HTTP 端点）。</summary>
[Trait("Requirement", "CVNA-M1-T02-S03")]
public sealed class S3ErrorRetryContractTests(ITestOutputHelper output)
{
    private const string TestAccessKey = "AKIA_S03_TEST_ACCESS_KEY";
    private const string TestSecretKey = "S03_TEST_SECRET_KEY_NOT_LEAKED";
    private static readonly Guid TenantId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private readonly AmazonS3ProviderFactory _factory = new();

    [Fact]
    public async Task Transient_503_is_retried_within_budget_then_mapped()
    {
        await using var server = new FaultInjectingS3Server((_, _) => new FaultResponse(503, ErrorCode: "SlowDown"));
        await using var provider = CreateProvider(server.Endpoint, new S3ProviderOptions(
            maxRetries: 2,
            operationTimeout: TimeSpan.FromSeconds(2),
            retryBaseDelay: TimeSpan.FromMilliseconds(10)));

        var exception = await Assert.ThrowsAsync<S3ProviderException>(() => provider.GetAsync("retry/exhausted.bin"));

        Assert.Equal("GetObject", exception.Operation);
        Assert.Equal(S3ErrorCategory.Throttled, exception.Category);
        Assert.True(exception.IsRetryable);
        Assert.Equal(3, exception.Attempts);
        Assert.Equal(503, exception.StatusCode);
        Assert.Equal("SlowDown", exception.ErrorCode);
        Assert.Equal(3, server.RequestCount);
        output.WriteLine(
            $"S03_RETRY_EXHAUSTED=PASS attempts={exception.Attempts} server_requests={server.RequestCount} " +
            $"category={exception.Category} retryable={exception.IsRetryable}");
    }

    [Fact]
    public async Task Idempotent_read_retries_transient_errors_then_succeeds()
    {
        await using var server = new FaultInjectingS3Server((attempt, _) => attempt <= 2
            ? new FaultResponse(503, ErrorCode: "SlowDown")
            : new FaultResponse(200, Body: "recovered-body", ETag: "recovered-etag"));
        await using var provider = CreateProvider(server.Endpoint, new S3ProviderOptions(
            maxRetries: 2,
            operationTimeout: TimeSpan.FromSeconds(2),
            retryBaseDelay: TimeSpan.FromMilliseconds(10)));

        var content = await provider.GetAsync("retry/recovered.bin");

        Assert.NotNull(content);
        await using (content!)
        {
            using var reader = new StreamReader(content.Content);
            Assert.Equal("recovered-body", await reader.ReadToEndAsync());
            Assert.Equal("recovered-etag", content.Info.ETag);
        }

        Assert.Equal(3, server.RequestCount);
        output.WriteLine(
            $"S03_RETRY_RECOVERED=PASS attempts=3 server_requests={server.RequestCount} etag=recovered-etag");
    }

    [Fact]
    public async Task Access_denied_is_not_retried_and_does_not_leak_credentials()
    {
        await using var server = new FaultInjectingS3Server((_, _) => new FaultResponse(403, ErrorCode: "AccessDenied"));
        await using var provider = CreateProvider(server.Endpoint, new S3ProviderOptions(
            maxRetries: 2,
            operationTimeout: TimeSpan.FromSeconds(2),
            retryBaseDelay: TimeSpan.FromMilliseconds(10)));

        var exception = await Assert.ThrowsAsync<S3ProviderException>(() => provider.GetAsync("denied/key.bin"));

        Assert.Equal("GetObject", exception.Operation);
        Assert.Equal(S3ErrorCategory.AccessDenied, exception.Category);
        Assert.False(exception.IsRetryable);
        Assert.Equal(1, exception.Attempts);
        Assert.Equal(403, exception.StatusCode);
        Assert.Equal("AccessDenied", exception.ErrorCode);
        Assert.Equal(1, server.RequestCount);
        var rendered = exception.ToString();
        Assert.DoesNotContain(TestAccessKey, rendered, StringComparison.Ordinal);
        Assert.DoesNotContain(TestSecretKey, rendered, StringComparison.Ordinal);
        output.WriteLine(
            $"S03_ACCESS_DENIED=PASS attempts={exception.Attempts} server_requests={server.RequestCount} " +
            $"credentials_in_exception=false");
    }

    [Fact]
    public async Task Timeout_is_mapped_and_retried_within_budget()
    {
        await using var server = new FaultInjectingS3Server((_, _) =>
            new FaultResponse(503, ErrorCode: "SlowDown", DelayMilliseconds: 2_000));
        await using var provider = CreateProvider(server.Endpoint, new S3ProviderOptions(
            maxRetries: 1,
            operationTimeout: TimeSpan.FromMilliseconds(120),
            retryBaseDelay: TimeSpan.FromMilliseconds(10)));

        var stopwatch = Stopwatch.StartNew();
        var exception = await Assert.ThrowsAsync<S3ProviderException>(() => provider.HeadAsync("timeout/key.bin"));
        stopwatch.Stop();

        Assert.Equal("HeadObject", exception.Operation);
        Assert.Equal(S3ErrorCategory.Timeout, exception.Category);
        Assert.True(exception.IsRetryable);
        Assert.Equal(2, exception.Attempts);
        Assert.True(stopwatch.Elapsed < TimeSpan.FromMilliseconds(1_200), $"elapsed={stopwatch.Elapsed}");
        await WaitForAsync(() => server.RequestCount == 2);
        output.WriteLine(
            $"S03_TIMEOUT_RETRY=PASS attempts={exception.Attempts} server_requests={server.RequestCount} " +
            $"elapsed_ms={stopwatch.ElapsedMilliseconds} category={exception.Category}");
    }

    [Fact]
    public async Task Caller_cancellation_is_preserved_and_not_retried()
    {
        await using var server = new FaultInjectingS3Server((_, _) =>
            new FaultResponse(200, DelayMilliseconds: 2_000));
        await using var provider = CreateProvider(server.Endpoint, new S3ProviderOptions(
            maxRetries: 2,
            operationTimeout: TimeSpan.FromSeconds(2),
            retryBaseDelay: TimeSpan.FromMilliseconds(10)));
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(120));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            provider.HeadAsync("cancel/key.bin", cancellationToken: cancellation.Token));

        await WaitForAsync(() => server.RequestCount == 1);
        Assert.Equal(1, server.RequestCount);
        output.WriteLine(
            $"S03_CALLER_CANCELLATION=PASS server_requests={server.RequestCount} exception=OperationCanceledException");
    }

    [Fact]
    public async Task Non_idempotent_operations_do_not_retry_on_transient_failure()
    {
        await using var server = new FaultInjectingS3Server((_, _) => new FaultResponse(503, ErrorCode: "SlowDown"));
        await using var provider = CreateProvider(server.Endpoint, new S3ProviderOptions(
            maxRetries: 2,
            operationTimeout: TimeSpan.FromSeconds(2),
            retryBaseDelay: TimeSpan.FromMilliseconds(10)));

        var initiateException = await Assert.ThrowsAsync<S3ProviderException>(() =>
            provider.InitiateMultipartUploadAsync(new S3MultipartInitiateRequest("nonidem/initiate.bin")));
        Assert.Equal("InitiateMultipartUpload", initiateException.Operation);
        Assert.Equal(S3ErrorCategory.Throttled, initiateException.Category);
        Assert.True(initiateException.IsRetryable);
        Assert.Equal(1, initiateException.Attempts);
        Assert.Equal(1, server.RequestCount);

        server.Reset();
        var payload = Encoding.UTF8.GetBytes("non-idempotent-put-payload");
        var putException = await Assert.ThrowsAsync<S3ProviderException>(() =>
            provider.PutAsync(new S3PutRequest("nonidem/put.bin", new MemoryStream(payload), payload.Length)));
        Assert.Equal("PutObject", putException.Operation);
        Assert.True(putException.IsRetryable);
        Assert.Equal(1, putException.Attempts);
        Assert.Equal(1, server.RequestCount);
        output.WriteLine(
            $"S03_NON_IDEMPOTENT_NO_RETRY=PASS initiate_attempts={initiateException.Attempts} " +
            $"put_attempts={putException.Attempts} server_requests_per_operation=1");
    }

    [Fact]
    public async Task Upload_part_retry_rewinds_seekable_stream_and_preserves_payload()
    {
        await using var server = new FaultInjectingS3Server((attempt, _) => attempt == 1
            ? new FaultResponse(503, ErrorCode: "SlowDown")
            : new FaultResponse(200, ETag: "part-etag"), captureBodies: true);
        await using var provider = CreateProvider(server.Endpoint, new S3ProviderOptions(
            maxRetries: 1,
            operationTimeout: TimeSpan.FromSeconds(2),
            retryBaseDelay: TimeSpan.FromMilliseconds(10)));
        var payload = Encoding.UTF8.GetBytes("part-payload-replay-check-0123456789");
        using var source = new MemoryStream(payload);

        var part = await provider.UploadPartAsync(
            new S3UploadPartRequest("multipart/part.bin", "upload-123", 3, source, payload.Length));

        Assert.Equal(3, part.PartNumber);
        Assert.Equal("part-etag", part.ETag);
        Assert.Equal(2, server.RequestCount);
        var bodies = server.CapturedBodies;
        Assert.Equal(2, bodies.Count);
        Assert.All(bodies, body => Assert.True(ContainsBytes(body, payload), "part payload missing from request body"));
        output.WriteLine(
            $"S03_UPLOADPART_REWIND=PASS attempts=2 server_requests={server.RequestCount} " +
            $"bodies_captured={bodies.Count} payload_present_in_both=true");
    }

    [Fact]
    public async Task Abort_is_retry_safe_and_missing_upload_is_idempotent_success()
    {
        await using var server = new FaultInjectingS3Server((attempt, _) => attempt == 1
            ? new FaultResponse(503, ErrorCode: "SlowDown")
            : new FaultResponse(404, ErrorCode: "NoSuchUpload"));
        await using var provider = CreateProvider(server.Endpoint, new S3ProviderOptions(
            maxRetries: 2,
            operationTimeout: TimeSpan.FromSeconds(2),
            retryBaseDelay: TimeSpan.FromMilliseconds(10)));

        await provider.AbortMultipartUploadAsync("multipart/abort.bin", "upload-abc");

        Assert.Equal(2, server.RequestCount);
        output.WriteLine(
            $"S03_ABORT_IDEMPOTENT=PASS server_requests={server.RequestCount} attempt1=503 SlowDown attempt2=404 NoSuchUpload swallowed=true");
    }

    [Fact]
    public async Task Complete_multipart_maps_missing_upload_to_not_found_without_retry()
    {
        await using var server = new FaultInjectingS3Server((_, _) => new FaultResponse(404, ErrorCode: "NoSuchUpload"));
        await using var provider = CreateProvider(server.Endpoint, new S3ProviderOptions(
            maxRetries: 2,
            operationTimeout: TimeSpan.FromSeconds(2),
            retryBaseDelay: TimeSpan.FromMilliseconds(10)));

        var exception = await Assert.ThrowsAsync<S3ProviderException>(() =>
            provider.CompleteMultipartUploadAsync(new S3CompleteMultipartRequest(
                "multipart/complete.bin",
                "upload-missing",
                [new S3UploadedPart(1, "etag-1")])));

        Assert.Equal("CompleteMultipartUpload", exception.Operation);
        Assert.Equal(S3ErrorCategory.NotFound, exception.Category);
        Assert.False(exception.IsRetryable);
        Assert.Equal(1, exception.Attempts);
        Assert.Equal(404, exception.StatusCode);
        Assert.Equal("NoSuchUpload", exception.ErrorCode);
        Assert.Equal(1, server.RequestCount);
        output.WriteLine(
            $"S03_COMPLETE_NOT_FOUND=PASS attempts={exception.Attempts} server_requests={server.RequestCount} " +
            $"category={exception.Category} retryable={exception.IsRetryable}");
    }

    [Fact]
    public void Options_validation_rejects_unbounded_retries_and_invalid_timeouts()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new S3ProviderOptions(maxRetries: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new S3ProviderOptions(maxRetries: 6));
        Assert.Throws<ArgumentOutOfRangeException>(() => new S3ProviderOptions(operationTimeout: TimeSpan.Zero));
        Assert.Throws<ArgumentOutOfRangeException>(() => new S3ProviderOptions(operationTimeout: TimeSpan.FromMinutes(11)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new S3ProviderOptions(retryBaseDelay: TimeSpan.FromMilliseconds(-1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new S3ProviderOptions(retryBaseDelay: TimeSpan.FromSeconds(31)));

        var custom = new S3ProviderOptions(3, TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(25));
        Assert.Equal(3, custom.MaxRetries);
        Assert.Equal(TimeSpan.FromSeconds(5), custom.OperationTimeout);
        Assert.Equal(TimeSpan.FromMilliseconds(25), custom.RetryBaseDelay);
        Assert.Equal(2, S3ProviderOptions.Default.MaxRetries);
        output.WriteLine("S03_OPTIONS_VALIDATION=PASS invalid_cases=6 default_max_retries=2 max_allowed_retries=5");
    }

    private IS3Provider CreateProvider(string endpoint, S3ProviderOptions options)
    {
        var profile = StorageProfile.Create(
            TenantId,
            Guid.NewGuid(),
            "s03-error-retry-profile",
            StorageProviderType.S3,
            endpoint,
            "us-east-1",
            "fault-bucket",
            "tenant/s03/",
            "env://CLOUDVNA_S3_TEST_SECRET_REF",
            StorageEncryptionMode.EnvelopeAesGcm,
            "local-kek://contract-test",
            true,
            true,
            true,
            StorageLifecycleClass.Standard);
        return _factory.Create(profile, new S3ProviderCredentials(TestAccessKey, TestSecretKey), options);
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(2);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(10);
        }
    }

    private static bool ContainsBytes(byte[] haystack, byte[] needle)
    {
        if (needle.Length == 0) return true;
        for (var i = 0; i <= haystack.Length - needle.Length; i++)
        {
            var matched = true;
            for (var j = 0; j < needle.Length; j++)
            {
                if (haystack[i + j] != needle[j])
                {
                    matched = false;
                    break;
                }
            }

            if (matched) return true;
        }

        return false;
    }
}

internal sealed record FaultResponse(
    int StatusCode,
    string? ErrorCode = null,
    string? Body = null,
    string? ETag = null,
    int DelayMilliseconds = 0,
    string? ErrorMessage = null);

/// <summary>最小本地 HTTP 故障注入端点，用于验证重试次数、超时映射与请求体回放。</summary>
internal sealed class FaultInjectingS3Server : IAsyncDisposable
{
    private readonly HttpListener _listener;
    private readonly CancellationTokenSource _cts = new();
    private readonly Func<int, HttpListenerRequest, FaultResponse> _responder;
    private readonly Task _acceptLoop;
    private readonly bool _captureBodies;
    private readonly List<byte[]> _bodies = [];
    private readonly List<IReadOnlyDictionary<string, string>> _headers = [];
    private int _requestCount;

    public FaultInjectingS3Server(
        Func<int, HttpListenerRequest, FaultResponse> responder,
        bool captureBodies = false)
    {
        _responder = responder;
        _captureBodies = captureBodies;
        var port = GetFreePort();
        Endpoint = $"http://127.0.0.1:{port}";
        _listener = new HttpListener();
        _listener.Prefixes.Add(Endpoint + "/");
        _listener.Start();
        _acceptLoop = Task.Run(AcceptLoopAsync);
    }

    public string Endpoint { get; }

    public int RequestCount => Volatile.Read(ref _requestCount);

    public IReadOnlyList<byte[]> CapturedBodies
    {
        get
        {
            lock (_bodies)
            {
                return _bodies.ToArray();
            }
        }
    }

    public IReadOnlyList<IReadOnlyDictionary<string, string>> CapturedHeaders
    {
        get
        {
            lock (_headers)
            {
                return _headers.ToArray();
            }
        }
    }

    public void Reset()
    {
        Interlocked.Exchange(ref _requestCount, 0);
        lock (_bodies)
        {
            _bodies.Clear();
        }
    }

    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        _listener.Stop();
        _listener.Close();
        try
        {
            await _acceptLoop;
        }
        catch (Exception)
        {
        }

        _cts.Dispose();
    }

    private async Task AcceptLoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync();
            }
            catch (HttpListenerException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }

            _ = Task.Run(() => HandleAsync(context));
        }
    }

    private async Task HandleAsync(HttpListenerContext context)
    {
        try
        {
            var attempt = Interlocked.Increment(ref _requestCount);
            var capturedHeaders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var key in context.Request.Headers.AllKeys)
            {
                if (key is not null)
                {
                    capturedHeaders[key] = context.Request.Headers[key] ?? string.Empty;
                }
            }

            lock (_headers)
            {
                _headers.Add(capturedHeaders);
            }

            if (context.Request.HasEntityBody)
            {
                using var bodyStream = new MemoryStream();
                await context.Request.InputStream.CopyToAsync(bodyStream, _cts.Token);
                if (_captureBodies)
                {
                    lock (_bodies)
                    {
                        _bodies.Add(bodyStream.ToArray());
                    }
                }
            }

            var responseSpec = _responder(attempt, context.Request);
            if (responseSpec.DelayMilliseconds > 0)
            {
                await Task.Delay(responseSpec.DelayMilliseconds, _cts.Token);
            }

            var payload = responseSpec.StatusCode >= 400
                ? Encoding.UTF8.GetBytes(
                    $"<?xml version=\"1.0\" encoding=\"UTF-8\"?><Error><Code>{responseSpec.ErrorCode ?? "InternalError"}</Code>" +
                    $"<Message>{responseSpec.ErrorMessage ?? "injected error"}</Message><RequestId>injected-request-id</RequestId></Error>")
                : Encoding.UTF8.GetBytes(responseSpec.Body ?? string.Empty);
            var response = context.Response;
            response.StatusCode = responseSpec.StatusCode;
            response.ContentType = "application/xml";
            if (responseSpec.ETag is not null)
            {
                response.Headers["ETag"] = $"\"{responseSpec.ETag}\"";
            }

            response.ContentLength64 = payload.Length;
            if (payload.Length > 0 && !string.Equals(context.Request.HttpMethod, "HEAD", StringComparison.OrdinalIgnoreCase))
            {
                await response.OutputStream.WriteAsync(payload, _cts.Token);
            }

            response.Close();
        }
        catch (Exception)
        {
            try
            {
                context.Response.Abort();
            }
            catch (Exception)
            {
            }
        }
    }

    private static int GetFreePort()
    {
        using var socket = new TcpListener(IPAddress.Loopback, 0);
        socket.Start();
        var port = ((IPEndPoint)socket.LocalEndpoint).Port;
        socket.Stop();
        return port;
    }
}

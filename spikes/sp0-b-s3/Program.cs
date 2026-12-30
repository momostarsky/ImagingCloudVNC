using System.Net;
using System.Reflection;
using Amazon;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;

namespace CloudVNA.Spike.Sp0B;

internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        var options = ParseArgs(args);
        var assemblyVersion = Assembly.GetExecutingAssembly()
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? Assembly.GetExecutingAssembly().GetName().Version?.ToString()
            ?? "unknown";

        Console.WriteLine($"SP0B_SPIKE=sp0-b-s3 aws_sdk_s3={assemblyVersion}");
        if (options.Scenario == "digest-selftest")
        {
            return DigestHeader.RunSelfTest();
        }

        if (options.Backend is null or "banner")
        {
            Console.WriteLine("usage=--backend <minio|aws> [--create-bucket] [--require-credentials] [--scenario <probe|streaming-multipart|envelope-conditional>] [--object-size-mib <n>] [--part-size-mib <n>]");
            return 0;
        }

        var accessKey = Environment.GetEnvironmentVariable("AWS_ACCESS_KEY_ID");
        var secretKey = Environment.GetEnvironmentVariable("AWS_SECRET_ACCESS_KEY");
        var sessionToken = Environment.GetEnvironmentVariable("AWS_SESSION_TOKEN");
        var hasCredentials = !string.IsNullOrWhiteSpace(accessKey) && !string.IsNullOrWhiteSpace(secretKey);

        if (options.Backend == "aws" && !hasCredentials)
        {
            Console.WriteLine("SP0B_AWS_REAL=SKIPPED_NO_CREDENTIALS required_env=AWS_ACCESS_KEY_ID,AWS_SECRET_ACCESS_KEY note=no_aws_test_account_at_E0");
            return options.RequireCredentials ? 2 : 0;
        }

        if (!hasCredentials)
        {
            Console.Error.WriteLine("SP0B_CONNECT=FAIL reason=missing_env_credentials required_env=AWS_ACCESS_KEY_ID,AWS_SECRET_ACCESS_KEY");
            return 1;
        }

        var regionName = Environment.GetEnvironmentVariable("SP0B_S3_REGION")
            ?? Environment.GetEnvironmentVariable("AWS_REGION")
            ?? "us-east-1";
        var bucket = Environment.GetEnvironmentVariable("SP0B_S3_BUCKET") ?? string.Empty;
        var endpoint = Environment.GetEnvironmentVariable("SP0B_S3_ENDPOINT") ?? string.Empty;

        if (options.Backend == "minio" && string.IsNullOrWhiteSpace(endpoint))
        {
            Console.Error.WriteLine("SP0B_CONNECT=FAIL reason=missing_SP0B_S3_ENDPOINT");
            return 1;
        }

        if (options.Backend == "aws" && string.IsNullOrWhiteSpace(bucket))
        {
            Console.Error.WriteLine("SP0B_AWS_REAL=SKIPPED_NO_BUCKET required_env=SP0B_S3_BUCKET");
            return options.RequireCredentials ? 2 : 0;
        }

        var config = BuildConfig(options.Backend, endpoint, regionName);
        AWSCredentials credentials = string.IsNullOrWhiteSpace(sessionToken)
            ? new BasicAWSCredentials(accessKey, secretKey)
            : new SessionAWSCredentials(accessKey, secretKey, sessionToken);

        var displayEndpoint = options.Backend == "minio" ? endpoint : $"s3.{regionName}.amazonaws.com";
        Console.WriteLine(
            $"SP0B_ENV backend={options.Backend} endpoint={displayEndpoint} region={regionName} bucket={Redact(bucket)} " +
            $"access_key_present=true secret_key_present=true session_token_present={!string.IsNullOrWhiteSpace(sessionToken)} credential_source=env");

        try
        {
            using var client = new AmazonS3Client(credentials, config);
            if (options.Scenario == "streaming-multipart")
            {
                return await StreamingMultipartPoc.RunAsync(
                    client,
                    options.Backend,
                    bucket,
                    options.ObjectSizeMiB,
                    options.PartSizeMiB,
                    options.CreateBucket,
                    CancellationToken.None);
            }

            if (options.Scenario == "envelope-conditional")
            {
                return await EnvelopeConditionalPoc.RunAsync(
                    client,
                    options.Backend,
                    bucket,
                    options.CreateBucket,
                    CancellationToken.None);
            }

            var list = await client.ListBucketsAsync(CancellationToken.None);
            var bucketNames = list.Buckets?.Select(b => b.BucketName).ToList() ?? [];
            var bucketExists = false;

            if (!string.IsNullOrWhiteSpace(bucket))
            {
                try
                {
                    var head = await client.HeadBucketAsync(new HeadBucketRequest { BucketName = bucket }, CancellationToken.None);
                    bucketExists = head.HttpStatusCode == HttpStatusCode.OK;
                }
                catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound)
                {
                    if (options.CreateBucket && options.Backend == "minio")
                    {
                        await client.PutBucketAsync(new PutBucketRequest { BucketName = bucket }, CancellationToken.None);
                        var head = await client.HeadBucketAsync(new HeadBucketRequest { BucketName = bucket }, CancellationToken.None);
                        bucketExists = head.HttpStatusCode == HttpStatusCode.OK;
                    }
                }
            }

            Console.WriteLine(
                $"SP0B_CONNECT=PASS backend={options.Backend} buckets_visible={bucketNames.Count} " +
                $"bucket={(string.IsNullOrWhiteSpace(bucket) ? "unset" : Redact(bucket))} bucket_present={(string.IsNullOrWhiteSpace(bucket) ? "n/a" : bucketExists.ToString().ToLowerInvariant())}");
            if (options.Backend == "aws")
            {
                Console.WriteLine("SP0B_AWS_REAL=PASS authenticated_connectivity=true");
            }

            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"SP0B_CONNECT=FAIL backend={options.Backend} error={ex.GetType().Name} message={Redact(ex.Message)}");
            return 1;
        }
    }

    private static AmazonS3Config BuildConfig(string backend, string endpoint, string regionName)
    {
        if (backend == "minio")
        {
            return new AmazonS3Config
            {
                ServiceURL = endpoint,
                ForcePathStyle = true,
                AuthenticationRegion = regionName,
                UseHttp = endpoint.StartsWith("http://", StringComparison.OrdinalIgnoreCase),
            };
        }

        return new AmazonS3Config
        {
            RegionEndpoint = RegionEndpoint.GetBySystemName(regionName),
        };
    }

    private static string Redact(string value)
        => value.Contains("secret", StringComparison.OrdinalIgnoreCase)
            || value.Contains("password", StringComparison.OrdinalIgnoreCase)
            || value.Contains("access_key", StringComparison.OrdinalIgnoreCase)
            ? "[redacted]"
            : value;

    private static Options ParseArgs(string[] args)
    {
        var options = new Options();
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--backend" when i + 1 < args.Length:
                    options.Backend = args[++i].ToLowerInvariant();
                    break;
                case "--scenario" when i + 1 < args.Length:
                    options.Scenario = args[++i].ToLowerInvariant();
                    break;
                case "--object-size-mib" when i + 1 < args.Length:
                    options.ObjectSizeMiB = int.Parse(args[++i], System.Globalization.CultureInfo.InvariantCulture);
                    break;
                case "--part-size-mib" when i + 1 < args.Length:
                    options.PartSizeMiB = int.Parse(args[++i], System.Globalization.CultureInfo.InvariantCulture);
                    break;
                case "--create-bucket":
                    options.CreateBucket = true;
                    break;
                case "--require-credentials":
                    options.RequireCredentials = true;
                    break;
                default:
                    throw new ArgumentException($"unknown argument: {args[i]}");
            }
        }

        return options;
    }

    private sealed class Options
    {
        public string? Backend { get; set; }
        public string? Scenario { get; set; }
        public int ObjectSizeMiB { get; set; } = 100;
        public int PartSizeMiB { get; set; } = 8;
        public bool CreateBucket { get; set; }
        public bool RequireCredentials { get; set; }
    }
}

using System.Globalization;
using System.Text.Json;

namespace CloudVNA.TestDataGenerator;

internal static class Program
{
    private static int Main(string[] args)
    {
        long? seed = null;
        string? outputDirectory = null;

        for (var index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--seed":
                    if (index + 1 >= args.Length ||
                        !long.TryParse(args[index + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedSeed))
                    {
                        return Usage("--seed 需要整数参数");
                    }

                    seed = parsedSeed;
                    index++;
                    break;
                case "--output":
                    if (index + 1 >= args.Length)
                    {
                        return Usage("--output 需要目录参数");
                    }

                    outputDirectory = args[index + 1];
                    index++;
                    break;
                default:
                    return Usage($"未知参数：{args[index]}");
            }
        }

        if (seed is null || string.IsNullOrWhiteSpace(outputDirectory))
        {
            return Usage("必须显式提供 --seed <int> 与 --output <dir>");
        }

        try
        {
            var manifest = SyntheticDicomGenerator.Generate(seed.Value, outputDirectory, verifyKnownHashes: true);
            SyntheticDicomGenerator.VerifyParsable(outputDirectory);

            Console.WriteLine("SYNTHETIC_DICOM_GENERATOR=PASS");
            Console.WriteLine($"GENERATOR_VERSION={SyntheticDicomGenerator.GeneratorVersion}");
            Console.WriteLine($"SEED={manifest.Seed}");
            Console.WriteLine($"SAMPLES={manifest.Samples.Count}");
            Console.WriteLine($"KNOWN_HASH_CHECK={(seed.Value == SyntheticDicomGenerator.DefaultSeed ? "PASS" : "SKIPPED_NON_DEFAULT_SEED")}");
            foreach (var sample in manifest.Samples)
            {
                Console.WriteLine(
                    $"SAMPLE name={sample.Name} file={sample.File} bytes={sample.Bytes} sha256={sample.Sha256} " +
                    $"modality={sample.Modality} frames={sample.Frames} burnedIn={sample.BurnedInAnnotation} " +
                    $"privateTag={sample.HasPrivateTag.ToString().ToLowerInvariant()} " +
                    $"nestedPrivateTag={sample.HasNestedPrivateTag.ToString().ToLowerInvariant()} " +
                    $"knownHashVerified={sample.KnownHashVerified.ToString().ToLowerInvariant()}");
            }

            Console.WriteLine($"MANIFEST={Path.Combine(outputDirectory, "index.json")}");
            Console.WriteLine("SYNTHETIC_DICOM_SELF_CHECK=PASS");
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"SYNTHETIC_DICOM_GENERATOR=FAIL error={JsonSerializer.Serialize(exception.Message)}");
            return 1;
        }
    }

    private static int Usage(string message)
    {
        Console.Error.WriteLine($"参数错误：{message}");
        Console.Error.WriteLine("用法：CloudVNA.TestDataGenerator --seed <int> --output <dir>");
        return 2;
    }
}

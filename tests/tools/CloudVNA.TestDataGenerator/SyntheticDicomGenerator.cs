using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FellowOakDicom;
using FellowOakDicom.Imaging;
using FellowOakDicom.IO.Buffer;

namespace CloudVNA.TestDataGenerator;

internal sealed record SampleSpec(
    string Name,
    string FileName,
    string Modality,
    int Frames,
    bool? BurnedInAnnotation,
    bool HasPrivateTag,
    bool HasNestedPrivateTag,
    DicomUID SopClassUid,
    bool BurnedInText);

internal sealed record SampleManifestEntry(
    string Name,
    string File,
    string Sha256,
    long Bytes,
    string Modality,
    int Frames,
    string BurnedInAnnotation,
    bool HasPrivateTag,
    bool HasNestedPrivateTag,
    bool KnownHashVerified);

internal sealed record SampleManifest(
    int SchemaVersion,
    string Generator,
    string GeneratorVersion,
    long Seed,
    string TransferSyntaxUid,
    string PatientSentinel,
    IReadOnlyList<SampleManifestEntry> Samples);

internal static class SyntheticDicomGenerator
{
    internal const long DefaultSeed = 20261231;
    internal const string GeneratorVersion = "1.0.0";
    internal const string PatientSentinel = "SYNTHETIC_PATIENT_XYZ";

    // 项目规格显式使用 (0012,0030) 作为 Burned In Annotation 契约 Tag；
    // 同时写入 DICOM 标准 Tag (0028,0301)，保证两类读取方均可识别。
    private static readonly DicomTag ContractBurnedInAnnotationTag = new(0x0012, 0x0030);

    // 固定默认种子下的已归档 SHA-256（小写十六进制），用于回归校验“已知哈希”。
    internal static readonly IReadOnlyDictionary<string, string> DefaultExpectedHashes =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["ct-single-frame"] = "90fcf73958eaf42544e7bb16d493d35b2ea86dbc0389f9d188295ada06b983bb",
            ["ct-multiframe"] = "63b5b586f0d0d1e9cc301669a4c437fa8e7666a947e88e7d713364ef61357c32",
            ["mr-multiframe"] = "74ff65b269e9b881a75d3f08dbba5d4bda4aaf41cc7ac681eb46c84b119ab429",
            ["private-tag-nested"] = "930734380df1d269f2ae757a2732692d57f6f07741825c3c9d9fa61be4364bce",
            ["burned-in-yes"] = "ef0c12fbd87e4dfe59287ad20d3cd1a2ba15bf6636f4511fcb531b14abcbc88a",
            ["burned-in-no"] = "e00e9f4804286d4d29ea89f73d90cf03275a110d296a0ececc1d72307a8d3e57",
            ["burned-in-missing"] = "4f96097672aa2e16b3a1a04e7109af3390b2e7c54a4321f0e8e76cd00c3ee4dd",
        };

    private static readonly SampleSpec[] Samples =
    [
        new("ct-single-frame", "ct-single-frame.dcm", "CT", 1, false, false, false, DicomUID.CTImageStorage, false),
        new("ct-multiframe", "ct-multiframe.dcm", "CT", 4, false, false, false, DicomUID.EnhancedCTImageStorage, false),
        new("mr-multiframe", "mr-multiframe.dcm", "MR", 3, false, false, false, DicomUID.EnhancedMRImageStorage, false),
        new("private-tag-nested", "private-tag-nested.dcm", "CT", 1, false, true, true, DicomUID.CTImageStorage, false),
        new("burned-in-yes", "burned-in-yes.dcm", "CR", 1, true, false, false, DicomUID.ComputedRadiographyImageStorage, true),
        new("burned-in-no", "burned-in-no.dcm", "CT", 1, false, false, false, DicomUID.CTImageStorage, false),
        new("burned-in-missing", "burned-in-missing.dcm", "CR", 1, null, false, false, DicomUID.ComputedRadiographyImageStorage, false),
    ];

    internal static SampleManifest Generate(long seed, string outputDirectory, bool verifyKnownHashes)
    {
        Directory.CreateDirectory(outputDirectory);
        var entries = new List<SampleManifestEntry>(Samples.Length);
        var expected = verifyKnownHashes && seed == DefaultSeed ? DefaultExpectedHashes : null;

        for (var index = 0; index < Samples.Length; index++)
        {
            var spec = Samples[index];
            var dataset = BuildDataset(spec, seed, index + 1);
            var file = new DicomFile(dataset);
            var path = Path.Combine(outputDirectory, spec.FileName);
            file.Save(path);

            var bytes = File.ReadAllBytes(path);
            var sha256 = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            var knownHashVerified = false;
            if (expected is not null)
            {
                if (!expected.TryGetValue(spec.Name, out var expectedHash))
                {
                    throw new InvalidOperationException($"缺少已知哈希条目：{spec.Name}");
                }

                if (expectedHash.StartsWith("__", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException($"已知哈希占位符未替换：{spec.Name}");
                }

                if (!string.Equals(sha256, expectedHash, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException(
                        $"已知哈希不匹配：{spec.Name} expected={expectedHash} actual={sha256}");
                }

                knownHashVerified = true;
            }

            entries.Add(new SampleManifestEntry(
                spec.Name,
                spec.FileName,
                sha256,
                bytes.LongLength,
                spec.Modality,
                spec.Frames,
                spec.BurnedInAnnotation switch { true => "YES", false => "NO", null => "MISSING" },
                spec.HasPrivateTag,
                spec.HasNestedPrivateTag,
                knownHashVerified));
        }

        var manifest = new SampleManifest(
            SchemaVersion: 1,
            Generator: "CloudVNA.TestDataGenerator",
            GeneratorVersion: GeneratorVersion,
            Seed: seed,
            TransferSyntaxUid: DicomTransferSyntax.ExplicitVRLittleEndian.UID.UID,
            PatientSentinel: PatientSentinel,
            Samples: entries);

        var manifestJson = JsonSerializer.Serialize(
            manifest,
            new JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        File.WriteAllText(Path.Combine(outputDirectory, "index.json"), manifestJson + "\n", new UTF8Encoding(false));
        return manifest;
    }

    internal static void VerifyParsable(string outputDirectory)
    {
        foreach (var spec in Samples)
        {
            var path = Path.Combine(outputDirectory, spec.FileName);
            var file = DicomFile.Open(path);
            if (file.FileMetaInfo.TransferSyntax != DicomTransferSyntax.ExplicitVRLittleEndian)
            {
                throw new InvalidOperationException($"传输语法不符合预期：{spec.Name}");
            }

            var dataset = file.Dataset;
            if (!dataset.Contains(DicomTag.SOPInstanceUID) || !dataset.Contains(DicomTag.PixelData))
            {
                throw new InvalidOperationException($"DICOM 结构不完整：{spec.Name}");
            }

            if (spec.Frames > 1 && dataset.GetSingleValue<int>(DicomTag.NumberOfFrames) != spec.Frames)
            {
                throw new InvalidOperationException($"多帧数量不符合预期：{spec.Name}");
            }

            if (spec.HasPrivateTag && !ContainsTag(dataset, 0x0011, 0x0010, 0x0011, 0x1001))
            {
                throw new InvalidOperationException($"私有 Tag 缺失：{spec.Name}");
            }

            if (spec.HasNestedPrivateTag && !SequenceContainsNestedPrivateTag(dataset))
            {
                throw new InvalidOperationException($"嵌套序列私有 Tag 缺失：{spec.Name}");
            }

            var burnedInPresent =
                dataset.Any(element => element.Tag.Group == 0x0028 && element.Tag.Element == 0x0301) ||
                dataset.Any(element => element.Tag.Group == 0x0012 && element.Tag.Element == 0x0030);
            if (spec.BurnedInAnnotation is null && burnedInPresent)
            {
                throw new InvalidOperationException($"Burned-in 样本不应含 0012,0030/0028,0301：{spec.Name}");
            }

            if (spec.BurnedInAnnotation is not null)
            {
                var expectedValue = spec.BurnedInAnnotation.Value ? "YES" : "NO";
                var standardValue = dataset.GetSingleValueOrDefault(DicomTag.BurnedInAnnotation, string.Empty);
                var contractValue = dataset.GetSingleValueOrDefault(ContractBurnedInAnnotationTag, string.Empty);
                if (standardValue != expectedValue || contractValue != expectedValue)
                {
                    throw new InvalidOperationException($"Burned-in 取值不符合预期：{spec.Name}");
                }
            }
        }
    }

    private static bool SequenceContainsNestedPrivateTag(DicomDataset dataset)
    {
        if (!dataset.TryGetSequence(DicomTag.RequestAttributesSequence, out var sequence))
        {
            return false;
        }

        return sequence.Items.Any(item =>
            item.Any(element => element.Tag.Group == 0x0013 && element.Tag.Element == 0x0010) &&
            item.Any(element => element.Tag.Group == 0x0013 && element.Tag.Element == 0x1001));
    }

    private static bool ContainsTag(DicomDataset dataset, ushort firstGroup, ushort firstElement, ushort secondGroup, ushort secondElement)
    {
        return dataset.Any(element => element.Tag.Group == firstGroup && element.Tag.Element == firstElement) &&
            dataset.Any(element => element.Tag.Group == secondGroup && element.Tag.Element == secondElement);
    }

    private static DicomDataset BuildDataset(SampleSpec spec, long seed, int sequence)
    {
        var patientName = $"{PatientSentinel}^D_{sequence:D2}";
        var patientId = $"SYNTHPID_T01_{sequence:D4}";

        var dataset = new DicomDataset
        {
            { DicomTag.SpecificCharacterSet, "ISO_IR 192" },
            { DicomTag.SOPClassUID, spec.SopClassUid },
            { DicomTag.SOPInstanceUID, DeterministicUid(seed, $"{spec.Name}|sop-instance") },
            { DicomTag.PatientName, patientName },
            { DicomTag.PatientID, patientId },
            { DicomTag.PatientBirthDate, "19700101" },
            { DicomTag.PatientSex, "O" },
            { DicomTag.PatientComments, "SYNTHETIC_PHI_MARKER_S02_COMMENT" },
            { DicomTag.StudyInstanceUID, DeterministicUid(seed, $"{spec.Name}|study-instance") },
            { DicomTag.SeriesInstanceUID, DeterministicUid(seed, $"{spec.Name}|series-instance") },
            { DicomTag.FrameOfReferenceUID, DeterministicUid(seed, $"{spec.Name}|frame-of-reference") },
            { DicomTag.Modality, spec.Modality },
            { DicomTag.StudyDate, "20260101" },
            { DicomTag.SeriesDate, "20260101" },
            { DicomTag.ContentDate, "20260101" },
            { DicomTag.StudyTime, "120000" },
            { DicomTag.SeriesTime, "120000" },
            { DicomTag.ContentTime, "120000" },
            { DicomTag.AcquisitionDateTime, "20260101120000" },
            { DicomTag.StudyID, "S02" },
            { DicomTag.SeriesNumber, "1" },
            { DicomTag.InstanceNumber, "1" },
            { DicomTag.AccessionNumber, $"SYNACC_S02_{sequence:D4}" },
            { DicomTag.StudyDescription, $"SYNTHETIC S02 {spec.Name}" },
            { DicomTag.SeriesDescription, $"SYNTHETIC S02 {spec.Name}" },
            { DicomTag.Manufacturer, "CloudVNA SYNTHETIC" },
            { DicomTag.InstitutionName, "SYNTHETIC_TEST_INSTITUTION" },
            { DicomTag.ReferringPhysicianName, "SYNTHETIC_REFERRER^S02" },
            { DicomTag.ImageType, "ORIGINAL", "PRIMARY" },
            { DicomTag.SamplesPerPixel, "1" },
            { DicomTag.PhotometricInterpretation, "MONOCHROME2" },
            { DicomTag.Rows, "64" },
            { DicomTag.Columns, "64" },
            { DicomTag.BitsAllocated, "16" },
            { DicomTag.BitsStored, "16" },
            { DicomTag.HighBit, "15" },
            { DicomTag.PixelRepresentation, "0" },
            { DicomTag.PixelSpacing, "0.5", "0.5" },
            { DicomTag.SliceThickness, "1.0" },
        };

        if (spec.Modality == "CT")
        {
            dataset.Add(DicomTag.KVP, "120");
        }

        if (spec.Frames > 1)
        {
            dataset.Add(DicomTag.NumberOfFrames, spec.Frames.ToString(System.Globalization.CultureInfo.InvariantCulture));
            dataset.Add(DicomTag.FrameTime, "100");
            var perFrame = new List<DicomDataset>(spec.Frames);
            for (var frame = 1; frame <= spec.Frames; frame++)
            {
                perFrame.Add(new DicomDataset
                {
                    {
                        DicomTag.FrameContentSequence,
                        new DicomDataset
                        {
                            { DicomTag.FrameAcquisitionNumber, frame.ToString(System.Globalization.CultureInfo.InvariantCulture) },
                            { DicomTag.DimensionIndexValues, frame.ToString(System.Globalization.CultureInfo.InvariantCulture) },
                        }
                    },
                });
            }

            dataset.Add(new DicomSequence(DicomTag.PerFrameFunctionalGroupsSequence, perFrame.ToArray()));
        }

        if (spec.BurnedInAnnotation is not null)
        {
            var burnedInValue = spec.BurnedInAnnotation.Value ? "YES" : "NO";
            dataset.Add(DicomTag.BurnedInAnnotation, burnedInValue);
            dataset.Add(new DicomShortString(ContractBurnedInAnnotationTag, burnedInValue));
        }

        if (spec.BurnedInText)
        {
            dataset.Add(DicomTag.ImageComments, "SYNTHETIC_BURNED_IN_TEXT_S02");
        }

        if (spec.HasPrivateTag)
        {
            dataset.Add(new DicomLongString(new DicomTag(0x0011, 0x0010), "CLOUDVNA_S02_TEST"));
            dataset.Add(new DicomLongString(new DicomTag(0x0011, 0x1001), "SYNTHETIC_PHI_MARKER_S02_PRIVATE"));
        }

        if (spec.HasNestedPrivateTag)
        {
            var nestedItem = new DicomDataset
            {
                { DicomTag.ReferencedSOPClassUID, spec.SopClassUid },
                { DicomTag.ReferencedSOPInstanceUID, DeterministicUid(seed, $"{spec.Name}|referenced-sop-instance") },
                { DicomTag.AccessionNumber, $"SYNACC_S02_{sequence:D4}" },
                new DicomLongString(new DicomTag(0x0013, 0x0010), "CLOUDVNA_S02_NESTED"),
                new DicomLongString(new DicomTag(0x0013, 0x1001), "SYNTHETIC_PHI_MARKER_NESTED_S02"),
            };
            dataset.Add(new DicomSequence(DicomTag.RequestAttributesSequence, nestedItem));
        }

        var pixelData = DicomPixelData.Create(dataset, true);
        for (var frame = 0; frame < spec.Frames; frame++)
        {
            pixelData.AddFrame(new MemoryByteBuffer(BuildPixels(seed, sequence, frame)));
        }

        return dataset;
    }

    private static byte[] BuildPixels(long seed, int sequence, int frame)
    {
        const int rows = 64;
        const int columns = 64;
        const int pixelsPerFrame = rows * columns;
        var buffer = new byte[pixelsPerFrame * 2];
        var state = unchecked((ulong)seed * 0x9E3779B97F4A7C15UL + (ulong)sequence * 0xBF58476D1CE4E5B9UL + (ulong)frame);

        for (var index = 0; index < pixelsPerFrame; index++)
        {
            state += 0x9E3779B97F4A7C15UL;
            var mixed = state;
            mixed = (mixed ^ (mixed >> 30)) * 0xBF58476D1CE4E5B9UL;
            mixed = (mixed ^ (mixed >> 27)) * 0x94D049BB133111EBUL;
            mixed ^= mixed >> 31;
            var value = (ushort)(mixed & 0x0FFF);
            buffer[index * 2] = (byte)(value & 0xFF);
            buffer[index * 2 + 1] = (byte)(value >> 8);
        }

        return buffer;
    }

    private static DicomUID DeterministicUid(long seed, string purpose)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"CloudVNA-S02|{seed}|{purpose}"));
        var decimalBytes = new System.Numerics.BigInteger(hash.AsSpan(0, 16), isUnsigned: true, isBigEndian: true);
        return new DicomUID($"2.25.{decimalBytes}", "CloudVNA Synthetic S02", DicomUidType.SOPInstance);
    }
}

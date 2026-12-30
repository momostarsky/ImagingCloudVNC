using System.Reflection;
using FellowOakDicom;

var assembly = typeof(DicomUID).Assembly;
var assemblyVersion = assembly.GetName().Version?.ToString() ?? "unknown";
var informationalVersion = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
    ?? assemblyVersion;

Console.WriteLine("spike=sp0-a-sc");
Console.WriteLine($"fo-dicom-assembly-version={assemblyVersion}");
Console.WriteLine($"fo-dicom-informational-version={informationalVersion}");
Console.WriteLine($"dicom-dataset-type={typeof(DicomDataset).FullName}");

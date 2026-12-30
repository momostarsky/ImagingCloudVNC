#!/usr/bin/env bash
# SP0-A S04 fo-dicom API 反射核对探针（仅隔离 spike；输出真实程序集签名与静态值）。
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
SPIKE_DIR="$(cd "${SCRIPT_DIR}/.." && pwd)"
DOTNET_ROOT="$(dirname "$(readlink -f "$(command -v dotnet)")")"

dotnet restore "${SPIKE_DIR}/Sp0A.Spike.csproj" --locked-mode --nologo --verbosity minimal >/dev/null
dotnet build "${SPIKE_DIR}/Sp0A.Spike.csproj" --no-restore --nologo --verbosity minimal >/dev/null

TMP_DIR="$(mktemp -d /tmp/sp0a-reflect.XXXXXX)"
trap 'rm -rf "${TMP_DIR}"' EXIT

cp "${SPIKE_DIR}/bin/Debug/net10.0/"*.dll "${TMP_DIR}/"
cp "${SPIKE_DIR}/bin/Debug/net10.0/CloudVNA.Spike.Sp0A.runtimeconfig.json" "${TMP_DIR}/"

CSC_VERSION="$(ls "${DOTNET_ROOT}/sdk" | grep '^10\.' | sort -V | tail -1)"
REF_VERSION="$(ls "${DOTNET_ROOT}/packs/Microsoft.NETCore.App.Ref" | sort -V | tail -1)"
CSC="${DOTNET_ROOT}/sdk/${CSC_VERSION}/Roslyn/bincore/csc.dll"
REFDIR="${DOTNET_ROOT}/packs/Microsoft.NETCore.App.Ref/${REF_VERSION}/ref/net10.0"

cat > "${TMP_DIR}/ReflectProbe.cs" <<'CS'
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using FellowOakDicom;
using FellowOakDicom.Network;
using FellowOakDicom.Network.Client;
using FellowOakDicom.Network.Client.Advanced.Association;
using FellowOakDicom.Network.Client.Advanced.Connection;
using FellowOakDicom.Network.Tls;

internal static class Program
{
    private static int Main()
    {
        var checks = new List<(string Name, bool Pass)>();
        void Check(string name, bool pass) => checks.Add((name, pass));

        var asm = typeof(DicomUID).Assembly;
        Console.WriteLine($"FO_DICOM_ASSEMBLY={asm.GetName().Name}");
        Console.WriteLine($"FO_DICOM_VERSION={asm.GetName().Version}");
        Console.WriteLine($"FO_DICOM_INFORMATIONAL={asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion}");
        Check("assembly-name", asm.GetName().Name == "fo-dicom.core");
        Check("assembly-version", asm.GetName().Version?.ToString() == "5.2.6.0");

        var uidType = typeof(DicomUID);
        foreach (var (fieldName, expectedUid) in new[]
        {
            ("StorageCommitmentPushModel", "1.2.840.10008.1.20.1"),
            ("StorageCommitmentPushModelInstance", "1.2.840.10008.1.20.1.1"),
        })
        {
            var field = uidType.GetField(fieldName, BindingFlags.Public | BindingFlags.Static);
            var value = field?.GetValue(null) as DicomUID;
            Console.WriteLine($"DICUOMUID_FIELD name={fieldName} found={field is not null} type={field?.FieldType.FullName} value={value}");
            Check($"uid-field-{fieldName}", field is not null && value?.UID == expectedUid);
        }

        foreach (var iface in new[] { typeof(IDicomServiceProvider), typeof(IDicomNServiceProvider) })
        {
            Console.WriteLine($"INTERFACE={iface.FullName} namespace={iface.Namespace} assembly={iface.Assembly.GetName().Name}");
            foreach (var method in iface.GetMethods(BindingFlags.Public | BindingFlags.Instance).OrderBy(m => m.Name, StringComparer.Ordinal))
            {
                var parameters = string.Join(", ", method.GetParameters().Select(p => $"{p.ParameterType.FullName} {p.Name}"));
                Console.WriteLine($"  METHOD {method.ReturnType.FullName} {method.Name}({parameters})");
            }
        }

        var nService = typeof(IDicomNServiceProvider);
        Check(
            "interface-IDicomNServiceProvider-OnNActionRequestAsync",
            nService.GetMethod("OnNActionRequestAsync")?.ReturnType == typeof(Task<DicomNActionResponse>));
        Check(
            "interface-IDicomNServiceProvider-OnNEventReportRequestAsync",
            nService.GetMethod("OnNEventReportRequestAsync")?.ReturnType == typeof(Task<DicomNEventReportResponse>));

        var pcType = typeof(DicomPresentationContext);
        foreach (var propName in new[] { "UserRole", "ProviderRole" })
        {
            var prop = pcType.GetProperty(propName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            var setter = prop?.GetSetMethod(nonPublic: true);
            var accessibility = setter is null ? "none" : setter.IsPrivate ? "private" : setter.IsAssembly ? "internal" : setter.IsFamily ? "protected" : "public";
            Console.WriteLine(
                $"PRESENTATION_CONTEXT_PROPERTY name={propName} type={prop?.PropertyType.FullName} " +
                $"getterPublic={prop?.GetGetMethod(nonPublic: false) is not null} setterPublic={prop?.GetSetMethod(nonPublic: false) is not null} " +
                $"setterAccessibility={accessibility}");
            Check($"presentation-context-{propName}-setter-internal", accessibility == "internal");
        }

        foreach (var requestType in new[]
        {
            typeof(DicomNActionRequest),
            typeof(DicomNEventReportRequest),
            typeof(DicomNEventReportResponse),
            typeof(DicomNActionResponse),
        })
        {
            Console.WriteLine($"TYPE={requestType.FullName}");
            foreach (var ctor in requestType.GetConstructors(BindingFlags.Public | BindingFlags.Instance))
            {
                var parameters = string.Join(", ", ctor.GetParameters().Select(p => $"{p.ParameterType.FullName} {p.Name}"));
                Console.WriteLine($"  CTOR({parameters})");
            }
        }

        Check(
            "ctor-DicomNEventReportRequest-3arg",
            typeof(DicomNEventReportRequest).GetConstructor(new[] { typeof(DicomUID), typeof(DicomUID), typeof(ushort) }) is not null);
        Check(
            "ctor-DicomNEventReportResponse-request-status",
            typeof(DicomNEventReportResponse).GetConstructor(new[] { typeof(DicomNEventReportRequest), typeof(DicomStatus) }) is not null);

        foreach (var factoryType in new[] { typeof(DicomServerFactory), typeof(DicomClientFactory) })
        {
            Console.WriteLine($"TYPE={factoryType.FullName}");
            foreach (var method in factoryType.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance)
                .Where(m => !m.IsSpecialName)
                .OrderBy(m => m.Name, StringComparer.Ordinal))
            {
                var generic = method.IsGenericMethodDefinition ? $"<{string.Join(",", method.GetGenericArguments().Select(a => a.Name))}>" : string.Empty;
                var parameters = string.Join(", ", method.GetParameters().Select(p => $"{p.ParameterType.FullName} {p.Name}"));
                Console.WriteLine($"  METHOD {method.ReturnType.FullName} {method.Name}{generic}({parameters})");
            }
        }

        Check(
            "factory-DicomServerFactory-Create-with-ITlsAcceptor",
            typeof(DicomServerFactory).GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Any(m => m.Name == "Create" && m.IsGenericMethodDefinition && m.GetParameters().Any(p => p.ParameterType == typeof(ITlsAcceptor))));
        Check(
            "factory-DicomClientFactory-Create-with-ITlsInitiator",
            typeof(DicomClientFactory).GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Any(m => m.Name == "Create" && m.GetParameters().Any(p => p.ParameterType == typeof(ITlsInitiator))));

        foreach (var connType in new[]
        {
            typeof(IAdvancedDicomClientConnectionFactory),
            typeof(IAdvancedDicomClientConnection),
            typeof(IAdvancedDicomClientAssociation),
        })
        {
            Console.WriteLine($"TYPE={connType.FullName} isInterface={connType.IsInterface}");
            foreach (var method in connType.GetMethods(BindingFlags.Public | BindingFlags.Instance).OrderBy(m => m.Name, StringComparer.Ordinal))
            {
                var parameters = string.Join(", ", method.GetParameters().Select(p => $"{p.ParameterType.FullName} {p.Name}"));
                Console.WriteLine($"  METHOD {method.ReturnType.FullName} {method.Name}({parameters})");
            }
        }

        Check(
            "advanced-connection-OpenAssociationAsync",
            typeof(IAdvancedDicomClientConnection).GetMethod("OpenAssociationAsync") is not null);
        Check(
            "advanced-association-SendRequestAsync",
            typeof(IAdvancedDicomClientAssociation).GetMethods().Any(m => m.Name == "SendRequestAsync"));
        Check(
            "advanced-association-ReleaseAsync",
            typeof(IAdvancedDicomClientAssociation).GetMethods().Any(m => m.Name == "ReleaseAsync"));

        foreach (var tlsType in new[] { typeof(ITlsAcceptor), typeof(ITlsInitiator) })
        {
            Console.WriteLine($"TYPE={tlsType.FullName} isInterface={tlsType.IsInterface}");
            foreach (var method in tlsType.GetMethods(BindingFlags.Public | BindingFlags.Instance).OrderBy(m => m.Name, StringComparer.Ordinal))
            {
                var parameters = string.Join(", ", method.GetParameters().Select(p => $"{p.ParameterType.FullName} {p.Name}"));
                Console.WriteLine($"  METHOD {method.ReturnType.FullName} {method.Name}({parameters})");
            }
        }

        Check("tls-ITlsAcceptor-AcceptTls", typeof(ITlsAcceptor).GetMethod("AcceptTls") is not null);
        Check("tls-ITlsInitiator-InitiateTls", typeof(ITlsInitiator).GetMethod("InitiateTls") is not null);
        Check("dicom-status-success", DicomStatus.Success.Code == 0x0000);

        var failed = 0;
        foreach (var (name, pass) in checks)
        {
            Console.WriteLine($"ASSERT reflection {name}={(pass ? "PASS" : "FAIL")}");
            if (!pass)
            {
                failed++;
            }
        }

        Console.WriteLine($"SP04_REFLECTION={(failed == 0 ? "PASS" : "FAIL")} assertions={checks.Count} failed={failed}");
        return failed == 0 ? 0 : 1;
    }
}
CS

REFS=()
for file in "${REFDIR}"/*.dll; do
  REFS+=("-r:${file}")
done
REFS+=("-r:${TMP_DIR}/fo-dicom.core.dll")

dotnet "${CSC}" -nologo -target:exe -out:"${TMP_DIR}/ReflectProbe.dll" "${REFS[@]}" "${TMP_DIR}/ReflectProbe.cs"
(
  cd "${TMP_DIR}"
  dotnet exec --runtimeconfig CloudVNA.Spike.Sp0A.runtimeconfig.json ReflectProbe.dll
)

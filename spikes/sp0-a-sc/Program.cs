using System.Reflection;
using System.Text;
using FellowOakDicom;
using FellowOakDicom.Network;
using FellowOakDicom.Network.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

if (args.Length == 0)
{
    var assembly = typeof(DicomUID).Assembly;
    var assemblyVersion = assembly.GetName().Version?.ToString() ?? "unknown";
    var informationalVersion = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? assemblyVersion;

    Console.WriteLine("spike=sp0-a-sc");
    Console.WriteLine($"fo-dicom-assembly-version={assemblyVersion}");
    Console.WriteLine($"fo-dicom-informational-version={informationalVersion}");
    Console.WriteLine($"dicom-dataset-type={typeof(DicomDataset).FullName}");
    return 0;
}

IServiceCollection? capturedServices = null;
new DicomSetupBuilder()
    .RegisterServices(s =>
    {
        s.AddFellowOakDicom();
        capturedServices = s;
    })
    .Build();
ReversePoc.ServiceProvider = capturedServices!.BuildServiceProvider();

return args[0] switch
{
    "server" => await RunServerAsync(ParseInt(args, "--port")),
    "client" => await RunClientAsync(ParseInt(args, "--port"), ParseString(args, "--case")),
    "reverse-scp" => await ReversePoc.RunGatewayAsync(args),
    "reverse-client" => await ReversePoc.RunClientAsync(args),
    _ => throw new ArgumentException($"unknown mode: {args[0]}"),
};

static int ParseInt(string[] args, string name)
{
    var index = Array.IndexOf(args, name);
    if (index < 0 || index + 1 >= args.Length)
    {
        throw new ArgumentException($"missing {name}");
    }

    return int.Parse(args[index + 1]);
}

static string ParseString(string[] args, string name)
{
    var index = Array.IndexOf(args, name);
    if (index < 0 || index + 1 >= args.Length)
    {
        throw new ArgumentException($"missing {name}");
    }

    return args[index + 1];
}

static async Task<int> RunServerAsync(int port)
{
    using var server = DicomServerFactory.Create<Sp0AScp>("127.0.0.1", port, null!, Encoding.UTF8, NullLogger.Instance, null!, _ => { });
    ScpLog.Write($"SERVER_LISTEN host=127.0.0.1 port={port} ae={Sp0AScp.ScpAeTitle}");
    await Task.Delay(Timeout.InfiniteTimeSpan);
    return 0;
}

static async Task<int> RunClientAsync(int port, string testCase)
{
    var scenario = Sp0AClientScenario.ByName(testCase);
    var client = DicomClientFactory.Create("127.0.0.1", port, false, Sp0AClientScenario.CallingAe, Sp0AScp.ScpAeTitle);
    client.NegotiateAsyncOps(1, 1);
    var expectedAssociationRejected = scenario.ExpectedAssociationRejected;
    var associationRejected = false;
    var rejectionDetail = "none";
    client.AssociationRejected += (_, e) =>
    {
        associationRejected = true;
        rejectionDetail = $"result={e.Result} source={e.Source} reason={e.Reason}";
    };

    var pc = new DicomPresentationContext(1, DicomUID.StorageCommitmentPushModel, scenario.UserRole, scenario.ProviderRole);
    foreach (var ts in scenario.TransferSyntaxes)
    {
        pc.AddTransferSyntax(ts);
    }

    client.AdditionalPresentationContexts.Add(pc);

    if (scenario.IncludeExtendedNegotiation)
    {
        client.AdditionalExtendedNegotiations.Add(
            new DicomExtendedNegotiation(DicomUID.StorageCommitmentPushModel, new DicomServiceApplicationInfo(new byte[] { 1 })));
    }

    var request = new DicomNActionRequest(
        scenario.RequestedSopClass,
        scenario.RequestedSopInstance,
        scenario.ActionTypeId)
    {
        PresentationContext = pc,
        Dataset = Sp0AClientScenario.BuildDataset(scenario),
    };

    DicomNActionResponse? response = null;
    request.OnResponseReceived = (_, rsp) => response = rsp;
    await client.AddRequestAsync(request);

    string? sendError = null;
    try
    {
        await client.SendAsync();
    }
    catch (Exception ex)
    {
        sendError = $"{ex.GetType().Name}: {ex.Message}";
    }

    var actualStatus = response is null ? "none" : $"0x{response.Status.Code:X4}";
    var passed = expectedAssociationRejected
        ? associationRejected && response is null
        : !associationRejected && response is not null && response.Status.Code == scenario.ExpectedStatus;
    Console.WriteLine(
        $"CLIENT_CASE={testCase} expectation={(expectedAssociationRejected ? "association-rejected" : $"status=0x{scenario.ExpectedStatus:X4}")} " +
        $"associationRejected={associationRejected.ToString().ToLowerInvariant()} rejection=({rejectionDetail}) " +
        $"responseStatus={actualStatus} error={sendError ?? "none"} result={(passed ? "PASS" : "FAIL")}");
    return passed ? 0 : 1;
}

internal static class ScpLog
{
    private static readonly object Sync = new();

    public static void Write(string message)
    {
        lock (Sync)
        {
            Console.WriteLine($"[SCP] {message}");
            Console.Out.Flush();
        }
    }
}

internal sealed class Sp0AScp : DicomService, IDicomServiceProvider, IDicomNServiceProvider
{
    public const string ScpAeTitle = "CVNA_SC_SCP";

    private static readonly string[] ForbiddenTags =
    {
        "(0088,0130)",
        "(0088,0140)",
        "(0008,1111)",
    };

    public Sp0AScp(INetworkStream stream, Encoding fallbackEncoding, ILogger log, DicomServiceDependencies dependencies)
        : base(stream, fallbackEncoding, log, dependencies)
    {
    }

    public async Task OnReceiveAssociationRequestAsync(DicomAssociation association)
    {
        ScpLog.Write(
            $"ASSOC_RQ callingAE={association.CallingAE} calledAE={association.CalledAE} " +
            $"remote={association.RemoteHost}:{association.RemotePort} pcs={association.PresentationContexts.Count} " +
            $"extendedNegotiations={association.ExtendedNegotiations.Count}");

        foreach (var pc in association.PresentationContexts)
        {
            ScpLog.Write(
                $"RQ_PC id={pc.ID} abstract={pc.AbstractSyntax.UID} " +
                $"transferSyntaxes=[{string.Join(",", pc.GetTransferSyntaxes().Select(ts => ts.UID))}] " +
                $"userRole={FormatRole(pc.UserRole)} providerRole={FormatRole(pc.ProviderRole)}");
        }

        foreach (var negotiation in association.ExtendedNegotiations)
        {
            ScpLog.Write(
                $"RQ_EXTENDED_NEGOTIATION serviceClass={negotiation.ServiceClassUid?.UID ?? "none"} " +
                $"sopClass={negotiation.SopClassUid?.UID ?? "none"} " +
                $"requestedAppInfo={ToHex(negotiation.RequestedApplicationInfo?.GetValues())} action=ignored-not-accepted");
        }

        var scContext = association.PresentationContexts.FirstOrDefault(
            pc => pc.AbstractSyntax == DicomUID.StorageCommitmentPushModel);
        if (scContext is null)
        {
            ScpLog.Write("ASSOC_DECISION=reject reason=no-storage-commitment-presentation-context");
            await SendAssociationRejectAsync(
                DicomRejectResult.Permanent,
                DicomRejectSource.ServiceProviderPresentation,
                DicomRejectReason.NoReasonGiven);
            return;
        }

        var roleSelectionAccepted = scContext.UserRole == true && scContext.ProviderRole == false;
        ScpLog.Write(
            $"ROLE_SELECTION_CHECK abstract={scContext.AbstractSyntax.UID} " +
            $"rqScuRole={FormatRole(scContext.UserRole)} rqScpRole={FormatRole(scContext.ProviderRole)} " +
            $"expected=(1,0) result={(roleSelectionAccepted ? "PASS" : "FAIL")}");
        if (!roleSelectionAccepted)
        {
            ScpLog.Write("ASSOC_DECISION=reject reason=role-selection-not-(1,0)");
            await SendAssociationRejectAsync(
                DicomRejectResult.Permanent,
                DicomRejectSource.ServiceProviderACSE,
                DicomRejectReason.NoReasonGiven);
            return;
        }

        foreach (var pc in association.PresentationContexts)
        {
            if (ReferenceEquals(pc, scContext))
            {
                pc.AcceptTransferSyntaxes(
                    DicomTransferSyntax.ExplicitVRLittleEndian,
                    DicomTransferSyntax.ImplicitVRLittleEndian);
                ScpLog.Write(
                    $"PC_DECISION id={pc.ID} result={pc.Result} " +
                    $"acceptedTransferSyntax={pc.AcceptedTransferSyntax?.UID.UID ?? "none"} " +
                    $"acRole=({FormatRole(pc.UserRole)},{FormatRole(pc.ProviderRole)})");
            }
            else
            {
                pc.SetResult(DicomPresentationContextResult.RejectAbstractSyntaxNotSupported);
                ScpLog.Write($"PC_DECISION id={pc.ID} result={pc.Result}");
            }
        }

        // Extended Negotiation is prohibited for Storage Commitment Push Model (PS3.4 J.2.1):
        // received items are recorded and ignored, never accepted (AcceptedApplicationInfo stays null).
        ScpLog.Write($"EXTENDED_NEGOTIATION_DECISION received={association.ExtendedNegotiations.Count} accepted=0");
        await SendAssociationAcceptAsync(association);
        ScpLog.Write("ASSOC_DECISION=accept");
    }

    public async Task<DicomNActionResponse> OnNActionRequestAsync(DicomNActionRequest request)
    {
        var command = request.Command;
        ScpLog.Write(
            $"NACTION_RQ messageId={request.MessageID} requestedSopClass={request.SOPClassUID.UID} " +
            $"requestedSopInstance={request.SOPInstanceUID.UID} actionTypeId={request.ActionTypeID} " +
            $"commandField=0x{ReadUshort(command, DicomTag.CommandField):X4} " +
            $"commandDataSetType=0x{ReadUshort(command, DicomTag.CommandDataSetType):X4} " +
            $"hasDataset={request.Dataset is not null}");

        var status = Validate(request, out var detail);
        ScpLog.Write($"NACTION_VALIDATION status=0x{status.Code:X4} detail={detail}");
        var response = new DicomNActionResponse(request, status);
        var actionTypeIdEmittedByLibrary = response.Command.Contains(DicomTag.ActionTypeID);
        if (actionTypeIdEmittedByLibrary)
        {
            // SP0-A 发现：fo-dicom 默认在 N-ACTION-RSP 中回显 Action Type ID (0000,1008)；
            // 本项目 SC 设计与 TC-SC-014 要求 RSP 不含 1008，因此在发送前显式移除。
            response.Command.Remove(DicomTag.ActionTypeID);
        }

        ScpLog.Write(
            $"NACTION_RSP_CONSTRUCTED libraryEmittedActionTypeId={actionTypeIdEmittedByLibrary} " +
            $"afterRemovalContainsActionTypeId={response.Command.Contains(DicomTag.ActionTypeID)} " +
            $"commandField=0x{ReadUshort(response.Command, DicomTag.CommandField):X4} " +
            $"messageIdRespondedTo={ReadUshort(response.Command, DicomTag.MessageIDBeingRespondedTo)} " +
            $"status=0x{ReadUshort(response.Command, DicomTag.Status):X4} " +
            $"commandDataSetType=0x{ReadUshort(response.Command, DicomTag.CommandDataSetType):X4} " +
            $"hasDataset={response.Dataset is not null}");
        await Task.CompletedTask;
        return response;
    }

    public Task OnReceiveAssociationReleaseRequestAsync() => SendAssociationReleaseResponseAsync();

    public void OnReceiveAbort(DicomAbortSource source, DicomAbortReason reason)
    {
        ScpLog.Write($"ABORT source={source} reason={reason}");
    }

    public void OnConnectionClosed(Exception exception)
    {
        ScpLog.Write($"CONNECTION_CLOSED error={exception?.GetType().Name ?? "none"}");
    }

    public Task<DicomNCreateResponse> OnNCreateRequestAsync(DicomNCreateRequest request) => throw new NotSupportedException();
    public Task<DicomNDeleteResponse> OnNDeleteRequestAsync(DicomNDeleteRequest request) => throw new NotSupportedException();
    public Task<DicomNEventReportResponse> OnNEventReportRequestAsync(DicomNEventReportRequest request) => throw new NotSupportedException();
    public Task<DicomNGetResponse> OnNGetRequestAsync(DicomNGetRequest request) => throw new NotSupportedException();
    public Task<DicomNSetResponse> OnNSetRequestAsync(DicomNSetRequest request) => throw new NotSupportedException();

    private static DicomStatus Validate(DicomNActionRequest request, out string detail)
    {
        if (request.SOPClassUID != DicomUID.StorageCommitmentPushModel)
        {
            detail = "requested-sop-class-not-supported";
            return DicomStatus.NoSuchSOPClass;
        }

        if (request.SOPInstanceUID != DicomUID.StorageCommitmentPushModelInstance)
        {
            detail = "requested-sop-instance-not-well-known";
            return DicomStatus.ClassInstanceConflict;
        }

        if (request.ActionTypeID != 1)
        {
            detail = "action-type-id-not-1";
            return DicomStatus.NoSuchActionType;
        }

        if (request.Dataset is null)
        {
            detail = "missing-action-information-dataset";
            return DicomStatus.InvalidArgumentValue;
        }

        var dataset = request.Dataset;
        foreach (var forbidden in ForbiddenTags)
        {
            if (ContainsTagText(dataset, forbidden))
            {
                detail = $"forbidden-tag:{forbidden}";
                return DicomStatus.NoSuchArgument;
            }
        }

        if (!dataset.TryGetSingleValue(DicomTag.TransactionUID, out string transactionUid) || string.IsNullOrWhiteSpace(transactionUid))
        {
            detail = "missing-transaction-uid";
            return DicomStatus.InvalidArgumentValue;
        }

        if (!dataset.TryGetSequence(DicomTag.ReferencedSOPSequence, out var sequence) || sequence.Items.Count == 0)
        {
            detail = "missing-or-empty-referenced-sop-sequence";
            return DicomStatus.InvalidArgumentValue;
        }

        var seenInstances = new HashSet<string>(StringComparer.Ordinal);
        var items = new List<string>();
        foreach (var item in sequence.Items)
        {
            if (!item.TryGetSingleValue(DicomTag.ReferencedSOPClassUID, out string referencedClass) ||
                string.IsNullOrWhiteSpace(referencedClass) ||
                !item.TryGetSingleValue(DicomTag.ReferencedSOPInstanceUID, out string referencedInstance) ||
                string.IsNullOrWhiteSpace(referencedInstance))
            {
                detail = "sequence-item-missing-class-or-instance-uid";
                return DicomStatus.InvalidArgumentValue;
            }

            if (!seenInstances.Add(referencedInstance))
            {
                detail = $"duplicate-referenced-sop-instance:{referencedInstance}";
                return DicomStatus.InvalidArgumentValue;
            }

            items.Add($"{referencedClass}|{referencedInstance}");
        }

        detail = $"transactionUid={transactionUid} sopCount={items.Count} items=[{string.Join(",", items)}]";
        return DicomStatus.Success;
    }

    private static bool ContainsTagText(DicomDataset dataset, string tagText)
    {
        foreach (var item in dataset)
        {
            var tag = item.Tag;
            if ($"({tag.Group:X4},{tag.Element:X4})" == tagText)
            {
                return true;
            }

            if (tag.DictionaryEntry.ValueRepresentations.Contains(DicomVR.SQ) && dataset.TryGetSequence(tag, out var sequence))
            {
                foreach (var seqItem in sequence.Items)
                {
                    if (ContainsTagText(seqItem, tagText))
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private static ushort ReadUshort(DicomDataset command, DicomTag tag) =>
        command.TryGetSingleValue(tag, out ushort value) ? value : (ushort)0;

    private static string FormatRole(bool? value) => value switch
    {
        true => "1",
        false => "0",
        null => "absent",
    };

    private static string ToHex(byte[]? bytes) =>
        bytes is null || bytes.Length == 0 ? "none" : Convert.ToHexString(bytes);
}

internal sealed record Sp0AClientScenario(
    string Name,
    bool? UserRole,
    bool? ProviderRole,
    DicomTransferSyntax[] TransferSyntaxes,
    bool IncludeExtendedNegotiation,
    DicomUID RequestedSopClass,
    DicomUID RequestedSopInstance,
    ushort ActionTypeId,
    string TransactionUid,
    int ItemCount,
    bool DuplicateFirstItem,
    bool IncludeForbiddenTag,
    bool ExpectedAssociationRejected,
    ushort ExpectedStatus)
{
    public const string CallingAe = "SP0A_SCU";

    public static Sp0AClientScenario ByName(string name) => name switch
    {
        "positive" => Create("positive", true, false, true, false),
        "implicit-ts" => Create("implicit-ts", true, false, false, false) with
        {
            TransferSyntaxes = new[] { DicomTransferSyntax.ImplicitVRLittleEndian },
        },
        "no-role" => Create("no-role", null, null, true, false) with { ExpectedAssociationRejected = true },
        "wrong-role" => Create("wrong-role", false, true, true, false) with { ExpectedAssociationRejected = true },
        "extended-negotiation" => Create("extended-negotiation", true, false, true, true),
        "bad-action-type" => Create("bad-action-type", true, false, true, false) with
        {
            ActionTypeId = 2,
            ExpectedStatus = 0x0123,
        },
        "forbidden-tag" => Create("forbidden-tag", true, false, true, false) with
        {
            IncludeForbiddenTag = true,
            ExpectedStatus = 0x0114,
        },
        "duplicate-sop" => Create("duplicate-sop", true, false, true, false) with
        {
            DuplicateFirstItem = true,
            ExpectedStatus = 0x0115,
        },
        _ => throw new ArgumentException($"unknown case: {name}"),
    };

    public static DicomDataset BuildDataset(Sp0AClientScenario scenario)
    {
        var items = new List<DicomDataset>();
        for (var i = 0; i < scenario.ItemCount; i++)
        {
            items.Add(new DicomDataset
            {
                { DicomTag.ReferencedSOPClassUID, "1.2.840.10008.5.1.4.1.1.2" },
                { DicomTag.ReferencedSOPInstanceUID, $"1.2.826.0.1.3680043.10.9999.2.{i + 1}" },
            });
        }

        if (scenario.DuplicateFirstItem)
        {
            items.Add(new DicomDataset
            {
                { DicomTag.ReferencedSOPClassUID, "1.2.840.10008.5.1.4.1.1.2" },
                { DicomTag.ReferencedSOPInstanceUID, "1.2.826.0.1.3680043.10.9999.2.1" },
            });
        }

        var dataset = new DicomDataset
        {
            { DicomTag.TransactionUID, scenario.TransactionUid },
            new DicomSequence(DicomTag.ReferencedSOPSequence, items.ToArray()),
        };

        if (scenario.IncludeForbiddenTag)
        {
            dataset.Add(DicomTag.StorageMediaFileSetID, "FORBIDDEN");
        }

        return dataset;
    }

    private static Sp0AClientScenario Create(
        string name,
        bool? userRole,
        bool? providerRole,
        bool explicitVrFirst,
        bool includeExtendedNegotiation)
    {
        var transferSyntaxes = explicitVrFirst
            ? new[] { DicomTransferSyntax.ExplicitVRLittleEndian, DicomTransferSyntax.ImplicitVRLittleEndian }
            : new[] { DicomTransferSyntax.ImplicitVRLittleEndian };
        return new Sp0AClientScenario(
            name,
            userRole,
            providerRole,
            transferSyntaxes,
            includeExtendedNegotiation,
            DicomUID.StorageCommitmentPushModel,
            DicomUID.StorageCommitmentPushModelInstance,
            1,
            "1.2.826.0.1.3680043.10.9999.1.1",
            2,
            false,
            false,
            false,
            0x0000);
    }
}

using Kora.Core.Diagnostics;
using Kora.Core.Mcp;
using Kora.Core.Tools;
using Kora.Application.Configuration;
using Kora.Tools.Application;
using Kora.Tools.Capabilities;
using Kora.Tools.Readiness;
using Kora.Tools.Runtime;

using Microsoft.Extensions.Logging;

namespace Kora.Application.Tools;

public sealed class ReadOnlyCapabilityRegistry(
    ICapabilityHostAccess host,
    CapabilitiesList listCapabilities,
    CapabilitiesGet getCapability,
    ApplicationGetVersion getVersion,
    ReadinessGet getReadiness,
    RuntimeList listRuntimes,
    RuntimeGetStatus getRuntimeStatus,
    ILogger<ReadOnlyCapabilityRegistry> logger,
    McpCapabilityPreferences? capabilities = null)
{
    private readonly Guid registryId = Guid.NewGuid();

    internal bool IsCurrentCaller(CapabilityCaller caller) =>
        IsAdmitted(caller) && ReferenceEquals(HostActivity.Current, caller.Activity);

    internal bool IsLiveCaller(CapabilityCaller caller) => caller.RegistryId == registryId
        && Enum.IsDefined(caller.Lane) && host.IsCurrentHost
        && caller.Activity.Outcome == HostOperationOutcome.Unknown && caller.Activity.Activity?.IsStopped == false;

    public CapabilityCaller Admit(CapabilityLane lane)
    {
        if (!Enum.IsDefined(lane) || !host.IsCurrentHost)
        {
            throw new InvalidOperationException("The caller lane or current host is not admitted.");
        }
        return new CapabilityCaller(registryId, HostActivity.RequireCurrent(), lane);
    }

    public CapabilityReply Invoke(
        CapabilityCaller caller, string id, string input, CancellationToken cancellationToken) =>
        InvokeCore(caller, id, input, cancellationToken, null);

    internal CapabilityReply InvokeScheduled(Hosting.ScheduledConversation scheduled, string id, string input,
        CancellationToken token) =>
        InvokeCore(new(registryId, HostActivity.RequireCurrent(), CapabilityLane.Execution), id, input, token, scheduled);

    private CapabilityReply InvokeCore(CapabilityCaller caller, string id, string input,
        CancellationToken cancellationToken, Hosting.ScheduledConversation? scheduled)
    {
        ArgumentNullException.ThrowIfNull(caller);
        ArgumentNullException.ThrowIfNull(input);
        cancellationToken.ThrowIfCancellationRequested();
        var descriptor = ReadOnlyCapabilityCatalog.FindExact(id);
        if (!IsAdmitted(caller, scheduled) || !ReferenceEquals(HostActivity.Current, caller.Activity))
        {
            return Finish("unadmitted", new(CapabilityOutcome.Denied, "current-host-context-required"));
        }
        using var activity = HostActivity.BeginChild(HostActivityLayer.Application, HostOperation.Tool);
        try
        {
            var useRevision = capabilities?.Revision;
            var reply = descriptor is null
                ? new CapabilityReply(CapabilityOutcome.Denied, "unknown-capability")
                : capabilities?.IsToolEnabled(KoraMcpCatalog.ServerId, id) == false
                ? new CapabilityReply(CapabilityOutcome.Denied, "mcp-capability-disabled")
                : Dispatch(descriptor, input);
            cancellationToken.ThrowIfCancellationRequested();
            if (!IsAdmitted(caller, scheduled) || !ReferenceEquals(HostActivity.Current, activity)
                || !string.Equals(capabilities?.Revision, useRevision, StringComparison.Ordinal))
            {
                reply = new(CapabilityOutcome.Denied, "host-admission-changed");
            }
            reply = BoundReply(reply);
            activity.Complete(reply.Outcome == CapabilityOutcome.Succeeded
                ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
            return Finish(descriptor?.Id ?? "unknown", reply);
        }
        catch (OperationCanceledException)
        {
            activity.Complete(HostOperationOutcome.Cancelled);
            throw;
        }
        catch
        {
            activity.Complete(HostOperationOutcome.Failed);
            throw;
        }
    }

    public static byte[] Serialize(CapabilityReply reply) =>
        CapabilityReplyWire.Serialize(BoundReply(reply));

    internal static CapabilityReply BoundReply(CapabilityReply reply)
    {
        if (!CapabilityReplyWire.IsWithinLimit(reply))
        {
            return new(CapabilityOutcome.Failed, "output-limit-exceeded");
        }
        if (reply.Outcome == CapabilityOutcome.Succeeded
            && (reply.Descriptor is { } descriptor
                && (ReadOnlyCapabilityCatalog.FindExact(descriptor.Id) is not { } expected
                    || !CapabilityReplyWire.IsSingleDescriptor(reply, expected))
                || reply.Runtime is not null && !CapabilityReplyWire.IsSingleRecordedRuntime(reply)))
        {
            return new(CapabilityOutcome.Failed, "invalid-recorded-result");
        }
        return reply;
    }

    private bool IsAdmitted(CapabilityCaller caller, Hosting.ScheduledConversation? scheduled = null) =>
        caller.RegistryId == registryId && Enum.IsDefined(caller.Lane)
        && (scheduled is null ? host.IsCurrentHost
            : scheduled.ModelCurrent() && ReferenceEquals(scheduled.Request, caller.Activity.Request))
        && HostActivity.Current is { } current
        && ReferenceEquals(current.Request, caller.Activity.Request)
        && caller.Activity.Outcome == HostOperationOutcome.Unknown;

    private CapabilityReply Dispatch(CapabilityDescriptor descriptor, string input)
    {
        var parsed = CapabilityInputPolicy.Read(descriptor, input);
        if (parsed.DenialReason is { } denial)
        {
            return new(CapabilityOutcome.Denied, denial);
        }
        if (descriptor.Input == CapabilityInputShape.None)
        {
            if (string.Equals(descriptor.Id, SessionMetricsTool.Id, StringComparison.Ordinal))
            { return new(CapabilityOutcome.Denied, "exact-model-session-context-required"); }
            return getVersion.Execute();
        }
        if (descriptor.Input == CapabilityInputShape.Id)
        {
            return string.Equals(descriptor.Id, ReadOnlyCapabilityCatalog.Get, StringComparison.Ordinal)
                ? getCapability.Execute(parsed.Id!) : getRuntimeStatus.Execute(parsed.Id!);
        }
        return descriptor.Id switch
        {
            ReadOnlyCapabilityCatalog.List => listCapabilities.Execute(parsed.Page!),
            ReadOnlyCapabilityCatalog.Readiness => getReadiness.Execute(parsed.Page!),
            _ => listRuntimes.Execute(parsed.Page!),
        };
    }

    private CapabilityReply Finish(string id, CapabilityReply reply)
    {
        CapabilityLog.Result(logger, id, reply.Outcome, reply.Reason);
        return reply;
    }
}
using Kora.Core.Tools;

namespace Kora.Core.Dependencies;

public static partial class ModelToolProtocol
{
    private static void ValidateResult(ModelToolCall call, CapabilityReply reply, bool historical = false, ModelToolContext? context = null)
    {
        ValidateText(reply.Reason);
        if (ScreenTools.FindExact(call.CapabilityId) is { } screen)
        {
            var screenInput = CapabilityInputPolicy.Read(screen, call.InputJson);
            if (screenInput.DenialReason is not null || !ScreenTools.Matches(reply, call.CapabilityId, screenInput))
            { throw new InvalidDataException("Screen and inventory results require their exact requested shape and images."); }
            ValidateScreen(reply.Screen!);
            return;
        }
        if (reply.Screen is not null || !reply.Images.IsDefaultOrEmpty)
        { throw new InvalidDataException("Screen content and images cannot be returned by another tool."); }
        if (string.Equals(call.CapabilityId, Scripts.ConversationScriptTool.Id, StringComparison.Ordinal))
        {
            var budget = TurnOutputUtf8Bytes(context?.Constraints);
            if (CapabilityInputPolicy.Read(Scripts.ConversationScriptTool.DescriptorFor(budget), call.InputJson).Script is null
                || context?.Constraints?.Version != 3 || reply.ResourceUse is null)
            { throw new InvalidDataException("Script results require their exact script request and fresh-result scope."); }
            Scripts.ConversationScriptTool.RequireMatch(reply, budget);
            ValidateText(reply.Script!.Output);
            reply.ResourceUse.Validate(context, call.CapabilityId, CapabilityReplyWire.Serialize(reply));
            return;
        }
        if (reply.Script is not null)
        { throw new InvalidDataException("Script output cannot be returned by another tool."); }
        if (string.Equals(call.CapabilityId, NotifyUserTool.Id, StringComparison.Ordinal))
        {
            if (CapabilityInputPolicy.Read(NotifyUserTool.Descriptor, call.InputJson).Notification is null
                || !string.Equals(reply.Reason, NotifyUserTool.Recorded, StringComparison.Ordinal)
                || !CapabilityReplyWire.IsSingleDescriptor(reply, NotifyUserTool.Descriptor))
            { throw new InvalidDataException("A notification requires the exact recording receipt."); }
            return;
        }
        if (string.Equals(call.CapabilityId, SurfaceVisibilityTool.Id, StringComparison.Ordinal))
        {
            if (CapabilityInputPolicy.Read(SurfaceVisibilityTool.Descriptor, call.InputJson).Visibility is not { } action
                || !string.Equals(reply.Reason, SurfaceVisibilityTool.Name(action), StringComparison.Ordinal)
                || !CapabilityReplyWire.IsSingleDescriptor(reply, SurfaceVisibilityTool.Descriptor))
            { throw new InvalidDataException("Visibility requires the requested action's native presentation receipt."); }
            return;
        }
        if (string.Equals(call.CapabilityId, SettingsNavigationTool.Id, StringComparison.Ordinal))
        {
            if (CapabilityInputPolicy.Read(SettingsNavigationTool.Descriptor, call.InputJson).DenialReason is not null
                || !SettingsNavigationTool.Matches(reply))
            { throw new InvalidDataException("Settings navigation requires its exact native presentation receipt."); }
            return;
        }
        if (string.Equals(call.CapabilityId, SessionMetadataTool.Id, StringComparison.Ordinal))
        {
            if (context?.Constraints?.Version == 3)
            {
                var subject = CapabilityInputPolicy.Read(SessionMetadataTool.ConversationDescriptor, call.InputJson).SessionSubject;
                if (subject is null || reply.SessionMetadata is not { } metadata || reply.ResourceUse is null
                    || subject.IsCurrent && !string.Equals(metadata.SessionId, context.Provenance.Request.SessionId.Value.ToString("D"), StringComparison.Ordinal)
                    || subject.Id is { } exact && !string.Equals(metadata.SessionId, exact.Value.ToString("D"), StringComparison.Ordinal)
                    || subject.Name is { } name && !string.Equals(metadata.Name, name.Value, StringComparison.Ordinal))
                { throw new InvalidDataException("Conversation metadata requires its exact resolved subject and fresh-result scope."); }
                SessionMetadataTool.RequireMatch(reply, metadata.SessionId);
                reply.ResourceUse.Validate(context, call.CapabilityId, CapabilityReplyWire.Serialize(reply));
                return;
            }
            var parsed = CapabilityInputPolicy.Read(SessionMetadataTool.Descriptor, call.InputJson);
            if (parsed.Id is null)
            { throw new InvalidDataException("Metadata must match the one reviewed exact subject and closed output shape."); }
            SessionMetadataTool.RequireMatch(reply, parsed.Id.Id);
            return;
        }
        if (reply.SessionMetadata is not null)
        { throw new InvalidDataException("Content-free session metadata cannot be returned by an old tool."); }
        if (string.Equals(call.CapabilityId, Mcp.ConversationMcpTool.Id, StringComparison.Ordinal))
        {
            var operation = CapabilityInputPolicy.Read(Mcp.ConversationMcpTool.Descriptor, call.InputJson).McpOperation;
            if (operation is null || context?.Constraints?.Version != 3 || reply.ResourceUse is null
                || reply.ResourceUse.McpOperation != operation)
            { throw new InvalidDataException("MCP conversation results require their exact fresh operation and execution."); }
            Mcp.ConversationMcpTool.RequireMatch(reply, operation);
            ValidateText(reply.Mcp!.Text);
            reply.ResourceUse.Validate(context, call.CapabilityId, CapabilityReplyWire.Serialize(reply));
            return;
        }
        if (reply.Mcp is not null)
        { throw new InvalidDataException("External content cannot be returned without an exact external tool."); }
        if (MaintenanceTools.FindExact(call.CapabilityId) is { } maintenance)
        {
            var maintenanceInput = CapabilityInputPolicy.Read(maintenance, call.InputJson);
            if (maintenanceInput.DenialReason is not null
                || !MaintenanceTools.Matches(reply, call.CapabilityId, maintenanceInput.ReleaseVersion))
            { throw new InvalidDataException("Maintenance results require the exact canonical release or installer-start shape."); }
            return;
        }
        if (reply.Maintenance is not null)
        { throw new InvalidDataException("Maintenance cannot be returned by another tool."); }
        if (ProviderSettingsTools.FindExact(call.CapabilityId) is { } provider)
        {
            var parsed = CapabilityInputPolicy.Read(provider, call.InputJson);
            if (parsed.DenialReason is not null
                || !ProviderSettingsTools.Matches(reply, call.CapabilityId, parsed.ProviderSettings, parsed.SessionModel))
            { throw new InvalidDataException("Provider settings must match their exact observation or inert proposal shape."); }
            return;
        }
        if (reply.ProviderSettings is not null)
        { throw new InvalidDataException("Provider settings cannot be returned by another tool."); }
        if (string.Equals(call.CapabilityId, SessionMetricsTool.Id, StringComparison.Ordinal))
        {
            if (CapabilityInputPolicy.Read(ReadOnlyCapabilityCatalog.FindExact(SessionMetricsTool.Id)!, call.InputJson).DenialReason is not null
                || !SessionMetricsTool.Matches(reply))
            { throw new InvalidDataException("Metrics must be an exact bounded host session observation."); }
            return;
        }
        if (reply.SessionMetrics is not null)
        { throw new InvalidDataException("Session metrics cannot be returned by another tool."); }
        if (CustomizationDiscoveryTools.FindExact(call.CapabilityId) is { } customization)
        {
            var customizationInput = CapabilityInputPolicy.Read(customization, call.InputJson);
            if (customizationInput.DenialReason is not null || !CustomizationDiscoveryTools.Matches(reply, call.CapabilityId, customizationInput))
            { throw new InvalidDataException("Customization metadata must match the exact reviewed result shape."); }
            return;
        }
        if (reply.Customizations is not null)
        { throw new InvalidDataException("Customization metadata cannot be returned by another tool."); }
        if (string.Equals(call.CapabilityId, SessionDiscoveryTool.Id, StringComparison.Ordinal))
        {
            var sessionInput = CapabilityInputPolicy.Read(SessionDiscoveryTool.Descriptor, call.InputJson);
            if (sessionInput.Page is null || !SessionDiscoveryTool.Matches(reply, sessionInput.Page))
            { throw new InvalidDataException("Session metadata must match the exact reviewed page shape."); }
            return;
        }
        if (reply.Sessions is not null)
        { throw new InvalidDataException("Session metadata cannot be returned by another tool."); }
        if (Network.LocalWebPageTool.FindExact(call.CapabilityId) is { } web)
        {
            var address = CapabilityInputPolicy.Read(web, call.InputJson).WebPageAddress;
            if (context?.Constraints?.Version == 3)
            {
                if (address is null || !Network.LocalWebPageTool.MatchesFresh(reply, address)
                    || reply.WebPage!.Request != context.Provenance.Request || reply.ResourceUse is null)
                { throw new InvalidDataException("Conversation pages require their exact destination and fresh-result scope."); }
                reply.ResourceUse.Validate(context, call.CapabilityId, CapabilityReplyWire.Serialize(reply));
            }
            else if (address is null || !Network.LocalWebPageTool.Matches(reply, address))
            { throw new InvalidDataException("The local page result does not match the exact approved destination."); }
            ValidateText(reply.WebPage!.Text);
            return;
        }
        if (reply.WebPage is not null)
        { throw new InvalidDataException("Page content cannot be returned by a discovery tool."); }
        var shapeCount = (reply.Capabilities is null ? 0 : 1) + (reply.Descriptor is null ? 0 : 1)
            + (reply.Version is null ? 0 : 1) + (reply.Readiness is null ? 0 : 1)
            + (reply.Runtimes is null ? 0 : 1) + (reply.Runtime is null ? 0 : 1);
        var descriptor = ReadOnlyCapabilityCatalog.FindExact(call.CapabilityId)!;
        var input = CapabilityInputPolicy.Read(descriptor, call.InputJson);
        var valid = shapeCount == 1 && (descriptor.Output switch
        {
            CapabilityOutputShape.Descriptors => reply.Capabilities is { Records: not null } capabilities
                && ValidPage(capabilities.Records, capabilities.TotalRecords, capabilities.NextOffset, input.Page!,
                    ReadOnlyCapabilityCatalog.Descriptors.Count)
                && (historical ? capabilities.Records.All(ValidHistoricalDescriptor)
                    : capabilities.TotalRecords == ReadOnlyCapabilityCatalog.Descriptors.Count
                        && capabilities.Records.Select((item, index) => item is not null && CapabilityReplyWire.IsExactDescriptor(
                            item, ReadOnlyCapabilityCatalog.Descriptors[input.Page!.Offset + index])).All(match => match)),
            CapabilityOutputShape.Descriptor => reply.Descriptor is not null
                && (historical ? ValidHistoricalDescriptor(reply.Descriptor)
                        && string.Equals(reply.Descriptor.Id, input.Id!.Id, StringComparison.Ordinal)
                    : CapabilityReplyWire.IsSingleDescriptor(reply, ReadOnlyCapabilityCatalog.FindExact(input.Id!.Id)!)),
            CapabilityOutputShape.Version => reply.Version is { } version && ValidVersion(version),
            CapabilityOutputShape.Readiness => reply.Readiness is { Records: not null } readiness
                && ValidPage(readiness.Records, readiness.TotalRecords, readiness.NextOffset, input.Page!)
                && readiness.Records.All(ValidReadiness),
            CapabilityOutputShape.Runtimes => reply.Runtimes is { Records: not null } runtimes
                && ValidPage(runtimes.Records, runtimes.TotalRecords, runtimes.NextOffset, input.Page!)
                && runtimes.TotalRecords == 1 && runtimes.Records.All(ValidRuntime),
            _ => reply.Runtime is { } runtime && ValidRuntime(runtime),
        });
        if (!valid) { throw new InvalidDataException("The host tool result does not match its exact requested output shape."); }
    }

    private static void ValidateScreen(ScreenToolResult screen)
    {
        // Window titles, process names and labels are untrusted local text; reject malformed Unicode/control characters.
        if (screen.Capture is { } capture)
        {
            ValidateText(capture.Target);
            foreach (var item in capture.Images) { ValidateText(item.Label); }
        }
        foreach (var monitor in screen.Monitors ?? []) { ValidateText(monitor.Label); }
        foreach (var application in screen.Applications?.Records ?? [])
        {
            ValidateText(application.ApplicationName);
            ValidateText(application.ProcessName);
            ValidateText(application.Title);
        }
        foreach (var process in screen.Processes?.Records ?? [])
        {
            ValidateText(process.Name);
            if (process.Description is { } description) { ValidateText(description); }
            if (process.WindowTitle is { } title) { ValidateText(title); }
        }
        foreach (var service in screen.Services?.Records ?? [])
        {
            ValidateText(service.Name);
            ValidateText(service.DisplayName);
            ValidateText(service.Status);
            ValidateText(service.StartType);
        }
    }

    private static bool ValidPage<T>(IReadOnlyList<T> records, int total, int? next, CapabilityPageInput input,
        int maximumTotal = ReadOnlyCapabilityCatalog.MaximumRecords)
    {
        return total >= 1 && total <= maximumTotal
            && CapabilityPagePolicy.Resolve(input, total) is { } page
            && records.Count == page.Count && next == page.NextOffset;
    }

    private static bool ValidVersion(ApplicationVersionObservation version)
    {
        if (string.IsNullOrWhiteSpace(version.Version) || string.IsNullOrWhiteSpace(version.DeploymentObservation))
        { return false; }
        ValidateText(version.Version);
        ValidateText(version.DeploymentObservation);
        return true;
    }

    private static bool ValidReadiness(ReadinessObservation observation)
    {
        if (observation is null || string.IsNullOrWhiteSpace(observation.Id) || string.IsNullOrWhiteSpace(observation.Reason)
            || !Enum.IsDefined(observation.Availability) || observation.Readiness is { } state && !Enum.IsDefined(state))
        { return false; }
        ValidateText(observation.Id);
        ValidateText(observation.Reason);
        return true;
    }

    private static bool ValidRuntime(RuntimeObservation runtime)
    {
        if (runtime is null || !CapabilityReplyWire.IsRecordedLocalRuntime(runtime)) { return false; }
        ValidateText(runtime.Reason);
        return true;
    }
}

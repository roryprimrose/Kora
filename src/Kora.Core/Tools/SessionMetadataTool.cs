namespace Kora.Core.Tools;

public static class SessionMetadataTool
{
    public const string Id = "sessions.get";
    public const string ResultReason = "reviewed-exact-content-free-session";
    public const string ConversationPolicy =
        "An advertised sessions.get may read content-free metadata only after the host admits that exact read and fresh result use "
        + "in this selected-provider turn. Use {} for this conversation. Another subject requires its complete name or identifier "
        + "in the original USER request; history and tool output cannot select it. No session is changed or resumed. "
        + "Metadata-derived answers are retained but are not automatically reused in later hosted history.";
    public static CapabilityDescriptor Descriptor { get; } = new(Id, 1, CapabilityInputShape.SessionId,
        CapabilityOutputShape.SessionMetadata, CapabilityEffect.ReadOnlyObservation, CapabilityAvailability.Available,
        Array.AsReadOnly<CapabilityLane>([CapabilityLane.Execution]), new(128, 1, 4096));
    public static CapabilityDescriptor ConversationDescriptor { get; } = new(Id, 2, CapabilityInputShape.SessionSubject,
        CapabilityOutputShape.SessionMetadata, CapabilityEffect.ReadOnlyObservation, CapabilityAvailability.Available,
        Array.AsReadOnly<CapabilityLane>([CapabilityLane.Execution]), new(SessionMetadataSubject.MaximumInputUtf8Bytes, 1, 4096));
    public static IReadOnlyList<CapabilityDescriptor> Descriptors { get; } =
        Array.AsReadOnly<CapabilityDescriptor>([Descriptor]);

    public static void RequireMatch(CapabilityReply reply, string id)
    {
        if (!Matches(reply, id))
        { throw new InvalidDataException("Metadata must match the one reviewed exact subject and closed output shape."); }
    }

    public static bool Matches(CapabilityReply reply, string id)
    {
        if (reply.Outcome != CapabilityOutcome.Succeeded || !string.Equals(reply.Reason, ResultReason, StringComparison.Ordinal)
            || reply.SessionMetadata is not { } metadata || !string.Equals(metadata.SessionId, id, StringComparison.Ordinal)
            || reply.Capabilities is not null || reply.Descriptor is not null || reply.Version is not null
            || reply.Readiness is not null || reply.Runtimes is not null || reply.Runtime is not null
            || reply.WebPage is not null || reply.Mcp is not null || reply.Sessions is not null
            || reply.Customizations is not null || reply.Settings is not null || reply.SessionMetrics is not null
            || reply.ProviderSettings is not null || reply.Maintenance is not null
            || reply.Screen is not null || !reply.Images.IsDefaultOrEmpty)
        { return false; }
        metadata.Validate();
        return CapabilityReplyWire.GetSerializedSize(reply) <= Descriptor.Limits.MaximumOutputUtf8Bytes;
    }
}

using System.Text.Json.Serialization;

using Kora.Core.Dependencies;
using Kora.Core.Hosting;

namespace Kora.Core.Conversation;

/// <summary>User body is immutable. The separate host status is not an assistant answer or execution receipt.</summary>
public sealed record ConversationMessage(HostRequest Request, HostRevision Generation, long Sequence,
    long Revision, DateTimeOffset SubmittedAt, string Body, ModelTurnOutcome? Outcome, ModelTurnReason? Reason)
{
    /// <summary>
    /// One stored message: everything the previous 32 KiB cell held, with the answer's share grown from the smallest
    /// reply size (4 KiB) to the largest (64 KiB), both measured with the store's escaping. The session store's
    /// conversation table enforces the same bound.
    /// </summary>
    public const int MaximumStorageUtf8Bytes = 32_768 + ModelReplySizes.MaximumOutputUtf8Bytes - 4_096;
    public int Version { get; init; } = 1;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool OrdinaryText { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public HostRequest? OriginalTextSource { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ModelTurnProvenance? Execution { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? ExecutionMetadataRevision { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ConversationResponse? AssistantResponse { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ConversationHandoffLineage? Handoff { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RetainedLocalObservations? Observations { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SubmittedAnswerContext? SubmittedContext { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ConversationResourceLineage? ResourceLineage { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ConversationRetryModel? RetryModel { get; init; }
    [JsonIgnore]
    public bool IsConfirmedFailure => Outcome is ModelTurnOutcome.Unavailable or ModelTurnOutcome.AuthenticationRequired
        or ModelTurnOutcome.QuotaExceeded or ModelTurnOutcome.DeniedEgress or ModelTurnOutcome.Denied;
    [JsonIgnore]
    public bool HasAssistantResponse => AssistantResponse is not null;
    /// <summary>Whether the retained answer came from the on-device model, which is labelled for the user to check.</summary>
    [JsonIgnore]
    public bool IsOnDeviceAnswer => AssistantResponse?.Provenance.Selection.Provider == ModelProviderIdentity.Ollama;
    [JsonIgnore]
    public HostTaskState ExpectedTaskState => Outcome switch
    {
        null => Execution is null ? HostTaskState.IntentRecorded : HostTaskState.DispatchRecorded,
        ModelTurnOutcome.Succeeded => HostTaskState.Succeeded,
        ModelTurnOutcome.Cancelled or ModelTurnOutcome.TimedOut when Execution is not null => HostTaskState.Unknown,
        ModelTurnOutcome.Unavailable => HostTaskState.Unavailable,
        ModelTurnOutcome.Cancelled => HostTaskState.Cancelled,
        ModelTurnOutcome.Unknown when Reason == ModelTurnReason.HostInterrupted => HostTaskState.Interrupted,
        ModelTurnOutcome.Unknown => HostTaskState.Unknown,
        _ => HostTaskState.Denied,
    };
    public void Validate()
    {
        if (Version is not (1 or 2) || Request is null || !ConversationMessageProvenance.IsValidGeneration(Generation.Value) || Sequence is <= 0 or > ConversationText.MaximumSessionMessages
            || !ConversationMessageProvenance.IsValidRevision(Revision) || SubmittedAt.Offset != TimeSpan.Zero
            || Request.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice or RequestOrigin.Scheduled) || Request.InvocationId is not null
            || Request.Origin == RequestOrigin.Scheduled && (Sequence != 1 || Generation.Value != 1
                || OrdinaryText || OriginalTextSource is not null || Handoff is not null || SubmittedContext is not null)
            || (Outcome is null) != (Reason is null)
            || Outcome is { } outcome && !Enum.IsDefined(outcome)
            || (Version == 1 && (Execution is not null || ExecutionMetadataRevision is not null || AssistantResponse is not null || Outcome == ModelTurnOutcome.Succeeded))
            || (Version == 2 && (Execution is null || Execution.Request != Request
                || Execution.Selection is null || !Execution.Selection.IsValid
                || !ConversationResponse.SupportsProvider(Execution.Selection.Provider) || ExecutionMetadataRevision is null or < 0))
            || (AssistantResponse is not null) != (Outcome == ModelTurnOutcome.Succeeded)
            || Reason is { } reason && !Enum.IsDefined(reason)
            || (Version == 1 ? (Revision == 1) != (Outcome is null) || Revision > 2
                : (Revision == 2) != (Outcome is null) || Revision < 2))
        { throw new InvalidDataException("The conversation source, revision or terminal host status is invalid."); }
        Request.RequestId.Validate();
        Request.SessionId.Validate();
        Request.TaskId.Validate();
        if (OriginalTextSource is { } original)
        {
            original.RequestId.Validate();
            original.TaskId.Validate();
            if (!OrdinaryText || original.SessionId != Request.SessionId
                || original.RequestId == Request.RequestId || original.TaskId == Request.TaskId
                || original.InvocationId is not null
                || original.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice))
            { throw new InvalidDataException("Historical text attribution must remain separate from this new ordinary request's authority."); }
        }
        Execution?.Turn.Validate();
        if (RetryModel is { } retry && (!IsConfirmedFailure || Execution is null || Request.Origin != RequestOrigin.LocalUi
            || retry.Model is null || retry.Reasoning is null || retry.Context is null || retry.Binding is null))
        { throw new InvalidDataException("A retry model requires an exact failed native attempt and complete model choice."); }
        Handoff?.Validate(Request);
        AssistantResponse?.Validate();
        if (ResourceLineage is not null)
        {
            if (Version != 2 || Outcome != ModelTurnOutcome.Succeeded || ResourceLineage.Provenance != Execution)
            { throw new InvalidDataException("Resource derivation belongs only to its successful original answer."); }
            ResourceLineage.Validate();
        }
        if (SubmittedContext is { } context)
        {
            context.Validate();
            if (Version != 2 || Outcome != ModelTurnOutcome.Succeeded || context.Provenance != Execution
                || context.Generation != Generation || context.SubmittedAt < SubmittedAt
                || context.Sources.Any(source => source.Sequence >= Sequence || source.Generation.Value > Generation.Value))
            { throw new InvalidDataException("Submitted context does not belong to this exact successful original answer."); }
        }
        if (Observations is not null)
        {
            if (Version != 2 || Outcome != ModelTurnOutcome.Succeeded
                || Execution!.Selection.Provider != ModelProviderIdentity.Ollama)
            { throw new InvalidDataException("Only a successful original local answer may retain host observations."); }
            Observations.Validate();
        }
        if (AssistantResponse is { } answer && answer.Provenance != Execution)
        { throw new InvalidDataException("Assistant response does not belong to the retained original execution."); }
        ConversationText.Validate(Body, submission: true);
        if (System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(this).Length > MaximumStorageUtf8Bytes)
        { throw new InvalidDataException("The complete conversation cell exceeds 94208 UTF-8 bytes; nothing was retained partially."); }
    }
}

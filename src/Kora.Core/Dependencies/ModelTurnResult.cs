namespace Kora.Core.Dependencies;

public sealed record ModelTurnResult(
    ModelTurnOutcome Outcome, ModelTurnReason Reason,
    ModelTurnProvenance? Provenance = null, LocalModelResponse? Response = null)
{
    public Hosting.SessionName? ProposedSessionTitle { get; init; }
    public Conversation.RetainedLocalObservations? Observations { get; init; }
    public Conversation.SubmittedAnswerContext? SubmittedContext { get; init; }
    public Conversation.ConversationResourceLineage? ResourceLineage { get; init; }
}

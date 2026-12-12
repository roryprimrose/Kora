using Kora.Core.Dependencies;

namespace Kora.Application.Dependencies;

internal sealed record ModelProviderReply(
    ModelTurnOutcome Outcome, ModelProviderSelection ReportedSelection, LocalModelResponse? Response = null,
    ModelTurnReason Reason = ModelTurnReason.ProviderOutcome)
{
    public ModelTokenUsage? TokenUsage { get; init; }
    public Kora.Core.Hosting.SessionName? ProposedSessionTitle { get; init; }
    public Kora.Core.Conversation.ConversationTitleProposal.Outcome TitleOutcome { get; init; }
}

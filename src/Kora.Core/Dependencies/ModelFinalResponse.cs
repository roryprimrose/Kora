namespace Kora.Core.Dependencies;

public sealed class ModelFinalResponse : ModelAssistantMessage
{
    internal ModelFinalResponse(string answer, string? wireAnswer = null, Hosting.SessionName? title = null,
        Conversation.ConversationTitleProposal.Outcome titleOutcome = Conversation.ConversationTitleProposal.Outcome.NotRequested)
    {
        Answer = answer;
        WireAnswer = wireAnswer ?? answer;
        ProposedSessionTitle = title;
        TitleOutcome = titleOutcome;
    }
    public string Answer { get; }
    internal string WireAnswer { get; }
    public Hosting.SessionName? ProposedSessionTitle { get; }
    public Conversation.ConversationTitleProposal.Outcome TitleOutcome { get; }
}

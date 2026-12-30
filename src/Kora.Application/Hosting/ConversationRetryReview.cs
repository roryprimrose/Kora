using System.Collections.Immutable;

using Kora.Application.Dependencies;
using Kora.Core.Conversation;
using Kora.Core.Storage;

namespace Kora.Application.Hosting;

public sealed class ConversationRetryReview
{
    private int consumed;
    private int retired;
    private readonly Func<bool> current;
    internal ConversationRetryReview(SessionConversationService owner, SessionWorkspaceEntry target, ConversationMessage source,
        ConversationPathSnapshot path, ModelTurnHost.RetryProviderReview provider,
        ImmutableArray<ConversationHistorySelection> history, int omitted, int ineligible, DateTimeOffset expires,
        Func<bool> current, ScopedInstructionUseBroker.InstructionContextReview? instruction, bool hostedTools, int laterCommandReplies,
        string? editedBody)
    {
        Owner = owner; Target = target; Source = source; Path = path; Provider = provider;
        History = history; Omitted = omitted; Ineligible = ineligible; ExpiresAt = expires;
        this.current = current; Instruction = instruction;
        HostedTools = hostedTools;
        LaterCommandReplies = laterCommandReplies;
        EditedBody = editedBody;
    }
    internal SessionConversationService Owner { get; }
    public SessionWorkspaceEntry Target { get; }
    public ConversationMessage Source { get; }
    internal string? EditedBody { get; }
    internal bool SameModel => EditedBody is null && Source.RetryModel is not null;
    public string Body => EditedBody ?? Source.Body;
    internal ConversationPathSnapshot Path { get; }
    internal ModelTurnHost.RetryProviderReview Provider { get; }
    internal ImmutableArray<ConversationHistorySelection> History { get; }
    internal ScopedInstructionUseBroker.InstructionContextReview? Instruction { get; }
    internal bool HostedTools { get; }
    public int Included => History.Length;
    public int Omitted { get; }
    public int Ineligible { get; }
    public int LaterMessages => Path.Active.Length - Path.Active.IndexOf(ConversationMessageReference.From(Source)) - 1;
    public int LaterCommandReplies { get; }
    public DateTimeOffset ExpiresAt { get; }
    public string Model => Provider.Profile is { } profile
        ? profile.Service + ": " + profile.Model.Value + ", thinking " + profile.Reasoning.Value + ", context " + profile.Context.Value
        : Provider.Selection.Provider + " (current model)";
    internal bool Accepted { get; set; }
    internal bool Current => Volatile.Read(ref retired) == 0 && current() && Provider.IsCurrent();
    internal void Retire()
    {
        Interlocked.Exchange(ref retired, 1);
        Instruction?.Retire();
    }
    internal void Consume(SessionConversationService owner, DateTimeOffset now)
    {
        if (!ReferenceEquals(Owner, owner) || !Current || now >= ExpiresAt || Interlocked.Exchange(ref consumed, 1) != 0)
        { throw new InvalidOperationException("This exact retry review changed, expired or was already consumed."); }
    }
}

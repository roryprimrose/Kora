using Kora.Core.Dependencies;
using Kora.Core.Hosting;

namespace Kora.Core.Conversation;

public sealed record ConversationAttemptSettlement(ModelTurnProvenance Execution, HostRevision Generation,
    HostRevision TerminalRevision, Guid Run, ConversationAttemptEffects Effects)
{
    public void Validate()
    {
        if (Execution is null || Execution.Request is null || Generation.Value <= 0 || TerminalRevision.Value != 3 || Run == Guid.Empty
            || !Enum.IsDefined(Effects))
        { throw new InvalidDataException("The historical attempt settlement is invalid."); }
        Execution.Turn.Validate();
        Execution.Request.RequestId.Validate();
        Execution.Request.TaskId.Validate();
    }
}

using Kora.Core.Dependencies;
using Kora.Core.Hosting;

namespace Kora.Core.Conversation;

/// <summary>Issued only after the owning host joins every resource; never serialized or restored.</summary>
public sealed class ConversationAttemptJoinProof
{
    private readonly Func<bool> valid;

    internal ConversationAttemptJoinProof(ModelTurnProvenance execution, HostRevision generation,
        HostRevision dispatchRevision, ConversationAttemptEffects effects, Func<bool> valid)
    {
        Execution = execution;
        Generation = generation;
        DispatchRevision = dispatchRevision;
        Effects = effects;
        this.valid = valid;
    }

    public ModelTurnProvenance Execution { get; }
    public HostRevision Generation { get; }
    public HostRevision DispatchRevision { get; }
    public ConversationAttemptEffects Effects { get; }
    public ConversationRetryModel? RetryModel { get; internal init; }
    public void Require(ModelTurnProvenance execution, HostRevision generation, HostRevision dispatchRevision)
    {
        if (Execution != execution || Generation != generation || DispatchRevision != dispatchRevision
            || dispatchRevision.Value != 2 || !Enum.IsDefined(Effects) || !valid())
        { throw new InvalidOperationException("The exact attempt has no complete host-owned resource join."); }
    }
}

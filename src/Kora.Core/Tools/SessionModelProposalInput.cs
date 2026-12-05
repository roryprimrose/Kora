using Kora.Core.Hosting;
using Kora.Core.Providers;

namespace Kora.Core.Tools;

/// <summary>
/// One exact proposal for the turn's own chat: a service (Model null), one advertised model bound to the current
/// account and catalogue, or a reset when Service is null. There is no session input.
/// </summary>
public sealed record SessionModelProposalInput(ProviderService? Service, ProviderChoiceId? Model = null,
    ProviderChoiceId? Reasoning = null, ProviderChoiceId? Context = null, ProviderAccountId? Account = null,
    HostRevision? Binding = null)
{
    public bool Reset => Service is null;
}

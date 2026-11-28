using Kora.Core.Authorization;
using Kora.Core.Hosting;
using Kora.Core.Interaction;

namespace Kora.Application.Screen;

public delegate Task<HostInteractionDecision> ScreenToolPermissionPresenter(
    HostOperationProposal proposal, HostRevision generation, Func<bool> current, CancellationToken token);

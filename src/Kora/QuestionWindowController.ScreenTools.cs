using Avalonia.Controls;
using Avalonia.Threading;

using Kora.Core.Authorization;
using Kora.Core.Hosting;
using Kora.Core.Interaction;

namespace Kora;

internal sealed partial class QuestionWindowController
{
    internal async Task<HostInteractionDecision> RequestScreenToolPermissionAsync(Window? owner,
        HostOperationProposal proposal, HostRevision generation, Func<bool> admitted, CancellationToken token)
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            return await Dispatcher.UIThread.InvokeAsync(() =>
                RequestScreenToolPermissionAsync(owner, proposal, generation, admitted, token));
        }
        token.ThrowIfCancellationRequested();
        if (owner is ResponseWindow || owner is null && sessionWorkbench is not null)
        {
            var primary = owner as ResponseWindow ?? sessionWorkbench!;
            return await PresentSessionQuestionAsync(primary, proposal.Request, (owned, present) =>
                owned.RequestScreenToolPermissionAsync(proposal, generation, admitted, present, token));
        }
        if (disposed || IsOwnerInUse || !main.CanRevealPrivatePresentation || !admitted() || owner is { IsVisible: false })
        { throw new InvalidOperationException("The original screen tool permission window is unavailable or occupied."); }
        main.RetireCurrentResponseSpeech();
        running = true;
        try
        {
            return await host.RequestScreenToolPermissionAsync(proposal, generation, admitted, model =>
            {
                if (!admitted() || disposed || owner is { IsVisible: false })
                { throw new OperationCanceledException("Original screen tool presentation changed.", token); }
                OpenExact(owner, model);
                if (window is null || !ReferenceEquals(state, model))
                { throw new InvalidOperationException("The screen tool permission window could not be opened."); }
                return Task.CompletedTask;
            }, token);
        }
        finally
        {
            window?.Close();
            state = null;
            running = false;
        }
    }
}

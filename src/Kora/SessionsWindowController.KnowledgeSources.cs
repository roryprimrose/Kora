using Avalonia.Threading;
using Kora.Application.Hosting;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora;

internal sealed partial class SessionsWindowController : ISessionKnowledgeSourceOpener
{
    internal Task KnowledgeSourceOperation { get; private set; } = Task.CompletedTask;

    public async Task OpenAsync(HostId<SessionIdentity> session, RequestOrigin origin, Func<bool> admitted,
        Func<string, Func<bool>, CancellationToken, Task>? readback, CancellationToken token)
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            await Dispatcher.UIThread.InvokeAsync(() => OpenAsync(session, origin, admitted, readback, token));
            return;
        }
        SessionConversationService.RequireOriginalSource(origin);
        token.ThrowIfCancellationRequested();
        var state = model;
        var surface = ManagementOwner ?? interaction ?? (Avalonia.Controls.Window?)compact;
        var managementCurrent = managementView?.CapturePresentation();
        var listCurrent = interaction?.CaptureSessionListPresentation();
        bool SessionsVisible() => managementCurrent?.Invoke() == true || listCurrent?.Invoke() == true
            || window?.IsVisible == true || compact?.IsVisible == true;
        var control = access.ControlRevision;
        var hostCurrent = main.CaptureKnowledgeSourceAnswerEligibility(origin);
        bool Current() => !disposed && admitted() && hostCurrent() && !token.IsCancellationRequested
            && access.CanInspect && access.CanControl && access.ControlRevision == control
            && main.CanRevealPrivatePresentation && state is not null && ReferenceEquals(model, state)
            && surface?.IsVisible == true && SessionsVisible()
            && ReferenceEquals(ManagementOwner ?? interaction ?? (Avalonia.Controls.Window?)compact, surface);
        if (!Current() || state?.CanRead != true || knowledgeSources is null || !KnowledgeSourceOperation.IsCompleted)
        { throw new InvalidOperationException("Show Sessions and finish any open source window before opening a conversation source window."); }
        var observed = (await service.ReadWorkAsync(session, token)).Session;
        if (!Current() || !observed.Authority.IsActive)
        { throw new InvalidOperationException("Choose an Active conversation in Sessions."); }
        await state.SelectExactAsync(session, Current, token);
        var target = state.SelectedSessionRecord;
        var selectedCurrent = state.CaptureNavigationEligibility();
        bool Exact() => Current() && selectedCurrent() && target is not null && target == observed && target.Authority.IsActive
            && state.SelectedSessionRecord == target;
        if (!Exact()) { throw new InvalidOperationException("The conversation changed. Choose it again in Sessions."); }
        if (origin == RequestOrigin.ActivatedVoice)
        {
            if (readback is null) { throw new InvalidOperationException("Voice opening requires the complete navigation readback."); }
            await readback("Open the documentation source window for conversation: "
                + (target!.Metadata?.Name.Value ?? SessionName.Default)
                + ". This only opens the window. No source will be linked or read, and no question will be asked.", Exact, token);
        }
        var current = (await service.ReadWorkAsync(session, token)).Session;
        if (!Exact() || current != target)
        { throw new InvalidOperationException("The conversation changed during opening. Choose it again in Sessions."); }
        var presented = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        KnowledgeSourceOperation = state.OpenKnowledgeSourceAsync(Exact, origin, () => presented.TrySetResult());
        await Task.WhenAny(presented.Task, KnowledgeSourceOperation);
        if (!presented.Task.IsCompletedSuccessfully || !Exact())
        { throw new InvalidOperationException("The source window couldn't open. Check Sessions and choose the conversation again."); }
    }
}

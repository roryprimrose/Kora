using Avalonia.Controls;
using Avalonia.Threading;

using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora;

internal sealed partial class SessionsWindowController
{
    private NamedConversationChoiceView? namedConversationChoice;
    private long namedConversationEpoch;
    private RequestOrigin? namedConversationChoiceOrigin;
    internal TimeProvider NamedConversationTime { get; set; } = TimeProvider.System;
    internal Task NamedConversationOperation { get; private set; } = Task.CompletedTask;

    internal Task OpenNamedConversationAsync(SessionName name, RequestOrigin origin, Func<bool> admitted,
        Func<string, Func<bool>, CancellationToken, Task<int?>>? voiceChoice = null)
    {
        if (!NamedConversationOperation.IsCompleted)
        { throw new InvalidOperationException("The original exact conversation opening has not joined."); }
        return NamedConversationOperation = OpenNamedConversationCoreAsync(name, origin, admitted, voiceChoice);
    }

    private async Task OpenNamedConversationCoreAsync(SessionName name, RequestOrigin origin, Func<bool> admitted,
        Func<string, Func<bool>, CancellationToken, Task<int?>>? voiceChoice)
    {
        if (namedConversationChoice is not null)
        { throw new InvalidOperationException("One exact conversation choice already owns navigation."); }
        if (origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice))
        { throw new InvalidOperationException("Conversation opening requires an original typed or activated-voice command."); }
        EnsurePresentation();
        var state = model!;
        var selection = state.CaptureNavigationEligibility();
        var control = access.ControlRevision;
        var epoch = namedConversationEpoch;
        var revoked = 0;
        var expires = NamedConversationTime.GetUtcNow().AddSeconds(60);
        bool Live() => Volatile.Read(ref revoked) == 0 && !disposed && admitted() && access.CanInspect && access.ControlRevision == control
            && main.CanRevealPrivatePresentation && ReferenceEquals(model, state) && selection()
            && epoch == namedConversationEpoch && NamedConversationTime.GetUtcNow() < expires;
        if (!Live()) { throw new OperationCanceledException("Original conversation navigation admission changed."); }
        var page = await service.SearchListAsync(SessionListSearchKind.ExactName, SessionListFilter.All,
            name.Value, null, 25, CancellationToken.None);
        if (!Live()) { throw new OperationCanceledException("Original conversation lookup expired or changed."); }
        if (page.Records.IsEmpty)
        {
            main.ReportHostInteractionFailure("No conversation with that name was found. Open Sessions to search for it.");
            return;
        }
        var completed = new TaskCompletionSource<SessionWorkspaceEntry?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var choice = DetailOwner() is ResponseWindow primary
            ? new NamedConversationChoiceView(primary, page, Live)
            : new NamedConversationChoiceWindow(page, Live).View;
        namedConversationChoice = choice;
        using var replyCancellation = new CancellationTokenSource();
        choice.Closed += (_, _) =>
        {
            replyCancellation.Cancel();
            completed.TrySetResult(choice.Result);
        };
        void Revoke(HostId<SessionIdentity> _)
        {
            Interlocked.Exchange(ref revoked, 1);
            Dispatcher.UIThread.Post(choice.Withdraw);
        }
        service.SessionMetadataChanging += Revoke;
        service.SessionLifecycleChanged += Revoke;
        service.SessionRetired += Revoke;
        try
        {
            choice.Show();
            if (voiceChoice is not null)
            {
                var readback = string.Join(". ", page.Records.Select((entry, index) =>
                    "Choice " + (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) + ": "
                    + entry.Metadata!.Name.Value + ", " + (entry.Authority.IsActive ? "Active" : "Done")))
                    + ". Say conversation choice followed by its displayed number, or conversation choice cancel. "
                    + "This opens existing retained history only: no request, no model call, no resumed Done work and no permission grant.";
                var number = await voiceChoice(readback, Live, replyCancellation.Token);
                if (!replyCancellation.IsCancellationRequested && number is { } answer)
                {
                    if (answer == 0) { choice.Withdraw(); return; }
                    var exact = choice.CaptureChoice(answer);
                    if (exact is null)
                    {
                        main.ReportHostInteractionFailure("That number is not on this exact conversation page. Nothing was opened.");
                        choice.Withdraw();
                        return;
                    }
                    await main.OpenNamedConversationChoiceByVoiceAsync(exact, Live, async () =>
                    {
                        if (!choice.Choose(answer, exact)) { return false; }
                        await Present(exact, RequestOrigin.ActivatedVoice);
                        return true;
                    }, CancellationToken.None);
                    return;
                }
            }
#pragma warning disable VSTHRD003 // The exact native acknowledgment completion; no blocking dispatcher wait.
            var target = await completed.Task;
#pragma warning restore VSTHRD003
            if (target is null) { return; }
            if (!Live() || !page.Records.Any(entry => ReferenceEquals(entry, target)))
            { throw new OperationCanceledException("The exact presented conversation choice was retired."); }
            await Present(target, namedConversationChoiceOrigin ?? origin);
        }
        finally
        {
            service.SessionMetadataChanging -= Revoke;
            service.SessionLifecycleChanged -= Revoke;
            service.SessionRetired -= Revoke;
            namedConversationChoice = null;
            namedConversationChoiceOrigin = null;
            choice.Withdraw();
        }

        async Task Present(SessionWorkspaceEntry target, RequestOrigin selectedOrigin)
        {
            await state.PresentNamedConversationAsync(target, Live, selectedOrigin, CancellationToken.None);
            await ShowInteractionAsync(true, admitted);
            var surface = interaction?.SessionView;
            if (!disposed && admitted() && state.SelectedSessionRecord == target && surface is not null)
            {
                var history = surface.FindControl<TabControl>("ConversationTabs")!;
                history.SelectedIndex = 0;
                history.Focusable = true;
                history.Focus();
            }

        }
    }

    internal async Task ChooseNamedConversationAsync(int? number, RequestOrigin origin, Func<bool> admitted)
    {
        var choice = namedConversationChoice;
        if (choice is null || !admitted() || origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice))
        { main.ReportHostInteractionFailure("No current named-conversation page is available. Open the conversation by name again."); return; }
        if (number is null) { choice.Withdraw(); return; }
        var target = choice.CaptureChoice(number.Value);
        bool Current() => admitted() && ReferenceEquals(choice, namedConversationChoice)
            && ReferenceEquals(target, choice.CaptureChoice(number.Value));
        if (target is null || !Current())
        { main.ReportHostInteractionFailure("That number is not on this exact current conversation page. Nothing was opened."); return; }
        async Task<bool> Open()
        {
            if (!Current()) { return false; }
            namedConversationChoiceOrigin = origin;
            if (!choice.Choose(number.Value, target)) { return false; }
#pragma warning disable VSTHRD003 // Join the already owned exact history presentation, not another opening.
            await NamedConversationOperation;
#pragma warning restore VSTHRD003
            return true;
        }
        if (origin == RequestOrigin.ActivatedVoice)
        { await main.OpenNamedConversationChoiceByVoiceAsync(target, Current, Open, CancellationToken.None); }
        else if (!await Open()) { main.ReportHostInteractionFailure("The conversation choice changed. Nothing was opened."); }
    }

    private void RetireNamedConversation()
    {
        namedConversationEpoch++;
        namedConversationChoice?.Withdraw();
    }
}

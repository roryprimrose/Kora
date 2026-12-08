using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Kora.Application.ViewModels;
using Kora.Core.Commands;

namespace Kora;

internal sealed partial class SessionsWindowController
{
    private Action? retireMixedContextVoice;
    private void RetireMixedContextVoice() => retireMixedContextVoice?.Invoke();

    private MainViewModel.EvidenceConversationCapture? CaptureMixedContextConversation()
    {
        var state = model;
        var selected = state?.SelectedSessionRecord;
        var selection = state?.CaptureNavigationEligibility();
        var epoch = Interlocked.Read(ref evidenceSelectionEpoch);
        bool Current() => !disposed && state is not null && selected is not null
            && access.CanInspect && main.CanRevealPrivatePresentation
            && ReferenceEquals(model, state) && state.SelectedSessionRecord == selected && selection!()
            && epoch == Interlocked.Read(ref evidenceSelectionEpoch);
        return Current() ? new(selected!, Current) : null;
    }

    private async Task<bool> OnMixedContextVoiceAsync(MainViewModel.MixedContextVoiceCapture capture)
    {
        RetireMixedContextVoice();
        if (capture.OpeningOperation is MixedContextVoiceCommand.OperationKind.AdvisoryOpen
            or MixedContextVoiceCommand.OperationKind.FollowUpOpen)
        { return await OnModelHistoryContextVoiceAsync(capture); }
        var state = model;
        bool Admitted() => !disposed && ReferenceEquals(model, state) && capture.IsAdmitted
            && capture.Conversation.IsCurrent() && state?.SelectedSessionRecord == capture.Conversation.Target;
        if (!Admitted() || state is null) { return false; }
        managementView?.CloseMixedContextPresentation();
        await state.OpenMixedContextVoiceAsync(Admitted);
        if (!Admitted()) { state.ClearMixedContext(); return false; }
        var source = state.CaptureMixedContextVoiceCurrent();
        var opened = new Window
        {
            Title = "Review one mixed-context answer", Width = 780, Height = 780, ShowActivated = false,
            DataContext = state,
        };
        var view = new ReviewedContextView(state, opened);
        opened.Content = view;
        var retired = false;
        bool Current() => !retired && Admitted() && source();
        void Retire()
        {
            if (retired) { return; }
            retired = true;
            main.PropertyChanged -= Revalidate;
            state.PropertyChanged -= Revalidate;
            view.Dispose();
            opened.Content = null;
            opened.DataContext = null;
            opened.Close();
            retireMixedContextVoice = null;
        }
        void Revalidate(object? sender, PropertyChangedEventArgs args)
        {
            if (!capture.HasAuthority || !source()) { Retire(); }
        }
        view.CloseRequested += (_, _) => Retire();
        opened.Closed += (_, _) => Retire();
        opened.KeyDown += (_, args) => { if (args.Key == Key.Escape) { Retire(); args.Handled = true; } };
        if (!capture.TryBind(Current, command => state.ExecuteMixedContextVoiceAsync(command, Current), Retire))
        { Retire(); return false; }
        retireMixedContextVoice = Retire;
        main.PropertyChanged += Revalidate;
        state.PropertyChanged += Revalidate;
        opened.Show();
        if (!Current()) { Retire(); return false; }
        return true;
    }

    private async Task<bool> OnModelHistoryContextVoiceAsync(MainViewModel.MixedContextVoiceCapture capture)
    {
        var state = model;
        bool Admitted() => !disposed && ReferenceEquals(model, state) && capture.IsAdmitted
            && capture.Conversation.IsCurrent() && state?.SelectedSessionRecord == capture.Conversation.Target;
        if (!Admitted() || state is null) { return false; }
        var followUp = capture.OpeningOperation is MixedContextVoiceCommand.OperationKind.FollowUpOpen;
        if (followUp) { await state.OpenHistoryFollowUpVoiceAsync(Admitted); }
        else { await state.OpenModelHistoryContextVoiceAsync(Admitted); }
        if (!Admitted()) { state.ClearHistoryContext(); return false; }
        var source = followUp ? state.CaptureHistoryFollowUpVoiceCurrent() : state.CaptureModelHistoryContextVoiceCurrent();
        var opened = new Window
        {
            Title = followUp ? "Review earlier messages for a follow-up" : "Review context for the original question",
            Width = 780, Height = 780, ShowActivated = false,
            DataContext = state,
        };
        Control view = followUp ? new ConversationHistoryView(state, opened) : new ModelHistoryContextView(state, opened);
        opened.Content = view;
        var retired = false;
        bool Current() => !retired && Admitted() && source();
        void Retire()
        {
            if (retired) { return; }
            retired = true;
            main.PropertyChanged -= Revalidate;
            state.PropertyChanged -= Revalidate;
            ((IDisposable)view).Dispose();
            opened.Content = null;
            opened.DataContext = null;
            opened.Close();
            retireMixedContextVoice = null;
        }
        void Revalidate(object? sender, PropertyChangedEventArgs args)
        {
            if (!capture.HasAuthority || !source()) { Retire(); }
        }
        if (view is ConversationHistoryView history) { history.CloseRequested += (_, _) => Retire(); }
        else if (view is ModelHistoryContextView advisory) { advisory.CloseRequested += (_, _) => Retire(); }
        opened.Closed += (_, _) => Retire();
        opened.KeyDown += (_, args) => { if (args.Key == Key.Escape) { Retire(); args.Handled = true; } };
        if (!capture.TryBind(Current, command => followUp
            ? state.ExecuteHistoryFollowUpVoiceAsync(command, Current)
            : state.ExecuteModelHistoryContextVoiceAsync(command, Current), Retire))
        { Retire(); return false; }
        retireMixedContextVoice = Retire;
        main.PropertyChanged += Revalidate;
        state.PropertyChanged += Revalidate;
        opened.Show();
        if (!Current()) { Retire(); return false; }
        return true;
    }
}

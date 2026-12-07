using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Kora.Application.ViewModels;

namespace Kora;

internal sealed partial class SessionsWindowController
{
    private Action? retireAssistantReplyVoice;

    private void RetireAssistantReplyVoice() => retireAssistantReplyVoice?.Invoke();

    private async Task<bool> OnAssistantReplyVoiceAsync(MainViewModel.AssistantReplyVoiceCapture capture)
    {
        RetireAssistantReplyVoice();
        var state = model;
        bool Admitted() => !disposed && ReferenceEquals(model, state) && capture.IsAdmitted
            && capture.Conversation.IsCurrent() && state?.SelectedSessionRecord == capture.Conversation.Target;
        if (!Admitted() || state is null) { return false; }
        SessionsViewModel.AssistantReplyVoiceReview review;
        try { review = await state.ReviewAssistantReplyVoiceAsync(capture.Body, Admitted); }
        catch (InvalidOperationException exception) when (string.Equals(exception.Message,
            SessionsViewModel.OlderNativeReplyRefusal, StringComparison.Ordinal))
        {
            capture.Refusal = SessionsViewModel.OlderNativeReplyRefusal;
            return false;
        }
        var reader = new TextBox
        {
            Text = review.Text, IsReadOnly = true, AcceptsReturn = true,
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
        };
        var close = new Button { Content = "Cancel voice reply" };
        var content = new DockPanel { Margin = new Thickness(12) };
        DockPanel.SetDock(close, Dock.Bottom);
        content.Children.Add(close);
        content.Children.Add(reader);
        var opened = new Window
        {
            Title = $"Review reply to {AssistantNameDisplay.Current.Name}'s latest answer", Width = 720, Height = 540,
            ShowActivated = false, Content = content,
        };
        var retired = false;
        bool Current() => !retired && Admitted() && review.IsCurrent;
        void Revalidate(object? sender, PropertyChangedEventArgs args)
        {
            if (!Current()) { Retire(); }
        }
        void Retire()
        {
            if (retired) { return; }
            retired = true;
            main.PropertyChanged -= Revalidate;
            state.PropertyChanged -= Revalidate;
            reader.Text = string.Empty;
            review.Dispose();
            opened.Close();
            retireAssistantReplyVoice = null;
        }
        close.Click += (_, _) => Retire();
        opened.Closed += (_, _) => Retire();
        opened.KeyDown += (_, args) => { if (args.Key == Key.Escape) { Retire(); args.Handled = true; } };
        if (!capture.TryBind(Current, review.ConfirmAsync, Retire)) { Retire(); return false; }
        retireAssistantReplyVoice = Retire;
        main.PropertyChanged += Revalidate;
        state.PropertyChanged += Revalidate;
        opened.Show();
        if (!Current()) { Retire(); return false; }
        return true;
    }
}

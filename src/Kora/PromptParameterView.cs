using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Kora.Application.Definitions;
using Kora.Core.Storage;

namespace Kora;

internal sealed class PromptParameterView : UserControl, IDisposable
{
    internal Window Owner { get; }
    private readonly NativeViewLifetime lifetime;
    private bool disposed;
    internal bool IsNativePresented => lifetime.IsPresented;
    internal bool IsNativeActive => lifetime.IsActive;
    internal event EventHandler? Activated;
    internal event EventHandler? Deactivated;
    internal event EventHandler? Closed;
    internal event EventHandler? CloseRequested;
    internal event EventHandler? PresentationLost;
    internal readonly Dictionary<string, TextBox> Inputs = new(StringComparer.Ordinal);
    internal readonly Dictionary<string, Button> SpeakInputs = new(StringComparer.Ordinal);
    internal readonly Button CancelVoice = new() { Content = "Cancel spoken input" };
    internal readonly TextBlock VoiceStatus = new() { Text = "Voice input is unavailable.", TextWrapping = TextWrapping.Wrap };
    internal readonly Button Preview = new() { Content = "Preview complete expanded USER REQUEST" };
    internal readonly TextBlock Expanded = new() { TextWrapping = TextWrapping.Wrap };
    internal ReviewContentsLink ContentsLink { get; } = new();
    internal readonly TextBlock Status = new() { TextWrapping = TextWrapping.Wrap };
    internal readonly ListBox Targets = new() { MinHeight = 80, MaxHeight = 180 };
    internal readonly Button RefreshTargets = new() { Content = "Refresh session metadata" };
    internal readonly Button NextTargets = new() { Content = "Next metadata page", IsEnabled = false };
    internal readonly Button ReviewSubmit = new() { Content = "Review submission to exact Active session", IsEnabled = false };
    internal readonly Button ConfirmSubmit = new() { Content = "Submit this expanded request to exact session", IsEnabled = false };
    internal readonly Button CancelReview = new() { Content = "Cancel retention review", IsEnabled = false };
    internal readonly TextBlock RetentionReview = new() { TextWrapping = TextWrapping.Wrap };

    internal PromptParameterView(Window owner, PromptParameterDraft draft, Action<string, string> edit, Action<string> run,
        Func<bool> admitted,
        Action<SessionWorkspaceEntry?>? select = null, Action<string>? speak = null, Action? cancelVoice = null)
    {
        Owner = owner;
        lifetime = new(this, owner, () => !disposed && admitted());
        lifetime.PresentationChanged += (_, _) =>
        { if (!lifetime.IsPresented) { PresentationLost?.Invoke(this, EventArgs.Empty); } };
        lifetime.ActivationChanged += (_, _) =>
        {
            if (lifetime.IsActive) { Activated?.Invoke(this, EventArgs.Empty); }
            else { Deactivated?.Invoke(this, EventArgs.Empty); }
        };
        owner.Closed += OwnerClosed;
        var top = new StackPanel { Margin = new(12), Spacing = 8 };
        top.Children.Add(new TextBlock
        {
            Text = $"{draft.ReviewedSource.Description}: {draft.Source.Name}\n"
                + (draft.Source.OwnedInstructionRevision is null ? "Read-only bundled source; no owned-file revision.\n"
                    : $"Native revision: {draft.Source.OwnedInstructionRevision}\n")
                + "Native v2 required literal text only. No defaults, files, secrets, expressions, clipboard reads or recursive substitution. "
                + "Preview is untrusted ephemeral user data, not retention approval. Editing an input retires review. "
                + "Only separate exact-session retention confirmation saves the expanded USER message; form values are not separately saved.\n"
                + "Submission uses the existing conversation host. Unqualified generation remains unavailable; no installation, authentication or fallback.",
            TextWrapping = TextWrapping.Wrap,
        });
        top.Children.Add(new TextBlock
        {
            Text = "Inspect the complete selected source before entering text:\n\n" + draft.ReviewedSource.SourceText,
            TextWrapping = TextWrapping.Wrap,
        });
        var fields = new PrivateLiteralInputControls();
        fields.Configure(draft.RequiredNames, edit, speak, cancelVoice);
        foreach (var pair in fields.Inputs) { Inputs.Add(pair.Key, pair.Value); }
        foreach (var pair in fields.SpeakInputs) { SpeakInputs.Add(pair.Key, pair.Value); }
        top.Children.Add(fields);
        CancelVoice.Click += (_, _) => cancelVoice?.Invoke();
        top.Children.Add(CancelVoice);
        top.Children.Add(VoiceStatus);
        var buttons = new WrapPanel { Orientation = Orientation.Horizontal };
        Preview.Click += (_, _) => run("Preview");
        var cancel = new Button { Content = "Cancel", Margin = new(8, 0) };
        cancel.Click += (_, _) => CloseRequested?.Invoke(this, EventArgs.Empty);
        buttons.Children.Add(Preview);
        buttons.Children.Add(cancel);
        top.Children.Add(buttons);
        top.Children.Add(Status);
        top.Children.Add(Expanded);
        top.Children.Add(ContentsLink.Button);
        top.Children.Add(new TextBlock
        {
            Text = "To save the request, explicitly choose one existing Active session, or use prompt form target followed by its exact name. "
                + "No session is selected by default or inferred from focus, and nothing is resumed implicitly. "
                + "Refresh and Next read only metadata within the limits: 25 records and a complete 64 KiB page. A page may have no Active matches.",
            TextWrapping = TextWrapping.Wrap,
        });
        var targetButtons = new WrapPanel { Orientation = Orientation.Horizontal };
        RefreshTargets.Click += (_, _) => run("RefreshTargets");
        NextTargets.Click += (_, _) => run("NextTargets");
        targetButtons.Children.Add(RefreshTargets);
        targetButtons.Children.Add(NextTargets);
        top.Children.Add(targetButtons);
        Targets.SelectionChanged += (_, _) => select?.Invoke((Targets.SelectedItem as PromptConversationTarget)?.Entry);
        top.Children.Add(Targets);
        ReviewSubmit.Click += (_, _) => run("ReviewSubmit");
        ConfirmSubmit.Click += (_, _) => run("ConfirmSubmit");
        CancelReview.Click += (_, _) => run("CancelReview");
        top.Children.Add(ReviewSubmit);
        top.Children.Add(RetentionReview);
        top.Children.Add(ConfirmSubmit);
        top.Children.Add(CancelReview);
        Content = new ScrollViewer { Content = top };
    }

    internal void RetirePreview()
    {
        ContentsLink.Retire();
        Expanded.Text = string.Empty;
        RetireReview();
    }

    internal void RetireReview()
    {
        RetentionReview.Text = string.Empty;
        ReviewSubmit.IsEnabled = false;
        ConfirmSubmit.IsEnabled = false;
        CancelReview.IsEnabled = false;
    }

    internal void ClearPrivateText()
    {
        foreach (var input in Inputs.Values) { input.Text = string.Empty; }
        RetirePreview();
        Status.Text = string.Empty;
        VoiceStatus.Text = string.Empty;
        Targets.ItemsSource = null;
    }

    internal void Close() => Dispose();
    private void OwnerClosed(object? sender, EventArgs args) => Dispose();
    public void Dispose()
    {
        if (disposed) { return; }
        disposed = true;
        Owner.Closed -= OwnerClosed;
        ContentsLink.Dispose();
        lifetime.Dispose();
        ClearPrivateText();
        Content = null;
        Closed?.Invoke(this, EventArgs.Empty);
        if (Owner is ResponseWindow primary) { primary.RemoveNativeReview(this); }
        else if (Owner is PromptParameterWindow) { Owner.Content = null; Owner.Close(); }
    }
}

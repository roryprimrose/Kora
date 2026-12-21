using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Kora.Application.Skills;
using Kora.Core.Skills;
using OwnedSkillConfirmation = Kora.Application.Skills.OwnedSkillAuthoringCommand.Confirmation;

namespace Kora;

internal sealed class ObservationWorkflowView : UserControl, IOwnedSkillSaveReview, IDisposable
{
    internal Window Owner { get; }
    private readonly NativeViewLifetime presentation;
    private bool disposed;
    internal bool IsNativePresented => presentation.IsPresented;
    internal Func<bool> CapturePresentation() => presentation.Capture();
    internal event EventHandler<WindowClosingEventArgs>? Closing;
    internal event EventHandler? PresentationLost;
    internal event Action? PresentRequested;
    internal void Activate() => Owner.Activate();
    internal void Hide() => IsVisible = false;
    internal void Close() => Dispose();
    internal void Show()
    {
        IsVisible = true;
        if (PresentRequested is { } present) { present(); }
        else { Owner.Show(); }
        presentation.Refresh();
    }
    internal readonly TextBox IdInput = new();
    internal readonly TextBox VersionInput = new() { Text = "1.0.0" };
    internal readonly TextBox NameInput = new();
    internal readonly TextBox DescriptionInput = new();
    internal readonly TextBox Definition = new() { AcceptsReturn = true, MinHeight = 120, MaxHeight = 300, TextWrapping = TextWrapping.Wrap };
    internal readonly Expander Authoring = new() { Header = "Create or edit a workflow (advanced)" };
    internal readonly ComboBox Saved = new();
    internal readonly ComboBox Targets = new();
    internal readonly TextBox Request = new() { AcceptsReturn = true, MinHeight = 60, MaxHeight = 160, TextWrapping = TextWrapping.Wrap };
    internal readonly TextBox ReviewText = new() { IsReadOnly = true, IsUndoEnabled = false, AcceptsReturn = true, MinHeight = 120, MaxHeight = 300, TextWrapping = TextWrapping.Wrap };
    internal readonly TextBox Result = new() { IsReadOnly = true, IsUndoEnabled = false, AcceptsReturn = true, MinHeight = 120, MaxHeight = 300, TextWrapping = TextWrapping.Wrap };
    internal readonly TextBlock Status = new() { TextWrapping = TextWrapping.Wrap };
    internal event Action? DraftChanged;
    internal event Action? InvocationChanged;
    private readonly Func<bool> eligible;
    private Window? dialog;
    private TaskCompletionSource<bool>? pending;
    private Func<bool>? pendingCurrent;
    internal Func<OwnedSkillConfirmation, IDisposable>? BindConfirmation { get; set; }
    internal Func<Task> ConfirmationOperation { get; set; } = static () => Task.CompletedTask;

    internal ObservationWorkflowView(Window owner, Func<string, Task> run, Func<bool> eligible, Func<bool> privateEligible)
    {
        Owner = owner;
        this.eligible = eligible;
        presentation = new(this, owner, () => !disposed && privateEligible());
        presentation.PresentationChanged += (_, _) =>
        {
            if (presentation.IsPresented) { return; }
            ClearReview();
            PresentationLost?.Invoke(this, EventArgs.Empty);
        };
        owner.Closing += OnOwnerClosing;
        owner.Closed += OnOwnerClosed;
        var panel = new StackPanel { Margin = new(12), Spacing = 6 };
        panel.Children.Add(new TextBlock
        {
            Text = "A workflow reads up to six recorded facts about Kora in order. It doesn't run AI, scripts, network requests or new checks, or change settings. "
                + "Choose List to see saved workflows. Review one for an open conversation, then choose Enable and Invoke. Approve each step separately. Results appear only here, not in conversation history.",
            TextWrapping = TextWrapping.Wrap,
        });
        Buttons(panel, "List", "Reopen");
        Add(panel, "Saved workflows (off until you enable one)", Saved);
        var editor = new StackPanel { Spacing = 6 };
        Authoring.Content = editor;
        panel.Children.Add(Authoring);
        Buttons(editor, "Create");
        foreach (var field in new[] { ("Skill ID", IdInput), ("New version", VersionInput), ("Name", NameInput),
            ("Description", DescriptionInput), ("Complete JSON workflow declaration", Definition) })
        {
            Add(editor, field.Item1, field.Item2);
            field.Item2.PropertyChanged += (_, args) => { if (args.Property == TextBox.TextProperty) { DraftChanged?.Invoke(); } };
        }
        Buttons(editor, "Validate", "Save");
        Buttons(panel, "Targets", "Next targets");
        Add(panel, "Open conversation", Targets);
        Add(panel, "Original request", Request);
        Request.PropertyChanged += (_, args) => { if (args.Property == TextBox.TextProperty) { InvocationChanged?.Invoke(); } };
        Targets.SelectionChanged += (_, _) => InvocationChanged?.Invoke();
        Saved.SelectionChanged += (_, _) => InvocationChanged?.Invoke();
        Buttons(panel, "Review", "Enable", "Invoke", "Status", "Cancel", "Close");
        panel.Children.Add(Status);
        Add(panel, "Workflow, request, conversation and limits", ReviewText);
        Add(panel, "Results from all approved steps", Result);
        Content = new ScrollViewer { Content = panel };

        static void Add(Panel parent, string name, Control control)
        {
            parent.Children.Add(new TextBlock { Text = name });
            AutomationProperties.SetName(control, name);
            parent.Children.Add(control);
        }
        void Buttons(Panel parent, params string[] actions)
        {
            var row = new WrapPanel { Orientation = Orientation.Horizontal };
            foreach (var action in actions)
            {
                var button = new Button { Content = action, Margin = new(3) };
                button.Click += async (_, _) => await run(action.ToLowerInvariant().Replace(' ', '-'));
                row.Children.Add(button);
            }
            parent.Children.Add(row);
        }
    }

    internal OwnedDeclarativeSkillDocument Document() => OwnedDeclarativeSkillDocument.CreateObservationWorkflow(
        IdInput.Text ?? "", VersionInput.Text ?? "", NameInput.Text ?? "", DescriptionInput.Text ?? "", Definition.Text ?? "");

    public Task<bool> Review(OwnedDeclarativeSkillDocument document, string destination, CancellationToken token) =>
        Confirm("Review exact workflow package", destination + "\nSave exactly manifest.yaml and instructions.md, disabled. No actions run.\n"
            + document.ManifestText + "\n" + document.Guidance, "Continue to separate Save confirmation", eligible, token,
            new("workflow", Literal: "continue-save"), PublicationReadback(document, destination, false));

    public Task<bool> ConfirmPublication(OwnedDeclarativeSkillDocument document, string destination, CancellationToken token) =>
        Confirm("Save disabled exact workflow", destination + "\nPublish this exact new immutable revision, disabled?\n"
            + document.ManifestText + "\n" + document.Guidance, "Save disabled revision", eligible, token,
            new("workflow", Literal: "confirm-save"), PublicationReadback(document, destination, true));

    private static string PublicationReadback(OwnedDeclarativeSkillDocument document, string destination, bool publish) =>
        $"{document.Name}, workflow ID {document.Id}, version {document.Version}. {document.ObservationWorkflow!.Steps.Length} steps. "
        + $"Destination folder: {Path.GetFileName(destination)}. "
        + (publish ? "Save this new revision disabled. " : "Continue to the separate Save confirmation. No files change at this stage. ")
        + "Two files. No overwrite. The saved workflow stays disabled. Nothing runs.";

    internal async Task<bool> Confirm(string title, string text, string confirm, Func<bool> current, CancellationToken token,
        OwnedSkillAuthoringCommand? confirmation = null, string? readback = null)
    {
        if (!Dispatcher.UIThread.CheckAccess())
        { return await Dispatcher.UIThread.InvokeAsync(() => Confirm(title, text, confirm, current, token, confirmation, readback)); }
        token.ThrowIfCancellationRequested();
        if (!IsNativePresented || !current()) { throw new InvalidOperationException("The private exact review is no longer current."); }
        if (pending is not null) { throw new InvalidOperationException("Another exact native review is pending."); }
        if (Owner is ResponseWindow primary) { return await ConfirmHosted(primary, title, text, confirm, current, confirmation, readback, token); }
        var native = CapturePresentation();
        var returnFocus = Owner.FocusManager?.GetFocusedElement() as Control;
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        pending = completion;
        pendingCurrent = () => native() && current();
        using var spoken = BindSpokenConfirmation(confirmation, readback, completion, token);
        var opened = new Window { Title = title, Width = 780, Height = 650 };
        dialog = opened;
        var content = new TextBox { Text = text, IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, TabIndex = 0 };
        AutomationProperties.SetName(content, "Complete exact review");
        var yes = new Button { Content = confirm, TabIndex = 1 };
        var no = new Button { Content = "Cancel", TabIndex = 2 };
        yes.Click += (_, _) => CompleteApproval(true);
        no.Click += (_, _) => CompleteApproval(false);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { yes, no } };
        var panel = new DockPanel { Margin = new(12) };
        DockPanel.SetDock(buttons, Dock.Bottom);
        panel.Children.Add(buttons);
        panel.Children.Add(content);
        opened.Content = panel;
        var closed = false;
        opened.Closed += (_, _) => { closed = true; completion.TrySetResult(false); };
        opened.KeyDown += (_, args) =>
        {
            if (args.Key == Key.Escape) { args.Handled = true; CompleteApproval(false); }
        };
        PropertyChanged += OwnerChanged;
        using var registration = token.Register(() => Dispatcher.UIThread.Post(() =>
        {
            if (!ReferenceEquals(dialog, opened)) { return; }
            completion.TrySetCanceled(token);
            pendingCurrent = null;
            opened.Content = null;
            CloseReview();
        }));
        try
        {
            var nativeClosure = opened.ShowDialog(Owner);
            // Avalonia can finish making a window visible after a reentrant close in Opened.
            if (closed) { opened.Hide(); }
            if (!native() || !current() || token.IsCancellationRequested)
            {
                if (token.IsCancellationRequested) { completion.TrySetCanceled(token); }
                else { completion.TrySetResult(false); }
                opened.Content = null;
                CloseReview();
            }
            else if (!completion.Task.IsCompleted) { opened.UpdateLayout(); content.Focus(); }
#pragma warning disable VSTHRD003 // Hold the exact native modal lifetime, not merely the selected choice.
            await nativeClosure;
            var approved = await completion.Task;
#pragma warning restore VSTHRD003
            return approved && pendingCurrent?.Invoke() == true && !token.IsCancellationRequested;
        }
        finally
        {
            await ConfirmationOperation();
            PropertyChanged -= OwnerChanged;
            content.Text = "";
            opened.Content = null;
            opened.Close();
            if (ReferenceEquals(dialog, opened)) { pending = null; pendingCurrent = null; dialog = null; }
            if (native() && current() && !token.IsCancellationRequested
                && returnFocus is not null && ReferenceEquals(TopLevel.GetTopLevel(returnFocus), Owner)
                && returnFocus.IsEffectivelyEnabled && returnFocus.IsEffectivelyVisible)
            { returnFocus.Focus(); }
        }

        void OwnerChanged(object? sender, Avalonia.AvaloniaPropertyChangedEventArgs args)
        {
            if (args.Property == IsVisibleProperty && !IsNativePresented)
            {
                completion.TrySetResult(false);
                pendingCurrent = null;
                opened.Content = null;
                CloseReview();
            }
        }
    }

    private async Task<bool> ConfirmHosted(ResponseWindow primary, string title, string text, string confirm,
        Func<bool> current, OwnedSkillAuthoringCommand? confirmation, string? readback, CancellationToken token)
    {
        var native = CapturePresentation();
        var returnFocus = Owner.FocusManager?.GetFocusedElement() as Control;
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        pending = completion;
        pendingCurrent = () => native() && current();
        using var spoken = BindSpokenConfirmation(confirmation, readback, completion, token);
        var content = new TextBox
        {
            Text = text, IsReadOnly = true, IsUndoEnabled = false, AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap, TabIndex = 0,
        };
        AutomationProperties.SetName(content, "Complete exact review");
        var yes = new Button { Content = confirm, TabIndex = 1 };
        var no = new Button { Content = "Cancel", TabIndex = 2 };
        yes.Click += (_, _) => CompleteApproval(true);
        no.Click += (_, _) => CompleteApproval(false);
        var buttons = new WrapPanel { Children = { yes, no } };
        var panel = new DockPanel { Margin = new(12) };
        DockPanel.SetDock(buttons, Dock.Bottom);
        panel.Children.Add(buttons);
        panel.Children.Add(content);
        panel.AddHandler(KeyDownEvent, (_, args) =>
        {
            if (args.Key != Key.Escape) { return; }
            args.Handled = true;
            CompleteApproval(false);
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        using var registration = token.Register(() => Dispatcher.UIThread.Post(() =>
        {
            if (!ReferenceEquals(pending, completion)) { return; }
            pendingCurrent = null;
            content.Text = string.Empty;
            completion.TrySetCanceled(token);
        }));
        try
        {
            primary.ShowNativeReview(panel, title, panel, () => native() && current(), shown =>
            {
                if (shown) { return; }
                pendingCurrent = null;
                content.Text = string.Empty;
                completion.TrySetResult(false);
            });
            content.Focus();
            var approved = await completion.Task;
            return approved && pendingCurrent?.Invoke() == true && !token.IsCancellationRequested;
        }
        finally
        {
            await ConfirmationOperation();
            pending = null;
            pendingCurrent = null;
            primary.RemoveNativeReview(panel);
            content.Text = string.Empty;
            panel.Children.Clear();
            if (native() && current() && returnFocus?.IsEffectivelyVisible == true && returnFocus.IsEffectivelyEnabled)
            { returnFocus.Focus(); }
        }

    }

    private IDisposable? BindSpokenConfirmation(OwnedSkillAuthoringCommand? command, string? readback,
        TaskCompletionSource<bool> completion, CancellationToken token) =>
        command is null ? null : BindConfirmation?.Invoke(new(command, readback!,
            () => ReferenceEquals(pending, completion) && !completion.Task.IsCompleted && pendingCurrent?.Invoke() == true
                && !token.IsCancellationRequested,
            () =>
            {
                if (!ReferenceEquals(pending, completion) || completion.Task.IsCompleted || pendingCurrent?.Invoke() != true
                    || token.IsCancellationRequested) { return false; }
                CompleteApproval(true);
                return true;
            }, token));

    internal void CompleteApproval(bool approved)
    {
        if (pending is null) { throw new InvalidOperationException("No exact native review is pending."); }
        pending.TrySetResult(approved && pendingCurrent?.Invoke() == true);
        if (!approved) { pendingCurrent = null; }
        CloseReview();
    }

    internal void ClearReview()
    {
        pending?.TrySetResult(false);
        pendingCurrent = null;
        if (dialog is { } opened) { opened.Content = null; }
        CloseReview();
        ReviewText.Text = "";
        Result.Text = "";
    }

    private void CloseReview()
    {
        if (dialog is not { } opened) { return; }
        // Queue closure so retirement during native Show initialization cannot orphan the modal.
        Dispatcher.UIThread.Post(() => { if (ReferenceEquals(dialog, opened)) { opened.Close(); } });
    }

    private void OnOwnerClosing(object? sender, WindowClosingEventArgs args) => Closing?.Invoke(this, args);
    private void OnOwnerClosed(object? sender, EventArgs args) => Dispose();

    public void Dispose()
    {
        if (disposed) { return; }
        disposed = true;
        ClearReview();
        Owner.Closing -= OnOwnerClosing;
        Owner.Closed -= OnOwnerClosed;
        presentation.Dispose();
        if (Owner is ResponseWindow primary) { primary.RemoveHostedView(this); }
        else if (Owner is ObservationWorkflowWindow) { Owner.Close(); }
    }
}

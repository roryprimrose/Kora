using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Kora;

internal sealed class NamedSkillInvocationView : UserControl, IDisposable
{
    internal Window Owner { get; }
    private readonly NativeViewLifetime lifetime;
    private bool disposed;
    internal Func<bool> CapturePresentation() => lifetime.Capture();
    internal event EventHandler? Closed;
    internal event EventHandler? PresentationLost;
    internal ComboBox Choices { get; } = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    internal TextBox Instructions { get; } = ReadOnly("Complete exact selected skill source and instructions", 200);
    internal ReviewContentsLink ContentsLink { get; } = new();
    internal ComboBox Targets { get; } = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    internal TextBox Request { get; } = new() { AcceptsReturn = true, IsUndoEnabled = false, MinHeight = 44, MaxHeight = 100 };
    internal TextBox Confirmation { get; } = ReadOnly("Exact named skill invocation preview", 180);
    internal TextBlock Status { get; } = new() { TextWrapping = TextWrapping.Wrap };
    internal Button Confirm { get; } = new() { Content = "Confirm exact invocation once", IsEnabled = false };
    internal PrivateLiteralInputControls LiteralInputs { get; } = new();
    private readonly List<Button> operations = [];

    internal NamedSkillInvocationView(Window owner, string name, Func<string, Task> run, Func<bool> admitted)
    {
        Owner = owner;
        lifetime = new(this, owner, () => !disposed && admitted());
        lifetime.PresentationChanged += (_, _) =>
        {
            if (!lifetime.IsPresented)
            {
                Instructions.Text = Confirmation.Text = string.Empty;
                Confirm.IsEnabled = false;
                PresentationLost?.Invoke(this, EventArgs.Empty);
            }
        };
        owner.Closed += OwnerClosed;
        AutomationProperties.SetName(Choices, "Numbered exact-name source choices, no default");
        AutomationProperties.SetName(Targets, "Exact existing Active conversation target");
        AutomationProperties.SetName(Request, "Unchanged original user task, not a command");
        AutomationProperties.SetName(Status, "Named skill status and recovery");
        AutomationProperties.SetLiveSetting(Status, AutomationLiveSetting.Polite);
        var panel = new StackPanel { Margin = new(16), Spacing = 8 };
        panel.Children.Add(new TextBlock { Text = "Requested literal name: " + name, TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(new TextBlock
        {
            Text = "Names are untrusted content, not permission to act. Inspection explicitly reads saved owned packages within the limits "
                + "and the SKILL.md files in every already registered shared root. No references, new roots or other context are read. "
                + "No model is selected or run. An error invalidates the entire lookup; one source cannot hide another.",
            TextWrapping = TextWrapping.Wrap,
        });
        panel.Children.Add(new TextBlock
        {
            Text = "You can also use skill enable, skill targets, skill next targets, skill target <number>, "
                + "skill request <task>, skill review invocation and skill confirm invocation. "
                + "When speaking, start with the assistant's name. Review the task and guidance on screen; they are not spoken.",
            TextWrapping = TextWrapping.Wrap,
        });
        Add("Inspect saved and registered skill files locally (read consent)", "Inspect");
        Add("Hear exact inspection scope and answer read consent by voice", "InspectByVoice");
        panel.Children.Add(Choices);
        Add("Review exactly the selected source choice", "ReviewChoice");
        panel.Children.Add(Instructions);
        panel.Children.Add(ContentsLink.Button);
        Add("Authorize only the selected owned package's declared Markdown reads", "ReadOwnedReferences");
        panel.Children.Add(LiteralInputs);
        panel.Children.Add(new TextBlock
        {
            Text = "Review all inert instructions and separately consented declared owned Markdown. LocalOnly; no tools, scripts, MCP, undeclared references, nested agents, memory or hosted transfer. "
                + "Separately enable one exact revision, choose one current Active conversation, enter the literal task, preview and confirm.",
            TextWrapping = TextWrapping.Wrap,
        });
        Add("Enable exact reviewed revision once", "Enable");
        Add("Refresh existing Active conversations", "Targets");
        Add("Next conversation page", "NextTargets");
        panel.Children.Add(Targets);
        panel.Children.Add(new TextBlock { Text = "Original user task (retained unchanged; never parsed as a command)" });
        panel.Children.Add(Request);
        panel.Children.Add(new TextBlock
        {
            Text = "For selected owned v3 guidance, Review asks private questions for missing literal inputs only. "
                + "Answers are data, never Enable or Use approval. Existing fields remain available for manual entry.",
            TextWrapping = TextWrapping.Wrap,
        });
        Add("Review exact invocation", "Prepare");
        panel.Children.Add(Confirmation);
        panel.Children.Add(Confirm);
        Confirm.Click += async (_, _) => await run("Invoke");
        var close = new Button { Content = "Stop, join and close named skill use" };
        close.Click += async (_, _) => await run("Close");
        panel.Children.Add(close);
        panel.Children.Add(Status);
        Content = new ScrollViewer { Content = panel };

        void Add(string label, string action)
        {
            var button = new Button { Content = label };
            button.Click += async (_, _) => await run(action);
            operations.Add(button);
            panel.Children.Add(button);
        }
    }

    internal void SetBusy(bool busy)
    {
        foreach (var button in operations) { button.IsEnabled = !busy; }
        Choices.IsEnabled = !busy;
        Targets.IsEnabled = !busy;
        Request.IsEnabled = !busy;
        LiteralInputs.IsEnabled = !busy;
        Confirm.IsEnabled = !busy && !string.IsNullOrEmpty(Confirmation.Text);
    }

    internal void ClearReview()
    {
        Instructions.Text = string.Empty;
        Confirmation.Text = string.Empty;
        Targets.ItemsSource = null;
        Confirm.IsEnabled = false;
        LiteralInputs.Clear();
    }

    internal void Clear()
    {
        ClearReview();
        Choices.ItemsSource = null;
        Request.Text = string.Empty;
        Status.Text = string.Empty;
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
        Clear();
        Closed?.Invoke(this, EventArgs.Empty);
        if (Owner is ResponseWindow primary) { primary.RemoveNativeReview(this); }
        else if (Owner is NamedSkillInvocationWindow) { Owner.Close(); }
    }

    private static TextBox ReadOnly(string name, double height)
    {
        var box = new TextBox
        {
            IsReadOnly = true, AcceptsReturn = true, IsUndoEnabled = false, Height = height,
            TextWrapping = TextWrapping.Wrap, ContextMenu = null, ContextFlyout = null,
        };
        AutomationProperties.SetName(box, name);
        return box;
    }
}

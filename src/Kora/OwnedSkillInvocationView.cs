using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Kora;

internal sealed class OwnedSkillInvocationView : UserControl, IDisposable
{
    internal Window Owner { get; }
    private readonly NativeViewLifetime lifetime;
    private bool disposed;
    internal Func<bool> CapturePresentation() => lifetime.Capture();
    internal event EventHandler? Closed;
    internal event EventHandler? PresentationLost;
    internal ReviewContentsLink ContentsLink { get; } = new();
    internal TextBox Instructions { get; } = ReadOnly("Complete exact saved owned skill package", 200);
    internal TextBox Request { get; } = new() { AcceptsReturn = true, IsUndoEnabled = false, MinHeight = 44, MaxHeight = 100 };
    internal TextBox Address { get; } = new() { IsUndoEnabled = false };
    internal ComboBox Targets { get; } = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    internal TextBox Confirmation { get; } = ReadOnly("Complete serialized local context preview", 200);
    internal TextBlock Status { get; } = new() { TextWrapping = TextWrapping.Wrap };
    internal Button Confirm { get; } = new() { Content = "Confirm exact invocation once", IsEnabled = false };
    internal PrivateLiteralInputControls LiteralInputs { get; } = new();

    internal OwnedSkillInvocationView(Window owner, Action<string> run, Func<bool> admitted, bool toolMode = false)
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
        var panel = new StackPanel { Margin = new(16), Spacing = 8 };
        panel.Children.Add(new TextBlock
        {
            Text = "Kora-owned private package with complete untrusted guidance. On-device only. "
                + (toolMode ? "At most one host WebPageGet call to one explicit URL, with separate approval for that action. " : "No tools. ")
                + "Only explicitly declared v5 Markdown components may be read, after separate read consent. No scripts, hooks, MCP, nested agents or online transfer. "
                + "Saving never runs the skill. Separately enable this exact version for one temporary use, expiring two minutes after review. "
                + "Closing, edits after preparation, source changes or permission changes invalidate that use. Nothing is repeated automatically.",
            TextWrapping = TextWrapping.Wrap,
        });
        panel.Children.Add(Instructions);
        panel.Children.Add(ContentsLink.Button);
        Add("Authorize only the exact declared owned Markdown reads", "read-references");
        panel.Children.Add(LiteralInputs);
        Add("Enable exact reviewed revision once", "enable");
        Add("Refresh existing Active conversations", "targets");
        Add("Next conversation page", "next-targets");
        AutomationProperties.SetName(Targets, "Exact current Active target conversation");
        panel.Children.Add(Targets);
        if (toolMode) { Add("Review exact target and tool revision", "review-tool"); }
        panel.Children.Add(new TextBlock { Text = "Original request, retained unchanged in the selected conversation" });
        AutomationProperties.SetName(Request, "Unchanged original request");
        panel.Children.Add(Request);
        panel.Children.Add(new TextBlock
        {
            Text = "For owned v3 guidance, Preview asks one private question per missing required literal input. "
                + "Answers only fill data. Review the complete expansion before the separate exact invocation confirmation. "
                + "Existing values are preserved; changing any field during questions retires the collection.",
            TextWrapping = TextWrapping.Wrap,
        });
        if (toolMode)
        {
            panel.Children.Add(new TextBlock { Text = "One explicit public HTTP or HTTPS URL; never model-selected" });
            AutomationProperties.SetName(Address, "Exact user-selected WebPageGet destination");
            panel.Children.Add(Address);
        }
        Add("Preview complete local invocation", "review-use");
        panel.Children.Add(new TextBlock
        {
            Text = "The preview includes all serialized input. Host request/evidence correlation IDs are freshly stamped on admission; "
                + "policy, original request and every complete evidence file are unchanged. Nothing is truncated.",
            TextWrapping = TextWrapping.Wrap,
        });
        panel.Children.Add(Confirmation);
        panel.Children.Add(Confirm);
        Confirm.Click += (_, _) => run("invoke");
        Add("Cancel and close use", "close-use");
        panel.Children.Add(Status);
        Content = new ScrollViewer { Content = panel };

        void Add(string label, string action)
        {
            var button = new Button { Content = label };
            button.Click += (_, _) => run(action);
            panel.Children.Add(button);
        }
    }

    internal void Clear()
    {
        Instructions.Text = string.Empty;
        Request.Text = string.Empty;
        Address.Text = string.Empty;
        Confirmation.Text = string.Empty;
        Targets.ItemsSource = null;
        Status.Text = string.Empty;
        Confirm.IsEnabled = false;
        LiteralInputs.Clear();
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
        else if (Owner is OwnedSkillInvocationWindow) { Owner.Close(); }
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

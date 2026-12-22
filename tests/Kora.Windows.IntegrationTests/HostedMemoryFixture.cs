using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Core.Commands;
using Kora.NativeUxFixture;

namespace Kora.Windows.IntegrationTests;

internal sealed class HostedMemoryFixture : IAsyncDisposable
{
    private NativeUxFixtureSession? native;

    internal ResponseWindow Shell { get; private set; } = null!;
    internal SessionsPresentationOwner Presentation { get; private set; } = null!;
    internal SessionInteractionView Chat => Shell.SessionView;

    internal async Task OpenMemoryChatAsync(SessionsViewModel model)
    {
        native = new NativeUxFixtureSession(Path.GetFullPath("."), silentCaption: true);
        await native.InitializeAsync();
        Presentation = new SessionsPresentationOwner(model);
        Shell = new ResponseWindow(native.Main);
        Shell.AttachSessions(model, Presentation, static () => { });
        Shell.ShowSessions(expanded: true);
        LayoutMemoryShell();
    }

    internal void LayoutMemoryShell()
    {
        Shell.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    internal async Task<ChatMemoryView> OpenSavedMemoryPanelAsync(bool account = false)
    {
        await SessionsConversationTests.OpenMemoryChatMenuAsync(Chat);
        LayoutMemoryShell();
        var panel = (ChatMemoryView)Chat.FindControl<ContentControl>("ChatMemoryHost")!.Content!;
        if (account) { await ClickHostedMemoryAsync(panel, "AccountMemories"); }
        return panel;
    }

    internal ChatMemoryView CurrentMemoryPanel()
    {
        LayoutMemoryShell();
        var panel = Chat.FindControl<ContentControl>("ChatMemoryHost")!.Content.Should().BeOfType<ChatMemoryView>().Subject;
        TopLevel.GetTopLevel(panel).Should().BeSameAs(Shell, "the hosted memory view must be the attached Chat surface");
        panel.DataContext.Should().NotBeNull("a retired memory view has no data");
        return panel;
    }

    internal async Task OpenSavedMemoryAnswerReviewAsync(ChatMemoryView panel, MemorySummary source, string question)
    {
        await ClickHostedMemoryAsync(panel, "ReadMemory", source);
        var input = panel.FindControl<StackPanel>("Question")!.GetVisualDescendants().OfType<TextBox>()
            .Single(field => !field.IsReadOnly);
        input.IsEffectivelyVisible.Should().BeTrue();
        input.IsEffectivelyEnabled.Should().BeTrue();
        input.Text = question;
        await ClickHostedMemoryAsync(panel, "ReviewQuestion");
    }

    internal Task ClickHostedMemoryAsync(ChatMemoryView panel, string name, MemorySummary? source = null)
    {
        var button = FindHostedMemoryButton(panel, name, source);
        button.IsEffectivelyVisible.Should().BeTrue(name);
        button.IsEffectivelyEnabled.Should().BeTrue(name);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        return panel.Operation;
    }

    internal async Task PressHostedMemoryAsync(ChatMemoryView panel, string name, MemorySummary? source = null)
    {
        var button = FindHostedMemoryButton(panel, name, source);
        button.IsEffectivelyVisible.Should().BeTrue(name);
        button.IsEffectivelyEnabled.Should().BeTrue(name);
        button.BringIntoView();
        button.Focus().Should().BeTrue(name);
        Shell.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
        await panel.Operation;
        LayoutMemoryShell();
    }

    internal Button FindHostedMemoryButton(Control view, string name, object? source = null)
    {
        LayoutMemoryShell();
        return (source is null ? view.FindControl<Button>(name) : null) ?? view.GetVisualDescendants().OfType<Button>().Single(button =>
            string.Equals(button.Name, name, StringComparison.Ordinal)
            && (source is null || ReferenceEquals(button.DataContext, source)));
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (Shell is not null) { Shell.Close(); }
            if (Presentation is not null) { await Presentation.CloseOperation; }
        }
        finally
        {
            if (native is not null) { await native.DisposeAsync(); }
        }
    }
}

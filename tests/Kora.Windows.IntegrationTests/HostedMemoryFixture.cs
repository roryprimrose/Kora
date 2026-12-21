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
    private SessionsViewModel? memoryModel;
    private SessionsManagementView? hostedManagement;

    internal ResponseWindow Shell { get; private set; } = null!;
    internal SessionsPresentationOwner Presentation { get; private set; } = null!;
    internal SessionInteractionView Chat => Shell.SessionView;

    internal async Task OpenMemoryChatAsync(SessionsViewModel model)
    {
        native = new NativeUxFixtureSession(Path.GetFullPath("."), silentCaption: true);
        await native.InitializeAsync();
        memoryModel = model;
        Presentation = new SessionsPresentationOwner(model);
        Shell = new ResponseWindow(native.Main);
        Shell.AttachSessions(model, Presentation, ShowHostedManagement);
        Shell.ShowSessions(expanded: true);
        LayoutMemoryShell();
    }

    internal SessionsManagementView OpenHostedManagementFromChat()
    {
        var manage = Chat.FindControl<Button>("ManageSessions")!;
        manage.IsEffectivelyVisible.Should().BeTrue();
        manage.IsEffectivelyEnabled.Should().BeTrue();
        manage.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        LayoutMemoryShell();
        Shell.ActiveActivity.Should().Be(WorkbenchActivity.SessionManagement);
        hostedManagement.Should().NotBeNull();
        hostedManagement!.GetVisualAncestors().Should().Contain(Shell);
        return hostedManagement;
    }

    // Mirrors SessionsWindowController.Open: the management view is the same production view hosted in the workbench.
    private void ShowHostedManagement()
    {
        if (hostedManagement is null)
        {
            hostedManagement = new SessionsManagementView(memoryModel!, Presentation, Shell);
            Shell.BindSessionManagement(hostedManagement);
        }
        Shell.ShowHostedView(WorkbenchActivity.SessionManagement, hostedManagement);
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
            if (hostedManagement is not null)
            {
                Shell?.BindSessionManagement(null);
                hostedManagement.Dispose();
            }
        }
        finally
        {
            if (native is not null) { await native.DisposeAsync(); }
        }
    }
}

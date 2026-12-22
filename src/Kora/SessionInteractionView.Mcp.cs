using Avalonia.Controls;
using Kora.Core.Mcp;

namespace Kora;

internal sealed partial class SessionInteractionView
{
    private Func<bool>? toolsSource;

    private void BindTools()
    {
        McpPanel.DataContext = null;
        PresentationChanged += (_, _) => CheckToolsPresentation();
        McpServer.SelectionChanged += (_, _) => McpAction.SelectedIndex = -1;
        McpAccount.SelectionChanged += (_, _) => McpAction.SelectedIndex = -1;
        NativeSessionGesture.Bind(ToolsButton, () =>
        {
            var current = CaptureChatSource();
            var previous = toolsSource;
            return () =>
            {
                if (!current() || !ReferenceEquals(previous, toolsSource) || !IsConversationPresented
                    || observedModel is not { CanCompose: true } model) { return Task.CompletedTask; }
                if (previous is not null) { CloseTools(); return Task.CompletedTask; }
                toolsSource = current;
                McpPanel.DataContext = model;
                McpPanel.IsVisible = true;
                return Operation = OpenToolsAsync(model, current);
            };
        });
        NativeSessionGesture.Bind(CloseMcp, () => CaptureToolAction(CloseMcp));
        NativeSessionGesture.Bind(LoadMcpAccounts, () => CaptureToolAction(LoadMcpAccounts));
        NativeSessionGesture.Bind(ContinueMcp, () => CaptureToolAction(ContinueMcp));
        NativeSessionGesture.Bind(CancelMcp, () =>
        {
            var current = CaptureChatSource();
            var selection = observedModel?.CaptureMcpSelection();
            return () => current() && selection?.Invoke() == true && observedModel is { IsMcpActive: true } model
                ? CancellationOperation = model.CancelMcpConversationAsync() : Task.CompletedTask;
        });
    }

    private async Task OpenToolsAsync(SessionsViewModel model, Func<bool> current)
    {
        await model.ReadMcpOptionsAsync(includeAccounts: false);
        if (!ReferenceEquals(current, toolsSource) || !current()) { return; }
        Control first = model.McpServers.Count == 0 ? CloseMcp : McpServer;
        first.BringIntoView();
        first.Focus();
    }

    private Func<Task> CaptureToolAction(Button button)
    {
        var source = toolsSource;
        var selection = observedModel?.CaptureMcpSelection();
        var action = McpAction.SelectedItem;
        bool Current() => ReferenceEquals(source, toolsSource) && source?.Invoke() == true;
        return () =>
        {
            if (!Current() || selection?.Invoke() != true || !button.IsEffectivelyVisible || !button.IsEffectivelyEnabled
                || observedModel is not { IsMcpActive: false } model) { return Task.CompletedTask; }
            if (button == CloseMcp)
            {
                CloseTools();
                ToolsButton.Focus();
                return Task.CompletedTask;
            }
            if (!model.CanCompose) { return Task.CompletedTask; }
            if (button == LoadMcpAccounts) { return Operation = model.ReadSelectedMcpAccountsAsync(); }
            if (!model.CanChooseMcpAction || !ReferenceEquals(action, McpAction.SelectedItem)) { return Task.CompletedTask; }
            if (action == InvokeMcp) { return Operation = model.InvokeSelectedMcpAsync(admitted: Current); }
            if (action == ManageMcpCapabilities) { return Operation = model.ManageMcpCapabilitiesAsync(admitted: Current); }
            var kind = action == ReadMcpResource ? McpCapabilityKind.Resource
                : action == ReadMcpTemplate ? McpCapabilityKind.ResourceTemplate
                : action == PreviewMcpPrompt ? McpCapabilityKind.Prompt : (McpCapabilityKind?)null;
            return kind is { } selected ? Operation = model.UseMcpContentAsync(selected, useModel: false, admitted: Current)
                : Task.CompletedTask;
        };
    }

    private void CheckToolsPresentation()
    {
        if (toolsSource is { } current && (!current() || !IsConversationPresented)) { CloseTools(); }
    }

    private void CloseTools()
    {
        if (toolsSource is null) { return; }
        toolsSource = null;
        McpPanel.IsVisible = false;
        McpAction.SelectedIndex = -1;
        if (McpPanel.DataContext is SessionsViewModel model)
        {
            model.RetireMcpOptions();
            if (model.IsMcpActive) { CancellationOperation = model.CancelMcpConversationAsync(); }
        }
        McpPanel.DataContext = null;
    }
}

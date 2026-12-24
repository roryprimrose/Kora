using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;

using Kora.Application.Configuration;
using Kora.Application.Interaction;
using Kora.Core.Customizations;
using Kora.Core.Mcp;

namespace Kora;

public sealed partial class ExactGrantsView
{
    private readonly Dictionary<PermissionGrantRow, string> routeLabels = new(ReferenceEqualityComparer.Instance);
    private CancellationTokenSource? readingRoutes;
    internal ArtifactUsePreferences? UsePreferences { get; init; }
    internal McpCapabilityPreferences? Capabilities { get; init; }
    internal PermissionComponent.Link? ComponentLink { get; init; }
    internal Task RouteOperation { get; private set; } = Task.CompletedTask;

    private void OnRoutePresentationChanged(object? sender, EventArgs args)
    {
        RetireRoutes();
        if (!IsNativePresented) { return; }
        if (Capabilities is not null) { Capabilities.Changed += OnUseChanged; }
        else if (UsePreferences is not null) { UsePreferences.Changed += OnUseChanged; }
        RefreshRoutes();
    }

    private void RetireRoutes()
    {
        if (Capabilities is not null) { Capabilities.Changed -= OnUseChanged; }
        else if (UsePreferences is not null) { UsePreferences.Changed -= OnUseChanged; }
        readingRoutes?.Cancel();
        routeLabels.Clear();
    }

    private void OnUseChanged(object? sender, EventArgs args) => Dispatcher.UIThread.Post(RefreshRoutes);

    private void RefreshRoutes()
    {
        readingRoutes?.Cancel();
        routeLabels.Clear();
        if (disposed || !IsNativePresented || observed is not { } model
            || UsePreferences is null && Capabilities is null && ComponentLink is null) { return; }
        ShowRouteLabels();
        RouteOperation = ReadRoutesAsync(model);
    }

    private async Task ReadRoutesAsync(ExactGrantsViewModel model)
    {
        using var reading = new CancellationTokenSource();
        readingRoutes = reading;
        var presented = lifetime.Capture();
        try
        {
            foreach (var row in model.PermissionRows)
            {
                if (row.Grant is not ExactOperationPermissionGrant exact) { continue; }
                var current = model.CapturePermissionAccess(row);
                bool Admitted() => !reading.IsCancellationRequested && presented() && current();
                if (!Admitted()) { return; }
                var binding = exact.Inspection.Grant.ApprovedProposal.Binding;
                string? skill = null;
                string? server = null;
                string? tool = null;
                CustomizationScope? scope = null;
                string? status = null;
                try
                {
                    switch (PermissionComponent.For(row))
                    {
                        case PermissionComponent.Skill:
                            skill = PermissionComponent.MatchingSkill(binding)?.Manifest.Id;
                            if (skill is not null && UsePreferences?.IsDisabled(skill) == true)
                            { status = "Skill off in Components"; }
                            break;
                        case PermissionComponent.Tool { ToolId: { } id } when KoraMcpCatalog.ToolIds.Contains(id, StringComparer.Ordinal):
                            server = KoraMcpCatalog.ServerId;
                            tool = id;
                            if (Capabilities?.IsToolEnabled(server, tool) == false)
                            { status = "Kora tool off in Components"; }
                            break;
                        case PermissionComponent.Server when Configuration is not null:
                            var match = await Configuration.InspectMatchingConfigurationAsync(binding, Admitted, reading.Token);
                            if (!Admitted()) { return; }
                            server = match?.VerifiedServerId;
                            scope = match?.Scope;
                            if (server is not null && Capabilities?.IsServerEnabled(server) == false)
                            { status = "MCP server off in Components"; }
                            break;
                    }
                    if (ComponentLink?.Matches(skill, server, tool, scope) == true)
                    {
                        var label = skill is not null ? "Selected skill" : ComponentLink.ToolId is not null ? "Selected tool" : "Selected server";
                        status = status is null ? label : label + " · " + status;
                    }
                }
                catch (Exception error) when (error is IOException or InvalidDataException or InvalidOperationException
                    or ArgumentException or UnauthorizedAccessException or NotSupportedException)
                { status = "Component status unknown. Check Components."; }
                if (!Admitted()) { return; }
                if (status is not null) { routeLabels[row] = status; }
            }
            ShowRouteLabels();
        }
        catch (OperationCanceledException) when (reading.IsCancellationRequested) { }
        finally
        {
            if (ReferenceEquals(readingRoutes, reading)) { readingRoutes = null; }
        }
    }

    private void ShowRouteLabels()
    {
        foreach (var label in PermissionSections.GetVisualDescendants().OfType<TextBlock>()
            .Where(text => text.Classes.Contains("permission-route")))
        { OnRouteChanged(label, EventArgs.Empty); }
    }

    private void OnRouteChanged(object? sender, EventArgs args)
    {
        if (sender is not TextBlock label) { return; }
        label.Text = label.DataContext is PermissionGrantRow row ? routeLabels.GetValueOrDefault(row) : null;
        label.IsVisible = label.Text is not null;
    }
}

using System.Collections.Immutable;

using Avalonia.Threading;

using Kora.Application.Configuration;
using Kora.Application.Mcp;
using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Mcp;

namespace Kora;

internal sealed partial class CustomizationWindowController
{
    private readonly Dictionary<string, McpCapabilityInventory> externalInventories = new(StringComparer.Ordinal);
    private readonly Dictionary<string, McpDisplayedServer> displayedServers = new(StringComparer.Ordinal);
    private long capabilityPresentationRevision;
    private bool publishingCapabilities;
    private McpDisplayedServer? requestedServer;

    internal void ObserveMcpCapabilities(McpCapabilityInventory inventory)
    {
        if (!Dispatcher.UIThread.CheckAccess())
        { Dispatcher.UIThread.Post(() => ObserveMcpCapabilities(inventory)); return; }
        if (!Eligible() || mcpConfiguration is null) { return; }
        externalInventories[inventory.ServerId] = inventory;
        displayedServers.TryGetValue(inventory.ServerId, out var previous);
        var observed = McpDisplayedServer.FromInventory(inventory,
            mcpConfiguration.IsServerSelected(inventory.ServerId), previous?.IsEffective ?? true);
        displayedServers[inventory.ServerId] = previous is not null && previous.SourceRevision == observed.SourceRevision
            ? observed with { AccessStatus = previous.AccessStatus, UnavailableReason = previous.UnavailableReason } : observed;
        Interlocked.Increment(ref capabilityPresentationRevision);
        CancelMcpAccess();
        RenderSources();
    }

    private void RefreshCapabilityMetadata()
    {
        if (mcpConfiguration is null) { return; }
        var selection = mcpConfiguration.ReadCapabilitySelection();
        var servers = mcpConfiguration.LoadCapabilities();
        displayedServers.Clear();
        foreach (var server in servers)
        {
            var access = server.IsHttps ? mcpConversation?.ReadMcpAccess(server.Id) : null;
            if (server.IsBuiltIn)
            {
                displayedServers.Add(server.Id, new(new(server.Id, server.Name,
                    mcpConfiguration.ReadBuiltInTools().ToImmutableArray(), selection, new(true, false, false),
                    mcpConfiguration.IsServerSelected(server.Id)), server.Source, "Built-in", server.IsIncluded));
            }
            else if (externalInventories.TryGetValue(server.Id, out var inventory)
                && inventory.Source.SourceControlRevision == mcpConfiguration.SourceControlRevision(server.Id)
                && inventory.Consumed == 0 && inventory.ExpiresAt > TimeProvider.System.GetUtcNow())
            {
                displayedServers.Add(server.Id, McpDisplayedServer.FromInventory(inventory,
                    mcpConfiguration.IsServerSelected(server.Id), server.IsIncluded) with { AccessStatus = access });
            }
            else
            {
                externalInventories.Remove(server.Id);
                var ambiguous = servers.Count(other => string.Equals(server.Name, other.Name, StringComparison.Ordinal)
                    && string.Equals(server.Source, other.Source, StringComparison.OrdinalIgnoreCase)) > 1;
                displayedServers.Add(server.Id, new(new(server.Id, server.Name + " (" + server.Source + ")",
                    [], selection, new(false, false, false), mcpConfiguration.IsServerSelected(server.Id), HasInventory: false),
                    server.Source, "External", server.IsIncluded,
                    ambiguous ? "Two servers have this name and file name. Give them distinct names and refresh." : null)
                    { SourceRevision = mcpConfiguration.SourceControlRevision(server.Id), AccessStatus = access });
            }
        }
        foreach (var id in externalInventories.Keys.Where(id => !displayedServers.ContainsKey(id)).ToArray())
        { externalInventories.Remove(id); }
        Interlocked.Increment(ref capabilityPresentationRevision);
    }

    private async Task ManageCapabilities(Func<bool> current, CancellationToken token)
    {
        var requested = requestedServer;
        var serverId = requested?.View.ServerId ?? window?.SelectedCapability?.ServerId;
        if (window is null || serverId is null || mcpConfiguration is null || mcpSettings is null
            || !displayedServers.TryGetValue(serverId, out var displayed)
            || requested is not null && !ReferenceEquals(requested, displayed) || displayed.UnavailableReason is not null)
        { throw new InvalidOperationException("Select an exact admitted MCP capability row before managing its server."); }
        var revision = capabilityPresentationRevision;
        var sourceRevision = mcpConfiguration.CaptureCapabilityRevision(serverId);
        var origin = HostActivity.RequireCurrent().Request.Origin;
        bool Current() => current() && revision == capabilityPresentationRevision;
        var change = await McpCapabilityManagerWindow.ShowAsync(window.Owner, main, displayed.View, Current, token,
            window.Search.Text, window.SelectedCapabilityCategory);
        RequireCurrent(Current, token);
        if (change is null) { return; }
        if (change.Answer is { } answer && (!answer.Accepted || !answer.IsCurrent()))
        { throw new InvalidOperationException("The MCP capability answer is no longer current. Nothing was saved."); }
        if (!string.Equals(sourceRevision, mcpConfiguration.CaptureCapabilityRevision(serverId), StringComparison.Ordinal))
        { throw new InvalidOperationException("MCP preferences changed during review. Refresh before another proposal."); }
        publishingCapabilities = true;
        try
        {
            if (!displayed.View.HasInventory)
            {
                // Server inclusion alone needs current registered metadata, never a discovery or a capability edit.
                var registered = mcpConfiguration.Load();
                if (displayed.SourceRevision != mcpConfiguration.SourceControlRevision(serverId)
                    || !ReferenceEquals(change.Selection, displayed.View.Selection)
                    || !registered.Any(item => string.Equals(item.Id, serverId, StringComparison.Ordinal)))
                { throw new InvalidOperationException("The registered server changed during review."); }
                RequireCurrent(Current, token);
                using var commit = change.Answer?.BeginCommit();
                mcpSettings.SetMcpServerIncluded(serverId, change.ServerIncluded,
                    (change.Answer?.CommitOrigin(origin) ?? origin) == RequestOrigin.ActivatedVoice
                        ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.LocalUser);
                commit?.Complete(HostOperationOutcome.Completed);
            }
            else if (!string.Equals(serverId, KoraMcpCatalog.ServerId, StringComparison.Ordinal))
            {
                if (!externalInventories.TryGetValue(serverId, out var inventory) || mcpConversation is null)
                { throw new InvalidOperationException("External MCP metadata needs a fresh explicit Session discovery."); }
                await mcpConversation.SaveMcpCapabilitiesAsync(inventory, change.Selection, change.ServerIncluded, Current, token, change.Answer);
            }
            else
            {
                RequireCurrent(Current, token);
                using var commit = change.Answer?.BeginCommit();
                mcpSettings.SetMcpCapabilities(serverId, change.ServerIncluded, change.Selection,
                    displayed.View.Selection.Fingerprint(serverId),
                    (change.Answer?.CommitOrigin(origin) ?? origin) == RequestOrigin.ActivatedVoice
                        ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.LocalUser);
                commit?.Complete(HostOperationOutcome.Completed);
            }
        }
        finally { publishingCapabilities = false; }
        RequireCurrent(current, token);
        RefreshCapabilityMetadata();
        RenderSources();
        window.Status.Text = "MCP choices saved and verified. Permissions are unchanged.";
    }

    private void ReviewServer(McpDisplayedServer server)
    {
        requestedServer = server;
        try { Start("Mcp capabilities"); }
        finally { requestedServer = null; }
    }

    private void RetireCapabilityMetadata(object? sender, EventArgs args)
    {
        Interlocked.Increment(ref capabilityPresentationRevision);
        if (publishingCapabilities) { return; }
        Dispatcher.UIThread.Post(ClearCapabilityMetadata);
    }

    private void ClearCapabilityMetadata()
    {
        CancelMcpAccess();
        externalInventories.Clear();
        displayedServers.Clear();
        RenderSources();
    }
}
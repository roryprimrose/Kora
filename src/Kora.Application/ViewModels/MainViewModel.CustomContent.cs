using Kora.Application.Definitions;
using Kora.Application.Diagnostics;
using Kora.Application.Infrastructure;
using Kora.Core.Configuration;
using Kora.Core.Customizations;

namespace Kora.Application.ViewModels;

// Settings > Custom content lists every item found in its locations, grouped like the Customizations window,
// each with a switch. Turning one off excludes it from use; turning it on allows its current revision.
public sealed partial class MainViewModel
{
    private ICustomContentControl? customContent;
    private IReadOnlyList<CustomizationSource> customContentSources = [];
    private IReadOnlyList<CustomContentGroup> customContentGroups = [];
    private string? customContentStatus;
    private long customContentRefreshRevision;

    public Task CustomContentUpdate { get; private set; } = Task.CompletedTask;

    public IReadOnlyList<CustomContentGroup> CustomContentGroups
    {
        get => customContentGroups;
        private set => SetProperty(ref customContentGroups, value);
    }

    public string? CustomContentStatus
    {
        get => customContentStatus;
        private set => SetProperty(ref customContentStatus, value);
    }

    public void BindCustomContent(ICustomContentControl control)
    {
        ArgumentNullException.ThrowIfNull(control);
        if (customContent is not null) { throw new InvalidOperationException("Custom content already has an owner."); }
        customContent = control;
        control.Changed += OnCustomContentChanged;
        RebuildCustomContentGroups();
    }

    // A use change updates the switches from the last listing; listing again reads the locations.
    private void OnCustomContentChanged(object? sender, EventArgs args) => uiDispatcher.Post(RebuildCustomContentGroups);

    private void RefreshCustomContent() => CustomContentUpdate = RefreshCustomContentAsync();

    private async Task RefreshCustomContentAsync()
    {
        if (customContent is not { } control || disposed) { RebuildCustomContentGroups(); return; }
        var revision = Interlocked.Increment(ref customContentRefreshRevision);
        IReadOnlyList<CustomizationSource> sources;
        string? status = null;
        try { sources = await control.List(() => !disposed, CancellationToken.None); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or InvalidDataException or InvalidOperationException)
        {
            ApplicationLog.Error(logger, exception, "Listing custom content");
            sources = [];
            status = "Custom content couldn’t be read. " + exception.Message;
        }
        if (revision != Interlocked.Read(ref customContentRefreshRevision)) { return; }
        customContentSources = sources;
        CustomContentStatus = status;
        RebuildCustomContentGroups();
    }

    private void RebuildCustomContentGroups()
    {
        if (IsMcpConfigurationSelected)
        {
            CustomContentGroup Servers(string label, bool builtIn) => new(label, McpServers
                .Where(server => server.IsBuiltIn == builtIn)
                .Select(server => new CustomContentItem(server.Name, server.Source, server.IsIncluded, null,
                    CreateSettingCommand(() => SetMcpServerIncludedAsync(server.Id, true)),
                    CreateSettingCommand(() => SetMcpServerIncludedAsync(server.Id, false))))
                .ToArray());
            CustomContentGroups = [Servers(ScopeLabel(CustomizationScope.BuiltIn), true), Servers(ScopeLabel(CustomizationScope.User), false)];
            return;
        }
        var kind = SelectedArtifactDirectoryKind switch
        {
            ArtifactSourceKind.Skill => CustomizationKind.Skill,
            ArtifactSourceKind.Instruction => CustomizationKind.Instruction,
            ArtifactSourceKind.Prompt => CustomizationKind.Prompt,
            _ => CustomizationKind.Agent,
        };
        CustomContentGroups = Enum.GetValues<CustomizationScope>().Select(scope => new CustomContentGroup(ScopeLabel(scope),
            customContentSources.Where(source => source.Kind == kind && source.Scope == scope)
                .Select(source => new CustomContentItem(source.Name, source.Location, !customContent!.IsDisabled(source),
                    source.UnavailableReason,
                    CreateSettingCommand(() => SetCustomContentEnabledAsync(source, true)),
                    CreateSettingCommand(() => SetCustomContentEnabledAsync(source, false))))
                .ToArray())).ToArray();
    }

    private static string ScopeLabel(CustomizationScope scope) => scope == CustomizationScope.BuiltIn ? "Built-in" : scope.ToString();

    private async Task SetCustomContentEnabledAsync(CustomizationSource source, bool enabled)
    {
        try { await customContent!.SetDisabled(source, !enabled, () => !disposed, CancellationToken.None); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or InvalidDataException or InvalidOperationException)
        {
            ApplicationLog.Error(logger, exception, "Changing custom content use");
            ShowFailure($"{source.Name} wasn’t changed.", exception.Message);
        }
        await RefreshCustomContentAsync();
    }
}

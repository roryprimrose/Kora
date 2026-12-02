using Kora.Application.Configuration;
using Kora.Application.Diagnostics;
using Kora.Application.Infrastructure;
using Kora.Core;
using Kora.Core.Artifacts;
using Kora.Core.Configuration;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private readonly ArtifactDirectoryConfigurationService? artifactDirectoryConfiguration;
    private readonly McpServerConfigurationService? mcpServerConfiguration;
    private IReadOnlyList<string> additionalArtifactDirectories = [];
    private IReadOnlyList<McpServerConfigurationSummary> mcpServers = [];
    private string artifactDirectoryInput = string.Empty;
    private string? editingArtifactDirectory;
    private bool isAddingArtifactDirectory;
    private string? artifactDirectoryInputError;
    private IReadOnlyList<ArtifactSourceRow> artifactSourceRows = [];
    private ArtifactSourceKind selectedArtifactDirectoryKind = ArtifactSourceKind.Skill;
    private bool artifactDirectoryControlActive;
    private long? artifactReloadFailureResponseRevision;
    public Task ArtifactChangeUpdate { get; private set; } = Task.CompletedTask;

    private void OnArtifactCatalogueChanged(object? sender, EventArgs args) =>
        uiDispatcher.Post(() => new AsyncCommand(() => ArtifactChangeUpdate = ApplyArtifactCatalogueChangeAsync(),
            HandleCommandException).Execute(null));

    private void OnArtifactCatalogueReloadFailed(
        object? sender,
        ArtifactCatalogueReloadFailedEventArgs args) =>
        uiDispatcher.Post(() =>
        {
            if (disposed || !artifactCatalogue.IsReloadUnavailable) { return; }
            PresentResponse(AssistantState.Failure,
                "Artifact changes could not be loaded.",
                "File-backed definitions are withheld until a successful reload and any required exact revision review. "
                + "Historical entries are not current sources; built-in definitions remain separate.",
                sourceAssigned: () => artifactReloadFailureResponseRevision = Interlocked.Read(ref ordinaryResponseRevision));
        });

    private void OnMcpServerConfigurationChanged(object? sender, EventArgs args) =>
        uiDispatcher.Post(() => RefreshArtifactDirectories(publishConfigurationChange: false));

    private Task ApplyArtifactCatalogueChangeAsync()
    {
        if (disposed) { return Task.CompletedTask; }
        RefreshArtifactCommandOptions();
        if (!artifactCatalogue.IsReloadUnavailable && artifactReloadFailureResponseRevision is { } revision)
        {
            artifactReloadFailureResponseRevision = null;
            if (revision == Interlocked.Read(ref ordinaryResponseRevision))
            {
                PresentResponse(AssistantState.Information, "Artifact sources reloaded.",
                    "The definition catalogue was reloaded. Any required exact revision review is still needed before use.",
                    requestWindow: false, refreshOutput: false, sourceAssigned: () => forceVisualResponse = true);
            }
        }
        return Task.CompletedTask;
    }

    public AsyncCommand RefreshArtifactDirectoriesCommand { get; }
    public AsyncCommand BeginAddArtifactDirectoryCommand { get; }
    public AsyncCommand SaveArtifactDirectoryCommand { get; }
    public AsyncCommand CancelArtifactDirectoryEditCommand { get; }
    public IReadOnlyList<SettingChoice<ArtifactSourceKind>> ArtifactDirectoryKinds { get; } =
    [
        new(ArtifactSourceKind.Skill, "Skill"),
        new(ArtifactSourceKind.Instruction, "Instruction"),
        new(ArtifactSourceKind.Prompt, "Prompt"),
        new(ArtifactSourceKind.Agent, "Agent"),
        new(ArtifactSourceKind.McpServerConfiguration, "External tools (MCP)"),
    ];

    public SettingChoice<ArtifactSourceKind> SelectedArtifactDirectoryKindChoice
    {
        get => ArtifactDirectoryKinds.Single(choice => choice.Value == SelectedArtifactDirectoryKind);
        set => SelectedArtifactDirectoryKind = value?.Value ?? SelectedArtifactDirectoryKind;
    }

    public ArtifactSourceKind SelectedArtifactDirectoryKind
    {
        get => selectedArtifactDirectoryKind;
        set
        {
            if (SetProperty(ref selectedArtifactDirectoryKind, value))
            {
                EndArtifactDirectoryEdit();
                OnPropertyChanged(nameof(SelectedArtifactDirectoryKindChoice));
                OnPropertyChanged(nameof(IsMcpConfigurationSelected));
                OnPropertyChanged(nameof(ArtifactPathKind));
                RefreshArtifactDirectories();
                RebuildCustomContentGroups();
            }
        }
    }

    public bool IsMcpConfigurationSelected =>
        SelectedArtifactDirectoryKind == ArtifactSourceKind.McpServerConfiguration;

    public string ArtifactPathKind => IsMcpConfigurationSelected ? "file" : "directory";

    public IReadOnlyList<McpServerConfigurationSummary> McpServers
    {
        get => mcpServers;
        private set
        {
            SetProperty(ref mcpServers, value);
            if (IsMcpConfigurationSelected) { RebuildCustomContentGroups(); }
        }
    }

    public IReadOnlyList<string> AdditionalArtifactDirectories
    {
        get => additionalArtifactDirectories;
        private set
        {
            SetProperty(ref additionalArtifactDirectories, value);
            RebuildArtifactSourceRows();
        }
    }

    public IReadOnlyList<ArtifactSourceRow> ArtifactSourceRows
    {
        get => artifactSourceRows;
        private set => SetProperty(ref artifactSourceRows, value);
    }

    public string ArtifactDirectoryInput
    {
        get => artifactDirectoryInput;
        set
        {
            if (SetProperty(ref artifactDirectoryInput, value))
            {
                ArtifactDirectoryInputError = null;
                SaveArtifactDirectoryCommand.NotifyCanExecuteChanged();
            }
        }
    }

    // A rejected path stays in the box with its reason so it can be fixed; nothing is saved until it is valid.
    public string? ArtifactDirectoryInputError
    {
        get => artifactDirectoryInputError;
        private set => SetProperty(ref artifactDirectoryInputError, value);
    }

    public bool IsAddingArtifactDirectory => isAddingArtifactDirectory;

    public bool IsArtifactDirectoryEditOpen => isAddingArtifactDirectory || editingArtifactDirectory is not null;

    public bool CanEditArtifactDirectories => CanChangeArtifactDirectories && !IsArtifactDirectoryEditOpen;

    public bool CanChangeArtifactDirectories =>
        artifactDirectoryConfiguration is not null
        && !disposed
        && IsCallMutationHostEligible
        && !artifactDirectoryControlActive
        && !IsResponseInteractionPending;

    public string ArtifactDirectoryStatus =>
        artifactDirectoryConfiguration is null
            ? "Artifact directory configuration is unavailable."
            : AdditionalArtifactDirectories.Count == 0
                    ? $"No {ArtifactKindNoun} {(IsMcpConfigurationSelected ? "files" : "directories")} are configured."
                    : $"{AdditionalArtifactDirectories.Count} {ArtifactKindNoun} {(AdditionalArtifactDirectories.Count == 1 ? ArtifactPathKind : IsMcpConfigurationSelected ? "files" : "directories")} configured.";

    private string ArtifactKindNoun => IsMcpConfigurationSelected
        ? "MCP configuration" : SelectedArtifactDirectoryKind.ToString().ToLowerInvariant();

    private Task RefreshArtifactDirectoriesAsync()
    {
        RefreshArtifactDirectories();
        return Task.CompletedTask;
    }

    private void RefreshArtifactDirectories(bool publishConfigurationChange = true)
    {
        if (artifactDirectoryConfiguration is null)
        {
            AdditionalArtifactDirectories = [];
            NotifyArtifactDirectoryControlChanged();
            return;
        }
        try
        {
            var settings = publishConfigurationChange
                ? artifactDirectoryConfiguration.Load()
                : artifactDirectoryConfiguration.ReadCurrent();
            AdditionalArtifactDirectories = settings.GetPaths(SelectedArtifactDirectoryKind);
            McpServers = mcpServerConfiguration?.Load() ?? [];
            if (editingArtifactDirectory is not null
                && !AdditionalArtifactDirectories.Contains(editingArtifactDirectory, StringComparer.OrdinalIgnoreCase))
            {
                EndArtifactDirectoryEdit();
            }
            NotifyArtifactDirectoryControlChanged();
            // Only a user's refresh or content-type change lists items again; outside changes keep the last listing.
            if (publishConfigurationChange) { RefreshCustomContent(); }
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidDataException
            or ArgumentException
            or NotSupportedException)
        {
            ApplicationLog.Error(logger, exception, "Reading additional artifact and MCP sources");
            ShowFailure("Artifact and MCP sources are unavailable.", exception.Message);
        }
    }

    private void RebuildArtifactSourceRows() =>
        ArtifactSourceRows = AdditionalArtifactDirectories.Select(path => new ArtifactSourceRow(path,
            string.Equals(path, editingArtifactDirectory, StringComparison.OrdinalIgnoreCase),
            CreateSettingCommand(() => BeginArtifactDirectoryEditAsync(path)),
            CreateSettingCommand(() => RemoveArtifactDirectoryAsync(path)),
            SaveArtifactDirectoryCommand, CancelArtifactDirectoryEditCommand)).ToArray();

    // A null path opens the new-source box; a path opens that row for editing. One edit is open at a time.
    private Task BeginArtifactDirectoryEditAsync(string? path)
    {
        if (!CanEditArtifactDirectories) { return Task.CompletedTask; }
        editingArtifactDirectory = path;
        isAddingArtifactDirectory = path is null;
        ArtifactDirectoryInput = path ?? string.Empty;
        ArtifactDirectoryInputError = null;
        NotifyArtifactDirectoryEditChanged();
        return Task.CompletedTask;
    }

    private void EndArtifactDirectoryEdit()
    {
        editingArtifactDirectory = null;
        isAddingArtifactDirectory = false;
        ArtifactDirectoryInput = string.Empty;
        ArtifactDirectoryInputError = null;
        NotifyArtifactDirectoryEditChanged();
    }

    private void NotifyArtifactDirectoryEditChanged()
    {
        OnPropertyChanged(nameof(IsAddingArtifactDirectory));
        OnPropertyChanged(nameof(IsArtifactDirectoryEditOpen));
        OnPropertyChanged(nameof(CanEditArtifactDirectories));
        BeginAddArtifactDirectoryCommand.NotifyCanExecuteChanged();
        SaveArtifactDirectoryCommand.NotifyCanExecuteChanged();
        RebuildArtifactSourceRows();
    }

    private Task SaveArtifactDirectoryAsync()
    {
        var kind = SelectedArtifactDirectoryKind;
        var input = ArtifactDirectoryInput;
        ChangeArtifactDirectory(editingArtifactDirectory is { } original
            ? () => artifactDirectoryConfiguration!.ReplacePath(kind, original, input)
            : () => artifactDirectoryConfiguration!.Add(kind, input), fromEditor: true);
        return Task.CompletedTask;
    }

    private Task RemoveArtifactDirectoryAsync(string path)
    {
        if (!IsArtifactDirectoryEditOpen)
        {
            var kind = SelectedArtifactDirectoryKind;
            ChangeArtifactDirectory(() => artifactDirectoryConfiguration!.Remove(kind, path), fromEditor: false);
        }
        return Task.CompletedTask;
    }

    private Task SetMcpServerIncludedAsync(string serverId, bool included)
    {
        if (!CanChangeArtifactDirectories)
        {
            return Task.CompletedTask;
        }
        try
        {
            artifactDirectoryConfiguration!.SetMcpServerIncluded(serverId, included);
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidDataException
            or InvalidOperationException
            or ArgumentException
            or NotSupportedException)
        {
            ApplicationLog.Error(logger, exception, "Changing MCP server inclusion");
            ShowFailure("MCP server inclusion was not changed.", exception.Message);
        }
        McpServers = mcpServerConfiguration?.Load() ?? [];
        return Task.CompletedTask;
    }

    private void ChangeArtifactDirectory(Func<ArtifactDirectorySettings> change, bool fromEditor)
    {
        if (!CanChangeArtifactDirectories)
        {
            return;
        }
        artifactDirectoryControlActive = true;
        NotifyArtifactDirectoryControlChanged();
        try
        {
            var settings = change();
            AdditionalArtifactDirectories = settings.GetPaths(SelectedArtifactDirectoryKind);
            EndArtifactDirectoryEdit();
            OnPropertyChanged(nameof(ArtifactDirectoryStatus));
            RefreshCustomContent();
        }
        catch (InvalidOperationException exception) when (fromEditor)
        {
            ArtifactDirectoryInputError = exception.Message;
        }
        catch (ArgumentException) when (fromEditor)
        {
            ArtifactDirectoryInputError = $"Enter the full path to a {ArtifactPathKind}, starting with a drive letter, such as C:\\.";
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidDataException
            or InvalidOperationException
            or ArgumentException
            or NotSupportedException)
        {
            ApplicationLog.Error(logger, exception, "Changing artifact and MCP sources");
            ShowFailure("Artifact and MCP sources were not changed.", exception.Message);
        }
        finally
        {
            artifactDirectoryControlActive = false;
            NotifyArtifactDirectoryControlChanged();
        }
    }

    private void NotifyArtifactDirectoryControlChanged()
    {
        OnPropertyChanged(nameof(CanChangeArtifactDirectories));
        OnPropertyChanged(nameof(ArtifactDirectoryStatus));
        OnPropertyChanged(nameof(CanEditArtifactDirectories));
        RefreshArtifactDirectoriesCommand.NotifyCanExecuteChanged();
        BeginAddArtifactDirectoryCommand.NotifyCanExecuteChanged();
        SaveArtifactDirectoryCommand.NotifyCanExecuteChanged();
    }
}

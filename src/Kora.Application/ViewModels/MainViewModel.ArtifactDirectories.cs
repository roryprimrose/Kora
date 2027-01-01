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
    private IContentLocationPicker? artifactLocationPicker;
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
                "Definitions from files can't be used until they reload successfully and you complete any required version review. "
                + "History entries aren't current sources. Built-in definitions are separate.",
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
                    "Definitions reloaded. Complete any required version review before using them.",
                    requestWindow: false, refreshOutput: false, sourceAssigned: () => forceVisualResponse = true);
            }
        }
        return Task.CompletedTask;
    }

    public AsyncCommand RefreshArtifactDirectoriesCommand { get; }
    public AsyncCommand AddArtifactDirectoryCommand { get; }

    // Locations are chosen with the Windows folder (or, for MCP, file) picker, which returns only existing paths.
    public void BindArtifactLocationPicker(IContentLocationPicker picker)
    {
        artifactLocationPicker = picker;
        NotifyArtifactDirectoryControlChanged();
    }

    public ArtifactSourceKind SelectedArtifactDirectoryKind
    {
        get => selectedArtifactDirectoryKind;
        set
        {
            if (SetProperty(ref selectedArtifactDirectoryKind, value))
            {
                OnPropertyChanged(nameof(IsMcpConfigurationSelected));
                OnPropertyChanged(nameof(ArtifactPathKind));
                RefreshArtifactDirectories();
            }
        }
    }

    public bool IsMcpConfigurationSelected =>
        SelectedArtifactDirectoryKind == ArtifactSourceKind.McpServerConfiguration;

    public string ArtifactPathKind => IsMcpConfigurationSelected ? "file" : "directory";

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

    public bool CanEditArtifactDirectories => CanChangeArtifactDirectories && artifactLocationPicker is not null;

    public bool CanChangeArtifactDirectories =>
        artifactDirectoryConfiguration is not null
        && !disposed
        && IsCallMutationHostEligible
        && !artifactDirectoryControlActive
        && !IsResponseInteractionPending;

    public Task<IReadOnlyList<ArtifactLocation>> ReadArtifactLocationsAsync(ArtifactSourceKind kind, CancellationToken token) =>
        Task.Run(() => RequireLocationService().ReadLocations(kind, token), token);

    private ArtifactDirectoryConfigurationService RequireLocationService() => artifactDirectoryConfiguration
        ?? throw new ArtifactLocationException("This instance of Kora can't manage locations. Open Customizations in the desktop app.");

    public async Task ChangeArtifactLocationAsync(ArtifactSourceKind kind, ArtifactLocationChange change,
        string? originalPath, string? path, Func<bool> current, CancellationToken token)
    {
        var service = RequireLocationService();
        RequireEligible();
        if (change is ArtifactLocationChange.Add or ArtifactLocationChange.Replace && path is not null)
        {
            await Task.Run(() => service.ValidateLocation(kind, path, token), token);
            RequireEligible();
        }
        var settings = (change, originalPath, path) switch
        {
            (ArtifactLocationChange.Add, null, not null) => service.Add(kind, path),
            (ArtifactLocationChange.Replace, not null, not null) => service.ReplacePath(kind, originalPath, path),
            (ArtifactLocationChange.Remove, not null, null) => service.Remove(kind, originalPath),
            (ArtifactLocationChange.RestoreDefaults, null, null) => service.RestoreDefaults(kind),
            _ => throw new ArtifactLocationException("Select a current location and choose the change again."),
        };
        AdditionalArtifactDirectories = service.UserPaths(settings, SelectedArtifactDirectoryKind);
        NotifyArtifactDirectoryControlChanged();

        void RequireEligible()
        {
            token.ThrowIfCancellationRequested();
            if (!CanChangeArtifactDirectories || !current())
            { throw new ArtifactLocationException("Kora can't change locations now. Finish the current interaction and reopen Customizations."); }
        }
    }

    public string ArtifactDirectoryStatus =>
        artifactDirectoryConfiguration is null
            ? "Additional definition sources aren't available in this app instance. There is no available setup action here."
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
            AdditionalArtifactDirectories = artifactDirectoryConfiguration.UserPaths(settings, SelectedArtifactDirectoryKind);
            NotifyArtifactDirectoryControlChanged();
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidDataException
            or ArgumentException
            or NotSupportedException)
        {
            ApplicationLog.Error(logger, exception, "Reading additional artifact and MCP sources");
            ShowFailure("Additional definition and MCP sources couldn't be loaded.", "The cause is unknown. No safe recovery is currently available from this message.");
        }
    }

    private void RebuildArtifactSourceRows() =>
        ArtifactSourceRows = AdditionalArtifactDirectories.Select(path => new ArtifactSourceRow(path,
            CreateSettingCommand(() => PickArtifactLocationAsync(path)),
            CreateSettingCommand(() => RemoveArtifactDirectoryAsync(path)))).ToArray();

    // A null path adds the chosen location; a path replaces that row with it and is where the picker starts.
    // Cancelling the picker changes nothing.
    private async Task PickArtifactLocationAsync(string? replacing)
    {
        if (!CanEditArtifactDirectories) { return; }
        var kind = SelectedArtifactDirectoryKind;
        string? picked = null;
        artifactDirectoryControlActive = true;
        NotifyArtifactDirectoryControlChanged();
        try
        {
            picked = IsMcpConfigurationSelected
                ? await artifactLocationPicker!.SelectFileAsync(replacing, CancellationToken.None)
                : await artifactLocationPicker!.SelectFolderAsync(replacing, CancellationToken.None);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException
            or InvalidOperationException or UnauthorizedAccessException)
        {
            ApplicationLog.Error(logger, exception, "Choosing an artifact or MCP source");
            ShowFailure("Artifact and MCP sources were not changed.", "The cause is unknown. No safe recovery is currently available from this message.");
        }
        finally
        {
            artifactDirectoryControlActive = false;
            NotifyArtifactDirectoryControlChanged();
        }
        if (picked is null || kind != SelectedArtifactDirectoryKind) { return; }
        ChangeArtifactDirectory(replacing is { } original
            ? () => artifactDirectoryConfiguration!.ReplacePath(kind, original, picked)
            : () => artifactDirectoryConfiguration!.Add(kind, picked));
    }

    private Task RemoveArtifactDirectoryAsync(string path)
    {
        var kind = SelectedArtifactDirectoryKind;
        ChangeArtifactDirectory(() => artifactDirectoryConfiguration!.Remove(kind, path));
        return Task.CompletedTask;
    }

    private void ChangeArtifactDirectory(Func<ArtifactDirectorySettings> change)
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
            AdditionalArtifactDirectories = RequireLocationService().UserPaths(settings, SelectedArtifactDirectoryKind);
            OnPropertyChanged(nameof(ArtifactDirectoryStatus));
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidDataException
            or InvalidOperationException
            or ArgumentException
            or NotSupportedException)
        {
            ApplicationLog.Error(logger, exception, "Changing artifact and MCP sources");
            ShowFailure("Artifact and MCP sources were not changed.", "The cause is unknown. No safe recovery is currently available from this message.");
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
        AddArtifactDirectoryCommand.NotifyCanExecuteChanged();
    }
}

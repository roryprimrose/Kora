using Avalonia.Platform.Storage;
using System.ComponentModel;
using Avalonia.Controls;

using Kora.Application.Skills;
using Kora.Application.ViewModels;
using Kora.Core.Skills;
using Kora.Application.Presentation;
using static Kora.Application.Presentation.IPickerOpenerTarget;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

using Microsoft.Extensions.Logging;

namespace Kora;

internal sealed partial class SharedSkillSourcesWindowController(
    MainViewModel main, SharedSkillDiscoveryService discovery, Func<bool> isCurrentHost,
    ILogger<SharedSkillSourcesWindowController> logger,
    Func<Window, CancellationToken, Task<string?>>? selectFolder = null) : IDisposable
{
    private SharedSkillSourcesView? window;
    private SharedSkillSourcesWindow? adapter;
    private Func<Window>? getWorkbench;
    private Action<SharedSkillSourcesView>? presentWorkbench;
    private Func<bool> operationPresentation = static () => false;
    internal Task Operation { get; private set; } = Task.CompletedTask;
    internal SharedSkillSourcesView? View => window;
    internal void BindWorkbench(Func<Window> owner, Action<SharedSkillSourcesView> present)
    { getWorkbench = owner; presentWorkbench = present; }
    private CancellationTokenSource? lifetime;
    private CancellationTokenSource? activeOperation;
    private bool busy;
    private bool disposed;
    private bool opening;
    private bool closeAfterOpening;

    internal void Open() => TryOpen(static () => true);

    internal bool TryOpen(Func<bool> eligible, bool refresh = true)
    {
        if (opening || !eligible() || !Eligible()) { main.ReportHostInteractionFailure("Shared skill inspection requires the owning unlocked host and a known call policy."); return false; }
        if (window is not null)
        {
            if (presentWorkbench is not null) { presentWorkbench(window); }
            window.Activate();
            return true;
        }
        lifetime = new();
        var revision = main.CallPolicyRevision;
        if (getWorkbench is not null && presentWorkbench is not null)
        {
            window = new(getWorkbench(), () => RunAsync(RegisterAsync), () => RunAsync(RefreshAsync),
                () => RunAsync(DiscoverAsync, fenceCatalogue: true), () => RunAsync(VerifyAsync, fenceCatalogue: true),
                () => RunAsync(UnregisterAsync, supersede: true),
                () => Eligible() && main.CallPolicyRevision == revision);
        }
        else
        {
            adapter = new(() => RunAsync(RegisterAsync), () => RunAsync(RefreshAsync),
                () => RunAsync(DiscoverAsync, fenceCatalogue: true), () => RunAsync(VerifyAsync, fenceCatalogue: true),
                () => RunAsync(UnregisterAsync, supersede: true),
                () => Eligible() && main.CallPolicyRevision == revision);
            window = adapter.View;
        }
        window.CloseRequested += (_, _) => Close();
        window.PresentationLost += (_, _) => activeOperation?.Cancel();
        window.BindInvocation(() => RunAsync(ReviewInvocationAsync));
        window.BindToolInvocation(() => RunAsync(ReviewToolInvocationAsync));
        window.Closed += OnClosed;
        main.PrivacyClosureRequested += OnPrivacyClosed;
        main.PropertyChanged += OnMainChanged;
        var opened = window;
        opening = true;
        try
        {
            if (presentWorkbench is not null) { presentWorkbench(opened); }
            else { adapter!.Show(); }
        }
        catch (InvalidOperationException) { Close(); throw; }
        finally
        {
            opening = false;
            if (closeAfterOpening) { closeAfterOpening = false; Close(); }
        }
        if (!ReferenceEquals(window, opened) || !eligible() || !Eligible())
        {
            opened.Close();
            return false;
        }
        opened.Activate();
        if (refresh) { _ = RunAsync(RefreshAsync); }
        return true;
    }

    internal PickerOpenerTarget? CaptureRegisterPicker()
    {
        if (busy || !Eligible()) { return null; }
        var revision = main.CallPolicyRevision;
        bool Current() => Eligible() && main.CallPolicyRevision == revision;
        return new("Open the folder picker for a shared skill root. Choose the folder using native controls. "
            + "Selection registers local read consent only, never enablement or execution. No folder path will be spoken.",
            Current, async (admitted, presented, selectionAdmitted, token) =>
            {
                if (!Current() || !admitted() || !TryOpen(admitted, refresh: false))
                { throw new InvalidOperationException("Shared skill registration picker is unavailable."); }
                await RunAsync(async cancellation =>
                {
                    using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, cancellation);
                    await RegisterAsync(presented, admitted, selectionAdmitted, linked.Token);
                });
            });
    }

    private bool Eligible() => !closeAfterOpening && !disposed && isCurrentHost()
        && main.CanRevealPrivatePresentation && main.IsSkillReviewCallEligible;

    private bool CurrentWindow(SharedSkillSourcesView opened, CancellationToken token) =>
        Eligible() && ReferenceEquals(window, opened) && operationPresentation() && !token.IsCancellationRequested;

    private Task RunAsync(Func<CancellationToken, Task> operation, bool supersede = false, bool fenceCatalogue = false)
    {
        if (busy && !supersede) { return Task.CompletedTask; }
        if (window?.IsNativePresented != true)
        {
            main.ReportHostInteractionFailure("Shared skill operation unavailable: the original inspection view is not presented.");
            return Task.CompletedTask;
        }
        return Operation = RunCoreAsync(operation, supersede, fenceCatalogue);
    }

    private async Task RunCoreAsync(Func<CancellationToken, Task> operation, bool supersede, bool fenceCatalogue)
    {
        if (busy && !supersede || window is null || lifetime is null || !Eligible()) { return; }
        var opened = window;
        operationPresentation = opened.CapturePresentation();
        using var currentOperation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        var previous = activeOperation;
        activeOperation = currentOperation;
        var token = currentOperation.Token;
        busy = true;
        opened.SetBusy(true);
        opened.SetWithdrawalBusy(supersede);
        long? inspectionGeneration = null;
        try
        {
            if (supersede)
            {
                opened.ClearCatalogue();
                if (previous is not null) { await previous.CancelAsync(); }
            }
            token.ThrowIfCancellationRequested();
            var pending = operation(token);
            // Discovery first retires its old catalogue synchronously; fence the ensuing read.
            if (fenceCatalogue) { inspectionGeneration = opened.CatalogueGeneration; }
            await pending;
        }
        catch (OperationCanceledException)
        {
            if (ReferenceEquals(window, opened) && ReferenceEquals(activeOperation, currentOperation)
                && (inspectionGeneration is null || inspectionGeneration == opened.CatalogueGeneration))
            {
                opened.ClearCatalogue();
                opened.Report("Operation cancelled. A source mutation may already be durable; refresh registrations. No successful receipt claimed.");
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // Exception messages can include profile paths or package content.
            InspectionFailed(logger, exception.GetType().Name);
            if (!ReferenceEquals(window, opened) || !ReferenceEquals(activeOperation, currentOperation)
                || inspectionGeneration is { } generation && generation != opened.CatalogueGeneration) { return; }
            opened.ClearCatalogue();
            var reason = exception is SharedSkillUnavailableException unavailable ? unavailable.ReasonCode
                : exception is InvalidDataException ? "invalid-registration-or-format" : "host-or-storage-unavailable";
            opened.Report($"Shared source unavailable: {reason}. "
                + "Nothing is enabled or sent to a model. Corrupt preferences fail closed: restore a verified registration file; "
                + "A mutation may already be durable: refresh registrations before any further read. "
                + "An attempted withdrawal keeps that old source identity read-closed: retry unregistering saved metadata, "
                + "then use a fresh folder selection for new read consent. A missing root can still be unregistered. "
                + "No rollback, reset or silent fallback is claimed.");
        }
        finally
        {
            if (ReferenceEquals(activeOperation, currentOperation))
            {
                activeOperation = null;
                busy = false;
                if (ReferenceEquals(window, opened)) { opened.SetBusy(false); opened.SetWithdrawalBusy(false); }
            }
        }
    }

    private async Task RefreshAsync(CancellationToken token)
    {
        if (window is not { } opened) { return; }
        opened.ClearPrivateContent();
        var sources = await discovery.LoadSourcesAsync(() => CurrentWindow(opened, token), token);
        if (CurrentWindow(opened, token)) { opened.SetSources(sources); }
    }

    private Task RegisterAsync(CancellationToken token) => RegisterAsync(null, static () => true, static () => Task.FromResult(true), token);

    private async Task RegisterAsync(Action? presented, Func<bool> admitted, Func<Task<bool>> selectionAdmitted, CancellationToken token)
    {
        if (window is not { } opened) { return; }
        if (!admitted() || !CurrentWindow(opened, token))
        { throw new InvalidOperationException("The original shared skill registration view is stale."); }
        var selecting = (selectFolder ?? SelectFolderAsync)(opened.Owner, token);
        presented?.Invoke();
        var path = await selecting;
        if (path is null) { return; }
        if (!await selectionAdmitted()) { throw new InvalidOperationException("The shared skill picker opener did not complete."); }
        if (!CurrentWindow(opened, token) || !admitted())
        { throw new InvalidOperationException("The original shared skill registration selection is stale."); }
        if (presented is not null)
        {
            using var activity = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
                HostActivityLayer.Desktop, HostOperation.Request);
            var completed = false;
            try { await RegisterSelectedAsync(); completed = true; }
            finally { activity.Complete(completed ? HostOperationOutcome.Completed : HostOperationOutcome.Failed); }
        }
        else { await RegisterSelectedAsync(); }

        async Task RegisterSelectedAsync()
        {
            await discovery.RegisterAsync(path, () => CurrentWindow(opened, token) && admitted(), token);
            await RefreshAsync(token);
            window?.Report("Read-only root registration saved with its directory identity. Select it to list bounded snapshots. No other authority granted.");
        }
    }

    private static async Task<string?> SelectFolderAsync(Window owner, CancellationToken token)
    {
        var selected = await owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Register a bounded profile skill root for local read only (no enablement or execution)",
            AllowMultiple = false,
        });
        try
        {
            token.ThrowIfCancellationRequested();
            if (selected.Count == 0) { return null; }
            if (selected.Count != 1) { throw new InvalidOperationException("One exact local profile directory is required."); }
            return selected[0].TryGetLocalPath()
                ?? throw new InvalidDataException("An exact local profile directory is required.");
        }
        finally { foreach (var folder in selected) { folder.Dispose(); } }
    }

    private async Task DiscoverAsync(CancellationToken token)
    {
        if (window is not { } opened || opened.SelectedSource is not { } source)
        { window?.Report("Select an explicitly registered source first."); return; }
        opened.ClearCatalogue();
        var generation = opened.CatalogueGeneration;
        var catalogue = await discovery.DiscoverAsync(source, () => CurrentWindow(opened, token), token);
        if (CurrentWindow(opened, token) && opened.SelectedSource == source && opened.CatalogueGeneration == generation)
        { opened.SetCatalogue(catalogue); }
    }

    private async Task VerifyAsync(CancellationToken token)
    {
        if (window is not { } opened || opened.SelectedSource is not { } source || opened.SelectedPackage is not { } snapshot)
        { window?.Report("List and select an immutable package revision first."); return; }
        var generation = opened.CatalogueGeneration;
        var current = await discovery.IsCurrentAsync(snapshot, source, () => CurrentWindow(opened, token), token);
        if (CurrentWindow(opened, token) && opened.SelectedSource == source && opened.SelectedPackage == snapshot
            && opened.CatalogueGeneration == generation)
        {
            window?.Report(current
                ? "Exact source/revision still matches the bounded recheck. This is not enablement, approval, execution or future freshness."
                : "STALE: live source/revision no longer matches. Displayed text remains the exact old immutable snapshot, not current content. List again to review a new revision.");
        }
    }

    private async Task UnregisterAsync(CancellationToken token)
    {
        if (window is not { } opened || opened.SelectedSource is not { } source)
        { window?.Report("Select an explicitly registered source to withdraw its local read consent."); return; }
        var confirmedSources = opened.RegisteredSources;
        if (!await opened.ConfirmWithdrawalAsync(source, token)) { return; }
        if (!CurrentWindow(opened, token) || opened.SelectedSource != source)
        { throw new InvalidOperationException("The confirmed native source selection changed."); }
        var remaining = await discovery.UnregisterAsync(source, confirmedSources, () => CurrentWindow(opened, token), token);
        if (CurrentWindow(opened, token))
        {
            opened.SetSources(remaining);
            opened.Report("Local read consent withdrawn. Only Kora's registration and local snapshots were removed; "
                + "your shared skill files, enablement, execution and grants were not changed.");
        }
    }

    private void OnPrivacyClosed(object? sender, EventArgs args) => Close();

    private void OnMainChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (string.Equals(args.PropertyName, nameof(MainViewModel.CallPolicyRevision), StringComparison.Ordinal)) { Close(); }
    }

    private void OnClosed(object? sender, EventArgs args)
    {
        main.PrivacyClosureRequested -= OnPrivacyClosed;
        main.PropertyChanged -= OnMainChanged;
        lifetime?.Cancel();
        lifetime?.Dispose();
        lifetime = null;
        activeOperation = null;
        busy = false;
        window?.ClearPrivateContent();
        window = null;
        adapter = null;
    }

    public void Dispose()
    {
        disposed = true;
        Close();
    }

    private void Close()
    {
        // Clear private state now, but do not dispose native controls inside their Show callback.
        if (opening)
        {
            closeAfterOpening = true;
            window?.ClearPrivateContent();
            return;
        }
        window?.Close();
    }
}

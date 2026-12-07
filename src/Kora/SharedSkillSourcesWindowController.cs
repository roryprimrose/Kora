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
    private PendingWithdrawal? pendingWithdrawal;

    private sealed class PendingWithdrawal(SharedSkillSource source, IReadOnlyList<SharedSkillSource> sources,
        Func<bool> current, CancellationTokenSource cancellation)
    {
        public SharedSkillSource Source { get; } = source;
        public IReadOnlyList<SharedSkillSource> Sources { get; } = sources;
        public Func<bool> Current { get; } = current;
        public CancellationTokenSource Cancellation { get; } = cancellation;
        public Action<bool>? Decide { get; set; }
        public Task<bool> Presentation { get; set; } = Task.FromResult(false);
        public RequestOrigin Origin { get; init; }
        public bool ReadbackCompleted { get; set; }
    }

    internal Func<bool> CaptureInputEligibility()
    {
        var opened = window;
        var sources = opened?.SourcesGeneration;
        var catalogue = opened?.CatalogueGeneration;
        return () => ReferenceEquals(window, opened) && sources == opened?.SourcesGeneration
            && catalogue == opened?.CatalogueGeneration;
    }

    internal Task<string> ExecuteCommandAsync(SkillReviewCommand command, RequestOrigin origin, Func<bool> eligible,
        Func<bool> reviewEligible, Func<string, Func<bool>, CancellationToken, Task> speak)
    {
        var operation = ExecuteCommandCoreAsync(command, origin, eligible, reviewEligible, speak);
        Operation = operation;
        return operation;
    }

    private async Task<string> ExecuteCommandCoreAsync(SkillReviewCommand command, RequestOrigin origin, Func<bool> eligible,
        Func<bool> reviewEligible, Func<string, Func<bool>, CancellationToken, Task> speak)
    {
        if (busy || window is not { IsNativePresented: true } opened || lifetime is null || !Eligible() || !eligible())
        { throw new InvalidOperationException("Open a current shared skill sources inspector first."); }
        var action = command.SharedSourceAction
            ?? throw new ArgumentException("An exact shared-source operation is required.", nameof(command));
        var presentation = opened.CapturePresentation();
        bool Current() => eligible() && Eligible() && ReferenceEquals(window, opened) && presentation();
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        activeOperation = operation;
        var token = operation.Token;
        busy = true;
        opened.SetBusy(true);
        try
        {
            if (action is SkillReviewCommand.SharedSourceOperation.ConfirmUnregister or SkillReviewCommand.SharedSourceOperation.CancelUnregister)
            {
                var pending = pendingWithdrawal;
                if (pending is null || pending.Origin != origin || !pending.ReadbackCompleted
                    || pending.Presentation.IsCompleted || !pending.Current() || !Current())
                { RetireWithdrawal(); throw new InvalidOperationException("Review this exact source again before confirming."); }
                if (action == SkillReviewCommand.SharedSourceOperation.CancelUnregister)
                {
                    RetireWithdrawal();
                    return "Shared skill source unregister cancelled. No registration was removed.";
                }
                try
                {
                    pending.Decide?.Invoke(true);
                    if (!await pending.Presentation || !pending.Current() || !Current())
                    { throw new InvalidOperationException("The exact unregister review changed."); }
                    var remaining = await discovery.UnregisterAsync(pending.Source, pending.Sources,
                        () => Current() && pending.Current(), token, origin);
                    if (!Current()) { throw new InvalidOperationException("Withdrawal could not be confirmed. Refresh registrations."); }
                    opened.SetSources(remaining);
                    const string withdrawn = "Shared skill source unregistered. Kora's registration and local snapshots were removed. Your skill files, enablement and grants were not changed.";
                    opened.Report(withdrawn);
                    return withdrawn;
                }
                finally { RetireWithdrawal(); }
            }

            RetireWithdrawal();
            if (action == SkillReviewCommand.SharedSourceOperation.Refresh)
            {
                if (origin == RequestOrigin.ActivatedVoice)
                { await speak("Refresh the shared skill source registrations. No skill files will be read or changed.", Current, token); }
                var sources = await discovery.WithReadAuditAsync(origin, "skills.sources.refresh", Current,
                    cancellation => discovery.LoadSourcesForReadAsync(origin, Current, cancellation), token);
                if (!Current()) { throw new InvalidOperationException("The shared source list changed during refresh."); }
                opened.SetSources(sources);
                return $"Shared skill source registrations refreshed: {sources.Count} sources. No skill files were read.";
            }
            var number = command.Number ?? throw new ArgumentException("A displayed number is required.", nameof(command));
            var source = action == SkillReviewCommand.SharedSourceOperation.Verify
                ? opened.SelectedSource : opened.SourceAt(number);
            if (source is null) { throw new InvalidOperationException("That displayed source number is unavailable. Refresh registrations."); }
            var snapshot = action == SkillReviewCommand.SharedSourceOperation.Verify ? opened.PackageAt(number) : null;
            if (action == SkillReviewCommand.SharedSourceOperation.Verify)
            {
                if (snapshot is null) { throw new InvalidOperationException("That displayed package number is unavailable. Discover the selected source."); }
                opened.SelectPackage(number);
            }
            else { opened.SelectSource(number); }
            var sourceGeneration = opened.SourcesGeneration;
            var catalogueGeneration = opened.CatalogueGeneration;
            bool SelectionCurrent() => Current() && opened.SourcesGeneration == sourceGeneration
                && opened.CatalogueGeneration == catalogueGeneration && opened.SelectedSource == source
                && (snapshot is null || ReferenceEquals(opened.SelectedPackage, snapshot));
            if (action == SkillReviewCommand.SharedSourceOperation.ReviewUnregister)
            {
                var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                bool ReviewCurrent() => reviewEligible() && Eligible() && ReferenceEquals(window, opened) && presentation()
                    && opened.SourcesGeneration == sourceGeneration && opened.CatalogueGeneration == catalogueGeneration
                    && opened.SelectedSource == source;
                var pending = new PendingWithdrawal(source, opened.RegisteredSources, ReviewCurrent, cancellation) { Origin = origin };
                pendingWithdrawal = pending;
                pending.Presentation = opened.ConfirmWithdrawalAsync(source, cancellation.Token,
                    origin == RequestOrigin.ActivatedVoice ? decision => pending.Decide = decision : null);
                try
                {
                    if (origin == RequestOrigin.ActivatedVoice)
                    {
                        await speak($"Unregister shared skill source {number}. Kora's registration and local snapshots will be removed. "
                            + "Your skill files, enablement and grants will not change. Reading again needs a fresh folder selection. "
                            + "Say confirm shared skill source unregister, or cancel shared skill source unregister.", SelectionCurrent, token);
                        if (!SelectionCurrent() || pending.Presentation.IsCompleted)
                        { throw new InvalidOperationException("The source withdrawal review ended before readback completed."); }
                        pending.ReadbackCompleted = true;
                        return "Shared skill source unregister reviewed. A separate exact confirmation is required.";
                    }
                    // Typed review retains the existing native confirmation and its original channel.
                    if (!await pending.Presentation || !ReviewCurrent())
                    { return "Shared skill source unregister cancelled. No registration was removed."; }
                    var remaining = await discovery.UnregisterAsync(source, pending.Sources, () => Current() && ReviewCurrent(), token, origin);
                    if (!Current()) { throw new InvalidOperationException("Refresh registrations to confirm withdrawal."); }
                    opened.SetSources(remaining);
                    return "Shared skill source unregistered. Your skill files, enablement and grants were not changed.";
                }
                finally
                {
                    if (origin != RequestOrigin.ActivatedVoice || !pending.ReadbackCompleted) { RetireWithdrawal(); }
                }
            }
            if (origin == RequestOrigin.ActivatedVoice)
            {
                await speak(action == SkillReviewCommand.SharedSourceOperation.Discover
                    ? $"Discover shared skill source {number}. Read bounded local skill snapshots only. Nothing will be enabled or run."
                    : $"Verify shared skill package {number}. Recheck its current source and revision only. Nothing will be enabled or run.",
                    SelectionCurrent, token);
            }
            if (action == SkillReviewCommand.SharedSourceOperation.Discover)
            {
                var catalogue = await discovery.WithReadAuditAsync(origin, "skills.source.discover", SelectionCurrent,
                    cancellation => discovery.DiscoverForReadAsync(source, origin, SelectionCurrent, cancellation), token);
                if (!SelectionCurrent()) { throw new InvalidOperationException("The exact source list changed during discovery."); }
                opened.SetCatalogue(catalogue);
                return $"Shared skill source {number} discovered: {catalogue.Packages.Count} local snapshots. Nothing was enabled or run.";
            }
            if (action != SkillReviewCommand.SharedSourceOperation.Verify)
            { throw new ArgumentException("Unknown shared-source operation.", nameof(command)); }
            if (snapshot is not { } package)
            { throw new InvalidOperationException("Discover the selected source before verifying a package."); }
            var current = await discovery.WithReadAuditAsync(origin, "skills.package.verify", SelectionCurrent,
                cancellation => discovery.IsCurrentAsync(package, source, SelectionCurrent, cancellation, origin), token);
            if (!SelectionCurrent()) { throw new InvalidOperationException("The displayed package list changed during verification."); }
            var status = current ? "Shared skill package still matches its current source and revision."
                : "Shared skill package is stale. Discover the source again to review a new snapshot.";
            opened.Report(status);
            return status;
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            InspectionFailed(logger, exception.GetType().Name);
            RetireWithdrawal();
            if (ReferenceEquals(window, opened))
            {
                opened.ClearCatalogue();
                opened.Report("Shared skill source request refused or unconfirmed. Refresh registrations before another read or unregister review. A withdrawal may already be saved.");
            }
            throw;
        }
        finally
        {
            if (ReferenceEquals(activeOperation, operation)) { activeOperation = null; busy = false; }
            if (ReferenceEquals(window, opened)) { opened.SetBusy(false); }
        }
    }

    private void RetireWithdrawal()
    {
        var pending = pendingWithdrawal;
        pendingWithdrawal = null;
        if (pending is null) { return; }
        pending.Decide?.Invoke(false);
        pending.Cancellation.Cancel();
        pending.Cancellation.Dispose();
    }

    internal void Open() => TryOpen(static () => true);

    internal bool TryOpen(Func<bool> eligible, bool refresh = true)
    {
        if (opening || !eligible() || !Eligible()) { main.ReportPrivateWindowUnavailable("Shared skills", isCurrentHost()); return false; }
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
        RetireWithdrawal();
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
            main.ReportHostInteractionFailure("Open the shared skills window first, then try again.");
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
            window?.Report("Read-only root registration was saved with its directory identity. Select it and choose List selected source to inspect snapshots within the read limits. No other permission was granted.");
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
                ? "The exact source and version still match this limited recheck. This does not enable, approve or run anything, or guarantee the source will remain unchanged."
                : "The live source or version no longer matches. The displayed text is the fixed old snapshot, not current content. Choose List selected source to review a new version.");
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
        RetireWithdrawal();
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

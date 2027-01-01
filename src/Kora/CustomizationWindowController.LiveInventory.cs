using Avalonia.Threading;
using Kora.Core.Customizations;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora;

internal sealed partial class CustomizationWindowController
{
    private bool liveInventoryPending;
    private long liveInventoryRevision;
    private CustomizationSource? staleSelection;
    private CancellationTokenSource? liveObservation;
    private Task liveObserved = Task.CompletedTask;

    private void OnDiskReloaded(object? sender, ArtifactCatalogueReloadService.DiskChanges changes)
    {
        Interlocked.Increment(ref liveInventoryRevision);
        Dispatcher.UIThread.Post(() =>
        {
            if (window is null || disposed) { return; }
            if (source is { Scope: not CustomizationScope.BuiltIn } selected
                && changes.Affects(selected.Location, selected.Kind == CustomizationKind.Skill))
            {
                staleSelection = selected;
                selectedCancellation?.Cancel();
                RetirePromptAuthoring();
                RetireVoiceTarget();
            }
            liveInventoryPending = true;
            ScheduleLiveInventory();
        });
    }

    private void OnMcpMetadataChanged(object? sender, EventArgs args)
    {
        RetireCapabilityMetadata(sender, args);
        Interlocked.Increment(ref liveInventoryRevision);
        Dispatcher.UIThread.Post(() =>
        {
            if (window is null || disposed) { return; }
            liveInventoryPending = true;
            ScheduleLiveInventory();
        });
    }

    private void ScheduleLiveInventory()
    {
        if (!liveInventoryPending || busy || liveObservation is not null || closing || !Eligible()) { return; }
        Dispatcher.UIThread.Post(() =>
        {
            if (!liveInventoryPending || busy || liveObservation is not null || closing || !Eligible()) { return; }
            liveInventoryPending = false;
            liveObserved = Observe();
        }, DispatcherPriority.Background);
    }

    // Passive listing never holds the busy state: a user action cancels it and the list is read again afterwards.
    private void SupersedeObservation()
    {
        if (liveObservation is not { } running) { return; }
        liveObservation = null;
        running.Cancel();
        liveInventoryPending = true;
    }

    private async Task Observe()
    {
        if (window is not { } opened || lifetime is null) { return; }
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        liveObservation = cancellation;
        var token = cancellation.Token;
        var call = main.CallPolicyRevision;
        var input = main.CaptureInstructionEditorEligibility();
        var presentation = opened.CapturePresentation();
        bool Current() => ReferenceEquals(window, opened) && Eligible() && input() && presentation()
            && main.CallPolicyRevision == call;
        try
        {
            if (!Current()) { throw new InvalidOperationException("Customization privacy, host or call admission changed."); }
            using var activity = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem), HostActivityLayer.Desktop, HostOperation.Request);
            await ObserveInventory(Current, token);
            activity.Complete(HostOperationOutcome.Completed);
        }
        catch (Exception exception) when (exception is OperationCanceledException or InvalidOperationException
            && (token.IsCancellationRequested || !Current()))
        {
            if (ReferenceEquals(window, opened)) { liveInventoryPending = true; }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException
            or InvalidOperationException or ArgumentException or NotSupportedException)
        {
            CustomizationFailed(logger, exception.GetType().Name);
            if (ReferenceEquals(window, opened)) { sourcesLoaded = false; ClearCapabilityMetadata(); ShowListFailure(opened); }
        }
        finally
        {
            if (ReferenceEquals(liveObservation, cancellation)) { liveObservation = null; }
            ScheduleLiveInventory();
        }
    }

    private async Task ObserveInventory(Func<bool> current, CancellationToken token)
    {
        var revision = Interlocked.Read(ref liveInventoryRevision);
        var disk = await management.ListObserved(current, token);
        await ReadLocationHealth(current, token);
        RequireCurrent(current, token);
        if (revision != Interlocked.Read(ref liveInventoryRevision)) { return; }
        if (bundled.Count == 0)
        {
            foreach (var snapshot in BuiltInCustomizations.Load()) { bundled.Add(snapshot.Source.Id, snapshot); }
        }
        sources = [.. bundled.Values.Select(snapshot => snapshot.Source), .. disk];
        try { RefreshCapabilityMetadata(); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException
            or InvalidOperationException or ArgumentException or NotSupportedException)
        {
            CustomizationFailed(logger, exception.GetType().Name);
            ClearCapabilityMetadata();
        }
        listedLocations = LocationsSignature();
        sourcesLoaded = true;
        RenderSources();
        if (source is not { Scope: not CustomizationScope.BuiltIn } selected
            || !ReferenceEquals(selected, staleSelection) || window is not { } opened) { return; }
        var stillListed = disk.Any(item => string.Equals(item.Id, selected.Id, StringComparison.Ordinal)
            && item.UnavailableReason is null);
        var change = stillListed ? "This file may have changed on disk." : "This item is no longer available in its original location.";
        opened.Status.Text = change + (stillListed
            ? " The editor hasn't changed. To see the saved version, compare with it or select the item again."
            : " The editor hasn't changed. To keep edits, save a copy where available.");
    }
}

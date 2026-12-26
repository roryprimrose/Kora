using System.Collections.Immutable;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using AwesomeAssertions;
using Kora.Core.Context;
using Kora.Core.Storage;
using Kora.NativeUxFixture;
using Kora.Windows.IntegrationTests.Audio;
using Kora.Windows.IntegrationTests.Storage;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class AttachmentCatalogueWindowTests
{
    private static readonly string[] SizeFilterControls =
    [
        "AttachmentMinimumBytesLabel", "AttachmentMinimumBytes", "AttachmentMinimumBytesUnit",
        "AttachmentMaximumBytesLabel", "AttachmentMaximumBytes", "AttachmentMaximumBytesUnit", "AttachmentFilterSummary",
    ];

    [Theory]
    [InlineData(1200, 740, "leave")]
    [InlineData(820, 600, "minimize")]
    [InlineData(320, 300, "hide")]
    [InlineData(820, 600, "read-hide")]
    public async Task HostedCatalogueKeepsMetadataReadsExplicitAndRetiresPageFindAndLateRead(int width, int height, string action)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var storage = new InteractionStorageFixture();
            await storage.InitializeAsync();
            var parent = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".net-test-artifacts"));
            Directory.CreateDirectory(parent);
            using var native = new NativeUxFixtureSession(parent);
            await native.InitializeAsync();
            using var responses = new ResponseWindowController(native.Main, NullLogger<ResponseWindowController>.Instance);
            var shell = responses.PrepareWorkbenchOwner();
            var summary = Summary(storage.Request);
            var reads = 0;
            var navigations = 0;
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            AttachmentCatalogueView? view = null;
            using var model = new AttachmentCatalogueViewModel(async (query, _, current, token) =>
            {
                reads++;
                if (action is "read-hide")
                {
                    entered.TrySetResult();
                    await release.Task;
                }
                return new SessionAttachmentPage(query, [summary], null, DateTimeOffset.UnixEpoch, 1, new string('a', 64), 1, false);
            }, (_, _, _) => { navigations++; return Task.CompletedTask; },
                new WindowsSqliteSessionWorkspaceTests.Access(), () => view?.IsNativePresented == true,
                NullLogger<AttachmentCatalogueViewModel>.Instance);
            view = new(shell, model, () => native.Main.CanRevealPrivatePresentation);
            var windows = new List<Window>();
            using var opened = Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) => windows.Add(window));
            try
            {
                responses.ShowHostedView(WorkbenchActivity.Attachments, view);
                shell.Width = width; shell.Height = height;
                shell.UpdateLayout();
                view.RefreshPresentation();
                view.IsNativePresented.Should().BeTrue();
                var search = view.FindControl<Button>("RefreshPage")!;
                model.Status.Should().Be(AttachmentCatalogueViewModel.NotLoadedStatus);
                search.IsEnabled.Should().BeTrue("the first presented view offers the Search its status names");
                ShouldShowNoEmptyList(view);
                view.FindControl<TextBlock>("AttachmentFilterSummary")!.Text.Should()
                    .Be("Filters in use: all conversations, removed attachments hidden.");
                var sizeFilter = view.FindControl<TextBox>("AttachmentMinimumBytes")!;
                sizeFilter.IsEffectivelyVisible.Should().BeFalse();
                view.FindControl<Button>("RefreshPage")!.IsEffectivelyVisible.Should().BeTrue();
                reads.Should().Be(0);
                view.PrepareExactSession(summary.Session.Value, static () => true);
                sizeFilter.IsEffectivelyVisible.Should().BeTrue("prepared filters must be reviewable before Search");
                shell.UpdateLayout();
                foreach (var name in SizeFilterControls)
                {
                    var control = view.FindControl<Control>(name)!;
                    control.IsEffectivelyVisible.Should().BeTrue(name);
                    control.Bounds.Width.Should().BeGreaterThanOrEqualTo(control.DesiredSize.Width - 0.5, name + " is not clipped");
                    var right = control.TranslatePoint(new Point(control.Bounds.Width, 0), view)!.Value.X;
                    right.Should().BeLessThanOrEqualTo(view.Bounds.Width + 0.5, name + " stays inside the view at width " + width);
                }
                view.FindControl<TextBlock>("AttachmentMinimumBytesUnit")!.Text.Should().Be("bytes");
                model.FilterSummary.Should().Be("Filters in use: one session ID, removed attachments hidden.");
                reads.Should().Be(0);
                view.FindControl<TextBox>("AttachmentQueryText")!.IsFocused.Should().BeTrue();
                view.FindControl<Button>("RefreshPage")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (action is "read-hide") { await entered.Task; }
                else
                {
                    await view.Operation;
                    model.Records.Should().ContainSingle();
                    view.FindControl<ListBox>("SlotRecords")!.IsVisible.Should().BeTrue();
                    view.FindControl<Grid>("CataloguePanes")!.Height.Should().Be(view.Bounds.Width < 900 ? 500 : 300, "rows restore the pane height");
                    model.Select(model.Records.Single());
                    model.MetadataFindQuery = "text";
                    model.FindMetadata(SnapshotFindDirection.First);
                    model.CanNavigate.Should().BeTrue();
                    model.HasMetadataFindMatch.Should().BeTrue();
                }
                if (action is "minimize")
                { shell.WindowState = WindowState.Minimized; shell.WindowState = WindowState.Normal; }
                else if (action is "leave") { shell.ShowSessions(expanded: true); }
                else { shell.Hide(); shell.Show(); shell.Activate(); }
                if (action is "read-hide")
                {
                    view.Operation.IsCompleted.Should().BeFalse();
                    release.TrySetResult();
                    await view.Operation;
                }
                Dispatcher.UIThread.RunJobs();
                model.Records.Should().BeEmpty();
                model.SelectedDetails.Should().BeEmpty();
                model.MetadataFindQuery.Should().BeEmpty();
                model.CanNavigate.Should().BeFalse();
                model.CanNext.Should().BeFalse();
                navigations.Should().Be(0);
                reads.Should().Be(1);
                responses.ShowHostedView(WorkbenchActivity.Attachments, view);
                view.RefreshPresentation();
                model.Records.Should().BeEmpty("restoring never repeats metadata reads or selection");
                reads.Should().Be(1);
                // Regained presentation must re-enable the Search that the status names, without reading.
                model.CanSearch.Should().BeTrue();
                search.IsEnabled.Should().BeTrue();
                model.Status.Should().Contain("Choose Search").And.NotContain("refresh");
                ShouldShowNoEmptyList(view);
                reads.Should().Be(1);
                windows.Distinct().Should().Equal(shell);
            }
            finally { release.TrySetResult(); await view.Operation; view.Dispose(); }
        });
    }

    private static void ShouldShowNoEmptyList(Control root)
    {
        root.FindControl<ListBox>("SlotRecords")!.IsVisible.Should().BeFalse("no empty list box is shown");
        root.FindControl<Grid>("CataloguePanes")!.Height.Should().Be(0, "the empty list area takes no space");
        root.FindControl<TextBlock>("AttachmentSelectHint")!.IsVisible.Should().BeFalse("there is nothing to select");
    }

    [WindowsFact]
    public async Task StatusDistinguishesUnavailableNotLoadedBusyStoppedFailedEmptyAndShownStatesWithoutImplicitReads()
    {
        using var storage = new InteractionStorageFixture();
        await storage.InitializeAsync();
        var summary = Summary(storage.Request);
        var admitted = false;
        var reads = 0;
        var outcome = "empty";
        TaskCompletionSource? gate = null;
        using var model = new AttachmentCatalogueViewModel(async (query, _, _, token) =>
        {
            reads++;
            if (gate is { } pending) { await pending.Task.WaitAsync(token); }
            if (outcome is "fail") { throw new IOException("PRIVATE_STATUS_SENTINEL"); }
            ImmutableArray<SessionAttachmentSummary> rows = outcome is "row" ? [summary] : [];
            return new SessionAttachmentPage(query, rows, null, DateTimeOffset.UnixEpoch, 1, new string('a', 64), rows.Length, false);
        }, (_, _, _) => throw new InvalidOperationException("No navigation."),
            new WindowsSqliteSessionWorkspaceTests.Access(), () => admitted, NullLogger<AttachmentCatalogueViewModel>.Instance);
        var changed = new List<string?>();
        model.PropertyChanged += (_, args) => changed.Add(args.PropertyName);

        model.Status.Should().Be(AttachmentCatalogueViewModel.UnavailableStatus);
        model.CanSearch.Should().BeFalse();
        model.SynchronizeAuthority();
        await model.Refresh();
        reads.Should().Be(0);
        admitted = true;
        changed.Clear();
        model.SynchronizeAuthority();
        changed.Should().Contain(nameof(AttachmentCatalogueViewModel.CanSearch), "regained admission refreshes the Search binding");
        model.Status.Should().Be(AttachmentCatalogueViewModel.NotLoadedStatus);
        model.CanSearch.Should().BeTrue();
        changed.Clear();
        model.SynchronizeAuthority();
        changed.Should().BeEmpty("an unchanged admitted view is not renotified on every tick");
        reads.Should().Be(0);

        gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var busy = model.Refresh();
        model.Status.Should().Be("Searching saved attachments. Choose Stop loading to cancel.");
        model.CanSearch.Should().BeFalse();
        model.Cancel();
        await busy;
        model.Status.Should().Be("Search stopped and the list was cleared. Choose Search to list attachments again.");
        gate = null;

        await model.Refresh();
        model.Status.Should().Be("There are no saved attachments. Removed attachments are hidden; "
            + "select Include removed attachments, then choose Search to show them.");
        model.HasRecords.Should().BeFalse();
        model.IncludeRemoved = true;
        model.Status.Should().Be("Filters changed. Choose Search to update the list.");
        await model.Refresh();
        model.Status.Should().Be("There are no saved attachments.");
        model.MediaType = "text/plain";
        await model.Refresh();
        model.Status.Should().StartWith("No attachments match these filters.");

        outcome = "fail";
        await model.Refresh();
        model.Status.Should().StartWith("Kora couldn't read the saved attachment list")
            .And.Contain("doesn't mean there are no attachments").And.NotContain("PRIVATE_STATUS_SENTINEL");

        outcome = "row";
        model.MediaType = "All";
        await model.Refresh();
        model.Status.Should().Be("Showing 1 attachment. There are no more pages.");
        model.HasRecords.Should().BeTrue();
        model.FilterSummary.Should().Be("Filters in use: all conversations, removed attachments included.");

        admitted = false;
        model.SynchronizeAuthority();
        model.HasRecords.Should().BeFalse();
        model.Status.Should().Be(AttachmentCatalogueViewModel.UnavailableStatus);
        admitted = true;
        model.SynchronizeAuthority();
        model.Status.Should().Be("The list was cleared because this view was hidden or your conversations changed. "
            + "Choose Search to list attachments again.");
        model.CanSearch.Should().BeTrue();
        reads.Should().Be(6);
    }

    [Theory]
    [InlineData("timeout")]
    [InlineData("stopped")]
    public async Task SearchAndOpenTimeoutsAreReportedSeparatelyFromUnknownStopsAndClearTheList(string cause)
    {
        using var storage = new InteractionStorageFixture();
        await storage.InitializeAsync();
        var summary = Summary(storage.Request);
        var failRead = true;
        Exception Interrupted(CancellationToken token) => cause is "timeout"
            ? new global::Kora.Windows.Storage.AttachmentCatalogueTimeoutException(new OperationCanceledException(), token)
            : new OperationCanceledException(token);
        using var model = new AttachmentCatalogueViewModel((query, _, _, token) =>
        {
            if (failRead) { throw Interrupted(token); }
            return Task.FromResult(new SessionAttachmentPage(query, [summary], null, DateTimeOffset.UnixEpoch, 1, new string('a', 64), 1, false));
        }, (_, _, token) => throw Interrupted(token),
            new WindowsSqliteSessionWorkspaceTests.Access(), () => true, NullLogger<AttachmentCatalogueViewModel>.Instance);
        model.SynchronizeAuthority();

        await model.Refresh();
        model.Status.Should().Be(cause is "timeout"
            ? "The search took too long, so Kora stopped it and nothing is shown. This doesn't mean there are no attachments. Choose Search to try again."
            : "The search stopped before it finished, so nothing is shown. The cause isn't known. Choose Search to start again.");
        model.HasRecords.Should().BeFalse();
        model.CanSearch.Should().BeTrue();

        failRead = false;
        await model.Refresh();
        model.Select(summary);
        await model.Navigate();
        model.Status.Should().Be(cause is "timeout"
            ? "Opening the attachment took too long, so Kora stopped and cleared the list. Nothing was opened. "
                + "Choose Search to list attachments again, then open it again."
            : "Opening the attachment stopped before it finished, so the list was cleared. The cause isn't known. "
                + "Choose Search to list attachments again.");
        model.HasRecords.Should().BeFalse();
        model.SelectedRecord.Should().BeNull();
        model.CanSearch.Should().BeTrue();
    }
}

using System.Collections.Concurrent;
using System.Diagnostics;
using AwesomeAssertions;
using Kora.Application.Presentation;
using Kora.Application.Infrastructure;
using Kora.Application.Hosting;
using Kora.Core.Context;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;
using Kora.NativeUxFixture;
using Kora.Tools.Files;
using Kora.Windows.IntegrationTests.Storage;
using Microsoft.Extensions.Logging.Abstractions;
using static Kora.Application.Presentation.IPickerOpenerTarget;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionAttachmentWindowTests
{
    [Theory]
    [InlineData("cancel")]
    [InlineData("stale")]
    [InlineData("audit-failed")]
    [InlineData("selected")]
    public Task AttachmentPickerCannotMintNativeAuthorityUntilSelectionAndOpenerCompletion(string boundary) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var storage = new InteractionStorageFixture();
            await storage.InitializeAsync();
            await WindowsSqliteSessionWorkspaceTests.FinishAsync(storage, HostTaskState.Succeeded);
            var access = new WindowsSqliteSessionWorkspaceTests.Access();
            var sessions = WindowsSqliteSessionWorkspaceTests.Service(storage, access);
            var capture = new Capture();
            var audit = new Audit();
            using var preview = new LocalFilePreview(capture, audit, storage.Time, NullLogger<LocalFilePreview>.Instance);
            var search = new LocalFileSearch(preview, new LocalFileLexicalRetrieval(), audit, storage.Time, NullLogger<LocalFileSearch>.Instance);
            await using var service = new SessionFileAttachmentService(sessions, access,
                new LocalSessionFileAttach(capture, audit, storage.Time, NullLogger<LocalFilePreview>.Instance),
                search, storage.Time, audit, NullLogger<SessionFileAttachmentService>.Instance);
            var target = await storage.Store.ReadMetadataAsync(storage.Request.SessionId, storage.Token);
            var picker = new HeldVoicePicker();
            var failures = new List<string>();
            using var controller = new SessionAttachmentWindowController(failures.Add, service, sessions, access, picker);
            var native = new ConcurrentQueue<Activity>();
            using var listener = new ActivityListener
            {
                ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
                Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
                ActivityStarted = activity =>
                {
                    if (activity.GetTagItem("kora.origin") is "LocalUi") { native.Enqueue(activity); }
                },
            };
            ActivitySource.AddActivityListener(listener);
            using var voice = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
                HostActivityLayer.Desktop, HostOperation.Request);
            var current = true;
            var presented = false;
            var completed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var opening = controller.OpenPickerAsync(target, () => current, () => presented = true,
                () => completed.Task, storage.Token);
            await picker.Started.Task;
            presented.Should().BeTrue();
            picker.Origin.Should().Be(RequestOrigin.ActivatedVoice);
            native.Should().BeEmpty();
            service.Review.Should().BeNull();
            capture.Reads.Should().Be(0);
            picker.Selection.SetResult(boundary is "cancel" ? null : @"C:\Synthetic\source.md");
            if (boundary is not "cancel")
            {
                opening.IsCompleted.Should().BeFalse();
                native.Should().BeEmpty("selection is not proof of the opener's terminal audit");
            }
            if (boundary is "stale") { current = false; }
            completed.SetResult(boundary is not "audit-failed");
            if (boundary is "stale" or "audit-failed")
            { await ((Func<Task>)(async () => await opening)).Should().ThrowAsync<InvalidOperationException>(); }
            else { await opening; }
            if (boundary is "selected")
            {
                native.Should().NotBeEmpty();
                service.Review.Should().NotBeNull("native metadata review still precedes durable-copy consent");
            }
            else
            {
                native.Should().BeEmpty();
                service.Review.Should().BeNull();
            }
            capture.Reads.Should().Be(0);
            storage.Count("session_file").Should().Be(0);
            failures.Should().BeEmpty();
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task NativePickerOwnerJoinsActualSelectionAndWaitsForTerminalAudit(bool stopBeforeReceipt) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new NativeUxFixtureSession(OwnedStorageFixture.ScratchParent());
            await fixture.InitializeAsync();
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var resumed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var nativeWork = false;
            var target = new PickerOpenerTarget("Open one native picker.", static () => true,
                async (current, presented, selected, _) =>
                {
                    presented();
                    await release.Task;
                    resumed.SetResult();
                    try { nativeWork = await selected() && current(); }
                    finally { finished.TrySetResult(); }
                });
            using var port = new App.NativePickerOpeners(fixture.Main, _ => target);
            (await port.CaptureAsync(PickerOpenerCommand.Operation.AttachFile)).Should().BeSameAs(target);
            (await port.PresentAsync(target, static () => true, completion.Task)).Should().Be(PickerOpenerOutcome.Presented);
            port.IsQuiescent.Should().BeFalse();
            (await port.CaptureAsync(PickerOpenerCommand.Operation.ExportAnswer)).Should().BeNull();
            release.SetResult();
            await resumed.Task;
            nativeWork.Should().BeFalse();
            if (stopBeforeReceipt) { await port.StopAsync(); }
            else
            {
                completion.SetResult(true);
                await finished.Task;
                await port.StopAsync();
            }
            nativeWork.Should().Be(!stopBeforeReceipt);
            port.IsQuiescent.Should().BeTrue();
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task NativePickerFaultsAreReportedAndUnexpectedFailuresRemainJoinable(bool unexpected) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new NativeUxFixtureSession(OwnedStorageFixture.ScratchParent());
            await fixture.InitializeAsync();
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var target = new PickerOpenerTarget("Open one native picker.", static () => true,
                async (_, presented, _, _) =>
                {
                    presented();
                    await release.Task;
                    if (unexpected) { throw new NotSupportedException("synthetic unexpected picker failure"); }
                    throw new IOException("synthetic picker failure");
                });
            using var port = new App.NativePickerOpeners(fixture.Main, _ => target);
            (await port.PresentAsync(target, static () => true, Task.FromResult(true)))
                .Should().Be(PickerOpenerOutcome.Presented);
            release.SetResult();
            if (unexpected)
            { await ((Func<Task>)(async () => await port.StopAsync())).Should().ThrowAsync<NotSupportedException>(); }
            else { await port.StopAsync(); }
            port.IsQuiescent.Should().BeTrue();
            fixture.Main.ResponseBody.Should().Contain(unexpected
                ? "The requested operation is not confirmed complete."
                : "Folder or file selection could not be completed. The reason is unknown. No completion is confirmed.");
        });

    private sealed class HeldVoicePicker : IUserFilePicker
    {
        internal TaskCompletionSource<string?> Selection { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal RequestOrigin? Origin { get; private set; }
        public Task<string?> SelectAsync(CancellationToken cancellationToken)
        {
            Origin = HostActivity.RequireCurrent().Request.Origin;
            Started.SetResult();
            return Selection.Task;
        }
    }
}

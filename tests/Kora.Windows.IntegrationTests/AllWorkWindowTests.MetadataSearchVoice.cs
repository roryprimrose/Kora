using System.Collections.Concurrent;
using System.Diagnostics;

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

using AwesomeAssertions;

using Kora.Application.Hosting;
using Kora.Application.Presentation;
using Kora.Core.Commands;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;
using Kora.NativeUxFixture;
using Kora.Windows.IntegrationTests.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class AllWorkWindowTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task AllWorkMetadataVoiceSearchAndClearUseVisibleStateWithoutNavigation(bool hosted) =>
        HeadlessSession.RunAsync(async () =>
        {
            var speech = new ExternalBrowserTests.BrowserSpeech();
            using var native = new NativeUxFixtureSession(OwnedStorageFixture.ScratchParent(), syntheticVoice: true)
            { SpeechOverride = speech };
            await native.InitializeAsync();
            await ClipboardLiteralFindWindowTests.AdmitFindVoice(native);
            using var sessions = new SessionsWindowController(native.Main, native.Sessions, native.Evidence, native.Access,
                NullLogger<SessionsViewModel>.Instance);
            await using var controller = new AllWorkWindowController(native.Main, native.Sessions, native.Access,
                NullLogger<AllWorkViewModel>.Instance, sessions);
            var shell = new Window { Width = 1000, Height = 1000 };
            AllWorkWindow? standalone = null;
            using var opened = Window.WindowOpenedEvent.AddClassHandler<AllWorkWindow>((window, _) => standalone = window);
            if (hosted) { controller.BindWorkbench(() => shell, view => { shell.Content = view; shell.Show(); }); }
            controller.Open();
            var owner = hosted ? shell : standalone!;
            var view = (AllWorkView)owner.Content!;
            var model = controller.CurrentModel!;
            try
            {
                HeadlessSession.SetActivation(owner, true);
                model.QueryKind = SessionListSearchKind.ExactId;
                var query = native.LifecycleTarget!.SessionId.Value.ToString("D");
                model.QueryText = query;
                var field = view.FindControl<TextBox>("MetadataQuery")!;
                field.Focus().Should().BeTrue();
                await SendMetadataSearchVoice(native, "search all work metadata");
                model.Records.Should().ContainSingle().Which.Session.Authority.SessionId.Should().Be(native.LifecycleTarget.SessionId);
                model.QueryText.Should().Be(query);
                model.QueryKind.Should().Be(SessionListSearchKind.ExactId);
                model.SelectedRecord.Should().BeNull();
                model.CanNavigate.Should().BeFalse();
                field.IsFocused.Should().BeTrue();
                speech.Text.Should().NotContain(query);
                native.Main.Transcript.Should().Contain("This page: 1 groups.");
                model.Select(model.Records.Single());
                await SendMetadataSearchVoice(native, "clear all work metadata search");
                model.QueryText.Should().BeEmpty();
                model.Records.Should().BeEmpty();
                model.SelectedRecord.Should().BeNull();
                model.QueryKind.Should().Be(SessionListSearchKind.ExactId);
                speech.Text.Should().Contain("No read or conversation will be opened");
                field.IsFocused.Should().BeTrue();
                HeadlessSession.SetActivation(owner, false);
                await ExternalBrowserTests.SendBrowserVoice(native, native.Main.AssistantName + ", search all work metadata");
                native.Main.Transcript.Should().Contain("couldn't run");
                model.Records.Should().BeEmpty();
            }
            finally { owner.Close(); shell.Close(); }
        });

    [Fact]
    public async Task AllWorkMetadataVoiceKeepsActivatedOriginAndCausalLinkWhileNativeReadStaysLocalUi()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var access = new WindowsSqliteSessionWorkspaceTests.Access();
        var service = WindowsSqliteSessionWorkspaceTests.Service(f, access);
        using var model = new AllWorkViewModel(service, access, NullLogger<AllWorkViewModel>.Instance,
            (_, _, _) => throw new InvalidOperationException("Metadata search cannot navigate."));
        model.QueryKind = SessionListSearchKind.ExactId;
        model.QueryText = f.Request.SessionId.Value.ToString("D");
        var activities = new ConcurrentQueue<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = activities.Enqueue,
        };
        ActivitySource.AddActivityListener(listener);
        using var voice = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
            HostActivityLayer.Application, HostOperation.Request);
        var result = await model.ApplyMetadataSearchVoiceAsync(SessionMetadataSearchVoiceCommand.Operation.Search,
            RequestOrigin.ActivatedVoice, static () => true);
        result!.Count.Should().Be(1);
        var desktop = activities.Single(item => item.Source.Name is "Kora.Desktop");
        desktop.GetTagItem("kora.origin").Should().Be("ActivatedVoice");
        desktop.Links.Should().ContainSingle().Which.Context.Should().Be(voice.Activity!.Context);
        activities.Should().OnlyContain(item => string.Equals(item.GetTagItem("kora.origin") as string, "ActivatedVoice", StringComparison.Ordinal));
        model.Select(model.Records.Single());
        model.SelectedRecord.Should().NotBeNull();
        await model.RefreshAsync();
        activities.Last(item => item.Source.Name is "Kora.Desktop").GetTagItem("kora.origin").Should().Be("LocalUi");
        model.SelectedRecord.Should().BeNull();
        model.QueryText.Should().Be(f.Request.SessionId.Value.ToString("D"));
        voice.Complete(HostOperationOutcome.Completed);
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("clear")]
    [InlineData("query")]
    [InlineData("source")]
    [InlineData("close")]
    [InlineData("admission")]
    [InlineData("order")]
    public async Task AllWorkMetadataVoiceRetiresLatePagesAndJoinsCancellationIgnoringStorage(string boundary)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var held = new GatedWorkStore(f.Store) { Hold = true };
        var access = new WindowsSqliteSessionWorkspaceTests.Access();
        var service = new SessionWorkspaceService(held, new(f.Tasks), access, NullLogger<SessionWorkspaceService>.Instance);
        using var model = new AllWorkViewModel(service, access, NullLogger<AllWorkViewModel>.Instance,
            (_, _, _) => throw new InvalidOperationException("Metadata search cannot navigate."));
        using var voice = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
            HostActivityLayer.Application, HostOperation.Request);
        var admitted = true;
        var read = model.ApplyMetadataSearchVoiceAsync(SessionMetadataSearchVoiceCommand.Operation.Search,
            RequestOrigin.ActivatedVoice, () => admitted);
        await held.Entered.Task.WaitAsync(f.Token);
        try
        {
            if (boundary is "cancel" or "clear")
            {
                var action = boundary is "cancel" ? SessionMetadataSearchVoiceCommand.Operation.Cancel
                    : SessionMetadataSearchVoiceCommand.Operation.Clear;
                (await model.ApplyMetadataSearchVoiceAsync(action, RequestOrigin.ActivatedVoice, static () => true))
                    .Should().NotBeNull();
            }
            if (boundary is "query") { model.QueryText = "new query"; }
            if (boundary is "source") { access.ControlRevision++; }
            if (boundary is "close") { model.Close(); }
            if (boundary is "admission") { admitted = false; }
            if (boundary is "order") { model.Order = SessionWorkOverviewPageOrder.SessionNameAscending; }
            read.IsCompleted.Should().BeFalse("the original read still owns cancellation-ignoring storage");
        }
        finally { held.Release.TrySetResult(); }
        (await read).Should().BeNull();
        model.Records.Should().BeEmpty();
        model.SelectedRecord.Should().BeNull();
        model.CanNavigate.Should().BeFalse();
        held.Writes.Should().Be(0);
        voice.Complete(HostOperationOutcome.Completed);
    }

    [Fact]
    public async Task AllWorkMetadataVoiceNextRetainsTheNativeContinuationAndInvalidOperationsDoNotRead()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var access = new WindowsSqliteSessionWorkspaceTests.Access();
        var service = WindowsSqliteSessionWorkspaceTests.Service(f, access);
        for (var index = 0; index < SessionWorkOverviewPage.MaximumSessions; index++)
        { await service.CreateAsync(new("Private metadata label"), RequestOrigin.LocalUi, f.Token); }
        var store = new GatedWorkStore(f.Store);
        var readService = new SessionWorkspaceService(store, new(f.Tasks), access, NullLogger<SessionWorkspaceService>.Instance);
        using var model = new AllWorkViewModel(readService, access, NullLogger<AllWorkViewModel>.Instance,
            (_, _, _) => throw new InvalidOperationException("Metadata search cannot navigate."));
        using var voice = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
            HostActivityLayer.Application, HostOperation.Request);
        var action = SessionMetadataSearchVoiceCommand.Operation.Next;
        (await model.ApplyMetadataSearchVoiceAsync(action, RequestOrigin.ActivatedVoice, static () => true)).Should().BeNull();
        store.MetadataReads.Should().Be(0);
        var first = await model.ApplyMetadataSearchVoiceAsync(SessionMetadataSearchVoiceCommand.Operation.Search,
            RequestOrigin.ActivatedVoice, static () => true);
        first.Should().NotBeNull();
        model.CanNext.Should().BeTrue();
        (await model.ApplyMetadataSearchVoiceAsync(action, RequestOrigin.ActivatedVoice, static () => true)).Should().NotBeNull();
        store.LastMetadataAfter.Should().NotBeNull();
        model.SelectedRecord.Should().BeNull();
        var reads = store.MetadataReads;
        model.QueryText = " invalid ";
        (await model.ApplyMetadataSearchVoiceAsync(SessionMetadataSearchVoiceCommand.Operation.Search,
            RequestOrigin.ActivatedVoice, static () => true)).Should().BeNull();
        store.MetadataReads.Should().Be(reads);
        voice.Complete(HostOperationOutcome.Completed);
    }

    private static async Task SendMetadataSearchVoice(NativeUxFixtureSession native, string phrase)
    {
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
        {
            if (args.PropertyName is nameof(native.Main.Transcript)
                && native.Main.Transcript.StartsWith("All work metadata command completed.", StringComparison.Ordinal))
            { completed.TrySetResult(); }
        }
        native.Main.PropertyChanged += Changed;
        try
        {
            await ExternalBrowserTests.SendBrowserVoice(native, native.Main.AssistantName + ", " + phrase);
            try { await completed.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken); }
            catch (TimeoutException exception)
            { throw new InvalidOperationException("Metadata command did not complete: " + native.Main.Transcript, exception); }
        }
        finally { native.Main.PropertyChanged -= Changed; }
    }
}

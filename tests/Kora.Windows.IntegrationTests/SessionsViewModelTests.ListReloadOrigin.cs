using System.Diagnostics;
using System.Reflection;
using System.Text.Json;

using Avalonia.Controls;
using Avalonia.Threading;

using AwesomeAssertions;

using Kora.Application.Dependencies;
using Kora.Application.Diagnostics;
using Kora.Application.Hosting;
using Kora.Core.Auditing;
using Kora.Core.Commands;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;
using Kora.Windows.IntegrationTests.Storage;
using Kora.Windows.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsViewModelTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task NativeCancellationOfVoiceSearchOwnsRecoveryAndLinksBothCommands(bool clear) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            var store = new HeldStore();
            var access = new WindowsSqliteSessionWorkspaceTests.Access { CanControl = false };
            var service = new SessionWorkspaceService(store, new(f.Tasks), access, NullLogger<SessionWorkspaceService>.Instance);
            var model = ReloadOriginModel(f, service, access);
            var roots = new List<Activity>();
            using var listener = ReloadOriginListener(roots);
            using var voice = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
                HostActivityLayer.Application, HostOperation.Request);
            try
            {
                model.ListQuery = "needle";
                var read = model.ApplyListSearchVoiceAsync(SessionMetadataSearchVoiceCommand.Operation.Search,
                    false, RequestOrigin.ActivatedVoice, static () => true);
                store.Reads.Should().Be(1);
                var search = roots.Last();
                if (clear) { model.ClearListSearch(); }
                else { model.CancelListSearch(); }
                var cancel = roots.Last();
                cancel.GetTagItem("kora.origin").Should().Be(nameof(RequestOrigin.LocalUi));
                read.IsCompleted.Should().BeFalse();
                store.Completion.TrySetResult(new([], null));
                (await read).Should().BeNull();
                await model.ReloadListAsync();
                model.CanCancelListSearch.Should().BeFalse();
                model.SelectedSessionRecord.Should().BeNull();
                var reload = roots.Last();
                reload.Should().NotBeSameAs(cancel);
                reload.ParentId.Should().BeNull();
                reload.GetTagItem("kora.origin").Should().Be(nameof(RequestOrigin.LocalUi));
                reload.Links.Should().Contain(link => link.Context == cancel.Context);
                reload.Links.Should().Contain(link => link.Context == search.Context);
                search.GetTagItem("kora.origin").Should().Be(nameof(RequestOrigin.ActivatedVoice));
                search.GetTagItem("kora.outcome").Should().Be(nameof(HostOperationOutcome.Cancelled));
                store.ControlCalls.Should().Be(0);
                voice.Complete(HostOperationOutcome.Completed);
            }
            finally
            {
                store.Completion.TrySetResult(new([], null));
                model.Close();
                await model.JoinStoreWorkAsync();
            }
        });

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public Task VoiceRecoveryReloadKeepsTheFailedOperationOriginAndLink(bool dispatchControl, bool cancelled) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            var access = new WindowsSqliteSessionWorkspaceTests.Access();
            var service = WindowsSqliteSessionWorkspaceTests.Service(f, access);
            var model = ReloadOriginModel(f, service, access);
            var roots = new List<Activity>();
            using var listener = ReloadOriginListener(roots);
            try
            {
                await model.RefreshAsync();
                // The dispatch-control privacy failure is distinct from its queue-only recovery.
                access.CanInspect = !dispatchControl;
                await RunReloadRecovery(model, dispatchControl, cancelled);
                var failed = roots.Last();
                failed.GetTagItem("kora.origin").Should().Be(nameof(RequestOrigin.ActivatedVoice));
                failed.GetTagItem("kora.outcome").Should().Be(cancelled && !dispatchControl
                    ? nameof(HostOperationOutcome.Cancelled) : nameof(HostOperationOutcome.Failed));
                model.Sessions.Should().BeEmpty();
                access.CanInspect = true;
                await model.ReloadListAsync();
                var reload = roots.Last();
                reload.Should().NotBeSameAs(failed);
                reload.ParentId.Should().BeNull("a deferred reload is a linked root, never a fabricated child");
                reload.GetTagItem("kora.origin").Should().Be(nameof(RequestOrigin.ActivatedVoice));
                reload.Links.Should().Contain(link => link.Context == failed.Context);
                model.Sessions.Should().NotBeEmpty();
            }
            finally { model.Close(); await model.JoinStoreWorkAsync(); }
        });

    [Theory]
    [InlineData(RequestOrigin.ActivatedVoice, false)]
    [InlineData(RequestOrigin.ActivatedVoice, true)]
    [InlineData(RequestOrigin.LocalUi, false)]
    [InlineData(RequestOrigin.LocalUi, true)]
    public Task AutomaticReloadSelectionKeepsTheTriggerThroughTheWorkbenchAndAuditedCreate(
        RequestOrigin origin, bool create) => HeadlessSession.RunAsync(async () =>
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        var access = new WindowsSqliteSessionWorkspaceTests.Access();
        var service = WindowsSqliteSessionWorkspaceTests.Service(f, access);
        if (create) { await service.ChangeLifecycleAsync(f.Request.SessionId, new(1), false, RequestOrigin.LocalUi, f.Token); }
        var admission = new ReloadOriginNoAdmission();
        var conversation = new SessionConversationService(f.Store, f.Store, service, access, admission, f.Time,
            NullLogger<SessionConversationService>.Instance);
        var model = ReloadOriginModel(f, service, access, conversation);
        var view = new SessionInteractionView { DataContext = model };
        var window = new Window { Content = view };
        var roots = new List<Activity>();
        using var listener = ReloadOriginListener(roots);
        var applicationRoots = new List<Activity>();
        using var applicationListener = new ActivityListener
        {
            ShouldListenTo = source => string.Equals(source.Name, "Kora.Application", StringComparison.Ordinal),
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStarted = activity =>
            {
                if (activity.ParentId is null) { applicationRoots.Add(activity); }
            },
        };
        ActivitySource.AddActivityListener(applicationListener);
        try
        {
            window.Show();
            view.KeepChatSelected();
            ActivityContext cause;
            using (var trigger = HostActivity.BeginRoot(HostRequest.Create(origin), HostActivityLayer.Application, HostOperation.Request))
            {
                cause = trigger.Activity!.Context;
                model.RequestListReload();
                trigger.Complete(HostOperationOutcome.Completed);
            }
            await model.ReloadListAsync();
            await view.AutomaticSelection.WaitAsync(TimeSpan.FromSeconds(30), f.Token);
            model.SelectedSessionRecord.Should().NotBeNull(model.Status);
            model.SelectedSessionRecord!.Authority.IsActive.Should().BeTrue();
            model.CanCompose.Should().BeTrue(model.ConversationStatus);
            if (create) { model.SelectedSessionRecord.Authority.SessionId.Should().NotBe(f.Request.SessionId); }
            else { model.SelectedSessionRecord.Authority.SessionId.Should().Be(f.Request.SessionId); }
            roots.Should().NotBeEmpty();
            roots.Should().OnlyContain(activity => Equals(activity.GetTagItem("kora.origin"), origin.ToString()));
            roots.First().Links.Should().Contain(link => link.Context == cause);
            roots.Where(activity => activity.Links.Any(link => link.Context == cause)).Should().HaveCountGreaterThan(1);
            if (origin == RequestOrigin.ActivatedVoice)
            {
                model.Status.Should().Be(create
                    ? $"{AssistantNameDisplay.Current.Name} started a new conversation."
                    : $"{AssistantNameDisplay.Current.Name} opened the most recent active conversation.");
                model.Status.Should().NotContain("Test conversation");
            }
            if (create)
            {
                model.SelectedSessionRecord.Metadata!.NameSource.Should().Be(SessionNameSource.AutomaticPlaceholder);
                (await f.Store.ReadMetadataAsync(model.SelectedSessionRecord.Authority.SessionId, f.Token))
                    .Should().Be(model.SelectedSessionRecord);
                using var connection = f.OpenRaw();
                using var query = connection.CreateCommand();
                query.CommandText = """
                    SELECT envelope FROM security_audit_events
                    WHERE json_extract(envelope,'$.Audit.ActionId')='session.title.placeholder';
                    """;
                using var rows = query.ExecuteReader();
                var count = 0;
                while (rows.Read())
                {
                    using var envelope = JsonDocument.Parse(rows.GetString(0));
                    envelope.RootElement.GetProperty("Audit").GetProperty("Initiator").GetInt32().Should().Be(
                        (int)(origin == RequestOrigin.ActivatedVoice
                            ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.TypedCommand));
                    envelope.RootElement.GetProperty("Audit").GetProperty("Outcome").GetInt32().Should()
                        .Be((int)SecurityAuditOutcome.Succeeded);
                    envelope.RootElement.GetProperty("Request").GetProperty("Origin").GetInt32().Should().Be((int)origin);
                    var traceId = envelope.RootElement.GetProperty("TraceId").GetString();
                    var createRoot = applicationRoots.Should().ContainSingle(activity =>
                        activity.TraceId.ToHexString() == traceId).Which;
                    createRoot.GetTagItem("kora.origin").Should().Be(origin.ToString());
                    createRoot.Links.Should().Contain(link => link.Context == cause,
                        "the authoritative create audit must stay causally linked to the reload trigger");
                    count++;
                }
                count.Should().Be(1, "one committed create retains one authoritative success receipt");
            }
            admission.Calls.Should().Be(0);
            f.Count("conversation_messages").Should().Be(0);
        }
        finally
        {
            model.Close();
            await model.JoinStoreWorkAsync();
            window.Close();
        }
    });

    [Fact]
    public Task PendingReloadRepostKeepsItsVoiceCauseAfterANativeOperation() => HeadlessSession.RunAsync(async () =>
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var access = new WindowsSqliteSessionWorkspaceTests.Access();
        var model = ReloadOriginModel(f, WindowsSqliteSessionWorkspaceTests.Service(f, access), access);
        var roots = new List<Activity>();
        using var listener = ReloadOriginListener(roots);
        try
        {
            ActivityContext cause;
            using (var voice = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
                HostActivityLayer.Application, HostOperation.Request))
            {
                cause = voice.Activity!.Context;
                model.RequestListReload();
                voice.Complete(HostOperationOutcome.Completed);
            }
            await model.RefreshAsync();
            roots.Clear();
            await model.ReloadListAsync();
            var reload = roots.Should().ContainSingle().Which;
            reload.GetTagItem("kora.origin").Should().Be(nameof(RequestOrigin.ActivatedVoice));
            reload.Links.Should().Contain(link => link.Context == cause);
        }
        finally { model.Close(); await model.JoinStoreWorkAsync(); }
    });

    [Fact]
    public Task NativeClicksStayLocalUiEvenInsideAnUnrelatedVoiceScope() => HeadlessSession.RunAsync(async () =>
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var access = new WindowsSqliteSessionWorkspaceTests.Access();
        var service = WindowsSqliteSessionWorkspaceTests.Service(f, access);
        var model = ReloadOriginModel(f, service, access);
        var roots = new List<Activity>();
        using var listener = ReloadOriginListener(roots);
        try
        {
            using var voice = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
                HostActivityLayer.Application, HostOperation.Request);
            await model.RefreshAsync();
            await model.OpenAsync(model.Sessions.Single());
            await model.NewChatAsync();
            roots.Should().NotBeEmpty();
            roots.Should().OnlyContain(activity => Equals(activity.GetTagItem("kora.origin"), nameof(RequestOrigin.LocalUi)));
            voice.Complete(HostOperationOutcome.Completed);
        }
        finally { model.Close(); await model.JoinStoreWorkAsync(); }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task HostChangeNotificationStaysLocalUiButDoesNotDowngradeAPendingVoiceTrigger(bool pendingVoice) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            var access = new WindowsSqliteSessionWorkspaceTests.Access();
            var service = WindowsSqliteSessionWorkspaceTests.Service(f, access);
            var model = ReloadOriginModel(f, service, access);
            var roots = new List<Activity>();
            using var listener = ReloadOriginListener(roots);
            try
            {
                await model.RefreshAsync();
                roots.Clear();
                using (var voice = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
                    HostActivityLayer.Application, HostOperation.Request))
                {
                    if (pendingVoice) { model.RequestListReload(); }
                    await service.CreateAsync(new("Changed elsewhere"), RequestOrigin.ActivatedVoice, f.Token);
                    voice.Complete(HostOperationOutcome.Completed);
                }
                Dispatcher.UIThread.RunJobs();
                await model.ListReloadOperation.WaitAsync(TimeSpan.FromSeconds(30), f.Token);
                Dispatcher.UIThread.RunJobs();
                await model.ListReloadOperation.WaitAsync(TimeSpan.FromSeconds(30), f.Token);
                roots.Should().NotBeEmpty();
                roots.First().GetTagItem("kora.origin").Should().Be(pendingVoice
                    ? nameof(RequestOrigin.ActivatedVoice) : nameof(RequestOrigin.LocalUi));
                if (!pendingVoice) { roots.Should().OnlyContain(activity => !activity.Links.Any()); }
            }
            finally { model.Close(); await model.JoinStoreWorkAsync(); }
        });

    private static SessionsViewModel ReloadOriginModel(InteractionStorageFixture f, SessionWorkspaceService service,
        WindowsSqliteSessionWorkspaceTests.Access access, SessionConversationService? conversation = null)
    {
        var sink = new WindowsSqliteEvidenceSink(f.Paths);
        sink.Initialize();
        return new(service,
            new(new WindowsSqliteEvidenceReader(sink), access, f.Time, NullLogger<DurableEvidenceQuery>.Instance),
            access, NullLogger<SessionsViewModel>.Instance, conversation: conversation);
    }

    private static ActivityListener ReloadOriginListener(List<Activity> roots)
    {
        var listener = new ActivityListener
        {
            ShouldListenTo = source => string.Equals(source.Name, "Kora.Desktop", StringComparison.Ordinal),
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStarted = roots.Add,
        };
        ActivitySource.AddActivityListener(listener);
        return listener;
    }

    private static Task RunReloadRecovery(SessionsViewModel model, bool dispatchControl, bool cancelled)
    {
        // The shared private recovery seam is needed to exercise privacy loss on the dispatch-control branch.
        var run = typeof(SessionsViewModel).GetMethod("RunAsync", BindingFlags.Instance | BindingFlags.NonPublic)!;
        Func<Task> fail = () => cancelled ? Task.FromCanceled(new CancellationToken(true))
            : Task.FromException(new IOException("Deterministic recovery failure."));
        return (Task)run.Invoke(model, [fail, false, null, false, dispatchControl, RequestOrigin.ActivatedVoice, null, null, false, null, string.Empty])!;
    }

    private sealed class ReloadOriginNoAdmission : IModelTurnAdmission
    {
        internal int Calls { get; private set; }
        public bool IsQuiescent => true;
        public Task<ModelTurnAdmission> AdmitAsync(ModelTurnChoice choice, ModelContextEnvelope context,
            ModelHandoffReview? review, CancellationToken token)
        {
            Calls++;
            throw new InvalidOperationException("Automatic navigation must never admit a model turn.");
        }
    }
}

using System.Diagnostics;

using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Interactivity;

using AwesomeAssertions;

using Kora.Application.Dependencies;
using Kora.Application.Diagnostics;
using Kora.Application.Hosting;
using Kora.Application.Presentation;
using Kora.Core.Authorization;
using Kora.Core.Commands;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Storage;
using Kora.NativeUxFixture;
using Kora.Windows.IntegrationTests.Storage;
using Kora.Windows.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests.Voice;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class SessionsListSearchTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task NewChatAcceptsInputWhileTheListIsHeldAndLateResultsNeverReplaceANewerChat(bool fail) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var store = new HeldStore(f.Store) { Fail = fail };
            var access = new WindowsSqliteSessionWorkspaceTests.Access();
            var service = new SessionWorkspaceService(store, new(f.Tasks), access, NullLogger<SessionWorkspaceService>.Instance);
            var admission = new NoAdmission();
            var conversation = new SessionConversationService(f.Store, f.Store,
                WindowsSqliteSessionWorkspaceTests.Service(f, access), access, admission, f.Time,
                NullLogger<SessionConversationService>.Instance);
            var model = Model(f, service, access, conversation);
            var view = new SessionInteractionView { DataContext = model };
            var window = new Window { Content = view, Width = 1100, Height = 800 };
            try
            {
                window.Show();
                window.UpdateLayout();
                var create = view.FindControl<Button>("NewConversation")!;
                create.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await store.Entered.Task.WaitAsync(f.Token);
                view.Operation.IsCompletedSuccessfully.Should().BeTrue("a list read cannot hold the new composer");
                var first = model.SelectedSessionRecord!;
                view.FindControl<ListBox>("ActiveSessionList")!.SelectedItem.Should().Be(first);
                view.FindControl<TextBox>("SessionComposer")!.IsFocused.Should().BeTrue();
                window.KeyTextInput("first");
                model.ComposerBody.Should().Be("first");
                model.CanSubmitConversation.Should().BeTrue();
                if (!fail)
                {
                    create.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await view.Operation.WaitAsync(f.Token);
                    model.SelectedSessionRecord.Should().NotBe(first);
                    window.KeyTextInput("second");
                }
                var current = model.SelectedSessionRecord!;
                store.Release.SetResult();
                await model.ListReloadOperation.WaitAsync(f.Token);
                model.SelectedSessionRecord.Should().Be(current);
                model.ComposerBody.Should().Be(fail ? "first" : "second");
                model.CanSubmitConversation.Should().BeTrue();
                admission.Calls.Should().Be(0);
            }
            finally
            {
                store.Release.TrySetResult();
                window.Close();
                model.Close();
                await model.JoinStoreWorkAsync();
            }
        });

    [Theory]
    [InlineData("search session list")]
    [InlineData("next session list search")]
    [InlineData("cancel session list search")]
    [InlineData("clear session list search")]
    public Task ExpandedGenericSearchDoesNotRunTheRetiredMetadataVoiceRoute(string phrase) =>
        HeadlessSession.RunAsync(async () =>
        {
            var speech = new ExternalBrowserTests.BrowserSpeech();
            using var native = new NativeUxFixtureSession(OwnedStorageFixture.ScratchParent(), syntheticVoice: true)
            { SpeechOverride = speech };
            await native.InitializeAsync();
            await ClipboardLiteralFindWindowTests.AdmitFindVoice(native);
            var admission = new NoAdmission();
            var service = new SessionConversationService(native.Interactions, native.Interactions, native.Sessions,
                native.Access, admission, TimeProvider.System, NullLogger<SessionConversationService>.Instance);
            var model = new SessionsViewModel(native.Sessions, native.Evidence, native.Access,
                NullLogger<SessionsViewModel>.Instance, conversation: service);
            var window = new ResponseWindow(native.Main);
            window.AttachSessions(model, new(model));
            var view = window.SessionView;
            try
            {
                window.ShowSessions(expanded: true);
                HeadlessSession.SetActivation(window, true);
                view.FindControl<ToggleButton>("ToggleSessionSearch")!.IsChecked = true;
                var field = view.FindControl<TextBox>("ContentQuery")!;
                field.Focus().Should().BeTrue();
                field.Text = "Private list needle";
                await model.ContentSearchOperation;
                await ExternalBrowserTests.SendBrowserVoice(native, native.Main.AssistantName + ", " + phrase);
                model.ContentQuery.Should().Be("Private list needle");
                speech.Text.Should().NotContain("Private list needle");
                model.ListQuery.Should().BeEmpty();
                model.SelectedSessionRecord.Should().BeNull();
                native.Main.Transcript.Should().Contain("couldn't run").And.Contain("Search sessions")
                    .And.Contain("No other request was dispatched.");
                admission.Calls.Should().Be(0);
            }
            finally { model.Close(); await model.JoinStoreWorkAsync(); window.Close(); }
        });

    [Theory]
    [InlineData(RequestOrigin.ActivatedVoice)]
    [InlineData(RequestOrigin.LocalUi)]
    public Task SearchNextAndClearKeepTheirOwnOriginAndVoiceCausalLinks(RequestOrigin origin) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            var access = new WindowsSqliteSessionWorkspaceTests.Access();
            var service = WindowsSqliteSessionWorkspaceTests.Service(f, access);
            for (var index = 0; index < 27; index++)
            { await service.CreateAsync(new("Private matching session"), RequestOrigin.LocalUi, f.Token); }
            var model = Model(f, service, access);
            var roots = new List<Activity>();
            using var listener = Listen(roots);
            using var voice = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
                HostActivityLayer.Application, HostOperation.Request);
            try
            {
                model.ListQuery = "Private matching session";
                if (origin == RequestOrigin.ActivatedVoice)
                {
                    (await Apply(model, SessionMetadataSearchVoiceCommand.Operation.Search))!.Count.Should().Be(25);
                    model.CanNextListSearch.Should().BeTrue();
                    (await Apply(model, SessionMetadataSearchVoiceCommand.Operation.Next))!.Count.Should().Be(2);
                    (await Apply(model, SessionMetadataSearchVoiceCommand.Operation.Clear)).Should().NotBeNull();
                }
                else
                {
                    await model.SearchListAsync();
                    model.Sessions.Should().HaveCount(25);
                    await model.SearchListAsync(next: true);
                    model.Sessions.Should().HaveCount(2);
                    // A native click is outside the unrelated voice operation.
                    using var click = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
                        HostActivityLayer.Application, HostOperation.Request);
                    model.ClearListSearch();
                    click.Complete(HostOperationOutcome.Completed);
                }
                await model.ReloadListAsync();
                roots.Should().NotBeEmpty();
                roots.Should().OnlyContain(item => Equals(item.GetTagItem("kora.origin"), origin.ToString()));
                if (origin == RequestOrigin.ActivatedVoice)
                { roots.Should().OnlyContain(item => item.Links.Any()); }
                model.ListQuery.Should().BeEmpty();
                model.SelectedSessionRecord.Should().BeNull();
                voice.Complete(HostOperationOutcome.Completed);
            }
            finally { model.Close(); await model.JoinStoreWorkAsync(); }
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task ClearingVoiceSearchCarriesTheTriggerThroughAutomaticOpenOrAuditedCreate(bool create) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var access = new WindowsSqliteSessionWorkspaceTests.Access();
            var service = WindowsSqliteSessionWorkspaceTests.Service(f, access);
            if (create) { await service.ChangeLifecycleAsync(f.Request.SessionId, new(1), false, RequestOrigin.LocalUi, f.Token); }
            var admission = new NoAdmission();
            var conversation = new SessionConversationService(f.Store, f.Store, service, access, admission, f.Time,
                NullLogger<SessionConversationService>.Instance);
            var model = Model(f, service, access, conversation);
            var view = new SessionInteractionView { DataContext = model };
            var window = new Window { Content = view };
            var roots = new List<Activity>();
            using var listener = Listen(roots);
            try
            {
                window.Show();
                view.KeepChatSelected();
                model.ListQuery = "no matching conversation";
                using var voice = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
                    HostActivityLayer.Application, HostOperation.Request);
                (await Apply(model, SessionMetadataSearchVoiceCommand.Operation.Search))!.Count.Should().Be(0);
                model.SelectedSessionRecord.Should().BeNull();
                (await Apply(model, SessionMetadataSearchVoiceCommand.Operation.Clear)).Should().NotBeNull();
                await model.ReloadListAsync();
                await view.AutomaticSelection.WaitAsync(TimeSpan.FromSeconds(30), f.Token);
                model.SelectedSessionRecord.Should().NotBeNull(model.Status);
                if (create) { model.SelectedSessionRecord!.Authority.SessionId.Should().NotBe(f.Request.SessionId); }
                else { model.SelectedSessionRecord!.Authority.SessionId.Should().Be(f.Request.SessionId); }
                roots.Should().OnlyContain(item => Equals(item.GetTagItem("kora.origin"), "ActivatedVoice"));
                roots.Where(item => item.Links.Any()).Should().HaveCountGreaterThan(2);
                if (create)
                {
                    model.SelectedSessionRecord!.Metadata!.NameSource.Should().Be(SessionNameSource.AutomaticPlaceholder);
                    (await f.Store.ReadMetadataAsync(model.SelectedSessionRecord.Authority.SessionId, f.Token))
                        .Should().Be(model.SelectedSessionRecord);
                    using var connection = f.OpenRaw();
                    using var query = connection.CreateCommand();
                    query.CommandText = """
                        SELECT count(*) FROM security_audit_events
                        WHERE json_extract(envelope,'$.Audit.ActionId')='session.title.placeholder'
                        AND json_extract(envelope,'$.Request.Origin')=$origin
                        AND json_extract(envelope,'$.Audit.Initiator')=$initiator
                        AND json_extract(envelope,'$.Audit.Outcome')=$outcome;
                        """;
                    query.Parameters.AddWithValue("$origin", (int)RequestOrigin.ActivatedVoice);
                    query.Parameters.AddWithValue("$initiator", (int)Kora.Core.Auditing.SecurityAuditInitiator.VoiceCommand);
                    query.Parameters.AddWithValue("$outcome", (int)Kora.Core.Auditing.SecurityAuditOutcome.Succeeded);
                    Convert.ToInt32(query.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture).Should().Be(1);
                }
                admission.Calls.Should().Be(0);
                f.Count("conversation_messages").Should().Be(0);
                voice.Complete(HostOperationOutcome.Completed);
            }
            finally { model.Close(); await model.JoinStoreWorkAsync(); window.Close(); }
        });

    [Theory]
    [InlineData("cancel")]
    [InlineData("clear")]
    [InlineData("failure")]
    [InlineData("admission")]
    public Task VoiceSearchRecoveryRetainsOriginAndJoinsTheOriginalRead(string boundary) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            var store = new HeldStore(f.Store);
            var access = new WindowsSqliteSessionWorkspaceTests.Access();
            var service = new SessionWorkspaceService(store, new(f.Tasks), access, NullLogger<SessionWorkspaceService>.Instance);
            var model = Model(f, service, access);
            var roots = new List<Activity>();
            using var listener = Listen(roots);
            var admitted = true;
            using var voice = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
                HostActivityLayer.Application, HostOperation.Request);
            try
            {
                model.ListQuery = "needle";
                var read = model.ApplyListSearchVoiceAsync(SessionMetadataSearchVoiceCommand.Operation.Search, false,
                    RequestOrigin.ActivatedVoice, () => admitted);
                await store.Entered.Task.WaitAsync(f.Token);
                if (boundary is "cancel" or "clear")
                {
                    var action = boundary is "cancel" ? SessionMetadataSearchVoiceCommand.Operation.Cancel : SessionMetadataSearchVoiceCommand.Operation.Clear;
                    (await Apply(model, action)).Should().NotBeNull();
                }
                if (boundary is "failure") { store.Fail = true; }
                if (boundary is "admission") { admitted = false; }
                read.IsCompleted.Should().BeFalse("cancellation does not join cancellation-ignoring storage");
                store.Release.TrySetResult();
                (await read).Should().BeNull();
                await model.ReloadListAsync();
                model.SelectedSessionRecord.Should().BeNull();
                roots.Should().HaveCountGreaterThan(2);
                roots.Should().OnlyContain(item => Equals(item.GetTagItem("kora.origin"), "ActivatedVoice") && item.Links.Any());
                var outcome = boundary is "failure" ? "Failed" : "Cancelled";
                roots.Should().Contain(item => Equals(item.GetTagItem("kora.outcome"), outcome));
                voice.Complete(HostOperationOutcome.Completed);
            }
            finally { store.Release.TrySetResult(); model.Close(); await model.JoinStoreWorkAsync(); }
        });

    [Theory]
    [InlineData(SessionMetadataSearchVoiceCommand.Operation.Cancel, false)]
    [InlineData(SessionMetadataSearchVoiceCommand.Operation.Cancel, true)]
    [InlineData(SessionMetadataSearchVoiceCommand.Operation.Clear, false)]
    [InlineData(SessionMetadataSearchVoiceCommand.Operation.Clear, true)]
    public Task VoiceCancelsNativeSearchAndOwnsRecoveryThroughAutomaticOpenOrCreate(
        SessionMetadataSearchVoiceCommand.Operation action, bool create) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var store = new HeldStore(f.Store);
            var access = new WindowsSqliteSessionWorkspaceTests.Access();
            var service = new SessionWorkspaceService(store, new(f.Tasks), access, NullLogger<SessionWorkspaceService>.Instance);
            if (create)
            {
                await WindowsSqliteSessionWorkspaceTests.Service(f, access)
                    .ChangeLifecycleAsync(f.Request.SessionId, new(1), false, RequestOrigin.LocalUi, f.Token);
            }
            var admission = new NoAdmission();
            var conversation = new SessionConversationService(f.Store, f.Store,
                WindowsSqliteSessionWorkspaceTests.Service(f, access), access, admission, f.Time,
                NullLogger<SessionConversationService>.Instance);
            var model = Model(f, service, access, conversation);
            var view = new SessionInteractionView { DataContext = model };
            var window = new Window { Content = view };
            var roots = new List<Activity>();
            using var listener = Listen(roots);
            try
            {
                window.Show();
                view.KeepChatSelected();
                model.ListQuery = "needle";
                var read = model.SearchListAsync();
                await store.Entered.Task.WaitAsync(f.Token);
                var search = roots.Should().ContainSingle().Which;
                using var voice = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
                    HostActivityLayer.Application, HostOperation.Request);
                model.ListSearchVoiceUnavailableReason(action, false).Should().BeNull();
                model.ListSearchVoiceReadback(action, "Sessions list").Should()
                    .Contain("started on screen").And.Contain("automatic selection may").And.NotContain("needle");
                (await Apply(model, action)).Should().NotBeNull();
                var cancel = roots.Last();
                model.ListQuery.Should().Be(action == SessionMetadataSearchVoiceCommand.Operation.Clear ? "" : "needle");
                store.ReadToken.IsCancellationRequested.Should().BeTrue();
                read.IsCompleted.Should().BeFalse("requesting cancellation must not release the owned store read");
                store.Release.TrySetResult();
                await read;
                await model.ReloadListAsync();
                await view.AutomaticSelection.WaitAsync(TimeSpan.FromSeconds(30), f.Token);
                model.CanCancelListSearch.Should().BeFalse();
                model.SelectedSessionRecord.Should().NotBeNull(model.Status);
                model.CanCompose.Should().BeTrue(model.ConversationStatus);
                if (create) { model.SelectedSessionRecord!.Authority.SessionId.Should().NotBe(f.Request.SessionId); }
                else { model.SelectedSessionRecord!.Authority.SessionId.Should().Be(f.Request.SessionId); }
                search.GetTagItem("kora.origin").Should().Be(nameof(RequestOrigin.LocalUi));
                search.GetTagItem("kora.outcome").Should().Be(nameof(HostOperationOutcome.Cancelled));
                roots.Skip(1).Should().OnlyContain(item =>
                    Equals(item.GetTagItem("kora.origin"), nameof(RequestOrigin.ActivatedVoice)));
                roots.Skip(2).Where(item => item.Links.Any()).Should().HaveCountGreaterThan(2)
                    .And.OnlyContain(item => item.Links.Any(link => link.Context == cancel.Context)
                    && item.Links.Any(link => link.Context == search.Context));
                if (create)
                {
                    model.SelectedSessionRecord!.Metadata!.NameSource.Should().Be(SessionNameSource.AutomaticPlaceholder);
                    (await f.Store.ReadMetadataAsync(model.SelectedSessionRecord.Authority.SessionId, f.Token))
                        .Should().Be(model.SelectedSessionRecord);
                    using var connection = f.OpenRaw();
                    using var query = connection.CreateCommand();
                    query.CommandText = """
                        SELECT count(*) FROM security_audit_events
                        WHERE json_extract(envelope,'$.Audit.ActionId')='session.title.placeholder'
                        AND json_extract(envelope,'$.Request.Origin')=$origin
                        AND json_extract(envelope,'$.Audit.Initiator')=$initiator
                        AND json_extract(envelope,'$.Audit.Outcome')=$outcome;
                        """;
                    query.Parameters.AddWithValue("$origin", (int)RequestOrigin.ActivatedVoice);
                    query.Parameters.AddWithValue("$initiator", (int)Kora.Core.Auditing.SecurityAuditInitiator.VoiceCommand);
                    query.Parameters.AddWithValue("$outcome", (int)Kora.Core.Auditing.SecurityAuditOutcome.Succeeded);
                    Convert.ToInt32(query.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture).Should().Be(1);
                }
                admission.Calls.Should().Be(0);
                f.Count("conversation_messages").Should().Be(0);
                voice.Complete(HostOperationOutcome.Completed);
            }
            finally { store.Release.TrySetResult(); model.Close(); await model.JoinStoreWorkAsync(); window.Close(); }
        });

    [Fact]
    public Task ClearReadbackDistinguishesAppliedSearchAndRetiresCapturedSources() => HeadlessSession.RunAsync(async () =>
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var access = new WindowsSqliteSessionWorkspaceTests.Access();
        var model = Model(f, WindowsSqliteSessionWorkspaceTests.Service(f, access), access);
        try
        {
            model.ListQuery = "needle";
            var current = model.CaptureListSearchVoiceAdmission();
            model.ListSearchVoiceReadback(SessionMetadataSearchVoiceCommand.Operation.Clear, "Sessions list")
                .Should().Be("Clear the session list search.");
            using var voice = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
                HostActivityLayer.Application, HostOperation.Request);
            await Apply(model, SessionMetadataSearchVoiceCommand.Operation.Search);
            current().Should().BeFalse();
            model.ListSearchVoiceReadback(SessionMetadataSearchVoiceCommand.Operation.Clear, "Sessions list")
                .Should().Contain("reload").And.Contain("may").And.NotContain("most recent");
            var applied = model.CaptureListSearchVoiceAdmission();
            model.ListQuery = "changed";
            applied().Should().BeFalse();
            voice.Complete(HostOperationOutcome.Completed);
        }
        finally { model.Close(); await model.JoinStoreWorkAsync(); }
    });

    private static Task<SessionMetadataSearchVoiceTarget.Outcome?> Apply(SessionsViewModel model,
        SessionMetadataSearchVoiceCommand.Operation action) => model.ApplyListSearchVoiceAsync(action, false,
            RequestOrigin.ActivatedVoice, static () => true);

    private static SessionsViewModel Model(InteractionStorageFixture f, SessionWorkspaceService service,
        WindowsSqliteSessionWorkspaceTests.Access access, SessionConversationService? conversation = null)
    {
        var sink = new WindowsSqliteEvidenceSink(f.Paths);
        sink.Initialize();
        return new(service, new(new WindowsSqliteEvidenceReader(sink), access, f.Time, NullLogger<DurableEvidenceQuery>.Instance),
            access, NullLogger<SessionsViewModel>.Instance, conversation: conversation);
    }

    private static ActivityListener Listen(List<Activity> roots)
    {
        var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name is "Kora.Desktop",
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStarted = roots.Add,
        };
        ActivitySource.AddActivityListener(listener);
        return listener;
    }

    private sealed class NoAdmission : IModelTurnAdmission
    {
        internal int Calls { get; private set; }
        public bool IsQuiescent => true;
        public Task<ModelTurnAdmission> AdmitAsync(ModelTurnChoice choice, ModelContextEnvelope context, ModelHandoffReview? review,
            CancellationToken token)
        { Calls++; throw new InvalidOperationException("List search cannot admit a model."); }
    }

    private sealed class HeldStore(WindowsSqliteHostInteractionStore store) :
        ISessionWorkspaceStore, ISessionRetentionControlStore, ISessionWorkStore
    {
        public ValueTask<long> ValidatePassiveInspectionAsync(CancellationToken token) =>
            store.ValidatePassiveInspectionAsync(token);
        public ValueTask<SessionRetentionObservation> ReadRetentionObservationAsync(HostId<SessionIdentity> session,
            CancellationToken token) => store.ReadRetentionObservationAsync(session, token);
        public ValueTask<SessionRetentionObservation> SetRetentionHoldAsync(HostRequest request,
            SessionRetentionObservation expected, bool perpetual, Func<bool> admitted, CancellationToken token) =>
            store.SetRetentionHoldAsync(request, expected, perpetual, admitted, token);
        public ValueTask<SessionWorkSnapshot> ReadWorkAsync(HostId<SessionIdentity> session, long admissionRevision,
            SessionQueueLimits limits, CancellationToken token) => store.ReadWorkAsync(session, admissionRevision, limits, token);
        internal TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal CancellationToken ReadToken { get; private set; }
        internal bool Fail { get; set; }
        private bool held;
        public async ValueTask<SessionPage<SessionWorkspaceEntry>> ReadMetadataPageAsync(Guid? after, int limit, CancellationToken token)
        {
            if (!held)
            {
                held = true;
                ReadToken = token;
                Entered.TrySetResult();
                await Release.Task.WaitAsync(TestContext.Current.CancellationToken);
                if (Fail) { throw new IOException("Deterministic metadata read failure."); }
            }
            return await store.ReadMetadataPageAsync(after, limit, token);
        }
        public ValueTask<SessionDispositionPreview> PreviewDispositionAsync(HostId<SessionIdentity> session, HostRevision generation,
            long metadataRevision, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<SessionDispositionReceipt> DisposeSessionAsync(HostRequest request, SessionDispositionPreview preview,
            Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<HostTaskRecord> RecordControlIntentAsync(HostRequest request, CancellationToken token) =>
            store.RecordControlIntentAsync(request, token);
        public ValueTask<SessionPage<WorkSessionAuthorization>> ReadSessionsAsync(Guid? after, int limit, CancellationToken token) =>
            store.ReadSessionsAsync(after, limit, token);
        public ValueTask<SessionWorkspaceEntry> ReadMetadataAsync(HostId<SessionIdentity> session, CancellationToken token) =>
            store.ReadMetadataAsync(session, token);
        public ValueTask<HostTaskObservation?> ReadTaskAsync(HostId<SessionIdentity> session, HostId<TaskIdentity> task, CancellationToken token) =>
            throw new NotSupportedException();
        public ValueTask<HostTaskObservation> CancelWaitingTaskAsync(HostRequest control, HostTaskCancellationTarget target,
            Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<SessionWorkspaceEntry> CreateNamedSessionAsync(HostRequest request, SessionName name, Func<bool> admitted,
            CancellationToken token) => store.CreateNamedSessionAsync(request, name, admitted, token);
        public ValueTask<NewChatReceipt> CreateAutomaticSessionAsync(HostRequest request, Func<bool> admitted,
            CancellationToken token) => store.CreateAutomaticSessionAsync(request, admitted, token);
        public ValueTask<NewChatReceipt?> CreateAutomaticSessionIfNoActiveAsync(HostRequest request, Func<bool> admitted,
            CancellationToken token) => store.CreateAutomaticSessionIfNoActiveAsync(request, admitted, token);
        public ValueTask<bool> HasListedActiveConversationAsync(CancellationToken token) =>
            store.HasListedActiveConversationAsync(token);
        public ValueTask<SessionWorkspaceEntry> RenameSessionAsync(HostRequest request, HostRevision generation, long metadataRevision,
            SessionName name, Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<SessionPage<HostQuestionRecord>> ReadQuestionPageAsync(HostId<SessionIdentity> session, Guid? after,
            int limit, CancellationToken token) => store.ReadQuestionPageAsync(session, after, limit, token);
        public ValueTask<SessionPage<HostTaskRecord>> ReadTaskPageAsync(HostId<SessionIdentity> session, Guid? after,
            int limit, CancellationToken token) => store.ReadTaskPageAsync(session, after, limit, token);
        public ValueTask<WorkSessionAuthorization> ChangeIdleLifecycleAsync(HostRequest request, HostRevision generation, bool active,
            Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
    }
}

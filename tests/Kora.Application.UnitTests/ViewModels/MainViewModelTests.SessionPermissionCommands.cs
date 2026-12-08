using AwesomeAssertions;

using Kora.Application.Hosting;
using Kora.Application.Configuration;
using Kora.Core.Auditing;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Communication;
using Kora.Core.Hosting;
using Kora.Core.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Fact]
    public async Task ExpectedPermissionCannotConfirmAReviewOfADifferentPolicyObservation()
    {
        var fixture = await ReplyHostAsync();
        await using var model = fixture.ViewModel;
        var store = new SessionCommandStore(fixture);
        var workspace = new SessionWorkspaceService(store, new(fixture.HostStore), store,
            NullLogger<SessionWorkspaceService>.Instance);
        var service = new SessionPermissionCommandService(workspace, store, TimeProvider.System);
        var policy = SessionPermissionPolicy.Default(store.Session.Authority);
        await service.ExecuteAsync(new(Kora.Core.Commands.SessionCommandOperation.PermissionReview, policy.SessionId.Value)
        { PermissionLevel = SessionPermissionLevel.ApproveAll }, RequestOrigin.ActivatedVoice, static () => true,
            TestContext.Current.CancellationToken, expectedPolicy: policy);
        await FluentActions.Awaiting(() => service.ExecuteAsync(
            new(Kora.Core.Commands.SessionCommandOperation.PermissionConfirm, policy.SessionId.Value),
            RequestOrigin.ActivatedVoice, static () => true, TestContext.Current.CancellationToken,
            expectedPolicy: policy with { Revision = new(policy.Revision.Value + 1) }))
            .Should().ThrowAsync<InvalidOperationException>();
        store.PermissionPolicy.Should().BeNull();
        fixture.HostStore.Records.Should().BeEmpty();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task GuidPermissionReviewKeepsExistingImmediateApproveAllBehavior(bool voice, bool cancel)
    {
        var fixture = await ReplyHostAsync();
        await using var model = fixture.ViewModel;
        var store = BindPermissionCommands(fixture);
        var request = new HostRequest(new(Guid.NewGuid()), store.Session.Authority.SessionId,
            new(Guid.NewGuid()), RequestOrigin.LocalUi);
        await store.SetSessionPermissionAsync(request, SessionPermissionPolicy.Default(store.Session.Authority),
            SessionPermissionLevel.ApproveAll, static () => true, TestContext.Current.CancellationToken);
        var command = "session permission review " + store.Session.Authority.SessionId.Value.ToString("D") + " model-review";
        if (voice) { await fixture.RaiseActivatedTranscriptAsync("Kora, " + command, 1); }
        else { await fixture.RunAsync(command); }
        model.ResponseTitle.Should().Be("Session command committed.", model.ResponseBody);
        store.PermissionPolicy!.Level.Should().Be(SessionPermissionLevel.ModelReview);
        fixture.HostStore.Records.Should().HaveCount(2).And.OnlyContain(record =>
            record.Request.Origin == (voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi));
        if (cancel)
        {
            await fixture.RaiseActivatedTranscriptAsync("Kora, session permission cancel "
                + store.Session.Authority.SessionId.Value.ToString("D"), 2);
            store.PermissionPolicy.Level.Should().Be(SessionPermissionLevel.ModelReview);
        }
    }

    [Theory]
    [InlineData(false, "approve-all", SessionPermissionLevel.ApproveAll, false)]
    [InlineData(true, "approve-all", SessionPermissionLevel.ApproveAll, false)]
    [InlineData(true, "model-review", SessionPermissionLevel.ModelReview, false)]
    [InlineData(true, "review-all", SessionPermissionLevel.ReviewAll, true)]
    public async Task SelectedPermissionCommandsPreserveExactReviewedTargetAndOriginalChannel(
        bool voice, string level, SessionPermissionLevel desired, bool alreadyApproveAll)
    {
        var fixture = await ReplyHostAsync();
        await using var model = fixture.ViewModel;
        var store = BindPermissionCommands(fixture);
        SelectWorkConversation(fixture, store);
        if (alreadyApproveAll)
        {
            var request = new HostRequest(new(Guid.NewGuid()), store.Session.Authority.SessionId,
                new(Guid.NewGuid()), RequestOrigin.LocalUi);
            await store.SetSessionPermissionAsync(request, SessionPermissionPolicy.Default(store.Session.Authority),
                SessionPermissionLevel.ApproveAll, static () => true, TestContext.Current.CancellationToken);
        }
        async Task Run(string text)
        {
            if (voice) { await fixture.RaiseActivatedTranscriptAsync("Kora, session permission " + text, 1); }
            else { await fixture.RunAsync("session permission " + text); }
        }
        await Run("status selected");
        model.ResponseTitle.Should().Be("Session command observed.", model.ResponseBody);
        await Run("review " + level + " selected");
        if (!alreadyApproveAll)
        {
            model.ResponseTitle.Should().Be("Session command review.", model.ResponseBody);
            store.PermissionPolicy.Should().BeNull();
            await Run("confirm selected");
        }
        model.ResponseTitle.Should().Be("Session command committed.", model.ResponseBody);
        store.PermissionPolicy!.Level.Should().Be(desired);
        fixture.HostStore.Records.Should().HaveCount(2).And.OnlyContain(record =>
            record.Request.SessionId == store.Session.Authority.SessionId
            && record.Request.Origin == (voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi));
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("selection")]
    [InlineData("guid-review")]
    [InlineData("channel")]
    public async Task SelectedPermissionConfirmationCannotAdoptAnotherReviewOrSelection(string boundary)
    {
        var fixture = await ReplyHostAsync();
        await using var model = fixture.ViewModel;
        var store = BindPermissionCommands(fixture);
        var current = true;
        SelectWorkConversation(fixture, store, () => current);
        await fixture.RaiseActivatedTranscriptAsync("Kora, session permission review approve-all selected", 1);
        model.ResponseTitle.Should().Be("Session command review.", model.ResponseBody);
        if (boundary is "cancel")
        { await fixture.RaiseActivatedTranscriptAsync("Kora, session permission cancel selected", 2); }
        if (boundary is "selection") { current = false; }
        if (boundary is "guid-review")
        {
            await fixture.RaiseActivatedTranscriptAsync("Kora, session permission review "
                + store.Session.Authority.SessionId.Value.ToString("D") + " model-review", 2);
        }
        if (boundary is "channel") { await fixture.RunAsync("session permission confirm selected"); }
        else { await fixture.RaiseActivatedTranscriptAsync("Kora, session permission confirm selected", 3); }
        store.PermissionPolicy.Should().BeNull();
        fixture.HostStore.Records.Should().BeEmpty();
        model.ResponseTitle.Should().Be("Conversation command not confirmed.");
    }

    [Fact]
    public async Task SelectedPermissionReviewRefusesPolicyChangedDuringSpokenReadback()
    {
        var fixture = await ReplyHostAsync();
        await using var model = fixture.ViewModel;
        var store = BindPermissionCommands(fixture);
        SelectWorkConversation(fixture, store);
        fixture.TextToSpeech.BeforeSpeak = () =>
        {
            fixture.TextToSpeech.BeforeSpeak = null;
            var request = new HostRequest(new(Guid.NewGuid()), store.Session.Authority.SessionId,
                new(Guid.NewGuid()), RequestOrigin.LocalUi);
            var changed = store.SetSessionPermissionAsync(request, SessionPermissionPolicy.Default(store.Session.Authority),
                SessionPermissionLevel.ApproveAll, static () => true, TestContext.Current.CancellationToken);
            changed.IsCompletedSuccessfully.Should().BeTrue();
        };

        await fixture.RaiseActivatedTranscriptAsync("Kora, session permission review model-review selected", 1);

        store.PermissionPolicy!.Level.Should().Be(SessionPermissionLevel.ApproveAll,
            "a policy change during readback must not turn a selected review into an unspoken immediate commit");
        model.ResponseTitle.Should().Be("Session command not confirmed.");
        fixture.HostStore.Records.Should().BeEmpty();
        fixture.Audit.Events.Where(item => string.Equals(item.ActionId, "session.permission.selected", StringComparison.Ordinal))
            .Should().HaveCount(2).And.OnlyContain(item => item.Initiator == SecurityAuditInitiator.VoiceCommand);
        fixture.Audit.Events.Should().Contain(item => string.Equals(item.ActionId, "session.permission.selected", StringComparison.Ordinal)
            && item.Outcome == SecurityAuditOutcome.Failed);
    }

    [Theory]
    [InlineData(false, "review-all", SessionPermissionLevel.ReviewAll)]
    [InlineData(false, "model-review", SessionPermissionLevel.ModelReview)]
    [InlineData(true, "approve-all", SessionPermissionLevel.ApproveAll)]
    [InlineData(true, "model-review", SessionPermissionLevel.ModelReview)]
    public async Task DefaultPermissionCommandsPersistTheReviewedValueAndNotifySettings(
        bool voice, string level, SessionPermissionLevel desired)
    {
        var f = await ReplyHostAsync();
        var store = BindPermissionCommands(f);
        var preferences = new SessionPermissionDefaultPreferences(new PermissionPreferenceMemory());
        f.ViewModel.BindSessionPermissionDefaults(preferences);
        var changed = new List<string?>();
        f.ViewModel.PropertyChanged += (_, args) => changed.Add(args.PropertyName);
        async Task Run(string text)
        {
            if (voice) { await f.RaiseActivatedTranscriptAsync("Kora, session permission default " + text, 1); }
            else { await f.RunAsync("session permission default " + text); }
        }
        await Run("status");
        f.ViewModel.ResponseTitle.Should().Be("Session command observed.");
        await Run("review " + level);
        f.ViewModel.ResponseTitle.Should().Be("Session command review.", f.ViewModel.ResponseBody);
        f.ViewModel.ResponseBody.Should().Contain("Review all");
        if (voice)
        {
            f.TextToSpeech.SpokenText.Should().Contain("Review all").And.Contain("Review change to ");
            if (desired == SessionPermissionLevel.ApproveAll)
            { f.TextToSpeech.SpokenText.Should().Contain(SessionPermissionPolicy.ApproveAllWarning); }
        }
        preferences.Load().Should().Be(SessionPermissionLevel.ReviewAll);
        f.Audit.Events.Should().NotContain(item => item.ActionId == "session.permission.default");
        await Run("confirm");
        f.ViewModel.ResponseTitle.Should().Be("Session command committed.", f.ViewModel.ResponseBody);
        preferences.Load().Should().Be(desired);
        f.ViewModel.NewSessionPermission.Should().Be((int)desired);
        changed.Should().Contain(nameof(f.ViewModel.NewSessionPermission));
        f.Audit.Events.Where(item => string.Equals(item.ActionId, "session.permission.default", StringComparison.Ordinal))
            .Should().HaveCount(2).And.OnlyContain(item => item.Initiator ==
                (voice ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.TypedCommand));
        store.PermissionPolicy.Should().BeNull();
        f.HostStore.Records.Should().BeEmpty();
        await Run("confirm");
        f.ViewModel.ResponseTitle.Should().Be("Session command not confirmed.");
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("status")]
    [InlineData("native")]
    [InlineData("disk")]
    [InlineData("channel")]
    [InlineData("speech-off")]
    [InlineData("call")]
    [InlineData("name")]
    [InlineData("write")]
    [InlineData("audit")]
    [InlineData("unbound")]
    [InlineData("unbound-service")]
    public async Task DefaultPermissionRefusesDiscardedStaleOrUnauditedVoiceChanges(string failure)
    {
        var f = await ReplyHostAsync();
        BindPermissionCommands(f);
        if (failure is "unbound-service") { BindSessions(f); }
        var memory = new PermissionPreferenceMemory { FailWrite = failure is "write" };
        var preferences = new SessionPermissionDefaultPreferences(memory);
        if (failure is not "unbound") { f.ViewModel.BindSessionPermissionDefaults(preferences); }
        if (failure is "speech-off") { f.ViewModel.DefaultResponseMode = Kora.Core.Voice.ResponseOutputMode.VisualOnly; }
        async Task Run(string action) =>
            await f.RaiseActivatedTranscriptAsync("Kora, session permission default " + action, 1);
        await Run("review approve-all");
        if (failure is "cancel" or "status") { await Run(failure); }
        if (failure is "native")
        {
            f.ViewModel.NewSessionPermission = (int)SessionPermissionLevel.ModelReview;
            await f.ViewModel.PreferenceUpdate;
        }
        if (failure is "disk") { preferences.Save(SessionPermissionLevel.ModelReview); }
        if (failure is "call") { f.CallState.SetState(CallState.Active); await f.Dispatcher.LastInvocation; }
        if (failure is "name")
        {
            f.ViewModel.AssistantNameInput = "Nova";
            await f.ViewModel.ApplyAssistantNameCommand.ExecuteAsync();
        }
        if (failure is "audit")
        {
            f.Audit.BeforeWrite = item =>
            {
                if (string.Equals(item.ActionId, "session.permission.default", StringComparison.Ordinal))
                { throw new IOException("Synthetic required audit unavailable."); }
            };
        }
        if (failure is "channel") { await f.RunAsync("session permission default confirm"); }
        else { await Run("confirm"); }
        f.ViewModel.ResponseTitle.Should().NotBe("Session command committed.");
        preferences.Load().Should().NotBe(SessionPermissionLevel.ApproveAll);
        f.Audit.Events.Should().NotContain(item => item.ActionId == "session.permission.default"
            && item.Initiator == SecurityAuditInitiator.VoiceCommand && item.Outcome == SecurityAuditOutcome.Succeeded);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NewSessionDefaultSelectionPersistsWithoutChangingAnExistingSession(bool failWrite)
    {
        var fixture = await Fixture.CreateInitializedAsync();
        var session = BindPermissionCommands(fixture);
        var memory = new PermissionPreferenceMemory { FailWrite = failWrite };
        var preferences = new SessionPermissionDefaultPreferences(memory);
        fixture.ViewModel.BindSessionPermissionDefaults(preferences);
        fixture.ViewModel.NewSessionPermission = (int)SessionPermissionLevel.ReviewAll;
        fixture.ViewModel.NewSessionPermission = (int)SessionPermissionLevel.ApproveAll;
        await fixture.ViewModel.PreferenceUpdate;
        preferences.Load().Should().Be(failWrite ? SessionPermissionLevel.ReviewAll : SessionPermissionLevel.ApproveAll);
        fixture.ViewModel.NewSessionPermission.Should().Be(failWrite ? 0 : 2);
        session.PermissionPolicy.Should().BeNull("the new-session default cannot change an existing session");
        FluentActions.Invoking(() => fixture.ViewModel.NewSessionPermission = 99).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => fixture.ViewModel.BindSessionPermissionDefaults(preferences)).Should().Throw<InvalidOperationException>();
        FluentActions.Invoking(() => fixture.ViewModel.BindSessionPermissionDefaults(null!)).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public async Task UnboundNewSessionDefaultCannotPersistAnUnverifiedSelection()
    {
        var fixture = await Fixture.CreateInitializedAsync();
        fixture.ViewModel.NewSessionPermission = (int)SessionPermissionLevel.ApproveAll;
        await fixture.ViewModel.PreferenceUpdate;
        fixture.ViewModel.NewSessionPermission.Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Permission_typed_and_activated_voice_complete_one_exact_change_without_reasoning(bool voice)
    {
        var fixture = await Fixture.CreateInitializedAsync();
        var store = BindPermissionCommands(fixture);
        var id = store.Session.Authority.SessionId.Value.ToString("D");
        async Task Run(string text)
        {
            if (voice) { await fixture.RaiseActivatedTranscriptAsync("Kora, " + text, 1); }
            else { await fixture.RunAsync(text); }
        }
        await Run("session permission status " + id);
        fixture.ViewModel.ResponseTitle.Should().Be("Session command observed.");
        await Run("session permission review " + id + " approve-all");
        fixture.ViewModel.ResponseTitle.Should().Be("Session command review.");
        fixture.ViewModel.ResponseBody.Should().Contain("Grants are not evaluated, consumed or created");
        store.PermissionPolicy.Should().BeNull();
        fixture.HostStore.Records.Should().BeEmpty();
        await Run("session permission confirm " + id);
        fixture.ViewModel.ResponseTitle.Should().Be("Session command committed.", fixture.ViewModel.ResponseBody);
        store.PermissionPolicy!.Level.Should().Be(SessionPermissionLevel.ApproveAll);
        fixture.HostStore.Records.Should().HaveCount(2).And.OnlyContain(record =>
            record.Request.Origin == (voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi)
            && record.Request.SessionId == store.Session.Authority.SessionId);

        await Run("session permission confirm " + id);
        fixture.ViewModel.ResponseTitle.Should().Be("Session command not confirmed.");
        fixture.HostStore.Records.Should().HaveCount(2);
    }

    [Theory]
    [InlineData("unprefixed")]
    [InlineData("old-name")]
    [InlineData("protected-call")]
    [InlineData("unbound")]
    [InlineData("invalid")]
    public async Task Permission_voice_commands_preserve_activation_call_and_binding_boundaries(string failure)
    {
        var fixture = await Fixture.CreateInitializedAsync();
        var store = BindPermissionCommands(fixture);
        if (failure is "protected-call")
        {
            fixture.CallState.SetState(CallState.Active);
            await fixture.Dispatcher.LastInvocation;
        }
        if (failure is "unbound") { BindSessions(fixture); }
        var command = failure is "invalid" ? "session permission review selected approve-all"
            : "session permission review " + store.Session.Authority.SessionId.Value.ToString("D") + " approve-all";
        await fixture.RaiseActivatedTranscriptAsync((failure is "unprefixed" ? ""
            : failure is "old-name" ? "Nova, " : "Kora, ") + command, 1);
        fixture.ViewModel.ResponseTitle.Should().NotBe("Session command review.");
        store.PermissionPolicy.Should().BeNull();
        fixture.HostStore.Records.Should().BeEmpty();

    }

    [Theory]
    [InlineData("name")]
    [InlineData("privacy")]
    [InlineData("invalid")]
    [InlineData("revoked")]
    [InlineData("rebound")]
    [InlineData("channel")]
    [InlineData("call")]
    [InlineData("commit-call")]
    [InlineData("ownership")]
    [InlineData("owner-binding")]
    public async Task Permission_review_cannot_survive_source_or_control_changes(string transition)
    {
        var fixture = await Fixture.CreateInitializedAsync();
        var owner = 0L;
        fixture.ViewModel.BindCallOwnershipGate(() => true, () => owner);
        var store = BindPermissionCommands(fixture);
        var id = store.Session.Authority.SessionId.Value.ToString("D");
        await fixture.RunAsync("session permission review " + id + " approve-all");
        fixture.ViewModel.ResponseTitle.Should().Be("Session command review.");
        if (transition is "name")
        {
            fixture.ViewModel.AssistantNameInput = "Nova";
            await fixture.ViewModel.ApplyAssistantNameCommand.ExecuteAsync();
        }
        if (transition is "privacy")
        {
            fixture.ViewModel.CommandText = "session permission review " + id + " approve-all";
            fixture.ViewModel.CloseForObservedPrivacyEvent("locked", true);
            await fixture.ViewModel.PrivacyClosureTask;
            fixture.ViewModel.CommandText.Should().BeEmpty();
        }
        if (transition is "invalid") { await fixture.RunAsync("session permission nonsense"); }
        if (transition is "revoked") { fixture.ViewModel.RevokeSessionPresentation(store.Session.Authority.SessionId); }
        if (transition is "rebound") { BindPermissionCommands(fixture); }
        if (transition is "call")
        {
            fixture.CallState.SetState(CallState.Active);
            await fixture.Dispatcher.LastInvocation;
        }
        if (transition is "commit-call") { store.BeforePermissionCommit = () => fixture.CallState.SetState(CallState.Active); }
        if (transition is "ownership") { owner++; }
        if (transition is "owner-binding") { fixture.ViewModel.BindCallOwnershipGate(() => true, () => owner); }
        if (transition is "channel")
        { await fixture.RaiseActivatedTranscriptAsync("Kora, session permission confirm " + id, 1); }
        else if (transition is not "privacy") { await fixture.RunAsync("session permission confirm " + id); }
        if (transition is not "privacy") { fixture.ViewModel.ResponseTitle.Should().Be("Session command not confirmed."); }
        store.PermissionPolicy.Should().BeNull();
        fixture.HostStore.Records.Should().NotContain(record => record.State == HostTaskState.Succeeded);

    }

    private static SessionCommandStore BindPermissionCommands(Fixture fixture)
    {
        var store = new SessionCommandStore(fixture);
        var workspace = new SessionWorkspaceService(store, new(fixture.HostStore), store, NullLogger<SessionWorkspaceService>.Instance);
        fixture.ViewModel.BindSessionCommands(workspace, permissions: new(workspace, store, TimeProvider.System));
        return store;
    }

    private sealed partial class SessionCommandStore : ISessionPermissionStore
    {
        internal SessionPermissionPolicy? PermissionPolicy { get; private set; }
        internal Action? BeforePermissionCommit { get; set; }
        internal List<AutomaticApprovalAudit> AutomaticAudits { get; } = [];
        internal bool FailAutomaticAudit { get; set; }
        internal bool RetireAfterAutomaticAudit { get; set; }
        internal Action? AfterPermissionRead { get; set; }

        public ValueTask<SessionPermissionPolicy> ReadSessionPermissionAsync(HostId<SessionIdentity> session, CancellationToken token)
        {
            var policy = PermissionPolicy ?? SessionPermissionPolicy.Default(Session.Authority);
            AfterPermissionRead?.Invoke();
            return ValueTask.FromResult(policy);
        }

        public ValueTask<SessionPermissionPolicy> SetSessionPermissionAsync(HostRequest request, SessionPermissionPolicy expected,
            SessionPermissionLevel desired, Func<bool> admitted, CancellationToken token)
        {
            BeforePermissionCommit?.Invoke();
            if (!admitted() || expected != (PermissionPolicy ?? SessionPermissionPolicy.Default(Session.Authority)))
            { throw new InvalidOperationException("Permission source changed."); }
            PermissionPolicy = expected with { Level = desired, Revision = new(expected.Revision.Value + 1) };
            return ValueTask.FromResult(PermissionPolicy);
        }

        public ValueTask RecordAutomaticApprovalAsync(HostRequest request, SessionPermissionPolicy expected,
            AutomaticApprovalAudit details, Func<bool> admitted, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (FailAutomaticAudit) { throw new IOException("Synthetic automatic control audit unavailable."); }
            if (!admitted() || expected != PermissionPolicy || request.SessionId != expected.SessionId)
            { throw new InvalidOperationException("Automatic control authority changed."); }
            details.Validate();
            AutomaticAudits.Add(details);
            if (RetireAfterAutomaticAudit) { PermissionPolicy = expected with { Revision = new(expected.Revision.Value + 1) }; }
            return ValueTask.CompletedTask;
        }
    }

    private sealed class PermissionPreferenceMemory : IPreferenceStore
    {
        internal string? Content { get; private set; }
        internal bool FailWrite { get; init; }
        public string? ReadText(string fileName) => Content;
        public string[]? ReadLines(string fileName) => throw new NotSupportedException();
        public void WriteText(string fileName, string contents)
        {
            if (FailWrite) { throw new IOException("Synthetic preference write unavailable."); }
            Content = contents;
        }
        public void WriteLines(string fileName, IEnumerable<string> contents) => throw new NotSupportedException();
        public void Delete(string fileName) => throw new NotSupportedException();
    }
}

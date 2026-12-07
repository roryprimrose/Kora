using System.Text.Json;

using AwesomeAssertions;

using Kora.Application.Hosting;
using Kora.Application.Presentation;
using Kora.Core.Commands;
using Kora.Core.Auditing;
using Kora.Core.Configuration;
using Kora.Core.Communication;
using Kora.Core.Hosting;
using Kora.Core.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData("session retention policy confirm", true)]
    [InlineData("session retention policy cancel", false)]
    [InlineData("yes", false)]
    public async Task FuturePolicyAutomaticReplyAcceptsOnlySeparateExactChoice(string reply, bool saves)
    {
        var f = new Fixture(enableSessionRetention: true, enableDiagnosticRetention: true,
            enableSessionRetentionPlanner: true, enableQuestionReplies: true, enableConversationalReplies: true);
        await using var admission = f.DiagnosticAdmission;
        f.ConversationalPreferences.Value = true;
        f.ConversationalConfiguration!.Observe();
        f.VoiceConsent.Consent = true;
        f.Voice.Microphones = [new("mic", "Synthetic headset")];
        f.Voice.DefaultMicrophoneId = "mic";
        f.ViewModel.BindVoiceOwnershipGate(static () => true);
        f.ViewModel.BindSessionRoutingCaptureRelease(Kora.Application.Voice.HandsFreeVoiceContinuation.CaptureRelease.Preserved);
        await f.ViewModel.InitializeAsync();
        BindSessions(f);
        f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript = reply;
        await f.RaiseActivatedTranscriptAsync("Kora, session retention policy review archive 2 delete 30", 1);
        f.SessionRetentionPreferences.Value.Should().Be(saves ? new SessionRetentionSettings(2, 30) : null);
        f.ViewModel.ResponseTitle.Should().Be(saves ? "Session command confirmed."
            : reply.EndsWith("cancel", StringComparison.Ordinal) ? "Session command cancelled." : "Session command review.");
        f.Voice.StartedPhrases.Should().Equal("session retention policy confirm", "session retention policy cancel");
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
        f.HostStore.Records.Should().BeEmpty();
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData(59, true)]
    [InlineData(60, false)]
    public async Task FuturePolicyReplyLifetimeIsExactlySixtySeconds(int seconds, bool accepted)
    {
        var f = await RetentionPreviewHost();
        await using var admission = f.DiagnosticAdmission;
        var clock = new RetentionPolicyClock();
        var store = new SessionCommandStore(f);
        var workspace = new SessionWorkspaceService(store, new(f.HostStore), store, NullLogger<SessionWorkspaceService>.Instance);
        f.ViewModel.BindSessionCommands(workspace);
        f.ViewModel.BindSessionRetentionCommands(new(workspace, store, clock), NeverOpenNativeRetention, clock);
        await f.RunAsync("session retention policy review archive 2 delete 30");
        clock.Now += TimeSpan.FromSeconds(seconds);
        await f.RunAsync("session retention policy confirm");
        f.ViewModel.ResponseTitle.Should().Be(accepted ? "Session command confirmed." : "Session command not confirmed.");
        f.SessionRetentionPreferences.Value.Should().Be(accepted ? new SessionRetentionSettings(2, 30) : null);
        await f.ViewModel.DisposeAsync();
    }

    private sealed class RetentionPolicyClock : TimeProvider
    {
        internal DateTimeOffset Now { get; set; } = DateTimeOffset.UnixEpoch;
        internal Action? BeforeRead { get; set; }
        public override DateTimeOffset GetUtcNow() { BeforeRead?.Invoke(); return Now; }
    }

    [Theory]
    [InlineData("settings")]
    [InlineData("proposal")]
    [InlineData("owner")]
    [InlineData("expiry-during-readback")]
    [InlineData("commit")]
    [InlineData("after-preview-host")]
    [InlineData("after-preview-source")]
    public async Task FuturePolicyRefusesMissingContractOrRevocationAtItsFinalBoundary(string boundary)
    {
        var f = boundary is "settings" ? await Fixture.CreateInitializedAsync() : await RetentionPreviewHost();
        BindSessions(f);
        if (boundary is "owner") { f.ViewModel.BindVoiceOwnershipGate(static () => false); }
        if (boundary is "after-preview-host" or "after-preview-source")
        {
            var probes = 0;
            f.SessionPlanReader.OnCurrent = () =>
            {
                if (++probes != 2) { return; }
                if (boundary is "after-preview-host") { f.ViewModel.BindVoiceOwnershipGate(static () => false); }
                else { f.SessionPlanReader.Signal(); }
            };
        }
        if (boundary is "expiry-during-readback")
        {
            var clock = new RetentionPolicyClock();
            var reads = 0;
            clock.BeforeRead = () => { if (++reads == 2) { clock.Now += TimeSpan.FromSeconds(60); } };
            var store = new SessionCommandStore(f);
            var workspace = new SessionWorkspaceService(store, new(f.HostStore), store, NullLogger<SessionWorkspaceService>.Instance);
            f.ViewModel.BindSessionRetentionCommands(new(workspace, store, clock), NeverOpenNativeRetention, clock);
        }
        await f.ViewModel.ExecuteSessionCommandAsync(new(SessionCommandOperation.RetentionPolicyReview)
        { RetentionProposal = boundary is "proposal" ? null : new SessionRetentionSettings(2, 30) },
            SecurityAuditInitiator.TypedCommand);
        if (boundary is "commit")
        {
            f.ViewModel.ResponseTitle.Should().Be("Session command review.");
            f.Audit.BeforeWrite = item =>
            {
                if (string.Equals(item.ActionId, "configuration.session-retention", StringComparison.Ordinal)
                    && item.Outcome == SecurityAuditOutcome.Requested)
                { f.ViewModel.DefaultResponseMode = Kora.Core.Voice.ResponseOutputMode.VisualOnly; }
            };
            await f.RunAsync("session retention policy confirm");
        }
        f.ViewModel.ResponseTitle.Should().NotBe("Session command confirmed.").And.NotBe("Session command review.");
        f.SessionRetentionPreferences.Value.Should().BeNull();
        await f.ViewModel.DisposeAsync();
        if (boundary is not "settings") { await f.DiagnosticAdmission.DisposeAsync(); }
    }

    [Theory]
    [InlineData(false, false, SessionRetentionPlanStatus.Complete)]
    [InlineData(true, false, SessionRetentionPlanStatus.Complete)]
    [InlineData(true, true, SessionRetentionPlanStatus.Complete)]
    [InlineData(true, false, SessionRetentionPlanStatus.Unavailable)]
    [InlineData(true, false, SessionRetentionPlanStatus.Incomplete)]
    public async Task FuturePolicyReviewReadsBackThenSavesOnceWithOriginalChannel(bool voice, bool reset,
        SessionRetentionPlanStatus status)
    {
        var f = await RetentionPreviewHost();
        await using var admission = f.DiagnosticAdmission;
        if (reset)
        {
            f.SessionRetentionPreferences.Value = new(3, 60);
            f.SessionRetentionConfiguration!.Observe();
        }
        if (status != SessionRetentionPlanStatus.Complete)
        { f.SessionPlanReader.Result = new(status, null, status == SessionRetentionPlanStatus.Incomplete ? "stamp" : null); }
        var command = "session retention policy review " + (reset ? "default" : "archive 2 delete 30");
        if (voice) { await f.RaiseActivatedTranscriptAsync("Kora, " + command, 1); }
        else { await f.RunAsync(command); }
        f.ViewModel.ResponseTitle.Should().Be("Session command review.");
        f.ViewModel.ResponseBody.Should().Contain("Current policy").And.Contain("New policy")
            .And.Contain("future runs only").And.Contain("Existing deadlines change only after activity")
            .And.Contain("Nothing has changed yet");
        if (voice)
        {
            f.TextToSpeech.SpokenText.Should().Contain(status == SessionRetentionPlanStatus.Complete
                ? "Estimated newly due: archive 0; delete 1" : "Counts are unavailable, not zero");
        }
        f.SessionRetentionPreferences.Value.Should().Be(reset ? new SessionRetentionSettings(3, 60) : null);
        await f.RunAsync("session retention policy confirm");
        f.ViewModel.ResponseTitle.Should().Be("Session command confirmed.");
        f.SessionRetentionPreferences.Value.Should().Be(reset ? null : new SessionRetentionSettings(2, 30));
        f.Audit.Events.Where(item => string.Equals(item.ActionId, "configuration.session-retention", StringComparison.Ordinal))
            .Should().HaveCount(2).And.OnlyContain(item =>
                item.Initiator == (voice ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.TypedCommand));
        await f.RunAsync("session retention policy confirm");
        f.ViewModel.ResponseTitle.Should().Be("Session command not confirmed.");
        f.HostStore.Records.Should().BeEmpty();
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("policy")]
    [InlineData("refresh")]
    [InlineData("call")]
    [InlineData("owner")]
    [InlineData("name")]
    [InlineData("privacy")]
    [InlineData("speech")]
    [InlineData("invalid")]
    [InlineData("none")]
    public async Task FuturePolicyReviewRefusesChangedAuthorityWithoutWrite(string boundary)
    {
        var f = await RetentionPreviewHost();
        await using var admission = f.DiagnosticAdmission;
        if (boundary is not "none")
        {
            await f.RaiseActivatedTranscriptAsync("Kora, session retention policy review archive 2 delete 30", 1);
            f.ViewModel.ResponseTitle.Should().Be("Session command review.");
        }
        if (boundary is "cancel") { await f.RunAsync("session retention policy cancel"); }
        if (boundary is "policy") { f.SessionRetentionPreferences.Value = new(3, 60); }
        if (boundary is "refresh") { f.SessionRetentionConfiguration!.Observe(); }
        if (boundary is "call") { f.CallState.SetState(CallState.Active); }
        if (boundary is "owner") { f.ViewModel.BindVoiceOwnershipGate(static () => false); }
        if (boundary is "name") { await f.RunAsync("set settings.speech-audio.input.name to Nova"); }
        if (boundary is "speech") { f.ViewModel.DefaultResponseMode = Kora.Core.Voice.ResponseOutputMode.VisualOnly; }
        if (boundary is "privacy")
        {
            var old = f.PrivacyObservation.Current;
            f.PrivacyObservation.Current = old with { TopologyRevision = old.TopologyRevision + 1 };
            f.PrivacyObservation.Publish(new(old, f.PrivacyObservation.Current,
                Kora.Core.Platform.WindowsPrivacyChangeReason.DeviceTopology));
        }
        if (boundary is "invalid") { await f.RunAsync("session retention policy yes"); }
        await f.RunAsync("session retention policy confirm");
        f.ViewModel.ResponseTitle.Should().NotBe("Session command confirmed.");
        f.Audit.Events.Should().NotContain(item => string.Equals(item.ActionId, "configuration.session-retention", StringComparison.Ordinal)
            && item.Outcome == SecurityAuditOutcome.Succeeded);
        f.SessionRetentionPreferences.Value.Should().Be(boundary is "policy" ? new SessionRetentionSettings(3, 60) : null);
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData("speech")]
    [InlineData("source")]
    [InlineData("call")]
    [InlineData("planner")]
    [InlineData("proposal")]
    [InlineData("failure")]
    public async Task FuturePolicyReviewNeverOpensAfterIncompleteReadbackOrObservation(string boundary)
    {
        var f = await RetentionPreviewHost(boundary is not "planner");
        await using var admission = f.DiagnosticAdmission;
        if (boundary is "speech") { f.ViewModel.DefaultResponseMode = Kora.Core.Voice.ResponseOutputMode.VisualOnly; }
        if (boundary is "failure") { f.SessionPlanReader.Pending = Task.FromException<SessionRetentionPlanResult>(new IOException()); }
        f.TextToSpeech.BeforeSpeak = () =>
        {
            if (boundary is "source") { f.SessionPlanReader.Signal(); }
            if (boundary is "call") { f.CallState.SetState(CallState.Active); }
        };
        await f.RaiseActivatedTranscriptAsync("Kora, session retention policy review "
            + (boundary is "proposal" ? "archive 2 delete 366" : "archive 2 delete 30"), 1);
        f.ViewModel.ResponseTitle.Should().NotBe("Session command review.");
        await f.RunAsync("session retention policy confirm");
        f.ViewModel.ResponseTitle.Should().NotBe("Session command confirmed.");
        f.SessionRetentionPreferences.Value.Should().BeNull();
        await f.ViewModel.DisposeAsync();
    }

    [Fact]
    public void RetentionPolicyIsDisjointFromActualFixedPhrasesAndOtherRetentionFamilies()
    {
        var phrases = typeof(SessionCommand).Assembly.GetTypes()
            .Concat(typeof(Kora.Application.ViewModels.MainViewModel).Assembly.GetTypes())
            .Select(type => type.GetProperty("FixedPhrases", System.Reflection.BindingFlags.Public
                | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static))
            .Where(property => property is not null && typeof(IEnumerable<string>).IsAssignableFrom(property.PropertyType))
            .SelectMany(property => (IEnumerable<string>)property!.GetValue(null)!)
            .Concat(SessionCommand.DiscoveryPhrases)
            .Concat(["session retention preview archive 2 delete 30",
                "session retention status 00000000-0000-0000-0000-000000000001",
                "session retention review 00000000-0000-0000-0000-000000000001 keep",
                "session retention confirm 00000000-0000-0000-0000-000000000001 00000000-0000-0000-0000-000000000002",
                "session retention cancel 00000000-0000-0000-0000-000000000001 00000000-0000-0000-0000-000000000002",
                "review session retention-apply 00000000-0000-0000-0000-000000000001 1 0"]).ToArray();
        foreach (var phrase in phrases)
        {
            SessionCommand.Parse(phrase, "Kora")?.Operation.Should().NotBe(SessionCommandOperation.RetentionPolicyReview, phrase);
            foreach (var command in new[] { "session retention policy review archive 2 delete 30",
                "session retention policy review default", "session retention policy confirm", "session retention policy cancel" })
            {
                command.StartsWith(phrase, StringComparison.OrdinalIgnoreCase).Should().BeFalse(phrase);
                phrase.StartsWith(command, StringComparison.OrdinalIgnoreCase).Should().BeFalse(phrase);
            }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExactRetentionTypedAndCurrentNameVoiceOpenNativeReviewWithoutReasoningOrHoldWrite(bool voice)
    {
        var fixture = await Fixture.CreateInitializedAsync();
        SessionRetentionReview? opened = null;
        var store = BindRetentionCommands(fixture, (review, admitted, token) =>
        {
            admitted().Should().BeTrue();
            opened = review;
            return Task.CompletedTask;
        });
        var id = store.Session.Authority.SessionId.Value.ToString("D");
        async Task Run(string command)
        {
            if (voice) { await fixture.RaiseActivatedTranscriptAsync("Kora, " + command, 1); }
            else { await fixture.RunAsync(command); }
        }
        await Run("session retention status " + id);
        fixture.ViewModel.ResponseTitle.Should().Be("Session command observed.");
        await Run("session retention review " + id + " keep");
        fixture.ViewModel.ResponseTitle.Should().Be("Session command review.");
        using var result = JsonDocument.Parse(fixture.ViewModel.ResponseBody);
        var reviewId = result.RootElement.GetProperty("retentionReview").GetProperty("id").GetString();
        await fixture.RunAsync("session retention confirm " + id + " " + reviewId);
        fixture.ViewModel.ResponseTitle.Should().Be("Session command native-review.");
        opened!.Origin.Should().Be(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
        store.RetentionWrites.Should().Be(0);
        fixture.HostStore.Records.Should().BeEmpty();

        await Run("session retention confirm " + id + " " + reviewId);
        fixture.ViewModel.ResponseTitle.Should().Be("Session command not confirmed.");
    }

    [Theory]
    [InlineData("unprefixed")]
    [InlineData("old-name")]
    [InlineData("invalid")]
    [InlineData("unbound")]
    [InlineData("protected-call")]
    public async Task ReservedRetentionInputNeverBecomesModelOrQuestionText(string reason)
    {
        var fixture = await Fixture.CreateInitializedAsync();
        var store = BindRetentionCommands(fixture, NeverOpenNativeRetention);
        if (reason is "unbound")
        {
            var unbound = await Fixture.CreateInitializedAsync();
            BindSessions(unbound);
            await unbound.RaiseActivatedTranscriptAsync("Kora, session retention status " + store.Session.Authority.SessionId.Value.ToString("D"), 1);
            unbound.ViewModel.ResponseTitle.Should().Be("Session command not confirmed.");

            return;
        }
        if (reason is "protected-call")
        {
            fixture.CallState.SetState(CallState.Active);
            await fixture.Dispatcher.LastInvocation;
        }
        var input = "session retention review " + store.Session.Authority.SessionId.Value.ToString("D") + " keep";
        if (reason is "invalid") { input = "session retention review selected keep"; }
        await fixture.RaiseActivatedTranscriptAsync((reason is "unprefixed" ? "" : reason is "old-name" ? "Nova, " : "Kora, ") + input, 1);
        fixture.ViewModel.ResponseTitle.Should().NotBe("Session command review.");
        fixture.HostStore.Records.Should().BeEmpty();

    }

    [Theory]
    [InlineData("name")]
    [InlineData("privacy")]
    [InlineData("invalid")]
    [InlineData("revoked")]
    [InlineData("rebound")]
    public async Task RetentionCommandReviewsAreRetiredByOriginalInputTransitions(string transition)
    {
        var fixture = await Fixture.CreateInitializedAsync();
        var store = BindRetentionCommands(fixture, NeverOpenNativeRetention);
        var id = store.Session.Authority.SessionId.Value.ToString("D");
        await fixture.RunAsync("session retention review " + id + " ordinary");
        using var result = JsonDocument.Parse(fixture.ViewModel.ResponseBody);
        var reviewId = result.RootElement.GetProperty("retentionReview").GetProperty("id").GetString();
        if (transition is "name")
        {
            fixture.ViewModel.AssistantNameInput = "Nova";
            await fixture.ViewModel.ApplyAssistantNameCommand.ExecuteAsync();
        }
        if (transition is "privacy")
        {
            fixture.ViewModel.CommandText = "session retention review " + id + " keep";
            fixture.ViewModel.CloseForObservedPrivacyEvent("locked", true);
            await fixture.ViewModel.PrivacyClosureTask;
            fixture.ViewModel.CommandText.Should().BeEmpty();
        }
        if (transition is "invalid") { await fixture.RunAsync("session retention nonsense"); }
        if (transition is "revoked") { fixture.ViewModel.RevokeSessionPresentation(store.Session.Authority.SessionId); }
        if (transition is "rebound") { BindRetentionCommands(fixture, NeverOpenNativeRetention); }
        if (transition is not "privacy")
        {
            await fixture.RunAsync("session retention confirm " + id + " " + reviewId);
            fixture.ViewModel.ResponseTitle.Should().Be("Session command not confirmed.");
        }
        fixture.HostStore.Records.Should().BeEmpty();

    }

    private static Task NeverOpenNativeRetention(SessionRetentionReview review, Func<bool> admitted, CancellationToken token) =>
        throw new InvalidOperationException("Native review must not open.");

    [Theory]
    [InlineData("success")]
    [InlineData("output-disabled")]
    [InlineData("stale")]
    [InlineData("rebound")]
    public async Task VoiceRetentionConfirmationUsesExactSpeechPolicyBeforeVoiceOriginWrite(string scenario)
    {
        var fixture = await ReplyHostAsync();
        var opened = false;
        var store = BindRetentionCommands(fixture, (_, _, _) => { opened = true; return Task.CompletedTask; });
        var id = store.Session.Authority.SessionId.Value.ToString("D");
        await fixture.RaiseActivatedTranscriptAsync("Kora, session retention review " + id + " keep", 1);
        using var result = JsonDocument.Parse(fixture.ViewModel.ResponseBody);
        var reviewId = result.RootElement.GetProperty("retentionReview").GetProperty("id").GetString();
        if (scenario is "output-disabled") { fixture.ViewModel.DefaultResponseMode = Kora.Core.Voice.ResponseOutputMode.VisualOnly; }
        fixture.TextToSpeech.BeforeSpeak = () =>
        {
            if (scenario is "stale") { store.RetentionChanged = true; }
            if (scenario is "rebound") { BindRetentionCommands(fixture, NeverOpenNativeRetention); }
        };
        store.BeforeRetentionWrite = request =>
        {
            opened.Should().BeTrue();
            fixture.TextToSpeech.SpokenText.Should().Contain(id).And.Contain("Keep this session")
                .And.Contain("Recorded archive due " + LocalTimeDisplay.Format(DateTimeOffset.UnixEpoch.AddDays(1)))
                .And.Contain("Recorded delete due " + LocalTimeDisplay.Format(DateTimeOffset.UnixEpoch.AddDays(30)))
                .And.NotContain("UTC");
            fixture.TextToSpeech.IsSpeaking.Should().BeFalse();
            request.Origin.Should().Be(RequestOrigin.ActivatedVoice);
        };
        await fixture.RaiseActivatedTranscriptAsync("Kora, session retention confirm " + id + " " + reviewId, 1);
        store.RetentionWrites.Should().Be(scenario is "success" ? 1 : 0);
        fixture.ViewModel.ResponseTitle.Should().Be(scenario is "success"
            ? "Session command confirmed." : "Session command not confirmed.");
        opened.Should().BeTrue();
        fixture.ViewModel.Dispose();
    }

    private static SessionCommandStore BindRetentionCommands(Fixture fixture,
        Func<SessionRetentionReview, Func<bool>, CancellationToken, Task> open)
    {
        var store = new SessionCommandStore(fixture);
        var workspace = new SessionWorkspaceService(store, new(fixture.HostStore), store, NullLogger<SessionWorkspaceService>.Instance);
        fixture.ViewModel.BindSessionCommands(workspace);
        fixture.ViewModel.BindSessionRetentionCommands(new(workspace, store, TimeProvider.System), open);
        return store;
    }

    private sealed partial class SessionCommandStore : ISessionRetentionControlStore
    {
        internal bool RetentionChanged { get; set; }
        internal int RetentionWrites { get; private set; }
        internal Action<HostRequest>? BeforeRetentionWrite { get; set; }
        private SessionRetentionObservation? savedRetention;
        public ValueTask<long> ValidatePassiveInspectionAsync(CancellationToken token) =>
            throw new InvalidOperationException("Retention commands must not inspect content.");
        public ValueTask<SessionRetentionObservation> ReadRetentionObservationAsync(HostId<SessionIdentity> session, CancellationToken token) =>
            ValueTask.FromResult(savedRetention ?? new SessionRetentionObservation(new(session, DateTimeOffset.UnixEpoch,
                DateTimeOffset.UnixEpoch.AddDays(1), DateTimeOffset.UnixEpoch.AddDays(30), false, false),
                Session.Authority.Generation, RetentionChanged ? 1 : 0, false));
        public ValueTask<SessionRetentionObservation> SetRetentionHoldAsync(HostRequest request, SessionRetentionObservation expected,
            bool perpetual, Func<bool> admitted, CancellationToken token)
        {
            admitted().Should().BeTrue();
            BeforeRetentionWrite?.Invoke(request);
            RetentionWrites++;
            savedRetention = expected with { State = expected.State with { Perpetual = perpetual }, ExemptionAuditSequence = 1 };
            return ValueTask.FromResult(savedRetention);
        }
    }
}

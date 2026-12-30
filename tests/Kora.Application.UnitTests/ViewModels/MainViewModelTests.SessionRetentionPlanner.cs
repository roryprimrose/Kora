using AwesomeAssertions;

using Kora.Application.ViewModels;
using Kora.Core;
using Kora.Core.Auditing;
using Kora.Core.Commands;
using Kora.Core.Communication;
using Kora.Core.Configuration;
using Kora.Core.Hosting;
using Kora.Core.Storage;
using Kora.Core.Voice;

using Microsoft.Extensions.Logging;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    private static async Task<Fixture> RetentionPreviewHost(bool planner = true)
    {
        var fixture = new Fixture(enableSessionRetention: true, enableDiagnosticRetention: true,
            enableSessionRetentionPlanner: planner);
        fixture.VoiceConsent.Consent = true;
        fixture.Voice.Microphones = [new("mic", "Synthetic headset")];
        fixture.Voice.DefaultMicrophoneId = "mic";
        fixture.ViewModel.BindVoiceOwnershipGate(static () => true);
        await fixture.ViewModel.InitializeAsync();
        BindSessions(fixture);
        return fixture;
    }

    [Theory]
    [InlineData(false, SessionRetentionPlanStatus.Complete)]
    [InlineData(true, SessionRetentionPlanStatus.Complete)]
    [InlineData(true, SessionRetentionPlanStatus.Incomplete)]
    [InlineData(true, SessionRetentionPlanStatus.Unavailable)]
    public async Task RetentionPreviewCompletesOriginalTypedOrVoiceObservationWithoutSaving(bool voice, SessionRetentionPlanStatus status)
    {
        var fixture = await RetentionPreviewHost();
        await using var admission = fixture.DiagnosticAdmission;
        fixture.SessionPlanReader.Result = status == SessionRetentionPlanStatus.Complete
            ? fixture.SessionPlanReader.Result : new(status, null, status == SessionRetentionPlanStatus.Incomplete ? "stamp" : null);
        const string command = "session retention preview archive 2 delete 30";
        if (voice) { await fixture.RaiseActivatedTranscriptAsync("Kora, " + command, 1); }
        else { await fixture.RunAsync(command); }
        fixture.ViewModel.ResponseTitle.Should().Be("Session retention preview.");
        fixture.SessionPlanReader.Requests.Should().ContainSingle().Which.Origin.Should()
            .Be(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
        fixture.ViewModel.ResponseBody.Should().Contain("Proposed limits").And.Contain("Current limits");
        if (voice)
        {
            fixture.TextToSpeech.SpokenText.Should().Contain("Nothing changed").And.Contain("30 seconds")
                .And.NotContain("Alpha").And.NotContain("stamp").And.NotContain("revision");
            if (status == SessionRetentionPlanStatus.Complete)
            {
                fixture.TextToSpeech.SpokenText.Should().Contain("Estimated newly due: archive 0; delete 1")
                    .And.Contain("Already due: archive 0; delete 0").And.Contain("Counts are estimates");
            }
            else { fixture.TextToSpeech.SpokenText.Should().Contain("Counts are unavailable, not zero"); }
        }
        else { fixture.TextToSpeech.SpokenText.Should().BeNull(); }
        fixture.Audit.Events.Where(item => item.ActionId is "session.retention.preview").Select(item => item.Outcome)
            .Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded);
        fixture.Audit.Events.Where(item => item.ActionId is "session.retention.preview").Should().OnlyContain(item =>
            item.Initiator == (voice ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.TypedCommand));
        fixture.SessionRetentionPreferences.Value.Should().BeNull();
        fixture.SessionRetentionConfiguration!.Settings.Should().Be(SessionRetentionSettings.Default);
        fixture.ViewModel.SelectedSessionArchiveDays.Should().Be(1);
        fixture.HostStore.Records.Should().BeEmpty();
        await fixture.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData("prefix")]
    [InlineData("old-name")]
    [InlineData("bounds")]
    [InlineData("call")]
    [InlineData("output")]
    [InlineData("unbound")]
    [InlineData("failure")]
    [InlineData("late")]
    [InlineData("edit")]
    [InlineData("source")]
    public async Task RetentionPreviewRefusesUnavailableOrStaleVoiceWithoutSuccessOrWrites(string boundary)
    {
        var fixture = await RetentionPreviewHost(boundary is not "unbound");
        await using var admission = fixture.DiagnosticAdmission;
        if (boundary is "call") { fixture.CallState.SetState(CallState.Active); }
        if (boundary is "output") { fixture.ViewModel.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
        if (boundary is "failure") { fixture.SessionPlanReader.Pending = Task.FromException<SessionRetentionPlanResult>(new IOException("private-sentinel")); }
        fixture.TextToSpeech.BeforeSpeak = () =>
        {
            if (boundary is "late") { fixture.CallState.SetState(CallState.Active); }
            if (boundary is "edit") { fixture.ViewModel.ProposedSessionArchiveDays = 3; }
            if (boundary is "source") { fixture.SessionPlanReader.Signal(); }
        };
        var prefix = boundary is "prefix" ? "" : boundary is "old-name" ? "Nova, " : "Kora, ";
        await fixture.RaiseActivatedTranscriptAsync(prefix + "session retention preview archive 2 delete "
            + (boundary is "bounds" ? "366" : "30"), 1);
        fixture.ViewModel.ResponseTitle.Should().NotBe("Session retention preview.");
        fixture.ViewModel.ResponseBody.Should().NotContain("private-sentinel");
        fixture.Audit.Events.Should().NotContain(item => string.Equals(item.ActionId, "session.retention.preview", StringComparison.Ordinal)
            && item.Outcome == SecurityAuditOutcome.Succeeded);
        fixture.SessionRetentionPreferences.Value.Should().BeNull();
        fixture.HostStore.Records.Should().BeEmpty();
        await fixture.ViewModel.DisposeAsync();
    }

    [Fact]
    public void RetentionPreviewIsDisjointFromActualPhraseAndSessionInventories()
    {
        var phrases = typeof(SessionCommand).Assembly.GetTypes().Concat(typeof(MainViewModel).Assembly.GetTypes())
            .Select(type => type.GetProperty("FixedPhrases", System.Reflection.BindingFlags.Public
                | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static))
            .Where(property => property is not null && typeof(IEnumerable<string>).IsAssignableFrom(property.PropertyType))
            .SelectMany(property => (IEnumerable<string>)property!.GetValue(null)!)
            .Concat(SessionCommand.DiscoveryPhrases)
            .Concat(["session source open 00000000-0000-0000-0000-000000000001",
                "session retention status 00000000-0000-0000-0000-000000000001",
                "session retention review 00000000-0000-0000-0000-000000000001 keep",
                "review session retention-apply 00000000-0000-0000-0000-000000000001 1 0"]).ToArray();
        phrases.Should().Contain(Kora.Application.Diagnostics.ExceptionReportVoiceCommand.FixedPhrases)
            .And.Contain("review source link").And.Contain("get source answer");
        foreach (var phrase in phrases)
        {
            SessionCommand.Parse(phrase, "Kora")?.Operation.Should().NotBe(SessionCommandOperation.RetentionPreview, phrase);
            "session retention preview archive 2 delete 30".StartsWith(phrase, StringComparison.OrdinalIgnoreCase).Should().BeFalse(phrase);
            phrase.StartsWith("session retention preview", StringComparison.OrdinalIgnoreCase).Should().BeFalse(phrase);
        }
    }

    [Theory]
    [InlineData("settings")]
    [InlineData("proposal")]
    [InlineData("owner")]
    [InlineData("first-probe")]
    [InlineData("last-probe")]
    public async Task RetentionPreviewRejectsMissingControlsAndSourceLossAtPublication(string boundary)
    {
        var fixture = boundary is "settings" ? await Fixture.CreateInitializedAsync() : await RetentionPreviewHost();
        BindSessions(fixture);
        if (boundary is "owner") { fixture.ViewModel.BindVoiceOwnershipGate(static () => false); }
        var probes = 0;
        fixture.SessionPlanReader.OnCurrent = () =>
        {
            probes++;
            if (boundary is "first-probe" && probes == 2 || boundary is "last-probe" && probes == 4)
            { fixture.SessionPlanReader.Signal(); }
        };
        var command = new SessionCommand(SessionCommandOperation.RetentionPreview)
        { RetentionProposal = boundary is "proposal" ? null : new SessionRetentionSettings(2, 30) };
        await fixture.ViewModel.ExecuteSessionCommandAsync(command, SecurityAuditInitiator.TypedCommand);
        fixture.ViewModel.ResponseTitle.Should().NotBe("Session retention preview.");
        fixture.Audit.Events.Should().NotContain(item =>
            string.Equals(item.ActionId, "session.retention.preview", StringComparison.Ordinal)
            && item.Outcome == SecurityAuditOutcome.Succeeded);
        fixture.SessionRetentionPreferences.Value.Should().BeNull();
        await fixture.ViewModel.DisposeAsync();
        if (boundary is not "settings") { await fixture.DiagnosticAdmission.DisposeAsync(); }
    }

    [Fact]
    public async Task ExplicitNativeProposalIsSeparateFromFuturePolicyAndRetiresOnEditRefreshClose()
    {
        var unavailable = new Fixture();
        unavailable.ViewModel.SessionRetentionPlanStatus.Should().Be("Conversation retention preview isn't available in this app instance. No settings or conversations were changed.");
        unavailable.ViewModel.CanPreviewSessionRetention.Should().BeFalse();
        unavailable.ViewModel.ProposedSessionArchiveDays = 1;
        unavailable.ViewModel.ProposedSessionDeleteDays = null;
        unavailable.ViewModel.Dispose();
        var fixture = new Fixture(enableSessionRetention: true, enableDiagnosticRetention: true, enableSessionRetentionPlanner: true);
        await using var admission = fixture.DiagnosticAdmission;
        await fixture.ViewModel.InitializeAsync();
        fixture.ViewModel.BindDiagnosticRetentionNativeLifetime(static () => true);
        fixture.ViewModel.BindSessionRetentionNativeLifetime(static () => true);
        fixture.ViewModel.ProposedSessionArchiveDays.Should().BeNull();
        fixture.ViewModel.CanPreviewSessionRetention.Should().BeFalse();
        await fixture.ViewModel.RefreshSessionRetentionCommand.ExecuteAsync();
        fixture.ViewModel.ProposedSessionArchiveDays = 2;
        fixture.ViewModel.ProposedSessionArchiveDays = 2;
        fixture.ViewModel.ProposedSessionDeleteDays = 2;
        fixture.ViewModel.SessionRetentionPlanStatus.Should().BeEmpty();
        fixture.ViewModel.CanPreviewSessionRetention.Should().BeFalse();
        fixture.ViewModel.ProposedSessionDeleteDays = 3;
        fixture.ViewModel.CanPreviewSessionRetention.Should().BeTrue();
        await fixture.ViewModel.PreviewSessionRetentionCommand.ExecuteAsync();
        fixture.ViewModel.SessionRetentionPlanStatus.Should().Contain("Complete")
            .And.Contain("archive 0; delete 1")
            .And.Contain("existing dates").And.Contain("unknown work status")
            .And.Contain("Current limits").And.NotContain("revision")
            .And.NotContain("metadata snapshot");
        fixture.SessionRetentionPreferences.Value.Should().BeNull();
        fixture.SessionRetentionConfiguration!.Settings.Should().Be(SessionRetentionSettings.Default);
        fixture.ViewModel.SelectedSessionArchiveDays.Should().Be(1);
        fixture.ViewModel.SelectedSessionDeleteDays.Should().Be(30);
        fixture.ViewModel.ProposedSessionDeleteDays = 4;
        fixture.ViewModel.ProposedSessionDeleteDays = 4;
        fixture.ViewModel.SessionRetentionPlanStatus.Should().Contain("edited");
        fixture.SessionPlanReader.Result = new(SessionRetentionPlanStatus.Incomplete, null, "stamp");
        await fixture.ViewModel.PreviewSessionRetentionCommand.ExecuteAsync();
        fixture.ViewModel.SessionRetentionPlanStatus.Should().Contain("Incomplete").And.Contain("No count is available");
        fixture.SessionPlanReader.Result = new(SessionRetentionPlanStatus.Unavailable, null, null);
        await fixture.ViewModel.PreviewSessionRetentionCommand.ExecuteAsync();
        fixture.ViewModel.SessionRetentionPlanStatus.Should().Contain("Unavailable").And.Contain("No count is available");
        await fixture.ViewModel.RefreshSessionRetentionCommand.ExecuteAsync();
        fixture.ViewModel.SessionRetentionPlanStatus.Should().Be("Checking the current limits discarded the previous preview. The preview did not change any sessions.");
        fixture.SessionPlanReader.Result = new(SessionRetentionPlanStatus.Complete, new(0, 0, 0, 0, 0, 0, 0, 0, 0), "stamp");
        await fixture.ViewModel.PreviewSessionRetentionCommand.ExecuteAsync();
        fixture.ViewModel.SessionRetentionPlanStatus.Should().Contain("Sessions checked: 0");
        fixture.ViewModel.BindSessionRetentionNativeLifetime(static () => false);
        fixture.ViewModel.SessionRetentionPlanStatus.Should().Contain("retired");
        fixture.ViewModel.CanPreviewSessionRetention.Should().BeFalse();
        fixture.ViewModel.Dispose();
        fixture.SessionPlanReader.Signal();
    }

    [Theory]
    [InlineData("private")]
    [InlineData("owner")]
    [InlineData("call")]
    [InlineData("source")]
    public async Task PrivacyOwnershipCallAndSourceLossRetireNativeResultsWithoutReplay(string reason)
    {
        var fixture = new Fixture(enableSessionRetention: true, enableDiagnosticRetention: true, enableSessionRetentionPlanner: true);
        await using var admission = fixture.DiagnosticAdmission;
        await fixture.ViewModel.InitializeAsync();
        fixture.ViewModel.BindDiagnosticRetentionNativeLifetime(static () => true);
        fixture.ViewModel.BindSessionRetentionNativeLifetime(static () => true);
        await fixture.ViewModel.RefreshSessionRetentionCommand.ExecuteAsync();
        fixture.ViewModel.ProposedSessionArchiveDays = 1;
        fixture.ViewModel.ProposedSessionDeleteDays = 3;
        await fixture.ViewModel.PreviewSessionRetentionCommand.ExecuteAsync();
        if (reason is "private")
        {
            var current = fixture.PrivacyObservation.Current;
            fixture.PrivacyObservation.Publish(new(current, current with { TopologyRevision = current.TopologyRevision + 1 },
                Kora.Core.Platform.WindowsPrivacyChangeReason.DeviceTopology));
        }
        if (reason is "owner") { fixture.ViewModel.BindCallOwnershipGate(static () => false); }
        if (reason is "call")
        {
            await fixture.ViewModel.SetManualCallAsync(true, RequestOrigin.LocalUi, fixture.ViewModel.CallPolicyRevision,
                TestContext.Current.CancellationToken);
        }
        if (reason is "source") { fixture.SessionPlanReader.Signal(); }
        if (reason is "source")
        {
            fixture.ViewModel.SessionRetentionPlanStatus.Should().Be("The source or preference changed, so the preview was discarded. No policy or session changed.");
        }
        else { fixture.ViewModel.SessionRetentionPlanStatus.Should().Contain("retired"); }
        fixture.SessionPlanReader.Requests.Should().HaveCount(1);
        fixture.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("failure")]
    [InlineData("close")]
    [InlineData("private-revision")]
    [InlineData("owner-revision")]
    public async Task PendingNativePreviewCannotPublishAfterFailureClosureOrRevisionLoss(string reason)
    {
        var fixture = new Fixture(enableSessionRetention: true, enableDiagnosticRetention: true, enableSessionRetentionPlanner: true);
        await using var admission = fixture.DiagnosticAdmission;
        await fixture.ViewModel.InitializeAsync();
        fixture.ViewModel.BindDiagnosticRetentionNativeLifetime(static () => true);
        fixture.ViewModel.BindSessionRetentionNativeLifetime(static () => true);
        await fixture.ViewModel.RefreshSessionRetentionCommand.ExecuteAsync();
        fixture.ViewModel.ProposedSessionArchiveDays = 1;
        fixture.ViewModel.ProposedSessionDeleteDays = 3;
        var owner = 1L;
        fixture.ViewModel.BindCallOwnershipGate(static () => true, () => owner);
        var pending = new TaskCompletionSource<SessionRetentionPlanResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.SessionPlanReader.Pending = pending.Task;
        var task = fixture.ViewModel.PreviewSessionRetentionCommand.ExecuteAsync();
        if (reason is "close")
        {
            fixture.Dispatcher.DeferPosts = true;
            fixture.SessionPlanReader.Signal();
            fixture.ViewModel.Dispose();
            fixture.Dispatcher.FlushPosts();
        }
        if (reason is "private-revision")
        {
            var current = fixture.PrivacyObservation.Current;
            fixture.PrivacyObservation.Publish(new(current, current with { TopologyRevision = current.TopologyRevision + 1 },
                Kora.Core.Platform.WindowsPrivacyChangeReason.DeviceTopology));
        }
        if (reason is "owner-revision")
        {
            owner++;
            typeof(Kora.Application.ViewModels.MainViewModel).GetMethod("RetireIneligibleSessionRetentionPlan",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(fixture.ViewModel, []);
        }
        if (reason is "failure") { pending.SetException(new IOException("private source unavailable")); }
        else { pending.SetResult(fixture.SessionPlanReader.Result); }
        await task;
        fixture.ViewModel.SessionRetentionPlanStatus.Should().NotContain("Sessions observed:");
        if (reason is "failure") { fixture.ViewModel.SessionRetentionPlanStatus.Should().Contain("failed"); }
        fixture.ViewModel.Dispose();
    }

    [Fact]
    public async Task DirectStaleCallbackIsRefusedEvenWhenInvokedAfterCommandEligibility()
    {
        var fixture = new Fixture();
        var method = typeof(Kora.Application.ViewModels.MainViewModel).GetMethod("PreviewSessionRetentionAsync",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        await (Task)method.Invoke(fixture.ViewModel, [])!;
        fixture.ViewModel.CanPreviewSessionRetention.Should().BeFalse();
        fixture.ViewModel.Dispose();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task PreviewFailureLoggingNeverRetainsPrivateExceptionMessagesOrPaths(bool enabled, bool unexpected)
    {
        var log = new RetentionPreviewLogger(enabled);
        var fixture = new Fixture(logger: log, enableSessionRetention: true, enableDiagnosticRetention: true,
            enableSessionRetentionPlanner: true);
        await using var admission = fixture.DiagnosticAdmission;
        await fixture.ViewModel.InitializeAsync();
        fixture.ViewModel.BindDiagnosticRetentionNativeLifetime(static () => true);
        fixture.ViewModel.BindSessionRetentionNativeLifetime(static () => true);
        await fixture.ViewModel.RefreshSessionRetentionCommand.ExecuteAsync();
        fixture.ViewModel.ProposedSessionArchiveDays = 1;
        fixture.ViewModel.ProposedSessionDeleteDays = 3;
        fixture.SessionPlanReader.Pending = Task.FromException<SessionRetentionPlanResult>(
            unexpected ? new NotSupportedException(@"private-sentinel Q:\private\session-retention.txt")
                : new IOException(@"private-sentinel Q:\private\session-retention.txt"));
        if (unexpected)
        {
            fixture.ViewModel.PreviewSessionRetentionCommand.Execute(null);
            await log.Failure.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        }
        else { await fixture.ViewModel.PreviewSessionRetentionCommand.ExecuteAsync(); }
        fixture.ViewModel.SessionRetentionPlanStatus.Should().Contain("failed").And.NotContain("private-sentinel");
        var failures = log.Events.Where(entry => entry.Name is "SessionRetentionPreviewFailed").ToArray();
        if (enabled)
        {
            failures.Should().ContainSingle();
            failures[0].Message.Should().Contain(unexpected ? nameof(NotSupportedException) : nameof(IOException))
                .And.NotContain("private-sentinel").And.NotContain(@"Q:\private");
            failures[0].Exception.Should().BeNull();
        }
        else { failures.Should().BeEmpty(); }
        fixture.ViewModel.Dispose();
    }

    private sealed class RetentionPreviewLogger(bool enabled) : ILogger<Kora.Application.ViewModels.MainViewModel>
    {
        internal List<(string? Name, string Message, Exception? Exception)> Events { get; } = [];
        internal TaskCompletionSource Failure { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => enabled;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Events.Add((eventId.Name, formatter(state, exception), exception));
            if (eventId.Name is "SessionRetentionPreviewFailed") { Failure.TrySetResult(); }
        }
    }
}

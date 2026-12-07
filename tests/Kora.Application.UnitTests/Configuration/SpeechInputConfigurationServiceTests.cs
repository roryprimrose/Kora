using System.Diagnostics;

using AwesomeAssertions;

using Kora.Application.Communication;
using Kora.Application.Configuration;
using Kora.Application.Dependencies;
using Kora.Application.Hosting;
using Kora.Application.Voice;
using Kora.Core.Auditing;
using Kora.Core.Communication;
using Kora.Core.Configuration;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Voice;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;

namespace Kora.Application.UnitTests.Configuration;

[Collection("Host tracing")]
public sealed class SpeechInputConfigurationServiceTests : IDisposable
{
    private readonly ActivityListener listener = new()
    {
        ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
        Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
    };

    public SpeechInputConfigurationServiceTests() => ActivitySource.AddActivityListener(listener);
    public void Dispose() => listener.Dispose();

    [Fact]
    public async Task UnboundProfileInspectionRemainsDefaultAndNativeSyntaxDoesNotConferQualification()
    {
        await using var fixture = new Fixture();
        fixture.Service.GetProfiles().Should().Equal(SpeechInputProfileCatalogue.Profiles);
        var command = SpeechInputCommand.Parse("set settings.speech-audio.input.components to pocketsphinx-5-1-1-en-us-cpu-v1 Cpu CaptureLifetime", "Nova")!;
        command.Selection.Should().Be(SpeechInputProfileCatalogue.NativeWakeSelection);
        command.Operation.Should().Be(AppearanceCommandOperation.Set);
        SpeechInputProfileCatalogue.UnavailableReason(command.Selection!).Should().NotBeNull();
        new SpeechInputConfigurationState(null, null, null, 0, null).Describe().Should().Contain("Speech input is unavailable.")
            .And.Contain("The requested choice is unknown.");
    }

    [Theory]
    [InlineData(RequestOrigin.LocalUi, SecurityAuditInitiator.LocalUser)]
    [InlineData(RequestOrigin.LocalUi, SecurityAuditInitiator.TypedCommand)]
    [InlineData(RequestOrigin.ActivatedVoice, SecurityAuditInitiator.VoiceCommand)]
    public async Task SelectionUsesOneHostPathWithoutOpeningCaptureOrSubstitutingProviders(RequestOrigin origin, SecurityAuditInitiator initiator)
    {
        await using var fixture = new Fixture();
        var unavailable = SpeechInputSelection.Default with { Resource = SpeechInputResource.Gpu };
        (await fixture.Select(unavailable, origin, initiator)).Should().BeTrue();
        fixture.Service.Get().Saved.Should().Be(unavailable);
        fixture.Service.Get().Desired.Should().Be(unavailable);
        fixture.Service.Get().Effective.Should().BeNull();
        fixture.Service.Get().UnavailableReason.Should().Contain("Windows commands only work");
        fixture.Runtime.ProfileGeneration.Should().Be(new SpeechInputGeneration(1, unavailable));
        fixture.Runtime.IsProfileAvailable.Should().BeFalse();
        fixture.Runtime.Retirements.Should().Be(1);
        fixture.Runtime.ActiveLease.Should().BeFalse();
        fixture.Audit.Events.Select(item => item.Outcome).Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded);
        fixture.Audit.Requests.Should().OnlyContain(request => request.Origin == origin);
        fixture.Audit.Requests.Distinct().Should().ContainSingle();
        fixture.Audit.Contexts.Should().OnlyContain(context => context.TraceId != default && context.SpanId != default);
        (await fixture.Select(SpeechInputSelection.Default, origin, initiator)).Should().BeTrue();
        fixture.Service.Get().Effective!.Number.Should().Be(2);
        fixture.Runtime.IsProfileAvailable.Should().BeTrue();
    }

    [Theory]
    [InlineData("save")]
    [InlineData("readback")]
    [InlineData("confirm")]
    [InlineData("audit")]
    [InlineData("terminal")]
    public async Task UnconfirmedWritesDoNotAdvanceGenerationAndHoldCaptureUnavailable(string failure)
    {
        await using var fixture = new Fixture();
        if (failure is "save") { fixture.Preferences.SaveFailure = true; }
        if (failure is "readback") { fixture.Preferences.MismatchReadback = true; }
        if (failure is "confirm") { fixture.Preferences.ConfirmFailure = true; }
        if (failure is "audit") { fixture.Audit.FailSuccess = true; }
        if (failure is "terminal")
        {
            fixture.Store.BeforeCommit = record =>
            {
                if (record.IsTerminal && fixture.Preferences.Pending) { throw new IOException("fixture terminal receipt failure"); }
            };
        }
        await FluentActions.Awaiting(() => fixture.Select(SpeechInputSelection.Default)).Should().ThrowAsync<Exception>();
        fixture.Runtime.ProfileGeneration.Number.Should().Be(0);
        fixture.Runtime.IsProfileAvailable.Should().BeFalse();
        fixture.Runtime.ActiveLease.Should().BeFalse();
        fixture.Service.Get().Effective.Should().BeNull();
        fixture.Preferences.Pending.Should().BeTrue();
    }

    [Theory]
    [InlineData("eligibility")]
    [InlineData("call-revision")]
    [InlineData("saved")]
    [InlineData("privacy-during-retirement")]
    public async Task StaleOrRevokedInputsNeverWritePreferences(string change)
    {
        await using var fixture = new Fixture();
        if (change is "eligibility") { fixture.Eligible = false; }
        if (change is "saved") { fixture.Preferences.Value = SpeechInputSelection.Default; }
        if (change is "privacy-during-retirement") { fixture.Runtime.BeforeReturn = () => fixture.Eligible = false; }
        if (change is "call-revision")
        {
            (await fixture.Select(SpeechInputSelection.Default, callRevision: -1)).Should().BeFalse();
            fixture.Audit.Events.Last().Outcome.Should().Be(SecurityAuditOutcome.Denied);
        }
        else
        {
            await FluentActions.Awaiting(() => fixture.Select(SpeechInputSelection.Default)).Should().ThrowAsync<Exception>();
        }
        fixture.Preferences.Writes.Should().Be(0);
        fixture.Runtime.ProfileGeneration.Number.Should().Be(0);
    }

    [Fact]
    public async Task InvalidStartupPreferenceDoesNotActivateTheBaseline()
    {
        await using var fixture = new Fixture(invalidStartup: true);
        fixture.Service.Get().Desired.Should().BeNull();
        fixture.Service.Get().Effective.Should().BeNull();
        fixture.Runtime.IsProfileAvailable.Should().BeFalse();
    }

    [Fact]
    public async Task CancellationJoinsRetirementAndDoesNotPublishAConfiguration()
    {
        await using var fixture = new Fixture();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        fixture.Token = cancellation.Token;
        fixture.Runtime.BeforeReturn = cancellation.Cancel;
        await FluentActions.Awaiting(() => fixture.Select(SpeechInputSelection.Default))
            .Should().ThrowAsync<OperationCanceledException>();
        fixture.Runtime.ProfileGeneration.Number.Should().Be(0);
        fixture.Runtime.ActiveLease.Should().BeFalse();
        fixture.Preferences.Writes.Should().Be(0);
        fixture.Audit.Events.Select(item => item.Outcome).Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Cancelled);
        fixture.Service.Get().Desired.Should().Be(SpeechInputSelection.Default);
        fixture.Service.Get().SavedStateKnown.Should().BeTrue();
    }

    [Theory]
    [InlineData(CallState.Active)]
    [InlineData(CallState.Unknown)]
    public async Task ProtectedCallsCannotRelabelOriginalVoiceAsNativeInput(CallState state)
    {
        await using var fixture = new Fixture();
        fixture.Call.Set(state);
        using (var original = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice), HostActivityLayer.Application, HostOperation.Request))
        {
            (await fixture.Select(SpeechInputSelection.Default, RequestOrigin.LocalUi, SecurityAuditInitiator.LocalUser)).Should().BeFalse();
            fixture.Preferences.Writes.Should().Be(0);
            fixture.Audit.Events.Last().Initiator.Should().Be(SecurityAuditInitiator.VoiceCommand);
            fixture.Audit.Requests.Should().OnlyContain(request => request.Origin == RequestOrigin.ActivatedVoice);
            original.Complete(HostOperationOutcome.Completed);
        }
        (await fixture.Select(SpeechInputSelection.Default)).Should().BeTrue();
    }

    [Fact]
    public async Task HostSystemContextDoesNotGrantNativeInputAuthority()
    {
        await using var fixture = new Fixture();
        using var original = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem), HostActivityLayer.Application, HostOperation.Request);
        await FluentActions.Awaiting(() => fixture.Select(SpeechInputSelection.Default)).Should().ThrowAsync<InvalidOperationException>();
        fixture.Runtime.Retirements.Should().Be(0);
        fixture.Preferences.Writes.Should().Be(0);
        original.Complete(HostOperationOutcome.Completed);
    }

    [Fact]
    public async Task AdmissionLostDuringConfirmationLeavesPendingEvidenceAndNoNewGeneration()
    {
        await using var fixture = new Fixture();
        fixture.Preferences.AfterConfirm = () => fixture.Eligible = false;
        await FluentActions.Awaiting(() => fixture.Select(SpeechInputSelection.Default)).Should().ThrowAsync<InvalidDataException>();
        fixture.Preferences.Pending.Should().BeTrue();
        fixture.Runtime.ProfileGeneration.Number.Should().Be(0);
        fixture.Runtime.IsProfileAvailable.Should().BeFalse();
        fixture.Service.Get().SavedStateKnown.Should().BeFalse();
    }

    [Theory]
    [InlineData("get settings.speech-audio.input.components", AppearanceCommandOperation.Get)]
    [InlineData("Nova, status settings.speech-audio.input.components", AppearanceCommandOperation.Get)]
    [InlineData("set settings.speech-audio.input.components to windows-activated-v1 WindowsManaged CaptureLifetime", AppearanceCommandOperation.Set)]
    [InlineData("Nova, set settings.speech-audio.input.components to windows-activated-v1 Gpu KeepLoaded", AppearanceCommandOperation.Set)]
    [InlineData("set settings.speech-audio.input.components to unknown Cpu KeepLoaded", AppearanceCommandOperation.Clarify)]
    [InlineData("set settings.speech-audio.input.components to windows-activated-v1 0 0", AppearanceCommandOperation.Clarify)]
    [InlineData("set settings.speech-audio.input.components to windows-activated-v1 WindowsManaged,Cpu CaptureLifetime", AppearanceCommandOperation.Clarify)]
    [InlineData("set settings.speech-audio.input.components to windows-activated-v1 Cpu KeepLoaded extra", AppearanceCommandOperation.Clarify)]
    public void ParserAdmitsOnlyCompleteKnownTuples(string text, AppearanceCommandOperation expected)
    {
        SpeechInputCommand.Parse(text, "Nova")!.Operation.Should().Be(expected);
        SpeechInputCommand.Parse("unrelated", "Nova").Should().BeNull();
    }

    [Theory]
    [InlineData("review settings.speech-audio.input.components install fixture-input", SpeechComponentOperation.Prepare)]
    [InlineData("Nova, review settings.speech-audio.input.components remove fixture-input", SpeechComponentOperation.Remove)]
    public void ComponentParserRequiresOneExactIdentity(string text, SpeechComponentOperation operation)
    {
        var parsed = SpeechInputCommand.Parse(text, "Nova")!;
        parsed.Component!.Operation.Should().Be(operation);
        parsed.Component.ComponentId.Should().Be("fixture-input");
        parsed.Component.Decision.Should().BeNull();
    }

    [Theory]
    [InlineData("get settings.speech-audio.input.components components", null)]
    [InlineData("confirm settings.speech-audio.input.components component", true)]
    [InlineData("cancel settings.speech-audio.input.components component", false)]
    public void ComponentParserSeparatesDiscoveryAndReviewDecisions(string text, bool? decision)
    {
        var parsed = SpeechInputCommand.Parse(text, "Kora")!;
        parsed.Component!.Operation.Should().BeNull();
        parsed.Component.ComponentId.Should().BeNull();
        parsed.Component.Decision.Should().Be(decision);
    }

    [Theory]
    [InlineData("review settings.speech-audio.input.components install")]
    [InlineData("review settings.speech-audio.input.components install fixture-input extra")]
    [InlineData("review settings.speech-audio.input.components verify fixture-input")]
    [InlineData("review settings.speech-audio.input.components install Fixture-input")]
    [InlineData("review settings.speech-audio.input.components remove ../fixture")]
    [InlineData("review settings.speech-audio.input.components remove -fixture")]
    [InlineData("review settings.speech-audio.input.components remove fixture-")]
    public void ComponentParserRejectsAmbiguousIncompleteAndNoncanonicalTargets(string text) =>
        SpeechInputCommand.Parse(text, "Kora")!.Operation.Should().Be(AppearanceCommandOperation.Clarify);

    [Fact]
    public void ComponentParserPhrasesAreDisjointFromOtherFixedAndDynamicCommandParsers()
    {
        var added = SpeechInputCommand.FixedPhrases.Where(phrase => phrase.Contains("component", StringComparison.Ordinal)
            || phrase.StartsWith("review settings.speech-audio.input.components", StringComparison.Ordinal)).ToArray();
        var assemblies = new[] { typeof(SpeechInputCommand).Assembly, typeof(Kora.Core.Commands.SessionCommand).Assembly };
        foreach (var type in assemblies.SelectMany(assembly => assembly.GetTypes()))
        {
            if (type == typeof(SpeechInputCommand)) { continue; }
            if (!type.Name.EndsWith("Command", StringComparison.Ordinal)) { continue; }
            if (type.GetProperty("FixedPhrases", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)?
                .GetValue(null) is IEnumerable<string> phrases)
            {
                foreach (var phrase in phrases)
                {
                    added.Should().NotContain(phrase);
                    var parsed = SpeechInputCommand.Parse(phrase, "Kora");
                    if (parsed is not null) { parsed.Operation.Should().Be(AppearanceCommandOperation.Clarify); }
                }
            }
            var parse = type.GetMethod("Parse", [typeof(string), typeof(string)]);
            if (parse is null) { continue; }
            foreach (var phrase in added)
            {
                foreach (var input in new[] { phrase, "Kora, " + phrase })
                {
                    var parsed = parse.Invoke(null, [input, "Kora"]);
                    if (parsed is not null)
                    {
                        parsed.GetType().GetProperty("Operation")?.GetValue(parsed)?.ToString()
                            .Should().BeOneOf(["Invalid", "Clarify"], type.FullName + " must not execute " + input);
                    }
                }
            }
        }
    }

    [Theory]
    [InlineData("get settings.speech-audio.input.device")]
    [InlineData("status settings.speech-audio.input.device")]
    [InlineData("set settings.speech-audio.input.device to mic")]
    [InlineData("Nova, set settings.speech-audio.input.device to mic")]
    [InlineData("get settings.speech-audio.input.components.other")]
    public void ProfileParserDoesNotInterceptAnotherSetting(string text)
    {
        SpeechInputCommand.Parse(text, "Nova").Should().BeNull();
    }

    [Theory]
    [InlineData("get settings.speech-audio.input.components extra")]
    [InlineData("get settings.speech-audio.input.components\n")]
    [InlineData("set settings.speech-audio.input.components")]
    [InlineData("set settings.speech-audio.input.components to windows-activated-v1 Other CaptureLifetime")]
    [InlineData("set settings.speech-audio.input.components to windows-activated-v1 WindowsManaged Other")]
    [InlineData("set settings.speech-audio.input.components to windows-activated-v1 WindowsManaged 99")]
    [InlineData("set settings.speech-audio.input.components to windows-activated-v1 99 CaptureLifetime")]
    [InlineData("set settings.speech-audio.input.components to windows-activated-v1 WindowsManaged,Cpu CaptureLifetime")]
    public void ProfileParserRejectsInvalidCompleteInput(string text)
    {
        SpeechInputCommand.Parse(text, "Kora")!.Operation.Should().Be(AppearanceCommandOperation.Clarify);
    }

    [Fact]
    public void ProfileParserRejectsOversizeInputAndNameLookalikes()
    {
        SpeechInputCommand.Parse("Nova get settings.speech-audio.input.components", "Nova")!.Operation.Should().Be(AppearanceCommandOperation.Get);
        SpeechInputCommand.Parse("get settings.speech-audio.input.components " + new string('x', 1024), "Kora")!.Operation.Should().Be(AppearanceCommandOperation.Clarify);
        SpeechInputCommand.Parse("Koral get settings.speech-audio.input.components", "Kora").Should().BeNull();
        SpeechInputCommand.Parse("Kora", "Kora").Should().BeNull();
    }

    [Theory]
    [InlineData("saved")]
    [InlineData("unavailable")]
    [InlineData("malformed")]
    [InlineData("access")]
    public async Task StartupKeepsSavedSelectionAndFailureStateSeparate(string kind)
    {
        await using var fixture = new Fixture(startup: kind);
        var state = fixture.Service.Get();
        if (kind is "malformed" or "access")
        {
            state.SavedStateKnown.Should().BeFalse();
            state.Effective.Should().BeNull();
            state.Describe().Should().Contain("Your saved choice couldn't be read.").And.Contain("The requested choice is unknown.")
                .And.NotContain("SpeechInputSelection");
        }
        else
        {
            state.Saved.Should().NotBeNull();
            state.Describe().Should().Contain("Saved on this device.").And.NotContain("SpeechInputSelection");
            if (kind is "unavailable") { state.Effective.Should().BeNull(); }
            else { state.Effective.Should().NotBeNull(); }
        }
    }

    [Fact]
    public async Task DefaultInspectionDoesNotImplyASavedPreference()
    {
        await using var fixture = new Fixture();
        fixture.Service.Get().Describe().Should().Contain("Using Windows activated commands.").And.Contain("Using the default.")
            .And.Contain("I check the Windows recognizer").And.NotContain("isn't in use");
        fixture.Runtime.HoldUnavailable();
        fixture.Service.Get().UnavailableReason.Should().Be("Speech capture is unavailable or switching profiles. No microphone was opened; use typed or on-screen input.");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExactResidencyQualificationControlsReviewChoicesButCannotAuthorizeRestart(bool qualified)
    {
        await using var fixture = new Fixture(keepLoadedQualified: qualified);
        var selection = SpeechInputSelection.Default with { Residency = SpeechInputResidency.KeepLoaded };
        fixture.Service.GetResidencies(selection.ProfileId, selection.Resource).Should().Equal(qualified
            ? [SpeechInputResidency.CaptureLifetime, SpeechInputResidency.KeepLoaded]
            : [SpeechInputResidency.CaptureLifetime]);
        var reviewed = false;
        var selecting = () => fixture.Service.SelectAsync(selection, 0, fixture.Policy.Current.Revision,
            RequestOrigin.LocalUi, SecurityAuditInitiator.LocalUser, fixture.Policy, () => true,
            TestContext.Current.CancellationToken, (review, _) =>
            {
                review.Proposed.Should().Be(new SpeechInputGeneration(1, selection));
                review.Describe().Should().Contain("KeepLoaded").And.Contain("releases its microphone");
                fixture.Runtime.Retirements.Should().Be(0);
                reviewed = true;
                return Task.FromResult(true);
            });
        if (!qualified)
        {
            await selecting.Should().ThrowAsync<InvalidOperationException>();
            reviewed.Should().BeFalse();
            fixture.Preferences.Writes.Should().Be(0);
            return;
        }
        (await selecting()).Should().BeTrue();
        reviewed.Should().BeTrue();
        fixture.Service.Get().Saved.Should().Be(selection);
        fixture.Service.Get().Effective.Should().Be(new SpeechInputGeneration(1, selection));
        var restarted = new Runtime();
        await using var configuration = new SpeechInputConfigurationService(fixture.Preferences, restarted,
            fixture.Admission, fixture.Audit, NullLogger<SpeechInputConfigurationService>.Instance);
        configuration.Get().Saved.Should().Be(selection);
        configuration.Get().Desired.Should().Be(selection);
        configuration.Get().Effective.Should().BeNull();
        configuration.Get().UnavailableReason.Should().Contain("Windows commands only work");
        fixture.Preferences.Writes.Should().Be(1);
        restarted.Retirements.Should().Be(0);
    }

    [Theory]
    [InlineData(SecurityAuditInitiator.ModelSuggestion, RequestOrigin.LocalUi)]
    [InlineData(SecurityAuditInitiator.VoiceCommand, RequestOrigin.LocalUi)]
    public async Task UntrustedInitiatorsCannotRetireCapture(SecurityAuditInitiator initiator, RequestOrigin origin)
    {
        await using var fixture = new Fixture();
        await FluentActions.Awaiting(() => fixture.Select(SpeechInputSelection.Default, origin, initiator))
            .Should().ThrowAsync<InvalidOperationException>();
        fixture.Runtime.Retirements.Should().Be(0);
    }

    [Theory]
    [InlineData("io")]
    [InlineData("cancel")]
    public async Task RetirementFailureHasOneTerminalAuditWithoutAWrite(string kind)
    {
        await using var fixture = new Fixture();
        fixture.Runtime.RetirementFailure = kind is "io" ? new IOException("retirement failed") : new OperationCanceledException();
        await FluentActions.Awaiting(() => fixture.Select(SpeechInputSelection.Default)).Should().ThrowAsync<Exception>();
        fixture.Audit.Events.Select(item => item.Outcome).Should().Equal(SecurityAuditOutcome.Requested,
            kind is "io" ? SecurityAuditOutcome.Failed : SecurityAuditOutcome.Cancelled);
        fixture.Runtime.ProfileGeneration.Number.Should().Be(0);
        fixture.Preferences.Writes.Should().Be(0);
        fixture.Service.Get().Effective.Should().BeNull();
    }

    [Theory]
    [InlineData("saved")]
    [InlineData("access")]
    [InlineData("requested-audit")]
    [InlineData("cancel-audit")]
    public async Task AdmissionOrStorageChangesCannotPublishAProfile(string change)
    {
        await using var fixture = new Fixture();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        fixture.Token = cancellation.Token;
        fixture.Audit.BeforeWrite = audit =>
        {
            if (audit.Outcome != SecurityAuditOutcome.Requested) { return; }
            switch (change)
            {
                case "saved": fixture.Preferences.Value = SpeechInputSelection.Default; break;
                case "access": fixture.Preferences.WriteFailure = new UnauthorizedAccessException(); break;
                case "requested-audit": throw new IOException("requested audit unavailable");
                case "cancel-audit": cancellation.Cancel(); break;
            }
        };
        await FluentActions.Awaiting(() => fixture.Select(SpeechInputSelection.Default)).Should().ThrowAsync<Exception>();
        fixture.Runtime.ProfileGeneration.Number.Should().Be(0);
        fixture.Preferences.Writes.Should().Be(0);
    }

    [Theory]
    [InlineData("eligible")]
    [InlineData("cancel")]
    [InlineData("call")]
    [InlineData("readback")]
    [InlineData("dispose")]
    public async Task LostTerminalAdmissionCannotActivatePersistedPreference(string change)
    {
        await using var fixture = new Fixture();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        fixture.Token = cancellation.Token;
        Task? disposal = null;
        fixture.Store.BeforeCommit = record =>
        {
            if (!record.IsTerminal || !fixture.Preferences.Pending) { return; }
            switch (change)
            {
                case "eligible": fixture.Eligible = false; break;
                case "cancel": cancellation.Cancel(); break;
                case "call": fixture.Call.Set(CallState.Active); break;
                case "readback": fixture.Preferences.MismatchReadback = true; break;
                case "dispose": disposal = fixture.Service.DisposeAsync().AsTask(); break;
            }
        };
        await FluentActions.Awaiting(() => fixture.Select(SpeechInputSelection.Default)).Should().ThrowAsync<InvalidOperationException>();
        if (disposal is not null) { await disposal; }
        fixture.Runtime.ProfileGeneration.Number.Should().Be(0);
        fixture.Runtime.IsProfileAvailable.Should().BeFalse();
        fixture.Preferences.Pending.Should().BeTrue();
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("call")]
    [InlineData("readback")]
    public async Task ConfirmationRevalidatesTheExactSavedInputAndCallPolicy(string change)
    {
        await using var fixture = new Fixture();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        fixture.Token = cancellation.Token;
        fixture.Preferences.AfterConfirm = () =>
        {
            switch (change)
            {
                case "cancel": cancellation.Cancel(); break;
                case "call": fixture.Call.Set(CallState.Active); break;
                case "readback": fixture.Preferences.Value = null; break;
            }
        };
        await FluentActions.Awaiting(() => fixture.Select(SpeechInputSelection.Default)).Should().ThrowAsync<InvalidDataException>();
        fixture.Runtime.ProfileGeneration.Number.Should().Be(0);
        fixture.Preferences.Pending.Should().BeTrue();
    }

    [Fact]
    public async Task StaleRevisionAndDisposedServiceCannotWrite()
    {
        await using var fixture = new Fixture();
        await FluentActions.Awaiting(() => fixture.Service.SelectAsync(SpeechInputSelection.Default, -1, fixture.Policy.Current.Revision,
            RequestOrigin.LocalUi, SecurityAuditInitiator.TypedCommand, fixture.Policy, static () => true, TestContext.Current.CancellationToken))
            .Should().ThrowAsync<InvalidOperationException>();
        await fixture.Service.DisposeAsync();
        await FluentActions.Awaiting(() => fixture.Select(SpeechInputSelection.Default)).Should().ThrowAsync<ObjectDisposedException>();
        fixture.Preferences.Writes.Should().Be(0);
    }

    [Fact]
    public async Task ACallTransitionBetweenReadbackAndTheCutoverLockCannotPublish()
    {
        await using var fixture = new Fixture();
        var reads = 0;
        fixture.Preferences.AfterReadBack = () =>
        {
            if (++reads == 2) { fixture.Call.Set(CallState.Active); }
        };
        await FluentActions.Awaiting(() => fixture.Select(SpeechInputSelection.Default)).Should().ThrowAsync<InvalidOperationException>();
        fixture.Runtime.ProfileGeneration.Number.Should().Be(0);
        fixture.Runtime.IsProfileAvailable.Should().BeFalse();
        fixture.Preferences.Pending.Should().BeTrue();
    }

    [Fact]
    public async Task EnabledDiagnosticsRecordStartupCommitFailureAndCancellationWithoutTupleContent()
    {
        var logger = new RecordingLogger();
        await using var invalid = new Fixture(invalidStartup: true, logger: logger);
        await using (var success = new Fixture(logger: logger))
        {
            (await success.Select(SpeechInputSelection.Default)).Should().BeTrue();
            success.Preferences.SaveFailure = true;
            await FluentActions.Awaiting(() => success.Select(SpeechInputSelection.Default)).Should().ThrowAsync<IOException>();
        }
        await using (var cancelled = new Fixture(logger: logger))
        {
            cancelled.Runtime.RetirementFailure = new OperationCanceledException();
            await FluentActions.Awaiting(() => cancelled.Select(SpeechInputSelection.Default)).Should().ThrowAsync<OperationCanceledException>();
        }
        logger.Events.Select(item => item.Name).Should().Contain(["StartupPreferenceUnavailable", "SelectionCommitted", "SelectionFailed", "SelectionCancelled"]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReviewAndConfirmationKeepOneOriginalRequestAndDoNotRetireBeforeDecision(bool confirm)
    {
        await using var fixture = new Fixture(startup: "unavailable");
        var old = fixture.Service.Get();
        HostRequest? reviewedRequest = null;
        var reviewStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var decision = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var selection = fixture.Service.SelectAsync(SpeechInputSelection.Default, old.Revision, fixture.Policy.Current.Revision,
            RequestOrigin.ActivatedVoice, SecurityAuditInitiator.VoiceCommand, fixture.Policy, () => fixture.Eligible,
            TestContext.Current.CancellationToken, async (review, token) =>
            {
                try
                {
                    reviewedRequest = HostActivity.RequireCurrent().Request;
                    review.Origin.Should().Be(RequestOrigin.ActivatedVoice);
                    review.Current.Should().Be(old);
                    review.Proposed.Should().Be(new SpeechInputGeneration(1, SpeechInputSelection.Default));
                    review.Describe().Should().Contain("Required:").And.Contain("Speech input is unavailable.")
                        .And.Contain("waits for resource release");
                }
                catch (Exception exception)
                {
                    reviewStarted.TrySetException(exception);
                    throw;
                }
                reviewStarted.SetResult();
                return await decision.Task.WaitAsync(token);
            });
        var first = await Task.WhenAny(reviewStarted.Task, selection).WaitAsync(TestContext.Current.CancellationToken);
        await first;
        fixture.Runtime.Retirements.Should().Be(0);
        fixture.Preferences.Writes.Should().Be(0);
        fixture.Service.Get().Should().Be(old);
        decision.SetResult(confirm);
        if (confirm)
        {
            (await selection).Should().BeTrue();
            fixture.Service.Get().Desired.Should().Be(SpeechInputSelection.Default);
            fixture.Runtime.ProfileGeneration.Number.Should().Be(1);
        }
        else
        {
            await FluentActions.Awaiting(() => selection).Should().ThrowAsync<OperationCanceledException>();
            fixture.Service.Get().Should().Be(old);
            fixture.Runtime.Retirements.Should().Be(0);
            fixture.Preferences.Writes.Should().Be(0);
        }
        fixture.Audit.Requests.Should().OnlyContain(request => ReferenceEquals(request, reviewedRequest));
    }

    [Theory]
    [InlineData("generation")]
    [InlineData("preference")]
    [InlineData("call")]
    [InlineData("privacy")]
    [InlineData("cancel")]
    public async Task ReviewedDriftRefusesBeforeRetiringCaptureOrWriting(string drift)
    {
        await using var fixture = new Fixture(startup: "unavailable");
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var prior = fixture.Service.Get();
        var selection = () => fixture.Service.SelectAsync(SpeechInputSelection.Default, prior.Revision, fixture.Policy.Current.Revision,
            RequestOrigin.LocalUi, SecurityAuditInitiator.LocalUser, fixture.Policy, () => fixture.Eligible, cancellation.Token,
            (review, _) =>
            {
                switch (drift)
                {
                    case "generation": fixture.Runtime.AdvanceGeneration(); break;
                    case "preference": fixture.Preferences.Value = SpeechInputSelection.Default; break;
                    case "call": fixture.Call.Set(CallState.Active); break;
                    case "privacy": fixture.Eligible = false; break;
                    case "cancel": cancellation.Cancel(); break;
                }
                return Task.FromResult(true);
            });
        await FluentActions.Awaiting(selection).Should().ThrowAsync<Exception>();
        fixture.Preferences.Writes.Should().Be(0);
        fixture.Runtime.Retirements.Should().Be(0);
        fixture.Service.Get().Desired.Should().Be(prior.Desired);
    }

    [Fact]
    public async Task UnavailableTupleCannotAcquireAReviewedSwitchOrReplaceSavedIntent()
    {
        await using var fixture = new Fixture(startup: "saved");
        var prior = fixture.Service.Get();
        var reviewed = false;
        await FluentActions.Awaiting(() => fixture.Service.SelectAsync(SpeechInputSelection.Default with { Resource = SpeechInputResource.Gpu },
            prior.Revision, fixture.Policy.Current.Revision, RequestOrigin.LocalUi, SecurityAuditInitiator.LocalUser,
            fixture.Policy, static () => true, TestContext.Current.CancellationToken, (_, _) =>
            {
                reviewed = true;
                return Task.FromResult(true);
            })).Should().ThrowAsync<InvalidOperationException>();
        reviewed.Should().BeFalse();
        fixture.Runtime.Retirements.Should().Be(0);
        fixture.Preferences.Writes.Should().Be(0);
        fixture.Service.Get().Should().Be(prior);
    }

    [Theory]
    [InlineData("confirm settings.speech-audio.input.components", true)]
    [InlineData("Nova, cancel settings.speech-audio.input.components", false)]
    public void ParserRecognizesOnlyExactProfileReviewDecisions(string input, bool decision)
    {
        SpeechInputCommand.Parse(input, "Nova")!.ReviewDecision.Should().Be(decision);
        SpeechInputCommand.Parse(input + " extra", "Nova")!.Operation.Should().Be(AppearanceCommandOperation.Clarify);
        SpeechInputCommand.Parse("confirm settings.speech-audio.input.device", "Nova").Should().BeNull();
    }

    private sealed class Fixture : IAsyncDisposable
    {
        internal Fixture(bool invalidStartup = false, string? startup = null, ILogger<SpeechInputConfigurationService>? logger = null,
            bool keepLoadedQualified = false)
        {
            Runtime.KeepLoadedQualified = keepLoadedQualified;
            Preferences.Invalid = invalidStartup;
            if (startup is "saved") { Preferences.Value = SpeechInputSelection.Default; }
            if (startup is "unavailable") { Preferences.Value = SpeechInputSelection.Default with { Residency = SpeechInputResidency.KeepLoaded }; }
            if (startup is "malformed") { Preferences.Value = SpeechInputSelection.Default with { ProfileId = "unknown" }; }
            if (startup is "access") { Preferences.ReadFailure = new UnauthorizedAccessException(); }
            Admission = new(Store, Store, new HostTaskCoordinator(Store));
            Policy = new(Call);
            Service = new(Preferences, Runtime, Admission, Audit, logger ?? NullLogger<SpeechInputConfigurationService>.Instance);
        }
        internal MemoryPreferences Preferences { get; } = new();
        internal Runtime Runtime { get; } = new();
        internal Audit Audit { get; } = new();
        internal AudioControlTestStore Store { get; } = new();
        internal AudioControlAdmission Admission { get; }
        internal Call Call { get; } = new();
        internal CallCommunicationPolicy Policy { get; }
        internal SpeechInputConfigurationService Service { get; }
        internal bool Eligible { get; set; } = true;
        internal CancellationToken Token { get; set; } = TestContext.Current.CancellationToken;
        internal Task<bool> Select(SpeechInputSelection selection, RequestOrigin origin = RequestOrigin.LocalUi,
            SecurityAuditInitiator initiator = SecurityAuditInitiator.TypedCommand, long? callRevision = null) =>
            Service.SelectAsync(selection, Service.Get().Revision, callRevision ?? Policy.Current.Revision, origin, initiator,
                Policy, () => Eligible, Token);
        public async ValueTask DisposeAsync()
        {
            await Service.DisposeAsync();
            await Admission.DisposeAsync();
            Policy.Dispose();
        }
    }

    private sealed class MemoryPreferences : ISpeechInputPreferences
    {
        internal SpeechInputSelection? Value { get; set; }
        internal bool Pending { get; private set; }
        internal bool Invalid { get; set; }
        internal bool SaveFailure { get; set; }
        internal bool ConfirmFailure { get; set; }
        internal bool MismatchReadback { get; set; }
        internal Action? AfterConfirm { get; set; }
        internal Action? AfterReadBack { get; set; }
        internal Exception? ReadFailure { get; set; }
        internal Exception? WriteFailure { get; set; }
        internal int Writes { get; private set; }
        public SpeechInputSelection? Load() => ReadFailure is { } failure ? throw failure
            : Pending || Invalid ? throw new InvalidDataException("unconfirmed") : Value;
        public SpeechInputSelection? ReadBack()
        {
            AfterReadBack?.Invoke();
            return MismatchReadback && Value is { } saved ? saved with { Resource = SpeechInputResource.Cpu } : Value;
        }
        public void BeginWrite() => Pending = true;
        public void Save(SpeechInputSelection selection)
        {
            if (WriteFailure is { } failure) { throw failure; }
            if (SaveFailure) { throw new IOException("fixture write failure"); }
            Value = selection; Writes++;
        }
        public void ConfirmWrite()
        {
            if (ConfirmFailure) { throw new IOException("fixture confirm failure"); }
            Pending = false;
            AfterConfirm?.Invoke();
        }
    }

    private sealed class Runtime : ISpeechInputProfileRuntime
    {
        public SpeechInputGeneration ProfileGeneration { get; private set; } = new(0, SpeechInputSelection.Default);
        public bool IsProfileAvailable { get; private set; }
        internal bool ActiveLease { get; private set; }
        internal bool KeepLoadedQualified { get; set; }
        public string? GetUnavailableReason(SpeechInputSelection selection, string assistantName) =>
            KeepLoadedQualified && selection == SpeechInputSelection.Default with { Residency = SpeechInputResidency.KeepLoaded }
                ? null : SpeechInputProfileCatalogue.UnavailableReason(selection);
        internal int Retirements { get; private set; }
        internal Action? BeforeReturn { get; set; }
        internal Exception? RetirementFailure { get; set; }
        internal void HoldUnavailable() => IsProfileAvailable = false;
        internal void AdvanceGeneration() => ProfileGeneration = ProfileGeneration with { Number = ProfileGeneration.Number + 1 };
        public void InitializeProfile(SpeechInputSelection? selection)
        {
            if (selection is not null) { ProfileGeneration = new(0, selection); }
            IsProfileAvailable = selection is not null && GetUnavailableReason(selection, string.Empty) is null;
        }
        public Task<ISpeechInputProfileSwitch> RetireProfileAsync(CancellationToken cancellationToken)
        {
            HostActivity.RequireCurrent();
            cancellationToken.ThrowIfCancellationRequested();
            Retirements++;
            if (RetirementFailure is { } failure) { IsProfileAvailable = false; throw failure; }
            ActiveLease = true;
            BeforeReturn?.Invoke();
            return Task.FromResult<ISpeechInputProfileSwitch>(new Lease(this));
        }
        private sealed class Lease(Runtime owner) : ISpeechInputProfileSwitch
        {
            public void Publish(SpeechInputGeneration generation)
            {
                owner.ProfileGeneration = generation;
                owner.IsProfileAvailable = owner.GetUnavailableReason(generation.Selection, string.Empty) is null;
            }
            public void HoldUnavailable() => owner.IsProfileAvailable = false;
            public ValueTask DisposeAsync() { owner.ActiveLease = false; return ValueTask.CompletedTask; }
        }
    }

    private sealed class Audit : ISecurityAuditLog
    {
        internal List<SecurityAuditEvent> Events { get; } = [];
        internal List<HostRequest> Requests { get; } = [];
        internal List<ActivityContext> Contexts { get; } = [];
        internal bool FailSuccess { get; set; }
        internal Action<SecurityAuditEvent>? BeforeWrite { get; set; }
        public void Write(SecurityAuditEvent auditEvent)
        {
            BeforeWrite?.Invoke(auditEvent);
            if (FailSuccess && auditEvent.Outcome == SecurityAuditOutcome.Succeeded) { throw new IOException("fixture terminal audit failure"); }
            Events.Add(auditEvent);
            Requests.Add(HostActivity.RequireCurrent().Request);
            Contexts.Add(Activity.Current!.Context);
        }
    }

    private sealed class Call : ICallStateService
    {
        public event EventHandler<CallStateChangedEventArgs>? StateChanged;
        public CallState CurrentState { get; private set; } = CallState.Clear;
        internal void Set(CallState state) { CurrentState = state; StateChanged?.Invoke(this, new(state)); }
        public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public void Dispose() { }
    }

    private sealed class RecordingLogger : ILogger<SpeechInputConfigurationService>
    {
        internal List<EventId> Events { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Events.Add(eventId);
    }
}
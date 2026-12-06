using AwesomeAssertions;

using Kora.Application.Skills;
using Kora.Application.ViewModels;
using Kora.Core.Commands;
using Kora.Core.Communication;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using SkillRuntimeSetupAction = Kora.Application.Skills.SkillReviewCommand.RuntimeOperation;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Fact]
    public async Task SkillReviewQuestionArrivingInsideQueueRetainsItsCompletePreview()
    {
        var f = await Fixture.CreateInitializedAsync();
        await using var details = new PendingDetailsQuestion(f);
        var navigation = new ReviewNavigation();
        f.ViewModel.BindSkillReviewNavigation(navigation, static () => 1);
        Task? question = null;
        f.Dispatcher.BeforeInvoke = () => question = details.PresentAsync();
        await f.RunAsync("open skill packages");
        await question!;
        navigation.Surfaces.Should().BeEmpty();
        f.ViewModel.HasDetailsQuestion.Should().BeTrue();
        f.ViewModel.DetailsQuestionText.Should().Contain("exact completed answer");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SkillReviewOriginalTypedAndActivatedRoutesPreserveOriginAndOnlyNavigate(bool voice)
    {
        var f = await Fixture.CreateInitializedAsync();
        await f.ViewModel.SetAssistantNameAsync("Nova", Kora.Core.Auditing.SecurityAuditInitiator.LocalUser);
        var navigation = new ReviewNavigation();
        f.ViewModel.BindSkillReviewNavigation(navigation, static () => 1);
        foreach (var phrase in SkillReviewCommand.FixedPhrases.Where(phrase => SkillReviewCommand.Parse(phrase, "Nova")!.Surface
            is SkillReviewSurface.BundledPackages or SkillReviewSurface.SharedSources))
        {
            if (voice) { await f.RaiseActivatedTranscriptAsync("Nova, " + phrase, 1); }
            else { await f.RunAsync(phrase); }
            f.ViewModel.Transcript.Should().Contain(phrase.Contains("shared", StringComparison.Ordinal)
                ? "review opened" : "Opened the built-in skills in Customizations");
        }
        navigation.Surfaces.Should().Equal(SkillReviewSurface.BundledPackages, SkillReviewSurface.BundledPackages,
            SkillReviewSurface.SharedSources, SkillReviewSurface.SharedSources);
        navigation.Origins.Should().OnlyContain(origin => origin == (voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi));

        f.Session.LockCalls.Should().Be(0);
        f.CallPreferences.SavedSettings.Should().BeNull();
        if (voice) { f.Voice.StartedPhrases.Should().Contain("Nova open skill packages"); }
        else { f.Voice.StartCalls.Should().Be(0); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SkillReviewMissingOrUnavailableNativeDoesNotClaimOpened(bool bound)
    {
        var f = await Fixture.CreateInitializedAsync();
        var navigation = new ReviewNavigation { Available = false };
        if (bound) { f.ViewModel.BindSkillReviewNavigation(navigation, static () => 1); }
        await f.RunAsync("open skill packages");
        f.ViewModel.Transcript.Should().Contain("unavailable").And.NotContain("review opened");
        navigation.Surfaces.Should().BeEmpty();
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("owner-revision")]
    [InlineData("lock")]
    [InlineData("privacy")]
    [InlineData("call")]
    [InlineData("dispose")]
    [InlineData("binding")]
    [InlineData("name")]
    public async Task SkillReviewQueuedDispatchRechecksCapturedAuthority(string change)
    {
        var f = await Fixture.CreateInitializedAsync();
        var navigation = new ReviewNavigation();
        long owner = 1;
        f.ViewModel.BindSkillReviewNavigation(navigation, () => owner);
        f.Dispatcher.BeforeInvoke = () =>
        {
            switch (change)
            {
                case "owner": f.ViewModel.BindCallOwnershipGate(static () => false); break;
                case "owner-revision": owner++; break;
                case "lock": f.Session.IsUnlocked = false; break;
                case "privacy": f.ViewModel.CloseForObservedPrivacyEvent("Synthetic test closure", false); break;
                case "call": f.CallState.SetState(CallState.Unknown); break;
                case "dispose": f.ViewModel.Dispose(); break;
                case "binding": f.ViewModel.BindSkillReviewNavigation(navigation, () => owner); break;
                case "name":
                    f.ViewModel.SetAssistantNameAsync("Nova", Kora.Core.Auditing.SecurityAuditInitiator.LocalUser)
                        .IsCompletedSuccessfully.Should().BeTrue();
                    break;
            }
        };
        await f.RunAsync("open shared skill sources");
        navigation.Surfaces.Should().BeEmpty();
        f.ViewModel.Transcript.Should().NotContain("review opened");

    }

    [Fact]
    public async Task SkillReviewReservedMalformedAndUnavailablePrefixNeverDispatchOrReachModels()
    {
        var f = new Fixture();
        f.NamePreferences.Name = "Supported Commands";
        await f.ViewModel.InitializeAsync();
        var navigation = new ReviewNavigation();
        f.ViewModel.BindSkillReviewNavigation(navigation, static () => 1);
        await f.RunAsync("Kora, open skill packages");
        f.ViewModel.Transcript.Should().Contain("original typed input");
        await f.RunAsync("open skill packages arbitrary");
        f.ViewModel.Transcript.Should().Contain("exact review-only command");
        await f.RaiseActivatedTranscriptAsync("open skill packages", 1);
        navigation.Surfaces.Should().BeEmpty();

    }

    [Theory]
    [InlineData("generation")]
    [InlineData("owner-revision")]
    [InlineData("binding")]
    [InlineData("consent")]
    public async Task SkillReviewActivatedInputRetainsPreQueueLifetime(string change)
    {
        var f = await Fixture.CreateInitializedAsync();
        var navigation = new ReviewNavigation();
        long owner = 1;
        f.ViewModel.BindSkillReviewNavigation(navigation, () => owner);
        await f.RaiseActivatedTranscriptAsync("Kora, open skill packages", 1);
        navigation.Surfaces.Clear();
        await f.ViewModel.BeginPushToTalkAsync();
        await f.ViewModel.EndPushToTalkAsync();
        var consentChange = Task.CompletedTask;
        f.Dispatcher.BeforeInvoke = () =>
        {
            if (change is "generation") { f.Voice.InvalidateCapture(); }
            if (change is "owner-revision") { owner++; }
            if (change is "binding") { f.ViewModel.BindSkillReviewNavigation(navigation, () => owner); }
            if (change is "consent")
            {
                consentChange = f.ViewModel.SetVoiceConsentAsync(false);
            }
        };
        await f.Voice.RaiseTranscriptAsync("Kora, open shared skill sources", 1);
        await consentChange;
        navigation.Surfaces.Should().BeEmpty();
        f.ViewModel.Transcript.Should().Contain("unavailable");
    }

    [Fact]
    public async Task SkillReviewRejectsHostSystemOriginAndUnprefixedVoiceWithoutChangingAnInspector()
    {
        var f = await Fixture.CreateInitializedAsync();
        var navigation = new ReviewNavigation();
        f.ViewModel.BindSkillReviewNavigation(navigation, static () => 1);
        using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem), HostActivityLayer.Application, HostOperation.Request))
        {
            await f.RunAsync("open skill packages");
        }
        await f.RaiseActivatedTranscriptAsync("open skill packages", 1);
        navigation.Surfaces.Should().BeEmpty();
        f.ViewModel.Transcript.Should().Contain("current-name activated voice");
        f.ViewModel.BindSkillReviewNavigation(null, static () => 1);
        await f.RunAsync("open skill packages");
        f.ViewModel.Transcript.Should().Contain("unavailable");
    }

    [Theory]
    [InlineData(CallState.Unavailable, true)]
    [InlineData(CallState.Clear, true)]
    [InlineData(CallState.Active, true)]
    [InlineData(CallState.Suspected, true)]
    [InlineData(CallState.Unknown, false)]
    public async Task SkillReviewUnknownCallObservationNeverBecomesNavigationAuthority(CallState state, bool eligible)
    {
        var f = await Fixture.CreateInitializedAsync();
        f.CallState.SetState(state);
        await f.Dispatcher.LastInvocation;
        f.ViewModel.IsSkillReviewCallEligible.Should().Be(eligible);
        var navigation = new ReviewNavigation();
        f.ViewModel.BindSkillReviewNavigation(navigation, static () => 1);
        await f.RunAsync("open skill packages");
        navigation.Surfaces.Count.Should().Be(eligible ? 1 : 0);
    }

    [Fact]
    public async Task SkillReviewUnconfirmedManualCallEvidenceFailsClosed()
    {
        var f = await Fixture.CreateInitializedAsync();
        f.ManualCallStore.FailOutcomeAudit = true;
        await f.RunAsync("set call.manual-active to on");
        f.ViewModel.IsSkillReviewCallEligible.Should().BeFalse();
        var navigation = new ReviewNavigation();
        f.ViewModel.BindSkillReviewNavigation(navigation, static () => 1);
        await f.RunAsync("open skill packages");
        navigation.Surfaces.Should().BeEmpty();
    }

    private sealed class ReviewNavigation : ISkillReviewNavigation
    {
        public bool Available { get; init; } = true;
        public List<SkillReviewSurface> Surfaces { get; } = [];
        public List<RequestOrigin> Origins { get; } = [];
        public long ListRevision { get; set; }
        public bool TargetCurrent { get; set; } = true;
        public Exception? ControlFailure { get; set; }
        public List<SkillReviewCommand> SourceCommands { get; } = [];
        public Func<bool>? ReviewCurrent { get; private set; }

        public bool TryOpen(SkillReviewSurface surface, Func<bool> eligible)
        {
            if (!Available || !eligible()) { return false; }
            Surfaces.Add(surface);
            Origins.Add(HostActivity.Current!.Request.Origin);
            return true;
        }

        public Func<bool> CaptureSharedSourcesEligibility()
        {
            var revision = ListRevision;
            return () => ListRevision == revision;
        }

        public async Task<string> ExecuteSharedSourcesAsync(SkillReviewCommand command, RequestOrigin origin, Func<bool> eligible,
            Func<bool> reviewEligible, Func<string, Func<bool>, CancellationToken, Task> speak)
        {
            if (ControlFailure is { } failure) { throw failure; }
            bool Current() => eligible() && TargetCurrent;
            if (origin == RequestOrigin.ActivatedVoice) { await speak("Shared skill source 1. No paths or skill content are spoken.", Current, CancellationToken.None); }
            if (!Current()) { throw new InvalidOperationException("Synthetic stale source."); }
            ReviewCurrent = reviewEligible;
            SourceCommands.Add(command);
            Origins.Add(origin);
            return "Exact shared source operation handled.";
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SharedSourceCommandsRetainOriginalChannelAndTheCapturedList(bool voice)
    {
        var f = await ReplyHostAsync();
        var navigation = new ReviewNavigation();
        f.ViewModel.BindSkillReviewNavigation(navigation, static () => 1);
        foreach (var phrase in SkillReviewCommand.FixedPhrases.Concat(SkillReviewCommand.DiscoveryPhrases)
            .Where(phrase => SkillReviewCommand.Parse(phrase, "Kora")!.SharedSourceAction is not null))
        {
            if (voice) { await f.RaiseActivatedTranscriptAsync("Kora, " + phrase, 1); }
            else { await f.RunAsync(phrase); }
            f.ViewModel.Transcript.Should().Be("Exact shared source operation handled.");
        }
        navigation.SourceCommands.Select(command => command.SharedSourceAction).Should().BeEquivalentTo(
            Enum.GetValues<SkillReviewCommand.SharedSourceOperation>().Select(operation => (SkillReviewCommand.SharedSourceOperation?)operation));
        navigation.Origins.Should().OnlyContain(origin => origin == (voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi));
        navigation.Surfaces.Should().BeEmpty();
        navigation.ReviewCurrent!().Should().BeTrue();
        if (voice) { f.TextToSpeech.SpokenText.Should().Contain("No paths or skill content"); }
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData("owned skill use inert-skill 1.0.0")]
    [InlineData("owned skill save")]
    public async Task SharedSourceListChangesDoNotRetireUnrelatedOwnedSkillVoiceAdmission(string phrase)
    {
        var f = await ReplyHostAsync();
        var navigation = new ReviewNavigation();
        f.ViewModel.BindSkillReviewNavigation(navigation, static () => 1);
        var handled = 0;
        f.ViewModel.BindOwnedSkillAuthoring((_, authority) =>
        {
            navigation.ListRevision++;
            authority.IsCurrent().Should().BeTrue();
            authority.Origin.Should().Be(RequestOrigin.ActivatedVoice);
            handled++;
            return Task.CompletedTask;
        }, null);
        f.Dispatcher.BeforeInvoke = () => navigation.ListRevision++;

        await f.RaiseActivatedTranscriptAsync("Kora, " + phrase, 1);

        handled.Should().Be(1);
        navigation.SourceCommands.Should().BeEmpty();
        await f.ViewModel.DisposeAsync();
    }

    [Fact]
    public async Task SharedSourceListChangesDoNotRetireUnrelatedCustomizationVoiceReviewOrReply()
    {
        var f = await ReplyHostAsync();
        var navigation = new ReviewNavigation();
        f.ViewModel.BindSkillReviewNavigation(navigation, static () => 1);
        Kora.Application.Definitions.CustomizationCommand? opening = null;
        f.ViewModel.CustomizationRequested += command => { opening = command; return Task.CompletedTask; };
        f.Dispatcher.BeforeInvoke = () => navigation.ListRevision++;
        await f.RaiseActivatedTranscriptAsync("Kora, delete selected owned definition", 1);
        opening.Should().NotBeNull();
        var continuation = opening!.ReviewContinuation!;
        navigation.ListRevision++;
        continuation().Should().BeTrue();
        var answered = 0;
        var target = new MainViewModel.CustomizationHostedReviewTarget("Delete exact owned file", "PRIVATE FILE CONTENT",
            continuation, (approved, origin, current) =>
            {
                navigation.ListRevision++;
                current().Should().BeTrue();
                approved.Should().BeTrue();
                origin.Should().Be(RequestOrigin.ActivatedVoice);
                answered++;
                return Task.CompletedTask;
            }) { Readback = "Instruction example. Deletes only this owned file." };
        f.ViewModel.BindCustomizationHostedReview(target);
        await f.ViewModel.ReadCustomizationReview(target, CancellationToken.None);
        navigation.ListRevision++;

        await f.RaiseActivatedTranscriptAsync("Kora, Delete exact owned file", 1);

        answered.Should().Be(1);
        navigation.SourceCommands.Should().BeEmpty();
        f.TextToSpeech.SpokenText.Should().Be(target.Readback);
        f.ViewModel.ReleaseCustomizationHostedReview(target);
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("legacy")]
    [InlineData("list")]
    [InlineData("owner")]
    [InlineData("binding")]
    [InlineData("name")]
    [InlineData("privacy")]
    [InlineData("call")]
    [InlineData("lock")]
    [InlineData("generation")]
    [InlineData("consent")]
    [InlineData("playback")]
    [InlineData("after-playback")]
    [InlineData("failure")]
    public async Task SharedSourceQueuedAndPlaybackBoundariesNeverOperateOnAnotherDisplayedList(string boundary)
    {
        var f = await ReplyHostAsync();
        var navigation = new ReviewNavigation();
        long owner = 1;
        if (boundary is not "missing")
        { f.ViewModel.BindSkillReviewNavigation(boundary is "legacy" ? new PackageReviewNavigation() : navigation, () => owner); }
        if (boundary is "failure") { navigation.ControlFailure = new IOException("Synthetic control failure."); }
        if (boundary is "playback") { f.TextToSpeech.SpeakException = new InvalidOperationException("Synthetic speech failure."); }
        if (boundary is "after-playback") { f.TextToSpeech.BeforeSpeak = () => navigation.TargetCurrent = false; }
        var consent = Task.CompletedTask;
        f.Dispatcher.BeforeInvoke = () =>
        {
            if (boundary is "list") { navigation.ListRevision++; }
            if (boundary is "owner") { owner++; }
            if (boundary is "binding") { f.ViewModel.BindSkillReviewNavigation(navigation, () => owner); }
            if (boundary is "name") { f.ViewModel.SetAssistantNameAsync("Nova", Kora.Core.Auditing.SecurityAuditInitiator.LocalUser).IsCompletedSuccessfully.Should().BeTrue(); }
            if (boundary is "privacy") { f.ViewModel.CloseForObservedPrivacyEvent("Synthetic closure", false); }
            if (boundary is "call") { f.CallState.SetState(CallState.Unknown); }
            if (boundary is "lock") { f.Session.IsUnlocked = false; }
            if (boundary is "generation") { f.Voice.InvalidateCapture(); }
            if (boundary is "consent") { consent = f.ViewModel.SetVoiceConsentAsync(false); }
        };
        await f.RaiseActivatedTranscriptAsync("Kora, discover shared skill source 1", 1);
        await consent;
        navigation.SourceCommands.Should().BeEmpty();
        f.ViewModel.Transcript.Should().NotBe("Exact shared source operation handled.");
        await f.ViewModel.DisposeAsync();
    }

    [Fact]
    public async Task SharedSourceRejectsForeignUnprefixedAndUnavailableNameInputs()
    {
        var f = await ReplyHostAsync();
        var navigation = new ReviewNavigation();
        f.ViewModel.BindSkillReviewNavigation(navigation, static () => 1);
        using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem), HostActivityLayer.Application, HostOperation.Request))
        { await f.RunAsync("refresh shared skill sources"); }
        await f.RaiseActivatedTranscriptAsync("refresh shared skill sources", 1);
        navigation.SourceCommands.Should().BeEmpty();
        await f.ViewModel.DisposeAsync();
        var unavailable = new Fixture();
        unavailable.NamePreferences.Name = "Supported Commands";
        await unavailable.ViewModel.InitializeAsync();
        unavailable.ViewModel.BindSkillReviewNavigation(navigation, static () => 1);
        await unavailable.RunAsync("Kora, refresh shared skill sources");
        navigation.SourceCommands.Should().BeEmpty();
        await unavailable.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RuntimeOpenersOnlyNavigateWithTheOriginalChannel(bool voice)
    {
        var f = await Fixture.CreateInitializedAsync();
        var navigation = new PackageReviewNavigation();
        var target = new RuntimeVoiceTarget();
        f.ViewModel.BindSkillReviewNavigation(navigation, static () => 1);
        f.ViewModel.BindSkillRuntimeSetupVoice(target, target);
        foreach (var phrase in SkillReviewCommand.FixedPhrases.Where(phrase => phrase.StartsWith("open skill runtime", StringComparison.Ordinal)))
        {
            if (voice) { await f.RaiseActivatedTranscriptAsync("Kora, " + phrase, 1); }
            else { await f.RunAsync(phrase); }
            f.ViewModel.Transcript.Should().Be("Opened PowerShell setup for built-in skills in Settings > Readiness. Nothing was checked, prepared or run.");
        }
        navigation.Packages.Should().Equal(null, "kora.session.lock", "kora.computer.shutdown", "kora.computer.restart");
        navigation.Surfaces.Should().OnlyContain(surface => surface == SkillReviewSurface.RuntimeSetup);
        navigation.Origins.Should().OnlyContain(origin => origin == (voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi));
        target.Actions.Should().BeEmpty();
        f.Session.LockCalls.Should().Be(0);
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData("question")]
    [InlineData("owner")]
    [InlineData("generation")]
    [InlineData("unprefixed")]
    public async Task RuntimeOpenerRevalidatesAdmissionBeforeSelectingAPackage(string boundary)
    {
        var f = await Fixture.CreateInitializedAsync();
        var navigation = new PackageReviewNavigation();
        long owner = 1;
        f.ViewModel.BindSkillReviewNavigation(navigation, () => owner);
        await using var details = new PendingDetailsQuestion(f);
        Task? question = null;
        f.Dispatcher.BeforeInvoke = () =>
        {
            if (boundary is "question") { question = details.PresentAsync(); }
            if (boundary is "owner") { owner++; }
            if (boundary is "generation") { f.Voice.InvalidateCapture(); }
        };
        await f.RaiseActivatedTranscriptAsync((boundary is "unprefixed" ? "" : "Kora, ") + "open skill runtime setup for lock", 1);
        if (question is not null) { await question; }
        navigation.Packages.Should().BeEmpty();
        f.ViewModel.Transcript.Should().NotContain("Opened PowerShell setup");
    }

    [Fact]
    public async Task LegacyNavigationRefusesNamedTargetsAndPointsToReadiness()
    {
        var f = await Fixture.CreateInitializedAsync();
        var navigation = new ReviewNavigation();
        f.ViewModel.BindSkillReviewNavigation(navigation, static () => 1);
        await f.RunAsync("open skill runtime setup for lock");
        navigation.Surfaces.Should().BeEmpty();
        f.ViewModel.Transcript.Should().Be("Kora couldn't open PowerShell setup for built-in skills. Open Settings > Readiness and use the PowerShell card's menu.");
    }

    private sealed class PackageReviewNavigation : ISkillReviewNavigation
    {
        public List<string?> Packages { get; } = [];
        public List<SkillReviewSurface> Surfaces { get; } = [];
        public List<RequestOrigin> Origins { get; } = [];
        public bool TryOpen(SkillReviewSurface surface, Func<bool> eligible) => TryOpen(surface, eligible, null);
        public bool TryOpen(SkillReviewSurface surface, Func<bool> eligible, string? packageId)
        {
            if (!eligible()) { return false; }
            Packages.Add(packageId);
            Surfaces.Add(surface);
            Origins.Add(HostActivity.Current!.Request.Origin);
            return true;
        }
    }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task RuntimeSetupCommandsUseOneCurrentTargetWithOriginalChannelAndCompleteSpeech(bool voice)
        {
            var f = await ReplyHostAsync();
            var target = new RuntimeVoiceTarget();
            f.ViewModel.BindSkillRuntimeSetupVoice(target, target);
            foreach (var phrase in SkillReviewCommand.FixedPhrases.Where(phrase => SkillReviewCommand.Parse(phrase, "Kora")!.RuntimeAction is not null))
            {
                if (voice) { await f.RaiseActivatedTranscriptAsync("Kora, " + phrase, 1); }
                else { await f.RunAsync(phrase); }
                f.ViewModel.Transcript.Should().Be("Exact runtime target handled.");
            }
            target.Actions.Should().Equal(Enum.GetValues<SkillRuntimeSetupAction>());
            target.Origins.Should().OnlyContain(origin => origin == (voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi));
            if (voice) { f.TextToSpeech.SpokenText.Should().Be("Exact registration-only readback."); }
            f.ViewModel.UnbindSkillRuntimeSetupVoice(target);
            await f.RunAsync("inspect skill runtime");
            f.ViewModel.Transcript.Should().Contain("refused");
            await f.ViewModel.DisposeAsync();
        }

        [Theory]
        [InlineData("missing")]
        [InlineData("multiple")]
        [InlineData("closed")]
        [InlineData("binding")]
        [InlineData("owner")]
        [InlineData("name")]
        [InlineData("privacy")]
        [InlineData("call")]
        [InlineData("generation")]
        [InlineData("playback")]
        [InlineData("after-playback")]
        [InlineData("native-failure")]
        public async Task RuntimeSetupRefusesAmbiguousStaleQueuedAndFailedReadbackWithoutAnOperation(string boundary)
        {
            var f = await ReplyHostAsync();
            var target = new RuntimeVoiceTarget();
            if (boundary is not "missing") { f.ViewModel.BindSkillRuntimeSetupVoice(target, target); }
            if (boundary is "multiple")
            { var other = new RuntimeVoiceTarget(); f.ViewModel.BindSkillRuntimeSetupVoice(other, other); }
            if (boundary is "closed") { target.IsCurrent = false; }
            if (boundary is "native-failure") { target.Failure = new IOException("Synthetic native failure."); }
            if (boundary is "playback") { f.TextToSpeech.SpeakException = new InvalidOperationException("Synthetic playback failure."); }
            if (boundary is "after-playback") { f.TextToSpeech.BeforeSpeak = () => target.IsCurrent = false; }
            f.Dispatcher.BeforeInvoke = () =>
            {
                if (boundary is "binding") { f.ViewModel.UnbindSkillRuntimeSetupVoice(target); }
                if (boundary is "owner") { f.ViewModel.BindCallOwnershipGate(static () => false); }
                if (boundary is "name")
                { f.ViewModel.SetAssistantNameAsync("Nova", Kora.Core.Auditing.SecurityAuditInitiator.LocalUser).IsCompletedSuccessfully.Should().BeTrue(); }
                if (boundary is "privacy") { f.ViewModel.CloseForObservedPrivacyEvent("Synthetic closure", false); }
                if (boundary is "call") { f.CallState.SetState(CallState.Unknown); }
                if (boundary is "generation") { f.Voice.InvalidateCapture(); }
            };
            await f.RaiseActivatedTranscriptAsync("Kora, review skill runtime prepare", 1);
            target.Actions.Should().BeEmpty();
            f.ViewModel.Transcript.Should().NotBe("Exact runtime target handled.");
            await f.ViewModel.DisposeAsync();
        }

        [Fact]
        public async Task RuntimeSetupRejectsSystemAndUnprefixedVoiceAndUnavailableNameWithoutOpeningAnything()
        {
            var f = await ReplyHostAsync();
            var target = new RuntimeVoiceTarget();
            f.ViewModel.BindSkillRuntimeSetupVoice(target, target);
            using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem), HostActivityLayer.Application, HostOperation.Request))
            { await f.RunAsync("inspect skill runtime"); }
            await f.RaiseActivatedTranscriptAsync("inspect skill runtime", 1);
            target.Actions.Should().BeEmpty();
            await f.ViewModel.DisposeAsync();
            var unavailable = new Fixture();
            unavailable.NamePreferences.Name = "Supported Commands";
            await unavailable.ViewModel.InitializeAsync();
            unavailable.ViewModel.BindSkillRuntimeSetupVoice(target, target);
            await unavailable.RunAsync("Kora, inspect skill runtime");
            target.Actions.Should().BeEmpty();
            await unavailable.ViewModel.DisposeAsync();
        }

        private sealed class RuntimeVoiceTarget : ISkillRuntimeSetupVoiceTarget
        {
            public bool IsCurrent { get; set; } = true;
            public Exception? Failure { get; set; }
            public List<SkillRuntimeSetupAction> Actions { get; } = [];
            public List<RequestOrigin> Origins { get; } = [];

            public async Task<string> ExecuteAsync(SkillRuntimeSetupAction action, RequestOrigin origin, Func<bool> eligible,
                Func<string, Func<bool>, CancellationToken, Task> speak)
            {
                if (Failure is { } failure) { throw failure; }
                bool Current() => eligible() && IsCurrent;
                if (origin == RequestOrigin.ActivatedVoice)
                { await speak("Exact registration-only readback.", Current, CancellationToken.None); }
                Current().Should().BeTrue();
                Actions.Add(action);
                Origins.Add(origin);
                return "Exact runtime target handled.";
            }
    }
}

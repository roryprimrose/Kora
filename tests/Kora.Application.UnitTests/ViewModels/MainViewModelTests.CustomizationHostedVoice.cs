using AwesomeAssertions;
using Kora.Application.ViewModels;
using Kora.Core.Hosting;
using Kora.Core.Voice;
using Kora.Core.Dependencies;
using Kora.Core.Providers;
using Kora.Core.Communication;
using Kora.Application.Definitions;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData("current")]
    [InlineData("not-authoring")]
    [InlineData("no-choices")]
    [InlineData("wrong-label")]
    [InlineData("other-command")]
    [InlineData("unrecognized")]
    public async Task AuthoringObservationRecognizesOnlyItsDisplayedDecision(string state)
    {
        var f = await ReplyHostAsync();
        f.ViewModel.IsCustomizationAuthoringReply("Kora, Send for local authoring").Should().BeFalse();
        var observation = f.ViewModel.CaptureCustomizationAuthoringObservation();
        var target = new MainViewModel.CustomizationHostedReviewTarget("Send for local authoring", string.Empty,
            observation, (_, _, _) => Task.CompletedTask)
        {
            IsAuthoring = state is not "not-authoring",
            Choices = state is "no-choices" ? null : ["Send for local authoring", "Cancel"],
        };
        f.ViewModel.BindCustomizationHostedReview(target);
        var text = state switch
        {
            "wrong-label" => "Kora, Use proposed draft",
            "other-command" => "show customizations",
            "unrecognized" => "yes",
            _ => "Kora, Send for local authoring",
        };
        f.ViewModel.IsCustomizationAuthoringReply(text).Should().Be(state is "current");
        if (state is "current")
        {
            f.ViewModel.CommandText = text;
            observation().Should().BeTrue("the displayed exact decision is not unrelated composer input");
        }
        f.ViewModel.ReleaseCustomizationHostedReview(target);
        observation().Should().BeTrue();
        f.ViewModel.CustomizationRequested += _ => Task.CompletedTask;
        await f.RunAsync("show customizations");
        observation().Should().BeFalse("unrelated input retires authoring");
        await f.ViewModel.DisposeAsync();
    }

    [Fact]
    public async Task AuthoringReplyCaptureTemporarilyReleasesBusyAndTransfersOnlyTheDisplayedDecision()
    {
        var f = await ReplyHostAsync();
        f.ViewModel.PublishCustomizationVoiceTarget(EditorVoiceTarget());
        var calls = 0;
        f.ViewModel.BindCustomizationVoice(async request =>
        {
            calls++;
            f.ViewModel.IsBusy.Should().BeTrue();
            var observation = f.ViewModel.CaptureCustomizationAuthoringObservation();
            observation().Should().BeTrue();
            using var decision = request.OpenAuthoringDecision("Interpret editor intent", TimeProvider.System);
            var target = new MainViewModel.CustomizationHostedReviewTarget("Interpret editor intent", string.Empty,
                () => decision.IsCurrent, (_, _, _) => Task.CompletedTask)
            { IsAuthoring = true, AuthoringDecision = decision };
            f.ViewModel.BindCustomizationHostedReview(target);
            try
            {
                f.ViewModel.IsBusy.Should().BeFalse();
                await f.ViewModel.BeginPushToTalkAsync();
                await f.ViewModel.EndPushToTalkAsync();
                request.IsCurrent.Should().BeFalse();
                decision.IsCurrent.Should().BeTrue();
                decision.Accept("Interpret editor intent", RequestOrigin.ActivatedVoice);
                request.IsCurrent.Should().BeTrue();
            }
            finally { f.ViewModel.ReleaseCustomizationHostedReview(target); }
            f.ViewModel.IsBusy.Should().BeTrue("the original operation still owns model work");
        });
        await f.RaiseActivatedTranscriptAsync("make this clearer", 1);
        calls.Should().Be(1);
        f.ViewModel.IsBusy.Should().BeFalse();
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ItemObservationSurvivesSeparateDecisionRepliesButRejectsUnrelatedInput(bool voiceStarted)
    {
        var f = await ReplyHostAsync();
        f.ViewModel.CommandText = "show customizations";
        Func<bool>? observation = null;
        if (voiceStarted)
        {
            await Kora.Application.Hosting.HostRequestRunner.RunAsync(RequestOrigin.ActivatedVoice, () =>
            {
                observation = f.ViewModel.CaptureCustomizationItemObservation();
                return Task.CompletedTask;
            });
        }
        else { observation = f.ViewModel.CaptureCustomizationItemObservation(); }
        observation!().Should().BeTrue();
        var answered = 0;
        var target = new MainViewModel.CustomizationHostedReviewTarget("Continue", string.Empty, observation,
            (_, _, _) => throw new InvalidOperationException("Use displayed choices."))
        {
            Choices = ["Continue", "Cancel"],
            DecisionReadback = "example. Review the previous version. You'll confirm the save next.",
            AnswerChoiceAsync = (_, _, current) =>
            {
                current().Should().BeTrue();
                observation().Should().BeTrue();
                answered++;
                return Task.CompletedTask;
            },
        };
        f.ViewModel.BindCustomizationHostedReview(target);
        await f.RaiseActivatedTranscriptAsync("Kora, Continue", 1);
        await f.RaiseActivatedTranscriptAsync("Kora, Continue", 2);
        answered.Should().Be(2);
        observation().Should().BeTrue();
        f.ViewModel.ReleaseCustomizationHostedReview(target);
        f.ViewModel.CustomizationRequested += _ => Task.CompletedTask;
        await f.RunAsync("show customizations");
        observation().Should().BeFalse("unrelated input cannot be reclassified as a decision reply");
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData("Save my changes", true)]
    [InlineData("Interpret editor intent", true)]
    [InlineData("Send for local authoring", true)]
    [InlineData("Use proposed draft", true)]
    [InlineData("Discard my changes", true)]
    [InlineData("Cancel", true)]
    [InlineData("Save", false)]
    [InlineData("yes", false)]
    [InlineData("2", false)]
    public async Task ItemDecisionAnswersOnlyAnExactDisplayedLabelWithoutSpeakingPrivateText(string choice, bool accepted)
    {
        var f = await ReplyHostAsync();
        var answers = new List<string>();
        var target = new MainViewModel.CustomizationHostedReviewTarget("Save my changes", "PRIVATE DRAFT",
            () => true, (_, _, _) => throw new InvalidOperationException("Boolean decisions cannot select a displayed label."))
        {
            Choices = ["Save my changes", "Discard my changes", "Cancel",
                "Interpret editor intent", "Send for local authoring", "Use proposed draft"],
            DecisionReadback = "example. Restoring the previous version replaces your unsaved changes.",
            AnswerChoiceAsync = (label, origin, current) =>
            {
                origin.Should().Be(RequestOrigin.ActivatedVoice);
                current().Should().BeTrue();
                answers.Add(label);
                return Task.CompletedTask;
            },
        };
        f.ViewModel.BindCustomizationHostedReview(target);
        await f.RaiseActivatedTranscriptAsync("Kora, " + choice, 1);
        answers.Should().HaveCount(accepted ? 1 : 0);
        if (accepted)
        {
            answers.Should().Equal(choice);
            f.TextToSpeech.SpokenText.Should().Contain("Restoring the previous version").And.NotContain("PRIVATE DRAFT");
        }
        f.ViewModel.ReleaseCustomizationHostedReview(target);
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CustomizationReadbackRefusesMissingSummaryOrRetiredReview(bool hasSummary)
    {
        var f = await ReplyHostAsync();
        var target = new MainViewModel.CustomizationHostedReviewTarget("Save", "PRIVATE FILE CONTENT",
            () => !hasSummary, (_, _, _) => throw new InvalidOperationException("No decision may be committed."))
            { Readback = hasSummary ? "Instruction example. Replaces only this file." : null };
        f.ViewModel.BindCustomizationHostedReview(target);
        await f.ViewModel.ReadCustomizationReview(target, CancellationToken.None);
        f.TextToSpeech.SpokenText.Should().BeNullOrEmpty();
        f.ViewModel.Transcript.Should().Contain("Spoken confirmation is unavailable");
        f.ViewModel.ReleaseCustomizationHostedReview(target);
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData("confirmed")]
    [InlineData("cancel")]
    [InlineData("not-read")]
    [InlineData("forbidden")]
    [InlineData("changed")]
    [InlineData("no-name")]
    [InlineData("mcp-first")]
    [InlineData("mcp-final")]
    public async Task CustomizationWriteRepliesNeedCompletedContentFreeReadbackAndExactCurrentChoice(string boundary)
    {
        var f = await ReplyHostAsync();
        var live = true;
        var answered = 0;
        var choice = boundary is "mcp-first" ? "Continue to separate save confirmation"
            : boundary is "mcp-final" ? "Save disabled and excluded" : "Save";
        var target = new MainViewModel.CustomizationHostedReviewTarget(choice, "PRIVATE FILE CONTENT",
            () => live, (approved, origin, current) =>
            {
                current().Should().BeTrue();
                origin.Should().Be(RequestOrigin.ActivatedVoice);
                approved.Should().Be(boundary is not "cancel");
                answered++;
                return Task.CompletedTask;
            }) { Readback = "Instruction example. Scope Kora. One file, 37 bytes. Replaces only this file." };
        f.ViewModel.BindCustomizationHostedReview(target);
        if (boundary is "forbidden") { f.ViewModel.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
        if (boundary is not "not-read") { await f.ViewModel.ReadCustomizationReview(target, CancellationToken.None); }
        if (boundary is "changed") { live = false; }
        await f.RaiseActivatedTranscriptAsync((boundary is "no-name" ? "" : "Kora, ")
            + (boundary is "cancel" ? "Cancel customization review" : choice), 1);
        answered.Should().Be(boundary is "confirmed" or "cancel" or "mcp-first" or "mcp-final" ? 1 : 0);
        f.TextToSpeech.SpokenText.Should().NotContain("PRIVATE FILE CONTENT");
        f.ViewModel.ReleaseCustomizationHostedReview(target);
        await f.ViewModel.DisposeAsync();
    }

    [Fact]
    public async Task McpSaveContinuationCannotSurviveAnAssistantNameChange()
    {
        var f = await ReplyHostAsync();
        Kora.Application.Definitions.CustomizationCommand? received = null;
        f.ViewModel.CustomizationRequested += request => { received = request; return Task.CompletedTask; };
        await f.RaiseActivatedTranscriptAsync("Kora, save this MCP server", 1);
        received!.ReviewContinuation!().Should().BeTrue();
        await f.ViewModel.SetAssistantNameAsync("Nova", Kora.Core.Auditing.SecurityAuditInitiator.LocalUser);
        received.ReviewContinuation().Should().BeFalse();
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData("Kora, delete selected owned definition")]
    [InlineData("Kora, save skill adaptation")]
    [InlineData("Kora, instructions save")]
    [InlineData("Kora, prompts save")]
    [InlineData("instructions save")]
    [InlineData("Kora, register this instruction original")]
    [InlineData("Kora, withdraw this instruction registration")]
    [InlineData("Kora, save this instruction original")]
    [InlineData("register this instruction original")]
    [InlineData("Kora, save this MCP server")]
    [InlineData("save this MCP server")]
    [InlineData("Kora, instructions create example")]
    [InlineData("Kora, instructions edit example")]
    [InlineData("Kora, instructions reload")]
    [InlineData("Kora, instructions rename renamed")]
    [InlineData("Kora, instructions recover-rename")]
    [InlineData("Kora, instructions restore")]
    [InlineData("Kora, instructions rebase")]
    [InlineData("Kora, instructions refine")]
    public async Task VoiceWriteOpeningCarriesStableOriginalAuthorityOnlyAfterNameActivation(string command)
    {
        var f = await ReplyHostAsync();
        Kora.Application.Definitions.CustomizationCommand? received = null;
        f.ViewModel.CustomizationRequested += request => { received = request; return Task.CompletedTask; };
        await f.RaiseActivatedTranscriptAsync(command, 1);
        if (command is "instructions save" or "register this instruction original" or "save this MCP server") { received.Should().BeNull(); }
        else
        {
            received.Should().NotBeNull();
            received!.ReviewContinuation.Should().NotBeNull();
            received.ReviewContinuation!().Should().BeTrue();
            f.Voice.AdvanceGeneration();
            received.IsCurrent().Should().BeFalse();
            received.ReviewContinuation().Should().BeTrue();
            await f.ViewModel.WithdrawVoiceConsentCommand.ExecuteAsync();
            received.ReviewContinuation().Should().BeFalse();
        }
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData("none")]
    [InlineData("input")]
    [InlineData("mode")]
    [InlineData("profile")]
    public async Task HostedSourceConfigurationPinsProvidersWithoutRetiringForTheDecisionCommand(string change)
    {
        var f = new Fixture(enableProviderModeConfiguration: change is "mode",
            enableProviderProfiles: change is "profile");
        await using var admission = f.OutputAdmission;
        await f.ViewModel.InitializeAsync();
        var current = f.ViewModel.CaptureCustomizationHostedConfiguration();
        var authoring = f.ViewModel.CaptureCustomizationAuthoringObservation();
        current().Should().BeTrue();
        if (change is "mode")
        {
            await f.ViewModel.RefreshProviderModeCommand.ExecuteAsync();
            f.ViewModel.SelectedProviderModeChoice = f.ViewModel.ProviderModeChoices.Single(choice => choice.Mode == ModelProviderMode.LocalFirst);
            await f.ViewModel.SaveProviderModeCommand.ExecuteAsync();
        }
        if (change is "profile")
        {
            await f.ViewModel.RefreshProviderProfileCommand.ExecuteAsync();
            f.ViewModel.SelectedProviderServiceChoice = f.ViewModel.ProviderServiceChoices.Single(choice => choice.Service == ProviderService.Claude);
            await f.ViewModel.SaveProviderServiceCommand.ExecuteAsync();
        }
        if (change is "input") { f.ViewModel.CommandText = "Kora, Read this exact source"; }
        current().Should().Be(change is "none" or "input");
        authoring().Should().Be(change is "none");
        await f.ViewModel.DisposeAsync();
    }

    [Fact]
    public async Task VoiceListDoesNotReceiveAuthoringOrWriteReviewAuthority()
    {
        var f = await ReplyHostAsync();
        CustomizationCommand? received = null;
        f.ViewModel.CustomizationRequested += command => { received = command; return Task.CompletedTask; };
        await f.RaiseActivatedTranscriptAsync("Kora, instructions list", 1);
        received.Should().NotBeNull();
        received!.Operation.Should().Be("List");
        received.ReviewContinuation.Should().BeNull();
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData("Read this exact source", false)]
    [InlineData("Read this exact source", true)]
    [InlineData("Authorize this exact hosted copy", true)]
    [InlineData("Retain and submit this one request", true)]
    [InlineData("Cancel selected hosted request", true)]
    public async Task HostedSourceDecisionsReadTheCompleteExactReviewAndPreserveTheAnswerChannel(string choice, bool voice)
    {
        var f = await ReplyHostAsync();
        f.ViewModel.CaptureCustomizationHostedConfiguration()().Should().BeTrue();
        const string text = "Source: reviewed; Kind: Agent; Byte size: 37; Target: exact chat; Provider: Copilot\nComplete source.";
        var answered = false;
        var target = new MainViewModel.CustomizationHostedReviewTarget(
            choice is "Cancel selected hosted request" ? "Read this exact source" : choice, text, () => true,
            (approved, origin, current) =>
            {
                current().Should().BeTrue();
                approved.Should().Be(choice is not "Cancel selected hosted request");
                origin.Should().Be(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
                if (voice)
                {
                    f.TextToSpeech.SpokenText.Should().Be(text + "\nDecision: " + choice);
                    f.TextToSpeech.IsSpeaking.Should().BeFalse();
                }
                answered = true;
                return Task.CompletedTask;
            });
        f.ViewModel.BindCustomizationHostedReview(target);
        Action duplicate = () => f.ViewModel.BindCustomizationHostedReview(target);
        duplicate.Should().Throw<InvalidOperationException>();
        f.ViewModel.ReleaseCustomizationHostedReview(target with { Text = "not the same binding" });
        if (voice) { await f.RaiseActivatedTranscriptAsync("Kora, " + choice, 1); }
        else { await f.RunAsync(choice); }
        answered.Should().BeTrue();
        f.ViewModel.ReleaseCustomizationHostedReview(target);
        await f.ViewModel.DisposeAsync();
    }

    [Fact]
    public async Task GenericQuestionCancellationCannotApproveOrConsumeTheSeparateHostedSourceReview()
    {
        var f = await ReplyHostAsync();
        var answered = 0;
        var target = new MainViewModel.CustomizationHostedReviewTarget("Read this exact source", "Private saved source",
            () => true, (approved, _, current) =>
            {
                current().Should().BeTrue();
                approved.Should().BeTrue();
                answered++;
                return Task.CompletedTask;
            });
        f.ViewModel.BindCustomizationHostedReview(target);
        await f.RaiseActivatedTranscriptAsync("Kora, cancel question", 1);
        answered.Should().Be(0);
        await f.RunAsync("Read this exact source");
        answered.Should().Be(1, "generic question cancellation does not consume the separate source-review binding");
        f.ViewModel.ReleaseCustomizationHostedReview(target);
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HostedSourceSpokenDecisionCannotBypassProtectedCallPlaybackPolicy(bool allowSpokenApprovals)
    {
        var f = new Fixture(enableQuestionReplies: true);
        f.VoiceConsent.Consent = true;
        f.Voice.Microphones = [new("mic", "Synthetic headset")];
        f.Voice.DefaultMicrophoneId = "mic";
        f.CallPreferences.Settings = new CallAwareSettings(true, true, allowSpokenApprovals);
        f.ViewModel.BindVoiceOwnershipGate(static () => true);
        await f.ViewModel.InitializeAsync();
        f.CallState.SetState(CallState.Active);
        await f.ViewModel.CallClosureTask;
        var answered = false;
        var target = new MainViewModel.CustomizationHostedReviewTarget("Read this exact source", "Private source",
            () => true, (_, _, _) => { answered = true; return Task.CompletedTask; });
        f.ViewModel.BindCustomizationHostedReview(target);
        await f.RaiseActivatedTranscriptAsync("Kora, Read this exact source", 1);
        answered.Should().BeFalse("protected-call speech policy cannot be bypassed by decision permission");
        f.ViewModel.ReleaseCustomizationHostedReview(target);
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData("absent")]
    [InlineData("stale")]
    [InlineData("wrong-phase")]
    [InlineData("no-activation")]
    [InlineData("output-forbidden")]
    [InlineData("changed-target")]
    [InlineData("after-playback")]
    [InlineData("released")]
    [InlineData("generation")]
    [InlineData("ownership")]
    [InlineData("answer-failure")]
    public async Task UnavailableOrChangedHostedSourceReviewCannotCommitAVoiceDecision(string boundary)
    {
        var f = await ReplyHostAsync();
        var live = boundary is not "stale";
        var answered = 0;
        f.ViewModel.PropertyChanged += (_, change) =>
        {
            if (boundary is "after-playback" && change.PropertyName is nameof(MainViewModel.IsSpeaking)
                && !f.ViewModel.IsSpeaking) { live = false; }
        };
        var target = new MainViewModel.CustomizationHostedReviewTarget("Read this exact source", "Complete private source",
            () => live, (_, _, _) =>
            {
                if (boundary is "answer-failure") { throw new IOException("Synthetic decision failure"); }
                answered++;
                return Task.CompletedTask;
            });
        if (boundary is not "absent") { f.ViewModel.BindCustomizationHostedReview(target); }
        if (boundary is "output-forbidden") { f.ViewModel.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
        f.TextToSpeech.BeforeSpeak = () =>
        {
            if (boundary is "changed-target") { live = false; }
            if (boundary is "released") { f.ViewModel.ReleaseCustomizationHostedReview(target); }
            if (boundary is "generation") { f.Voice.AdvanceGeneration(); }
            if (boundary is "ownership") { f.ViewModel.BindVoiceOwnershipGate(() => false); }
        };
        var command = boundary is "wrong-phase" ? "Authorize this exact hosted copy" : "Read this exact source";
        await f.RaiseActivatedTranscriptAsync((boundary is "no-activation" ? string.Empty : "Kora, ") + command, 1);
        answered.Should().Be(0);
        f.ViewModel.Transcript.Should().Contain("refused");
        f.ViewModel.ReleaseCustomizationHostedReview(target);
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData("none")]
    [InlineData("input")]
    [InlineData("disabled")]
    [InlineData("owner")]
    [InlineData("name")]
    public async Task HostedSourceVoiceAuthoritySurvivesOnlyUnchangedChannelState(string change)
    {
        var f = await ReplyHostAsync();
        var current = f.ViewModel.CaptureCustomizationHostedVoiceEligibility();
        var itemDecision = f.ViewModel.CaptureCustomizationItemDecision();
        current().Should().BeTrue();
        itemDecision().Should().BeTrue();
        if (change is "input") { await f.RunAsync("unrelated command"); }
        if (change is "disabled") { await f.ViewModel.WithdrawVoiceConsentCommand.ExecuteAsync(); }
        if (change is "owner") { f.ViewModel.BindVoiceOwnershipGate(() => false); }
        if (change is "name") { await f.ViewModel.SetAssistantNameAsync("Nova", Kora.Core.Auditing.SecurityAuditInitiator.LocalUser); }
        current().Should().Be(change is "none" or "input");
        itemDecision().Should().Be(change is "none" or "input");
        await f.ViewModel.DisposeAsync();
    }
}

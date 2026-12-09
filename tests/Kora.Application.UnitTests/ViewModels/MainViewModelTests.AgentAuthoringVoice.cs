using System.Reflection;

using AwesomeAssertions;

using Kora.Application.Agents;
using Kora.Application.Skills;
using Kora.Core.Hosting;
using Kora.Core.Communication;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData("current")]
    [InlineData("typed")]
    [InlineData("wrong-choice")]
    [InlineData("stale")]
    [InlineData("cancelled")]
    [InlineData("closed")]
    [InlineData("speech-forbidden")]
    [InlineData("speech-stale")]
    [InlineData("choice-withdrawn")]
    [InlineData("reply-expired")]
    [InlineData("speech-finished-stale")]
    [InlineData("owner")]
    [InlineData("host-origin")]
    [InlineData("host-target")]
    [InlineData("call")]
    [InlineData("privacy")]
    public async Task AgentDialogAnswerUsesOnlyItsDisplayedChoiceAfterContentFreeReadback(string boundary)
    {
        var f = await ReplyHostAsync();
        await using var main = f.ViewModel;
        var current = true;
        var choices = 0;
        using var cancellation = new CancellationTokenSource();
        var target = new AgentProfileAuthoringCommand.DialogDecision("Compare agent proposal", "example", "OwnedAgents-v1",
            [new(AgentProfileAuthoringAction.UseProposal, "agent author use proposal", "Stage the proposal in memory only. Nothing saved.", 0)],
            () => current, index => { index.Should().Be(0); choices++; return boundary is not "choice-withdrawn"; }, cancellation.Token);
        using var binding = main.BindAgentAuthoringDecision(target,
            boundary is "host-target" ? RequestOrigin.HostSystem : RequestOrigin.LocalUi, null);
        main.Invoking(model => model.BindAgentAuthoringDecision(target, RequestOrigin.LocalUi, null))
            .Should().Throw<InvalidOperationException>();
        if (boundary is "stale") { current = false; }
        if (boundary is "cancelled") { cancellation.Cancel(); }
        if (boundary is "closed") { binding.Dispose(); }
        if (boundary is "speech-forbidden") { main.SelectedVoice = null; }
        if (boundary is "speech-stale") { f.TextToSpeech.BeforeSpeak = () => current = false; }
        if (boundary is "owner") { main.BindVoiceOwnershipGate(static () => false); }
        if (boundary is "call") { f.CallState.SetState(CallState.Active); }
        if (boundary is "privacy") { main.CloseForObservedPrivacyEvent("Synthetic agent choice revocation", true); }
        if (boundary is "speech-finished-stale")
        {
            main.PropertyChanged += (_, args) =>
            { if (string.Equals(args.PropertyName, nameof(main.IsSpeaking), StringComparison.Ordinal) && !main.IsSpeaking) { current = false; } };
        }
        var answered = false;
        try
        {
            answered = await main.AnswerAgentAuthoringDecision(boundary is "wrong-choice"
                ? AgentProfileAuthoringAction.DiscardDraft : AgentProfileAuthoringAction.UseProposal,
                boundary is "host-origin" ? RequestOrigin.HostSystem : boundary is "typed" ? RequestOrigin.LocalUi : RequestOrigin.ActivatedVoice,
                () => boundary is not "reply-expired");
        }
        catch (InvalidOperationException) when (boundary is "speech-forbidden" or "speech-stale") { }
        answered.Should().Be(boundary is "current" or "typed");
        choices.Should().Be(boundary is "current" or "typed" or "choice-withdrawn" ? 1 : 0);
        if (boundary is "current")
        { f.TextToSpeech.SpokenText.Should().Be("Compare agent proposal. Agent example, folder OwnedAgents-v1. Stage the proposal in memory only. Nothing saved."); }
        f.Session.LockCalls.Should().Be(0);
    }

    [Theory]
    [InlineData("voice")]
    [InlineData("typed")]
    [InlineData("no-capture-service")]
    [InlineData("extra-generation")]
    [InlineData("retired-after-handover")]
    public async Task AgentDecisionHandoverAcceptsOnlyItsSuccessorAndDoesNotClearAReplacement(string boundary)
    {
        var f = boundary is "no-capture-service" ? await Fixture.CreateInitializedAsync() : await ReplyHostAsync();
        await using var main = f.ViewModel;
        var initial = f.Voice.Generation;
        var current = true;
        var retireOnComplete = false;
        var continuation = new OwnedSkillQuestionContinuation(() => f.Voice.Generation == initial, () => current,
            () => { if (retireOnComplete) { current = false; } return f.Voice.Generation; });
        var choices = 0;
        var target = new AgentProfileAuthoringCommand.DialogDecision("Compare agent proposal", "example", "OwnedAgents-v1",
            [new(AgentProfileAuthoringAction.UseProposal, "agent author use proposal", "Stage in memory only. Nothing saved.", 0)],
            continuation.IsCurrent, _ => { choices++; return true; }, TestContext.Current.CancellationToken);
        using var original = main.BindAgentAuthoringDecision(target, RequestOrigin.ActivatedVoice, continuation);
        original.Dispose();
        using var replacement = main.BindAgentAuthoringDecision(target with { }, RequestOrigin.ActivatedVoice, continuation);
        original.Dispose();
        if (boundary is "voice" or "extra-generation")
        {
            await f.ReplyVoice!.BeginReplyAsync(main.SelectedMicrophone!, ["agent author use proposal"], continuation.IsCurrent,
                TestContext.Current.CancellationToken);
            await f.ReplyVoice.EndCaptureAsync(TestContext.Current.CancellationToken);
        }
        if (boundary is "extra-generation" or "no-capture-service") { f.Voice.AdvanceGeneration(); }
        if (boundary is "retired-after-handover") { retireOnComplete = true; }
        var result = await main.AnswerAgentAuthoringDecision(AgentProfileAuthoringAction.UseProposal,
            boundary is "voice" or "extra-generation" or "no-capture-service" ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi,
            static () => true);
        result.Should().Be(boundary is "voice" or "typed");
        choices.Should().Be(boundary is "voice" or "typed" ? 1 : 0);
        replacement.Dispose();
        continuation.IsCurrent().Should().Be(boundary is "voice" or "typed");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task VoiceOriginatedDestructiveDecisionKeepsOnlyTheExactAutomaticHandover(bool stale)
    {
        var f = await AutomaticConfirmationHost();
        await using var main = f.ViewModel;
        IDisposable? binding = null;
        var current = true;
        var choices = 0;
        main.AgentProfileAuthoringRequested += async (command, origin, eligible) =>
        {
            if (command.Action == AgentProfileAuthoringAction.Create)
            {
                binding = main.BindAgentAuthoringDecision(new("Unsaved agent draft", "example", "OwnedAgents-v1",
                    [new(AgentProfileAuthoringAction.DiscardDraft, "agent author discard draft", "Discard the unsaved draft. Nothing saved.", 1)],
                    () => current && eligible(), _ => { choices++; return true; }, TestContext.Current.CancellationToken),
                    origin, command.Questions);
                return;
            }
            await main.AnswerAgentAuthoringDecision(command.Action, origin, eligible);
        };
        await f.RaiseActivatedTranscriptAsync("Kora, agent author create replacement", 1);
        f.TextToSpeech.BeforeSpeak = () =>
        { f.Voice.EarlyTranscript = "agent author discard draft"; if (stale) { current = false; } };
        if (stale)
        {
            var attempt = () => f.RaiseActivatedTranscriptAsync("Kora, agent author discard draft", 1);
            await attempt.Should().ThrowAsync<InvalidOperationException>()
                .WithMessage("Exact question playback did not complete under the original admission.");
        }
        else { await f.RaiseActivatedTranscriptAsync("Kora, agent author discard draft", 1); }
        choices.Should().Be(stale ? 0 : 1, main.Transcript);
        binding?.Dispose();
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
    }

    [Theory]
    [InlineData("confirm")]
    [InlineData("stale")]
    [InlineData("extra-generation")]
    [InlineData("no-capture-service")]
    [InlineData("voice-original")]
    [InlineData("speech-retired")]
    [InlineData("settings-unavailable")]
    public async Task ManualDestructiveConfirmationWithAutomaticRepliesOffStillRequiresExactlyTheNextCapture(string boundary)
    {
        var f = boundary is "no-capture-service" ? await Fixture.CreateInitializedAsync() : await AutomaticConfirmationHost(false);
        await using var main = f.ViewModel;
        if (boundary is "settings-unavailable") { f.ConversationalConfiguration!.HoldUnavailable(); }
        var current = true;
        var choices = 0;
        var initial = f.Voice.Generation;
        var questions = boundary is "voice-original"
            ? new OwnedSkillQuestionContinuation(() => f.Voice.Generation == initial, () => current, () => f.Voice.Generation) : null;
        using var binding = main.BindAgentAuthoringDecision(new("Unsaved agent draft", "example", "OwnedAgents-v1",
            [new(AgentProfileAuthoringAction.OverwriteOriginal, "agent author overwrite original", "Prepare a new save review; no overwrite now.", 1)],
            () => current && (questions?.IsCurrent() ?? true), _ => { choices++; return true; }, TestContext.Current.CancellationToken),
            questions is null ? RequestOrigin.LocalUi : RequestOrigin.ActivatedVoice, questions);
        using var activity = Kora.Core.Diagnostics.HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
            Kora.Core.Diagnostics.HostActivityLayer.Application, Kora.Core.Diagnostics.HostOperation.Request);
        if (boundary is "no-capture-service")
        {
            var attempt = () => main.AnswerAgentAuthoringDecision(AgentProfileAuthoringAction.OverwriteOriginal,
                RequestOrigin.ActivatedVoice, static () => true);
            await attempt.Should().ThrowAsync<InvalidOperationException>();
            choices.Should().Be(0);
            return;
        }
        if (boundary is "voice-original") { f.Voice.AdvanceGeneration(); }
        if (boundary is "speech-retired")
        {
            main.PropertyChanged += (_, args) =>
            { if (string.Equals(args.PropertyName, nameof(main.IsSpeaking), StringComparison.Ordinal) && !main.IsSpeaking) { current = false; } };
            var attempt = () => main.AnswerAgentAuthoringDecision(AgentProfileAuthoringAction.OverwriteOriginal,
                RequestOrigin.ActivatedVoice, static () => true);
            await attempt.Should().ThrowAsync<InvalidOperationException>();
            choices.Should().Be(0);
            return;
        }
        (await main.AnswerAgentAuthoringDecision(AgentProfileAuthoringAction.OverwriteOriginal,
            RequestOrigin.ActivatedVoice, static () => true)).Should().BeFalse();
        choices.Should().Be(0);
        f.Voice.AdvanceGeneration();
        if (boundary is "extra-generation") { f.Voice.AdvanceGeneration(); }
        if (boundary is "stale") { current = false; }
        if (boundary is "extra-generation")
        {
            var attempt = () => main.AnswerAgentAuthoringDecision(AgentProfileAuthoringAction.OverwriteOriginal,
                RequestOrigin.ActivatedVoice, static () => true);
            await attempt.Should().ThrowAsync<InvalidOperationException>();
        }
        else
        {
            (await main.AnswerAgentAuthoringDecision(AgentProfileAuthoringAction.OverwriteOriginal,
                RequestOrigin.ActivatedVoice, static () => true)).Should().Be(boundary is "confirm" or "voice-original" or "settings-unavailable");
        }
        choices.Should().Be(boundary is "confirm" or "voice-original" or "settings-unavailable" ? 1 : 0);
    }

    [Fact]
    public async Task AgentDialogCommandWithoutAnOpenDecisionRefusesWithoutSpeech()
    {
        var f = await ReplyHostAsync();
        await using var main = f.ViewModel;
        bool? answered = null;
        main.AgentProfileAuthoringRequested += async (command, origin, eligible) =>
            answered = await main.AnswerAgentAuthoringDecision(command.Action, origin, eligible);
        await f.RaiseActivatedTranscriptAsync("Kora, agent author use proposal", 1);
        answered.Should().BeFalse();
        main.ResponseBody.Should().Contain("doesn't match the open agent decision");
        f.TextToSpeech.SpokenText.Should().BeNullOrEmpty();
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
    }

    [Fact]
    public async Task AgentSaveCollectionLeavesOtherVoiceFamiliesCaptureBound()
    {
        var f = await ReplyHostAsync();
        await using var main = f.ViewModel;
        var initial = f.Voice.Generation;
        var current = true;
        var agent = new OwnedSkillQuestionContinuation(() => f.Voice.Generation == initial, () => current, () => f.Voice.Generation);
        var other = new OwnedSkillQuestionContinuation(() => f.Voice.Generation == initial, () => current, () => f.Voice.Generation);
        using (main.OpenAgentAuthoringSaveHandover(agent))
        {
            f.Voice.AdvanceGeneration();
            agent.IsCurrent().Should().BeTrue();
            other.IsCurrent().Should().BeFalse();
            f.Voice.InvalidateCapture();
            agent.IsCurrent().Should().BeTrue();
        }
        agent.IsCurrent().Should().BeTrue();
        main.OpenAgentAuthoringSaveHandover(null).Should().BeNull();
        f.Voice.AdvanceGeneration();
        agent.IsCurrent().Should().BeFalse();
        other.IsCurrent().Should().BeFalse();
    }

    [Theory]
    [InlineData("agent author discard draft", true)]
    [InlineData("agent author keep draft", false)]
    [InlineData("yes", false)]
    [InlineData("agent author overwrite original", false)]
    public async Task DestructiveAgentChoiceNeedsASeparateExactReplyAfterItsEffect(string reply, bool confirmed)
    {
        var f = await AutomaticConfirmationHost();
        await using var main = f.ViewModel;
        var choices = 0;
        var target = new AgentProfileAuthoringCommand.DialogDecision("Unsaved agent draft", "example", "OwnedAgents-v1",
            [new(AgentProfileAuthoringAction.DiscardDraft, "agent author discard draft", "Discard the unsaved draft. Nothing is saved.", 1)],
            static () => true, index => { index.Should().Be(1); choices++; return true; }, TestContext.Current.CancellationToken);
        using var binding = main.BindAgentAuthoringDecision(target, RequestOrigin.LocalUi, null);
        f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript = reply;
        main.AgentProfileAuthoringRequested += (command, origin, eligible) =>
            main.AnswerAgentAuthoringDecision(command.Action, origin, eligible);
        await f.RaiseActivatedTranscriptAsync("Kora, agent author discard draft", 1);
        choices.Should().Be(confirmed ? 1 : 0, main.Transcript);
        f.TextToSpeech.SpokenText.Should().Contain("Discard the unsaved draft").And.NotContain("COMPLETE CURRENT DRAFT");
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
        f.Session.LockCalls.Should().Be(0);
    }

    [Fact]
    public void AgentDialogPhrasesDoNotCollideWithActualFixedAndDiscoveryInventories()
    {
        var phrases = new[] { "agent author generate proposal", "agent author use proposal", "agent author reject proposal",
            "agent author save draft", "agent author discard draft", "agent author keep draft",
            "agent author reload original", "agent author overwrite original" };
        var inventory = new[] { typeof(MainViewModelTests).Assembly, typeof(AgentProfileAuthoringCommand).Assembly,
            typeof(Kora.Core.Commands.SessionCommand).Assembly, typeof(Kora.Tools.Files.LocalFilePreview).Assembly }
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type != typeof(AgentProfileAuthoringCommand))
            .SelectMany(type => type.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
            .Where(property => property.Name is "FixedPhrases" or "DiscoveryPhrases")
            .SelectMany(property => property.GetValue(null) as IEnumerable<string> ?? []);
        inventory.Should().Contain("owned skill review publish").And.Contain("owned skill confirm delete");
        inventory.Should().Contain("source turn off").And.Contain("source remove")
            .And.Contain("source manage confirm").And.Contain("source manage cancel");
        inventory.Should().Contain("refresh shared skill sources").And.Contain("confirm shared skill source unregister")
            .And.Contain("discover shared skill source 1").And.Contain("review shared skill source unregister 1");
        foreach (var existing in inventory)
        {
            AgentProfileAuthoringCommand.Parse(existing).Should().BeNull();
            phrases.Should().NotContain(existing);
        }
        foreach (var reply in new[] { "Read this exact source", "Authorize this exact hosted copy",
            "Retain and submit this one request", "Cancel selected hosted request", "Continue deletion",
            "Delete exact owned file", "Continue to separate save confirmation", "Save new skill", "Save",
            "Cancel customization review" })
        {
            Kora.Application.Definitions.CustomizationCommand.Parse(reply, "Kora")!.Operation.Should().Be("HostedDecision");
            AgentProfileAuthoringCommand.Parse(reply).Should().BeNull();
        }
        foreach (var phrase in phrases)
        {
            AgentProfileAuthoringCommand.Parse(phrase)!.IsDialogAnswer.Should().BeTrue();
            OwnedSkillAuthoringCommand.Parse(phrase, "Kora").Should().BeNull();
            Kora.Application.Definitions.CustomizationCommand.Parse(phrase, "Kora").Should().BeNull();
            Kora.Application.KnowledgeSources.KnowledgeSourceManageCommand.Parse(phrase, "Kora").Should().BeNull();
            SkillReviewCommand.Parse(phrase, "Kora").Should().BeNull();
        }
    }
}

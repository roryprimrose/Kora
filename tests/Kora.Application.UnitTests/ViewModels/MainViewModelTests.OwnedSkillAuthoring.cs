using AwesomeAssertions;
using Kora.Application.Skills;
using Kora.Core.Auditing;
using Kora.Core.Hosting;
using OwnedSkillConfirmation = Kora.Application.Skills.OwnedSkillAuthoringCommand.Confirmation;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData("command-text")]
    [InlineData("privacy")]
    [InlineData("retired")]
    [InlineData("call")]
    public async Task WorkflowDiscardCaptureIgnoresComposerTextButRetainsPrivacyCallAndOriginalAuthority(string change)
    {
        var f = await ReplyHostAsync();
        var authority = new OwnedSkillAuthoringAuthority(RequestOrigin.LocalUi, static () => true);
        var current = f.ViewModel.CaptureOwnedSkillWorkflowDiscardEligibility(authority);
        current().Should().BeTrue();
        switch (change)
        {
            case "command-text": f.ViewModel.CommandText = "owned skill workflow discard-draft"; break;
            case "privacy": f.ViewModel.CloseForObservedPrivacyEvent("workflow", true); break;
            case "retired": authority.Retire(); break;
            case "call":
                f.ViewModel.BindManualCallNativeLifetime(true);
                await f.ViewModel.EnableManualCallCommand.ExecuteAsync();
                break;
        }
        current().Should().Be(change is "command-text");
        f.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("save", true)]
    [InlineData("CLOSE", true)]
    [InlineData("status", false)]
    [InlineData("continue-save", false)]
    [InlineData("confirm-save", false)]
    [InlineData("discard-draft", false)]
    public async Task WorkflowSaveAndCloseAloneHandOverToTheirExactConfirmationCapture(string operation, bool handover)
    {
        var f = await ReplyHostAsync();
        var confirmed = false;
        f.ViewModel.BindOwnedSkillAuthoring(async (command, authority) =>
        {
            authority.Origin.Should().Be(RequestOrigin.ActivatedVoice);
            (authority.Questions is not null).Should().Be(handover);
            var target = new OwnedSkillAuthoringCommand("workflow", Literal: "discard-draft");
            using var binding = f.ViewModel.BindOwnedSkillConfirmation(new(target, "Discard this unsaved draft. Nothing runs.",
                static () => true, () => { confirmed = true; return true; }, TestContext.Current.CancellationToken), authority);
            if (handover)
            {
                await f.ReplyVoice!.BeginReplyAsync(f.ViewModel.SelectedMicrophone!, ["owned skill workflow discard-draft"],
                    authority.IsCurrent, TestContext.Current.CancellationToken);
                await f.ReplyVoice.EndCaptureAsync(TestContext.Current.CancellationToken);
            }
            else { f.Voice.AdvanceGeneration(); }
            var read = await f.ViewModel.ReadOwnedSkillConfirmation(target, new(RequestOrigin.ActivatedVoice, static () => true));
            if (read is not null) { read.Confirm(); }
            confirmed.Should().Be(handover);
            command.Operation.Should().Be("workflow");
        }, null);
        await f.RaiseActivatedTranscriptAsync("Kora, owned skill workflow " + operation, 1);
        confirmed.Should().Be(handover);
        f.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("current")]
    [InlineData("identity")]
    [InlineData("stage")]
    [InlineData("retired")]
    [InlineData("cancelled")]
    [InlineData("closed")]
    [InlineData("speech-forbidden")]
    [InlineData("speech-stale")]
    [InlineData("target-stale")]
    [InlineData("reply-retired")]
    [InlineData("speech-finished-stale")]
    public async Task OwnedSkillConfirmationSpeaksOnlyTheCurrentExactStageBeforeItsChoice(string boundary)
    {
        var f = await ReplyHostAsync();
        var command = new OwnedSkillAuthoringCommand("confirm-publish", "example", "1.0.0");
        using var cancellation = new CancellationTokenSource();
        var current = true;
        var targetCurrent = true;
        var choices = 0;
        var input = new OwnedSkillAuthoringAuthority(RequestOrigin.LocalUi, () => current);
        var target = new OwnedSkillConfirmation(command, "Example, ID example, version 1.0.0. Two files. Publish inactive.",
            () => targetCurrent, () => { choices++; return true; }, cancellation.Token);
        using var binding = f.ViewModel.BindOwnedSkillConfirmation(target, input);
        f.ViewModel.Invoking(main => main.BindOwnedSkillConfirmation(target, input)).Should().Throw<InvalidOperationException>();
        if (boundary is "identity") { command = command with { Id = "other" }; }
        if (boundary is "stage") { command = command with { Operation = "review-publish" }; }
        if (boundary is "retired") { input.Retire(); }
        if (boundary is "cancelled") { cancellation.Cancel(); }
        if (boundary is "closed") { binding.Dispose(); }
        if (boundary is "speech-forbidden") { f.ViewModel.SelectedVoice = null; }
        if (boundary is "speech-stale") { f.TextToSpeech.BeforeSpeak = () => current = false; }
        if (boundary is "speech-finished-stale")
        {
            f.ViewModel.PropertyChanged += (_, args) =>
            {
                if (string.Equals(args.PropertyName, nameof(f.ViewModel.IsSpeaking), StringComparison.Ordinal)
                    && !f.ViewModel.IsSpeaking) { current = false; }
            };
        }
        if (boundary is "target-stale") { targetCurrent = false; }
        var authority = new OwnedSkillAuthoringAuthority(RequestOrigin.ActivatedVoice, static () => true);
        if (boundary is "reply-retired") { authority.Retire(); }
        OwnedSkillConfirmation? read = null;
        try { read = await f.ViewModel.ReadOwnedSkillConfirmation(command, authority); }
        catch (InvalidOperationException) when (boundary is "speech-forbidden" or "speech-stale") { }
        if (read is not null) { read.Current().Should().BeTrue(); read.Confirm().Should().BeTrue(); }
        choices.Should().Be(boundary is "current" ? 1 : 0);
        if (boundary is "current") { f.TextToSpeech.SpokenText.Should().Be(target.Readback); }
        else if (boundary is not ("speech-stale" or "speech-finished-stale")) { f.TextToSpeech.SpokenText.Should().BeNullOrEmpty(); }
        f.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("voice")]
    [InlineData("typed-reply")]
    [InlineData("no-capture-service")]
    public async Task OwnedSkillConfirmationConsumesOnlyItsExactSuccessorCaptureAndPreservesReplacementBinding(string boundary)
    {
        var f = boundary is "no-capture-service" ? await Fixture.CreateInitializedAsync() : await ReplyHostAsync();
        var initial = f.Voice.Generation;
        var continuation = new OwnedSkillQuestionContinuation(() => f.Voice.Generation == initial,
            static () => true, () => f.Voice.Generation);
        var input = new OwnedSkillAuthoringAuthority(RequestOrigin.ActivatedVoice, continuation.IsCurrent) { Questions = continuation };
        var command = new OwnedSkillAuthoringCommand("review-publish", "example", "1.0.0");
        var choices = 0;
        var target = new OwnedSkillConfirmation(command, "Example, ID example, version 1.0.0. Two files. Continue review.",
            static () => true, () => { choices++; return true; }, TestContext.Current.CancellationToken);
        using var old = f.ViewModel.BindOwnedSkillConfirmation(target, input);
        old.Dispose();
        using var replacement = f.ViewModel.BindOwnedSkillConfirmation(target with { }, input);
        old.Dispose();
        if (boundary is "voice")
        {
            await f.ReplyVoice!.BeginReplyAsync(f.ViewModel.SelectedMicrophone!, ["owned skill review publish"],
                continuation.IsCurrent, TestContext.Current.CancellationToken);
            await f.ReplyVoice.EndCaptureAsync(TestContext.Current.CancellationToken);
        }
        if (boundary is "no-capture-service") { f.Voice.AdvanceGeneration(); }
        var reply = new OwnedSkillAuthoringAuthority(boundary is "typed-reply" ? RequestOrigin.LocalUi : RequestOrigin.ActivatedVoice,
            static () => true);
        var read = await f.ViewModel.ReadOwnedSkillConfirmation(command, reply);
        if (boundary is "no-capture-service") { read.Should().BeNull(); choices.Should().Be(0); }
        else
        {
            read.Should().NotBeNull();
            read!.Current().Should().BeTrue();
            read.Confirm().Should().BeTrue();
            replacement.Dispose();
            continuation.IsCurrent().Should().BeTrue();
            f.Voice.AdvanceGeneration();
            continuation.IsCurrent().Should().BeFalse();
            choices.Should().Be(1);
        }
        f.ViewModel.Dispose();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExactOwnedSkillDeletionKeepsOriginalChannelWithoutModelFallback(bool voice)
    {
        var f = await Fixture.CreateInitializedAsync();
        await f.ViewModel.SetAssistantNameAsync("Nova", SecurityAuditInitiator.LocalUser);
        OwnedSkillAuthoringCommand? captured = null;
        f.ViewModel.BindOwnedSkillAuthoring((command, authority) =>
        {
            authority.IsCurrent().Should().BeTrue();
            authority.Origin.Should().Be(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
            captured = command;
            return Task.CompletedTask;
        }, null);
        if (voice) { await f.RaiseActivatedTranscriptAsync("Nova, owned skill delete example 1.0.0", 1); }
        else { await f.RunAsync("owned skill delete example 1.0.0"); }
        captured.Should().Be(new OwnedSkillAuthoringCommand("delete", "example", "1.0.0"));

        f.Session.LockCalls.Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ObservationWorkflowAuthoringAndReviewCommandsRetainOriginalTypedOrActivatedVoiceAuthority(bool voice)
    {
        var f = await Fixture.CreateInitializedAsync();
        await f.ViewModel.SetAssistantNameAsync("Nova", SecurityAuditInitiator.LocalUser);
        var captured = new List<string>();
        f.ViewModel.BindOwnedSkillAuthoring((command, authority) =>
        {
            command.Operation.Should().Be("workflow");
            authority.IsCurrent().Should().BeTrue();
            authority.Origin.Should().Be(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
            captured.Add(command.Literal!);
            return Task.CompletedTask;
        }, null);
        foreach (var command in new[] { "create example 1.0.0", "definition: {\"steps\":[{\"tool\":\"application.get_version\",\"input\":{}}]}",
            "validate", "save", "targets", "request: unchanged original", "review example 1.0.0", "enable", "invoke", "approve-step", "status", "cancel" })
        {
            var text = "owned skill workflow " + command;
            if (voice) { await f.RaiseActivatedTranscriptAsync("Nova, " + text, 1); }
            else { await f.RunAsync(text); }
        }
        captured.Should().HaveCount(12);

        f.Session.LockCalls.Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NaturalNewSkillRequestAndClarificationsUseOriginalAuthoringRoute(bool voice)
    {
        var f = await Fixture.CreateInitializedAsync();
        await f.ViewModel.SetAssistantNameAsync("Nova", SecurityAuditInitiator.LocalUser);
        var captured = new List<OwnedSkillAuthoringCommand>();
        f.ViewModel.BindOwnedSkillAuthoring((command, authority) =>
        {
            authority.Origin.Should().Be(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
            captured.Add(command);
            return Task.CompletedTask;
        }, null);
        foreach (var command in new[] { "create a skill that  explains failures\r\nowned skill save  ",
            "owned skill expected-input:  user text  ", "owned skill expected-output:  explanation  ", "owned skill generate" })
        {
            if (voice) { await f.RaiseActivatedTranscriptAsync("Nova, " + command, 1); }
            else { await f.RunAsync(command); }
        }
        captured.Select(command => command.Operation).Should().Equal("generate-request", "expected-input", "expected-output", "generate");
        captured[0].Literal.Should().Be(" explains failures\r\nowned skill save  ");
        captured[1].Literal.Should().Be(" user text  ");
        captured[2].Literal.Should().Be(" explanation  ");

    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OwnedSkillAuthoringPreservesOriginalTypedOrCurrentNameVoiceAndLiteralPayload(bool voice)
    {
        var f = await Fixture.CreateInitializedAsync();
        await f.ViewModel.SetAssistantNameAsync("Nova", SecurityAuditInitiator.LocalUser);
        var captured = new List<(OwnedSkillAuthoringCommand Command, OwnedSkillAuthoringAuthority Authority)>();
        f.ViewModel.BindOwnedSkillAuthoring((command, authority) =>
        {
            authority.IsCurrent().Should().BeTrue();
            captured.Add((command, authority));
            return Task.CompletedTask;
        }, null);
        var input = "owned skill guidance: owned skill save";
        if (voice) { await f.RaiseActivatedTranscriptAsync("Nova, " + input, 1); }
        else { await f.RunAsync(input); }
        captured.Should().ContainSingle();
        captured[0].Command.Operation.Should().Be("guidance");
        captured[0].Command.Literal.Should().Be("owned skill save");
        captured[0].Authority.Origin.Should().Be(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);

        f.Session.LockCalls.Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OwnedSkillCritiqueAndRefineUseOriginalTypedOrActivatedVoiceAuthority(bool voice)
    {
        var f = await Fixture.CreateInitializedAsync();
        await f.ViewModel.SetAssistantNameAsync("Nova", SecurityAuditInitiator.LocalUser);
        var captured = new List<OwnedSkillAuthoringCommand>();
        f.ViewModel.BindOwnedSkillAuthoring((command, authority) =>
        {
            authority.Origin.Should().Be(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
            captured.Add(command);
            return Task.CompletedTask;
        }, null);
        foreach (var command in new[] { "owned skill critique:  unchanged  ", "owned skill refine", "owned skill cancel-refinement" })
        {
            if (voice) { await f.RaiseActivatedTranscriptAsync("Nova, " + command, 1); }
            else { await f.RunAsync(command); }
        }
        captured.Select(command => command.Operation).Should().Equal("critique", "refine", "cancel-refinement");
        captured[0].Literal.Should().Be(" unchanged  ");

    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OwnedSkillFixtureCommandsPreserveOriginalChannelAndInertExactPayload(bool voice)
    {
        var f = await Fixture.CreateInitializedAsync();
        await f.ViewModel.SetAssistantNameAsync("Nova", SecurityAuditInitiator.LocalUser);
        var captured = new List<OwnedSkillAuthoringCommand>();
        f.ViewModel.BindOwnedSkillAuthoring((command, authority) =>
        {
            authority.Origin.Should().Be(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
            captured.Add(command);
            return Task.CompletedTask;
        }, null);
        foreach (var command in new[] { "owned skill fixture:  {\"input\":\"owned skill save\"}  ", "owned skill test", "owned skill start-test", "owned skill cancel-test" })
        {
            if (voice) { await f.RaiseActivatedTranscriptAsync("Nova, " + command, 1); }
            else { await f.RunAsync(command); }
        }
        captured.Select(command => command.Operation).Should().Equal("fixture", "test", "start-test", "cancel-test");
        captured[0].Literal.Should().Be(" {\"input\":\"owned skill save\"}  ");

    }

    [Fact]
    public void FixtureStartPhraseDoesNotCollideWithTheActualFixedPhraseInventory()
    {
        const string added = "owned skill start-test";
        var types = typeof(Kora.Core.Commands.SessionCommand).Assembly.GetTypes()
            .Concat(typeof(OwnedSkillAuthoringCommand).Assembly.GetTypes());
        var inspected = new List<Type>();
        foreach (var type in types)
        {
            var phrases = type.GetProperty("FixedPhrases",
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
                ?.GetValue(null) as IEnumerable<string>;
            if (phrases is null) { continue; }
            inspected.Add(type);
            foreach (var phrase in phrases)
            {
                if (type == typeof(OwnedSkillAuthoringCommand) && string.Equals(phrase, added, StringComparison.Ordinal)) { continue; }
                added.StartsWith(phrase + " ", StringComparison.OrdinalIgnoreCase).Should().BeFalse(type.FullName + ": " + phrase);
                phrase.StartsWith(added, StringComparison.OrdinalIgnoreCase).Should().BeFalse(type.FullName + ": " + phrase);
                phrase.Should().NotBe(added);
            }

        }
        inspected.Should().Contain(typeof(Kora.Application.Diagnostics.ExceptionReportVoiceCommand));
        inspected.Should().Contain(typeof(Kora.Application.KnowledgeSources.KnowledgeSourceLinkVoiceCommand));
        inspected.Should().Contain(typeof(Kora.Application.Configuration.AuditRetentionCommand));
        inspected.Should().Contain(typeof(Kora.Application.Configuration.DiagnosticRetentionCommand));
        foreach (var phrase in new[] { Kora.Core.Commands.SessionDispositionReviewCommand.RetentionApplySyntax,
            Kora.Core.Commands.SessionDispositionReviewCommand.ConfirmRetentionApplySyntax })
        {
            OwnedSkillAuthoringCommand.Parse(phrase, "Kora").Should().BeNull();
            phrase.StartsWith(added, StringComparison.OrdinalIgnoreCase).Should().BeFalse();
        }
        Kora.Core.Commands.SessionDispositionReviewCommand.Parse(added, "Kora").Should().BeNull();
        OwnedSkillAuthoringCommand.Parse("Nova, OWNED SKILL START-TEST", "Nova")!.Operation.Should().Be("start-test");
        OwnedSkillAuthoringCommand.Parse("owned skill start-test now", "Kora")!.Operation.Should().Be("Invalid");
        OwnedSkillAuthoringCommand.Parse("owned skill start-test\0", "Kora")!.Operation.Should().Be("Invalid");
    }

    [Theory]
    [InlineData("owned skill review publish")]
    [InlineData("owned skill confirm publish")]
    [InlineData("owned skill review delete")]
    [InlineData("owned skill confirm delete")]
    [InlineData("owned skill review rename")]
    [InlineData("owned skill confirm rename")]
    [InlineData("owned skill workflow continue-save")]
    [InlineData("owned skill workflow confirm-save")]
    [InlineData("owned skill workflow discard-draft")]
    public void OwnedSkillConfirmationPhrasesDoNotCollideWithCurrentGrammarFamilies(string added)
    {
        var types = typeof(Kora.Core.Commands.SessionCommand).Assembly.GetTypes()
            .Concat(typeof(OwnedSkillAuthoringCommand).Assembly.GetTypes());
        var inspected = new HashSet<Type>();
        foreach (var type in types)
        {
            var flags = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
            var fixedPhrases = type.GetProperty("FixedPhrases", flags)?.GetValue(null) as IEnumerable<string>;
            var discoveryPhrases = type.GetProperty("DiscoveryPhrases", flags)?.GetValue(null) as IEnumerable<string>;
            var phrases = fixedPhrases is null ? discoveryPhrases : fixedPhrases.Concat(discoveryPhrases ?? []);
            if (phrases is null) { continue; }
            inspected.Add(type);
            foreach (var phrase in phrases)
            {
                if (type == typeof(OwnedSkillAuthoringCommand) && string.Equals(phrase, added, StringComparison.Ordinal)) { continue; }
                added.StartsWith(phrase + " ", StringComparison.OrdinalIgnoreCase).Should().BeFalse(type.FullName + ": " + phrase);
                phrase.StartsWith(added, StringComparison.OrdinalIgnoreCase).Should().BeFalse(type.FullName + ": " + phrase);
                phrase.Equals(added, StringComparison.OrdinalIgnoreCase).Should().BeFalse(type.FullName + ": " + phrase);
            }
        }
        inspected.Should().Contain(typeof(Kora.Core.Context.LocalFileCommand));
        inspected.Should().Contain(typeof(NamedSkillCommand));
        Kora.Core.Context.LocalFileCommand.ParseSearch("Nova, " + added + " example 1.0.0", "Nova").Should().BeNull();
        NamedSkillCommand.Parse("Nova, " + added + " example 1.0.0", "Nova").Should().BeNull();
        foreach (var phrase in Kora.Core.Context.LocalFileCommand.FixedPhrases.Concat(NamedSkillCommand.FixedPhrases))
        { OwnedSkillAuthoringCommand.Parse("Nova, " + phrase, "Nova").Should().BeNull(); }
    }

    [Theory]
    [InlineData("accepted")]
    [InlineData("unacknowledged")]
    [InlineData("not-listening")]
    [InlineData("skipped-generation")]
    [InlineData("other-generation")]
    [InlineData("bad-acknowledgment")]
    [InlineData("no-capture")]
    [InlineData("legacy-use")]
    public async Task FixtureContinuationAcceptsOnlyTheAcknowledgedReplyGenerationWithoutChangingUseCollection(string boundary)
    {
        var f = await ReplyHostAsync();
        var capture = f.ReplyVoice!;
        var initial = f.Voice.Generation;
        var continuation = new OwnedSkillQuestionContinuation(() => f.Voice.Generation == initial,
            static () => true, () => f.Voice.Generation);
        using (boundary is "legacy-use" ? continuation.Open() : continuation.OpenExact(capture))
        {
            continuation.IsCurrent().Should().BeTrue();
            if (boundary is "bad-acknowledgment")
            {
                continuation.Invoking(value => value.AcknowledgeExact(initial + 10)).Should().Throw<InvalidOperationException>();
            }
            else if (boundary is not "no-capture")
            {
                await capture.BeginReplyAsync(f.ViewModel.SelectedMicrophone!, ["owned skill start-test"], continuation.IsCurrent,
                    TestContext.Current.CancellationToken);
                if (boundary is "not-listening") { f.Voice.CompleteCapture(); }
                if (boundary is "skipped-generation") { f.Voice.AdvanceGeneration(); }
                continuation.IsCurrent().Should().Be(boundary is not "skipped-generation");
                if (boundary is "accepted" or "other-generation") { continuation.AcknowledgeExact(f.Voice.Generation); }
                if (boundary is "other-generation" or "legacy-use")
                {
                    f.Voice.AdvanceGeneration();
                    continuation.IsCurrent().Should().Be(boundary is "legacy-use");
                }
                await capture.EndCaptureAsync(TestContext.Current.CancellationToken);
            }
        }
        continuation.IsCurrent().Should().Be(boundary is "accepted" or "no-capture" or "legacy-use");
        f.Voice.AdvanceGeneration();
        continuation.IsCurrent().Should().BeFalse("another capture is not an admitted continuation");
        f.ViewModel.Dispose();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task FixtureReplyJoinsBothOriginalAuthoritiesWithoutRecapturingOrChangingTheirOrigins(bool firstVoice, bool fixtureVoice)
    {
        var f = await ReplyHostAsync();
        var capture = f.ReplyVoice!;
        var first = new OwnedSkillAuthoringAuthority(firstVoice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi, static () => true)
        { Questions = firstVoice ? new(static () => true, static () => true, () => f.Voice.Generation) : null };
        var fixture = new OwnedSkillAuthoringAuthority(fixtureVoice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi, static () => true)
        { Questions = fixtureVoice ? new(static () => true, static () => true, () => f.Voice.Generation) : null };
        using (first.OpenFixtureReply(capture, fixture))
        {
            await capture.BeginReplyAsync(f.ViewModel.SelectedMicrophone!, ["owned skill start-test"], static () => true,
                TestContext.Current.CancellationToken);
            first.AcknowledgeFixtureReply(f.Voice.Generation, fixture);
            await capture.EndCaptureAsync(TestContext.Current.CancellationToken);
        }
        first.Questions?.IsCurrent().Should().BeTrue();
        fixture.Questions?.IsCurrent().Should().BeTrue();
        first.Origin.Should().Be(firstVoice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
        fixture.Origin.Should().Be(fixtureVoice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
        var unavailable = new OwnedSkillAuthoringAuthority(RequestOrigin.ActivatedVoice, static () => false)
        { Questions = new(static () => false, static () => true, () => f.Voice.Generation) };
        if (firstVoice)
        {
            first.Invoking(value => value.OpenFixtureReply(capture, unavailable)).Should().Throw<InvalidOperationException>();
            first.Questions!.IsCurrent().Should().BeTrue("a failed second acquisition must join the first");
        }
        f.ViewModel.Dispose();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task FixtureReadbackUsesTheExistingSpeechPolicyAndRejectsGenerationLossDuringSpeech(bool voice, bool loseGeneration)
    {
        var f = await ReplyHostAsync();
        const string exact = "Simulated skill example 1.0.0. Exact fixture. Tools NONE. Nothing saved or enabled.";
        var completed = false;
        f.ViewModel.BindOwnedSkillAuthoring(async (_, authority) =>
        {
            if (loseGeneration) { f.TextToSpeech.BeforeSpeak = f.Voice.AdvanceGeneration; }
            try
            {
                await authority.FixtureReadback!(exact, authority.IsCurrent, authority, authority, TestContext.Current.CancellationToken);
                completed = true;
            }
            catch (InvalidOperationException) when (loseGeneration) { }
        }, null);
        if (voice) { await f.RaiseActivatedTranscriptAsync("Kora, owned skill test", 1); }
        else { await f.RunAsync("owned skill test"); }
        completed.Should().Be(!loseGeneration);
        f.TextToSpeech.SpokenText.Should().Be(exact);
        f.Voice.IsListening.Should().BeFalse();
        f.ViewModel.Dispose();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FixtureEligibilityRetainsTheOriginalPrivacyBoundaryForLegacyAndExplicitAuthority(bool explicitAuthority)
    {
        var f = await ReplyHostAsync();
        Func<bool>? current = null;
        f.ViewModel.BindOwnedSkillAuthoring((_, authority) =>
        {
            current = f.ViewModel.CaptureOwnedSkillFixtureEligibility(explicitAuthority ? authority : null);
            return Task.CompletedTask;
        }, null);
        await f.RunAsync("owned skill test");
        current!().Should().BeTrue();
        f.Session.IsUnlocked = false;
        current().Should().BeFalse();
        f.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("confirm")]
    [InlineData("cancel")]
    [InlineData("unknown")]
    [InlineData("generation-loss")]
    [InlineData("privacy-loss")]
    [InlineData("rejected-acknowledgment")]
    [InlineData("early-confirm")]
    public async Task FixtureAutomaticReplyHandsOverOnlyTheExactCaptureAndJoinsItBeforeReturning(string boundary)
    {
        var f = await AutomaticConfirmationHost();
        var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.ViewModel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(f.ViewModel.Transcript)
                && f.ViewModel.Transcript.StartsWith("Speak exactly owned skill start-test", StringComparison.Ordinal))
            { opened.TrySetResult(); }
        };
        bool? answer = null;
        OwnedSkillAuthoringAuthority? original = null;
        f.ViewModel.BindOwnedSkillAuthoring(async (_, authority) =>
        {
            original = authority;
            f.Voice.RejectAcknowledgement = boundary is "rejected-acknowledgment";
            if (boundary is "early-confirm") { f.Voice.EarlyTranscript = "owned skill start-test"; }
            answer = await authority.FixtureReadback!("Simulated tools-none exact fixture. Confirm separately.",
                authority.IsCurrent, authority, authority, TestContext.Current.CancellationToken);
        }, null);
        var operation = f.RaiseActivatedTranscriptAsync("Kora, owned skill test", 1);
        if (boundary is not ("rejected-acknowledgment" or "early-confirm"))
        {
            (await Task.WhenAny(opened.Task, operation).WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken))
                .Should().BeSameAs(opened.Task, f.ViewModel.Transcript);
            original!.Origin.Should().Be(RequestOrigin.ActivatedVoice);
            original.IsCurrent().Should().BeTrue("only the admitted capture can continue this original request");
            f.Voice.StartedPhrases.Should().Equal("owned skill start-test", "owned skill cancel-test");
            if (boundary is "generation-loss")
            {
                f.Voice.InvalidateCapture();
                f.Voice.PublishCaptureState(new(f.Voice.Generation, false));
            }
            else if (boundary is "privacy-loss")
            {
                f.Session.IsUnlocked = false;
                f.ViewModel.CloseForObservedPrivacyEvent("fixture", true);
            }
            else { f.Voice.RaiseTranscript(boundary is "confirm" ? "owned skill start-test"
                : boundary is "cancel" ? "owned skill cancel-test" : "owned skill start-test and save", 1); }
        }
        await operation.WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);
        answer.Should().Be(boundary is "confirm" or "early-confirm" ? true : boundary is "cancel" ? false : null);
        original!.Origin.Should().Be(RequestOrigin.ActivatedVoice);
        original.IsCurrent().Should().Be(boundary is "confirm" or "early-confirm" or "cancel" or "unknown");
        f.Voice.IsListening.Should().BeFalse("the exact reply must be released before the handler returns");
        f.ReplyVoice!.IsCaptureQuiescent.Should().BeTrue();
        f.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("mode")]
    [InlineData("profile")]
    [InlineData("privacy")]
    [InlineData("channel")]
    public async Task OwnedSkillFixtureEligibilityPinsActualProviderAndOriginalInputRevisions(string change)
    {
        var f = new Fixture(enableProviderModeConfiguration: true, enableProviderProfiles: true);
        await using var admission = f.OutputAdmission;
        await f.ViewModel.InitializeAsync();
        await f.ViewModel.RefreshProviderModeCommand.ExecuteAsync();
        await f.ViewModel.RefreshProviderProfileCommand.ExecuteAsync();
        var current = f.ViewModel.CaptureOwnedSkillFixtureEligibility();
        current().Should().BeTrue();
        switch (change)
        {
            case "mode": await f.ViewModel.ResetProviderModeCommand.ExecuteAsync(); break;
            case "profile": await f.ViewModel.ResetProviderServiceCommand.ExecuteAsync(); break;
            case "privacy": f.ViewModel.CloseForObservedPrivacyEvent("Synthetic fixture privacy", hidePresentation: true); break;
            case "channel": await f.ViewModel.SetAssistantNameAsync("Nova", SecurityAuditInitiator.LocalUser); break;
        }
        current().Should().BeFalse();

    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task OwnedSkillFixtureEligibilityDoesNotInventMissingProviderConfiguration(bool mode, bool profile)
    {
        var f = new Fixture(enableProviderModeConfiguration: mode, enableProviderProfiles: profile);
        await using var admission = f.OutputAdmission;
        await f.ViewModel.InitializeAsync();
        var current = f.ViewModel.CaptureOwnedSkillFixtureEligibility();
        current().Should().BeTrue("the local model admission still independently denies unavailable runtime qualification");

    }

    [Theory]
    [InlineData("owned skill run example")]
    [InlineData("owned skill create CON 1.0.0")]
    [InlineData("owned skill save now")]
    public async Task MalformedOwnedSkillCommandsNeverFallThroughToModels(string input)
    {
        var f = await Fixture.CreateInitializedAsync();
        var calls = 0;
        f.ViewModel.BindOwnedSkillAuthoring((_, _) => { calls++; return Task.CompletedTask; }, null);
        await f.RunAsync(input);
        calls.Should().Be(0);

    }

    [Fact]
    public async Task OwnedSkillDirtyCancelBlocksExitAndHandoffWithoutReplacingInstructionOrConversationHooks()
    {
        var f = await Fixture.CreateInitializedAsync();
        var instruction = 0;
        f.ViewModel.BindCustomizationShutdown(() => { instruction++; return Task.FromResult(true); });
        f.ViewModel.BindOwnedSkillAuthoring(null, () => Task.FromResult(false));
        await f.ViewModel.ExitAsync();
        (await f.ViewModel.TryPrepareHandoffAsync()).Should().BeFalse();
        instruction.Should().Be(0);
        f.ViewModel.BindOwnedSkillAuthoring(null, null);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OwnedSkillRestartDecisionPreservesExistingShutdownGatesAndPreventsUnapprovedDispatch(bool allow)
    {
        var f = await Fixture.CreateInitializedAsync();
        var owned = 0;
        var conversation = 0;
        var instruction = 0;
        f.ViewModel.BindOwnedSkillAuthoring(null, () => { owned++; return Task.FromResult(allow); });
        f.ViewModel.BindConversationShutdown(() => { conversation++; return Task.FromResult(true); }, static () => true);
        f.ViewModel.BindCustomizationShutdown(() => { instruction++; return Task.FromResult(true); });
        await f.RunAsync("restart the app");
        owned.Should().Be(1);
        conversation.Should().Be(allow ? 1 : 0);
        instruction.Should().Be(allow ? 1 : 0);
        if (allow) { f.Events.Should().Contain("process.restart"); }
        else { f.Events.Should().NotContain("process.restart"); }

    }

    [Theory]
    [InlineData("missing")]
    [InlineData("system")]
    [InlineData("binding")]
    [InlineData("unprefixed-voice")]
    [InlineData("prefix-unavailable")]
    public async Task OwnedSkillAuthoringMissingRetiredOrNonOriginalAuthorityNeverDispatches(string change)
    {
        var f = new Fixture();
        if (change is "prefix-unavailable") { f.NamePreferences.Name = "Supported Commands"; }
        await f.ViewModel.InitializeAsync();
        var calls = 0;
        if (change is not "missing")
        { f.ViewModel.BindOwnedSkillAuthoring((_, _) => { calls++; return Task.CompletedTask; }, null); }
        if (change is "binding") { f.Dispatcher.BeforeInvoke = () => f.ViewModel.BindOwnedSkillAuthoring(null, null); }
        using var root = change is "system"
            ? Kora.Core.Diagnostics.HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem),
                Kora.Core.Diagnostics.HostActivityLayer.Application, Kora.Core.Diagnostics.HostOperation.Request) : null;
        if (change is "unprefixed-voice") { await f.RaiseActivatedTranscriptAsync("owned skill list", 1); }
        else { await f.RunAsync(change is "prefix-unavailable" ? "Kora, owned skill list" : "owned skill list"); }
        calls.Should().Be(0);

    }
}

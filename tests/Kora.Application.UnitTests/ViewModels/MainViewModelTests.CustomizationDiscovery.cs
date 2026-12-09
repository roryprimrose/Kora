using AwesomeAssertions;

using Kora.Application.Tools;
using Kora.Application.Hosting;
using Kora.Core.Communication;
using Kora.Core.Voice;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using DiscoveryWindowCapture = Kora.Application.ViewModels.MainViewModel.DiscoveryWindowCapture;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Fact]
    public async Task MissingDiscoverySurfaceRemainsExplicitlyUnavailableWithoutFallback()
    {
        var f = await Fixture.CreateInitializedAsync();
        f.CallState.SetState(Kora.Core.Communication.CallState.Clear);
        await f.Dispatcher.LastInvocation;
        f.ViewModel.BindVoiceOwnershipGate(static () => true);
        var tasks = f.HostStore.Records.Count;
        await f.RunAsync("discover customizations Which can help?");
        f.ViewModel.ResponseBody.Should().Contain("Customization search isn't available");
        f.HostStore.Records.Count.Should().Be(tasks);
        f.TextToSpeech.SpeakCalls.Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DiscoveryRoutesOriginalTypedAndActivatedInputWithoutLegacyReasoning(bool voice)
    {
        var f = await Fixture.CreateInitializedAsync();
        await f.ViewModel.SetAssistantNameAsync("Nova", Kora.Core.Auditing.SecurityAuditInitiator.LocalUser);
        var calls = 0;
        f.ViewModel.CustomizationDiscoveryRequested += (command, origin, current) =>
        {
            command.Request.Should().Be("Which can help?");
            origin.Should().Be(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
            HostActivity.RequireCurrent().Request.Origin.Should().Be(origin);
            current().Should().BeTrue();
            calls++;
            return Task.CompletedTask;
        };
        if (voice) { await f.RaiseActivatedTranscriptAsync("Nova, discover customizations Which can help?", 1); }
        else { await f.RunAsync("discover customizations Which can help?"); }
        calls.Should().Be(1);

        var shutdown = 0;
        f.ViewModel.BindCustomizationDiscoveryShutdown(() => { shutdown++; return Task.CompletedTask; });
        await f.ViewModel.ExitAsync();
        shutdown.Should().Be(1);
        f.ViewModel.BindCustomizationDiscoveryShutdown(null);
    }

    [Theory]
    [InlineData("", null)]
    [InlineData("  ", null)]
    [InlineData("show skills", null)]
    [InlineData("discover customizations", "")]
    [InlineData("Kora, discover customizations", "")]
    [InlineData("discover customizations  original question  ", " original question  ")]
    public void DiscoveryCommandIsExactAndPreservesQuestionWhitespace(string text, string? request) =>
        CustomizationDiscoveryCommand.Parse(text, "Kora")?.Request.Should().Be(request);

    [Fact]
    public async Task ExplicitTypedDiscoveryDoesNotInventAnUnavailableActivationName()
    {
        var f = new Fixture();
        f.NamePreferences.Name = "Supported Commands";
        await f.ViewModel.InitializeAsync();
        var calls = 0;
        f.ViewModel.CustomizationDiscoveryRequested += (_, _, _) => { calls++; return Task.CompletedTask; };
        await f.RunAsync("discover customizations");
        calls.Should().Be(1);
        await f.RunAsync("Kora, discover customizations");
        calls.Should().Be(1);

    }

    [Theory]
    [InlineData("refresh sources", "Sources")]
    [InlineData("skill mode", "SkillMode")]
    [InlineData("agent mode", "AgentMode")]
    [InlineData("targets", "Targets")]
    [InlineData("next targets", "NextTargets")]
    [InlineData("review", "Review")]
    [InlineData("confirm", "Confirm")]
    [InlineData("read skill", "ReadSkillByVoice")]
    [InlineData("enable skill", "EnableSkill")]
    [InlineData("review invocation", "PrepareSkill")]
    [InlineData("confirm invocation", "InvokeSkill")]
    [InlineData("close", "Close")]
    [InlineData("choose 1,4,9", "Choose")]
    [InlineData("target 25", "Target")]
    [InlineData("choose 0", "Invalid")]
    [InlineData("choose 1,1", "Invalid")]
    [InlineData("choose 1,2,3,4,5,6,7", "Invalid")]
    [InlineData("target 1,2", "Invalid")]
    [InlineData("target 2147483648", "Invalid")]
    [InlineData("choose +1", "Invalid")]
    [InlineData("choose 1,", "Invalid")]
    [InlineData("confirm and enable skill", "Invalid")]
    [InlineData("yes", "Invalid")]
    public void DiscoveryWindowGrammarAcceptsOnlyExactBoundedOperations(string phrase, string action)
    {
        if (action is not ("Choose" or "Target" or "Invalid"))
        { CustomizationDiscoveryCommand.FixedPhrases.Should().Contain("discovery " + phrase); }
        var command = CustomizationDiscoveryCommand.Parse("Nova, discovery " + phrase, "Nova");
        command.Should().NotBeNull();
        command!.Action.Should().Be(action);
        if (action is "Choose") { command.Choices.Should().Equal(1, 4, 9); }
        if (action is "Target") { command.Choices.Should().Equal(25); }
    }

    [Fact]
    public void DiscoveryCaptureRenewsOnlyForAnAddressedCaptureAndNeverRevivesAfterExpiry()
    {
        var time = new NamedWindowClock();
        long generation = 4;
        var open = true;
        var capture = new DiscoveryWindowCapture(static () => true, () => generation, time);
        capture.Bind(() => open);
        capture.IsCurrent.Should().BeTrue();
        time.Now += TimeSpan.FromSeconds(119);
        generation++;
        capture.ObserveCapture(generation).Should().BeTrue();
        capture.IsCurrent.Should().BeTrue();
        capture.AcceptCapture().Should().BeTrue();
        time.Now += TimeSpan.FromSeconds(119);
        capture.IsCurrent.Should().BeTrue();
        time.Now += TimeSpan.FromSeconds(1);
        capture.IsCurrent.Should().BeFalse();
        time.Now -= TimeSpan.FromMinutes(2);
        generation++;
        capture.ObserveCapture(generation).Should().BeFalse();
        capture.AcceptCapture().Should().BeFalse();

        capture = new(static () => true, () => generation, time);
        capture.Bind(() => open);
        open = false;
        capture.IsCurrent.Should().BeFalse();
        open = true;
        capture.IsCurrent.Should().BeFalse();
    }

    [Theory]
    [InlineData("generation")]
    [InlineData("double-capture")]
    [InlineData("wrong-generation")]
    [InlineData("missing-capture")]
    [InlineData("backward-clock")]
    [InlineData("authority")]
    public void DiscoveryCaptureRefusesUnrelatedGenerationAndAuthorityLoss(string loss)
    {
        var time = new NamedWindowClock();
        long generation = 4;
        var current = true;
        var capture = new DiscoveryWindowCapture(() => current, () => generation, time);
        switch (loss)
        {
            case "generation": generation++; break;
            case "double-capture":
                generation++;
                capture.ObserveCapture(generation).Should().BeTrue();
                generation++;
                capture.ObserveCapture(generation).Should().BeFalse();
                break;
            case "wrong-generation": generation += 2; capture.ObserveCapture(generation).Should().BeFalse(); break;
            case "missing-capture": capture.AcceptCapture().Should().BeFalse(); break;
            case "backward-clock": time.Now -= TimeSpan.FromTicks(1); break;
            case "authority": current = false; break;
        }
        capture.IsCurrent.Should().BeFalse();
        capture.Retire();
        Action read = () => capture.OpenCollection();
        read.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void DiscoveryOwnedReadCollectionKeepsPrivacyAndExpiryWhileJoiningItsCapture()
    {
        var time = new NamedWindowClock();
        long generation = 4;
        var current = true;
        var capture = new DiscoveryWindowCapture(() => current, () => generation, time);
        using (capture.OpenCollection())
        {
            capture.IsCollecting.Should().BeTrue();
            generation++;
            capture.ObserveCapture(generation).Should().BeTrue();
            capture.IsCurrent.Should().BeTrue();
            Action duplicate = () => capture.OpenCollection();
            duplicate.Should().Throw<InvalidOperationException>();
        }
        capture.IsCollecting.Should().BeFalse();
        capture.IsCurrent.Should().BeTrue();
        using (capture.OpenCollection()) { current = false; }
        capture.IsCurrent.Should().BeFalse();
    }

    [Fact]
    public void DiscoveryReadCollectionNeverExtendsAnExpiredIdleDeadline()
    {
        var time = new NamedWindowClock();
        long generation = 4;
        var capture = new DiscoveryWindowCapture(static () => true, () => generation, time);
        var collection = capture.OpenCollection();
        time.Now += TimeSpan.FromMinutes(2);
        generation++;
        collection.Dispose();
        capture.IsCurrent.Should().BeFalse();
        capture.ObserveCapture(generation).Should().BeFalse();
    }

    [Theory]
    [InlineData("not-opened")]
    [InlineData("unacknowledged")]
    [InlineData("wrong-answer-generation")]
    [InlineData("unbound-answer")]
    [InlineData("expired-answer")]
    [InlineData("replaced-capture")]
    public void DiscoveryExactReplyRemainsBoundToItsOwnCaptureAndAcknowledgment(string boundary)
    {
        var f = new Fixture(enableQuestionReplies: true);
        var time = new NamedWindowClock();
        var capture = new DiscoveryWindowCapture(static () => true, () => f.Voice.Generation, time);
        using (capture.OpenCollection(boundary is "unbound-answer" ? null : f.ReplyVoice))
        {
            if (boundary is not ("not-opened" or "unbound-answer")) { f.Voice.AdvanceGeneration(); }
            capture.IsCurrent.Should().BeTrue();
            if (boundary is "expired-answer") { time.Now += TimeSpan.FromMinutes(2); }
            if (boundary is "replaced-capture") { f.Voice.AdvanceGeneration(); }
            if (boundary is "wrong-answer-generation" or "unbound-answer" or "expired-answer")
            {
                Action answer = () => capture.AcknowledgeCollection(f.Voice.Generation + (boundary is "wrong-answer-generation" ? 1 : 0));
                answer.Should().Throw<InvalidOperationException>();
            }
            if (boundary is "replaced-capture") { capture.IsCurrent.Should().BeFalse(); }
        }
        capture.IsCurrent.Should().Be(boundary is "not-opened");
        capture.IsCollecting.Should().BeFalse();
    }

    [Fact]
    public void DiscoveryRepeatedCaptureObservationDoesNotAdmitAnotherGeneration()
    {
        var time = new NamedWindowClock();
        long generation = 4;
        var capture = new DiscoveryWindowCapture(static () => true, () => generation, time);
        generation++;
        capture.ObserveCapture(generation).Should().BeTrue();
        capture.ObserveCapture(generation).Should().BeTrue();
        generation++;
        capture.ObserveCapture(generation - 1).Should().BeFalse();
        capture.IsCurrent.Should().BeFalse();
    }

    [Fact]
    public async Task DiscoveryBindingBeforeOpeningCannotCreateWindowAuthority()
    {
        var f = await AutomaticConfirmationHost(false);
        await using var model = f.ViewModel;
        var retired = false;
        model.BindDiscoveryWindow(static () => true, () => retired = true);
        model.CommandText = "No discovery window";
        f.Voice.PublishCaptureState(new(f.Voice.Generation, true));
        await f.Voice.RaiseTranscriptAsync("discovery confirm", 1);
        retired.Should().BeTrue();
        await f.RunAsync("discovery confirm");
        model.ResponseBody.Should().Contain("Customization search isn't available");
        model.BindDiscoveryWindow(null);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("closed")]
    [InlineData("collecting")]
    [InlineData("malformed")]
    public async Task DiscoveryFollowUpRefusesAbsentStaleOrOccupiedCaptureWithoutRouting(string boundary)
    {
        var f = await AutomaticConfirmationHost(false);
        await using var model = f.ViewModel;
        var open = true;
        var retired = false;
        var calls = 0;
        model.CustomizationDiscoveryRequested += (_, _, _) =>
        {
            calls++;
            model.BindDiscoveryWindow(() => open, () => retired = true);
            return Task.CompletedTask;
        };
        if (boundary is not ("missing" or "malformed"))
        { await f.RaiseActivatedTranscriptAsync("Kora, discover customizations Original request", 1); }
        if (boundary is "closed")
        {
            open = false;
            model.CommandText = "Revalidate the closed window";
            retired.Should().BeTrue();
        }
        using var collection = boundary is "collecting" ? model.OpenDiscoveryReadCollection() : null;
        if (boundary is "collecting")
        { await f.RaiseActivatedTranscriptAsync("Kora, discovery confirm", 1); }
        else { await f.RunAsync(boundary is "malformed" ? "discovery yes" : "discovery confirm"); }
        calls.Should().Be(boundary is "missing" or "malformed" ? 0 : 1);
        model.ResponseBody.Should().Contain(boundary is "malformed"
            ? "Use one exact discovery command" : "closed or out of date");
        model.BindDiscoveryWindow(null);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DiscoveryWindowCommandsRenewTheBoundWindowWithoutChangingTheirOrigin(bool voice)
    {
        var f = await AutomaticConfirmationHost(false);
        await using var model = f.ViewModel;
        var open = false;
        var calls = new List<string>();
        Func<bool>? current = null;
        model.CustomizationDiscoveryRequested += async (command, origin, admitted) =>
        {
            admitted().Should().BeTrue();
            origin.Should().Be(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
            if (command.Action is "Open")
            {
                open = true;
                current = admitted;
                model.BindDiscoveryWindow(() => open, () => open = false);
            }
            else if (command.Action is "Close") { open = false; model.BindDiscoveryWindow(null); }
            else if (voice)
            {
                await model.ReadDiscoveryStep("Refresh only the displayed choices. No request is submitted.", admitted,
                    TestContext.Current.CancellationToken);
            }
            calls.Add(command.Action);
        };
        Task Send(string text) => voice ? f.RaiseActivatedTranscriptAsync("Kora, " + text, 1) : f.RunAsync(text);
        model.OpenDiscoveryReadCollection().Should().BeNull();
        await Send("discover customizations Original request");
        await Send("discovery refresh sources");
        current!().Should().BeTrue(model.Transcript);
        await Send("discovery choose 1,2");
        await Send("discover customizations Replacement request");
        open.Should().BeTrue();
        await Send("discovery close");
        open.Should().BeFalse();
        calls.Should().Equal("Open", "Sources", "Choose", "Open", "Close");
        model.BindDiscoveryWindow(null);
    }

    [Theory]
    [InlineData("discovery confirm", true)]
    [InlineData("discovery close", false)]
    [InlineData("yes", null)]
    [InlineData("discovery confirm invocation", null)]
    public async Task DiscoveryConfirmationRequiresItsOwnExactSeparateReply(string reply, bool? expected)
    {
        var f = await AutomaticConfirmationHost();
        await using var model = f.ViewModel;
        var open = true;
        model.CustomizationDiscoveryRequested += (_, _, _) =>
        {
            model.BindDiscoveryWindow(() => open, () => open = false);
            return Task.CompletedTask;
        };
        await f.RaiseActivatedTranscriptAsync("Kora, discover customizations Original request", 1);
        f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript = reply;
        bool? result = null;
        await HostRequestRunner.RunAsync(RequestOrigin.ActivatedVoice, async () =>
            result = await model.ReadDiscoveryConfirmation("Share the reviewed metadata for one retained local answer.",
                "discovery confirm", static () => true, TestContext.Current.CancellationToken));
        result.Should().Be(expected, model.Transcript);
        f.Voice.StartedPhrases.Should().Equal("discovery confirm", "discovery close");
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
        if (expected is null) { open.Should().BeFalse(); }
        model.BindDiscoveryWindow(null);
    }

    [Theory]
    [InlineData("no-window")]
    [InlineData("stale-review")]
    [InlineData("privacy")]
    [InlineData("playback")]
    public async Task DiscoveryRefusesConfirmationWithoutCurrentPermittedReadback(string boundary)
    {
        var f = await AutomaticConfirmationHost(false);
        await using var model = f.ViewModel;
        if (boundary is not "no-window")
        {
            model.CustomizationDiscoveryRequested += (_, _, _) =>
            {
                model.BindDiscoveryWindow(static () => true);
                return Task.CompletedTask;
            };
            await f.RaiseActivatedTranscriptAsync("Kora, discover customizations Original request", 1);
        }
        if (boundary is "privacy") { f.Session.IsUnlocked = false; f.PrivacyObservation.Refresh(); }
        if (boundary is "playback") { f.TextToSpeech.SpeakException = new InvalidOperationException("Synthetic refusal"); }
        var starts = f.Voice.StartCalls;
        Func<Task> run = () => HostRequestRunner.RunAsync(RequestOrigin.ActivatedVoice,
            async () => await model.ReadDiscoveryConfirmation("One retained local answer.", "discovery confirm",
                () => boundary is not "stale-review", TestContext.Current.CancellationToken));
        await run.Should().ThrowAsync<InvalidOperationException>();
        f.Voice.StartCalls.Should().Be(starts);
        model.BindDiscoveryWindow(null);
    }

    [Theory]
    [InlineData("unknown command")]
    [InlineData("Kora, discovery nonsense")]
    [InlineData("discovery confirm")]
    public async Task DiscoveryUnaddressedTranscriptRetiresTheWindowWithoutSubmitting(string text)
    {
        var f = await AutomaticConfirmationHost(false);
        await using var model = f.ViewModel;
        var open = true;
        var calls = 0;
        model.CustomizationDiscoveryRequested += (_, _, _) =>
        {
            calls++;
            model.BindDiscoveryWindow(() => open, () => open = false);
            return Task.CompletedTask;
        };
        await f.RaiseActivatedTranscriptAsync("Kora, discover customizations Original request", 1);
        await f.Voice.RaiseTranscriptAsync(text, 1);
        open.Should().BeFalse();
        calls.Should().Be(1);
        model.BindDiscoveryWindow(null);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DiscoveryVoiceDuringCallsRequiresSpokenApprovalPolicy(bool permitted)
    {
        var f = new Fixture();
        f.CallPreferences.Settings = new(false, true, permitted);
        await f.ViewModel.InitializeAsync();
        await using var model = f.ViewModel;
        f.CallState.SetState(CallState.Active);
        await model.CallClosureTask;
        var calls = 0;
        model.CustomizationDiscoveryRequested += (_, origin, _) =>
        {
            origin.Should().Be(RequestOrigin.ActivatedVoice);
            calls++;
            return Task.CompletedTask;
        };
        await f.RaiseActivatedTranscriptAsync("Kora, discover customizations Original request", 1);
        calls.Should().Be(permitted ? 1 : 0, model.Transcript);
        model.BindDiscoveryWindow(null);
    }

    [Fact]
    public async Task DiscoveryFailuresAndEmptyCaptureRetireWithoutReusingTheWindow()
    {
        var f = await AutomaticConfirmationHost(false);
        await using var model = f.ViewModel;
        var open = true;
        model.CustomizationDiscoveryRequested += (_, _, _) =>
        {
            open = true;
            model.BindDiscoveryWindow(() => open, () => open = false);
            return Task.CompletedTask;
        };
        await f.RaiseActivatedTranscriptAsync("Kora, discover customizations Original request", 1);
        f.Voice.PublishCaptureState(new(f.Voice.Generation, false));
        f.Voice.PublishCompletion(new(f.Voice.Generation, VoiceRecognitionCompletionReason.MaximumDuration));
        open.Should().BeTrue();
        f.Voice.PublishCompletion(new(f.Voice.Generation, VoiceRecognitionCompletionReason.NoSpeechRecognized));
        open.Should().BeFalse();
        model.BindDiscoveryWindow(null);
        await f.RaiseActivatedTranscriptAsync("Kora, discover customizations Original request", 1);
        f.Voice.PublishCompletion(new(f.Voice.Generation, VoiceRecognitionCompletionReason.EmptySpeechTimeout));
        open.Should().BeFalse();
        model.BindDiscoveryWindow(null);
        await f.RaiseActivatedTranscriptAsync("Kora, discover customizations Original request", 1);
        f.Voice.PublishCaptureState(new(f.Voice.Generation + 2, true));
        open.Should().BeFalse();
        model.BindDiscoveryWindow(null);
        await f.RaiseActivatedTranscriptAsync("Kora, discover customizations Original request", 1);
        f.Voice.RaiseFailure("Synthetic capture failure");
        open.Should().BeFalse();
        model.BindDiscoveryWindow(null);
    }
}

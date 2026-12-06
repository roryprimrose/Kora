using AwesomeAssertions;
using Kora.Application.Skills;
using Kora.Application.Hosting;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Application.ViewModels;
using Kora.Core.Voice;
using NamedSkillWindowAdmission = Kora.Application.ViewModels.MainViewModel.NamedSkillWindowAdmission;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Fact]
    public async Task SharedSkillCommandsCannotReplacePendingQuestionOrApproval()
    {
        var f = new Fixture();
        await using var pendingDetails = new PendingDetailsQuestion(f);
        f.Probe.Status = new("local.inference", "Local", Kora.Core.Dependencies.DependencyReadiness.Ready, "ready");
        await f.ViewModel.InitializeAsync();
        await pendingDetails.PresentAsync();
        var called = false;
        f.ViewModel.SharedSkillInvocationRequested += (_, _, _) => { called = true; return Task.CompletedTask; };
        var body = f.ViewModel.ResponseBody;
        await f.RunAsync("shared skill confirm invocation");
        called.Should().BeFalse();
        f.ViewModel.ResponseBody.Should().Be(body);
        f.ViewModel.IsResponseInteractionPending.Should().BeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task McpResultAnswerCommandsUseFreshCurrentNameOriginalInputAndTheExistingRoute(bool voice)
    {
        var f = await Fixture.CreateInitializedAsync();
        await f.ViewModel.SetAssistantNameAsync("Nova", Kora.Core.Auditing.SecurityAuditInitiator.LocalUser);
        var received = new List<SharedSkillInvocationCommand>();
        f.ViewModel.SharedSkillInvocationRequested += (command, origin, eligible) =>
        {
            origin.Should().Be(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
            eligible().Should().BeTrue();
            HostActivity.RequireCurrent().Request.Origin.Should().Be(origin);
            command.ToolCapable.Should().BeTrue();
            received.Add(command);
            return Task.CompletedTask;
        };
        foreach (var command in new[]
        {
            "tool skill mcp question   unchanged new question\r\n ",
            "tool skill mcp review answer", "tool skill mcp confirm answer", "tool skill mcp cancel answer",
        })
        {
            if (voice) { await f.RaiseActivatedTranscriptAsync("Nova, " + command, 1); }
            else { await f.RunAsync(command); }
        }
        received.Select(command => command.Action).Should().Equal("McpQuestion", "McpReviewAnswer", "McpConfirmAnswer", "McpCancelAnswer");
        received[0].Argument.Should().Be("  unchanged new question\r\n ");

    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TwoSourceSkillCommandsShareCurrentNameActivatedAndTypedRouteWithoutModelRetargeting(bool voice)
    {
        var f = await Fixture.CreateInitializedAsync();
        await f.ViewModel.SetAssistantNameAsync("Nova", Kora.Core.Auditing.SecurityAuditInitiator.LocalUser);
        var commands = new List<SharedSkillInvocationCommand>();
        f.ViewModel.SharedSkillInvocationRequested += (command, origin, eligible) =>
        {
            command.ToolCapable.Should().BeTrue();
            origin.Should().Be(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
            eligible().Should().BeTrue();
            commands.Add(command);
            return Task.CompletedTask;
        };
        foreach (var input in new[]
        {
            "review tool skill two-source-comparison", "tool skill targets", "tool skill target exact-id",
            "tool skill address https://example.com/", "tool skill second address https://second.example/",
            "tool skill clear second address", "tool skill second address https://second.example/",
            "tool skill request   exact comparison  ", "tool skill review tool revision", "tool skill enable",
            "tool skill review invocation", "tool skill confirm invocation", "tool skill close",
        })
        {
            if (voice) { await f.RaiseActivatedTranscriptAsync("Nova, " + input, 1); }
            else { await f.RunAsync(input); }
        }
        commands.Select(command => command.Action).Should().Equal("Review", "Targets", "Target", "Address",
            "SecondAddress", "SecondAddress", "SecondAddress", "Request", "ReviewToolRevision", "Enable", "Prepare", "Invoke", "Close");
        commands.Single(command => command.Action is "Request").Argument.Should().Be("  exact comparison  ");

    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SharedSkillCommandsPreserveOriginalTypedOrActivatedVoiceChannelAndExactRequest(bool voice)
    {
        var f = await Fixture.CreateInitializedAsync();
        await f.ViewModel.SetAssistantNameAsync("Nova", Kora.Core.Auditing.SecurityAuditInitiator.LocalUser);
        var received = new List<SharedSkillInvocationCommand>();
        var origins = new List<RequestOrigin>();
        f.ViewModel.SharedSkillInvocationRequested += (command, origin, eligible) =>
        {
            eligible().Should().BeTrue();
            HostActivity.RequireCurrent().Request.Origin.Should().Be(origin);
            received.Add(command);
            origins.Add(origin);
            return Task.CompletedTask;
        };
        foreach (var text in new[]
        {
            "review shared skill concise-review", "shared skill enable", "shared skill request   original prose  ",
            "shared skill target exact-id", "shared skill review invocation", "shared skill confirm invocation", "shared skill close",
        })
        {
            if (voice) { await f.RaiseActivatedTranscriptAsync("Nova, " + text, 1); }
            else { await f.RunAsync(text); }
        }
        received.Select(item => item.Action).Should().Equal("Review", "Enable", "Request", "Target", "Prepare", "Invoke", "Close");
        received.Single(item => string.Equals(item.Action, "Request", StringComparison.Ordinal)).Argument.Should().Be("  original prose  ");
        origins.Should().OnlyContain(origin => origin == (voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi));

    }

    [Fact]
    public async Task SharedSkillUnboundOrRetiredOriginalInputDoesNotDispatch()
    {
        var f = await Fixture.CreateInitializedAsync();
        await f.RunAsync("review shared skill concise-review");
        f.ViewModel.Transcript.Should().Contain("unavailable");
        var called = false;
        f.ViewModel.SharedSkillInvocationRequested += (_, _, _) => { called = true; return Task.CompletedTask; };
        await f.RaiseActivatedTranscriptAsync("shared skill enable", 1);
        called.Should().BeFalse();
        using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem), HostActivityLayer.Application, HostOperation.Request))
        { await f.RunAsync("shared skill enable"); }
        called.Should().BeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SharedSkillShutdownJoinsOnlyItsBoundOwnedOperation(bool bound)
    {
        var f = await Fixture.CreateInitializedAsync();
        var calls = 0;
        if (bound) { f.ViewModel.BindSharedSkillUseShutdown(() => { calls++; return Task.CompletedTask; }); }
        await f.ViewModel.ExitAsync();
        calls.Should().Be(bound ? 1 : 0);
    }

    [Fact]
    public async Task SharedSkillUnavailableAssistantPrefixDoesNotCreateSelectionAuthority()
    {
        var f = new Fixture();
        f.NamePreferences.Name = "Supported Commands";
        await f.ViewModel.InitializeAsync();
        var calls = 0;
        f.ViewModel.SharedSkillInvocationRequested += (_, _, _) => { calls++; return Task.CompletedTask; };
        await f.RunAsync("Kora, shared skill enable");
        calls.Should().Be(0);

    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NamedWindowCommandsKeepEachInputChannelAndAnUnrelatedCaptureRetiresTheWindow(bool voice)
    {
        var f = await Fixture.CreateInitializedAsync();
        await f.ViewModel.SetAssistantNameAsync("Nova", Kora.Core.Auditing.SecurityAuditInitiator.LocalUser);
        var opened = false;
        var received = new List<string>();
        f.ViewModel.BindNamedSkillChoiceCapture(() => () => opened);
        f.ViewModel.NamedSkillInvocationRequested += (command, origin, authority) =>
        {
            origin.Should().Be(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
            HostActivity.RequireCurrent().Request.Origin.Should().Be(origin);
            authority.IsCurrent().Should().BeTrue();
            if (command.Action is "Review")
            {
                opened = true;
                f.ViewModel.BindNamedSkillWindow(() => opened, () => opened = false);
            }
            received.Add(command.Action);
            return Task.CompletedTask;
        };
        foreach (var input in new[] { "use skill daily", "skill enable", "skill targets", "skill next targets",
            "skill target 1", "skill request unchanged task", "skill review invocation", "skill confirm invocation" })
        {
            if (voice) { await f.RaiseActivatedTranscriptAsync("Nova, " + input, 1); }
            else { await f.RunAsync(input); }
        }
        received.Should().Equal("Review", "Enable", "Targets", "NextTargets", "Target", "Request", "Prepare", "Invoke");
        await f.RaiseActivatedTranscriptAsync("Nova, open settings", 1);
        opened.Should().BeFalse();
        var count = received.Count;
        await f.RunAsync("skill enable");
        received.Should().HaveCount(count);
        f.ViewModel.BindNamedSkillWindow(null);
    }

    [Theory]
    [InlineData("closed")]
    [InlineData("privacy")]
    [InlineData("call")]
    [InlineData("generation")]
    [InlineData("empty")]
    [InlineData("acknowledgment")]
    public async Task NamedWindowAuthorityCannotSurviveClosurePrivacyCallOrUnadmittedCapture(string change)
    {
        var f = await Fixture.CreateInitializedAsync();
        var opened = false;
        Kora.Application.Skills.OwnedSkillAuthoringAuthority? original = null;
        f.ViewModel.BindNamedSkillChoiceCapture(() => () => opened);
        f.ViewModel.NamedSkillInvocationRequested += (command, _, authority) =>
        {
            if (command.Action is "Review")
            {
                original = authority;
                opened = true;
                f.ViewModel.BindNamedSkillWindow(() => opened, () => opened = false);
            }
            return Task.CompletedTask;
        };
        await f.RaiseActivatedTranscriptAsync("Kora, use skill daily", 1);
        original!.IsCurrent().Should().BeTrue();
        switch (change)
        {
            case "closed": opened = false; break;
            case "privacy": f.Session.IsUnlocked = false; f.PrivacyObservation.Refresh(); break;
            case "call": await f.RunAsync("turn on manual call protection"); break;
            case "generation": f.Voice.AdvanceGeneration(); break;
            case "empty":
                await f.ViewModel.BeginPushToTalkAsync();
                f.Voice.CompleteCapture();
                f.Voice.PublishCompletion(new(f.Voice.Generation, VoiceRecognitionCompletionReason.NoSpeechRecognized));
                break;
            case "acknowledgment":
                f.Voice.RejectAcknowledgement = true;
                await f.ViewModel.BeginPushToTalkAsync();
                break;
        }
        original.IsCurrent().Should().BeFalse();
        f.ViewModel.BindNamedSkillWindow(null);
    }

    [Fact]
    public void NamedWindowAdmissionOnlyRenewsForAnAcknowledgedCaptureAndNeverRevivesAfterExpiry()
    {
        var time = new NamedWindowClock();
        long generation = 4;
        var source = true;
        var opened = true;
        var admission = new NamedSkillWindowAdmission(() => source, () => generation, time);
        admission.Bind(() => opened);
        admission.IsCurrent.Should().BeTrue();
        time.Now += TimeSpan.FromSeconds(119);
        admission.BeginCapture().Should().BeTrue();
        admission.IsCapturing.Should().BeTrue();
        generation++;
        admission.AcknowledgeCapture(generation).Should().BeTrue();
        admission.AcceptCapture().Should().BeTrue();
        admission.IsCapturing.Should().BeFalse();
        time.Now += TimeSpan.FromSeconds(119);
        admission.IsCurrent.Should().BeTrue();
        time.Now += TimeSpan.FromSeconds(1);
        admission.IsCurrent.Should().BeFalse();
        time.Now -= TimeSpan.FromMinutes(2);
        admission.BeginCapture().Should().BeFalse();
        admission.AcknowledgeCapture(generation).Should().BeFalse();
        admission.AcceptCapture().Should().BeFalse();

        admission = new(() => source, () => generation, time);
        admission.Bind(() => opened);
        source = false;
        admission.IsCurrent.Should().BeFalse("the same source revision is mandatory");
        source = true;
        admission.IsCurrent.Should().BeFalse("a stale revision cannot be revived");
        admission = new(() => source, () => generation, time);
        admission.Bind(() => opened);
        opened = false;
        admission.IsCurrent.Should().BeFalse();
    }

    [Theory]
    [InlineData("unrelated")]
    [InlineData("missing-ack")]
    [InlineData("wrong-ack")]
    [InlineData("double-open")]
    [InlineData("backward-clock")]
    public void NamedWindowGenerationAndClockLossFailClosed(string change)
    {
        var time = new NamedWindowClock();
        long generation = 4;
        var admission = new NamedSkillWindowAdmission(static () => true, () => generation, time);
        if (change is "backward-clock") { time.Now -= TimeSpan.FromSeconds(1); }
        else
        {
            admission.BeginCapture().Should().BeTrue();
            if (change is "double-open") { admission.BeginCapture().Should().BeFalse(); }
            else
            {
                generation += change is "unrelated" ? 2 : 1;
                if (change is "wrong-ack") { admission.AcknowledgeCapture(generation + 1).Should().BeFalse(); }
                if (change is "missing-ack") { admission.AcceptCapture().Should().BeFalse(); }
            }
        }
        admission.IsCurrent.Should().BeFalse();
        admission.Retire();
    }

    [Fact]
    public void NamedWindowDataCollectionIsBoundedAndDoesNotRefreshTheIdleDeadline()
    {
        var time = new NamedWindowClock();
        long generation = 4;
        var admission = new NamedSkillWindowAdmission(static () => true, () => generation, time);
        using (admission.OpenCollection())
        {
            generation += 2;
            admission.IsCurrent.Should().BeTrue();
            Action another = () => admission.OpenCollection();
            another.Should().Throw<InvalidOperationException>();
        }
        admission.IsCurrent.Should().BeTrue();
        time.Now += TimeSpan.FromMinutes(2);
        admission.IsCurrent.Should().BeFalse();
        Action expired = () => admission.OpenCollection();
        expired.Should().Throw<InvalidOperationException>();
    }

    private sealed class NamedWindowClock : TimeProvider
    {
        internal DateTimeOffset Now { get; set; } = new(2026, 12, 6, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Theory]
    [InlineData(true, "skill confirm invocation", true)]
    [InlineData(true, "skill close", false)]
    [InlineData(true, "yes", null)]
    [InlineData(false, "skill confirm invocation", true)]
    public async Task NamedWindowReadbackAcceptsOnlyASeparateExactReplyWithItsOriginalChannel(
        bool voiceOpening, string reply, bool? expected)
    {
        var f = await AutomaticConfirmationHost();
        await using var model = f.ViewModel;
        var opened = false;
        OwnedSkillAuthoringAuthority? original = null;
        model.NamedSkillInvocationRequested += (command, _, authority) =>
        {
            if (command.Action is "Review")
            {
                opened = true;
                original = authority;
                model.BindNamedSkillWindow(() => opened, () => opened = false);
            }
            return Task.CompletedTask;
        };
        if (voiceOpening) { await f.RaiseActivatedTranscriptAsync("Kora, use skill daily", 1); }
        else { await f.RunAsync("use skill daily"); }
        f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript = reply;
        bool? result = null;
        await HostRequestRunner.RunAsync(RequestOrigin.ActivatedVoice, async () =>
            result = await model.ReadNamedSkillInvocation("Use daily in the chosen conversation.", static () => true,
                TestContext.Current.CancellationToken));
        result.Should().Be(expected, model.Transcript);
        f.Voice.StartedPhrases.Should().Equal("skill confirm invocation", "skill close");
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
        original!.IsCurrent().Should().Be(expected is not null);
        f.Session.LockCalls.Should().Be(0);
        model.BindNamedSkillWindow(null);
    }

    [Theory]
    [InlineData("no-window")]
    [InlineData("playback-refused")]
    [InlineData("stale-review")]
    [InlineData("privacy")]
    public async Task NamedWindowReadbackNeverApprovesWithoutAWindowAndCompletedPermittedSpeech(string boundary)
    {
        var f = await AutomaticConfirmationHost(enabled: false);
        await using var model = f.ViewModel;
        if (boundary is not "no-window")
        {
            model.NamedSkillInvocationRequested += (_, _, _) =>
            {
                model.BindNamedSkillWindow(static () => true);
                return Task.CompletedTask;
            };
            await f.RaiseActivatedTranscriptAsync("Kora, use skill daily", 1);
        }
        if (boundary is "playback-refused") { f.TextToSpeech.SpeakException = new InvalidOperationException("Synthetic playback refusal"); }
        if (boundary is "privacy") { f.Session.IsUnlocked = false; f.PrivacyObservation.Refresh(); }
        var starts = f.Voice.StartCalls;
        Func<Task> readback = () => HostRequestRunner.RunAsync(RequestOrigin.ActivatedVoice,
            async () => await model.ReadNamedSkillInvocation("Exact review", () => boundary is not "stale-review",
                TestContext.Current.CancellationToken));
        await readback.Should().ThrowAsync<InvalidOperationException>();
        f.Voice.StartCalls.Should().Be(starts);
        f.HostStore.Records.Should().BeEmpty();
        model.BindNamedSkillWindow(null);
    }

    [Fact]
    public async Task NamedWindowCollectionClosingOrExpiringCannotRenewAuthority()
    {
        var time = new NamedWindowClock();
        var admission = new NamedSkillWindowAdmission(static () => true, static () => 4, time);
        var collection = admission.OpenCollection();
        time.Now += TimeSpan.FromMinutes(2);
        collection.Dispose();
        admission.IsCurrent.Should().BeFalse();

        var f = await Fixture.CreateInitializedAsync();
        await using var model = f.ViewModel;
        model.OpenNamedSkillInputCollection().Should().BeNull();
        model.BindNamedSkillWindow(static () => true);
        model.BindNamedSkillWindow(null);
        await f.RaiseActivatedTranscriptAsync("Kora, use skill daily", 1);
        model.BindNamedSkillWindow(null);
    }

    [Theory]
    [InlineData("unknown command")]
    [InlineData("Kora, skill nonsense")]
    [InlineData("Kora, skill enable")]
    public async Task NamedWindowTranscriptWithoutAnAdmittedCaptureNeverRenewsIt(string text)
    {
        var f = await Fixture.CreateInitializedAsync();
        await using var model = f.ViewModel;
        var opened = true;
        model.NamedSkillInvocationRequested += (_, _, _) =>
        {
            model.BindNamedSkillWindow(() => opened);
            return Task.CompletedTask;
        };
        await f.RunAsync("use skill daily");
        await f.Voice.RaiseTranscriptAsync(text, 1);
        opened.Should().BeTrue();
        model.BindNamedSkillWindow(null);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NamedWindowProtectedCallRequiresItsSpokenApprovalSetting(bool permitted)
    {
        var f = new Fixture();
        f.CallPreferences.Settings = new(false, true, permitted);
        await f.ViewModel.InitializeAsync();
        await using var model = f.ViewModel;
        f.CallState.SetState(Kora.Core.Communication.CallState.Active);
        await model.CallClosureTask;
        var calls = 0;
        model.NamedSkillInvocationRequested += (_, origin, _) =>
        {
            origin.Should().Be(RequestOrigin.ActivatedVoice);
            calls++;
            return Task.CompletedTask;
        };
        await f.RaiseActivatedTranscriptAsync("Kora, use skill daily", 1);
        calls.Should().Be(permitted ? 1 : 0, model.Transcript);
        if (!permitted) { model.Transcript.Should().Contain("Spoken skill changes are disabled during calls"); }
        model.BindNamedSkillWindow(null);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NamedWindowCaptureMustBeAcknowledgedAndClosingJoinsItsQuestionLease(bool wrongGeneration)
    {
        var f = await Fixture.CreateInitializedAsync();
        await using var model = f.ViewModel;
        var opened = true;
        OwnedSkillAuthoringAuthority? original = null;
        model.NamedSkillInvocationRequested += (_, _, authority) =>
        {
            original = authority;
            model.BindNamedSkillWindow(() => opened, () => opened = false);
            return Task.CompletedTask;
        };
        await f.RaiseActivatedTranscriptAsync("Kora, use skill daily", 1);
        if (wrongGeneration) { f.Voice.AfterStart = () => f.Voice.AdvanceGeneration(); }
        await model.BeginPushToTalkAsync();
        if (wrongGeneration) { opened.Should().BeFalse(); }
        model.BindNamedSkillWindow(null);
        original!.IsCurrent().Should().BeFalse();
        await model.EndPushToTalkAsync();
    }

    [Fact]
    public async Task NamedWindowAutomaticReplyRetiresAfterUnrelatedGenerationLoss()
    {
        var f = await AutomaticConfirmationHost();
        await using var model = f.ViewModel;
        var opened = true;
        model.NamedSkillInvocationRequested += (_, _, _) =>
        {
            model.BindNamedSkillWindow(() => opened, () => opened = false);
            return Task.CompletedTask;
        };
        await f.RaiseActivatedTranscriptAsync("Kora, use skill daily", 1);
        f.TextToSpeech.BeforeSpeak = () => f.Voice.AfterStart = () => f.Voice.AdvanceGeneration();
        bool? result = true;
        await HostRequestRunner.RunAsync(RequestOrigin.ActivatedVoice, async () =>
            result = await model.ReadNamedSkillInvocation("Exact review", static () => true,
                TestContext.Current.CancellationToken));
        result.Should().BeNull();
        opened.Should().BeFalse();
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
        model.BindNamedSkillWindow(null);
    }

    [Theory]
    [InlineData("Kora, open settings")]
    [InlineData("Kora, skill nonsense")]
    [InlineData("Kora, use skill another")]
    [InlineData("skill enable")]
    [InlineData("Kora, skill enable")]
    public async Task NamedWindowQueuedCaptureRevalidatesItsAddressBeforeTheUiCanDispatch(string text)
    {
        var f = await Fixture.CreateInitializedAsync();
        await using var model = f.ViewModel;
        var opened = true;
        model.NamedSkillInvocationRequested += (_, _, _) =>
        {
            model.BindNamedSkillWindow(() => opened, () => opened = false);
            return Task.CompletedTask;
        };
        await f.RunAsync("use skill daily");
        await model.BeginPushToTalkAsync();
        await model.EndPushToTalkAsync();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Dispatcher.BeforeInvokeAsync = async () =>
        {
            entered.SetResult();
            await release.Task;
        };
        var capture = f.Voice.RaiseTranscriptAsync(text, 1);
        await entered.Task;
        opened.Should().Be(text is "Kora, skill enable",
            "only the exact addressed named command may retain the window before queued work runs");
        release.SetResult();
        await capture;
        model.BindNamedSkillWindow(null);
    }

    [Fact]
    public async Task NamedWindowClosedAdmissionCannotOpenAnotherCaptureOrInputCollection()
    {
        var f = await Fixture.CreateInitializedAsync();
        await using var model = f.ViewModel;
        model.BindNamedSkillWindow(static () => true);
        await f.Voice.RaiseTranscriptAsync("unrelated", 1);
        model.BindNamedSkillWindow(null);
        var opened = true;
        model.NamedSkillInvocationRequested += (_, _, _) =>
        {
            model.BindNamedSkillWindow(() => opened, () => opened = false);
            return Task.CompletedTask;
        };
        await f.RunAsync("use skill daily");
        using (model.OpenNamedSkillInputCollection()) { }
        opened = false;
        await model.BeginPushToTalkAsync();
        await model.EndPushToTalkAsync();
        Action collect = () => model.OpenNamedSkillInputCollection();
        collect.Should().Throw<InvalidOperationException>();
        model.BindNamedSkillWindow(null);
    }

    [Theory]
    [InlineData("skill nonsense")]
    [InlineData("skill enable")]
    [InlineData("Kora, use skill another")]
    public async Task NamedWindowUnaddressedOrInvalidCaptureCannotKeepSelectionAuthority(string text)
    {
        var f = await Fixture.CreateInitializedAsync();
        await using var model = f.ViewModel;
        var opened = false;
        model.BindNamedSkillChoiceCapture(() => () => opened);
        model.NamedSkillInvocationRequested += (_, _, _) =>
        {
            opened = true;
            model.BindNamedSkillWindow(() => opened, () => opened = false);
            return Task.CompletedTask;
        };
        await f.RaiseActivatedTranscriptAsync("Kora, use skill daily", 1);
        await f.RaiseActivatedTranscriptAsync(text, 1);
        if (text is "Kora, use skill another")
        { opened.Should().BeTrue("the separately addressed request opens a fresh window"); }
        else { opened.Should().BeFalse(); }
        model.BindNamedSkillWindow(null);
    }
}

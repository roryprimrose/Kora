using AwesomeAssertions;

using Kora.Application.Hosting;
using Kora.Core.Authorization;
using Kora.Core.Commands;
using Kora.Core.Communication;
using Kora.Core.Hosting;
using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Voice;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData("conversation choice 1", 1)]
    [InlineData("conversation choice 25", 25)]
    [InlineData("conversation choice cancel", 0)]
    [InlineData("conversation choice 26", null)]
    [InlineData("Kora, lock the machine", null)]
    public async Task NamedConversationAutomaticReplyUsesOneCaptureAndNeverRoutesUnrelatedSpeech(string answer, int? expected)
    {
        var f = await AutomaticConfirmationHost();
        await using var main = f.ViewModel;
        int? chosen = -1;
        main.WorkspaceSurfaceRequested += async navigation =>
        {
            navigation.Target.Should().Be(WorkspaceSurfaceTarget.OpenNamedConversation);
            chosen = await navigation.VoiceChoice!("Exact numbered conversation page.", navigation.IsAdmitted,
                TestContext.Current.CancellationToken);
            navigation.IsAdmitted().Should().BeTrue();
        };
        f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript = answer;
        await f.RaiseActivatedTranscriptAsync("Kora, open conversation \"Planning\"", 1);
        chosen.Should().Be(expected);
        f.Voice.StartCalls.Should().Be(2);
        f.Voice.StartedPhrases.Should().HaveCount(26).And.Contain("conversation choice 25", "conversation choice cancel");
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
        f.Session.LockCalls.Should().Be(0);
        f.HostStore.Records.Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NamedConversationExplicitChoiceInheritsOnlyTheExactNextInput(bool voice)
    {
        var f = await AutomaticConfirmationHost(enabled: false);
        await using var main = f.ViewModel;
        var presented = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        WorkspaceSurfaceNavigation? original = null;
        WorkspaceSurfaceNavigation? selected = null;
        main.WorkspaceSurfaceRequested += async navigation =>
        {
            if (navigation.Target == WorkspaceSurfaceTarget.OpenNamedConversation)
            {
                original = navigation;
                await navigation.VoiceChoice!("Exact numbered page.", navigation.IsAdmitted, TestContext.Current.CancellationToken);
                presented.SetResult();
                await closed.Task;
            }
            else
            {
                original!.IsAdmitted().Should().BeTrue();
                navigation.ChoiceNumber.Should().Be(2);
                selected = navigation;
                closed.SetResult();
            }
        };
        var opening = f.RaiseActivatedTranscriptAsync("Kora, open conversation \"Planning\"", 1);
        await presented.Task.WaitAsync(TestContext.Current.CancellationToken);
        if (voice)
        {
            await f.RaiseActivatedTranscriptAsync("Kora, conversation choice 2", 1);
        }
        else { await f.RunAsync("conversation choice 2"); }
        await opening;
        selected.Should().NotBeNull();
        selected!.Origin.Should().Be(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
        f.HostStore.Records.Should().BeEmpty();
    }

    [Theory]
    [InlineData("input")]
    [InlineData("capture")]
    [InlineData("closed")]
    public async Task NamedConversationChoiceCannotReviveRetiredInputOrCapture(string boundary)
    {
        var f = await AutomaticConfirmationHost(enabled: false);
        await using var main = f.ViewModel;
        var presented = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        WorkspaceSurfaceNavigation? original = null;
        var selected = 0;
        main.WorkspaceSurfaceRequested += async navigation =>
        {
            if (navigation.Target == WorkspaceSurfaceTarget.OpenNamedConversation)
            {
                original = navigation;
                await navigation.VoiceChoice!("Exact numbered page.", navigation.IsAdmitted, TestContext.Current.CancellationToken);
                presented.SetResult();
                await closed.Task;
            }
            else if (navigation.Target == WorkspaceSurfaceTarget.NamedConversationChoice) { selected++; }
        };
        var opening = f.RaiseActivatedTranscriptAsync("Kora, open conversation \"Planning\"", 1);
        await presented.Task.WaitAsync(TestContext.Current.CancellationToken);
        if (boundary is "input") { await f.RunAsync("open all work"); }
        if (boundary is "capture")
        {
            await f.ReplyVoice!.BeginReplyAsync(main.SelectedMicrophone!, ["other"], static () => true, TestContext.Current.CancellationToken);
            await f.ReplyVoice.BeginReplyAsync(main.SelectedMicrophone!, ["other"], static () => true, TestContext.Current.CancellationToken);
        }
        if (boundary is "closed") { closed.SetResult(); await opening; }
        else { original!.IsAdmitted().Should().BeFalse(); }
        await f.RunAsync("conversation choice 1");
        selected.Should().Be(0);
        if (!closed.Task.IsCompleted) { closed.SetResult(); }
        await opening;
    }

    [Theory]
    [InlineData("success")]
    [InlineData("refused")]
    [InlineData("speech")]
    [InlineData("stale")]
    public async Task NamedConversationVoiceDecisionReadsItsExactEffectBeforeAuditedOpening(string boundary)
    {
        var f = await ReplyHostAsync();
        await using var main = f.ViewModel;
        var target = new SessionCommandStore(f).Session;
        target = target with { Metadata = new(target.Authority.SessionId, new(1), new("Planning")) };
        var current = true;
        var opens = 0;
        if (boundary is "speech") { main.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
        if (boundary is "stale") { f.TextToSpeech.BeforeSpeak = () => current = false; }
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
            HostActivityLayer.Desktop, HostOperation.Request);
        var operation = async () => await main.OpenNamedConversationChoiceByVoiceAsync(target, () => current, () =>
        {
            f.TextToSpeech.SpokenText.Should().Contain("Planning").And.Contain("existing retained history")
                .And.Contain("no model is called").And.Contain("no permission is granted");
            opens++;
            return Task.FromResult(boundary is "success");
        }, TestContext.Current.CancellationToken);
        if (boundary is "speech" or "stale") { await operation.Should().ThrowAsync<InvalidOperationException>(); }
        else { (await operation()).Should().Be(boundary is "success"); }
        opens.Should().Be(boundary is "success" or "refused" ? 1 : 0);
        f.Audit.Events.Where(item => item.ActionId is "session.conversation.open").Select(item => item.Outcome)
            .Should().Equal(SecurityAuditOutcome.Requested, boundary is "success" ? SecurityAuditOutcome.Succeeded
                : boundary is "refused" ? SecurityAuditOutcome.Cancelled : SecurityAuditOutcome.Failed);
        f.HostStore.Records.Should().BeEmpty();
    }

    [Theory]
    [InlineData("success")]
    [InlineData("unnamed")]
    [InlineData("not-shown")]
    [InlineData("stale-after-read")]
    [InlineData("speech-disabled")]
    [InlineData("speech-failed")]
    [InlineData("stale-readback")]
    [InlineData("stale-after-playback")]
    [InlineData("cancel-after-playback")]
    [InlineData("cancelled")]
    [InlineData("read-failed")]
    public async Task VoiceSessionLogsReadBackOnlyTheTargetAndAuditTheActualDisplayOutcome(string scenario)
    {
        var f = await ReplyHostAsync();
        var target = new SessionCommandStore(f).Session;
        if (scenario is not "unnamed")
        { target = target with { Metadata = new(target.Authority.SessionId, new(1), new("Exact session name")) }; }
        var current = true;
        using var cancellation = new CancellationTokenSource();
        if (scenario is "speech-disabled") { f.ViewModel.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
        if (scenario is "speech-failed") { f.TextToSpeech.SpeakException = new IOException("Synthetic speech failure"); }
        if (scenario is "stale-readback") { f.TextToSpeech.BeforeSpeak = () => current = false; }
        if (scenario is "cancelled") { cancellation.Cancel(); }
        f.ViewModel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(f.ViewModel.IsSpeaking) && !f.ViewModel.IsSpeaking)
            {
                if (scenario is "stale-after-playback") { current = false; }
                if (scenario is "cancel-after-playback") { cancellation.Cancel(); }
            }
        };
        var shown = 0;
        using var voice = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
            HostActivityLayer.Desktop, HostOperation.Request);
        async Task<bool> Show()
        {
            shown++;
            f.TextToSpeech.IsSpeaking.Should().BeFalse("the complete target readback must finish before disclosure");
            f.TextToSpeech.SpokenText.Should().Be("Show diagnostic logs for the selected session: "
                + (target.Metadata?.Name.Value ?? "Unnamed conversation")
                + ". Display only. Log contents will not be spoken.");
            HostActivity.RequireCurrent().Request.Origin.Should().Be(RequestOrigin.ActivatedVoice);
            if (scenario is "read-failed") { throw new IOException("Synthetic evidence failure"); }
            if (scenario is "stale-after-read") { current = false; }
            return await Task.FromResult(scenario is not "not-shown");
        }
        var operation = async () => await f.ViewModel.ShowSessionLogsByVoiceAsync(target, () => current, Show, cancellation.Token);
        if (scenario is "cancelled" or "stale-after-playback" or "cancel-after-playback")
        { await operation.Should().ThrowAsync<OperationCanceledException>(); }
        else if (scenario is "speech-disabled" or "stale-readback")
        { await operation.Should().ThrowAsync<InvalidOperationException>(); }
        else if (scenario is "speech-failed" or "read-failed") { await operation.Should().ThrowAsync<IOException>(); }
        else { (await operation()).Should().Be(scenario is "success" or "unnamed"); }
        shown.Should().Be(scenario is "success" or "unnamed" or "not-shown" or "stale-after-read" or "read-failed" ? 1 : 0);
        var audits = f.Audit.Events.Where(item => item.ActionId is "session.logs.read").ToArray();
        audits.Select(item => item.Outcome).Should().Equal(SecurityAuditOutcome.Requested,
            scenario is "success" or "unnamed" ? SecurityAuditOutcome.Succeeded
                : scenario is "not-shown" or "stale-after-read" or "cancelled" or "stale-after-playback" or "cancel-after-playback"
                    ? SecurityAuditOutcome.Cancelled
                : SecurityAuditOutcome.Failed);
        audits.Should().OnlyContain(item => item.Initiator == SecurityAuditInitiator.VoiceCommand
            && item.TargetId == target.Authority.SessionId.Value.ToString("D"));
        f.HostStore.Records.Should().BeEmpty();
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData("typed")]
    [InlineData("invoked")]
    [InlineData("stale")]
    [InlineData("call")]
    [InlineData("privacy")]
    [InlineData("disposed")]
    public async Task SessionLogVoiceReadbackNeverPromotesOtherChannelsOrRetiredAdmission(string boundary)
    {
        var f = await ReplyHostAsync();
        var target = new SessionCommandStore(f).Session;
        if (boundary is "call") { f.CallState.SetState(CallState.Active); await f.Dispatcher.LastInvocation; }
        if (boundary is "privacy") { f.Session.IsUnlocked = false; }
        if (boundary is "disposed") { f.ViewModel.Dispose(); }
        var request = new HostRequest(new(Guid.NewGuid()), new(Guid.NewGuid()), new(Guid.NewGuid()),
            boundary is "typed" ? RequestOrigin.LocalUi : RequestOrigin.ActivatedVoice,
            boundary is "invoked" ? new HostId<InvocationIdentity>(Guid.NewGuid()) : null);
        using var activity = HostActivity.BeginRoot(request, HostActivityLayer.Desktop, HostOperation.Request);
        var operation = async () => await f.ViewModel.ShowSessionLogsByVoiceAsync(target,
            () => boundary is not "stale", () => throw new InvalidOperationException("No display may be attempted."), TestContext.Current.CancellationToken);
        await operation.Should().ThrowAsync<InvalidOperationException>();
        f.Audit.Events.Should().NotContain(item => string.Equals(item.ActionId, "session.logs.read", StringComparison.Ordinal));
        await f.ViewModel.DisposeAsync();
    }

    [Fact]
    public async Task NamedConversationOpeningCarriesOriginalTypedAndVoiceChannelAndNoModelAuthority()
    {
        var f = await Fixture.CreateInitializedAsync();
        var observed = new List<WorkspaceSurfaceNavigation>();
        f.ViewModel.WorkspaceSurfaceRequested += request =>
        {
            request.IsAdmitted().Should().BeTrue();
            request.Origin.Should().Be(Kora.Core.Diagnostics.HostActivity.RequireCurrent().Request.Origin);
            observed.Add(request);
            return Task.CompletedTask;
        };
        await f.RunAsync("open conversation \"Exact name\"");
        await f.RaiseActivatedTranscriptAsync("Kora, read conversation \"Exact name\"", 1);
        observed.Select(item => item.Origin).Should().Equal(RequestOrigin.LocalUi, RequestOrigin.ActivatedVoice);
        observed.Should().OnlyContain(item => item.Target == WorkspaceSurfaceTarget.OpenNamedConversation
            && item.ConversationName!.Value == "Exact name");
        observed[0].IsAdmitted().Should().BeFalse("another original input retires the first choice");

        f.HostStore.Records.Should().BeEmpty();
    }

    [Fact]
    public async Task NamedOpeningWordsInsideLiteralDictationStayInTheComposer()
    {
        var f = CreateVoicePrivacyFixture();
        f.ViewModel.BindVoiceOwnershipGate(static () => true);
        f.Voice.IsLiteralDictationAvailable = true;
        await f.ViewModel.InitializeAsync();
        using var composer = DictationComposer(f);
        await using var service = f.ViewModel.BindComposerDictation(
            Microsoft.Extensions.Logging.Abstractions.NullLogger<Kora.Application.Voice.ComposerDictationService>.Instance);
        var calls = 0;
        f.ViewModel.WorkspaceSurfaceRequested += _ => { calls++; return Task.CompletedTask; };
        await service.BeginAsync(composer, static () => true, TestContext.Current.CancellationToken);
        await f.Voice.RaiseTranscriptAsync("Kora, open conversation \"One\"", 1);
        await service.EndAsync();
        await service.Quiescence;
        composer.Body.Should().Be("Kora, open conversation \"One\"");
        calls.Should().Be(0);

        await f.ViewModel.ExitAsync();
        f.ViewModel.Dispose();
    }

    [Fact]
    public async Task WorkspaceNavigationHasContentFreeHostOwnedRequestRootsAndTruthfulTermination()
    {
        var f = await Fixture.CreateInitializedAsync();
        var scopes = new List<Kora.Core.Diagnostics.HostActivity>();
        using var hostile = new System.Diagnostics.Activity("untrusted incoming")
            .AddBaggage("kora.session.id", Guid.NewGuid().ToString("D")).Start();
        f.ViewModel.WorkspaceSurfaceRequested += _ =>
        {
            var scope = Kora.Core.Diagnostics.HostActivity.RequireCurrent();
            scope.Activity!.ParentId.Should().BeNull();
            scope.Activity.Baggage.Should().BeEmpty();
            scope.Activity.TagObjects.Select(pair => pair.Key).Should().OnlyContain(key => key.StartsWith("kora.", StringComparison.Ordinal));
            scopes.Add(scope);
            return Task.CompletedTask;
        };
        await f.RunAsync("open all work");
        await f.RunAsync("open compact conversation");
        scopes.Should().HaveCount(2).And.OnlyContain(scope => scope.Outcome == Kora.Core.Diagnostics.HostOperationOutcome.Completed);
        scopes[0].Request.Should().NotBe(scopes[1].Request);
        System.Diagnostics.Activity.Current.Should().BeSameAs(hostile);
    }

    [Theory]
    [InlineData("open all work", WorkspaceSurfaceTarget.AllWork)]
    [InlineData("open compact conversation", WorkspaceSurfaceTarget.CompactConversation)]
    [InlineData("show me the current sessions", WorkspaceSurfaceTarget.Sessions)]
    [InlineData("select the third session", WorkspaceSurfaceTarget.SelectSession)]
    public async Task WorkspaceNavigationUsesTypedAndCurrentNameVoiceWithoutReasoning(string phrase, WorkspaceSurfaceTarget target)
    {
        var f = await Fixture.CreateInitializedAsync();
        await f.RunAsync("set assistant name to Nova");
        var observed = new List<(WorkspaceSurfaceTarget Target, RequestOrigin? Origin)>();
        f.ViewModel.WorkspaceSurfaceRequested += request =>
        {
            request.IsAdmitted().Should().BeTrue();
            request.SessionPosition.Should().Be(target == WorkspaceSurfaceTarget.SelectSession ? 3 : null);
            observed.Add((request.Target, Kora.Core.Diagnostics.HostActivity.Current?.Request.Origin));
            return Task.CompletedTask;
        };
        await f.RunAsync(phrase);
        await f.RaiseActivatedTranscriptAsync("Nova, " + phrase, 1);
        observed.Should().Equal((target, RequestOrigin.LocalUi), (target, RequestOrigin.ActivatedVoice));
        f.Voice.StartedPhrases.Should().Contain(phrase).And.Contain("Nova " + phrase)
            .And.Contain("Kora " + phrase).And.NotContain("Aria " + phrase);
        await f.RaiseActivatedTranscriptAsync(phrase, 1);
        observed.Should().HaveCount(2);
        f.ViewModel.ResponseBody.Should().Contain("To open things by voice");

        f.HostStore.Records.Should().BeEmpty();
    }

    [Fact]
    public async Task WorkspaceNavigationHasExplicitUnavailableAndMalformedBoundariesAndRoutesSessionsThroughAdmission()
    {
        var f = await Fixture.CreateInitializedAsync();
        await f.RunAsync("open all work");
        f.ViewModel.ResponseBody.Should().Contain("can't open that right now");
        var calls = 0;
        f.ViewModel.WorkspaceSurfaceRequested += _ => { calls++; return Task.CompletedTask; };
        await f.RunAsync("open saved conversation drafts read selected");
        f.ViewModel.ResponseBody.Should().Contain("didn't recognise that. Try one of these");
        var sessions = 0;
        f.ViewModel.SessionsRequested += (_, _) => sessions++;
        await f.RunAsync("open sessions");
        sessions.Should().Be(0);
        calls.Should().Be(1);

        f.Session.IsUnlocked = false;
        await f.RunAsync("open compact conversation");
        calls.Should().Be(1);
    }

    [Fact]
    public async Task WorkspaceNavigationIsAvailableWhileBusyWithoutDispatchingWork()
    {
        var f = await Fixture.CreateInitializedAsync();
        f.Probe.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var busy = f.ViewModel.DetectMicrophonesAsync();
        var calls = 0;
        f.ViewModel.WorkspaceSurfaceRequested += _ => { calls++; return Task.CompletedTask; };
        f.ViewModel.CommandText = "open all work";
        f.ViewModel.RunTypedCommand.CanExecute(null).Should().BeTrue();
        await f.RunAsync("open all work");
        calls.Should().Be(1);
        f.ViewModel.IsBusy.Should().BeTrue();
        f.Probe.Gate.SetResult();
        await busy;

    }

    [Theory]
    [InlineData("input")]
    [InlineData("edit")]
    [InlineData("owner")]
    [InlineData("call")]
    [InlineData("name")]
    [InlineData("privacy")]
    [InlineData("dispose")]
    public async Task WorkspaceNavigationAdmissionCannotBeReusedAfterEpochChange(string change)
    {
        var f = await Fixture.CreateInitializedAsync();
        long owner = 1;
        f.ViewModel.BindCallOwnershipGate(static () => true, () => owner);
        WorkspaceSurfaceNavigation? captured = null;
        f.ViewModel.WorkspaceSurfaceRequested += request => { captured = request; return Task.CompletedTask; };
        await f.RunAsync("open compact conversation");
        captured!.IsAdmitted().Should().BeTrue();
        var original = captured;
        switch (change)
        {
            case "input": await f.RunAsync("open all work"); break;
            case "edit": f.ViewModel.CommandText = "different input"; break;
            case "owner": owner++; break;
            case "call": f.CallState.SetState(CallState.Active); await f.Dispatcher.LastInvocation; break;
            case "name": await f.RunAsync("set assistant name to Nova"); break;
            case "privacy": f.Session.IsUnlocked = false; break;
            case "dispose": f.ViewModel.Dispose(); break;
        }
        original.IsAdmitted().Should().BeFalse();
    }

    [Fact]
    public async Task WorkspaceNavigationRejectsProtectedCallAndUnavailablePrefixWithoutFallback()
    {
        var f = new Fixture();
        f.NamePreferences.Name = "Supported Commands";
        await f.ViewModel.InitializeAsync();
        var calls = 0;
        f.ViewModel.WorkspaceSurfaceRequested += _ => { calls++; return Task.CompletedTask; };
        await f.RunAsync("Kora, open all work");
        f.ViewModel.ResponseBody.Should().Contain("To open things by voice");
        await f.RunAsync("open all work");
        calls.Should().Be(1);
        f.CallState.SetState(CallState.Active);
        await f.Dispatcher.LastInvocation;
        await f.RunAsync("open compact conversation");
        calls.Should().Be(1);
        f.ViewModel.ResponseBody.Should().Contain("can't open that right now");
    }
}

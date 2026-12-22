using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Core.Commands;
using Kora.Core.Hosting;
using Kora.Core.Memory;
using Kora.Windows.IntegrationTests.Storage;
using Kora.Application.ViewModels;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    private const string MemoryProposal = """{"version":1,"class":"responsePreference","value":"Prefer short answers."}""";

    [Theory]
    [InlineData("save")]
    [InlineData("reject")]
    [InlineData("refresh")]
    [InlineData("selection")]
    [InlineData("close")]
    [InlineData("latest")]
    public async Task VoiceMemorySuggestionUsesPresentationOwnerAndSeparateExactSessionAdmission(string decision)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var storage = new InteractionStorageFixture();
            await storage.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(storage);
            var adapter = new SummaryAnswerAdapter(MemoryProposal);
            await using var composed = new Composition(storage, adapter: adapter, memoryContext: true);
            var model = composed.Model;
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            await model.ReadConversationAsync();
            model.ComposerBody = "Explicitly propose one short-answer preference.";
            await model.SubmitConversationAsync();
            var answer = model.ConversationMessages.Single();
            composed.Audit.ExpectedOrigin = RequestOrigin.ActivatedVoice;
            using var native = new Kora.NativeUxFixture.NativeUxFixtureSession(Path.GetFullPath("."), syntheticVoice: true);
            var speech = new SkillReadSpeech();
            native.SpeechOverride = speech;
            await native.InitializeAsync();
            var main = native.Main;
            main.BindVoiceOwnershipGate(static () => true);
            main.BindClipboardOwnershipGate(static () => true);
            await main.SetVoiceConsentAsync(true);
            await main.BeginPushToTalkAsync();
            await main.EndPushToTalkAsync();
            var preferences = new Kora.Application.Configuration.LocalConversationalReplyPreferences(native);
            preferences.BeginWrite();
            preferences.Save(false);
            preferences.ConfirmWrite();
            await using var admission = new Kora.Application.Voice.AudioControlAdmission(native.Interactions,
                native.Interactions, new(native.Tasks));
            var configuration = new Kora.Application.Configuration.ConversationalReplyConfigurationService(
                preferences, admission, native.Audit);
            configuration.Observe();
            typeof(MainViewModel).GetField("conversationalReplies",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(main, configuration);
            var target = model.SelectedSessionRecord!;
            var selected = true;
            main.BindEvidenceVoiceSelection(() => new(target, () => selected && model.SelectedSessionRecord == target));
            var owner = new SessionsPresentationOwner(model, main);
            var window = new ResponseWindow(main);
            window.AttachSessions(model, owner, static () => { });
            window.ShowSessions(expanded: true);
            try
            {
                async Task Say(string phrase)
                {
                    var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
                    {
                        if (string.Equals(args.PropertyName, nameof(main.Transcript), StringComparison.Ordinal)
                            && (main.Transcript.StartsWith("Readback complete", StringComparison.Ordinal)
                                || main.Transcript.StartsWith("Memory suggestion", StringComparison.Ordinal)
                                || main.Transcript.StartsWith("This exact Session", StringComparison.Ordinal)))
                        { completed.TrySetResult(); }
                    }
                    main.PropertyChanged += Changed;
                    try
                    {
                        await main.BeginPushToTalkAsync();
                        await main.EndPushToTalkAsync();
                        native.Voice.PublishTranscript(main.AssistantName + ", " + phrase);
                        await completed.Task.WaitAsync(TimeSpan.FromSeconds(20), storage.Token);
                    }
                    finally { main.PropertyChanged -= Changed; }
                }
                await Say("review memory suggestion");
                model.ModelMemoryProposalDescription.Should().Contain("Prefer short answers.").And.Contain(answer.Body);
                speech.Texts.Should().ContainSingle().Which.Should().Contain("latest answer")
                    .And.Contain("ResponsePreference").And.Contain("Session only")
                    .And.Contain("Accept alone saves nothing").And.Contain("without granting use")
                    .And.NotContain("Prefer short answers.").And.NotContain(answer.Body);
                storage.Count("reviewed_memory").Should().Be(0);
                await Say("accept memory suggestion");
                model.CanAdmitModelMemoryProposal.Should().BeTrue();
                storage.Count("reviewed_memory").Should().Be(0);
                switch (decision)
                {
                    case "refresh": await model.ReadConversationAsync(); break;
                    case "selection": selected = false; break;
                    case "close": owner.Revoke(); break;
                    case "latest":
                        composed.Audit.ExpectedOrigin = RequestOrigin.LocalUi;
                        model.ComposerBody = "Another memory proposal.";
                        await model.SubmitConversationAsync();
                        composed.Audit.ExpectedOrigin = RequestOrigin.ActivatedVoice;
                        break;
                }
                await Say(decision is "reject" ? "reject memory suggestion" : "save memory suggestion");
                storage.Count("reviewed_memory").Should().Be(decision is "save" ? 1 : 0);
                if (decision is "save")
                {
                    var row = (await composed.Memories.ExecuteAsync(
                        new(MemoryCommandOperation.List, target.Authority.SessionId.Value),
                        RequestOrigin.ActivatedVoice, () => true, storage.Token)).Memories.Single();
                    row.Scope.Should().Be(MemoryScope.Session(target.Authority.SessionId));
                    row.Review.Should().Be(MemoryReviewState.Admitted);
                    var inspected = await composed.Memories.ExecuteAsync(
                        new(MemoryCommandOperation.Inspect, target.Authority.SessionId.Value, row.Id, row.Revision),
                        RequestOrigin.ActivatedVoice, () => true, storage.Token);
                    inspected.Inspected!.Lineage.Request.Should().Be(answer.Request);
                }
                speech.Texts.Should().OnlyContain(text => !text.Contains("Prefer short answers.", StringComparison.Ordinal));
                storage.Count("scoped_grants").Should().Be(0);
                adapter.Calls.Should().Be(decision is "latest" ? 2 : 1);
            }
            finally { owner.Revoke(); }
        });
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task NativeMemoryScopeChangeRetiresModelCandidateAndRequiresFreshSeparateAdmission(
        bool profileMode, bool accepted)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var adapter = new SummaryAnswerAdapter(MemoryProposal);
            await using var composed = new Composition(f, adapter: adapter, memoryContext: true);
            var model = composed.Model;
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            await model.ReadConversationAsync();
            model.ComposerBody = "Explicitly propose one short-answer preference for this session.";
            await model.SubmitConversationAsync();
            var source = model.ConversationMessages.Single();
            await using var hosted = new HostedMemoryFixture();
            await hosted.OpenMemoryChatAsync(model);
            var panel = await hosted.OpenSavedMemoryPanelAsync(profileMode);
            model.DeviceProfileMemory.Should().Be(profileMode);
            try
            {
                async Task Click(string name)
                {
                    var button = hosted.FindHostedMemoryButton(hosted.Chat, name);
                    button.IsEffectivelyVisible.Should().BeTrue(name);
                    button.IsEffectivelyEnabled.Should().BeTrue(name);
                    button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await hosted.Presentation.ModelMemoryOperation;
                }

                await Click("ReviewModelMemoryProposal");
                model.ModelMemoryProposalDescription.Should().Contain(source.Body).And.Contain("Prefer short answers.");
                if (accepted) { await Click("AcceptModelMemoryProposal"); }
                model.CanAcceptModelMemoryProposal.Should().Be(!accepted);
                model.CanAdmitModelMemoryProposal.Should().Be(accepted);
                model.CanRejectModelMemoryProposal.Should().BeTrue();

                var staleAdmit = hosted.FindHostedMemoryButton(hosted.Chat, "AdmitModelMemoryProposal");
                await hosted.ClickHostedMemoryAsync(panel, profileMode ? "SessionMemories" : "AccountMemories");

                model.DeviceProfileMemory.Should().Be(!profileMode);
                model.ModelMemoryProposalDescription.Should().BeEmpty("scope changes discard the volatile candidate");
                model.CanAcceptModelMemoryProposal.Should().BeFalse();
                model.CanRejectModelMemoryProposal.Should().BeFalse();
                model.CanAdmitModelMemoryProposal.Should().BeFalse();
                hosted.LayoutMemoryShell();
                hosted.FindHostedMemoryButton(hosted.Chat, "AcceptModelMemoryProposal").IsEffectivelyVisible.Should().BeFalse();
                hosted.FindHostedMemoryButton(hosted.Chat, "RejectModelMemoryProposal").IsEffectivelyVisible.Should().BeFalse();
                staleAdmit.IsEffectivelyVisible.Should().BeFalse();
                staleAdmit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await hosted.Presentation.ModelMemoryOperation;
                f.Count("reviewed_memory").Should().Be(0);
                var list = new MemoryCommand(MemoryCommandOperation.List, source.Request.SessionId.Value);
                (await composed.Memories.ExecuteAsync(list, RequestOrigin.LocalUi, () => true, f.Token))
                    .Memories.Should().BeEmpty();
                (await composed.Memories.ExecuteDeviceProfileAsync(list, RequestOrigin.LocalUi, () => true, f.Token))
                    .Memories.Should().BeEmpty();

                await Click("ReviewModelMemoryProposal");
                model.CanAcceptModelMemoryProposal.Should().BeTrue();
                model.CanAdmitModelMemoryProposal.Should().BeFalse();
                await Click("AcceptModelMemoryProposal");
                model.CanAdmitModelMemoryProposal.Should().BeTrue();
                f.Count("reviewed_memory").Should().Be(0);
                await Click("AdmitModelMemoryProposal");
                model.ConversationStatus.Should().BeEmpty("saving a reviewed memory is routine");
                model.ModelMemoryProposalDescription.Should().BeEmpty();
                f.Count("reviewed_memory").Should().Be(1);
                var row = (await composed.Memories.ExecuteAsync(list, RequestOrigin.LocalUi, () => true, f.Token))
                    .Memories.Should().ContainSingle().Which;
                row.Scope.Should().Be(MemoryScope.Session(source.Request.SessionId));
                row.Review.Should().Be(MemoryReviewState.Admitted);
                row.Retention.Should().Be(MemoryRetentionState.Enabled);
                (await composed.Memories.ExecuteDeviceProfileAsync(list, RequestOrigin.LocalUi, () => true, f.Token))
                    .Memories.Should().BeEmpty();
                adapter.Calls.Should().Be(1);
                f.Count("scoped_grants").Should().Be(0);
                (await f.Store.ReadConversationMessageAsync(source.Request.SessionId, source.Request.RequestId, f.Token))
                    .Should().Be(source);
            }
            finally { hosted.Presentation.Revoke(); }
        });
    }

    [Theory]
    [InlineData(0, false, false)]
    [InlineData(1, false, false)]
    [InlineData(2, false, false)]
    [InlineData(0, true, false)]
    [InlineData(1, true, false)]
    [InlineData(2, true, false)]
    [InlineData(0, false, true)]
    [InlineData(1, false, true)]
    [InlineData(2, true, true)]
    public async Task ModelMemoryNativeExplicitReviewAcceptAndSeparateDecisionUsesActualSessionTransaction(
        int surface, bool profileMode, bool rejectAfterAcceptance)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var adapter = new SummaryAnswerAdapter(MemoryProposal);
            await using var composed = new Composition(f, adapter: adapter, memoryContext: true);
            var model = composed.Model;
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            await model.ReadConversationAsync();
            model.DeviceProfileMemory = profileMode;
            model.ComposerBody = "Explicitly propose one short-answer preference for this session.";
            await model.SubmitConversationAsync();
            var answer = model.ConversationMessages.Single();
            await using var hosted = new HostedMemoryFixture();
            if (surface == 0) { await hosted.OpenMemoryChatAsync(model); }
            var owner = surface == 0 ? hosted.Presentation : new SessionsPresentationOwner(model);
            Window window = surface switch
            {
                0 => hosted.Shell,
                1 => new CompactSessionWindow(model, owner),
                _ => new Window { DataContext = model, Content = new SessionInteractionView { DataContext = model }, Width = 1050, Height = 780 },
            };
            if (surface == 2) { owner.Attach(window); }
            if (surface != 0) { window.Show(); }
            try
            {
                f.Count("reviewed_memory").Should().Be(0, "an ordinary successful answer never creates memory");
                window.UpdateLayout();
                Dispatcher.UIThread.RunJobs();
                var reviewButton = window.GetVisualDescendants().OfType<Button>()
                    .Single(item => string.Equals(item.Name, "ReviewModelMemoryProposal", StringComparison.Ordinal)
                        && ReferenceEquals(item.DataContext, answer) && item.IsEffectivelyVisible);
                reviewButton.IsEffectivelyEnabled.Should().BeTrue();
                reviewButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await owner.ModelMemoryOperation;
                model.ModelMemoryProposalDescription.Should().Contain("Prefer short answers.")
                    .And.Contain(answer.Body).And.Contain("SESSION only").And.Contain("ResponsePreference")
                    .And.Contain(answer.Execution!.Turn.Value.ToString("D"));
                model.CanAcceptModelMemoryProposal.Should().BeTrue();
                model.CanAdmitModelMemoryProposal.Should().BeFalse();
                f.Count("reviewed_memory").Should().Be(0);
                async Task Click(string name)
                {
                    window.UpdateLayout();
                    window.GetVisualDescendants().OfType<Button>()
                        .Single(item => string.Equals(item.Name, name, StringComparison.Ordinal))
                        .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await owner.ModelMemoryOperation;
                }
                await Click("AcceptModelMemoryProposal");
                model.CanAdmitModelMemoryProposal.Should().BeTrue();
                model.CanAcceptModelMemoryProposal.Should().BeFalse();
                model.CanRejectModelMemoryProposal.Should().BeTrue();
                f.Count("reviewed_memory").Should().Be(0, "acceptance does not persist the candidate");
                if (rejectAfterAcceptance)
                {
                    window.GetVisualDescendants().OfType<Button>()
                        .Single(item => string.Equals(item.Name, "RejectModelMemoryProposal", StringComparison.Ordinal))
                        .IsEnabled.Should().BeTrue();
                    await Click("RejectModelMemoryProposal");
                    model.ConversationStatus.Should().BeEmpty("rejecting a proposal is routine");
                    model.ModelMemoryProposalDescription.Should().BeEmpty();
                    model.CanRejectModelMemoryProposal.Should().BeFalse();
                    model.CanAdmitModelMemoryProposal.Should().BeFalse();
                    f.Count("reviewed_memory").Should().Be(0);
                    (await composed.Memories.ExecuteAsync(new(MemoryCommandOperation.List, answer.Request.SessionId.Value),
                        RequestOrigin.LocalUi, () => true, f.Token)).Memories.Should().BeEmpty();
                    adapter.Calls.Should().Be(1);
                    f.Count("scoped_grants").Should().Be(0);
                    (await f.Store.ReadConversationMessageAsync(answer.Request.SessionId, answer.Request.RequestId, f.Token))
                        .Should().Be(answer);
                    return;
                }
                await Click("AdmitModelMemoryProposal");
                model.ConversationStatus.Should().BeEmpty("saving a reviewed memory is routine");
                model.ModelMemoryProposalDescription.Should().BeEmpty();
                f.Count("reviewed_memory").Should().Be(1);
                var rows = await composed.Memories.ExecuteAsync(new(MemoryCommandOperation.List, answer.Request.SessionId.Value),
                    RequestOrigin.LocalUi, () => true, f.Token);
                var row = rows.Memories.Single();
                var inspected = await composed.Memories.ExecuteAsync(new(MemoryCommandOperation.Inspect,
                    answer.Request.SessionId.Value, row.Id, row.Revision), RequestOrigin.LocalUi, () => true, f.Token);
                inspected.Inspected!.Lineage.Request.Should().Be(answer.Request);
                inspected.Inspected.Lineage.Origin.Should().Be(MemoryProposalOrigin.Model);
                inspected.Inspected.Review.Should().Be(MemoryReviewState.Admitted);
                inspected.Inspected.Retention.Should().Be(MemoryRetentionState.Enabled);
                inspected.Inspected.Candidate!.Value.Should().Be("Prefer short answers.");
                inspected.Inspected.Scope.Should().Be(MemoryScope.Session(answer.Request.SessionId));
                (await composed.Memories.ExecuteDeviceProfileAsync(new(MemoryCommandOperation.List,
                    answer.Request.SessionId.Value), RequestOrigin.LocalUi, () => true, f.Token)).Memories.Should().BeEmpty();
                adapter.Calls.Should().Be(1);
                f.Count("scoped_grants").Should().Be(0);
                f.Count("host_questions").Should().Be(0);
                (await f.Store.ReadConversationMessageAsync(answer.Request.SessionId, answer.Request.RequestId, f.Token))
                    .Should().Be(answer);
            }
            finally { owner.Revoke(); }
        });
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("reject")]
    [InlineData("refresh")]
    [InlineData("privacy")]
    [InlineData("control")]
    [InlineData("close")]
    [InlineData("copy")]
    [InlineData("source")]
    public async Task ModelMemoryNativeRevocationCannotAdmitOrWriteLate(string change)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        await using var composed = new Composition(f, adapter: new SummaryAnswerAdapter(MemoryProposal), memoryContext: true);
        var model = composed.Model;
        await model.RefreshAsync();
        await model.SelectAsync(model.Sessions.Single());
        await model.ReadConversationAsync();
        model.ComposerBody = "Explicitly propose session memory.";
        await model.SubmitConversationAsync();
        var source = model.ConversationMessages.Single();
        await model.ReviewModelMemoryProposalAsync(change is "copy" ? source with { } : source);
        if (change is "copy")
        {
            model.CanAcceptModelMemoryProposal.Should().BeFalse();
        }
        else if (change is "reject") { await model.RejectModelMemoryProposalAsync(); }
        else
        {
            await model.AcceptModelMemoryProposalAsync();
            switch (change)
            {
                case "cancel": model.CancelModelMemoryProposal(); break;
                case "refresh": await model.ReadConversationAsync(); break;
                case "privacy": composed.Access.CanInspect = false; break;
                case "control": composed.Access.ControlRevision++; break;
                case "close": model.Close(); break;
                case "source":
                    await composed.Workspace.ChangeLifecycleAsync(source.Request.SessionId, source.Generation,
                        false, RequestOrigin.LocalUi, f.Token);
                    break;
            }
        }
        await model.AdmitModelMemoryProposalAsync();
        f.Count("reviewed_memory").Should().Be(0);
        model.CanAdmitModelMemoryProposal.Should().BeFalse();
        model.CanRejectModelMemoryProposal.Should().BeFalse();
    }
}

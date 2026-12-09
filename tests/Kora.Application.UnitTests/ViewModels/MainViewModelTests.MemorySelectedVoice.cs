using AwesomeAssertions;
using Kora.Application.Memory;
using Kora.Core.Auditing;
using Kora.Core.Commands;
using Kora.Core.Communication;
using Kora.Core.Hosting;
using Kora.Core.Memory;
using Kora.Core.Storage;
using Kora.Core.Voice;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    private const string PrivateMemoryValue = "PRIVATE_MEMORY_VALUE_NEVER_SPEAK";

    [Theory]
    [InlineData("disable", true, true)]
    [InlineData("forget", true, true)]
    [InlineData("disable", true, false)]
    [InlineData("forget", false, true)]
    [InlineData("forget", false, false)]
    public async Task SelectedMemoryBatchRequiresReadbackThenAcceptsEitherOriginalUserAnswerChannel(
        string operation, bool voiceReview, bool voiceAnswer)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var (store, service) = BindMemories(f);
        await using var owned = service;
        for (var index = 0; index < 3; index++) { await AdmitAnswerMemory(service, store); }
        var rows = (await ReadMemoryRows(service, store)).Memories;
        SelectMemoryConversation(f, store);
        store.Origins.Clear();
        var generation = 0;
        async Task Input(string text, bool voice)
        {
            if (voice) { await f.RaiseActivatedTranscriptAsync("Kora, " + text, ++generation); }
            else { await f.RunAsync(text); }
        }
        await Input("memory list selected", voiceReview);
        await Input("memory " + operation + " 3,1", voiceReview);
        model.ResponseTitle.Should().Be("Memory choice ready.", model.ResponseBody);
        model.ResponseBody.Should().Contain("2 selected Session memories").And.Contain("stops at the first failure")
            .And.Contain("Earlier changes stay applied").And.NotContain(PrivateMemoryValue);
        if (voiceReview)
        {
            f.TextToSpeech.SpokenText.Should().Contain("2 selected Session memories").And.Contain("not atomic-all")
                .And.NotContain(PrivateMemoryValue);
        }
        f.Audit.Events.Should().NotContain(item => item.ActionId == "memory." + operation);
        var expected = operation is "disable" ? MemoryRetentionState.Disabled : MemoryRetentionState.Forgotten;
        store.Origins.Clear();
        await Input("confirm memory choice", voiceAnswer);
        model.ResponseTitle.Should().Be("Memory sequence completed.", model.ResponseBody);
        model.ResponseBody.Should().Contain("Selected item 1: Succeeded").And.Contain("Selected item 2: Succeeded")
            .And.NotContain(PrivateMemoryValue);
        store.Origins.Should().NotBeEmpty().And.OnlyContain(origin => origin ==
            (voiceAnswer ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi));
        var after = (await ReadMemoryRows(service, store)).Memories;
        after.Single(row => row.Id == rows[2].Id).Retention.Should().Be(expected);
        after.Single(row => row.Id == rows[0].Id).Retention.Should().Be(expected);
        after.Single(row => row.Id == rows[1].Id).Retention.Should().Be(MemoryRetentionState.Enabled);
        var audits = f.Audit.Events.Where(item => string.Equals(item.ActionId, "memory." + operation, StringComparison.Ordinal)).ToArray();
        audits.Count(item => item.Outcome == SecurityAuditOutcome.Succeeded).Should().Be(2);
        audits.Should().OnlyContain(item => item.Initiator ==
            (voiceAnswer ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.System));
        await Input("confirm memory choice", voiceAnswer);
        model.ResponseTitle.Should().Be("Memory choice not confirmed.");
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("replace")]
    [InlineData("selection")]
    [InlineData("row")]
    [InlineData("out-of-range")]
    [InlineData("no-list")]
    [InlineData("speech")]
    [InlineData("call")]
    [InlineData("during-readback")]
    [InlineData("cancel-preflight")]
    public async Task SelectedMemoryBatchNeverMutatesAfterRevokedOrChangedReview(string boundary)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var (store, service) = BindMemories(f);
        await using var owned = service;
        await AdmitAnswerMemory(service, store);
        await AdmitAnswerMemory(service, store);
        var current = true;
        SelectMemoryConversation(f, store, () => current);
        if (boundary is not "no-list") { await f.RaiseActivatedTranscriptAsync("Kora, memory list selected", 1); }
        if (boundary is "during-readback") { f.TextToSpeech.BeforeSpeak = () => current = false; }
        await f.RaiseActivatedTranscriptAsync("Kora, memory disable " + (boundary is "out-of-range" ? "1,3" : "2,1"), 2);
        if (boundary is "cancel") { await f.RunAsync("cancel memory choice"); }
        if (boundary is "replace") { await f.RunAsync("memory list selected"); }
        if (boundary is "selection") { current = false; }
        if (boundary is "speech") { model.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
        if (boundary is "call") { f.CallState.SetState(CallState.Active); await f.Dispatcher.LastInvocation; }
        if (boundary is "row")
        {
            var row = (await ReadMemoryRows(service, store)).Memories[1];
            await service.ExecuteAsync(new(MemoryCommandOperation.Disable, store.Session.Authority.SessionId.Value, row.Id, row.Revision),
                RequestOrigin.LocalUi, static () => true, TestContext.Current.CancellationToken);
        }
        var mutations = f.Audit.Events.Count(item => item.ActionId is "memory.disable");
        if (boundary is "cancel-preflight") { store.BeforeMemoryRead = () => throw new OperationCanceledException(); }
        await f.RaiseActivatedTranscriptAsync("Kora, confirm memory choice", 3);
        model.ResponseTitle.Should().Be("Memory choice not confirmed.", model.ResponseBody);
        f.Audit.Events.Count(item => item.ActionId is "memory.disable").Should().Be(mutations);
        f.TextToSpeech.SpokenText.Should().NotContain(PrivateMemoryValue);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SelectedMemoryBatchKeepsEarlierChangesAndSuppressesLatePresentation(bool retire)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var (store, service) = BindMemories(f);
        await using var owned = service;
        for (var index = 0; index < 3; index++) { await AdmitAnswerMemory(service, store); }
        var rows = (await ReadMemoryRows(service, store)).Memories;
        var current = true;
        SelectMemoryConversation(f, store, () => current);
        await f.RaiseActivatedTranscriptAsync("Kora, memory list selected", 1);
        await f.RaiseActivatedTranscriptAsync("Kora, memory disable 3,1,2", 2);
        model.ResponseTitle.Should().Be("Memory choice ready.", model.ResponseBody);
        store.BeforeMemoryRead = () =>
        {
            if (!store.MemoryRows.Any(row => row.Retention == MemoryRetentionState.Disabled)) { return; }
            if (retire) { current = false; }
            else { throw new IOException("Synthetic read failure after first committed batch item."); }
        };
        await f.RaiseActivatedTranscriptAsync("Kora, confirm memory choice", 3);
        if (retire)
        {
            model.ResponseTitle.Should().Be("Memory choice ready.");
            model.ResponseBody.Should().NotContain("Selected item 1: Succeeded");
        }
        else
        {
            model.ResponseTitle.Should().Be("Memory sequence stopped.", model.ResponseBody);
            model.ResponseBody.Should().Contain("Selected item 1: Succeeded")
                .And.Contain("Selected item 2: Unavailable").And.Contain("Selected item 3: NotAttempted")
                .And.Contain("Sequence stopped: Unavailable").And.NotContain(PrivateMemoryValue);
        }
        store.BeforeMemoryRead = null;
        var after = (await ReadMemoryRows(service, store)).Memories;
        after.Single(row => row.Id == rows[2].Id).Retention.Should().Be(MemoryRetentionState.Disabled);
        after.Where(row => row.Id != rows[2].Id).Should().OnlyContain(row => row.Retention == MemoryRetentionState.Enabled);
        f.Audit.Events.Count(item => item.ActionId is "memory.disable"
            && item.Outcome == SecurityAuditOutcome.Succeeded).Should().Be(1);
        f.Audit.Events.Where(item => item.ActionId is "memory.disable").Should()
            .OnlyContain(item => item.Initiator == SecurityAuditInitiator.VoiceCommand);
    }

    [Theory]
    [InlineData("confirm memory choice", true)]
    [InlineData("cancel memory choice", false)]
    [InlineData("yes", false)]
    public async Task AutomaticMemoryBatchReplyRequiresTheExactSeparateVoiceChoice(string reply, bool applied)
    {
        var f = await AutomaticConfirmationHost();
        await using var model = f.ViewModel;
        var (store, service) = BindMemories(f);
        await using var owned = service;
        await AdmitAnswerMemory(service, store);
        await AdmitAnswerMemory(service, store);
        SelectMemoryConversation(f, store);
        await f.RaiseActivatedTranscriptAsync("Kora, memory list selected", 1);
        f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript = reply;
        await f.RaiseActivatedTranscriptAsync("Kora, memory forget 2,1", 2);
        var rows = (await ReadMemoryRows(service, store)).Memories;
        rows.Should().OnlyContain(row => row.Retention ==
            (applied ? MemoryRetentionState.Forgotten : MemoryRetentionState.Enabled));
        f.Voice.StartedPhrases.Should().Equal("confirm memory choice", "cancel memory choice");
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
        f.TextToSpeech.SpokenText.Should().NotContain(PrivateMemoryValue);
        var audits = f.Audit.Events.Where(item => item.ActionId is "memory.forget").ToArray();
        audits.Count(item => item.Outcome == SecurityAuditOutcome.Succeeded).Should().Be(applied ? 2 : 0);
        audits.Should().OnlyContain(item => item.Initiator == SecurityAuditInitiator.VoiceCommand);
    }

    private static void SelectMemoryConversation(Fixture fixture, SessionCommandStore store, Func<bool>? current = null)
    {
        var target = store.Session with
        {
            Metadata = new(store.Session.Authority.SessionId, new(1), new("Memory conversation")),
        };
        fixture.ViewModel.BindEvidenceVoiceSelection(() => new(target, current ?? (static () => true)));
    }

    private static Task<MemoryCommandResult> ReadMemoryRows(MemoryManagementService service, SessionCommandStore store) =>
        service.ExecuteAsync(new(MemoryCommandOperation.List, store.Session.Authority.SessionId.Value),
            RequestOrigin.LocalUi, static () => true, TestContext.Current.CancellationToken);

    private static async Task<MemorySummary> SeedMemory(MemoryManagementService service, SessionCommandStore store)
    {
        var result = await service.ExecuteAsync(new(MemoryCommandOperation.Propose, store.Session.Authority.SessionId.Value,
            Candidate: new(MemoryContentClass.Decision, PrivateMemoryValue)), RequestOrigin.LocalUi,
            static () => true, TestContext.Current.CancellationToken);
        result.Outcome.Should().Be("Succeeded");
        return result.Memories.Single();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SelectedMemoryListAndNumberedInspectionNeverSpeakBodyOrImplicitlyReview(bool voice)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var (store, service) = BindMemories(f);
        await using var owned = service;
        var row = await SeedMemory(service, store);
        SelectMemoryConversation(f, store);
        store.Origins.Clear();
        async Task Run(string text, int generation)
        {
            if (voice) { await f.RaiseActivatedTranscriptAsync("Kora, " + text, generation); }
            else { await f.RunAsync(text); }
        }
        var spoken = new List<string>();
        f.TextToSpeech.BeforeSpeak = () => spoken.Add(f.TextToSpeech.SpokenText ?? "");
        await Run("memory list selected", 1);
        model.ResponseTitle.Should().Be("Memory list ready.", model.ResponseBody);
        model.ResponseBody.Should().Contain("Selected conversation: Memory conversation.")
            .And.Contain("Row 1. Classification Decision. Review state Proposed. Revision 1.")
            .And.NotContain(PrivateMemoryValue);
        await Run("memory review 1 accept", 2);
        model.ResponseTitle.Should().Be("Memory choice ready.", model.ResponseBody);
        await Run("confirm memory choice", 3);
        model.ResponseTitle.Should().Be("Memory choice not confirmed.", "a list is not an explicit inspection");
        await Run("memory list selected", 4);
        await Run("memory inspect 1", 5);
        model.ResponseTitle.Should().Be("Memory command observed.", model.ResponseBody);
        model.ResponseBody.Should().Contain(row.Id.ToString("D")).And.Contain(PrivateMemoryValue);
        model.Transcript.Should().NotContain(PrivateMemoryValue);
        spoken.Should().OnlyContain(text => !text.Contains(PrivateMemoryValue, StringComparison.Ordinal));
        if (voice) { f.TextToSpeech.SpokenText.Should().Contain("Memory inspect.").And.NotContain(PrivateMemoryValue); }
        else { f.TextToSpeech.SpokenText.Should().BeNull(); }
        store.Origins.Should().OnlyContain(origin => origin == (voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi));
        f.Session.LockCalls.Should().Be(0);
    }

    [Fact]
    public async Task SelectedMemoryMutationsRequireSeparateSingleUseVoiceConfirmationAndFreshLists()
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var (store, service) = BindMemories(f);
        await using var owned = service;
        SelectMemoryConversation(f, store);
        var generation = 0;
        async Task Say(string text) => await f.RaiseActivatedTranscriptAsync("Kora, " + text, ++generation);
        await Say("memory propose selected Decision \"" + PrivateMemoryValue + "\"");
        model.ResponseTitle.Should().Be("Memory choice ready.", model.ResponseBody);
        (await ReadMemoryRows(service, store)).Memories.Should().BeEmpty();
        await Say("confirm memory choice");
        model.ResponseTitle.Should().Be("Memory command Succeeded.", model.ResponseBody);
        var proposed = (await ReadMemoryRows(service, store)).Memories.Single();
        proposed.Review.Should().Be(MemoryReviewState.Proposed);
        await Say("confirm memory choice");
        model.ResponseTitle.Should().Be("Memory choice not confirmed.");

        foreach (var (command, inspect, state) in new[]
        {
            ("memory review 1 accept", true, MemoryReviewState.Reviewed),
            ("memory admit 1", false, MemoryReviewState.Admitted),
            ("memory disable 1", false, MemoryReviewState.Admitted),
            ("memory forget 1", false, MemoryReviewState.Admitted),
        })
        {
            await Say("memory list selected");
            if (inspect) { await Say("memory inspect 1"); }
            await Say(command);
            model.ResponseTitle.Should().Be("Memory choice ready.", model.ResponseBody);
            var before = (await ReadMemoryRows(service, store)).Memories.Single();
            await Say("confirm memory choice");
            model.ResponseTitle.Should().Be("Memory command Succeeded.", model.ResponseBody);
            var after = (await ReadMemoryRows(service, store)).Memories.Single();
            after.Id.Should().Be(proposed.Id);
            after.Revision.Should().Be(before.Revision + 1);
            after.Review.Should().Be(state);
            await Say("memory inspect 1");
            model.ResponseTitle.Should().Be("Memory choice not confirmed.", "a mutation retires numbering");
        }
        store.MemoryRows.Single().Retention.Should().Be(MemoryRetentionState.Forgotten);
        store.MemoryRows.Single().Candidate.Should().BeNull();
        f.HostStore.Records.Where(record => record.State == HostTaskState.Succeeded
            && record.Request.Origin == RequestOrigin.ActivatedVoice).Should().NotBeEmpty();
        f.TextToSpeech.SpokenText.Should().NotContain(PrivateMemoryValue);
    }

    [Theory]
    [InlineData("memory review 1 reject")]
    [InlineData("memory edit 1 WorkflowPreference \"replacement value\"")]
    public async Task NumberedRejectionAndEditPreserveExistingMemoryPolicy(string command)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var (store, service) = BindMemories(f);
        await using var owned = service;
        await SeedMemory(service, store);
        SelectMemoryConversation(f, store);
        await f.RaiseActivatedTranscriptAsync("Kora, memory list selected", 1);
        await f.RaiseActivatedTranscriptAsync("Kora, memory inspect 1", 2);
        await f.RaiseActivatedTranscriptAsync("Kora, " + command, 3);
        model.ResponseTitle.Should().Be("Memory choice ready.", model.ResponseBody);
        f.TextToSpeech.SpokenText.Should().NotContain("replacement value").And.NotContain(PrivateMemoryValue);
        await f.RaiseActivatedTranscriptAsync("Kora, confirm memory choice", 4);
        model.ResponseTitle.Should().Be("Memory command Succeeded.", model.ResponseBody);
        var row = (await ReadMemoryRows(service, store)).Memories.Single();
        row.Revision.Should().Be(2);
        row.Review.Should().Be(command.Contains("reject", StringComparison.Ordinal)
            ? MemoryReviewState.Rejected : MemoryReviewState.Proposed);
    }

    [Theory]
    [InlineData("unbound")]
    [InlineData("no-selection")]
    [InlineData("stale")]
    [InlineData("speech")]
    [InlineData("call")]
    [InlineData("during-readback")]
    [InlineData("unprefixed")]
    public async Task SelectedMemoryRefusesUnavailableTargetOrReadbackBeforeReadingMemory(string boundary)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var (store, service) = BindMemories(f);
        await using var owned = service;
        var current = boundary is not "stale";
        if (boundary is not "unbound") { SelectMemoryConversation(f, store, () => current); }
        if (boundary is "no-selection") { model.BindEvidenceVoiceSelection(static () => null); }
        if (boundary is "speech") { model.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
        if (boundary is "call") { f.CallState.SetState(CallState.Active); await f.Dispatcher.LastInvocation; }
        if (boundary is "during-readback") { f.TextToSpeech.BeforeSpeak = () => current = false; }
        await f.RaiseActivatedTranscriptAsync((boundary is "unprefixed" ? "" : "Kora, ") + "memory list selected", 1);
        model.ResponseTitle.Should().NotBe("Memory list ready.");
        store.Origins.Should().BeEmpty();
        store.MemoryRows.Should().BeEmpty();
        f.HostStore.Records.Should().BeEmpty();
    }

    [Theory]
    [InlineData("selection")]
    [InlineData("binding")]
    [InlineData("call-revision")]
    [InlineData("memory-revision")]
    [InlineData("out-of-range")]
    [InlineData("no-list")]
    public async Task NumberedMemoryNeverSubstitutesCurrentSelectionOrNewMemoryRevision(string boundary)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var (store, service) = BindMemories(f);
        await using var owned = service;
        var row = await SeedMemory(service, store);
        var current = true;
        SelectMemoryConversation(f, store, () => current);
        if (boundary is not "no-list") { await f.RaiseActivatedTranscriptAsync("Kora, memory list selected", 1); }
        if (boundary is "selection") { current = false; }
        if (boundary is "binding") { SelectMemoryConversation(f, store); }
        if (boundary is "call-revision")
        {
            f.CallState.SetState(CallState.Active); await f.Dispatcher.LastInvocation;
            f.CallState.SetState(CallState.Clear); await f.Dispatcher.LastInvocation;
        }
        if (boundary is "memory-revision")
        {
            await service.ExecuteAsync(new(MemoryCommandOperation.Edit, store.Session.Authority.SessionId.Value, row.Id,
                row.Revision, Candidate: new(MemoryContentClass.Decision, "changed value")), RequestOrigin.LocalUi,
                static () => true, TestContext.Current.CancellationToken);
        }
        await f.RaiseActivatedTranscriptAsync("Kora, memory inspect " + (boundary is "out-of-range" ? "2" : "1"), 2);
        model.ResponseTitle.Should().Be("Memory choice not confirmed.", model.ResponseBody);
        model.ResponseBody.Should().NotContain(PrivateMemoryValue).And.NotContain("changed value");
        await f.RaiseActivatedTranscriptAsync("Kora, confirm memory choice", 3);
        model.ResponseTitle.Should().Be("Memory choice not confirmed.");
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("selection")]
    [InlineData("during-confirm")]
    [InlineData("changed-row")]
    [InlineData("invalid")]
    [InlineData("channel")]
    public async Task PendingMemoryChoiceNeverMutatesAfterCancellationOrChangedAuthority(string boundary)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var (store, service) = BindMemories(f);
        await using var owned = service;
        var row = await SeedMemory(service, store);
        var current = true;
        SelectMemoryConversation(f, store, () => current);
        await f.RaiseActivatedTranscriptAsync("Kora, memory list selected", 1);
        await f.RaiseActivatedTranscriptAsync("Kora, memory edit 1 Decision \"replacement value\"", 2);
        model.ResponseTitle.Should().Be("Memory choice ready.", model.ResponseBody);
        if (boundary is "selection") { current = false; }
        if (boundary is "during-confirm") { store.BeforeMemoryRead = () => current = false; }
        if (boundary is "cancel") { await f.RaiseActivatedTranscriptAsync("Kora, cancel memory choice", 3); }
        if (boundary is "invalid") { await f.RaiseActivatedTranscriptAsync("Kora, memory invalid", 3); }
        if (boundary is "changed-row")
        {
            await service.ExecuteAsync(new(MemoryCommandOperation.Edit, store.Session.Authority.SessionId.Value,
                row.Id, row.Revision, Candidate: new(MemoryContentClass.Decision, "independent value")), RequestOrigin.LocalUi,
                static () => true, TestContext.Current.CancellationToken);
        }
        if (boundary is "channel") { await f.RunAsync("confirm memory choice"); }
        else { await f.RaiseActivatedTranscriptAsync("Kora, confirm memory choice", 4); }
        model.ResponseTitle.Should().Be("Memory choice not confirmed.");
        store.BeforeMemoryRead = null;
        var after = (await ReadMemoryRows(service, store)).Memories.Single();
        after.Revision.Should().Be(boundary is "changed-row" ? 2 : 1);
        store.MemoryRows.Should().BeEmpty();
    }

    [Theory]
    [InlineData("confirm memory choice", true)]
    [InlineData("cancel memory choice", false)]
    [InlineData("yes", false)]
    public async Task AutomaticMemoryReplyUsesOnlyExactChoiceAndPreservesVoiceOrigin(string reply, bool created)
    {
        var f = await AutomaticConfirmationHost();
        await using var model = f.ViewModel;
        var (store, service) = BindMemories(f);
        await using var owned = service;
        SelectMemoryConversation(f, store);
        f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript = reply;
        await f.RaiseActivatedTranscriptAsync("Kora, memory propose selected Decision \"" + PrivateMemoryValue + "\"", 1);
        var rows = (await ReadMemoryRows(service, store)).Memories;
        rows.Length.Should().Be(created ? 1 : 0, model.ResponseBody);
        f.TextToSpeech.SpokenText.Should().NotContain(PrivateMemoryValue);
        f.Voice.StartedPhrases.Should().Equal("confirm memory choice", "cancel memory choice");
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
        if (created) { store.Origins.First().Should().Be(RequestOrigin.ActivatedVoice); }
    }

    [Fact]
    public async Task ReentrantMemoryCommandRetiresOriginalReadbackWithoutLeavingConfirmableProposal()
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var (store, service) = BindMemories(f);
        await using var owned = service;
        SelectMemoryConversation(f, store);
        Task? competing = null;
        f.TextToSpeech.BeforeSpeak = () => competing = model.ExecuteMemoryCommandAsync(
            MemoryCommand.Parse("memory list selected", "Kora")!, SecurityAuditInitiator.TypedCommand);
        await f.RaiseActivatedTranscriptAsync("Kora, memory propose selected Decision \"private value\"", 1);
        await competing!;
        model.ResponseTitle.Should().Be("Memory choice not confirmed.");
        await f.RaiseActivatedTranscriptAsync("Kora, confirm memory choice", 2);
        model.ResponseTitle.Should().Be("Memory choice not confirmed.");
        (await ReadMemoryRows(service, store)).Memories.Should().BeEmpty();
    }

    [Fact]
    public async Task EmptySelectedMemoryListIsContentFreeAndCannotResolveAnyNumber()
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var (store, service) = BindMemories(f);
        await using var owned = service;
        SelectMemoryConversation(f, store);
        await f.RaiseActivatedTranscriptAsync("Kora, memory list selected", 1);
        model.ResponseBody.Should().Contain("No memory entries.");
        await f.RaiseActivatedTranscriptAsync("Kora, memory inspect 1", 2);
        model.ResponseTitle.Should().Be("Memory choice not confirmed.");
    }

    [Theory]
    [InlineData("list")]
    [InlineData("inspect")]
    [InlineData("confirm")]
    [InlineData("disposed-error")]
    [InlineData("locked-error")]
    public async Task MemorySuppressesLatePrivatePresentationWithoutClaimingRollback(string operation)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var (store, service) = BindMemories(f);
        await using var owned = service;
        await SeedMemory(service, store);
        SelectMemoryConversation(f, store);
        await f.RunAsync("memory list selected");
        if (operation is "confirm") { await f.RunAsync("memory edit 1 Decision \"replacement value\""); }
        var reads = 0;
        store.BeforeTaskRead = () =>
        {
            // Inspect performs a content-free validation before its exact inspection.
            if (operation is "inspect" && ++reads == 1) { return; }
            if (operation is "disposed-error" or "locked-error") { return; }
            f.Session.IsUnlocked = false;
        };
        if (operation is "disposed-error" or "locked-error")
        {
            store.BeforeMemoryRead = () =>
            {
                if (operation is "disposed-error") { model.Dispose(); }
                else { f.Session.IsUnlocked = false; }
                throw new IOException("Synthetic private memory read failure.");
            };
        }
        await f.RunAsync(operation switch
        {
            "list" => "memory list selected",
            "confirm" => "confirm memory choice",
            _ => "memory inspect 1",
        });
        model.ResponseBody.Should().NotContain(PrivateMemoryValue).And.NotContain("replacement value");
        model.ResponseTitle.Should().NotBe("Memory command Succeeded.");
    }

    [Theory]
    [InlineData("opening")]
    [InlineData("acknowledged")]
    public async Task AutomaticMemoryReplyRetiresChoiceWhenSelectionChangesDuringReplyCapture(string boundary)
    {
        var f = await AutomaticConfirmationHost();
        await using var model = f.ViewModel;
        var (store, service) = BindMemories(f);
        await using var owned = service;
        var current = true;
        SelectMemoryConversation(f, store, () => current);
        var observed = false;
        void ChangeSelection()
        {
            if (!f.Voice.StartedPhrases.SequenceEqual(["confirm memory choice", "cancel memory choice"], StringComparer.Ordinal))
            { return; }
            observed = true;
            current = false;
            f.Voice.PublishCompletion(new(f.Voice.Generation, VoiceRecognitionCompletionReason.NoSpeechRecognized));
        }
        model.PropertyChanged += (_, args) =>
        {
            if (boundary is "acknowledged" && args.PropertyName is nameof(model.Transcript)
                && model.Transcript.StartsWith("Speak exactly confirm memory choice", StringComparison.Ordinal))
            { ChangeSelection(); }
        };
        if (boundary is "opening") { f.TextToSpeech.BeforeSpeak = () => f.Voice.AfterStart = ChangeSelection; }
        await f.RaiseActivatedTranscriptAsync("Kora, memory propose selected Decision \"private value\"", 1);
        f.Voice.StartedPhrases.Should().Equal("confirm memory choice", "cancel memory choice");
        model.ResponseTitle.Should().Be("Memory choice not confirmed.");
        observed.Should().BeTrue();
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
        (await ReadMemoryRows(service, store)).Memories.Should().BeEmpty();
    }

    [Fact]
    public async Task SelectedMemoryCannotStartVoiceReadbackOverAnUnrelatedCapture()
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var (store, service) = BindMemories(f);
        await using var owned = service;
        SelectMemoryConversation(f, store);
        await f.Voice.StartAsync(f.Voice.Microphones[0], ["unrelated capture"],
            cancellationToken: TestContext.Current.CancellationToken);
        await model.ExecuteMemoryCommandAsync(MemoryCommand.Parse("Kora, memory list selected", "Kora")!,
            SecurityAuditInitiator.VoiceCommand);
        model.ResponseTitle.Should().Be("Memory choice not confirmed.");
        f.TextToSpeech.SpokenText.Should().BeNull();
        store.Origins.Should().BeEmpty();
        await f.Voice.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task MemoryServiceNeverAcceptsUnresolvedSelectedAuthority()
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var (store, service) = BindMemories(f);
        await using var owned = service;
        var command = MemoryCommand.Parse("memory list selected", "Kora")!;
        var run = () => service.ExecuteAsync(command, RequestOrigin.LocalUi, static () => true,
            TestContext.Current.CancellationToken);
        await run.Should().ThrowAsync<InvalidOperationException>().WithMessage("*Resolve the exact*");
        store.Origins.Should().BeEmpty();
    }
}

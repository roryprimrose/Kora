using System.Collections.Immutable;
using AwesomeAssertions;
using Kora.Application.Memory;
using Kora.Core.Commands;
using Kora.Core.Communication;
using Kora.Core.Hosting;
using Kora.Core.Memory;
using Kora.Core.Memory.DeviceProfile;
using Kora.Core.Voice;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    private sealed partial class SessionCommandStore : IDeviceProfileMemoryStore
    {
        internal bool RefuseProfileCopy { get; set; }
        public ValueTask<MemoryResult> TransactDeviceProfileMemoryAsync(HostRequest request, MemoryBoundary boundary,
            Func<ImmutableArray<MemoryRecord>, MemoryStorageCommit> transition, Func<bool> admitted, CancellationToken token) =>
            TransactMemoryAsync(request, boundary, rows =>
            {
                var commit = transition([.. rows.Where(row => row.Scope.Kind == MemoryScopeKind.DeviceProfile)]);
                return RefuseProfileCopy && commit.SessionCopySource is not null
                    ? commit with { Result = new(MemoryOutcome.Denied, MemoryReason.AuthorityClosed), Replacement = null }
                    : commit;
            }, admitted, token);
    }

    private static async Task<MemoryRecord> SeedAdmittedCopySource(MemoryManagementService service, SessionCommandStore store)
    {
        var row = await SeedMemory(service, store);
        await service.ExecuteAsync(new(MemoryCommandOperation.Inspect, store.Session.Authority.SessionId.Value, row.Id, row.Revision),
            RequestOrigin.LocalUi, static () => true, TestContext.Current.CancellationToken);
        row = (await service.ExecuteAsync(new(MemoryCommandOperation.Review, store.Session.Authority.SessionId.Value, row.Id,
            row.Revision, Accept: true), RequestOrigin.LocalUi, static () => true, TestContext.Current.CancellationToken)).Memories.Single();
        await service.ExecuteAsync(new(MemoryCommandOperation.Admit, store.Session.Authority.SessionId.Value, row.Id, row.Revision),
            RequestOrigin.LocalUi, static () => true, TestContext.Current.CancellationToken);
        return store.MemoryRows.Single();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ProfileCopyRequiresFreshConfirmationForEachStageAndKeepsIndependentSource(bool voice)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var (store, service) = BindMemories(f);
        await using var owned = service;
        var source = await SeedAdmittedCopySource(service, store);
        SelectMemoryConversation(f, store);
        var generation = 0;
        async Task Run(string text)
        {
            if (voice) { await f.RaiseActivatedTranscriptAsync("Kora, " + text, ++generation); }
            else { await f.RunAsync(text); }
        }
        var spoken = new List<string>();
        f.TextToSpeech.BeforeSpeak = () => spoken.Add(f.TextToSpeech.SpokenText ?? "");
        await Run("memory list selected");
        await Run("memory inspect 1");
        store.Origins.Clear();
        await Run("memory keep 1 for device profile WorkflowPreference");
        model.ResponseTitle.Should().Be("Memory choice ready.", model.ResponseBody);
        model.ResponseBody.Should().Contain("Memory conversation").And.Contain("Row 1")
            .And.Contain("Classification Decision").And.Contain("Revision 3")
            .And.Contain("Fresh classification WorkflowPreference").And.Contain("NEW DeviceProfile")
            .And.Contain("independent lifetime").And.Contain("Acceptance alone saves nothing")
            .And.Contain("original Session memory is unchanged").And.Contain("sixty seconds")
            .And.NotContain(PrivateMemoryValue).And.NotContain("two minutes");
        store.MemoryRows.Should().Equal(source);
        await Run("confirm memory choice");
        model.ResponseTitle.Should().Be("Memory copy Succeeded.", model.ResponseBody);
        store.MemoryRows.Should().Equal(source);
        await Run("memory copy accept");
        model.ResponseTitle.Should().Be("Memory choice ready.", model.ResponseBody);
        store.MemoryRows.Should().Equal(source);
        await Run("confirm memory choice");
        model.ResponseTitle.Should().Be("Memory copy Succeeded.", model.ResponseBody);
        model.ResponseBody.Should().Contain("Accepted, not saved");
        store.MemoryRows.Should().Equal(source);
        await Run("memory copy admit");
        model.ResponseTitle.Should().Be("Memory choice ready.", model.ResponseBody);
        store.MemoryRows.Should().Equal(source);
        await Run("confirm memory choice");
        model.ResponseTitle.Should().Be("Memory copy Succeeded.", model.ResponseBody);
        var copy = store.MemoryRows.Single(row => row.Scope.Kind == MemoryScopeKind.DeviceProfile);
        copy.Candidate.Should().Be(new MemoryCandidate(MemoryContentClass.WorkflowPreference, PrivateMemoryValue));
        copy.Id.Should().NotBe(source.Id);
        copy.Review.Should().Be(MemoryReviewState.Admitted);
        copy.Lineage.Request.Origin.Should().Be(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
        copy.Lineage.CopiedFromSession!.Id.Should().Be(source.Id);
        store.MemoryRows.Should().Contain(source);
        store.Origins.Should().OnlyContain(origin => origin == (voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi));
        spoken.Should().OnlyContain(text => !text.Contains(PrivateMemoryValue, StringComparison.Ordinal));
        model.Transcript.Should().NotContain(PrivateMemoryValue);
        await Run("confirm memory choice");
        model.ResponseTitle.Should().Be("Memory choice not confirmed.");
        store.MemoryRows.Should().HaveCount(2);
    }

    [Theory]
    [InlineData("uninspected")]
    [InlineData("other-number")]
    [InlineData("new-list")]
    [InlineData("unadmitted")]
    [InlineData("no-copy-accept")]
    [InlineData("no-copy-admit")]
    public async Task ProfileCopyNeverSubstitutesUninspectedRowsOrMissingStages(string boundary)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var (store, service) = BindMemories(f);
        await using var owned = service;
        if (boundary is "unadmitted") { await SeedMemory(service, store); }
        else { await SeedAdmittedCopySource(service, store); }
        SelectMemoryConversation(f, store);
        await f.RunAsync("memory list selected");
        if (boundary is not "uninspected") { await f.RunAsync("memory inspect 1"); }
        if (boundary is "new-list") { await f.RunAsync("memory list selected"); }
        await f.RunAsync(boundary switch
        {
            "other-number" => "memory keep 2 for device profile Decision",
            "no-copy-accept" => "memory copy accept",
            "no-copy-admit" => "memory copy admit",
            _ => "memory keep 1 for device profile Decision",
        });
        model.ResponseTitle.Should().Be("Memory choice not confirmed.", model.ResponseBody);
        store.MemoryRows.Should().NotContain(row => row.Scope.Kind == MemoryScopeKind.DeviceProfile);
        await f.RunAsync("confirm memory choice");
        model.ResponseTitle.Should().Be("Memory choice not confirmed.");
    }

    [Theory]
    [InlineData("cancel-copy", 0)]
    [InlineData("cancel-choice", 1)]
    [InlineData("new-list", 2)]
    [InlineData("selection", 0)]
    [InlineData("binding", 1)]
    [InlineData("speech", 2)]
    [InlineData("call", 1)]
    [InlineData("source", 2)]
    [InlineData("channel", 1)]
    [InlineData("during-readback", 0)]
    public async Task ProfileCopyRetiresPendingWorkOnChangedAuthorityOrCancellation(string boundary, int stage)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var (store, service) = BindMemories(f);
        await using var owned = service;
        var source = await SeedAdmittedCopySource(service, store);
        var selected = true;
        SelectMemoryConversation(f, store, () => selected);
        var generation = 0;
        async Task Say(string text) => await f.RaiseActivatedTranscriptAsync("Kora, " + text, ++generation);
        await Say("memory list selected");
        await Say("memory inspect 1");
        if (boundary is "during-readback") { f.TextToSpeech.BeforeSpeak = () => selected = false; }
        await Say("memory keep 1 for device profile ExplicitFact");
        if (stage > 0) { await Say("confirm memory choice"); }
        if (stage > 1)
        {
            await Say("memory copy accept");
            await Say("confirm memory choice");
        }
        if (boundary is "selection") { selected = false; }
        if (boundary is "binding") { SelectMemoryConversation(f, store); }
        if (boundary is "cancel-copy") { await Say("memory copy cancel"); }
        if (boundary is "cancel-choice") { await Say("cancel memory choice"); }
        if (boundary is "new-list") { await Say("memory list selected"); }
        if (boundary is "speech") { model.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
        if (boundary is "call") { f.CallState.SetState(CallState.Active); await f.Dispatcher.LastInvocation; }
        if (boundary is "source")
        {
            await service.ExecuteAsync(new(MemoryCommandOperation.Disable, store.Session.Authority.SessionId.Value,
                source.Id.Value, source.Revision.Value), RequestOrigin.LocalUi, static () => true, TestContext.Current.CancellationToken);
        }
        var next = stage == 0 ? "confirm memory choice" : stage == 1 ? "memory copy accept" : "memory copy admit";
        if (boundary is "channel") { await f.RunAsync(next); }
        else { await Say(next); }
        model.ResponseTitle.Should().Be("Memory choice not confirmed.", model.ResponseBody);
        store.MemoryRows.Should().NotContain(row => row.Scope.Kind == MemoryScopeKind.DeviceProfile);
    }

    [Theory]
    [InlineData("source-read")]
    [InlineData("inspection-terminal")]
    [InlineData("admission-terminal")]
    public async Task ProfileCopyJoinsLateInspectionOrAdmissionWithoutPublishingStaleSuccess(string boundary)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var (store, service) = BindMemories(f);
        await using var owned = service;
        await SeedAdmittedCopySource(service, store);
        var current = true;
        SelectMemoryConversation(f, store, () => current);
        await f.RunAsync("memory list selected");
        await f.RunAsync("memory inspect 1");
        if (boundary is "admission-terminal")
        {
            await f.RunAsync("memory keep 1 for device profile Decision");
            await f.RunAsync("confirm memory choice");
            await f.RunAsync("memory copy accept");
            await f.RunAsync("confirm memory choice");
            await f.RunAsync("memory copy admit");
        }
        var reads = 0;
        var terminals = 0;
        if (boundary is "source-read")
        {
            store.BeforeMemoryRead = () =>
            {
                if (++reads == 2) { throw new IOException("Synthetic copy inspection failure."); }
            };
        }
        else
        {
            f.HostStore.BeforeCommit = record =>
            {
                if (record.State == HostTaskState.Succeeded && ++terminals == 3) { current = false; }
            };
        }
        await f.RunAsync(boundary is "admission-terminal" ? "confirm memory choice" : "memory keep 1 for device profile Decision");
        model.ResponseTitle.Should().NotBe("Memory copy Succeeded.");
        model.ResponseBody.Should().NotContain(PrivateMemoryValue);
        store.MemoryRows.Should().HaveCount(boundary is "admission-terminal" ? 2 : 1);
        if (boundary is not "source-read") { terminals.Should().Be(3); }
    }

    [Fact]
    public async Task ProfileCopyReportsCanonicalDenialAndRetiresItsCandidateWithoutClaimingRollback()
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var (store, service) = BindMemories(f);
        await using var owned = service;
        var source = await SeedAdmittedCopySource(service, store);
        SelectMemoryConversation(f, store);
        await f.RunAsync("memory list selected");
        await f.RunAsync("memory inspect 1");
        await f.RunAsync("memory keep 1 for device profile Decision");
        store.RefuseProfileCopy = true;
        await f.RunAsync("confirm memory choice");
        model.ResponseTitle.Should().Be("Memory copy Denied.", model.ResponseBody);
        model.ResponseBody.Should().Contain("AuthorityClosed").And.Contain("no rollback").And.NotContain(PrivateMemoryValue);
        store.MemoryRows.Should().Equal(source);
        await f.RunAsync("memory copy accept");
        model.ResponseTitle.Should().Be("Memory choice not confirmed.");
    }

    [Theory]
    [InlineData("confirm memory choice", true)]
    [InlineData("cancel memory choice", false)]
    public async Task ProfileCopyAutomaticRepliesUseFreshVoiceInputWithoutSpeakingValues(string reply, bool created)
    {
        var f = await AutomaticConfirmationHost();
        await using var model = f.ViewModel;
        var (store, service) = BindMemories(f);
        await using var owned = service;
        var source = await SeedAdmittedCopySource(service, store);
        SelectMemoryConversation(f, store);
        await f.RaiseActivatedTranscriptAsync("Kora, memory list selected", 1);
        await f.RaiseActivatedTranscriptAsync("Kora, memory inspect 1", 2);
        f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript = reply;
        var generation = 2;
        foreach (var command in new[] { "memory keep 1 for device profile ResponsePreference", "memory copy accept", "memory copy admit" })
        {
            await f.RaiseActivatedTranscriptAsync("Kora, " + command, ++generation);
            f.TextToSpeech.SpokenText.Should().NotContain(PrivateMemoryValue);
            if (!created) { break; }
            model.ResponseTitle.Should().Be("Memory copy Succeeded.", model.ResponseBody);
        }
        store.MemoryRows.Should().HaveCount(created ? 2 : 1);
        store.MemoryRows.Should().Contain(source);
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
    }
}

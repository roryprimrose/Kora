using AwesomeAssertions;

using Kora.Core.Automations;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Windows.IntegrationTests.Storage;

public sealed partial class WindowsSqliteSessionProviderProfileTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ScheduledIntentAtomicallyCreatesPinnedIndependentSessionAndRecoversReceipt(bool blocked)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var model = ModelBinding();
        var request = HostRequest.Create(RequestOrigin.Scheduled);
        const string prompt = "A private scheduled prompt";
        var changes = 0;
        f.Store.SessionListChanged += (_, _) => changes++;
        using (HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request))
        {
            var retained = await f.Store.RetainScheduledConversationAsync(request, model, prompt, () => true, f.Token);
            retained.Message.Sequence.Should().Be(1);
            retained.Message.Request.Should().Be(request);
            changes.Should().Be(1);
            if (blocked)
            {
                await f.Store.CompleteConversationSubmissionAsync(request, ModelTurnOutcome.Unavailable,
                    ModelTurnReason.SavedAccountUnavailable, () => true, f.Token);
            }
            else
            {
                var execution = new ModelTurnProvenance(new(Guid.NewGuid()), request, ModelProviderSelection.OllamaCandidate);
                await f.Store.BeginConversationExecutionAsync(request, execution, 1, () => true, f.Token);
                await f.Store.CompleteConversationExecutionAsync(request,
                    new(ModelTurnOutcome.Succeeded, ModelTurnReason.None, execution, new("Private answer", null)),
                    () => true, f.Token);
            }
            var task = await f.Store.ReadTaskAsync(request.SessionId, request.TaskId, f.Token);
            task!.ConversationNotice.Should().BeNull();
            changes.Should().Be(2);
        }
        using (HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request))
        {
            await f.Store.Invoking(store => store.RetainScheduledConversationAsync(request, model, prompt, () => true, f.Token).AsTask())
                .Should().ThrowAsync<InvalidOperationException>();
        }
        f.Reopen();
        await f.Tasks.InitializeAsync(f.Token);
        await f.Store.InitializeAsync(f.Token);
        var saved = await f.Store.ReadProviderProfile(request.SessionId, f.Token);
        saved.Baseline!.Read().Tuples.Should().Equal(model);
        var page = await f.Store.ReadConversationPageAsync(request.SessionId, null, 1, f.Token);
        page.Messages.Single().Reason.Should().Be(blocked ? ModelTurnReason.SavedAccountUnavailable : ModelTurnReason.None);
        (await f.Store.RecoverAutomationRunAsync(request.SessionId, f.Token))
            .Should().Be(blocked ? AutomationRunStatus.Blocked : AutomationRunStatus.Completed);
        (await f.Store.ReadAttentionAsync(f.Token)).Single().Kind.Should()
            .Be(blocked ? SessionAttentionKind.BlockedRun : SessionAttentionKind.ScheduledResult);
        (await f.Store.MatchesScheduledIssueAsync(request.SessionId, model with { ChosenPresentation = new string('b', 64) },
            ModelTurnReason.SavedAccountUnavailable, f.Token)).Should().Be(blocked);
        (await f.Store.MatchesScheduledIssueAsync(request.SessionId, model, ModelTurnReason.QualificationPending, f.Token))
            .Should().BeFalse();
        (await f.Store.MatchesScheduledIssueAsync(request.SessionId, model with { Account = new("another-account") },
            ModelTurnReason.SavedAccountUnavailable, f.Token)).Should().BeFalse();
        (await f.Store.MatchesScheduledIssueAsync(f.Request.SessionId, model,
            ModelTurnReason.SavedAccountUnavailable, f.Token)).Should().BeFalse();
        ReadAudit(f).Should().NotContain(prompt).And.NotContain("Private answer");
    }
}

using System.Text.Json;

using Avalonia.Controls;

using AwesomeAssertions;

using Kora.Application.Dependencies;
using Kora.Application.Definitions;
using Kora.Application.Hosting;
using Kora.Core.Artifacts;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Tools;
using Kora.Windows.IntegrationTests.Storage;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    [Theory]
    [InlineData("ReviewHistoryContext", false)]
    [InlineData("OpenMixedContext", true)]
    public async Task EmptyInstructionPickerDoesNotReplaceConversationFeedbackOrFollowAnotherPanel(string panel, bool existingFailure)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var source = new NativeInstructionSource();
            var snapshot = source.Snapshot!;
            var revisions = new InstructionRevisionCatalogue(f.Paths);
            using var catalogue = new ArtifactCatalogue(revisions.Reconcile(
                [snapshot.Document.Definition with { OwnedInstructionRevision = snapshot.Revision }]));
            OwnedUse.SwitchOff(catalogue, snapshot);
            var adapter = new MemoryAnswerAdapter();
            await using var composition = new Composition(f, adapter: adapter, memoryContext: true,
                instructionFactory: access => new(catalogue, revisions, source, f.Store, access, f.Time));
            var model = composition.Model;
            await using var hosted = await OpenHostedActionAsync(model);
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            model.ComposerBody = "Earlier message";
            await model.SubmitConversationAsync();
            await model.ReadConversationAsync();
            model.ComposerBody = "Keep this draft";
            if (existingFailure) { model.ReportComposerCloseFailure(new InvalidOperationException()); }
            var status = model.ConversationStatus;
            await ChooseChatSource(hosted.Chat, "UseInstruction");
            var empty = hosted.Chat.FindControl<TextBlock>("NoInstructions")!;
            empty.IsEffectivelyVisible.Should().BeTrue();
            empty.Text.Should().Contain("Cancel");
            hosted.Chat.FindControl<ComboBox>("InstructionSelection")!.IsEffectivelyVisible.Should().BeFalse();
            hosted.Chat.FindControl<Button>("ReviewInstruction")!.IsEffectivelyVisible.Should().BeFalse();
            model.ConversationStatus.Should().Be(status);
            await ChooseChatSource(hosted.Chat, panel);
            if (existingFailure) { hosted.Review<ReviewedContextView>(); }
            else { hosted.Review<ConversationHistoryView>(); }
            empty.IsEffectivelyVisible.Should().BeFalse();
            model.ConversationStatus.Should().Be(status);
            model.ShowsConversationStatus.Should().Be(existingFailure);
            model.ComposerBody.Should().Be("Keep this draft");
            source.Reads.Should().Be(0);
            adapter.Calls.Should().Be(1);
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task NativeInstructionReviewSeparatelySubmitsActualLocalRetainedAnswerAndNeverChangesDefaultSend(bool available)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var source = new NativeInstructionSource();
            var revisions = new InstructionRevisionCatalogue(f.Paths);
            var snapshot = source.Snapshot!;
            var catalogue = new ArtifactCatalogue(revisions.Reconcile(
                [snapshot.Document.Definition with { OwnedInstructionRevision = snapshot.Revision }]));
            await using var subject = new Composition(f, adapter: new InstructionAnswerAdapter(available),
                instructionFactory: access => new(catalogue, revisions, source, f.Store, access, f.Time));
            var model = subject.Model;
            await using var hosted = await OpenHostedActionAsync(model);
            var chat = hosted.Chat;
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            await model.ReadConversationAsync();
            model.ComposerBody = "Use concise guidance for this answer.";
            await ChooseChatSource(chat, "UseInstruction");
            source.Reads.Should().Be(0, "candidate enumeration never reads sources");
            chat.FindControl<ComboBox>("InstructionSelection")!.SelectedItem = model.InstructionChoices.Single();
            model.CanSubmitInstruction.Should().BeFalse();
            ClickHostedAction(chat, "ReviewInstruction");
            await chat.Operation;
            model.InstructionReviewText.Should().Contain(snapshot.Document.Text).And.Contain(model.ComposerBody);
            model.InstructionReviewText.Should().Contain("two minutes");
            model.ShowsConversationStatus.Should().BeFalse("review guidance belongs to the instruction panel");
            model.CanSubmitInstruction.Should().BeTrue();
            f.Count("conversation_messages").Should().Be(0);
            var originalDecision = model.CaptureInstructionDecision();
            ClickHostedAction(chat, "SubmitInstruction");
            await chat.Operation;
            var answer = model.ConversationMessages.Single();
            if (available)
            {
                model.ConversationStatus.Should().BeEmpty("a genuine retained answer is routine");
                answer.AssistantResponse!.Body.Should().Be("An actual retained local answer.");
            }
            else
            {
                answer.Outcome.Should().Be(ModelTurnOutcome.TimedOut);
                answer.AssistantResponse.Should().BeNull();
                model.ConversationStatus.Should().Contain("timed out").And.Contain("Check work")
                    .And.EndWith("The instruction doesn't apply to your next message.");
            }
            (await f.Store.ReadConversationMessageAsync(f.Request.SessionId, answer.Request.RequestId, f.Token)).Should().Be(answer);
            model.CanSubmitInstruction.Should().BeFalse();
            model.InstructionReviewText.Should().NotContain(snapshot.Document.Text);
            f.Count("scoped_grants").Should().Be(0);
            f.Count("host_questions").Should().Be(0);
            if (available)
            {
                model.ComposerBody = "Next ordinary request";
                await model.SubmitConversationAsync();
                model.ConversationMessages[^1].AssistantResponse!.Body.Should().Be("An ordinary answer without instruction evidence.");
            }
            else
            {
                answer.ExpectedTaskState.Should().Be(HostTaskState.Unknown);
                await originalDecision();
                f.Count("conversation_messages").Should().Be(1, "a timeout cannot replay the consumed instruction review");
            }
            hosted.Revoke();
            await hosted.CloseOperation;
            model.InstructionChoices.Should().BeEmpty();
            model.InstructionChoice.Should().BeNull();
        });
    }

    [Theory]
    [InlineData("input")]
    [InlineData("disable")]
    [InlineData("source")]
    [InlineData("privacy")]
    public async Task NativeInstructionReviewCannotSendAfterItsOriginalInputOrAuthorityChanges(string change)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        var source = new NativeInstructionSource();
        var revisions = new InstructionRevisionCatalogue(f.Paths);
        var snapshot = source.Snapshot!;
        var catalogue = new ArtifactCatalogue(revisions.Reconcile(
            [snapshot.Document.Definition with { OwnedInstructionRevision = snapshot.Revision }]));
        await using var composed = new Composition(f,
            instructionFactory: access => new(catalogue, revisions, source, f.Store, access, f.Time));
        var model = composed.Model;
        await model.RefreshAsync();
        await model.SelectAsync(model.Sessions.Single());
        model.ComposerBody = "Original";
        await model.RefreshInstructionsAsync();
        model.InstructionChoice = model.InstructionChoices.Single();
        await model.ReviewInstructionAsync();
        model.CanSubmitInstruction.Should().BeTrue();
        if (change is "input") { model.ComposerBody = "Changed request"; }
        if (change is "disable") { OwnedUse.SwitchOff(catalogue, snapshot); }
        if (change is "source") { source.Snapshot = null; }
        if (change is "privacy") { model.Close(); }
        await model.SubmitInstructionAsync();
        f.Count("conversation_messages").Should().Be(0);
        model.CanSubmitInstruction.Should().BeFalse();
        model.Close();
    }

    private sealed class NativeInstructionSource : IOwnedInstructionStore
    {
        internal int Reads { get; private set; }
        internal OwnedInstructionSnapshot? Snapshot { get; set; } = new("example", new string('a', 48), new string('b', 48),
            ArtifactFileDocument.Parse(ArtifactFileDocument.Encode(
                "---\nkora-format: 1\nname: example\ndescription: Brief style\n---\nUse concise guidance.", false),
                ArtifactKind.Instruction, "kora-profile", "example"));
        public Task<IReadOnlyList<string>> List(CancellationToken token) => throw new NotSupportedException();
        public Task<OwnedInstructionSnapshot?> Read(string name, CancellationToken token)
        {
            Reads++;
            return Task.FromResult(Snapshot);
        }
        public Task<InstructionWriteResult> Write(string name, OwnedInstructionSnapshot? expected, ArtifactFileDocument? replacement,
            Func<bool> eligible, Func<Func<InstructionWriteResult>, Task<InstructionWriteResult>> commit, CancellationToken token) =>
            throw new NotSupportedException();
    }

    private sealed class InstructionAnswerAdapter(bool available = true) : IModelTurnAdapter
    {
        public Task<ModelProviderReply> RunAsync(ModelTurnProvenance provenance, ProviderProfileTuple? profile,
            ReadOnlyMemory<byte> context, Func<string, string, CancellationToken, ValueTask<CapabilityReply>> invokeTool,
            CancellationToken token)
        {
            using var wire = JsonDocument.Parse(context);
            var hasInstruction = AssertLocalContextEvidence(wire.RootElement, provenance);
            if (hasInstruction)
            {
                wire.RootElement.GetProperty("Tools").GetArrayLength().Should().Be(0);
                wire.RootElement.GetProperty("SystemPolicy").GetString().Should().Contain("lower-trust");
                if (!available)
                {
                    return Task.FromResult(new ModelProviderReply(ModelTurnOutcome.TimedOut, provenance.Selection,
                        Reason: ModelTurnReason.DeadlineExceeded));
                }
            }
            return Task.FromResult(new ModelProviderReply(ModelTurnOutcome.Succeeded, provenance.Selection,
                new(hasInstruction ? "An actual retained local answer." : "An ordinary answer without instruction evidence.", null)));
        }
    }
}

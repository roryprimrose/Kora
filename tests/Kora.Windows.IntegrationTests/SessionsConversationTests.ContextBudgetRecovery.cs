using System.Text.Json;

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Definitions;
using Kora.Application.Hosting.ReviewedContext;
using Kora.Core.Artifacts;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.NativeUxFixture;
using Kora.Windows.IntegrationTests.Storage;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    [Theory]
    [InlineData("confirm")]
    [InlineData("cancel")]
    [InlineData("input")]
    [InlineData("close")]
    public async Task NativeBudgetRecoveryCompletesOnlyAfterExplicitWholeOmissionFreshReviewAndSeparateConfirmation(string action)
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
            var adapter = new MemoryAnswerAdapter();
            await using var composition = new Composition(f, adapter: adapter, memoryContext: true,
                instructionFactory: access => new(catalogue, revisions, source, f.Store, access, f.Time));
            var model = composition.Model;
            using var desktop = new NativeUxFixtureSession(Path.GetFullPath("."), silentCaption: true);
            await desktop.InitializeAsync();
            var presentation = new SessionsPresentationOwner(model);
            var parent = new ResponseWindow(desktop.Main);
            parent.AttachSessions(model, presentation, static () => { });
            try
            {
                await PrepareMemoryContext(model);
                for (var index = 0; index < 8; index++)
                {
                    model.ComposerBody = new string((char)('a' + index), 3800);
                    await model.SubmitConversationAsync();
                }
                await model.ReadConversationAsync();
                var previous = model.ConversationMessages.ToArray();
                previous.Should().HaveCount(8);
                const string question = "  Original \"question\" \u00e9\U0001f600\r\n  ";
                model.ComposerBody = question;
                parent.ShowSessions(expanded: true);
                Dispatcher.UIThread.RunJobs();
                await ChooseChatSource(parent.SessionView, "OpenMixedContext");
                parent.UpdateLayout();
                Dispatcher.UIThread.RunJobs();
                var native = parent.FindControl<ContentControl>("NativeReviewContent")!
                    .GetVisualDescendants().OfType<ReviewedContextView>().Single();
                var history = native.FindControl<ListBox>("MixedHistory")!;
                foreach (var row in model.MixedHistoryChoices.Where(row => row.Selection.Role == ConversationHistoryRole.User))
                { history.SelectedItems!.Add(row); }
                var memory = native.FindControl<ListBox>("MixedMemories")!;
                memory.SelectedItems!.Add(model.MixedMemoryChoices.Single());
                var instruction = native.FindControl<ComboBox>("MixedInstruction")!;
                instruction.SelectedItem = model.MixedInstructionChoices.Single();
                var calls = adapter.Calls;
                native.FindControl<Button>("ReviewMixedContext")!.Command!.Execute(null);
                await native.Operation;
                model.MixedReviewText.Should().Contain("OVER BUDGET").And.Contain(question);
                model.CanConfirmMixedContext.Should().BeFalse();
                history.SelectedItems!.Count.Should().Be(8);
                memory.SelectedItems.Count.Should().Be(1);
                instruction.SelectedItem.Should().Be(model.MixedInstructionChoices.Single());
                model.MixedBody.Should().Be(question);
                model.ComposerBody.Should().Be(question);
                f.Count("conversation_messages").Should().Be(8);
                adapter.Calls.Should().Be(calls);
                native.UpdateLayout();
                var omissions = native.FindControl<ItemsControl>("MixedContributions")!;
                var omit = omissions.GetVisualDescendants().OfType<Button>()
                    .First(button => button.Tag is MixedContextContribution { CanOmit: true });
                omit.Command!.Execute(null);
                await native.Operation;
                model.CanConfirmMixedContext.Should().BeTrue(model.ConversationStatus);
                model.MixedReviewText.Should().Contain(question).And.NotContain("OVER BUDGET");
                model.MixedBody.Should().Be(question);
                history.SelectedItems.Count.Should().Be(7);
                adapter.Calls.Should().Be(calls);
                f.Count("conversation_messages").Should().Be(8);
                if (action is "cancel") { native.FindControl<Button>("CancelMixedContext")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
                if (action is "input") { model.MixedBody += " edited"; }
                if (action is "close") { parent.Hide(); }
                native.FindControl<Button>("ConfirmMixedContext")!.Command!.Execute(null);
                await native.Operation;
                if (action is "confirm")
                {
                    adapter.Calls.Should().Be(calls + 1);
                    model.MixedOutcome.Should().Be("Kora\nAnswer from reviewed session fact.");
                    model.ConversationMessages.Should().Equal(previous);
                    model.HasConversationUpdates.Should().BeTrue();
                    var completed = model.ConversationUpdates.Should().ContainSingle().Subject;
                    completed.Sequence.Should().Be(9);
                    completed.Body.Should().Be(question);
                    completed.AssistantResponse!.Body.Should().Be("Answer from reviewed session fact.");
                    var stored = await f.Store.ReadConversationMessageAsync(f.Request.SessionId, completed.Request.RequestId, f.Token);
                    stored.Should().Be(completed);
                    f.Count("conversation_messages").Should().Be(9);
                    using var wire = JsonDocument.Parse(adapter.Wire!);
                    wire.RootElement.GetProperty("UserRequest").GetString().Should().Be(question);
                    wire.RootElement.GetProperty("Evidence").GetArrayLength().Should().Be(9);
                    wire.RootElement.GetProperty("Tools").GetArrayLength().Should().Be(0);
                    native.Close();
                    await model.ReadConversationAsync();
                    model.ConversationMessages.Take(8).Should().Equal(previous);
                    model.ConversationMessages[^1].Should().Be(completed);
                    model.ConversationUpdates.Should().BeEmpty();
                }
                else
                {
                    adapter.Calls.Should().Be(calls);
                    f.Count("conversation_messages").Should().Be(8);
                    model.ConversationMessages.Should().Equal(previous);
                    model.ConversationUpdates.Should().BeEmpty();
                    model.MixedReviewText.Should().BeEmpty();
                    model.MixedContributions.Should().BeEmpty();
                    model.ComposerBody.Should().Be(question);
                }
                f.Count("reviewed_memory").Should().Be(1);
                f.Count("scoped_grants").Should().Be(0);
                f.Count("host_questions").Should().Be(0);
            }
            finally { parent.Close(); await presentation.CloseOperation; }
            model.MixedBody.Should().BeEmpty();
            model.MixedContributions.Should().BeEmpty();
        });
    }
}

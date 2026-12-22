using System.Text.Json;
using Avalonia.Controls;
using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Core.Commands;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Memory;
using Kora.Core.Providers;
using Kora.Core.Storage;
using Kora.Windows.IntegrationTests.Storage;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task NativeProfileMemoryCompletesCrossConversationExplicitReviewAndOneShotLocalAnswer(bool qualified)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            new LocalProviderProfilePreferences(f.Paths).Save(new(ProviderService.Local, [HandoffCatalogue.Local]));
            var adapter = qualified ? new MemoryAnswerAdapter() : null;
            await using var composition = new Composition(f, adapter: adapter, memoryContext: true,
                localRequestCatalogue: new HandoffCatalogue(f));
            var model = composition.Model;
            await using var hosted = new HostedMemoryFixture();
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                await hosted.OpenMemoryChatAsync(model);
                var editor = await hosted.OpenSavedMemoryPanelAsync(account: true);
                await ProposeAccountMemoryAsync(hosted, editor, MemoryContentClass.ResponsePreference, "Prefer short explicit examples");
                var proposed = model.MemoryRecords.Single();
                proposed.Scope.Kind.Should().Be(MemoryScopeKind.DeviceProfile);
                proposed.Review.Should().Be(MemoryReviewState.Proposed);
                await hosted.ClickHostedMemoryAsync(editor, "ReadMemory", proposed);
                model.MemoryDetail.Should().Contain("Prefer short explicit examples").And.Contain("DeviceProfile");
                await hosted.PressHostedMemoryAsync(editor, "AcceptAccountMemory");
                model.MemoryRecords.Single().Review.Should().Be(MemoryReviewState.Reviewed);
                f.Count("reviewed_memory").Should().Be(0);
                await hosted.PressHostedMemoryAsync(editor, "SaveAccountMemory");
                model.MemoryRecords.Single().Retention.Should().Be(MemoryRetentionState.Enabled);
                f.Count("reviewed_memory").Should().Be(1);
                (adapter?.Calls ?? 0).Should().Be(0);
                await hosted.ClickHostedMemoryAsync(editor, "CloseMemories");
                var original = model.SelectedSessionRecord!.Authority;
                var later = await composition.Workspace.CreateAsync(new SessionName("Later conversation"), RequestOrigin.LocalUi, f.Token);
                await composition.Workspace.ChangeLifecycleAsync(original.SessionId, original.Generation, false, RequestOrigin.LocalUi, f.Token);
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single(row => row.Authority.SessionId == later.Authority.SessionId));
                await model.ReadConversationAsync();
                var panel = await hosted.OpenSavedMemoryPanelAsync(account: true);
                panel.FindControl<TextBlock>("MemoryScope")!.Text.Should().Contain("this Windows account");
                var memory = model.MemoryRecords.Single();
                memory.Id.Should().Be(proposed.Id);
                model.SelectedMemory.Should().BeNull();
                model.InspectedMemoryText.Should().BeEmpty();
                await hosted.OpenSavedMemoryAnswerReviewAsync(panel, memory, "Explain the approved preference.");
                model.CanConfirmMemoryContext.Should().BeTrue(model.ConversationStatus);
                model.MemoryContextDetail.Should().Contain("Prefer short explicit examples")
                    .And.Contain("ResponsePreference").And.Contain("DeviceProfile");
                panel.FindControl<TextBlock>("ReviewText")!.Text.Should().Contain("this Windows account")
                    .And.Contain("Prefer short explicit examples").And.Contain("Explain the approved preference.");
                (adapter?.Calls ?? 0).Should().Be(0);
                f.Count("conversation_messages").Should().Be(0);
                var confirmation = model.CaptureChatMemoryAnswer();
                await hosted.ClickHostedMemoryAsync(panel, "ConfirmQuestion");
                var retained = (await f.Store.ReadConversationPageAsync(later.Authority.SessionId, null, 25, f.Token)).Messages.Single();
                retained.Body.Should().Be("Explain the approved preference.");
                if (qualified)
                {
                    retained.SubmittedContext!.ProfileMemorySources.Should().ContainSingle()
                        .Which.Should().Be(new Kora.Core.Conversation.SubmittedProfileMemorySource(
                            new(memory.Id), new(memory.Revision), new(memory.Scope.Identity)));
                }
                else { retained.SubmittedContext.Should().BeNull("no adapter handoff occurred"); }
                retained.AssistantResponse?.Body.Should().Be(qualified ? "Answer from reviewed session fact." : null);
                if (!qualified) { retained.Outcome.Should().Be(ModelTurnOutcome.Unavailable); }
                model.MemoryContextOutcome.Should().Be(qualified ? "Kora\nAnswer from reviewed session fact."
                    : "Kora didn't answer (" + retained.Outcome + ", " + retained.Reason + ").");
                await confirmation();
                f.Count("conversation_messages").Should().Be(1);
                if (adapter is not null)
                {
                    adapter.Calls.Should().Be(1);
                    using var wire = JsonDocument.Parse(adapter.Wire!);
                    wire.RootElement.GetProperty("Evidence").GetArrayLength().Should().Be(1);
                    wire.RootElement.GetProperty("Tools").GetArrayLength().Should().Be(0);
                }
                await hosted.ClickHostedMemoryAsync(panel, "SessionMemories");
                panel.FindControl<TextBlock>("MemoryScope")!.Text.Should().Contain("this conversation");
                model.MemoryRecords.Should().BeEmpty();
                f.Count("reviewed_memory").Should().Be(1);
                (await f.Tasks.ReadIncompleteAsync(100, f.Token)).Should().BeEmpty();
            }
            finally { model.Close(); }
        });
    }

    [Fact]
    public async Task AccountMemoryReplacementWarnsBeforeRedactionAndNeedsFreshReviewAndSave()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            await using var composition = new Composition(f, memoryContext: true);
            var model = composition.Model;
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            await using var hosted = new HostedMemoryFixture();
            await hosted.OpenMemoryChatAsync(model);
            var panel = await hosted.OpenSavedMemoryPanelAsync(account: true);
            const string original = "Use short headings";
            const string replacement = "Use descriptive headings";
            await ProposeAccountMemoryAsync(hosted, panel, MemoryContentClass.ResponsePreference, original);
            await hosted.ClickHostedMemoryAsync(panel, "RejectAccountMemory");
            model.CanSaveAccountMemory.Should().BeFalse();
            f.Count("reviewed_memory").Should().Be(0);

            await ProposeAccountMemoryAsync(hosted, panel, MemoryContentClass.ResponsePreference, original);
            await hosted.ClickHostedMemoryAsync(panel, "AcceptAccountMemory");
            await hosted.ClickHostedMemoryAsync(panel, "SaveAccountMemory");
            var saved = model.MemoryRecords.Single(item => item.Retention == MemoryRetentionState.Enabled);
            await hosted.ClickHostedMemoryAsync(panel, "ReadMemory", saved);
            await hosted.ClickHostedMemoryAsync(panel, "DisableMemory");
            var disabled = model.MemoryRecords.Single(item => item.Id == saved.Id);
            disabled.Retention.Should().Be(MemoryRetentionState.Disabled);
            await hosted.ClickHostedMemoryAsync(panel, "ReadMemory", disabled);
            await hosted.PressHostedMemoryAsync(panel, "EditAccountMemory");
            var warning = panel.FindControl<TextBlock>("AccountEditWarning")!;
            warning.IsEffectivelyVisible.Should().BeTrue();
            warning.Text.Should().Contain("removes the old value immediately");
            var draft = panel.FindControl<TextBox>("AccountMemoryValue")!;
            draft.Text.Should().Be(original);
            draft.Text = new string('x', MemoryPolicy.MaximumValueCharacters + 1);
            panel.FindControl<Button>("ReplaceAccountMemory")!.IsEffectivelyEnabled.Should().BeFalse();
            await hosted.ClickHostedMemoryAsync(panel, "CancelAccountDraft");
            model.MemoryRecords.Should().Contain(disabled);
            StoredPayload().Should().Contain(original);
            await hosted.ClickHostedMemoryAsync(panel, "ReadMemory", disabled);
            await hosted.ClickHostedMemoryAsync(panel, "EditAccountMemory");
            draft.Text = replacement;
            panel.FindControl<ComboBox>("AccountMemoryCategory")!.SelectedItem = MemoryContentClass.WorkflowPreference;
            await hosted.ClickHostedMemoryAsync(panel, "ReplaceAccountMemory");
            model.CanSaveAccountMemory.Should().BeFalse();
            StoredPayload().Should().NotContain(original).And.NotContain(replacement);
            var reader = panel.FindControl<TextBox>("MemoryValue")!;
            reader.Text.Should().Contain(replacement).And.Contain("WorkflowPreference").And.NotContain(original);
            await hosted.ClickHostedMemoryAsync(panel, "AcceptAccountMemory");
            var oldSave = model.CaptureAccountAction(MemoryCommandOperation.Admit, false, static () => true);
            await hosted.ClickHostedMemoryAsync(panel, "EditAccountMemory");
            await oldSave();
            model.MemoryRecords.Single(item => item.Id == saved.Id).Retention.Should().Be(MemoryRetentionState.Pending);
            await hosted.ClickHostedMemoryAsync(panel, "ReplaceAccountMemory");
            await hosted.ClickHostedMemoryAsync(panel, "AcceptAccountMemory");
            await hosted.ClickHostedMemoryAsync(panel, "SaveAccountMemory");
            var updated = model.MemoryRecords.Single(item => item.Id == saved.Id);
            updated.Revision.Should().BeGreaterThan(disabled.Revision);
            updated.CreatedAt.Should().Be(saved.CreatedAt);
            updated.Retention.Should().Be(MemoryRetentionState.Enabled);
            await hosted.ClickHostedMemoryAsync(panel, "ReadMemory", updated);
            reader.Text.Should().Contain(replacement).And.NotContain(original);
            f.Count("reviewed_memory").Should().Be(1);
            f.Count("conversation_messages").Should().Be(0);

            string StoredPayload()
            {
                using var connection = f.OpenRaw();
                using var command = connection.CreateCommand();
                command.CommandText = "SELECT payload FROM reviewed_memory WHERE memory_id=$id;";
                command.Parameters.AddWithValue("$id", saved.Id.ToString("D"));
                return (string)(command.ExecuteScalar() ?? throw new InvalidDataException("Account memory missing."));
            }
        });
    }

    private static async Task ProposeAccountMemoryAsync(HostedMemoryFixture hosted, ChatMemoryView panel,
        MemoryContentClass category, string value)
    {
        await hosted.ClickHostedMemoryAsync(panel, "AddAccountMemory");
        var picker = panel.FindControl<ComboBox>("AccountMemoryCategory")!;
        picker.SelectedItem.Should().BeNull("each new account memory needs its own category");
        picker.SelectedItem = category;
        panel.FindControl<TextBox>("AccountMemoryValue")!.Text = value;
        await hosted.PressHostedMemoryAsync(panel, "ProposeAccountMemory");
        var reader = panel.FindControl<TextBox>("MemoryValue")!;
        reader.IsFocused.Should().BeTrue("the complete review, not an approval button, receives focus");
        reader.Text.Should().Contain("This Windows account").And.Contain(category.ToString()).And.Contain(value);
        panel.FindControl<Button>("SaveAccountMemory")!.IsEffectivelyVisible.Should().BeFalse();
    }
}

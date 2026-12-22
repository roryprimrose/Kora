using System.Text.Json;

using Avalonia.Controls;
using AwesomeAssertions;
using Kora.Application.Memory;
using Kora.Core.Commands;
using Kora.Core.Hosting;
using Kora.Core.Memory;
using Kora.Windows.IntegrationTests.Audio;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsMemoryFilterTests
{
    [WindowsFact]
    public async Task NativeForgetReviewListsCompleteMixedSubsetAndSeparateConfirmationRemovesOnlyTheirBodies()
    {
        await using var f = await Fixture.Create();
        var first = await f.CreateMemory("enabled");
        var second = await f.CreateMemory("disabled");
        var unselected = await f.CreateMemory("enabled");
        await f.Model.ListMemoriesAsync();
        var selected = f.Model.MemoryRecords.Where(row => row.Id == first.Id || row.Id == second.Id).ToArray();
        f.Model.MemoryBatchOperation = MemoryBatchOperation.Forget;
        f.Model.SelectMemoryBatch(selected);
        var calls = f.Store.Calls;
        f.Model.MemoryBatchConfirmLabel.Should().Be("Confirm sequential FORGET");
        f.Model.CanConfirmMemoryBatch.Should().BeFalse();
        f.Store.Calls.Should().Be(calls);
        await f.Model.ReviewMemoryBatchAsync();
        f.Model.MemoryBatchDetail.Should().Contain("Check these 2 memories before you forget them.")
            .And.Contain("private exact value").And.Contain("Decision").And.Contain("Irreversible")
            .And.Contain("physical or forensic").And.Contain("not atomic-all");
        foreach (var row in selected)
        {
            f.Model.MemoryBatchDetail.Should().Contain(row.Id.ToString("D"));
        }
        f.Model.MemoryBatchDetail.Should().NotContain(unselected.Id.ToString("D"));
        await f.Model.ConfirmMemoryBatchAsync();
        f.Model.MemoryRecords.Count(row => row.Retention == MemoryRetentionState.Forgotten).Should().Be(2);
        f.Model.MemoryRecords.Single(row => row.Id == unselected.Id).Retention.Should().Be(MemoryRetentionState.Enabled);
        f.Model.MemoryBatchDetail.Should().Contain("Forget results").And.Contain("Succeeded")
            .And.NotContain("private exact value");
        f.Model.MemoryDetail.Should().BeEmpty();
        f.Model.MemoryDraft.Should().BeEmpty();
        f.Model.CanConfirmMemoryBatch.Should().BeFalse();
        f.Model.MemoryBatchSelection.Should().BeEmpty();
        f.Logger.Messages.Should().NotContain(message => message.Contains("private exact value", StringComparison.Ordinal));
        var result = await f.Management.ExecuteAsync(new(MemoryCommandOperation.Inspect, f.Storage.Request.SessionId.Value,
            selected[0].Id, selected[0].Revision + 1), RequestOrigin.LocalUi, () => true, f.Storage.Token);
        result.Inspected!.Candidate.Should().BeNull();
        result.Inspected.Receipt.Should().BeNull();
    }

    [Theory]
    [InlineData("operation")]
    [InlineData("selection")]
    [InlineData("single")]
    [InlineData("filter")]
    [InlineData("draft")]
    [InlineData("classification")]
    [InlineData("cancel")]
    [InlineData("list")]
    [InlineData("privacy")]
    [InlineData("control")]
    [InlineData("close")]
    public async Task ForgetReceiptCannotSurviveAnySelectionEditOperationOrPrivateSourceBoundary(string boundary)
    {
        await using var f = await Fixture.Create();
        await f.CreateMemory("enabled");
        await f.Model.ListMemoriesAsync();
        var row = f.Model.MemoryRecords.Single();
        f.Model.MemoryBatchOperation = MemoryBatchOperation.Forget;
        f.Model.SelectMemoryBatch([row]);
        await f.Model.ReviewMemoryBatchAsync();
        var calls = f.Store.Calls;
        switch (boundary)
        {
            case "operation": f.Model.MemoryBatchOperation = MemoryBatchOperation.Disable; break;
            case "selection": f.Model.SelectMemoryBatch([row]); break;
            case "single": f.Model.SelectMemory(row); break;
            case "filter": f.Model.MemoryIdFilter = row.Id.ToString("D"); break;
            case "draft": f.Model.MemoryDraft = "new private draft"; break;
            case "classification": f.Model.MemoryClass = MemoryContentClass.WorkflowPreference; break;
            case "cancel": f.Model.CancelMemoryBatch(); f.Model.CancelMemoryBatch(); break;
            case "list": await f.Model.ListMemoriesAsync(); break;
            case "privacy": f.Access.CanControl = false; break;
            case "control": f.Access.ControlRevision++; break;
            case "close": f.Model.Close(); break;
        }
        if (boundary is not "list") { f.Store.Calls.Should().Be(calls); }
        f.Model.CanConfirmMemoryBatch.Should().BeFalse();
        f.Model.MemoryBatchDetail.Should().BeEmpty();
        f.Model.MemoryDetail.Should().NotContain("private exact value");
        if (boundary is "list")
        {
            f.Store.Calls.Should().BeGreaterThan(calls);
            using var listed = JsonDocument.Parse(f.Model.MemoryDetail);
            listed.RootElement.GetProperty("inspected").ValueKind.Should().Be(JsonValueKind.Null);
            var summaries = listed.RootElement.GetProperty("memories");
            summaries.GetArrayLength().Should().Be(1);
            summaries[0].GetProperty("id").GetGuid().Should().Be(row.Id);
            summaries[0].GetProperty("revision").GetInt64().Should().Be(row.Revision);
            f.Model.MemoryRecords.Single().Should().Be(row);
        }
        else { f.Model.MemoryDetail.Should().BeEmpty(); }
        f.Model.MemoryDraft.Should().Be(boundary is "draft" ? "new private draft" : string.Empty);
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("privacy")]
    [InlineData("control")]
    [InlineData("close")]
    public async Task ForgetStopsAfterFirstCommittedActionAndNeverPresentsRemovedOrPrivateContent(string boundary)
    {
        await using var f = await Fixture.Create();
        await f.CreateMemory("enabled");
        await f.CreateMemory("enabled");
        await f.Model.ListMemoriesAsync();
        f.Model.MemoryBatchOperation = MemoryBatchOperation.Forget;
        f.Model.SelectMemoryBatch(f.Model.MemoryRecords.ToArray());
        await f.Model.ReviewMemoryBatchAsync();
        f.Store.AfterTransaction = result =>
        {
            if (result.Record?.Retention != MemoryRetentionState.Forgotten) { return; }
            switch (boundary)
            {
                case "cancel": f.Model.CancelMemoryBatch(); f.Model.CancelMemoryBatch(); break;
                case "privacy": f.Access.CanControl = false; break;
                case "control": f.Access.ControlRevision++; break;
                case "close": f.Model.Close(); break;
            }
        };
        await f.Model.ConfirmMemoryBatchAsync();
        if (boundary is "cancel")
        {
            f.Model.MemoryRecords[0].Retention.Should().Be(MemoryRetentionState.Forgotten);
            f.Model.MemoryRecords[1].Retention.Should().Be(MemoryRetentionState.Enabled);
            f.Model.MemoryBatchDetail.Should().Contain("Succeeded").And.Contain("NotAttempted")
                .And.NotContain("private exact value");
        }
        else { f.Model.MemoryBatchDetail.Should().BeEmpty(); }
        f.Model.MemoryDetail.Should().BeEmpty();
        f.Model.MemoryDraft.Should().BeEmpty();
        f.Model.CanConfirmMemoryBatch.Should().BeFalse();
    }

    [WindowsFact]
    public async Task ReentrantConfirmDuringReviewNotificationRetiresTheReviewWithoutAForget()
    {
        await using var f = await Fixture.Create();
        await f.CreateMemory("enabled");
        await f.Model.ListMemoriesAsync();
        f.Model.MemoryBatchOperation = MemoryBatchOperation.Forget;
        f.Model.SelectMemoryBatch(f.Model.MemoryRecords.ToArray());
        f.Model.PropertyChanged += (_, args) =>
        {
            if (string.Equals(args.PropertyName, nameof(SessionsViewModel.MemoryBatchDetail), StringComparison.Ordinal)
                && f.Model.MemoryBatchDetail.Contains("before you forget them", StringComparison.Ordinal))
            {
                f.Model.ConfirmMemoryBatchAsync().IsCompletedSuccessfully.Should().BeTrue();
            }
        };
        await f.Model.ReviewMemoryBatchAsync();
        f.Model.CanConfirmMemoryBatch.Should().BeFalse();
        f.Model.MemoryBatchDetail.Should().BeEmpty();
        f.Model.MemoryRecords.Should().OnlyContain(row => row.Retention == MemoryRetentionState.Enabled);
    }

    [WindowsFact]
    public async Task NativeKeyboardAccessibleOperationChoiceBindsTruthfulForgetLabelsAndCancelClearsBodies()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = await Fixture.Create();
            var saved = await f.CreateMemory("enabled");
            var excluded = await f.CreateMemory("forgotten");
            await using (var hosted = new HostedMemoryFixture())
            {
                await hosted.OpenMemoryChatAsync(f.Model);
                var panel = await hosted.OpenSavedMemoryPanelAsync();
                await hosted.PressHostedMemoryAsync(panel, "SelectMemories");
                var choice = panel.FindControl<ComboBox>("MemoryBatchOperationChoice")!;
                var list = panel.FindControl<ListBox>("MemoryBatchRecords")!;
                var review = panel.FindControl<Button>("ReviewMemoryBatch")!;
                var confirm = panel.FindControl<Button>("ConfirmMemoryBatch")!;
                var detail = panel.FindControl<TextBox>("MemoryBatchDetail")!;
                list.Items.Cast<MemorySummary>().Should().ContainSingle().Which.Should().Be(saved);
                Avalonia.Automation.AutomationProperties.GetName(choice).Should().NotBeNullOrWhiteSpace();
                choice.Focus().Should().BeTrue();
                choice.SelectedItem = MemoryBatchOperation.Forget;
                list.SelectedIndex = 0;
                review.Content.Should().BeOfType<string>().Which.Should().ContainEquivalentOf("review");
                confirm.Content.Should().Be("Forget selected memories");
                confirm.IsEnabled.Should().BeFalse();
                await hosted.PressHostedMemoryAsync(panel, "ReviewMemoryBatch");
                detail.IsFocused.Should().BeTrue();
                detail.Text.Should().Contain("private exact value").And.ContainEquivalentOf("forget").And.Contain("1")
                    .And.NotContain(saved.Id.ToString("D")).And.NotContain(excluded.Id.ToString("D"));
                f.Model.MemoryBatchDetail.Should().Contain("Irreversible").And.Contain(saved.Id.ToString("D"))
                    .And.NotContain(excluded.Id.ToString("D"));
                confirm.IsEnabled.Should().BeTrue();
                await hosted.PressHostedMemoryAsync(panel, "CancelMemoryBatch");
                detail.Text.Should().BeNullOrEmpty();
                confirm.IsEnabled.Should().BeFalse();
                list.SelectedItems!.Count.Should().Be(0);
                f.Model.MemoryRecords.Single(row => row.Id == saved.Id).Should().Be(saved);
            }
        });
    }
}

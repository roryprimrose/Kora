using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using AwesomeAssertions;
using Kora.Core.Memory;
using Kora.Windows.IntegrationTests.Audio;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsMemoryFilterTests
{
    [WindowsFact]
    public async Task BatchReviewShowsCompleteExactSubsetAndCountBeforeSeparateOneShotDisable()
    {
        await using var f = await Fixture.Create();
        for (var index = 0; index < 3; index++) { await f.CreateMemory("enabled"); }
        await f.Model.ListMemoriesAsync();
        var selection = f.Model.MemoryRecords.Take(2).ToArray();
        var calls = f.Store.Calls;
        f.Model.SelectMemoryBatch(selection);
        f.Store.Calls.Should().Be(calls);
        f.Model.CanConfirmMemoryBatch.Should().BeFalse();
        await f.Model.ReviewMemoryBatchAsync();
        f.Model.CanConfirmMemoryBatch.Should().BeTrue();
        f.Model.MemoryBatchDetail.Should().Contain("Check these 2 memories before you disable them.").And.Contain("private exact value")
            .And.Contain("Decision").And.Contain("not atomic-all").And.Contain("cannot be rolled back");
        foreach (var row in selection)
        {
            f.Model.MemoryBatchDetail.Should().Contain(row.Id.ToString("D"));
        }
        f.Model.MemoryBatchDetail.Should().NotContain(f.Model.MemoryRecords[2].Id.ToString("D"));
        f.Model.MemoryRecords.Should().OnlyContain(row => row.Retention == MemoryRetentionState.Enabled);
        await f.Model.ConfirmMemoryBatchAsync();
        f.Model.MemoryRecords.Count(row => row.Retention == MemoryRetentionState.Disabled).Should().Be(2);
        f.Model.MemoryRecords.Count(row => row.Retention == MemoryRetentionState.Enabled).Should().Be(1);
        f.Model.CanConfirmMemoryBatch.Should().BeFalse();
        f.Model.MemoryBatchSelection.Should().BeEmpty();
        f.Model.MemoryBatchDetail.Should().Contain("Succeeded").And.NotContain("private exact value");
        f.Logger.Messages.Should().NotContain(message => message.Contains("private exact value", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("selection")]
    [InlineData("single")]
    [InlineData("filter")]
    [InlineData("draft")]
    [InlineData("classification")]
    [InlineData("cancel")]
    [InlineData("control")]
    [InlineData("close")]
    public async Task BatchReceiptRetiresOnEveryMemoryEditAndPrivatePresentationBoundary(string boundary)
    {
        await using var f = await Fixture.Create();
        await f.CreateMemory("enabled");
        await f.Model.ListMemoriesAsync();
        var row = f.Model.MemoryRecords.Single();
        f.Model.SelectMemoryBatch([row]);
        await f.Model.ReviewMemoryBatchAsync();
        f.Model.CanConfirmMemoryBatch.Should().BeTrue();
        var calls = f.Store.Calls;
        switch (boundary)
        {
            case "selection": f.Model.SelectMemoryBatch([row]); break;
            case "single": f.Model.SelectMemory(row); break;
            case "filter": f.Model.MemoryIdFilter = row.Id.ToString("D"); break;
            case "draft": f.Model.MemoryDraft = "edited proposal"; break;
            case "classification": f.Model.MemoryClass = MemoryContentClass.WorkflowPreference; break;
            case "cancel": f.Model.CancelMemoryBatch(); break;
            case "control": f.Access.ControlRevision++; break;
            case "close": f.Model.Close(); break;
        }
        f.Store.Calls.Should().Be(calls);
        f.Model.CanConfirmMemoryBatch.Should().BeFalse();
        f.Model.MemoryBatchDetail.Should().BeEmpty();
        f.Model.CanDisableMemory.Should().BeFalse();
    }

    [WindowsFact]
    public async Task CancelDuringPostCommitPreservesSucceededAndNeverAttemptsTheNextRecord()
    {
        await using var f = await Fixture.Create();
        await f.CreateMemory("enabled");
        await f.CreateMemory("enabled");
        await f.Model.ListMemoriesAsync();
        var selection = f.Model.MemoryRecords.ToArray();
        f.Model.SelectMemoryBatch(selection);
        await f.Model.ReviewMemoryBatchAsync();
        f.Store.AfterTransaction = result =>
        {
            if (result.Record?.Retention == MemoryRetentionState.Disabled) { f.Model.CancelMemoryBatch(); }
        };
        await f.Model.ConfirmMemoryBatchAsync();
        f.Model.MemoryBatchDetail.Should().Contain(selection[0].Id + " reviewed revision")
            .And.Contain("Succeeded").And.Contain("NotAttempted").And.NotContain("private exact value");
        f.Model.MemoryRecords[0].Retention.Should().Be(MemoryRetentionState.Disabled);
        f.Model.MemoryRecords[1].Retention.Should().Be(MemoryRetentionState.Enabled);
    }

    [WindowsFact]
    public async Task NativeBatchControlsSupportKeyboardSubsetReviewCancelAndDirectResults()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = await Fixture.Create();
            for (var index = 0; index < 3; index++) { await f.CreateMemory("enabled"); }
            await using (var hosted = new HostedMemoryFixture())
            {
                await hosted.OpenMemoryChatAsync(f.Model);
                var panel = await hosted.OpenSavedMemoryPanelAsync();
                await hosted.PressHostedMemoryAsync(panel, "SelectMemories");
                panel = hosted.CurrentMemoryPanel();
                var window = hosted.Shell;
                var list = panel.FindControl<ListBox>("MemoryBatchRecords")!;
                var review = panel.FindControl<Button>("ReviewMemoryBatch")!;
                var confirm = panel.FindControl<Button>("ConfirmMemoryBatch")!;
                var cancel = panel.FindControl<Button>("CancelMemoryBatch")!;
                var detail = panel.FindControl<TextBox>("MemoryBatchDetail")!;
                list.SelectionMode.Should().Be(SelectionMode.Multiple | SelectionMode.Toggle, "Space toggles each memory without clearing others");
                f.Model.MemoryBatchSelection.Should().BeEmpty();
                detail.IsReadOnly.Should().BeTrue();
                detail.IsUndoEnabled.Should().BeFalse();
                detail.AcceptsReturn.Should().BeTrue();
                var names = new Control[] { list, review, confirm, cancel, detail }
                    .Select(control => Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(control)!.GetName())
                    .ToArray();
                names.Should().OnlyHaveUniqueItems("each batch control needs its own accessible name");
                names.Should().AllSatisfy(name => name.Should().ContainEquivalentOf("memor",
                    "a screen reader must hear which memory action or result each control is for"));
                names[0].Should().Be("Memories in this conversation. Use Space to select each one.");
                names[1].Should().Be("Review selected memories in this conversation");
                names[3].Should().Be("Cancel changes to selected memories");
                names[4].Should().Be("Selected memories and categories or individual results");
                var calls = f.Store.Calls;
                list.SelectedIndex = 0;
                list.BringIntoView();
                window.UpdateLayout();
                var first = (ListBoxItem)list.ContainerFromIndex(0)!;
                first.Focus().Should().BeTrue();
                window.KeyPress(Key.Down, RawInputModifiers.Shift, PhysicalKey.ArrowDown, null);
                list.SelectedItems!.Count.Should().Be(2);
                f.Model.MemoryBatchSelection.Should().HaveCount(2);
                f.Store.Calls.Should().Be(calls);
                confirm.IsEnabled.Should().BeFalse();
                var selected = f.Model.MemoryBatchSelection.ToArray();
                await hosted.PressHostedMemoryAsync(panel, "ReviewMemoryBatch");
                confirm.Content.Should().Be("Turn off selected memories");
                Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(confirm)!.GetName().Should().Be("Turn off selected memories (2)");
                detail.IsFocused.Should().BeTrue();
                detail.Text.Should().StartWith("Turn off selected memories (2) in this conversation?").And.Contain("private exact value").And.Contain("Decision");
                foreach (var row in selected)
                {
                    f.Model.MemoryBatchDetail.Should().Contain(row.Id.ToString("D"));
                    detail.Text.Should().NotContain(row.Id.ToString("D")).And.NotContain(row.Scope.Identity.ToString("D"));
                }
                confirm.IsEnabled.Should().BeTrue();
                f.Model.MemoryRecords.Should().OnlyContain(row => row.Retention == MemoryRetentionState.Enabled);
                window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
                hosted.LayoutMemoryShell();
                confirm.IsEnabled.Should().BeFalse();
                detail.Text.Should().BeNullOrEmpty();
                list.IsEffectivelyVisible.Should().BeFalse();
                list.SelectedItems!.Count.Should().Be(0);
                await hosted.PressHostedMemoryAsync(panel, "SelectMemories");
                list.SelectedIndex = 1;
                var exact = f.Model.MemoryBatchSelection.Single();
                await hosted.PressHostedMemoryAsync(panel, "ReviewMemoryBatch");
                await hosted.PressHostedMemoryAsync(panel, "ConfirmMemoryBatch");
                detail.Text.Should().ContainEquivalentOf("turned off").And.NotContain("private exact value")
                    .And.NotContain(exact.Id.ToString("D"));
                f.Model.MemoryBatchDetail.Should().Contain("Succeeded").And.Contain(exact.Id.ToString("D"));
                f.Model.MemoryRecords.Should().ContainSingle(row => row.Retention == MemoryRetentionState.Disabled)
                    .Which.Id.Should().Be(exact.Id);
                confirm.IsEnabled.Should().BeFalse();
            }
        });
    }
}

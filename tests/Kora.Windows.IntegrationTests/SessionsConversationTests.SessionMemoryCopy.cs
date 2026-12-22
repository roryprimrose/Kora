using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Automation;
using System.Collections.Immutable;
using AwesomeAssertions;
using Kora.Core.Commands;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Memory;
using Kora.Core.Memory.DeviceProfile;
using Kora.Windows.IntegrationTests.Storage;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    [Fact]
    public async Task NativeSessionMemoryCopyCompletesActualButtonsFreshReviewRestartInspectAndSeparateLaterLocalUse()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            MemoryRecord original;
            Guid copyId;
            await using (var composition = new Composition(f, memoryContext: true))
            {
                var model = composition.Model;
                await using var hosted = new HostedMemoryFixture();
                try
                {
                    await model.RefreshAsync();
                    await model.SelectAsync(model.Sessions.Single());
                    await model.ReadConversationAsync();
                    model.MemoryClass = MemoryContentClass.ResponsePreference;
                    model.MemoryDraft = "Prefer explicit examples";
                    await model.ProposeMemoryAsync();
                    model.SelectMemory(model.MemoryRecords.Single());
                    await model.InspectMemoryAsync();
                    await model.ReviewMemoryAsync(true);
                    await model.AdmitMemoryAsync();
                    await hosted.OpenMemoryChatAsync(model);
                    var panel = await hosted.OpenSavedMemoryPanelAsync();
                    var source = model.MemoryRecords.Single();
                    original = (await composition.Memories.ExecuteAsync(new(MemoryCommandOperation.Inspect,
                        f.Request.SessionId.Value, source.Id, source.Revision), RequestOrigin.LocalUi, () => true, f.Token)).Inspected!;
                    await hosted.PressHostedMemoryAsync(panel, "ReadMemory", source);
                    var review = panel.FindControl<TextBox>("SessionMemoryCopyReview")!;
                    async Task Click(string name)
                    {
                        await hosted.PressHostedMemoryAsync(panel, name);
                        if (!string.Equals(name, "AdmitSessionMemoryCopy", StringComparison.Ordinal))
                        {
                            review.IsFocused.Should().BeTrue("each fresh complete review must receive keyboard focus, not a decision button");
                            review.IsReadOnly.Should().BeTrue();
                            AutomationProperties.GetName(review).Should().NotBeNullOrWhiteSpace();
                            review.Text.Should().Contain("Prefer explicit examples").And.NotContain(source.Id.ToString("D"))
                                .And.NotContain(source.Scope.Identity.ToString("D"));
                            review.CaretIndex.Should().Be(0);
                        }
                    }
                    await Click("KeepSessionMemory");
                    review.Text.Should().ContainEquivalentOf("Windows account").And.ContainEquivalentOf("separate");
                    model.SessionMemoryCopyDescription.Should().Contain("Prefer explicit examples").And.Contain("independent lifetime")
                        .And.Contain("does NOT delete").And.Contain("ResponsePreference");
                    model.SessionMemoryCopyClass.Should().BeNull("classification must not be inherited");
                    model.CanProposeSessionMemoryCopy.Should().BeFalse();
                    panel.FindControl<ComboBox>("SessionMemoryCopyClass")!.SelectedItem = MemoryContentClass.WorkflowPreference;
                    await Click("ProposeSessionMemoryCopy");
                    model.SessionMemoryCopyDescription.Should().Contain("WorkflowPreference").And.Contain("DeviceProfile")
                        .And.Contain("Proposed").And.Contain("CopiedFromSession");
                    model.CanAdmitSessionMemoryCopy.Should().BeFalse();
                    f.Count("reviewed_memory").Should().Be(1);
                    await Click("AcceptSessionMemoryCopy");
                    f.Count("reviewed_memory").Should().Be(1);
                    await Click("AdmitSessionMemoryCopy");
                    var outcome = panel.FindControl<TextBox>("SessionMemoryCopyStatus")!;
                    outcome.IsFocused.Should().BeTrue("save completion must be readable without searching another part of the window");
                    outcome.Text.Should().Be(model.ConversationStatus);
                    model.ConversationStatus.Should().BeEmpty("saving the device copy is routine");
                    model.SessionMemoryCopyDescription.Should().BeEmpty();
                    f.Count("reviewed_memory").Should().Be(2);
                    var unchanged = (await composition.Memories.ExecuteAsync(new(MemoryCommandOperation.Inspect,
                        f.Request.SessionId.Value, source.Id, source.Revision), RequestOrigin.LocalUi, () => true, f.Token)).Inspected;
                    unchanged.Should().Be(original);
                    await hosted.ClickHostedMemoryAsync(panel, "AccountMemories");
                    var copy = model.MemoryRecords.Single();
                    copyId = copy.Id;
                    copy.Id.Should().NotBe(source.Id);
                    await hosted.ClickHostedMemoryAsync(panel, "ReadMemory", copy);
                    model.InspectedMemoryText.Should().Be("Prefer explicit examples");
                    model.MemoryDetail.Should().Contain("WorkflowPreference").And.Contain("copiedFromSession");
                    f.Count("conversation_messages").Should().Be(0);
                    f.Count("scoped_grants").Should().Be(0);
                }
                finally { model.Close(); }
            }
            f.Reopen();
            await f.Store.InitializeAsync(f.Token);
            var adapter = new MemoryAnswerAdapter();
            await using var later = new Composition(f, adapter: adapter, memoryContext: true);
            var next = await later.Workspace.CreateAsync(new("Later conversation"), RequestOrigin.LocalUi, f.Token);
            await later.Workspace.ChangeLifecycleAsync(original.Lineage.Request.SessionId,
                original.Lineage.SessionGeneration, false, RequestOrigin.LocalUi, f.Token);
            var viewer = later.Model;
            await viewer.RefreshAsync();
            await viewer.SelectAsync(viewer.Sessions.Single(row => row.Authority.SessionId == next.Authority.SessionId));
            await viewer.ReadConversationAsync();
            await using var reopened = new HostedMemoryFixture();
            await reopened.OpenMemoryChatAsync(viewer);
            var profilePanel = await reopened.OpenSavedMemoryPanelAsync(account: true);
            var fresh = viewer.MemoryRecords.Single();
            fresh.Id.Should().Be(copyId);
            adapter.Calls.Should().Be(0);
            await reopened.OpenSavedMemoryAnswerReviewAsync(profilePanel, fresh, "Explain this preference.");
            viewer.MemoryDetail.Should().Contain("Prefer explicit examples").And.Contain("DeviceProfile");
            adapter.Calls.Should().Be(0);
            var confirmation = viewer.CaptureChatMemoryAnswer();
            await reopened.ClickHostedMemoryAsync(profilePanel, "ConfirmQuestion");
            adapter.Calls.Should().Be(1);
            await confirmation();
            adapter.Calls.Should().Be(1);
            viewer.Close();
        });
    }

    [Theory]
    [InlineData("cancel-before")]
    [InlineData("cancel-after")]
    [InlineData("readback")]
    public async Task NativeSessionMemoryCopyCancellationAndUnconfirmedCompletionPreserveIndependentBuffersAndExactRestartState(string fault)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            var checkpoint = new InteractionTransactionCheckpoint();
            f.Reopen(checkpoint);
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            using var release = new ManualResetEventSlim();
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var store = new SessionCopyReadbackStore(f.Store, () =>
            {
                entered.TrySetResult();
                release.Wait(f.Token);
                if (fault is "readback") { throw new IOException("Readback unconfirmed after the copy commit."); }
            });
            await using (var composition = new Composition(f, memoryContext: true, memoryStore: store))
            {
                var model = composition.Model;
                await using var hosted = new HostedMemoryFixture();
                ChatMemoryView? panel = null;
                try
                {
                    await model.RefreshAsync();
                    await model.SelectAsync(model.Sessions.Single());
                    await model.ReadConversationAsync();
                    model.ComposerBody = "Independent unsent input";
                    model.MemoryDraft = "Prefer explicit examples";
                    await model.ProposeMemoryAsync();
                    model.SelectMemory(model.MemoryRecords.Single());
                    await model.InspectMemoryAsync();
                    await model.ReviewMemoryAsync(true);
                    await model.AdmitMemoryAsync();
                    await hosted.OpenMemoryChatAsync(model);
                    panel = await hosted.OpenSavedMemoryPanelAsync();
                    var original = model.MemoryRecords.Single();
                    await hosted.ClickHostedMemoryAsync(panel, "ReadMemory", original);
                    model.MemoryDraft = "Prefer explicit examples";
                    await hosted.ClickHostedMemoryAsync(panel, "KeepSessionMemory");
                    panel.FindControl<ComboBox>("SessionMemoryCopyClass")!.SelectedItem = MemoryContentClass.Decision;
                    await hosted.ClickHostedMemoryAsync(panel, "ProposeSessionMemoryCopy");
                    await hosted.ClickHostedMemoryAsync(panel, "AcceptSessionMemoryCopy");
                    checkpoint.Commit = (connection, transaction) =>
                    {
                        if (fault is not "cancel-before") { return; }
                        using var count = connection.CreateCommand();
                        count.Transaction = transaction;
                        count.CommandText = "SELECT COUNT(*) FROM reviewed_memory;";
                        if (Convert.ToInt64(count.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture) != 2) { return; }
                        entered.TrySetResult();
                        release.Wait(f.Token);
                    };
                    var pending = hosted.ClickHostedMemoryAsync(panel, "AdmitSessionMemoryCopy");
                    await entered.Task.WaitAsync(TimeSpan.FromSeconds(20), f.Token);
                    if (fault is not "readback")
                    {
                        hosted.ClickHostedMemoryAsync(panel, "CancelSessionMemoryCopy").Should().BeSameAs(pending);
                        model.ConversationStatus.Should().Contain("Memory copy cancelled").And.Contain("check your device memories");
                        model.CanReadConversation.Should().BeFalse("cancellation does not join the outstanding storage operation");
                    }
                    release.Set();
                    await pending;
                    hosted.LayoutMemoryShell();
                    model.ConversationStatus.Should().Be("Kora could not confirm whether this message was sent. Check its original conversation before sending again.")
                        .And.NotContain("admitted independently");
                    var outcome = panel.FindControl<TextBox>("SessionMemoryCopyStatus")!;
                    outcome.IsFocused.Should().BeTrue();
                    outcome.Text.Should().Be(model.ConversationStatus);
                    model.SessionMemoryCopyDescription.Should().BeEmpty();
                    model.CanAdmitSessionMemoryCopy.Should().BeFalse();
                    model.ComposerBody.Should().Be("Independent unsent input");
                    model.MemoryDraft.Should().Be("Prefer explicit examples");
                    model.SelectedMemory.Should().Be(original);
                    f.Count("reviewed_memory").Should().Be(fault is "cancel-before" ? 1 : 2);
                    f.Count("conversation_messages").Should().Be(0);
                    f.Count("scoped_grants").Should().Be(0);
                }
                finally
                {
                    release.Set();
                    checkpoint.Commit = null;
                    if (panel is not null) { await panel.Operation; }
                }
            }
            f.Reopen();
            await f.Store.InitializeAsync(f.Token);
            await using var restarted = new Composition(f, memoryContext: true);
            await restarted.Model.RefreshAsync();
            await restarted.Model.SelectAsync(restarted.Model.Sessions.Single());
            await restarted.Model.ReadConversationAsync();
            restarted.Model.DeviceProfileMemory = true;
            await restarted.Model.ListMemoriesAsync();
            restarted.Model.MemoryRecords.Count.Should().Be(fault is "cancel-before" ? 0 : 1);
            if (fault is not "cancel-before")
            {
                restarted.Model.SelectMemory(restarted.Model.MemoryRecords.Single());
                await restarted.Model.InspectMemoryAsync();
                restarted.Model.MemoryDetail.Should().Contain("Prefer explicit examples").And.Contain("DeviceProfile");
            }
            restarted.Model.CanAdmitSessionMemoryCopy.Should().BeFalse();
            restarted.Model.Close();
        });
    }

    private sealed class SessionCopyReadbackStore(
        Kora.Windows.Storage.WindowsSqliteHostInteractionStore store, Action committed) : IMemoryStore, IDeviceProfileMemoryStore
    {
        public ValueTask<MemoryBoundary> ReadMemoryBoundaryAsync(HostRequest request, long controlRevision, CancellationToken token) =>
            store.ReadMemoryBoundaryAsync(request, controlRevision, token);

        public ValueTask<MemoryResult> TransactMemoryAsync(HostRequest request, MemoryBoundary boundary,
            Func<ImmutableArray<MemoryRecord>, MemoryStorageCommit> transition, Func<bool> admitted, CancellationToken token) =>
            store.TransactMemoryAsync(request, boundary, transition, admitted, token);

        public async ValueTask<MemoryResult> TransactDeviceProfileMemoryAsync(HostRequest request, MemoryBoundary boundary,
            Func<ImmutableArray<MemoryRecord>, MemoryStorageCommit> transition, Func<bool> admitted, CancellationToken token)
        {
            var result = await store.TransactDeviceProfileMemoryAsync(request, boundary, transition, admitted, token).ConfigureAwait(false);
            if (result is { Outcome: MemoryOutcome.Succeeded, Record.Review: MemoryReviewState.Admitted }) { committed(); }
            return result;
        }
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("source-forget")]
    [InlineData("audit")]
    [InlineData("commit")]
    [InlineData("control")]
    [InlineData("privacy")]
    public async Task NativeSessionMemoryCopyFocusReportsHeldOutcomeWithoutAdmissionOrLatePrivateFocus(string fault)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            var checkpoint = new InteractionTransactionCheckpoint();
            f.Reopen(checkpoint);
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            await using var composition = new Composition(f, memoryContext: true);
            var model = composition.Model;
            await using var hosted = new HostedMemoryFixture();
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                await model.ReadConversationAsync();
                model.MemoryDraft = "Prefer explicit examples";
                await model.ProposeMemoryAsync();
                model.SelectMemory(model.MemoryRecords.Single());
                await model.InspectMemoryAsync();
                await model.ReviewMemoryAsync(true);
                await model.AdmitMemoryAsync();
                await hosted.OpenMemoryChatAsync(model);
                var panel = await hosted.OpenSavedMemoryPanelAsync();
                var original = model.MemoryRecords.Single();
                await hosted.ClickHostedMemoryAsync(panel, "ReadMemory", original);
                Task Click(string name) => hosted.ClickHostedMemoryAsync(panel, name);
                await Click("KeepSessionMemory");
                panel.FindControl<ComboBox>("SessionMemoryCopyClass")!.SelectedItem = MemoryContentClass.Decision;
                await Click("ProposeSessionMemoryCopy");
                await Click("AcceptSessionMemoryCopy");
                switch (fault)
                {
                    case "source-forget":
                        await composition.Memories.ExecuteAsync(new(MemoryCommandOperation.Forget,
                            f.Request.SessionId.Value, original.Id, original.Revision), RequestOrigin.LocalUi, () => true, f.Token);
                        break;
                    case "audit": checkpoint.Audit = (_, _) => throw new IOException("Required audit unavailable."); break;
                    case "commit": checkpoint.Commit = (_, _) => throw new IOException("Commit unconfirmed."); break;
                    case "control": checkpoint.Commit = (_, _) => composition.Access.ControlRevision++; break;
                    case "privacy": checkpoint.Commit = (_, _) => composition.Access.CanInspect = false; break;
                }
                var admission = panel.Operation;
                if (string.Equals(fault, "cancel", StringComparison.Ordinal))
                {
                    await Click("CancelSessionMemoryCopy");
                    panel.Operation.Should().BeSameAs(admission, "cancellation must not replace the owned operation handle");
                    model.ConversationStatus.Should().Contain("Memory copy cancelled").And.Contain("check your device memories");
                }
                else { await Click("AdmitSessionMemoryCopy"); }
                hosted.LayoutMemoryShell();
                var outcome = panel.FindControl<TextBox>("SessionMemoryCopyStatus")!;
                if (fault is "control" or "privacy")
                {
                    outcome.IsFocused.Should().BeFalse("revoked private control cannot receive a late focus handoff");
                }
                else
                {
                    outcome.IsFocused.Should().BeTrue(model.ConversationStatus);
                    outcome.Text.Should().Be(model.ConversationStatus).And.NotContain("admitted independently");
                    outcome.CaretIndex.Should().Be(0);
                }
                model.SessionMemoryCopyDescription.Should().BeEmpty();
                model.CanAdmitSessionMemoryCopy.Should().BeFalse();
                f.Count("reviewed_memory").Should().Be(1);
                f.Count("conversation_messages").Should().Be(0);
                f.Count("scoped_grants").Should().Be(0);
                checkpoint.Audit = null;
                checkpoint.Commit = null;
                composition.Access.CanInspect = true;
                model.DeviceProfileMemory = true;
                await model.ListMemoriesAsync();
                model.MemoryRecords.Should().BeEmpty("no failed or cancelled copy can create a durable profile source");
            }
            finally { model.Close(); }
        });
    }

    [Fact]
    public async Task NativeSessionMemoryCopyPresentationCaptureCannotFollowSelectionScopeOrControlChanges()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        await using var composition = new Composition(f, memoryContext: true);
        var model = composition.Model;
        await model.RefreshAsync();
        await model.SelectAsync(model.Sessions.Single());
        await model.ReadConversationAsync();
        var current = model.CaptureSessionMemoryCopyPresentation();
        current().Should().BeTrue();
        model.SelectMemory(null);
        current().Should().BeFalse();
        current = model.CaptureSessionMemoryCopyPresentation();
        model.DeviceProfileMemory = true;
        current().Should().BeFalse();
        model.DeviceProfileMemory = false;
        current().Should().BeFalse("returning to the scope cannot renew the old presentation");
        current = model.CaptureSessionMemoryCopyPresentation();
        composition.Access.ControlRevision++;
        current().Should().BeFalse();
        current = model.CaptureSessionMemoryCopyPresentation();
        model.Close();
        current().Should().BeFalse();
    }

    [Theory]
    [InlineData(0, "tab")]
    [InlineData(1, "tab")]
    [InlineData(2, "tab")]
    [InlineData(3, "tab")]
    [InlineData(0, "focus")]
    [InlineData(1, "focus")]
    [InlineData(2, "focus")]
    [InlineData(3, "focus")]
    [InlineData(0, "hide")]
    [InlineData(3, "hide")]
    [InlineData(0, "parent")]
    [InlineData(3, "parent")]
    [InlineData(0, "callback")]
    [InlineData(3, "callback")]
    public async Task NativeSessionMemoryCopyLateCompletionCannotRenewRetiredPresenterFocus(int stage, string change)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            var checkpoint = new InteractionTransactionCheckpoint();
            f.Reopen(checkpoint);
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            await using var composition = new Composition(f, memoryContext: true);
            var model = composition.Model;
            await using var hosted = new HostedMemoryFixture();
            using var release = new ManualResetEventSlim();
            ChatMemoryView? panel = null;
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                await model.ReadConversationAsync();
                model.ComposerBody = "Independent unsent input";
                model.MemoryDraft = "Prefer explicit examples";
                await model.ProposeMemoryAsync();
                model.SelectMemory(model.MemoryRecords.Single());
                await model.InspectMemoryAsync();
                await model.ReviewMemoryAsync(true);
                await model.AdmitMemoryAsync();
                await hosted.OpenMemoryChatAsync(model);
                var window = hosted.Shell;
                await ActivateOriginalRequestWindow(window);
                panel = await hosted.OpenSavedMemoryPanelAsync();
                var original = model.MemoryRecords.Single();
                await hosted.ClickHostedMemoryAsync(panel, "ReadMemory", original);
                model.MemoryDraft = "Prefer explicit examples";
                var tabs = hosted.Chat.FindControl<TabControl>("ConversationTabs")!;
                var conversationTab = hosted.Chat.FindControl<TabItem>("ConversationTab")!;
                string[] operations = ["KeepSessionMemory", "ProposeSessionMemoryCopy", "AcceptSessionMemoryCopy", "AdmitSessionMemoryCopy"];
                for (var index = 0; index < stage; index++)
                {
                    await hosted.ClickHostedMemoryAsync(panel, operations[index]);
                    if (index == 0)
                    {
                        panel.FindControl<ComboBox>("SessionMemoryCopyClass")!.SelectedItem = MemoryContentClass.Decision;
                    }
                }
                var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                checkpoint.Commit = (_, _) =>
                {
                    entered.TrySetResult();
                    release.Wait(f.Token);
                };
                var pending = hosted.ClickHostedMemoryAsync(panel, operations[stage]);
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(20), f.Token);
                if (change is "tab")
                {
                    tabs.SelectedItem = hosted.Chat.FindControl<TabItem>("ActivityTab");
                    hosted.LayoutMemoryShell();
                    TopLevel.GetTopLevel(panel).Should().BeNull();
                    tabs.SelectedItem = conversationTab;
                }
                else if (change is "focus")
                {
                    var platform = window.PlatformImpl as Avalonia.Platform.IWindowBaseImpl
                        ?? throw new InvalidOperationException("The headless window platform is unavailable.");
                    // Avalonia 12 keeps the native callback internal; invoke the real headless event, not view-model state.
                    var callback = typeof(Avalonia.Platform.IWindowBaseImpl).GetProperty("Deactivated",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)
                        ?.GetValue(platform) as Action ?? throw new InvalidOperationException("The native deactivation callback is unavailable.");
                    callback();
                    window.IsActive.Should().BeFalse();
                    await ActivateOriginalRequestWindow(window);
                }
                else if (change is "parent")
                {
                    var parent = hosted.Chat.FindControl<ContentControl>("ChatMemoryHost")!;
                    parent.IsVisible = false;
                    panel.IsEffectivelyVisible.Should().BeFalse();
                    parent.IsVisible = true;
                }
                else if (change is "hide")
                {
                    window.Hide();
                    window.Show();
                    await ActivateOriginalRequestWindow(window);
                }
                hosted.LayoutMemoryShell();
                var sentinel = hosted.Chat.FindControl<ToggleButton>("ChatMenuButton")!;
                sentinel.Focus().Should().BeTrue();
                var callbackObserved = false;
                var retirementAccepted = false;
                if (change is "callback")
                {
                    var destination = panel.FindControl<TextBox>(stage == 3 ? "SessionMemoryCopyStatus" : "SessionMemoryCopyReview")!;
                    // Simulates a selection change landing during production's scroll request; production must re-check its source and decline focus.
                    destination.AddHandler(Control.RequestBringIntoViewEvent, (_, _) =>
                    {
                        if (callbackObserved) { return; }
                        callbackObserved = true;
                        var before = model.SelectedMemory;
                        model.SelectMemory(null);
                        retirementAccepted = before is not null && model.SelectedMemory is null
                            && string.IsNullOrEmpty(model.SessionMemoryCopyDescription) && !model.CanAdmitSessionMemoryCopy;
                    });
                }
                release.Set();
                await pending;
                hosted.LayoutMemoryShell();
                if (change is "callback")
                {
                    callbackObserved.Should().BeTrue("production must request bring-into-view before it focuses the readback");
                    retirementAccepted.Should().BeTrue("precondition: the source change injected during that request must take effect");
                }
                sentinel.IsFocused.Should().BeTrue("returning to the presenter cannot renew a late focus handoff");
                model.ComposerBody.Should().Be("Independent unsent input");
                var detached = change is "tab" or "hide";
                model.MemoryDraft.Should().Be(detached || change is "callback" ? string.Empty : "Prefer explicit examples");
                f.Count("reviewed_memory").Should().Be(stage == 3 ? 2 : 1);
                f.Count("conversation_messages").Should().Be(0);
                f.Count("scoped_grants").Should().Be(0);
                if (change is "callback")
                {
                    model.SelectedMemory.Should().BeNull();
                    model.SessionMemoryCopyDescription.Should().BeEmpty();
                    model.CanAdmitSessionMemoryCopy.Should().BeFalse();
                }
                else if (detached)
                {
                    TopLevel.GetTopLevel(panel).Should().BeNull();
                    panel.FindControl<TextBox>("SessionMemoryCopyReview")!.Text.Should().BeNullOrEmpty();
                    model.SelectedMemory.Should().BeNull();
                    model.SessionMemoryCopyDescription.Should().BeEmpty();
                    model.CanAdmitSessionMemoryCopy.Should().BeFalse();
                }
                else
                {
                    model.SelectedMemory.Should().Be(original);
                }
                if (stage == 3)
                {
                    model.ConversationStatus.Should().BeEmpty("saving the device copy is routine");
                    model.SessionMemoryCopyDescription.Should().BeEmpty();
                }
                else if (!detached && change is not "callback")
                {
                    model.SessionMemoryCopyDescription.Should().Contain("Prefer explicit examples");
                    model.CanAdmitSessionMemoryCopy.Should().Be(stage == 2);
                }
            }
            finally
            {
                release.Set();
                checkpoint.Commit = null;
                if (panel is not null) { await panel.Operation; }
            }
        });
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("selection")]
    [InlineData("privacy")]
    [InlineData("control")]
    [InlineData("source-forget")]
    [InlineData("scope")]
    [InlineData("close")]
    public async Task NativeSessionMemoryCopyRetiresWithoutProfileAdmissionAtPrivateAndSourceBoundaries(string fault)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        await using var composition = new Composition(f, memoryContext: true);
        var model = composition.Model;
        await model.RefreshAsync();
        await model.SelectAsync(model.Sessions.Single());
        await model.ReadConversationAsync();
        model.MemoryDraft = "Prefer explicit examples";
        await model.ProposeMemoryAsync();
        model.SelectMemory(model.MemoryRecords.Single());
        await model.InspectMemoryAsync();
        await model.ReviewMemoryAsync(true);
        await model.AdmitMemoryAsync();
        await model.InspectMemoryAsync();
        var original = model.SelectedMemory!;
        await model.KeepSessionMemoryAsync();
        model.SessionMemoryCopyClass = MemoryContentClass.Decision;
        await model.ProposeSessionMemoryCopyAsync();
        await model.AcceptSessionMemoryCopyAsync();
        model.CanAdmitSessionMemoryCopy.Should().BeTrue(model.ConversationStatus);
        switch (fault)
        {
            case "cancel": model.CancelSessionMemoryCopy(); break;
            case "selection": model.SelectMemory(null); break;
            case "privacy": composition.Access.CanInspect = false; break;
            case "control": composition.Access.ControlRevision++; break;
            case "source-forget":
                await composition.Memories.ExecuteAsync(new(MemoryCommandOperation.Forget,
                    f.Request.SessionId.Value, original.Id, original.Revision), RequestOrigin.LocalUi, () => true, f.Token);
                break;
            case "scope": model.DeviceProfileMemory = true; break;
            case "close": model.Close(); break;
        }
        await model.AdmitSessionMemoryCopyAsync();
        f.Count("reviewed_memory").Should().Be(1);
        model.CanAdmitSessionMemoryCopy.Should().BeFalse();
        model.SessionMemoryCopyDescription.Should().BeEmpty();
        f.Count("conversation_messages").Should().Be(0);
        f.Count("scoped_grants").Should().Be(0);
        model.Close();
    }

    [Theory]
    [InlineData(RequestOrigin.LocalUi)]
    [InlineData(RequestOrigin.HostSystem)]
    [InlineData(RequestOrigin.ActivatedVoice)]
    public async Task NativeSessionMemoryCopyCannotRelabelInvocationHostOrVoiceInput(RequestOrigin origin)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        await using var composition = new Composition(f, memoryContext: true);
        var model = composition.Model;
        await model.RefreshAsync();
        await model.SelectAsync(model.Sessions.Single());
        await model.ReadConversationAsync();
        model.MemoryDraft = "Prefer explicit examples";
        await model.ProposeMemoryAsync();
        model.SelectMemory(model.MemoryRecords.Single());
        await model.InspectMemoryAsync();
        await model.ReviewMemoryAsync(true);
        await model.AdmitMemoryAsync();
        await model.InspectMemoryAsync();
        var input = InteractionStorageFixture.NewRequest(f.Request.SessionId, origin);
        var request = origin == RequestOrigin.LocalUi
            ? new HostRequest(input.RequestId, input.SessionId, input.TaskId, origin, new(Guid.NewGuid())) : input;
        using (HostActivity.BeginRoot(request,
            HostActivityLayer.Application, HostOperation.Request))
        { await model.KeepSessionMemoryAsync(); }
        model.ConversationStatus.Should().Contain("only be done by you in the Kora window");
        model.SessionMemoryCopyDescription.Should().BeEmpty();
        f.Count("reviewed_memory").Should().Be(1);
        model.Close();
    }
}

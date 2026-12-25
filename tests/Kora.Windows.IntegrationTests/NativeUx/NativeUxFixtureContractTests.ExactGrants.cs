using System.Text.Json;

using Avalonia.Controls;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Avalonia.Automation;
using AwesomeAssertions;
using Kora.Application.Interaction;
using Kora.Core.Authorization;
using Kora.Core.Interaction;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.NativeUxFixture;
using Kora.Controls;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests.NativeUx;

public sealed partial class NativeUxFixtureContractTests
{
    [Fact]
    public async Task Exact_grants_require_the_separate_opt_in_and_refuse_mixed_modes()
    {
        NativeUxFixtureHost.TryGetScratchParent(
            ["--launch-native-fixtures", "--scratch-parent", Path.GetTempPath(), "--exact-grants-fixture"], out _).Should().BeTrue();
        NativeUxFixtureHost.TryGetScratchParent(
            ["--exact-grants-fixture", "--scratch-parent", Path.GetTempPath()], out _).Should().BeFalse();
        NativeUxFixtureHost.TryGetScratchParent(
            ["--launch-native-fixtures", "--scratch-parent", Path.GetTempPath(), "--exact-grants-fixture", "--list-overflow-fixture"], out _).Should().BeFalse();
        var mixed = () => new NativeUxFixtureSession(Path.GetTempPath(), listOverflow: true, exactGrants: true);
        mixed.Should().Throw<ArgumentException>();
        using var original = new NativeUxFixtureSession(Path.GetTempPath());
        original.ExactGrants.Should().BeFalse();
        original.ExactGrantControl.Should().BeNull();
        var absent = () => original.ObserveExactGrantsAsync();
        await absent.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task Exact_grants_seed_genuine_authority_page_passively_fence_staleness_and_deny_after_single_revoke()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = NativeUxTestFixture.Create(Path.GetTempPath(), exactGrants: true);
            await fixture.InitializeAsync();
            using var state = new ExactGrantsViewModel(fixture.Interactions, fixture.ExactGrantControl!, fixture.Access,
                () => fixture.Access.Open, NullLogger<ExactGrantsViewModel>.Instance);
            var before = await fixture.ObserveExactGrantsAsync();
            before.Count.Should().Be(NativeUxFixtureSession.ExactSeedCount);
            before.Pages.Should().BeGreaterThan(1);
            before.Roles.Should().OnlyContain(role => role.Inspection.Grant.Status == OperationGrantStatus.Active
                && role.Inspection.Grant.Revision.Value == 1 && role.Inspection.Grant.UseCount == 0);
            fixture.Main.HasVoiceConsent.Should().BeFalse();
            var premature = () => fixture.DenyRevokedExactConsumeAsync();
            await premature.Should().ThrowAsync<InvalidOperationException>();

            async Task SelectAsync(OperationGrant grant)
            {
                await state.RefreshAsync();
                while (!state.Records.Any(item => item.Grant.Id == grant.Id)) { await state.NextAsync(); }
                state.Selected = state.Records.Single(item => item.Grant.Id == grant.Id);
                await state.InspectAsync();
            }
            state.HistoryInitiatorFilter = "LocalUser";
            await state.RefreshAsync();
            state.Selected = state.Records[0];
            await state.InspectAsync();
            var records = state.Records;
            var actions = state.PermissionTypes.Single(item => item.Label is "Other actions");
            records.Should().NotBeEmpty(state.Message);
            actions.Rows.Should().HaveCount(records.Length);
            actions.IsExpanded.Should().BeTrue("the preloaded page contains active records");
            var selection = state.Selected;
            var inspection = state.Inspection;
            var window = new ExactGrantsWindow(state);
            window.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                state.HistoryInitiatorFilter.Should().Be("LocalUser");
                state.Records.Length.Should().Be(records.Length, state.Message);
                state.Records.Should().Equal(records);
                actions.Rows.Should().HaveCount(records.Length, state.Message);
                actions.IsExpanded.Should().BeTrue("the section should remain open after presentation: " + state.Message);
                var list = window.GetVisualDescendants().OfType<ScrollableListBox>()
                    .Where(item => ReferenceEquals(item.DataContext, actions)).Should().ContainSingle().Which;
                AutomationProperties.GetName(list).Should().Be("Saved permissions: Other actions");
                list.Items.Count.Should().Be(records.Length);
                window.UpdateLayout();
                var controls = window.GetLogicalDescendants().OfType<Control>().ToArray();
                controls.Should().NotContain(control => string.Equals(control.Name, "PermissionGrouping", StringComparison.Ordinal));
                controls.OfType<Expander>().Should().NotContain(control => string.Equals(control.Name, "InventoryTroubleshooting", StringComparison.Ordinal));
                controls.OfType<Expander>().Single(control => string.Equals(control.Name, "WebsiteRules", StringComparison.Ordinal)).Header.Should().BeSameAs(state.Websites);
                actions.SectionName.Should().Be($"Other actions ({records.Length})");
                controls.OfType<CheckBox>().Should().NotContain(control =>
                    Equals(control.Content, "Include used and removed permissions"));
                var ids = records.Select(item => item.Grant.Id.Value.ToString("D")).ToArray();
                state.PermissionRows.Should().OnlyContain(row => row.CanReviewRemoval
                    && !ids.Any(id => row.Name.Contains(id, StringComparison.Ordinal)));
                var inspected = window.FindControl<TextBox>("ExactInspection")!;
                var inspectionPeer = ControlAutomationPeer.CreatePeerForElement(inspected)!;
                inspectionPeer.GetName().Should().Be("Current exact grant inspection");
                var inspectionValue = inspectionPeer.GetProvider<IValueProvider>()!;
                inspectionValue.IsReadOnly.Should().BeTrue();
                inspectionValue.Value.Should().Be(inspection);
                var status = window.GetLogicalDescendants().OfType<NamedTextBlock>().Single(control =>
                    string.Equals(AutomationProperties.GetName(control), "Exact grant operation status", StringComparison.Ordinal));
                ControlAutomationPeer.CreatePeerForElement(status)!.GetName().Should().Be("Exact grant operation status: " + state.Message);
                window.UpdateLayout();
                var provider = ControlAutomationPeer.CreatePeerForElement(list)!.GetProvider<IScrollProvider>()!;
                if (provider.VerticallyScrollable)
                {
                    provider.VerticalViewSize.Should().BeGreaterThan(0).And.BeLessThan(100);
                    provider.SetScrollPercent(-1, 100);
                    list.UpdateLayout();
                    provider.VerticalScrollPercent.Should().BeApproximately(100, 0.01);
                }
                else
                {
                    provider.VerticalScrollPercent.Should().Be(-1);
                    TestContext.Current.TestOutputHelper!.WriteLine(
                        "Headless exact list exposes no genuine overflow. Native overflow acceptance remains Pending, not Pass.");
                }
                state.Records.Should().Equal(records);
                state.Selected.Should().BeSameAs(selection);
                state.Inspection.Should().Be(inspection);
            }
            finally { window.Close(); }
            await SelectAsync(fixture.ExactTarget);
            state.Reviewed = true;
            state.CanRevoke.Should().BeTrue();
            state.Selected = null;
            state.CanRevoke.Should().BeFalse();
            await SelectAsync(fixture.ExactTarget);
            state.Reviewed = true;
            await state.RefreshAsync();
            state.CanRevoke.Should().BeFalse();
            JsonSerializer.Serialize(await fixture.ObserveExactGrantsAsync()).Should().Be(JsonSerializer.Serialize(before));

            await SelectAsync(fixture.ExactUseTarget);
            state.Reviewed = true;
            await fixture.ConsumeExactUseTargetAsync();
            await state.RevokeAsync();
            state.Message.Should().Contain("stale");
            var used = (await fixture.Interactions.InspectExactGrantAsync(fixture.ExactUseTarget.Id, fixture.Token))!.Grant;
            used.Revision.Value.Should().Be(2);
            used.UseCount.Should().Be(1);
            used.Status.Should().Be(OperationGrantStatus.Active);
            var repeated = () => fixture.ConsumeExactUseTargetAsync();
            await repeated.Should().ThrowAsync<InvalidOperationException>();

            await SelectAsync(fixture.ExactLifecycleTarget);
            state.Reviewed = true;
            await fixture.AdvanceExactLifecycleAsync();
            await state.RevokeAsync();
            state.Message.Should().Contain("stale");
            await SelectAsync(fixture.ExactTarget);
            state.Reviewed = true;
            fixture.Access.SetOpen(false);
            state.CanRevoke.Should().BeFalse();
            fixture.Main.CanRevealPrivatePresentation.Should().BeFalse();
            var denied = () => state.RevokeAsync();
            await denied.Should().ThrowAsync<InvalidOperationException>();
            await fixture.Main.PrivacyClosureTask.WaitAsync(TestContext.Current.CancellationToken);
            fixture.Access.SetOpen(true);
            using (var gesture = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
                HostActivityLayer.Desktop, HostOperation.Presentation))
            {
                await fixture.Main.RefreshCommand.ExecuteAsync();
                fixture.Main.ShowApplication();
                fixture.Main.CanRevealPrivatePresentation.Should().BeTrue();
                gesture.Complete(HostOperationOutcome.Completed);
            }
            state.CanRevoke.Should().BeFalse();
            await SelectAsync(fixture.ExactTarget);
            state.Reviewed = true;
            await state.RevokeAsync();
            state.Message.Should().Contain("committed and read back").And.Contain("not stopped or rolled back");
            await fixture.DenyRevokedExactConsumeAsync();
            var after = await fixture.ObserveExactGrantsAsync();
            after.ConsumeOutcome.Should().Be(HostInteractionOutcome.Conflict);
            after.UnrelatedSha256.Should().Be(before.UnrelatedSha256);
            var target = after.Roles.Single(role => string.Equals(role.Name, "target", StringComparison.Ordinal)).Inspection.Grant;
            target.Status.Should().Be(OperationGrantStatus.Revoked);
            after.Revoked.Should().Contain(new NativeUxFixtureSession.ExactFixtureRevocation(
                target.Id.Value, 2, 0, "explicit-user-revocation"));
            target.Revision.Value.Should().Be(2);
            target.UseCount.Should().Be(0);
            after.Roles.Single(role => string.Equals(role.Name, "target", StringComparison.Ordinal)).Retention.State
                .Should().Be(before.Roles.Single(role => string.Equals(role.Name, "target", StringComparison.Ordinal)).Retention.State);
            after.Roles.Single(role => string.Equals(role.Name, "perpetual", StringComparison.Ordinal))
                .Should().Be(before.Roles.Single(role => string.Equals(role.Name, "perpetual", StringComparison.Ordinal)));
            state.Dispose();
            state.Records.Should().BeEmpty();
            state.Inspection.Should().NotContain(target.Id.Value.ToString("D"));
        });
    }

    [Fact]
    public async Task Exact_grants_seed_conversation_views_reach_their_seeds_and_global_view_excludes_them()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = NativeUxTestFixture.Create(Path.GetTempPath(), exactGrants: true);
            await fixture.InitializeAsync();
            var perpetual = fixture.ExactPerpetual.Id;

            async Task<(HashSet<HostId<ApprovalIdentity>> Ids, List<int> Pages)> ReadAsync(
                HostId<SessionIdentity>? session, string? name)
            {
                using var view = new ExactGrantsViewModel(fixture.Interactions, fixture.ExactGrantControl!, fixture.Access,
                    () => fixture.Access.Open, NullLogger<ExactGrantsViewModel>.Instance,
                    managementView: true, managementSession: session, managementSessionName: name);
                var ids = new HashSet<HostId<ApprovalIdentity>>();
                var pages = new List<int>();
                var cursors = new HashSet<string>(StringComparer.Ordinal);
                string[] continuation =
                [
                    "Choose Next page to check more saved records.",
                    "More saved records may match. Choose Next page to check.",
                ];
                string[] terminal =
                [
                    "No saved permissions match this view.",
                    "No permissions saved for this conversation.",
                    "No saved permissions on this device. Choose Always when Kora asks about an action to save one here.",
                    "No matches on this last page. Choose Refresh to return to the first page.",
                    "No more saved records in this view.",
                ];
                await view.RefreshAsync();
                while (true)
                {
                    // Store filtering follows each bounded advance, so a loaded page may be empty before or after matches.
                    pages.Should().HaveCountLessThan(NativeUxFixtureSession.ExactSeedCount, "paging must remain bounded");
                    view.Records.Length.Should().BeInRange(0, ExactGrantPage.MaximumRecords);
                    var hasNext = view.NextCommand.CanExecute(null);
                    view.InventoryPage.Should().Be(pages.Count + 1);
                    if (view.PermissionRows.IsEmpty)
                    {
                        view.PermissionTypes.Skip(1).Should().OnlyContain(type => type.HasCount && !type.ShowSection && type.Rows.IsEmpty);
                        view.HasNextPage.Should().Be(hasNext);
                    }
                    view.Message.Should().BeOneOf(hasNext ? continuation : terminal, "a loaded page reports its continuation");
                    cursors.Add(view.InventorySummary).Should().BeTrue("each bounded page advances the store cursor");
                    pages.Add(view.Records.Length);
                    foreach (var record in view.Records)
                    {
                        ids.Add(record.Grant.Id).Should().BeTrue("bounded pages never repeat an exact grant");
                        record.Grant.Status.Should().Be(OperationGrantStatus.Active);
                    }
                    var raw = view.Records.Select(item => item.Grant.Id.Value.ToString("D")).ToArray();
                    view.PermissionRows.Should().OnlyContain(row => !raw.Any(id => row.Name.Contains(id, StringComparison.Ordinal)));
                    if (!hasNext) { break; }
                    await view.NextAsync();
                }
                return (ids, pages);
            }

            var shared = await ReadAsync(fixture.ExactSession, NativeUxFixtureSession.ExactSessionName);
            shared.Ids.Should().HaveCount(NativeUxFixtureSession.ExactSeedCount - 2);
            shared.Pages.Should().HaveCountGreaterThan(1);
            shared.Ids.Should().Contain([fixture.ExactTarget.Id, fixture.ExactUseTarget.Id])
                .And.NotContain(fixture.ExactLifecycleTarget.Id).And.NotContain(perpetual);
            fixture.ExactTarget.Scope.Should().Be(OperationGrantScope.Session);
            fixture.ExactUseTarget.Scope.Should().Be(OperationGrantScope.Session);
            fixture.ExactLifecycleTarget.Scope.Should().Be(OperationGrantScope.Session);
            fixture.ExactPerpetual.Scope.Should().Be(OperationGrantScope.Perpetual);
            fixture.ExactTarget.ApprovedProposal.Request.SessionId.Should().Be(fixture.ExactSession);
            fixture.ExactLifecycleTarget.ApprovedProposal.Request.SessionId.Should().Be(fixture.ExactLifecycleSession);
            fixture.ExactLifecycleSession.Should().NotBe(fixture.ExactSession);

            var lifecycle = await ReadAsync(fixture.ExactLifecycleSession, NativeUxFixtureSession.ExactLifecycleSessionName);
            lifecycle.Ids.Should().BeEquivalentTo([fixture.ExactLifecycleTarget.Id]);
            var global = await ReadAsync(null, null);
            global.Ids.Should().BeEquivalentTo([perpetual]);
        });
    }

    [Fact]
    public async Task Exact_native_shell_is_constructed_only_in_headless_session()
    {
        await HeadlessSession.RunAsync(() =>
        {
            var window = new ExactGrantsWindow();
            window.IsVisible.Should().BeFalse();
            var view = window.Content.Should().BeOfType<ExactGrantsView>().Which;
            var workbench = view.Content.Should().BeOfType<Grid>().Which;
            var viewport = workbench.Children.OfType<ScrollViewer>().Single();
            viewport.IsVisible.Should().BeTrue();
            viewport.Content.Should().BeOfType<Border>().Which.Child.Should().BeOfType<Grid>();
            var reader = workbench.Children.OfType<Grid>().Single();
            reader.Name.Should().Be("DocumentPane");
            reader.IsVisible.Should().BeFalse();
            window.Title.Should().Be("Permissions");
            window.Close();
            return Task.CompletedTask;
        });
    }
}

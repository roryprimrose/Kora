using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Application.Interaction;
using Kora.Core.Auditing;
using Kora.Core.Authorization;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Customizations;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Network;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Application.UnitTests.Interaction;

public sealed partial class ExactGrantsViewModelTests
{
    [Fact]
    public async Task TypeChoicesFollowPageAndSearchBeforeTypeFilteringAndNeverStrandASelection()
    {
        await using var f = new Fixture(managementView: true);
        var state = f.State;
        var choices = state.PermissionTypes;
        choices.Select(item => item.Label).Should().Equal("All types", "File access", "Websites", "Skills", "Scripts",
            "Programs", "Tools", "MCP servers", "Agents", "Instructions", "Prompts", "Other actions");
        choices.Select(item => item.ToString()).Should().Equal(choices.Select(item => item.Label),
            "the picker's text search and closed selection read the plain type name, not the counted section heading");
        choices.Where(item => item.IsSelectable).Should().ContainSingle().Which.Should().BeSameAs(state.PermissionType);
        var script = ExactCopy(f.Preview, "script.run", OperationGrantScope.Never, new(PermissionGrantArtifactKind.Tool, label: "Image cleanup"));
        f.Store.Additional = [script, ExactCopy(f.Preview, "script.web", OperationGrantScope.Perpetual,
            new(PermissionGrantArtifactKind.Uri, label: "example.org"))];
        f.Store.Next = new("store", 1, new string('a', 64), Guid.NewGuid());
        await state.RefreshAsync(f.Token);
        state.InventoryPage.Should().Be(1);
        state.HasPages.Should().BeTrue();
        state.HasNextPage.Should().BeTrue();
        var scripts = choices.Single(item => item.Label is "Scripts");
        scripts.SectionName.Should().Be("Scripts (1)");
        state.PermissionType = scripts;
        state.PermissionRows.Should().ContainSingle().Which.Name.Should().Be("Image cleanup");
        choices.Where(item => item.IsSelectable).Select(item => item.Label).Should().Equal("All types", "Websites", "Scripts", "Other actions");
        await state.RefreshAsync(f.Token);
        state.PermissionType.Should().BeSameAs(scripts);
        state.PermissionSearch = "example";
        scripts.SectionName.Should().Be("Scripts (0)");
        state.Websites.SectionName.Should().Be("Websites (1)");
        state.PermissionType.Should().BeSameAs(choices[0]);
        state.PermissionRows.Should().ContainSingle().Which.Name.Should().Be("example.org");
        scripts.IsSelectable.Should().BeFalse();
        state.PermissionType = scripts;
        state.PermissionType.Should().BeSameAs(choices[0]);
        state.PermissionSearch = string.Empty;
        state.PermissionType = scripts;
        f.Store.Current = null;
        f.Store.Additional = [];
        f.Store.Next = null;
        await state.NextAsync(f.Token);
        state.InventoryPage.Should().Be(2);
        state.HasPages.Should().BeTrue();
        state.HasNextPage.Should().BeFalse();
        state.PermissionRows.Should().BeEmpty();
        state.PermissionType.Should().BeSameAs(choices[0]);
        choices.Where(item => item.IsSelectable).Should().ContainSingle().Which.Should().BeSameAs(choices[0]);
        state.IsVerifiedEmpty.Should().BeFalse();
        state.Message.Should().Be("No matches on this last page. Choose Refresh to return to the first page.");
        state.HasPages.Should().BeTrue();
        state.RefreshCommand.CanExecute(null).Should().BeTrue();
        f.Store.Current = script;
        await state.RefreshAsync(f.Token);
        state.HasPages.Should().BeFalse();
        state.PermissionType = scripts;
        var row = state.PermissionRows.Single();
        state.SelectedPermission = row;
        await state.ReviewRowRemovalAsync(row, f.Token);
        await state.RevokeCommand.ExecuteAsync();
        scripts.HasCount.Should().BeFalse("a retired page cannot report a verified count");
        state.PermissionType.Should().BeSameAs(choices[0]);
        state.HasInspection.Should().BeFalse();
        state.SelectedPermission.Should().BeNull();
        scripts.IsSelectable.Should().BeFalse();
        await state.RefreshAsync(f.Token);
        state.PermissionRows.Should().BeEmpty();
        state.IsVerifiedEmpty.Should().BeTrue();
        scripts.SectionName.Should().Be("Scripts (0)");
        f.Store.Revokes.Should().Be(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARemovedPermissionCannotBeReopenedFromStaleDetailsOrHistory(bool history)
    {
        await using var f = new Fixture(managementView: true);
        await f.State.RefreshAsync(f.Token);
        var row = f.State.PermissionRows.Single();
        f.State.SelectedPermission = row;
        await f.State.InspectAsync(f.Token);
        f.Store.Current = f.Preview with { Grant = f.Preview.Grant.Revoke("removed") };
        if (history) { await f.State.ReadHistoryAsync(f.Token); }
        else { await f.State.InspectAsync(f.Token); }
        f.State.PermissionRows.Should().BeEmpty();
        f.State.SelectedPermission.Should().BeNull();
        f.State.CaptureVoiceHistoryTarget().Should().BeNull();
        f.State.HasInspection.Should().BeFalse();
        f.State.Message.Should().Contain("Refresh");
        f.Store.Revokes.Should().Be(0);
    }

    [Fact]
    public async Task ConversationInventoryOmitsEndedOrSupersededSessionGenerationsAndAllDeviceChoices()
    {
        await using var f = new Fixture();
        var session = f.Preview.Grant.ApprovedProposal.Request.SessionId;
        using var state = new ExactGrantsViewModel(f.Store, f.Control, f.Access, () => true,
            NullLogger<ExactGrantsViewModel>.Instance, managementView: true, managementSession: session);
        var original = ExactCopy(f.Preview, "script.run", OperationGrantScope.Session);
        var refusal = ExactCopy(f.Preview, "script.web", OperationGrantScope.Never) with { OriginSessionRemoved = true, OriginSession = null };
        f.Store.Additional =
        [
            original with { OriginSession = new(session, new(2), true) },
            ExactCopy(f.Preview, "script.program", OperationGrantScope.Session) with { OriginSession = new(session, new(1), false) },
            refusal,
        ];
        await state.RefreshAsync(f.Token);
        state.Records.Should().BeEmpty();
        state.PermissionRows.Should().BeEmpty();
        state.PermissionTypes.Skip(1).Should().OnlyContain(item => !item.ShowSection);
        state.PermissionTypes.Single(item => item.Label is "Scripts").IsSelectable.Should().BeFalse();
        using var device = new ExactGrantsViewModel(f.Store, f.Control, f.Access, () => true,
            NullLogger<ExactGrantsViewModel>.Instance, managementView: true);
        await device.RefreshAsync(f.Token);
        device.Records.Should().Equal(f.Preview, refusal);
        device.PermissionRows.Select(item => item.Effect).Should().Equal("Allow · Always", "Never allow");
    }

    [Fact]
    public async Task IndependentRetainedInventoryStillInspectsInactiveRowsWithoutOfferingRemoval()
    {
        await using var f = new Fixture();
        var revoked = ExactCopy(f.Preview, "script.run", OperationGrantScope.Perpetual);
        f.Store.Additional = [revoked with { Grant = revoked.Grant.Revoke("removed") },
            ExactCopy(f.Preview, WebPageAccessBinding.ActionId, OperationGrantScope.Once)];
        await f.State.RefreshAsync(f.Token);
        var inactive = f.State.PermissionRows.Single(row => !row.CanReviewRemoval);
        f.State.SelectedPermission = inactive;
        await f.State.InspectAsync(f.Token);
        f.State.InspectionOverview.Should().Contain("Always · Revoked");
        f.State.HasActiveInspection.Should().BeFalse();
        f.State.SetPermissionSelection([inactive, f.State.PermissionRows[0]]);
        f.State.HasExactBatchSelection.Should().BeFalse();
        f.State.SelectedPermission = f.State.PermissionRows.Single(row => row.Kind is "Read a web page");
        await f.State.InspectAsync(f.Token);
        f.State.InspectionOverview.Should().Contain("One use. Only the originally approved address.");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OnlyACompleteUnfilteredActiveInventoryCanShowTheEmptyScope(bool named)
    {
        await using var f = new Fixture(managementView: true, managementSession: named ? new(Guid.NewGuid()) : null);
        f.Store.Current = null;
        f.State.IsVerifiedEmpty.Should().BeFalse();
        f.Store.BeforePage = () =>
        {
            f.State.Message.Should().StartWith("Reading saved permissions");
            f.State.IsVerifiedEmpty.Should().BeFalse();
            f.State.PermissionTypes.Should().OnlyContain(type => !type.HasCount);
        };
        await f.State.RefreshAsync(f.Token);
        var empty = named ? "No permissions saved for this conversation."
            : "No saved permissions on this device. Choose Always when Kora asks about an action to save one here.";
        f.State.Message.Should().Be(empty);
        f.State.IsVerifiedEmpty.Should().BeTrue();
        f.State.PermissionTypes.Should().OnlyContain(type => !type.ShowSection);
        f.State.PermissionSearch = "folder";
        f.State.Message.Should().Be("No saved permissions match this view.");
        f.State.IsVerifiedEmpty.Should().BeFalse();
        f.State.PermissionSearch = string.Empty;
        f.State.Message.Should().Be(empty);
        f.State.IsVerifiedEmpty.Should().BeTrue();
        f.State.ScopeFilter = "Never";
        await f.State.RefreshAsync(f.Token);
        f.State.IsVerifiedEmpty.Should().BeFalse();
        f.State.Message.Should().Be("No saved permissions match this view.");
        f.State.ClearFilters();
        f.Store.Next = new("store", 1, new string('a', 64), Guid.NewGuid());
        await f.State.RefreshAsync(f.Token);
        f.State.IsVerifiedEmpty.Should().BeFalse();
        f.State.PermissionSearch = "script";
        f.State.NextCommand.CanExecute(null).Should().BeTrue();
        f.State.Message.Should().Be("Choose Next page to check more saved records.");
        f.State.ClearFilters();
        f.Store.Next = null;
        f.State.ActionIdFilter = "script.run";
        await f.State.RefreshAsync(f.Token);
        f.State.IsVerifiedEmpty.Should().BeFalse();
        f.State.Message.Should().Be("No saved permissions match this view.");
    }

    [Theory]
    [InlineData(SessionPermissionLevel.ReviewAll, "Review all. Kora uses these permissions and asks you")]
    [InlineData(SessionPermissionLevel.ModelReview, "Model review. Kora uses these permissions.")]
    [InlineData(SessionPermissionLevel.ApproveAll, "Approve all. Eligible actions run without asking and each one is recorded. Kora still asks before running a script it wrote")]
    public async Task ConversationExplainsWhatItsApprovalLevelDoesOnlyWhileTheListIsCurrent(SessionPermissionLevel level, string expected)
    {
        await using var f = new Fixture(managementView: true, managementSession: new(Guid.NewGuid()), automatic: true);
        f.PermissionStore!.Policy = f.PermissionStore.Policy with { Level = level };
        f.State.HasApprovalSummary.Should().BeFalse();
        await f.State.RefreshAsync(f.Token);
        f.State.ApprovalSummary.Should().Contain(expected);
        f.State.HasApprovalSummary.Should().BeTrue();
        f.Store.BeforePage = () => throw new IOException("private detail");
        f.State.RefreshCommand.Execute(null);
        f.State.Message.Should().Contain("couldn't read");
        f.State.HasApprovalSummary.Should().BeFalse();
        f.State.ApprovalSummary.Should().BeEmpty();
    }

    [Fact]
    public async Task SavedPermissionsDoNotDescribeAnotherConversationsApprovalLevel()
    {
        await using var f = new Fixture(managementView: true, automatic: true);
        await f.State.RefreshAsync(f.Token);
        f.State.HasApprovalSummary.Should().BeFalse();
    }

    [Fact]
    public async Task FailedOrPrivateInventoryRetiresThePreviousVerifiedEmptyResult()
    {
        await using var f = new Fixture(managementView: true);
        f.Store.Current = null;
        await f.State.RefreshAsync(f.Token);
        f.State.IsVerifiedEmpty.Should().BeTrue();
        f.Store.BeforePage = () => throw new IOException("private detail");
        f.State.RefreshCommand.Execute(null);
        f.State.IsVerifiedEmpty.Should().BeFalse();
        f.State.Message.Should().Contain("couldn't read").And.Contain("Refresh").And.NotContain("private detail");
        f.State.PermissionTypes.Should().OnlyContain(type => !type.HasCount);
        f.Access.CanInspect = false;
        f.State.RefreshCommand.Execute(null);
        f.State.Message.Should().StartWith("Permissions are private.");
        f.State.PermissionTypes.Should().OnlyContain(type => !type.HasCount);
        f.State.IsVerifiedEmpty.Should().BeFalse();
        f.State.RetirePresentation();
        f.State.Message.Should().Contain("hid the private list");
        f.State.IsVerifiedEmpty.Should().BeFalse();
    }

    [Fact]
    public async Task PageSearchReheadsMatchesAndRetiresHiddenReviewsWithoutReadingOrChangingGrants()
    {
        await using var f = new Fixture(managementView: true);
        f.Store.Additional = [ExactCopy(f.Preview, "script.run", OperationGrantScope.Never,
            new(PermissionGrantArtifactKind.Tool, label: "Tidy photos"))];
        await f.State.RefreshAsync(f.Token);
        var first = f.State.PermissionRows[0];
        f.State.SelectedPermission = first;
        await f.State.ReviewRowRemovalAsync(first, f.Token);
        f.State.HasRemovalReview.Should().BeTrue();
        f.State.PermissionSearch = "PHOTO never device";
        f.State.PermissionRows.Should().ContainSingle().Which.ScopeHeading.Should().Be("Across conversations on this device");
        f.State.HasRemovalReview.Should().BeFalse();
        f.State.SelectedPermission.Should().BeNull();
        f.State.PermissionType = f.State.PermissionTypes.Single(type => type.Label is "Websites");
        f.State.PermissionType.Label.Should().Be("All types");
        f.State.PermissionSearch = "not present";
        f.State.PermissionRows.Should().BeEmpty();
        f.State.Message.Should().Be("Nothing on this page matches your search. Clear the search to see every permission on this page.");
        f.State.PermissionTypes.Skip(1).Should().OnlyContain(type => !type.ShowSection && type.HasCount && type.Rows.IsEmpty);
        f.State.PermissionSearch = "photo";
        f.State.PermissionType = f.State.PermissionTypes.Single(type => type.Label is "Scripts");
        var row = f.State.PermissionRows.Single();
        row.Name.Should().Be("Tidy photos");
        row.Effect.Should().Be("Never allow");
        f.State.SelectedPermission = row;
        await f.State.InspectAsync(f.Token);
        f.State.HasRemovalReview.Should().BeFalse();
        f.State.InspectionLimits.Should().Contain("Only this exact script");
        f.State.CanRevoke.Should().BeFalse();
        (await f.State.IsCurrentComponentAsync(first, f.Token)).Should().BeFalse();
        (await f.State.IsCurrentComponentAsync(row, f.Token)).Should().BeTrue();
        f.Store.BeforeRead = () => f.Access.ControlRevision++;
        (await f.State.IsCurrentComponentAsync(row, f.Token)).Should().BeFalse();
        f.State.RetirePresentation();
        f.State.PermissionSearch.Should().BeEmpty();
        f.State.PermissionType.Label.Should().Be("All types");
        f.Store.Pages.Should().Be(1);
        f.Store.Revokes.Should().Be(0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task NativeRemovalIsAnIndependentDecisionOnTheDisplayedSelection(bool batch)
    {
        await using var f = new Fixture(managementView: true);
        f.Store.Additional = [ExactCopy(f.Preview, "script.program", OperationGrantScope.Never)];
        await f.State.RefreshAsync(f.Token);
        var row = f.State.PermissionRows[0];
        f.State.SelectedPermission = row;
        var confirm = batch ? f.State.ConfirmBatchRemovalCommand : f.State.RevokeCommand;
        if (batch)
        {
            f.State.SetPermissionSelection(f.State.PermissionRows);
            await f.State.PreviewBatchAsync(f.Token);
        }
        else { await f.State.ReviewRowRemovalAsync(row, f.Token); }
        f.Store.Revokes.Should().Be(0);
        f.State.Reviewed.Should().BeFalse();
        f.State.BatchReviewed.Should().BeFalse();
        confirm.CanExecute(null).Should().BeTrue();
        await confirm.ExecuteAsync();
        f.Store.Revokes.Should().Be(1);
        f.State.Message.Should().Contain("verified");
        f.State.PermissionRows.Should().BeEmpty();
        confirm.CanExecute(null).Should().BeFalse();
        f.Store.Additional[0].Grant.Status.Should().Be(batch ? OperationGrantStatus.Revoked : OperationGrantStatus.Active);
    }

    [Fact]
    public async Task NativeBatchMustNotFollowAFilteredSelectionOrTurnALostReadbackIntoSuccess()
    {
        await using var f = new Fixture(managementView: true);
        f.Store.Additional = [ExactCopy(f.Preview, "script.web", OperationGrantScope.Perpetual,
            new(PermissionGrantArtifactKind.Uri, label: "example.net"))];
        await f.State.RefreshAsync(f.Token);
        f.State.SetPermissionSelection(f.State.PermissionRows);
        await f.State.PreviewBatchCommand.ExecuteAsync();
        var confirm = f.State.ConfirmBatchRemovalCommand;
        confirm.CanExecute(null).Should().BeTrue();
        f.State.PermissionSearch = "example";
        await confirm.ExecuteAsync();
        f.Store.Revokes.Should().Be(0);
        f.State.PermissionSearch = "";
        f.State.SetPermissionSelection(f.State.PermissionRows);
        await f.State.PreviewBatchCommand.ExecuteAsync();
        f.Store.AfterRevoke = () => f.Store.ReadFailure = new IOException("private body");
        var remove = () => confirm.ExecuteAsync();
        var exception = (await remove.Should().ThrowAsync<IOException>()).Which;
        f.State.ReportFailure(exception);
        f.State.Message.Should().Contain("may have been saved").And.NotContain("private body");
        f.Store.Revokes.Should().Be(1);
        confirm.CanExecute(null).Should().BeFalse();
        f.State.PermissionRows.Should().BeEmpty();
    }

    [Fact]
    public async Task ReviewAndComponentAccessRejectTargetSubstitutionEvenWhenExecutionBindingIsEqual()
    {
        await using var f = new Fixture(managementView: true);
        await f.State.RefreshAsync(f.Token);
        var row = f.State.PermissionRows.Single();
        f.State.SelectedPermission = row;
        var changed = Target(f.Preview, PermissionGrantArtifactKind.Tool, CustomizationScope.User, "Different tool");
        f.Store.Current = changed with { Grant = changed.Grant with { Id = f.Preview.Grant.Id } };
        (await f.State.IsCurrentComponentAsync(row, f.Token)).Should().BeFalse();
        await f.State.ReviewRowRemovalAsync(row, f.Token);
        f.State.HasRemovalReview.Should().BeFalse();
        f.State.CanRevoke.Should().BeFalse();
        f.Store.Revokes.Should().Be(0);
    }

    [Fact]
    public async Task LegacyInventoryConstructionHasNoImplicitUriManagementAndUsesTheUnfilteredQuery()
    {
        await using var f = new Fixture();
        using var model = new ExactGrantsViewModel(f.Store, f.Control, f.Access, () => true,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ExactGrantsViewModel>.Instance);
        model.PermissionContext.Should().Be("Retained grant inventory");
        model.StatusFilter.Should().Be("Any");
        model.CanChangeUriRules.Should().BeFalse();
        await model.RefreshAsync(f.Token);
        f.Store.LastQuery.Should().Be(ExactGrantQuery.Unfiltered);
        model.Records.Should().ContainSingle();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ExactInspectionDisplaysRecordedTargetWithoutInventingMissingOwnership(bool knownScope)
    {
        await using var f = new Fixture();
        var typed = Target(f.Preview, PermissionGrantArtifactKind.Tool, knownScope ? CustomizationScope.User : null);
        f.Store.Current = typed;
        await f.State.RefreshAsync(f.Token);
        f.State.Selected = f.State.Records.Single();
        await f.State.InspectAsync(f.Token);
        f.State.Inspection.Should().Contain("Target artefact type: Tool")
            .And.Contain("artefact scope: " + (knownScope ? "User" : "Unknown"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ManagementViewsCannotOptBackIntoRemovedOrSpentDecisions(bool sessionView)
    {
        HostId<SessionIdentity>? session = sessionView ? new(Guid.NewGuid()) : null;
        await using var f = new Fixture(managementView: true, managementSession: session);
        f.State.PermissionContext.Should().Be(sessionView ? "Only in Unnamed conversation" : "Across conversations on this device");
        var once = ExactCopy(f.Preview, "script.run", OperationGrantScope.Once);
        var removed = ExactCopy(f.Preview, "script.web", OperationGrantScope.Perpetual);
        f.Store.Additional = [once, once with { Grant = once.Grant with { Id = new(Guid.NewGuid()), Status = OperationGrantStatus.Consumed } },
            removed with { Grant = removed.Grant.Revoke("removed") }];
        await f.State.RefreshAsync(f.Token);
        f.Store.LastQuery.Should().Be(new ExactGrantQuery(sessionView ? OperationGrantScope.Session : null, status: OperationGrantStatus.Active,
            managementView: true, managementSession: session));
        f.State.SelectedPermission = f.State.PermissionRows[0];
        f.State.StatusFilter = "Revoked";
        f.State.PermissionRows.Should().BeEmpty();
        f.State.SelectedPermission.Should().BeNull();
        await f.State.RefreshAsync(f.Token);
        f.Store.LastQuery.Should().Be(new ExactGrantQuery(sessionView ? OperationGrantScope.Session : null, status: OperationGrantStatus.Active,
            managementView: true, managementSession: session));
        f.State.Records.Should().Equal(f.Preview);
        f.State.PermissionRows.Should().ContainSingle();
        f.State.ClearFilters();
        f.State.StatusFilter.Should().Be("Active");
        await f.State.RefreshAsync(f.Token);
        f.Store.LastQuery!.Status.Should().Be(OperationGrantStatus.Active);
    }

    [Fact]
    public async Task SharedInventoryListsRecordedTargetsFlatWithoutReadsWritesOrReordering()
    {
        var preferences = new UriPreferences { Settings = PreapprovedUriSettings.Create(["https://example.com/*"]) };
        var audit = new UriAudit();
        await using var f = new Fixture(uris: new PreapprovedUriConfigurationService(preferences, audit));
        var builtin = Target(f.Preview, PermissionGrantArtifactKind.Tool, CustomizationScope.BuiltIn);
        var skill = Target(f.Preview, PermissionGrantArtifactKind.Skill, CustomizationScope.Kora);
        var prompt = Target(f.Preview, PermissionGrantArtifactKind.Prompt, CustomizationScope.User);
        f.Store.Additional = [prompt, builtin, skill];
        f.Store.Next = new("store", 1, new string('a', 64), Guid.NewGuid());
        await f.State.RefreshAsync(f.Token);
        var source = f.State.Records;
        var reads = f.Store.Pages;
        f.State.PermissionRows.Should().HaveCount(5).And.OnlyContain(row => !row.HasScopeHeading);
        f.State.PermissionRows[0].Name.Should().Be("Recorded target unavailable");
        f.State.PermissionRows.Select(row => row.Grant.Name)
            .Should().Equal(source.Select(item => item.Grant.Id.Value.ToString("D")).Append("https://example.com/*"));
        var website = f.State.PermissionRows[^1];
        website.Kind.Should().Be("Website rule");
        website.Limits.Should().Contain("Reading a page needs separate permission");
        f.State.Records.Should().Equal(source);
        f.Store.Pages.Should().Be(reads);
        f.Store.Revokes.Should().Be(0);
        preferences.Saves.Should().Be(0);
        audit.Events.Should().BeEmpty();
        await f.State.NextAsync(f.Token);
        f.Store.LastCursor.Should().BeSameAs(f.Store.Next);
        f.State.Dispose();
        f.State.PermissionRows.Should().BeEmpty();
    }

    [Fact]
    public async Task RefreshRetiresSelectionAndRejectsForeignRows()
    {
        await using var f = new Fixture();
        await f.State.RefreshAsync(f.Token);
        var row = f.State.PermissionRows.Single();
        f.State.SelectedPermission = row;
        f.State.SelectedPermission = row;
        f.State.SelectedPermission = null;
        f.State.SelectedPermission = row;
        f.State.SetPermissionSelection([row]);
        await f.State.PreviewBatchAsync(f.Token);
        f.State.BatchReviewed = true;
        await f.State.RefreshAsync(f.Token);
        f.State.SelectedPermission.Should().BeNull();
        f.State.CanRevokeBatch.Should().BeFalse();
        f.State.CanRevoke.Should().BeFalse();
        f.Store.Revokes.Should().Be(0);
        f.State.Invoking(state => state.SelectedPermission = row).Should().Throw<InvalidOperationException>();
        f.State.Invoking(state => state.SetPermissionSelection([row])).Should().Throw<InvalidOperationException>();
        var current = f.State.PermissionRows.Single();
        f.State.Invoking(state => state.SetPermissionSelection([current, current])).Should().Throw<InvalidOperationException>();
        f.State.ReportFailure(new IOException("private"));
        f.State.PermissionRows.Should().BeEmpty();
    }

    [Fact]
    public async Task AddingAWebsiteRuleRevealsTheOtherwiseHiddenWebsitesSectionUntilCancelled()
    {
        var preferences = new UriPreferences();
        await using var f = new Fixture(uris: new PreapprovedUriConfigurationService(preferences, new UriAudit()), managementView: true);
        f.Store.Current = null;
        await f.State.RefreshAsync(f.Token);
        var model = f.State;
        model.IsVerifiedEmpty.Should().BeTrue();
        model.Websites.ShowSection.Should().BeFalse();
        model.CanManageWebsiteRules.Should().BeTrue();
        model.BeginWebsiteRule();
        model.Websites.ShowSection.Should().BeTrue();
        model.Websites.IsExpanded.Should().BeTrue();
        model.CancelWebsiteRule();
        model.Websites.ShowSection.Should().BeFalse();
        preferences.Saves.Should().Be(0);
    }

    [Fact]
    public async Task WebsiteEditorChecksTheAddressBeforeAllowingAnExplicitAddAndRetiresPrivateInput()
    {
        var preferences = new UriPreferences { Settings = PreapprovedUriSettings.Create(["https://example.com/*"]) };
        var audit = new UriAudit();
        await using var f = new Fixture(uris: new PreapprovedUriConfigurationService(preferences, audit), managementView: true);
        await f.State.RefreshAsync(f.Token);
        var model = f.State;
        model.EditingWebsiteRule.Should().BeFalse();
        model.Websites.IsExpanded.Should().BeTrue();
        model.BeginWebsiteRule();
        model.EditingWebsiteRule.Should().BeTrue();
        model.AddUriRuleCommand.CanExecute(null).Should().BeFalse();
        model.UriPatternInput = "https://name@example.org/path";
        model.HasWebsiteRuleError.Should().BeTrue();
        model.WebsiteRuleError.Should().NotContain("name@example.org");
        await model.AddUriRuleCommand.ExecuteAsync();
        model.UriPatternInput = "HTTPS://EXAMPLE.COM:443/*";
        model.WebsiteRuleError.Should().Contain("already saved");
        await model.AddUriRuleCommand.ExecuteAsync();
        model.UriPatternInput = "https://valid.example.org/";
        model.AddUriRuleCommand.CanExecute(null).Should().BeTrue();
        model.CancelWebsiteRule();
        model.UriPatternInput.Should().BeEmpty();
        model.EditingWebsiteRule.Should().BeFalse();
        model.BeginWebsiteRule();
        model.UriPatternInput = "https://valid.example.org/";
        f.Access.CanInspect = false;
        model.SynchronizeAuthority();
        model.EditingWebsiteRule.Should().BeFalse();
        model.WebsiteRuleUnavailable.Should().BeTrue();
        model.UriPatternInput.Should().BeEmpty();
        model.Invoking(state => state.BeginWebsiteRule()).Should().Throw<InvalidOperationException>();
        preferences.Saves.Should().Be(0);
        audit.Events.Should().BeEmpty();
    }

    [Fact]
    public async Task WebsiteAdmissionRecoveryDoesNotRestoreAnEditorOrReviveAConfirmation()
    {
        await using var f = new Fixture();
        var preferences = new UriPreferences { Settings = PreapprovedUriSettings.Create(["https://example.com/*"]) };
        var audit = new UriAudit();
        var pending = false;
        using var model = new ExactGrantsViewModel(f.Store, f.Control, f.Access, () => f.Eligible,
            NullLogger<ExactGrantsViewModel>.Instance, new(f.Store, new PreapprovedUriConfigurationService(preferences, audit)),
            () => !pending, managementView: true, uriBlocker: () => pending ? "Answer the Details question in Chat." : null);
        await model.RefreshAsync(f.Token);
        var row = model.PermissionRows.Single(item => item.Grant is UriPermissionGrant);
        model.SelectedPermission = row;
        await model.ReviewRowRemovalAsync(row, f.Token);
        model.CanConfirmUriRemoval.Should().BeTrue();
        var states = new List<bool>();
        model.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(model.CanChangeUriRules)) { states.Add(model.CanChangeUriRules); }
        };
        pending = true;
        model.SynchronizeAuthority();
        model.WebsiteRuleBlocker.Should().Contain("Details question");
        model.HasUriRemoval.Should().BeFalse();
        pending = false;
        model.SynchronizeAuthority();
        states.Should().Equal(false, true);
        model.WebsiteRuleBlocker.Should().BeNull();
        model.RemoveUriRuleCommand.CanExecute(null).Should().BeFalse();
        model.BeginWebsiteRule();
        model.UriPatternInput = "https://unused.example/*";
        f.Access.CanControl = false;
        model.SynchronizeAuthority();
        f.Access.CanControl = true;
        model.SynchronizeAuthority();
        model.CanChangeUriRules.Should().BeTrue();
        model.EditingWebsiteRule.Should().BeFalse();
        model.UriPatternInput.Should().BeEmpty();
        model.AddUriRuleCommand.CanExecute(null).Should().BeFalse();
        model.ReportInventoryFailure(new IOException("private"));
        model.SynchronizeAuthority();
        model.CanChangeUriRules.Should().BeFalse();
        model.WebsiteRuleBlocker.Should().BeNull();
        model.Message.Should().Contain("couldn't read").And.NotContain("private");
        f.Store.Pages.Should().Be(1);
        preferences.Saves.Should().Be(0);
        audit.Events.Should().BeEmpty();
    }

    [Fact]
    public async Task UriRulesUseSharedInventoryAndExistingAuditedPolicyWithoutJoiningExactBatches()
    {
        var preferences = new UriPreferences();
        var audit = new UriAudit();
        var policy = new PreapprovedUriConfigurationService(preferences, audit);
        await using var f = new Fixture(uris: policy);
        await f.InspectAsync();
        f.State.Reviewed = true;
        f.State.UriPatternInput = "HTTPS://EXAMPLE.COM:443/*";
        await f.State.AddUriRuleCommand.ExecuteAsync();
        policy.IsPreapproved(new("https://example.com/page")).Should().BeTrue();
        f.State.Reviewed.Should().BeFalse();
        f.State.UriPatternInput.Should().BeEmpty();
        f.State.Message.Should().Contain("saved and read back");
        audit.Events.Select(item => item.Outcome).Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded);
        audit.Events.Should().OnlyContain(item => item.Initiator == SecurityAuditInitiator.LocalUser
            && string.Equals(item.ActionId, "configuration.preapproved-uri", StringComparison.Ordinal));
        var uriRow = f.State.PermissionRows.Single(row => row.Grant is UriPermissionGrant);
        f.State.SelectedPermission = uriRow;
        f.State.SetPermissionSelection([uriRow]);
        f.State.CanRemoveUriRule.Should().BeTrue();
        f.State.InspectCommand.CanExecute(null).Should().BeFalse();
        f.State.PreviewBatchCommand.CanExecute(null).Should().BeFalse();
        f.State.CanRevoke.Should().BeFalse();
        var exact = f.State.PermissionRows.Single(row => row.Grant is ExactOperationPermissionGrant);
        f.State.SetPermissionSelection([uriRow, exact]);
        f.State.CanRemoveUriRule.Should().BeFalse();
        f.State.PreviewBatchCommand.CanExecute(null).Should().BeFalse();
        f.State.SetPermissionSelection([uriRow]);
        await f.State.ReviewRowRemovalAsync(uriRow, f.Token);
        f.State.UriRemovalReview.Should().Contain("https://example.com/*").And.Contain("Page permissions and running work are unchanged.");
        preferences.Saves.Should().Be(1);
        await f.State.RemoveUriRuleCommand.ExecuteAsync();
        policy.IsPreapproved(new("https://example.com/page")).Should().BeFalse();
        f.State.PermissionRows.Should().ContainSingle();
        f.Store.Revokes.Should().Be(0);
        preferences.Saves.Should().Be(2);
        f.State.Dispose();
        f.State.PermissionRows.Should().BeEmpty();
        f.State.UriPatternInput.Should().BeEmpty();
        f.State.CanChangeUriRules.Should().BeFalse();
    }

    [Fact]
    public async Task WebsiteRuleRemovalRequiresFreshReviewAndRetiresOnCancelOrSelectionChange()
    {
        var preferences = new UriPreferences { Settings = PreapprovedUriSettings.Create(["https://example.com/*"]) };
        var audit = new UriAudit();
        await using var f = new Fixture(uris: new PreapprovedUriConfigurationService(preferences, audit));
        await f.State.RefreshAsync(f.Token);
        var row = f.State.PermissionRows.Single(item => item.Grant is UriPermissionGrant);
        f.State.SelectedPermission = row;
        var confirm = () => f.State.RemoveUriRuleAsync(f.Token);
        await confirm.Should().ThrowAsync<InvalidOperationException>();
        await f.State.ReviewRowRemovalAsync(row, f.Token);
        f.State.CanConfirmUriRemoval.Should().BeTrue();
        await f.State.CancelRemovalCommand.ExecuteAsync();
        await confirm.Should().ThrowAsync<InvalidOperationException>();
        await f.State.ReviewRowRemovalAsync(row, f.Token);
        f.State.SelectedPermission = f.State.PermissionRows.Single(item => item.Grant is ExactOperationPermissionGrant);
        f.State.UriRemovalReview.Should().BeEmpty();
        await confirm.Should().ThrowAsync<InvalidOperationException>();
        preferences.Saves.Should().Be(0);
        audit.Events.Should().BeEmpty();
        f.Store.Revokes.Should().Be(0);
    }

    [Fact]
    public async Task WebsiteRuleConfirmationIsNeverOfferedForTheNextSelectedRuleWhileSelectionChanges()
    {
        var preferences = new UriPreferences
        { Settings = PreapprovedUriSettings.Create(["https://example.com/*", "https://example.org/*"]) };
        var audit = new UriAudit();
        var policy = new PreapprovedUriConfigurationService(preferences, audit);
        await using var f = new Fixture(uris: policy);
        await f.State.RefreshAsync(f.Token);
        var rules = f.State.PermissionRows.Where(item => item.Grant is UriPermissionGrant).ToArray();
        f.State.SelectedPermission = rules[0];
        await f.State.ReviewRowRemovalAsync(rules[0], f.Token);
        f.State.CanConfirmUriRemoval.Should().BeTrue();
        bool? reviewPending = null;
        bool? offered = null;
        f.State.PropertyChanged += (_, args) =>
        {
            if (!string.Equals(args.PropertyName, nameof(ExactGrantsViewModel.SelectedPermission), StringComparison.Ordinal)) { return; }
            reviewPending = f.State.HasUriRemoval;
            offered = f.State.CanConfirmUriRemoval;
        };
        f.State.SelectedPermission = rules[1];
        reviewPending.Should().BeTrue();
        offered.Should().BeFalse();
        f.State.HasUriRemoval.Should().BeFalse();
        f.State.CanConfirmUriRemoval.Should().BeFalse();
        var confirm = () => f.State.RemoveUriRuleAsync(f.Token);
        await confirm.Should().ThrowAsync<InvalidOperationException>();
        policy.IsPreapproved(new("https://example.com/page")).Should().BeTrue();
        policy.IsPreapproved(new("https://example.org/page")).Should().BeTrue();
        preferences.Saves.Should().Be(0);
        audit.Events.Should().BeEmpty();
        f.Store.Revokes.Should().Be(0);
    }

    [Theory]
    [InlineData("other-rule")]
    [InlineData("exact")]
    [InlineData("multiple")]
    [InlineData("inspect")]
    [InlineData("control")]
    [InlineData("website-control")]
    public async Task WebsiteRuleReviewRechecksTheOriginalRuleAfterCancellingEarlierReviews(string change)
    {
        var preferences = new UriPreferences
        { Settings = PreapprovedUriSettings.Create(["https://example.com/*", "https://example.org/*"]) };
        var audit = new UriAudit();
        var policy = new PreapprovedUriConfigurationService(preferences, audit);
        await using var f = new Fixture(uris: policy);
        await f.State.RefreshAsync(f.Token);
        var rules = f.State.PermissionRows.Where(item => item.Grant is UriPermissionGrant).ToArray();
        var row = rules[0];
        f.State.SelectedPermission = row;
        var changed = false;
        f.State.PropertyChanged += (_, args) =>
        {
            if (changed || !string.Equals(args.PropertyName, nameof(ExactGrantsViewModel.Message), StringComparison.Ordinal)) { return; }
            changed = true;
            switch (change)
            {
                case "other-rule": f.State.SelectedPermission = rules[1]; break;
                case "exact": f.State.SelectedPermission = f.State.PermissionRows.Single(item => item.Grant is ExactOperationPermissionGrant); break;
                case "multiple": f.State.SetPermissionSelection(rules); break;
                case "inspect": f.Access.CanInspect = false; break;
                case "control": f.Access.CanControl = false; break;
                default: f.UriEligible = false; break;
            }
        };
        var review = () => f.State.ReviewRowRemovalAsync(row, f.Token);
        await review.Should().ThrowAsync<InvalidOperationException>().WithMessage("Select one current website rule*");
        changed.Should().BeTrue();
        f.State.HasUriRemoval.Should().BeFalse();
        f.State.UriRemovalReview.Should().BeEmpty();
        f.State.CanConfirmUriRemoval.Should().BeFalse();
        policy.IsPreapproved(new("https://example.com/page")).Should().BeTrue();
        policy.IsPreapproved(new("https://example.org/page")).Should().BeTrue();
        preferences.Saves.Should().Be(0);
        audit.Events.Should().BeEmpty();
        f.Store.Revokes.Should().Be(0);
    }

    [Fact]
    public async Task RowRemovalRejectsChangedExactGrantAndCannotConfirmIt()
    {
        await using var f = new Fixture();
        await f.State.RefreshAsync(f.Token);
        var row = f.State.PermissionRows.Single();
        f.State.SelectedPermission = row;
        f.Store.Current = f.Preview with { Grant = f.Preview.Grant.Revoke("changed") };
        await f.State.ReviewRowRemovalAsync(row, f.Token);
        f.State.Message.Should().Contain("changed or is no longer available");
        f.State.HasInspection.Should().BeFalse();
        f.State.CanRevoke.Should().BeFalse();
        f.Store.Revokes.Should().Be(0);
    }

    [Fact]
    public async Task RowRemovalOfAnUnchangedExactGrantShowsItForCheckingWithoutRemovingIt()
    {
        await using var f = new Fixture();
        await f.State.RefreshAsync(f.Token);
        var row = f.State.PermissionRows.Single();
        f.State.SelectedPermission = row;
        f.State.HasActiveInspection.Should().BeFalse();
        await f.State.ReviewRowRemovalAsync(row, f.Token);
        f.State.Message.Should().Be("Check the permission before confirming removal.");
        f.State.HasInspection.Should().BeTrue();
        f.State.HasActiveInspection.Should().BeTrue();
        f.State.InspectionOverview.Should().EndWith("Removing this permission prevents its future use. It doesn't stop or undo running work.");
        f.Store.Revokes.Should().Be(0);
    }

    [Fact]
    public async Task ChangingAHistoryFilterKeepsTheInspectedRecordReadableButNoLongerOffersRemoval()
    {
        await using var f = new Fixture();
        await f.InspectAsync();
        f.State.HasActiveInspection.Should().BeTrue();
        f.State.HistoryTaskId = "task-1";
        f.State.HasInspection.Should().BeTrue();
        f.State.HasActiveInspection.Should().BeFalse();
        f.State.InspectionOverview.Should().Be("Recorded target unavailable — Action permission. Always. Across conversations on this device.");
        f.State.CanRevoke.Should().BeFalse();
        f.Store.Revokes.Should().Be(0);
    }

    [Fact]
    public async Task SessionInventoryExcludesDevicePermissionsAndOnlyShowsPopulatedSections()
    {
        await using var f = new Fixture();
        var target = f.Preview.Grant.ApprovedProposal.Request.SessionId;
        var preferences = new UriPreferences { Settings = PreapprovedUriSettings.Create(["https://example.com/*"]) };
        using var state = new ExactGrantsViewModel(f.Store, f.Control, f.Access, () => true,
            NullLogger<ExactGrantsViewModel>.Instance, new(f.Store, new PreapprovedUriConfigurationService(preferences, new UriAudit())),
            () => true, managementView: true, managementSession: target,
            managementSessionName: "Project notes");
        var session = f.Preview with
        {
            Grant = f.Preview.Grant with { Id = new(Guid.NewGuid()), Scope = OperationGrantScope.Session },
        };
        f.Store.Additional = [session];
        await state.RefreshAsync(f.Token);
        state.Records.Should().Equal(session);
        state.PermissionRows.Should().ContainSingle().Which.Limits.Should().Be("This conversation");
        state.PermissionTypes.Skip(1).Where(type => type.ShowSection).Should().ContainSingle().Which.Label.Should().Be("Other actions");
        state.CanManageWebsiteRules.Should().BeFalse();
        state.CanChangeUriRules.Should().BeFalse();
        state.AddUriRuleCommand.CanExecute(null).Should().BeFalse();
        state.PermissionContext.Should().Be("Only in Project notes");
        state.PermissionRows.Should().OnlyContain(row => string.Equals(row.Name, "Recorded target unavailable", StringComparison.Ordinal));
        f.Store.Pages.Should().Be(1);
        f.Store.Revokes.Should().Be(0);
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("control")]
    [InlineData("original-uri-admission")]
    [InlineData("missing-policy")]
    public async Task UriManagementPreservesExistingHostAdmissionAndNeverMutatesExactGrants(string change)
    {
        var preferences = new UriPreferences();
        var policy = new PreapprovedUriConfigurationService(preferences, new UriAudit());
        await using var f = new Fixture(uris: change is "missing-policy" ? null : policy);
        f.State.UriPatternInput = "https://example.com/*";
        if (change is "owner") { f.Eligible = false; }
        if (change is "control") { f.Access.CanControl = false; }
        if (change is "original-uri-admission") { f.UriEligible = false; }
        f.State.SynchronizeAuthority();
        f.State.CanChangeUriRules.Should().BeFalse();
        await f.State.AddUriRuleCommand.ExecuteAsync();
        preferences.Saves.Should().Be(0);
        f.Store.Revokes.Should().Be(0);
    }

    [Fact]
    public async Task SharedUriManagementRejectsAmbientAuthorityChangedAdmissionAndInvalidPatterns()
    {
        var preferences = new UriPreferences();
        var audit = new UriAudit();
        await using var f = new Fixture();
        var service = new PermissionGrantManagementService(f.Store, new PreapprovedUriConfigurationService(preferences, audit));
        var calls = 0;
        service.Invoking(item => item.AddUriRule("https://example.com/*", () => ++calls == 1))
            .Should().Throw<InvalidOperationException>();
        service.Invoking(item => item.AddUriRule("not-an-address", () => true)).Should().Throw<ArgumentException>();
        service.Invoking(item => item.AddUriRule("https://example.com/*", () => false)).Should().Throw<InvalidOperationException>();
        using (var activity = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem), HostActivityLayer.Application, HostOperation.Request))
        {
            service.Invoking(item => item.AddUriRule("https://example.com/*", () => true)).Should().Throw<InvalidOperationException>();
        }
        new PermissionGrantManagementService(f.Store).Invoking(item => item.AddUriRule("https://example.com/*", () => true))
            .Should().Throw<InvalidOperationException>();
        preferences.Saves.Should().Be(0);
        audit.Events.Should().BeEmpty();
        var cancellation = new CancellationToken(true);
        var read = () => service.ReadAsync(ExactGrantQuery.Unfiltered, null, cancellation);
        await read.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task UriWriteFailuresRemainExplicitAndNeverClaimPermissionSuccess()
    {
        var preferences = new UriPreferences { SaveFailure = new IOException("private") };
        var audit = new UriAudit();
        await using var f = new Fixture(uris: new PreapprovedUriConfigurationService(preferences, audit));
        f.State.UriPatternInput = "https://example.com/*";
        var add = () => f.State.AddUriRuleCommand.ExecuteAsync();
        await add.Should().ThrowAsync<IOException>();
        f.State.Busy.Should().BeFalse();
        f.State.Message.Should().NotContain("saved and read back");
        audit.Events.Select(item => item.Outcome).Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Failed);
        preferences.Settings.Patterns.Should().BeEmpty();
        f.Store.Revokes.Should().Be(0);
    }

    [Theory]
    [InlineData(PermissionGrantArtifactKind.Tool, "Tool")]
    [InlineData(PermissionGrantArtifactKind.Skill, "Skill")]
    [InlineData(PermissionGrantArtifactKind.Instruction, "Instruction")]
    [InlineData(PermissionGrantArtifactKind.Agent, "Agent")]
    [InlineData(PermissionGrantArtifactKind.McpServer, "MCP server")]
    [InlineData(PermissionGrantArtifactKind.Prompt, "Prompt")]
    [InlineData(PermissionGrantArtifactKind.Uri, "URI pattern")]
    [InlineData(PermissionGrantArtifactKind.FileAccess, "File access")]
    [InlineData(PermissionGrantArtifactKind.Program, "Program")]
    public async Task SharedRecordsExposeSafeExactMetadataAndHumanReadableLabels(PermissionGrantArtifactKind kind, string label)
    {
        await using var f = new Fixture();
        var exact = new ExactOperationPermissionGrant(Target(f.Preview, kind, CustomizationScope.Kora));
        exact.ArtifactType.Should().Be(label);
        exact.ArtifactScope.Should().Be("Kora");
        exact.Summary.Should().Be("bounded.read");
        exact.Detail.Should().Be("Perpetual | Active | revision 1");
        exact.Name.Should().Be(exact.Inspection.Grant.Id.Value.ToString("D"));
        new ExactOperationPermissionGrant(Target(f.Preview, kind, null, @"C:\Data")).Name.Should().Be(@"C:\Data");
        var uri = new UriPermissionGrant("HTTPS://EXAMPLE.COM:443");
        uri.Name.Should().Be("https://example.com/");
        uri.Summary.Should().Contain("preapproval");
        uri.Detail.Should().Contain("not an exact operation approval");
        uri.ArtifactScope.Should().Be("Unknown");
        new ExactOperationPermissionGrant(f.Preview).ArtifactType.Should().Be("Unknown");
        new ExactOperationPermissionGrant(f.Preview).ArtifactScope.Should().Be("Unknown");
        new ExactOperationPermissionGrant(Target(f.Preview, kind, CustomizationScope.BuiltIn)).ArtifactScope.Should().Be("Built-in");
    }

    [Fact]
    public async Task ManagementRowsNameEachPersistentPermissionInPlainLanguage()
    {
        var preferences = new UriPreferences { Settings = PreapprovedUriSettings.Create(["https://example.com/*"]) };
        var audit = new UriAudit();
        await using var f = new Fixture(uris: new PreapprovedUriConfigurationService(preferences, audit),
            managementView: true);
        var revoked = ExactCopy(f.Preview, "script.web", OperationGrantScope.Perpetual);
        f.Store.Additional =
        [
            ExactCopy(f.Preview, WebPageAccessBinding.ActionId, OperationGrantScope.Once),
            ExactCopy(f.Preview, "script.run", OperationGrantScope.Perpetual,
                new(PermissionGrantArtifactKind.Tool, CustomizationScope.BuiltIn, "Tidy photos")),
            ExactCopy(f.Preview, "script.program", OperationGrantScope.Never),
            revoked with { Grant = revoked.Grant.Revoke("changed") },
            ExactCopy(f.Preview, "skill.notes", OperationGrantScope.Perpetual, new(PermissionGrantArtifactKind.Skill)),
        ];
        await f.State.RefreshAsync(f.Token);
        f.State.PermissionRows.Select(row => (row.ScopeHeading, row.Name, row.Kind, row.Limits, row.CanReviewRemoval)).Should().Equal(
            ("Across conversations on this device", "Recorded target unavailable", "Action permission", "Always", true),
            ("Across conversations on this device", "Tidy photos", "Run a script", "Always", true),
            ("Across conversations on this device", "Recorded target unavailable", "Let a script use a program", "Never", true),
            ("Across conversations on this device", "Recorded target unavailable", "Skill permission", "Always", true),
            ("Across conversations on this device", "https://example.com/*", "Website rule", "Address match only. Reading a page needs separate permission.", true));
        f.State.PermissionTypes.Single(type => type.Label is "Programs").Rows.Should().ContainSingle().Which.Effect.Should().Be("Never allow");
        f.State.Websites.Rows.Should().ContainSingle().Which.Grant.Should().BeOfType<UriPermissionGrant>();
        f.State.ShowTechnicalDetailsByDefault.Should().BeFalse();
        f.State.CanManageWebsiteRules.Should().BeTrue();
        f.Store.Revokes.Should().Be(0);
        preferences.Saves.Should().Be(0);
        audit.Events.Should().BeEmpty();
    }

    [Fact]
    public async Task InspectionAndBatchOverviewsStateScopeAndWhatRemovalLeavesUnchanged()
    {
        await using var f = new Fixture(managementView: true);
        var revoked = ExactCopy(f.Preview, "script.run", OperationGrantScope.Perpetual);
        f.Store.Additional =
        [
            ExactCopy(f.Preview, "script.program", OperationGrantScope.Never,
                new(PermissionGrantArtifactKind.Tool, CustomizationScope.User, "Photo tidy")),
            revoked with { Grant = revoked.Grant.Revoke("changed") },
            ExactCopy(f.Preview, WebPageAccessBinding.ActionId, OperationGrantScope.Once),
        ];
        await f.State.RefreshAsync(f.Token);
        f.State.ShowTechnicalDetailsByDefault.Should().BeFalse();
        f.State.CanManageWebsiteRules.Should().BeFalse();
        f.State.InspectionOverview.Should().BeEmpty();
        f.State.BatchOverview.Should().BeEmpty();
        f.State.HasExactSelection.Should().BeFalse();
        var rows = f.State.PermissionRows;
        var refusal = rows.Single(row => string.Equals(row.Name, "Photo tidy", StringComparison.Ordinal));
        var current = rows.Single(row => string.Equals(row.Kind, "Action permission", StringComparison.Ordinal));
        const string device = "Across conversations on this device.";
        var refusalText = "Photo tidy — Let a script use a program. Never. " + device;
        var currentText = "Recorded target unavailable — Action permission. Always. " + device;
        f.State.SelectedPermission = refusal;
        f.State.HasExactSelection.Should().BeTrue();
        await f.State.InspectAsync(f.Token);
        f.State.HasActiveInspection.Should().BeTrue();
        f.State.InspectionOverview.Should().Be(refusalText + Environment.NewLine
            + "Removing this choice ends the saved refusal. It doesn't give the script permission or change running work.");
        f.State.SelectedPermission = current;
        await f.State.InspectAsync(f.Token);
        f.State.InspectionOverview.Should().Be(currentText + Environment.NewLine
            + "Removing this permission prevents its future use. It doesn't stop or undo running work.");
        rows.Should().HaveCount(2).And.OnlyContain(row => row.CanReviewRemoval);
        f.State.SelectedPermission = null;
        f.State.SetPermissionSelection([refusal, current]);
        f.State.HasExactSelection.Should().BeFalse();
        f.State.HasExactBatchSelection.Should().BeTrue();
        f.State.HasBatchInspection.Should().BeFalse();
        await f.State.PreviewBatchAsync(f.Token);
        f.State.HasBatchInspection.Should().BeTrue();
        f.State.BatchOverview.Should().Be(refusalText + Environment.NewLine + currentText + Environment.NewLine
            + "Remove all listed permissions together, or change none. Running work isn't stopped or undone.");
        f.Store.Revokes.Should().Be(0);
    }

    [Fact]
    public async Task OverviewNamesTheOriginalConversationOutsideAConversationView()
    {
        await using var f = new Fixture();
        f.Store.Current = f.Preview with { Grant = f.Preview.Grant with { Scope = OperationGrantScope.Session } };
        await f.InspectAsync();
        f.State.ShowTechnicalDetailsByDefault.Should().BeTrue();
        f.State.InspectionOverview.Should().Be("Recorded target unavailable — Action permission. This conversation. Original conversation."
            + Environment.NewLine + "Removing this permission prevents its future use. It doesn't stop or undo running work.");
    }

    [Theory]
    [InlineData("disposed")]
    [InlineData("busy")]
    [InlineData("scope")]
    [InlineData("inspect")]
    [InlineData("control")]
    [InlineData("native")]
    [InlineData("revoked")]
    [InlineData("unselected")]
    [InlineData("multiple")]
    public async Task RowRemovalReviewRequiresOneSelectedCurrentPermissionAndPrivateControl(string boundary)
    {
        await using var f = new Fixture();
        var revoked = ExactCopy(f.Preview, "script.run", OperationGrantScope.Perpetual);
        f.Store.Additional = [revoked with { Grant = revoked.Grant.Revoke("changed") }];
        await f.State.RefreshAsync(f.Token);
        var current = f.State.PermissionRows.Single(row => row.CanReviewRemoval);
        var row = boundary is "revoked" ? f.State.PermissionRows.Single(item => !item.CanReviewRemoval) : current;
        if (boundary is not "unselected") { f.State.SelectedPermission = row; }
        if (boundary is "multiple") { f.State.SetPermissionSelection(f.State.PermissionRows); }
        if (boundary is "inspect") { f.Access.CanInspect = false; }
        if (boundary is "control") { f.Access.CanControl = false; }
        if (boundary is "native") { f.Eligible = false; }
        if (boundary is "disposed") { f.State.Dispose(); }
        var page = new TaskCompletionSource<ExactGrantPage>(TaskCreationOptions.RunContinuationsAsynchronously);
        Task? refresh = null;
        if (boundary is "busy") { f.Store.PendingPage = page.Task; refresh = f.State.RefreshAsync(f.Token); }
        using (boundary is "scope" ? HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
            HostActivityLayer.Application, HostOperation.Request) : null)
        {
            var review = () => f.State.ReviewRowRemovalAsync(row, f.Token);
            await review.Should().ThrowAsync<InvalidOperationException>().WithMessage("Select one current permission*");
        }
        if (refresh is not null)
        {
            page.SetResult(new([f.Preview], null, 1, ScannedThrough: f.Preview.Grant.Id.Value));
            await refresh;
        }
        f.State.HasInspection.Should().BeFalse();
        f.Store.Revokes.Should().Be(0);
    }

    [Fact]
    public async Task WebsiteRuleReviewRejectsUnadmittedControlAndReportsARuleRemovedElsewhere()
    {
        var preferences = new UriPreferences { Settings = PreapprovedUriSettings.Create(["https://example.com/*"]) };
        var audit = new UriAudit();
        var policy = new PreapprovedUriConfigurationService(preferences, audit);
        await using var f = new Fixture(uris: policy);
        await f.State.RefreshAsync(f.Token);
        var row = f.State.PermissionRows.Single(item => item.Grant is UriPermissionGrant);
        f.State.SelectedPermission = row;
        f.UriEligible = false;
        var review = () => f.State.ReviewRowRemovalAsync(row, f.Token);
        await review.Should().ThrowAsync<InvalidOperationException>().WithMessage("Select one current website rule*");
        var clear = () => f.State.ClearUriRulesAsync(f.Token);
        await clear.Should().ThrowAsync<InvalidOperationException>().WithMessage("URI permission control is unavailable.");
        preferences.Saves.Should().Be(0);
        audit.Events.Should().BeEmpty();
        f.UriEligible = true;
        Kora.Application.Hosting.HostRequestRunner.Run(RequestOrigin.LocalUi,
            () => policy.Remove("https://example.com/*", SecurityAuditInitiator.LocalUser));
        await f.State.ReviewRowRemovalAsync(row, f.Token);
        f.State.Message.Should().Be("This website rule changed or was removed. Refresh before reviewing removal.");
        f.State.HasUriRemoval.Should().BeFalse();
        f.State.CanConfirmUriRemoval.Should().BeFalse();
        preferences.Saves.Should().Be(1);
        f.Store.Revokes.Should().Be(0);
    }

    [Theory]
    [InlineData("kept")]
    [InlineData("authority")]
    [InlineData("inspect")]
    [InlineData("revision")]
    [InlineData("busy")]
    public async Task WebsiteRemovalReviewIsKeptOnlyWhileItsAuthorityIsCurrentAndRetiresAfterBusyWork(string change)
    {
        var preferences = new UriPreferences { Settings = PreapprovedUriSettings.Create(["https://example.com/*"]) };
        await using var f = new Fixture(uris: new PreapprovedUriConfigurationService(preferences, new UriAudit()));
        await f.State.RefreshAsync(f.Token);
        var row = f.State.PermissionRows.Single(item => item.Grant is UriPermissionGrant);
        f.State.SelectedPermission = row;
        await f.State.ReviewRowRemovalAsync(row, f.Token);
        f.State.HasUriRemoval.Should().BeTrue();
        if (change is "busy")
        {
            bool? keptWhileBusy = null;
            preferences.OnSave = () =>
            {
                f.State.SynchronizeAuthority();
                keptWhileBusy = f.State.Busy && f.State.HasUriRemoval && !f.State.CanConfirmUriRemoval;
            };
            f.State.UriPatternInput = "https://example.org/*";
            await f.State.AddUriRuleAsync(f.Token);
            keptWhileBusy.Should().BeTrue();
            f.State.HasUriRemoval.Should().BeFalse();
            f.State.UriRemovalReview.Should().BeEmpty();
            preferences.Saves.Should().Be(1);
            f.Store.Revokes.Should().Be(0);
            return;
        }
        if (change is "authority") { f.Access.CanControl = false; }
        if (change is "inspect") { f.Access.CanInspect = false; }
        if (change is "revision") { f.Access.ControlRevision++; }
        f.State.SynchronizeAuthority();
        f.State.HasUriRemoval.Should().Be(change is "kept");
        f.State.CanConfirmUriRemoval.Should().Be(change is "kept");
        preferences.Saves.Should().Be(0);
        f.Store.Revokes.Should().Be(0);
    }

    [Theory]
    [InlineData("next-empty")]
    [InlineData("last-page-empty")]
    [InlineData("first-page-empty")]
    [InlineData("complete")]
    public async Task RefreshTellsTheUserWhereEmptyPagesLeaveTheirSearch(string page)
    {
        await using var f = new Fixture();
        if (page is "first-page-empty" or "complete")
        {
            if (page is "first-page-empty") { f.Store.Current = null; }
            await f.State.RefreshAsync(f.Token);
            f.State.PermissionRows.Should().HaveCount(page is "complete" ? 1 : 0);
            f.State.Message.Should().Be(page is "complete" ? "No more saved records in this view."
                : "No saved permissions match this view.");
            return;
        }
        var cursor = new ExactGrantCursor("store", 1, new string('a', 64), Guid.NewGuid());
        f.Store.Next = cursor;
        if (page is "next-empty")
        {
            f.Store.Current = null;
            await f.State.RefreshAsync(f.Token);
            f.State.Message.Should().Be("Choose Next page to check more saved records.");
            return;
        }
        await f.State.RefreshAsync(f.Token);
        f.State.Message.Should().Be("More saved records may match. Choose Next page to check.");
        f.Store.Current = null;
        f.Store.Next = null;
        await f.State.NextAsync(f.Token);
        f.Store.LastCursor.Should().BeSameAs(cursor);
        f.State.PermissionRows.Should().BeEmpty();
        f.State.Message.Should().Be("No matches on this last page. Choose Refresh to return to the first page.");
    }

    [Fact]
    public async Task InspectingAPermissionRemovedSinceRefreshSaysItIsUnavailable()
    {
        await using var f = new Fixture();
        await f.State.RefreshAsync(f.Token);
        f.State.Selected = f.Store.Current;
        f.Store.Current = null;
        await f.State.InspectAsync(f.Token);
        f.State.Message.Should().Be("This saved permission is unavailable. Refresh to see the current list.");
        f.State.HasInspection.Should().BeFalse();
        f.State.InspectionOverview.Should().BeEmpty();
        f.State.CanRevoke.Should().BeFalse();
    }

    [Fact]
    public async Task OriginalClearAllRemainsUriOnlyAndPublicOperationsRejectMissingSelectionAndControl()
    {
        var preferences = new UriPreferences { Settings = PreapprovedUriSettings.Create(["https://example.com/*", "https://other.example/*"]) };
        var policy = new PreapprovedUriConfigurationService(preferences, new UriAudit());
        await using var f = new Fixture(uris: policy);
        await f.State.RefreshAsync(f.Token);
        f.State.ClearUriRulesCommand.CanExecute(null).Should().BeTrue();
        var missing = () => f.State.RemoveUriRuleAsync(f.Token);
        await missing.Should().ThrowAsync<InvalidOperationException>();
        var exact = f.State.PermissionRows.Single(row => row.Grant is ExactOperationPermissionGrant);
        f.State.SetPermissionSelection([exact]);
        f.State.CanRemoveUriRule.Should().BeFalse();
        await missing.Should().ThrowAsync<InvalidOperationException>();
        f.State.SelectedPermission = exact;
        f.State.SetPermissionSelection([exact]);
        await missing.Should().ThrowAsync<InvalidOperationException>();
        f.State.SelectedPermission = null;
        var uri = f.State.PermissionRows.First(row => row.Grant is UriPermissionGrant);
        f.State.SetPermissionSelection([uri]);
        f.State.CanRemoveUriRule.Should().BeFalse();
        await missing.Should().ThrowAsync<InvalidOperationException>();
        f.State.SelectedPermission = uri;
        f.State.SetPermissionSelection([uri, exact]);
        await missing.Should().ThrowAsync<InvalidOperationException>();
        f.State.SetPermissionSelection([uri]);
        f.UriEligible = false;
        await missing.Should().ThrowAsync<InvalidOperationException>();
        var unavailable = () => f.State.AddUriRuleAsync(f.Token);
        await unavailable.Should().ThrowAsync<InvalidOperationException>();
        f.UriEligible = true;
        f.State.UriPatternInput = "https://new.example/*";
        var cancelled = () => f.State.AddUriRuleAsync(new CancellationToken(true));
        await cancelled.Should().ThrowAsync<OperationCanceledException>();
        preferences.Saves.Should().Be(0);
        await f.State.ClearUriRulesCommand.ExecuteAsync();
        policy.GetSettings().Patterns.Should().BeEmpty();
        f.State.ClearUriRulesCommand.CanExecute(null).Should().BeFalse();
        f.State.PermissionRows.Should().ContainSingle();
        f.Store.Current.Should().Be(f.Preview);
        f.Store.Revokes.Should().Be(0);
        preferences.Saves.Should().Be(1);
    }

    private static ExactGrantInspection Target(ExactGrantInspection original, PermissionGrantArtifactKind kind, CustomizationScope? scope,
        string? label = null)
    {
        var proposal = original.Grant.ApprovedProposal;
        var b = proposal.Binding;
        var binding = new ExactOperationBinding(b.ActionId, b.SourcePartition, b.SkillId, b.DefinitionDigest,
            b.DeclaredResourceDigest, b.TrackedContentDigest, b.ImplementationDigest, b.InvocationDigest, b.ResourceDigest,
            b.IdentityDigest, b.DestinationDigest, b.TransformationDigest, b.PolicyRevision, new(kind, scope, label));
        return original with
        {
            Grant = original.Grant with
            {
                Id = new(Guid.NewGuid()),
                ApprovedProposal = new(proposal.Request, proposal.ProposalId, proposal.Revision, binding, proposal.Effect, proposal.ExpiresAt),
            },
        };
    }

    private static ExactGrantInspection ExactCopy(ExactGrantInspection original, string actionId, OperationGrantScope scope,
        PermissionGrantTarget? target = null)
    {
        var proposal = original.Grant.ApprovedProposal;
        var b = proposal.Binding;
        var binding = new ExactOperationBinding(actionId, b.SourcePartition, b.SkillId, b.DefinitionDigest,
            b.DeclaredResourceDigest, b.TrackedContentDigest, b.ImplementationDigest, b.InvocationDigest, b.ResourceDigest,
            b.IdentityDigest, b.DestinationDigest, b.TransformationDigest, b.PolicyRevision, target);
        return original with
        {
            Grant = original.Grant with
            {
                Id = new(Guid.NewGuid()),
                Scope = scope,
                ApprovedProposal = new(proposal.Request, proposal.ProposalId, proposal.Revision, binding, proposal.Effect, proposal.ExpiresAt),
            },
        };
    }

    private sealed class UriPreferences : IPreapprovedUriPreferences
    {
        internal PreapprovedUriSettings Settings { get; set; } = PreapprovedUriSettings.Empty;
        internal int Saves { get; private set; }
        internal Exception? SaveFailure { get; init; }
        internal Action? OnSave { get; set; }
        public PreapprovedUriSettings Load() => Settings;
        public void Save(PreapprovedUriSettings settings)
        {
            if (SaveFailure is { } failure) { throw failure; }
            OnSave?.Invoke();
            Settings = settings;
            Saves++;
        }
    }

    private sealed class UriAudit : ISecurityAuditLog
    {
        internal List<SecurityAuditEvent> Events { get; } = [];
        public void Write(SecurityAuditEvent auditEvent) => Events.Add(auditEvent);
    }
}

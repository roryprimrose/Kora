using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Application.Interaction;
using Kora.Application.Presentation;
using Kora.Application.Scripts;
using Kora.Core.Authorization;
using Kora.Core.Customizations;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Network;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Application.UnitTests.Interaction;

public sealed partial class ExactGrantsViewModelTests
{
    [Fact]
    public async Task PermissionSectionsExplainHowToRequestEachTypeAndCountOnlyAfterAVerifiedRead()
    {
        await using var f = new Fixture(managementView: true);
        var choices = f.State.PermissionTypes;
        choices.Select(choice => (choice.ToString(), choice.SectionName, choice.RequestHint ?? string.Empty, choice.HasRequestHint))
            .Should().Equal(
                ("All types", "All types", string.Empty, false),
                ("File access", "File access", "Script file and folder requests aren’t available yet.", true),
                ("Websites", "Websites", string.Empty, false),
                ("Skills", "Skills", "Start a skill that needs permission.", true),
                ("Scripts", "Scripts", "Review a script before it runs.", true),
                ("Programs", "Programs", "A script must request a program.", true),
                ("Tools", "Tools", "Request an action that uses a tool.", true),
                ("MCP servers", "MCP servers", "Request an action that uses an MCP server.", true),
                ("Agents", "Agents", string.Empty, false),
                ("Instructions", "Instructions", string.Empty, false),
                ("Prompts", "Prompts", string.Empty, false),
                ("Other actions", "Other actions", string.Empty, false));
        await f.State.RefreshAsync(f.Token);
        choices.Single(choice => choice.Label is "Tools").SectionName.Should().Be("Tools (0)");
    }

    [Theory]
    [InlineData("bundled", "session.lock", "Lock this computer")]
    [InlineData("bundled", "computer.shutdown", "Shut down this computer")]
    [InlineData("bundled", "computer.restart", "Restart this computer")]
    [InlineData("bundled", "clipboard.read", "Recorded target unavailable")]
    [InlineData("builtin", "clipboard.read", "Read text from the clipboard")]
    [InlineData("builtin", "clipboard.explain-local", "Explain clipboard text on this device")]
    [InlineData("builtin", "screen.capture", "Capture the screen")]
    [InlineData("builtin", "screen.list-monitors", "List displays")]
    [InlineData("builtin", "system.list-applications", "List open applications")]
    [InlineData("builtin", "system.list-processes", "List running processes")]
    [InlineData("builtin", "system.list-services", "List Windows services")]
    [InlineData("builtin", "sessions.get", "Read conversation information")]
    [InlineData("builtin", "session.lock", "Recorded target unavailable")]
    [InlineData("user", "session.lock", "Recorded target unavailable")]
    public async Task RowsNameAKnownBuiltInActionWhenNoTargetWasRecorded(string partition, string action, string name)
    {
        await using var f = new Fixture();
        var row = new PermissionGrantRow(new ExactOperationPermissionGrant(Recorded(f.Preview, partition, action)), string.Empty);
        row.Name.Should().Be(name);
        row.HasDetails.Should().BeTrue();
    }

    [Fact]
    public async Task RowsDescribeBuiltInSkillsScriptWebsitesEndedChoicesAndOtherRecords()
    {
        await using var f = new Fixture();
        static PermissionGrantRow Row(PermissionGrantRecord record) => new(record, string.Empty);
        var skill = Row(new ExactOperationPermissionGrant(Recorded(f.Preview, "bundled", "session.lock")));
        (skill.Category, skill.Kind).Should().Be(("Skills", "Built-in skill"));
        var web = Row(new ExactOperationPermissionGrant(ExactCopy(f.Preview, "script.web", OperationGrantScope.Perpetual)));
        (web.Category, web.Kind).Should().Be(("Websites", "Let a script use a website"));
        var allowed = ExactCopy(f.Preview, "script.run", OperationGrantScope.Perpetual);
        Row(new ExactOperationPermissionGrant(allowed with { Grant = allowed.Grant.Revoke("removed") })).Effect.Should().Be("Removed");
        Row(new ExactOperationPermissionGrant(allowed with { Grant = allowed.Grant with { Status = OperationGrantStatus.Consumed } }))
            .Effect.Should().Be("Used");
        var website = Row(new UriPermissionGrant("https://example.com/*"));
        website.HasDetails.Should().BeFalse();
        website.Effect.Should().Be("Matches this address only. Reading a page needs separate permission.");
        var other = Row(new OtherPermission());
        (other.Name, other.Category, other.Kind, other.Effect, other.Limits)
            .Should().Be(("Other record", "Other actions", "Action permission", "Recorded elsewhere", "Recorded elsewhere"));
    }

    [Fact]
    public async Task WorkbenchHeadingsWebsiteRulesAndConversationRefreshFollowTheViewAndRead()
    {
        var preferences = new UriPreferences { Settings = PreapprovedUriSettings.Create(["https://example.com/*"]) };
        await using var f = new Fixture(uris: new PreapprovedUriConfigurationService(preferences, new UriAudit()), managementView: true);
        f.State.InventoryContext.Should().Be("Across conversations on this device");
        f.State.HasWebsiteRules.Should().BeFalse();
        f.State.ShowConversationRefresh.Should().BeTrue();
        bool? whileReading = null;
        f.Store.BeforePage = () => whileReading = f.State.ShowConversationRefresh;
        await f.State.RefreshAsync(f.Token);
        whileReading.Should().BeFalse();
        f.State.ShowConversationRefresh.Should().BeFalse();
        f.State.HasWebsiteRules.Should().BeTrue();
        var notAConversation = () => f.State.RefreshConversationAsync(f.Token);
        await notAConversation.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("Only an open conversation can receive permission changes.");
        await using var conversation = new Fixture(managementView: true, managementSession: new(Guid.NewGuid()));
        conversation.State.InventoryContext.Should().Be("Conversation permissions");
    }

    [Fact]
    public async Task RepeatingTheSameSearchOrTypeKeepsTheSelectionAndAnEmptyOrForeignTypeIsIgnored()
    {
        await using var f = new Fixture(managementView: true);
        await using var other = new Fixture(managementView: true);
        var guidance = f.State.Message;
        f.State.PermissionSearch = "before reading";
        f.State.Message.Should().Be(guidance);
        f.State.PermissionSearch = string.Empty;
        await f.State.RefreshAsync(f.Token);
        var row = f.State.PermissionRows.Single();
        f.State.SelectedPermission = row;
        f.State.PermissionSearch = string.Empty;
        f.State.PermissionType = f.State.PermissionTypes[0];
        var changes = new List<string?>();
        f.State.PropertyChanged += (_, args) => changes.Add(args.PropertyName);
        f.State.PermissionType = other.State.PermissionTypes[0];
        f.State.PermissionType = null!;
        f.State.PermissionType.Should().BeSameAs(f.State.PermissionTypes[0]);
        changes.Should().Equal(nameof(ExactGrantsViewModel.PermissionType), nameof(ExactGrantsViewModel.PermissionType));
        f.State.SelectedPermission.Should().BeSameAs(row);
        f.State.Dispose();
        f.State.PermissionSearch = "after closing";
        f.State.PermissionRows.Should().BeEmpty();
    }

    [Fact]
    public async Task SearchingOrReloadingEndsAnUnsavedWebsiteRule()
    {
        var preferences = new UriPreferences { Settings = PreapprovedUriSettings.Create(["https://example.com/*"]) };
        await using var f = new Fixture(uris: new PreapprovedUriConfigurationService(preferences, new UriAudit()), managementView: true);
        await f.State.RefreshAsync(f.Token);
        f.State.BeginWebsiteRule();
        f.State.UriPatternInput = "https://draft.example/*";
        f.State.PermissionSearch = "example";
        f.State.EditingWebsiteRule.Should().BeFalse();
        f.State.UriPatternInput.Should().BeEmpty();
        f.State.BeginWebsiteRule();
        await f.State.RefreshAsync(f.Token);
        f.State.EditingWebsiteRule.Should().BeFalse();
        preferences.Saves.Should().Be(0);
    }

    [Fact]
    public async Task MultipleSelectionsOfferOnlyTheMatchingGroupAction()
    {
        var preferences = new UriPreferences { Settings = PreapprovedUriSettings.Create(["https://example.com/*"]) };
        await using var f = new Fixture(uris: new PreapprovedUriConfigurationService(preferences, new UriAudit()), managementView: true);
        f.Store.Additional = [ExactCopy(f.Preview, "script.run", OperationGrantScope.Never)];
        await f.State.RefreshAsync(f.Token);
        var exact = f.State.PermissionRows.Where(row => row.Grant is ExactOperationPermissionGrant).ToArray();
        var website = f.State.PermissionRows.Single(row => row.Grant is UriPermissionGrant);
        (bool Batch, bool Files, bool Mixed) Actions() => (f.State.ShowBatchAction, f.State.ShowFileBatchAction, f.State.HasMixedSelection);
        f.State.SetPermissionSelection([exact[0]]);
        Actions().Should().Be((false, false, false));
        f.State.SetPermissionSelection(exact);
        Actions().Should().Be((true, false, false));
        f.State.SetPermissionSelection([exact[0], website]);
        Actions().Should().Be((false, false, true));
    }

    [Fact]
    public async Task ClearingTheSelectionEndsTheRemovalReviewBeforeListenersSeeIt()
    {
        await using var f = new Fixture(managementView: true);
        await f.State.RefreshAsync(f.Token);
        var row = f.State.PermissionRows.Single();
        f.State.SelectedPermission = row;
        await f.State.ReviewRowRemovalAsync(row, f.Token);
        f.State.HasRemovalReview.Should().BeTrue();
        bool? observed = null;
        f.State.PropertyChanged += (_, args) =>
        {
            if (string.Equals(args.PropertyName, nameof(ExactGrantsViewModel.SelectedPermission), StringComparison.Ordinal))
            { observed ??= f.State.HasRemovalReview; }
        };
        f.State.SelectedPermission = null;
        observed.Should().BeFalse();
        f.State.CanRevoke.Should().BeFalse();
        f.Store.Revokes.Should().Be(0);
    }

    [Theory]
    [InlineData("script.web", " Covers every page on this website, not other websites.")]
    [InlineData("script.program", " The program runs with your Windows account access.")]
    [InlineData("clipboard.read", "")]
    public async Task DetailsSayWhenAPermissionWasLastUsedAndWhatAScriptPermissionCovers(string action, string limit)
    {
        await using var f = new Fixture(managementView: true);
        var used = new DateTimeOffset(2026, 12, 1, 9, 30, 0, TimeSpan.Zero);
        var copy = ExactCopy(f.Preview, action, OperationGrantScope.Perpetual);
        f.Store.Current = copy with { Grant = copy.Grant with { UseCount = 2, LastUsedAt = used } };
        await f.State.RefreshAsync(f.Token);
        f.State.SelectedPermission = f.State.PermissionRows.Single();
        f.State.InspectionLimits.Should().BeEmpty();
        await f.State.InspectAsync(f.Token);
        f.State.InspectionLimits.Should().Be("Saved " + LocalTimeDisplay.Format(DateTimeOffset.UnixEpoch) + ". Uses: 2. Last used "
            + LocalTimeDisplay.Format(used) + "." + limit);
    }

    [Fact]
    public async Task RemovingAModelScriptChoiceSaysItAlsoDeletesTheSavedScript()
    {
        await using var f = new Fixture(managementView: true);
        var identity = ScriptIdentity.ForModelText("Claude", "'hello'", "Show a greeting.", "test-model");
        var review = ScriptPermissionReview.ForScript(f.Preview.Grant.ApprovedProposal.Request, identity,
            new(identity.Name, "'hello'", TimeSpan.FromMinutes(1)), new([], []));
        f.Store.Current = f.Preview with { Grant = f.Preview.Grant with { ApprovedProposal = review.Proposal } };
        await f.State.RefreshAsync(f.Token);
        var row = f.State.PermissionRows.Single();
        f.State.SelectedPermission = row;
        await f.State.InspectAsync(f.Token);
        f.State.InspectionLimits.Should().EndWith(" Only this exact script. Changes need a separate decision.");
        await f.State.ReviewRowRemovalAsync(row, f.Token);
        f.State.InspectionLimits.Should().EndWith(" Removing this choice also deletes its saved script, model and purpose.");
        f.State.SetPermissionSelection([row]);
        await f.State.PreviewBatchAsync(f.Token);
        f.State.BatchOverview.Should().Contain("Removing a script choice also deletes its saved script, model and purpose.");
        f.Store.Revokes.Should().Be(0);
    }

    [Fact]
    public async Task WebsiteRulesExplainWhyTheyCannotBeChangedOnlyInTheManagementView()
    {
        var policy = new PreapprovedUriConfigurationService(new UriPreferences(), new UriAudit());
        await using var f = new Fixture(uris: policy);
        await f.State.RefreshAsync(f.Token);
        f.UriEligible = false;
        f.State.WebsiteRuleBlocker.Should().BeNull();
        const string blocker = "Answer the Details question in Chat before changing website rules.";
        using var managed = new ExactGrantsViewModel(f.Store, f.Control, f.Access, () => true, NullLogger<ExactGrantsViewModel>.Instance,
            new(f.Store, policy), () => false, managementView: true, uriBlocker: () => blocker);
        await managed.RefreshAsync(f.Token);
        managed.WebsiteRuleBlocker.Should().Be(blocker);
        managed.WebsiteRuleUnavailable.Should().BeTrue();
    }

    [Theory]
    [InlineData(64, 0)]
    [InlineData(8, 1850)]
    public async Task ANewWebsiteRuleMustFitTheSavedRuleLimits(int count, int pathLength)
    {
        string Pattern(int index) => "https://site" + index.ToString("D2", System.Globalization.CultureInfo.InvariantCulture)
            + ".org/" + new string('a', pathLength);
        var preferences = new UriPreferences { Settings = PreapprovedUriSettings.Create(Enumerable.Range(0, count).Select(Pattern)) };
        await using var f = new Fixture(uris: new PreapprovedUriConfigurationService(preferences, new UriAudit()), managementView: true);
        await f.State.RefreshAsync(f.Token);
        f.State.BeginWebsiteRule();
        f.State.UriPatternInput = Pattern(99);
        f.State.WebsiteRuleError.Should().Be("Website rules are limited to 64 addresses and 16 KiB in total. Shorten the address or remove an unused rule.");
        f.State.AddUriRuleCommand.CanExecute(null).Should().BeFalse();
        preferences.Saves.Should().Be(0);
    }

    [Fact]
    public async Task ConversationOverviewNamesTheConversationThatOwnsThePermission()
    {
        var session = new HostId<SessionIdentity>(Guid.NewGuid());
        await using var f = new Fixture(managementView: true, managementSession: session);
        await f.State.RefreshAsync(f.Token);
        f.State.SelectedPermission = f.State.PermissionRows.Single();
        await f.State.InspectAsync(f.Token);
        f.State.InspectionOverview.Should().Contain("Only in Unnamed conversation.");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RemovalReviewStopsIfTheSelectionChangesWhileItStarts(bool duringInspection)
    {
        await using var f = new Fixture(managementView: true);
        f.Store.Additional = [ExactCopy(f.Preview, "script.run", OperationGrantScope.Never)];
        await f.State.RefreshAsync(f.Token);
        var row = f.State.PermissionRows[0];
        f.State.SelectedPermission = row;
        var started = false;
        var changed = false;
        f.State.PropertyChanged += (_, args) =>
        {
            if (changed) { return; }
            var message = string.Equals(args.PropertyName, nameof(ExactGrantsViewModel.Message), StringComparison.Ordinal);
            if (message && !started) { started = true; if (duringInspection) { return; } }
            else if (!started || message) { return; }
            changed = true;
            f.State.SetPermissionSelection(f.State.PermissionRows);
        };
        var review = () => f.State.ReviewRowRemovalAsync(row, f.Token);
        await review.Should().ThrowAsync<InvalidOperationException>().WithMessage(duringInspection
            ? "The selected permission changed before inspection." : "The selected permission changed before review.");
        changed.Should().BeTrue();
        f.State.HasRemovalReview.Should().BeFalse();
        f.Store.Revokes.Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BatchRemovalStopsIfPrivacyOrAnotherHostRequestStartsAsItIsConfirmed(bool ambient)
    {
        await using var f = new Fixture(managementView: true);
        f.Store.Additional = [ExactCopy(f.Preview, "script.run", OperationGrantScope.Never)];
        await f.State.RefreshAsync(f.Token);
        f.State.SetPermissionSelection(f.State.PermissionRows);
        await f.State.PreviewBatchAsync(f.Token);
        var confirm = f.State.ConfirmBatchRemovalCommand;
        confirm.CanExecute(null).Should().BeTrue();
        HostActivity? scope = null;
        var notifications = 0;
        confirm.CanExecuteChanged += (_, _) =>
        {
            if (++notifications == 1)
            {
                if (ambient)
                {
                    scope = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application,
                        HostOperation.Request);
                }
                else { f.Access.CanInspect = false; }
            }
            else if (notifications == 2) { scope?.Dispose(); }
        };
        await confirm.Awaiting(command => command.ExecuteAsync()).Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("Review the current selection before removing permissions.");
        notifications.Should().Be(2);
        HostActivity.HasScope.Should().BeFalse();
        f.Store.Revokes.Should().Be(0);
    }

    [Fact]
    public async Task NativeBatchConfirmationNeedsAGroupSelectionOrACompletedSpokenReview()
    {
        await using var f = new Fixture(managementView: true);
        f.Store.Additional = [ExactCopy(f.Preview, "script.run", OperationGrantScope.Never)];
        await f.State.RefreshAsync(f.Token);
        var confirm = f.State.ConfirmBatchRemovalCommand;
        f.State.SetPermissionSelection([f.State.PermissionRows[0]]);
        await f.State.PreviewBatchAsync(f.Token);
        confirm.CanExecute(null).Should().BeFalse();
        f.State.SetPermissionSelection(f.State.PermissionRows);
        using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice), HostActivityLayer.Application, HostOperation.Request))
        { await f.State.PreviewBatchAsync(f.Token); }
        confirm.CanExecute(null).Should().BeFalse();
        f.State.CompleteBatchVoiceReview(f.State.CaptureBatchVoicePreview()!, static () => true);
        confirm.CanExecute(null).Should().BeTrue();
        f.Access.CanInspect = false;
        confirm.CanExecute(null).Should().BeFalse();
        f.Store.Revokes.Should().Be(0);
    }

    [Fact]
    public async Task ManagedRemovalReportsAChangedPermissionWithoutClaimingSuccess()
    {
        await using var f = new Fixture(managementView: true);
        f.Store.Additional = [ExactCopy(f.Preview, "script.run", OperationGrantScope.Never)];
        await f.State.RefreshAsync(f.Token);
        f.State.SetPermissionSelection(f.State.PermissionRows);
        await f.State.PreviewBatchAsync(f.Token);
        f.Store.Conflict = true;
        await f.State.ConfirmBatchRemovalCommand.ExecuteAsync();
        f.State.Message.Should().Be("A selected permission changed. None were removed. Choose Refresh and review the selection again.");
        f.State.PermissionRows.Should().BeEmpty();
        f.Store.Revokes.Should().Be(0);
    }

    [Fact]
    public async Task ConversationRefreshRepeatsTheLastRemovalOutcomeOrAsksForAFreshReview()
    {
        var session = new HostId<SessionIdentity>(Guid.NewGuid());
        await using var f = new Fixture(managementView: true, managementSession: session);
        await f.State.RefreshAsync(f.Token);
        var row = f.State.PermissionRows.Single();
        f.State.SelectedPermission = row;
        await f.State.ReviewRowRemovalAsync(row, f.Token);
        f.Store.Conflict = true;
        await f.State.RevokeCommand.ExecuteAsync();
        f.State.Message.Should().Be("This permission changed or ended. Nothing was removed. Choose Refresh to check the current list.");
        await f.State.RefreshConversationAsync(f.Token);
        f.State.Message.Should().Be("This permission changed or ended. Nothing was removed.");
        f.State.ReportFailure(new IOException("private detail"));
        await f.State.RefreshConversationAsync(f.Token);
        f.State.Message.Should().Be("A change may have been saved. Check the list before making another change.");
        f.Store.Next = new("store", 1, new string('a', 64), Guid.NewGuid());
        await f.State.RefreshAsync(f.Token);
        row = f.State.PermissionRows.Single();
        f.State.SelectedPermission = row;
        await f.State.ReviewRowRemovalAsync(row, f.Token);
        await f.State.RefreshConversationAsync(f.Token);
        f.State.Message.Should().Be("Permissions changed. Review the permission again before removing it."
            + " More saved records may match. Choose Next page to check.");
        f.Store.Revokes.Should().Be(0);
    }

    [Fact]
    public async Task AuthorityChecksNotifyListenersKeepACurrentWebsiteRuleAndStopAfterClosing()
    {
        var preferences = new UriPreferences { Settings = PreapprovedUriSettings.Create(["https://example.com/*"]) };
        await using var f = new Fixture(uris: new PreapprovedUriConfigurationService(preferences, new UriAudit()), managementView: true);
        await f.State.RefreshAsync(f.Token);
        var notifications = 0;
        f.State.PermissionAccessChanged += (_, _) => notifications++;
        f.State.BeginWebsiteRule();
        f.State.SynchronizeAuthority();
        f.State.EditingWebsiteRule.Should().BeTrue();
        notifications.Should().Be(1);
        f.State.Dispose();
        f.State.SynchronizeAuthority();
        notifications.Should().Be(1);
    }

    [Fact]
    public async Task ManagedHistoryShowsSavedEventsOnlyForTheSamePermissionTarget()
    {
        await using var f = new Fixture(managementView: true);
        await f.State.RefreshAsync(f.Token);
        f.State.SelectedPermission = f.State.PermissionRows.Single();
        await f.State.InspectAsync(f.Token);
        await f.State.ReadHistoryAsync(f.Token);
        f.State.Message.Should().Be("Showing saved history for this permission. Choose Remove… to start a new removal review.");
        var changed = Target(f.Preview, PermissionGrantArtifactKind.Tool, CustomizationScope.User, "Different tool");
        f.Store.HistoryResult = new(changed with { Grant = changed.Grant with { Id = f.Preview.Grant.Id } }, [], null,
            DateTimeOffset.UnixEpoch, 1, new string('a', 64), 1, 1, false);
        await f.State.ReadHistoryAsync(f.Token);
        f.State.Message.Should().Be("This permission changed or ended. Choose Refresh to check the current list.");
        f.State.PermissionRows.Should().BeEmpty();
        f.State.HistoryRows.Should().BeEmpty();
    }

    [Fact]
    public async Task HistoryInitiatorChoiceFollowsTheFilterAndIgnoresAnEmptySelection()
    {
        await using var f = new Fixture();
        var options = ExactGrantsViewModel.HistoryInitiatorFilters;
        f.State.SelectedHistoryInitiator!.Label.Should().Be(f.State.HistoryInitiatorFilter);
        var choice = options[^1];
        f.State.SelectedHistoryInitiator = choice;
        f.State.HistoryInitiatorFilter.Should().Be(choice.Label);
        f.State.SelectedHistoryInitiator = null;
        f.State.SelectedHistoryInitiator.Should().Be(choice);
    }

    private static ExactGrantInspection Recorded(ExactGrantInspection original, string partition, string actionId)
    {
        var proposal = original.Grant.ApprovedProposal;
        var b = proposal.Binding;
        var binding = new ExactOperationBinding(actionId, partition, b.SkillId, b.DefinitionDigest,
            b.DeclaredResourceDigest, b.TrackedContentDigest, b.ImplementationDigest, b.InvocationDigest, b.ResourceDigest,
            b.IdentityDigest, b.DestinationDigest, b.TransformationDigest, b.PolicyRevision);
        return original with
        {
            Grant = original.Grant with
            {
                Id = new(Guid.NewGuid()),
                ApprovedProposal = new(proposal.Request, proposal.ProposalId, proposal.Revision, binding, proposal.Effect, proposal.ExpiresAt),
            },
        };
    }

    private sealed record OtherPermission : PermissionGrantRecord
    {
        public override string Name => "Other record";
        public override string Summary => "other";
        public override string Detail => "Recorded elsewhere";
        public override PermissionGrantTarget? Target => null;
    }
}

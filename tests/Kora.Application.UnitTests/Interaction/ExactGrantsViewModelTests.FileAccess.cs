using AwesomeAssertions;

using Kora.Application.Interaction;
using Kora.Application.Interaction.FileAccess;
using Kora.Application.UnitTests.Interaction.FileAccess;
using Kora.Core.Authorization;
using Kora.Core.Authorization.FileAccess;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Auditing;
using Kora.Core.Storage;

using static Kora.Application.UnitTests.Interaction.FileAccess.FileAccessHarness;

namespace Kora.Application.UnitTests.Interaction;

public sealed partial class ExactGrantsViewModelTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task FileRemovalReviewHasSymmetricAnswerChannelsAndOneAtomicSelection(bool voiceReview, bool voiceAnswer)
    {
        await using var f = new Fixture();
        using var files = new FileAccessHarness();
        var first = files.Seed(Folder(@"C:\Private"));
        var second = files.Seed(Folder(@"C:\Data"), FileAccessRuleEffect.Never, access: FileAccessKind.Delete);
        await using var control = new FileAccessControlAdmission(f.Intents, f.Store, new(f.Intents), files.Service);
        using var model = new ExactGrantsViewModel(f.Store, f.Control, f.Access, () => f.Eligible,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ExactGrantsViewModel>.Instance,
            new(f.Store, fileAccess: files.Store), managementView: true, fileAccess: new(control, files.Broker, files.Picker));
        await model.RefreshAsync(f.Token);
        model.SetPermissionSelection(model.PermissionRows.Where(row => row.Grant is FileAccessPermissionGrant));
        (model.ShowFileBatchAction, model.ShowBatchAction, model.HasMixedSelection).Should().Be((true, false, false));
        ExactGrantsViewModel.FileAccessRemovalReview review;
        using (HostActivity.BeginRoot(HostRequest.Create(voiceReview ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi),
            HostActivityLayer.Application, HostOperation.Request))
        {
            review = model.PreviewFileAccessRemoval(true);
            if (voiceReview) { model.CompleteFileAccessVoiceReview(review, () => true); }
        }
        model.FileAccessRemovalInspection.Should().Contain("2 file-access rules").And.Contain("Delete, Never, Subtree")
            .And.NotContain(@"C:\").And.NotContain(files.Script.SkillId);
        using (HostActivity.BeginRoot(HostRequest.Create(voiceAnswer ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi),
            HostActivityLayer.Application, HostOperation.Request))
        { await model.AnswerFileAccessRemovalAsync(true, () => true, f.Token); }
        files.Store.Audits.Should().ContainSingle().Which.Request.Origin.Should()
            .Be(voiceAnswer ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
        files.Store.Audits[0].Commit.Initiator.Should()
            .Be(voiceAnswer ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.LocalUser);
        files.Store.Rules[first.Id].IsActive.Should().BeFalse();
        files.Store.Rules[second.Id].IsActive.Should().BeFalse();
        files.Store.Transactions.Should().Be(1);
        model.CanConfirmFileAccessRemoval.Should().BeFalse();
    }

    [Theory]
    [InlineData("selection")]
    [InlineData("filter")]
    [InlineData("authority")]
    [InlineData("cancel")]
    [InlineData("disposed")]
    [InlineData("stale-store")]
    [InlineData("refresh")]
    public async Task FileRemovalRejectsRetiredReviewsOrAnEntireStaleSelection(string boundary)
    {
        await using var f = new Fixture();
        using var files = new FileAccessHarness();
        var rule = files.Seed(Folder(@"C:\Private"));
        await using var control = new FileAccessControlAdmission(f.Intents, f.Store, new(f.Intents), files.Service);
        using var model = new ExactGrantsViewModel(f.Store, f.Control, f.Access, () => f.Eligible,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ExactGrantsViewModel>.Instance,
            new(f.Store, fileAccess: files.Store), managementView: true, fileAccess: new(control, files.Broker, files.Picker));
        await model.RefreshAsync(f.Token);
        model.SelectedPermission = model.PermissionRows.Single(row => row.Grant is FileAccessPermissionGrant);
        var review = model.PreviewFileAccessRemoval(false);
        switch (boundary)
        {
            case "selection": model.SelectedPermission = null; break;
            case "filter": model.ScopeFilter = "Once"; break;
            case "authority": f.Access.CanControl = false; model.SynchronizeAuthority(); break;
            case "cancel": await model.AnswerFileAccessRemovalAsync(false, () => true, f.Token); break;
            case "disposed": model.Dispose(); break;
            case "stale-store": files.Store.Rules[rule.Id] = rule.RecordUse(files.Clock.Now); break;
            case "refresh": await model.RefreshAsync(f.Token); break;
        }
        if (boundary is "stale-store")
        {
            await model.AnswerFileAccessRemovalAsync(true, () => true, f.Token);
            model.Message.Should().Contain("NONE removed");
        }
        else
        {
            model.IsFileAccessRemovalCurrent(review).Should().BeFalse();
            await ((Func<Task>)(() => model.AnswerFileAccessRemovalAsync(true, () => true, f.Token)))
                .Should().ThrowAsync<InvalidOperationException>();
        }
        files.Store.Rules[rule.Id].IsActive.Should().BeTrue();
    }

    [Theory]
    [InlineData("empty")]
    [InlineData("multiple-single")]
    [InlineData("native")]
    [InlineData("inspect")]
    [InlineData("control")]
    [InlineData("origin")]
    [InlineData("invocation")]
    [InlineData("stale-readback")]
    [InlineData("stale-speech")]
    [InlineData("eligible")]
    [InlineData("voice-unreviewed")]
    [InlineData("revision")]
    [InlineData("commit-retired")]
    [InlineData("busy")]
    [InlineData("limit")]
    public async Task FileRemovalRefusesIncompleteOrRetiredUserReviewWithoutMutation(string boundary)
    {
        await using var f = new Fixture();
        using var files = new FileAccessHarness();
        var first = files.Seed(Folder(@"C:\Private"));
        files.Seed(Folder(@"C:\Other"));
        if (boundary is "limit")
        { for (var index = 0; index < 48; index++) { files.Seed(Folder(@"C:\Other\item" + index)); } }
        await using var control = new FileAccessControlAdmission(f.Intents, f.Store, new(f.Intents), files.Service);
        using var model = new ExactGrantsViewModel(f.Store, f.Control, f.Access, () => f.Eligible,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ExactGrantsViewModel>.Instance,
            new(f.Store, fileAccess: files.Store), managementView: true, fileAccess: new(control, files.Broker, files.Picker));
        model.CanReviewFileAccessRemoval.Should().BeFalse();
        await model.RefreshAsync(f.Token);
        var rows = model.PermissionRows.Where(row => row.Grant is FileAccessPermissionGrant).ToArray();
        model.SetPermissionSelection(rows);
        if (boundary is "empty") { model.SetPermissionSelection([]); }
        if (boundary is "native") { f.Eligible = false; }
        if (boundary is "inspect") { f.Access.CanInspect = false; }
        if (boundary is "control") { f.Access.CanControl = false; }
        if (boundary is "limit") { model.SetPermissionSelection(model.PermissionRows); }
        var origin = boundary is "origin" ? RequestOrigin.HostSystem
            : boundary is "voice-unreviewed" ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi;
        using var input = HostActivity.BeginRoot(boundary is "invocation" ? files.Run : HostRequest.Create(origin),
            HostActivityLayer.Application, HostOperation.Request);
        if (boundary is "empty" or "multiple-single" or "native" or "inspect" or "control" or "origin" or "invocation" or "limit")
        {
            ((Action)(() => model.PreviewFileAccessRemoval(boundary is not "multiple-single"))).Should().Throw<InvalidOperationException>();
            return;
        }
        var review = model.PreviewFileAccessRemoval(true);
        model.CaptureFileAccessRemoval(false).Should().BeNull();
        if (boundary is "stale-readback" or "stale-speech") { model.SetPermissionSelection([]); }
        if (boundary is "revision") { f.Access.ControlRevision++; model.SynchronizeAuthority(); }
        if (boundary is "stale-readback")
        { ((Action)(() => model.FileAccessRemovalReadback(review))).Should().Throw<InvalidOperationException>(); }
        else if (boundary is "stale-speech")
        { ((Action)(() => model.CompleteFileAccessVoiceReview(review, () => true))).Should().Throw<InvalidOperationException>(); }
        else if (boundary is "busy" or "commit-retired")
        {
            files.Store.BeforeTransition = _ =>
            {
                if (boundary is "commit-retired") { f.Access.CanControl = false; }
                else
                {
                    model.CaptureFileAccessRemoval(true).Should().BeNull();
                    ((Action)(() => model.PreviewFileAccessRemoval(true))).Should().Throw<InvalidOperationException>();
                    ((Action)(() => model.CompleteFileAccessVoiceReview(review, () => true))).Should().Throw<InvalidOperationException>();
                    f.Access.CanControl = false;
                }
            };
            await ((Func<Task>)(() => model.AnswerFileAccessRemovalAsync(true, () => true, f.Token)))
                .Should().ThrowAsync<InvalidOperationException>();
        }
        else
        {
            await ((Func<Task>)(() => model.AnswerFileAccessRemovalAsync(true, () => boundary is not "eligible", f.Token)))
                .Should().ThrowAsync<InvalidOperationException>();
        }
        files.Store.Rules[first.Id].IsActive.Should().BeTrue();
    }

    [Theory]
    [InlineData("channel")]
    [InlineData("invocation")]
    [InlineData("stopped")]
    [InlineData("completed")]
    [InlineData("declined")]
    [InlineData("session")]
    [InlineData("decision")]
    [InlineData("review-revision")]
    public async Task FileRemovalAdmissionRejectsForeignOrNonCurrentDecisionAnswers(string boundary)
    {
        await using var f = new Fixture();
        using var files = new FileAccessHarness();
        var rule = files.Seed(Folder(@"C:\Data"));
        await using var control = new FileAccessControlAdmission(f.Intents, f.Store, new(f.Intents), files.Service);
        Kora.Core.Hosting.DecisionAnswer answer;
        var decisionId = Guid.NewGuid();
        using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request))
        {
            answer = boundary is "session"
                ? DecisionAnswer.Capture(decisionId, files.Run.SessionId, 0, RequestOrigin.LocalUi, true)
                : DecisionAnswer.CaptureHost(decisionId, 0, RequestOrigin.LocalUi, boundary is not "declined");
        }
        using var input = HostActivity.BeginRoot(boundary is "invocation" ? files.Run
            : HostRequest.Create(boundary is "channel" ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi),
            HostActivityLayer.Application, HostOperation.Request);
        if (boundary is "stopped") { await Task.Run(() => input.Activity!.Stop(), f.Token); }
        if (boundary is "completed") { input.Complete(HostOperationOutcome.Completed); }
        await ((Func<Task>)(() => control.RevokeAnswerAsync(boundary is "decision" ? Guid.NewGuid() : decisionId,
            boundary is "review-revision" ? 1 : 0, [rule], answer, () => true, f.Token)))
            .Should().ThrowAsync<InvalidOperationException>();
        files.Store.Audits.Should().BeEmpty();
    }

    [Fact]
    public async Task NativeFileRemovalCommandsPreviewCancelAndConfirmTheExactSelection()
    {
        await using var f = new Fixture();
        using var files = new FileAccessHarness();
        var rule = files.Seed(Folder(@"C:\Data"));
        await using var control = new FileAccessControlAdmission(f.Intents, f.Store, new(f.Intents), files.Service);
        using var model = new ExactGrantsViewModel(f.Store, f.Control, f.Access, () => f.Eligible,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ExactGrantsViewModel>.Instance,
            new(f.Store, fileAccess: files.Store), managementView: true, fileAccess: new(control, files.Broker, files.Picker));
        model.PreviewFileAccessRemovalCommand.CanExecute(null).Should().BeFalse();
        model.ConfirmFileAccessRemovalCommand.CanExecute(null).Should().BeFalse();
        model.CancelFileAccessRemovalCommand.CanExecute(null).Should().BeFalse();
        model.FileAccessRemovalInspection.Should().StartWith("Select only");
        await model.RefreshAsync(f.Token);
        model.SelectedPermission = model.PermissionRows.Single(row => row.Grant is FileAccessPermissionGrant);
        await model.PreviewFileAccessRemovalCommand.ExecuteAsync();
        model.SynchronizeAuthority();
        var review = model.CaptureFileAccessRemoval(true)!;
        f.State.IsFileAccessRemovalCurrent(review).Should().BeFalse();
        f.Access.CanInspect = false;
        model.FileAccessRemovalInspection.Should().StartWith("Select only");
        model.CanConfirmFileAccessRemoval.Should().BeFalse();
        model.CaptureFileAccessRemoval(true).Should().BeNull();
        f.Access.CanInspect = true;
        model.CancelFileAccessRemovalCommand.CanExecute(null).Should().BeTrue();
        await model.CancelFileAccessRemovalCommand.ExecuteAsync();
        files.Store.Audits.Should().BeEmpty();
        await model.PreviewFileAccessRemovalCommand.ExecuteAsync();
        await model.ConfirmFileAccessRemovalCommand.ExecuteAsync();
        files.Store.Rules[rule.Id].IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task InventoryListsFileAccessRulesAsTypedRowsAndDisclosesAFurtherPage()
    {
        await using var f = new Fixture();
        using var files = new FileAccessHarness();
        files.Seed(Folder(@"C:\Data"));
        var service = new PermissionGrantManagementService(f.Store, fileAccess: files.Store);
        var inventory = await service.ReadAsync(ExactGrantQuery.Unfiltered, null, f.Token);
        inventory.Grants.OfType<FileAccessPermissionGrant>().Should().ContainSingle()
            .Which.ArtifactType.Should().Be("File access");
        inventory.MoreFileAccessRules.Should().BeFalse();
        for (var index = 0; index < 50; index++) { files.Seed(Folder(@"C:\Data\item" + index)); }
        inventory = await service.ReadAsync(ExactGrantQuery.Unfiltered, null, f.Token);
        inventory.Grants.OfType<FileAccessPermissionGrant>().Should().HaveCount(50);
        inventory.MoreFileAccessRules.Should().BeTrue();
        (await new PermissionGrantManagementService(f.Store).ReadAsync(ExactGrantQuery.Unfiltered, null, f.Token))
            .Grants.OfType<FileAccessPermissionGrant>().Should().BeEmpty();
    }

    [Fact]
    public async Task FileRowsListOnlyThisConversationAndReviewRemovalOnlyForCurrentRules()
    {
        await using var f = new Fixture();
        using var files = new FileAccessHarness();
        var notes = files.Seed(Folder(@"C:\Notes"), lifetime: OperationGrantScope.Session);
        files.Seed(Folder(@"C:\Data"), FileAccessRuleEffect.Never, access: FileAccessKind.Delete);
        files.Seed(Folder(@"C:\Elsewhere"), lifetime: OperationGrantScope.Session, run: NewRun(new(Guid.NewGuid())));
        await using var control = new FileAccessControlAdmission(f.Intents, f.Store, new(f.Intents), files.Service);
        using var model = new ExactGrantsViewModel(f.Store, f.Control, f.Access, () => f.Eligible,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ExactGrantsViewModel>.Instance,
            new(f.Store, fileAccess: files.Store, sessions: new Fixture.AutomaticControlStore(files.Run.SessionId)),
            managementView: true, managementSession: files.Run.SessionId,
            fileAccess: new(control, files.Broker, files.Picker), managementSessionName: "Project notes");
        await model.RefreshAsync(f.Token);
        const string detail = "photo-tidy from user.scripts | folder and contents | revision 1 | uses 0";
        model.PermissionRows.Select(row => (row.ScopeHeading, row.Name, row.Kind, row.Limits)).Should().Equal(
            (string.Empty, @"C:\Notes", "File access: Allow read (this session)", detail));
        model.HasFileAccessSelection.Should().BeFalse();
        model.HasFileAccessRemovalSelection.Should().BeFalse();
        model.HasFileAccessRemoval.Should().BeFalse();
        model.FileAccessRemovalTargets.Should().BeEmpty();
        var row = model.PermissionRows[0];
        model.SelectedPermission = row;
        model.HasFileAccessSelection.Should().BeTrue();
        model.HasFileAccessRemovalSelection.Should().BeTrue();
        await model.ReviewRowRemovalAsync(row, f.Token);
        model.HasFileAccessRemoval.Should().BeTrue();
        model.FileAccessRemovalTargets.Should().Be(@"C:\Notes — " + detail);
        f.Access.CanInspect = false;
        model.HasFileAccessRemoval.Should().BeFalse();
        model.FileAccessRemovalTargets.Should().BeEmpty();
        f.Access.CanInspect = true;
        model.SetPermissionSelection([row]);
        model.PreviewFileAccessRemoval(true);
        model.HasFileAccessRemoval.Should().BeTrue();
        model.FileAccessRemovalTargets.Should().BeEmpty();
        model.SelectedPermission = null;
        model.SelectedPermission = row;
        using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice), HostActivityLayer.Application, HostOperation.Request))
        { model.PreviewFileAccessRemoval(false); }
        model.HasFileAccessRemoval.Should().BeTrue();
        model.FileAccessRemovalTargets.Should().BeEmpty();
        files.Store.Rules[notes.Id] = notes.RecordUse(files.Clock.Now);
        await model.ReviewRowRemovalAsync(row, f.Token);
        model.Message.Should().Be("This file-access rule changed or ended. Refresh before reviewing removal.");
        model.HasFileAccessRemoval.Should().BeFalse();
        model.Busy.Should().BeFalse();
        (await new PermissionGrantManagementService(f.Store).IsCurrentAsync(notes, f.Token)).Should().BeFalse();
        new PermissionGrantManagementService(f.Store).IsCurrent(new UriPermissionGrant("https://example.com/*")).Should().BeFalse();
        files.Store.Audits.Should().BeEmpty();
        files.Store.Rules.Values.Should().OnlyContain(rule => rule.IsActive);
    }

    [Theory]
    [InlineData("other-rule")]
    [InlineData("multiple")]
    [InlineData("control")]
    public async Task FileRemovalReviewIsNotPresentedWhenSelectionOrControlChangesAsTheCheckEnds(string change)
    {
        await using var f = new Fixture();
        using var files = new FileAccessHarness();
        files.Seed(Folder(@"C:\Notes"), lifetime: OperationGrantScope.Session);
        files.Seed(Folder(@"C:\Data"), lifetime: OperationGrantScope.Session, access: FileAccessKind.Delete);
        await using var control = new FileAccessControlAdmission(f.Intents, f.Store, new(f.Intents), files.Service);
        using var model = new ExactGrantsViewModel(f.Store, f.Control, f.Access, () => f.Eligible,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ExactGrantsViewModel>.Instance,
            new(f.Store, fileAccess: files.Store, sessions: new Fixture.AutomaticControlStore(files.Run.SessionId)),
            managementView: true, managementSession: files.Run.SessionId,
            fileAccess: new(control, files.Broker, files.Picker), managementSessionName: "Project notes");
        await model.RefreshAsync(f.Token);
        var row = model.PermissionRows.Single(item => string.Equals(item.Name, @"C:\Notes", StringComparison.Ordinal));
        var other = model.PermissionRows.Single(item => string.Equals(item.Name, @"C:\Data", StringComparison.Ordinal));
        model.SelectedPermission = row;
        var changed = false;
        model.PropertyChanged += (_, args) =>
        {
            if (changed || !string.Equals(args.PropertyName, nameof(ExactGrantsViewModel.Busy), StringComparison.Ordinal) || model.Busy) { return; }
            changed = true;
            switch (change)
            {
                case "other-rule": model.SelectedPermission = other; break;
                case "multiple": model.SetPermissionSelection([row, other]); break;
                default: f.Access.CanControl = false; break;
            }
        };
        var review = () => model.ReviewRowRemovalAsync(row, f.Token);
        await review.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("The selected file-access rule changed before presentation.");
        changed.Should().BeTrue();
        model.Busy.Should().BeFalse();
        model.HasFileAccessRemoval.Should().BeFalse();
        model.FileAccessRemovalTargets.Should().BeEmpty();
        files.Store.Audits.Should().BeEmpty();
        files.Store.Rules.Values.Should().HaveCount(2).And.OnlyContain(rule => rule.IsActive);
        f.Store.Revokes.Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RefreshDisclosesAndAdvancesFileRulesIndependentlyOfExactRecords(bool moreExactRecords)
    {
        await using var f = new Fixture();
        using var files = new FileAccessHarness();
        for (var index = 0; index <= Kora.Core.Storage.FileAccessRulePage.MaximumRules; index++)
        { files.Seed(Folder(@"C:\Data\item" + index)); }
        if (moreExactRecords) { f.Store.Next = new("store", 1, new string('a', 64), Guid.NewGuid()); }
        await using var control = new FileAccessControlAdmission(f.Intents, f.Store, new(f.Intents), files.Service);
        using var model = new ExactGrantsViewModel(f.Store, f.Control, f.Access, () => f.Eligible,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ExactGrantsViewModel>.Instance,
            new(f.Store, fileAccess: files.Store), managementView: true, fileAccess: new(control, files.Broker, files.Picker));
        await model.RefreshAsync(f.Token);
        model.PermissionRows.Count(row => row.Grant is FileAccessPermissionGrant).Should().Be(50);
        model.Message.Should().Contain("Next page");
        var first = model.PermissionRows.Select(row => row.Grant).OfType<FileAccessPermissionGrant>().ToArray();
        model.PermissionSearch = "not on this page";
        model.PermissionRows.Should().BeEmpty();
        model.Message.Should().Be("Nothing on this page matches your search. Clear the search to see every permission on this page.");
        model.NextCommand.CanExecute(null).Should().BeTrue();
        model.IsVerifiedEmpty.Should().BeFalse();
        model.PermissionSearch = string.Empty;
        f.Store.Next = null;
        await model.NextAsync(f.Token);
        var last = model.PermissionRows.Select(row => row.Grant).OfType<FileAccessPermissionGrant>().Single();
        first.Should().NotContain(last);
        model.HasNextPage.Should().BeFalse();
        f.Store.Pages.Should().Be(moreExactRecords ? 2 : 1);
    }

    [Fact]
    public async Task ConversationFileOverflowReachesEveryScopedRuleAndRechecksRemovalOnTheLaterPage()
    {
        await using var f = new Fixture();
        using var files = new FileAccessHarness();
        for (var i = 0; i < 51; i++) { files.Seed(Folder(@"C:\Data\item" + i), lifetime: OperationGrantScope.Session); }
        files.Seed(Folder(@"C:\Device"));
        files.Seed(Folder(@"C:\Run"), lifetime: OperationGrantScope.Once);
        await using var control = new FileAccessControlAdmission(f.Intents, f.Store, new(f.Intents), files.Service);
        using var model = new ExactGrantsViewModel(f.Store, f.Control, f.Access, () => f.Eligible,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ExactGrantsViewModel>.Instance,
            new(f.Store, fileAccess: files.Store, sessions: new Fixture.AutomaticControlStore(files.Run.SessionId)),
            managementView: true, managementSession: files.Run.SessionId, fileAccess: new(control, files.Broker, files.Picker));
        await model.RefreshAsync(f.Token);
        var first = model.PermissionRows;
        first.Length.Should().BeInRange(48, 50);
        model.HasNextPage.Should().BeTrue();
        await model.NextAsync(f.Token);
        model.HasNextPage.Should().BeFalse();
        first.Concat(model.PermissionRows).Select(row => row.Name).Should().BeEquivalentTo(
            Enumerable.Range(0, 51).Select(index => @"C:\Data\item" + index));
        model.SelectedPermission = model.PermissionRows[0];
        await model.ReviewRowRemovalAsync(model.SelectedPermission, f.Token);
        model.HasFileAccessRemoval.Should().BeTrue();
        await model.RefreshConversationAsync(f.Token);
        model.HasFileAccessRemoval.Should().BeFalse();
        model.Message.Should().Contain("Review the permission again");
        files.Store.Audits.Should().BeEmpty();
    }

    [Fact]
    public void FileAccessRowsDescribeEffectLifetimeAccessAndProvenance()
    {
        using var files = new FileAccessHarness();
        var always = new FileAccessPermissionGrant(files.Seed(Folder(@"C:\Data"), access: FileAccessKind.Write));
        always.Name.Should().Be(@"C:\Data");
        always.Summary.Should().Be("File access: Allow write (always)");
        always.Detail.Should().Be("photo-tidy from user.scripts | folder and contents | revision 1 | uses 0");
        always.ArtifactScope.Should().Be("Unknown");
        new FileAccessPermissionGrant(files.Seed(Folder(@"C:\Data"), lifetime: OperationGrantScope.Once)).Summary
            .Should().Be("File access: Allow read (this run)");
        new FileAccessPermissionGrant(files.Seed(Folder(@"C:\Data"), lifetime: OperationGrantScope.Session)).Summary
            .Should().Be("File access: Allow read (this session)");
        new FileAccessPermissionGrant(files.Seed(Folder(@"C:\Data"), FileAccessRuleEffect.Never, access: FileAccessKind.Delete)).Summary
            .Should().Be("File access: Never allow delete (until removed)");
        var denied = new FileAccessPermissionGrant(files.Seed(Exact(@"C:\Data\a.txt"), FileAccessRuleEffect.Deny, OperationGrantScope.Session));
        denied.Summary.Should().Be("File access: Denied this session read (this session)");
        denied.Detail.Should().Contain("exact item");
        new PermissionGrantRow(always, string.Empty).Effect.Should().Be("This folder and its contents");
        new PermissionGrantRow(denied, string.Empty).Effect.Should().Be("This item only");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConversationRefreshRepeatsTheFileRemovalOutcome(bool changed)
    {
        await using var f = new Fixture();
        using var files = new FileAccessHarness();
        var notes = files.Seed(Folder(@"C:\Notes"), lifetime: OperationGrantScope.Session);
        await using var control = new FileAccessControlAdmission(f.Intents, f.Store, new(f.Intents), files.Service);
        using var model = new ExactGrantsViewModel(f.Store, f.Control, f.Access, () => f.Eligible,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ExactGrantsViewModel>.Instance,
            new(f.Store, fileAccess: files.Store, sessions: new Fixture.AutomaticControlStore(files.Run.SessionId)),
            managementView: true, managementSession: files.Run.SessionId, fileAccess: new(control, files.Broker, files.Picker));
        await model.RefreshAsync(f.Token);
        var row = model.PermissionRows.Single();
        model.SelectedPermission = row;
        await model.ReviewRowRemovalAsync(row, f.Token);
        if (changed) { files.Store.Rules[notes.Id] = notes.RecordUse(files.Clock.Now); }
        await model.AnswerFileAccessRemovalAsync(true, () => true, f.Token);
        await model.RefreshConversationAsync(f.Token);
        model.Message.Should().Be(changed ? "A file-access rule changed or ended. Nothing was removed by this decision."
            : "File access removed. Files already open can still be used until they're closed.");
        files.Store.Rules[notes.Id].IsActive.Should().Be(changed);
    }

    [Fact]
    public async Task ConversationFileRulesAreCurrentOnlyWhileTheirConversationIsLive()
    {
        await using var f = new Fixture();
        using var files = new FileAccessHarness();
        var device = files.Seed(Folder(@"C:\Device"));
        var session = files.Seed(Folder(@"C:\Notes"), lifetime: OperationGrantScope.Session);
        var unverified = new PermissionGrantManagementService(f.Store, fileAccess: files.Store);
        var query = new ExactGrantQuery(OperationGrantScope.Session, status: OperationGrantStatus.Active,
            managementView: true, managementSession: session.SessionId);
        var read = () => unverified.ReadAsync(query, null, f.Token);
        await read.Should().ThrowAsync<InvalidOperationException>().WithMessage("The conversation's current permissions could not be checked.");
        (await unverified.IsCurrentAsync(device, f.Token)).Should().BeTrue();
        (await unverified.IsCurrentAsync(session, f.Token)).Should().BeFalse();
        var generation = session.SessionGeneration;
        foreach (var (authority, current) in new (WorkSessionAuthorization, bool)[]
        {
            (new(session.SessionId, generation, true), true),
            (new(session.SessionId, generation, false), false),
            (new(new(Guid.NewGuid()), generation, true), false),
            (new(session.SessionId, new(generation.Value + 1), true), false),
        })
        {
            var service = new PermissionGrantManagementService(f.Store, fileAccess: files.Store, sessions: new SessionMetadata(authority));
            (await service.IsCurrentAsync(session, f.Token)).Should().Be(current);
        }
    }

    private sealed class SessionMetadata(WorkSessionAuthorization authority) : Configuration.AudioControlTestStore
    {
        public override ValueTask<SessionWorkspaceEntry> ReadMetadataAsync(HostId<SessionIdentity> session, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new SessionWorkspaceEntry(authority, null));
    }

    [Fact]
    public async Task FileAccessRowsCanBeRemovedOrNarrowedOnlyInsideTheirScope()
    {
        await using var f = new Fixture();
        using var files = new FileAccessHarness();
        var never = files.Seed(Folder(@"C:\Private"), FileAccessRuleEffect.Never);
        var allow = files.Seed(Folder(@"C:\Data"));
        var denied = files.Seed(Exact(@"C:\Data\a.txt"), FileAccessRuleEffect.Deny, OperationGrantScope.Session);
        await using var control = new FileAccessControlAdmission(f.Intents, f.Store, new(f.Intents), files.Service);
        using var model = new ExactGrantsViewModel(f.Store, f.Control, f.Access, () => f.Eligible,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ExactGrantsViewModel>.Instance,
            new(f.Store, fileAccess: files.Store, sessions: new Fixture.AutomaticControlStore(denied.SessionId)),
            managementView: true,
            fileAccess: new(control, files.Broker, files.Picker));
        await model.RefreshAsync(f.Token);
        model.FileAccessInspection.Should().StartWith("Select one file-access rule");
        PermissionGrantRow Row(FileAccessRule rule) => model.PermissionRows.Single(row =>
            row.Grant is FileAccessPermissionGrant grant && grant.Rule.Id == rule.Id);

        model.SelectedPermission = Row(never);
        model.FileAccessInspection.Should().Contain(@"Path: C:\Private (folder and contents)").And.Contain("(any revision)")
            .And.Contain("stays usable until it is closed");
        using var conversation = new ExactGrantsViewModel(f.Store, f.Control, f.Access, () => f.Eligible,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ExactGrantsViewModel>.Instance,
            new(f.Store, fileAccess: files.Store, sessions: new Fixture.AutomaticControlStore(denied.SessionId)),
            managementView: true, managementSession: denied.SessionId, fileAccess: new(control, files.Broker, files.Picker));
        await conversation.RefreshAsync(f.Token);
        conversation.SelectedPermission = conversation.PermissionRows.Single();
        conversation.FileAccessInspection.Should().Contain("(exact item)");
        conversation.NarrowFileAccessRuleCommand.CanExecute(null).Should().BeFalse();
        model.SelectedPermission = Row(allow);
        model.FileAccessInspection.Should().Contain("(this exact script revision)");
        model.CanChangeFileAccessRule.Should().BeTrue();

        await model.NarrowFileAccessRuleAsync(f.Token);
        files.Store.Rules[allow.Id].Scope.Should().Be(Folder(@"C:\Data"));
        files.Picker.Result = @"C:\Elsewhere";
        await model.NarrowFileAccessRuleAsync(f.Token);
        model.Message.Should().Contain("Nothing changed");
        files.Picker.Result = @"\\server\share";
        await model.NarrowFileAccessRuleAsync(f.Token);
        model.Message.Should().Contain("Nothing changed");
        files.Picker.Result = @"C:\Data\gone";
        files.Broker.Resolutions[@"C:\Data\gone"] = new(FileAccessResolutionStatus.Resolved, At(@"C:\Data\gone"), false);
        await model.NarrowFileAccessRuleAsync(f.Token);
        files.Store.Rules[allow.Id].Scope.Should().Be(Folder(@"C:\Data"));
        files.Picker.Result = @"C:\Data\photos";
        files.Picker.During = () => { f.Access.CanControl = false; return Task.CompletedTask; };
        var retired = () => model.NarrowFileAccessRuleAsync(f.Token);
        await retired.Should().ThrowAsync<InvalidOperationException>();
        files.Store.Rules[allow.Id].Scope.Should().Be(Folder(@"C:\Data"));
        files.Picker.During = null;
        f.Access.CanControl = true;
        files.Picker.Result = @"C:\Data\photos";
        await model.NarrowFileAccessRuleAsync(f.Token);
        files.Store.Rules[allow.Id].Scope.Should().Be(Folder(@"C:\Data\photos"));
        model.Message.Should().Contain("narrowed in place");

        model.SelectedPermission = Row(files.Store.Rules[allow.Id]);
        await model.RevokeFileAccessRuleAsync(f.Token);
        files.Store.Rules[allow.Id].Status.Should().Be(OperationGrantStatus.Revoked);
        model.Message.Should().Contain("already opened handles stay usable");
        model.PermissionRows.Select(row => row.Grant).OfType<FileAccessPermissionGrant>().Should().ContainSingle().Which.Rule.Should().Be(never);
        var unselected = () => model.RevokeFileAccessRuleAsync(f.Token);
        await unselected.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task SessionFileDenialAppearsOnlyInItsOwningConversation()
    {
        await using var f = new Fixture();
        using var files = new FileAccessHarness();
        var deviceAllow = files.Seed(Folder(@"C:\Data"));
        var deviceNever = files.Seed(Exact(@"C:\Private\a.txt"), FileAccessRuleEffect.Never);
        var denied = files.Seed(Exact(@"C:\Data\a.txt"), FileAccessRuleEffect.Deny, OperationGrantScope.Session);
        HostId<SessionIdentity>?[] sessions = [null, new(Guid.NewGuid()), denied.SessionId];
        foreach (var target in sessions)
        {
            using var model = new ExactGrantsViewModel(f.Store, f.Control, f.Access, () => f.Eligible,
                Microsoft.Extensions.Logging.Abstractions.NullLogger<ExactGrantsViewModel>.Instance,
                new(f.Store, fileAccess: files.Store, sessions: new Fixture.AutomaticControlStore(denied.SessionId)),
                managementView: true, managementSession: target);
            await model.RefreshAsync(f.Token);
            var displayed = model.PermissionRows.Select(row => row.Grant).OfType<FileAccessPermissionGrant>().Select(row => row.Rule);
            if (target == denied.SessionId)
            {
                displayed.Should().Equal(denied);
            }
            else if (target is null) { displayed.Should().BeEquivalentTo(new[] { deviceAllow, deviceNever }); }
            else { displayed.Should().BeEmpty(); }
        }
        files.Store.Rules[denied.Id] = denied with { SessionGeneration = new(2) };
        var permissions = new PermissionGrantManagementService(f.Store, fileAccess: files.Store,
            sessions: new Fixture.AutomaticControlStore(denied.SessionId));
        var current = await permissions.ReadAsync(new(status: OperationGrantStatus.Active,
            managementView: true, managementSession: denied.SessionId), null, f.Token);
        current.Grants.OfType<FileAccessPermissionGrant>().Should().BeEmpty();
    }

    [Fact]
    public async Task FileAccessRowsAreReadOnlyWithoutNativeManagementAndDiscloseTruncation()
    {
        await using var f = new Fixture();
        using var files = new FileAccessHarness();
        for (var index = 0; index <= 50; index++) { files.Seed(Folder(@"C:\Data\item" + index)); }
        using var model = new ExactGrantsViewModel(f.Store, f.Control, f.Access, () => f.Eligible,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ExactGrantsViewModel>.Instance,
            new(f.Store, fileAccess: files.Store), managementView: true);
        await model.RefreshAsync(f.Token);
        model.Message.Should().Contain("Next page");
        model.HasNextPage.Should().BeTrue();
        model.SelectedPermission = model.PermissionRows.First(row => row.Grant is FileAccessPermissionGrant);
        model.CanChangeFileAccessRule.Should().BeFalse();
        model.RevokeFileAccessRuleCommand.CanExecute(null).Should().BeFalse();
        var change = () => model.RevokeFileAccessRuleAsync(f.Token);
        await change.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task FileAccessRuleChangesUseAFreshNativeControlRequest()
    {
        await using var f = new Fixture();
        using var files = new FileAccessHarness();
        var rule = files.Seed(Folder(@"C:\Data"));
        await using var control = new FileAccessControlAdmission(f.Intents, f.Store, new(f.Intents), files.Service);
        var narrowed = await control.NarrowAsync(rule, Folder(@"C:\Data\photos"), () => true, f.Token);
        narrowed.Scope.Should().Be(Folder(@"C:\Data\photos"));
        var revoked = await control.RevokeAsync(narrowed, () => true, f.Token);
        revoked.Status.Should().Be(OperationGrantStatus.Revoked);
        files.Store.Audits.Select(item => item.Request.Origin).Should().AllBeEquivalentTo(RequestOrigin.LocalUi);
        files.Store.Audits.Select(item => item.Request.RequestId).Distinct().Should().HaveCount(2);
        using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request))
        {
            var ambient = () => control.RevokeAsync(revoked, () => true, f.Token);
            await ambient.Should().ThrowAsync<InvalidOperationException>();
        }
    }
}

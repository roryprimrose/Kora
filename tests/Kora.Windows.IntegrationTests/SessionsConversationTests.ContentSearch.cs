using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Core.Conversation;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;
using Kora.Windows.IntegrationTests.Storage;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    [Fact]
    public Task ContentSearchFindsSeattleByPrefixAndInteriorAcrossTitlesMessagesAndAnswers() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var clock = new ContentSearchClock();
            await using var composed = new Composition(f, contentSearchTime: clock);
            var title = await composed.Workspace.CreateAsync(new("What is the current time in Seattle"), RequestOrigin.LocalUi, f.Token);
            var body = await composed.Workspace.CreateAsync(new("Travel"), RequestOrigin.LocalUi, f.Token);
            var user = await WindowsSqliteConversationTests.Submit(f, body.Authority.SessionId, "Seattle and SEATTLE");
            var answer = await RetainSearchAnswer(f, "In **Seattle**");
            var model = composed.Model;
            await RunContentSearch(model, clock, "seattl");
            model.Sessions.Select(row => row.Authority.SessionId).Should()
                .BeEquivalentTo([title.Authority.SessionId, body.Authority.SessionId, f.Request.SessionId]);
            await model.OpenContentSessionAsync(model.Sessions.Single(row => row.Authority == title.Authority));
            model.SelectedListSession!.Authority.Should().Be(title.Authority);
            model.SelectedContentOccurrence.Should().BeNull();
            model.ContentMatchPosition.Should().BeEmpty();

            await RunContentSearch(model, clock, "AtT");
            var userRow = model.Sessions.Single(row => row.Authority == body.Authority);
            await model.OpenContentSessionAsync(userRow);
            model.SelectedContentOccurrence!.Message.Should().Be(user.Message);
            model.SelectedContentOccurrence.Span.Should().Be(new SessionHistorySearch.TextMatch(2, 3));
            await model.MoveContentMatchAsync(previous: false);
            model.ContentMatchPosition.Should().Be("Match 2 of 2");
            model.SelectedContentOccurrence!.Span.Should().Be(new SessionHistorySearch.TextMatch(14, 3));
            await model.MoveContentMatchAsync(previous: true);
            model.ContentMatchPosition.Should().Be("Match 1 of 2");
            await model.OpenContentSessionAsync(model.Sessions.Single(row => row.Authority.SessionId == f.Request.SessionId));
            model.SelectedContentOccurrence!.Message.Should().Be(answer);
            model.SelectedContentOccurrence.Field.Should().Be(SessionsViewModel.ContentField.Assistant);
            await model.OpenContentSessionAsync(userRow);
            model.ContentMatchPosition.Should().Be("Match 1 of 2");
            await RunContentSearch(model, clock, "Sea*");
            model.Sessions.Should().BeEmpty();
            await RunContentSearch(model, clock, "Seattle and");
            model.Sessions.Should().ContainSingle().Which.Authority.Should().Be(body.Authority);
        });

    [Fact]
    public Task ContentSearchDisplaysRetryRetiredOriginalFieldsAndCommandAnchorWithoutAddingActiveContext() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var adapter = new NativeRetryAdapter { TimeoutSecond = false };
            var clock = new ContentSearchClock();
            await using var composed = new Composition(f, adapter: adapter, contentSearchTime: clock);
            var model = composed.Model;
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            model.ComposerBody = "prefix original";
            await model.SubmitConversationAsync();
            model.ComposerBody = "needle unique retired prompt";
            await model.SubmitConversationAsync();
            await model.ReadConversationAsync();
            var prefix = model.ConversationMessages.Single(message => message.Sequence == 1);
            var original = model.ConversationMessages.Single(message => message.Sequence == 2);
            original.AssistantResponse!.Body.Should().Contain("needle");
            var target = model.SelectedSessionRecord!;
            var command = await RetainContentCommand(composed.Workspace, target, "show needle",
                "needle status", "needle reply", f.Token);
            command.AfterMessageSequence.Should().Be(original.Sequence);
            await model.ReviewNativeRetryAsync(prefix, static () => true);
            model.HasNativeRetryReview.Should().BeTrue(model.ConversationStatus);
            await model.ConfirmNativeRetryAsync();
            await model.ReadConversationAsync();
            adapter.Calls.Should().Be(3);
            model.ConversationMessages.Should().ContainSingle().Which.Sequence.Should().Be(3);
            var activeBefore = await composed.Conversation.ReadActivePathAsync(target, static () => true, f.Token);
            activeBefore.Should().NotBeNull();
            activeBefore!.Active.Should().NotContain(reference => reference.Request == original.Request);
            model.ComposerBody = "independent unsent";
            var audit = WindowsSqliteConversationTests.AuditText(f);
            var retention = await f.Store.ReadRetentionAsync(target.Authority.SessionId, f.Token);
            var view = new SessionInteractionView { DataContext = model };
            var window = new Window { Content = view, Width = 1200, Height = 900 };
            window.Show();
            try
            {
                await RunContentSearch(model, clock, "needle");
                model.Sessions.Should().ContainSingle().Which.Authority.Should().Be(target.Authority);
                view.SessionListFor(model.Sessions.Single()).SelectedItem = model.Sessions.Single();
                await view.Operation;
                for (var ordinal = 0; ordinal < 5; ordinal++)
                {
                    var occurrence = model.SelectedContentOccurrence!;
                    occurrence.Text.Substring(occurrence.Span.Start, occurrence.Span.Length).Should().Be("needle");
                    model.ContentMatchPosition.Should().Be($"Match {ordinal + 1} of 5");
                    model.DisplayedConversationMessages.Should().Equal(original);
                    view.FindControl<ItemsControl>("ConversationMessageItems")!.ItemsSource!
                        .Cast<ConversationMessage>().Should().Equal(original);
                    model.ConversationMessages.Should().BeEmpty("the active-path/context projection must still reject this superseded row");
                    model.CanOpenHistoryContext.Should().BeFalse();
                    var highlighted = view.GetVisualDescendants().OfType<ContentSearchText>()
                        .Single(text => ReferenceEquals(text.CurrentMatch, occurrence));
                    highlighted.IsFocused.Should().BeTrue();
                    string.Concat(highlighted.Inlines!.OfType<Run>().Select(run => run.Text)).Should().Be(occurrence.Text);
                    if (ordinal < 2) { occurrence.Message.Should().Be(original); }
                    else
                    {
                        occurrence.Command.Should().Be(command);
                        model.LeadingKoraEntries.Should().BeEmpty("the retained command must be anchored only after its original row");
                        view.GetVisualDescendants().OfType<ContentSearchText>()
                            .Count(text => ReferenceEquals(text.CurrentMatch, occurrence)).Should().Be(1);
                    }
                    if (ordinal < 4) { await ClickContent(view, "NextContentMatch"); }
                }
                var activeAfter = await composed.Conversation.ReadActivePathAsync(target, static () => true, f.Token);
                activeAfter!.Head.Should().Be(activeBefore.Head);
                activeAfter.Active.Should().Equal(activeBefore.Active);
                adapter.Inputs[^1].Should().NotContain("needle").And.NotContain("unique retired prompt");
                adapter.Calls.Should().Be(3, "search navigation must not execute the model again");
                model.ComposerBody.Should().Be("independent unsent");
                model.ClearContentSearch();
                model.DisplayedConversationMessages.Should().BeEmpty("retiring the located search source removes the display-only exemption");
                view.FindControl<ItemsControl>("ConversationMessageItems")!.ItemsSource!
                    .Cast<ConversationMessage>().Should().BeEmpty();
                model.SelectedContentOccurrence.Should().BeNull();
                await model.ReadConversationAsync();
                model.DisplayedConversationMessages.Should().ContainSingle().Which.Sequence.Should().Be(3);
                view.FindControl<ItemsControl>("ConversationMessageItems")!.ItemsSource!
                    .Cast<ConversationMessage>().Should().ContainSingle().Which.Sequence.Should().Be(3,
                        "ordinary reads must notify the separate display projection");
                model.ConversationMessages.Should().Equal(model.DisplayedConversationMessages);
                WindowsSqliteConversationTests.AuditText(f).Should().Be(audit);
                (await f.Store.ReadRetentionAsync(target.Authority.SessionId, f.Token)).Should().Be(retention);
            }
            finally { model.Close(); await model.JoinStoreWorkAsync(); window.Close(); }
        });

    [Fact]
    public Task ContentSearchIncludesTitleOnlyAndContentOnlyAndOpensEachSessionOnce() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var clock = new ContentSearchClock();
            await using var composed = new Composition(f, contentSearchTime: clock);
            var title = await composed.Workspace.CreateAsync(new("Café"), RequestOrigin.LocalUi, f.Token);
            var both = await composed.Workspace.CreateAsync(new("Café"), RequestOrigin.LocalUi, f.Token);
            var message = await WindowsSqliteConversationTests.Submit(f, both.Authority.SessionId, "café");
            await WindowsSqliteConversationTests.Submit(f, f.Request.SessionId, "café");
            var model = composed.Model;
            await RunContentSearch(model, clock, "CAFE\u0301");
            model.Sessions.Select(row => row.Authority.SessionId).Should()
                .BeEquivalentTo([title.Authority.SessionId, both.Authority.SessionId, f.Request.SessionId]);
            await model.OpenContentSessionAsync(model.Sessions.Single(row => row.Authority == both.Authority));
            model.SelectedContentOccurrence!.Message.Should().Be(message.Message);
            model.ContentMatchPosition.Should().Be("Match 1 of 1");
            await model.OpenContentSessionAsync(model.Sessions.Single(row => row.Authority == title.Authority));
            model.SelectedListSession!.Authority.Should().Be(title.Authority);
            model.ContentMatchPosition.Should().BeEmpty();
            model.DisplayedConversationMessages.Should().BeEmpty();
            model.CanCompose.Should().BeTrue();
        });

    [Fact]
    public Task ContentSearchAutomaticallyTraversesEveryMetadataPageAndFindsCommandOnlyDoneSession() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var clock = new ContentSearchClock();
            await using var composed = new Composition(f, contentSearchTime: clock);
            var rows = new List<SessionWorkspaceEntry>();
            for (var index = 0; index < 51; index++)
            { rows.Add(await composed.Workspace.CreateAsync(new("Same name"), RequestOrigin.LocalUi, f.Token)); }
            var last = rows.MaxBy(row => row.Authority.SessionId.Value.ToString("D"), StringComparer.Ordinal)!;
            using (var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
                HostActivityLayer.Application, HostOperation.Request))
            {
                (await composed.Workspace.SearchListAsync(SessionListSearchKind.Browse, SessionListFilter.All,
                    string.Empty, null, 50, f.Token)).Records.Should().NotContain(last);
                root.Complete(HostOperationOutcome.Completed);
            }
            var entry = await RetainContentCommand(composed.Workspace, last, "show needle", "needle status", "needle reply", f.Token);
            var authority = await composed.Workspace.ChangeLifecycleAsync(last.Authority.SessionId,
                last.Authority.Generation, false, RequestOrigin.LocalUi, f.Token);
            var model = composed.Model;
            await model.RefreshAsync();
            model.SessionFilter = SessionListFilter.Active;
            model.Sessions.Should().NotContain(row => row.Authority.SessionId == last.Authority.SessionId);
            var audit = WindowsSqliteConversationTests.AuditText(f);
            var retention = await f.Store.ReadRetentionAsync(last.Authority.SessionId, f.Token);
            await RunContentSearch(model, clock, "eEdL");
            model.Sessions.Should().ContainSingle().Which.Authority.Should().Be(authority);
            model.SelectedSessionRecord.Should().BeNull("typing never selects or creates a conversation");
            var result = model.Sessions.Single();
            await model.OpenContentSessionAsync(result);
            model.SelectedSessionRecord!.Authority.Should().Be(authority);
            model.SelectedContentOccurrence!.Command.Should().Be(entry);
            model.ConversationMessages.Should().BeEmpty("a command-only session has no fabricated USER anchor");
            model.KoraEntries.Should().Equal(entry);
            model.ContentMatchPosition.Should().Be("Match 1 of 3");
            model.CanPreviousContentMatch.Should().BeFalse();
            await model.MoveContentMatchAsync(previous: false);
            await model.MoveContentMatchAsync(previous: false);
            model.ContentMatchPosition.Should().Be("Match 3 of 3");
            model.CanNextContentMatch.Should().BeFalse();
            model.ClearContentSearch();
            model.KoraEntries.Should().Equal(new[] { entry }, "clearing a highlight keeps the exact already displayed command");
            model.SessionFilter.Should().Be(SessionListFilter.Active);
            model.SelectedSessionRecord!.Authority.Should().Be(authority);
            model.AutomaticSelectionSource.Should().BeNull("clearing must not auto-open another session");
            (await f.Store.ReadRetentionAsync(last.Authority.SessionId, f.Token)).Should().Be(retention);
            WindowsSqliteConversationTests.AuditText(f).Should().Be(audit);
            composed.Audit.Events.Should().BeEmpty();
        });

    [Fact]
    public Task ContentSearchNativeSelectionHighlightsOriginalFieldsAndPreservesIndependentComposers() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var user = (await WindowsSqliteConversationTests.Submit(f, f.Request.SessionId, "needle needle original")).Message;
            const string answerText = "Brief response:\nneedle\n\nDetailed response:\n**needle**";
            var answer = await RetainSearchAnswer(f, answerText);
            var clock = new ContentSearchClock();
            var playback = new NativeAnswerPlayback();
            await using var composed = new Composition(f, contentSearchTime: clock, answerPlayback: playback);
            SessionWorkspaceEntry first;
            using (var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
                HostActivityLayer.Application, HostOperation.Request))
            {
                first = (await composed.Workspace.SearchListAsync(SessionListSearchKind.ExactId, SessionListFilter.All,
                    f.Request.SessionId.Value.ToString("D"), null, 1, f.Token)).Records.Single();
                root.Complete(HostOperationOutcome.Completed);
            }
            var command = await RetainContentCommand(composed.Workspace, first, "show needle", "needle status", "needle needle", f.Token);
            using (HostActivity.BeginRoot(answer.Request, HostActivityLayer.Desktop, HostOperation.Presentation))
            {
                (await f.Store.MarkOutputVisibleAsync(first, answer, static () => true, f.Token)).Should().BeTrue();
            }
            var second = await composed.Workspace.CreateAsync(new("Same name"), RequestOrigin.LocalUi, f.Token);
            await WindowsSqliteConversationTests.Submit(f, second.Authority.SessionId, "needle second");
            var model = composed.Model;
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single(row => row.Authority.SessionId == second.Authority.SessionId));
            model.ComposerBody = "second unsent";
            var view = new SessionInteractionView { DataContext = model };
            var window = new Window { Content = view, Width = 1200, Height = 900 };
            window.Show();
            try
            {
                var audit = WindowsSqliteConversationTests.AuditText(f);
                await RunContentSearch(model, clock, "eEdL");
                model.SelectedSessionRecord!.Authority.SessionId.Should().Be(second.Authority.SessionId);
                model.ComposerBody.Should().Be("second unsent");
                var firstRow = model.Sessions.Single(row => row.Authority.SessionId == first.Authority.SessionId);
                view.SessionListFor(firstRow).SelectedItem = firstRow;
                await view.Operation;
                model.SelectedContentOccurrence!.Message.Should().Be(user);
                model.ContentMatchPosition.Should().Be("Match 1 of 8");
                model.ComposerBody = "first unsent";
                await ClickContent(view, "NextContentMatch");
                await ClickContent(view, "NextContentMatch");
                model.SelectedContentOccurrence!.Message.Should().Be(answer);
                var highlighted = view.GetVisualDescendants().OfType<ContentSearchText>().Single(text =>
                    ReferenceEquals(text.CurrentMatch, model.SelectedContentOccurrence));
                string.Concat(highlighted.Inlines!.OfType<Run>().Select(run => run.Text)).Should().Be(answerText);
                highlighted.IsFocused.Should().BeTrue();
                highlighted.Inlines!.OfType<Run>().Single(run => run.Background is not null).Text.Should().Be("eedl");
                await ClickContent(view, "NextContentMatch");
                await ClickContent(view, "NextContentMatch");
                model.SelectedContentOccurrence!.Command.Should().Be(command);
                model.SelectedContentOccurrence.Field.Should().Be(SessionsViewModel.ContentField.Command);
                while (model.CanNextContentMatch) { await ClickContent(view, "NextContentMatch"); }
                model.ContentMatchPosition.Should().Be("Match 8 of 8");
                await ClickContent(view, "PreviousContentMatch");
                model.ContentMatchPosition.Should().Be("Match 7 of 8");
                var secondRow = model.Sessions.Single(row => row.Authority.SessionId == second.Authority.SessionId);
                view.SessionListFor(secondRow).SelectedItem = secondRow;
                await view.Operation;
                model.ComposerBody.Should().Be("second unsent");
                view.SessionListFor(firstRow).SelectedItem = firstRow;
                await view.Operation;
                model.ComposerBody.Should().Be("first unsent");
                playback.Calls.Should().Be(0);
                ReadingLayout(window);
                await model.OutputVisibilityOperation;
                (await f.Store.ReadUnseenOutputsAsync(f.Token))[first.Authority.SessionId].Should().Be(answer.Request.RequestId,
                    "a search match is not the live conversation tail");
                WindowsSqliteConversationTests.AuditText(f).Should().Be(audit);
                composed.Audit.Events.Should().BeEmpty();
            }
            finally { model.Close(); await model.JoinStoreWorkAsync(); window.Close(); }
            model.ContentQuery.Should().BeEmpty();
            model.SelectedContentOccurrence.Should().BeNull();
        });

    [Fact]
    public Task ContentSearchDoesNotStopAfterTwentyFiveMatchingMessages() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            for (var index = 0; index < 27; index++)
            { await WindowsSqliteConversationTests.Submit(f, f.Request.SessionId, "needle original " + index); }
            var clock = new ContentSearchClock();
            await using var composed = new Composition(f, contentSearchTime: clock);
            await RunContentSearch(composed.Model, clock, "needle");
            await composed.Model.OpenContentSessionAsync(composed.Model.Sessions.Single());
            composed.Model.ContentMatchPosition.Should().Be("Match 1 of 27");
            for (var index = 1; index < 27; index++) { await composed.Model.MoveContentMatchAsync(previous: false); }
            composed.Model.SelectedContentOccurrence!.Message!.Sequence.Should().Be(27);
            composed.Model.CanNextContentMatch.Should().BeFalse();
        });

    [Theory]
    [InlineData("edit")]
    [InlineData("clear")]
    [InlineData("close")]
    [InlineData("private")]
    [InlineData("control")]
    public Task ContentSearchCoalescesLatestQueryAndJoinsNoncooperativePhysicalReader(string change) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            await WindowsSqliteConversationTests.Submit(f, f.Request.SessionId, "needle retained");
            var snapshot = await f.Store.ReadConversationPageAsync(f.Request.SessionId, null, 25, f.Token);
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource<ConversationPage>(TaskCreationOptions.RunContinuationsAsynchronously);
            var calls = 0;
            CancellationToken observed = default;
            var reader = new SearchReader((session, cursor, limit, token) =>
            {
                if (Interlocked.Increment(ref calls) != 1) { return f.Store.ReadConversationPageAsync(session, cursor, limit, token); }
                observed = token;
                entered.TrySetResult();
                return new(release.Task);
            }, readMetadata: f.Store.ReadMetadataAsync);
            var clock = new ContentSearchClock();
            await using var composed = new Composition(f, conversationReader: reader, contentSearchTime: clock);
            var model = composed.Model;
            model.ContentQuery = "needle";
            clock.Advance(149);
            reader.Reads.Should().Be(0);
            clock.Advance(1);
            await entered.Task.WaitAsync(f.Token);
            var pending = model.ContentSearchOperation;
            if (string.Equals(change, "edit", StringComparison.Ordinal)) { model.ContentQuery = "other"; }
            if (string.Equals(change, "clear", StringComparison.Ordinal)) { model.ClearContentSearch(); }
            if (string.Equals(change, "close", StringComparison.Ordinal)) { model.Close(); }
            if (string.Equals(change, "private", StringComparison.Ordinal)) { composed.Access.CanInspect = false; }
            if (string.Equals(change, "control", StringComparison.Ordinal)) { composed.Access.ControlRevision++; }
            var responsive = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Dispatcher.UIThread.Post(() => responsive.SetResult());
            await responsive.Task.WaitAsync(f.Token);
            model.Sessions.Should().BeEmpty();
            reader.Reads.Should().Be(1);
            pending.IsCompleted.Should().BeFalse("cancellation does not physically join an uncooperative reader");
            if (change is "edit" or "clear" or "close") { observed.IsCancellationRequested.Should().BeTrue(); }
            release.SetResult(snapshot);
            if (string.Equals(change, "edit", StringComparison.Ordinal))
            {
                await clock.WaitForTimers(2, f.Token);
                clock.Advance(150);
            }
            await pending;
            model.CanCancelContentSearch.Should().BeFalse();
            model.SelectedContentOccurrence.Should().BeNull();
            model.ContentQuery.Should().Be(string.Equals(change, "edit", StringComparison.Ordinal) ? "other" : string.Empty);
            if (string.Equals(change, "edit", StringComparison.Ordinal)) { model.ContentSearchStatus.Should().Contain("No sessions match"); }
            composed.Audit.Events.Should().BeEmpty();
        });

    [Theory]
    [InlineData("rename")]
    [InlineData("lifecycle")]
    [InlineData("private")]
    [InlineData("control")]
    [InlineData("corrupt")]
    [InlineData("forged")]
    public Task ContentSearchStaleOrCallerCopiedRowsNeverOpenReplacement(string change) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            await RetainSearchAnswer(f, "needle retained");
            var clock = new ContentSearchClock();
            await using var composed = new Composition(f, contentSearchTime: clock);
            var model = composed.Model;
            await RunContentSearch(model, clock, "needle");
            var row = model.Sessions.Single();
            if (string.Equals(change, "rename", StringComparison.Ordinal))
            { await composed.Workspace.RenameAsync(row.Authority.SessionId, row.Authority.Generation, 1, new("Renamed"), RequestOrigin.LocalUi, f.Token); }
            if (string.Equals(change, "lifecycle", StringComparison.Ordinal))
            { await composed.Workspace.ChangeLifecycleAsync(row.Authority.SessionId, row.Authority.Generation, false, RequestOrigin.LocalUi, f.Token); }
            if (string.Equals(change, "private", StringComparison.Ordinal)) { composed.Access.CanInspect = false; }
            if (string.Equals(change, "control", StringComparison.Ordinal)) { composed.Access.ControlRevision++; }
            if (string.Equals(change, "corrupt", StringComparison.Ordinal))
            { f.Mutate("UPDATE conversation_messages SET payload=json_set(payload,'$.AssistantResponse.Body','replacement')"); }
            if (string.Equals(change, "forged", StringComparison.Ordinal)) { row = row with { Metadata = row.Metadata }; }
            await model.OpenContentSessionAsync(row);
            model.SelectedSessionRecord.Should().BeNull();
            model.SelectedContentOccurrence.Should().BeNull();
            model.ConversationMessages.Should().BeEmpty();
            model.ContentSearchStatus.Should().NotBeEmpty();
        });

    [Fact]
    public Task ContentSearchRejectsChangedTerminalHeadAndRevokesItsOwnPreviouslyLocatedPage() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var answer = await RetainSearchAnswer(f, "needle retained");
            var pending = WindowsSqliteConversationTests.Fresh(f.Request.SessionId);
            using (var root = HostActivity.BeginRoot(pending, HostActivityLayer.Application, HostOperation.Request))
            { await f.Store.RetainConversationMessageAsync(pending, new(1), 1, "needle pending", static () => true, f.Token); }
            var clock = new ContentSearchClock();
            await using var composed = new Composition(f, contentSearchTime: clock);
            await RunContentSearch(composed.Model, clock, "needle");
            await composed.Model.OpenContentSessionAsync(composed.Model.Sessions.Single());
            composed.Model.SelectedContentOccurrence!.Message.Should().Be(answer);
            using (var root = HostActivity.BeginRoot(pending, HostActivityLayer.Application, HostOperation.Request))
            {
                await f.Store.CompleteConversationSubmissionAsync(pending, Kora.Core.Dependencies.ModelTurnOutcome.Unavailable,
                    Kora.Core.Dependencies.ModelTurnReason.UnregisteredModel, static () => true, f.Token);
            }
            await composed.Model.MoveContentMatchAsync(previous: false);
            composed.Model.SelectedContentOccurrence.Should().BeNull();
            composed.Model.ConversationMessages.Should().BeEmpty();
            composed.Model.ContentSearchStatus.Should().Contain("changed");
        });

    [Theory]
    [InlineData("!")]
    [InlineData("oversized")]
    [InlineData("too-many")]
    [InlineData("long-word")]
    [InlineData("utf8")]
    [InlineData("malformed")]
    public Task ContentSearchInvalidQueryReadsNothingAndPreservesExactInput(string query) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            var clock = new ContentSearchClock();
            var reader = new SearchReader((_, _, _, _) => throw new InvalidOperationException("Must not read"));
            await using var composed = new Composition(f, conversationReader: reader, contentSearchTime: clock);
            query = query switch
            {
                "oversized" => new string('a', 257),
                "too-many" => string.Join(' ', Enumerable.Range(0, 33)),
                "long-word" => new string('a', 65),
                "utf8" => string.Join(' ', Enumerable.Repeat(new string('界', 64), 3)),
                "malformed" => "\ud800",
                _ => query,
            };
            composed.Model.ContentQuery = query;
            await composed.Model.ContentSearchOperation;
            composed.Model.ContentQuery.Should().Be(query);
            composed.Model.ContentQueryInvalid.Should().BeTrue();
            composed.Model.ContentSearchStatus.Should().Contain("Enter up to");
            reader.Reads.Should().Be(0);
            clock.TimerCount.Should().Be(0);
        });

    [Fact]
    public Task ContentSearchReadDenialIsUnavailableNotSuccessfulEmptyCorpus() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            var clock = new ContentSearchClock();
            var reader = new SearchReader((_, _, _, _) => throw new IOException("Synthetic read denial"),
                readMetadata: f.Store.ReadMetadataAsync);
            await using var composed = new Composition(f, conversationReader: reader, contentSearchTime: clock);
            await RunContentSearch(composed.Model, clock, "needle");
            composed.Model.Sessions.Should().BeEmpty();
            composed.Model.ContentSearchStatus.Should().Contain("couldn't finish").And.NotContain("No sessions match");
        });

    private static async Task RunContentSearch(SessionsViewModel model, ContentSearchClock clock, string query)
    {
        var timers = clock.TimerCount;
        model.ContentQuery = query;
        await clock.WaitForTimers(timers + 1, TestContext.Current.CancellationToken);
        clock.Advance(150);
        await model.ContentSearchOperation;
    }

    private static async Task ClickContent(SessionInteractionView view, string name)
    {
        view.FindControl<Button>(name)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await view.Operation;
    }

    private static async Task<KoraConversationEntry> RetainContentCommand(Kora.Application.Hosting.SessionWorkspaceService workspace,
        SessionWorkspaceEntry target, string command, string title, string body, CancellationToken token)
    {
        using var root = HostActivity.BeginRoot(new(new(Guid.NewGuid()), target.Authority.SessionId,
            new(Guid.NewGuid()), RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request);
        var admission = await workspace.AdmitKoraEntryAsync(target, command, token);
        return await workspace.RetainKoraEntryAsync(admission, KoraEntryRetention.Content, KoraEntryOutcome.Information,
            title, body, static () => true, token);
    }

    private sealed class ContentSearchClock : TimeProvider
    {
        private readonly List<SearchTimer> timers = [];
        private readonly List<(int Count, TaskCompletionSource Signal)> waiters = [];
        private long milliseconds;
        internal int TimerCount => timers.Count;
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new SearchTimer(this, callback, state);
            timer.Change(dueTime, period);
            timers.Add(timer);
            foreach (var waiter in waiters.Where(waiter => waiter.Count <= timers.Count).ToArray())
            { waiter.Signal.TrySetResult(); waiters.Remove(waiter); }
            return timer;
        }
        internal Task WaitForTimers(int count, CancellationToken token)
        {
            if (timers.Count >= count) { return Task.CompletedTask; }
            var signal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            waiters.Add((count, signal));
            return signal.Task.WaitAsync(token);
        }
        internal void Advance(int elapsed)
        {
            milliseconds += elapsed;
            foreach (var timer in timers.ToArray()) { timer.Fire(milliseconds); }
        }
        private sealed class SearchTimer(ContentSearchClock clock, TimerCallback callback, object? state) : ITimer
        {
            private long due;
            private bool disposed;
            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                due = dueTime == Timeout.InfiniteTimeSpan ? long.MaxValue : clock.milliseconds + (long)dueTime.TotalMilliseconds;
                return !disposed;
            }
            internal void Fire(long now)
            {
                if (disposed || now < due) { return; }
                disposed = true;
                callback(state);
            }
            public void Dispose() => disposed = true;
            public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
        }
    }
}

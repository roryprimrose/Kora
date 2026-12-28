using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Diagnostics;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class AdaptiveInteractionTests
{
    [Fact]
    public async Task RepeatedNativeRequestAuditKeepsEvidenceOutOfTheTimelineAcrossReloads()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            var store = f.Native.Interactions;
            var target = f.Conversation;
            var request = new HostRequest(new(Guid.NewGuid()), target.Authority.SessionId, new(Guid.NewGuid()), RequestOrigin.LocalUi);
            var turn = new ModelTurnProvenance(new(Guid.NewGuid()), request, ModelProviderSelection.OllamaCandidate);
            using (HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request))
            {
                var metadata = target.Metadata!.Revision.Value;
                await store.RetainConversationMessageAsync(request, target.Authority.Generation, metadata,
                    "original question", static () => true, f.Native.Token);
                await store.BeginConversationExecutionAsync(request, turn, metadata, static () => true, f.Native.Token);
                await store.CompleteConversationExecutionAsync(request,
                    new(ModelTurnOutcome.Succeeded, ModelTurnReason.ProviderOutcome, turn, new("retained answer", null)),
                    static () => true, f.Native.Token);
            }
            await f.Run("show sessions");
            await f.Model.OpenAsync(f.Model.Sessions.Single(row => row.Authority == target.Authority));
            f.Model.ComposerBody = "what version are you running";
            await f.Model.SubmitConversationAsync();
            f.Admission.AllowUnavailable = true;
            f.Model.ComposerBody = "another original question";
            await f.Model.SubmitConversationAsync();
            await f.Model.ReadConversationAsync();
            var messages = f.Model.ConversationMessages.ToArray();
            var commands = f.Model.KoraEntries.ToArray();
            messages.Should().HaveCount(2);
            messages[0].AssistantResponse.Should().NotBeNull();
            commands.Should().ContainSingle();
            var before = await store.ReadConversationPageAsync(target.Authority.SessionId, null, 25, f.Native.Token);
            var retention = await store.ReadRetentionAsync(target.Authority.SessionId, f.Native.Token);
            var calls = f.Admission.Calls;
            await f.Run("disable local models");
            await f.Run("disable hosted models");
            f.Model.ComposerBody = "unsent text stays here";
            var view = f.Window!.SessionView;
            SessionEvidenceDetail? first = null;
            for (var index = 0; index < 3; index++)
            {
                f.Window.UpdateLayout();
                var audit = view.GetVisualDescendants().OfType<Button>().Single(button =>
                    string.Equals(button.Name, "ReadRequestAudit", StringComparison.Ordinal)
                    && ReferenceEquals(button.DataContext, messages[0]));
                audit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await view.Operation;
                var detail = f.Model.LastEvidenceDetail!;
                first ??= detail;
                detail.RequestMessage.Should().BeSameAs(messages[0]);
                detail.Page.Records.Should().NotBeEmpty().And.OnlyContain(record =>
                    record.Host!.SessionId == request.SessionId && record.Host.RequestId == request.RequestId
                    && record.Host.TaskId == request.TaskId);
                view.DetailsVisible.Should().BeTrue(f.Model.ConversationStatus);
                AssertNoEvidenceInTimeline(view);
                f.Model.ConversationMessages.Should().Equal(messages);
                f.Model.KoraEntries.Should().Equal(commands);
            }
            var tabs = view.FindControl<TabControl>("DocumentTabs")!;
            tabs.SelectedItem = tabs.Items[0];
            await view.Operation;
            f.Model.LastEvidenceDetail.Should().BeSameAs(first);
            RequestEvidenceText(view).Text.Should().NotBeNull();
            view.HideDetails();
            await view.ShowAvailableDetailsAsync(f.Model, choose: true);
            var choice = view.GetVisualDescendants().OfType<Button>().Single(button =>
                string.Equals(button.Name, "OpenSessionEvidence", StringComparison.Ordinal)
                && ReferenceEquals(button.DataContext, first));
            choice.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await view.Operation;
            f.Model.LastEvidenceDetail.Should().BeSameAs(first);
            view.DetailsVisible.Should().BeTrue();
            await f.Model.ReadConversationAsync();
            AssertNoEvidenceInTimeline(view);
            await f.Model.OpenAsync(f.Model.Sessions.First(row => row.Authority.IsActive && row.Authority != target.Authority));
            await f.Model.OpenAsync(f.Model.Sessions.Single(row => row.Authority == target.Authority));
            AssertNoEvidenceInTimeline(view);
            f.Model.ConversationMessages.Should().Equal(messages);
            f.Model.KoraEntries.Should().Equal(commands);
            f.Model.ComposerBody.Should().Be("unsent text stays here");
            f.Admission.Calls.Should().Be(calls);
            var after = await store.ReadConversationPageAsync(target.Authority.SessionId, null, 25, f.Native.Token);
            after.Messages.Should().Equal(before.Messages);
            after.Ceiling.Should().Be(before.Ceiling);
            after.HeadRevision.Should().Be(before.HeadRevision);
            (await store.ReadRetentionAsync(target.Authority.SessionId, f.Native.Token)).Should().Be(retention);
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MainCompactOrNarrowRequestAuditOpensItsExactEvidenceDespiteTheIntentionalLayoutChange(bool compact)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await PrepareDocumentMessages(f, 1);
            if (compact) { await f.Run("collapse conversation"); }
            else { f.Window!.Width = 720; }
            var view = f.Window!.SessionView;
            f.Window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            f.Window.UpdateLayout();
            f.Window.IsExpanded.Should().Be(!compact);
            if (!compact) { view.Bounds.Width.Should().BeLessThan(1000); }
            var message = f.Model.ConversationMessages.Single();
            var audit = view.GetVisualDescendants().OfType<Button>().Single(button =>
                string.Equals(button.Name, "ReadRequestAudit", StringComparison.Ordinal)
                && ReferenceEquals(button.DataContext, message));
            audit.IsEffectivelyVisible.Should().BeTrue();
            audit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await view.Operation;
            f.Window.UpdateLayout();
            f.Window.IsExpanded.Should().BeTrue();
            view.DetailsVisible.Should().BeTrue(f.Model.ConversationStatus);
            if (!compact) { view.FindControl<Grid>("ConversationPane")!.IsEffectivelyVisible.Should().BeFalse(); }
            var detail = f.Model.EvidenceDetails.Should().ContainSingle().Subject;
            detail.RequestMessage.Should().BeSameAs(message);
            detail.Page.Records.Should().NotBeEmpty().And.OnlyContain(record =>
                record.Host!.SessionId == message.Request.SessionId
                && record.Host.RequestId == message.Request.RequestId && record.Host.TaskId == message.Request.TaskId);
            var body = RequestEvidenceText(view);
            body.Text.Should().Contain("A message submission was recorded as successful.").And.Contain("Committed interaction audit")
                .And.NotContain("kora-evidence:").And.NotContain(message.Body);
            await view.RevalidateEvidenceAsync();
            view.DetailsVisible.Should().BeTrue();
            AssertNoEvidenceInTimeline(view);
            f.Window.Hide();
            await view.RevalidateEvidenceAsync();
            body.Text.Should().BeNull();
            view.DetailsVisible.Should().BeFalse();
            f.Model.EvidenceDetails.Should().BeEmpty();
            f.Admission.Calls.Should().Be(1);
        });
    }

    private static void AssertNoEvidenceInTimeline(SessionInteractionView view)
    {
        view.UpdateLayout();
        var timeline = view.FindControl<ScrollViewer>("ConversationScroll")!;
        timeline.GetVisualDescendants().OfType<Control>()
            .Should().NotContain(control => control.DataContext is SessionEvidenceDetail);
        timeline.GetVisualDescendants().OfType<Button>()
            .Should().NotContain(button => string.Equals(button.Name, "OpenSessionEvidence", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("hide")]
    [InlineData("privacy")]
    [InlineData("binding")]
    public async Task RequestAuditHandoffCannotReopenOrDiscloseAfterItsOriginalPresenterIsRetired(string boundary)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await PrepareDocumentMessages(f, 1);
            await f.Run("collapse conversation");
            var window = f.Window!;
            var view = window.SessionView;
            var model = f.Model;
            var present = model.PresentEvidenceDetails!;
            var admittedAfterRetirement = true;
            model.PresentEvidenceDetails = (detail, admitted, validate) =>
            {
                if (string.Equals(boundary, "hide", StringComparison.Ordinal)) { window.Hide(); }
                else if (string.Equals(boundary, "privacy", StringComparison.Ordinal)) { f.Native.Access.SetOpen(false); }
                else { view.DataContext = null; }
                admittedAfterRetirement = admitted();
                return present(detail, admitted, validate);
            };
            window.UpdateLayout();
            view.GetVisualDescendants().OfType<Button>().Single(button =>
                string.Equals(button.Name, "ReadRequestAudit", StringComparison.Ordinal))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await view.Operation;
            admittedAfterRetirement.Should().BeFalse("the layout handoff cannot outlive its original native owner and binding");
            view.DetailsVisible.Should().BeFalse();
            view.FindControl<ContentControl>("DetailsContent")!.GetVisualDescendants()
                .OfType<Kora.Controls.NamedTextBlock>().Should().BeEmpty();
            if (string.Equals(boundary, "hide", StringComparison.Ordinal)) { window.IsVisible.Should().BeFalse(); }
            model.EvidenceDetails.Should().BeEmpty();
            f.Admission.Calls.Should().Be(1);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OriginalMessageOpensOnlyItsCommittedRequestAuditWithoutReplayOrActivityRenewal(bool done)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.SelectConversation();
            f.Admission.AllowUnavailable = true;
            f.Model.ComposerBody = "first original request";
            await f.Model.SubmitConversationAsync();
            f.Model.ComposerBody = "second independent request";
            await f.Model.SubmitConversationAsync();
            if (done)
            {
                var target = f.Model.SelectedSessionRecord!;
                await f.Native.Sessions.ChangeLifecycleAsync(target.Authority.SessionId, target.Authority.Generation,
                    false, RequestOrigin.LocalUi, f.Native.Token);
                f.Model.SessionFilter = SessionListFilter.All;
                await f.Model.RefreshAsync();
                await f.Model.SelectAsync(f.Model.Sessions.Single(row => row.Authority.SessionId == target.Authority.SessionId));
            }
            await f.Model.ReadConversationAsync();
            var message = f.Model.ConversationMessages[0];
            var other = f.Model.ConversationMessages[1];
            var retained = await f.Native.Interactions.ReadRetentionAsync(message.Request.SessionId, f.Native.Token);
            var calls = f.Admission.Calls;
            f.Model.ComposerBody = "unchanged unsent input";
            var expectedInput = done ? string.Empty : "unchanged unsent input";
            f.Model.ComposerBody.Should().Be(expectedInput, "Done conversations reject edits");
            f.Window!.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            var button = f.Window.SessionView.GetVisualDescendants().OfType<Button>().SingleOrDefault(control =>
                string.Equals(control.Name, "ReadRequestAudit", StringComparison.Ordinal) && ReferenceEquals(control.DataContext, message));
            button.Should().NotBeNull("one exact retained message must offer the complete request-audit operation");
            button!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await f.Window.SessionView.Operation;
            var detail = f.Model.EvidenceDetails.Should().ContainSingle().Subject;
            detail.Source.Should().Be(EvidenceSource.AuthorityAudit);
            detail.Page.Status.Should().Be(EvidencePageStatus.Available);
            detail.Page.Records.Should().NotBeEmpty().And.OnlyContain(record =>
                record.Reference.Source == EvidenceSource.AuthorityAudit
                && record.Host!.SessionId == message.Request.SessionId
                && record.Host.RequestId == message.Request.RequestId
                && record.Host.TaskId == message.Request.TaskId);
            detail.Page.Records.Should().NotContain(record => record.Host!.RequestId == other.Request.RequestId);
            f.Window.SessionView.DetailsVisible.Should().BeTrue();
            f.Window.SessionView.FindControl<TextBlock>("DetailsHeading")!.Text.Should().Contain("request");
            f.Model.ComposerBody.Should().Be(expectedInput);
            f.Admission.Calls.Should().Be(calls);
            f.Model.SelectedSessionRecord!.Authority.IsActive.Should().Be(!done);
            (await f.Native.Interactions.ReadRetentionAsync(message.Request.SessionId, f.Native.Token)).Should().Be(retained);
        });
    }

    [Fact]
    public async Task RequestAuditNextUsesTheSameSignedScopeAndRetiredControlsCannotReadAgain()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            var reader = new RequestAuditReader((ICommittedAuthorityAuditReader)f.Native.Interactions) { OnePerPage = true };
            await f.Initialize(new(reader, f.Native.Access, f.Native.Time, NullLogger<DurableEvidenceQuery>.Instance));
            await f.Run("show sessions");
            await f.SelectConversation();
            f.Admission.AllowUnavailable = true;
            f.Model.ComposerBody = "request with bounded committed outcomes";
            await f.Model.SubmitConversationAsync();
            await f.Model.ReadConversationAsync();
            var message = f.Model.ConversationMessages.Single();
            await f.Model.ReadRequestEvidenceAsync(message, static () => true);
            var first = f.Model.EvidenceDetails.Single();
            first.Page.Cursor.Should().NotBeNull();
            var firstBody = RequestEvidenceText(f.Window!.SessionView);
            var next = f.Window.SessionView.GetVisualDescendants().OfType<Button>()
                .Single(button => string.Equals(button.Name, "NextRequestAudit", StringComparison.Ordinal));
            next.IsEnabled.Should().BeTrue();
            next.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await f.Window.SessionView.Operation;
            f.Model.EvidenceDetails.Should().HaveCount(2, f.Model.ConversationStatus);
            var second = f.Model.LastEvidenceDetail!;
            second.Should().NotBeSameAs(first);
            second.Page.Records.Should().ContainSingle().Which.Reference.Should().NotBe(first.Page.Records.Single().Reference);
            firstBody.Text.Should().BeNull();
            reader.Queries.Should().HaveCount(2).And.OnlyContain(query =>
                query.Source == EvidenceSource.AuthorityAudit
                && query.SessionId == message.Request.SessionId
                && query.RequestId == message.Request.RequestId && query.TaskId == message.Request.TaskId);
            reader.Checkpoints[0].Should().BeNull();
            reader.Checkpoints[1].Should().NotBeNull();
            var displayed = RequestEvidenceText(f.Window.SessionView);
            next.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await f.Window.SessionView.Operation;
            reader.Queries.Should().HaveCount(2, "a held old native Next cannot navigate a replacement");
            displayed.Text.Should().NotBeNull();
            var seen = new HashSet<EvidenceReference> { first.Page.Records.Single().Reference, second.Page.Records.Single().Reference };
            while (f.Model.LastEvidenceDetail!.Page.Cursor is not null)
            {
                f.Window.UpdateLayout();
                var currentNext = f.Window.SessionView.GetVisualDescendants().OfType<Button>()
                    .Single(button => string.Equals(button.Name, "NextRequestAudit", StringComparison.Ordinal));
                currentNext.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await f.Window.SessionView.Operation;
                seen.Add(f.Model.LastEvidenceDetail!.Page.Records.Single().Reference).Should().BeTrue("snapshot pages never wrap");
            }
            f.Window.UpdateLayout();
            f.Window.SessionView.GetVisualDescendants().OfType<Button>()
                .Single(button => string.Equals(button.Name, "NextRequestAudit", StringComparison.Ordinal))
                .IsEnabled.Should().BeFalse("the bounded snapshot has actually ended");
            var reads = reader.Queries.Count;
            f.Window.SessionView.HideDetails();
            displayed.Text.Should().BeNull();
            next.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            reader.Queries.Should().HaveCount(reads);
            f.Admission.Calls.Should().Be(1);
        });
    }

    [Theory]
    [InlineData("hide", false)]
    [InlineData("privacy", false)]
    [InlineData("source", false)]
    [InlineData("hide", true)]
    [InlineData("privacy", true)]
    [InlineData("source", true)]
    public async Task PendingRequestAuditJoinsItsReadAndRefusesLatePublicationAfterRetirement(string change, bool compact)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            var reader = new RequestAuditReader((ICommittedAuthorityAuditReader)f.Native.Interactions);
            await f.Initialize(new(reader, f.Native.Access, f.Native.Time, NullLogger<DurableEvidenceQuery>.Instance));
            await f.Run("show sessions");
            await f.SelectConversation();
            f.Admission.AllowUnavailable = true;
            f.Model.ComposerBody = "request whose evidence is still being read";
            await f.Model.SubmitConversationAsync();
            await f.Model.ReadConversationAsync();
            if (compact) { await f.Run("collapse conversation"); }
            var message = f.Model.ConversationMessages.Single();
            f.Model.ComposerBody = "retain independent unsent input";
            f.Window!.UpdateLayout();
            var button = f.Window.SessionView.GetVisualDescendants().OfType<Button>().Single(control =>
                string.Equals(control.Name, "ReadRequestAudit", StringComparison.Ordinal));
            reader.Hold = true;
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var operation = f.Window.SessionView.Operation;
            await reader.Entered.Task;
            try
            {
                if (string.Equals(change, "hide", StringComparison.Ordinal)) { f.Window.Hide(); }
                else if (string.Equals(change, "privacy", StringComparison.Ordinal)) { f.Native.Access.SetOpen(false); }
                else
                {
                    var target = f.Model.SelectedSessionRecord!;
                    await f.Native.Sessions.RenameAsync(target.Authority.SessionId, target.Authority.Generation,
                        target.Metadata!.Revision.Value, new("changed source"), RequestOrigin.LocalUi, f.Native.Token);
                }
                operation.IsCompleted.Should().BeFalse("revocation is not physical read completion");
                f.Model.EvidenceDetails.Should().BeEmpty();
            }
            finally { reader.Release.TrySetResult(); }
            await operation;
            f.Model.EvidenceDetails.Should().BeEmpty();
            f.Window.SessionView.DetailsVisible.Should().BeFalse();
            f.Admission.Calls.Should().Be(1);
            if (f.Native.Access.CanInspect) { f.Model.ComposerBody.Should().Be("retain independent unsent input"); }
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RequestAuditRejectsCopiedRowsAndRetiresDisplayedPrivateText(bool copied)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            var reader = new RequestAuditReader((ICommittedAuthorityAuditReader)f.Native.Interactions);
            await f.Initialize(new(reader, f.Native.Access, f.Native.Time, NullLogger<DurableEvidenceQuery>.Instance));
            await f.Run("show sessions");
            await f.SelectConversation();
            f.Admission.AllowUnavailable = true;
            f.Model.ComposerBody = "exact original audit source";
            await f.Model.SubmitConversationAsync();
            await f.Model.ReadConversationAsync();
            var message = f.Model.ConversationMessages.Single();
            if (copied)
            {
                await f.Model.ReadRequestEvidenceAsync(message with { }, static () => true);
                reader.Queries.Should().BeEmpty();
                f.Model.EvidenceDetails.Should().BeEmpty();
                f.Window!.SessionView.DetailsVisible.Should().BeFalse();
                f.Model.ConversationStatus.Should().Contain("couldn't load this conversation");
                return;
            }
            await f.Model.ReadRequestEvidenceAsync(message, static () => true);
            var body = RequestEvidenceText(f.Window!.SessionView);
            f.Native.Access.SetOpen(false);
            await f.Window.SessionView.RevalidateEvidenceAsync();
            body.Text.Should().BeNull();
            f.Window.SessionView.DetailsVisible.Should().BeFalse();
            f.Model.EvidenceDetails.Should().BeEmpty();
            f.Native.Access.SetOpen(true);
            f.Model.EvidenceDetails.Should().BeEmpty("restored private admission cannot revive an old request evidence source");
            f.Admission.Calls.Should().Be(1);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RequestAuditLabelsEmptyOrUnavailableEvidenceWithoutAnotherSourceFallback(bool unavailable)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            var reader = new RequestAuditReader((ICommittedAuthorityAuditReader)f.Native.Interactions)
            { Empty = true, Unavailable = unavailable };
            await f.Initialize(new(reader, f.Native.Access, f.Native.Time, NullLogger<DurableEvidenceQuery>.Instance));
            await f.Run("show sessions");
            await f.SelectConversation();
            f.Admission.AllowUnavailable = true;
            f.Model.ComposerBody = "request whose audit is not inferred";
            await f.Model.SubmitConversationAsync();
            await f.Model.ReadConversationAsync();
            var message = f.Model.ConversationMessages.Single();
            await f.Model.ReadRequestEvidenceAsync(message, static () => true);
            var detail = f.Model.EvidenceDetails.Single();
            detail.Page.Records.Should().BeEmpty();
            detail.Page.Status.Should().Be(unavailable ? EvidencePageStatus.Unavailable : EvidencePageStatus.Available);
            detail.Label.Should().Contain(unavailable ? "Unavailable" : "0 records");
            var body = RequestEvidenceText(f.Window!.SessionView);
            body.Text.Should().Contain("Read-only");
            if (unavailable)
            {
                body.Text.Should().Contain("Some sources are unavailable. These results are incomplete.");
            }
            await f.Model.OpenEvidenceDetailsAsync(detail);
            reader.Queries.Should().HaveCount(2).And.OnlyContain(query =>
                query.Source == EvidenceSource.AuthorityAudit && query.RequestId == message.Request.RequestId
                && query.TaskId == message.Request.TaskId && query.SessionId == message.Request.SessionId);
            if (unavailable)
            {
                body.Text.Should().BeNull();
                f.Window.SessionView.DetailsVisible.Should().BeFalse();
                f.Model.EvidenceDetails.Should().BeEmpty();
            }
            f.Admission.Calls.Should().Be(1);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SupportingConversationSurfacesOpenTheSameExactRequestAuditInThePrimaryPane(bool compact)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.SelectConversation();
            f.Admission.AllowUnavailable = true;
            f.Model.ComposerBody = "request from the shared conversation row";
            await f.Model.SubmitConversationAsync();
            await f.Model.ReadConversationAsync();
            var message = f.Model.ConversationMessages.Single();
            var owner = f.Owner ?? throw new InvalidOperationException("The primary presentation owner must be composed.");
            Window surface = compact ? new CompactSessionWindow(f.Model, owner) : f.Window!;
            if (compact) { surface.Show(); }
            (compact ? surface.DataContext : f.Window!.SessionView.DataContext).Should().BeSameAs(f.Model);
            surface.UpdateLayout();
            var button = surface.GetVisualDescendants().OfType<Button>().Single(control =>
                string.Equals(control.Name, "ReadRequestAudit", StringComparison.Ordinal)
                && ReferenceEquals(control.DataContext, message));
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await (compact ? owner.DetailOperation : f.Window!.SessionView.Operation);
            f.Model.EvidenceDetails.Should().ContainSingle().Which.Page.Records.Should().NotBeEmpty()
                .And.OnlyContain(record => record.Host!.RequestId == message.Request.RequestId);
            f.Window!.SessionView.DetailsVisible.Should().BeTrue();
            f.Admission.Calls.Should().Be(1);
        });
    }

    private static Kora.Controls.NamedTextBlock RequestEvidenceText(SessionInteractionView view)
    {
        view.UpdateLayout();
        return view.FindControl<ContentControl>("DetailsContent")!.GetVisualDescendants()
            .OfType<Kora.Controls.NamedTextBlock>().Single();
    }

    private sealed class RequestAuditReader(ICommittedAuthorityAuditReader authority) : IEvidenceReader
    {
        internal bool OnePerPage { get; init; }
        internal bool Empty { get; init; }
        internal bool Unavailable { get; init; }
        internal bool Hold { get; set; }
        internal TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal List<EvidenceQuery> Queries { get; } = [];
        internal List<HostRequest> Requests { get; } = [];
        internal CancellationToken HeldCancellation { get; private set; }
        internal List<EvidenceReadCheckpoint?> Checkpoints { get; } = [];

        public async ValueTask<EvidenceReadBatch> ReadAsync(EvidenceQuery query, EvidenceReadCheckpoint? checkpoint,
            HostRequest request, DateTimeOffset now, CancellationToken cancellationToken)
        {
            Queries.Add(query);
            Requests.Add(request);
            Checkpoints.Add(checkpoint);
            var batch = await authority.ReadAsync(OnePerPage ? query with { Limit = 1 } : query,
                checkpoint, request, now, cancellationToken);
            if (OnePerPage)
            {
                batch = batch with
                { Candidates = batch.Candidates.Take(1).ToArray(), HasMore = batch.HasMore || batch.Candidates.Count > 1 };
            }
            if (Empty)
            {
                batch = batch with
                {
                    Candidates = [], HasMore = false,
                    Status = Unavailable ? EvidencePageStatus.Unavailable : EvidencePageStatus.Available,
                    UnavailableSources = Unavailable ? [EvidenceSource.AuthorityAudit] : [],
                };
            }
            if (Hold)
            {
                HeldCancellation = cancellationToken;
                Entered.TrySetResult();
#pragma warning disable VSTHRD003 // Deliberately retain this exact fake read after cancellation until the test releases it.
                await Release.Task;
#pragma warning restore VSTHRD003
            }
            return batch;
        }
    }
}

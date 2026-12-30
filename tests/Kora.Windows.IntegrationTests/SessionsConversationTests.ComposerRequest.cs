using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;

using AwesomeAssertions;

using Kora.Windows.IntegrationTests.Storage;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    [Theory]
    [InlineData("sessions", "answer")]
    [InlineData("compact", "answer")]
    [InlineData("interaction", "answer")]
    [InlineData("sessions", "unavailable")]
    [InlineData("compact", "cancel")]
    [InlineData("interaction", "cancel")]
    public async Task NativeReviewedComposerCompletesOriginalSubmitOrCancelWithoutSavingInput(string surface, string decision)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var adapter = new OriginalRequestAdapter();
            await using var composed = new Composition(f, adapter: decision is "unavailable" ? null : adapter);
            var model = composed.Model;
            await using var hosted = surface is "interaction" ? null : await OpenHostedActionAsync(model, expanded: surface is not "compact");
            var chat = hosted?.Chat ?? new SessionInteractionView { DataContext = model };
            var standalone = hosted is null ? new Window { Content = chat, Width = 1000, Height = 800 } : null;
            standalone?.Show();
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                const string body = "  reviewed original e\u0301🙂\r\nend  ";
                model.ComposerBody = body;
                var retention = await f.Store.ReadRetentionAsync(f.Request.SessionId, f.Token);
                var audit = WindowsSqliteConversationTests.AuditText(f);
                var panel = chat.GetLogicalDescendants().OfType<ComposerRequestReviewPanel>().Single();
                Button FindButton(string name) => panel.GetLogicalDescendants().OfType<Button>()
                    .Single(item => string.Equals(item.Name, name, StringComparison.Ordinal));
                chat.FindControl<Button>("ReviewUnsent").Should().BeNull("the overflow menu no longer offers a one-time review");
                await model.ReviewComposerRequestAsync();
                model.ComposerRequestReviewText.Should().Contain(body).And.Contain("LocalUi").And.Contain("nothing submitted");
                model.CanConfirmComposerRequest.Should().BeTrue(model.ConversationStatus);
                model.ComposerBody.Should().Be(body);
                f.Count("conversation_messages").Should().Be(0);
                adapter.Calls.Should().Be(0);
                WindowsSqliteConversationTests.AuditText(f).Should().Be(audit);
                (await f.Store.ReadRetentionAsync(f.Request.SessionId, f.Token)).Should().Be(retention);

                FindButton(decision is "cancel" ? "CancelComposerRequest" : "ConfirmComposerRequest")
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await panel.Operation;
                model.CanConfirmComposerRequest.Should().BeFalse();
                model.ComposerRequestReviewText.Should().BeEmpty();
                if (decision is "cancel")
                {
                    model.ComposerBody.Should().Be(body);
                    model.ShowsConversationStatus.Should().BeFalse("cancelling the review is routine");
                    adapter.Calls.Should().Be(0);
                    f.Count("conversation_messages").Should().Be(0);
                    WindowsSqliteConversationTests.AuditText(f).Should().Be(audit);
                }
                else
                {
                    model.ComposerBody.Should().BeEmpty();
                    var message = (await f.Store.ReadConversationPageAsync(f.Request.SessionId, null, 25, f.Token)).Messages.Single();
                    message.Body.Should().Be(body);
                    message.Request.Origin.Should().Be(Kora.Core.Hosting.RequestOrigin.LocalUi);
                    if (decision is "answer")
                    {
                        message.AssistantResponse!.Body.Should().Be("Genuine local original-request answer");
                        adapter.Calls.Should().Be(1);
                        model.ShowsConversationStatus.Should().BeFalse("an answered message needs no status");
                    }
                    else
                    {
                        message.AssistantResponse.Should().BeNull();
                        model.ConversationStatus.Should().Be(ModelUnavailableStatus);
                    }
                    await model.CaptureComposerRequestDecision(true)();
                    f.Count("conversation_messages").Should().Be(1, "a consumed review cannot be replayed");
                }
                f.Count("conversation_drafts").Should().Be(0);
                f.Count("host_questions").Should().Be(0);
                f.Count("scoped_grants").Should().Be(0);
                WindowsSqliteConversationTests.AuditText(f).Should().NotContain(body);
                composed.Turns.IsQuiescent.Should().BeTrue();
            }
            finally { standalone?.Close(); }
        });
    }

    [Theory]
    [InlineData("switch")]
    [InlineData("input")]
    [InlineData("replacement")]
    [InlineData("expiry")]
    [InlineData("private")]
    [InlineData("direct")]
    public async Task ReviewedComposerCannotConfirmAnOldBufferOrRetargetAnotherConversation(string change)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var original = f.Request.SessionId;
            f.Request = InteractionStorageFixture.NewRequest();
            await f.AdmitAsync(newSession: true);
            await WindowsSqliteConversationTests.FinishInitial(f);
            var adapter = new OriginalRequestAdapter();
            await using var composed = new Composition(f, adapter: adapter);
            var model = composed.Model;
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single(row => row.Authority.SessionId == original));
            const string body = "original unsent reviewed input";
            model.ComposerBody = body;
            await model.ReviewComposerRequestAsync();
            model.CanConfirmComposerRequest.Should().BeTrue(model.ConversationStatus);
            var confirm = model.CaptureComposerRequestDecision(true);
            var cancel = model.CaptureComposerRequestDecision(false);
            if (change is "switch")
            {
                await model.SelectAsync(model.Sessions.Single(row => row.Authority.SessionId != original));
                model.ComposerBody = "other independent unsent input";
            }
            if (change is "input") { model.ComposerBody = body; }
            if (change is "replacement") { await model.ReviewComposerRequestAsync(); await cancel(); }
            if (change is "expiry") { f.Time.Now = f.Time.Now.AddSeconds(60); }
            if (change is "private") { model.Close(); }
            if (change is "direct") { await model.SubmitConversationAsync(); }
            await confirm();
            adapter.Calls.Should().Be(change is "direct" ? 1 : 0);
            f.Count("conversation_messages").Should().Be(change is "direct" ? 1 : 0);
            if (change is "replacement") { model.CanConfirmComposerRequest.Should().BeTrue("the old decision cannot consume its replacement"); }
            if (change is "switch")
            {
                model.ComposerBody.Should().Be("other independent unsent input");
                await model.SelectAsync(model.Sessions.Single(row => row.Authority.SessionId == original));
                model.ComposerBody.Should().Be(body);
                model.CanConfirmComposerRequest.Should().BeFalse("returning does not renew the retired review");
            }
            else { model.ComposerBody.Should().Be(change is "private" or "direct" ? string.Empty : body); }
            f.Count("conversation_drafts").Should().Be(0);
            f.Count("host_questions").Should().Be(0);
            f.Count("scoped_grants").Should().Be(0);
            composed.Turns.IsQuiescent.Should().BeTrue();
            model.Close();
        });
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("selection")]
    [InlineData("failure")]
    public async Task AwaitedComposerReviewRetiresLateResultsAndKeepsOriginalUnsentInput(string decision)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var original = f.Request.SessionId;
            f.Request = InteractionStorageFixture.NewRequest();
            await f.AdmitAsync(newSession: true);
            await WindowsSqliteConversationTests.FinishInitial(f);
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var timeout = TimeSpan.FromSeconds(30);
            var armed = 0;
            var reader = new SearchReader(f.Store.ReadConversationPageAsync, f.Store.ReadConversationDraftAsync,
                async (session, token) =>
                {
                    // Opening Chat also reads metadata to restore unsent text. Hold only the review read.
                    var hold = session == original && Interlocked.CompareExchange(ref armed, 0, 1) == 1;
                    var value = await f.Store.ReadMetadataAsync(session, token);
                    if (!hold) { return value; }
                    entered.TrySetResult();
                    await release.Task.WaitAsync(timeout, f.Token);
                    if (decision is "failure") { throw new IOException("Synthetic composer source refusal."); }
                    return value;
                });
            await using var composed = new Composition(f, conversationReader: reader, adapter: new OriginalRequestAdapter());
            var model = composed.Model;
            await using (var hosted = await OpenHostedActionAsync(model))
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single(row => row.Authority.SessionId == original));
                model.SelectedSessionRecord!.Authority.SessionId.Should().Be(original);
                entered.Task.IsCompleted.Should().BeFalse();
                model.ComposerBody = "input retained through awaited review";
                Interlocked.Exchange(ref armed, 1);
                var operation = model.ReviewComposerRequestAsync();
                try
                {
                    (await Task.WhenAny(entered.Task, operation).WaitAsync(timeout, f.Token)).Should().BeSameAs(entered.Task);
                    operation.IsCompleted.Should().BeFalse("the exact review read is still held");
                    model.CanCancelComposerRequest.Should().BeTrue("review preparation has an explicit cancellation route");
                    if (decision is "cancel") { await model.CaptureComposerRequestDecision(false)().WaitAsync(timeout, f.Token); }
                    if (decision is "selection")
                    { await model.SelectAsync(model.Sessions.Single(row => row.Authority.SessionId != original)).WaitAsync(timeout, f.Token); }
                }
                finally
                {
                    release.TrySetResult();
                    await operation.WaitAsync(timeout, CancellationToken.None);
                }
                model.CanConfirmComposerRequest.Should().BeFalse();
                model.ComposerRequestReviewText.Should().BeEmpty();
                model.ComposerBody.Should().Be("input retained through awaited review");
                model.CanCompose.Should().BeTrue("no request was accepted and no uncertain submission was manufactured");
                f.Count("conversation_messages").Should().Be(0);
                f.Count("conversation_drafts").Should().Be(0);
                f.Count("host_questions").Should().Be(0);
                f.Count("scoped_grants").Should().Be(0);
                composed.Turns.IsQuiescent.Should().BeTrue();
            }
        });
    }

    [Fact]
    public async Task CompactReviewEntryCapturesKeyboardInputBeforeTheQueuedReviewAction()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            await using var composed = new Composition(f);
            var model = composed.Model;
            var owner = new SessionsPresentationOwner(model);
            var window = new CompactSessionWindow(model, owner);
            window.Show();
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                model.ComposerBody = "first input";
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                var panel = window.GetLogicalDescendants().OfType<ComposerRequestReviewPanel>().Single();
                var review = panel.GetLogicalDescendants().OfType<Button>()
                    .Single(item => string.Equals(item.Name, "ReviewComposerRequest", StringComparison.Ordinal));
                review.IsEffectivelyVisible.Should().BeTrue();
                review.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Space });
                model.ComposerBody = "new input";
                review.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await panel.Operation;
                model.CanConfirmComposerRequest.Should().BeFalse();
                model.ComposerRequestReviewText.Should().BeEmpty();
                model.ComposerBody.Should().Be("new input");
                f.Count("conversation_messages").Should().Be(0);
            }
            finally { owner.Revoke(); window.Close(); }
        });
    }
}

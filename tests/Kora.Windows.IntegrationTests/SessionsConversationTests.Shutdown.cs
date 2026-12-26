using Avalonia.Controls;
using AwesomeAssertions;
using Kora.Windows.IntegrationTests.Storage;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    [Fact]
    public Task ClosingJoinsAutomaticChatSelectionUntilItsConversationReadReleasesTheStore() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var reader = new SearchReader(async (session, cursor, limit, token) =>
            {
                entered.TrySetResult();
                await release.Task;
                return await f.Store.ReadConversationPageAsync(session, cursor, limit, token);
            }, readDraft: f.Store.ReadConversationDraftAsync, readMetadata: f.Store.ReadMetadataAsync);
            await using var composed = new Composition(f, conversationReader: reader);
            var model = composed.Model;
            await model.RefreshAsync();
            var selection = model.OpenMostRecentChatAsync();
            try
            {
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), f.Token);
                model.Close();
                var join = model.JoinStoreWorkAsync();
                join.IsCompleted.Should().BeFalse("cancellation does not release the pending conversation read");
                model.Sessions.Should().BeEmpty();
                release.TrySetResult();
                await join.WaitAsync(TimeSpan.FromSeconds(10), f.Token);
                selection.IsCompleted.Should().BeTrue();
                model.SelectedSessionRecord.Should().BeNull();
                model.ConversationMessages.Should().BeEmpty();
                f.Count("conversation_messages").Should().Be(0);
                f.Count("conversation_drafts").Should().Be(0);
            }
            finally
            {
                release.TrySetResult();
                await selection.WaitAsync(TimeSpan.FromSeconds(10), f.Token);
                model.Close();
            }
        });

    [Theory]
    [InlineData("cancel")]
    [InlineData("failure")]
    [InlineData("permission")]
    [InlineData("control")]
    [InlineData("source")]
    [InlineData("close")]
    public async Task ShutdownCannotAcceptCancelledFailedOrRevokedDiscardOfTextItCouldNotSave(string fault)
    {
        const string unsaveable = "api_key=synthetic-only-unsaved-marker";
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        await using var composed = new Composition(f);
        var model = composed.Model;
        var owner = new SessionsPresentationOwner(model);
        await model.RefreshAsync();
        await model.SelectAsync(model.Sessions.Single());
        model.ComposerBody = unsaveable;
        model.DecideComposerDraft = () =>
        {
            if (fault is "failure") { throw new IOException("Synthetic native prompt failure."); }
            if (fault is "permission") { composed.Access.CanControl = false; }
            if (fault is "control") { composed.Access.ControlRevision++; }
            if (fault is "source") { model.RevokeSessionList(); }
            if (fault is "close") { model.Close(); }
            return Task.FromResult(fault is "cancel" ? ComposerDraftDecision.Cancel : ComposerDraftDecision.Discard);
        };
        (await owner.PrepareShutdown()).Should().BeFalse();
        if (fault is "cancel" or "failure" or "permission") { model.ComposerBody.Should().Be(unsaveable); }
        if (fault is "failure") { model.ConversationStatus.Should().Contain("couldn't be closed"); }
        f.Count("conversation_drafts").Should().Be(0);
        f.Count("conversation_messages").Should().Be(0);
        owner.Revoke();
    }

    [Theory]
    [InlineData("edit")]
    [InlineData("aba")]
    [InlineData("control")]
    [InlineData("close")]
    public async Task ShutdownReceiptCannotAuthorizeLaterInputOrSource(string change)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        await using var composed = new Composition(f);
        var model = composed.Model;
        await model.RefreshAsync();
        await model.SelectAsync(model.Sessions.Single());
        model.ComposerBody = "saved input";
        model.DecideComposerDraft = () => throw new InvalidOperationException("Saved text needs no discard review.");
        (await model.SaveUnsentForCloseAsync()).Should().BeTrue();
        var receipt = model.CaptureUnsentShutdownEligibility();
        receipt().Should().BeTrue();
        if (change is "edit") { model.ComposerBody = "newer input"; }
        if (change is "aba") { model.ComposerBody = "newer input"; model.ComposerBody = string.Empty; }
        if (change is "control") { composed.Access.ControlRevision++; }
        if (change is "close") { model.Close(); }
        receipt().Should().BeFalse();
    }

    [Fact]
    public async Task ShutdownHoldsPassiveWorkRefreshSoTheReceiptStaysValidUntilReleased()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        await using var composed = new Composition(f);
        var model = composed.Model;
        await model.RefreshAsync();
        await model.SelectAsync(model.Sessions.Single());
        (await model.SaveUnsentForCloseAsync()).Should().BeTrue();
        model.CanRefreshWork.Should().BeTrue();

        await model.HoldPassiveObservationAsync();
        var receipt = model.CaptureUnsentShutdownEligibility();
        model.CanRefreshWork.Should().BeFalse();
        var refresh = model.RefreshWorkAsync();

        refresh.IsCompleted.Should().BeTrue("a held passive refresh must not start during voluntary shutdown");
        receipt().Should().BeTrue();
        model.ReleasePassiveObservation();
        model.CanRefreshWork.Should().BeTrue();
        await model.RefreshWorkAsync();
        model.CanRefreshWork.Should().BeTrue();
    }

    [Theory]
    [InlineData("finish")]
    [InlineData("close")]
    public async Task ShutdownWaitsForARunningConversationReadInsteadOfRefusingToClose(string outcome)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var gated = false;
        var reader = new SearchReader(async (session, cursor, limit, token) =>
            {
                if (gated) { entered.TrySetResult(); await release.Task; }
                return await f.Store.ReadConversationPageAsync(session, cursor, limit, token);
            },
            readDraft: f.Store.ReadConversationDraftAsync, readMetadata: f.Store.ReadMetadataAsync);
        await using var composed = new Composition(f, conversationReader: reader);
        var model = composed.Model;
        var owner = new SessionsPresentationOwner(model);
        try
        {
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            model.DecideComposerDraft = () => throw new InvalidOperationException("Empty input needs no discard review.");
            gated = true;
            var reading = model.ReadConversationAsync();
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5), f.Token);
            model.CanRead.Should().BeFalse();

            var closing = owner.PrepareShutdown();
            await Task.Delay(TimeSpan.FromMilliseconds(200), f.Token);
            closing.IsCompleted.Should().BeFalse("closing waits for the conversation step that is still running");

            if (outcome is "close") { model.Close(); }
            else { release.TrySetResult(); }
            var closed = await closing.WaitAsync(TimeSpan.FromSeconds(5), f.Token);

            closed.Should().Be(outcome is "finish");
            if (outcome is "finish") { model.ConversationStatus.Should().NotContain("couldn't be closed"); }
            release.TrySetResult();
            await reading.WaitAsync(TimeSpan.FromSeconds(5), f.Token);
        }
        finally { release.TrySetResult(); owner.Revoke(); }
    }

    [Fact]
    public async Task HeldConversationSourceWithoutUnsentTextDoesNotBlockVoluntaryShutdown()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        var reader = new SearchReader(f.Store.ReadConversationPageAsync) { DenyReads = true };
        await using var composed = new Composition(f, conversationReader: reader);
        var model = composed.Model;
        var owner = new SessionsPresentationOwner(model);
        await model.RefreshAsync();
        await model.SelectAsync(model.Sessions.Single());
        await model.ReadConversationAsync();
        model.DecideComposerDraft = () => throw new InvalidOperationException("Empty input needs no discard review.");
        (await owner.PrepareShutdown()).Should().BeTrue();
        model.CaptureUnsentShutdownEligibility()().Should().BeTrue();
        owner.Revoke();
    }

    [Fact]
    public async Task StoreWorkJoinWaitsForTheCloseSaveStartedByClosingTheLastViewEvenAfterTheModelCloses()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var reader = new SearchReader(f.Store.ReadConversationPageAsync);
            await using var composed = new Composition(f, conversationReader: reader);
            var model = composed.Model;
            var owner = new SessionsPresentationOwner(model);
            var window = new ChatTestWindow(model, owner);
            window.Show();
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                model.ComposerBody = "unsent when the last view closes";
                model.DecideComposerDraft = () => throw new InvalidOperationException("Saved text needs no discard review.");
                reader.AfterDraftRead = async () => { entered.TrySetResult(); await release.Task; };

                window.Close();
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(5), f.Token);
                var joined = model.JoinStoreWorkAsync();
                joined.IsCompleted.Should().BeFalse("the close save is still using the store");
                model.Close();
                joined.IsCompleted.Should().BeFalse("closing the model doesn't stop a save that is already writing");
                owner.CloseOperation.IsCompleted.Should().BeFalse();

                release.TrySetResult();
                await joined.WaitAsync(TimeSpan.FromSeconds(5), f.Token);
                await owner.CloseOperation;
            }
            finally { release.TrySetResult(); owner.Revoke(); window.Close(); }
        });
    }

    [Fact]
    public async Task HeldConversationSourceStillSavesItsUnsentTextOnShutdown()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        var reader = new SearchReader(f.Store.ReadConversationPageAsync) { DenyReads = true };
        await using var composed = new Composition(f, conversationReader: reader);
        var model = composed.Model;
        var owner = new SessionsPresentationOwner(model);
        await model.RefreshAsync();
        await model.SelectAsync(model.Sessions.Single());
        model.ComposerBody = "held unsent input";
        await model.ReadConversationAsync();
        reader.DenyReads = false;
        model.DecideComposerDraft = () => throw new InvalidOperationException("Saved text needs no discard review.");
        (await owner.PrepareShutdown()).Should().BeTrue();
        model.CaptureUnsentShutdownEligibility()().Should().BeTrue();
        (await f.Store.ReadConversationDraftAsync(f.Request.SessionId, f.Token)).Draft.Body.Should().Be("held unsent input");
        owner.Revoke();
    }

    [Fact]
    public async Task ShutdownSavesUnsentTextWithoutAskingAndTheNextRunRestoresIt()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        await using (var first = new Composition(f))
        {
            var model = first.Model;
            var owner = new SessionsPresentationOwner(model);
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            model.ComposerBody = "unsent across a restart";
            model.DecideComposerDraft = () => throw new InvalidOperationException("Saved text needs no discard review.");
            (await owner.PrepareShutdown()).Should().BeTrue();
            model.CaptureUnsentShutdownEligibility()().Should().BeTrue();
            owner.Revoke();
        }
        (await f.Store.ReadConversationDraftAsync(f.Request.SessionId, f.Token)).Draft.Body.Should().Be("unsent across a restart");
        WindowsSqliteConversationTests.AuditText(f).Should().NotContain("unsent across a restart");
        await using (var second = new Composition(f))
        {
            var model = second.Model;
            var owner = new SessionsPresentationOwner(model);
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            await model.ReadConversationAsync();
            model.ComposerBody.Should().Be("unsent across a restart");
            model.ComposerBody = string.Empty;
            model.NeedsUnsentSave.Should().BeTrue("the saved copy must be removed once the text is cleared");
            (await owner.PrepareShutdown()).Should().BeTrue();
            owner.Revoke();
        }
        (await f.Store.ReadConversationDraftAsync(f.Request.SessionId, f.Token)).Draft.Body.Should().BeNull();
        f.Count("conversation_messages").Should().Be(0);
    }

    [Theory]
    [InlineData("edit")]
    [InlineData("aba")]
    [InlineData("control")]
    [InlineData("permission")]
    [InlineData("source")]
    public async Task NewRequestDiscardRevalidatesBufferAndSourceAfterAsyncPrompt(string change)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            await using var composed = new Composition(f);
            using var composer = composed.NewComposer();
            var source = true;
            var window = new NewRequestWindow(new(composer), () => Task.CompletedTask, _ => { }, () => () => source);
            window.Show();
            try
            {
                composer.Body = "original";
                var decision = new TaskCompletionSource<ComposerDraftDecision>(TaskCreationOptions.RunContinuationsAsynchronously);
                window.DecideDraft = () => decision.Task;
                var closing = window.PrepareShutdown();
                closing.IsCompleted.Should().BeFalse();
                if (change is "edit") { composer.Body = "new input"; }
                if (change is "aba") { composer.Body = "new input"; composer.Body = "original"; }
                if (change is "control") { composed.Access.ControlRevision++; }
                if (change is "permission") { composed.Access.CanControl = false; }
                if (change is "source") { source = false; }
                decision.SetResult(ComposerDraftDecision.Discard);
                var complete = async () => await closing;
                await complete.Should().ThrowAsync<OperationCanceledException>();
                window.IsVisible.Should().BeTrue();
                composer.Body.Should().Be(change is "edit" ? "new input" : "original");
                f.Count("conversation_drafts").Should().Be(0);
                f.Count("conversation_messages").Should().Be(0);
            }

            finally { window.ClosePrivate(); }
        });
    }

    [Fact]
    public async Task PrivateRetirementDuringNewRequestDiscardDoesNotBecomeVoluntaryConfirmation()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            await using var composed = new Composition(f);
            using var composer = composed.NewComposer();
            var window = new NewRequestWindow(new(composer), () => Task.CompletedTask, _ => { });
            window.Show();
            composer.Body = "private input";
            var decision = new TaskCompletionSource<ComposerDraftDecision>(TaskCreationOptions.RunContinuationsAsynchronously);
            window.DecideDraft = () => decision.Task;
            var closing = window.PrepareShutdown();
            window.ClosePrivate();
            decision.SetResult(ComposerDraftDecision.Discard);
            (await closing).Should().BeFalse();
            composer.Body.Should().BeEmpty();
            window.IsVisible.Should().BeFalse();
        });
    }

    [Theory]
    [InlineData(WindowCloseReason.ApplicationShutdown)]
    [InlineData(WindowCloseReason.OSShutdown)]
    public async Task MandatoryShutdownClearsBothConversationSurfacesAndNewRequestWithoutDiscardPrompt(WindowCloseReason reason)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            await using var composed = new Composition(f);
            var model = composed.Model;
            var owner = new SessionsPresentationOwner(model);
            var sessions = new ChatTestWindow(model, owner);
            var compact = new CompactSessionWindow(model, owner);
            using var composer = composed.NewComposer();
            var request = new NewRequestWindow(new(composer), () => Task.CompletedTask, _ => { });
            sessions.Show(); compact.Show(); request.Show();
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                model.ComposerBody = "private topic input";
                composer.Body = "private new input";
                model.DecideComposerDraft = () => throw new InvalidOperationException("Mandatory retirement cannot prompt.");
                request.DecideDraft = () => throw new InvalidOperationException("Mandatory retirement cannot prompt.");
                NativeShutdownPolicy.RequiresImmediateRetirement(reason).Should().BeTrue();
                owner.Revoke();
                request.ClosePrivate();
                model.ComposerBody.Should().BeEmpty();
                composer.Body.Should().BeEmpty();
                model.HasUnsentMessages.Should().BeFalse();
                model.CanRead.Should().BeFalse();
                f.Count("conversation_drafts").Should().Be(0);
            }
            finally { owner.Revoke(); sessions.Close(); compact.Close(); request.ClosePrivate(); }
        });
    }

    [Theory]
    [InlineData(WindowCloseReason.WindowClosing)]
    [InlineData(WindowCloseReason.OwnerWindowClosing)]
    [InlineData(WindowCloseReason.Undefined)]
    public void OrdinaryWindowCloseRetainsDiscardReviewPolicy(WindowCloseReason reason) =>
        NativeShutdownPolicy.RequiresImmediateRetirement(reason).Should().BeFalse();
}

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Core.Commands;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Storage;
using Kora.Windows.IntegrationTests.Storage;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task NativeStopAndDeleteJoinsActualProviderBeforeExistingAuditedDispositionAndDiscardsOnlyReviewedInput(bool nativeSubmission, bool voice)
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
            var other = f.Request.SessionId;
            var adapter = new GateableConversationAdapter();
            await using var composed = new Composition(f, adapter: adapter);
            var model = composed.Model;
            var window = new ChatTestWindow(model);
            window.Show();
            Task? submission = null;
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single(row => row.Authority.SessionId == other));
                model.ComposerBody = "other conversation memory";
                await model.SelectAsync(model.Sessions.Single(row => row.Authority.SessionId == original));
                var target = model.SelectedSessionRecord!;
                const string removedBody = "NATIVE_STOP_DELETE_BODY_7EB864E8";
                var reviewedInput = nativeSubmission ? removedBody : "reviewed unsent text";
                model.ComposerBody = reviewedInput;
                if (nativeSubmission)
                {
                    window.FindControl<Button>("SubmitMessage")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    submission = window.Chat.Operation;
                }
                else
                {
                    if (voice) { composed.Audit.ExpectedOrigin = RequestOrigin.ActivatedVoice; }
                    submission = composed.Conversation.SubmitAsync(target, removedBody, static () => true, f.Token,
                        origin: voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
                }
                var provenance = await adapter.Started.Task;
                var accepted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                composed.Conversation.RunningConversationChanged += observed =>
                {
                    if (observed.Target.Request == provenance.Request && observed.Phase == ConversationExecutionPhase.Cancelling)
                    { accepted.TrySetResult(); }
                };
                if (nativeSubmission)
                {
                    await WhenModelAsync(model, () => model.CanCompose && !model.ComposerDirty);
                    reviewedInput = string.Empty;
                }
                window.Chat.ShowReviewTarget(activity: true);
                window.UpdateLayout();
                var review = window.FindControl<Button>("ReviewStopAndDelete")!;
                AutomationProperties.GetName(review).Should().Be("Stop work and delete this conversation");
                AutomationProperties.GetHelpText(review).Should().Contain("this conversation only").And.Contain("Nothing changes until you confirm");
                var stopGroup = window.FindControl<Border>("ActivityStopActions")!;
                var readGroup = window.FindControl<WrapPanel>("ActivityReadActions")!;
                var stopAll = window.FindControl<Button>("StopAllSubmittedWork")!;
                var originalWidth = window.Width;
                foreach (var width in new[] { originalWidth, 720d })
                {
                    window.Width = width;
                    window.UpdateLayout();
                    review.IsEffectivelyVisible.Should().BeTrue($"the visible review stays shown at {width}px");
                    stopAll.IsEffectivelyVisible.Should().BeTrue();
                    review.GetVisualAncestors().Should().Contain(stopGroup).And.NotContain(readGroup);
                    stopAll.GetVisualAncestors().Should().Contain(stopGroup);
                    stopGroup.TranslatePoint(default, window)!.Value.Y.Should().BeGreaterThan(readGroup.TranslatePoint(default, window)!.Value.Y);
                    review.Bounds.Width.Should().BeGreaterThanOrEqualTo(review.DesiredSize.Width - 1, $"the label isn't clipped at {width}px");
                    review.TranslatePoint(new(review.Bounds.Width, 0), stopGroup)!.Value.X
                        .Should().BeLessThanOrEqualTo(stopGroup.Bounds.Width + 1, $"the action fits its group at {width}px");
                }
                window.Width = originalWidth;
                window.UpdateLayout();
                window.Activate();
                window.FindControl<Button>("ReadActivity")!.Focus().Should().BeTrue();
                var reached = false;
                for (var step = 0; step < 40 && !reached; step++)
                {
                    window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
                    window.KeyRelease(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
                    reached = ReferenceEquals(window.FocusManager!.GetFocusedElement(), review);
                }
                reached.Should().BeTrue("Tab reaches Stop work and delete from Read activity");
                model.StopAndDeleteStatus.Should().BeEmpty("moving focus doesn't open the review");
                if (nativeSubmission)
                {
                    window.Activate();
                    review.Focus().Should().BeTrue();
                    window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
                }
                else { review.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
                await window.Chat.Operation;
                model.StopAndDeleteStatus.Should().Contain("This is review only. Cancel is the default. Separately choose Confirm stop and delete to proceed.");
                model.StopAndDeleteStatus.Should().Contain(SessionDispositionPreview.Scope)
                    .And.Contain("owned SQLite cells/free pages").And.Contain("verified empty before completion");
                if (reviewedInput.Length != 0) { model.StopAndDeleteStatus.Should().Contain(reviewedInput); }
                model.ComposerBody.Should().Be(reviewedInput);
                composed.Audit.Events.Should().NotContain(value => string.Equals(value.ActionId, "conversation.cancel-request", StringComparison.Ordinal));
                model.CanConfirmStopAndDelete.Should().BeTrue();
                var confirmation = window.FindControl<Button>("ConfirmStopAndDelete")!;
                Task operation;
                if (voice)
                {
                    composed.Audit.ExpectedOrigin = RequestOrigin.ActivatedVoice;
                    var decision = model.CaptureDispositionConfirmation(new(target.Authority.SessionId.Value,
                        target.Authority.Generation.Value, target.Metadata?.Revision.Value ?? 0)
                    { Confirm = true, StopRunningWork = true })!;
                    decision.Readback.Should().Contain("Stop only this conversation").And.Contain(reviewedInput)
                        .And.Contain("Questions").And.Contain("waits").And.Contain("screenshots");
                    operation = decision.Execute(RequestOrigin.ActivatedVoice, static () => true, f.Token);
                }
                else if (nativeSubmission)
                {
                    confirmation.Focus().Should().BeTrue();
                    window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
                    operation = window.Chat.Operation;
                }
                else
                {
                    confirmation.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    operation = window.Chat.Operation;
                }
                operation.IsCompleted.Should().BeFalse();
                (await f.Store.ReadMetadataAsync(original, f.Token)).Should().Be(target);
                (await f.Store.ReadConversationPageAsync(original, null, 25, f.Token)).Messages.Should().ContainSingle();
                model.StopAndDeleteStatus.Should().Contain("isn't deleted yet");
                model.CanConfirmStopAndDelete.Should().BeFalse();
                await model.ConfirmStopAndDeleteAsync();
                await accepted.Task.WaitAsync(f.Token);
                var auditCount = composed.Audit.Events.Count(value => string.Equals(value.ActionId, "conversation.cancel-request", StringComparison.Ordinal));
                auditCount.Should().Be(2, "double confirmation cannot accept another cancellation");
                if (voice)
                {
                    composed.Audit.Events.Where(value => string.Equals(value.ActionId, "conversation.cancel-request", StringComparison.Ordinal))
                        .Should().OnlyContain(value => value.Initiator == Kora.Core.Auditing.SecurityAuditInitiator.VoiceCommand);
                }
                adapter.Release.SetResult(new(ModelTurnOutcome.Succeeded, provenance.Selection, new("late answer", null)));
                await operation;
                try { await submission; }
                catch (ConversationSubmissionUnconfirmedException) { }
                composed.Audit.ExpectedOrigin = RequestOrigin.LocalUi;
                model.StopAndDeleteStatus.Should().BeEmpty("a completed stop and delete is routine");
                foreach (var path in new[] { f.DatabasePath, f.DatabasePath + "-journal" })
                {
                    // Share access with the store, whose list reloads may briefly read the same file.
                    using var stored = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    using var copy = new MemoryStream();
                    stored.CopyTo(copy);
                    copy.ToArray().AsSpan().IndexOf(System.Text.Encoding.UTF8.GetBytes(removedBody)).Should().Be(-1);
                }
                new FileInfo(f.DatabasePath + "-journal").Length.Should().Be(0);
                model.ComposerBody.Should().BeEmpty();
                (await f.Store.ReadHistoryAsync(original, null, 50, f.Token)).Disposed.Should().BeTrue();
                (await f.Store.ReadMetadataAsync(other, f.Token)).Authority.IsActive.Should().BeTrue();
                f.Count("session_model_usage").Should().Be(0, "the explicitly inventoried terminal sample is removed with this session");
                f.Count("security_audit_events").Should().BeGreaterThan(0);
                if (voice)
                { AssertSessionCommandAudit(f, "session.disposition", RequestOrigin.ActivatedVoice); }
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single(row => row.Authority.SessionId == other));
                model.ComposerBody.Should().Be("other conversation memory");
                await composed.Conversation.Invoking(value => value.SubmitAsync(target, "late new request",
                    static () => true, f.Token)).Should().ThrowAsync<InvalidOperationException>();
            }
            finally
            {
                adapter.Release.TrySetResult(new(ModelTurnOutcome.Unknown, ModelProviderSelection.OllamaCandidate));
                if (submission is not null)
                {
                    try { await submission; }
                    catch (ConversationSubmissionUnconfirmedException) { }
                }
                composed.Audit.ExpectedOrigin = RequestOrigin.LocalUi;
                window.ClosePrivate();
            }
        });
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("expiry")]
    [InlineData("rename")]
    [InlineData("privacy")]
    [InlineData("hide")]
    public async Task NativeStopAndDeleteNeverDeletesWhenReviewRetiresDuringPhysicalJoin(string change)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var adapter = new GateableConversationAdapter();
            await using var composed = new Composition(f, adapter: adapter);
            var model = composed.Model;
            var window = new ChatTestWindow(model);
            window.Show();
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                model.ComposerBody = "keep this memory";
                var target = model.SelectedSessionRecord!;
                var submission = composed.Conversation.SubmitAsync(target, "running", static () => true, f.Token);
                var provenance = await adapter.Started.Task;
                var accepted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                composed.Conversation.RunningConversationChanged += observed =>
                {
                    if (observed.Phase == ConversationExecutionPhase.Cancelling) { accepted.TrySetResult(); }
                };
                await model.ReviewStopAndDeleteAsync();
                model.CanConfirmStopAndDelete.Should().BeTrue();
                var confirmation = model.ConfirmStopAndDeleteAsync();
                confirmation.IsCompleted.Should().BeFalse();
                await accepted.Task;
                if (change is "cancel")
                {
                    model.CancelStopAndDeleteReview();
                    model.StopAndDeleteStatus.Should().Be(
                        "Deletion cancelled. Kora is still stopping the running work, but won't delete the conversation.");
                }
                if (change is "expiry") { f.Time.Now = f.Time.Now.AddMinutes(2); }
                if (change is "rename")
                {
                    await composed.Workspace.RenameAsync(target.Authority.SessionId, target.Authority.Generation,
                        target.Metadata?.Revision.Value ?? 0, new("Changed conversation"), RequestOrigin.LocalUi, f.Token);
                }
                if (change is "privacy") { composed.Access.CanControl = false; composed.Access.ControlRevision++; }
                if (change is "hide") { window.Hide(); }
                confirmation.IsCompleted.Should().BeFalse("Cancel/privacy must retain ownership of physical completion");
                adapter.Release.SetResult(new(ModelTurnOutcome.Succeeded, provenance.Selection, new("late forbidden answer", null)));
                try { await submission; }
                catch (ConversationSubmissionUnconfirmedException) { }
                await confirmation;
                if (change is not "privacy")
                {
                    model.StopAndDeleteStatus.Should().StartWith("The work stopped, but the conversation was not deleted. Refresh to inspect it, then start a fresh deletion review if needed.");
                    model.ComposerBody.Should().Be("keep this memory");
                }
                (await f.Store.ReadHistoryAsync(target.Authority.SessionId, null, 50, f.Token)).Disposed.Should().BeFalse();
                (await f.Store.ReadConversationMessageAsync(target.Authority.SessionId, provenance.Request.RequestId, f.Token))
                    .AssistantResponse.Should().BeNull();
                if (change is "cancel")
                {
                    await model.ReviewStopAndDeleteAsync();
                    model.StopAndDeleteStatus.Should().Contain("The previously reviewed work has physically stopped. This fresh review permits only logical deletion; it will not stop another request.");
                    await model.ConfirmStopAndDeleteAsync();
                    model.StopAndDeleteStatus.Should().BeEmpty("a completed stop and delete is routine");
                    AssertBlankReplacement(model, target.Authority.SessionId);
                    (await f.Store.ReadHistoryAsync(target.Authority.SessionId, null, 50, f.Token)).Disposed.Should().BeTrue();
                }
            }
            finally
            {
                adapter.Release.TrySetResult(new(ModelTurnOutcome.Unknown, ModelProviderSelection.OllamaCandidate));
                window.ClosePrivate();
            }
        });
    }

    [Theory]
    [InlineData("decline")]
    [InlineData("buffer")]
    [InlineData("metadata")]
    [InlineData("new-task")]
    [InlineData("usage")]
    [InlineData("system")]
    public async Task StopAndDeletePreviewAndInvalidConfirmationNeverStopWorkOrDiscardInput(string change)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var adapter = new GateableConversationAdapter();
            await using var composed = new Composition(f, adapter: adapter);
            var model = composed.Model;
            var window = new ChatTestWindow(model);
            window.Show();
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                model.ComposerBody = "unsent original";
                var target = model.SelectedSessionRecord!;
                var submission = composed.Conversation.SubmitAsync(target, "running", static () => true, f.Token);
                var provenance = await adapter.Started.Task;
                if (change is "system")
                {
                    await composed.Conversation.Invoking(value => value.ReviewStopAndDeleteAsync(target,
                        RequestOrigin.HostSystem, static () => true, f.Token)).Should().ThrowAsync<InvalidOperationException>();
                }
                else
                {
                    if (change is "decline") { window.Chat.ShowReviewTarget(activity: true); }
                    await model.ReviewStopAndDeleteAsync();
                    if (change is "decline")
                    {
                        window.UpdateLayout();
                        var cancel = window.FindControl<Button>("CancelStopAndDelete")!;
                        cancel.IsEffectivelyVisible.Should().BeTrue();
                        window.FindControl<Button>("ConfirmStopAndDelete")!.IsEffectivelyVisible.Should().BeTrue();
                        cancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        model.CanConfirmStopAndDelete.Should().BeFalse("Cancel deletion retires the review");
                    }
                    if (change is "buffer") { model.ComposerBody = "new unreviewed memory"; }
                    if (change is "metadata")
                    {
                        await composed.Workspace.RenameAsync(target.Authority.SessionId, target.Authority.Generation,
                            target.Metadata?.Revision.Value ?? 0, new("Changed target"), RequestOrigin.LocalUi, f.Token);
                    }
                    if (change is "new-task")
                    {
                        var added = new HostRequest(new(Guid.NewGuid()), target.Authority.SessionId,
                            new(Guid.NewGuid()), RequestOrigin.LocalUi);
                        using var activity = Kora.Core.Diagnostics.HostActivity.BeginRoot(added,
                            Kora.Core.Diagnostics.HostActivityLayer.Application, Kora.Core.Diagnostics.HostOperation.Request);
                        var intent = await f.Store.RecordControlIntentAsync(added, f.Token);
                        await f.Tasks.CommitAsync(intent.Next(HostTaskState.Succeeded), intent.Revision.Value, f.Token);
                    }
                    if (change is "usage")
                    {
                        using var activity = Kora.Core.Diagnostics.HostActivity.BeginRoot(provenance.Request,
                            Kora.Core.Diagnostics.HostActivityLayer.Application, Kora.Core.Diagnostics.HostOperation.Request);
                        await f.Store.RecordModelUsageAsync(new(provenance, "Selected model", null, TimeSpan.Zero, f.Time.Now), f.Token);
                    }
                    await model.ConfirmStopAndDeleteAsync();
                }
                composed.Audit.Events.Should().NotContain(value => string.Equals(value.ActionId, "conversation.cancel-request", StringComparison.Ordinal));
                (await composed.Conversation.ReadRunningConversationAsync(
                    await f.Store.ReadMetadataAsync(target.Authority.SessionId, f.Token), static () => true, f.Token))!
                    .Phase.Should().Be(ConversationExecutionPhase.Running);
                model.ComposerBody.Should().Be(change is "buffer" ? "new unreviewed memory" : "unsent original");
                adapter.Release.SetResult(new(ModelTurnOutcome.Unknown, provenance.Selection));
                try { await submission; }
                catch (ConversationSubmissionUnconfirmedException) { }
            }
            finally
            {
                adapter.Release.TrySetResult(new(ModelTurnOutcome.Unknown, ModelProviderSelection.OllamaCandidate));
                window.ClosePrivate();
            }
        });
    }

    [Theory]
    [InlineData("typed")]
    [InlineData("voice")]
    [InlineData("wrong-target")]
    [InlineData("metadata")]
    [InlineData("native-revoked")]
    public async Task NativeCompoundCommandReviewUsesOnlySelectedExactMetadataAndNeverRelabelsVoice(string source)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var adapter = new GateableConversationAdapter();
            await using var composed = new Composition(f, adapter: adapter);
            var model = composed.Model;
            var window = new ChatTestWindow(model);
            window.Show();
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                var target = model.SelectedSessionRecord!;
                model.ComposerBody = "keep exact memory";
                var submission = composed.Conversation.SubmitAsync(target, "running request", static () => true, f.Token);
                var provenance = await adapter.Started.Task;
                var command = new SessionDispositionReviewCommand(
                    source is "wrong-target" ? Guid.NewGuid() : target.Authority.SessionId.Value,
                    target.Authority.Generation.Value, source is "metadata" ? 42 : target.Metadata?.Revision.Value ?? 0)
                { StopRunningWork = true };
                var review = () => model.ReviewStopAndDeleteCommandAsync(command,
                    source is "voice" ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi,
                    static () => true, () => source is not "native-revoked", f.Token);
                if (source is "wrong-target" or "metadata")
                { await review.Should().ThrowAsync<InvalidOperationException>(); }
                else { (await review()).Should().Be(source is "typed" or "voice"); }
                composed.Audit.Events.Should().NotContain(value =>
                    string.Equals(value.ActionId, "conversation.cancel-request", StringComparison.Ordinal));
                model.ComposerBody.Should().Be("keep exact memory");
                adapter.Release.SetResult(new(ModelTurnOutcome.Unknown, provenance.Selection));
                await submission;
            }
            finally
            {
                adapter.Release.TrySetResult(new(ModelTurnOutcome.Unknown, ModelProviderSelection.OllamaCandidate));
                window.ClosePrivate();
            }
        });
    }
}

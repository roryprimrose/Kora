using AwesomeAssertions;
using Kora.Core.Context;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Application.Context;
using Kora.Application.ViewModels;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData("outside-confirm")]
    [InlineData("readback")]
    [InlineData("replacement")]
    [InlineData("eligibility-null")]
    [InlineData("eligibility-false")]
    [InlineData("retired")]
    [InlineData("origin")]
    [InlineData("invocation")]
    [InlineData("completed")]
    public async Task VoiceQuestionAnswerBoundaryRejectsForgedOrRetiredConfirmationState(string boundary)
    {
        var f = new Fixture(enableClipboardExplanation: true);
        f.VoiceConsent.Consent = true;
        f.Voice.Microphones = [new("mic", "Synthetic headset")];
        f.Voice.DefaultMicrophoneId = "mic";
        f.ViewModel.BindVoiceOwnershipGate(static () => true);
        await f.ViewModel.InitializeAsync();
        ClipboardQuestionReview? shown = null;
        try
        {
            await f.ViewModel.PreviewClipboardAsync();
            var source = f.ViewModel.ClipboardPreview!;
            f.ViewModel.BindClipboardQuestionVoiceTarget(() => new MainViewModel.ClipboardQuestionVoiceTarget(
                source, static () => true, review => shown = review, () => shown, Answer, static () => Task.CompletedTask));
            await f.RaiseActivatedTranscriptAsync("Kora, clipboard question What does this mean?", 1);
            await f.RaiseActivatedTranscriptAsync("Kora, clipboard question review", 1);
            if (boundary is "outside-confirm")
            {
                using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
                    HostActivityLayer.Application, HostOperation.Request);
                var unauthorized = () => f.ViewModel.AnswerClipboardQuestionAsync(shown!, TestContext.Current.CancellationToken);
                await unauthorized.Should().ThrowAsync<InvalidOperationException>();
            }
            else { await f.RaiseActivatedTranscriptAsync("Kora, clipboard question confirm", 1); }
            f.ViewModel.ClipboardExplanation.Should().BeNull();
            f.ClipboardReader.Calls.Should().Be(1);

            async Task<ClipboardExplanationResult> Answer(ClipboardQuestionReview review, CancellationToken token)
            {
                var request = HostRequest.Create(boundary is "origin" ? RequestOrigin.LocalUi : RequestOrigin.ActivatedVoice);
                if (boundary is "invocation")
                { request = new(request.RequestId, request.SessionId, request.TaskId, request.Origin, new(Guid.NewGuid())); }
                using var root = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
                if (boundary is "completed") { root.Complete(HostOperationOutcome.Completed); }
                if (boundary is "readback") { SetState("clipboardVoiceReadback", false); }
                if (boundary is "replacement")
                { review = new(source, review.Question, review.Request, static () => true); }
                if (boundary is "eligibility-null") { SetState("clipboardVoiceEligible", null); }
                if (boundary is "eligibility-false") { SetState("clipboardVoiceEligible", (Func<bool>)(static () => false)); }
                if (boundary is "retired") { review.Retire(); }
                return await f.ViewModel.AnswerClipboardQuestionAsync(review, token);
            }

            void SetState(string field, object? value) =>
                typeof(MainViewModel).GetField(field, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                    .SetValue(f.ViewModel, value);
        }
        finally { f.ViewModel.Dispose(); await f.ClipboardWorkflowLifetime!.DisposeAsync(); }
    }

    [Theory]
    [InlineData("success")]
    [InlineData("no-readback")]
    [InlineData("changed")]
    [InlineData("binding")]
    [InlineData("cancel")]
    [InlineData("playback")]
    [InlineData("typed")]
    [InlineData("present-replaced")]
    [InlineData("present-retired")]
    [InlineData("after-playback-privacy")]
    [InlineData("after-playback-binding")]
    [InlineData("after-playback-review")]
    [InlineData("unavailable")]
    public async Task SpokenQuestionStaysLiteralAndRequiresSeparateExactReviewAndConfirm(string boundary)
    {
        var fixture = new Fixture(enableClipboardExplanation: boundary is not "unavailable");
        fixture.VoiceConsent.Consent = true;
        fixture.Voice.Microphones = [new("mic", "Synthetic headset")];
        fixture.Voice.DefaultMicrophoneId = "mic";
        fixture.ViewModel.BindVoiceOwnershipGate(static () => true);
        await fixture.ViewModel.InitializeAsync();
        ClipboardQuestionReview? shown = null;
        try
        {
            await fixture.ViewModel.PreviewClipboardAsync();
            var source = fixture.ViewModel.ClipboardPreview!;
            fixture.ViewModel.BindClipboardQuestionVoiceTarget(() => new MainViewModel.ClipboardQuestionVoiceTarget(
                source, () => ReferenceEquals(fixture.ViewModel.ClipboardPreview, source),
                review =>
                {
                    shown = boundary is "present-replaced" ? null : review;
                    if (boundary is "present-retired") { review.Retire(); }
                }, () => shown,
                fixture.ViewModel.AnswerClipboardQuestionAsync, () =>
                { shown?.Retire(); shown = null; return Task.CompletedTask; }));
            const string question = "  What does this mean?!  ";
            if (boundary is "typed") { await fixture.RunAsync("clipboard question " + question); }
            else { await fixture.RaiseActivatedTranscriptAsync("Kora, clipboard question " + question, 1); }
            if (boundary is "typed")
            {
                shown.Should().BeNull();
                fixture.ViewModel.Transcript.Should().Contain("refused");
                return;
            }
            if (boundary is "present-replaced" or "present-retired" or "unavailable")
            {
                fixture.ViewModel.ClipboardExplanation.Should().BeNull();
                fixture.ViewModel.Transcript.Should().Contain("refused");
                return;
            }
            shown.Should().NotBeNull(fixture.ViewModel.Transcript);
            shown!.Question.Should().Be(question);
            shown.Request.Origin.Should().Be(RequestOrigin.ActivatedVoice);
            fixture.ViewModel.Transcript.Should().NotContain(question);
            if (boundary is "playback") { fixture.TextToSpeech.SpeakException = new InvalidOperationException("Synthetic playback failure"); }
            if (boundary.StartsWith("after-playback-", StringComparison.Ordinal))
            {
                fixture.ViewModel.PropertyChanged += (_, args) =>
                {
                    if (!string.Equals(args.PropertyName, nameof(fixture.ViewModel.IsSpeaking), StringComparison.Ordinal) || fixture.ViewModel.IsSpeaking) { return; }
                    if (boundary is "after-playback-privacy") { fixture.Session.IsUnlocked = false; }
                    else if (boundary is "after-playback-binding") { fixture.ViewModel.BindClipboardQuestionVoiceTarget(null); }
                    else { shown.Retire(); }
                };
            }
            if (boundary is not "no-readback") { await fixture.RaiseActivatedTranscriptAsync("Kora, clipboard question review", 1); }
            (fixture.TextToSpeech.SpokenText ?? string.Empty).Should().NotContain(source.Text).And.NotContain(question);
            fixture.ViewModel.ClipboardExplanation.Should().BeNull();
            if (boundary is "changed") { shown.Retire(); }
            if (boundary is "binding") { fixture.ViewModel.BindClipboardQuestionVoiceTarget(null); }
            if (boundary is "cancel") { await fixture.RaiseActivatedTranscriptAsync("Kora, clipboard question cancel", 1); }
            await fixture.RaiseActivatedTranscriptAsync("Kora, clipboard question confirm", 1);
            if (boundary is "success")
            {
                fixture.ViewModel.ClipboardExplanation.Should().Be("Genuine synthetic local explanation.");
            }
            else { fixture.ViewModel.ClipboardExplanation.Should().BeNull(); }
            fixture.ClipboardReader.Calls.Should().Be(1);
            fixture.ViewModel.ResponseBody.Should().NotContain(question).And.NotContain(source.Text);
            fixture.Audit.Events.Should().NotContain(item => item.TargetId.Contains(question, StringComparison.Ordinal));
        }
        finally
        {
            fixture.ViewModel.Dispose();
            if (fixture.ClipboardWorkflowLifetime is { } lifetime) { await lifetime.DisposeAsync(); }
        }
    }

    [Fact]
    public async Task OriginalNativeQuestionCompletesAgainstSameCaptureWithoutGenericContentPublication()
    {
        var fixture = new Fixture(enableClipboardExplanation: true);
        try
        {
            await fixture.ViewModel.PreviewClipboardAsync();
            var source = fixture.ViewModel.ClipboardPreview!;
            var review = fixture.ViewModel.ReviewClipboardQuestion(source.SnapshotId, "  What does it mean?\t");
            review.Source.Should().BeSameAs(source);
            review.Question.Should().Be("  What does it mean?\t");
            var result = await fixture.ViewModel.AnswerClipboardQuestionAsync(review, TestContext.Current.CancellationToken);
            result.Outcome.Should().Be(ClipboardExplanationOutcome.Succeeded, "model reason: {0}", result.ModelReason);
            fixture.ViewModel.ClipboardExplanation.Should().Be("Genuine synthetic local explanation.");
            fixture.ViewModel.ResponseBody.Should().NotContain(source.Text).And.NotContain(review.Question);
            fixture.ViewModel.Transcript.Should().NotContain(review.Question);
            fixture.ClipboardReader.Calls.Should().Be(1);
            fixture.ViewModel.ClipboardPreview.Should().BeSameAs(source);
            fixture.ViewModel.ClearClipboardPreview();
        }
        finally { fixture.ViewModel.Dispose(); await fixture.ClipboardWorkflowLifetime!.DisposeAsync(); }
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("input")]
    [InlineData("privacy")]
    [InlineData("call")]
    [InlineData("clear")]
    public async Task OriginalQuestionReviewCannotSurviveHostAdmissionChanges(string change)
    {
        var fixture = new Fixture(enableClipboardExplanation: true);
        try
        {
            await fixture.ViewModel.PreviewClipboardAsync();
            var review = fixture.ViewModel.ReviewClipboardQuestion(fixture.ViewModel.ClipboardPreview!.SnapshotId, "Question");
            review.IsCurrent().Should().BeTrue();
            switch (change)
            {
                case "owner": fixture.ViewModel.BindClipboardOwnershipGate(() => true); break;
                case "input": await fixture.RunAsync("Kora help"); break;
                case "privacy": fixture.ViewModel.CloseForObservedPrivacyEvent("fixture", hidePresentation: true); break;
                case "call":
                    await fixture.ViewModel.SetManualCallAsync(true, RequestOrigin.LocalUi,
                        fixture.ViewModel.CallPolicyRevision, TestContext.Current.CancellationToken); break;
                default: fixture.ViewModel.ClearClipboardPreview(); break;
            }
            review.IsCurrent().Should().BeFalse();
            (await fixture.ViewModel.AnswerClipboardQuestionAsync(review, TestContext.Current.CancellationToken))
                .Outcome.Should().Be(ClipboardExplanationOutcome.Denied);
            fixture.ViewModel.ClipboardExplanation.Should().BeNull();
        }
        finally { fixture.ViewModel.Dispose(); await fixture.ClipboardWorkflowLifetime!.DisposeAsync(); }
    }

    [Theory]
    [InlineData(RequestOrigin.HostSystem, false, false, false, false)]
    [InlineData(RequestOrigin.ActivatedVoice, false, false, false, false)]
    [InlineData(RequestOrigin.LocalUi, true, false, false, false)]
    [InlineData(RequestOrigin.LocalUi, false, true, false, false)]
    [InlineData(RequestOrigin.LocalUi, false, false, true, false)]
    [InlineData(RequestOrigin.LocalUi, false, false, true, true)]
    public async Task AmbientOrCompletedInputCannotBeRelabelledAsOriginalQuestion(RequestOrigin origin, bool invocation,
        bool completed, bool stopped, bool restoreActivity)
    {
        var fixture = new Fixture(enableClipboardExplanation: true);
        try
        {
            await fixture.ViewModel.PreviewClipboardAsync();
            var review = fixture.ViewModel.ReviewClipboardQuestion(fixture.ViewModel.ClipboardPreview!.SnapshotId, "Question");
            var request = HostRequest.Create(origin);
            if (invocation) { request = new(request.RequestId, request.SessionId, request.TaskId, request.Origin, new(Guid.NewGuid())); }
            using var root = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
            if (completed) { root.Complete(HostOperationOutcome.Completed); }
            if (stopped) { root.Activity!.Stop(); }
            if (restoreActivity)
            {
                System.Diagnostics.Activity.Current = root.Activity;
                HostActivity.Current.Should().BeNull("a stopped activity cannot restore host input authority");
                root.Activity!.IsStopped.Should().BeTrue();
                root.Outcome.Should().Be(HostOperationOutcome.Unknown);
            }
            var prepare = () => fixture.ViewModel.ReviewClipboardQuestion(review.Source.SnapshotId, "Question");
            prepare.Should().Throw<InvalidOperationException>();
            var answer = () => fixture.ViewModel.AnswerClipboardQuestionAsync(review, TestContext.Current.CancellationToken);
            await answer.Should().ThrowAsync<InvalidOperationException>();
        }

        finally { fixture.ViewModel.Dispose(); await fixture.ClipboardWorkflowLifetime!.DisposeAsync(); }
    }

    [Fact]
    public async Task CancelledNativeQuestionReportsCancellationAndJoinsItsWorkflow()
    {
        var fixture = new Fixture(enableClipboardExplanation: true);
        try
        {
            await fixture.ViewModel.PreviewClipboardAsync();
            var review = fixture.ViewModel.ReviewClipboardQuestion(fixture.ViewModel.ClipboardPreview!.SnapshotId, "Question");
            fixture.ClipboardWorkflow!.Changed += Cancel;
            void Cancel(object? sender, EventArgs args)
            {
                fixture.ClipboardWorkflow.Changed -= Cancel;
                fixture.ViewModel.ClearClipboardPreview();
            }
            (await fixture.ViewModel.AnswerClipboardQuestionAsync(review, TestContext.Current.CancellationToken))
                .Outcome.Should().Be(ClipboardExplanationOutcome.Cancelled);
            fixture.ClipboardWorkflow.IsQuiescent.Should().BeTrue();
            fixture.ViewModel.ClipboardExplanation.Should().BeNull();
        }
        finally { fixture.ViewModel.Dispose(); await fixture.ClipboardWorkflowLifetime!.DisposeAsync(); }
    }

    [Fact]
    public async Task UnavailableCompositionRefusesReviewAndConfirmationExplicitly()
    {
        var available = new Fixture(enableClipboardExplanation: true);
        var unavailable = new Fixture();
        try
        {
            await available.ViewModel.PreviewClipboardAsync();
            var review = available.ViewModel.ReviewClipboardQuestion(available.ViewModel.ClipboardPreview!.SnapshotId, "Question");
            var prepare = () => unavailable.ViewModel.ReviewClipboardQuestion(review.Source.SnapshotId, "Question");
            prepare.Should().Throw<InvalidOperationException>();
            var answer = () => unavailable.ViewModel.AnswerClipboardQuestionAsync(review, TestContext.Current.CancellationToken);
            await answer.Should().ThrowAsync<InvalidOperationException>();
            using var original = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
                HostActivityLayer.Application, HostOperation.Request);
            available.ViewModel.ReviewClipboardQuestion(review.Source.SnapshotId, "Another original question").IsCurrent().Should().BeTrue();
        }
        finally
        {
            unavailable.ViewModel.Dispose();
            available.ViewModel.Dispose();
            await available.ClipboardWorkflowLifetime!.DisposeAsync();
        }
    }
}

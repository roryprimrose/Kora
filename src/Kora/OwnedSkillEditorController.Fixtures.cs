using Kora.Application.Skills;
using Kora.Core.Hosting;
using Kora.Core.Skills;

namespace Kora;

internal sealed partial class OwnedSkillEditorController
{
    private CancellationTokenSource? fixtureLifetime;
    private OwnedSkillAuthoringAuthority? fixtureAuthority;
    private long fixtureEpoch;
    private long fixtureInputGeneration;
    private FixtureReview? fixtureReview;
    internal Task FixtureReadbackOperation => fixtureReview?.ReadbackWork ?? Task.CompletedTask;

    private sealed record FixtureReview(OwnedSkillFixtureWorkflow.Preview Preview, OwnedSkillAuthoringAuthority Input,
        Func<bool> Current, OwnedSkillEditorView View, CancellationTokenSource Lifetime)
    {
        internal bool ReadbackComplete;
        internal Task ReadbackWork = Task.CompletedTask;
    }

    private async Task StartFixtureReview(OwnedSkillAuthoringAuthority authority)
    {
        if (fixtureReview is not { } review || !review.Current() || !authority.IsCurrent())
        {
            main.ReportHostInteractionFailure("Open Test for the current skill and fixture before saying owned skill start-test. Nothing was started.");
            return;
        }
        if (!review.ReadbackWork.IsCompleted)
        {
            main.ReportHostInteractionFailure("The test readback is still running. Wait for it to finish before confirming.");
            return;
        }
        if (review.ReadbackComplete)
        {
            await ConfirmFixtureReview(review, authority);
            return;
        }
        review.ReadbackWork = ReadFixtureReview(review, authority);
#pragma warning disable VSTHRD003 // The review owns and joins its exact readback, also when cancelled by another input.
        await review.ReadbackWork;
#pragma warning restore VSTHRD003
    }

    private async Task ReadFixtureReview(FixtureReview review, OwnedSkillAuthoringAuthority authority)
    {
        try
        {
            if (authority.FixtureReadback is not { } speak)
            { throw new InvalidOperationException("Test readback is unavailable. Use the Start SIMULATED test button in the current review."); }
            var preview = review.Preview;
            var readback = "Simulated test of skill " + preview.Document.Id + ", version " + preview.Document.Version
                + ". Exact fixture: " + preview.Fixture.Source
                + ". End of fixture. One local inference, tools NONE. No real tools, network or other effects. Nothing is saved, enabled or granted."
                + " Passing does not prove harmlessness or qualification. Say owned skill start-test separately, or click Start SIMULATED test. Say owned skill cancel-test to cancel.";
            var reply = await speak(readback, review.Current, authority, review.Input, review.Lifetime.Token);
            if (!review.Current() || !authority.IsCurrent())
            { throw new InvalidOperationException("The test changed during readback. Open Test again for the current skill and fixture."); }
            review.ReadbackComplete = true;
            if (reply == true) { await ConfirmFixtureReview(review, authority); }
            else if (reply == false) { review.View.RetireReview(); }
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or OperationCanceledException)
        {
            AuthoringFailed(logger, exception.GetType().Name);
            review.ReadbackComplete = false;
            review.View.Report("The test wasn't confirmed by voice. Readback was unavailable, cancelled or out of date. Use the current native review, or open Test again.");
            if (!review.Current() || !authority.IsCurrent()) { review.View.RetireReview(); }
        }
    }

    private Task<bool> ConfirmFixtureReview(FixtureReview review, OwnedSkillAuthoringAuthority authority) =>
        admission.Run(authority, () => review.Current() && authority.IsCurrent() && review.ReadbackComplete,
            async (request, session, current, token) =>
            {
                var confirmation = await admission.Commit(request, session, current,
                    () => review.View.StartFixtureReview(current), token);
#pragma warning disable VSTHRD003 // The admitted confirmation callback above created this exact UI operation.
                return await confirmation;
#pragma warning restore VSTHRD003
            },
            review.Lifetime.Token);

    private async Task<bool> ReviewFixture(OwnedSkillEditorView opened, OwnedSkillFixtureWorkflow.Preview preview,
        OwnedSkillAuthoringAuthority request, OwnedSkillAuthoringAuthority input, Func<bool> current, CancellationToken token)
    {
        if (!Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
        {
            return await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(
                () => ReviewFixture(opened, preview, request, input, current, token));
        }
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        var review = new FixtureReview(preview, input, current, opened, cancellation);
        fixtureReview = review;
        var choice = opened.ReviewFixture(preview, current, cancellation.Token);
        async Task<bool> JoinChoice()
        {
#pragma warning disable VSTHRD003 // This exact review task was created above on the same UI owner.
            var selected = await choice;
#pragma warning restore VSTHRD003
            await cancellation.CancelAsync();
            return selected;
        }
        var decision = JoinChoice();
        try
        {
            if (request.Origin == RequestOrigin.ActivatedVoice || input.Origin == RequestOrigin.ActivatedVoice)
            { await StartFixtureReview(request.Origin == RequestOrigin.ActivatedVoice ? request : input); }
            var selected = await decision;
#pragma warning disable VSTHRD003 // Never start inference or release the test slot before its readback/reply capture joins.
            await review.ReadbackWork;
#pragma warning restore VSTHRD003
            return selected && current();
        }
        finally
        {
            await cancellation.CancelAsync();
            if (ReferenceEquals(fixtureReview, review)) { fixtureReview = null; }
        }
    }

    private void CancelFixture()
    {
        Interlocked.Increment(ref fixtureEpoch);
        fixtureLifetime?.Cancel();
        if (fixtureLifetime is not null) { window?.RetireReview(); }
    }

    private async Task TestFixture(OwnedSkillEditorView opened, OwnedSkillAuthoringAuthority request, CancellationToken token)
    {
        CancelFixture();
        if (fixtures is null || uncertain || fixtureAuthority is not { } input)
        { throw new InvalidOperationException("Simulated testing is unavailable, publication is uncertain, or an explicit fixture is required."); }
        var draft = pendingRefinement is { } proposal
            ? proposal.IsCurrent() ? proposal.Proposed : throw new InvalidOperationException("The guidance proposal expired.")
            : opened.Document();
        var fixture = OwnedSkillFixture.Parse(opened.Fixture.Text ?? "");
        var exact = Interlocked.Read(ref generation);
        var epoch = Interlocked.Read(ref fixtureEpoch);
        var originalSource = source;
        var proposalEpoch = Interlocked.Read(ref refinementEpoch);
        var host = main.CaptureOwnedSkillFixtureEligibility(request);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        fixtureLifetime = cancellation;
        var authority = new OwnedSkillAuthoringAuthority(input.Origin, () => Eligible() && request.IsCurrent() && input.IsCurrent());
        bool Current() => host() && Eligible() && authority.IsCurrent() && !cancellation.IsCancellationRequested
            && exact == Interlocked.Read(ref generation) && epoch == Interlocked.Read(ref fixtureEpoch)
            && proposalEpoch == Interlocked.Read(ref refinementEpoch) && ReferenceEquals(source, originalSource);
        Func<bool> runCurrent = static () => true;
        var timer = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        timer.Tick += (_, _) => { if (!Current() || !runCurrent()) { opened.RetireReview(); cancellation.Cancel(); } };
        timer.Start();
        try
        {
            var shown = await fixtures.Run(draft, originalSource, fixture, authority, Current,
                (preview, admitted) =>
                {
                    runCurrent = preview.IsCurrent;
                    return ReviewFixture(opened, preview, request, input, () => Current() && preview.IsCurrent(), admitted);
                },
                (result, admitted) => opened.ShowFixtureResult(result, () => Current() && result.Preview.IsCurrent(), admitted), cancellation.Token);
            opened.Report(shown
                ? "The SIMULATED example finished and its work has fully stopped. It tests structure and example behavior only, not safety or required qualification. Nothing was saved, enabled, kept as facts or run as a real task."
                : "The SIMULATED test was not started. No model or tools ran; nothing was saved or enabled.");
        }
        finally { timer.Stop(); fixtureLifetime = null; }
    }
}

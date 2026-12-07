using System.ComponentModel;
using System.Runtime.ExceptionServices;
using Kora.Application.Hosting.SessionRouting;
using Kora.Core.Diagnostics;
using Kora.Core.Voice;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private sealed record ConfirmationReplyWindow(string Confirm, string Cancel,
        Func<IQuestionVoiceRecognitionService, IDisposable?>? CaptureHandover = null,
        Action<long>? CaptureAcknowledged = null);
    private ExactReplyCancellation? confirmationReplyCancellation;

    private async Task<bool?> SpeakExactQuestionAsync(string text, Func<bool> eligible, ConfirmationReplyWindow reply,
        CancellationToken token)
    {
        await SpeakExactQuestionAsync(text, eligible, token);
        var preference = conversationalReplies?.Get();
        if (preference?.Enabled != true) { return null; }
        var admission = ObserveQuestionVoiceAdmission();
        if (admission is null || voiceRecognition is not IQuestionVoiceRecognitionService recognizer
            || sessionRoutingVoiceRequest is not null || !sessionRoutingVoiceRetirement.IsCompletedSuccessfully
            || Volatile.Read(ref pushToTalkHeld) != 0 || Volatile.Read(ref listeningStopRequests) != 0
            || listeningStop.IsStopping)
        {
            Transcript = "Automatic voice confirmation isn't available. The microphone is off; use the displayed confirmation or cancel control.";
            return null;
        }
        var original = HostActivity.RequireCurrent();
        var wake = wakeDispatch.Value;
        bool Current() => !disposed && eligible() && conversationalReplies?.Get() == preference
            && ObserveQuestionVoiceAdmission() == admission;
        var request = new SessionRoutingVoiceRequest(string.Empty, original.Request, Current,
            recognizer,
            wake is null ? null : handsFreeVoice!.CaptureRoutingContinuation(wake.Transcript, wake.Activation.Request),
            routingCaptureRelease);
        var capture = request.Capture;
        if (capture is null || !capture.IsCaptureQuiescent || !request.IsCurrent)
        {
            request.ReleaseOwner();
            Transcript = "Automatic voice confirmation isn't available because microphone ownership or shutdown couldn't be confirmed. Use the displayed confirmation or cancel control.";
            return null;
        }

        await using var cancellation = new ExactReplyCancellation(token);
        var answer = new TaskCompletionSource<bool?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var joined = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        sessionRoutingVoiceRetirement = joined.Task;
        sessionRoutingVoiceRequest = request;
        confirmationReplyCancellation = cancellation;
        var generation = -1L;
        var opened = false;
        bool Exact() => Current() && request.IsLive && !cancellation.IsCancellationRequested;
        void Revalidate(object? sender, PropertyChangedEventArgs args)
        {
            if (!Exact()) { cancellation.Cancel(); }
        }
        void Recognized(object? sender, VoiceTranscriptEventArgs args)
        {
            if (args.Generation != generation || capture.CaptureGeneration != generation) { return; }
            var choice = Exact() && args.ActivationEvidence is null
                ? string.Equals(args.Transcript.Trim(), reply.Confirm, StringComparison.OrdinalIgnoreCase) ? true
                    : string.Equals(args.Transcript.Trim(), reply.Cancel, StringComparison.OrdinalIgnoreCase) ? false
                    : (bool?)null
                : null;
            answer.TrySetResult(choice);
        }
        void Completed(object? sender, VoiceRecognitionCompletedEventArgs args)
        {
            if (args.Generation == generation) { answer.TrySetResult(null); }
        }
        void Failed(object? sender, VoiceRecognitionFailureEventArgs args)
        {
            if (args.Generation == generation) { answer.TrySetResult(null); }
        }
        void CaptureChanged(object? sender, VoiceCaptureStateChangedEventArgs args)
        {
            if (!Exact() || generation >= 0 && capture.CaptureGeneration != generation) { cancellation.Cancel(); }
        }
        PropertyChanged += Revalidate;
        capture.TranscriptRecognized += Recognized;
        capture.RecognitionCompleted += Completed;
        capture.RecognitionFailed += Failed;
        capture.CaptureStateChanged += CaptureChanged;
        bool? result = null;
        ExceptionDispatchInfo? releaseFailure = null;
        IDisposable? handover = null;
        try
        {
            if (!request.BeginHandover() || !Exact())
            { throw new OperationCanceledException("Exact confirmation source changed before capture."); }
            handover = reply.CaptureHandover?.Invoke(capture);
            opened = true;
            await request.OpenAsync(admission.Microphone, [reply.Confirm, reply.Cancel], Exact, cancellation.Token);
            generation = capture.CaptureGeneration;
            request.Acknowledge(generation);
            if (!Exact() || !capture.AcceptCaptureGeneration(generation))
            { throw new OperationCanceledException("Exact confirmation capture was not acknowledged."); }
            reply.CaptureAcknowledged?.Invoke(generation);
            Transcript = "Speak exactly " + reply.Confirm + " or " + reply.Cancel + ". One reply only; other speech is refused.";
#pragma warning disable VSTHRD003 // One owned utterance receipt; the recognizer supplies the configured silence/start/max deadlines.
            result = await answer.Task.WaitAsync(cancellation.Token);
#pragma warning restore VSTHRD003
        }
        catch (OperationCanceledException)
        {
            Transcript = "Automatic voice confirmation was cancelled or is out of date. Nothing was confirmed.";
        }
        finally
        {
            try
            {
                if (opened) { await request.ReleaseAsync(generation); }
                if (cancellation.IsCancellationRequested || !Current() || !request.IsCurrent) { result = null; }
            }
            catch (Exception exception)
            {
                releaseFailure = ExceptionDispatchInfo.Capture(exception);
            }
            finally
            {
                PropertyChanged -= Revalidate;
                capture.TranscriptRecognized -= Recognized;
                capture.RecognitionCompleted -= Completed;
                capture.RecognitionFailed -= Failed;
                capture.CaptureStateChanged -= CaptureChanged;
                confirmationReplyCancellation = null;
                handover?.Dispose();
                if (ReferenceEquals(sessionRoutingVoiceRequest, request)) { sessionRoutingVoiceRequest = null; }
                request.ReleaseOwner();
                if (releaseFailure is null) { joined.TrySetResult(); }
                else { joined.TrySetException(releaseFailure.SourceException); }
            }
        }
        releaseFailure?.Throw();
        if (result is null) { Transcript = "The voice confirmation window closed without the required reply. Nothing was confirmed."; }
        return result;
    }
}

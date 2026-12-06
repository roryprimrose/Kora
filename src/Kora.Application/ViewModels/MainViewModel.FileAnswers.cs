using System.Diagnostics;
using Kora.Application.Hosting;
using Kora.Core.Context;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Tools.Files;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private LocalFileAnswer? fileAnswer;
    public event EventHandler? FileAnswerRequested;

    public void BindFileAnswer(LocalFileAnswer action, TimeProvider? time = null)
    {
        if (fileAnswer is not null) { throw new InvalidOperationException("File answer action is already bound."); }
        fileAnswer = action;
        fileAnswerVoiceTime = time ?? TimeProvider.System;
    }

    public Task RequestFileAnswerAsync() => HostRequestRunner.RunAsync(
        HostActivity.Current?.Request.Origin ?? RequestOrigin.LocalUi,
        () => RouteTranscriptAsync("answer file", 1, Kora.Core.Auditing.SecurityAuditInitiator.LocalUser,
            Interlocked.Read(ref manualCallSpeechRevision)));

    public async Task<LocalFileAnswerResult> AnswerFileAsync(LocalFileReference exactSource, string question,
        LocalContextSessionTarget reviewedTarget,
        Func<bool> nativeRequestIsCurrent, CancellationToken cancellationToken)
    {
        var origin = HostActivity.Current?.Request.Origin ?? RequestOrigin.LocalUi;
        var callRevision = CallPolicyRevision;
        var voice = origin == RequestOrigin.ActivatedVoice ? fileAnswerVoiceExecuting : null;
        bool Eligible() => nativeRequestIsCurrent() && IsClipboardEligible(origin, callRevision)
            && (origin != RequestOrigin.ActivatedVoice || voice is not null
                && ReferenceEquals(voice, fileAnswerVoiceExecuting) && voice.IsCurrent
                && fileAnswerVoiceExecutionCurrent?.Invoke() == true
                && voice.Source == exactSource && ReferenceEquals(voice.Target, reviewedTarget)
                && string.Equals(voice.Question, question, StringComparison.Ordinal));
        if (HostActivity.HasScope && HostActivity.Current is null
            || origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice) || fileAnswer is null || !Eligible())
        {
            return LocalFileAnswerResult.Empty(LocalFileAnswerOutcome.Denied);
        }
        if (FileRevision is not { } admitted || admitted.Reference != exactSource)
        {
            return LocalFileAnswerResult.Empty(LocalFileAnswerOutcome.Stale);
        }
        if (reviewedTarget.SourceRequest.SessionId != admitted.Review.Request.SessionId
            || reviewedTarget.SourceRequest.TaskId != admitted.Review.Request.TaskId
            || reviewedTarget.SourceRequest.Origin != origin || reviewedTarget.SourceRequest.InvocationId is not null)
        {
            return LocalFileAnswerResult.Empty(LocalFileAnswerOutcome.Denied);
        }
        if (HostActivity.Current is { } incoming
            && (incoming.Request.SessionId != admitted.Review.Request.SessionId
                || incoming.Request.TaskId != admitted.Review.Request.TaskId || incoming.Request.InvocationId is not null))
        {
            return LocalFileAnswerResult.Empty(LocalFileAnswerOutcome.Denied);
        }
        // The displayed fresh target is a reviewed proposal, not durable authority. The Core runner must admit it.
        var request = reviewedTarget.SourceRequest;
        using var activity = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request,
            [new ActivityLink(admitted.Review.Cause)]);
        var result = await fileAnswer.ExecuteAsync(exactSource, question,
            reviewedTarget, Eligible, cancellationToken);
        if (!Eligible() || FileRevision?.Reference != exactSource)
        {
            result = LocalFileAnswerResult.Empty(LocalFileAnswerOutcome.Stale);
        }
        activity.Complete(result.Outcome is LocalFileAnswerOutcome.Succeeded or LocalFileAnswerOutcome.Unsupported or LocalFileAnswerOutcome.NoEvidence
            ? HostOperationOutcome.Completed : result.Outcome == LocalFileAnswerOutcome.Cancelled
                ? HostOperationOutcome.Cancelled : HostOperationOutcome.Failed);
        return result;
    }
}

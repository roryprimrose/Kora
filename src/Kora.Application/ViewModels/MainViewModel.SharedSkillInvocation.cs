using Kora.Application.Hosting;
using Kora.Application.Skills;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Voice;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    public event Func<SharedSkillInvocationCommand, RequestOrigin, Func<bool>, Task>? SharedSkillInvocationRequested;
    private Func<Task>? sharedSkillUseShutdown;
    public void BindSharedSkillUseShutdown(Func<Task>? shutdown) => sharedSkillUseShutdown = shutdown;
    private Task CloseSharedSkillUse() => sharedSkillUseShutdown?.Invoke() ?? Task.CompletedTask;

    public event Func<NamedSkillCommand, RequestOrigin, OwnedSkillAuthoringAuthority, Task>? NamedSkillInvocationRequested;
    private Func<Task>? namedSkillUseShutdown;
    private Func<Func<bool>>? namedSkillChoiceCapture;
    private NamedSkillWindowAdmission? namedSkillWindowAdmission;
    private OwnedSkillQuestionContinuation? namedSkillWindowQuestions;
    private IDisposable? namedSkillCaptureQuestions;
    private Action? retireNamedSkillWindow;
    private bool namedSkillWindowBound;
    public void BindNamedSkillUseShutdown(Func<Task>? shutdown) => namedSkillUseShutdown = shutdown;
    public void BindNamedSkillChoiceCapture(Func<Func<bool>>? capture) => namedSkillChoiceCapture = capture;
    private Task CloseNamedSkillUse() => namedSkillUseShutdown?.Invoke() ?? Task.CompletedTask;

    public void BindNamedSkillWindow(Func<bool>? current, Action? retire = null)
    {
        voiceRecognition.TranscriptRecognized -= OnNamedSkillTranscript;
        if (current is null)
        {
            namedSkillWindowBound = false;
            namedSkillWindowAdmission?.Retire();
            namedSkillCaptureQuestions?.Dispose();
            namedSkillCaptureQuestions = null;
            namedSkillWindowAdmission = null;
            namedSkillWindowQuestions = null;
            retireNamedSkillWindow = null;
            return;
        }
        namedSkillWindowAdmission?.Bind(current);
        namedSkillWindowBound = true;
        retireNamedSkillWindow = retire;
        voiceRecognition.TranscriptRecognized += OnNamedSkillTranscript;
    }

    private void OnNamedSkillTranscript(object? sender, VoiceTranscriptEventArgs args)
    {
        if (sessionRoutingVoiceRequest is not null) { return; }
        var command = NamedSkillCommand.Parse(args.Transcript, AssistantName);
        if (namedSkillWindowAdmission?.IsCapturing == true
            && (command is null || command.Action is "Invalid" or "Review"
                || !commandRouter.IsActivationPrefixed(args.Transcript, AssistantName)))
        { RetireNamedSkillCapture(); }
    }

    private void BeginNamedSkillCapture()
    {
        if (!namedSkillWindowBound || namedSkillWindowAdmission is not { } admission) { return; }
        if (!admission.BeginCapture()) { RetireNamedSkillCapture(); return; }
        namedSkillCaptureQuestions = namedSkillWindowQuestions?.Open();
    }

    private void AcknowledgeNamedSkillCapture(long generation)
    {
        if (namedSkillWindowAdmission is { } admission && !admission.AcknowledgeCapture(generation))
        { RetireNamedSkillCapture(); }
    }

    private void RetireNamedSkillCapture()
    {
        namedSkillWindowAdmission?.Retire();
        namedSkillCaptureQuestions?.Dispose();
        namedSkillCaptureQuestions = null;
        retireNamedSkillWindow?.Invoke();
    }

    public IDisposable? OpenNamedSkillInputCollection() => namedSkillWindowAdmission?.OpenCollection();

    public async Task<bool?> ReadNamedSkillInvocation(string readback, Func<bool> current, CancellationToken token)
    {
        var admission = namedSkillWindowAdmission;
        var questions = namedSkillWindowQuestions;
        if (admission is null) { throw new InvalidOperationException("Open a current named skill window first."); }
        var replyOpened = false;
        bool Exact() => ReferenceEquals(namedSkillWindowAdmission, admission) && admission.IsCurrent && current()
            && (!IsProtectedCall || CallObservation.Settings.AllowSpokenApprovalsDuringCalls);
        var result = await SpeakExactQuestionAsync(readback, Exact,
            new("skill confirm invocation", "skill close", capture =>
            {
                if (!admission.BeginCapture()) { throw new InvalidOperationException("The named skill reply is stale."); }
                var collection = questions?.OpenExact(capture);
                replyOpened = true;
                return new NamedSkillReplyCollection(admission, collection);
            }, generation =>
            {
                if (!admission.AcknowledgeCapture(generation))
                { throw new InvalidOperationException("The named skill reply capture changed."); }
                questions?.AcknowledgeExact(generation);
            }), token);
        if (replyOpened && result is null) { RetireNamedSkillCapture(); }
        return result;
    }

    private sealed class NamedSkillReplyCollection(NamedSkillWindowAdmission admission, IDisposable? questions) : IDisposable
    {
        public void Dispose()
        {
            questions?.Dispose();
            if (!admission.AcceptCapture()) { admission.Retire(); }
        }
    }

    private async Task ExecuteNamedSkillInvocation(NamedSkillCommand command, string text,
        ManualCallInput input, Func<bool>? queuedEligibility)
    {
        var sourceEligible = queuedEligibility ?? CaptureSkillReviewEligibility(input);
        bool Eligible() => sourceEligible() && (command.Action is not ("Choice" or "Enable" or "Targets"
            or "NextTargets" or "Target" or "Request" or "Prepare" or "Invoke") || input.NamedSkillChoiceEligible());
        Func<bool> eligible = Eligible;
        if (IsResponseInteractionPending || !eligible()
            || !isAssistantNameAvailable && commandRouter.IsActivationPrefixed(text, AssistantName)
            || input.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || input.Origin == RequestOrigin.ActivatedVoice && !HasCurrentNameActivation(text))
        {
            Transcript = "Named skill use requires original private typed input or current-name activated voice, without a pending question or approval.";
            return;
        }
        if (input.Origin == RequestOrigin.ActivatedVoice && IsProtectedCall
            && !CallObservation.Settings.AllowSpokenApprovalsDuringCalls)
        {
            RetireNamedSkillCapture();
            Transcript = "Spoken skill changes are disabled during calls. Use the named skill controls on screen.";
            return;
        }
        if (command.Action is "Invalid")
        {
            Transcript = "Use 'use skill <exact readable name>', 'skill choice <displayed number>', 'skill enable', "
                + "'skill targets', 'skill next targets', 'skill target <displayed number>', 'skill request <task>', "
                + "'skill review invocation', 'skill confirm invocation' or 'skill close'. Nothing was run.";
            return;
        }
        if (NamedSkillInvocationRequested is not { } route)
        { Transcript = "Reviewed named skill use is unavailable in this host. No fallback was run."; return; }
        await uiDispatcher.InvokeAsync(() => HostRequestRunner.RunAsync(input.Origin, async () =>
        {
            if (!eligible()) { ReportHostInteractionFailure("That skill request is out of date. Make a new request for the skill you want; the old request wasn't run."); return; }
            if (command.Action is "Review")
            {
                await CloseNamedSkillUse();
                var nameRevision = assistantNameConfiguration.Get().Revision;
                var ownerRevision = auditImpactOwnerRevision();
                var voiceBinding = Interlocked.Read(ref voiceOwnershipBindingRevision);
                var mode = providerModeConfiguration?.Get().Revision;
                var profile = providerProfileConfiguration?.Get().Revision;
                bool Stable() => input.SkillQuestionEligible() && !disposed && CanRevealPrivatePresentation
                    && input.Revision == CallPolicyRevision && !IsResponseInteractionPending
                    && nameRevision == assistantNameConfiguration.Get().Revision && ownerRevision == auditImpactOwnerRevision()
                    && voiceBinding == Interlocked.Read(ref voiceOwnershipBindingRevision)
                    && mode == providerModeConfiguration?.Get().Revision && profile == providerProfileConfiguration?.Get().Revision
                    && (input.Origin != RequestOrigin.ActivatedVoice || voiceOwnershipEligible());
                namedSkillWindowAdmission = new(Stable, () => voiceRecognition.Generation, TimeProvider.System);
                namedSkillWindowQuestions = input.Origin == RequestOrigin.ActivatedVoice
                    ? new(() => namedSkillWindowAdmission?.IsCurrent == true, Stable, () => voiceRecognition.Generation) : null;
            }
            var admission = namedSkillWindowAdmission;
            if (namedSkillWindowBound && command.Action is not ("Review" or "Close") && (admission is null || !admission.IsCurrent
                || input.Origin == RequestOrigin.ActivatedVoice && !admission.AcceptCapture()))
            {
                RetireNamedSkillCapture();
                ReportHostInteractionFailure("That skill window is closed or out of date. Use 'use skill <name>' and review it again.");
                return;
            }
            namedSkillCaptureQuestions?.Dispose();
            namedSkillCaptureQuestions = null;
            Func<bool> current = command.Action is "Close" ? eligible
                : () => namedSkillWindowBound
                    ? ReferenceEquals(namedSkillWindowAdmission, admission) && admission?.IsCurrent == true
                        && input.SkillQuestionEligible()
                    : eligible();
            await route(command, input.Origin, new(input.Origin, current)
            { Questions = command.Action is "Review" ? namedSkillWindowQuestions : null });
        }, operation: HostOperation.Request));
    }

    internal sealed class NamedSkillWindowAdmission(Func<bool> stable, Func<long> generation, TimeProvider time)
    {
        private readonly Lock gate = new();
        private Func<bool> windowCurrent = static () => true;
        private long admittedGeneration = generation();
        private long? captureGeneration;
        private bool opening;
        private bool collecting;
        private bool retired;
        private DateTimeOffset lastActivity = time.GetUtcNow();

        internal bool IsCapturing { get { lock (gate) { return opening; } } }
        internal bool IsCurrent
        {
            get
            {
                lock (gate)
                {
                    var now = time.GetUtcNow();
                    var current = generation();
                    if (!stable() || !windowCurrent() || now < lastActivity || now >= lastActivity.AddMinutes(2)
                        || !collecting && (opening
                            ? current != admittedGeneration && current != (captureGeneration ?? admittedGeneration + 1)
                            : current != admittedGeneration))
                    { retired = true; }
                    return !retired;
                }
            }
        }

        internal void Bind(Func<bool> current) { lock (gate) { windowCurrent = current; } }
        internal bool BeginCapture()
        {
            lock (gate)
            {
                if (!IsCurrent || opening || collecting) { Retire(); return false; }
                opening = true;
                captureGeneration = null;
                return true;
            }
        }
        internal bool AcknowledgeCapture(long value)
        {
            lock (gate)
            {
                if (!IsCurrent || !opening || value != generation() || value != admittedGeneration + 1)
                { Retire(); return false; }
                captureGeneration = value;
                return true;
            }
        }
        internal bool AcceptCapture()
        {
            lock (gate)
            {
                if (!IsCurrent || !opening || captureGeneration != generation()) { Retire(); return false; }
                admittedGeneration = captureGeneration.Value;
                opening = false;
                captureGeneration = null;
                lastActivity = time.GetUtcNow();
                return true;
            }
        }
        internal IDisposable OpenCollection()
        {
            lock (gate)
            {
                if (!IsCurrent || opening || collecting) { throw new InvalidOperationException("The named skill collection is stale."); }
                collecting = true;
                return new Collection(this);
            }
        }
        internal void Retire() { lock (gate) { retired = true; } }
        private sealed class Collection(NamedSkillWindowAdmission owner) : IDisposable
        {
            public void Dispose()
            {
                lock (owner.gate)
                {
                    if (!owner.IsCurrent) { owner.retired = true; }
                    owner.admittedGeneration = owner.CurrentGeneration();
                    owner.collecting = false;
                }
            }
        }
        private long CurrentGeneration() => generation();
    }

    private async Task ExecuteSharedSkillInvocation(SharedSkillInvocationCommand command, string text,
        ManualCallInput input, Func<bool>? queuedEligibility)
    {
        var eligible = queuedEligibility ?? CaptureSkillReviewEligibility(input);
        if (IsResponseInteractionPending || !eligible()
            || !isAssistantNameAvailable && commandRouter.IsActivationPrefixed(text, AssistantName)
            || input.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || input.Origin == RequestOrigin.ActivatedVoice && !HasCurrentNameActivation(text))
        {
            Transcript = "Shared skill use requires original private typed input or current-name activated voice, without a pending question or approval.";
            return;
        }
        if (SharedSkillInvocationRequested is not { } route)
        { Transcript = "Reviewed shared skill use is unavailable in this host."; return; }
        await uiDispatcher.InvokeAsync(() => HostRequestRunner.RunAsync(input.Origin,
            () => route(command, input.Origin, eligible), operation: HostOperation.Request));
    }
}

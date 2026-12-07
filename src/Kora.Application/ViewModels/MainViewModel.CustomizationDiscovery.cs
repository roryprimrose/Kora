using Kora.Application.Hosting;
using Kora.Application.Tools;
using Kora.Core.Hosting;
using Kora.Core.Voice;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    public event Func<CustomizationDiscoveryCommand, RequestOrigin, Func<bool>, Task>? CustomizationDiscoveryRequested;
    private Func<Task>? discoveryShutdown;
    private DiscoveryWindowCapture? discoveryCapture;
    private Action? retireDiscoveryWindow;
    public void BindCustomizationDiscoveryShutdown(Func<Task>? shutdown) => discoveryShutdown = shutdown;

    public void BindDiscoveryWindow(Func<bool>? current, Action? retire = null)
    {
        PropertyChanged -= DiscoveryMainChanged;
        voiceRecognition.CaptureStateChanged -= DiscoveryCaptureChanged;
        voiceRecognition.TranscriptRecognized -= DiscoveryTranscript;
        voiceRecognition.RecognitionFailed -= DiscoveryRecognitionFailed;
        voiceRecognition.RecognitionCompleted -= DiscoveryRecognitionCompleted;
        if (current is null)
        {
            discoveryCapture?.Retire();
            discoveryCapture = null;
            retireDiscoveryWindow = null;
            return;
        }
        discoveryCapture?.Bind(current);
        retireDiscoveryWindow = retire;
        PropertyChanged += DiscoveryMainChanged;
        voiceRecognition.CaptureStateChanged += DiscoveryCaptureChanged;
        voiceRecognition.TranscriptRecognized += DiscoveryTranscript;
        voiceRecognition.RecognitionFailed += DiscoveryRecognitionFailed;
        voiceRecognition.RecognitionCompleted += DiscoveryRecognitionCompleted;
    }

    private void DiscoveryMainChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        if (discoveryCapture?.IsCurrent == false) { RetireDiscoveryCapture(); }
    }

    private void DiscoveryCaptureChanged(object? sender, VoiceCaptureStateChangedEventArgs args)
    {
        if (args.IsListening && discoveryCapture?.ObserveCapture(args.Generation) == false)
        { RetireDiscoveryCapture(); }
    }

    private void DiscoveryTranscript(object? sender, VoiceTranscriptEventArgs args)
    {
        if (sessionRoutingVoiceRequest is not null || discoveryCapture?.IsCollecting == true) { return; }
        var command = CustomizationDiscoveryCommand.Parse(args.Transcript, AssistantName);
        if (command is null || command.Action is "Invalid" || !HasCurrentNameActivation(args.Transcript))
        { RetireDiscoveryCapture(); }
    }

    private void DiscoveryRecognitionFailed(object? sender, VoiceRecognitionFailureEventArgs args) => RetireDiscoveryCapture();

    private void DiscoveryRecognitionCompleted(object? sender, VoiceRecognitionCompletedEventArgs args)
    {
        if (args.Reason is VoiceRecognitionCompletionReason.EmptySpeechTimeout or VoiceRecognitionCompletionReason.NoSpeechRecognized)
        { RetireDiscoveryCapture(); }
    }

    private void RetireDiscoveryCapture()
    {
        var capture = discoveryCapture;
        var retire = retireDiscoveryWindow;
        capture?.Retire();
        uiDispatcher.Post(() =>
        {
            if (ReferenceEquals(discoveryCapture, capture)) { retire?.Invoke(); }
        });
    }

    public IDisposable? OpenDiscoveryReadCollection() => discoveryCapture?.OpenCollection();

    public async Task<bool?> ReadDiscoveryConfirmation(string readback, string confirm, Func<bool> current, CancellationToken token)
    {
        var capture = discoveryCapture ?? throw new InvalidOperationException("Open a current discovery window first.");
        bool Exact() => ReferenceEquals(discoveryCapture, capture) && capture.IsCurrent && current()
            && (!IsProtectedCall || CallObservation.Settings.AllowSpokenApprovalsDuringCalls);
        var replyOpened = false;
        var result = await SpeakExactQuestionAsync(readback, Exact,
            new(confirm, "discovery close", recognizer =>
            {
                replyOpened = true;
                return capture.OpenCollection(recognizer);
            }, capture.AcknowledgeCollection), token);
        if (replyOpened && result is null) { RetireDiscoveryCapture(); }
        return result;
    }

    public Task ReadDiscoveryStep(string readback, Func<bool> current, CancellationToken token) =>
        SpeakExactQuestionAsync(readback, () => current() && discoveryCapture?.IsCurrent == true
            && (!IsProtectedCall || CallObservation.Settings.AllowSpokenApprovalsDuringCalls), token);

    private async Task ExecuteCustomizationDiscovery(CustomizationDiscoveryCommand command, string text,
        ManualCallInput input, Func<bool>? queuedEligibility)
    {
        if (IsResponseInteractionPending)
        {
            Transcript = "Customization discovery cannot replace a pending question or approval. Nothing was shared.";
            return;
        }
        var captured = queuedEligibility ?? CaptureSkillReviewEligibility(input);
        var privacy = CaptureCustomizationVoiceEligibility();
        bool Eligible() => captured() && (input.Origin == RequestOrigin.ActivatedVoice
            ? CanRevealPrivatePresentation && voiceOwnershipEligible() : privacy());
        if (!Eligible()
            || !isAssistantNameAvailable && commandRouter.IsActivationPrefixed(text, AssistantName)
            || input.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || input.Origin == RequestOrigin.ActivatedVoice && !HasCurrentNameActivation(text))
        {
            ReportHostInteractionFailure($"{AssistantName} couldn't search your customizations. Type the request, or start with \"{AssistantName}\" when speaking, then try again. Nothing was shared.");
            return;
        }
        if (CustomizationDiscoveryRequested is not { } route)
        { ReportHostInteractionFailure("Customization search isn't available in this app instance. There is no available setup action here."); return; }
        if (command.Action is "Invalid")
        { ReportHostInteractionFailure("Use one exact discovery command and displayed numbers. Nothing was read, shared or run."); return; }
        if (input.Origin == RequestOrigin.ActivatedVoice && IsProtectedCall
            && !CallObservation.Settings.AllowSpokenApprovalsDuringCalls)
        { RetireDiscoveryCapture(); ReportHostInteractionFailure("Spoken discovery approvals are disabled during calls."); return; }
        DiscoveryWindowCapture originalCapture;
        if (command.Action is "Open")
        {
            await uiDispatcher.InvokeAsync(() =>
            {
                retireDiscoveryWindow?.Invoke();
                return Task.CompletedTask;
            });
            var name = assistantNameConfiguration.Get().Revision;
            var binding = Interlocked.Read(ref voiceOwnershipBindingRevision);
            var reviewBinding = Interlocked.Read(ref skillReviewBindingRevision);
            var reviewOwner = skillReviewOwnershipRevision();
            var owner = auditImpactOwnerRevision();
            var configuration = CaptureCustomizationHostedConfiguration();
            bool Stable() => input.SkillQuestionEligible() && !disposed && CanRevealPrivatePresentation
                && input.Revision == CallPolicyRevision && name == assistantNameConfiguration.Get().Revision
                && binding == Interlocked.Read(ref voiceOwnershipBindingRevision)
                && reviewBinding == Interlocked.Read(ref skillReviewBindingRevision) && reviewOwner == skillReviewOwnershipRevision()
                && owner == auditImpactOwnerRevision() && IsSkillReviewCallEligible && configuration()
                && (input.Origin != RequestOrigin.ActivatedVoice || voiceOwnershipEligible());
            discoveryCapture?.Retire();
            originalCapture = new(Stable, () => voiceRecognition.Generation, TimeProvider.System,
                () => Volatile.Read(ref pushToTalkHeld) == 1 && Volatile.Read(ref captureOpenCancellation) is not null);
            discoveryCapture = originalCapture;
        }
        else if (discoveryCapture is not { IsCurrent: true } admission
            || input.Origin == RequestOrigin.ActivatedVoice && !admission.AcceptCapture())
        { RetireDiscoveryCapture(); ReportHostInteractionFailure("That discovery window is closed or out of date. Open discovery again."); return; }
        else { originalCapture = admission; }
        bool WindowCurrent() => ReferenceEquals(discoveryCapture, originalCapture) && originalCapture.IsCurrent;
        await uiDispatcher.InvokeAsync(() => HostRequestRunner.RunAsync(input.Origin,
            () => route(command, input.Origin, WindowCurrent)));
    }

    internal sealed class DiscoveryWindowCapture(Func<bool> stable, Func<long> generation, TimeProvider time,
        Func<bool>? opening = null)
    {
        private readonly Lock gate = new();
        private Func<bool> windowCurrent = static () => true;
        private long admittedGeneration = generation();
        private long? pendingGeneration;
        private bool collecting;
        private bool retired;
        private IQuestionVoiceRecognitionService? exactCapture;
        private long exactOriginalGeneration;
        private long? exactGeneration;
        private bool exactAcknowledged;
        private DateTimeOffset lastActivity = time.GetUtcNow();

        internal bool IsCollecting { get { lock (gate) { return collecting; } } }
        internal bool IsCurrent
        {
            get
            {
                lock (gate)
                {
                    var now = time.GetUtcNow();
                    if (exactCapture is { } capture)
                    {
                        var value = capture.CaptureGeneration;
                        if (exactGeneration is null && value == exactOriginalGeneration + 1) { exactGeneration = value; }
                        if (value != (exactGeneration ?? exactOriginalGeneration)) { retired = true; }
                    }
                    if (!collecting && pendingGeneration is null && generation() == admittedGeneration + 1
                        && opening?.Invoke() == true)
                    { pendingGeneration = generation(); }
                    if (!stable() || !windowCurrent() || now < lastActivity || now >= lastActivity.AddMinutes(2)
                        || !collecting && generation() != (pendingGeneration ?? admittedGeneration))
                    { retired = true; }
                    return !retired;
                }
            }
        }

        internal void Bind(Func<bool> current) { lock (gate) { windowCurrent = current; } }
        internal bool ObserveCapture(long value)
        {
            lock (gate)
            {
                if (collecting) { return IsCurrent; }
                if (pendingGeneration == value && value == generation()) { return IsCurrent; }
                if (retired || !stable() || !windowCurrent() || pendingGeneration is not null
                    || value != generation() || value != admittedGeneration + 1
                    || time.GetUtcNow() < lastActivity || time.GetUtcNow() >= lastActivity.AddMinutes(2))
                { retired = true; return false; }
                pendingGeneration = value;
                return true;
            }
        }

        internal bool AcceptCapture()
        {
            lock (gate)
            {
                if (!IsCurrent || collecting || pendingGeneration != generation())
                { retired = true; return false; }
                admittedGeneration = pendingGeneration.Value;
                pendingGeneration = null;
                lastActivity = time.GetUtcNow();
                return true;
            }
        }

        internal IDisposable OpenCollection(IQuestionVoiceRecognitionService? capture = null)
        {
            lock (gate)
            {
                if (!IsCurrent || collecting || pendingGeneration is not null)
                { throw new InvalidOperationException("The discovery source-read or confirmation capture is stale."); }
                collecting = true;
                exactCapture = capture;
                exactOriginalGeneration = capture?.CaptureGeneration ?? 0;
                exactGeneration = null;
                exactAcknowledged = false;
                return new Collection(this);
            }
        }

        internal void Retire() { lock (gate) { retired = true; } }

        internal void AcknowledgeCollection(long value)
        {
            lock (gate)
            {
                if (!IsCurrent || exactCapture is null || exactGeneration != value)
                { retired = true; throw new InvalidOperationException("The discovery reply capture changed."); }
                exactAcknowledged = true;
            }
        }

        private sealed class Collection(DiscoveryWindowCapture owner) : IDisposable
        {
            public void Dispose()
            {
                lock (owner.gate)
                {
                    if (!owner.IsCurrent) { owner.retired = true; }
                    if (owner.exactCapture is not null && owner.exactGeneration is not null && !owner.exactAcknowledged)
                    { owner.retired = true; }
                    owner.exactCapture = null;
                    owner.admittedGeneration = owner.CurrentGeneration();
                    owner.collecting = false;
                }
            }
        }

        private long CurrentGeneration() => generation();
    }
}

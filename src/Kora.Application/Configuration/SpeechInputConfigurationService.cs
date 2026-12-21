using Kora.Application.Communication;
using Kora.Application.Diagnostics;
using Kora.Application.Voice;
using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Voice;
using Microsoft.Extensions.Logging;

namespace Kora.Application.Configuration;

public sealed partial class SpeechInputConfigurationService : IAsyncDisposable
{
    internal enum SelectionFailureBoundary
    {
        None, InitialState, SavedPreferenceRead, RequestAdmission, ReviewAdmission, Availability,
        Review, ReviewRevalidation, NativeProfileAdmission, RuntimeRetirement,
    }

    internal enum SelectionRejection
    {
        Unconfirmed, ConfigurationRevisionChanged, HostAdmissionChanged, SavedPreferenceChanged,
        AssistantNameChanged, ProfileUnavailable, RuntimeGenerationChanged, PolicyAdmissionChanged, NativeNameUnavailable,
    }

    private readonly Lock gate = new();
    private readonly SemaphoreSlim operation = new(1, 1);
    private readonly CancellationTokenSource lifetime = new();
    private Task? disposal;
    private volatile bool disposed;
    private readonly ISpeechInputPreferences preferences;
    private readonly ISpeechInputProfileRuntime runtime;
    private readonly AudioControlAdmission admission;
    private readonly ISecurityAuditLog auditLog;
    private readonly ILogger<SpeechInputConfigurationService> logger;
    private SpeechInputConfigurationState state;
    private AssistantNameConfigurationService? names;

    public void BindAssistantName(AssistantNameConfigurationService configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        lock (gate)
        {
            if (names is not null) { throw new InvalidOperationException("Speech-input name authority is already bound."); }
            names = configuration;
        }
    }

    public IReadOnlyList<SpeechInputProfile> GetProfiles() =>
        names?.Get().Name is { } name ? runtime.GetProfiles(name) : SpeechInputProfileCatalogue.Profiles;

    public IReadOnlyList<SpeechInputResidency> GetResidencies(string profileId, SpeechInputResource resource) =>
        UnavailableReason(new(profileId, resource, SpeechInputResidency.KeepLoaded)) is null
            ? [SpeechInputResidency.CaptureLifetime, SpeechInputResidency.KeepLoaded]
            : [SpeechInputResidency.CaptureLifetime];

    private string? UnavailableReason(SpeechInputSelection selection) =>
        selection.Provider == SpeechInputProvider.OnDevice ? SpeechInputProfileCatalogue.OnDeviceUnavailableReason
            : runtime.GetUnavailableReason(selection, names?.Get().Name ?? string.Empty);

    public SpeechInputConfigurationService(ISpeechInputPreferences preferences, ISpeechInputProfileRuntime runtime,
        AudioControlAdmission admission, ISecurityAuditLog auditLog, ILogger<SpeechInputConfigurationService> logger)
    {
        this.preferences = preferences;
        this.runtime = runtime;
        this.admission = admission;
        this.auditLog = auditLog;
        this.logger = logger;
        try
        {
            var saved = preferences.Load();
            var desired = saved ?? SpeechInputSelection.Default;
            desired.Validate();
            runtime.InitializeProfile(desired);
            state = new(saved, desired, runtime.IsProfileAvailable ? runtime.ProfileGeneration : null, 0,
                UnavailableReason(desired));
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentOutOfRangeException)
        {
            // Explicitly classified pre-host bootstrap diagnostic; no user operation or audit authority is created.
            StartupPreferenceUnavailable(exception);
            runtime.InitializeProfile(null);
            state = new(null, null, null, 0,
                "Your saved speech-input choice is invalid, unreadable, or its saved outcome could not be confirmed. Check the preference and audit records before repairing it. Use typed or on-screen input; no default profile was substituted.", SavedStateKnown: false);
        }
    }

    public SpeechInputConfigurationState Get()
    {
        lock (gate)
        {
            var unavailable = state.Desired is { } desired ? UnavailableReason(desired) : state.UnavailableReason;
            return runtime.IsProfileAvailable && unavailable is null ? state with { Effective = runtime.ProfileGeneration, UnavailableReason = null } : state with
            {
                Effective = null,
                UnavailableReason = unavailable ?? state.UnavailableReason ?? "Speech capture is unavailable or switching profiles. No microphone was opened; use typed or on-screen input.",
            };
        }
    }

    public async Task<bool> SelectAsync(SpeechInputSelection selection, long expectedRevision, long callRevision,
        RequestOrigin originalOrigin, SecurityAuditInitiator initiator, CallCommunicationPolicy policy,
        Func<bool> eligible, CancellationToken cancellationToken,
        Func<SpeechInputProfileReview, CancellationToken, Task<bool>>? review = null,
        Action<HostRequest>? selectionRequestObserved = null)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        selection.Validate();
        originalOrigin = HostActivity.Current?.Request.Origin ?? originalOrigin;
        if (initiator is not (SecurityAuditInitiator.LocalUser or SecurityAuditInitiator.TypedCommand or SecurityAuditInitiator.VoiceCommand)
            || originalOrigin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || initiator == SecurityAuditInitiator.VoiceCommand && originalOrigin != RequestOrigin.ActivatedVoice)
        {
            throw new InvalidOperationException("Speech-input selection requires original admitted user input.");
        }
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, lifetime.Token);
        cancellationToken = linked.Token;
        await operation.WaitAsync(cancellationToken).ConfigureAwait(false);
        ISpeechInputProfileSwitch? retirement = null;
        Func<HostActivity>? cutoverActivity = null;
        SecurityAuditEvent? operationAudit = null;
        Func<HostActivity>? auditContinuation = null;
        var auditTerminal = false;
        var writeStarted = false;
        var retirementAttempted = false;
        var failureBoundary = SelectionFailureBoundary.InitialState;
        var rejection = SelectionRejection.Unconfirmed;
        var failureRecorded = false;
        void RecordSelectionFailure(Exception exception)
        {
            if (!failureRecorded && failureBoundary != SelectionFailureBoundary.None)
            {
                SelectionRejected(failureBoundary, rejection, exception.GetType().Name);
                failureRecorded = true;
            }
        }
        void CompletePendingAudit(SecurityAuditOutcome outcome, string reason)
        {
            if (operationAudit is null || auditTerminal || auditContinuation is null) { return; }
            using var activity = auditContinuation();
            auditLog.Write(operationAudit.WithOutcome(outcome, reason));
            auditTerminal = true;
            activity.Complete(outcome == SecurityAuditOutcome.Cancelled ? HostOperationOutcome.Cancelled : HostOperationOutcome.Failed);
        }
        try
        {
            SpeechInputSelection? previous;
            SpeechInputGeneration previousGeneration;
            SpeechInputConfigurationState reviewedState;
            var nameState = names?.Get();
            bool NameCurrent() => names?.Get() == nameState;
            lock (gate)
            {
                rejection = expectedRevision != state.Revision ? SelectionRejection.ConfigurationRevisionChanged
                    : !eligible() ? SelectionRejection.HostAdmissionChanged : SelectionRejection.Unconfirmed;
                if (rejection != SelectionRejection.Unconfirmed)
                {
                    throw new InvalidOperationException("Speech-input selection is stale or host admission changed.");
                }
                previous = state.Saved;
                previousGeneration = runtime.ProfileGeneration;
                reviewedState = Get();
            }
            var nextGeneration = new SpeechInputGeneration(checked(previousGeneration.Number + 1), selection);
            failureBoundary = SelectionFailureBoundary.SavedPreferenceRead;
            if (await Task.Run(preferences.Load, cancellationToken).ConfigureAwait(false) != previous)
            {
                rejection = SelectionRejection.SavedPreferenceChanged;
                throw new InvalidDataException("Saved speech-input preference changed; restart/repair before selecting again.");
            }
            failureBoundary = SelectionFailureBoundary.RequestAdmission;
            var accepted = await admission.RunObservedAsync(originalOrigin, eligible, async token =>
            {
                var request = HostActivity.RequireCurrent().Request;
                try { selectionRequestObserved?.Invoke(request); }
                catch (Exception exception) when (exception is not OutOfMemoryException)
                {
                    ApplicationLog.Error(logger, exception, "Observing the speech-input diagnostic scope");
                }
                operationAudit = new(request.RequestId.Value, SecurityAuditCategory.ConfigurationWrite,
                    "configuration.speech-input-profile", SecurityAuditOutcome.Requested,
                    request.Origin == RequestOrigin.ActivatedVoice ? SecurityAuditInitiator.VoiceCommand : initiator,
                    "preferences.device-local");
                auditContinuation = HostActivity.CaptureContinuation(HostActivityLayer.Application, HostOperation.Policy);
                auditLog.Write(operationAudit);
                try
                {
                    failureBoundary = SelectionFailureBoundary.ReviewAdmission;
                    if (review is not null && policy.CheckMutation(request.Origin, callRevision, eligible) is not null)
                    {
                        failureBoundary = SelectionFailureBoundary.None;
                        return nextGeneration;
                    }
                    if (selection.Provider == SpeechInputProvider.OnDevice)
                    {
                        failureBoundary = SelectionFailureBoundary.Availability;
                        rejection = SelectionRejection.ProfileUnavailable;
                        throw new InvalidOperationException(SpeechInputProfileCatalogue.OnDeviceUnavailableReason);
                    }
                    if (review is not null)
                    {
                        failureBoundary = SelectionFailureBoundary.Availability;
                        if (UnavailableReason(selection) is { } unavailable)
                        {
                            rejection = SelectionRejection.ProfileUnavailable;
                            throw new InvalidOperationException(unavailable);
                        }
                        failureBoundary = SelectionFailureBoundary.Review;
                        if (!await review(new(reviewedState, nextGeneration, request.Origin) { AssistantName = nameState?.Name }, token).ConfigureAwait(false))
                        {
                            throw new OperationCanceledException("Speech-input review was cancelled; no preference changed.");
                        }
                        token.ThrowIfCancellationRequested();
                        lock (gate)
                        {
                            failureBoundary = SelectionFailureBoundary.ReviewRevalidation;
                            rejection = ReviewedSelectionRejection();
                            if (rejection != SelectionRejection.Unconfirmed)
                            {
                                throw new InvalidOperationException("The reviewed speech-input selection or host admission changed. Inspect and review again.");
                            }

                            SelectionRejection ReviewedSelectionRejection()
                            {
                                if (!NameCurrent()) { return SelectionRejection.AssistantNameChanged; }
                                if (UnavailableReason(selection) is not null) { return SelectionRejection.ProfileUnavailable; }
                                if (state.Revision != expectedRevision) { return SelectionRejection.ConfigurationRevisionChanged; }
                                if (runtime.ProfileGeneration != previousGeneration) { return SelectionRejection.RuntimeGenerationChanged; }
                                if (policy.CheckMutation(request.Origin, callRevision, eligible) is not null)
                                { return SelectionRejection.PolicyAdmissionChanged; }
                                return preferences.Load() != previous ? SelectionRejection.SavedPreferenceChanged : SelectionRejection.Unconfirmed;
                            }
                        }
                    }
                    retirementAttempted = true;
                    failureBoundary = SelectionFailureBoundary.NativeProfileAdmission;
                    if (selection.ProfileId is SpeechInputProfileCatalogue.NativeWakeProfileId)
                    {
                        rejection = nameState?.Name is null ? SelectionRejection.NativeNameUnavailable
                            : UnavailableReason(selection) is not null ? SelectionRejection.ProfileUnavailable : SelectionRejection.Unconfirmed;
                        if (rejection != SelectionRejection.Unconfirmed)
                        { throw new InvalidOperationException("The exact configured name and installed native wake profile are unavailable."); }
                    }
                    failureBoundary = SelectionFailureBoundary.RuntimeRetirement;
                    retirement = nameState?.Name is { } name
                        ? await runtime.RetireProfileAsync(selection, name, token).ConfigureAwait(false)
                        : await runtime.RetireProfileAsync(token).ConfigureAwait(false);
                    failureBoundary = SelectionFailureBoundary.None;
                    return nextGeneration;
                }
                catch (OperationCanceledException)
                {
                    auditLog.Write(operationAudit.WithOutcome(SecurityAuditOutcome.Cancelled, "profile-selection-cancelled"));
                    auditTerminal = true;
                    throw;
                }
                catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException)
                {
                    auditLog.Write(operationAudit.WithOutcome(SecurityAuditOutcome.Failed, SelectionReason(failureBoundary, rejection)));
                    auditTerminal = true;
                    RecordSelectionFailure(exception);
                    throw;
                }
            }, (request, _, next) =>
            {
                lock (gate)
                {
                    var audit = operationAudit ?? throw new InvalidOperationException("The speech-input request audit is missing.");
                    var denied = policy.CommitVoiceSetting(request.Origin, callRevision,
                        () => ReferenceEquals(HostActivity.RequireCurrent().Request, request)
                            && retirement is not null && !disposed && eligible() && NameCurrent() && !cancellationToken.IsCancellationRequested && state.Revision == expectedRevision,
                        () =>
                        {
                            using var storage = HostActivity.BeginChild(HostActivityLayer.Application, HostOperation.Storage);
                            try
                            {
                                if (preferences.Load() != previous)
                                {
                                    throw new InvalidDataException("Saved speech-input state changed before replacement.");
                                }
                                if (runtime.ProfileGeneration != previousGeneration)
                                {
                                    throw new InvalidOperationException("The reviewed speech-input runtime generation changed before persistence.");
                                }
                                writeStarted = true;
                                preferences.BeginWrite();
                                preferences.Save(selection);
                                if (preferences.ReadBack() != selection)
                                {
                                    throw new InvalidDataException("Speech-input preference readback did not match the requested tuple.");
                                }
                                auditLog.Write(audit.WithOutcome(SecurityAuditOutcome.Succeeded));
                                auditTerminal = true;
                                storage.Complete(HostOperationOutcome.Completed);
                            }
                            catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException)
                            {
                                storage.Complete(HostOperationOutcome.Failed);
                                auditLog.Write(audit.WithOutcome(SecurityAuditOutcome.Failed,
                                    exception is UnauthorizedAccessException ? "access-denied" : "preference-write-unconfirmed"));
                                auditTerminal = true;
                                throw;
                            }
                        });
                    if (denied is { } reason)
                    {
                        auditLog.Write(audit.WithOutcome(SecurityAuditOutcome.Denied, reason.ToString().ToLowerInvariant()));
                        auditTerminal = true;
                        return null;
                    }
                    cutoverActivity = HostActivity.CaptureContinuation(HostActivityLayer.Application, HostOperation.Runtime);
                    return next;
                }
            }, cancellationToken).ConfigureAwait(false);
            if (accepted is null) { return false; }
            using var cutover = cutoverActivity!();
            lock (gate)
            {
                if (disposed || !eligible() || !NameCurrent() || cancellationToken.IsCancellationRequested || policy.CheckMutation(originalOrigin, callRevision, eligible) is not null
                    || state.Revision != expectedRevision || runtime.ProfileGeneration != previousGeneration || preferences.ReadBack() != selection)
                {
                    throw new InvalidOperationException("Speech-input write completed but cutover admission is unconfirmed. No new capture is enabled.");
                }
                var cutoverDenied = policy.CommitVoiceSetting(originalOrigin, callRevision,
                    () => !disposed && eligible() && !cancellationToken.IsCancellationRequested, () =>
                {
                    preferences.ConfirmWrite();
                    if (preferences.Load() != selection || !eligible() || cancellationToken.IsCancellationRequested
                        || policy.CheckMutation(originalOrigin, callRevision, eligible) is not null)
                    {
                        preferences.BeginWrite();
                        throw new InvalidDataException("Confirmed speech-input preference or admission changed before cutover.");
                    }
                    retirement!.Publish(accepted);
                });
                if (cutoverDenied is not null)
                {
                    preferences.BeginWrite();
                    throw new InvalidOperationException("Speech-input cutover lost call/channel admission.");
                }
                state = new(selection, selection, UnavailableReason(selection) is null ? accepted : null,
                    checked(state.Revision + 1), UnavailableReason(selection));
                SelectionCommitted(accepted.Number, state.Effective is not null);
                cutover.Complete(HostOperationOutcome.Completed);
            }
            return true;
        }
        catch (OperationCanceledException)
        {
            retirement?.HoldUnavailable();
            if (retirementAttempted)
            { HoldUnavailable("The speech-input switch was cancelled. Capture remains stopped; check the saved choice before making another change.", writeStarted); }
            SelectionCancelled();
            CompletePendingAudit(SecurityAuditOutcome.Cancelled, "input-cancelled-before-write");
            throw;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException)
        {
            retirement?.HoldUnavailable();
            if (retirementAttempted)
            { HoldUnavailable("The speech-input change failed or its saved outcome could not be confirmed. No new capture is enabled. Check the saved choice and audit records; use typed or on-screen input.", writeStarted); }
            SelectionFailed(exception);
            RecordSelectionFailure(exception);
            CompletePendingAudit(SecurityAuditOutcome.Failed, "input-or-evidence-unavailable");
            throw;
        }

        finally
        {
            try
            {
                if (retirement is not null) { await retirement.DisposeAsync().ConfigureAwait(false); }
            }
            finally { operation.Release(); }
        }
    }

    // The operation gate serializes revision changes and host-admission rejections precede the audited request, so neither reaches this reason.
    private static string SelectionReason(SelectionFailureBoundary boundary, SelectionRejection rejection) => rejection switch
    {
        SelectionRejection.SavedPreferenceChanged => "profile-saved-preference-changed",
        SelectionRejection.AssistantNameChanged => "profile-assistant-name-changed",
        SelectionRejection.ProfileUnavailable => "profile-unavailable",
        SelectionRejection.RuntimeGenerationChanged => "profile-runtime-generation-changed",
        SelectionRejection.PolicyAdmissionChanged => "profile-policy-admission-changed",
        SelectionRejection.NativeNameUnavailable => "profile-native-name-unavailable",
        _ => boundary switch
        {
            SelectionFailureBoundary.Availability => "profile-availability-unconfirmed",
            SelectionFailureBoundary.Review => "profile-review-unconfirmed",
            SelectionFailureBoundary.ReviewRevalidation => "profile-review-revalidation-unconfirmed",
            SelectionFailureBoundary.NativeProfileAdmission => "profile-native-admission-unconfirmed",
            SelectionFailureBoundary.RuntimeRetirement => "profile-retirement-unconfirmed",
            _ => "profile-selection-unconfirmed",
        },
    };

    private void HoldUnavailable(string reason, bool writeStarted)
    {
        lock (gate) { state = state with { Saved = writeStarted ? null : state.Saved, SavedStateKnown = !writeStarted && state.SavedStateKnown,
            Effective = null, Revision = checked(state.Revision + 1), UnavailableReason = reason }; }
    }

    public ValueTask DisposeAsync()
    {
        lock (gate)
        {
            disposed = true;
            return new(disposal ??= DisposeCoreAsync());
        }
    }

    private async Task DisposeCoreAsync()
    {
        await lifetime.CancelAsync().ConfigureAwait(false);
        await operation.WaitAsync().ConfigureAwait(false);
        operation.Release();
        operation.Dispose();
        lifetime.Dispose();
    }
}

using System.Diagnostics;

using Kora.Application.Communication;
using Kora.Application.Configuration.RegisteredSettings;
using Kora.Core.Auditing;
using Kora.Core.Configuration.RegisteredSettings;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Presentation;
using SettingSuggestionReadback = Kora.Application.Configuration.RegisteredSettings.RegisteredSettingSuggestions.SettingSuggestionReadback;

namespace Kora.Application.Configuration;

/// <summary>Binds inert retained advice to the original native Details review and confirmation owner.</summary>
public sealed class DetailPresentationSuggestionReview : IDisposable
{
    private readonly DetailPresentationConfigurationService configuration;
    private readonly CallCommunicationPolicy policy;
    private readonly TimeProvider time;
    private readonly HostRequest reviewRequest;
    private readonly ModelTurnProvenance source;
    private readonly long callRevision;
    private readonly DateTimeOffset created;
    private readonly ActivityLink cause;
    private readonly Lock gate = new();
    private Func<bool> eligible;
    private Func<CancellationToken, Task>? validateSource;
    private DetailPresentationReview? candidate;
    private bool consumed;
    private volatile bool retired;
    private readonly SettingSuggestionReadback? readback;
    private readonly RequestOrigin origin;

    private DetailPresentationSuggestionReview(DetailPresentationConfigurationService configuration,
        CallCommunicationPolicy policy, TimeProvider time, HostRequest request, ConversationMessage source,
        Func<bool> eligible, Func<CancellationToken, Task> validateSource, SettingSuggestionReadback? readback)
    {
        this.configuration = configuration;
        this.policy = policy;
        this.time = time;
        reviewRequest = request;
        this.source = source.Execution!;
        this.eligible = eligible;
        this.validateSource = validateSource;
        this.readback = readback;
        origin = readback is null ? request.Origin : RegisteredSettingSuggestions.ReviewOrigin(source.Request.Origin, request.Origin);
        callRevision = policy.Current.Revision;
        created = time.GetUtcNow();
        cause = new(HostActivity.RequireCurrent().Activity!.Context);
    }

    public bool Available { get { lock (gate) { return !consumed && candidate is not null && Current(); } } }
    internal bool BelongsTo(DetailPresentationConfigurationService owner) => ReferenceEquals(configuration, owner);
    public string Description => Available
        ? candidate!.Description + $" Default: {Kora.Core.Presentation.DetailPresentationPreference.Default}."
            + " Source: exact retained suggestion. Nothing has changed; "
            + (readback is null ? "original on-screen confirmation is separate." : "original user's confirmation is separate.")
        : string.Empty;

    public static async Task<DetailPresentationSuggestionReview> ReviewAsync(
        DetailPresentationConfigurationService configuration, CallCommunicationPolicy policy, TimeProvider time,
        ConversationMessage message, Func<bool> eligible, Func<CancellationToken, Task> validateSource, CancellationToken token,
        RegisteredSetting? selectedSetting = null, SettingSuggestionReadback? readback = null)
    {
        ArgumentNullException.ThrowIfNull(message);
        message.Validate();
        var request = RequireNativeInput(message.Request.SessionId, readback is not null);
        if (request.RequestId == message.Request.RequestId || message.Outcome != ModelTurnOutcome.Succeeded)
        { throw new InvalidOperationException("Review requires the exact successful retained answer and separate native input."); }
        var value = RegisteredSettingSuggestionCollection.ParseSelected(message.AssistantResponse!.Body, selectedSetting) switch
        {
            RegisteredSettingProposal.DetailPresentation proposal => proposal.Value,
            RegisteredSettingProposal.Reset { Setting: RegisteredSetting.DetailPresentation } => DetailPresentationPreference.Default,
            _ => throw new InvalidDataException("Review one exact settings.responses.presentation.detail-presentation Set or Reset only."),
        };
        var owner = new DetailPresentationSuggestionReview(configuration, policy, time, request, message, eligible, validateSource, readback);
        try
        {
            token.ThrowIfCancellationRequested();
            if (!owner.Current()) { throw new InvalidOperationException("The exact Details source or native admission is unavailable."); }
            await validateSource(token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (!owner.Current() || RequireNativeInput(message.Request.SessionId, readback is not null) != request)
            { throw new InvalidOperationException("The original Details source or native input changed."); }
            owner.candidate = await configuration.ReviewAsync(value, owner.origin, owner.callRevision, policy,
                owner.Current, token).ConfigureAwait(false);
            await validateSource(token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (!owner.Current() || RequireNativeInput(message.Request.SessionId, readback is not null) != request)
            { throw new InvalidOperationException("The Details source or native review changed."); }
            await RegisteredSettingSuggestions.ReadBackAsync(readback, owner.origin, owner.Description, () => owner.Available, token).ConfigureAwait(false);
            return owner;
        }
        catch { owner.Dispose(); throw; }
    }

    public async Task<bool> ConfirmAsync(CancellationToken token, SecurityAuditInitiator initiator = SecurityAuditInitiator.LocalUser)
    {
        var request = RequireNativeInput(reviewRequest.SessionId, readback is not null);
        var confirmation = HostActivity.RequireCurrent();
        if (request.RequestId == reviewRequest.RequestId || request.RequestId == source.Request.RequestId)
        { throw new InvalidOperationException("Confirmation requires separate fresh native input."); }
        Func<CancellationToken, Task> validate;
        await RegisteredSettingSuggestions.ReadBackAsync(readback,
            RegisteredSettingSuggestions.ReviewOrigin(origin, request.Origin), Description, () => Available, token).ConfigureAwait(false);
        lock (gate)
        {
            if (!Available) { throw new InvalidOperationException("Details review expired or changed. Review the exact answer again."); }
            consumed = true;
            validate = validateSource!;
        }
        using var activity = HostActivity.BeginChild(HostActivityLayer.Application, HostOperation.Policy);
        activity.Activity!.AddLink(cause);
        activity.Activity.SetTag("kora.source.request.id", source.Request.RequestId.Value);
        activity.Activity.SetTag("kora.source.turn.id", source.Turn.Value);
        try
        {
            token.ThrowIfCancellationRequested();
            await validate(token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (!Current() || RequireNativeInput(reviewRequest.SessionId, readback is not null) != request)
            { throw new InvalidOperationException("The exact Details source or native confirmation changed."); }
            bool Eligible() => Current() && !token.IsCancellationRequested
                && !confirmation.Activity!.IsStopped && confirmation.Outcome == HostOperationOutcome.Unknown;
            var saved = await configuration.ConfirmAsync(candidate!, origin,
                origin == RequestOrigin.ActivatedVoice ? SecurityAuditInitiator.VoiceCommand : initiator,
                policy, Eligible, token).ConfigureAwait(false);
            activity.Complete(saved ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
            return saved;
        }
        catch (OperationCanceledException) { activity.Complete(HostOperationOutcome.Cancelled); throw; }
        catch { activity.Complete(HostOperationOutcome.Failed); throw; }
        finally { Dispose(); }
    }

    private bool Current() => !retired && eligible() && time.GetUtcNow() >= created
        && (candidate is null || time.GetUtcNow() < candidate.Expires)
        && policy.Current.Revision == callRevision
        && policy.CheckMutation(source.Request.Origin, callRevision, eligible) is null;

    private static HostRequest RequireNativeInput(HostId<SessionIdentity> session, bool voiceAllowed = false)
    {
        var activity = HostActivity.RequireCurrent();
        if (activity.Activity!.IsStopped || activity.Outcome != HostOperationOutcome.Unknown
            || (activity.Request.Origin != RequestOrigin.LocalUi && !(voiceAllowed && activity.Request.Origin == RequestOrigin.ActivatedVoice))
            || activity.Request.SessionId != session
            || activity.Request.InvocationId is not null)
        { throw new InvalidOperationException("Details review requires live original native user input in the exact session."); }
        return activity.Request;
    }

    public void Dispose()
    {
        lock (gate)
        {
            retired = true;
            consumed = true;
            eligible = static () => false;
            validateSource = null;
        }
        // Retiring this source must not cancel a newer review owned by native Settings.
    }
}

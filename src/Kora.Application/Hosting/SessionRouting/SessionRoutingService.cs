using System.Collections.Immutable;
using System.Diagnostics;

using Kora.Core.Conversation;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Conversation.SessionRouting;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Application.Hosting.SessionRouting;

/// <summary>One original request, bounded metadata proposal and explicit destination review. Never reads conversation bodies.</summary>
public sealed class SessionRoutingService(
    SessionWorkspaceService workspace, SessionConversationService conversation,
    ISessionWorkspaceAccess access, TimeProvider time, ISessionRelatednessMatcher? matcher = null,
    SessionRoutingControlAdmission? admission = null,
    Func<SessionRoutingAdvice, Func<bool>, CancellationToken, Task<bool>>? reviewAdvice = null)
{
    private readonly Lock gate = new();
    private long revision;
    private SessionRoutingReview? current;
    private SessionRoutingSelection? selected;
    private SessionPage<SessionWorkspaceEntry>? inventory;
    private Func<bool> source = static () => false;
    private long control;
    private bool consumed;

    public void Retire()
    {
        lock (gate)
        {
            revision++;
            current = null;
            selected = null;
            inventory = null;
            source = static () => false;
        }
    }

    public bool IsCurrent(SessionRoutingReview review)
    {
        lock (gate) { return ReferenceEquals(current, review) && !consumed && Live() && time.GetUtcNow() < review.ExpiresAt; }
    }

    private bool Live() => access.CanInspect && access.CanControl
        && access.ControlRevision == control && source();

    public Task<SessionRoutingReview> PrepareAsync(string body, RequestOrigin origin,
        Func<bool> admitted, CancellationToken token, ForegroundConversationTarget? foreground = null,
        ForegroundConversationTarget? lastSelected = null, Func<bool>? standingAdvice = null,
        PromptSubmissionMode mode = PromptSubmissionMode.Queue, VoiceRoutingPreferences? voiceRouting = null)
    {
        SessionConversationService.RequireOriginalSource(origin);
        if (!Enum.IsDefined(mode)) { throw new ArgumentOutOfRangeException(nameof(mode)); }
        ConversationText.Validate(body, submission: true);
        var originalControl = access.ControlRevision;
        bool OriginalAdmitted() => access.CanInspect && access.CanControl
            && access.ControlRevision == originalControl && admitted();
        var target = origin == RequestOrigin.ActivatedVoice ? foreground : null;
        var preferred = origin == RequestOrigin.ActivatedVoice && target is null
            && lastSelected?.IsResourceCurrent == true ? lastSelected : null;
        var consent = origin == RequestOrigin.ActivatedVoice && target is null ? standingAdvice : null;
        var settings = origin == RequestOrigin.ActivatedVoice && target is null ? voiceRouting : null;
        bool SourceAdmitted() => admitted() && (target is null || target.IsResourceCurrent)
            && (preferred is null || preferred.IsResourceCurrent) && (consent is null || consent());
        return admission is null ? PrepareCoreAsync(body, origin, SourceAdmitted, null, target, preferred, consent, mode, settings, token)
            : admission.RunAsync(origin, OriginalAdmitted, (request, session, current, cancellation) =>
                PrepareCoreAsync(body, request.Origin, () => current() && SourceAdmitted(),
                    session.SessionId, target, preferred, consent, mode, settings, cancellation), token);
    }

    private async Task<SessionRoutingReview> PrepareCoreAsync(string body, RequestOrigin origin,
        Func<bool> admitted, HostId<SessionIdentity>? controlSession,
        ForegroundConversationTarget? foreground, ForegroundConversationTarget? lastSelected,
        Func<bool>? standingAdvice, PromptSubmissionMode mode, VoiceRoutingPreferences? settings, CancellationToken token)
    {
        long attempt;
        lock (gate)
        {
            Retire();
            consumed = false;
            source = admitted;
            control = access.ControlRevision;
            attempt = revision;
        }
        using var activity = HostActivity.BeginOperation(HostActivityLayer.Application, HostOperation.Request, origin);
        try
        {
            Require(attempt, token);
            var page = await ReadInventory(token).ConfigureAwait(false);
            Require(attempt, token);
            var snapshot = new SessionRouteSnapshot(attempt, [.. page.Records
                .Where(entry => entry.Authority.IsActive && entry.Authority.SessionId != controlSession)
                .Select(entry => new SessionRouteDescriptor(entry, Guid.NewGuid()))]);
            var expires = time.GetUtcNow().AddSeconds(60);
            bool AdviceLive()
            {
                lock (gate) { return revision == attempt && Live() && time.GetUtcNow() < expires; }
            }
            var foregroundDestination = snapshot.Descriptors.SingleOrDefault(item => item.Entry == foreground?.Entry);
            var preselection = foregroundDestination is null ? null
                : new SessionRoutingReview.PreselectedDestination(foregroundDestination, SessionRoutingReview.PreselectionBasis.Foreground);
            var preferred = snapshot.Descriptors.SingleOrDefault(item => item.Entry == lastSelected?.Entry);
            var voiceInference = origin == RequestOrigin.ActivatedVoice;
            var consented = preselection is null && matcher is not null
                && (voiceInference ? standingAdvice is not null && standingAdvice()
                    : reviewAdvice is not null
                        && await reviewAdvice(new(body, origin, snapshot, expires), AdviceLive, token).ConfigureAwait(false));
            Require(attempt, token);
            if (!AdviceLive())
            { throw new InvalidOperationException("The local advice disclosure expired or changed. No inference or fallback."); }
            var disclosed = await ReadInventory(token).ConfigureAwait(false);
            Require(attempt, token);
            if (!AdviceLive() || !Same(page, disclosed))
            { throw new InvalidOperationException("Disclosed routing metadata changed before local advice. Nothing was sent."); }
            var proposal = new SessionRouteProposal(snapshot.Revision, SessionRouteMatch.Unavailable, []);
            ImmutableArray<SessionRouteDescriptor> candidates = [];
            var inferenceFailed = false;
            try
            {
                if (consented)
                { proposal = await matcher!.MatchAsync(body, snapshot, AdviceLive, token, preferred).ConfigureAwait(false); }
                candidates = ValidateProposal(snapshot, proposal);
            }
            catch (Exception exception) when (voiceInference && exception is IOException or InvalidDataException or SessionRoutingInferenceException)
            {
                Require(attempt, token);
                inferenceFailed = true;
                proposal = new(snapshot.Revision, SessionRouteMatch.Unavailable, []);
            }
            Require(attempt, token);
            if (!AdviceLive())
            { throw new InvalidOperationException("The local advice lifetime ended. No destination review or submission."); }
            VoiceDestinationDecision? voice = null;
            if (preselection is not null) { candidates = [preselection.Destination]; }
            else if (voiceInference)
            {
                var idle = settings is not null && preferred is not null && proposal.Match != SessionRouteMatch.Clear
                    ? await ReadIdleAsync(preferred, token).ConfigureAwait(false) : null;
                Require(attempt, token);
                voice = VoiceDestinationPolicy.Decide(settings, snapshot, proposal, candidates, preferred, idle);
                preselection = voice.Preselection;
                candidates = voice.Candidates;
            }
            var actual = await ReadInventory(token).ConfigureAwait(false);
            Require(attempt, token);
            if (!AdviceLive() || !Same(page, actual))
            { throw new InvalidOperationException("Routing metadata changed during matching. No New fallback or submission was attempted."); }
            var review = new SessionRoutingReview(body, origin, snapshot, proposal.Match, candidates, time.GetUtcNow().AddSeconds(60),
                HostActivity.CaptureContinuation(HostActivityLayer.Application, HostOperation.Request, origin), preselection,
                inferenceFailed, voice, proposal.Name)
            { SubmissionMode = mode };
            lock (gate)
            {
                Require(attempt, token);
                inventory = page;
                current = review;
            }
            activity.Complete(HostOperationOutcome.Completed);
            return review;
        }
        catch (OperationCanceledException) { activity.Complete(HostOperationOutcome.Cancelled); throw; }
        catch { activity.Complete(HostOperationOutcome.Failed); throw; }
    }

    public async Task<SessionRoutingSelection> SelectAsync(SessionRoutingReview review,
        HostId<SessionIdentity>? destination, CancellationToken token)
    {
        using var activity = review.Continue();
        try
        {
            lock (gate)
            {
                if (ReferenceEquals(current, review)) { selected = null; }
            }
            await ValidateReview(review, token).ConfigureAwait(false);
            SessionWorkspaceEntry? target = null;
            if (destination is { } exact)
            {
                target = review.Snapshot.Descriptors.SingleOrDefault(item => item.Entry.Authority.SessionId == exact)?.Entry
                    ?? throw new InvalidOperationException("Correction requires an exact presented Active destination or New.");
                await ValidateTarget(target, review, token).ConfigureAwait(false);
            }
            lock (gate)
            {
                if (!IsCurrent(review)) { throw new InvalidOperationException("Original routing review expired or changed."); }
                selected = new(review, target);
                activity.Complete(HostOperationOutcome.Completed);
                return selected;
            }
        }
        catch (OperationCanceledException) { activity.Complete(HostOperationOutcome.Cancelled); throw; }
        catch { activity.Complete(HostOperationOutcome.Failed); throw; }
    }

    public Task<SessionRoutingReceipt> SubmitAsync(SessionRoutingSelection selection, CancellationToken token) =>
        SubmitCoreAsync(selection, null, token);

    public async Task<SessionPermissionPolicy?> ReadReadbackPermissionAsync(SessionRoutingReview review, CancellationToken token)
    {
        if (review.Origin != RequestOrigin.ActivatedVoice
            || review.Preselection is not { Basis: SessionRoutingReview.PreselectionBasis.Foreground } destination
            || !workspace.SupportsSessionPermission) { return null; }
        using var activity = review.Continue();
        await ValidateReview(review, token).ConfigureAwait(false);
        await ValidateTarget(destination.Destination.Entry, review, token).ConfigureAwait(false);
        var policy = await workspace.ReadSessionPermissionAsync(destination.Destination.Entry.Authority.SessionId, token).ConfigureAwait(false);
        if (!IsCurrent(review)) { throw new InvalidOperationException("Original routing admission changed before readback."); }
        policy.Validate(destination.Destination.Entry.Authority);
        activity.Complete(HostOperationOutcome.Completed);
        return policy.Level == SessionPermissionLevel.ApproveAll ? policy : null;
    }

    public async Task<SessionRoutingReceipt?> SubmitReadbackAsync(SessionRoutingReview review,
        SessionPermissionPolicy expected, CancellationToken token)
    {
        if (review.Origin != RequestOrigin.ActivatedVoice
            || review.Preselection is not { Basis: SessionRoutingReview.PreselectionBasis.Foreground } destination)
        { throw new InvalidOperationException("Only the original foreground voice destination admits automatic readback submission."); }
        using var activity = review.Continue();
        await ValidateReview(review, token).ConfigureAwait(false);
        await ValidateTarget(destination.Destination.Entry, review, token).ConfigureAwait(false);
        SessionRoutingSelection selection;
        lock (gate) { selected = selection = new(review, destination.Destination.Entry); }
        try
        {
            var receipt = await SubmitCoreAsync(selection, expected, token).ConfigureAwait(false);
            activity.Complete(HostOperationOutcome.Completed);
            return receipt;
        }
        catch (ISessionConversationStore.PermissionChangedException exception)
        {
            lock (gate) { consumed = false; selected = null; }
            if (!IsCurrent(review)) { throw new InvalidOperationException("Original request changed while returning to destination review.", exception); }
            activity.Complete(HostOperationOutcome.Failed);
            return null;
        }
    }

    private async Task<SessionRoutingReceipt> SubmitCoreAsync(SessionRoutingSelection selection,
        SessionPermissionPolicy? readbackPermission, CancellationToken token)
    {
        var review = selection.Review;
        long attempt;
        lock (gate)
        {
            if (!ReferenceEquals(selected, selection) || !IsCurrent(review))
            { throw new InvalidOperationException("The exact current destination acknowledgment is required. Nothing was submitted."); }
            consumed = true;
            attempt = revision;
        }
        var accepted = false;
        bool OriginalLive()
        {
            // The routing review bounds confirmation through acceptance; accepted work then runs on its own turn clock.
            lock (gate)
            {
                return (accepted || ReferenceEquals(current, review) && revision == attempt && time.GetUtcNow() < review.ExpiresAt)
                    && Live();
            }
        }
        using var activity = review.Continue();
        try
        {
            token.ThrowIfCancellationRequested();
            var page = await ReadInventory(token).ConfigureAwait(false);
            if (!OriginalLive() || inventory is null || !Same(inventory, page))
            { throw new InvalidOperationException("Reviewed routing metadata or original input changed. No fallback or retry."); }
            if (selection.Target is null)
            {
                selection.CreationRequest = HostRequest.Create(review.Origin);
                selection.Target = await workspace.CreateRoutingTargetAsync(selection.CreationRequest, review.NewSessionName,
                    OriginalLive, token).ConfigureAwait(false);
            }
            var target = selection.Target;
            async Task Revalidate(CancellationToken cancellation)
            {
                cancellation.ThrowIfCancellationRequested();
                var actual = await workspace.ReadExactMetadataAsync(target.Authority.SessionId, cancellation).ConfigureAwait(false);
                if (actual != target || !target.Authority.IsActive || !OriginalLive())
                { throw new InvalidOperationException("The acknowledged destination or original permission changed; inspect any committed creation. No rerouting."); }
            }
            await Revalidate(token).ConfigureAwait(false);
            var stop = ConversationStopOutcome.NotRequested;
            var receipt = readbackPermission is not null
                ? await conversation.SubmitPermissionBoundAsync(target, review.Body, readbackPermission, OriginalLive, token,
                    Revalidate, [new ActivityLink(activity.Activity!.Context)],
                    accepted: () => { lock (gate) { accepted = true; } }, mode: review.SubmissionMode,
                    stopped: outcome => stop = outcome).ConfigureAwait(false)
                : await conversation.SubmitAsync(target, review.Body, OriginalLive, token,
                    Revalidate, links: [new ActivityLink(activity.Activity!.Context)], origin: review.Origin,
                    accepted: () => { lock (gate) { accepted = true; } }, mode: review.SubmissionMode,
                    stopped: outcome => stop = outcome).ConfigureAwait(false);
            activity.Complete(HostOperationOutcome.Completed);
            return new(target, receipt) { Stop = stop };
        }
        catch (OperationCanceledException exception)
        {
            activity.Complete(HostOperationOutcome.Cancelled);
            if (selection.CreationRequest is { } creation) { throw new SessionRoutingUnconfirmedException(creation, exception); }
            throw;
        }
        catch (Exception exception)
        {
            activity.Complete(HostOperationOutcome.Failed);
            if (selection.CreationRequest is { } creation) { throw new SessionRoutingUnconfirmedException(creation, exception); }
            throw;
        }
    }

    private void Require(long attempt, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        lock (gate)
        {
            if (revision != attempt || !Live())
            { throw new InvalidOperationException("Original routing input, privacy, ownership or permission changed."); }
        }
    }

    private async Task ValidateReview(SessionRoutingReview review, CancellationToken token)
    {
        if (!IsCurrent(review)) { throw new InvalidOperationException("The original routing review is no longer available."); }
        var page = await ReadInventory(token).ConfigureAwait(false);
        if (!IsCurrent(review) || inventory is null || !Same(inventory, page))
        { throw new InvalidOperationException("The presented routing inventory changed. No target was selected."); }
    }

    private async Task ValidateTarget(SessionWorkspaceEntry target, SessionRoutingReview review, CancellationToken token)
    {
        var actual = await workspace.ReadExactMetadataAsync(target.Authority.SessionId, token).ConfigureAwait(false);
        if (actual != target || !target.Authority.IsActive || !IsCurrent(review))
        { throw new InvalidOperationException("The exact Active destination changed. No fallback was selected."); }
    }

    private async Task<SessionPage<SessionWorkspaceEntry>> ReadInventory(CancellationToken token)
    {
        var page = await workspace.ReadMetadataAsync(null, SessionPage<SessionWorkspaceEntry>.MaximumRecords, token).ConfigureAwait(false);
        if (page.Records.IsDefault || page.Records.Length > SessionPage<SessionWorkspaceEntry>.MaximumRecords
            || page.Records.Select(entry => entry.Authority.SessionId).Distinct().Count() != page.Records.Length
            || page.Records.Any(entry => entry.Authority.SessionId.Value == Guid.Empty || entry.Authority.Generation.Value < 1
                || entry.Metadata is { } metadata && (metadata.SessionId != entry.Authority.SessionId || metadata.Revision.Value < 1)))
        { throw new InvalidDataException("Routing requires a bounded, valid host metadata page with unique subjects."); }
        return page;
    }

    private async Task<TimeSpan?> ReadIdleAsync(SessionRouteDescriptor last, CancellationToken token)
    {
        if (!workspace.SupportsRetentionObservation) { return null; }
        SessionRetentionObservation observed;
        try { observed = await workspace.ReadRetentionAsync(last.Entry.Authority.SessionId, token).ConfigureAwait(false); }
        catch (Exception exception) when (exception is IOException or InvalidDataException) { return null; }
        if (observed.Removed || observed.State.Purged || observed.Generation != last.Entry.Authority.Generation) { return null; }
        var idle = time.GetUtcNow() - observed.State.LastMeaningfulActivity;
        // A future activity time means the clock moved backwards; it is unknown, not recent.
        return idle < TimeSpan.Zero ? null : idle;
    }

    private static bool Same(SessionPage<SessionWorkspaceEntry> expected, SessionPage<SessionWorkspaceEntry> actual) =>
        expected.Next == actual.Next && expected.Records.SequenceEqual(actual.Records);

    private static ImmutableArray<SessionRouteDescriptor> ValidateProposal(SessionRouteSnapshot snapshot, SessionRouteProposal proposal)
    {
        if (proposal.ExpectedRevision != snapshot.Revision || !Enum.IsDefined(proposal.Match) || proposal.Candidates.IsDefault
            || proposal.Candidates.Length > snapshot.Descriptors.Length
            || proposal.Candidates.Distinct().Count() != proposal.Candidates.Length
            || proposal.Match == SessionRouteMatch.Clear && proposal.Candidates.Length != 1
            || proposal.Match == SessionRouteMatch.Ambiguous && proposal.Candidates.Length < 2
            || proposal.Match is SessionRouteMatch.NoMatch or SessionRouteMatch.Unavailable && !proposal.Candidates.IsEmpty
            || proposal.Match == SessionRouteMatch.Unavailable && proposal.OneOff)
        { throw new InvalidDataException("The routing proposal is malformed or bound to a stale registry revision."); }
        return [.. proposal.Candidates.Select(candidate => snapshot.Descriptors.SingleOrDefault(item => item.Candidate == candidate)
            ?? throw new InvalidDataException("Routing inference referenced unpresented, archived or mismatched metadata evidence."))];
    }
}

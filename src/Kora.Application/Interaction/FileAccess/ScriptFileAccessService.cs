using System.Collections.Immutable;

using Kora.Core.Auditing;
using Kora.Core.Authorization;
using Kora.Core.Authorization.FileAccess;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

using Microsoft.Extensions.Logging;

namespace Kora.Application.Interaction.FileAccess;

/// <summary>
/// The single owner of script file-access decisions. It resolves the worker's path, evaluates protected,
/// Never, allow and suppression rules, shows one card at a time, commits every outcome with typed audit,
/// opens the handle itself and re-checks the handle's final location and the rule's currentness before release.
/// </summary>
public sealed partial class ScriptFileAccessService(
    IFileAccessRuleStore store,
    IFileAccessBroker broker,
    IFileAccessFolderPicker picker,
    IFileAccessPrompt prompt,
    TimeProvider time,
    Func<bool> containmentQualified,
    ILogger<ScriptFileAccessService> logger) : IDisposable
{
    private readonly SemaphoreSlim cardGate = new(1, 1);
    private FileAccessCardViewModel? current;

    /// <summary>The one card currently shown, for the exact voice route; null when none is open.</summary>
    public FileAccessCardViewModel? CurrentCard => Volatile.Read(ref current);

    /// <summary>
    /// Registers a run under its own live host request. Contained runs require a qualified containment profile;
    /// ambient runs register only so that their requests are refused as not enforceable.
    /// </summary>
    public ScriptFileAccessRun RegisterRun(HostRequest run, FileAccessScriptIdentity script, ScriptExecutionContainment containment)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(script);
        if (run.InvocationId is null || !Enum.IsDefined(containment))
        { throw new ArgumentException("A file-access run requires an exact invocation and known containment.", nameof(run)); }
        if (containment == ScriptExecutionContainment.Contained && !containmentQualified())
        { throw new InvalidOperationException("Script file access is unavailable until the contained worker is qualified."); }
        return new(run, script, containment);
    }

    public async Task<FileAccessOutcome> RequestAsync(ScriptFileAccessRun run, string path, FileAccessTargetKind kind,
        FileAccessKind access, CancellationToken cancellationToken, Action<bool>? waitingForAnswer = null)
    {
        ArgumentNullException.ThrowIfNull(run);
        RequireOwnedScope(run.Request);
        using var activity = HostActivity.BeginChild(HostActivityLayer.Application, HostOperation.Policy);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, run.Lifetime);
        try
        {
            var outcome = await DecideAsync(run, path, kind, access, waitingForAnswer, linked.Token).ConfigureAwait(false);
            RequestCompleted(logger, outcome.Kind, outcome.ReasonCode);
            activity.Complete(outcome.Kind == FileAccessOutcomeKind.Granted ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
            return outcome;
        }

        catch (OperationCanceledException)
        {
            activity.Complete(HostOperationOutcome.Cancelled);
            throw;
        }
        catch (Exception exception)
        {
            RequestFailed(logger, exception.GetType().Name);
            activity.Complete(HostOperationOutcome.Failed);
            throw;
        }
    }

    /// <summary>Revalidates the registered session generation before operation or result disclosure.</summary>
    public async Task<bool> ValidateRunAsync(ScriptFileAccessRun run, CancellationToken cancellationToken)
    {
        RequireOwnedScope(run.Request);
        var active = false;
        await store.TransactAsync(run.Request, FileAccessRuleSelector.ForScript(run.Script), snapshot =>
        {
            active = run.IsCurrent() && IsLive(snapshot, run);
            return null;
        }, run.IsCurrent, cancellationToken).ConfigureAwait(false);
        return active;
    }

    /// <summary>Records the operation's truthful terminal outcome without resource paths or content.</summary>
    public async Task RecordOperationAsync(ScriptFileAccessRun run, SecurityAuditOutcome outcome, string reason,
        CancellationToken cancellationToken)
    {
        RequireOwnedScope(run.Request);
        await store.TransactAsync(run.Request, FileAccessRuleSelector.ForScript(run.Script),
            _ => new([], FileAccessAuditAction.Use, outcome, reason), static () => true, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Ends the run's Once rules and closes every host-held handle. Already transferred handles stay with the worker until it closes them.</summary>
    public async Task ReleaseRunAsync(ScriptFileAccessRun run, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);
        RequireOwnedScope(run.Request);
        if (!run.Release()) { return; }
        await store.TransactAsync(run.Request, FileAccessRuleSelector.ForScript(run.Script), snapshot =>
        {
            var ended = snapshot.Rules.Where(rule => rule.RunId is not null && Nullable.Equals(rule.RunId, run.Request.InvocationId))
                .Select(rule => rule.End(FileAccessRule.RunEndedReason)).ToImmutableArray();
            return ended.IsEmpty ? null
                : new FileAccessRuleCommit(ended, FileAccessAuditAction.ReleaseRun, SecurityAuditOutcome.Succeeded, FileAccessRule.RunEndedReason);
        }, static () => true, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Revokes every Active allow rule of the skill whose script set differs from <paramref name="observed"/>. Never rules are kept.</summary>
    public async Task<int> ObserveScriptContentAsync(HostRequest request, FileAccessScriptIdentity observed,
        Func<bool> admitted, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(observed);
        ArgumentNullException.ThrowIfNull(admitted);
        RequireOwnedScope(request);
        var revoked = 0;
        await store.TransactAsync(request, FileAccessRuleSelector.ForScript(observed), snapshot =>
        {
            var changed = snapshot.Rules
                .Where(rule => rule.Effect == FileAccessRuleEffect.Allow && rule.Script != observed)
                .Select(rule => rule.End(FileAccessRule.ContentChangedReason)).ToImmutableArray();
            revoked = changed.Length;
            return changed.IsEmpty ? null : new FileAccessRuleCommit(changed, FileAccessAuditAction.ContentRevoke,
                SecurityAuditOutcome.Succeeded, FileAccessRule.ContentChangedReason);
        }, admitted, cancellationToken).ConfigureAwait(false);
        return revoked;
    }

    /// <summary>Revokes exactly the inspected rule revision under a fresh original-user control request.</summary>
    public Task<FileAccessRule> RevokeRuleAsync(HostRequest control, FileAccessRule preview, Func<bool> admitted,
        CancellationToken cancellationToken) =>
        ChangeRuleAsync(control, preview, rule => rule.End(FileAccessRule.RemovedReason), FileAccessAuditAction.Revoke,
            admitted, cancellationToken);

    public async Task<FileAccessRuleCommit> RevokeRulesAsync(HostRequest control, ImmutableArray<FileAccessRule> previews,
        Func<bool> admitted, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(control);
        ArgumentNullException.ThrowIfNull(admitted);
        RequireOwnedScope(control);
        if (previews.IsDefaultOrEmpty || previews.Any(rule => rule is null || !rule.IsActive)
            || control.InvocationId is not null || control.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice))
        { throw new InvalidOperationException("File-access batch removal requires fresh original-user input and active rules."); }
        var selector = FileAccessRuleSelector.ForRules(previews.Select(rule => rule.Id));
        return (await store.TransactAsync(control, selector, snapshot =>
        {
            var matches = snapshot.Rules.Length == previews.Length && previews.All(snapshot.Rules.Contains);
            return new(matches ? previews.Select(rule => rule.End(FileAccessRule.RemovedReason)).ToImmutableArray() : [],
                FileAccessAuditAction.RevokeBatch, matches ? SecurityAuditOutcome.Succeeded : SecurityAuditOutcome.Denied,
                matches ? FileAccessRule.RemovedReason : "file-access-preview-changed", Initiator(control.Origin), previews);
        }, admitted, cancellationToken).ConfigureAwait(false))!;
    }

    /// <summary>Narrows exactly the inspected rule revision in place; broadening always needs a fresh card.</summary>
    public Task<FileAccessRule> NarrowRuleAsync(HostRequest control, FileAccessRule preview, FileAccessScope narrower,
        Func<bool> admitted, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(narrower);
        return ChangeRuleAsync(control, preview, rule => rule.Narrow(narrower), FileAccessAuditAction.Narrow,
            admitted, cancellationToken);
    }

    private async Task<FileAccessRule> ChangeRuleAsync(HostRequest control, FileAccessRule preview,
        Func<FileAccessRule, FileAccessRule> change, FileAccessAuditAction action, Func<bool> admitted, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(control);
        ArgumentNullException.ThrowIfNull(preview);
        ArgumentNullException.ThrowIfNull(admitted);
        RequireOwnedScope(control);
        if (control.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice))
        { throw new InvalidOperationException("File-access rule changes require original user input."); }
        FileAccessRule? changed = null;
        await store.TransactAsync(control, FileAccessRuleSelector.ForRule(preview.Id), snapshot =>
        {
            if (snapshot.Rules.SingleOrDefault() != preview) { return null; }
            changed = change(preview);
            return new([changed], action, SecurityAuditOutcome.Succeeded, action == FileAccessAuditAction.Revoke
                ? FileAccessRule.RemovedReason : "user-narrowed", Initiator(control.Origin));
        }, admitted, cancellationToken).ConfigureAwait(false);
        return changed ?? throw new InvalidOperationException("The file-access rule changed or ended since it was inspected; inspect it again.");
    }

    private async Task<FileAccessOutcome> DecideAsync(ScriptFileAccessRun run, string path, FileAccessTargetKind kind,
        FileAccessKind access, Action<bool>? waitingForAnswer, CancellationToken cancellationToken)
    {
        if (!run.IsCurrent()) { return FileAccessOutcome.Denied("run-released"); }
        if (run.Containment != ScriptExecutionContainment.Contained)
        { return await DenyAsync(run, "not-enforceable", cancellationToken).ConfigureAwait(false); }
        if (!Enum.IsDefined(kind) || !Enum.IsDefined(access))
        { return await DenyAsync(run, "invalid-request", cancellationToken).ConfigureAwait(false); }
        var resolution = await broker.ResolveAsync(path, kind, access, cancellationToken).ConfigureAwait(false);
        if (resolution is not { Status: FileAccessResolutionStatus.Resolved, Location: { } target })
        { return await DenyAsync(run, ResolutionReason(resolution.Status), cancellationToken).ConfigureAwait(false); }
        var request = new FileAccessRequest(run.Script, target, kind, access);
        var locations = broker.ReadLocations();
        var selector = FileAccessRuleSelector.ForScript(run.Script);
        FileAccessEvaluation? evaluation = null;
        var sessionAvailable = false;
        var committed = await store.TransactAsync(run.Request, selector, snapshot =>
        {
            if (!IsLive(snapshot, run)) { return Denial("session-not-active"); }
            sessionAvailable = true;
            evaluation = FileAccessPolicy.Evaluate(request, run.Request, snapshot.Session, locations, snapshot.Rules, snapshot.Level);
            return evaluation.Kind switch
            {
                FileAccessEvaluationKind.Allowed => new([evaluation.Rule!.RecordUse(time.GetUtcNow())], FileAccessAuditAction.Use,
                    SecurityAuditOutcome.Succeeded, evaluation.ReasonCode),
                FileAccessEvaluationKind.AutomaticallyAllowed => new([], FileAccessAuditAction.Automatic,
                    SecurityAuditOutcome.Succeeded, evaluation.ReasonCode),
                FileAccessEvaluationKind.ReviewRequired => null,
                _ => Denial(evaluation.ReasonCode),
            };
        }, run.IsCurrent, cancellationToken).ConfigureAwait(false);
        if (committed is { Outcome: SecurityAuditOutcome.Denied } denial) { return FileAccessOutcome.Denied(denial.ReasonCode); }
        if (committed is not null) { return await OpenAsync(run, request, locations, committed.Rules.SingleOrDefault(), cancellationToken).ConfigureAwait(false); }

        FileAccessCardAnswer? answer;
        waitingForAnswer?.Invoke(true);
        try { answer = await AskAsync(new(request, locations, sessionAvailable), cancellationToken).ConfigureAwait(false); }
        finally { waitingForAnswer?.Invoke(false); }
        if (answer is null) { return await DenyAsync(run, "no-answer", cancellationToken).ConfigureAwait(false); }
        // Classification is read again: the card may have been open while protected or broad roots changed.
        var classified = broker.ReadLocations();
        var decided = await store.TransactAsync(run.Request, selector, snapshot =>
        {
            if (!IsLive(snapshot, run)) { return Denial("session-not-active"); }
            var fresh = FileAccessPolicy.Evaluate(request, run.Request, snapshot.Session, classified, snapshot.Rules, snapshot.Level);
            if (fresh.IsDenied) { return Denial(fresh.ReasonCode); }
            var review = new FileAccessReview(request, classified, snapshot.Session.IsActive);
            if (review.Validate(answer.Answer, out var scope) != FileAccessAnswerError.None)
            { return Denial("answer-not-offered"); }
            var (effect, lifetime) = FileAccessReview.RuleFor(answer.Answer.Decision);
            var now = time.GetUtcNow();
            var rule = new FileAccessRule(new(Guid.NewGuid()), new(1), effect, lifetime, request.Script, request.Access, scope!,
                run.Request.SessionId, snapshot.Session.Generation,
                effect == FileAccessRuleEffect.Allow && lifetime == OperationGrantScope.Once
                    ? run.Request.InvocationId : null, answer.Channel, now);
            if (effect == FileAccessRuleEffect.Allow) { rule = rule with { UseCount = 1, LastUsedAt = now }; }
            return new([rule], FileAccessAuditAction.Decide,
                effect == FileAccessRuleEffect.Allow ? SecurityAuditOutcome.Succeeded : SecurityAuditOutcome.Denied,
                DecisionReason(answer.Answer.Decision), Initiator(answer.Channel));
        }, () => run.IsCurrent() && answer.Admitted(), cancellationToken).ConfigureAwait(false);
        return decided!.Outcome == SecurityAuditOutcome.Denied ? FileAccessOutcome.Denied(decided.ReasonCode)
            : await OpenAsync(run, request, classified, decided.Rules.Single(), cancellationToken).ConfigureAwait(false);
    }

    private async Task<FileAccessOutcome> OpenAsync(ScriptFileAccessRun run, FileAccessRequest request,
        FileAccessLocations locations, FileAccessRule? rule, CancellationToken cancellationToken)
    {
        IFileAccessHandle handle;
        try
        {
            handle = await broker.OpenAsync(request.Target, request.TargetKind, request.Access, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return await DenyAsync(run, "open-failed", cancellationToken, SecurityAuditOutcome.Failed).ConfigureAwait(false);
        }
        var released = false;
        try
        {
            if (!FileAccessPolicy.AdmitsFinalLocation(request, handle.FinalLocation, locations, rule))
            { return await DenyAsync(run, "final-location-outside-scope", cancellationToken).ConfigureAwait(false); }
            // Serialized with revocation: a rule revoked before this check never yields a new handle.
            var stale = await store.TransactAsync(run.Request, FileAccessRuleSelector.ForScript(run.Script), snapshot =>
                !run.IsCurrent() ? Denial("run-released") : IsLive(snapshot, run)
                && !FileAccessPolicy.Evaluate(request, run.Request, snapshot.Session, locations, snapshot.Rules, snapshot.Level).IsDenied
                && (rule is null || snapshot.Rules.Any(active => active.Id == rule.Id && active.IsApplicable(run.Request, snapshot.Session)))
                    ? null : Denial("revoked-before-release"), static () => true, cancellationToken).ConfigureAwait(false);
            if (stale is not null) { return FileAccessOutcome.Denied(stale.ReasonCode); }
            if (!run.TryTrack(handle))
            { return await DenyAsync(run, "run-released", CancellationToken.None).ConfigureAwait(false); }
            released = true;
            return new(FileAccessOutcomeKind.Granted, rule is null ? "approve-all" : "rule-allowed", handle);
        }
        finally
        {
            if (!released) { handle.Dispose(); }
        }
    }

    private async Task<FileAccessCardAnswer?> AskAsync(FileAccessReview review, CancellationToken cancellationToken)
    {
        await cardGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        var card = new FileAccessCardViewModel(review, broker, picker, time);
        try
        {
            Volatile.Write(ref current, card);
            using var registration = cancellationToken.Register(card.Cancel);
            Task presentation;
            try { presentation = prompt.PresentAsync(card, cancellationToken); }
            catch
            {
                card.Cancel();
                throw;
            }
            await Task.WhenAny(card.Completion, presentation).ConfigureAwait(false);
            card.Cancel();
            await presentation.ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            return await card.Completion.ConfigureAwait(false);
        }
        finally
        {
            card.Cancel();
            Volatile.Write(ref current, null);
            cardGate.Release();
        }
    }

    private async Task<FileAccessOutcome> DenyAsync(ScriptFileAccessRun run, string reason, CancellationToken cancellationToken,
        SecurityAuditOutcome outcome = SecurityAuditOutcome.Denied)
    {
        await store.TransactAsync(run.Request, FileAccessRuleSelector.ForScript(run.Script),
            _ => Denial(reason) with { Outcome = outcome }, static () => true, cancellationToken).ConfigureAwait(false);
        return FileAccessOutcome.Denied(reason);
    }

    public void Dispose() => cardGate.Dispose();

    private static FileAccessRuleCommit Denial(string reason) =>
        new([], FileAccessAuditAction.Deny, SecurityAuditOutcome.Denied, reason);

    private static bool IsLive(FileAccessRuleSnapshot snapshot, ScriptFileAccessRun run) =>
        snapshot.Session.IsActive && snapshot.Session.SessionId == run.Request.SessionId && run.MatchesGeneration(snapshot.Session.Generation);

    private static void RequireOwnedScope(HostRequest request)
    {
        if (HostActivity.Current is not { } live || live.Request != request)
        { throw new InvalidOperationException("File-access work must run inside its own live host request."); }
    }

    private static SecurityAuditInitiator Initiator(RequestOrigin channel) =>
        channel == RequestOrigin.ActivatedVoice ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.LocalUser;

    private static string ResolutionReason(FileAccessResolutionStatus status) => status switch
    {
        FileAccessResolutionStatus.Unsupported => "unsupported-location",
        FileAccessResolutionStatus.NotFound => "target-not-found",
        FileAccessResolutionStatus.KindMismatch => "target-kind-mismatch",
        _ => "invalid-path",
    };

    private static string DecisionReason(FileAccessDecision decision) => decision switch
    {
        FileAccessDecision.AllowOnce => "user-once",
        FileAccessDecision.AllowSession => "user-session",
        FileAccessDecision.AllowAlways => "user-always",
        FileAccessDecision.NeverAllow => "user-never",
        _ => "user-deny",
    };
}

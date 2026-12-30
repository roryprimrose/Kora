using Kora.Core.Automations;
using Kora.Core.Conversation;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Providers;

namespace Kora.Application.Hosting;

internal sealed partial class AutomationScheduler
{
    public async Task<IReadOnlyList<AutomationEntry>> ListAsync(CancellationToken cancellationToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, cancellationToken);
        await gate.WaitAsync(linked.Token).ConfigureAwait(false);
        try
        {
            RequirePrivateView();
            var entries = await ledger.ReadAsync(linked.Token).ConfigureAwait(false);
            RequirePrivateView();
            return entries.Select(item => item.Entry).OrderBy(entry => entry.Draft.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToArray();
        }
        finally { gate.Release(); }
    }

    private void RequirePrivateView()
    {
        if (!admission.CanManage) { throw new InvalidOperationException("Unlock this computer to view automations."); }
    }

    public async Task<AutomationResult> ApplyAsync(AutomationChange change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(change);
        if (change.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || HostActivity.Current is { } source && (source.Request.Origin != change.Origin || source.Request.InvocationId is not null))
        { return new(false, "Only you can confirm an automation. Review it in Automations."); }
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, cancellationToken);
        var token = linked.Token;
        var changed = false;
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            bool Eligible() => !token.IsCancellationRequested && admission.CanManage && change.Eligible?.Invoke() == true;
            if (!Eligible()) { return ReviewAgain(); }
            var create = change.Action == AutomationAction.Create;
            var existing = create ? null : (await ledger.ReadAsync(token).ConfigureAwait(false))
                .SingleOrDefault(item => item.Entry.Id == change.Id && item.Entry.Revision == change.Revision);
            if (!Eligible() || (create ? change.Id is not null || change.Revision is not null : existing is null))
            { return ReviewAgain(); }
            var entry = existing?.Entry;
            var now = time.GetUtcNow();
            var draft = change.Draft;
            var replacing = change.Action is AutomationAction.Create or AutomationAction.Edit;
            var schedules = replacing || change.Action == AutomationAction.Resume;
            if (replacing != (draft is not null)) { return ReviewAgain(); }
            if (draft is not null)
            {
                draft.Validate();
                var pinned = ProviderProfileRules.Bind(draft.Model, catalogue(draft.Model.Service), now);
                if (pinned is null)
                { return new(false, "The selected model or account isn't available. Check it in Settings or choose another model."); }
                draft = draft with { Model = pinned };
            }
            bool Current()
            {
                if (!Eligible()) { return false; }
                var instant = time.GetUtcNow();
                if (schedules && (change.ReviewedNextUtc is not { } next
                    || (draft ?? entry!.Draft).Schedule.NextAfter(instant) != next || next <= existing?.ConsumedUtc))
                { return false; }
                return draft is null || ProviderProfileRules.Resolve(draft.Model, catalogue(draft.Model.Service), instant) is not null;
            }
            if (!Current()) { return ReviewAgain(); }
            var id = entry?.Id ?? Guid.NewGuid();
            var revision = entry?.Revision ?? 0;
            var nextRevision = checked(revision + 1);
            AutomationRecord? replacement;
            string message;
            switch (change.Action)
            {
                case AutomationAction.Create:
                    replacement = new(new(id, nextRevision, draft!, false, change.ReviewedNextUtc, null, []), null, null, null);
                    message = "Automation saved.";
                    break;
                case AutomationAction.Edit:
                    replacement = existing! with
                    {
                        Entry = entry! with
                        {
                            Revision = nextRevision, Draft = draft!, MissedUtc = null,
                            NextUtc = entry!.Paused ? null : change.ReviewedNextUtc,
                        },
                        BlockedSessionId = AutomationDraft.SamePinnedModel(entry!.Draft.Model, draft!.Model)
                            ? existing!.BlockedSessionId : null,
                    };
                    message = "Automation updated. Existing sessions haven't changed.";
                    break;
                case AutomationAction.Pause when entry is { Paused: false }:
                    replacement = existing! with
                    {
                        Entry = entry with { Revision = nextRevision, Paused = true, NextUtc = null, MissedUtc = null },
                    };
                    message = "Automation paused. Existing sessions will continue.";
                    break;
                case AutomationAction.Resume when entry is { Paused: true }:
                    replacement = existing! with
                    {
                        Entry = entry with { Revision = nextRevision, Paused = false, NextUtc = change.ReviewedNextUtc },
                    };
                    message = "Automation resumed for future runs.";
                    break;
                case AutomationAction.Skip when entry is { Paused: false } && (entry.MissedUtc ?? entry.NextUtc) is { } due:
                    replacement = AutomationOccurrences.Skip(existing!, due);
                    message = "Run skipped.";
                    break;
                case AutomationAction.RunNow:
                    if (existing!.ClaimId is not null || running.TryGetValue(id, out var active) && !active.IsCompleted)
                    { return new(false, "This automation is running. Wait for it to finish before choosing Run now."); }
                    replacement = AutomationOccurrences.Claim(existing, entry!.MissedUtc ?? now);
                    message = "Run requested. Check Automations for the result.";
                    break;
                case AutomationAction.Delete:
                    replacement = null;
                    message = "Automation deleted. Existing sessions haven't changed.";
                    break;
                default: return ReviewAgain();
            }
            var write = new AutomationWrite(id, revision, replacement, "automation." + change.Action.ToString().ToLowerInvariant());
            await ledger.CommitAsync(write, change, Current, token).ConfigureAwait(false);
            if (change.Action == AutomationAction.RunNow) { Launch(replacement!, manual: true); }
            changed = true;
            return new(true, message);
        }
        catch (ConversationCredentialException)
        { return new(false, "Remove credentials from the name and prompt before saving."); }
        catch (Exception error) when (IsOperational(error))
        {
            SchedulingFailed(error.GetType().Name);
            return new(false, "I couldn't confirm the change. Check Automations and its run history before making another change.");
        }
        finally
        {
            gate.Release();
            if (changed)
            {
                RequestCheck();
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    private static AutomationResult ReviewAgain() =>
        new(false, "The review is no longer current. Open Automations and review the schedule and model again.");
}

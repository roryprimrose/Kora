using System.Diagnostics;

using Kora.Application.Configuration;
using Kora.Application.Presentation;
using Kora.Core.Auditing;
using Kora.Core.Authorization;
using Kora.Core.Automations;
using Kora.Core.Conversation;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Providers;
using Kora.Core.Storage;

using Microsoft.Extensions.Logging;

using Command = Kora.Application.Hosting.AutomationConversationCommand;

namespace Kora.Application.Hosting;

public sealed partial class AutomationConversationService : IAsyncDisposable
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(2);
    private readonly Lock gate = new();
    private readonly TimeProvider time;
    private readonly ITimer expiry;
    private readonly IAutomationService automations;
    private readonly ISessionWorkspaceAccess access;
    private readonly SessionWorkspaceService workspace;
    private readonly SessionConversationService conversation;
    private readonly Control control;
    private readonly ResolveModel resolve;
    private readonly ILogger<AutomationConversationService> logger;
    private long revision;
    private Interaction? pending;
    private Action? clearPresentation;
    private DateTimeOffset expires;
    private bool disposed;

    internal delegate Task<ProviderProfileTuple?> ResolveModel(SessionWorkspaceEntry? source, RequestOrigin origin,
        Func<bool> eligible, CancellationToken token);
    internal delegate Task<bool> FocusQuestion(HostQuestionKey key, Func<bool> eligible,
        Func<Task<bool>> validate, CancellationToken token);
    internal sealed record Input(Command Command, long Revision, long ControlRevision,
        SessionWorkspaceEntry? Source, RequestOrigin Origin);
    internal sealed record Reply(string Text, bool Success = true, AutomationChange? Review = null,
        SessionAttentionItem[]? Items = null);
    private sealed record Interaction(SessionWorkspaceEntry? Source, RequestOrigin Origin, long ControlRevision,
        AutomationChange? Review, SessionAttentionItem[]? Items, DateTimeOffset Expires, Func<bool>? SourceCurrent)
    {
        internal bool Matches(SessionWorkspaceEntry? source, RequestOrigin origin, long controlRevision) =>
            Source == source && Origin == origin && ControlRevision == controlRevision && SourceCurrent?.Invoke() != false;
    }

    public AutomationConversationService(IAutomationService automations, ISessionWorkspaceStore store,
        ISessionRoutingControlStore sessions, HostTaskCoordinator tasks, ISessionWorkspaceAccess access,
        SessionWorkspaceService workspace, SessionConversationService conversation, ISecurityAuditLog audit,
        TimeProvider time, ILogger<AutomationConversationService> logger,
        SessionProviderProfileConfigurationService profiles, ProviderProfileConfigurationService defaults)
        : this(automations, store, sessions, tasks, access, workspace, conversation, audit, time, logger,
            async (source, origin, eligible, token) =>
            {
                if (source is null)
                {
                    var model = defaults.Get().Effective;
                    return model is not null && defaults.CachedDisplay is { } snapshot
                        ? ProviderProfileRules.Bind(model, snapshot.Observation.For(model.Service), time.GetUtcNow()) : null;
                }
                var draft = await profiles.Inspect(source.Authority.SessionId, origin, eligible, token).ConfigureAwait(false);
                try
                {
                    return draft.Saved.Session == source.Authority && draft.Catalogue is { } catalogue
                        ? ProviderProfileRules.Bind(draft.Effective, catalogue, time.GetUtcNow()) : null;
                }
                finally { profiles.Discard(draft); }
            })
    { }

    internal AutomationConversationService(IAutomationService automations, ISessionWorkspaceStore store,
        ISessionRoutingControlStore sessions, HostTaskCoordinator tasks, ISessionWorkspaceAccess access,
        SessionWorkspaceService workspace, SessionConversationService conversation, ISecurityAuditLog audit,
        TimeProvider time, ILogger<AutomationConversationService> logger, ResolveModel resolve)
    {
        this.automations = automations;
        this.access = access;
        this.workspace = workspace;
        this.conversation = conversation;
        this.time = time;
        this.resolve = resolve;
        this.logger = logger;
        control = new(store, sessions, tasks, audit);
        expiry = time.CreateTimer(static state => ((AutomationConversationService)state!).Expire(),
            this, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    internal Input? Capture(string text, SessionWorkspaceEntry? source, RequestOrigin origin, bool dictated = false)
    {
        lock (gate)
        {
            ExpireLocked();
            var owner = access.ControlRevision;
            var hasAttention = !dictated && pending is { Items.Length: > 0 } interaction
                && interaction.Matches(source, origin, owner) && access.CanInspect && access.CanControl;
            return Command.Parse(text, time, hasAttention) is { } command
                ? new(command, revision, owner, source, origin) : null;
        }
    }

    internal async Task<Reply> Execute(Input input, Func<bool> eligible, CancellationToken token,
        FocusQuestion? focus = null, Action? consume = null)
    {
        var source = input.Source;
        var origin = input.Origin;
        SessionConversationService.RequireOriginalSource(origin);
        var caller = HostActivity.RequireCurrent();
        Interaction? previous;
        long attempt;
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            ExpireLocked();
            if (input.Revision != revision || input.ControlRevision != access.ControlRevision)
            { throw new InvalidOperationException("The original review changed."); }
            previous = pending;
            attempt = RetireLocked();
        }
        bool Live() => Volatile.Read(ref revision) == attempt && input.ControlRevision == access.ControlRevision
            && access.CanControl && access.CanInspect && eligible() && !token.IsCancellationRequested
            && !caller.Activity!.IsStopped && caller.Outcome == HostOperationOutcome.Unknown;
        if (previous is not null && !previous.Matches(source, origin, input.ControlRevision))
        {
            if (previous.Items is { Length: > 0 } && input.Command is Command.FollowUp or Command.Clarify)
            { throw new InvalidOperationException("The original attention presentation changed."); }
            previous = null;
        }
        if (!Live()) { throw new OperationCanceledException(token); }
        consume?.Invoke();
        return await control.Run(origin, Live, async (current, cancellation) =>
        {
            if (source is not null && (!source.Authority.IsActive
                || await workspace.ReadExactMetadataAsync(source.Authority.SessionId, cancellation).ConfigureAwait(false) != source
                || !current()))
            { throw new InvalidOperationException("The original conversation changed."); }
            var result = await Handle(input.Command, source, origin, previous, current, focus, cancellation).ConfigureAwait(false);
            Handled(logger, result.Success);
            return result;
        }, token).ConfigureAwait(false);
    }

    // Only a completed presentation may become the target of a later user turn.
    internal void Presented(Input input, Reply reply, Action clear, Func<bool>? sourceCurrent = null)
    {
        lock (gate)
        {
            if (revision != input.Revision + 1 || disposed || input.ControlRevision != access.ControlRevision
                || !access.CanInspect || !access.CanControl)
            { clear(); return; }
            revision++;
            expires = time.GetUtcNow() + Lifetime;
            clearPresentation = clear;
            pending = reply.Review is null && reply.Items is not { Length: > 0 } ? null
                : new(input.Source, input.Origin, input.ControlRevision, reply.Review, reply.Items?.ToArray(), expires, sourceCurrent);
            expiry.Change(Lifetime, Timeout.InfiniteTimeSpan);
        }
    }

    internal void Retire()
    {
        lock (gate) { RetireLocked(); }
    }

    internal bool IsCurrent(Input input) => Volatile.Read(ref revision) == input.Revision + 1
        && input.ControlRevision == access.ControlRevision && access.CanInspect && access.CanControl;

    internal void ReportFailure(Exception exception) => Failed(logger, exception.GetType().Name);

    private void Expire()
    {
        lock (gate) { ExpireLocked(); }
    }

    private void ExpireLocked()
    {
        if (clearPresentation is not null && time.GetUtcNow() >= expires) { RetireLocked(); }
    }

    private long RetireLocked()
    {
        pending = null;
        var clear = clearPresentation;
        clearPresentation = null;
        clear?.Invoke();
        return ++revision;
    }

    public async ValueTask DisposeAsync()
    {
        lock (gate)
        {
            if (disposed) { return; }
            disposed = true;
            RetireLocked();
        }
        await expiry.DisposeAsync().ConfigureAwait(false);
        await control.DisposeAsync().ConfigureAwait(false);
    }

    private async Task<Reply> Handle(Command command, SessionWorkspaceEntry? source, RequestOrigin origin,
        Interaction? previous, Func<bool> eligible, FocusQuestion? focus, CancellationToken token)
    {
        switch (command)
        {
            case Command.Clarify clarify: return new(clarify.Message, false);
            case Command.List:
                var entries = await automations.ListAsync(token).ConfigureAwait(false);
                return new(entries.Count == 0 ? "You have no automations. Open Workbench > Automations to create one."
                    : string.Join('\n', entries.Select(entry => entry.Draft.Name + ": " + (entry.Paused ? "paused"
                        : entry.MissedUtc is not null ? "missed a run" : entry.NextUtc is { } next
                            ? "next run " + LocalTimeDisplay.Format(next) : "no future run")))
                        + "\nUse the name, for example 'Pause automation <name>'. Open Automations for run history.");
            case Command.Change proposal:
                return await Review(proposal, source, origin, eligible, token).ConfigureAwait(false);
            case Command.Decision decision:
                if (previous?.Review is not { } change)
                { return new("No current automation review. Make the request again to review it.", false); }
                if (!decision.Confirm) { return new("Automation change cancelled."); }
                var result = await automations.ApplyAsync(change with
                {
                    Eligible = () => eligible() && time.GetUtcNow() < previous.Expires,
                }, token).ConfigureAwait(false);
                return new(result.Message, result.Success);
            case Command.Missed:
                var items = await workspace.ReadAttentionAsync(eligible, token).ConfigureAwait(false);
                if (items.Count == 0) { return new("No missed replies or questions need your attention."); }
                var shown = items.Take(10).ToArray();
                return new(string.Join('\n', shown.Select((item, index) =>
                    $"{index + 1}. {item.Target.Metadata?.Name.Value ?? SessionName.Default}: {item.Summary}."))
                    + (shown.Length < items.Count ? "\nOpen Sessions for the remaining items." : string.Empty)
                    + "\nUse the item number with 'Listen to item' or 'Open question'. Answer in the original session.", Items: shown);
            case Command.FollowUp follow:
                return await FollowUp(follow, previous, origin, eligible, focus, token).ConfigureAwait(false);
            default: throw new InvalidOperationException("Unsupported management request.");
        }
    }

    private async Task<Reply> Review(Command.Change proposal, SessionWorkspaceEntry? source, RequestOrigin origin,
        Func<bool> eligible, CancellationToken token)
    {
        AutomationEntry? existing = null;
        if (proposal.Action != AutomationAction.Create)
        {
            var entries = await automations.ListAsync(token).ConfigureAwait(false);
            var matches = entries.Where(entry => string.Equals(entry.Draft.Name, proposal.Name,
                StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
            if (matches.Length != 1)
            { return new("I couldn't identify one automation by that name. Open Automations to check its name or select it there.", false); }
            existing = matches[0];
        }
        var model = existing?.Draft.Model ?? await resolve(source, origin, eligible, token).ConfigureAwait(false);
        if (model is null)
        { return new("Choose an available model in this chat or in Settings > Models for new chats, then ask again.", false); }
        var draft = proposal.Schedule is null ? existing!.Draft
            : new AutomationDraft(existing?.Draft.Name ?? proposal.Name, proposal.Prompt!, proposal.Schedule, model);
        try { draft.Validate(); }
        catch (Exception exception) when (exception is InvalidDataException or ConversationCredentialException)
        { return new("I couldn't validate the automation. Check its name, prompt, time and model in Automations. Leave out credentials.", false); }
        var future = proposal.Action is AutomationAction.Create or AutomationAction.Edit or AutomationAction.Resume;
        var next = future ? draft.Schedule.NextAfter(time.GetUtcNow()) : existing?.NextUtc;
        if (future && next is null)
        { return new("That time has passed. Choose a future time in Automations or ask again with a later time.", false); }
        if (proposal.Action == AutomationAction.Skip && (existing!.Paused || existing.MissedUtc is null && next is null))
        { return new("There is no run to skip. Check the schedule in Automations.", false); }
        var change = new AutomationChange(proposal.Action, existing?.Id, existing?.Revision,
            proposal.Schedule is null ? null : draft, source?.Authority.SessionId, future ? next : null, Origin: origin);
        var effect = proposal.Action switch
        {
            AutomationAction.Create => "Save this automation without running it now.",
            AutomationAction.Edit when existing!.Paused => "Change the schedule and prompt. This automation stays paused until you resume it.",
            AutomationAction.Edit => "Change future runs only.",
            AutomationAction.Pause => "Pause future runs. Current work will continue.",
            AutomationAction.Resume => "Resume future runs without catching up on the pause.",
            AutomationAction.Skip => "Skip one run at " + LocalTimeDisplay.Format(existing!.MissedUtc ?? next) + ".",
            AutomationAction.RunNow => "Request a run now.",
            AutomationAction.Delete => "Delete this automation and its prompt. Existing sessions will remain.",
            _ => throw new InvalidOperationException("Unsupported automation change."),
        };
        return new(effect + "\n" + AutomationReview.Format(draft, next)
            + "\n\nUse 'Confirm automation' to apply this change or 'Cancel automation' to discard it.", Review: change);
    }

    private async Task<Reply> FollowUp(Command.FollowUp follow, Interaction? previous, RequestOrigin origin,
        Func<bool> eligible, FocusQuestion? focus, CancellationToken token)
    {
        if (previous?.Items is not { Length: > 0 } items)
        { return new("Ask 'What did I miss?' for a current list before referring to a report.", false); }
        if (follow.Number is null && items.Length != 1)
        { return new("Which item? Include its number, for example 'Why did they fail, item 2?'.", Items: items); }
        var number = follow.Number ?? 1;
        if (number < 1 || number > items.Length)
        { return new("Choose a number from the items I listed.", false, Items: items); }
        var item = items[number - 1];
        bool Current() => eligible() && time.GetUtcNow() < previous.Expires;
        if (!await workspace.IsAttentionCurrentAsync(item, Current, token).ConfigureAwait(false) || !Current())
        { return new("That item changed. Ask 'What did I miss?' for the current list.", false); }
        if (follow.OpenQuestion)
        {
            if (item.Kind != SessionAttentionKind.Question || !item.Target.Authority.IsActive || focus is null)
            { return new("Choose a current question from Sessions. No answer was given.", false); }
            var work = await workspace.ReadWorkAsync(item.Target.Authority.SessionId, token).ConfigureAwait(false);
            var question = work.PendingQuestions.SingleOrDefault(row => row.Key.QuestionId.Value == item.ItemId
                && row.Key.Revision.Value == item.Revision && row.Key.Request.SessionId == item.Target.Authority.SessionId
                && row.Generation == item.Target.Authority.Generation && row.Status == QuestionStatus.Pending);
            if (work.Session == item.Target && question is not null)
            {
                bool Live() => Current() && time.GetUtcNow() < question.ExpiresAt;
                Task<bool> Validate() => workspace.IsAttentionCurrentAsync(item, Live, token);
                if (Live() && await focus(question.Key, Live, Validate, token).ConfigureAwait(false))
                { return new("Question opened. Answer separately in the original session."); }
            }
            return new("I couldn't open that exact question. Check Sessions for a current question. No answer was given.", false);
        }
        if (item.Kind == SessionAttentionKind.Question)
        { return new("Open that question in its session to answer it. No answer or approval was given.", false); }
        if (follow.Action is { } action)
        {
            if (!item.Supports(action))
            { return new("That action isn't available for this item. Open its session to review it.", false); }
            var status = await workspace.ActOnAttentionAsync(item, action, origin, Current, token).ConfigureAwait(false);
            return new(status, Items: action == SessionAttentionAction.Listen ? [item] : null);
        }
        if (!item.Target.Authority.IsActive || item.Kind is not (SessionAttentionKind.ScheduledResult or SessionAttentionKind.MissedReply))
        { return new("Open the original session to check this item. No work was resumed or retried.", false); }
        var accepted = false;
        async Task Revalidate(CancellationToken cancellation)
        {
            if (!Volatile.Read(ref accepted)
                && (!await workspace.IsAttentionCurrentAsync(item, Current, cancellation).ConfigureAwait(false) || !Current()))
            { throw new InvalidOperationException("The original report changed."); }
        }
        var link = new ActivityLink(HostActivity.RequireCurrent().Activity!.Context);
        await conversation.SubmitQueuedAsync(item.Target, follow.Body, () => Volatile.Read(ref accepted) || Current(),
            token, Revalidate, [link], origin, accepted: () => Volatile.Write(ref accepted, true)).ConfigureAwait(false);
        return new("Follow-up submitted to " + (item.Target.Metadata?.Name.Value ?? SessionName.Default)
            + ". Open that session for the answer or any required review.");
    }

    private sealed class Control(ISessionWorkspaceStore store, ISessionRoutingControlStore sessions,
        HostTaskCoordinator tasks, ISecurityAuditLog audit) : HostControlAdmission(store, tasks)
    {
        protected override string ControlSessionAction => "session.create.routing-control";

        protected override ValueTask<WorkSessionAuthorization> CreateSessionAsync(HostRequest request,
            Func<bool> eligible, CancellationToken token) => sessions.CreateRoutingControlSessionAsync(request, eligible, token);

        protected override async ValueTask RecordCancellationAsync(HostTaskRecord prior) =>
            await Coordinator.RecordOutcomeAsync(prior, HostTaskState.Cancelled, CancellationToken.None).ConfigureAwait(false);

        internal Task<Reply> Run(RequestOrigin origin, Func<bool> eligible,
            Func<Func<bool>, CancellationToken, Task<Reply>> operation, CancellationToken token) =>
            RunCommittedAsync(origin, eligible, async (request, session, current, cancellation) =>
            {
                ValueTask<bool> Validate() => sessions.WithRoutingControlSessionAsync(request, session.Generation,
                    () => current() && OwnsLiveContext(request), cancellation);
                var requested = new SecurityAuditEvent(request.RequestId.Value, SecurityAuditCategory.ProtectedOperation,
                    "session.management", SecurityAuditOutcome.Requested, origin == RequestOrigin.ActivatedVoice
                        ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.TypedCommand,
                    request.SessionId.Value.ToString("D"));
                audit.Write(requested);
                var outcome = SecurityAuditOutcome.Unknown;
                try
                {
                    if (!await Validate().ConfigureAwait(false)) { throw new OperationCanceledException(cancellation); }
                    var reply = await operation(current, cancellation).ConfigureAwait(false);
                    if (!await Validate().ConfigureAwait(false)) { throw new OperationCanceledException(cancellation); }
                    outcome = reply.Success ? SecurityAuditOutcome.Succeeded : SecurityAuditOutcome.Denied;
                    return reply;
                }
                catch (OperationCanceledException) { outcome = SecurityAuditOutcome.Cancelled; throw; }
                finally { audit.Write(requested.WithOutcome(outcome)); }
            }, static reply => reply.Success ? HostTaskState.Succeeded : HostTaskState.Denied, token);
    }
}

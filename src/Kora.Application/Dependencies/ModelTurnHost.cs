using System.Text.Json;

using Kora.Application.Configuration;
using Kora.Application.Tools;
using Kora.Core.Auditing;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Storage;
using Kora.Core.Tools;

using Microsoft.Extensions.Logging;

namespace Kora.Application.Dependencies;

/// <summary>Exact host admission and execution boundary. Unqualified production profiles remain unavailable.</summary>
public sealed partial class ModelTurnHost : IAsyncDisposable, IModelTurnAdmission
{
    private readonly Guid owner = Guid.NewGuid();
    private readonly ISessionWorkspaceStore workspace;
    private readonly ISessionWorkspaceAccess access;
    private readonly ICapabilityHostAccess host;
    private readonly ReadOnlyCapabilityRegistry tools;
    private readonly ISecurityAuditLog audit;
    private readonly ILogger<ModelTurnHost> logger;
    private readonly TimeProvider time;
    private readonly ModelProviderRegistration[] registrations;
    private readonly ProviderModeConfigurationService? providerModeConfiguration;
    private readonly ProviderProfileConfigurationService? providerProfileConfiguration;
    private readonly SessionProviderProfileConfigurationService? sessionModels;
    private readonly ISessionProviderProfileStore? sessionProfiles;
    private readonly ISessionTaskProfileReader? sessionTaskProfiles;
    private readonly IModelProviderRegistrationSource? registrationSource;
    private readonly HostedTransmissionReviewService? hostedReviews;
    private readonly RuntimeResourceAllocator resources;
    private readonly ConversationExecutionConfigurationService? conversationExecution;
    private readonly SessionModelMetricsLedger metrics;
    internal Task<SessionModelMetrics> ReadMetricsAsync(HostId<SessionIdentity> session, CancellationToken token) => metrics.ReadAsync(session, token);
    internal void ForgetMetrics(HostId<SessionIdentity> session) => metrics.Forget(session);
    private readonly McpCapabilityPreferences? capabilities;
    private readonly Kora.Application.Mcp.KoraMcpServer? builtInMcp;
    private readonly Kora.Core.Maintenance.IApplicationMaintenanceMcp? maintenance;
    private readonly Kora.Application.Screen.ScreenToolWorkflow? screenTools;
    private static readonly TimeSpan Deadline = ModelToolProtocol.Deadline;
    private readonly Lock dispatchGate = new();
    private readonly CancellationTokenSource lifetime = new();
    private TaskCompletionSource? quiescence;
    private volatile bool disposed;
    private Task? disposal;

    public bool IsQuiescent
    {
        get
        {
            lock (dispatchGate)
            {
                return resources.IsIdle && (quiescence is null || quiescence.Task.IsCompleted)
                    && registrations.All(item => item.Adapter?.IsQuiescent != false);
            }
        }
    }

    public ModelTurnHost(ISessionWorkspaceStore workspace, ISessionWorkspaceAccess access,
        ICapabilityHostAccess host, ReadOnlyCapabilityRegistry tools, ISecurityAuditLog audit,
        ILogger<ModelTurnHost> logger, TimeProvider time, ProviderModeConfigurationService providerModeConfiguration,
        ProviderProfileConfigurationService providerProfileConfiguration, ISessionProviderProfileStore sessionProfiles)
        : this(workspace, access, host, tools, audit, logger, time,
        [
            new(ModelProviderSelection.OllamaCandidate, ModelQualificationGate.None, DateTimeOffset.MinValue, null),
            new(ModelProviderSelection.CopilotCandidate, ModelQualificationGate.None, DateTimeOffset.MinValue, null),
        ], providerModeConfiguration, providerProfileConfiguration, sessionProfiles)
    { }

    internal ModelTurnHost(ISessionWorkspaceStore workspace, ISessionWorkspaceAccess access,
        ICapabilityHostAccess host, ReadOnlyCapabilityRegistry tools, ISecurityAuditLog audit,
        ILogger<ModelTurnHost> logger, TimeProvider time, ModelProviderRegistration[] registrations,
        ProviderModeConfigurationService? providerModeConfiguration = null, ProviderProfileConfigurationService? providerProfileConfiguration = null,
        ISessionProviderProfileStore? sessionProfiles = null, IModelProviderRegistrationSource? registrationSource = null,
        HostedTransmissionReviewService? hostedReviews = null,
        IRuntimeCapacityQualification? runtimeCapacity = null,
        ConversationExecutionConfigurationService? conversationExecution = null,
        McpCapabilityPreferences? capabilities = null,
        Kora.Application.Mcp.KoraMcpServer? builtInMcp = null,
        Kora.Core.Maintenance.IApplicationMaintenanceMcp? maintenance = null,
        Kora.Application.Screen.ScreenToolWorkflow? screenTools = null,
        SessionProviderProfileConfigurationService? sessionModels = null)
    {
        this.workspace = workspace;
        this.access = access;
        this.host = host;
        this.tools = tools;
        this.audit = audit;
        this.logger = logger;
        this.time = time;
        this.registrations = registrations;
        this.providerModeConfiguration = providerModeConfiguration;
        this.providerProfileConfiguration = providerProfileConfiguration;
        this.sessionProfiles = sessionProfiles;
        sessionTaskProfiles = ReferenceEquals(workspace, sessionProfiles) ? workspace as ISessionTaskProfileReader : null;
        this.registrationSource = registrationSource;
        this.hostedReviews = hostedReviews;
        this.conversationExecution = conversationExecution;
        metrics = new(time, workspace as ISessionModelMetricsStore);
        this.capabilities = capabilities;
        this.builtInMcp = builtInMcp;
        this.maintenance = maintenance;
        this.screenTools = screenTools;
        this.sessionModels = sessionModels;
        resources = new(owner, time, audit, runtimeCapacity, conversationExecution);
        if (conversationExecution is not null) { conversationExecution.Changed += resources.PreferenceChanged; }
    }

    public Task<ModelTurnAdmission> AdmitAsync(ModelProviderSelection selection,
        ModelContextEnvelope? context, CancellationToken cancellationToken) =>
        AdmitSelectionAsync(selection, context, HostActivity.Current, cancellationToken);

    private async Task<ModelTurnAdmission> AdmitSelectionAsync(ModelProviderSelection selection,
        ModelContextEnvelope? context, HostActivity? issuer, CancellationToken cancellationToken,
        Kora.Core.Providers.ProviderProfileTuple? profile = null, HostedTurnAuthorization? hostedAuthorization = null,
        Hosting.ScheduledConversation? scheduled = null)
    {
        ArgumentNullException.ThrowIfNull(selection);
        var current = HostActivity.Current;
        if (current is null || current.Activity!.IsStopped || current.Outcome != HostOperationOutcome.Unknown
            || issuer is null || issuer.Activity!.IsStopped || issuer.Outcome != HostOperationOutcome.Unknown
            || !ReferenceEquals(issuer.Request, current.Request)
            || current.Request.Origin == RequestOrigin.Scheduled && !ReferenceEquals(scheduled?.Request, current.Request))
        {
            return new(Finish(ModelTurnOutcome.Denied, ModelTurnReason.HostContextRequired));
        }
        var provenance = new ModelTurnProvenance(new(Guid.NewGuid()), current.Request, selection);
        using var activity = HostActivity.BeginChild(HostActivityLayer.Application, HostOperation.Policy);
        Tag(provenance);
        var requested = StartAudit(provenance);
        ModelTurnResult result;
        ModelTurn? turn = null;
        try
        {
            var revision = access.ControlRevision;
            var reason = ContextReason(context, current.Request);
            if (cancellationToken.IsCancellationRequested)
            {
                result = Finish(ModelTurnOutcome.Cancelled, ModelTurnReason.CallerCancelled, provenance);
            }
            else if (reason != ModelTurnReason.None)
            {
                result = Finish(ModelTurnOutcome.Denied, reason, provenance);
            }
            else if (context!.OutputFormat != ModelOutputFormat.Text && selection.Provider != ModelProviderIdentity.Ollama)
            { result = Finish(ModelTurnOutcome.Unavailable, ModelTurnReason.InvalidPolicy, provenance); }
            else if (context.ToolMode == ModelToolMode.HostedClarification
                && selection.Provider != ModelProviderIdentity.Claude)
            { result = Finish(ModelTurnOutcome.Denied, ModelTurnReason.InvalidPolicy, provenance); }
            else if (context.ToolMode is ModelToolMode.ProviderSettings or ModelToolMode.ApplicationMaintenance
                && selection.Provider != ModelProviderIdentity.Ollama)
            { result = Finish(ModelTurnOutcome.Denied, ModelTurnReason.InvalidPolicy, provenance); }
            else if (!Eligible(revision, scheduled))
            {
                result = Finish(ModelTurnOutcome.Denied, ModelTurnReason.HostAdmissionClosed, provenance);
            }
            else
            {
                var (session, task) = await workspace.ReadSessionTaskAsync(current.Request.SessionId, current.Request.TaskId,
                    cancellationToken).ConfigureAwait(false);
                var registration = registrations.SingleOrDefault(item => item.Selection == selection);
                var wire = context!.Serialize();
                if (!Eligible(revision, scheduled))
                {
                    result = Finish(ModelTurnOutcome.Denied, ModelTurnReason.HostAdmissionClosed, provenance);
                }
                else if (session.Authority.SessionId != current.Request.SessionId || !session.Authority.IsActive
                    || session.Authority.Generation.Value <= 0 || !OwnsTask(task, current.Request, session.Authority.Generation))
                {
                    result = Finish(ModelTurnOutcome.Denied, ModelTurnReason.SessionNotAdmitted, provenance);
                }
                else if (ContextReason(context, current.Request) is var expired && expired != ModelTurnReason.None)
                {
                    result = Finish(ModelTurnOutcome.Denied, expired, provenance);
                }
                else if (wire.Length > (context.Constraints?.InputUtf8Bytes ?? ModelContextEnvelope.MaximumInputUtf8Bytes))
                {
                    result = Finish(ModelTurnOutcome.Denied, ModelTurnReason.EnvelopeLimitExceeded, provenance);
                }
                else
                {
                    if (profile is not null && registrationSource is not null
                        && (selection.Provider == ModelProviderIdentity.Ollama || hostedAuthorization is not null))
                    { registration = await registrationSource.ResolveAsync(selection, profile, cancellationToken).ConfigureAwait(false); }
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!Eligible(revision, scheduled))
                    { result = Finish(ModelTurnOutcome.Denied, ModelTurnReason.HostAdmissionClosed, provenance); }
                    else if (registration is null || registration.Selection != selection)
                    {
                        result = Finish(ModelTurnOutcome.Unavailable,
                            scheduled is null ? ModelTurnReason.UnregisteredModel : ModelTurnReason.QualificationPending, provenance);
                    }
                    else if (!registration.IsQualified(time.GetUtcNow()))
                    { result = Finish(ModelTurnOutcome.Unavailable, ModelTurnReason.QualificationPending, provenance); }
                    else if (selection.Provider != ModelProviderIdentity.Ollama
                        && !HostedAuthorized(registration, hostedAuthorization, context, issuer))
                    {
                        // Hosted eligibility is not destination/content approval. Local composition cannot clear this denial.
                        result = Finish(ModelTurnOutcome.DeniedEgress, ModelTurnReason.EgressNotAdmitted, provenance);
                    }
                    else
                    {
                        turn = new(owner, issuer, provenance, context, wire, session.Authority.Generation, task!.Task.Revision,
                            revision, registration, time) { Scheduled = scheduled };
                        CaptureCapabilityUse(turn);
                        if (hostedAuthorization is not null)
                        {
                            var boundTurn = turn;
                            hostedAuthorization.Lifetime = turn.Lifetime;
                            turn.Registration = registration with
                            {
                                Adapter = BindHosted(registration.Adapter!, hostedAuthorization, token => HostedCurrentAsync(boundTurn, token)),
                            };
                        }
                        var refreshed = profile is not null && registrationSource is not null
                            ? await RevalidateAsync(turn, cancellationToken).ConfigureAwait(false) : ModelTurnReason.None;
                        if (refreshed != ModelTurnReason.None)
                        {
                            turn = null;
                            result = Finish(ModelTurnOutcome.Denied, refreshed, provenance);
                        }
                        else { result = Finish(ModelTurnOutcome.Succeeded, ModelTurnReason.None, provenance); }
                    }
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            result = Finish(ModelTurnOutcome.Cancelled, ModelTurnReason.CallerCancelled, provenance);
        }
        catch (Exception exception)
        {
            Fault(logger, exception.GetType().Name);
            CompleteAudit(requested, new(ModelTurnOutcome.Unknown, ModelTurnReason.ProviderOutcome, provenance));
            activity.Complete(HostOperationOutcome.Unknown);
            throw;
        }
        CompleteAudit(requested, result);
        activity.Complete(ToActivityOutcome(result.Outcome));
        return new(result, turn);
    }

    public async Task<ModelTurnResult> RunAsync(ModelTurn turn, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(turn);
        var current = HostActivity.Current;
        if (turn.Owner != owner || current is null || current.Activity!.IsStopped
            || current.Outcome != HostOperationOutcome.Unknown || !ReferenceEquals(current.Request, turn.Provenance.Request)
            || turn.Issuer.Activity!.IsStopped || turn.Issuer.Outcome != HostOperationOutcome.Unknown)
        {
            return Finish(ModelTurnOutcome.Denied, ModelTurnReason.HostContextRequired);
        }
        if (!turn.TryUse())
        {
            return Finish(ModelTurnOutcome.Denied, ModelTurnReason.TurnAlreadyUsed, turn.Provenance);
        }
        if (disposed) { return Finish(ModelTurnOutcome.Denied, ModelTurnReason.HostAdmissionClosed, turn.Provenance); }
        using var activity = HostActivity.BeginChild(HostActivityLayer.Application, HostOperation.Runtime);
        Tag(turn.Provenance);
        var requested = StartAudit(turn.Provenance);
        // Host waits pause this deadline; check-in turns have none and are governed by user check-ins instead.
        using var lifetimeScope = ModelTurnLifetime.Enter(turn.Lifetime);
        using var deadline = new ModelTurnDeadline(turn.Lifetime, RuntimeDeadline(turn), time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token, lifetime.Token,
            turn.ResourceLease?.Evidence?.Revoked ?? CancellationToken.None);
        ModelTurnResult result;
        try
        {
            result = await ExecuteAsync(turn, linked.Token).ConfigureAwait(false);
            if (result.Outcome == ModelTurnOutcome.Succeeded && deadline.IsCancellationRequested)
            { result = Finish(ModelTurnOutcome.TimedOut, ModelTurnReason.DeadlineExceeded, turn.Provenance); }
        }
        catch (OperationCanceledException) when (linked.IsCancellationRequested)
        {
            if (cancellationToken.IsCancellationRequested)
            { result = Finish(ModelTurnOutcome.Cancelled, ModelTurnReason.CallerCancelled, turn.Provenance); }
            else if (deadline.IsCancellationRequested)
            { result = Finish(ModelTurnOutcome.TimedOut, ModelTurnReason.DeadlineExceeded, turn.Provenance); }
            else
            {
                result = Finish(ModelTurnOutcome.Denied,
                    lifetime.IsCancellationRequested ? ModelTurnReason.HostAdmissionClosed : ModelTurnReason.QualificationPending,
                    turn.Provenance);
            }
        }
        catch (Exception exception)
        {
            Fault(logger, exception.GetType().Name);
            CompleteAudit(requested, new(ModelTurnOutcome.Unknown, ModelTurnReason.ProviderOutcome, turn.Provenance));
            activity.Complete(HostOperationOutcome.Unknown);
            throw;
        }
        finally
        {
            turn.IsRunning = false;
            turn.AuthorityRetired = null;
        }
        CompleteAudit(requested, result);
        activity.Complete(ToActivityOutcome(result.Outcome));
        turn.TerminalResult = result;
        return result;
    }

    private async Task<ModelTurnResult> ExecuteAsync(ModelTurn turn, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!await CustomizationDiscoveryCurrent(turn, token).ConfigureAwait(false))
        { return Finish(ModelTurnOutcome.Denied, ModelTurnReason.ToolResultRejected, turn.Provenance); }
        if (!await SessionDiscoveryCurrentAsync(turn, token).ConfigureAwait(false))
        { return Finish(ModelTurnOutcome.Denied, ModelTurnReason.SessionNotAdmitted, turn.Provenance); }
        if (!await ResourceSourcesCurrentAsync(turn, token).ConfigureAwait(false))
        { return Finish(ModelTurnOutcome.Denied, ModelTurnReason.SessionNotAdmitted, turn.Provenance); }
        var reason = await RevalidateAsync(turn, token).ConfigureAwait(false);
        if (reason != ModelTurnReason.None) { return Finish(ModelTurnOutcome.Denied, reason, turn.Provenance); }
        if (turn.Profile is not null)
        {
            var profileReason = await RevalidateProfileAsync(turn, token).ConfigureAwait(false);
            if (profileReason != ModelTurnReason.None)
            { return Finish(ModelTurnOutcome.Unavailable, profileReason, turn.Provenance); }
            reason = await RevalidateAsync(turn, token).ConfigureAwait(false);
            if (reason != ModelTurnReason.None) { return Finish(ModelTurnOutcome.Denied, reason, turn.Provenance); }
        }
        var released = AcquireDispatch(turn);
        if (released is null)
        {
            return Finish(ModelTurnOutcome.Unavailable, ModelTurnReason.ProviderBusy, turn.Provenance);
        }
        // Cancellation closes presentation/tool authority promptly, but the slot stays occupied until actual adapter termination.
        turn.IsRunning = true;
        var transferred = false;
        ModelProviderReply reply;
        try
        {
            token.ThrowIfCancellationRequested();
            if (!ConsumerAdmissionCurrent(turn))
            { return Finish(ModelTurnOutcome.Denied, ModelTurnReason.HostAdmissionClosed, turn.Provenance); }
            turn.ProviderStarted = true;
            var pending = RunMeasuredAdapterAsync(turn, token);
            try { reply = await pending.WaitAsync(token).ConfigureAwait(false); }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                transferred = true;
                _ = ObserveLateAsync(pending, released,
                    HostActivity.CaptureContinuation(HostActivityLayer.Application, HostOperation.Runtime), turn.Provenance);
                throw;
            }
        }
        finally
        {
            turn.IsRunning = false;
            if (!transferred) { ReleaseDispatch(released); }
        }
        token.ThrowIfCancellationRequested();
        if (turn.HasForbiddenToolAttempt)
        { return Finish(ModelTurnOutcome.Denied, ModelTurnReason.ToolUseNotPermitted, turn.Provenance); }
        reason = await RevalidateContinuationAsync(turn, token).ConfigureAwait(false);
        if (reason != ModelTurnReason.None) { return Finish(ModelTurnOutcome.Denied, reason, turn.Provenance); }
        if (turn.Context.SessionTitleNonce is not null && reply?.Outcome == ModelTurnOutcome.Succeeded
            && reply.Response is { Answer: { } raw } response)
        {
            if (reply.ProposedSessionTitle is null && reply.TitleOutcome == Kora.Core.Conversation.ConversationTitleProposal.Outcome.NotRequested)
            {
                if (JsonSerializer.SerializeToUtf8Bytes(response).Length >
                    (turn.Context.Constraints?.OutputUtf8Bytes ?? ModelToolProtocol.MaximumOutputUtf8Bytes))
                { return Finish(ModelTurnOutcome.Unknown, ModelTurnReason.InvalidProviderResponse, turn.Provenance); }
                var proposal = Kora.Core.Conversation.ConversationTitleProposal.Read(turn.Context, raw);
                reply = reply with
                {
                    Response = response with { Answer = proposal.Answer },
                    ProposedSessionTitle = proposal.Title, TitleOutcome = proposal.Status,
                };
            }
            if (reply.TitleOutcome == Kora.Core.Conversation.ConversationTitleProposal.Outcome.Rejected)
            { TitleRejected(logger, turn.Provenance.Turn.Value); }
        }
        if (reply is null || reply.ReportedSelection != turn.Provenance.Selection || !Enum.IsDefined(reply.Outcome)
            || !Enum.IsDefined(reply.Reason)
            || reply.Outcome == ModelTurnOutcome.Succeeded && (!ValidResponse(reply.Response)
                || JsonSerializer.SerializeToUtf8Bytes(reply.Response).Length > AnswerLimit(turn.Context)))
        {
            return Finish(ModelTurnOutcome.Unknown, ModelTurnReason.InvalidProviderResponse, turn.Provenance);
        }
        return Finish(reply.Outcome, reply.Reason, turn.Provenance,
            reply.Outcome == ModelTurnOutcome.Succeeded ? reply.Response : null) with
        {
            ProposedSessionTitle = reply.Outcome == ModelTurnOutcome.Succeeded && turn.Context.SessionTitleNonce is not null
                ? reply.ProposedSessionTitle : null,
            Observations = reply.Outcome == ModelTurnOutcome.Succeeded && turn.RetainsLocalObservations
                ? turn.SnapshotObservations() : null,
            SubmittedContext = reply.Outcome == ModelTurnOutcome.Succeeded ? turn.SubmittedContext : null,
            ResourceLineage = reply.Outcome == ModelTurnOutcome.Succeeded ? turn.ResourceLineage : null,
        };
    }

    internal async ValueTask<CapabilityReply> InvokeToolAsync(ModelTurn turn, string id, string input,
        CancellationToken turnToken, CancellationToken token)
    {
        using var ownedIo = turn.EnterToolIo();
        if (ownedIo is null) { return new(CapabilityOutcome.Denied, "model-turn-io-retired"); }
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(turnToken, token, turn.ToolIoToken);
        linked.Token.ThrowIfCancellationRequested();
        if (turn.ResourceLineage?.Sources.Length == Kora.Core.Conversation.ConversationResourceLineage.MaximumSources
            && (string.Equals(id, SessionMetadataTool.Id, StringComparison.Ordinal)
                || string.Equals(id, Kora.Core.Network.LocalWebPageTool.Descriptor.Id, StringComparison.Ordinal)
                || string.Equals(id, Kora.Core.Mcp.ConversationMcpTool.Id, StringComparison.Ordinal)
                || string.Equals(id, Kora.Core.Scripts.ConversationScriptTool.Id, StringComparison.Ordinal)))
        { return new(CapabilityOutcome.Denied, "conversation-resource-source-limit"); }
        // Refuse before asynchronous source validation so an unawaited callback cannot race a successful answer.
        if (turn.Owner == owner && (turn.Context.ToolMode == ModelToolMode.None
            || (turn.Context.McpTool is { } external
                ? !string.Equals(external.Id, id, StringComparison.Ordinal)
                : !turn.Context.Tools.Any(tool => string.Equals(tool.Id, id, StringComparison.Ordinal)))))
        {
            turn.RejectToolAttempt();
            ToolDenied(logger);
            return new(CapabilityOutcome.Denied, "model-tools-not-permitted");
        }
        var current = HostActivity.Current;
        if (turn.Owner != owner || !turn.IsRunning || current is null || current.Activity!.IsStopped
            || !ReferenceEquals(current.Request, turn.Provenance.Request)
            || await RevalidateAdapterContinuationAsync(turn, linked.Token).ConfigureAwait(false) != ModelTurnReason.None)
        {
            ToolDenied(logger);
            return new(CapabilityOutcome.Denied, "model-turn-not-admitted");
        }
        if (!turn.TryAdmitTool())
        {
            turn.RejectToolAttempt();
            ToolDenied(logger);
            return new(CapabilityOutcome.Denied, "tool-call-budget-exhausted");
        }
        if (turn.Context.ToolMode != ModelToolMode.McpReadOnly
            && capabilities?.IsToolEnabled(Kora.Core.Mcp.KoraMcpCatalog.ServerId, id) == false)
        {
            turn.RejectToolAttempt();
            ToolDenied(logger);
            return new(CapabilityOutcome.Denied, "mcp-capability-disabled");
        }
        if (turn.Scheduled is { } scheduled && (string.Equals(id, SessionMetadataTool.Id, StringComparison.Ordinal)
            || string.Equals(id, Kora.Core.Network.LocalWebPageTool.Descriptor.Id, StringComparison.Ordinal)
            || string.Equals(id, Kora.Core.Mcp.ConversationMcpTool.Id, StringComparison.Ordinal)
            || string.Equals(id, Kora.Core.Scripts.ConversationScriptTool.Id, StringComparison.Ordinal)))
        {
            // A new session has no MCP server/account selection. An Always grant cannot select that source
            // or replace private access for the metadata, page or script review workflows.
            using (turn.BeginHostWait())
            {
                if (!await scheduled.Admission.WaitForManagementAsync(linked.Token).ConfigureAwait(false))
                { return new(CapabilityOutcome.Denied, "scheduled-review-unavailable"); }
            }
            if (!scheduled.BindPrivateSource(access)
                || await RevalidateAdapterContinuationAsync(turn, linked.Token).ConfigureAwait(false) != ModelTurnReason.None)
            { return new(CapabilityOutcome.Denied, "scheduled-review-retired"); }
        }
        var useRevision = capabilities?.Revision;
        var isNotification = string.Equals(id, NotifyUserTool.Id, StringComparison.Ordinal);
        var isVisibility = string.Equals(id, SurfaceVisibilityTool.Id, StringComparison.Ordinal);
        if (isNotification || MaintenanceTools.FindExact(id) is not null || ProviderSettingsTools.FindExact(id) is not null)
        { turn.ConsequentialToolDispatched = true; }
        turn.PublishExecutionStep?.Invoke(Kora.Core.Conversation.ConversationExecutionStep.ReadingObservation);
        bool SettingsAdmitted() => !disposed && turn.IsRunning && host.IsCurrentHost && access.CanControl && access.CanInspect
            && access.ControlRevision == turn.ControlRevision;
        bool MaintenanceAdmitted() => SettingsAdmitted() && turn.ContextCurrent(time);
        async ValueTask<CapabilityReply> Invoke(CancellationToken toolToken) =>
            isNotification
            ? workspace is ISessionAttentionStore attention && turn.Context.ToolMode == ModelToolMode.InteractiveConversation
                ? await Kora.Tools.Sessions.NotifyUser.ExecuteAsync(attention, turn.Provenance, turn.SessionGeneration, input,
                    () => Eligible(turn.ControlRevision, turn.Scheduled) && turn.IsRunning && ConsumerAdmissionCurrent(turn)
                        && CapabilityUseCurrent(turn) && turn.ContextCurrent(time) && !toolToken.IsCancellationRequested
                        && string.Equals(capabilities?.Revision, useRevision, StringComparison.Ordinal)
                        && (turn.Scheduled is not null || access.CanInspect),
                    toolToken).ConfigureAwait(false)
                : new(CapabilityOutcome.Unavailable, "notification-storage-unavailable")
            :
            ScreenTools.FindExact(id) is not null
            ? screenTools is not null
                ? string.Equals(id, ScreenTools.Capture, StringComparison.Ordinal)
                    && !await ModelTurnVision.SupportsAsync(turn.Provenance, turn.Profile, toolToken).ConfigureAwait(false)
                    // Refuse before permission, capture or retention when the selected model cannot receive images.
                    ? new(CapabilityOutcome.Unavailable, ModelVisionUnavailable)
                    : await screenTools.InvokeAsync(turn.Provenance, turn.Lifetime, id, input,
                        () => !disposed && turn.IsRunning && host.IsCurrentHost && access.CanControl && access.CanInspect
                            && access.ControlRevision == turn.ControlRevision && !toolToken.IsCancellationRequested,
                        toolToken).ConfigureAwait(false)
                : new(CapabilityOutcome.Unavailable, "screen-tools-unavailable")
            :
            isVisibility
            ? await SetVisibilityAsync(turn, input, toolToken).ConfigureAwait(false)
            :
            string.Equals(id, SettingsNavigationTool.Id, StringComparison.Ordinal)
            ? await ShowSettingAsync(turn, input, toolToken).ConfigureAwait(false)
            :
            MaintenanceTools.FindExact(id) is not null
            ? turn.Context.ToolMode == ModelToolMode.ApplicationMaintenance && maintenance is not null
                ? await InvokeAfterEffectBoundaryAsync(turn, MaintenanceAdmitted,
                    () => maintenance.InvokeAsync(id, input, MaintenanceAdmitted, toolToken), toolToken).ConfigureAwait(false)
                : new(CapabilityOutcome.Denied, "maintenance-mcp-unavailable")
            :
            ProviderSettingsTools.IsSession(id)
            ? turn.Provenance.Selection.Provider == ModelProviderIdentity.Ollama && sessionModels is not null
                // The chat is the turn's host request session; tool input never names one.
                ? await InvokeAfterEffectBoundaryAsync(turn, SettingsAdmitted,
                    () => new(sessionModels.InvokeToolAsync(id, input, SettingsAdmitted, toolToken)), toolToken).ConfigureAwait(false)
                : new(CapabilityOutcome.Denied, "local-provider-settings-workflow-required")
            :
            ProviderSettingsTools.FindExact(id) is not null
            ? turn.Provenance.Selection.Provider == ModelProviderIdentity.Ollama && providerProfileConfiguration is not null
                ? await InvokeAfterEffectBoundaryAsync(turn, SettingsAdmitted,
                    () => new(providerProfileConfiguration.InvokeToolAsync(id, input, SettingsAdmitted, toolToken)),
                    toolToken).ConfigureAwait(false)
                : new(CapabilityOutcome.Denied, "local-provider-settings-workflow-required")
            : customizationDiscoveries.TryGetValue(turn, out var customizations)
            ? await customizations.Invoke(id, input, toolToken).ConfigureAwait(false)
            : sessionDiscoveries.TryGetValue(turn, out var discovery)
            ? await discovery.InvokeAsync(id, input, toolToken).ConfigureAwait(false)
            : sessionMetadata.TryGetValue(turn, out var metadata)
            ? await metadata.InvokeAsync(id, input, toolToken).ConfigureAwait(false)
            : string.Equals(id, SessionMetadataTool.Id, StringComparison.Ordinal)
                && conversationMetadata.TryGetValue(turn, out var freshMetadata)
            ? await freshMetadata.InvokeAsync(input, toolToken).ConfigureAwait(false)
            : string.Equals(id, Kora.Core.Network.LocalWebPageTool.Descriptor.Id, StringComparison.Ordinal)
                && conversationPages.TryGetValue(turn, out var freshPage)
            ? await freshPage.InvokeAsync(input, toolToken).ConfigureAwait(false)
            : string.Equals(id, Kora.Core.Mcp.ConversationMcpTool.Id, StringComparison.Ordinal)
                && conversationMcp.TryGetValue(turn, out var freshMcp)
            ? await freshMcp.InvokeAsync(input, toolToken).ConfigureAwait(false)
            : string.Equals(id, Kora.Core.Scripts.ConversationScriptTool.Id, StringComparison.Ordinal)
                && conversationScripts.TryGetValue(turn, out var script)
            ? await script.InvokeAsync(input, toolToken).ConfigureAwait(false)
            : turn.Context.ToolMode == ModelToolMode.McpReadOnly
            ? mcpInvocations.TryGetValue(turn, out var mcp)
                ? await mcp.InvokeAsync(turn.Provenance, id, input, toolToken).ConfigureAwait(false)
                : new(CapabilityOutcome.Denied, "mcp-reviewed-workflow-unavailable")
            : turn.Context.ToolMode == ModelToolMode.LocalWebPage
            ? webPages.TryGetValue(turn, out var webPage)
                ? await webPage.InvokeAsync(turn.Provenance, id, input, toolToken).ConfigureAwait(false)
                : new(CapabilityOutcome.Denied, "web-page-approval-workflow-unavailable")
            : string.Equals(id, SessionMetricsTool.Id, StringComparison.Ordinal)
            ? Kora.Tools.Sessions.SessionMetricsGet.Execute(
                await metrics.ReadAsync(turn.Provenance.Request.SessionId, toolToken).ConfigureAwait(false), input)
            : turn.Scheduled is { } automation
            ? tools.InvokeScheduled(automation, id, input, toolToken)
            : tools.Invoke(tools.Admit(CapabilityLane.Execution), id, input, toolToken);
        var reply = builtInMcp is not null && turn.Context.ToolMode is not (ModelToolMode.McpReadOnly or ModelToolMode.SessionMetadata)
            && !(string.Equals(id, SessionMetadataTool.Id, StringComparison.Ordinal)
                && conversationMetadata.TryGetValue(turn, out _))
            && !(string.Equals(id, Kora.Core.Network.LocalWebPageTool.Descriptor.Id, StringComparison.Ordinal)
                && conversationPages.TryGetValue(turn, out _))
            && !(string.Equals(id, Kora.Core.Mcp.ConversationMcpTool.Id, StringComparison.Ordinal)
                && conversationMcp.TryGetValue(turn, out _))
            && !(string.Equals(id, Kora.Core.Scripts.ConversationScriptTool.Id, StringComparison.Ordinal)
                && conversationScripts.TryGetValue(turn, out _))
            ? await builtInMcp.InvokeAsync(turn.Context.ToolMode, id, input, Invoke, linked.Token).ConfigureAwait(false)
            : await Invoke(linked.Token).ConfigureAwait(false);
        if (await RevalidateAdapterContinuationAsync(turn, linked.Token).ConfigureAwait(false) != ModelTurnReason.None
            || !string.Equals(capabilities?.Revision, useRevision, StringComparison.Ordinal))
        {
            ToolDenied(logger);
            return new(CapabilityOutcome.Denied, "model-turn-admission-changed");
        }
        if (isNotification && reply.Outcome == CapabilityOutcome.Succeeded)
        { turn.RecordedNotice = CapabilityInputPolicy.Read(NotifyUserTool.Descriptor, input).Notification; }
        if (reply is { Outcome: CapabilityOutcome.Succeeded, ResourceUse: { } resourceUse })
        {
            turn.ResourceLineage = new(1, resourceUse.Execution,
                (turn.ResourceLineage?.Sources ?? []).Add(resourceUse.Source));
            turn.ResourceLineage.Validate();
        }
        // Fresh resources, scripts and screen tools have their own retention; old observations cannot promote their results.
        if (turn.RetainsLocalObservations && !string.Equals(id, SettingsNavigationTool.Id, StringComparison.Ordinal)
            && !isNotification && !isVisibility
            && !string.Equals(id, SessionMetadataTool.Id, StringComparison.Ordinal)
            && !string.Equals(id, Kora.Core.Scripts.ConversationScriptTool.Id, StringComparison.Ordinal)
            && reply.ResourceUse is null
            && ScreenTools.FindExact(id) is null)
        {
            try { turn.CaptureObservation(id, input, reply, time.GetUtcNow()); }
            catch (Exception exception) when (exception is InvalidDataException
                or Kora.Core.Conversation.ConversationCredentialException or System.Text.EncoderFallbackException)
            {
                turn.RejectToolAttempt();
                ToolDenied(logger);
                return new(CapabilityOutcome.Denied, "local-observation-result-rejected");
            }
        }
        turn.PublishExecutionStep?.Invoke(Kora.Core.Conversation.ConversationExecutionStep.GeneratingAnswer);
        return reply;
    }

    private async ValueTask<ModelTurnReason> RevalidateProfileAsync(ModelTurn turn, CancellationToken token,
        SessionProviderProfile? observed = null)
    {
        if (turn.RequestProfileReview is { } requestProfile
            && !await requestProfile.IsCurrentAsync(token).ConfigureAwait(false))
        { return ModelTurnReason.PolicyChanged; }
        if (turn.Profile is not { } profile) { return ModelTurnReason.None; }
        return await ValidateSelectedProfileAsync(turn, profile, observed, token).ConfigureAwait(false);
    }

    private async ValueTask<ModelTurnReason> ValidateSelectedProfileAsync(ModelTurn turn, ProviderProfileTuple profile,
        SessionProviderProfile? observed, CancellationToken token)
    {
        if (sessionProfiles is null || providerProfileConfiguration is null)
        { return ModelTurnReason.SessionNotAdmitted; }
        observed ??= await sessionProfiles.ReadProviderProfile(turn.Provenance.Request.SessionId, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (observed.Held || observed.Session.SessionId != turn.Provenance.Request.SessionId
            || !observed.Session.IsActive || observed.Session.Generation != turn.SessionGeneration)
        { return ModelTurnReason.SessionNotAdmitted; }
        // Later preference edits affect later turns; only the captured tuple's live authority is revalidated.
        return await providerProfileConfiguration.ValidateTurnAsync(profile, token,
            turn.CapturedModelBinding, turn.Scheduled).ConfigureAwait(false)
            ? ModelTurnReason.None : ModelTurnReason.UnregisteredModel;
    }

    private async ValueTask<ModelTurnReason> RevalidateContinuationAsync(ModelTurn turn, CancellationToken token,
        Func<SessionProviderProfile?, ValueTask<ModelTurnReason>>? finalProfileCheck = null)
    {
        if (!await CustomizationDiscoveryCurrent(turn, token).ConfigureAwait(false))
        { return ModelTurnReason.ToolResultRejected; }
        if (!await SessionDiscoveryCurrentAsync(turn, token).ConfigureAwait(false))
        { return ModelTurnReason.SessionNotAdmitted; }
        if (!await ResourceSourcesCurrentAsync(turn, token).ConfigureAwait(false))
        { return ModelTurnReason.SessionNotAdmitted; }
        var reason = await RevalidateAsync(turn, token, observed => RevalidateProfileAsync(turn, token, observed))
            .ConfigureAwait(false);
        return reason != ModelTurnReason.None ? reason : await RevalidateAsync(turn, token, finalProfileCheck).ConfigureAwait(false);
    }

    private async ValueTask<ModelTurnReason> RevalidateAsync(ModelTurn turn, CancellationToken token,
        Func<SessionProviderProfile?, ValueTask<ModelTurnReason>>? validateProfile = null)
    {
        if (turn.RetirementReason is var retired && retired != ModelTurnReason.None) { return retired; }
        if (turn.ResourceLease is { } resource && !resources.IsCurrent(resource))
        { return ModelTurnReason.QualificationPending; }
        if (!ConsumerAdmissionCurrent(turn) || !CapabilityUseCurrent(turn)) { return ModelTurnReason.HostAdmissionClosed; }
        if (turn.Policy is { } policy && !IsCurrentPolicy(policy)) { return ModelTurnReason.PolicyChanged; }
        var reason = ContextReason(turn.Context, turn.Provenance.Request, turn.Lifetime);
        if (reason != ModelTurnReason.None) { return reason; }
        if (!Eligible(turn.ControlRevision, turn.Scheduled) || !ConsumerAdmissionCurrent(turn) || !CapabilityUseCurrent(turn))
        { return ModelTurnReason.HostAdmissionClosed; }
        var request = turn.Provenance.Request;
        SessionWorkspaceEntry session;
        HostTaskObservation? task;
        SessionProviderProfile? observed = null;
        // Only adjacent reads share a transaction. Never carry a profile across an external source check.
        if (validateProfile is not null && turn.Profile?.Service == ProviderService.Copilot && sessionTaskProfiles is { } reader
            && turn.RequestProfileReview is null && ConsumerSource(turn) is null)
        {
            (session, task, observed) = await reader.ReadSessionTaskProfileAsync(request.SessionId, request.TaskId, token)
                .ConfigureAwait(false);
            if (observed is null) { return ModelTurnReason.SessionNotAdmitted; }
        }
        else
        {
            (session, task) = await workspace.ReadSessionTaskAsync(request.SessionId, request.TaskId, token).ConfigureAwait(false);
        }
        if (ConsumerSource(turn) is { } validateSource)
        {
            observed = null;
            await validateSource(token).ConfigureAwait(false);
        }
        token.ThrowIfCancellationRequested();
        if (!Eligible(turn.ControlRevision, turn.Scheduled) || !ConsumerAdmissionCurrent(turn) || !CapabilityUseCurrent(turn))
        { return ModelTurnReason.HostAdmissionClosed; }
        if (session.Authority.SessionId != turn.Provenance.Request.SessionId || !session.Authority.IsActive
            || turn.ConversationTarget is { } target && target != session
            || session.Authority.Generation != turn.SessionGeneration
            || !OwnsTask(task, turn.Provenance.Request, turn.SessionGeneration) || task!.Task.Revision != turn.TaskRevision)
        {
            return ModelTurnReason.SessionNotAdmitted;
        }
        reason = ContextReason(turn.Context, turn.Provenance.Request, turn.Lifetime);
        if (reason != ModelTurnReason.None) { return reason; }
        if (turn.Issuer.Activity!.IsStopped || turn.Issuer.Outcome != HostOperationOutcome.Unknown)
        {
            return ModelTurnReason.HostContextRequired;
        }
        if (!turn.Registration.IsQualified(time.GetUtcNow())) { return ModelTurnReason.QualificationPending; }
        return validateProfile is null ? ModelTurnReason.None : await validateProfile(observed).ConfigureAwait(false);
    }

    private bool Eligible(long revision, Hosting.ScheduledConversation? scheduled = null) =>
        !disposed && (scheduled is null
            ? host.IsCurrentHost && access.CanControl && access.ControlRevision == revision
            : scheduled.ModelCurrent());

    private static bool OwnsTask(HostTaskObservation? task, HostRequest request, HostRevision generation) =>
        task is not null && task.CurrentSource && task.Generation == generation
        && task.Task.Request == request && !task.Task.IsTerminal;

    private ModelTurnReason ContextReason(ModelContextEnvelope? context, HostRequest request,
        ModelTurnLifetime? turnLifetime = null) =>
        context is null ? ModelTurnReason.ContextMissing
        : context.Request != request ? ModelTurnReason.ContextMismatch
        : time.GetUtcNow() < context.CreatedAt
            || time.GetUtcNow() >= (turnLifetime?.Extend(context.ExpiresAt) ?? context.ExpiresAt)
            ? ModelTurnReason.ContextExpired : ModelTurnReason.None;

    private static bool ValidResponse(LocalModelResponse? response) =>
        response is { Answer: not null, Action: null, GrantChange: null, Question: null, SettingsFilter: null }
        && !string.IsNullOrWhiteSpace(response.Answer)
        && JsonSerializer.SerializeToUtf8Bytes(response).Length <= Kora.Core.Conversation.ConversationResponse.MaximumAnswerUtf8Bytes;

    /// <summary>The turn's exact answer bound: its constraint, within the answer share of its captured reply size.</summary>
    internal static int AnswerLimit(ModelContextEnvelope context) =>
        Math.Min(context.Constraints?.OutputUtf8Bytes ?? ModelContextEnvelope.MaximumOutputUtf8Bytes,
            ModelToolProtocol.AnswerOutputUtf8Bytes(context.Constraints));

    private SecurityAuditEvent StartAudit(ModelTurnProvenance provenance)
    {
        var requested = new SecurityAuditEvent(Guid.NewGuid(), SecurityAuditCategory.ProtectedOperation,
            "model.turn", SecurityAuditOutcome.Requested, SecurityAuditInitiator.System,
            provenance.Turn.Value.ToString("D"));
        audit.Write(requested);
        return requested;
    }

    private void CompleteAudit(SecurityAuditEvent requested, ModelTurnResult result) =>
        audit.Write(requested.WithOutcome(result.Outcome switch
        {
            ModelTurnOutcome.Succeeded => SecurityAuditOutcome.Succeeded,
            ModelTurnOutcome.Cancelled => SecurityAuditOutcome.Cancelled,
            ModelTurnOutcome.Denied or ModelTurnOutcome.DeniedEgress => SecurityAuditOutcome.Denied,
            ModelTurnOutcome.Unknown => SecurityAuditOutcome.Unknown,
            _ => SecurityAuditOutcome.Failed,
        }));

    private ModelTurnResult Finish(ModelTurnOutcome outcome, ModelTurnReason reason,
        ModelTurnProvenance? provenance = null, LocalModelResponse? response = null)
    {
        if (outcome != ModelTurnOutcome.Succeeded && provenance is not null)
        {
            providerProfileConfiguration?.WithdrawSuggestion(provenance.Request);
            sessionModels?.WithdrawSuggestion(provenance.Request);
        }
        Result(logger, outcome, reason, provenance?.Turn.Value, provenance?.Selection.Provider,
            provenance?.Selection.Model.Value, provenance?.Selection.Revision.Value);
        return new(outcome, reason, provenance, response);
    }

    private static HostOperationOutcome ToActivityOutcome(ModelTurnOutcome outcome) => outcome switch
    {
        ModelTurnOutcome.Succeeded => HostOperationOutcome.Completed,
        ModelTurnOutcome.Cancelled => HostOperationOutcome.Cancelled,
        ModelTurnOutcome.Unknown => HostOperationOutcome.Unknown,
        _ => HostOperationOutcome.Failed,
    };

    private static void Tag(ModelTurnProvenance provenance)
    {
        var activity = HostActivity.RequireCurrent().Activity!;
        activity.SetTag("kora.model.turn.id", provenance.Turn.Value);
        activity.SetTag("kora.provider", provenance.Selection.Provider.ToString());
        activity.SetTag("kora.model.id", provenance.Selection.Model.Value);
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD003",
        Justification = "Observes this host's already-dispatched adapter off the UI context; no synchronous join or UI dependency.")]
    private async Task ObserveLateAsync(Task<ModelProviderReply> pending, DispatchLease released,
        Func<HostActivity> continuation, ModelTurnProvenance provenance)
    {
        using var activity = continuation();
        var outcome = HostOperationOutcome.Cancelled;
        try
        {
            await pending.ConfigureAwait(false);
            LateResponse(logger, provenance.Turn.Value);
        }
        catch (Exception exception)
        {
            if (released.Lane is not null)
            { lock (dispatchGate) { lateFailures.Add(exception); } }
            Fault(logger, exception.GetType().Name);
            outcome = HostOperationOutcome.Unknown;
        }
        finally { ReleaseDispatch(released); }
        activity.Complete(outcome);
    }

    public ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        lock (dispatchGate) { return new(disposal ??= CloseAsync()); }
    }

    private async Task CloseAsync()
    {
        disposed = true;
        List<Exception> failures = [];
        try { await lifetime.CancelAsync().ConfigureAwait(false); }
        catch (Exception exception) { failures.Add(exception); }
        Task outstanding;
        lock (dispatchGate) { outstanding = quiescence?.Task ?? Task.CompletedTask; }
        await outstanding.ConfigureAwait(false);
        try { await resources.WaitForQuiescenceAsync(CancellationToken.None).ConfigureAwait(false); }
        catch (Exception exception) { failures.Add(exception); }
        lock (dispatchGate) { failures.AddRange(lateFailures); }
        if (!IsQuiescent)
        { failures.Add(new InvalidOperationException("The model runtime has not confirmed resource quiescence.")); }
        lock (policyGate) { policies.Clear(); }
        try
        {
            foreach (var adapter in registrations.Select(item => item.Adapter).OfType<IAsyncDisposable>()
                .Distinct<IAsyncDisposable>(ReferenceEqualityComparer.Instance))
            {
                try { await adapter.DisposeAsync().ConfigureAwait(false); }
                catch (Exception exception) { failures.Add(exception); }
            }
        }
        finally
        {
            if (conversationExecution is not null) { conversationExecution.Changed -= resources.PreferenceChanged; }
            lifetime.Dispose();
        }
        if (failures.Count == 1) { throw failures[0]; }
        if (failures.Count != 0) { throw new AggregateException("Model resource closure failed.", failures); }
    }
}
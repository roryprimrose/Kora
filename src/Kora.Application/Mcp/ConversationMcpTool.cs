using Kora.Application.Configuration;
using Kora.Application.Dependencies;
using Kora.Application.Hosting;
using Kora.Core.Auditing;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Mcp;
using Kora.Core.Storage;
using Kora.Core.Tools;

using McpTool = Kora.Core.Mcp.ConversationMcpTool;

namespace Kora.Application.Mcp;

/// <summary>Owns one independently reviewed fresh MCP operation in an ordinary model turn.</summary>
public sealed class ConversationMcpTool(McpServerConfigurationService configuration, IMcpConnectionBroker broker,
    McpReadOnlyPolicy effects, IHostInteractionStore interactions, ISessionWorkspaceStore workspace,
    ISessionWorkspaceAccess access, ISecurityAuditLog audit, TimeProvider time)
{
    private readonly McpServerConfigurationService configuration = configuration;
    private readonly IMcpConnectionBroker broker = broker;
    private readonly McpReadOnlyPolicy effects = effects;
    private readonly IHostInteractionStore interactions = interactions;
    private readonly ISessionWorkspaceStore workspace = workspace;
    private readonly ISessionWorkspaceAccess access = access;
    private readonly ISecurityAuditLog audit = audit;
    private readonly TimeProvider time = time;
    private Func<ConversationMcpReview, HostRevision, Func<bool>, CancellationToken,
        Task<ConversationMcpSourceSelection?>>? selectSource;
    private McpApprovalPresenter? presenter;

    public void BindPresenters(Func<ConversationMcpReview, HostRevision, Func<bool>, CancellationToken,
        Task<ConversationMcpSourceSelection?>> select, McpApprovalPresenter present)
    {
        Volatile.Write(ref selectSource, select ?? throw new ArgumentNullException(nameof(select)));
        Volatile.Write(ref presenter, present ?? throw new ArgumentNullException(nameof(present)));
    }

    internal bool IsAvailable => Volatile.Read(ref selectSource) is not null && Volatile.Read(ref presenter) is not null;

    internal Invocation Bind(ModelTurn turn, Func<bool> current, Func<CancellationToken, Task> validateSource) =>
        new(this, turn, current, validateSource, Volatile.Read(ref selectSource)
            ?? throw new InvalidOperationException("The native MCP source chooser is unavailable."),
            Volatile.Read(ref presenter) ?? throw new InvalidOperationException("The native MCP reviewer is unavailable."));

    internal sealed class Invocation(ConversationMcpTool owner, ModelTurn turn, Func<bool> current,
        Func<CancellationToken, Task> validateSource,
        Func<ConversationMcpReview, HostRevision, Func<bool>, CancellationToken, Task<ConversationMcpSourceSelection?>> select,
        McpApprovalPresenter present) : IConversationAttemptBinding
    {
        private McpInvocation? invocation;
        private ConversationMcpSourceSelection? source;
        private int invoked;
        private bool joined;
        private bool retired;
        private bool Current => !retired && current() && turn.ContextCurrent(owner.time) && (source?.IsCurrent() ?? true);

        internal async ValueTask<CapabilityReply> InvokeAsync(string input, CancellationToken token)
        {
            var target = turn.ConversationTarget;
            if (target is null) { return new(CapabilityOutcome.Denied, "original-mcp-conversation-required"); }
            var parsed = CapabilityInputPolicy.Read(McpTool.Descriptor, input);
            if (parsed.DenialReason is { } reason) { return new(CapabilityOutcome.Denied, reason); }
            if (joined || !Current || Interlocked.Exchange(ref invoked, 1) != 0)
            { return new(CapabilityOutcome.Denied, "fresh-mcp-invocation-retired"); }
            var operation = parsed.McpOperation!;
            var review = new ConversationMcpReview(turn.Provenance, turn.Profile, operation);
            using (turn.BeginHostWait())
            {
                source = await select(review, turn.SessionGeneration, () => Current, token).ConfigureAwait(false);
            }
            if (source is null) { return new(CapabilityOutcome.Denied, "explicit-mcp-source-required"); }
            if (!Current) { return new(CapabilityOutcome.Denied, "fresh-mcp-source-retired"); }
            await validateSource(token).ConfigureAwait(false);
            var descriptor = await owner.configuration.ResolveAsync(source.ServerId,
                source.Account is { } account ? new McpConnectionIdentity(account) : null, token).ConfigureAwait(false);
            if (!Current) { return new(CapabilityOutcome.Denied, "fresh-mcp-source-retired"); }
            invocation = new(owner.configuration, owner.broker, owner.effects, owner.interactions, owner.workspace,
                owner.access, owner.audit, owner.time, turn.Provenance.Request, turn.SessionGeneration,
                source.ServerId, descriptor.Identity, present,
                (_, _, _, _, _, _) => Task.FromResult<string?>(operation.Identity), () => Current,
                validateSource: validateSource, conversationReview: review);
            invocation.BindTurn(turn);
            CapabilityReply result;
            if (operation.Kind == McpCapabilityKind.Tool)
            {
                await invocation.PrepareAsync(token).ConfigureAwait(false);
                result = await invocation.InvokeAsync(turn.Provenance, invocation.ModelTool.Id, operation.Arguments, token)
                    .ConfigureAwait(false);
            }
            else
            {
                await invocation.ReadContentAsync(operation.Kind,
                    (_, _, _, items, _, _) => Task.FromResult(items.SingleOrDefault(item =>
                        item.Kind == operation.Kind && string.Equals(item.Id, operation.Identity, StringComparison.Ordinal))),
                    (_, _, _, _, _, _) => Task.FromResult<string?>(operation.Arguments), token).ConfigureAwait(false);
                await invocation.ConsentContentAsync(turn.Context.UserRequest,
                    target.Metadata?.Name.Value ?? "Unnamed conversation", token).ConfigureAwait(false);
                result = new(CapabilityOutcome.Succeeded, "observed-fresh-mcp-text",
                    Mcp: new(operation.Identity, invocation.Source.SourceRevision, invocation.ContentObservedAt,
                        invocation.Content!.Json, null));
            }
            if (result.Outcome != CapabilityOutcome.Succeeded) { return result; }
            if (!CapabilityReplyWire.IsWithinLimit(result))
            { return new(CapabilityOutcome.Failed, "fresh-mcp-complete-result-exceeds-limit"); }
            return result with { ResourceUse = ConversationResourceResultUse.CreateMcp(turn.Provenance,
                invocation.InvocationId, operation, result) };
        }

        internal async ValueTask<bool> ValidateAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!Current) { return false; }
            if (invocation is not null) { await invocation.ValidateAsync(token).ConfigureAwait(false); }
            return Current;
        }

        public async ValueTask JoinAsync()
        {
            joined = true;
            if (invocation is not null) { await invocation.JoinResourcesAsync().ConfigureAwait(false); }
        }

        public async ValueTask DisposeAsync()
        {
            retired = true;
            if (invocation is not null) { await invocation.DisposeAsync().ConfigureAwait(false); }
        }
    }
}

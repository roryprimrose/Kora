using System.Diagnostics;

using Kora.Application.Configuration;
using Kora.Application.Hosting;
using Kora.Application.Mcp;
using Kora.Core.Authorization;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Mcp;

namespace Kora;

/// <summary>Original-user MCP source selection, without connecting or model-selected identities.</summary>
internal sealed class ConversationMcpPresenter(QuestionWindowController questions,
    McpServerConfigurationService configuration, IMcpConnectionBroker broker,
    Func<HostId<SessionIdentity>, ConversationMcpSourceSelection?> captureSelection,
    Func<ResponseWindow?>? workbench = null)
{
    private ResponseWindow? QuestionOwner => workbench is null ? null : workbench()
        ?? throw new InvalidOperationException("The original session question workbench is unavailable.");
    internal async Task<ConversationMcpSourceSelection?> SelectAsync(ConversationMcpReview review,
        HostRevision generation, Func<bool> current, CancellationToken token)
    {
        var previous = await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
            captureSelection(review.Execution.Request.SessionId));
        if (!current()) { throw new OperationCanceledException("The original MCP source chooser was retired.", token); }
        if (previous is not null && previous.IsCurrent()) { return previous; }
        var servers = configuration.Load().Where(server => server.IsIncluded).ToArray();
        if (servers.Length == 0) { throw new McpUnavailableException(); }
        var serverIndex = await SelectAsync("Choose the exact included MCP server for this operation. No server has been contacted.",
            servers.Select(server => server.Display).ToArray(), review, generation, current, token);
        if (serverIndex is null) { return null; }
        var server = servers[serverIndex.Value];
        McpAccountReference? account = null;
        if (!string.Equals(server.Transport, "stdio", StringComparison.Ordinal))
        {
            var accounts = await broker.ReadServerAccountsAsync(server.Id, token);
            if (!current()) { throw new OperationCanceledException("The original MCP account chooser was retired.", token); }
            if (accounts.Count == 0) { throw new McpUnavailableException(); }
            var accountIndex = await SelectAsync("Choose how to access this server. Kora won't use another account.",
                accounts.Select(choice => choice.DisplayName).ToArray(), review, generation, current, token);
            if (accountIndex is null) { return null; }
            account = accounts[accountIndex.Value].Reference;
        }
        return new(server.Id, account, () => !token.IsCancellationRequested);
    }

    internal async Task<McpApprovalPresentation> PresentAsync(HostOperationProposal proposal, HostRevision generation,
        McpReview review, Func<bool> current, CancellationToken token)
    {
        var result = await questions.AskConversationAsync(QuestionOwner, proposal.Request, generation,
            new("Exact MCP approval", QuestionKind.SingleChoice, [new("once", "Approve once")]),
            proposal.ExpiresAt, current, token, webProposal: proposal, mcpReview: review);
        return new(result.Presented, result.Completed);
    }

    private async Task<int?> SelectAsync(string heading, string[] labels, ConversationMcpReview review,
        HostRevision generation, Func<bool> current, CancellationToken token)
    {
        const int pageSize = 30;
        var offset = 0;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            var options = labels.Skip(offset).Take(pageSize).Select((label, index) =>
                new QuestionOption("item-" + index.ToString(System.Globalization.CultureInfo.InvariantCulture), label)).ToList();
            if (offset > 0) { options.Add(new("previous", "Previous page")); }
            if (offset + pageSize < labels.Length) { options.Add(new("next", "Next page")); }
            var original = review.Execution.Request;
            var request = new HostRequest(original.RequestId, original.SessionId, original.TaskId, original.Origin, new(Guid.NewGuid()));
            var parent = HostActivity.RequireCurrent();
            using var activity = HostActivity.BeginRoot(request, HostActivityLayer.Desktop, HostOperation.Tool,
                [new ActivityLink(parent.Activity!.Context)]);
            var result = await questions.AskConversationAsync(QuestionOwner, request, generation,
                new(heading + review.NativeText, QuestionKind.SingleChoice, options, sourceId: "mcp-source-selection"),
                HostInteractionLifetime.UntilAnswered, current, token);
            if (!current()) { throw new OperationCanceledException("The exact MCP source choice was retired.", token); }
            activity.Complete(result.Completed?.Outcome == HostInteractionOutcome.Answered
                ? HostOperationOutcome.Completed
                : result.Completed?.Outcome == HostInteractionOutcome.Cancelled ? HostOperationOutcome.Cancelled : HostOperationOutcome.Failed);
            if (result.Completed is not { Outcome: HostInteractionOutcome.Answered, Question.Draft.Choices.Length: 1 })
            { return null; }
            var answer = result.Completed.Question.Draft.Choices[0];
            if (string.Equals(answer, "previous", StringComparison.Ordinal)) { offset -= pageSize; continue; }
            if (string.Equals(answer, "next", StringComparison.Ordinal)) { offset += pageSize; continue; }
            var selected = options.FindIndex(option => string.Equals(option.Id, answer, StringComparison.Ordinal));
            if (selected < 0 || selected >= Math.Min(pageSize, labels.Length - offset))
            { throw new InvalidOperationException("The reply does not identify an exact presented MCP source."); }
            return offset + selected;
        }
    }
}

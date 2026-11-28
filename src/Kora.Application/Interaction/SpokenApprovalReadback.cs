using Kora.Application.Mcp;
using Kora.Core.Interaction;
using Kora.Core.Network;

namespace Kora.Application.Interaction;

/// <summary>Exact host-owned presentation data, never model context, diagnostics or audit content.</summary>
public sealed class SpokenApprovalReadback
{
    private readonly HostQuestionRecord expectedQuestion;

    private SpokenApprovalReadback(HostQuestionRecord question, string text)
    {
        expectedQuestion = question;
        Text = text;
    }

    public string Text { get; }

    public bool Matches(HostQuestionRecord current) => HostAuthorizationService.MatchesReplyTarget(expectedQuestion, current);

    public static SpokenApprovalReadback ForWebPage(HostQuestionRecord question, Uri address)
    {
        if (!HostAuthorizationService.SupportsSpokenReply(question) || question.Spec.SourceId is not "local-web-page"
            || !WebPageAccessBinding.Matches(question.Proposal!, address))
        { throw new InvalidOperationException("The spoken page readback is not bound to the exact approval card."); }
        return new(question, question.Spec.Text + "\nExact URL: " + address.AbsoluteUri + "\nHost: " + address.IdnHost);
    }

    public static SpokenApprovalReadback? ForMcpToolCall(HostQuestionRecord question, McpReview review)
    {
        if (!review.IsSpokenToolCall)
        { return null; }
        if (!HostAuthorizationService.SupportsSpokenReply(question)
            || !string.Equals(question.Spec.SourceId, review.Identity.Stdio is null ? "mcp-https-read-only" : "mcp-stdio-read-only",
                StringComparison.Ordinal)
            || !review.IsBoundTo(question.Proposal!))
        { throw new InvalidOperationException("The spoken MCP readback is not bound to the exact approval card."); }
        return new(question, question.Spec.Text + "\nServer: " + (review.Source?.ServerName ?? review.Identity.NativeDestination)
            + "\nDestination: " + review.Identity.NativeDestination + "\nTool: " + review.ToolName);
    }

    public override string ToString() => nameof(SpokenApprovalReadback);
}

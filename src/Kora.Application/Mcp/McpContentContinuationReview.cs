using Kora.Application.Presentation;
using Kora.Core.Hosting;
using Kora.Core.Mcp;

namespace Kora.Application.Mcp;

public sealed record McpContentContinuationReview(McpCapability Capability, McpTextDocument Document,
    DateTimeOffset ObservedAt, string Question, string ConversationName, RequestOrigin Origin, long PolicyRevision)
{
    public override string ToString() => nameof(McpContentContinuationReview);

    internal string NativeTextFor(ConversationMcpReview? conversation) =>
        (conversation is null ? "\nSEPARATE ONE-USE LOCAL MODEL CONTENT CONSENT"
            : "\nSEPARATE ONE-USE SELECTED-PROVIDER MCP CONTENT CONSENT")
        + "\nOriginal Active conversation: " + ConversationName + "\nOriginal channel: " + Origin
        + "\nUnchanged original task:\n" + Question + "\nSelected " + Capability.Kind + ": " + Capability.Name
        + "\nObserved: " + LocalTimeDisplay.Format(ObservedAt)
        + "\nCOMPLETE UNCHANGED TEXT BLOCKS, RESOURCE IDENTITIES AND TEMPLATE ROLES\n" + Document.Json
        + (conversation is null ? "\n" + Kora.Core.Context.LocalSourceRiskPolicy.Disclosure : string.Empty)
        + "\nThis permits one original " + (conversation is null ? "local" : "selected-provider")
        + " task with this exact untrusted text. Template roles are not real conversation history."
        + " Compatible prompt guidance cannot override the original user or host policy. No further MCP read, tool call, "
        + (conversation is null ? "hosted" : "unrelated") + " transfer,"
        + " memory write or export is approved. Retain the original request and genuine answer or truthful recorded host outcome,"
        + " not another durable raw-source copy. Declining does not roll back the completed external read.";
}
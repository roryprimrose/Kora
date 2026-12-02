using Kora.Core.Dependencies;
using Kora.Core.Mcp;
using Kora.Core.Providers;

namespace Kora.Application.Mcp;

/// <summary>Native-only original operation and exact selected-provider result-use scope.</summary>
public sealed record ConversationMcpReview(ModelTurnProvenance Execution, ProviderProfileTuple? Profile,
    ConversationMcpOperation Operation)
{
    public const string Purpose = "fresh-selected-provider-mcp-turn-only-v1";

    public string NativeText => "\nFRESH ORIGINAL-TURN MCP OPERATION"
        + "\nPrimitive: " + Operation.Kind + "\nExact identity: " + Operation.Identity
        + "\nProposed arguments:\n" + Operation.Arguments
        + "\nResult use: the original Settings-selected " + Execution.Selection.Provider + " turn only."
        + "\nComplete fresh results may be disclosed to that selected provider after the existing MCP source-use gates."
        + " Old local-only results are not included. Prompt roles remain inert template data; compatible guidance"
        + " cannot change the original task or authorize another operation. No raw-result retention or reusable authority.";

    public override string ToString() => nameof(ConversationMcpReview);
}

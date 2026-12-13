using System.Collections.Immutable;

namespace Kora.Core.Dependencies;

public sealed class ModelToolContext
{
    internal ModelToolContext(ModelTurnProvenance provenance, string systemPolicy, string userRequest,
        ImmutableArray<ModelContextEvidence> evidence, ModelToolMode toolMode, ImmutableArray<byte> wire,
        ModelTurnConstraints? constraints = null, Mcp.McpModelTool? mcpTool = null, Network.LocalWebPageScope? webPages = null,
        ModelOutputFormat outputFormat = ModelOutputFormat.Text)
    {
        Provenance = provenance;
        SystemPolicy = systemPolicy;
        UserRequest = userRequest;
        Evidence = evidence;
        ToolMode = toolMode;
        Wire = wire;
        Constraints = constraints;
        McpTool = mcpTool;
        WebPages = webPages;
        OutputFormat = outputFormat;
    }

    internal ModelTurnProvenance Provenance { get; }
    internal Providers.ProviderProfileTuple? AdmittedProfile { get; init; }
    internal Providers.ProviderModelBinding? AdmittedModelBinding { get; init; }
    internal Func<CancellationToken, ValueTask<bool>>? CapturedAdmissionCurrent { get; init; }
    public string SystemPolicy { get; }
    public string UserRequest { get; }
    public ImmutableArray<ModelContextEvidence> Evidence { get; }
    public ModelToolMode ToolMode { get; }
    public ModelTurnConstraints? Constraints { get; }
    public IReadOnlyList<Kora.Core.Tools.CapabilityDescriptor> Tools =>
        Constraints?.GetTools(ToolMode) ?? ModelToolProtocol.GetTools(ToolMode);
    public Mcp.McpModelTool? McpTool { get; }
    public Network.LocalWebPageScope? WebPages { get; }
    public ModelOutputFormat OutputFormat { get; }
    public string? SessionTitleNonce { get; internal init; }
    public ImmutableArray<byte> Wire { get; }
}

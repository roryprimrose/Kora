using Kora.Application.Context;
using Kora.Application.Interaction;
using Kora.Application.Screen;
using Kora.Core.Artifacts;
using Kora.Core.Authorization;
using Kora.Core.Customizations;
using Kora.Core.Network;
using Kora.Core.Scripts;
using Kora.Core.Tools;
using Kora.Definitions.Skills;

namespace Kora;

internal abstract record PermissionComponent(string Action)
{
    internal sealed record Script() : PermissionComponent("View script");
    internal sealed record Skill() : PermissionComponent("View skill");
    internal sealed record Server() : PermissionComponent("View MCP server configuration");
    internal sealed record Tool(string Description, string? ToolId = null) : PermissionComponent("View tool");

    internal sealed record Link(string? SkillId = null, string? ServerId = null, string? ToolId = null,
        CustomizationScope? Scope = null)
    {
        internal static Link? From(CustomizationSource source) => source switch
        {
            { Kind: CustomizationKind.Skill, Scope: CustomizationScope.BuiltIn } => new(SkillId: source.Id),
            { Kind: CustomizationKind.McpServer, Scope: CustomizationScope.User or CustomizationScope.Kora }
                when Path.IsPathFullyQualified(source.Location) =>
                new(ServerId: ArtifactUseIdentity.McpServerId(source.Location, source.Name), Scope: source.Scope),
            _ => null,
        };

        internal bool Matches(string? skillId, string? serverId, string? toolId, CustomizationScope? scope) =>
            SkillId is not null ? string.Equals(SkillId, skillId, StringComparison.Ordinal)
            : ServerId is not null && string.Equals(ServerId, serverId, StringComparison.Ordinal)
                && (Scope is null || Scope == scope)
                && (ToolId is null || string.Equals(ToolId, toolId, StringComparison.Ordinal));
    }

    internal static PermissionComponent? For(PermissionGrantRow row)
    {
        if (row.Grant is not ExactOperationPermissionGrant exact) { return null; }
        var proposal = exact.Inspection.Grant.ApprovedProposal;
        if (SavedScriptInspection.IsModelReview(proposal)) { return new Script(); }
        var binding = proposal.Binding;
        if (binding.SourcePartition is "bundled") { return new Skill(); }
        if (binding is { SourcePartition: "mcp", Target: { Kind: PermissionGrantArtifactKind.McpServer,
                Scope: CustomizationScope.User or CustomizationScope.Kora } }
            && (binding.ActionId is "mcp.read-only" || binding.ActionId.StartsWith("mcp.process.", StringComparison.Ordinal)))
        { return new Server(); }
        if (binding is not { SourcePartition: "builtin", Target: { Kind: PermissionGrantArtifactKind.Tool,
            Scope: CustomizationScope.BuiltIn } }) { return null; }
        return binding.SkillId switch
        {
            "screen" when ScreenToolPermissionPolicy.TryDescribe(binding, out var id, out var provider) =>
                new Tool(ScreenTools.Description(id) + " Destination: " + provider + ".", id),
            "clipboard" when binding == ClipboardPermissionSourceUsePolicy.CreateReadBinding() =>
                new Tool("Read the current plain text on the clipboard for a local preview."),
            "clipboard" when binding == ClipboardPermissionSourceUsePolicy.CreateBinding() =>
                new Tool("Explain a clipboard snapshot using the on-device model."),
            "conversation-metadata" when binding.ActionId is SessionMetadataTool.Id =>
                new Tool("Read information about a conversation without reading its messages.", SessionMetadataTool.Id),
            "local-web-page" or "conversation-web-page" when binding.ActionId is WebPageAccessBinding.ActionId =>
                new Tool("Read the approved web page. This doesn't grant access to other pages at the same website.", WebPageCapability.Id),
            _ => null,
        };
    }

    internal static Kora.Core.Skills.SkillPackageSnapshot? MatchingSkill(ExactOperationBinding binding) =>
        EmbeddedSkillCatalogue.Load().Packages.SingleOrDefault(package => package.HasSameDeclaredContent(binding)
            && string.Equals(package.ScriptSetDigest, binding.TrackedContentDigest, StringComparison.Ordinal));
}

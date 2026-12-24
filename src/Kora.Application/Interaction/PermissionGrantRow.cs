using System.Collections.Frozen;
using System.Collections.Immutable;

using Kora.Core.Authorization;
using Kora.Core.Authorization.FileAccess;
using Kora.Core.Network;

namespace Kora.Application.Interaction;

public sealed record PermissionGrantRow(PermissionGrantRecord Grant, string ScopeHeading)
{
    public bool HasScopeHeading => ScopeHeading.Length != 0;
    public bool HasDetails => Grant is ExactOperationPermissionGrant;
    public string Name => Grant is ExactOperationPermissionGrant exact
        ? exact.Target?.Label ?? RecordedTarget(exact.Inspection.Grant.ApprovedProposal.Binding) : Grant.Name;

    private static string RecordedTarget(ExactOperationBinding binding) => (binding.SourcePartition, binding.ActionId) switch
    {
        ("bundled", "session.lock") => "Lock this computer",
        ("bundled", "computer.shutdown") => "Shut down this computer",
        ("bundled", "computer.restart") => "Restart this computer",
        ("builtin", "clipboard.read") => "Read text from the clipboard",
        ("builtin", "clipboard.explain-local") => "Explain clipboard text on this device",
        ("builtin", "screen.capture") => "Capture the screen",
        ("builtin", "screen.list-monitors") => "List displays",
        ("builtin", "system.list-applications") => "List open applications",
        ("builtin", "system.list-processes") => "List running processes",
        ("builtin", "system.list-services") => "List Windows services",
        ("builtin", "sessions.get") => "Read conversation information",
        _ => "Recorded target unavailable",
    };
    internal const string AllTypes = "All types";
    private const string Scripts = "Scripts";
    private const string OtherActions = "Other actions";

    internal static ImmutableArray<PermissionTypeChoice> CreateTypeChoices() =>
    [
        new(AllTypes),
        new(CategoryName(PermissionGrantArtifactKind.FileAccess)),
        new(CategoryName(PermissionGrantArtifactKind.Uri)),
        new(CategoryName(PermissionGrantArtifactKind.Skill)),
        new(Scripts),
        new(CategoryName(PermissionGrantArtifactKind.Program)),
        new(CategoryName(PermissionGrantArtifactKind.Tool)),
        new(CategoryName(PermissionGrantArtifactKind.McpServer)),
        new(CategoryName(PermissionGrantArtifactKind.Agent)),
        new(CategoryName(PermissionGrantArtifactKind.Instruction)),
        new(CategoryName(PermissionGrantArtifactKind.Prompt)),
        new(OtherActions),
    ];

    // PermissionGrantTarget admits only defined kinds, so every recorded kind has a section.
    private static readonly FrozenDictionary<PermissionGrantArtifactKind, string> CategoryNames =
        new Dictionary<PermissionGrantArtifactKind, string>
        {
            [PermissionGrantArtifactKind.Tool] = "Tools",
            [PermissionGrantArtifactKind.Skill] = "Skills",
            [PermissionGrantArtifactKind.Instruction] = "Instructions",
            [PermissionGrantArtifactKind.Agent] = "Agents",
            [PermissionGrantArtifactKind.McpServer] = "MCP servers",
            [PermissionGrantArtifactKind.Prompt] = "Prompts",
            [PermissionGrantArtifactKind.Uri] = "Websites",
            [PermissionGrantArtifactKind.FileAccess] = "File access",
            [PermissionGrantArtifactKind.Program] = "Programs",
        }.ToFrozenDictionary();

    private static string CategoryName(PermissionGrantArtifactKind kind) => CategoryNames[kind];

    public string Category => Grant switch
    {
        ExactOperationPermissionGrant { Summary: "script.run" } => Scripts,
        ExactOperationPermissionGrant { Summary: "script.program" } => CategoryName(PermissionGrantArtifactKind.Program),
        ExactOperationPermissionGrant { Summary: WebPageAccessBinding.ActionId or "script.web" } => CategoryName(PermissionGrantArtifactKind.Uri),
        ExactOperationPermissionGrant { Inspection.Grant.ApprovedProposal.Binding.SourcePartition: "bundled" } => CategoryName(PermissionGrantArtifactKind.Skill),
        _ => Grant.Target is { } target ? CategoryName(target.Kind) : OtherActions,
    };
    public string Effect => Grant switch
    {
        UriPermissionGrant => "Matches this address only. Reading a page needs separate permission.",
        FileAccessPermissionGrant file => file.Rule.Scope.Coverage == FileAccessCoverage.Exact
            ? "This item only" : "This folder and its contents",
        ExactOperationPermissionGrant { Inspection.Grant: var exact } => exact.Status switch
        {
            OperationGrantStatus.Revoked => "Removed",
            OperationGrantStatus.Consumed => "Used",
            _ => exact.Scope == OperationGrantScope.Never ? "Never allow" : "Allow · " + Limits,
        },
        _ => Grant.Detail,
    };

    internal bool Matches(string[] terms, string scope) =>
        terms.All(term => Name.Contains(term, StringComparison.OrdinalIgnoreCase)
            || Kind.Contains(term, StringComparison.OrdinalIgnoreCase)
            || Effect.Contains(term, StringComparison.OrdinalIgnoreCase)
            || Category.Contains(term, StringComparison.OrdinalIgnoreCase)
            || scope.Contains(term, StringComparison.OrdinalIgnoreCase));

    public string Kind => Grant switch
    {
        UriPermissionGrant => "Website rule",
        FileAccessPermissionGrant file => file.Summary,
        ExactOperationPermissionGrant { Summary: WebPageAccessBinding.ActionId } => "Read a web page",
        ExactOperationPermissionGrant { Summary: "script.run" } => "Run a script",
        ExactOperationPermissionGrant { Summary: "script.program" } => "Let a script use a program",
        ExactOperationPermissionGrant { Summary: "script.web" } => "Let a script use a website",
        ExactOperationPermissionGrant { Inspection.Grant.ApprovedProposal.Binding.SourcePartition: "bundled" } => "Built-in skill",
        _ => Grant.Target is null ? "Action permission" : Grant.ArtifactType + " permission",
    };
    public bool CanReviewRemoval => Grant is not ExactOperationPermissionGrant exact
        || exact.Inspection.Grant.Status == OperationGrantStatus.Active;
    public string Limits => Grant switch
    {
        UriPermissionGrant => "Address match only. Reading a page needs separate permission.",
        ExactOperationPermissionGrant { Summary: WebPageAccessBinding.ActionId } page =>
            Describe(page.Inspection.Grant) + ". Only the originally approved address.",
        ExactOperationPermissionGrant exact => Describe(exact.Inspection.Grant),
        _ => Grant.Detail,
    };

    internal static string Describe(OperationGrant grant)
    {
        var scope = grant.Scope switch
        {
            OperationGrantScope.Perpetual => "Always",
            OperationGrantScope.Session => "This conversation",
            OperationGrantScope.Once => "One use",
            _ => "Never",
        };
        return grant.Status == OperationGrantStatus.Active ? scope : scope + " · " + grant.Status;
    }
}

using Kora.Core.Artifacts;
using Kora.Core.Configuration;
using Kora.Core.Dependencies;

namespace Kora.Windows.Artifacts;

public sealed class WindowsDiskArtifactDiscovery
{
    private const int MaximumFiles = 128;
    private readonly IReadOnlyList<ArtifactRoot> roots;
    private readonly WindowsOwnedInstructionStore? ownedInstructions;
    private readonly WindowsOwnedInstructionStore? ownedPrompts;
    private readonly IApplicationDataPaths? dataPaths;
    private readonly string? roaming;

    public WindowsDiskArtifactDiscovery(
        IApplicationDataPaths paths,
        ArtifactDirectorySettings? additionalDirectories = null,
        WindowsOwnedInstructionStore? ownedInstructions = null,
        string? profileRoamingRoot = null,
        WindowsOwnedInstructionStore? ownedPrompts = null)
        : this(CreateRoots(
            paths,
            additionalDirectories ?? ArtifactDirectorySettings.Empty,
            profileRoamingRoot ?? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            // A supplied profile root also stands in for the user profile, so an isolated root never reads the real one.
            profileRoamingRoot ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)))
    {
        dataPaths = paths;
        roaming = profileRoamingRoot ?? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        this.ownedInstructions = ownedInstructions ?? new WindowsOwnedInstructionStore(paths);
        this.ownedPrompts = ownedPrompts ?? new WindowsOwnedInstructionStore(paths, ArtifactKind.Prompt);
    }

    internal WindowsDiskArtifactDiscovery(
        IApplicationDataPaths paths,
        ArtifactDirectorySettings additionalDirectories,
        string profileRoamingRoot,
        WindowsOwnedInstructionStore? ownedInstructions = null,
        string? userProfileRoot = null)
        : this(CreateRoots(paths, additionalDirectories, profileRoamingRoot, userProfileRoot ?? profileRoamingRoot))
    {
        dataPaths = paths;
        roaming = profileRoamingRoot;
        this.ownedInstructions = ownedInstructions;
    }

    internal WindowsDiskArtifactDiscovery(IReadOnlyList<ArtifactRoot> roots) =>
        this.roots = roots ?? throw new ArgumentNullException(nameof(roots));

    /// <summary>Files from the last <see cref="Load"/> that Kora can't use, such as unsupported frontmatter.</summary>
    public int SkippedFiles { get; private set; }

    public IReadOnlyList<string> RootPaths =>
        roots.Select(root => root.Path).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    public IReadOnlyList<ArtifactWatchRoot> WatchRoots =>
        roots.GroupBy(root => root.Path, StringComparer.OrdinalIgnoreCase)
            .Select(group => new ArtifactWatchRoot(
                group.Key,
                group.Select(root => root.Pattern).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
                group.Max(root => root.MaximumDepth),
                group.Any(root => root.Kind == ArtifactKind.Skill)))
            .ToArray();

    public IReadOnlyList<ArtifactDefinition> Load()
    {
        var files = new List<(ArtifactRoot Root, string Path)>();
        var managed = new List<ArtifactDefinition>();
        foreach (var root in roots)
        {
            var owned = root.Source is "kora-profile" ? root.Kind switch
            {
                ArtifactKind.Instruction => ownedInstructions,
                ArtifactKind.Prompt => ownedPrompts,
                _ => null,
            } : null;
            if (owned is not null)
            {
                foreach (var name in owned.ListVerified(CancellationToken.None))
                {
                    var snapshot = owned.ReadVerified(name, CancellationToken.None)
                        ?? throw new IOException("A discovered owned definition disappeared.");
                    managed.Add(snapshot.Document.Definition with
                    {
                        OwnedInstructionRevision = snapshot.Revision,
                        UseControlId = ArtifactUseIdentity.File(Path.Combine(root.Path, snapshot.CanonicalFileName)),
                    });
                }
                continue;
            }
            if (!Directory.Exists(root.Path)) { continue; }
            Discover(root, root.Path, 0, files);
        }
        if (files.Count > MaximumFiles)
        {
            throw new InvalidDataException($"Artifact discovery exceeds the {MaximumFiles}-file limit.");
        }
        // One unsupported file isn't used, but it doesn't withhold the other definitions or stop Kora starting.
        var skipped = 0;
        var parsed = new List<ArtifactDefinition>();
        foreach (var (root, path) in files)
        {
            try
            {
                if (Parse(root, path) is { } definition) { parsed.Add(definition); }
            }
            catch (Exception exception) when (root.Source is not "kora-profile"
                && exception is InvalidDataException or IOException or UnauthorizedAccessException) { skipped++; }
        }
        SkippedFiles = skipped;
        return [.. managed, .. parsed];
    }

    public string ResolveAgentPath(ArtifactDefinition selected, CancellationToken token)
    {
        if (selected.Kind != ArtifactKind.Agent || selected.UseControlId is null)
        { throw new InvalidOperationException("Select one registered file-backed agent."); }
        var files = new List<(ArtifactRoot Root, string Path)>();
        foreach (var root in roots.Where(root => root.Kind == ArtifactKind.Agent))
        {
            token.ThrowIfCancellationRequested();
            if (Directory.Exists(root.Path)) { Discover(root, root.Path, 0, files); }
            if (files.Count > MaximumFiles)
            { throw new InvalidDataException("Agent source lookup exceeds the existing bounded inventory."); }
        }
        var matches = files.Select(item => Path.GetFullPath(item.Path)).Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(path => string.Equals(ArtifactUseIdentity.File(path), selected.UseControlId, StringComparison.Ordinal)).ToArray();
        token.ThrowIfCancellationRequested();
        return matches.Length == 1 ? matches[0]
            : throw new InvalidOperationException("The registered agent's exact source is missing or ambiguous.");
    }

    private static ArtifactRoot[] CreateRoots(
        IApplicationDataPaths paths,
        ArtifactDirectorySettings additionalDirectories,
        string profileRoamingRoot,
        string userProfileRoot)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(additionalDirectories);
        ArgumentException.ThrowIfNullOrWhiteSpace(profileRoamingRoot);
        List<ArtifactRoot> discoveredRoots =
        [
            new(Path.Combine(paths.RoamingRoot, "Skills"), ArtifactKind.Skill, "kora-profile", "SKILL.md", DefinitionFolders.MaximumDepth),
            new(Path.Combine(paths.RoamingRoot, "Instructions"), ArtifactKind.Instruction, "kora-profile", "*.instructions.md", DefinitionFolders.MaximumDepth),
            new(Path.Combine(paths.RoamingRoot, "Prompts"), ArtifactKind.Prompt, "kora-profile", "*.prompt.md", DefinitionFolders.MaximumDepth),
            new(Path.Combine(paths.RoamingRoot, "Agents"), ArtifactKind.Agent, "kora-profile", "*.agent.md", DefinitionFolders.MaximumDepth),
            new(Path.Combine(userProfileRoot, ".copilot", "skills"),
                ArtifactKind.Skill, "copilot-profile", "SKILL.md", DefinitionFolders.MaximumDepth),
            new(Path.Combine(userProfileRoot, ".agents", "skills"),
                ArtifactKind.Skill, "agents-profile", "SKILL.md", DefinitionFolders.MaximumDepth),
            new(Path.Combine(profileRoamingRoot, "Code", "User", "prompts"), ArtifactKind.Prompt, "vscode-profile", "*.prompt.md", DefinitionFolders.MaximumDepth),
            new(Path.Combine(profileRoamingRoot, "Code", "User", "prompts"), ArtifactKind.Instruction, "vscode-profile", "*.instructions.md", DefinitionFolders.MaximumDepth),
            new(Path.Combine(profileRoamingRoot, "Code", "User", "prompts"), ArtifactKind.Agent, "vscode-profile", "*.agent.md", DefinitionFolders.MaximumDepth),
            new(Path.Combine(profileRoamingRoot, "Code", "User", "profiles"), ArtifactKind.Prompt, "vscode-profile", "*.prompt.md", 2),
            new(Path.Combine(profileRoamingRoot, "Code", "User", "profiles"), ArtifactKind.Instruction, "vscode-profile", "*.instructions.md", 2),
            new(Path.Combine(profileRoamingRoot, "Code", "User", "profiles"), ArtifactKind.Agent, "vscode-profile", "*.agent.md", 2),
            new(Path.Combine(profileRoamingRoot, "Code - Insiders", "User", "prompts"), ArtifactKind.Prompt, "vscode-insiders-profile", "*.prompt.md", DefinitionFolders.MaximumDepth),
            new(Path.Combine(profileRoamingRoot, "Code - Insiders", "User", "prompts"), ArtifactKind.Instruction, "vscode-insiders-profile", "*.instructions.md", DefinitionFolders.MaximumDepth),
            new(Path.Combine(profileRoamingRoot, "Code - Insiders", "User", "prompts"), ArtifactKind.Agent, "vscode-insiders-profile", "*.agent.md", DefinitionFolders.MaximumDepth),
            new(Path.Combine(profileRoamingRoot, "Code - Insiders", "User", "profiles"), ArtifactKind.Prompt, "vscode-insiders-profile", "*.prompt.md", 2),
            new(Path.Combine(profileRoamingRoot, "Code - Insiders", "User", "profiles"), ArtifactKind.Instruction, "vscode-insiders-profile", "*.instructions.md", 2),
            new(Path.Combine(profileRoamingRoot, "Code - Insiders", "User", "profiles"), ArtifactKind.Agent, "vscode-insiders-profile", "*.agent.md", 2),
        ];
        if (!additionalDirectories.UseDefaultDirectories)
        {
            discoveredRoots.RemoveAll(root => root.Source is not "kora-profile" && !additionalDirectories.GetDirectories(root.Kind)
                .Contains(root.Path, StringComparer.OrdinalIgnoreCase));
        }
        discoveredRoots.AddRange(CreateAdditionalRoots(additionalDirectories)
            .Where(root => !DefinitionFolders.IsKoraData(root.Path, paths, profileRoamingRoot)));
        return discoveredRoots
            .GroupBy(root => $"{root.Kind}\0{root.Path}", StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .ToArray();
    }

    private static IEnumerable<ArtifactRoot> CreateAdditionalRoots(ArtifactDirectorySettings settings)
    {
        foreach (var kind in Enum.GetValues<ArtifactKind>())
        {
            var pattern = kind switch
            {
                ArtifactKind.Skill => "SKILL.md",
                ArtifactKind.Instruction => "*.instructions.md",
                ArtifactKind.Prompt => "*.prompt.md",
                ArtifactKind.Agent => "*.agent.md",
                _ => throw new InvalidDataException("The artifact directory kind is invalid."),
            };
            foreach (var directory in settings.GetDirectories(kind))
            {
                yield return new(directory, kind, "additional", pattern, DefinitionFolders.MaximumDepth);
            }
        }
    }

    private void Discover(
        ArtifactRoot root,
        string directory,
        int depth,
        List<(ArtifactRoot Root, string Path)> files)
    {
        if (DefinitionFolders.Real(directory) is not { } real
            || root.Source is not "kora-profile" && dataPaths is not null
            && DefinitionFolders.IsKoraData(real, dataPaths, roaming!))
        {
            return;
        }
        try
        {
            var found = Directory.EnumerateFiles(real, root.Pattern, SearchOption.TopDirectoryOnly)
                .Where(path => !IsReparsePoint(path)).ToArray();
            files.AddRange(found.Where(path => !files.Any(item => string.Equals(item.Path, path, StringComparison.OrdinalIgnoreCase)))
                .Select(path => (root, path)));
            // A skill package's sub-folders hold its resources, not further skills.
            if (depth >= root.MaximumDepth || root.Kind == ArtifactKind.Skill && found.Length != 0) { return; }
            foreach (var child in Directory.EnumerateDirectories(real))
            {
                if (DefinitionFolders.IsSkipped(child)) { continue; }
                Discover(root, child, depth + 1, files);
                if (files.Count > MaximumFiles) { return; }
            }
        }
        catch (Exception exception) when (root.Source is not "kora-profile"
            && exception is IOException or UnauthorizedAccessException)
        { return; }
    }

    private ArtifactDefinition? Parse(ArtifactRoot root, string path)
    {
        if (root.Kind == ArtifactKind.Instruction && root.Source is "kora-profile" && ownedInstructions is not null)
        {
            var name = RemoveArtifactSuffix(Path.GetFileName(path), root.Kind);
            var snapshot = ownedInstructions.ReadVerified(name, CancellationToken.None)
                ?? throw new IOException("A discovered owned instruction disappeared.");
            return snapshot.Document.Definition with { OwnedInstructionRevision = snapshot.Revision };
        }
        var info = new FileInfo(path);
        if (info.Length is 0 or > ArtifactDefinition.MaximumContentLength)
        {
            throw new InvalidDataException($"Artifact file '{path}' is empty or exceeds the byte limit.");
        }
        var bytes = File.ReadAllBytes(path);
        var fileCommand = root.Kind == ArtifactKind.Skill
            ? new DirectoryInfo(Path.GetDirectoryName(path)!).Name
            : RemoveArtifactSuffix(Path.GetFileName(path), root.Kind);
        var definition = ArtifactFileDocument.ParseInvocable(bytes, root.Kind, root.Source, fileCommand)?.Definition;
        return definition is null ? null : definition with { UseControlId = ArtifactUseIdentity.File(path) };
    }

    private static string RemoveArtifactSuffix(string fileName, ArtifactKind kind)
    {
        var suffix = kind switch
        {
            ArtifactKind.Prompt => ".prompt.md",
            ArtifactKind.Instruction => ".instructions.md",
            ArtifactKind.Agent => ".agent.md",
            _ => string.Empty,
        };
        return fileName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)
            ? fileName[..^suffix.Length]
            : fileName;
    }

    private static bool IsReparsePoint(string path) =>
        (File.GetAttributes(path) & FileAttributes.ReparsePoint) == FileAttributes.ReparsePoint;

    internal sealed record ArtifactRoot(
        string Path,
        ArtifactKind Kind,
        string Source,
        string Pattern,
        int MaximumDepth);

    public sealed record ArtifactWatchRoot(
        string Path,
        IReadOnlyList<string> Patterns,
        int MaximumDepth,
        bool WatchAllFiles);
}

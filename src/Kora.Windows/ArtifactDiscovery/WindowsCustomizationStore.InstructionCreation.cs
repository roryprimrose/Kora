using Kora.Core.Artifacts;
using Kora.Core.Customizations;
using Kora.Windows.Coordination;

namespace Kora.Windows.Artifacts;

public sealed partial class WindowsCustomizationStore : IUserInstructionCreation
{
    private bool IsUserInstructionDirectory(string directory) =>
        Path.IsPathFullyQualified(directory)
            && string.Equals(Path.GetFullPath(directory), directory, StringComparison.Ordinal)
            && !DefinitionFolders.IsKoraData(directory, paths, profileRoaming);

    private IEnumerable<Root> UserInstructionRoots() => Roots().Where(root =>
        root is { Scope: CustomizationScope.User, Kind: CustomizationKind.Instruction }
        && IsUserInstructionDirectory(root.Path));

    public Task<IReadOnlyList<InstructionDestination>> ListInstructionDestinations(CancellationToken token) =>
        Task.Run<IReadOnlyList<InstructionDestination>>(() =>
        {
            lock (gate)
            {
                var destinations = new List<InstructionDestination>();
                foreach (var root in UserInstructionRoots().Distinct())
                {
                    token.ThrowIfCancellationRequested();
                    if (!Directory.Exists(root.Path)) { continue; }
                    try
                    {
                        using var parent = WindowsOwnedDefinitionFileAccess.PinDefinitionDirectory(root.Path, false, token);
                        if (string.Equals(CoordinationNative.CanonicalPath(parent.Handle), root.Path, StringComparison.Ordinal))
                        { destinations.Add(new(root.Path, parent.BindingIdentity)); }
                    }
                    // The picker only offers eligible folders; a refused location must not hide the others.
                    catch (Exception exception) when (exception is InvalidDataException or IOException or UnauthorizedAccessException)
                    { continue; }
                }
                return destinations;
            }
        }, token);

    public Task<CustomizationSource> CreateInstruction(InstructionDestination destination, string name, CancellationToken token) =>
        Task.Run(() =>
        {
            lock (gate)
            {
                OwnedInstructionNames.WriteName(name);
                var root = UserInstructionRoots().FirstOrDefault(item => string.Equals(item.Path, destination.Path, StringComparison.Ordinal))
                    ?? throw new InvalidOperationException("The chosen User instruction folder is no longer configured.");
                var path = Path.Combine(root.Path, CustomizationLayout.PrimaryFile(root.Kind, name));
                var target = MakeTarget(root, path, name) with { InstructionCreationBinding = destination.Binding };
                RequireNewInstruction(target, token);
                targets[target.Source.Id] = target;
                return target.Source;
            }
        }, token);

    public Task RequireInstructionDestination(CustomizationSource source, CancellationToken token) => Task.Run(() =>
    {
        lock (gate)
        {
            var target = Resolve(source);
            if (!ReferenceEquals(target.Source, source))
            { throw new InvalidOperationException("This instruction draft no longer has its original destination."); }
            RequireNewInstruction(target, token);
        }
    }, token);

    private void RequireNewInstruction(Target target, CancellationToken token)
    {
        using var parent = WindowsOwnedDefinitionFileAccess.PinDefinitionDirectory(target.Directory, false, token);
        if (!string.Equals(target.InstructionCreationBinding, parent.BindingIdentity, StringComparison.Ordinal)
            || !string.Equals(CoordinationNative.CanonicalPath(parent.Handle), target.Directory, StringComparison.Ordinal)
            || !UserInstructionRoots().Contains(new(target.Directory, CustomizationKind.Instruction, CustomizationScope.User)))
        { throw new InvalidOperationException("The chosen instruction folder changed. Choose a current folder."); }
        if (Path.Exists(target.Source.Location) || File.Exists(JournalPath(target))
            || Directory.EnumerateFileSystemEntries(target.Directory, target.FileName, new EnumerationOptions
            { MatchCasing = MatchCasing.CaseInsensitive, AttributesToSkip = FileAttributes.None, IgnoreInaccessible = false }).Any(entry =>
                string.Equals(entry, target.Source.Location, StringComparison.OrdinalIgnoreCase)))
        { throw new InvalidOperationException("This instruction name is taken or needs recovery. Choose another name."); }
    }
}

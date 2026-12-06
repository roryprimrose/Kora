using Kora.Application.Definitions;
using Kora.Core.Artifacts;

namespace Kora.Windows.IntegrationTests;

/// <summary>Changes a Kora-owned instruction or prompt's use the way the app does.</summary>
internal static class OwnedUse
{
    /// <summary>Switches the item off, as its Customizations switch does: it is not used for new or captured answers.</summary>
    internal static void SwitchOff(ArtifactCatalogue catalogue, OwnedInstructionSnapshot snapshot) =>
        catalogue.Update(items => items.Select(item => item.Kind == snapshot.Document.Definition.Kind
            && string.Equals(item.OwnedInstructionName, snapshot.Name, StringComparison.Ordinal)
                ? item with { IsUseEnabled = false } : item).ToArray());

    /// <summary>Holds the item, as Kora does while it is being saved, until a different version is read.</summary>
    internal static void Hold(InstructionRevisionCatalogue revisions, OwnedInstructionSnapshot snapshot, ArtifactCatalogue catalogue) =>
        revisions.HoldCandidate(catalogue.Candidates.Single(item => item.Kind == snapshot.Document.Definition.Kind
            && string.Equals(item.OwnedInstructionName, snapshot.Name, StringComparison.Ordinal)), catalogue);
}

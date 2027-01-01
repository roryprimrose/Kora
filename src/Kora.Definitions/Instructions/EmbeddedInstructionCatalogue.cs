using System.Collections.Immutable;
using Kora.Core.Customizations;
using Kora.Core.Dependencies;

namespace Kora.Definitions.Instructions;

public static class EmbeddedInstructionCatalogue
{
    public static ImmutableArray<CustomizationSnapshot> Load()
    {
        var file = SensitiveDataInstruction.File;
        var source = new CustomizationSource(SensitiveDataInstruction.Id, CustomizationKind.Instruction,
            CustomizationScope.BuiltIn, "Keep secrets out of scripts and definitions", "Bundled with Kora", file.Name, IsReadOnly: true);
        return [new(source, file.Digest, [file])];
    }
}

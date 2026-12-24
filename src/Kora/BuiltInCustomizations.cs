using Kora.Core.Customizations;
using Kora.Definitions.Instructions;
using Kora.Definitions.Prompts;
using Kora.Definitions.Skills;

namespace Kora;

// Bundled read-only sources with their packaged files.
internal static class BuiltInCustomizations
{
    internal static IReadOnlyList<CustomizationSnapshot> Load()
    {
        var found = new List<CustomizationSnapshot>(EmbeddedInstructionCatalogue.Load());
        foreach (var package in EmbeddedSkillCatalogue.Load().Packages)
        {
            var primary = package.Manifest.Files.Single(file => file.Kind is "instructions").Name;
            var item = new CustomizationSource(package.Manifest.Id, CustomizationKind.Skill, CustomizationScope.BuiltIn,
                package.Manifest.Name, "Bundled with Kora", primary, true);
            found.Add(new(item, package.DeclaredResourceDigest,
                package.Files.Select(file => new CustomizationFile(file.Name, file.Bytes)).ToArray()));
        }
        foreach (var prompt in EmbeddedPromptCatalogue.Load())
        {
            var item = new CustomizationSource(prompt.Definition.Id, CustomizationKind.Prompt, CustomizationScope.BuiltIn,
                prompt.Definition.Name, "Bundled with Kora (immutable)", "rewrite-for-clarity.prompt.md", true);
            found.Add(new(item, prompt.Definition.Digest, [new CustomizationFile(item.PrimaryFile, prompt.CopyBytes())]));
        }
        return found;
    }
}

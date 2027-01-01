using System.Text.Json.Serialization;

namespace Kora.Core.Customizations;

public sealed record CustomizationSource(
    string Id, CustomizationKind Kind, CustomizationScope Scope, string Name,
    string Location, string PrimaryFile, bool IsReadOnly = false, string? UnavailableReason = null)
{
    /// <summary>The instruction bundled with Kora: it can be switched off but never edited or copied.</summary>
    [JsonIgnore]
    public bool IsBuiltInInstruction => Scope == CustomizationScope.BuiltIn && Kind == CustomizationKind.Instruction
        && string.Equals(Id, Dependencies.SensitiveDataInstruction.Id, StringComparison.Ordinal);
}

using System.Text.Json.Serialization;

namespace Kora.Core.Customizations;

public sealed record CustomizationSource(
    string Id, CustomizationKind Kind, CustomizationScope Scope, string Name,
    string Location, string PrimaryFile, bool IsReadOnly = false, string? UnavailableReason = null)
{
    [JsonIgnore]
    public bool IsRequiredInstruction => Scope == CustomizationScope.BuiltIn && Kind == CustomizationKind.Instruction
        && string.Equals(Id, Dependencies.SensitiveDataInstruction.Id, StringComparison.Ordinal);
}

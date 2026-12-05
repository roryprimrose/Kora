namespace Kora.Core.Providers;

public sealed record ProviderProfileOption(
    ProviderChoiceId Id, string Label, bool ProviderManaged, int? InputTokenLimit = null)
{
    // Native selectors and lists expose the item's text as its accessible name or value.
    public override string ToString() => Label;
}

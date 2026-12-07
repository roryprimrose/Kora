namespace Kora.Core.Providers;

/// <summary>
/// One advertised exact option. <paramref name="ProviderDefault"/> marks the option the service uses when no choice is
/// sent; Settings and the model picker fill it in when a model is chosen, and it is never added for a service without one.
/// </summary>
public sealed record ProviderProfileOption(
    ProviderChoiceId Id, string Label, bool ProviderManaged, int? InputTokenLimit = null, bool ProviderDefault = false)
{
    // Native selectors and lists expose the item's text as its accessible name or value.
    public override string ToString() => Label;
}

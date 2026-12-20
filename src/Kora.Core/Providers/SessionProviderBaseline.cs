namespace Kora.Core.Providers;

/// <summary>Canonical confirmed defaults captured for one session; not account or execution authority.</summary>
public sealed record SessionProviderBaseline
{
    private SessionProviderBaseline(string payload) => Payload = payload;

    public string Payload { get; }

    public static SessionProviderBaseline Capture(ProviderProfilePreferences? preferences) =>
        Parse((preferences ?? new(ProviderService.Unset, [])).Serialize());

    public static SessionProviderBaseline Parse(string payload)
    {
        _ = ProviderProfilePreferences.Parse(payload);
        return new(payload);
    }

    public ProviderProfilePreferences Read() => ProviderProfilePreferences.Parse(Payload);
}

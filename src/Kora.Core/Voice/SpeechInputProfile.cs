namespace Kora.Core.Voice;

public sealed record SpeechInputProfile(string Id, string Name, string Engine, string Language)
{
    /// <summary>Assistive technology reads the selected item's text, so it must be the visible label.</summary>
    public override string ToString() => Name;
}

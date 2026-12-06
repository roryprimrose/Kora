using Kora.Core.Voice;

namespace Kora.Application.ViewModels;

public sealed record ResponseModeOverrideOption(
    string Label,
    ResponseOutputMode? Mode)
{
    /// <summary>Assistive technology reads the selected item's text, so it must be the visible label.</summary>
    public override string ToString() => Label;
}

using Kora.Core.Voice;

namespace Kora.Application.ViewModels;

public sealed record SpeechCaptionOptionChoice(SpeechCaptionOption Option, string Label)
{
    /// <summary>Assistive technology reads the selected item's text, so it must be the visible label.</summary>
    public override string ToString() => Label;
}

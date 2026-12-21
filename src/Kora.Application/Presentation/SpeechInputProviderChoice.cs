using Kora.Core.Voice;

namespace Kora.Application.Presentation;

public sealed record SpeechInputProviderChoice(SpeechInputProvider Provider, string Label, string? UnavailableReason = null)
{
    public bool IsSelectable => UnavailableReason is null;
    public override string ToString() => Label;
}

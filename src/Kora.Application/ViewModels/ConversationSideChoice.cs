namespace Kora.Application.ViewModels;

public sealed record ConversationSideChoice(string Name, bool IsRight)
{
    /// <summary>Assistive technology reads the selected item's text, so it must be the visible label.</summary>
    public override string ToString() => Name;
}

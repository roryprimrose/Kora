using Kora.Core.Tools;

namespace Kora.Core.Conversation;

/// <summary>Retained display data only; opening Settings requires fresh local host admission.</summary>
public sealed record SettingsLink(string Label, string Path)
{
    public void Validate()
    {
        if (Label is null || !SettingsNavigationTool.IsValidNamespace(Path))
        { throw new InvalidDataException("The retained Settings link is invalid."); }
        ConversationText.Validate(Label, submission: true);
    }
}

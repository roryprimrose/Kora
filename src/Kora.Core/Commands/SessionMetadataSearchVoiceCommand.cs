using Kora.Core.Configuration;

namespace Kora.Core.Commands;

public sealed record SessionMetadataSearchVoiceCommand(SessionMetadataSearchVoiceCommand.Operation? Action,
    SessionMetadataSearchVoiceCommand.Surface Target = SessionMetadataSearchVoiceCommand.Surface.AllWork)
{
    public enum Operation { Search, Next, Cancel, Clear }
    public enum Surface { AllWork, SessionList }

    public static IReadOnlyList<string> FixedPhrases { get; } =
        ["search all work metadata", "next all work metadata search", "cancel all work metadata search", "clear all work metadata search",
         "search session list", "next session list search", "cancel session list search", "clear session list search"];

    public static SessionMetadataSearchVoiceCommand? Parse(string input, string assistantName)
    {
        var text = input.TrimStart();
        var name = AssistantNameRules.ResolveActivationName(text, assistantName);
        if (text.StartsWith(name, StringComparison.OrdinalIgnoreCase) && text.Length > name.Length
            && (char.IsWhiteSpace(text[name.Length]) || text[name.Length] == ','))
        { text = text[name.Length..].TrimStart(' ', ','); }
        var phrase = FixedPhrases.FirstOrDefault(candidate => text.StartsWith(candidate, StringComparison.OrdinalIgnoreCase));
        if (phrase is null) { return null; }
        var target = phrase.Contains("session list", StringComparison.Ordinal) ? Surface.SessionList : Surface.AllWork;
        if (input.Any(char.IsControl)) { return new(Action: null, target); }
        return new(text.TrimEnd().ToLowerInvariant() switch
        {
            "search all work metadata" => Operation.Search,
            "next all work metadata search" => Operation.Next,
            "cancel all work metadata search" => Operation.Cancel,
            "clear all work metadata search" => Operation.Clear,
            "search session list" => Operation.Search,
            "next session list search" => Operation.Next,
            "cancel session list search" => Operation.Cancel,
            "clear session list search" => Operation.Clear,
            _ => null,
        }, target);
    }
}

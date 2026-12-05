using Kora.Core.Configuration;

namespace Kora.Core.Voice;

/// <summary>Exact original-user microphone review commands; no capture or consent authority.</summary>
public sealed record MicrophoneVoiceCommand(MicrophoneVoiceCommand.Operation Action, string? DeviceId = null)
{
    /// <summary>Bounded microphone review operations.</summary>
    public enum Operation
    {
        /// <summary>Read current device and existing consent.</summary>
        Status,
        /// <summary>Review an exact available device.</summary>
        Select,
        /// <summary>Review re-confirmation of existing consent.</summary>
        ReconfirmConsent,
        /// <summary>Review ending a listening-stop hold.</summary>
        RecoverListening,
        /// <summary>Confirm the exact current review.</summary>
        Confirm,
        /// <summary>Cancel without a change.</summary>
        Cancel,
    }

    public static IReadOnlyList<string> FixedPhrases { get; } =
        ["microphone status", "review microphone consent", "review listening recovery", "confirm microphone change", "cancel microphone review"];
    public const string SelectionPrefix = "review microphone selection ";

    public static MicrophoneVoiceCommand? Parse(string input, string assistantName)
    {
        var text = input.Trim();
        var name = AssistantNameRules.ResolveActivationName(text, assistantName);
        if (text.StartsWith(name, StringComparison.OrdinalIgnoreCase) && text.Length > name.Length
            && (char.IsWhiteSpace(text[name.Length]) || text[name.Length] == ','))
        { text = text[name.Length..].TrimStart(' ', ',', '\t'); }
        if (text.StartsWith(SelectionPrefix, StringComparison.OrdinalIgnoreCase))
        {
            var id = text[SelectionPrefix.Length..];
            return id.Length <= 1024 && !id.Any(char.IsControl)
                ? new(Operation.Select, id) : null;
        }
        return text.ToLowerInvariant() switch
        {
            "microphone status" => new(Operation.Status),
            "review microphone consent" => new(Operation.ReconfirmConsent),
            "review listening recovery" => new(Operation.RecoverListening),
            "confirm microphone change" => new(Operation.Confirm),
            "cancel microphone review" => new(Operation.Cancel),
            _ => null,
        };
    }
}

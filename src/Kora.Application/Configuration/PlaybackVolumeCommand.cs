using System.Text;
using Kora.Core.Commands;
using Kora.Core.Configuration;

namespace Kora.Application.Configuration;

public sealed record PlaybackVolumeCommand(AppearanceCommandOperation Operation, string? Value = null, string? Error = null)
{
    public AudioPreferenceAdjustment? Adjustment { get; init; }

    public const string OptionId = "settings.speech-audio.output.playback-volume";
    public const string Syntax = "list volume settings | get settings.speech-audio.output.playback-volume | status settings.speech-audio.output.playback-volume | "
        + "set settings.speech-audio.output.playback-volume to <integer 0-100> | reset settings.speech-audio.output.playback-volume | speak louder | speak quieter. "
        + "Relative steps are up to 10 percentage points, stopping explicitly at 0/100; already at the boundary is unchanged. "
        + "My speech only; 0 blocks synthesis and keeps the full response on screen. Reset restores unscaled 100. Never replays stopped speech.";
    public static IReadOnlyList<string> FixedPhrases { get; } =
        ["list volume settings", "get " + OptionId, "status " + OptionId, "reset " + OptionId, "speak louder", "speak quieter"];

    public static PlaybackVolumeCommand? Parse(string input, string assistantName)
    {
        var text = input.Trim();
        var name = AssistantNameRules.ResolveActivationName(text, assistantName);
        var exactRelative = text.Equals("speak louder", StringComparison.OrdinalIgnoreCase)
            || text.Equals("speak quieter", StringComparison.OrdinalIgnoreCase);
        if (!exactRelative && text.StartsWith(name, StringComparison.OrdinalIgnoreCase) && text.Length > name.Length
            && (char.IsWhiteSpace(text[name.Length]) || text[name.Length] == ','))
        {
            text = text[name.Length..].TrimStart(' ', ',', '\t');
        }
        var relative = text.StartsWith("speak louder", StringComparison.OrdinalIgnoreCase)
            || text.StartsWith("speak quieter", StringComparison.OrdinalIgnoreCase);
        if (!relative && !text.StartsWith("list volume", StringComparison.OrdinalIgnoreCase)
            && !text.StartsWith("get settings.speech-audio.output.playback", StringComparison.OrdinalIgnoreCase)
            && !text.StartsWith("status settings.speech-audio.output.playback", StringComparison.OrdinalIgnoreCase)
            && !text.StartsWith("set settings.speech-audio.output.playback", StringComparison.OrdinalIgnoreCase)
            && !text.StartsWith("reset settings.speech-audio.output.playback", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
        if (Encoding.UTF8.GetByteCount(input) > SessionCommand.MaximumInputBytes || input.Any(char.IsControl))
        {
            return new(AppearanceCommandOperation.Clarify, Error: "Volume input exceeds 1024 UTF-8 bytes or contains controls. " + Syntax);
        }
        if (text.Equals("speak louder", StringComparison.OrdinalIgnoreCase))
        {
            return new(AppearanceCommandOperation.Set) { Adjustment = AudioPreferenceAdjustment.Increase };
        }
        if (text.Equals("speak quieter", StringComparison.OrdinalIgnoreCase))
        {
            return new(AppearanceCommandOperation.Set) { Adjustment = AudioPreferenceAdjustment.Decrease };
        }
        if (text.Equals("list volume settings", StringComparison.OrdinalIgnoreCase)) { return new(AppearanceCommandOperation.List); }
        if (text.Equals("get " + OptionId, StringComparison.OrdinalIgnoreCase)
            || text.Equals("status " + OptionId, StringComparison.OrdinalIgnoreCase)) { return new(AppearanceCommandOperation.Get); }
        if (text.Equals("reset " + OptionId, StringComparison.OrdinalIgnoreCase)) { return new(AppearanceCommandOperation.Reset); }
        var prefix = "set " + OptionId + " to ";
        if (text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && text.Length > prefix.Length)
        {
            return new(AppearanceCommandOperation.Set, text[prefix.Length..]);
        }
        return new(AppearanceCommandOperation.Clarify, Error: Syntax);
    }
}

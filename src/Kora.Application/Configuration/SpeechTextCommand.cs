using System.Text;
using Kora.Core.Commands;
using Kora.Core.Configuration;
using Kora.Core.Voice;

namespace Kora.Application.Configuration;

public sealed record SpeechTextCommand(AppearanceCommandOperation Operation, SpeechTextMode? Value = null, string? Error = null,
    SpeechCaptionOption? CaptionOption = null, SpeechCaptionValue? CaptionValue = null, bool IsPinControl = false, bool? PinValue = null)
{
    public const string OptionId = "settings.responses.presentation.speech-text";
    public const string PlacementId = "settings.responses.presentation.speech-text-placement";
    public const string DelayId = "settings.responses.presentation.speech-text-dismissal-delay";
    public const string WordEmphasisId = "settings.responses.presentation.speech-text-word-emphasis";
    public const string PinId = "settings.responses.presentation.speech-text-pin";
    public const string Syntax = "list speech text settings | get settings.responses.presentation.speech-text | status settings.responses.presentation.speech-text | "
        + "set settings.responses.presentation.speech-text to Off|CurrentUtterance|CurrentSentence | reset settings.responses.presentation.speech-text | "
        + "get/status/set/reset settings.responses.presentation.speech-text-placement (BottomRight|BottomLeft|TopRight|TopLeft) | "
        + "get/status/set/reset settings.responses.presentation.speech-text-dismissal-delay (canonical integer seconds 0-30; default 5) | "
        + "get/status/set/reset settings.responses.presentation.speech-text-word-emphasis (true|false; default false; requires qualified alignment) | "
        + "get/status/set/reset settings.responses.presentation.speech-text-pin (true|false; current caption only) | "
        + "turn on/off speech captions | show/hide speech captions | show/hide speech text | show the words you're saying "
        + "(show/on saves CurrentUtterance; hide/off saves Off, not a one-shot hide) | "
        + "show the current sentence (saves CurrentSentence; requires qualified alignment) | "
        + "list/inspect speech caption settings | status/reset speech captions (reset saves Off only) | "
        + "get/status/reset speech caption placement | get/status/reset speech caption dismissal delay | "
        + "put speech captions in the bottom-right|bottom-left|top-right|top-left | "
        + "keep speech text visible for <canonical integer or English number word 0-30> seconds "
        + "(1/one second; twenty-one through twenty-nine also accept spaces) | "
        + "pin current speech caption | unpin current speech caption";
    private static Dictionary<string, string> NaturalAliases { get; } = CreateNaturalAliases();
    private static readonly string[] ReservedPrefixes =
    [
        "list speech text", "get settings.responses.presentation.speech-text", "status settings.responses.presentation.speech-text",
        "set settings.responses.presentation.speech-text", "reset settings.responses.presentation.speech-text",
        "turn on speech caption", "turn off speech caption", "show speech caption", "hide speech caption",
        "show speech text", "hide speech text", "show the words", "show the current sentence",
        "list speech caption", "inspect speech caption", "status speech caption", "reset speech caption",
        "get speech caption", "set speech caption", "put speech caption", "keep speech text",
        "pin current speech caption", "unpin current speech caption",
        "pin speech caption", "unpin speech caption", "pin that text", "unpin that text",
    ];
    public static IReadOnlyList<string> FixedPhrases { get; } =
        Array.AsReadOnly(new[] { "list speech text settings" }
            .Concat(new[] { OptionId, PlacementId, DelayId, WordEmphasisId, PinId }
                .SelectMany(id => new[] { "get " + id, "status " + id, "reset " + id }))
            .Concat(Enum.GetValues<SpeechTextMode>().Select(mode => "set " + OptionId + " to " + mode))
            .Concat(Enum.GetValues<SpeechCaptionPlacement>().Select(placement => "set " + PlacementId + " to " + placement))
            .Concat(Enumerable.Range(SpeechCaptionOptions.MinimumDelaySeconds,
                SpeechCaptionOptions.MaximumDelaySeconds - SpeechCaptionOptions.MinimumDelaySeconds + 1)
                .Select(seconds => "set " + DelayId + " to " + new SpeechCaptionValue.Delay(seconds).Label))
            .Concat(["set " + PinId + " to true", "set " + PinId + " to false"])
            .Concat(["set " + WordEmphasisId + " to true", "set " + WordEmphasisId + " to false"])
            .Concat(NaturalAliases.Keys).ToArray());

    private static Dictionary<string, string> CreateNaturalAliases()
    {
        var aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["turn on speech captions"] = "set " + OptionId + " to " + SpeechTextMode.CurrentUtterance,
            ["show speech captions"] = "set " + OptionId + " to " + SpeechTextMode.CurrentUtterance,
            ["show speech text"] = "set " + OptionId + " to " + SpeechTextMode.CurrentUtterance,
            ["show the words you're saying"] = "set " + OptionId + " to " + SpeechTextMode.CurrentUtterance,
            ["show the current sentence"] = "set " + OptionId + " to " + SpeechTextMode.CurrentSentence,
            ["turn off speech captions"] = "set " + OptionId + " to " + SpeechTextMode.Off,
            ["hide speech captions"] = "set " + OptionId + " to " + SpeechTextMode.Off,
            ["hide speech text"] = "set " + OptionId + " to " + SpeechTextMode.Off,
            ["list speech caption settings"] = "list speech text settings",
            ["inspect speech caption settings"] = "get " + OptionId,
            ["status speech captions"] = "status " + OptionId,
            ["reset speech captions"] = "reset " + OptionId,
            ["pin current speech caption"] = "set " + PinId + " to true",
            ["unpin current speech caption"] = "set " + PinId + " to false",
        };
        foreach (var verb in new[] { "get", "status", "reset" })
        {
            aliases.Add(verb + " speech caption placement", verb + " " + PlacementId);
            aliases.Add(verb + " speech caption dismissal delay", verb + " " + DelayId);
        }
        foreach (var (corner, placement) in new[]
        {
            ("bottom-right", SpeechCaptionPlacement.BottomRight), ("bottom-left", SpeechCaptionPlacement.BottomLeft),
            ("top-right", SpeechCaptionPlacement.TopRight), ("top-left", SpeechCaptionPlacement.TopLeft),
        })
        {
            aliases.Add("put speech captions in the " + corner, "set " + PlacementId + " to " + placement);
        }
        string[] numberWords =
        [
            "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine",
            "ten", "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen",
            "eighteen", "nineteen", "twenty", "twenty-one", "twenty-two", "twenty-three",
            "twenty-four", "twenty-five", "twenty-six", "twenty-seven", "twenty-eight", "twenty-nine", "thirty",
        ];
        foreach (var seconds in Enumerable.Range(SpeechCaptionOptions.MinimumDelaySeconds,
            SpeechCaptionOptions.MaximumDelaySeconds - SpeechCaptionOptions.MinimumDelaySeconds + 1))
        {
            var label = new SpeechCaptionValue.Delay(seconds).Label;
            foreach (var duration in new[] { label, numberWords[seconds], numberWords[seconds].Replace('-', ' ') }.Distinct(StringComparer.Ordinal))
            {
                aliases.Add("keep speech text visible for " + duration + (seconds == 1 ? " second" : " seconds"),
                    "set " + DelayId + " to " + label);
            }
        }
        return aliases;
    }

    public static SpeechTextCommand? Parse(string input, string assistantName)
    {
        var text = input.Trim();
        var name = AssistantNameRules.ResolveActivationName(text, assistantName);
        if (text.StartsWith(name, StringComparison.OrdinalIgnoreCase) && text.Length > name.Length
            && (char.IsWhiteSpace(text[name.Length]) || text[name.Length] == ','))
        {
            text = text[name.Length..].TrimStart(' ', ',', '\t');
        }
        if (!ReservedPrefixes.Any(prefix => text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))) { return null; }
        if (Encoding.UTF8.GetByteCount(input) > SessionCommand.MaximumInputBytes || input.Any(char.IsControl))
        {
            return new(AppearanceCommandOperation.Clarify, Error: "Speech-text input exceeds its byte limit or contains controls. " + Syntax);
        }
        if (NaturalAliases.TryGetValue(text, out var canonical)) { text = canonical; }
        if (text.Equals("list speech text settings", StringComparison.OrdinalIgnoreCase)) { return new(AppearanceCommandOperation.List); }
        foreach (var option in Enum.GetValues<SpeechCaptionOption>())
        {
            var id = IdFor(option);
            if (text.Equals("get " + id, StringComparison.OrdinalIgnoreCase)
                || text.Equals("status " + id, StringComparison.OrdinalIgnoreCase))
            {
                return new(AppearanceCommandOperation.Get, CaptionOption: option);
            }
            if (text.Equals("reset " + id, StringComparison.OrdinalIgnoreCase))
            {
                return new(AppearanceCommandOperation.Reset, CaptionOption: option);
            }
            for (var index = 0; index < FixedPhrases.Count; index++)
            {
                var phrase = FixedPhrases[index];
                if (!phrase.StartsWith("set " + id + " to ", StringComparison.Ordinal)) { continue; }
                if (text.Equals(phrase, StringComparison.OrdinalIgnoreCase))
                {
                    var value = phrase[("set " + id + " to ").Length..];
                    SpeechCaptionValue selected = option switch
                    {
                        SpeechCaptionOption.Placement => new SpeechCaptionValue.Placement(Enum.Parse<SpeechCaptionPlacement>(value)),
                        SpeechCaptionOption.WordEmphasis => new SpeechCaptionValue.WordEmphasis(bool.Parse(value)),
                        _ => new SpeechCaptionValue.Delay(int.Parse(value, System.Globalization.CultureInfo.InvariantCulture)),
                    };
                    return new(AppearanceCommandOperation.Set, CaptionOption: option, CaptionValue: selected);
                }
            }
        }
        if (text.Equals("get " + PinId, StringComparison.OrdinalIgnoreCase)
            || text.Equals("status " + PinId, StringComparison.OrdinalIgnoreCase))
        {
            return new(AppearanceCommandOperation.Get, IsPinControl: true);
        }
        if (text.Equals("reset " + PinId, StringComparison.OrdinalIgnoreCase)
            || text.Equals("set " + PinId + " to false", StringComparison.OrdinalIgnoreCase))
        {
            return new(AppearanceCommandOperation.Set, IsPinControl: true, PinValue: false);
        }
        if (text.Equals("set " + PinId + " to true", StringComparison.OrdinalIgnoreCase))
        {
            return new(AppearanceCommandOperation.Set, IsPinControl: true, PinValue: true);
        }
        if (text.Equals("get " + OptionId, StringComparison.OrdinalIgnoreCase)
            || text.Equals("status " + OptionId, StringComparison.OrdinalIgnoreCase)) { return new(AppearanceCommandOperation.Get); }
        if (text.Equals("reset " + OptionId, StringComparison.OrdinalIgnoreCase)) { return new(AppearanceCommandOperation.Reset); }
        foreach (var mode in Enum.GetValues<SpeechTextMode>())
        {
            if (text.Equals("set " + OptionId + " to " + mode, StringComparison.OrdinalIgnoreCase))
            {
                return new(AppearanceCommandOperation.Set, mode);
            }
        }
        return new(AppearanceCommandOperation.Clarify, Error: Syntax);
    }

    internal static string IdFor(SpeechCaptionOption option) => option switch
    {
        SpeechCaptionOption.Placement => PlacementId,
        SpeechCaptionOption.WordEmphasis => WordEmphasisId,
        _ => DelayId,
    };
}

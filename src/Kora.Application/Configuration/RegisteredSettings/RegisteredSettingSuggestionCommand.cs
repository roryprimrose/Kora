using Kora.Core.Configuration;

namespace Kora.Application.Configuration.RegisteredSettings;

public static class RegisteredSettingSuggestionCommand
{
    private static readonly string[] SettingPrefixes =
        ["review setting suggestion", "confirm setting change", "cancel setting review"];

    public static IReadOnlyList<string> FixedPhrases { get; } =
        ["review response mode suggestion", "confirm response mode change", "cancel response mode review"];

    public static IReadOnlyList<string> ResponseTimeoutPhrases { get; } =
        ["review response timeout suggestion", "confirm response timeout change", "cancel response timeout review"];

    public static IReadOnlyList<string> SettingPhrases { get; } =
        Kora.Core.Configuration.RegisteredSettings.RegisteredSettingRegistry.Settings
            .Where(item => Supports(item.Setting))
            .SelectMany(item => new[] { $"review setting suggestion {item.Id}", $"confirm setting change {item.Id}", $"cancel setting review {item.Id}" })
            .ToArray();

    public static bool Supports(Kora.Core.Configuration.RegisteredSettings.RegisteredSetting setting) =>
        Kora.Core.Configuration.RegisteredSettings.RegisteredSettingRegistry.Get(setting).Id.StartsWith("settings.appearance.", StringComparison.Ordinal)
        || setting is Kora.Core.Configuration.RegisteredSettings.RegisteredSetting.QuietHours
            or Kora.Core.Configuration.RegisteredSettings.RegisteredSetting.DetailPresentation
            or Kora.Core.Configuration.RegisteredSettings.RegisteredSetting.OrdinaryTurnDeadline
            or Kora.Core.Configuration.RegisteredSettings.RegisteredSetting.CommandStartWait
            or Kora.Core.Configuration.RegisteredSettings.RegisteredSetting.ReplyStartWait
            or Kora.Core.Configuration.RegisteredSettings.RegisteredSetting.TrailingSilence
            or Kora.Core.Configuration.RegisteredSettings.RegisteredSetting.MaximumCapture;

    public static (Kora.Core.Configuration.RegisteredSettings.RegisteredSetting Setting, RegisteredSettingSuggestionOperation Operation)?
        ParseSetting(string input, string assistantName)
    {
        foreach (var item in Kora.Core.Configuration.RegisteredSettings.RegisteredSettingRegistry.Settings.Where(item => Supports(item.Setting)))
        {
            if (Parse(input, assistantName,
                [$"review setting suggestion {item.Id}", $"confirm setting change {item.Id}", $"cancel setting review {item.Id}"]) is { } operation)
            { return (item.Setting, operation); }
        }
        return null;
    }

    public static bool IsSettingCommand(string input, string assistantName)
    {
        var text = Normalize(input, assistantName);
        return SettingPrefixes
            .Any(prefix => string.Equals(text, prefix, StringComparison.OrdinalIgnoreCase)
                || text.StartsWith(prefix + " ", StringComparison.OrdinalIgnoreCase));
    }

    public static RegisteredSettingSuggestionOperation? Parse(string input, string assistantName) =>
        Parse(input, assistantName, FixedPhrases);

    public static RegisteredSettingSuggestionOperation? ParseResponseTimeout(string input, string assistantName) =>
        Parse(input, assistantName, ResponseTimeoutPhrases);

    private static RegisteredSettingSuggestionOperation? Parse(string input, string assistantName, IReadOnlyList<string> phrases)
    {
        var text = Normalize(input, assistantName);
        for (var index = 0; index < phrases.Count; index++)
        {
            if (string.Equals(text, phrases[index], StringComparison.OrdinalIgnoreCase))
            { return (RegisteredSettingSuggestionOperation)index; }
        }
        return null;
    }

    private static string Normalize(string input, string assistantName)
    {
        var text = input.Trim();
        var name = AssistantNameRules.ResolveActivationName(text, assistantName);
        if (text.StartsWith(name, StringComparison.OrdinalIgnoreCase) && text.Length > name.Length
            && (char.IsWhiteSpace(text[name.Length]) || text[name.Length] == ','))
        { text = text[name.Length..].TrimStart(' ', ',', '\t'); }
        return text;
    }
}

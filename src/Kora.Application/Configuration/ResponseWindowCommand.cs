using Kora.Core.Configuration;

namespace Kora.Application.Configuration;

public sealed record ResponseWindowCommand(
    AppearanceCommandOperation Operation, ResponseWindowOption? Option = null, bool? Value = null,
    ResponseWindowTopmostMode? TopmostMode = null, EscapeHidesKoraMode? EscapeHides = null)
{
    internal const string ConfigurationAction = "configuration.response-window";
    public const string AlwaysShowId = "settings.appearance.response-window.always-show";
    public const string TopmostId = "settings.appearance.response-window.topmost";
    public const string EscapeHidesId = "settings.appearance.response-window.escape-hides";
    public const string Syntax = "list response window settings | get/status settings.appearance.response-window.always-show or settings.appearance.response-window.topmost | "
        + "set settings.appearance.response-window.always-show to true/false | set settings.appearance.response-window.topmost to never/compact/expanded/always | reset <exact ID>. "
        + "Topmost true/false remain aliases for always/never. Spoken targets: response window always show, response window topmost. "
        + "Natural commands: keep responses visible | allow responses to hide | keep response window on top | stop keeping response window on top. "
        + "get/status/reset settings.appearance.response-window.escape-hides | set settings.appearance.response-window.escape-hides to never/chat-window/workbench/both. "
        + "Spoken target: Escape hides Kora. Each change affects only that device-local preference; no response is opened or restored.";

    private static readonly IReadOnlyDictionary<string, ResponseWindowCommand> Commands = BuildCommands();
    private static readonly string[] ReservedPrefixes =
    [
        "list response window", "get response-window", "status response-window", "set response-window", "reset response-window",
        "get " + AlwaysShowId, "status " + AlwaysShowId, "set " + AlwaysShowId, "reset " + AlwaysShowId,
        "get " + TopmostId, "status " + TopmostId, "set " + TopmostId, "reset " + TopmostId,
        "get " + EscapeHidesId, "status " + EscapeHidesId, "set " + EscapeHidesId, "reset " + EscapeHidesId,
        "get response window", "status response window", "set response window", "reset response window",
        "keep responses", "allow responses", "keep response window", "stop keeping response window",
        "get escape hides kora", "status escape hides kora", "set escape hides kora", "reset escape hides kora",
    ];

    public static IReadOnlyList<string> FixedPhrases { get; } = Commands.Keys.ToArray();

    public static ResponseWindowCommand? Parse(string input, string assistantName)
    {
        var text = input.Trim();
        var name = AssistantNameRules.ResolveActivationName(text, assistantName);
        if (text.StartsWith(name, StringComparison.OrdinalIgnoreCase) && text.Length > name.Length
            && (char.IsWhiteSpace(text[name.Length]) || text[name.Length] == ','))
        {
            text = text[name.Length..].TrimStart(' ', ',', '\t');
        }
        if (!ReservedPrefixes.Any(prefix => text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }
        if (input.Length > 256 || input.Any(char.IsControl))
        {
            return new(AppearanceCommandOperation.Clarify);
        }
        return Commands.TryGetValue(text, out var command) ? command : new(AppearanceCommandOperation.Clarify);
    }

    private static Dictionary<string, ResponseWindowCommand> BuildCommands()
    {
        var commands = new Dictionary<string, ResponseWindowCommand>(StringComparer.OrdinalIgnoreCase)
        {
            ["list response window settings"] = new(AppearanceCommandOperation.List),
            ["keep responses visible"] = new(AppearanceCommandOperation.Set, ResponseWindowOption.AlwaysShow, true),
            ["allow responses to hide"] = new(AppearanceCommandOperation.Set, ResponseWindowOption.AlwaysShow, false),
            ["keep response window on top"] = new(AppearanceCommandOperation.Set, ResponseWindowOption.Topmost, true),
            ["stop keeping response window on top"] = new(AppearanceCommandOperation.Set, ResponseWindowOption.Topmost, false),
        };
        AddOption(AlwaysShowId, "response window always show", ResponseWindowOption.AlwaysShow);
        AddOption(TopmostId, "response window topmost", ResponseWindowOption.Topmost);
        foreach (var target in new[] { EscapeHidesId, "escape hides kora" })
        {
            commands.Add("get " + target, new(AppearanceCommandOperation.Get, ResponseWindowOption.EscapeHides));
            commands.Add("status " + target, new(AppearanceCommandOperation.Get, ResponseWindowOption.EscapeHides));
            commands.Add("reset " + target, new(AppearanceCommandOperation.Reset, ResponseWindowOption.EscapeHides));
            foreach (var (name, mode) in new[]
            {
                ("never", EscapeHidesKoraMode.Never),
                ("chat-window", EscapeHidesKoraMode.ChatWindow),
                ("chat window", EscapeHidesKoraMode.ChatWindow),
                ("workbench", EscapeHidesKoraMode.Workbench),
                ("both", EscapeHidesKoraMode.Both),
            })
            {
                commands.Add($"set {target} to {name}", new(AppearanceCommandOperation.Set,
                    ResponseWindowOption.EscapeHides, EscapeHides: mode));
            }
        }
        foreach (var target in new[] { TopmostId, "response window topmost" })
        {
            foreach (var (name, mode) in new[]
            {
                ("never", ResponseWindowTopmostMode.Never),
                ("compact", ResponseWindowTopmostMode.CompactOnly),
                ("expanded", ResponseWindowTopmostMode.ExpandedOnly),
                ("always", ResponseWindowTopmostMode.Always),
            })
            {
                commands.Add($"set {target} to {name}", new(AppearanceCommandOperation.Set,
                    ResponseWindowOption.Topmost, TopmostMode: mode));
            }
        }
        return commands;

        void AddOption(string id, string spokenName, ResponseWindowOption option)
        {
            foreach (var target in new[] { id, spokenName })
            {
                commands.Add("get " + target, new(AppearanceCommandOperation.Get, option));
                commands.Add("status " + target, new(AppearanceCommandOperation.Get, option));
                commands.Add("reset " + target, new(AppearanceCommandOperation.Reset, option));
                commands.Add("set " + target + " to true", new(AppearanceCommandOperation.Set, option, true));
                commands.Add("set " + target + " to false", new(AppearanceCommandOperation.Set, option, false));
            }
        }
    }
}

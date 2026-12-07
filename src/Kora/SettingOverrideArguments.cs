using Kora.Application.Configuration;
using Kora.Core.Configuration;

namespace Kora;

internal sealed class SettingOverrideArguments
{
    internal string[] RemainingArguments { get; private set; } = [];
#if DEBUG
    private readonly Dictionary<AppearanceOption, AppearanceValue> appearance = [];
    private bool? alwaysShow;
    private ResponseWindowTopmostMode? topmost;
    private EscapeHidesKoraMode? escapeHides;
#endif

    internal static SettingOverrideArguments Parse(string[] args)
    {
        var result = new SettingOverrideArguments();
        var remaining = new List<string>();
        for (var index = 0; index < args.Length; index++)
        {
            var argument = args[index];
            if (string.Equals(argument, "--", StringComparison.Ordinal))
            {
                remaining.AddRange(args[index..]);
                break;
            }
            if (!argument.StartsWith("--settings.appearance.", StringComparison.OrdinalIgnoreCase)
                && !argument.StartsWith("--appearance.", StringComparison.OrdinalIgnoreCase)
                && !argument.StartsWith("--response-window.", StringComparison.OrdinalIgnoreCase))
            {
                remaining.Add(argument);
                continue;
            }
#if DEBUG
            result.Add(argument[2..]);
#else
            throw new ArgumentException("UI setting overrides are available only in Debug builds.", nameof(args));
#endif
        }
        result.RemainingArguments = remaining.ToArray();
        return result;
    }

    internal IAppearancePreferences Apply(IAppearancePreferences preferences)
    {
#if DEBUG
        return appearance.Count == 0 && alwaysShow is null && topmost is null && escapeHides is null
            ? preferences : new DebugAppearancePreferences(preferences, appearance, alwaysShow, topmost, escapeHides);
#else
        return preferences;
#endif
    }

#if DEBUG
    internal void ShowStartup(Kora.Application.ViewModels.MainViewModel main)
    {
        if (alwaysShow == true && main.IsResponseAlwaysVisible) { main.ShowPresentation(); }
    }

    private void Add(string assignment)
    {
        var separator = assignment.IndexOf('=');
        if (separator <= 0 || separator == assignment.Length - 1
            || assignment.Length > 200 || assignment.Any(char.IsControl))
        {
            throw new ArgumentException("A setting override requires an exact UI setting ID and a value separated by '='.", nameof(assignment));
        }
        var id = assignment[..separator];
        var value = assignment[(separator + 1)..];
        if (AppearanceOptionRegistry.Options.FirstOrDefault(option => string.Equals(option.Id, id, StringComparison.Ordinal)) is { } descriptor)
        {
            var command = AppearanceCommand.Parse($"set {id} to {value}", AssistantNameRules.DefaultName);
            if (command is not { Operation: AppearanceCommandOperation.Set, Value: { } parsed })
            {
                throw new ArgumentException("Invalid appearance override value; use the setting's normal type and range.", nameof(assignment));
            }
            if (!appearance.TryAdd(descriptor.Option, parsed))
            {
                throw new ArgumentException("A setting can be overridden only once per launch.", nameof(assignment));
            }
            return;
        }
        if (id is ResponseWindowCommand.AlwaysShowId or ResponseWindowCommand.TopmostId or ResponseWindowCommand.EscapeHidesId)
        {
            var command = ResponseWindowCommand.Parse($"set {id} to {value}", AssistantNameRules.DefaultName);
            if (command is not { Operation: AppearanceCommandOperation.Set })
            {
                throw new ArgumentException("Invalid response-window override value; use true/false for visibility, never/compact/expanded/always for topmost, or never/chat-window/workbench/both for Escape hiding.", nameof(assignment));
            }
            if (string.Equals(id, ResponseWindowCommand.AlwaysShowId, StringComparison.Ordinal))
            {
                if (alwaysShow is not null) { throw new ArgumentException("A setting can be overridden only once per launch.", nameof(assignment)); }
                alwaysShow = command.Value;
            }
            else if (string.Equals(id, ResponseWindowCommand.EscapeHidesId, StringComparison.Ordinal))
            {
                if (escapeHides is not null) { throw new ArgumentException("A setting can be overridden only once per launch.", nameof(assignment)); }
                escapeHides = command.EscapeHides;
            }
            else
            {
                if (topmost is not null) { throw new ArgumentException("A setting can be overridden only once per launch.", nameof(assignment)); }
                topmost = command.TopmostMode
                    ?? (command.Value == true ? ResponseWindowTopmostMode.Always : ResponseWindowTopmostMode.Never);
            }
            return;
        }
        throw new ArgumentException("Only exact settings.appearance presentation IDs can be overridden.", nameof(assignment));
    }
#endif
}

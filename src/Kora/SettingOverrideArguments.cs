using Kora.Application.Configuration;
using Kora.Application.Hosting;
using Kora.Core.Auditing;
using Kora.Core.Configuration;
using Kora.Core.Hosting;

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
            throw new ArgumentException("UI setting arguments are available only in Debug builds.", nameof(args));
#endif
        }
        result.RemainingArguments = remaining.ToArray();
#if DEBUG
        if (result.HasSettings && !ManualStartupPresentationController.AppliesToLaunch(result.RemainingArguments))
        {
            throw new ArgumentException("Use UI settings on a normal launch, alone or with --manual-startup.", nameof(args));
        }
#endif
        return result;
    }

#if DEBUG
    private bool HasResponseSettings => alwaysShow is not null || topmost is not null || escapeHides is not null;
    internal bool HasSettings => appearance.Count != 0 || HasResponseSettings;

    internal Task SaveAsync(IAppearancePreferences preferences, AppearanceConfigurationService configuration,
        AuditedPreferenceWriter writer, Func<bool> eligible) =>
        HostRequestRunner.RunAsync(RequestOrigin.LocalUi, async () =>
        {
            if (!eligible()) { throw new InvalidOperationException("Startup settings require the current unlocked owner."); }

            // Check existing values before the first write, including the whole shared window record.
            var saved = HasResponseSettings ? preferences.LoadResponseWindowSettings() : null;
            if (appearance.Count != 0) { configuration.Reload(); }
            foreach (var (option, value) in appearance)
            {
                var proposal = configuration.Propose(option, value, configuration.Get(option).Revision,
                    SecurityAuditInitiator.TypedCommand, RequestOrigin.LocalUi, eligible);
                var result = configuration.ApplyExplicit(proposal);
                if (!result.Succeeded) { throw new InvalidOperationException(result.Error); }
            }
            if (!HasResponseSettings) { return; }
            var current = saved ?? ResponseWindowSettings.Default;
            var updated = current with
            {
                AlwaysShow = alwaysShow ?? current.AlwaysShow,
                TopmostMode = topmost ?? current.TopmostMode,
                EscapeHides = escapeHides ?? current.EscapeHides,
            };
            if (updated == saved) { return; }
            await writer.WriteAsync(() =>
            {
                if (preferences.LoadResponseWindowSettings() != saved || !eligible())
                { throw new InvalidOperationException("Response window settings or startup ownership changed before saving."); }
                preferences.SaveResponseWindowSettings(updated);
                if (preferences.LoadResponseWindowSettings() != updated)
                { throw new InvalidDataException("The saved response window settings could not be confirmed."); }
            }, ResponseWindowCommand.ConfigurationAction, SecurityAuditInitiator.TypedCommand, RequestOrigin.LocalUi, eligible);
        });

    internal sealed class SaveException(Exception innerException) : InvalidOperationException(
        "Kora couldn't confirm all the settings from the command line. Some changes may have been saved. "
        + "Start without arguments and check Settings > Appearance before making more changes.", innerException);

    private void Add(string assignment)
    {
        const string DuplicateSetting = "Specify each UI setting only once per launch.";

        var separator = assignment.IndexOf('=');
        if (separator <= 0 || separator == assignment.Length - 1
            || assignment.Length > 200 || assignment.Any(char.IsControl))
        {
            throw new ArgumentException("Use an exact UI setting ID and a value separated by '='.", nameof(assignment));
        }
        var id = assignment[..separator];
        var value = assignment[(separator + 1)..];
        if (AppearanceOptionRegistry.Options.FirstOrDefault(option => string.Equals(option.Id, id, StringComparison.Ordinal)) is { } descriptor)
        {
            var command = AppearanceCommand.Parse($"set {id} to {value}", AssistantNameRules.DefaultName);
            if (command is not { Operation: AppearanceCommandOperation.Set, Value: { } parsed })
            {
                throw new ArgumentException("Invalid appearance value; use the setting's normal type and range.", nameof(assignment));
            }
            if (!appearance.TryAdd(descriptor.Option, parsed))
            {
                throw new ArgumentException(DuplicateSetting, nameof(assignment));
            }
            return;
        }
        if (id is ResponseWindowCommand.AlwaysShowId or ResponseWindowCommand.TopmostId or ResponseWindowCommand.EscapeHidesId)
        {
            var command = ResponseWindowCommand.Parse($"set {id} to {value}", AssistantNameRules.DefaultName);
            if (command is not { Operation: AppearanceCommandOperation.Set })
            {
                throw new ArgumentException("Invalid response-window value; use true/false for visibility, never/compact/expanded/always for topmost, or never/chat-window/workbench/both for Escape hiding.", nameof(assignment));
            }
            if (string.Equals(id, ResponseWindowCommand.AlwaysShowId, StringComparison.Ordinal))
            {
                if (alwaysShow is not null) { throw new ArgumentException(DuplicateSetting, nameof(assignment)); }
                alwaysShow = command.Value;
            }
            else if (string.Equals(id, ResponseWindowCommand.EscapeHidesId, StringComparison.Ordinal))
            {
                if (escapeHides is not null) { throw new ArgumentException(DuplicateSetting, nameof(assignment)); }
                escapeHides = command.EscapeHides;
            }
            else
            {
                if (topmost is not null) { throw new ArgumentException(DuplicateSetting, nameof(assignment)); }
                topmost = command.TopmostMode
                    ?? (command.Value == true ? ResponseWindowTopmostMode.Always : ResponseWindowTopmostMode.Never);
            }
            return;
        }
        throw new ArgumentException("Use an exact settings.appearance presentation ID.", nameof(assignment));
    }
#endif
}

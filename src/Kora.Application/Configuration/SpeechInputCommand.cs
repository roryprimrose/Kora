using System.Text;

using Kora.Core.Commands;
using Kora.Core.Configuration;
using Kora.Core.Voice;
using Kora.Application.Dependencies;
using Kora.Core.Dependencies;

namespace Kora.Application.Configuration;

public sealed record SpeechInputCommand(AppearanceCommandOperation Operation, SpeechInputSelection? Selection = null, string? Error = null,
    bool? ReviewDecision = null, SpeechInputCommand.ComponentAction? Component = null)
{
    public sealed record ComponentAction(SpeechComponentOperation? Operation = null, string? ComponentId = null, bool? Decision = null);

    public const string ComponentSyntax = "get settings.speech-audio.input.components components | review settings.speech-audio.input.components install <exact-component-id> | "
        + "review settings.speech-audio.input.components remove <exact-component-id> | confirm settings.speech-audio.input.components component | cancel settings.speech-audio.input.components component. "
        + "Review the complete inventory and bytes before separate confirmation. Preparing data never enables the microphone or selects a profile.";
    public const string Syntax = "get settings.speech-audio.input.components | set settings.speech-audio.input.components to windows-activated-v1 WindowsManaged CaptureLifetime. "
        + "For an independently host-qualified configured name: set settings.speech-audio.input.components to pocketsphinx-5-1-1-en-us-cpu-v1 Cpu CaptureLifetime. "
        + "Review, then confirm settings.speech-audio.input.components or cancel settings.speech-audio.input.components. "
        + "Only exact supported, installed and independently qualified tuples can be confirmed. Existing unavailable desired preferences are retained until an explicit compatible switch. No download, listening enablement, capture or fallback.";
    public static IReadOnlyList<string> FixedPhrases { get; } =
        ["get settings.speech-audio.input.components", "status settings.speech-audio.input.components", "set settings.speech-audio.input.components to windows-activated-v1 WindowsManaged CaptureLifetime",
            "set settings.speech-audio.input.components to pocketsphinx-5-1-1-en-us-cpu-v1 Cpu CaptureLifetime",
            "confirm settings.speech-audio.input.components", "cancel settings.speech-audio.input.components", "get settings.speech-audio.input.components components",
            "review settings.speech-audio.input.components install hands-free-cpu-data", "review settings.speech-audio.input.components remove hands-free-cpu-data",
            "confirm settings.speech-audio.input.components component", "cancel settings.speech-audio.input.components component"];

    public static SpeechInputCommand? Parse(string input, string assistantName)
    {
        var text = input.Trim();
        var name = AssistantNameRules.ResolveActivationName(text, assistantName);
        if (text.StartsWith(name, StringComparison.OrdinalIgnoreCase) && text.Length > name.Length
            && (char.IsWhiteSpace(text[name.Length]) || text[name.Length] == ','))
        {
            text = text[name.Length..].TrimStart(' ', ',', '\t');
        }
        if (!TargetsProfile("get settings.speech-audio.input.components") && !TargetsProfile("status settings.speech-audio.input.components")
            && !TargetsProfile("set settings.speech-audio.input.components") && !TargetsProfile("confirm settings.speech-audio.input.components")
            && !TargetsProfile("cancel settings.speech-audio.input.components") && !TargetsProfile("review settings.speech-audio.input.components")) { return null; }
        bool TargetsProfile(string prefix) => text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            && (text.Length == prefix.Length || char.IsWhiteSpace(text[prefix.Length]));
        if (Encoding.UTF8.GetByteCount(input) > SessionCommand.MaximumInputBytes || input.Any(char.IsControl))
        { return new(AppearanceCommandOperation.Clarify, Error: Syntax); }
        if (text.Equals("get settings.speech-audio.input.components components", StringComparison.OrdinalIgnoreCase))
        { return new(AppearanceCommandOperation.Get, Component: new()); }
        if (text.Equals("confirm settings.speech-audio.input.components component", StringComparison.OrdinalIgnoreCase))
        { return new(AppearanceCommandOperation.Set, Component: new(Decision: true)); }
        if (text.Equals("cancel settings.speech-audio.input.components component", StringComparison.OrdinalIgnoreCase))
        { return new(AppearanceCommandOperation.Set, Component: new(Decision: false)); }
        if (TargetsProfile("review settings.speech-audio.input.components"))
        {
            var parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 4 && (parts[2].Equals("install", StringComparison.OrdinalIgnoreCase)
                || parts[2].Equals("remove", StringComparison.OrdinalIgnoreCase)))
            {
                try { SpeechComponentIdentity.ValidateToken(parts[3]); }
                catch (ArgumentException) { return new(AppearanceCommandOperation.Clarify, Error: ComponentSyntax); }
                return new(AppearanceCommandOperation.Set, Component: new(
                    parts[2].Equals("install", StringComparison.OrdinalIgnoreCase)
                        ? SpeechComponentOperation.Prepare : SpeechComponentOperation.Remove, parts[3]));
            }
            return new(AppearanceCommandOperation.Clarify, Error: ComponentSyntax);
        }
        if (text.Equals("get settings.speech-audio.input.components", StringComparison.OrdinalIgnoreCase)
            || text.Equals("status settings.speech-audio.input.components", StringComparison.OrdinalIgnoreCase)) { return new(AppearanceCommandOperation.Get); }
        if (text.Equals("confirm settings.speech-audio.input.components", StringComparison.OrdinalIgnoreCase))
        { return new(AppearanceCommandOperation.Set, ReviewDecision: true); }
        if (text.Equals("cancel settings.speech-audio.input.components", StringComparison.OrdinalIgnoreCase))
        { return new(AppearanceCommandOperation.Set, ReviewDecision: false); }
        const string prefix = "set settings.speech-audio.input.components to ";
        if (text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            var parts = text[prefix.Length..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 3 && parts[0] is (SpeechInputProfileCatalogue.WindowsProfileId or SpeechInputProfileCatalogue.NativeWakeProfileId)
                && Enum.TryParse<SpeechInputResource>(parts[1], ignoreCase: true, out var resource) && Enum.IsDefined(resource)
                && Enum.TryParse<SpeechInputResidency>(parts[2], ignoreCase: true, out var residency) && Enum.IsDefined(residency)
                && string.Equals(parts[1], resource.ToString(), StringComparison.OrdinalIgnoreCase)
                && string.Equals(parts[2], residency.ToString(), StringComparison.OrdinalIgnoreCase))
            { return new(AppearanceCommandOperation.Set, new(parts[0], resource, residency)); }
        }
        return new(AppearanceCommandOperation.Clarify, Error: Syntax);
    }
}
using System.Globalization;
using System.Text.RegularExpressions;
using Kora.Application.Configuration;
using Kora.Core.Providers;

namespace Kora.Application.Presentation;

/// <summary>Short spoken and visual model-selection text. Labels are inert provider data; identifiers are never spoken.</summary>
internal static partial class ModelSelectionText
{
    internal const int SpokenPageSize = 6;
    internal const string SuggestionWaiting = "A model change was suggested for this session. Say or type '"
        + Kora.Core.Tools.SessionModelProposal.ReviewPhrase + "' to hear it before you confirm.";

    public static string SpokenService(ProviderService service) => service switch
    {
        ProviderService.Local => "on-device",
        ProviderService.Copilot => "Copilot",
        ProviderService.Claude => "Claude",
        ProviderService.Codex => "Codex",
        _ => throw new ArgumentOutOfRangeException(nameof(service)),
    };

    public static string Reason(ProviderService service, ProviderSelectionAvailability availability)
    {
        var name = service == ProviderService.Unset ? string.Empty : SettingsText.Service(service);
        return availability switch
        {
            ProviderSelectionAvailability.Available => "it is available",
            ProviderSelectionAvailability.ServiceUnset => "no AI service is selected",
            ProviderSelectionAvailability.NoSavedChoice => "no default " + name + " model is saved",
            ProviderSelectionAvailability.SessionChoiceConflict => "this session's saved model choices don't match its service",
            ProviderSelectionAvailability.LocalNotInstalled => "Ollama isn't installed or couldn't be confirmed",
            ProviderSelectionAvailability.ServiceUnavailable => service == ProviderService.Local
                ? "no on-device model is ready" : name + " isn't available to me yet",
            ProviderSelectionAvailability.SignInRequired => "you need to sign in to " + name,
            ProviderSelectionAvailability.CatalogueExpired => name + "'s model list is out of date",
            ProviderSelectionAvailability.AccountChanged => "your " + name + " account changed",
            ProviderSelectionAvailability.ModelNotOffered => name + " no longer offers that model",
            ProviderSelectionAvailability.OptionNotOffered => "that model no longer offers the saved effort or context size",
            ProviderSelectionAvailability.CatalogueChanged => name + "'s model list changed since it was chosen",
            ProviderSelectionAvailability.ModelChanged => name + " changed that model's options or limits since it was chosen",
            ProviderSelectionAvailability.OnDeviceOnly => OnDeviceOnlyReason,
            _ => throw new ArgumentOutOfRangeException(nameof(availability)),
        };
    }

    internal const string OnDeviceOnlyReason = "this session uses on-device models only";

    internal const string OnlineServicesRecovery =
        "Choose an online model in this chat's model picker. Independent host restrictions still apply.";

    internal const string HostedProcessingDisclosure =
        "This chat will use an online service. Future sends may include earlier messages you wrote in this chat, "
        + "including messages previously processed only on this device. Local-model answers and protected sources stay excluded. "
        + "Changing the model sends nothing and leaves your app defaults unchanged.";

    internal const string OnDeviceOnlyRecovery = "Choose an on-device model instead. " + OnlineServicesRecovery;

    internal const string OnDeviceModelRecovery =
        "Make sure Ollama is running and has at least one model downloaded. To install one, use Readiness in Settings.";

    public static string Recovery(ProviderService service, ProviderSelectionAvailability availability)
    {
        var name = service == ProviderService.Unset ? string.Empty : SettingsText.Service(service);
        return availability switch
        {
            ProviderSelectionAvailability.Available => string.Empty,
            ProviderSelectionAvailability.ServiceUnset => "Choose a service in Settings, Models.",
            ProviderSelectionAvailability.SessionChoiceConflict => "Use the app defaults for this session in Sessions.",
            ProviderSelectionAvailability.LocalNotInstalled => "Open Settings, Readiness and choose Install from the on-device AI model's actions menu when offered. Review and confirm the installation separately.",
            ProviderSelectionAvailability.ServiceUnavailable => service == ProviderService.Local
                ? OnDeviceModelRecovery : "Choose another service.",
            ProviderSelectionAvailability.SignInRequired => $"Sign in under Settings, Models, {name}.",
            ProviderSelectionAvailability.CatalogueExpired => "Refresh " + name + " in Settings, Models.",
            ProviderSelectionAvailability.OnDeviceOnly => OnDeviceOnlyRecovery,
            _ => "Choose a " + name + " model in Settings, Models. Say 'what " + SpokenService(service) + " models are available' to hear them.",
        };
    }

    public static string Unavailable(string subject, ProviderService service, ProviderSelectionAvailability availability) =>
        subject + " isn't available because " + Reason(service, availability) + ". " + Recovery(service, availability);

    public static string ChatRecovery(ProviderService service, ProviderSelectionAvailability availability)
    {
        const string Choose = "Choose an available model in this chat's model picker.";
        return availability switch
        {
            ProviderSelectionAvailability.SignInRequired or ProviderSelectionAvailability.CatalogueExpired
                or ProviderSelectionAvailability.LocalNotInstalled => Recovery(service, availability) + " " + Choose,
            ProviderSelectionAvailability.ServiceUnavailable when service == ProviderService.Local => OnDeviceModelRecovery + " " + Choose,
            ProviderSelectionAvailability.OnDeviceOnly => OnDeviceOnlyRecovery,
            _ => Choose,
        };
    }

    /// <summary>
    /// An online service's picker status in a chat restricted to on-device models. The service's own problem, such as a
    /// missing sign-in, comes first because it also needs fixing; the chat's restriction and how to lift it follow.
    /// </summary>
    public static string OnlineServiceInOnDeviceChat(ProviderService service, ProviderSelectionAvailability own, string? issue = null)
    {
        if (issue is not null) { return issue + " This session also uses on-device models only. Choose an on-device model."; }
        var name = SettingsText.Service(service);
        if (own == ProviderSelectionAvailability.NoSavedChoice)
        { return name + " can't be used in this session because it uses on-device models only. " + OnlineServicesRecovery; }
        return Unavailable(name, service, own) + " This session also uses on-device models only. " + OnlineServicesRecovery;
    }

    /// <summary>
    /// Plain wording for provider notices shown with a model. A published "planned deprecation date" sentence becomes a
    /// short retirement date in the user's date format; anything else is shown unchanged.
    /// </summary>
    public static string? Notice(string? notice, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        if (notice is null) { return null; }
        return PlannedDeprecation().Replace(notice, match =>
            DateOnly.TryParseExact(match.Groups["date"].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                ? "Retiring on " + LocalTimeDisplay.FormatDate(date, culture) + "."
                : match.Value);
    }

    // One sentence naming the model, without crossing an earlier sentence's ". " boundary; model names may contain dots.
    [GeneratedRegex(@"(?<=^|\.\s)(?:(?!\.\s).)+? has a planned deprecation date of (?<date>\d{4}-\d{2}-\d{2})\.?",
        RegexOptions.CultureInvariant, 1000)]
    private static partial Regex PlannedDeprecation();

    /// <summary>
    /// Describes only choice-level problems; service-level states are reported by the service status itself. A changed
    /// notice or cost on a still-available choice is a non-blocking notice.
    /// </summary>
    public static string SavedChoice(ProviderService service, ProviderSelectionAvailability? availability, bool presentationChanged = false) => availability switch
    {
        ProviderSelectionAvailability.NoSavedChoice => " No default model is saved for this service yet.",
        ProviderSelectionAvailability.AccountChanged or ProviderSelectionAvailability.ModelNotOffered
            or ProviderSelectionAvailability.OptionNotOffered or ProviderSelectionAvailability.CatalogueChanged
            or ProviderSelectionAvailability.ModelChanged
            or ProviderSelectionAvailability.CatalogueExpired => " " + Unavailable("The saved model", service, availability.Value),
        ProviderSelectionAvailability.Available when presentationChanged => " " + ChangedNotice("The saved model"),
        _ => string.Empty,
    };

    /// <summary>True when the chat's available effective model has a changed notice or cost since it was chosen.</summary>
    public static bool ChangedSinceChosen(SessionProviderDraft draft) =>
        ProviderProfileRules.PresentationChanged(draft.Effective, draft.Observation.For(draft.EffectiveService), draft.ObservedAt);

    private static string ChangedNotice(string subject) =>
        subject + "'s notice or cost changed since you chose it. It is still available; review it in the model list.";

    public static string Services(ProviderSelectionSnapshot snapshot, bool onDeviceOnlyChat = false)
    {
        var parts = ProviderProfileRules.ActiveServices.Select(service =>
        {
            var state = ProviderProfileRules.Explain(service, null, snapshot.Observation, snapshot.ObservedAt);
            return SettingsText.Service(service) + ": " + (state == ProviderSelectionAvailability.NoSavedChoice
                ? Count(snapshot.Models(service).Count) : Reason(service, state)) + ".";
        });
        return "AI services. " + string.Join(' ', parts) + " Default service: " + SettingsText.Service(snapshot.App.Service) + "."
            + (onDeviceOnlyChat ? " " + OnDeviceOnlyChatNote + " online services." : string.Empty);
    }

    private const string OnDeviceOnlyChatNote = "This session uses on-device models only, so it can't use";

    /// <summary>
    /// One spoken page of a service's models, pinned models first in pin order. An on-device-only chat hears that it
    /// can't use a hosted service's models; the list itself is unchanged.
    /// </summary>
    public static (string Text, int? Next) Models(ProviderSelectionSnapshot snapshot, ProviderService service, int offset, PinnedModels? pins,
        bool onDeviceOnlyChat = false)
    {
        var (text, next) = ModelPage(snapshot, service, offset, pins);
        return onDeviceOnlyChat && SessionProviderProfileConfigurationService.IsHosted(service)
            ? (text + " " + OnDeviceOnlyChatNote + " these.", next) : (text, next);
    }

    /// <summary>Orders models with pinned ones first, in pin order, keeping catalogue order otherwise.</summary>
    internal static IEnumerable<T> PinnedFirst<T>(IEnumerable<T> items, PinnedModels? pins, Func<T, (ProviderService Service, ProviderChoiceId Id)> key) =>
        items.Select((item, index) => (Item: item, Index: index)).OrderBy(entry =>
        {
            var (service, id) = key(entry.Item);
            var pinned = pins?.For(service) ?? [];
            for (var rank = 0; rank < pinned.Count; rank++) { if (pinned[rank] == id) { return rank; } }
            return int.MaxValue;
        }).ThenBy(entry => entry.Index).Select(entry => entry.Item);

    private static (string Text, int? Next) ModelPage(ProviderSelectionSnapshot snapshot, ProviderService service, int offset, PinnedModels? pins)
    {
        var name = SettingsText.Service(service);
        var state = ProviderProfileRules.Explain(service, null, snapshot.Observation, snapshot.ObservedAt);
        if (state != ProviderSelectionAvailability.NoSavedChoice)
        { return (Unavailable(name + "'s model list", service, state), null); }
        IReadOnlyList<ProviderCatalogueModel> models = [.. PinnedFirst(snapshot.Models(service), pins, model => (service, model.Id))];
        if (models.Count == 0) { return (name + " currently offers no models.", null); }
        if (offset >= models.Count) { return ("No more " + name + " models.", null); }
        var page = models.Skip(offset).Take(SpokenPageSize).Select(model => model.Label).ToArray();
        var remaining = models.Count - offset - page.Length;
        var text = (offset == 0 ? name + " models: " : "More " + name + " models: ") + string.Join(", ", page) + ".";
        return remaining == 0 ? (text, null)
            : (text + " And " + remaining.ToString(CultureInfo.InvariantCulture) + " more; say 'more " + SpokenService(service) + " models'.",
                offset + page.Length);
    }

    public static string DefaultModel(ProviderSelectionSnapshot snapshot, ProviderService service)
    {
        var name = SettingsText.Service(service);
        return snapshot.DefaultModel(service) is { } model
            ? "Your default " + name + " model is " + Describe(model, snapshot.App.For(service)!) + "."
            : Unavailable("Your default " + name + " model", service, snapshot.Explain(service));
    }

    public static string ChatModel(SessionProviderDraft draft)
    {
        if (draft.Saved.Held)
        {
            return SessionProviderProfileConfigurationService.RequiresFreshPick(draft) ? FreshPickRequired(draft)
                : "This session's last model change could not be confirmed. Inspect its saved choice in Sessions before changing it again. Nothing was retried.";
        }
        var service = draft.EffectiveService;
        if (draft.Availability is ProviderSelectionAvailability.ServiceUnset or ProviderSelectionAvailability.NoSavedChoice)
        { return "No model is selected for this session. Choose one from the model picker. Choosing a model doesn't send a message."; }
        if (draft.Availability != ProviderSelectionAvailability.Available)
        { return "This session's model isn't available because " + Reason(service, draft.Availability) + ". " + ChatRecovery(service, draft.Availability); }
        // Inspection derives Effective from the same Available verdict.
        var tuple = draft.Effective!;
        var model = draft.Observation.For(service).Models.Single(item => item.Id == tuple.Model);
        var explicitChoice = draft.Saved.Desired.Service is not null || draft.Saved.Desired.Binding is not null;
        return "This session uses " + SettingsText.Service(service) + " " + Describe(model, tuple)
            + (explicitChoice ? ", set for this session." : ", saved for this chat.")
            + (ChangedSinceChosen(draft) ? " " + ChangedNotice("This model") : string.Empty);
    }

    /// <summary>Shows the unconfirmed saved choice as data only; it isn't used until the user picks a model again.</summary>
    internal static string FreshPickRequired(SessionProviderDraft draft)
    {
        var desired = draft.Saved.Desired;
        var service = desired.EffectiveService(draft.App);
        var saved = service == ProviderService.Unset ? "no model"
            : SettingsText.Service(service) + (desired.Model is { } id
                ? " " + (draft.Observation.For(service).Models.FirstOrDefault(model => model.Id == id)?.Label ?? id.Value)
                : " starting model");
        return "Kora couldn't confirm this chat's last model change, so it won't use the saved choice (" + saved + ")."
            + " Choose a model from the model picker to keep chatting. Choosing a model doesn't send a message.";
    }

    /// <summary>Acknowledges a pin or unpin; failures say nothing was changed.</summary>
    public static string PinOutcome(PinnedModelChange outcome, string label, ProviderService service) => outcome switch
    {
        PinnedModelChange.Pinned => "Pinned " + label + " for " + SettingsText.Service(service) + ".",
        PinnedModelChange.Unpinned => "Unpinned " + label + ".",
        PinnedModelChange.AlreadyPinned => label + " is already pinned.",
        PinnedModelChange.NotPinned => label + " isn't pinned.",
        PinnedModelChange.Full => SettingsText.Service(service) + " already has "
            + PinnedModels.MaximumPerService.ToString(CultureInfo.InvariantCulture) + " pinned models. Unpin one first. Nothing was pinned.",
        PinnedModelChange.Unreadable => PinnedModelService.UnreadableText,
        PinnedModelChange.NotSaved => "Pinned models couldn't be saved. Nothing was changed.",
        _ => throw new ArgumentOutOfRangeException(nameof(outcome)),
    };

    private static string Describe(ProviderCatalogueModel model, ProviderProfileTuple tuple)
    {
        var reasoning = model.Reasoning.Single(option => option.Id == tuple.Reasoning);
        var context = model.Context.Single(option => option.Id == tuple.Context);
        var conversationSize = tuple.Service == ProviderService.Local && context.Id.Value is "bounded"
            ? "limited by the app" : context.Label;
        return model.Label + " with thinking level " + reasoning.Label + " and conversation size " + conversationSize;
    }

    private static string Count(int count) => count == 1 ? "1 model" : count.ToString(CultureInfo.InvariantCulture) + " models";
}

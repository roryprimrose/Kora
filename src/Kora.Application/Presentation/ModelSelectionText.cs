using System.Globalization;
using Kora.Application.Configuration;
using Kora.Core.Providers;

namespace Kora.Application.Presentation;

/// <summary>Short spoken and visual model-selection text. Labels are inert provider data; identifiers are never spoken.</summary>
internal static class ModelSelectionText
{
    internal const int SpokenPageSize = 6;
    internal const string SuggestionWaiting = "A model change was suggested for this chat. Say or type '"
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
            ProviderSelectionAvailability.SessionChoiceConflict => "this chat's saved model choices don't match its service",
            ProviderSelectionAvailability.LocalNotInstalled => "Ollama isn't installed or couldn't be confirmed",
            ProviderSelectionAvailability.ServiceUnavailable => service == ProviderService.Local
                ? "no admitted on-device model is ready" : name + " isn't available in Kora yet",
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

    internal const string OnDeviceOnlyReason = "this chat uses on-device models only";

    // Seeded chats keep their mode, so a new chat is the reliable way to pick up a changed provider mode.
    internal const string OnDeviceOnlyRecovery = "Say 'use on-device for this chat' or choose an on-device model, "
        + "or change the provider mode in Settings, Providers and start a new chat.";

    public static string Recovery(ProviderService service, ProviderSelectionAvailability availability)
    {
        var name = service == ProviderService.Unset ? string.Empty : SettingsText.Service(service);
        return availability switch
        {
            ProviderSelectionAvailability.Available => string.Empty,
            ProviderSelectionAvailability.ServiceUnset => "Choose a service in Settings, Providers.",
            ProviderSelectionAvailability.SessionChoiceConflict => "Use the app defaults for this chat in Sessions.",
            ProviderSelectionAvailability.LocalNotInstalled => "Install Ollama, then review on-device setup in Settings, Providers.",
            ProviderSelectionAvailability.ServiceUnavailable => service == ProviderService.Local
                ? "Review the on-device runtime in Settings, Providers." : "Choose another service.",
            ProviderSelectionAvailability.SignInRequired => "Sign in under Settings, Providers, Accounts.",
            ProviderSelectionAvailability.CatalogueExpired => "Refresh " + name + " in Settings, Providers.",
            ProviderSelectionAvailability.OnDeviceOnly => OnDeviceOnlyRecovery,
            _ => "Choose a " + name + " model in Settings, Providers. Say 'what " + SpokenService(service) + " models are available' to hear them.",
        };
    }

    public static string Unavailable(string subject, ProviderService service, ProviderSelectionAvailability availability) =>
        subject + " isn't available because " + Reason(service, availability) + ". " + Recovery(service, availability);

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
        var parts = Enum.GetValues<ProviderService>().Where(service => service != ProviderService.Unset).Select(service =>
        {
            var state = ProviderProfileRules.Explain(service, null, snapshot.Observation, snapshot.ObservedAt);
            return SettingsText.Service(service) + ": " + (state == ProviderSelectionAvailability.NoSavedChoice
                ? Count(snapshot.Models(service).Count) : Reason(service, state)) + ".";
        });
        return "AI services. " + string.Join(' ', parts) + " Default service: " + SettingsText.Service(snapshot.App.Service) + "."
            + (onDeviceOnlyChat ? " " + OnDeviceOnlyChatNote + " online services." : string.Empty);
    }

    private const string OnDeviceOnlyChatNote = "This chat uses on-device models only, so it can't use";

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
        if (draft.Saved.Held) { return "This chat's last model change is awaiting inspection in Sessions. Nothing was retried."; }
        var service = draft.EffectiveService;
        if (draft.Availability != ProviderSelectionAvailability.Available)
        { return Unavailable("This chat's model", service, draft.Availability); }
        // Inspection derives Effective from the same Available verdict.
        var tuple = draft.Effective!;
        var model = draft.Observation.For(service).Models.Single(item => item.Id == tuple.Model);
        var explicitChoice = draft.Saved.Desired.Service is not null || draft.Saved.Desired.Binding is not null;
        return "This chat uses " + SettingsText.Service(service) + " " + Describe(model, tuple)
            + (explicitChoice ? ", set for this chat." : ", the app default.")
            + (ChangedSinceChosen(draft) ? " " + ChangedNotice("This model") : string.Empty);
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

    private static string Describe(ProviderCatalogueModel model, ProviderProfileTuple tuple) =>
        model.Label + " with " + model.Reasoning.Single(option => option.Id == tuple.Reasoning).Label
        + " and " + model.Context.Single(option => option.Id == tuple.Context).Label;

    private static string Count(int count) => count == 1 ? "1 model" : count.ToString(CultureInfo.InvariantCulture) + " models";
}

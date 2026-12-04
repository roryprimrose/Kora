using System.Globalization;
using Kora.Application.Configuration;
using Kora.Core.Providers;

namespace Kora.Application.Presentation;

/// <summary>Builds composer picker presentation from one inspected draft. Display only; picks are planned by the session owner.</summary>
internal static class ChatModelPicker
{
    private static readonly ProviderService[] Order =
        [ProviderService.Local, ProviderService.Copilot, ProviderService.Claude, ProviderService.Codex];

    public static string ChipLabel(SessionProviderDraft? draft)
    {
        if (draft is null) { return "Model"; }
        if (draft.Saved.Held) { return "Model change held"; }
        if (draft.Availability != ProviderSelectionAvailability.Available) { return "Model unavailable"; }
        // Inspection derives Effective from the same Available verdict.
        var tuple = draft.Effective!;
        var model = draft.Observation.For(tuple.Service).Models.Single(item => item.Id == tuple.Model);
        return ShortService(tuple.Service) + " · " + model.Label + " · " + model.Reasoning.Single(option => option.Id == tuple.Reasoning).Label;
    }

    public static IReadOnlyList<ChatModelGroup> Build(SessionProviderDraft draft, string? search)
    {
        var query = search?.Trim() ?? string.Empty;
        var groups = new List<ChatModelGroup>();
        foreach (var service in Order)
        {
            var title = SettingsText.Service(service) + (service == ProviderService.Local ? " · On this device" : " · Online");
            var state = ProviderProfileRules.Explain(service, null, draft.Observation, draft.ObservedAt);
            var listable = state == ProviderSelectionAvailability.NoSavedChoice;
            var appTuple = draft.App.For(service);
            var appState = ProviderProfileRules.Explain(service, appTuple, draft.Observation, draft.ObservedAt);
            var rows = new List<ChatModelRow>();
            if (query.Length == 0) { rows.Add(AppDefaultRow(draft, service, appTuple, appState)); }
            if (listable)
            {
                rows.AddRange(draft.Observation.For(service).Models
                    .Where(model => query.Length == 0 || model.Label.Contains(query, StringComparison.OrdinalIgnoreCase)
                        || model.Id.Value.Contains(query, StringComparison.OrdinalIgnoreCase))
                    .Select(model => ModelRow(draft, service, model,
                        appState == ProviderSelectionAvailability.Available && appTuple!.Model == model.Id)));
            }
            if (query.Length != 0 && rows.Count == 0) { continue; }
            groups.Add(new(service, title, listable ? null : ModelSelectionText.Unavailable(SettingsText.Service(service), service, state), rows));
        }
        return groups;
    }

    private static ChatModelRow AppDefaultRow(SessionProviderDraft draft, ProviderService service, ProviderProfileTuple? appTuple,
        ProviderSelectionAvailability appState)
    {
        var available = appState == ProviderSelectionAvailability.Available;
        var label = available
            ? "App default · " + draft.Observation.For(service).Models.Single(model => model.Id == appTuple!.Model).Label
            : "App default · unavailable: " + ModelSelectionText.Reason(service, appState);
        var current = draft.Availability == ProviderSelectionAvailability.Available && draft.Saved.Desired.Binding is null
            && draft.EffectiveService == service;
        return new(service, null, label, null, string.Empty, current, available);
    }

    private static ChatModelRow ModelRow(SessionProviderDraft draft, ProviderService service, ProviderCatalogueModel model, bool appDefault)
    {
        var badges = new List<string>();
        if (model.CostMultiplier is { } cost) { badges.Add(cost.ToString("0.##", CultureInfo.InvariantCulture) + "×"); }
        if (appDefault) { badges.Add("App default"); }
        var current = draft.Effective is { } effective && effective.Service == service && effective.Model == model.Id;
        if (current) { badges.Add("Current"); }
        return new(service, model, model.Label, model.Notice, string.Join(" · ", badges), current, true);
    }

    private static string ShortService(ProviderService service) => service == ProviderService.Local ? "On-device" : SettingsText.Service(service);
}

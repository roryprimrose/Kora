using Kora.Core.Providers;

namespace Kora.Application.Configuration;

public static class RequestOnlyModelSelection
{
    public static ProviderProfileTuple Resolve(SessionProviderDraft draft, ModelChangeCommand command)
    {
        if (command.Kind != ModelChangeKind.RequestOnly || draft.Saved.Held)
        { throw new InvalidOperationException("The session's model settings cannot be used. Open its model settings and inspect the saved state before requesting a review."); }
        var services = new[] { ProviderService.Local, ProviderService.Copilot, ProviderService.Claude };
        var candidates = services.Where(service => (command.Service is null || command.Service == service)
            && ProviderProfileRules.Explain(service, null, draft.Observation, draft.ObservedAt)
                == ProviderSelectionAvailability.NoSavedChoice)
            .SelectMany(service => draft.Observation.For(service).Models.Select(model => (Service: service, Model: model))).ToArray();
        var named = ProviderSpokenNames.MatchModels(command.Name!, candidates.Select(candidate => candidate.Model));
        var matches = candidates.Where(candidate => named.Any(model => ReferenceEquals(model, candidate.Model))).ToArray();
        if (matches.Length != 1)
        {
            throw new InvalidOperationException(matches.Length == 0
                ? "That model isn't available in the current model lists. Open the model picker to inspect the available models; nothing was sent."
                : "More than one model matches. Use its full name and 'from Copilot', 'from Claude' or 'from on-device' to identify one; nothing was sent.");
        }
        var chosen = matches[0];
        if (draft.OnDeviceOnly && chosen.Service != ProviderService.Local)
        { throw new InvalidOperationException("This session uses on-device models only. Choose an on-device model, or separately review changing this session's processing; nothing was sent."); }
        var reasoning = Option(command.Option, chosen.Model.Reasoning, "effort");
        var context = Option(command.RequestContext, chosen.Model.Context, "context");
        var catalogue = draft.Observation.For(chosen.Service);
        return new(chosen.Service, catalogue.Account!, catalogue.Revision, chosen.Model.Id, reasoning.Id, context.Id);
    }

    private static ProviderProfileOption Option(string? name, IReadOnlyList<ProviderProfileOption> options, string kind)
    {
        var matches = name is null ? options : ProviderSpokenNames.MatchOptions(name, options);
        if (matches.Count == 1) { return matches[0]; }
        throw new InvalidOperationException("Choose the " + kind + " explicitly: " + string.Join(", ", options.Select(option => option.Label))
            + ". Use 'with <effort> effort and <size> context' before 'for this request only', or use the existing This request only controls. Nothing was sent.");
    }
}

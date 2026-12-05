using System.Globalization;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Microsoft.Copilot.Rpc;

namespace Kora.Windows.Dependencies;

/// <summary>Maps authenticated Copilot SDK model metadata into the portable catalogue without changing selection authority.</summary>
internal static class CopilotCatalogueModels
{
    internal static readonly ProviderChoiceId Default = new("default");

    internal static bool IsEligible(Model model) => model.Policy?.State == ModelPolicyState.Enabled
        && model.Capabilities?.Limits?.MaxContextWindowTokens is > 0;

    internal static ProviderCatalogueModel Create(Model model, HostRevision revision, ProviderAccountId account)
    {
        var id = new ProviderChoiceId(model.Id);
        var reasoning = Reasoning(model);
        ProviderProfileOption[] context = [new(Default, "Provider default", true)];
        var binding = ProviderModelBinding.Compute(ProviderService.Copilot, account, id, reasoning, context, Constraints(model));
        return new(id, string.IsNullOrWhiteSpace(model.Name) ? model.Id : model.Name,
            new(ModelProviderIdentity.Copilot, ProviderStableIdentity.Model(binding), revision),
            reasoning, context, binding, Notice(model), Cost(model.Billing?.Multiplier));
    }

    // Admission facts the runtime relies on; the name, advisories and billing multiplier are display-only.
    private static string[] Constraints(Model model)
    {
        var limits = model.Capabilities!.Limits!;
        var vision = CopilotVision.From(model.Capabilities) is null ? "none"
            : FormattableString.Invariant($"{limits.Vision!.MaxPromptImages}x{limits.Vision.MaxPromptImageSize}");
        return [FormattableString.Invariant($"context-window={limits.MaxContextWindowTokens}"),
            "default-effort=" + (model.DefaultReasoningEffort ?? string.Empty), "vision=" + vision];
    }

    private static ProviderProfileOption[] Reasoning(Model model)
    {
        if (model.SupportedReasoningEfforts is not { Count: > 0 } efforts) { return [new(Default, "Provider default", true)]; }
        var preferred = string.IsNullOrWhiteSpace(model.DefaultReasoningEffort)
            ? "Provider default" : "Provider default (" + EffortLabel(model.DefaultReasoningEffort) + ")";
        return [new(Default, preferred, false), .. efforts.Select(effort =>
        {
            ProviderProfileRules.ValidateId(effort);
            return new ProviderProfileOption(new(effort), EffortLabel(effort), false);
        })];
    }

    private static string EffortLabel(string effort) => effort switch
    {
        "low" => "Low",
        "medium" => "Medium",
        "high" => "High",
        "xhigh" => "Extra high",
        "max" => "Max",
        _ => effort,
    };

    private static string? Notice(Model model)
    {
        IEnumerable<string?> parts = [model.WarningText?.DataRetention,
            .. model.WarningMessages?.Select(message => message?.Message) ?? [],
            .. model.InfoMessages?.Select(message => message?.Message) ?? []];
        var text = string.Join(' ', parts.SelectMany(part => part?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) ?? []));
        return text.Length == 0 ? null : text;
    }

    // The shortest round-trip text is the provider's published value; a direct cast retains binary noise.
    private static decimal? Cost(double? multiplier) => multiplier switch
    {
        null => null,
        >= 0 and <= ProviderProfileRules.MaximumCostMultiplier => decimal.Parse(
            multiplier.Value.ToString("R", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture),
        _ => throw new InvalidDataException("The Copilot billing multiplier is outside its supported bound."),
    };
}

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

    // Context option IDs equal the SDK's ContextTier wire values, so the request value is the exact saved ID.
    internal static readonly ProviderChoiceId LongContext = new(Microsoft.Copilot.ContextTier.LongContext.Value);

    // models.list returns available models. Policy is optional, but a supplied policy must affirm enablement.
    internal static bool IsEligible(Model model) => model.Capabilities?.Limits?.MaxContextWindowTokens is > 0
        && (model.Policy is null || model.Policy.State == ModelPolicyState.Enabled);

#if DEBUG
    // Diagnostic labels only. Never use this list for selection or emit arbitrary provider text.
    private static readonly string[] ComparisonLabels =
    [
        "Claude Opus 5.5", "Claude Sonnet 5.5", "Claude Sonnet 5", "Claude Haiku 5.5", "Claude Haiku 4.5",
        "GPT-6.3 Astra", "GPT-6.2 Sol", "GPT-6.2 Astra", "GPT-6.1 Sol", "GPT-6.1 Terra", "GPT-6 Luna",
        "GPT-6 Astra", "GPT-6 Sol", "GPT-5.6 Sol", "GPT-5.6 Sol Fast (Internal only)", "GPT-5.6 Luna", "GPT-5.3-Codex",
        "MAI Code 2.1 (Early Access)", "MAI Code 2", "MAI Code 2 Flash", "Gemini 4 Carbon", "Gemini 4 Neon",
        "Gemini 4 Hydrogen", "Grok 4.7", "Copilot Fusion",
    ];

    private static readonly string[] ComparisonIds = ComparisonLabels
        .Select(label => label.Split(" (", StringSplitOptions.None)[0].ToLowerInvariant().Replace(' ', '-'))
        .SelectMany(id => new[] { id, id.Replace('.', '-') }).ToArray();

    internal static (string? Id, string? Label, string Policy, long? Context) ComparisonFields(Model model)
    {
        var state = model.Policy?.State;
        var policy = state is null ? "NotSupplied" : state is { Value.Length: 0 } ? "Incomplete"
            : state == ModelPolicyState.Enabled ? "Enabled"
            : state == ModelPolicyState.Disabled ? "Disabled" : state == ModelPolicyState.Unconfigured ? "Unconfigured" : "Other";
        var context = model.Capabilities?.Limits?.MaxContextWindowTokens;
        return (Array.Find(ComparisonIds, id => string.Equals(id, model.Id, StringComparison.Ordinal)),
            Array.Find(ComparisonLabels, label => string.Equals(label, model.Name, StringComparison.OrdinalIgnoreCase)),
            policy, context is >= 0 and <= int.MaxValue ? context : null);
    }
#endif

    internal static ProviderCatalogueModel Create(Model model, HostRevision revision, ProviderAccountId account)
    {
        var id = new ProviderChoiceId(model.Id);
        var reasoning = Reasoning(model);
        var context = Context(model);
        var binding = ProviderModelBinding.Compute(ProviderService.Copilot, account, id, reasoning, context, Constraints(model));
        return new(id, string.IsNullOrWhiteSpace(model.Name) ? model.Id : model.Name,
            new(ModelProviderIdentity.Copilot, ProviderStableIdentity.Model(binding), revision),
            reasoning, context, binding, Notice(model, context), Cost(model.Billing?.Multiplier));
    }

    /// <summary>
    /// The runtime's currently advertised option for a saved context choice, or null when that exact choice is no longer
    /// advertised or the model's tier metadata is malformed.
    /// </summary>
    internal static ProviderProfileOption? AdvertisedContext(Model model, ProviderChoiceId choice)
    {
        try { return Context(model).SingleOrDefault(option => option.Id == choice); }
        catch (InvalidDataException) { return null; }
    }

    /// <summary>
    /// Copilot models carry their context tiers in token pricing. A model without long-context pricing keeps the single
    /// provider-managed option and sends no tier; a tiered model offers each tier as an exact option with its prompt budget.
    /// </summary>
    private static ProviderProfileOption[] Context(Model model)
    {
        var prices = model.Billing?.TokenPrices;
        if (prices?.LongContext is not { } extended) { return [new(Default, "Provider default", true, ProviderDefault: true)]; }
        var standard = PromptTokens(prices.MaxPromptTokens);
        var longer = PromptTokens(extended.MaxPromptTokens);
        if (longer <= standard) { throw new InvalidDataException("The Copilot long-context tier must exceed the default tier."); }
        var (standardLabel, longerLabel) = (TokenLabel(standard), TokenLabel(longer));
        if (string.Equals(standardLabel, longerLabel, StringComparison.Ordinal))
        { (standardLabel, longerLabel) = (ExactTokens(standard), ExactTokens(longer)); }
        return [new(Default, standardLabel, false, standard, ProviderDefault: true), new(LongContext, longerLabel, false, longer)];
    }

    private static int PromptTokens(long? tokens) => tokens is > 0 and <= int.MaxValue ? (int)tokens.Value
        : throw new InvalidDataException("A Copilot context tier needs a bounded positive prompt budget.");

    // Matches the "272K / 1M" convention: whole thousands below a million, then millions to one decimal place.
    private static string TokenLabel(int tokens)
    {
        if (tokens < 1000) { return ExactTokens(tokens); }
        var thousands = Math.Round(tokens / 1000m, MidpointRounding.AwayFromZero);
        return thousands < 1000 ? thousands.ToString("0", CultureInfo.InvariantCulture) + "K"
            : Math.Round(tokens / 1_000_000m, 1, MidpointRounding.AwayFromZero).ToString("0.#", CultureInfo.InvariantCulture) + "M";
    }

    private static string ExactTokens(int tokens) => tokens.ToString("N0", CultureInfo.InvariantCulture) + " tokens";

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
        if (model.SupportedReasoningEfforts is not { Count: > 0 } efforts) { return [new(Default, "Provider default", true, ProviderDefault: true)]; }
        var preferred = string.IsNullOrWhiteSpace(model.DefaultReasoningEffort)
            ? "Provider default" : "Provider default (" + EffortLabel(model.DefaultReasoningEffort) + ")";
        return [new(Default, preferred, false, ProviderDefault: true), .. efforts.Select(effort =>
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

    private static string? Notice(Model model, ProviderProfileOption[] context)
    {
        IEnumerable<string?> parts = [model.WarningText?.DataRetention,
            .. model.WarningMessages?.Select(message => message?.Message) ?? [],
            .. model.InfoMessages?.Select(message => message?.Message) ?? [],
            context.Length == 2 ? CostNotice(model.Billing!.TokenPrices!, context[0].Label, context[1].Label) : null];
        var text = string.Join(' ', parts.SelectMany(part => part?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) ?? []));
        return text.Length == 0 ? null : text;
    }

    // Display-only: long-context token prices relative to the default tier. Prices never affect binding or admission.
    private static string CostNotice(ModelBillingTokenPrices prices, string standard, string longer)
    {
        var input = PriceRatio(prices.InputPrice, prices.LongContext!.InputPrice);
        var output = PriceRatio(prices.OutputPrice, prices.LongContext.OutputPrice);
        var cost = (input, output) switch
        {
            (null, null) => null,
            ({ } both, { } same) when string.Equals(both, same, StringComparison.Ordinal) => both + " the " + standard + " price per token.",
            ({ } inputRatio, { } outputRatio) => inputRatio + " the " + standard + " input price and "
                + outputRatio + " its output price per token.",
            ({ } inputRatio, null) => inputRatio + " the " + standard + " input price per token.",
            (null, { } outputRatio) => outputRatio + " the " + standard + " output price per token.",
        };
        return cost is null ? longer + " context may cost more than " + standard + "." : longer + " context costs " + cost;
    }

    private static string? PriceRatio(double? standard, double? longer)
    {
        if (standard is { } a && (!double.IsFinite(a) || a < 0) || longer is { } b && (!double.IsFinite(b) || b < 0))
        { throw new InvalidDataException("Copilot token prices must be finite non-negative values."); }
        if (standard is not > 0 || longer is null) { return null; }
        var ratio = longer.Value / standard.Value;
        if (ratio > ProviderProfileRules.MaximumCostMultiplier)
        { throw new InvalidDataException("The Copilot long-context price ratio is outside its supported bound."); }
        return ratio < 0.01 ? "under 0.01x" : Math.Round(ratio, 2, MidpointRounding.AwayFromZero).ToString("0.##", CultureInfo.InvariantCulture) + "x";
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

using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Kora.Core.Providers;

/// <summary>
/// Digest of everything that defines one catalogue model's selection semantics for one account: service, account,
/// exact model ID, each advertised option's request value and admission constraints the adapter supplies. Display
/// labels, notices, cost and other models are excluded, so unrelated catalogue changes keep a saved choice valid.
/// </summary>
public sealed record ProviderModelBinding
{
    public ProviderModelBinding(string digest)
    {
        if (!IsDigest(digest)) { throw new InvalidDataException("A per-model binding is an exact lowercase SHA-256 digest."); }
        Digest = digest;
    }

    public string Digest { get; }

    /// <summary>
    /// Computes the binding. <paramref name="constraints"/> are adapter-native admission facts such as token ceilings,
    /// modality or qualification evidence; each must be stable inert text and never display metadata.
    /// </summary>
    public static ProviderModelBinding Compute(ProviderService service, ProviderAccountId account, ProviderChoiceId model,
        IReadOnlyList<ProviderProfileOption> reasoning, IReadOnlyList<ProviderProfileOption> context,
        IReadOnlyList<string> constraints)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(model);
        IEnumerable<string> parts = ["kora.provider-model-binding.v1", service.ToString(), account.Value, model.Value,
            .. Options("reasoning", reasoning), .. Options("context", context), "constraints",
            constraints.Count.ToString(CultureInfo.InvariantCulture), .. constraints];
        return new(Hash(parts));
    }

    /// <summary>Display-only fingerprint of a model's notice and cost; it detects changes and never confers authority.</summary>
    public static string Presentation(ProviderCatalogueModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        return Hash(["kora.provider-model-presentation.v1", model.Notice ?? string.Empty,
            model.CostMultiplier?.ToString(CultureInfo.InvariantCulture) ?? string.Empty]);
    }

    internal static bool IsDigest(string? value) =>
        value is { Length: 64 } && value.All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static IEnumerable<string> Options(string name, IReadOnlyList<ProviderProfileOption> options) =>
        [name, options.Count.ToString(CultureInfo.InvariantCulture), .. options.SelectMany(option => new[]
        {
            option.Id.Value, option.ProviderManaged ? "managed" : "selectable",
            option.InputTokenLimit?.ToString(CultureInfo.InvariantCulture) ?? "-",
        })];

    private static string Hash(IEnumerable<string> parts) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', parts.Select(part =>
            part.Length.ToString(CultureInfo.InvariantCulture) + ":" + part)))));
}

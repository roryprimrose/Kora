using System.Text.RegularExpressions;

namespace Kora.Windows.Dependencies;

/// <summary>The public client ID of Kora's registered GitHub App; an identifier, never a secret.</summary>
public sealed partial class GitHubAppClientId
{
    public GitHubAppClientId(string value)
    {
        if (value is null || !Shape().IsMatch(value))
        { throw new InvalidDataException("The GitHub App client ID is missing or malformed."); }
        Value = value;
    }

    public string Value { get; }

    /// <summary>Returns <see langword="null"/> for an absent or malformed build value, which keeps sign-in unavailable.</summary>
    public static GitHubAppClientId? TryCreate(string? value) =>
        value is not null && Shape().IsMatch(value) ? new(value) : null;

    public override string ToString() => Value;

    [GeneratedRegex(@"^Iv[0-9A-Za-z.]{8,64}\z", RegexOptions.CultureInvariant, 100)]
    private static partial Regex Shape();
}

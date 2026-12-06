namespace Kora.Windows.Dependencies;

/// <summary>One model already installed in the running Ollama runtime.</summary>
public sealed record WindowsOllamaInstalledModel(string Name, string Digest)
{
    public const int MaximumNameLength = 128;

    /// <summary>Ollama model names use only letters, digits and . _ : / - and are at most 128 characters.</summary>
    public static bool IsValidName(string? name) =>
        name is { Length: > 0 and <= MaximumNameLength } && char.IsAsciiLetterOrDigit(name[0])
        && name.All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or ':' or '/' or '-');
}

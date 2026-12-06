namespace Kora.Core.Dependencies;

/// <summary>The one owner of reply-size bytes, labels and the saved text form.</summary>
public static class ModelReplySizes
{
    public const ModelReplySize Default = ModelReplySize.Medium;

    /// <summary>The largest turn budget any size selects.</summary>
    public const int MaximumOutputUtf8Bytes = 65_536;

    /// <summary>
    /// The on-device model's largest effective size. Extra large's script, result and answer would not fit beside the
    /// conversation's input in a typical on-device context window, so it works the same as Large there.
    /// </summary>
    public const ModelReplySize MaximumOnDevice = ModelReplySize.Large;

    public static IReadOnlyList<ModelReplySize> All { get; } =
        Array.AsReadOnly([ModelReplySize.Small, ModelReplySize.Medium, ModelReplySize.Large, ModelReplySize.ExtraLarge]);

    /// <summary>The complete UTF-8 bytes everything the model writes in one turn may use.</summary>
    public static int OutputUtf8Bytes(ModelReplySize size) => size switch
    {
        ModelReplySize.Small => 4_096,
        ModelReplySize.Medium => 8_192,
        ModelReplySize.Large => 32_768,
        ModelReplySize.ExtraLarge => MaximumOutputUtf8Bytes,
        _ => throw new ArgumentOutOfRangeException(nameof(size)),
    };

    /// <summary>The size a service actually uses; the on-device model caps Extra large at Large.</summary>
    public static ModelReplySize Effective(ModelReplySize size, ModelProviderIdentity provider)
    {
        _ = OutputUtf8Bytes(size);
        return provider == ModelProviderIdentity.Ollama && size > MaximumOnDevice ? MaximumOnDevice : size;
    }

    public static string Label(ModelReplySize size) => size switch
    {
        ModelReplySize.Small => "Small (4 KB)",
        ModelReplySize.Medium => "Medium (8 KB)",
        ModelReplySize.Large => "Large (32 KB)",
        ModelReplySize.ExtraLarge => "Extra large (64 KB)",
        _ => throw new ArgumentOutOfRangeException(nameof(size)),
    };

    public static string Format(ModelReplySize size) => size switch
    {
        ModelReplySize.Small => "small",
        ModelReplySize.Medium => "medium",
        ModelReplySize.Large => "large",
        ModelReplySize.ExtraLarge => "extra-large",
        _ => throw new ArgumentOutOfRangeException(nameof(size)),
    };

    /// <summary>Reads the exact saved form; anything else is malformed, never reinterpreted.</summary>
    public static ModelReplySize Parse(string text) => text switch
    {
        "small" => ModelReplySize.Small,
        "medium" => ModelReplySize.Medium,
        "large" => ModelReplySize.Large,
        "extra-large" => ModelReplySize.ExtraLarge,
        _ => throw new InvalidDataException("The saved longest-reply size is malformed."),
    };
}

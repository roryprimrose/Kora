using Kora.Core.Configuration;
using Kora.Core.Dependencies;

namespace Kora.Application.Configuration;

/// <summary>
/// The device-local longest-reply size for Claude and for the on-device model. Each conversation turn captures its
/// service's size when it starts, so a change applies to the next turn.
/// </summary>
public sealed class LocalModelReplySizePreferences
{
    private const string ClaudeFileName = "model-reply-size-claude.txt";
    private const string OnDeviceFileName = "model-reply-size-on-device.txt";
    private readonly IPreferenceStore store;

    public LocalModelReplySizePreferences(IApplicationDataPaths paths) : this(new LocalPreferenceStore(paths)) { }
    internal LocalModelReplySizePreferences(IPreferenceStore store) => this.store = store;

    /// <summary>The chosen size, or Medium when none is saved. A malformed saved value fails closed.</summary>
    public ModelReplySize Load(ModelProviderIdentity provider) =>
        store.ReadText(FileName(provider), 32) is { } text ? ModelReplySizes.Parse(text) : ModelReplySizes.Default;

    public void Save(ModelProviderIdentity provider, ModelReplySize size) =>
        store.WriteText(FileName(provider), ModelReplySizes.Format(size));

    /// <summary>The complete turn output budget a new turn of this service uses.</summary>
    public int CaptureOutputUtf8Bytes(ModelProviderIdentity provider) =>
        ModelReplySizes.OutputUtf8Bytes(ModelReplySizes.Effective(Load(provider), provider));

    private static string FileName(ModelProviderIdentity provider) => provider switch
    {
        ModelProviderIdentity.Claude => ClaudeFileName,
        ModelProviderIdentity.Ollama => OnDeviceFileName,
        _ => throw new ArgumentOutOfRangeException(nameof(provider), "Only Claude and the on-device model have a reply size."),
    };
}

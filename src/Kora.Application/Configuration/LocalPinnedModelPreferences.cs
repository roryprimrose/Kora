using Kora.Core.Dependencies;
using Kora.Core.Providers;

namespace Kora.Application.Configuration;

public sealed class LocalPinnedModelPreferences : IPinnedModelPreferences
{
    private const string FileName = "pinned-models.json";
    private readonly IPreferenceStore store;

    public LocalPinnedModelPreferences(IApplicationDataPaths paths) : this(new LocalPreferenceStore(paths)) { }
    internal LocalPinnedModelPreferences(IPreferenceStore store) => this.store = store;

    public PinnedModels? Load() => store.ReadText(FileName, PinnedModels.MaximumUtf8Bytes) is { } text ? PinnedModels.Parse(text) : null;

    public void Save(PinnedModels pins)
    {
        ArgumentNullException.ThrowIfNull(pins);
        store.WriteText(FileName, pins.Serialize());
    }

    public void Reset() => store.Delete(FileName);
}

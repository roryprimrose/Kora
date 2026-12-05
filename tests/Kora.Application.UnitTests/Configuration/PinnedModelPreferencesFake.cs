using Kora.Core.Providers;

namespace Kora.Application.UnitTests.Configuration;

internal sealed class PinnedModelPreferencesFake : IPinnedModelPreferences
{
    internal PinnedModels? Value { get; private set; }
    internal int Saves { get; private set; }
    internal Exception? LoadFailure { get; set; }
    internal Exception? SaveFailure { get; set; }
    internal Exception? ResetFailure { get; set; }
    public PinnedModels? Load() => LoadFailure is { } failure ? throw failure : Value;
    public void Save(PinnedModels pins)
    {
        if (SaveFailure is { } failure) { throw failure; }
        Value = pins;
        Saves++;
    }
    public void Reset()
    {
        if (ResetFailure is { } failure) { throw failure; }
        Value = null;
    }
}

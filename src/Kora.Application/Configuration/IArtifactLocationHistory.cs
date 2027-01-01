namespace Kora.Application.Configuration;

internal interface IArtifactLocationHistory
{
    IReadOnlyList<string> LoadObservedDefaults();
    void SaveObservedDefaults(IReadOnlyList<string> digests);
}

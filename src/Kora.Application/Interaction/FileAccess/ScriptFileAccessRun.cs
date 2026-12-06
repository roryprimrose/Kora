using Kora.Core.Authorization.FileAccess;
using Kora.Core.Hosting;

namespace Kora.Application.Interaction.FileAccess;

/// <summary>
/// One registered script run. Its script identity and containment come from the host's run registration,
/// never from worker messages. It owns every handle issued to the run until release.
/// </summary>
public sealed class ScriptFileAccessRun : IDisposable
{
    private readonly Lock gate = new();
    private readonly List<IFileAccessHandle> handles = [];
    private readonly CancellationTokenSource lifetime = new();
    private bool released;
    private HostRevision? generation;

    internal ScriptFileAccessRun(HostRequest request, FileAccessScriptIdentity script, ScriptExecutionContainment containment)
    {
        Request = request;
        Script = script;
        Containment = containment;
    }

    public HostRequest Request { get; }
    public FileAccessScriptIdentity Script { get; }
    public ScriptExecutionContainment Containment { get; }
    internal CancellationToken Lifetime => lifetime.Token;

    public bool IsCurrent()
    {
        lock (gate) { return !released; }
    }

    internal bool MatchesGeneration(HostRevision observed)
    {
        lock (gate)
        {
            if (released) { return false; }
            if (generation is null)
            {
                generation = observed;
                return true;
            }
            return generation.Value == observed;
        }
    }

    internal bool TryTrack(IFileAccessHandle handle)
    {
        lock (gate)
        {
            if (released) { return false; }
            handles.Add(handle);
            return true;
        }
    }

    /// <summary>Stops new requests and closes every host-held handle; returns false when already released.</summary>
    internal bool Release()
    {
        IFileAccessHandle[] owned;
        lock (gate)
        {
            if (released) { return false; }
            released = true;
            owned = [.. handles];
            handles.Clear();
        }
        lifetime.Cancel();
        foreach (var handle in owned) { handle.Dispose(); }
        return true;
    }

    public void Dispose()
    {
        _ = Release();
        lifetime.Dispose();
    }
}

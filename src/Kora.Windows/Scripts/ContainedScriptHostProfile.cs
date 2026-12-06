using Kora.Windows.Skills;

namespace Kora.Windows.Scripts;

// Supplied by host admission for this script bridge, never by fixed-worker preparation or model input.
internal sealed record ContainedScriptHostProfile(string Executable, string ExecutableDigest,
    string AppContainerSid, string ImplementationDigest)
{
    internal BundledWorkerProfile ProcessProfile => new(Executable, ExecutableDigest, AppContainerSid, ImplementationDigest);
}

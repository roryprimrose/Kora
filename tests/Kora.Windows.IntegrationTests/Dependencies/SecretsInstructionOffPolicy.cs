using Kora.Core.Artifacts;
using Kora.Core.Dependencies;

namespace Kora.Windows.IntegrationTests.Dependencies;

internal sealed class SecretsInstructionOffPolicy : IArtifactUsePolicy
{
    public event EventHandler? Changed { add { } remove { } }
    public long Revision => 1;
    public bool IsDisabled(string identity) => string.Equals(identity, SensitiveDataInstruction.Id, StringComparison.Ordinal);
}

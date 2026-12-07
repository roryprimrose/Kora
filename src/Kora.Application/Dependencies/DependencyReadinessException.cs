using Kora.Core.Dependencies;

namespace Kora.Application.Dependencies;

public sealed class DependencyReadinessException(DependencyStatus status, string message) : InvalidOperationException(message)
{
    public DependencyStatus Status { get; } = status;
}

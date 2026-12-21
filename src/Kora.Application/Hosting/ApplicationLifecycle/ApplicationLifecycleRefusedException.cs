namespace Kora.Application.Hosting;

/// <summary>A submitted-work lifecycle review refused for one closed reason; nothing was stopped.</summary>
public sealed class ApplicationLifecycleRefusedException(ApplicationLifecycleRefusal reason, string message)
    : InvalidOperationException(message)
{
    public ApplicationLifecycleRefusal Reason { get; } = reason;
}

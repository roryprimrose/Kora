using Kora.Core.Context;

namespace Kora.Application.Presentation;

/// <summary>Captures one native target and joins its picker independently of the spoken opener.</summary>
public interface IPickerOpenerTarget
{
    public enum PickerOpenerOutcome { Presented, Unavailable, Stale, Failed }

    public sealed record PickerOpenerTarget(string Readback, Func<bool> IsCurrent,
        Func<Func<bool>, Action, Func<Task<bool>>, CancellationToken, Task> OpenAsync);

    Task<PickerOpenerTarget?> CaptureAsync(PickerOpenerCommand.Operation operation);
    Task<PickerOpenerOutcome> PresentAsync(PickerOpenerTarget target, Func<bool> admitted, Task<bool> openerCompleted);
}

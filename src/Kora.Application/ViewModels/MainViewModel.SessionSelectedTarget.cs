using Kora.Core.Storage;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private sealed record SessionSelectedTarget(SessionWorkspaceEntry Target, string Readback, Func<bool> IsCurrent);

    private SessionSelectedTarget CaptureSessionSelectedTarget(Func<bool> admitted)
    {
        var binding = evidenceVoiceSelection;
        var capture = binding?.Invoke();
        bool Current() => !disposed && admitted() && ReferenceEquals(binding, evidenceVoiceSelection)
            && capture?.IsCurrent() == true;
        if (!Current())
        {
            throw new InvalidOperationException("Choose one conversation in Sessions and request a fresh review.");
        }
        return new(capture!.Target,
            "Selected conversation: " + (capture.Target.Metadata?.Name.Value ?? "Unnamed conversation") + ".", Current);
    }
}

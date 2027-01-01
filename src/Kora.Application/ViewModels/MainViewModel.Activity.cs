namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private const string SubmittedActivityUnavailable =
        "Submitted work can't be checked right now. Open the conversation in the unlocked window that owns it, then refresh its activity. This does not confirm that work is idle, finished or stopped.";

    public string SubmittedWorkActivityStatus
    {
        get
        {
            // Presented windows stay across a Windows lock, but a new read of private work waits for an unlocked session.
            if (disposed || !CanRevealPrivatePresentation || !IsHostInputEligible || remainingWorkConversation is not { } conversation)
            { return SubmittedActivityUnavailable; }
            var privacy = privacyObservation.Current.TopologyRevision;
            var binding = Interlocked.Read(ref remainingWorkBinding);
            var activity = conversation.ReadSubmittedWorkActivity();
            return !disposed && CanRevealPrivatePresentation && IsHostInputEligible && privacyObservation.Current.TopologyRevision == privacy
                && Interlocked.Read(ref remainingWorkBinding) == binding
                ? activity.Format() : SubmittedActivityUnavailable;
        }
    }

    public void RefreshSubmittedWorkActivity() => OnPropertyChanged(nameof(SubmittedWorkActivityStatus));

    public void ShowSubmittedWorkActivity()
    {
        ShowApplication();
        RefreshSubmittedWorkActivity();
    }
}

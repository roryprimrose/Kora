using Kora.Application.Infrastructure;
using Kora.Core.Authorization.FileAccess;
using Kora.Core.Hosting;

namespace Kora.Application.Interaction.FileAccess;

/// <summary>
/// Presentation state for one file-access card. Every answer is validated against the host-owned review; an
/// answer that cannot cover the request keeps the card open with an explanation.
/// </summary>
public sealed class FileAccessCardViewModel : ObservableObject
{
    public static readonly TimeSpan ArmingDelay = TimeSpan.FromMilliseconds(500);
    public const string HandleDisclosure = "Revoking access later stops new file handles. A file or folder already opened for "
        + "this script stays usable until it is closed or the script run ends. Protected Kora locations are never accessible.";
    private readonly IFileAccessBroker broker;
    private readonly IFileAccessFolderPicker picker;
    private readonly TimeProvider time;
    private readonly TaskCompletionSource<FileAccessCardAnswer?> completion =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private FileAccessScopeChoice choice = FileAccessScopeChoice.Target;
    private FileAccessLocation? otherFolder;
    private DateTimeOffset? presentedAt;
    private string explanation = string.Empty;
    private bool browsing;

    public FileAccessCardViewModel(FileAccessReview review, IFileAccessBroker broker, IFileAccessFolderPicker picker,
        TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(review);
        ArgumentNullException.ThrowIfNull(broker);
        ArgumentNullException.ThrowIfNull(picker);
        ArgumentNullException.ThrowIfNull(time);
        Review = review;
        this.broker = broker;
        this.picker = picker;
        this.time = time;
    }

    public FileAccessReview Review { get; }
    public FileAccessRequest Request => Review.Request;
#pragma warning disable VSTHRD003 // Exposes only the answer this card owns; it completes without the UI context.
    public Task<FileAccessCardAnswer?> Completion => completion.Task;
#pragma warning restore VSTHRD003
    public bool IsCompleted => completion.Task.IsCompleted;
    public string ScriptText => Request.Script.SkillId + " from " + Request.Script.SourcePartition;
    public string AccessText => AccessName(Request.Access);
    public string TargetText => (Request.TargetKind == FileAccessTargetKind.File ? "File: " : "Folder: ") + Request.Target.Path.Value;
    public string TargetScopeLabel => Request.TargetKind == FileAccessTargetKind.File ? "This file" : "This folder and its contents";
    public bool IsParentOffered => Review.ParentScope is not null;
    public string ParentScopeLabel => Review.ParentScope is { } parent
        ? "Parent folder: " + parent.Location.Path.Value : "Parent folder (not available for a drive root)";
    public FileAccessLocation? OtherFolder => otherFolder;
    public string OtherFolderLabel => otherFolder is null ? "Another folder..." : "Another folder: " + otherFolder.Path.Value;
    public string Explanation { get => explanation; private set => SetProperty(ref explanation, value); }

    public FileAccessScopeChoice Choice
    {
        get => choice;
        set
        {
            if (!Enum.IsDefined(value) || value == FileAccessScopeChoice.ParentFolder && !IsParentOffered)
            { throw new ArgumentOutOfRangeException(nameof(value), "That scope is not offered for this request."); }
            if (!SetProperty(ref choice, value)) { return; }
            Explanation = string.Empty;
            OnPropertyChanged(nameof(SelectedScope));
            OnPropertyChanged(nameof(OffersAllowSession));
            OnPropertyChanged(nameof(OffersAllowAlways));
        }
    }

    /// <summary>The scope the current choice would apply to Allow and Never answers; null until another folder is chosen.</summary>
    public FileAccessScope? SelectedScope => choice switch
    {
        FileAccessScopeChoice.Target => Request.TargetScope,
        FileAccessScopeChoice.ParentFolder => Review.ParentScope,
        _ => otherFolder is null ? null : new(otherFolder, FileAccessCoverage.Subtree),
    };

    public bool OffersAllowSession => Offers(FileAccessDecision.AllowSession);
    public bool OffersAllowAlways => Offers(FileAccessDecision.AllowAlways);
    public bool IsArmed => presentedAt is { } shown && !IsCompleted && time.GetUtcNow() - shown >= ArmingDelay;

    /// <summary>Called each time the native card becomes visible; controls stay unarmed for <see cref="ArmingDelay"/>.</summary>
    public void MarkPresented()
    {
        presentedAt = time.GetUtcNow();
        OnPropertyChanged(nameof(IsArmed));
    }

    public async Task BrowseAsync(CancellationToken cancellationToken)
    {
        if (IsCompleted || browsing) { return; }
        browsing = true;
        try
        {
            var start = await broker.NearestExistingFolderAsync(Review.PickerStart, cancellationToken).ConfigureAwait(false);
            if (start is null)
            {
                Explanation = "No existing folder above the requested path is available to browse.";
                return;
            }
            var picked = await picker.PickFolderAsync(start, cancellationToken).ConfigureAwait(false);
            if (picked is null || IsCompleted) { return; }
            var resolved = await broker.ResolveAsync(picked, FileAccessTargetKind.Folder, FileAccessKind.Read, cancellationToken)
                .ConfigureAwait(false);
            if (IsCompleted) { return; }
            if (resolved is not { Status: FileAccessResolutionStatus.Resolved, Exists: true, Location: { } location })
            {
                Explanation = "Choose an existing folder on a local drive. Network, device and unsupported locations cannot be used.";
                return;
            }
            var error = Review.Validate(new(FileAccessDecision.AllowOnce, FileAccessScopeChoice.OtherFolder, location), out _);
            if (error != FileAccessAnswerError.None)
            {
                Explanation = Explain(error);
                return;
            }
            otherFolder = location;
            OnPropertyChanged(nameof(OtherFolder));
            OnPropertyChanged(nameof(OtherFolderLabel));
            choice = FileAccessScopeChoice.OtherFolder;
            OnPropertyChanged(nameof(Choice));
            OnPropertyChanged(nameof(SelectedScope));
            OnPropertyChanged(nameof(OffersAllowSession));
            OnPropertyChanged(nameof(OffersAllowAlways));
            Explanation = string.Empty;
        }
        finally { browsing = false; }
    }

    /// <summary>
    /// Completes the card when the answer covers the request. Native clicks require the armed card; voice
    /// requires a presented card and keeps its own channel. Returns false and explains when the answer is refused.
    /// </summary>
    public bool Answer(FileAccessDecision decision, RequestOrigin channel, Func<bool> admitted)
    {
        ArgumentNullException.ThrowIfNull(admitted);
        if (IsCompleted || channel is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || presentedAt is null || channel == RequestOrigin.LocalUi && !IsArmed || !admitted())
        { return false; }
        var answer = new FileAccessAnswer(decision, choice, otherFolder);
        var error = Review.Validate(answer, out _);
        if (error != FileAccessAnswerError.None)
        {
            Explanation = Explain(error);
            return false;
        }
        Explanation = string.Empty;
        return completion.TrySetResult(new(answer, channel, admitted));
    }

    public void Cancel() => completion.TrySetResult(null);

    public static string AccessName(FileAccessKind access) => access switch
    {
        FileAccessKind.Read => "read",
        FileAccessKind.Write => "write (create, modify or rename)",
        _ => "delete",
    };

    private bool Offers(FileAccessDecision decision) =>
        SelectedScope is { } scope && Review.DecisionsFor(scope).Contains(decision);

    private static string Explain(FileAccessAnswerError error) => error switch
    {
        FileAccessAnswerError.OtherFolderMissing => "Choose another folder first, or pick a different scope.",
        FileAccessAnswerError.OtherFolderOutsideRequest =>
            "The chosen folder must be the requested folder or a folder that contains the requested path. Choose again.",
        FileAccessAnswerError.OtherFolderProtected => "That folder is a protected Kora location and cannot be granted. Choose again.",
        _ => "That answer is not offered for this scope. Broad locations can be allowed once only.",
    };
}

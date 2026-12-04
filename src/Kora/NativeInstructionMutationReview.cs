using Kora.Application.Definitions;
using Kora.Core.Artifacts;

namespace Kora;

// Shows the complete saved and proposed text of a Kora-owned instruction or prompt before it is written.
internal sealed class NativeInstructionMutationReview(CustomizationView window, string location, Func<bool> current,
    ArtifactKind kind = ArtifactKind.Instruction) : IInstructionMutationReview
{
    public async Task<bool> Confirm(string name, OwnedInstructionSnapshot? expected, ArtifactFileDocument? proposed, CancellationToken token)
    {
        if (!Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
        { return await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => Confirm(name, expected, proposed, token)); }
        if (!current()) { return false; }
        var label = kind == ArtifactKind.Prompt ? "prompt" : "instruction";
        return await window.Choose(proposed is null ? $"Delete {label}" : $"Save {label}",
            $"{(proposed is null ? "Delete" : "Save")} {name}?\n{location}\n"
            + $"What changes: {ArtifactSourceComparison.ChangedFields(expected?.Document, proposed)}.\n"
            + "Left is the saved file now and right is what will be saved. If the file changes before saving, nothing is saved.",
            expected?.Document.Text, proposed?.Text, [proposed is null ? "Confirm delete" : "Confirm save", "Cancel"], token) == 0
            && current();
    }
}
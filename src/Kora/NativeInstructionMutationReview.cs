using Kora.Application.Definitions;
using Kora.Core.Artifacts;
using Kora.Application.ViewModels;
using InstructionMutationAnswer = Kora.Application.Definitions.IInstructionMutationReview.Answer;

namespace Kora;

// Shows the complete saved and proposed text of a Kora-owned instruction or prompt before it is written.
internal sealed class NativeInstructionMutationReview(CustomizationView window, string location, Func<bool> current,
    ArtifactKind kind = ArtifactKind.Instruction, MainViewModel? main = null) : IInstructionMutationReview
{
    public async Task<bool> Confirm(string name, OwnedInstructionSnapshot? expected, ArtifactFileDocument? proposed, CancellationToken token) =>
        (await ConfirmAnswer(name, expected, proposed, current, token)).Accepted;

    public async Task<InstructionMutationAnswer> ConfirmAnswer(string name, OwnedInstructionSnapshot? expected,
        ArtifactFileDocument? proposed, Func<bool> admitted, CancellationToken token)
    {
        if (!Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
        { return await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => ConfirmAnswer(name, expected, proposed, admitted, token)); }
        bool Current() => current() && admitted();
        if (!Current()) { throw new OperationCanceledException("The mutation decision is no longer current."); }
        var label = kind == ArtifactKind.Prompt ? "prompt" : "instruction";
        var decision = main is null ? null : new CustomizationView.SpokenDecision(main,
            $"{name}. {(proposed is null ? "Delete" : "Save")} {label}. "
            + "Left is the saved file now and right is what will be saved. If the file changes before saving, nothing is saved.", Current);
        var accepted = await window.Choose(proposed is null ? $"Delete {label}" : $"Save {label}",
            $"{(proposed is null ? "Delete" : "Save")} {name}?\n{location}\n"
            + $"What changes: {ArtifactSourceComparison.ChangedFields(expected?.Document, proposed)}.\n"
            + "Left is the saved file now and right is what will be saved. If the file changes before saving, nothing is saved.",
            expected?.Document.Text, proposed?.Text, [proposed is null ? "Confirm delete" : "Confirm save", "Cancel"], token, decision) == 0
            && Current();
        return decision?.Answer ?? InstructionMutationAnswer.Capture(accepted, Current);
    }
}
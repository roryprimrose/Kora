using Kora.Core.Hosting;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private Func<Kora.Core.Artifacts.ArtifactDefinition, CancellationToken, Task<bool>>? ownedInstructionFreshness;
    private Func<Kora.Core.Artifacts.ArtifactDefinition, CancellationToken, Task<bool>>? fileArtifactFreshness;

    public void BindOwnedInstructionFreshness(Func<Kora.Core.Artifacts.ArtifactDefinition, Task<bool>>? validator) =>
        ownedInstructionFreshness = validator is null ? null : (candidate, _) => validator(candidate);
    public void BindOwnedInstructionFreshnessWithCancellation(
        Func<Kora.Core.Artifacts.ArtifactDefinition, CancellationToken, Task<bool>>? validator) =>
        ownedInstructionFreshness = validator;
    public void BindFileArtifactFreshness(
        Func<Kora.Core.Artifacts.ArtifactDefinition, CancellationToken, Task<bool>>? validator) =>
        fileArtifactFreshness = validator;

    private async Task<bool> IsArtifactSourceCurrent(Kora.Core.Artifacts.ArtifactDefinition candidate, CancellationToken token)
    {
        var validator = candidate.OwnedInstructionName is not null ? ownedInstructionFreshness
            : candidate.UseControlId is not null ? fileArtifactFreshness : null;
        if (candidate.OwnedInstructionName is null && candidate.UseControlId is null) { return true; }
        return validator is not null && await validator(candidate, token) && !token.IsCancellationRequested;
    }

    public Func<bool> CaptureInstructionEditorEligibility()
    {
        var input = CaptureManualCallInput(RequestOrigin.LocalUi, CallPolicyRevision);
        var revision = CallPolicyRevision;
        return () => input.Eligible() && CallPolicyRevision == revision && !IsProtectedCall
            && CanRevealPrivatePresentation;
    }

    public Func<bool> CaptureDefinitionObservationEligibility() => CapturePromptSelection();

    public Func<bool> CaptureInstructionRestoreEligibility()
    {
        var channel = CaptureInstructionRefinementEligibility();
        var input = CaptureDefinitionObservationEligibility();
        return () => channel() && input();
    }

    public Func<bool> CapturePromptAuthoringEligibility()
    {
        var input = CaptureDefinitionObservationEligibility();
        var channel = CaptureInstructionRefinementEligibility();
        var mode = providerModeConfiguration?.Get().Revision;
        var profile = providerProfileConfiguration?.Get();
        return () => input() && channel() && providerModeConfiguration?.Get().Revision == mode
            && providerProfileConfiguration?.Get() == profile;
    }

    public Func<bool> CaptureInstructionRefinementEligibility()
    {
        var input = CaptureManualCallInput(Kora.Core.Diagnostics.HostActivity.Current?.Request.Origin ?? RequestOrigin.LocalUi, CallPolicyRevision);
        var revision = assistantNameConfiguration.Get().Revision;
        var current = CaptureSkillReviewEligibility(input);
        return () => current() && CanRevealPrivatePresentation
            && assistantNameConfiguration.Get().Revision == revision;
    }

    private bool IsInstructionEditorCommand(string input)
    {
        var normalized = Kora.Core.Artifacts.ArtifactCommandRouter.RemoveActivationPrefix(input.Trim(), AssistantName);
        return normalized.StartsWith("instructions ", StringComparison.OrdinalIgnoreCase)
            || normalized.StartsWith("prompts ", StringComparison.OrdinalIgnoreCase);
    }

    private async Task ExecuteInstructionEditorCommand(string input, ManualCallInput? manualInput, Func<bool>? reviewEligibility)
    {
        if (Kora.Core.Commands.InstructionUseCommand.Parse(input, AssistantName) is { } request)
        {
            await ExecuteInstructionUseCommand(request, input, manualInput, reviewEligibility);
            return;
        }
        var normalized = Kora.Core.Artifacts.ArtifactCommandRouter.RemoveActivationPrefix(input.Trim(), AssistantName);
        var words = normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var prompt = string.Equals(words[0], "prompts", StringComparison.OrdinalIgnoreCase);
        // These commands work on the item open in the Customizations window, on the Instructions or Prompts type.
        string? operation = words[1].ToLowerInvariant() switch
        {
            "editor" or "list" => "List",
            "create" => "Create",
            "edit" or "inspect" => "Select",
            "save" => "Save",
            "reload" or "discard" => "Reload",
            "delete" => "Delete",
            "cancel" => "Cancel",
            "copy" => "Save as copy",
            "rename" => "Rename",
            "recover-rename" => "Finish rename",
            "validate" => "Check for problems",
            "compare" => "Compare with saved",
            "rebase" => "Update from saved file",
            "restore" when !prompt => "Restore previous version",
            "refine" when !prompt => "Refine",
            _ => null,
        };
        if (operation is null)
        { ReportHostInteractionFailure($"{AssistantName} didn't recognise that command. After \"instructions\" or \"prompts\", say list, create, edit, validate, compare, rebase, save, copy, reload, delete, cancel, rename or recover-rename. Instructions also support refine and restore."); return; }
        if (operation is "Create" or "Select" or "Save as copy" or "Rename" ? words.Length != 3 : words.Length != 2)
        { ReportHostInteractionFailure("Add one name after create, edit, copy or rename, and nothing after the other commands. File paths and instruction text can't be used here."); return; }
        if (operation is ("Refine" or "Restore previous version" or "Rename" or "Finish rename") && Kora.Core.Diagnostics.HostActivity.RequireCurrent().Request.Origin == RequestOrigin.ActivatedVoice
            && !HasCurrentNameActivation(input))
        { ReportHostInteractionFailure($"When doing this by voice, start with \"{AssistantName}\". Nothing was changed."); return; }
        var kind = prompt ? Kora.Core.Customizations.CustomizationKind.Prompt : Kora.Core.Customizations.CustomizationKind.Instruction;
        await ExecuteCustomizationCommand(new(operation, kind, words.Length == 3 ? words[2] : null)
            { HasActivation = HasCurrentNameActivation(input) },
            reviewEligibility ?? CaptureSkillReviewEligibility(manualInput
                ?? CaptureManualCallInput(Kora.Core.Diagnostics.HostActivity.RequireCurrent().Request.Origin, CallPolicyRevision)));
    }
}
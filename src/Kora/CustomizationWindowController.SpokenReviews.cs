using System.Globalization;

using Kora.Core.Customizations;

namespace Kora;

internal sealed partial class CustomizationWindowController
{
    private CancellationTokenSource? spokenReviewLifetime;

    private bool IsSpokenWriteReview() => pendingCommand?.Operation switch
    {
        "Delete" or "SaveAdaptation" => true,
        "Save" => source is { Scope: CustomizationScope.Kora, Kind: CustomizationKind.Instruction or CustomizationKind.Prompt },
        _ => false,
    };

    private async Task<string> ReviewWrite(string title, string text, CustomizationSource selected,
        IReadOnlyList<CustomizationFile> files, string effect, string choice, Func<bool> current,
        CustomizationSnapshot? expected, CancellationToken token)
    {
        if (spokenReviewLifetime is null)
        { return await window!.Review(title, text, token, choice, "Cancel"); }
        await management.CaptureAuthoringSourceValidation(selected, expected, current)(token);
        RequireCurrent(current, token);
        var bytes = files.Sum(file => (long)file.CopyBytes().Length);
        var readback = selected.Kind + " " + selected.Name + ". Scope: " + selected.Scope
            + ". Location: " + selected.Location + ". " + files.Count.ToString(CultureInfo.InvariantCulture)
            + " file; " + bytes.ToString(CultureInfo.InvariantCulture) + " bytes. " + effect
            + " Review the full source on screen. Say " + main.AssistantName + ", " + choice
            + ", or " + main.AssistantName + ", Cancel customization review.";
        return await window!.ReviewSpoken(title, text, readback, choice, main, current, token);
    }
}

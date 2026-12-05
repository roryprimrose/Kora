using Kora.Core.Authorization.FileAccess;

namespace Kora.Application.Interaction.FileAccess;

/// <summary>The complete spoken readback for one card answer: script, access, target, full path, scope and answer.</summary>
public static class FileAccessReadback
{
    public static string For(FileAccessCardViewModel card, FileAccessDecision decision)
    {
        ArgumentNullException.ThrowIfNull(card);
        var request = card.Request;
        var target = (request.TargetKind == FileAccessTargetKind.File ? "the file " : "the folder ") + request.Target.Path.Value;
        var scope = decision == FileAccessDecision.Deny ? "this request only"
            : card.SelectedScope is not { } selected ? "no folder chosen"
            : selected.Coverage == FileAccessCoverage.Exact ? "this file only"
            : "the folder " + selected.Location.Path.Value + " and its contents";
        var answer = decision switch
        {
            FileAccessDecision.AllowOnce => "allow once, for the rest of this script run",
            FileAccessDecision.AllowSession => "allow for this session",
            FileAccessDecision.AllowAlways => "always allow",
            FileAccessDecision.NeverAllow => "never allow",
            _ => "deny this request",
        };
        return "Script " + card.ScriptText + " requests " + FileAccessCardViewModel.AccessName(request.Access)
            + " access to " + target + ". Scope: " + scope + ". Answer: " + answer + ".";
    }
}

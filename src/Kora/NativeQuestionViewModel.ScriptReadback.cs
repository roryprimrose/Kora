using Kora.Application.Interaction;
using Kora.Application.Scripts;

namespace Kora;

internal sealed partial class NativeQuestionViewModel
{
    internal SpokenApprovalReadback BindScriptReadback(ScriptPermissionReview review, bool allowSpokenAlways = false)
    {
        var readback = SpokenApprovalReadback.ForScript(question, review, allowSpokenAlways);
        spokenApprovalReadback = readback;
        return readback;
    }
}

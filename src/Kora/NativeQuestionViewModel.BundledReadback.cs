using Kora.Application.Interaction;
using Kora.Core.Skills;

namespace Kora;

internal sealed partial class NativeQuestionViewModel
{
    internal void BindBundledScriptReadback(BundledFixedScript script) =>
        spokenApprovalReadback = SpokenApprovalReadback.ForBundledScript(question, script);
}

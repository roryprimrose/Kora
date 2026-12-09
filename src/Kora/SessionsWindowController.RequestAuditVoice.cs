using System.Diagnostics;

using Kora.Application.ViewModels;
using Kora.Core.Commands;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora;

internal sealed partial class SessionsWindowController
{
    private async Task<bool> OnRequestAuditVoiceAsync(MainViewModel.EvidenceVoiceCapture capture)
    {
        var state = model;
        bool SourceCurrent() => !disposed && ReferenceEquals(model, state)
            && capture.Conversation.IsCurrent() && state?.SelectedSessionRecord == capture.Conversation.Target;
        var source = state?.CaptureRequestAuditSource(SourceCurrent);
        if (state is null || source is null || !capture.IsAdmitted) { return false; }
        bool Current() => SourceCurrent() && source.Value.IsCurrent();
        var previous = capture.Command.Operation == EvidenceVoiceCommand.OperationKind.RequestAuditNext
            ? state.LastEvidenceDetail : null;
        if (capture.Command.Operation == EvidenceVoiceCommand.OperationKind.RequestAuditNext
            && (previous?.Source != EvidenceSource.AuthorityAudit || previous.Page.Cursor is null
                || !ReferenceEquals(previous.RequestMessage, source.Value.Message)))
        {
            main.ReportHostInteractionFailure($"Read the request audit first. Say {AssistantNameDisplay.Current.Name}, read request audit, then keep the same conversation page and audit selected.");
            return false;
        }
        var context = HostActivity.RequireCurrent();
        if (context.Request != capture.Request || context.Request.Origin != RequestOrigin.ActivatedVoice) { return false; }
        var detail = await state.ReadRequestEvidenceAsync(source.Value.Message, () => capture.IsAdmitted && Current(),
            RequestOrigin.ActivatedVoice, [new ActivityLink(context.Activity!.Context)], previous, Current);
        return detail is not null && capture.TryBindPage(detail.Page.Records.Count, detail.Page.Cursor is not null,
            () => Current() && ReferenceEquals(state.LastEvidenceDetail, detail) && detail.RequestAdmission?.Invoke() == true);
    }
}

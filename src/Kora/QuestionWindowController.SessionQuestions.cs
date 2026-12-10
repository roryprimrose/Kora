using Avalonia.Threading;
using System.Diagnostics;

using Kora.Application.Scripts;
using Kora.Application.Presentation;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora;

internal sealed partial class QuestionWindowController
{
    private readonly Dictionary<HostId<SessionIdentity>, SessionQuestion> sessionQuestions = [];
    private ResponseWindow? sessionWorkbench;

    private sealed class SessionQuestion(NativeQuestionHost host)
    {
        internal NativeQuestionHost Host { get; } = host;
        internal NativeQuestionViewModel? Model { get; set; }
        internal QuestionView? View { get; set; }
    }

    internal void BindSessionWorkbench(ResponseWindow workbench)
    {
        sessionWorkbench = workbench;
        host.BindSessionInput(request => host.HasSession(request.SessionId)
            ? workbench.CaptureSessionQuestionInput(request) : null, workbench.CaptureBackgroundAnswer);
    }

    private async Task<T> PresentSessionQuestionAsync<T>(ResponseWindow workbench, HostRequest request,
        Func<NativeQuestionHost, Func<NativeQuestionViewModel, Task>, Task<T>> ask)
    {
        if (!Dispatcher.UIThread.CheckAccess())
        { return await Dispatcher.UIThread.InvokeAsync(() => PresentSessionQuestionAsync(workbench, request, ask)); }
        if (sessionWorkbench is null) { BindSessionWorkbench(workbench); }
        if (!ReferenceEquals(sessionWorkbench, workbench))
        { throw new InvalidOperationException("The original session question workbench changed."); }
        if (disposed || !main.CanRevealPrivatePresentation || sessionQuestions.ContainsKey(request.SessionId))
        { throw new InvalidOperationException("This session already has an exact pending question, or private presentation is closed."); }
        var owned = new SessionQuestion(host.ForSession(request.SessionId));
        sessionQuestions.Add(request.SessionId, owned);
        main.NotifyResponseReadDecisionAvailability();
        try
        {
            return await ask(owned.Host, model =>
            {
                if (disposed || !main.CanRevealPrivatePresentation || !model.HasPresentation
                    || model.Key.Request != request || sessionQuestions.GetValueOrDefault(request.SessionId) != owned)
                { throw new InvalidOperationException("The original session question owner changed before presentation."); }
                owned.Model = model;
                model.BindSelectedQuestion(() => workbench.CaptureSessionQuestionInput(model.Key.Request));
                model.BindBackgroundAnswers(() => workbench.CaptureBackgroundQuestion(model.Question),
                    owned.Host.ReviewBackgroundQuestionAsync);
                owned.View = new(model, renderer, workbench, logger, passivePresentation: true);
                workbench.ShowSessionQuestion(owned.View);
                return Task.CompletedTask;
            });
        }
        finally
        {
            owned.View?.Close();
            sessionQuestions.Remove(request.SessionId);
            main.NotifyResponseReadDecisionAvailability();
        }
    }

    internal async Task<ScriptPermissionPresentation> RequestSessionScriptPermissionAsync(ScriptPermissionReview review,
        HostRevision generation, Func<bool> admitted, CancellationToken token)
    {
        var workbench = sessionWorkbench
            ?? throw new InvalidOperationException("The original session question workbench is unavailable.");
        var cause = HostActivity.RequireCurrent();
        return await Dispatcher.UIThread.InvokeAsync(async () =>
        {
            using var presenting = HostActivity.BeginRoot(review.Proposal.Request, HostActivityLayer.Desktop,
                HostOperation.Presentation, [new ActivityLink(cause.Activity!.Context)]);
            try
            {
                var result = await PresentSessionQuestionAsync(workbench, review.Proposal.Request,
                    (owned, present) => owned.RequestScriptPermissionAsync(review, generation, admitted, present, token));
                presenting.Complete(HostOperationOutcome.Completed);
                return result;
            }
            catch (OperationCanceledException) { presenting.Complete(HostOperationOutcome.Cancelled); throw; }
            catch { presenting.Complete(HostOperationOutcome.Failed); throw; }
        });
    }

    private PendingFocus? CaptureSessionQuestionFocus(SessionQuestion pending,
        NativeQuestionViewModel model, QuestionView view, Func<Task<bool>> validate, Func<bool> originalInput)
    {
        var eligible = pending.Host.CaptureFocusEligibility(model);
        if (eligible is null) { return null; }
        var native = view.CaptureFocusLifetime();
        bool Exact() => !disposed && pending.Model == model && pending.View == view
            && sessionQuestions.GetValueOrDefault(model.Key.Request.SessionId) == pending
            && eligible() && native() && originalInput() && main.CanRevealPrivatePresentation;
        return new PendingFocus(async admitted =>
        {
            if (!admitted() || !Exact() || !await validate() || !admitted() || !Exact()) { return false; }
            return await Dispatcher.UIThread.InvokeAsync(async () =>
                admitted() && Exact() && await view.FocusExistingAsync(() => admitted() && Exact())
                    && await validate() && admitted() && Exact());
        });
    }
}

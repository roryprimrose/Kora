using System.Diagnostics;

using Avalonia.Threading;

using Kora.Application.Scripts;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora;

internal sealed partial class QuestionWindowController
{
    /// <summary>
    /// Shows a model-written script's review, or one program or website it asks for while it runs, in the
    /// native question window. Voice uses a bound interpretation, not the script text.
    /// </summary>
    internal async Task<ScriptPermissionPresentation> RequestScriptPermissionAsync(ScriptPermissionReview review,
        HostRevision generation, Func<bool> admitted, CancellationToken token)
    {
        // Script permission questions are raised from the host's channel, so re-enter the question's own invocation.
        var cause = HostActivity.RequireCurrent();
        return await Dispatcher.UIThread.InvokeAsync(async () =>
        {
            using var presenting = HostActivity.BeginRoot(review.Proposal.Request, HostActivityLayer.Desktop,
                HostOperation.Presentation, [new ActivityLink(cause.Activity!.Context)]);
            if (token.IsCancellationRequested || disposed || IsOwnerInUse || !main.CanRevealPrivatePresentation || !admitted())
            {
                presenting.Complete(HostOperationOutcome.Failed);
                throw new InvalidOperationException($"{AssistantNameDisplay.Current.Name} can't show the script review right now.");
            }
            main.RetireCurrentResponseSpeech();
            running = true;
            try
            {
                var presentation = await host.RequestScriptPermissionAsync(review, generation, admitted, model =>
                {
                    if (!admitted() || disposed)
                    { throw new OperationCanceledException("The conversation changed before the script review opened.", token); }
                    OpenExact(null, model);
                    if (window is null || !ReferenceEquals(state, model))
                    { throw new InvalidOperationException("The script review window couldn't be opened."); }
                    return Task.CompletedTask;
                }, token);
                presenting.Complete(HostOperationOutcome.Completed);
                return presentation;
            }
            catch (OperationCanceledException) { presenting.Complete(HostOperationOutcome.Cancelled); throw; }
            catch { presenting.Complete(HostOperationOutcome.Failed); throw; }
            finally
            {
                window?.Close();
                state = null;
                running = false;
            }
        });
    }
}

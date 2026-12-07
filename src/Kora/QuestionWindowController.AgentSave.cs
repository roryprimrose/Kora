using Avalonia.Controls;
using Avalonia.Threading;

using Kora.Application.Agents;
using Kora.Core.Artifacts;
using Kora.Core.Context;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;

namespace Kora;

internal sealed partial class QuestionWindowController
{
    internal async Task<RequestOrigin?> ConfirmAgentSaveAsync(Window owner, AgentProfileSaveReview review,
        DateTimeOffset expiresAt, Func<bool> admitted, CancellationToken token)
    {
        if (!Dispatcher.UIThread.CheckAccess())
        { return await Dispatcher.UIThread.InvokeAsync(() => ConfirmAgentSaveAsync(owner, review, expiresAt, admitted, token)); }
        token.ThrowIfCancellationRequested();
        if (disposed || IsOwnerInUse || !admitted() || !owner.IsVisible || main.IsProtectedCall)
        { throw new InvalidOperationException("Exact agent Save question unavailable or occupied. Use native Save after recovery."); }
        var proposed = review.Document.Document;
        var original = review.Original?.Document.Document;
        var name = review.Destination.Name;
        OwnedInstructionNames.WriteName(name);
        if (LocalSourceRiskPolicy.Evaluate([original?.Text ?? string.Empty, proposed.Text], token)
            != LocalSourceRiskOutcome.AdmittedPrivateLocalOnly)
        { throw new InvalidDataException("Spoken Save requires source without detected risk. Use the complete native review; nothing was saved."); }
        var spec = new QuestionSpec(
            $"Save the completely display-reviewed Kora-owned agent {name}. "
            + (review.Original is null ? "Create a new original only; nothing can be replaced. " : "Replace only the same inspected original. ")
            + $"Destination: {review.Destination.DisplayPath}. Complete reviewed version: {proposed.ByteCount} UTF-8 bytes, "
            + (proposed.HasBom ? "with BOM. " : "without BOM. ")
            + $"Changed fields: {ArtifactSourceComparison.ChangedFields(original, proposed)}. "
            + "This describes the action and version, not a reading of the source. It covers ALL displayed metadata, body and attribution. "
            + "Confirm only after reviewing the complete original and proposal, not this summary alone. "
            + "The final disk comparison does not lock out external edits; later changes may conflict. Saving leaves the profile inactive and unselected. "
            + $"Say Save agent {name}, or Cancel saving agent {name}. A generic yes, a number, a grant, activation or agent run is not approved.",
            QuestionKind.SingleChoice, [new("save", $"Save agent {name}"), new("cancel", $"Cancel saving agent {name}")],
            purpose: "owned-agent-save", sourceId: "host-owned-agent-editor");
        var request = HostActivity.RequireCurrent().Request;
        main.RetireCurrentResponseSpeech();
        var visible = 1;
        void VisibilityChanged(object? sender, Avalonia.AvaloniaPropertyChangedEventArgs args)
        {
            if (args.Property == Window.IsVisibleProperty)
            { Interlocked.Exchange(ref visible, owner.IsVisible ? 1 : 0); }
        }
        owner.PropertyChanged += VisibilityChanged;
        running = true;
        try
        {
            return await host.AskAgentSaveAsync(request, spec, expiresAt,
                () => admitted() && Volatile.Read(ref visible) == 1 && !main.IsProtectedCall, async (model, questionToken) =>
                {
                    if (!admitted() || !owner.IsVisible) { throw new OperationCanceledException("Complete source review withdrawn.", token); }
                    OpenExact(owner, model);
                    if (window is null || !ReferenceEquals(state, model))
                    { throw new InvalidOperationException("The exact agent Save question could not be displayed."); }
                    var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    void VoiceReady(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
                    {
                        if (model.CanAnswerByVoice) { ready.TrySetResult(); }
                    }
                    model.PropertyChanged += VoiceReady;
                    try
                    {
                        VoiceReady(null, new(null));
                        await Task.WhenAny(ready.Task, model.Completion).WaitAsync(questionToken);
                        if (!model.CanAnswerByVoice)
                        { throw new InvalidOperationException("The exact agent Save voice presenter was withdrawn."); }
                        await model.AnswerByVoiceAsync(afterPlayback: true);
                    }
                    finally { model.PropertyChanged -= VoiceReady; }
                    if (!model.IsVoiceReplyActive && !model.Completion.IsCompleted)
                    { throw new InvalidOperationException("The complete exact Save question could not be spoken under the speech/privacy policy. Use native Save confirmation."); }
                }, token);
        }
        finally
        {
            owner.PropertyChanged -= VisibilityChanged;
            window?.Close();
            state = null;
            running = false;
        }
    }
}

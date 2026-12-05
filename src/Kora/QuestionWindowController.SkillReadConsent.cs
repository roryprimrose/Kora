using Avalonia.Controls;
using Avalonia.Threading;

using Kora.Core.Hosting;
using Kora.Core.Interaction;

namespace Kora;

internal sealed partial class QuestionWindowController
{
    internal Task SkillReadVoicePreparation { get; private set; } = Task.CompletedTask;
    internal void BindSkillReadTasks(Kora.Application.Hosting.HostTaskCoordinator tasks) => host.BindSkillReadTasks(tasks);

    internal async Task<RequestOrigin?> ConfirmSkillReadAsync(Window owner, string sourceLabel, string readScope,
        Func<bool> admitted, CancellationToken token)
    {
        if (!Dispatcher.UIThread.CheckAccess())
        { return await Dispatcher.UIThread.InvokeAsync(() => ConfirmSkillReadAsync(owner, sourceLabel, readScope, admitted, token)); }
        token.ThrowIfCancellationRequested();
        if (disposed || IsOwnerInUse || !admitted() || !owner.IsVisible || main.IsProtectedCall)
        { throw new InvalidOperationException("Exact spoken skill read consent is unavailable. Use native consent after recovery."); }
        var spec = new QuestionSpec(
            $"Source label: {sourceLabel}. Read scope: {readScope}. "
            + "Read only for private local inspection. No file contents are spoken. "
            + "No registration, references, enablement, invocation, model task or new grant is authorized. "
            + $"Say Read skill source {sourceLabel}, or Cancel reading skill source {sourceLabel}. "
            + "Generic yes, numbers and additional commands are not consent.",
            QuestionKind.SingleChoice,
            [new("read", $"Read skill source {sourceLabel}"), new("cancel", $"Cancel reading skill source {sourceLabel}")],
            purpose: "skill-read-consent", sourceId: "host-skill-read");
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
            return await host.AskSkillReadConsentAsync(spec,
                () => admitted() && Volatile.Read(ref visible) == 1 && !main.IsProtectedCall, async (model, questionToken) =>
                {
                    if (!admitted() || !owner.IsVisible) { throw new OperationCanceledException("Source review withdrawn.", token); }
                    OpenExact(owner, model);
                    if (window is null || !ReferenceEquals(state, model))
                    { throw new InvalidOperationException("The exact skill read question could not be displayed."); }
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
                        { throw new InvalidOperationException("The exact skill read voice presenter was withdrawn."); }
                        var preparation = model.AnswerByVoiceAsync(afterPlayback: true);
                        SkillReadVoicePreparation = preparation;
                        await preparation;
                    }
                    finally { model.PropertyChanged -= VoiceReady; }
                    if (!model.IsVoiceReplyActive && !model.Completion.IsCompleted)
                    { throw new InvalidOperationException("The exact skill read question could not be spoken under speech/privacy policy. Use native consent."); }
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

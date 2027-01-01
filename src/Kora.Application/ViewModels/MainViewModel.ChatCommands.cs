using Kora.Application.Hosting;
using Kora.Core;
using Kora.Core.Commands;
using Kora.Core.Configuration;
using Kora.Core.Conversation;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Voice;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private readonly AsyncLocal<ChatCommandCapture?> chatCommandCapture = new();
    private IChatReplyRecorder? chatReplyRecorder;

    private sealed class ChatCommandCapture(bool releaseUnmatched, bool keptInChat)
    {
        internal Func<bool> SourceCurrent { get; init; } = static () => true;
        internal ManualCallInput? TypedActivityOpening { get; init; }
        internal bool ReleaseUnmatched { get; } = releaseUnmatched;
        internal bool KeptInChat { get; } = keptInChat;
        internal bool IsMessage { get; set; }
        internal bool Routed { get; set; }
        internal AssistantState? State { get; set; }
        internal string Title { get; set; } = string.Empty;
        internal string Body { get; set; } = string.Empty;
        internal IReadOnlyList<ResponseAction> Actions { get; set; } = [];
    }

    public void BindChatReplyRecorder(IChatReplyRecorder? recorder) => chatReplyRecorder = recorder;

    public bool CanObserveChatModelExecution => !modelPreferenceWriteActive && !modelPreferencesUnavailable;

    public ModelExecutionSettings ObserveChatModelExecution()
    {
        if (!CanObserveChatModelExecution)
        { throw new InvalidOperationException("Model execution preferences are not confirmed."); }
        return new(localModelsEnabled, hostedModelsEnabled);
    }

    /// <summary>Exact built-in phrases and bundled prompt selections also work without a prefix in typed chat.</summary>
    public bool IsChatCommand(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var trimmed = text.TrimStart();
        if (string.IsNullOrWhiteSpace(trimmed)) { return false; }
        if (IsRetiredNewRequestCommand(trimmed)
            || IsPrefixedChatCommand(trimmed)
            || commandRouter.Match(trimmed, AssistantName).IsMatch
            || SurfaceVisibilityCommand.Parse(trimmed, AssistantName) is not null
            || WorkspaceSurfaceCommand.Parse(trimmed, AssistantName)?.Target is WorkspaceSurfaceTarget.ActivityHistory
                or WorkspaceSurfaceTarget.TodaysDeniedActions or WorkspaceSurfaceTarget.RecentDiagnostics
                or WorkspaceSurfaceTarget.AuditHistory) { return true; }
        return artifactCommandRouter.Match(trimmed, AssistantName).Invocation is { Request.Length: 0 } invocation
            && bundledPromptSources.Any(source => source.Matches(invocation.Artifact));
    }

    /// <summary>The unchanged explicit-command rule for dictated conversation input.</summary>
    public bool IsPrefixedChatCommand(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var trimmed = text.TrimStart();
        return !string.IsNullOrWhiteSpace(trimmed)
            && (trimmed.StartsWith('/') || commandRouter.IsActivationPrefixed(trimmed, AssistantName));
    }

    internal const string RetiredNewRequestGuidance =
        "The separate unsaved draft is no longer available. To start a saved conversation, choose New session.";

    internal bool IsRetiredNewRequestCommand(string text) => RetiredNewRequestCommand.Matches(text, AssistantName);

    internal bool IsBuiltInHelp(string text) => commandRouter.Match(text, AssistantName).Command?.Action == BuiltInAction.ShowHelp;

    internal sealed class ChatCommandBusyException(string name)
        : InvalidOperationException($"{name} is busy. The command was not run.");

    private void ReportRetiredNewRequestCommand()
    {
        if (!IsHostInputEligible) { return; }
        RequireCurrentChatCommand();
        Transcript = RetiredNewRequestGuidance;
        CaptureChatCommandReply(AssistantState.Information, "New session", RetiredNewRequestGuidance, marksCurrentResponse: false);
    }

    /// <summary>Artifact slash-command suggestions for text being typed in a chat.</summary>
    public IReadOnlyList<ArtifactCommandOption> FindChatCommandOptions(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return FilterArtifactCommandOptions(text, artifactCatalogue.Artifacts);
    }

    /// <summary>
    /// Runs a command typed in a chat through the ordinary typed-command path and captures Kora's reply.
    /// Unrecognized assistant-name text is returned as an ordinary message for that chat, never routed elsewhere.
    /// Failures propagate to the chat; nothing is retained for them.
    /// </summary>
    public Task<ChatCommandResult> RunChatCommandAsync(string text) =>
        RunChatCommandAsync(text, static () => true);

    public Task<ChatCommandResult> RunChatCommandAsync(string text, Func<bool> sourceCurrent) =>
        RunChatCommandAsync(text, sourceCurrent, null);

    internal Func<Task<ChatCommandResult>> CaptureComposerCommand(string text, Func<bool> sourceCurrent, bool dictated)
    {
        // Capture before the chat entry and command runner establish their own LocalUi roots.
        var opening = !dictated && WorkspaceSurfaceCommand.Parse(text.TrimStart(), AssistantName)?.Target == WorkspaceSurfaceTarget.ActivityHistory
            && (!HostActivity.HasScope || HostActivity.Current is { Outcome: HostOperationOutcome.Unknown } current
                // Current guarantees a non-null Activity; every host scope owns a non-null Request.
                && !current.Activity!.IsStopped && current.Request.Origin == RequestOrigin.LocalUi && current.Request.InvocationId is null)
            && CanRevealPrivatePresentation && IsHostInputEligible
            ? CaptureManualCallInput(RequestOrigin.LocalUi, CallPolicyRevision) : null;
        return () => RunChatCommandAsync(text, sourceCurrent, opening);
    }

    private async Task<ChatCommandResult> RunChatCommandAsync(string text, Func<bool> sourceCurrent, ManualCallInput? opening)
    {
        ArgumentNullException.ThrowIfNull(sourceCurrent);
        if (!IsChatCommand(text)) { return ChatCommandResult.NotACommand; }
        if (!sourceCurrent()) { throw new OperationCanceledException("The original chat command was retired."); }
        if (!CanRunTypedText(text)) { throw new ChatCommandBusyException(AssistantName); }
        var capture = new ChatCommandCapture(releaseUnmatched: true, keptInChat: true)
        { SourceCurrent = sourceCurrent, TypedActivityOpening = opening };
        chatCommandCapture.Value = capture;
        try { await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, () => ExecuteTypedTextAsync(text)); }
        finally { chatCommandCapture.Value = null; }
        return capture.IsMessage ? ChatCommandResult.NotACommand : Reply(text, capture);
    }

    private void RequireCurrentChatCommand()
    {
        if (chatCommandCapture.Value?.SourceCurrent() == false)
        { throw new OperationCanceledException("The original chat command was retired."); }
    }

    // A spoken command's reply is kept in the current chat; requests routed to a session are that session's own messages.
    private async Task HandleRecognizedVoiceTranscriptAsync(
        VoiceTranscriptEventArgs eventArgs, ManualCallInput manualInput, ResponseReadInput responseReadInput,
        Func<bool> reviewEligibility, CurrentResponseInput currentResponseInput,
        PendingQuestionCapture questionTarget, Kora.Application.Definitions.CustomizationVoiceTarget? editorTarget,
        ForegroundConversationTarget? foregroundTarget, SpeechInterruptionInput? speechInput)
    {
        var recorder = chatReplyRecorder;
        var admission = recorder is null ? null : await recorder.AdmitSpokenCommandAsync(eventArgs.Transcript);
        var capture = new ChatCommandCapture(releaseUnmatched: false, keptInChat: admission is not null);
        chatCommandCapture.Value = capture;
        try
        {
            await HandleRecognizedVoiceTranscriptCoreAsync(eventArgs, manualInput, responseReadInput, reviewEligibility,
                currentResponseInput, questionTarget, editorTarget, foregroundTarget, speechInput);
        }
        finally { chatCommandCapture.Value = null; }
        if (admission is null || capture.State is null || capture.Routed) { return; }
        await recorder!.RetainAsync(admission, Reply(eventArgs.Transcript, capture));
    }

    // Only built-in command replies are known to be safe to keep. Anything else, or no reply, keeps a content-free marker.
    private ChatCommandResult Reply(string text, ChatCommandCapture capture) =>
        new(true, commandRouter.Match(text, AssistantName).Command is not null ? KoraEntryRetention.Content : KoraEntryRetention.Marker,
            capture.State == AssistantState.Failure ? KoraEntryOutcome.Failure : KoraEntryOutcome.Information,
            capture.Title, capture.Body) { Actions = capture.Actions };

    private bool ReleaseChatCommandAsMessage()
    {
        if (chatCommandCapture.Value is not { } capture) { return false; }
        capture.IsMessage = capture.ReleaseUnmatched;
        capture.Routed = !capture.ReleaseUnmatched;
        return capture.ReleaseUnmatched;
    }

    /// <summary>Whether the current response is Kora's reply kept in a chat, so the status line need not repeat it.</summary>
    public bool IsResponseInChat { get; private set; }

    private void CaptureChatCommandReply(AssistantState state, string title, string body,
        IReadOnlyList<ResponseAction>? actions = null, bool marksCurrentResponse = true)
    {
        var inChat = chatCommandCapture.Value is { KeptInChat: true };
        if (marksCurrentResponse && IsResponseInChat != inChat)
        {
            IsResponseInChat = inChat;
            OnPropertyChanged(nameof(IsResponseInChat));
        }
        if (chatCommandCapture.Value is not { } capture) { return; }
        capture.State = state;
        capture.Title = title;
        capture.Body = body;
        capture.Actions = actions is null ? []
            : Array.AsReadOnly(actions.Where(action => action.Kind == ResponseActionKind.OpenSettings).ToArray());
    }

    private void ReportSettingsCommandFeedback(string body, string path)
    {
        ReportTranscriptFeedback(body,
            [new(ResponseActionKind.OpenSettings, "Review setting", path)]);
    }
}

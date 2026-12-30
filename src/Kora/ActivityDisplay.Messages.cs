using Kora.Application.Interaction.FileAccess;
using Kora.Core.Context;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Maintenance;
using Kora.Core.Memory;
using Kora.Core.Scripts;
using Kora.Core.Tools;

namespace Kora;

internal static partial class ActivityDisplay
{
    // IDs repeat across loggers and even within a logger when shared logging helpers are used.
    // Match the emitted identity, not rendered text. Never substitute private fields into a summary.
    private static string? DiagnosticSummary(EvidenceRecord record)
    {
        const string configuration = "Kora.Application.Configuration.";
        const string models = "Kora.Application.Dependencies.";
        const string hosting = "Kora.Application.Hosting.";
        const string interaction = "Kora.Application.Interaction.";
        const string main = "Kora.Application.ViewModels.MainViewModel";
        const string windows = "Kora.Windows.Dependencies.";
        return (record.Category, record.EventId, record.EventName) switch
        {
            ("Kora.Desktop", 304, "StartupPhaseTiming" or null) => StartupTiming(record),
            ("Kora.Desktop", 303, "AuditRetentionCompleted" or null) => "Audit cleanup finished."
                + (Count(record, "Removed") is { } removed ? $" Records removed: {removed}." : string.Empty)
                + (Flag(record, "ReferenceHeld") is true ? " Some records were kept because other records refer to them." : string.Empty)
                + (Flag(record, "HasDueBacklog") is true ? " More records are due for removal." : string.Empty),
            ("Kora.Application.Communication.CommunicationActivityCallStateService", 4921, "PreferenceFailed") =>
                "Kora couldn't read the call detection setting. Call status is unknown.",
            ("Kora.Application.Communication.CommunicationActivityCallStateService", 4922, "ObservationFailed") =>
                "Kora stopped using Windows call detection. Call status is unknown.",
            (configuration + "AssistantNameConfigurationService", 4600, "ReadFailed") => "Kora couldn't read the saved assistant name. Check Settings > Speech & audio.",
            (configuration + "AssistantNameConfigurationService", 4601, "Rejected") => "Kora rejected the assistant name change. Check the current name in Settings > Speech & audio.",
            (configuration + "AssistantNameConfigurationService", 4602, "MutationFailed") => "The assistant name change failed. Check the current name in Settings > Speech & audio.",
            (configuration + "AssistantNameConfigurationService", 4603, "CompletionUnconfirmed") =>
                "Kora saved the assistant name but couldn't confirm it took effect. Use typed commands.",
            (configuration + "CommunicationActivityConfigurationService", 4924, "ConfigurationFailed") => "Kora couldn't confirm the call detection setting. Check Settings > Calls.",
            (configuration + "InCallFeedbackConfigurationService", 4911, "PreferenceUnavailable") => "Kora couldn't confirm the call feedback setting. Check Settings > Calls.",
            (configuration + "KnowledgeSourceCaptureLimitsConfigurationService", 1, "LimitsUnavailable") =>
                "Kora couldn't confirm the knowledge source limits, so it couldn't refresh sources.",
            (configuration + "MarkdownDisplayConfigurationService", 1, "PreferenceUnavailable") => "Kora couldn't apply the saved Markdown display setting.",
            (configuration + "VoiceCaptureTimingConfigurationService", 1, "TimingUnavailable") =>
                "Kora couldn't confirm the recording time limits. Check Settings > Speech & audio or keep typing.",
            (configuration + "WindowsSpeechRateConfigurationService", 4901, "PreferenceUnavailable") => "Kora couldn't confirm the Windows voice speed. Check Settings > Speech & audio.",
            (configuration + "LocalTextToSpeechPreferences", _, "SelectionSaved") => "Kora saved the selected voice and speech service.",
            (configuration + "AppearanceConfigurationService", _, "StaleProposal") => "The appearance settings changed. Review the current setting before applying another change.",
            (configuration + "AppearanceConfigurationService", _, "SaveFailed") => "Kora couldn't save the appearance setting. Check Settings > Appearance.",
            (configuration + "LocalTextToSpeechPreferences", _, "IdentifierLoaded") => "Kora loaded a saved speech output preference.",
            (configuration + "LocalTextToSpeechPreferences", _, "IdentifierSaved") => "Kora saved a speech output preference.",
            (configuration + "PinnedModelService", 1, "Unreadable") => "Kora couldn't read the pinned models.",
            (configuration + "PinnedModelService", 2, "NotSaved") => "Kora couldn't save the pinned models.",
            (configuration + "ProviderCatalogueRefreshService", 1, "RefreshFailed") => Service(record) + " model list refresh failed. Check Settings > Models.",
            (configuration + "ProviderCatalogueRefreshService", 2, "DiscoveryUnavailable") => Service(record) + " model discovery dates were unavailable.",
            (configuration + "QuietHoursConfigurationService", 1, "PreferenceUnavailable") => "Kora couldn't read quiet hours at startup. Spoken notices were put on hold.",
            (configuration + "SessionProviderProfileConfigurationService", 1, "Failure") => "Kora couldn't confirm the conversation's AI settings. Check the selected model in the chat.",
            (configuration + "SessionProviderProfileConfigurationService", 2, "SuggestionRecorded") => "Kora saved a suggested model for review without changing the selection.",
            (configuration + "SessionProviderProfileConfigurationService", 3, "SuggestionRefused") => "Kora rejected the suggested model. Check the selected model in the chat.",
            (configuration + "SpeechConfigurationService", _, "SummarySpeechRefused") => Value(record, "Reason") is "over-limit"
                ? "Kora didn't read the summary aloud because it exceeded the speech limit. Read the text instead."
                : "Kora didn't read the summary aloud. Check the speech limits in Settings > Speech & audio.",
            (configuration + "SpeechConfigurationService", _, "SummaryLimitsReadFailed") => "Kora couldn't read the saved limits for spoken summaries.",
            (configuration + "SpeechConfigurationService", _, "InvalidSavedSelection" or "SelectionReadFailed") => "Kora couldn't use the saved voice. Check Settings > Speech & audio.",
            (configuration + "SpeechConfigurationService", _, "CatalogueReadFailed") => "Kora couldn't list installed voices. Check Settings > Speech & audio.",
            (configuration + "SpeechConfigurationService", _, "MutationRejected") => "Kora rejected a speech setting change. Check Settings > Speech & audio.",
            (configuration + "SpeechConfigurationService", _, "SaveFailed") => "Kora couldn't save a speech setting. Check Settings > Speech & audio.",
            ("Kora.Application.Context.ClipboardExplanationWorkflow", 1, "Outcome") => ResultFor<ClipboardExplanationOutcome>(record, "Clipboard explanation", "Outcome"),
            ("Kora.Application.Context.ClipboardExplanationWorkflow", 2, "Failure") => "Kora couldn't explain the clipboard selection.",
            ("Kora.Application.Definitions.PromptInputVoiceController", 1, "Failure") => "Voice input for the prompt failed. You can type instead.",
            (models + "BoundedModelTurnAdapter", 5840, "Result") => ResultFor<ModelTurnOutcome>(record, "AI and tool exchange", "Outcome"),
            (models + "BoundedModelTurnAdapter", 5841, "Progress") when Count(record, "Round") is { } round && Count(record, "Calls") is { } calls =>
                $"AI request round {round}: {calls} tool calls.",
            (models + "BoundedModelTurnAdapter", 5842, "Fault") => "The AI request failed while processing model and tool replies.",
            (models + "LocalContextTurnWorkflow", 1, "Fault") => "Kora couldn't record the state of the local context request. Don't repeat the request based on this record.",
            (models + "LocalContextTurnWorkflow", 2, "Result") => ResultFor<ModelTurnOutcome>(record, "Local context request", "Outcome"),
            (models + "ModelProviderHandoffWorkflow", 1, "Result") => ResultFor<ModelHandoffOutcome>(record, "Review of transfer to another AI service", "Outcome"),
            (models + "ModelProviderHandoffWorkflow", 2, "Fault") => "The handoff to another AI service failed.",
            (models + "ModelTurnHost", 1781, "Fault") => "Kora couldn't confirm the AI request outcome. Check work before sending another request.",
            (models + "ModelTurnHost", 1782, "ToolDenied") => "The AI service didn't have permission to use the requested tool.",
            (models + "ModelTurnHost", 1783, "LateResponse") => "Kora discarded a late AI reply.",
            (models + "ModelTurnHost", 1784, "TitleRejected") => "Kora rejected the suggested conversation name. Answer processing continued.",
            (models + "SpeechComponentSetupService", 5, "MutationDenied") => "Kora blocked the speech component change. Check Speech downloads in Settings > Speech & audio.",
            (models + "SpeechComponentSetupService", 1, "InspectionFailed") => "Kora couldn't check the installed speech data. Check Speech downloads in Settings > Speech & audio.",
            (models + "SpeechComponentSetupService", 2, "Completed") => SpeechSetup(record) + " finished. The selected speech service didn't change.",
            (models + "SpeechComponentSetupService", 3, "Cancelled") => SpeechSetup(record) + " was cancelled. Check Speech downloads in Settings > Speech & audio before trying again.",
            (models + "SpeechComponentSetupService", 4, "Failed") => SpeechSetup(record) + " failed. Check Speech downloads in Settings > Speech & audio before trying again.",
            ("Kora.Application.Diagnostics.LocalApplicationLogReader", 107, "LogRead") => "Kora read an application log file.",
            ("Kora.Application.Diagnostics.DurableEvidenceQuery", 181, "Failed" or null) => "Kora couldn't read saved activity. The search results are incomplete.",
            (hosting + "AutomationConversationService", 1, "Handled") => Flag(record, "Accepted") switch
            {
                true => "Kora accepted the automation's conversation request.",
                false => "Kora refused the automation's conversation request.",
                _ => "The automation's conversation request has no confirmed result.",
            },
            (hosting + "AutomationConversationService", 2, "Failed") => "Kora couldn't confirm the automation's conversation request.",
            (hosting + "AutomationScheduler", 1, "SchedulingFailed") => "Kora couldn't verify the state of scheduled automations.",
            (hosting + "AutomationScheduler", 2, "DispatchUnconfirmed") => "Kora couldn't confirm submission of the scheduled request. Check work before submitting again.",
            (hosting + "AutomationScheduler", 3, "DispatchNotSubmitted") => "The scheduled request stopped before submission.",
            (hosting + "DeferredStartupRetention", 1, "StepFailed") => RetentionStep(record) + " failed at startup. Kora will retry at the next launch.",
            (hosting + "DeferredStartupRetention", 2, "Cancelled") => RetentionStep(record) + " stopped because Kora was closing.",
            (hosting + "RemainingWorkManagement", 1, "Failure") => "Kora couldn't answer the question about remaining work.",
            (hosting + "SessionAttachmentAnswerWorkflow", 1, "Failure") => "Kora couldn't review the attachment for an answer.",
            (hosting + "SessionConversationService", 4310, "Failure") => "Kora couldn't confirm the conversation request. Check work before sending another request.",
            (hosting + "SessionConversationService", 4311, "CancellationAccepted") => "Kora accepted the cancellation request. Work may still be running.",
            (hosting + "SessionConversationService", 4312, "UnconfirmedReleaseReconciled" or null) =>
                "Kora found the saved outcome of an earlier request." + (Count(record, "Remaining") is { } remaining
                    ? $" Requests still unconfirmed: {remaining}." : string.Empty),
            (hosting + "SessionConversationService", 4313, "LifecycleReviewRefused") => "Kora couldn't review running work. No work was stopped.",
            (hosting + "SessionConversationService", 4314, "ExitPastUnconfirmedEarlierWork" or null) =>
                "Kora continued closing with earlier work unconfirmed." + (Count(record, "Count") is { } count ? $" Unconfirmed requests: {count}." : string.Empty)
                + " Check work before sending another request.",
            (hosting + "SessionConversationService", 4315, "ExitWithUnconfirmedOutcome" or null) =>
                "Kora stopped current work while closing, but couldn't confirm the result. Check work before sending another request.",
            (hosting + "SessionFileAttachmentService", 1, "Failure") => "The conversation attachment operation failed.",
            (hosting + "SessionFileAttachmentService", 2, "Cancelled") => "Inspection of the attachment was cancelled.",
            (hosting + "SessionQueueService", 184, "Failure") => "Kora couldn't process the conversation queue. Check pending work before submitting again.",
            (hosting + "SessionQueueService", 185, "LifecycleReviewRefused") => "Kora couldn't check pending work before stopping. Open Activity and choose Check work.",
            (hosting + "SessionWorkspaceService", 182, "Failure" or null) or ("Kora.SessionsViewModel", 313, "Failure" or null) =>
                "A conversation operation failed. This record does not identify which operation or why.",
            (hosting + "SessionWorkspaceService", 378, "OverviewRead") => "Kora checked the work overview."
                + (Count(record, "Unavailable") is > 0 || Flag(record, "OutputLimited") is true ? " The overview was incomplete." : string.Empty),
            (hosting + "SessionRetentionService", 1, "Completed") => "Conversation cleanup finished."
                + (Count(record, "Archived") is { } archived ? $" Archived: {archived}." : string.Empty)
                + (Count(record, "Deleted") is { } deleted ? $" Deleted: {deleted}." : string.Empty)
                + (Count(record, "Held") is { } held ? $" Kept on hold: {held}." : string.Empty)
                + (Flag(record, "HasMore") is true ? " More conversations are due for review." : string.Empty),
            (hosting + "SessionRetentionService", 2, "Failure") => "Conversation retention failed. Check which conversations are still available in Sessions.",
            (hosting + "SessionRetentionService", 3, "Held") => "Kora paused conversation cleanup because it couldn't confirm the settings or permission to continue.",
            (interaction + "ExactGrantsViewModel", 1, "Failed") => "Kora couldn't manage saved permissions.",
            (interaction + "FileAccess.ScriptFileAccessService", 1, "RequestCompleted") => ResultFor<FileAccessOutcomeKind>(record, "Script file access", "Outcome"),
            (interaction + "FileAccess.ScriptFileAccessService", 2, "RequestFailed") => "The script file access request failed.",
            (interaction + "HostQuestionVoiceReplyService", 1, "ReplyFailure") => "Kora couldn't process the spoken reply. You can use the on-screen choices.",
            (interaction + "LocalEventBroker", 8431, "Failure") => "Kora couldn't check local activity for notices.",
            (interaction + "LocalEventBroker", 8430, "Observed") when Count(record, "Count") is { } events && Count(record, "Omitted") is { } omitted =>
                $"Local events checked for notices: {events}. Omitted: {omitted}.",
            (interaction + "LocalEventBroker", 8432, "QuietChanged") => Flag(record, "Enabled") switch
            {
                true => "Routine notices were silenced for this run of Kora.",
                false => "Routine notices were no longer silenced for this run of Kora.",
                _ => "The temporary quiet setting for routine notices changed.",
            },
            ("Kora.Application.KnowledgeSources.KnowledgeSourceAnswerWorkflow", 1, "Failure") => "Kora couldn't answer from the selected knowledge source.",
            ("Kora.Application.Maintenance.GitHubReleaseMetadataClient", 320, "CheckOutcome") => ResultFor<ReleaseAvailability>(record, "Update check", "Availability"),
            ("Kora.Application.Maintenance.MaintenanceViewModel", 321, "Failure") => "Kora couldn't finish the update operation.",
            ("Kora.Application.Memory.MemoryAdmissionService", 1790, "Result") => ResultFor<MemoryOutcome>(record, Value(record, "MemoryOperation") switch
            {
                "Propose" => "Memory suggestion", "Review" => "Memory review", "Admit" => "Saving a memory",
                "Edit" => "Editing a memory", "Disable" => "Disabling a memory", "Forget" => "Forgetting a memory",
                "Use" => "Using a memory", _ => "Memory request",
            }, "MemoryOutcome"),
            ("Kora.Application.Memory.MemoryAdmissionService", 1791, "Failure") => "Kora couldn't confirm the memory operation.",
            ("Kora.Application.Network.WebSummaryWorkflow", 2, "Failed") => "The web page summary failed.",
            ("Kora.Application.Presentation.ExactAnswerExportReview", 1, "Failure" or "Report") => "Kora couldn't confirm the answer export. Check the destination before exporting again.",
            ("Kora.Application.Screen.ScreenToolWorkflow", 1, "Outcome") => ResultFor<CapabilityOutcome>(record, "Screen tool", "Outcome"),
            ("Kora.Application.Screen.ScreenToolWorkflow", 2, "Failure") => "The screen tool failed.",
            ("Kora.Application.Screen.ScreenToolWorkflow", 3, "RetentionFailed") => "Kora couldn't save the screenshot. No image was shared.",
            ("Kora.Application.Tools.ReadOnlyCapabilityRegistry", 1, "Result") => ResultFor<CapabilityOutcome>(record, "Read-only tool", "CapabilityOutcome"),
            // Routing replies and completion notices share the entire emitted identity.
            (main, 1, "Failure") => "Kora couldn't complete a voice reply or spoken notice.",
            (main, 105, "BuiltInActionExecuting") => BuiltInCommand(record),
            (main, 3100, "EnumerationFailed") => "Kora couldn't list the microphones. Check the available microphones in Windows.",
            (main, 1, "Stopped") => Value(record, "Outcome") switch
            {
                "Disabled" => "Kora stopped listening and released the microphone.",
                "AlreadyDisabled" => "Listening was already off and the microphone was released.",
                "ReleaseUnconfirmed" => "Listening stopped, but Kora couldn't confirm the microphone was released. Check microphone access in Windows.",
                _ => "Kora couldn't confirm the result of stopping listening.",
            },
            (main, 2, "ReleaseFailed") => "Kora couldn't confirm the microphone was released. Check microphone access in Windows.",
            (main, 113, "CallMutationRejected") => Value(record, "Outcome") switch
            {
                "PersistenceFailed" => "Kora couldn't save the call setting. Check the current setting before changing it again.",
                "StaleObservation" => "The call state changed. Check the current call before making the change.",
                "ExactReviewUnavailable" => "Kora couldn't confirm the review of the call setting.",
                _ => "Kora couldn't apply the call setting change.",
            },
            (main, 114, "VoiceDispatchGate") => Value(record, "DispatchGate") switch
            {
                "Admitted" => "Kora accepted a voice command for processing.",
                "RejectedDuplicate" => "Kora blocked a duplicate voice command.",
                "RejectedBeforeQueue" or "RejectedAfterQueue" => "Kora blocked the voice command before it ran.",
                _ => "Kora checked whether a voice command could run.",
            },
            (main, 115, "SessionRetentionPreviewFailed") => "The conversation retention preview failed. Review the current retention settings before previewing again.",
            (main, 115, "CaptionPresentationFailed") => "Kora couldn't display the speech text.",
            (main, 116, "SessionDispositionReviewFailed") => "Kora couldn't review the conversation change. Check the current session in Sessions.",
            (main, 116, "LocalEventCommandFailed") => "Kora couldn't process the local activity command.",
            (main, 117, "MemoryCommandFailed") => "Kora couldn't process the memory command.",
            (main, 118, "QueueCancellationPreparationFailed") => "Kora couldn't prepare the cancellation. Review pending work before cancelling.",
            (main, 118, "WebPagePresentationFailed") => "Kora couldn't display the web result.",
            (main, 119, "ResponseReadFailed") => "Kora couldn't read the current reply aloud.",
            (main, 120, "CurrentResponseActionFailed") => "The action on the current reply failed.",
            (main, 122, "RetainedAttachmentInspectionFailed") => "Kora couldn't inspect the saved attachment.",
            (main, 123, "SpeechInterruptionFailed") => "Kora couldn't confirm that speech stopped.",
            (main, 124, "QuietHoursControlFailed") => "Kora couldn't confirm the quiet hours change.",
            (main, 125, "ExitNotDispatched" or null) => ExitRefusal(record),
            (main, 126, "ExitCloseDispatched" or null) => "Kora sent the request to close the app.",
            (main, 127, "SessionNoticeSpeechFailed") => "Kora couldn't confirm that the new conversation notice was spoken.",
            (main, 128, "ExitSubmittedWorkRetrying" or null) => "Kora was retrying the stop request before closing."
                + (Count(record, "Attempt") is int attempts and > 0 ? $" Attempts so far: {attempts}." : string.Empty),
            (main, 129, "ExitClosingThroughHostShutdown" or null) =>
                "Kora couldn't stop current requests before closing. Shutdown took over cancellation.",
            (main, 130, "ExitStopAttemptOutlastedLimit" or null) =>
                "Kora reached the time limit while waiting for current requests to stop. Shutdown took over cancellation.",
            (main, 131, "ExitLateStopAttemptFailed" or null) =>
                "An attempt to stop current requests failed after the time limit for closing. Check work before sending another request.",
            (main, 630, "WebSummaryFailed") => "Kora couldn't start the local web summary.",
            ("Kora.Application.Visuals.PresenceRenderWorker", 0, "RenderFailed") => "Kora couldn't draw the presence display.",
            ("Kora.Application.Visuals.PresenceRenderWorker", 1, "RenderTransition") => PresenceChange(record),
            ("Kora.Application.Visuals.PresenceRenderWorker", 2, "RenderDiagnosticLimitReached") => "Kora reached the logging limit for presence changes. Later changes aren't shown.",
            ("Kora.Application.Visuals.PresenceRenderWorker", 3, "RenderCompleted") => "Kora stopped drawing the presence display."
                + (Count(record, "PresentedFrames") is { } frames ? $" Frames presented: {frames}." : string.Empty),
            ("Kora.Application.Voice.BoundedAudioOutputCatalog", 230, "EnumerationFailed") => "Kora couldn't list audio outputs. Check the available speakers in Windows.",
            ("Kora.Application.Voice.ComposerDictationService", 1, "Failure") => "Dictation failed. You can type your message.",
            ("Kora.Application.Voice.HandsFreeVoiceRecognitionService", 1, "LifecycleStateChanged") => Value(record, "State") switch
            {
                "Stopped" => "Automatic listening stopped.",
                "WakeListening" => "Kora was listening for its name.",
                "CapturingCommand" => "Kora was listening for a command.",
                "CompletingOperation" => "Kora was finishing a voice operation.",
                "RecoveryRequired" or "Unavailable" => "Automatic listening was unavailable. Check Settings > Speech & audio or keep typing.",
                _ => "The automatic listening state changed.",
            },
            ("Kora.Application.Voice.HandsFreeVoiceRecognitionService", 2, "LifecycleFailed") => "Automatic listening failed. Check Settings > Speech & audio or keep typing.",
            ("Kora.Application.Voice.HandsFreeVoiceRecognitionService", 3, "WakeDetected") => "Kora detected its name.",
            ("Kora.Application.Voice.HandsFreeVoiceRecognitionService", 4, "WakeCommandCaptured") => "Kora heard a command after detecting its name.",
            ("Kora.Application.Voice.HandsFreeVoiceRecognitionService", 5, "WakeWithoutCommand") => "Kora detected its name but heard no command before the time limit.",
            ("Kora.Application.Voice.SpeechPreparationCoordinator", 210, "PreparationFailed") => "Kora couldn't prepare the selected voice. Choose another voice in Settings > Speech & audio.",
            ("Kora.Application.Voice.SpeechPreparationCoordinator", 211, "PreparationCancellationFailed") => "Kora couldn't cancel voice preparation and waited for it to finish.",
            ("Kora.Core.Dependencies.DependencyBootstrapper", 2, "DependencyProbeCompleted" or null) => ComponentCheck(record),
            ("Kora.Core.Dependencies.SqliteDependencyProbe", 5, "SqliteStorageUnavailable" or null) => "Kora couldn't access local storage.",
            ("Kora.Tools.Clipboard.ClipboardSnapshotBroker", 740, "Report") => ResultFor<ClipboardOutcome>(record, "Clipboard preview", "ClipboardOutcome"),
            ("Kora.Tools.Clipboard.ClipboardSnapshotBroker", 741, "ReadFailed") => "Kora couldn't read the clipboard. No text was retained.",
            ("Kora.Tools.Clipboard.ClipboardSnapshotBroker", 742, "StatusReported") => Flag(record, "SnapshotPresent") switch
            {
                true => "A clipboard preview was available.", false => "No clipboard preview was available.",
                _ => "Clipboard preview availability was unknown.",
            },
            ("Kora.Tools.SessionControl.FixedSessionActionBroker", _, "NativeRequestUnconfirmed" or "TerminalAuditUnconfirmed") =>
                "Kora couldn't confirm the Windows action. Don't repeat the request.",
            ("Kora.Tools.Files.FolderAnswers.LocalFolderAnswer", 1, "Failure") => "Kora couldn't answer from the selected folder.",
            ("Kora.Tools.Files.LocalFileAnswer", 1, "Report") => ResultFor<LocalFileAnswerOutcome>(record, "Local file answer", "AnswerOutcome"),
            ("Kora.Tools.Files.LocalFileAnswer", 2, "Failure") => "Kora couldn't answer from the local file.",
            ("Kora.Tools.Files.LocalFilePreview", 742, "Report") => ResultFor<LocalFileOutcome>(record, "Local file preview", "FileOutcome"),
            ("Kora.Tools.Files.LocalFilePreview", 743, "Failure") => "Kora couldn't inspect the local file.",
            ("Kora.Tools.Files.LocalFileSearch", 744, "Report") => ResultFor<LocalFileSearchOutcome>(record, "Local file search", "SearchOutcome"),
            ("Kora.Tools.Files.LocalFileSearch", 745, "Failure") => "Kora couldn't search the local file.",
            ("Kora.Windows.Audio.KokoroTextToSpeechProvider", 209, "PhaseFinished") => KokoroPhase(record),
            ("Kora.Windows.Audio.WindowsVoiceRecognitionService", 1, "ProvisionalObserverFailed") => "Kora stopped receiving provisional speech recognition updates.",
            ("Kora.Windows.Audio.WindowsVoiceRecognitionService", 211, "StaleCaptureCallback") => "Kora ignored an update from an earlier microphone capture.",
            ("Kora.Windows.Audio.WindowsVoiceRecognitionService", 215, "CaptureTranscriptAdmitted") => "Kora accepted recognized speech for a separate command check.",
            ("Kora.Windows.Audio.WindowsTextToSpeechService", 212, "NativePlaybackStopped") => "Windows stopped speech playback.",
            ("Kora.Windows.Audio.WindowsTextToSpeechService", 213, "OutputResourcesReleased") => "Kora released speech playback and cleared the audio buffer.",
            ("Kora.Windows.Audio.WindowsTextToSpeechService", 214, "OutputStopCompleted") => Flag(record, "HadOutput") switch
            {
                false => "There was no speech output to stop.",
                true => "Kora finished stopping speech output.",
                _ => "Kora finished handling the request to stop speech.",
            },
            ("Kora.Windows.Communication.WindowsCommunicationsActivitySource", 4923, "ReleaseFailed") =>
                "Kora couldn't disconnect from Windows call notifications. Call detection may be unavailable.",
            (windows + "ClaudeAccountBroker", 1, "SetupFailed") => "Claude sign-in failed. Check Claude in Settings > Models.",
            (windows + "ClaudeAccountBroker", 3, "CredentialRejected") => "Claude rejected the saved sign-in. Sign in again in Settings > Models.",
            (windows + "ClaudeAccountBroker", 2, "StoredUseFailed") => "Kora couldn't use the saved Claude sign-in. Automatic use paused briefly.",
            (windows + "ClaudeMessagesRuntime", 1, "RequestFailed") => "The Claude request outcome is unknown. Kora didn't repeat the request.",
            (windows + "ClaudeMessagesRuntime", 2, "LeaseRenewalFailed") => "Kora couldn't renew access to the Claude account. Check Claude in Settings > Models.",
            (windows + "ClaudeMessagesRuntime", 3, "ImagesWithheld") => "Kora withheld screenshots from Claude. Check that the selected model accepts images.",
            (windows + "CopilotAccountBroker", 0, "SetupOutputDiscarded") => "GitHub Copilot account setup ended. Kora discarded the late result.",
            (windows + "CopilotAccountBroker", 1, "CredentialRejected") => "GitHub rejected the saved Copilot sign-in. Sign in again in Settings > Models.",
            (windows + "CopilotAccountBroker", 2, "AccountRejected") => "GitHub Copilot didn't accept the account. Check GitHub Copilot in Settings > Models.",
            (windows + "CopilotAccountBroker", 3, "RuntimeStepFailed") => "GitHub Copilot sign-in failed. Check GitHub Copilot in Settings > Models.",
            (windows + "CopilotAccountBroker", 4, "SetupRequestRefused") => "Kora blocked a request during GitHub Copilot setup.",
            (windows + "CopilotAccountBroker", 5, "RefreshUnconfirmed") => "Kora couldn't confirm the GitHub Copilot sign-in renewal. The saved sign-in was kept.",
            (windows + "CopilotAccountBroker", 6, "CatalogueProbeRow") => Flag(record, "ModelEligible") switch
            {
                true => "A GitHub Copilot model qualified for the model list.",
                false => "A GitHub Copilot model was excluded from the model list.",
                _ => "A GitHub Copilot model's eligibility was unknown.",
            },
            (windows + "CopilotAccountBroker", 7, "CatalogueProbeSummary") when Count(record, "EligibleRows") is { } eligible =>
                $"GitHub Copilot models eligible for the list: {eligible}.",
            (windows + "CopilotAccountBroker", 8, "CatalogueProbePublished") when Count(record, "PublishedRows") is { } published =>
                $"GitHub Copilot models listed: {published}.",
            (windows + "CopilotRuntimeLocator", 1, "RuntimeRejected") => "Kora couldn't use the detected GitHub Copilot installation.",
            (windows + "CopilotSdkTurnRuntime", 1, "LateOutputDiscarded") => "Kora discarded late GitHub Copilot output.",
            (windows + "CopilotSdkTurnRuntime", 2, "StopUnconfirmed") => "Kora couldn't confirm GitHub Copilot stopped. Copilot is unavailable. Choose another model.",
            (windows + "CopilotSdkTurnRuntime", 5, "ImagesWithheld") => "Kora withheld screenshots from GitHub Copilot. Check that the selected model accepts images.",
            (windows + "CopilotSdkTurnRuntime", 6, "ToolExchangeDenied") => "Kora refused a tool request from GitHub Copilot.",
            (windows + "CopilotSdkTurnRuntime", 8, "CatalogueReadFailed") => "GitHub Copilot couldn't return its model list. Check GitHub Copilot in Settings > Models or choose another model.",
            (windows + "CopilotSdkTurnRuntime", 9, "RequestBlocked") => "Kora blocked a GitHub Copilot request. Check the message outcome before sending again.",
            (windows + "CopilotSdkTurnRuntime", 3, "TransmissionDenied") => "Kora blocked the final transmission to GitHub Copilot.",
            (windows + "CopilotSdkTurnRuntime", 4, "LeaseRenewalFailed") => "Kora couldn't renew access to the GitHub Copilot account. Check Settings > Models.",
            (windows + "WindowsOllamaRuntimeObservation", 2, "ProcessVerificationFailed") => "Kora couldn't verify the running Ollama service.",
            (windows + "WindowsOllamaRuntimeObservation", 1, "ObservationUnavailable") => "Kora couldn't check Ollama. Check that Ollama is running.",
            (windows + "WindowsOllamaModelSource", 1, "ModelUnavailable") => "On-device models were unavailable. Check that Ollama is running and has an installed model.",
            (windows + "WindowsOllamaRuntimeResolver", 1, "Unavailable") => Value(record, "Reason") is "process-identity-unconfirmed"
                ? "Kora couldn't verify the running Ollama service."
                : "Kora couldn't use the selected on-device model. Check Ollama and the selected model in Settings > Models.",
            (windows + "WindowsOllamaToolTransport", 4810, "TransportCompleted") => ResultFor<ModelTurnOutcome>(record, "Ollama tool request", "Outcome"),
            (windows + "WindowsOllamaToolTransport", 4811, "VisionUnavailable") => "Kora withheld screenshots because the selected on-device model didn't report image support.",
            ("Kora.Windows.Presentation.WindowsExactAnswerExportWriter", 1, "Failure") => Flag(record, "Published") switch
            {
                true => "The answer export reported an error after the file was published. Check the destination before exporting again.",
                false => "The answer export failed before publication.",
                _ => "Kora couldn't confirm the answer export. Check the destination before exporting again.",
            },
            ("Kora.Windows.Screen.WindowsScreenCaptureSource", 9402, "ScreenOperationFailed") => "Kora couldn't complete the screen capture step.",
            ("Kora.Windows.Screen.WindowsScreenCaptureSource", 9403, "CaptureAffinityRestoreFailed") => "Kora couldn't restore capture settings. Some Kora windows may stay hidden in screenshots.",
            ("Kora.Windows.Screen.WindowsScreenCaptureSource", 9404, "WindowCaptureFellBack") => "Window capture failed. Kora used a screen copy instead.",
            ("Kora.Windows.Screen.WindowsSystemInventorySource", 9412, "InventoryCompleted") when Count(record, "RecordCount") is { } records =>
                $"System information records returned: {records}." + (Count(record, "UnavailableCount") is > 0 ? " Some details were unavailable." : string.Empty),
            ("Kora.Windows.Screen.WindowsSystemInventorySource", 9411, "InventoryFailed") => "Kora couldn't read system information.",
            ("Kora.Windows.Scripts.WindowsScriptHost", _, "RunFinished") => ResultFor<ScriptRunOutcome>(record, "Script run", "Outcome"),
            ("Kora.Windows.Scripts.WindowsScriptHost", _, "StopFailed") => "Kora couldn't stop the script. Check whether it's still running before starting another run.",
            ("Kora.Windows.Scripts.WindowsScriptHost", _, "JoinFailed") => "Kora couldn't confirm the script stopped. Scripts are unavailable until Kora restarts.",
            ("Kora.Windows.Scripts.WindowsScriptHost", _, "ProtocolFailed") => "Communication with the script failed. Kora stopped the run.",
            ("Kora.Windows.Skills.WindowsOwnedDeclarativeSkillStore", 7840, "PublicationRetrying") => "Windows blocked publishing the skill. Kora will try again.",
            ("Kora.Windows.Skills.WindowsOwnedDeclarativeSkillStore", 7842, "OrphanStagingReaped") => "Kora removed temporary files from an unpublished skill.",
            ("Kora.Windows.Skills.WindowsOwnedDeclarativeSkillStore", 7841, "StagingCleanupFailed") => "Kora couldn't remove temporary files from an unpublished skill.",
            ("Kora.Windows.Skills.WindowsOwnedDeclarativeSkillStore", 7843, "OrphanStagingRetained") => "Kora kept temporary skill files because cleanup failed.",
            ("Kora.Windows.Skills.RuntimeSetup.WindowsBundledRuntimeSetup", 7830, "InspectionFailed") => "Kora couldn't check the software needed for built-in skills.",
            ("Kora.Windows.Skills.RuntimeSetup.WindowsBundledRuntimeSetup", 7831, "SetupFailed") => "Kora couldn't finish setup for built-in skills. Check the installation before repeating setup.",
            ("Kora.Windows.Storage.WindowsSqliteDiagnosticRetention", 208, "Pruned") => "Log cleanup finished."
                + (Count(record, "LogCount") is { } logs ? $" Log entries removed: {logs}." : string.Empty)
                + (Count(record, "SpanCount") is { } spans ? $" Operation records removed: {spans}." : string.Empty)
                + (Count(record, "LinkCount") is { } links ? $" Links removed: {links}." : string.Empty)
                + (Flag(record, "HasMore") is true ? " More records are due for removal." : string.Empty),
            ("Kora.Windows.Storage.WindowsSegmentedEvidenceReader", 217, "ValidationRetried") => "Kora retried the check of saved logs after it was interrupted.",
            ("Kora.Windows.Storage.WindowsSegmentedEvidenceReader", 216, "ReadFailed") => "Kora couldn't read saved activity. The results are incomplete.",
            ("Kora.Windows.Storage.WindowsSqliteSessionRetentionPlannerReader", 209, "ObservationRejected") => "Kora rejected an outdated or unavailable conversation retention preview.",
            ("Kora.AgentProfileEditorController", 7470, "AuthoringFailed") => "Editing the agent failed.",
            ("Kora.AgentRunController", 1, "Failed") => "Kora couldn't confirm the agent operation.",
            ("Kora.AgentRunSetController", 5920, "Failed") => "An independent agent operation failed.",
            ("Kora.App", 0, "RendererApplied") => "Kora switched how it draws the presence display.",
            ("Kora.App", 1, "RendererSwitchFailed") => "Kora couldn't switch how it draws the presence display.",
            ("Kora.App", 2, "ExitRequestRefused") => "Kora refused a command-line exit request.",
            ("Kora.ArtifactCatalogueReloadService", 2600, "ArtifactReloaded") => "Kora reloaded customizations."
                + (Count(record, "ArtifactCount") is { } loaded ? $" Items loaded: {loaded}." : string.Empty),
            ("Kora.ArtifactCatalogueReloadService", 2603, "ArtifactFilesSkipped") => "Kora skipped customization files it couldn't use."
                + (Count(record, "SkippedCount") is { } skipped ? $" Files skipped: {skipped}." : string.Empty),
            ("Kora.ArtifactCatalogueReloadService", 2601, "ArtifactReloadFailed") => "Kora couldn't reload customizations. Saved instructions were unavailable.",
            ("Kora.ArtifactCatalogueReloadService", 2602, "ArtifactWatcherFailed") => "Kora couldn't monitor customization changes. It will retry monitoring and reloading.",
            ("Kora.AttachmentCatalogueViewModel", 1, "Failure") => "Kora couldn't load saved attachments.",
            ("Kora.BundledFixedActionController", _, "Failed") => "Kora couldn't confirm the built-in Windows action. Check its effect before repeating it.",
            ("Kora.BundledFixedActionController", _, "NativeRequestFailed") => "Windows rejected the built-in action.",
            ("Kora.ClaudeAccountWindowController", 1, "SetupFailed") => "Claude account setup failed. Check Claude in Settings > Models.",
            ("Kora.CopilotAccountWindowController", 0, "SetupFailed") => "GitHub Copilot account setup failed. Check GitHub Copilot in Settings > Models.",
            ("Kora.CustomizationDiscoveryController", 1, "Failure") => "Kora couldn't confirm which customizations are available.",
            ("Kora.CustomizationWindowController", 1, "Failure") => "Kora couldn't process the spoken answer in the editor. Use the on-screen choices.",
            ("Kora.CustomizationWindowController", 1, "DraftRejected") => "Kora rejected the structure of the edited instructions or prompt.",
            ("Kora.CustomizationWindowController", _, "CustomizationFailed") => "The customization operation failed.",
            ("Kora.DetailWindowController", 311, "ClipboardFailure") => "Kora couldn't copy the details to the clipboard.",
            ("Kora.DetailWindowController", 312, "ConversationSourceFailure") => "Kora closed the details because it couldn't verify the conversation source.",
            ("Kora.DetailWindowController", 313, "AutomaticPublicationUnavailable") => "Kora couldn't confirm that Details opened automatically. Open Details manually.",
            ("Kora.EvidenceViewModel", 312, "Failure") => "Kora couldn't finish inspecting saved activity.",
            ("Kora.EvidenceViewModel", 315, "MotionFailure") => "Kora couldn't check the motion preference. The search animation was unavailable.",
            ("Kora.EvidenceViewModel", 7200, "Failure") => "Kora couldn't complete the GitHub problem report operation.",
            ("Kora.InstructionUseController", 1, "Failed") => "Kora couldn't use the instructions for this request.",
            ("Kora.ModelHandoffWindowController", 1, "Failure") => "The AI handoff review failed. This does not confirm approval or transmission.",
            ("Kora.NamedSkillInvocationController", 1, "UseFailed") => "Kora couldn't confirm the named skill operation.",
            ("Kora.NativeDetailRenderer", 310, "RenderFallback") => "Kora used a simpler view for the details.",
            ("Kora.NativeQuestionViewModel", 310, "QuestionFailure") => "Kora couldn't complete the question.",
            ("Kora.NativeQuestionViewModel", 311, "ClipboardFailure") => "Kora refused a clipboard answer.",
            ("Kora.ObservationWorkflowController", 1, "WorkflowFailed") => "Kora couldn't complete the observation.",
            ("Kora.OwnedSkillEditorController", 4401, "AuthoringFailed") => "Editing the skill failed.",
            ("Kora.OwnedSkillInvocationController", 0, "UseFailed") => "Kora couldn't use the saved skill.",
            ("Kora.PromptParameterController", 7310, "PreparationFailed") => "Kora couldn't prepare the prompt.",
            ("Kora.QuestionWindowController" or "Kora.NativeQuestionViewModel", 1, "ActivationFailed") => "Kora couldn't bring the question into view.",
            ("Kora.QuestionWindowController", 311, "QueryFailure") => "The version review failed.",
            ("Kora.SessionsViewModel", 7330, "Unavailable") => "Kora couldn't display the saved screenshot thumbnails.",
            ("Kora.SessionsViewModel", 317, "SessionLifecycleStale") => "Kora stopped the session change because the selection or its state changed. Check the current session in Sessions.",
            ("Kora.SharedSkillInvocationController", 1, "UseFailed") => "Kora couldn't use the reviewed shared skill.",
            ("Kora.SharedSkillSourcesWindowController", _, "InspectionFailed") => "Kora couldn't inspect the shared skills.",
            ("Kora.StaticHtmlDetailRenderer", 316, "RenderFallback") => "Kora used a simpler view for the HTML details.",
            _ => null,
        };
    }

    private static string KokoroPhase(EvidenceRecord record)
    {
        var step = Value(record, "Phase") switch
        {
            "language-preparation" => "Preparing the Kokoro language data",
            "voice-loading" => "Loading the Kokoro voice",
            "model-loading" => "Loading the Kokoro speech model",
            "synthesis" => "Generating Kokoro speech",
            _ => "Kokoro speech processing",
        };
        var outcome = Flag(record, "Succeeded") switch
        {
            true => " succeeded", false => " failed", _ => " ended with an unknown result",
        };
        return step + outcome + Timing(record, "ElapsedMilliseconds") + ".";
    }

    private static string StartupTiming(EvidenceRecord record)
    {
        var phase = Value(record, "StartupPhase") switch
        {
            "ManagedEntryPreparation" => "Preparing Kora",
            "InstanceVerification" => "Checking for another instance",
            "OwnershipAdmission" => "Checking which instance can start",
            "OwnerPreparation" => "Preparing the main instance",
            "FileLoggerCreation" => "Opening log files",
            "ServicePreferences" => "Loading service settings",
            "TaskStoreInitialization" => "Opening saved work",
            "InteractionStoreInitialization" => "Opening saved interactions",
            "ServiceRegistration" => "Registering services",
            "ServiceProviderConstruction" => "Preparing services",
            "LoggerFactoryInitialization" => "Preparing logging",
            "AuditRetentionPreparation" => "Preparing audit cleanup",
            "DiagnosticRetentionPreparation" => "Preparing log cleanup",
            "DurableHostRecovery" => "Checking interrupted work",
            "SessionRetentionPreparation" => "Preparing conversation cleanup",
            "ArtifactCatalogueStart" => "Starting the customization catalogue",
            "AvaloniaPlatformSetup" => "Preparing the desktop",
            "ApplicationXamlLoad" => "Loading the interface",
            "AvaloniaFrameworkStartup" => "Starting the interface",
            "MainViewModelConstruction" => "Preparing the main window",
            "DesktopFrameworkInitialization" => "Starting the desktop",
            "StartupUiIdle" => "Waiting for the interface to become idle",
            _ => "Unidentified step",
        };
        return "Startup: " + phase + Timing(record, "PhaseMilliseconds") + ".";
    }

    private static string ComponentCheck(EvidenceRecord record)
    {
        var component = Value(record, "DependencyId") switch
        {
            "kora.storage" => "Local folders", "kora.sqlite" => "Local database",
            "powershell.runtime" => "PowerShell", "local.inference" => "On-device AI",
            "copilot.cli" => "GitHub Copilot CLI", _ => "Setup component",
        };
        return component + (Value(record, "Readiness") switch
        {
            "Ready" => ": ready.", "Missing" => ": missing.", "NeedsConfiguration" => ": setup required.",
            "Incompatible" => ": incompatible version.", "Blocked" => ": blocked.", "Failed" => ": setup check failed.",
            _ => ": readiness unknown.",
        });
    }

    private static string ExitRefusal(EvidenceRecord record) => Value(record, "ExitReason") switch
    {
        "AlreadyClosing" or "AlreadyDispatched" => "Kora was already closing.",
        "SessionLocked" or "ObservedSessionLocked" => "Kora couldn't close because Windows was locked. Unlock Windows before exiting.",
        "SubmittedWorkReviewActive" or "SubmittedWorkPrivateReview" => "Kora couldn't close during a review of running work. Finish the review before exiting.",
        "SubmittedWorkUnconfirmed" or "SubmittedWorkNotSettled" => "Kora couldn't confirm that current requests stopped. Open Activity and choose Check work.",
        "OperationCancelled" => "Closing Kora was cancelled.",
        "AuditUnavailable" => "Kora couldn't close because the audit was unavailable.",
        _ => "Kora didn't send the close request. Check running work before exiting.",
    };

    private static string BuiltInCommand(EvidenceRecord record)
    {
        var command = Value(record, "BuiltInAction") switch
        {
            "ShowApplication" => "Show Kora", "HideApplication" => "Hide Kora", "ExitApplication" => "Exit Kora",
            "RestartApplication" => "Restart Kora", "OpenSettings" => "Open Settings", "OpenDocumentation" => "Open documentation",
            "OpenSetup" => "Open setup", "ShowHelp" => "Show help", "ShowVersion" => "Show version",
            "ShowStatus" => "Show status", "ShowCurrentTaskProgress" => "Check work", "CancelTask" => "Cancel work",
            "StopSpeaking" => "Stop speaking", "LockMachine" => "Lock Windows", "ProposeShutdown" => "Review shutdown",
            "ProposeRestart" => "Review restart", "CancelPowerAction" => "Cancel the power action",
            "ShowPowerStatus" => "Show power status", "ShowModelExecution" => "Show AI service access",
            "EnableLocalModels" => "Enable on-device models", "DisableLocalModels" => "Disable on-device models",
            "EnableHostedModels" => "Enable hosted models", "DisableHostedModels" => "Disable hosted models",
            "DisableListening" => "Stop listening", "StopAllWork" => "Stop all work", _ => null,
        };
        return command is null ? "Kora started a built-in command." : "Command started: " + command + ".";
    }

    private static string SpeechSetup(EvidenceRecord record) => Value(record, "Operation") switch
    {
        "Prepare" => "Speech data setup", "Verify" => "Speech data verification", "Remove" => "Speech data removal",
        _ => "Speech data operation",
    };

    private static string PresenceChange(EvidenceRecord record)
    {
        var state = Value(record, "State") switch
        {
            "Hidden" => "hidden", "Listening" => "listening", "Calculating" => "thinking", "Waiting" => "waiting",
            "Executing" => "working", "Success" => "success", "Failure" => "failure", "Information" => "information",
            _ => null,
        };
        var display = state is null ? "Presence display" : $"Presence display ({state})";
        return display + (Flag(record, "PositiveOpacityPresented") switch
        {
            true => ": a visible frame was presented.",
            false => ": no visible frame was presented.",
            _ when Flag(record, "RequestedVisible") is true => ": requested to appear.",
            _ when Flag(record, "RequestedVisible") is false => ": requested to hide.",
            _ => ": visibility unknown.",
        });
    }

    private static string Service(EvidenceRecord record) => Value(record, "Service") switch
    {
        "Copilot" => "GitHub Copilot",
        "Claude" => "Claude",
        "Ollama" => "Ollama",
        _ => "AI service",
    };

    private static string RetentionStep(EvidenceRecord record) => Value(record, "RetentionStep") switch
    {
        "Sessions" => "Conversation retention",
        "Diagnostics" => "Diagnostic retention",
        "Audit" => "Audit retention",
        _ => "Retention processing",
    };

    private static string ResultFor<T>(EvidenceRecord record, string subject, string field) where T : struct, Enum
    {
        var value = Value(record, field);
        return subject + ": " + OutcomeText(value is not null && Enum.IsDefined(typeof(T), value) ? value : null);
    }

    private static string OutcomeText(string? value) => value switch
    {
        "Succeeded" => "succeeded.",
        "Completed" => "finished.",
        "CompletedWithErrors" => "finished with errors. Check the effects before running it again.",
        "Invalid" => "couldn't start because the script contains errors.",
        "Offered" => "offered for review.",
        "Approved" => "approved, not yet confirmed sent.",
        "Declined" => "declined.",
        "Removed" => "removed.",
        "Failed" => "failed.",
        "Denied" or "AccessDenied" or "SourceUseDenied" => "access denied.",
        "DeniedEgress" => "sending data was blocked.",
        "TimedOut" => "timed out.",
        "AuthenticationRequired" => "sign-in required. Check the service in Settings > Models.",
        "QuotaExceeded" => "the AI service reached its usage limit.",
        "EnvelopeRejected" => "the request was rejected.",
        "InvalidTransition" => "this change was not allowed in the current state.",
        "Unavailable" or "SourceUseUnavailable" or "SourceUsePolicyUnavailable" => "unavailable.",
        "Cancelled" => "cancelled.",
        "Expired" => "expired.",
        "Stale" or "Changed" or "RevisionConflict" => "the source changed. Review the current version.",
        "Busy" => "busy.",
        "NotFound" => "not found.",
        "Cleared" => "cleared.",
        "Captured" => "captured.",
        "Reused" => "the previous capture was reused.",
        "Revoked" => "access revoked.",
        "Empty" => "the clipboard was empty.",
        "Unsupported" or "UnsupportedFormat" => "unsupported format.",
        "Oversize" or "ContextLimit" or "CapacityExceeded" => "the size limit was reached.",
        "InvalidText" => "the text couldn't be read.",
        "InvalidQuery" or "InvalidQuestion" => "the question couldn't be used.",
        "InvalidResponse" => "the reply couldn't be verified.",
        "ReviewRequired" => "review required.",
        "Reviewed" => "reviewed.",
        "Granted" or "Admitted" => "allowed. This does not confirm execution.",
        "Matched" => "matches found.",
        "NoMatch" or "NoEvidence" => "no match found.",
        "Available" => "an update is available.",
        "UpToDate" => "no update was needed.",
        "RateLimited" => "the service limited requests.",
        _ => "outcome unconfirmed.",
    };
}

namespace Kora.Core.Conversation;

/// <summary>A spoken request with any leading submission phrase removed.</summary>
public readonly record struct SpokenSubmission(PromptSubmissionMode? Mode, string Body);

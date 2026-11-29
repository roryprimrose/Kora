namespace Kora.Core.Conversation;

/// <summary>How an explicitly submitted ordinary prompt treats a turn already answering in the same conversation.</summary>
public enum PromptSubmissionMode
{
    /// <summary>Wait behind the running turn and earlier pending prompts in arrival order.</summary>
    Queue,

    /// <summary>Accept the prompt ahead of earlier pending prompts, then cancel the running turn.</summary>
    StopAndSend,
}

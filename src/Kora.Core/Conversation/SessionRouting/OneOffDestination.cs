namespace Kora.Core.Conversation.SessionRouting;

/// <summary>Where a voice request classified as a self-contained one-off question is proposed when it would otherwise start New.</summary>
public enum OneOffDestination
{
    NewChat,
    QuickQuestions,
    LastChat,
}

namespace Kora.Core.Conversation;

/// <summary>How much of Kora's reply to a chat command session history keeps. Unclassified replies keep only a marker.</summary>
public enum KoraEntryRetention
{
    Marker,
    Content,
}

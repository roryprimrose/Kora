using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

using Kora.Core.Hosting;

namespace Kora.Core.Conversation;

/// <summary>
/// Kora's retained reply to one command typed in a chat. Host-recorded history only: never an instruction,
/// approval, grant or model input. A marker keeps no reply content.
/// </summary>
public sealed record KoraConversationEntry(HostRequest Request, HostRevision Generation, long Sequence,
    long AfterMessageSequence, DateTimeOffset SubmittedAt, DateTimeOffset CompletedAt, string Command,
    KoraEntryRetention Retention, KoraEntryOutcome Outcome, string Title, string Body)
{
    private static readonly JsonSerializerOptions StorageOptions = new()
    {
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { ConfigureSerialization } },
    };

    public const int MaximumSessionEntries = 200;
    public const int MaximumStorageUtf8Bytes = 32768;
    public const string MarkerTitle = "Kora handled this command.";
    public const string MarkerBody = "Its reply isn't kept in this chat.";
    public int Version { get; init; } = 1;
    public IReadOnlyList<SettingsLink> SettingsLinks { get; init; } = [];

    public bool Equals(KoraConversationEntry? other) => other is not null
        && Request == other.Request && Generation == other.Generation && Sequence == other.Sequence
        && AfterMessageSequence == other.AfterMessageSequence && SubmittedAt == other.SubmittedAt
        && CompletedAt == other.CompletedAt && Retention == other.Retention && Outcome == other.Outcome
        && Version == other.Version && string.Equals(Command, other.Command, StringComparison.Ordinal)
        && string.Equals(Title, other.Title, StringComparison.Ordinal) && string.Equals(Body, other.Body, StringComparison.Ordinal)
        && (ReferenceEquals(SettingsLinks, other.SettingsLinks)
            || SettingsLinks is not null && other.SettingsLinks is not null && SettingsLinks.SequenceEqual(other.SettingsLinks));

    public override int GetHashCode() => HashCode.Combine(Request, Generation, Sequence);

    /// <summary>Keeps existing audit-bound entries byte-identical when they have no Settings links.</summary>
    public static void ConfigureSerialization(JsonTypeInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        if (info.Type != typeof(KoraConversationEntry)) { return; }
        info.Properties.Single(property => string.Equals(property.Name, nameof(SettingsLinks), StringComparison.Ordinal))
            .ShouldSerialize = static (_, value) => value is not IReadOnlyList<SettingsLink> { Count: 0 };
    }

    public static KoraConversationEntry Create(KoraEntryAdmission admission, long sequence, DateTimeOffset completedAt,
        KoraEntryRetention retention, KoraEntryOutcome outcome, string title, string body,
        IReadOnlyList<SettingsLink>? settingsLinks = null)
    {
        ArgumentNullException.ThrowIfNull(admission);
        admission.Validate();
        var marker = retention == KoraEntryRetention.Marker;
        var entry = new KoraConversationEntry(admission.Request, admission.Generation, sequence,
            admission.AfterMessageSequence, admission.SubmittedAt, completedAt, admission.Command, retention, outcome,
            marker ? MarkerTitle : title, marker ? MarkerBody : body)
        {
            SettingsLinks = marker || settingsLinks is null ? [] : Array.AsReadOnly(settingsLinks.ToArray()),
        };
        entry.Validate();
        return entry;
    }

    public void Validate()
    {
        if (Version != 1 || Request is null || Request.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || Request.InvocationId is not null
            || !ConversationMessageProvenance.IsValidGeneration(Generation.Value)
            || Sequence is <= 0 or > MaximumSessionEntries
            || AfterMessageSequence is < 0 or > ConversationText.MaximumSessionMessages
            || SubmittedAt.Offset != TimeSpan.Zero || CompletedAt.Offset != TimeSpan.Zero || CompletedAt < SubmittedAt
            || !Enum.IsDefined(Retention) || !Enum.IsDefined(Outcome) || Command is null || Title is null || Body is null
            || SettingsLinks is null
            || Retention == KoraEntryRetention.Marker
                && (!string.Equals(Title, MarkerTitle, StringComparison.Ordinal) || !string.Equals(Body, MarkerBody, StringComparison.Ordinal)
                    || SettingsLinks.Count != 0))
        { throw new InvalidDataException("The retained Kora chat entry is invalid."); }
        Request.RequestId.Validate();
        Request.SessionId.Validate();
        Request.TaskId.Validate();
        ConversationText.Validate(Command, submission: true);
        ConversationText.Validate(Title, submission: true);
        ConversationText.Validate(Body);
        foreach (var link in SettingsLinks)
        {
            if (link is null) { throw new InvalidDataException("The retained Settings link is invalid."); }
            link.Validate();
        }
        if (JsonSerializer.SerializeToUtf8Bytes(this, StorageOptions).Length > MaximumStorageUtf8Bytes)
        { throw new InvalidDataException("The complete Kora chat entry exceeds 32768 UTF-8 bytes; nothing was retained partially."); }
    }
}

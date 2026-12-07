using Kora.Core.Conversation;

namespace Kora.Application.ViewModels;

/// <summary>The outcome of text sent in a chat: either not a Kora command, or Kora's reply to one.</summary>
public sealed record ChatCommandResult(bool IsCommand, KoraEntryRetention Retention, KoraEntryOutcome Outcome,
    string Title, string Body)
{
    public IReadOnlyList<ResponseAction> Actions { get; init; } = [];

    public bool Equals(ChatCommandResult? other) => other is not null
        && IsCommand == other.IsCommand && Retention == other.Retention && Outcome == other.Outcome
        && string.Equals(Title, other.Title, StringComparison.Ordinal)
        && string.Equals(Body, other.Body, StringComparison.Ordinal)
        && (ReferenceEquals(Actions, other.Actions)
            || Actions.SequenceEqual(other.Actions));

    public override int GetHashCode() => HashCode.Combine(IsCommand, Retention, Outcome, Title, Body);

    public static ChatCommandResult NotACommand { get; } =
        new(false, KoraEntryRetention.Marker, KoraEntryOutcome.Information, string.Empty, string.Empty);
}

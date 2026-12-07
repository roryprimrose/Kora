using Kora.Core.Conversation;

namespace Kora.Application.ViewModels;

/// <summary>The outcome of text sent in a chat: either not a Kora command, or Kora's reply to one.</summary>
public sealed record ChatCommandResult(bool IsCommand, KoraEntryRetention Retention, KoraEntryOutcome Outcome,
    string Title, string Body)
{
    public IReadOnlyList<ResponseAction> Actions { get; init; } = [];

    public static ChatCommandResult NotACommand { get; } =
        new(false, KoraEntryRetention.Marker, KoraEntryOutcome.Information, string.Empty, string.Empty);
}

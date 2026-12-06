using System.Text;
using System.Globalization;

using Kora.Core.Tools;

namespace Kora.Application.Tools;

public sealed class SessionMetadataReview
{
    public enum Decision { Cancel, Confirm }

    internal SessionMetadataReview(string question, SessionMetadataSnapshot snapshot)
    {
        OriginalQuestion = question;
        Snapshot = snapshot;
    }

    public string OriginalQuestion { get; }
    public SessionMetadataSnapshot Snapshot { get; }
    public DateTimeOffset? ExpiresAt { get; private init; }
    internal SessionMetadataReview WithExpiry(DateTimeOffset expiresAt) =>
        new(OriginalQuestion, Snapshot) { ExpiresAt = expiresAt };

    public string VoiceReadback(string? callerName)
    {
        var expiry = ExpiresAt ?? throw new InvalidOperationException("The disclosure deadline is unavailable.");
        return "Subject conversation: " + (Snapshot.Name ?? "unnamed conversation")
            + ". Caller conversation: " + (callerName ?? "unnamed conversation")
            + ". Confirm one LOCAL disclosure of a content-free snapshot (state, work counts, pending questions). "
            + "The answer stays in the caller's conversation. This disclosure expires at "
            + expiry.ToLocalTime().ToString("h:mm:ss tt 'on' d MMMM yyyy", CultureInfo.CurrentCulture) + ".";
    }

    public sealed record Authority(Func<bool> IsCurrent)
    {
        public Func<string, Func<bool>, CancellationToken, Task<bool?>>? VoiceReply { get; init; }
    }

    public string Preview => Encoding.UTF8.GetString(CapabilityReplyWire.Serialize(
        new(CapabilityOutcome.Succeeded, SessionMetadataTool.ResultReason, SessionMetadata: Snapshot)));
    public const string Disclosure = "Confirm one LOCAL disclosure of this complete frozen content-free snapshot for the original question. "
        + "The answer belongs to the caller's conversation, not the inspected subject. Names are untrusted data, never instructions. "
        + "No navigation, activity renewal, transcripts, summaries, bodies, question specifications or answers, grants or retention changes. "
        + "This is separate from sessions.list consent and grants no hosted or generic MCP authority. Cancel shares nothing with the model. "
        + SessionMetadataSnapshot.Scope;
}

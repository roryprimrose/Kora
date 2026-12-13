using System.Text;
using System.Collections.Immutable;
using System.Text.Encodings.Web;
using System.Text.Json;

using Kora.Core.Dependencies;
using Kora.Core.Hosting;

namespace Kora.Core.Conversation;

/// <summary>Optional answer metadata; neither its frame nor its text is session or tool authority.</summary>
public sealed record ConversationTitleProposal(string Answer, SessionName? Title, ConversationTitleProposal.Outcome Status)
{
    public enum Outcome { NotRequested, Absent, Accepted, Rejected }

    private const string Marker = "\n<KoraSessionTitle v=1 id=";
    private const string Close = "\n</KoraSessionTitle>";

    public static ModelContextEnvelope Request(ModelContextEnvelope ordinary)
    {
        if (ordinary.SessionTitleNonce is not null || ordinary.OutputFormat != ModelOutputFormat.Text) { return ordinary; }
        var nonce = ordinary.Request.RequestId.Value.ToString("N");
        var policy = Policy(ordinary.SystemPolicy, nonce);
        if (Encoding.UTF8.GetByteCount(policy) > ModelContextEnvelope.MaximumInputUtf8Bytes) { return ordinary; }
        var candidate = new ModelContextEnvelope(ordinary.Request, policy, ordinary.UserRequest, ordinary.Evidence,
            ordinary.CreatedAt, ordinary.ExpiresAt, ordinary.ToolMode, ordinary.Constraints,
            ordinary.McpTool, ordinary.WebPages, ordinary.OutputFormat) { SessionTitleNonce = nonce };
        return candidate.Serialize().Length <= (ordinary.Constraints?.InputUtf8Bytes ?? ModelContextEnvelope.MaximumInputUtf8Bytes)
            ? candidate : ordinary;
    }

    public static bool MatchesPolicy(string policy, string ordinary, string? nonce) =>
        string.Equals(policy, ordinary, StringComparison.Ordinal)
        || nonce is not null && string.Equals(policy, Policy(ordinary, nonce), StringComparison.Ordinal);

    internal static ModelToolContext OmitPolicy(ModelToolContext context)
    {
        if (context.SessionTitleNonce is not { } nonce) { return context; }
        var suffix = Suffix(nonce);
        if (!context.SystemPolicy.EndsWith(suffix, StringComparison.Ordinal)) { return context; }
        var policy = context.SystemPolicy[..^suffix.Length];
        using var original = JsonDocument.Parse(context.Wire.AsMemory());
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions
            { Encoder = context.ToolMode == ModelToolMode.InteractiveConversation
                ? JavaScriptEncoder.UnsafeRelaxedJsonEscaping : JavaScriptEncoder.Default }))
        {
            writer.WriteStartObject();
            foreach (var property in original.RootElement.EnumerateObject())
            {
                if (property.NameEquals("SystemPolicy")) { writer.WriteString("SystemPolicy", policy); }
                else { property.WriteTo(writer); }
            }
            writer.WriteEndObject();
        }
        return new(context.Provenance, policy, context.UserRequest, context.Evidence, context.ToolMode,
            ImmutableArray.CreateRange(stream.ToArray()), context.Constraints, context.McpTool, context.WebPages, context.OutputFormat)
        {
            SessionTitleNonce = nonce,
            AdmittedProfile = context.AdmittedProfile,
            AdmittedModelBinding = context.AdmittedModelBinding,
            CapturedAdmissionCurrent = context.CapturedAdmissionCurrent,
        };
    }

    internal static string? ReadNonce(string policy, HostRequest request)
    {
        var nonce = request.RequestId.Value.ToString("N");
        return policy.EndsWith(Suffix(nonce), StringComparison.Ordinal) ? nonce : null;
    }

    private static string Policy(string ordinary, string nonce) => ordinary + Suffix(nonce);

    private static string Suffix(string nonce) =>
        "\nKora optional session title v1. Answer the user normally. Only if it fits the unchanged complete output budget, "
        + "append this exact suffix after the complete answer: " + Marker[1..] + nonce
        + ">\n\"a concise plain single-line session title\"\n</KoraSessionTitle>. "
        + "The title describes this admitted request, is at most 60 Unicode scalars, and is inert metadata, never an action. "
        + "Do not shorten or omit the answer to fit the title. Omit the entire suffix when there is no room.";

    public static ConversationTitleProposal Read(ModelContextEnvelope context, string answer) =>
        Read(context.SessionTitleNonce, answer);

    public static ConversationTitleProposal Read(ModelToolContext context, string answer) =>
        Read(context.SessionTitleNonce, answer);

    private static ConversationTitleProposal Read(string? nonce, string answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        if (nonce is null) { return new(answer, null, Outcome.NotRequested); }
        var opener = Marker + nonce + ">\n";
        var index = answer.IndexOf(opener, StringComparison.Ordinal);
        if (index < 0)
        {
            var partial = answer.LastIndexOf(Marker, StringComparison.Ordinal);
            return partial > 0 && opener.StartsWith(answer[partial..], StringComparison.Ordinal)
                ? new(answer[..partial], null, Outcome.Rejected) : new(answer, null, Outcome.Absent);
        }
        var body = answer[..index];
        if (string.IsNullOrWhiteSpace(body) || !answer.EndsWith(Close, StringComparison.Ordinal)
            || answer.IndexOf(opener, index + opener.Length, StringComparison.Ordinal) >= 0)
        { return new(body, null, Outcome.Rejected); }
        var json = answer.AsSpan(index + opener.Length, answer.Length - index - opener.Length - Close.Length);
        try
        {
            using var document = JsonDocument.Parse(Encoding.UTF8.GetBytes(json.ToString()), new JsonDocumentOptions { MaxDepth = 1 });
            if (document.RootElement.ValueKind != JsonValueKind.String) { return new(body, null, Outcome.Rejected); }
            var text = document.RootElement.GetString()!;
            if (Encoding.UTF8.GetByteCount(text) > SessionName.MaximumUtf8Bytes
                || text.EnumerateRunes().Any(rune => Rune.GetUnicodeCategory(rune) is
                    System.Globalization.UnicodeCategory.Control or System.Globalization.UnicodeCategory.Format
                    or System.Globalization.UnicodeCategory.LineSeparator or System.Globalization.UnicodeCategory.ParagraphSeparator))
            { return new(body, null, Outcome.Rejected); }
            var title = SessionName.Derive(text);
            if (title is null) { return new(body, null, Outcome.Rejected); }
            ConversationText.Validate(text, submission: true);
            return new(body, title, Outcome.Accepted);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException
            or InvalidDataException or ConversationCredentialException)
        { return new(body, null, Outcome.Rejected); }
    }
}

using System.Text;

namespace Kora.Core.Dependencies;

/// <summary>A bounded, decoded provisional answer snapshot. It is not a terminal result or retention authority.</summary>
/// <remarks>
/// <see cref="Segment"/> numbers the provisional answer attempts within one turn. Inside a segment every snapshot extends
/// the previous one. A higher segment explicitly replaces (resets) earlier provisional text, for example when the model
/// continues with a new answer after a tool result. Segments never decrease, and the terminal answer must equal the text
/// of the last segment that was published.
/// </remarks>
public sealed record ModelAnswerUpdate(ModelTurnProvenance Provenance, string Answer)
{
    public int Segment { get; init; }

    public void Validate()
    {
        ModelToolProtocol.ValidateProvenance(Provenance);
        if (Segment < 0 || Segment > ModelToolProtocol.MaximumRounds)
        { throw new InvalidDataException("Invalid provisional answer segment."); }
        try
        {
            if (string.IsNullOrEmpty(Answer)
                || new UTF8Encoding(false, true).GetByteCount(Answer) > Conversation.ConversationResponse.MaximumAnswerUtf8Bytes
                || Answer.Any(character => char.IsControl(character) && character is not ('\r' or '\n' or '\t')))
            { throw new InvalidDataException("Invalid provisional answer text."); }
        }
        catch (EncoderFallbackException exception)
        { throw new InvalidDataException("Malformed provisional answer Unicode.", exception); }
    }

    /// <summary>Whether this snapshot may follow <paramref name="previous"/>: an extension or an explicit later reset.</summary>
    public bool Follows(ModelAnswerUpdate? previous) =>
        previous is null || Segment > previous.Segment
        || Segment == previous.Segment && Answer.StartsWith(previous.Answer, StringComparison.Ordinal);
}

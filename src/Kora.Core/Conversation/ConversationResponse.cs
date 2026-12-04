using System.Text.Json;

using Kora.Core.Dependencies;
using Kora.Core.Hosting;

namespace Kora.Core.Conversation;

/// <summary>Exact finalized assistant data, never original input, an approval or evidence of an effect.</summary>
public sealed record ConversationResponse(ModelTurnProvenance Provenance, string Body)
{
    /// <summary>Shown with every answer from the on-device model.</summary>
    public const string OnDeviceAnswerNotice = "Answered by the on-device model; check important facts.";

    /// <summary>
    /// The largest complete serialized answer a conversation retains. A larger reply size raises an answer to this bound;
    /// the conversation cell's unchanged storage bound still applies.
    /// </summary>
    public const int MaximumAnswerUtf8Bytes = ConversationText.MaximumUtf8Bytes;

    public int Version { get; init; } = 1;

    /// <summary>Retained data format support only, never execution or disclosure authority.</summary>
    public static bool SupportsProvider(ModelProviderIdentity provider) =>
        provider is ModelProviderIdentity.Ollama or ModelProviderIdentity.Copilot or ModelProviderIdentity.Claude;

    public void Validate()
    {
        if (Version != 1 || Body is null || Provenance is null || Provenance.Request is null
            || Provenance.Request.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice) || Provenance.Request.InvocationId is not null
            || Provenance.Selection is null || !Provenance.Selection.IsValid
            || !SupportsProvider(Provenance.Selection.Provider))
        { throw new InvalidDataException("Assistant response provenance is invalid."); }
        Provenance.Turn.Validate();
        Provenance.Request.RequestId.Validate();
        Provenance.Request.SessionId.Validate();
        Provenance.Request.TaskId.Validate();
        ConversationText.ValidateAnswer(Body);
        if (JsonSerializer.SerializeToUtf8Bytes(new LocalModelResponse(Body, null)).Length > MaximumAnswerUtf8Bytes)
        { throw new InvalidDataException("The complete assistant answer exceeds the admitted output limit."); }
    }

    /// <summary>
    /// The exact successful answer within the bound of the turn that produced it. Retained answers are read back against
    /// the conversation's own <see cref="MaximumAnswerUtf8Bytes"/>.
    /// </summary>
    public static ConversationResponse FromResult(ModelTurnResult result, ModelTurnProvenance expected, int maximumAnswerUtf8Bytes)
    {
        if (result.Outcome != ModelTurnOutcome.Succeeded || result.Provenance != expected
            || result.Response is not { Answer: not null, Action: null, GrantChange: null, Question: null, SettingsFilter: null } response)
        { throw new InvalidDataException("Only an exact admitted successful answer-only turn may retain assistant content."); }
        var answer = new ConversationResponse(expected, response.Answer);
        answer.Validate();
        if (JsonSerializer.SerializeToUtf8Bytes(new LocalModelResponse(response.Answer, null)).Length > maximumAnswerUtf8Bytes)
        { throw new InvalidDataException("The complete assistant answer exceeds its turn's output limit."); }
        return answer;
    }
}

using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

using Kora.Core.Authorization;
using Kora.Core.Conversation;
using Kora.Core.Hosting;
using Kora.Core.Interaction;

namespace Kora.Windows.Storage;

internal static class HostInteractionCodec
{
    private const int MaximumBytes = 131072;
    private static readonly JsonSerializerOptions Options = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        AllowDuplicateProperties = false,
        MaxDepth = 16,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { KoraConversationEntry.ConfigureSerialization } },
    };
    internal static string Encode<T>(T value)
    {
        var json = JsonSerializer.Serialize(value, Options);
        if (System.Text.Encoding.UTF8.GetByteCount(json) > MaximumBytes)
        {
            throw new InvalidDataException("The interaction record exceeds its bounded storage envelope.");
        }
        if (value is Kora.Core.Conversation.ConversationMessage
            && System.Text.Encoding.UTF8.GetByteCount(json) > Kora.Core.Conversation.ConversationMessage.MaximumStorageUtf8Bytes)
        { throw new InvalidDataException("The complete encoded conversation cell exceeds its unchanged storage bound."); }
        return json;
    }

    // Builds the serializer contracts reachable from persisted record roots before their first decode, without reading
    // stored data. Decode stays the only authority: a contract that cannot be prepared here is reported when decoded.
    internal static void PrepareMetadata(IEnumerable<Type> roots)
    {
        ArgumentNullException.ThrowIfNull(roots);
        var pending = new Stack<Type>(roots);
        var prepared = new HashSet<Type>();
        while (pending.TryPop(out var type))
        {
            if (!prepared.Add(type)) { continue; }
            JsonTypeInfo contract;
            try { contract = Options.GetTypeInfo(type); }
            catch (Exception exception) when (exception is NotSupportedException or InvalidOperationException or ArgumentException)
            {
                continue;
            }
            foreach (var property in contract.Properties) { pending.Push(property.PropertyType); }
            if (contract.ElementType is { } element) { pending.Push(element); }
            if (contract.KeyType is { } key) { pending.Push(key); }
        }
    }

    internal static T Decode<T>(string json)
    {
        if (System.Text.Encoding.UTF8.GetByteCount(json) > MaximumBytes)
        {
            throw new InvalidDataException("The persisted interaction envelope is oversized.");
        }
        try
        {
            return JsonSerializer.Deserialize<T>(json, Options)
                ?? throw new InvalidDataException("A persisted interaction envelope is null.");
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException or NullReferenceException)
        {
            throw new InvalidDataException("A persisted typed interaction record is invalid.", exception);
        }
    }

    internal sealed record FieldData(string Id, string Label, QuestionKind Kind, QuestionOption[] Options,
        int MaximumLength, int MaximumUtf8Bytes,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Optional = false)
    {
        internal QuestionField ToField() => new(Id, Label, Kind, Options, MaximumLength, MaximumUtf8Bytes, !Optional);
        internal static FieldData From(QuestionField field) =>
            new(field.Id, field.Label, field.Kind, field.Options.ToArray(), field.MaximumLength, field.MaximumUtf8Bytes, !field.Required);
    }

    internal sealed record AnswerData(string[] Choices, string? Text,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] QuestionFieldAnswer[]? Fields = null)
    {
        internal QuestionAnswer ToAnswer() => new(Choices, Text, Fields);
        internal static AnswerData? From(QuestionAnswer? answer) =>
            answer is null ? null : new(answer.Choices.ToArray(), answer.Text, answer.Fields.IsEmpty ? null : answer.Fields.ToArray());
    }

    internal sealed record QuestionData(HostQuestionKey Key, string Text, QuestionKind Kind,
        QuestionOption[] Options, int Minimum, int Maximum, int MaximumTextLength, string Purpose,
        string SourceId, HostRevision SessionGeneration, DateTimeOffset ExpiresAt, QuestionStatus Status,
        AnswerData? Draft, RequestOrigin? AnswerChannel, HostOperationProposal? Proposal,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] FieldData[]? Fields = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Kora.Core.Presentation.DetailsOfferBinding? DetailsOffer = null)
    {
        internal static QuestionData From(HostQuestionRecord question) =>
            new(question.Key, question.Spec.Text, question.Spec.Kind, question.Spec.Options.ToArray(),
                question.Spec.Minimum, question.Spec.Maximum, question.Spec.MaximumTextLength,
                question.Spec.Purpose, question.Spec.SourceId, question.SessionGeneration, question.ExpiresAt,
                question.Status, AnswerData.From(question.Draft), question.AnswerChannel, question.Proposal,
                question.Spec.Fields.IsEmpty ? null : question.Spec.Fields.Select(FieldData.From).ToArray(), question.DetailsOffer);

        internal HostQuestionRecord ToQuestion()
        {
            try
            {
                var spec = new QuestionSpec(Text, Kind, Options, Minimum, Maximum, MaximumTextLength, Purpose, SourceId,
                    Fields?.Select(field => field.ToField()));
                var question = new HostQuestionRecord(Key, spec, SessionGeneration, ExpiresAt, Status,
                    Draft?.ToAnswer(), AnswerChannel, Proposal)
                { DetailsOffer = DetailsOffer };
                Validate(question);
                return question;
            }
            catch (Exception exception) when (exception is ArgumentException or NullReferenceException)
            {
                throw new InvalidDataException("The persisted typed question schema is malformed.", exception);
            }
        }
    }

    internal static void Validate(HostQuestionRecord question)
    {
        question.DetailsOffer?.Validate(question);
        if (question.Key is null || question.Spec is null)
        {
            throw new InvalidDataException("The persisted typed question has no key or schema.");
        }
        question.Key.QuestionId.Validate();
        if (question.Key.Revision.Value <= 0 || question.SessionGeneration.Value <= 0
            || !Enum.IsDefined(question.Status)
            || (question.AnswerChannel is { } channel && channel is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice))
            || (question.Draft is { } answer && !question.Spec.Accepts(answer, question.Status == QuestionStatus.Answered))
            || (question.Status == QuestionStatus.Answered && (question.Draft is null || question.AnswerChannel is null))
            || (question.Spec.Kind == QuestionKind.Form && (question.Proposal is not null
                || question.Draft is not null && question.Status != QuestionStatus.Answered))
            || (question.Proposal is { } proposal && proposal.Request != question.Key.Request))
        {
            throw new InvalidDataException("The question identity, answer or proposal is invalid.");
        }
    }
}
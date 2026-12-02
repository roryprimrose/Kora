using AwesomeAssertions;

using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Interaction;

namespace Kora.Core.UnitTests.Dependencies;

public sealed partial class ModelToolProtocolTests
{
    [Theory]
    [InlineData("exact")]
    [InlineData("not-admitted")]
    [InlineData("read-only")]
    [InlineData("hosted")]
    [InlineData("no-call")]
    [InlineData("ordinary")]
    [InlineData("ordinary-disabled")]
    [InlineData("ordinary-claude")]
    [InlineData("ordinary-copilot")]
    [InlineData("ordinary-no-call")]
    public void TypedFormHistoryCannotWidenProviderOrToolModeAdmission(string scenario)
    {
        var question = ModelToolProtocol.ParseAskUser(
            """{"prompt":"Prompt","fields":[{"label":"Audience","type":"text","maximumLength":40,"maximumUtf8Bytes":100}]}"""u8,
            "ask_1", formsAllowed: true);
        if (scenario is "no-call" or "ordinary-no-call") { question = new(question.Question); }
        var original = Provenance();
        var provider = scenario switch
        {
            "hosted" or "ordinary-claude" => ModelProviderIdentity.Claude,
            "ordinary-copilot" => ModelProviderIdentity.Copilot,
            _ => ModelProviderIdentity.Ollama,
        };
        var provenance = original with { Selection = new(provider, new(Guid.NewGuid()), new(1)) };
        var envelope = new ModelContextEnvelope(provenance.Request, "Policy", "Original request", [],
            DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddMinutes(1),
            scenario.StartsWith("ordinary", StringComparison.Ordinal) ? ModelToolMode.InteractiveConversation
                : scenario is "hosted" ? ModelToolMode.HostedClarification
                : scenario is "read-only" ? ModelToolMode.ReadOnly : ModelToolMode.None);
        var context = ModelToolProtocol.ReadContext(envelope.Serialize(), provenance);
        var answer = new ModelQuestionAnswerMessage(question, new([], fields: [new("field-0", "Readers")]), RequestOrigin.LocalUi);
        var create = () => ModelToolProtocol.CreateRequest(provenance, null, context, [question, answer], 2,
            clarificationAllowed: scenario is not ("not-admitted" or "ordinary-disabled"));
        if (scenario is "exact" or "ordinary")
        {
            var request = create();
            request.FormsAllowed.Should().BeTrue();
            request.Messages.Should().Equal(question, answer);
            using var wire = System.Text.Json.JsonDocument.Parse(ModelToolProtocol.SerializeRequest(request));
            wire.RootElement.GetProperty("schemaVersion").GetInt32().Should().Be(ModelToolProtocol.FormClarificationSchemaVersion);
        }
        else { create.Should().Throw<InvalidDataException>(); }
    }
}

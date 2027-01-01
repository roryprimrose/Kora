using System.Text.Json;

using AwesomeAssertions;

using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;

namespace Kora.Core.UnitTests.Conversation;

public sealed class ConversationTitleProposalTests
{
    private static ModelContextEnvelope Ordinary(HostRequest request, string body = "Original user request") =>
        new(request, "Exact host policy", body, [], DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddMinutes(1), ModelToolMode.None);

    private static string Frame(ModelContextEnvelope context, string body, string json, bool close = true) =>
        body + "\n<KoraSessionTitle v=1 id=" + context.SessionTitleNonce + ">\n" + json
        + (close ? "\n</KoraSessionTitle>" : "");

    [Theory]
    [InlineData("valid")]
    [InlineData("partial")]
    [InlineData("partial-opener")]
    [InlineData("json")]
    [InlineData("object")]
    [InlineData("credential")]
    [InlineData("oversize")]
    [InlineData("duplicate")]
    [InlineData("surrogate")]
    [InlineData("blank-title")]
    public void OptionalFooterFailureNeverDiscardsTheExactCompletedAnswer(string scenario)
    {
        var context = ConversationTitleProposal.Request(Ordinary(HostRequest.Create(RequestOrigin.LocalUi)));
        const string body = "Exact answer \"quoted\" \\\r\nwith café and \U0001F600.";
        var json = scenario switch
        {
            "json" => "\"unfinished",
            "object" => "{\"title\":\"not a string\"}",
            "credential" => JsonSerializer.Serialize("api_key=synthetic-only-value"),
            "oversize" => JsonSerializer.Serialize(new string('x', 481)),
            "surrogate" => "\"\\ud800\"",
            "blank-title" => "\"   \"",
            _ => JsonSerializer.Serialize("Trip planning"),
        };
        var wire = Frame(context, body, json, scenario is not "partial");
        if (scenario is "partial-opener") { wire = body + "\n<KoraSessionTitle v=1 id=" + context.SessionTitleNonce![..8]; }
        if (scenario is "duplicate") { wire += Frame(context, "", "\"second\""); }
        var result = ConversationTitleProposal.Read(context, wire);
        result.Answer.Should().Be(body);
        result.Status.Should().Be(scenario is "valid" ? ConversationTitleProposal.Outcome.Accepted : ConversationTitleProposal.Outcome.Rejected);
        result.Title?.Value.Should().Be(scenario is "valid" ? "Trip planning" : null);
    }

    [Theory]
    [InlineData("plain")]
    [InlineData("json")]
    [InlineData("wrong-token")]
    [InlineData("no-annotation")]
    public void OrdinaryAnswersAndForeignFramingRemainUnchanged(string scenario)
    {
        var original = Ordinary(HostRequest.Create(RequestOrigin.LocalUi));
        var context = ConversationTitleProposal.Request(original);
        var other = ConversationTitleProposal.Request(Ordinary(HostRequest.Create(RequestOrigin.LocalUi)));
        var answer = scenario switch
        {
            "plain" => "Ordinary answer with <tags>.",
            "json" => "{\"answer\":\"literal data\",\"title\":\"not host metadata\"}",
            "wrong-token" => Frame(other, "Exact answer", "\"Foreign\""),
            _ => Frame(context, "Exact answer", "\"Not requested\""),
        };
        var result = ConversationTitleProposal.Read(scenario is "no-annotation" ? original : context, answer);
        result.Answer.Should().Be(answer);
        result.Title.Should().BeNull();
    }

    [Fact]
    public void SharedFinalProjectionRecoversAnswerButChargesTheCompleteEscapedFrame()
    {
        var request = HostRequest.Create(RequestOrigin.LocalUi);
        var context = ConversationTitleProposal.Request(Ordinary(request));
        var provenance = new ModelTurnProvenance(new(Guid.NewGuid()), request, ModelProviderSelection.OllamaCandidate);
        var projected = ModelToolProtocol.ReadContext(context.Serialize(), provenance);
        const string answer = "Exact \\ \" answer \U0001F600";
        var raw = Frame(context, answer, JsonSerializer.Serialize("A title \U0001F600"));
        var wire = JsonSerializer.SerializeToUtf8Bytes(new { kind = "answer", answer = raw });
        var final = (ModelFinalResponse)ModelToolProtocol.ParseAssistant(wire, context: projected);
        final.Answer.Should().Be(answer);
        final.ProposedSessionTitle!.Value.Should().Be("A title \U0001F600");
        ModelToolProtocol.SerializeMessage(final).Should().Equal(wire, "footer bytes are still charged and validated");
        var empty = JsonSerializer.SerializeToUtf8Bytes(new { kind = "answer", answer = Frame(context, "", "\"Title only\"") });
        new Action(() => ModelToolProtocol.ParseAssistant(empty, context: projected)).Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void NoInputHeadroomKeepsTheEntireOrdinaryRequestAndPolicy()
    {
        var request = HostRequest.Create(RequestOrigin.LocalUi);
        var overhead = Ordinary(request, "").Serialize().Length;
        var ordinary = Ordinary(request, new string('x', ModelContextEnvelope.MaximumInputUtf8Bytes - overhead));
        ordinary.RequireCompleteInputLimit();
        ConversationTitleProposal.Request(ordinary).Should().BeSameAs(ordinary);
        ordinary.SessionTitleNonce.Should().BeNull();
        ordinary.SystemPolicy.Should().Be("Exact host policy");
    }

    [Fact]
    public void OptionalTitleNeverEvictsPreviouslyAdmittedInstructionEvidence()
    {
        var request = HostRequest.Create(RequestOrigin.LocalUi);
        var evidence = new ModelContextEvidence(new(Guid.NewGuid()), request, new(1),
            "Exact required instruction evidence with café", ModelEvidenceDisclosure.LocalOnly);
        ModelContextEnvelope Context(string body) => new(request, "Exact ordinary instruction policy", body, [evidence],
            DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddMinutes(1), ModelToolMode.None);
        var overhead = Context("").Serialize().Length;
        var ordinary = Context(new string('x', ModelContextEnvelope.MaximumInputUtf8Bytes - overhead));
        ordinary.RequireCompleteInputLimit();
        var actual = ConversationTitleProposal.Request(ordinary);
        actual.Should().BeSameAs(ordinary);
        actual.Evidence.Should().Equal(evidence);
        actual.Serialize().Length.Should().Be(ModelContextEnvelope.MaximumInputUtf8Bytes);
    }

    [Fact]
    public void LargestOrdinaryAnswerKeepsItsExistingBoundWithoutATitleReservation()
    {
        var request = HostRequest.Create(RequestOrigin.LocalUi);
        var context = ConversationTitleProposal.Request(Ordinary(request));
        var provenance = new ModelTurnProvenance(new(Guid.NewGuid()), request, ModelProviderSelection.OllamaCandidate);
        var parsed = ModelToolProtocol.ReadContext(context.Serialize(), provenance);
        var limit = ModelToolProtocol.AnswerOutputUtf8Bytes(null);
        var overhead = JsonSerializer.SerializeToUtf8Bytes(new LocalModelResponse("", null)).Length;
        var body = new string('x', limit - overhead);
        JsonSerializer.SerializeToUtf8Bytes(new LocalModelResponse(body, null)).Length.Should().Be(limit);
        var wire = JsonSerializer.SerializeToUtf8Bytes(new { kind = "answer", answer = body });
        var final = (ModelFinalResponse)ModelToolProtocol.ParseAssistant(wire, context: parsed);
        final.Answer.Should().Be(body);
        final.ProposedSessionTitle.Should().BeNull();
    }

    [Fact]
    public void TitlePolicyMustBeTheExactRequestedVariant()
    {
        var ordinary = Ordinary(HostRequest.Create(RequestOrigin.LocalUi));
        var context = ConversationTitleProposal.Request(ordinary);
        ConversationTitleProposal.MatchesPolicy(context.SystemPolicy, ordinary.SystemPolicy, context.SessionTitleNonce).Should().BeTrue();
        ConversationTitleProposal.MatchesPolicy(context.SystemPolicy, "Foreign host policy", context.SessionTitleNonce).Should().BeFalse();
        ConversationTitleProposal.MatchesPolicy(context.SystemPolicy, ordinary.SystemPolicy, null).Should().BeFalse();
    }

    [Fact]
    public void OptionalTitleCannotAnnotateStrictOutputOrRepairAnOversizedRequiredPolicy()
    {
        var ordinary = Ordinary(HostRequest.Create(RequestOrigin.LocalUi));
        var structured = new ModelContextEnvelope(ordinary.Request, ordinary.SystemPolicy, ordinary.UserRequest, [],
            ordinary.CreatedAt, ordinary.ExpiresAt, ModelToolMode.None, outputFormat: ModelOutputFormat.OwnedAgentProposal);
        ConversationTitleProposal.Request(structured).Should().BeSameAs(structured);
        var annotated = ConversationTitleProposal.Request(ordinary);
        ConversationTitleProposal.Request(annotated).Should().BeSameAs(annotated);
        var oversized = new ModelContextEnvelope(ordinary.Request, new string('p', ModelContextEnvelope.MaximumInputUtf8Bytes),
            ordinary.UserRequest, [], ordinary.CreatedAt, ordinary.ExpiresAt);
        ConversationTitleProposal.Request(oversized).Should().BeSameAs(oversized);
        oversized.Invoking(value => value.RequireCompleteInputLimit()).Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void InternallyCreatedPlainAnswerUsesOnlyTheOrdinaryWireFields()
    {
        var wire = ModelToolProtocol.SerializeMessage(new ModelFinalResponse("unchanged answer"));
        System.Text.Encoding.UTF8.GetString(wire).Should().Be("""{"kind":"answer","answer":"unchanged answer"}""");
        ((ModelFinalResponse)ModelToolProtocol.ParseAssistant(wire)).Answer.Should().Be("unchanged answer");
    }

    [Theory]
    [InlineData(ModelToolMode.None)]
    [InlineData(ModelToolMode.InteractiveConversation)]
    public void CompleteNativeRequestWithoutHeadroomOmitsOnlyOptionalPolicy(ModelToolMode mode)
    {
        var request = HostRequest.Create(RequestOrigin.LocalUi);
        var provenance = new ModelTurnProvenance(new(Guid.NewGuid()), request, ModelProviderSelection.OllamaCandidate);
        ModelContextEnvelope Context(string text) => new(request, "Exact host policy", text, [],
            DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddMinutes(1), mode,
            mode == ModelToolMode.InteractiveConversation
                ? new(3, [], 0, 1, ModelContextEnvelope.MaximumInputUtf8Bytes, ModelToolProtocol.MaximumOutputUtf8Bytes, 15000) : null);
        ModelToolContext Parse(string text) => ModelToolProtocol.ReadContext(Context(text).Serialize(), provenance);
        var body = new string('x', 3000);
        var budget = ModelToolProtocol.SerializeRequest(ModelToolProtocol.CreateRequest(provenance, null, Parse(body), [], 1)).Length;
        var ordinary = Context(body);
        var annotated = ConversationTitleProposal.Request(ordinary);
        annotated.SessionTitleNonce.Should().NotBeNull("the context fits, but its complete native frame has no title headroom");
        var (sent, wire) = ModelToolProtocol.CreateSerializedRequest(provenance, null,
            ModelToolProtocol.ReadContext(annotated.Serialize(), provenance), [], 1,
            new(budget, ModelToolProtocol.MaximumOutputUtf8Bytes));
        wire.Length.Should().Be(budget);
        wire.Should().Equal(ModelToolProtocol.SerializeRequest(sent));
        sent.Context.UserRequest.Should().Be(body);
        sent.Context.SystemPolicy.Should().Be(ordinary.SystemPolicy);
        sent.Context.SessionTitleNonce.Should().Be(annotated.SessionTitleNonce, "an earlier round's optional suffix still cannot leak");
        sent.Context.ToolMode.Should().Be(mode);
        ConversationTitleProposal.OmitPolicy(sent.Context).Should().BeSameAs(sent.Context);
        var unannotated = Parse(body);
        ConversationTitleProposal.OmitPolicy(unannotated).Should().BeSameAs(unannotated);
    }
}

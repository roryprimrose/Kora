using System.Text.Json;

using AwesomeAssertions;

using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Interaction;

namespace Kora.Windows.IntegrationTests.Dependencies;

public sealed partial class WindowsOllamaToolTransportTests
{
    [Theory]
    [InlineData(ModelToolMode.None, true, true)]
    [InlineData(ModelToolMode.None, false, false)]
    [InlineData(ModelToolMode.ReadOnly, true, false)]
    [InlineData(ModelToolMode.InteractiveConversation, true, true)]
    [InlineData(ModelToolMode.InteractiveConversation, false, false)]
    [InlineData(ModelToolMode.InteractiveConversation, true, true, true)]
    [InlineData(ModelToolMode.InteractiveConversation, true, true, false, true)]
    public async Task NativeFormsKeepExactLocalAdmissionAndPhysicalContinuationBudgets(
        ModelToolMode mode, bool clarification, bool permitted, bool narrowBudget = false, bool resources = false)
    {
        await using var f = new Fixture();
        using var root = f.Root();
        const string arguments = """
            {"prompt":"Describe the answer","fields":[
            {"label":"Audience","type":"text","maximumLength":100,"maximumUtf8Bytes":200},
            {"label":"Style","type":"singleChoice","options":["Compact","Detailed"]}]}
            """;
        f.Chat = (message, _) => Task.FromResult(Json(message, f.Bodies.Count == 1
            ? AskUserResponse(arguments) : StructuredResponse("""{"kind":"answer","answer":"Continued answer"}""")));
        var first = f.Request(toolMode: mode, clarificationAllowed: clarification);
        if (resources)
        {
            var limits = new ModelTurnConstraints(3, [.. first.Context.Tools.Select(tool => tool.Id),
                Kora.Core.Network.LocalWebPageTool.Descriptor.Id, Kora.Core.Tools.SessionMetadataTool.Id,
                Kora.Core.Mcp.ConversationMcpTool.Id, Kora.Core.Scripts.ConversationScriptTool.Id], ModelToolProtocol.MaximumCalls, ModelToolProtocol.MaximumRounds,
                ModelToolProtocol.MaximumInputUtf8Bytes, ModelToolProtocol.MaximumOutputUtf8Bytes, 15000);
            var context = new ModelContextEnvelope(first.Provenance.Request, first.Context.SystemPolicy, first.Context.UserRequest,
                [], f.Time.GetUtcNow(), f.Time.GetUtcNow().AddMinutes(1), mode, limits);
            first = ModelToolProtocol.CreateRequest(first.Provenance, first.Profile,
                ModelToolProtocol.ReadContext(context.Serialize(), first.Provenance), [], 1, clarificationAllowed: clarification);
        }
        var reply = await f.Transport.CompleteAsync(first, Token);
        if (!permitted)
        {
            reply.Outcome.Should().NotBe(ModelTurnOutcome.Succeeded);
            reply.Message.Should().BeNull();
            return;
        }
        var question = reply.Message.Should().BeOfType<ModelClarificationQuestion>().Subject;
        question.Question.Fields.Should().HaveCount(2);
        using var initial = JsonDocument.Parse(f.Bodies[0]);
        var tools = initial.RootElement.GetProperty("tools");
        tools.GetArrayLength().Should().Be(first.Context.Tools.Count + 1);
        if (resources)
        {
            var visibility = tools.EnumerateArray().Select(tool => tool.GetProperty("function"))
                .Single(tool => tool.GetProperty("name").ValueEquals("presentation.visibility"));
            var schema = visibility.GetProperty("parameters");
            schema.GetProperty("additionalProperties").GetBoolean().Should().BeFalse();
            schema.GetProperty("required").EnumerateArray().Select(item => item.GetString()).Should().Equal("action");
            schema.GetProperty("properties").GetProperty("action").GetProperty("enum").EnumerateArray()
                .Select(item => item.GetString()).Should().BeEquivalentTo("show-presence", "hide-presence", "show-window", "hide-window");
        }
        tools[0].GetProperty("function").GetProperty("parameters").GetProperty("oneOf")[1]
            .GetProperty("properties").GetProperty("fields").GetProperty("maxItems").GetInt32().Should().Be(4);
        var answer = new ModelQuestionAnswerMessage(question,
            new([], fields: [new("field-0", "Reviewers"), new("field-1", Choice: "option-1")]), RequestOrigin.LocalUi);
        var next = ModelToolProtocol.CreateRequest(first.Provenance, first.Profile,
            first.Context, [question, answer], 2, clarificationAllowed: true);
        if (narrowBudget)
        {
            next = ModelToolProtocol.CreateRequest(first.Provenance, first.Profile, first.Context, [question, answer], 2,
                new(ModelToolProtocol.SerializeRequest(next).Length, next.Budget.OutputUtf8Bytes), clarificationAllowed: true);
        }
        var completed = await f.Transport.CompleteAsync(next, Token);
        if (narrowBudget)
        {
            completed.Outcome.Should().Be(ModelTurnOutcome.Denied);
            completed.Message.Should().BeNull();
            f.Bodies.Should().ContainSingle("the larger native continuation must be refused before a second physical send");
            return;
        }
        completed.Message.Should().BeOfType<ModelFinalResponse>().Which.Answer.Should().Be("Continued answer");
        using var continuation = JsonDocument.Parse(f.Bodies[1]);
        var messages = continuation.RootElement.GetProperty("messages");
        var questionIndex = messages.GetArrayLength() - 2;
        messages[questionIndex].GetProperty("role").GetString().Should().Be("assistant");
        messages[questionIndex].GetProperty("tool_calls")[0].GetProperty("id").GetString().Should().Be(question.CallId);
        messages[questionIndex].GetProperty("tool_calls")[0].GetProperty("function").GetProperty("arguments")
            .GetProperty("fields").GetArrayLength().Should().Be(2);
        messages[questionIndex + 1].GetProperty("role").GetString().Should().Be("tool");
        messages[questionIndex + 1].GetProperty("tool_call_id").GetString().Should().Be(question.CallId);
        messages[questionIndex + 1].GetProperty("content").GetString().Should().Be(System.Text.Encoding.UTF8.GetString(ModelToolProtocol.SerializeMessage(answer)));
        continuation.RootElement.GetProperty("tools").GetArrayLength().Should().Be(first.Context.Tools.Count);
        f.Bodies.Should().HaveCount(2);
        f.Bodies.Should().OnlyContain(body => body.Length <= ModelToolProtocol.MaximumInputUtf8Bytes);
        f.Bodies.Sum(body => body.Length).Should().BeLessThanOrEqualTo(
            ModelToolProtocol.InputBudget(mode, ModelProviderIdentity.Ollama, first.Context.Constraints));
        TestContext.Current.TestOutputHelper!.WriteLine("physical form continuation bytes: {0}",
            string.Join(", ", f.Bodies.Select(body => body.Length)));
    }
}

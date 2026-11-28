using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Kora.Core.Dependencies;
using Kora.Core.Screen;
using Kora.Core.Tools;
using Kora.Windows.Dependencies;

namespace Kora.Windows.IntegrationTests.Dependencies;

public sealed partial class WindowsOllamaToolTransportTests
{
    private const string CaptureCall = """{"model":"deterministic-fake:one","message":{"role":"assistant","content":"","tool_calls":[{"function":{"name":"context.capture_screen","arguments":{}}}]},"done":true}""";
    private static readonly JsonSerializerOptions IgnoreNulls =
        new() { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };

    [Fact]
    public async Task Vision_model_receives_exact_screenshots_on_the_tool_message_outside_the_text_charge()
    {
        await using var fixture = new Fixture();
        using var root = fixture.Root();
        fixture.Metadata = (message, _) => Task.FromResult(Tags(message, "completion", "tools", "vision"));
        fixture.Chat = (message, _) => Task.FromResult(Json(message, fixture.Bodies.Count == 1 ? CaptureCall : Final));
        var first = await fixture.Transport.CompleteAsync(CaptureRequest(fixture, [], 1), Token);
        var calls = first.Message.Should().BeOfType<ModelAssistantToolCalls>().Subject;
        var images = ScreenImageFixture.Images(2);
        var result = ScreenImageFixture.Result(calls.Calls[0], images);
        var request = CaptureRequest(fixture, [calls, result], 2);

        var second = await fixture.Transport.CompleteAsync(request, Token);

        second.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        using var sent = JsonDocument.Parse(fixture.Bodies[1]);
        var tool = sent.RootElement.GetProperty("messages")[3];
        tool.GetProperty("role").GetString().Should().Be("tool");
        tool.GetProperty("content").GetString().Should().Be(Encoding.UTF8.GetString(result.Result.AsSpan()));
        tool.GetProperty("images").EnumerateArray().Select(image => image.GetString())
            .Should().Equal(images.Select(ScreenImageFixture.Base64));
        sent.RootElement.GetProperty("messages").EnumerateArray().Count(message => message.TryGetProperty("images", out _))
            .Should().Be(1);
        var imageBytes = tool.GetProperty("images").GetRawText().Length;
        second.Usage!.InputUtf8Bytes.Should().Be(Math.Max(fixture.Bodies[1].Length - imageBytes,
            ModelToolProtocol.SerializeRequest(request).Length));
        var functions = sent.RootElement.GetProperty("tools").EnumerateArray().Select(tool => tool.GetProperty("function"))
            .ToDictionary(function => function.GetProperty("name").GetString()!, StringComparer.Ordinal);
        functions[ScreenTools.Capture].GetProperty("description").GetString().Should().Be(ScreenTools.Description(ScreenTools.Capture));
        functions[ReadOnlyCapabilityCatalog.Version].TryGetProperty("description", out _)
            .Should().BeFalse("non-screen declarations keep their exact wire shape");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Model_without_reported_vision_never_receives_screenshots(bool capabilitiesReported)
    {
        await using var fixture = new Fixture();
        using var root = fixture.Root();
        fixture.Metadata = (message, _) => Task.FromResult(capabilitiesReported
            ? Tags(message, "completion", "tools") : Tags(message));
        fixture.Chat = (message, _) => Task.FromResult(Json(message, CaptureCall));
        var calls = (ModelAssistantToolCalls)(await fixture.Transport.CompleteAsync(CaptureRequest(fixture, [], 1), Token)).Message!;
        var result = ScreenImageFixture.Result(calls.Calls[0], ScreenImageFixture.Image(0));

        var reply = await fixture.Transport.CompleteAsync(CaptureRequest(fixture, [calls, result], 2), Token);

        reply.Outcome.Should().Be(ModelTurnOutcome.Unavailable);
        reply.Message.Should().BeNull();
        fixture.Bodies.Should().ContainSingle("the screenshot request was withheld before /api/chat");
        fixture.Paths.Should().Equal("/api/version", "/api/tags", "/api/chat", "/api/version", "/api/tags");
    }

    [Fact]
    public async Task Screenshots_beyond_the_per_request_image_bound_are_denied_before_any_send()
    {
        await using var fixture = new Fixture();
        using var root = fixture.Root();
        fixture.Metadata = (message, _) => Task.FromResult(Tags(message, "vision"));
        fixture.Chat = (message, _) => Task.FromResult(Json(message, CaptureCall.Replace(
            """[{"function":{"name":"context.capture_screen","arguments":{}}}]""",
            """[{"function":{"name":"context.capture_screen","arguments":{}}},{"function":{"name":"context.capture_screen","arguments":{}}}]""",
            StringComparison.Ordinal)));
        var calls = (ModelAssistantToolCalls)(await fixture.Transport.CompleteAsync(CaptureRequest(fixture, [], 1), Token)).Message!;
        var half = ModelToolImages.MaximumImagesPerRequest / 2 + 1;
        var first = ScreenImageFixture.Result(calls.Calls[0], ScreenImageFixture.Images(half));
        var second = ScreenImageFixture.Result(calls.Calls[1], ScreenImageFixture.Images(half, half));

        var reply = await fixture.Transport.CompleteAsync(CaptureRequest(fixture, [calls, first, second], 2), Token);

        reply.Outcome.Should().Be(ModelTurnOutcome.Denied);
        fixture.Paths.Should().Equal("/api/version", "/api/tags", "/api/chat");
    }

    [Theory]
    [InlineData("exact")]
    [InlineData("altered")]
    [InlineData("reordered")]
    [InlineData("missing")]
    [InlineData("extra")]
    [InlineData("foreign-message")]
    public async Task Sdk_guard_admits_only_the_exact_host_screenshots_on_their_tool_message(string variant)
    {
        var images = ScreenImageFixture.Images(2);
        var expected = images.Select(ScreenImageFixture.Base64).ToArray();
        var native = new OllamaChatMessages.NativeRequest(new(), new Dictionary<int, string>())
        { ResultImages = new Dictionary<int, System.Collections.Immutable.ImmutableArray<CapturedScreenImage>> { [1] = [.. images] } };
        string[]? toolImages = variant switch
        {
            "exact" or "foreign-message" => expected,
            "altered" => [expected[0], ScreenImageFixture.Base64(ScreenImageFixture.Image(9))],
            "reordered" => [expected[1], expected[0]],
            "missing" => null,
            _ => [.. expected, expected[0]],
        };
        var body = JsonSerializer.Serialize(new
        {
            model = Model, stream = false, think = false, tools = Array.Empty<object>(),
            messages = new object[]
            {
                variant is "foreign-message"
                    ? new { role = "user", content = "request", images = (string[]?)expected } : new { role = "user", content = "request", images = (string[]?)null },
                new { role = "tool", content = "{}", images = toolImages },
            },
        }, IgnoreNulls);
        byte[]? forwarded = null;
        var charged = -1;
        using var handler = new OllamaSdkRequestHandler(Model, false, (bytes, imageBytes, _) =>
        {
            forwarded = bytes;
            charged = imageBytes;
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK));
        }, native);
        using var invoker = new HttpMessageInvoker(handler);
        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(WindowsOllamaToolTransport.Endpoint, "api/chat"))
        { Content = new StringContent(body) };

        if (variant is "exact")
        {
            using var response = await invoker.SendAsync(message, Token);
            using var sent = JsonDocument.Parse(forwarded!);
            var raw = sent.RootElement.GetProperty("messages")[1].GetProperty("images").GetRawText();
            charged.Should().Be(raw.Length);
            sent.RootElement.GetProperty("messages")[1].GetProperty("images").EnumerateArray()
                .Select(image => image.GetString()).Should().Equal(expected);
        }
        else
        {
            await Assert.ThrowsAsync<InvalidDataException>(() => invoker.SendAsync(message, Token));
            forwarded.Should().BeNull();
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Vision_capability_reports_only_this_conversations_observed_model(bool vision)
    {
        await using var fixture = new Fixture();
        using var root = fixture.Root();
        fixture.Metadata = (message, _) => Task.FromResult(vision ? Tags(message, "tools", "vision") : Tags(message, "tools"));
        fixture.Chat = (message, _) => Task.FromResult(Json(message, CaptureCall));
        var capability = (IModelVisionCapability)fixture.Transport;
        (await capability.SupportsVisionAsync(fixture.Provenance, fixture.Profile, Token)).Should().BeFalse("nothing was observed");
        (await fixture.Transport.CompleteAsync(CaptureRequest(fixture, [], 1), Token)).Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        (await capability.SupportsVisionAsync(fixture.Provenance, fixture.Profile, Token)).Should().Be(vision);
        var foreign = new ModelTurnProvenance(new(Guid.NewGuid()), fixture.RequestIdentity, ModelProviderSelection.OllamaCandidate);
        (await capability.SupportsVisionAsync(foreign, fixture.Profile, Token)).Should().BeFalse();
        (await capability.SupportsVisionAsync(fixture.Provenance, fixture.Profile with { Model = new("other") }, Token))
            .Should().BeFalse();
        await fixture.Transport.DisposeAsync();
        (await capability.SupportsVisionAsync(fixture.Provenance, fixture.Profile, Token)).Should().BeFalse();
    }

    private static ModelToolRequest CaptureRequest(Fixture fixture, IEnumerable<ModelToolMessage> messages, int round)
    {
        var envelope = new ModelContextEnvelope(fixture.RequestIdentity, "Tools are host-mediated observations.",
            "What is on my screen?", [], fixture.Time.GetUtcNow(), fixture.Time.GetUtcNow().AddMinutes(1),
            ModelToolMode.InteractiveConversation);
        return ModelToolProtocol.CreateRequest(fixture.Provenance, fixture.Profile,
            ModelToolProtocol.ReadContext(envelope.Serialize(), fixture.Provenance), messages, round);
    }

    private static HttpResponseMessage Tags(HttpRequestMessage message, params string[] capabilities) =>
        Json(message, string.Equals(message.RequestUri!.AbsolutePath, "/api/version", StringComparison.Ordinal)
            ? """{"version":"fake-runtime"}"""
            : capabilities.Length == 0
                ? JsonSerializer.Serialize(new { models = new[] { new { name = Model, digest = Digest } } })
                : JsonSerializer.Serialize(new { models = new[] { new { name = Model, digest = Digest, capabilities } } }));
}

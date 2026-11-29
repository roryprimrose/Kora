using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Screen;
using Kora.Windows.Dependencies;
using Microsoft.Extensions.AI;

namespace Kora.Windows.IntegrationTests.Dependencies;

public sealed partial class ClaudeMessagesRuntimeTests
{
    [Fact]
    public async Task Screenshot_results_reach_the_sdk_wire_as_exact_base64_png_blocks_after_the_exact_text()
    {
        var (request, result, images) = ScreenshotRequest();
        var body = await SdkWireAsync(request);
        using var wire = JsonDocument.Parse(body);
        var toolResult = wire.RootElement.GetProperty("messages").EnumerateArray()
            .SelectMany(message => message.GetProperty("content").EnumerateArray())
            .Single(block => block.GetProperty("type").GetString() is "tool_result");
        toolResult.GetProperty("tool_use_id").GetString().Should().Be(result.CallId);
        var content = toolResult.GetProperty("content").EnumerateArray().ToArray();
        content.Should().HaveCount(images.Length + 1);
        content[0].GetProperty("type").GetString().Should().Be("text");
        content[0].GetProperty("text").GetString().Should().Be(Encoding.UTF8.GetString(result.Result.AsSpan()));
        for (var index = 0; index < images.Length; index++)
        {
            var block = content[index + 1];
            block.GetProperty("type").GetString().Should().Be("image");
            var source = block.GetProperty("source");
            source.GetProperty("type").GetString().Should().Be("base64");
            source.GetProperty("media_type").GetString().Should().Be(ScreenImageBounds.MediaType);
            source.GetProperty("data").GetString().Should().Be(ScreenImageFixture.Base64(images[index]));
        }
        ClaudeToolMessages.ValidateImages(wire.RootElement, request.Messages)
            .Should().Be(content.Skip(1).Sum(block => block.GetRawText().Length));
        var tools = wire.RootElement.GetProperty("tools").EnumerateArray()
            .ToDictionary(tool => tool.GetProperty("name").GetString()!, tool => tool.GetProperty("description").GetString(), StringComparer.Ordinal);
        tools[ClaudeToolMessages.Name(Kora.Core.Tools.ScreenTools.Capture)]
            .Should().Be(Kora.Core.Tools.ScreenTools.Description(Kora.Core.Tools.ScreenTools.Capture));
        tools[ClaudeToolMessages.Name(Kora.Core.Tools.ReadOnlyCapabilityCatalog.Version)]
            .Should().Be("Host-owned read-only observation: " + Kora.Core.Tools.ReadOnlyCapabilityCatalog.Version);
    }

    [Theory]
    [InlineData("altered-data")]
    [InlineData("media-type")]
    [InlineData("source-type")]
    [InlineData("extra-field")]
    [InlineData("removed")]
    [InlineData("duplicated")]
    [InlineData("foreign-tool-result")]
    [InlineData("user-image")]
    [InlineData("text-only-history")]
    public async Task Physical_guard_rejects_any_screenshot_that_is_not_the_exact_canonical_image(string fault)
    {
        var (request, _, _) = ScreenshotRequest();
        var root = JsonNode.Parse(await SdkWireAsync(request))!;
        var toolResult = root["messages"]!.AsArray().SelectMany(message => message!["content"]!.AsArray())
            .Single(block => (string?)block!["type"] is "tool_result")!;
        var content = toolResult["content"]!.AsArray();
        var image = content[1]!;
        IEnumerable<ModelToolMessage> history = request.Messages;
        switch (fault)
        {
            case "altered-data": image["source"]!["data"] = ScreenImageFixture.Base64(ScreenImageFixture.Image(7)); break;
            case "media-type": image["source"]!["media_type"] = "image/jpeg"; break;
            case "source-type": image["source"]!["type"] = "url"; break;
            case "extra-field": image["cache_control"] = new JsonObject { ["type"] = "ephemeral" }; break;
            case "removed": content.RemoveAt(1); break;
            case "duplicated": content.Add(image.DeepClone()); break;
            case "foreign-tool-result": toolResult["tool_use_id"] = "foreign"; break;
            case "user-image":
                root["messages"]![0]!["content"]!.AsArray().Add(image.DeepClone()); break;
            case "text-only-history": history = [.. request.Messages.Where(item => item is not ModelToolResultMessage)]; break;
        }
        using var wire = JsonDocument.Parse(root.ToJsonString());
        Assert.Throws<InvalidDataException>(() => ClaudeToolMessages.ValidateImages(wire.RootElement, history));
    }

    [Theory]
    [InlineData(",\"image_input\":{\"supported\":true}", true)]
    [InlineData(",\"image_input\":{\"supported\":false}", false)]
    [InlineData(",\"image_input\":{\"supported\":\"true\"}", false)]
    [InlineData(",\"image_input\":true", false)]
    [InlineData("", false)]
    public async Task Claude_vision_requires_an_explicit_supported_image_input_observation(string capability, bool vision)
    {
        var f = new ClaudeAccountBrokerTests.Fixture
        {
            ModelsJson = ClaudeAccountBrokerTests.Fixture.Page([ClaudeAccountBrokerTests.Fixture.Model()
                .Replace("\"effort\":{\"supported\":false}", "\"effort\":{\"supported\":false}" + capability, StringComparison.Ordinal)]),
        };
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request);
        await broker.SignInAsync(ClaudeAccountBrokerTests.Fixture.Credential, () => true, Token);
        var profile = f.Profile(await broker.ObserveAsync(Token));
        var account = await broker.ResolveAsync(profile, Token);
        account!.VisionModels.Contains(profile.Model).Should().Be(vision);
    }

    private static (ModelToolRequest Request, ModelToolResultMessage Result, CapturedScreenImage[] Images) ScreenshotRequest()
    {
        var request = HostRequest.Create(RequestOrigin.LocalUi);
        var provenance = new ModelTurnProvenance(new(Guid.NewGuid()), request,
            new(ModelProviderIdentity.Claude, new(Guid.NewGuid()), new(1)));
        var profile = new ProviderProfileTuple(ProviderService.Claude, new("account"), new(1), new("exact-model"),
            new("disabled"), new("8192"));
        var envelope = new ModelContextEnvelope(request, "policy", "What is on my screen?", [], DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow.AddMinutes(1), ModelToolMode.InteractiveConversation);
        var context = ModelToolProtocol.ReadContext(envelope.Serialize(), provenance);
        var calls = ScreenImageFixture.Calls("toolu_capture_1");
        var images = ScreenImageFixture.Images(2);
        var result = ScreenImageFixture.Result(calls.Calls[0], images);
        return (ChatRequest(provenance, profile, context, [calls, result], 2), result, images);
    }

    private static async Task<byte[]> SdkWireAsync(ModelToolRequest request)
    {
        byte[]? body = null;
        using var http = new HttpClient(new CaptureHandler(async (message, token) =>
        {
            body = await message.Content!.ReadAsByteArrayAsync(token);
            return ClaudeAccountBrokerTests.Fixture.Json(Answer);
        }));
        using var sdk = ClaudeSdkClient.Create(http, "synthetic-not-a-secret", validateResponse: false);
        using var chat = sdk.AsIChatClient("exact-model", 64);
        await chat.GetResponseAsync(ClaudeToolMessages.CreateMessages(request),
            new ChatOptions { MaxOutputTokens = 64, Tools = ClaudeToolMessages.CreateTools(request) }, Token);
        return body!;
    }

    private sealed class CaptureHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            send(request, cancellationToken);
    }
}

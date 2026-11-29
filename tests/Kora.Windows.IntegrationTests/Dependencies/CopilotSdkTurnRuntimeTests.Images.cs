using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Kora.Core.Dependencies;
using Kora.Core.Screen;
using Kora.Core.Tools;
using Kora.Windows.Dependencies;
using Microsoft.Copilot;
using Microsoft.Copilot.Rpc;
using Microsoft.Extensions.AI;

namespace Kora.Windows.IntegrationTests.Dependencies;

public sealed partial class CopilotSdkTurnRuntimeTests
{
#pragma warning disable MCPSDK001 // Supplies actual SDK callback context and the pinned final-request gate to the deterministic client.
    [Fact]
    public async Task Vision_model_receives_exact_binary_screenshots_and_the_final_body_admits_only_those_bytes()
    {
        var images = ScreenImageFixture.Images(2);
        var fixture = VisionFixture(images);
        object? value = null;
        var finalSent = false;
        fixture.Client.BeforeSend = async token =>
        {
            value = await InvokeCaptureAsync(fixture, token);
            var gate = fixture.Options!.Models.RequestHandler.Should().BeOfType<CopilotFinalRequestHandler>().Which;
            // A body whose text portion is exactly at the bound remains admitted only because the images are exact.
            var prefix = "{\"model\":\"model-1\",\"images\":[\"" + string.Join("\",\"", images.Select(ScreenImageFixture.Base64))
                + "\"],\"padding\":\"";
            var imageLength = images.Sum(image => ScreenImageFixture.Base64(image).Length);
            var body = prefix + new string('x', CopilotTransmission.MaximumTextBodyBytes + imageLength - prefix.Length - 2) + "\"}";
            using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.githubcopilot.com/chat/completions")
            {
                Headers = { Authorization = new("Bearer", "synthetic-credential") },
                Content = new StringContent(body),
            };
            using var response = await gate.SendFinalAsync(request, fixture.Client.SessionId, null, request.RequestUri!.AbsoluteUri, token);
            finalSent = true;
        };
        using var root = fixture.Root();

        (await fixture.Run(Token)).Outcome.Should().Be(ModelTurnOutcome.Succeeded);

        finalSent.Should().BeTrue();
        fixture.Network.Sends.Should().Be(1);
        var definitions = fixture.Client.Configuration!.Tools.Definitions!.OfType<AIFunction>().ToDictionary(item => item.Name, StringComparer.Ordinal);
        definitions["kora_context_capture_screen"].Description.Should().Be(ScreenTools.Description(ScreenTools.Capture));
        definitions["kora_application_get_version"].Description.Should().BeNullOrEmpty();
        var result = value.Should().BeOfType<ToolResultAIContent>().Which.Result;
        result.ResultType.Should().Be("success");
        using (var text = JsonDocument.Parse(result.TextResultForLlm!))
        {
            text.RootElement.GetProperty("Outcome").GetInt32().Should().Be((int)CapabilityOutcome.Succeeded);
            text.RootElement.TryGetProperty("Images", out _).Should().BeFalse();
        }
        result.BinaryResultsForLlm.Should().HaveCount(images.Length);
        for (var index = 0; index < images.Length; index++)
        {
            var binary = result.BinaryResultsForLlm![index];
            binary.Type.Should().Be(ToolBinaryResultType.Image);
            binary.MimeType.Should().Be(ScreenImageBounds.MediaType);
            binary.Data.Should().Be(ScreenImageFixture.Base64(images[index]));
            binary.Description.Should().Be(images[index].Label);
        }
    }

    [Theory]
    [InlineData("no-vision", ModelToolImages.ModelVisionUnavailable, 0)]
    [InlineData("unreported-vision", ModelToolImages.ModelVisionUnavailable, 0)]
    [InlineData("png-unsupported", ModelToolImages.ModelVisionUnavailable, 0)]
    [InlineData("image-size", ModelToolImages.ModelImageLimitExceeded, 1)]
    [InlineData("image-count", ModelToolImages.ModelImageLimitExceeded, 1)]
    public async Task Screenshots_the_selected_model_cannot_accept_are_withheld_with_an_explicit_reason(
        string scenario, string reason, int captures)
    {
        var images = ScreenImageFixture.Images(2);
        var fixture = VisionFixture(images);
        var capabilities = fixture.Client.Models[0].Capabilities!;
        switch (scenario)
        {
            case "no-vision": capabilities.Supports!.Vision = false; break;
            case "unreported-vision": capabilities.Supports = new(); break;
            case "png-unsupported": capabilities.Limits!.Vision!.SupportedMediaTypes = ["image/jpeg"]; break;
            case "image-size": capabilities.Limits!.Vision!.MaxPromptImageSize = images[0].Png.Length - 1; break;
            case "image-count": capabilities.Limits!.Vision!.MaxPromptImages = 1; break;
        }
        var invoked = 0;
        var tool = fixture.Tool;
        fixture.Tool = (id, input, token) => { invoked++; return tool(id, input, token); };
        object? value = null;
        fixture.Client.BeforeSend = async token => value = await InvokeCaptureAsync(fixture, token);
        using var root = fixture.Root();

        await fixture.Run(Token);

        invoked.Should().Be(captures);
        var serialized = value.Should().BeOfType<JsonElement>().Which;
        using var document = JsonDocument.Parse(serialized.GetString()!);
        document.RootElement.GetProperty("Outcome").GetInt32().Should().Be((int)CapabilityOutcome.Unavailable);
        document.RootElement.GetProperty("Reason").GetString().Should().Be(reason);
        Encoding.UTF8.GetString(JsonSerializer.SerializeToUtf8Bytes(serialized))
            .Should().NotContain(ScreenImageFixture.Base64(images[0]));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Vision_is_observed_only_for_the_running_turns_exact_model(bool supported)
    {
        var fixture = VisionFixture(ScreenImageFixture.Images(1));
        if (!supported) { fixture.Client.Models[0].Capabilities!.Supports!.Vision = false; }
        bool? during = null;
        bool? foreign = null;
        var send = fixture.Client.BeforeSend;
        fixture.Client.BeforeSend = async token =>
        {
            during = await fixture.Runtime.SupportsVisionAsync(fixture.Provenance, fixture.Profile, token);
            foreign = await fixture.Runtime.SupportsVisionAsync(new(new(Guid.NewGuid()), fixture.Request,
                ModelProviderSelection.CopilotCandidate), fixture.Profile, token);
            await send(token);
        };
        using var root = fixture.Root();
        (await fixture.Runtime.SupportsVisionAsync(fixture.Provenance, fixture.Profile, Token)).Should().BeFalse();
        (await fixture.Run(Token)).Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        during.Should().Be(supported);
        foreign.Should().BeFalse();
        (await fixture.Runtime.SupportsVisionAsync(fixture.Provenance, fixture.Profile, Token)).Should().BeFalse();
    }

    private static Fixture VisionFixture(CapturedScreenImage[] images)
    {
        var fixture = new Fixture { ToolMode = ModelToolMode.InteractiveConversation };
        fixture.Client.Models[0].Capabilities = new()
        {
            Limits = new()
            {
                MaxContextWindowTokens = 8192,
                Vision = new() { MaxPromptImages = 4, MaxPromptImageSize = 1_000_000, SupportedMediaTypes = [ScreenImageBounds.MediaType] },
            },
            Supports = new() { Vision = true },
        };
        fixture.Tool = (id, _, _) =>
        {
            id.Should().Be(ScreenTools.Capture);
            return ValueTask.FromResult(ScreenImageFixture.Capture(images));
        };
        return fixture;
    }

    private static async Task<object?> InvokeCaptureAsync(Fixture fixture, CancellationToken token)
    {
        var function = fixture.Client.Configuration!.Tools.Definitions!.Single(item =>
            string.Equals(item.Name, "kora_context_capture_screen", StringComparison.Ordinal)).Should().BeAssignableTo<AIFunction>().Which;
        return await function.InvokeAsync(new AIFunctionArguments(StringComparer.Ordinal)
        {
            ["input"] = "{}",
            Context = new Dictionary<object, object?>
            {
                [typeof(ToolInvocation)] = new ToolInvocation { SessionId = fixture.Client.SessionId, ToolName = function.Name },
            },
        }, token);
    }
#pragma warning restore MCPSDK001
}

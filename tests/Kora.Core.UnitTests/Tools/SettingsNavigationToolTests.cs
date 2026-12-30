using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Kora.Core.Commands;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Tools;

namespace Kora.Core.UnitTests.Tools;

public sealed class SettingsNavigationToolTests
{
    [Theory]
    [InlineData("{}")]
    [InlineData("""{"action":"hide-all"}""")]
    [InlineData("""{"action":"hide-window","save":true}""")]
    [InlineData("""{"action":"hide-window","action":"show-window"}""")]
    [InlineData("""{"action":0}""")]
    [InlineData("""{"target":"presence"}""")]
    public void Visibility_proposals_must_name_one_exact_action(string json)
    {
        var result = CapabilityInputPolicy.Read(SurfaceVisibilityTool.Descriptor, json);
        result.DenialReason.Should().NotBeNull();
        result.Visibility.Should().BeNull();
    }

    [Theory]
    [InlineData("hide window", SurfaceVisibility.HideWindow)]
    [InlineData("Nova, show presence", SurfaceVisibility.ShowPresence)]
    [InlineData(null, null)]
    [InlineData(" ", null)]
    [InlineData("hide window\n", null)]
    [InlineData("hide everything", null)]
    public void VisibilityCommandsAcceptOnlyTheirExactPhrases(string? input, SurfaceVisibility? expected) =>
        SurfaceVisibilityCommand.Parse(input!, "Nova").Should().Be(expected);

    [Fact]
    public void VisibilityResultRequiresTheRequestedActionsNativeReceipt()
    {
        var descriptor = SurfaceVisibilityTool.Descriptor;
        var call = ((ModelAssistantToolCalls)ModelToolProtocol.ParseAssistant(Encoding.UTF8.GetBytes(
            """{"kind":"toolCalls","calls":[{"callId":"hide_1","capabilityId":"presentation.visibility","input":{"action":"hide-window"}}]}""")))
            .Calls.Single();
        var receipt = new CapabilityReply(CapabilityOutcome.Succeeded,
            SurfaceVisibilityTool.Name(SurfaceVisibility.HideWindow), Descriptor: descriptor);
        ModelToolProtocol.CreateToolResult(call, receipt).CapabilityId.Should().Be(descriptor.Id);
        FluentActions.Invoking(() => ModelToolProtocol.CreateToolResult(new(call.CallId, call.CapabilityId, "{}"), receipt))
            .Should().Throw<InvalidDataException>();
        FluentActions.Invoking(() => ModelToolProtocol.CreateToolResult(call, receipt with { Reason = "show-window" }))
            .Should().Throw<InvalidDataException>();
        FluentActions.Invoking(() => ModelToolProtocol.CreateToolResult(call, receipt with { Descriptor = null }))
            .Should().Throw<InvalidDataException>();
        FluentActions.Invoking(() => SurfaceVisibilityTool.Name((SurfaceVisibility)int.MaxValue))
            .Should().Throw<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData("settings", true)]
    [InlineData("settings.appearance.presence", true)]
    [InlineData("settings.speech-audio.output.windows-rate", true)]
    [InlineData("settings.a1-b", true)]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("appearance.presence", false)]
    [InlineData("settings-extra", false)]
    [InlineData("settings.", false)]
    [InlineData("settings..voice", false)]
    [InlineData("settings.1voice", false)]
    [InlineData("settings.Voice", false)]
    [InlineData("settings.voice_", false)]
    [InlineData("settings.voice-", false)]
    [InlineData("settings.voice--speed", false)]
    [InlineData("settings.voice speed", false)]
    [InlineData("settings.voice\nspeed", false)]
    public void FeedbackDestinationsRequireTheSettingsNamespace(string? path, bool valid) =>
        SettingsNavigationTool.IsValidNamespace(path).Should().Be(valid);

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("  ", false)]
    [InlineData("voice speed", true)]
    [InlineData("settings.speech-audio.output.windows-rate", true)]
    [InlineData("voice\nspeed", false)]
    public void QueryValidationIsBoundedAndNeverAnInstructionOrPreference(string? query, bool valid)
    {
        SettingsNavigationTool.IsValidQuery(query).Should().Be(valid);
        SettingsNavigationTool.IsValidQuery(new string('a', 256)).Should().BeTrue();
        SettingsNavigationTool.IsValidQuery(new string('a', 257)).Should().BeFalse();
    }

    [Theory]
    [InlineData("""{"query":"  voice speed  "}""", true)]
    [InlineData("""{"query":""}""", false)]
    [InlineData("""{"query":" \t "}""", false)]
    [InlineData("""{"query":42}""", false)]
    [InlineData("""{"query":null}""", false)]
    [InlineData("""{"id":"voice"}""", false)]
    [InlineData("""{"query":"theme","apply":true}""", false)]
    [InlineData("""{"query":"theme","query":"voice"}""", false)]
    [InlineData("{}" , false)]
    public void ToolInputRequiresExactlyOneSafeQuery(string json, bool valid)
    {
        var parsed = CapabilityInputPolicy.Read(SettingsNavigationTool.Descriptor, json);
        (parsed.DenialReason is null).Should().Be(valid);
        if (valid) { parsed.SettingsQuery.Should().Be("voice speed"); }
        else { parsed.SettingsQuery.Should().BeNull(); }
    }

    [Fact]
    public void PresentationToolIsSeparateFromObservationAndHasAnExactReceiptAndSchema()
    {
        var descriptor = SettingsNavigationTool.Descriptor;
        descriptor.Effect.Should().Be(CapabilityEffect.NativePresentation);
        descriptor.CallerLanes.Should().Equal(CapabilityLane.Execution);
        ReadOnlyCapabilityCatalog.FindExact(descriptor.Id).Should().BeNull();
        ModelToolProtocol.GetTools(ModelToolMode.ReadOnly).Should().NotContain(descriptor);
        ModelToolProtocol.GetTools(ModelToolMode.InteractiveConversation).Should().Contain(descriptor);
        ModelToolProtocol.GetTools(ModelToolMode.None).Should().BeEmpty();
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer)) { CapabilityInputSchema.Write(writer, descriptor); }
        using var schema = JsonDocument.Parse(buffer.ToArray());
        schema.RootElement.GetProperty("required")[0].GetString().Should().Be("query");
        schema.RootElement.GetProperty("properties").GetProperty("query").GetProperty("maxLength").GetInt32().Should().Be(256);
        var message = (ModelAssistantToolCalls)ModelToolProtocol.ParseAssistant(Encoding.UTF8.GetBytes(
            """{"kind":"toolCalls","calls":[{"callId":"view_1","capabilityId":"settings.view","input":{"query":"voice speed"}}]}"""));
        var call = message.Calls.Single();
        var receipt = new CapabilityReply(CapabilityOutcome.Succeeded, SettingsNavigationTool.ResultReason, Descriptor: descriptor);
        SettingsNavigationTool.Matches(receipt).Should().BeTrue();
        ModelToolProtocol.CreateToolResult(call, receipt).CapabilityId.Should().Be(descriptor.Id);
        FluentActions.Invoking(() => ModelToolProtocol.CreateToolResult(new(call.CallId, call.CapabilityId, "{}"), receipt))
            .Should().Throw<InvalidDataException>();
        foreach (var invalid in new[]
        {
            receipt with { Reason = "invented" },
            receipt with { Descriptor = null },
            receipt with { Version = new("1", "extra payload") },
        })
        {
            SettingsNavigationTool.Matches(invalid).Should().BeFalse();
            FluentActions.Invoking(() => ModelToolProtocol.CreateToolResult(call, invalid)).Should().Throw<InvalidDataException>();
        }
        var provenance = new ModelTurnProvenance(new(Guid.NewGuid()), HostRequest.Create(RequestOrigin.LocalUi),
            ModelProviderSelection.OllamaCandidate);
        var envelope = new ModelContextEnvelope(provenance.Request, SettingsNavigationTool.ModelPolicy,
            "Where is voice speed?", [], DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddMinutes(1),
            ModelToolMode.InteractiveConversation);
        ModelToolProtocol.ReadContext(envelope.Serialize(), provenance).Tools.Should().Contain(descriptor);
    }
}

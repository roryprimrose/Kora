using System.Text;
using System.Text.Json;

using AwesomeAssertions;

using Kora.Core.Dependencies;
using Kora.Core.Tools;

namespace Kora.Core.UnitTests.Tools;

public sealed class NotifyUserToolTests
{
    [Theory]
    [InlineData("{}")]
    [InlineData("""{"message":" "}""")]
    [InlineData("""{"message":42}""")]
    [InlineData("""{"message":"test\nbody"}""")]
    [InlineData("""{"message":"test","session":"another"}""")]
    [InlineData("""{"message":"test","speak":true}""")]
    [InlineData("""{"message":"test","message":"other"}""")]
    public void RejectsMalformedNoticesAndModelSpecifiedDeliveryOrDestination(string input)
    {
        var parsed = CapabilityInputPolicy.Read(NotifyUserTool.Descriptor, input);
        parsed.DenialReason.Should().NotBeNull();
        parsed.Notification.Should().BeNull();
    }

    [Fact]
    public void InteractiveNoticeHasClosedInputAndARecordingReceiptOnly()
    {
        var descriptor = NotifyUserTool.Descriptor;
        ModelToolProtocol.GetTools(ModelToolMode.InteractiveConversation).Should().Contain(descriptor);
        ModelToolProtocol.GetTools(ModelToolMode.ReadOnly).Should().NotContain(descriptor);
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream)) { CapabilityInputSchema.Write(writer, descriptor); }
        using var schema = JsonDocument.Parse(stream.ToArray());
        schema.RootElement.GetProperty("required")[0].GetString().Should().Be("message");
        schema.RootElement.GetProperty("properties").GetProperty("message").GetProperty("maxLength").GetInt32().Should().Be(500);
        NotifyUserTool.IsValid(new string('a', 500)).Should().BeTrue();
        NotifyUserTool.IsValid(new string('a', 501)).Should().BeFalse();
        var reply = (ModelAssistantToolCalls)ModelToolProtocol.ParseAssistant(Encoding.UTF8.GetBytes(
            """{"kind":"toolCalls","calls":[{"callId":"n1","capabilityId":"notify_user","input":{"message":"Report ready"}}]}"""));
        var call = reply.Calls.Single();
        var receipt = new CapabilityReply(CapabilityOutcome.Succeeded, NotifyUserTool.Recorded, Descriptor: descriptor);
        ModelToolProtocol.CreateToolResult(call, receipt).CapabilityId.Should().Be("notify_user");
        FluentActions.Invoking(() => ModelToolProtocol.CreateToolResult(call, receipt with { Reason = "heard" }))
            .Should().Throw<InvalidDataException>();
        FluentActions.Invoking(() => ModelToolProtocol.CreateToolResult(call, receipt with { Descriptor = null }))
            .Should().Throw<InvalidDataException>();
        FluentActions.Invoking(() => ModelToolProtocol.CreateToolResult(new(call.CallId, call.CapabilityId, "{}"), receipt))
            .Should().Throw<InvalidDataException>();
    }
}

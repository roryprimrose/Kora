using AwesomeAssertions;

using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Storage;
using Kora.Core.Tools;
using Kora.Tools.Sessions;

namespace Kora.Tools.UnitTests.Sessions;

public sealed class NotifyUserTests
{
    [Theory]
    [InlineData("recorded", CapabilityOutcome.Succeeded, 1)]
    [InlineData("retired", CapabilityOutcome.Denied, 0)]
    [InlineData("invalid", CapabilityOutcome.Denied, 0)]
    [InlineData("conflict", CapabilityOutcome.Denied, 1)]
    public async Task NoticeUsesOnlyTheHostExecutionAndReportsOnlyConfirmedRecording(
        string scenario, CapabilityOutcome expected, int calls)
    {
        var source = new ModelTurnProvenance(new(Guid.NewGuid()), HostRequest.Create(RequestOrigin.LocalUi),
            ModelProviderSelection.OllamaCandidate);
        var recorded = string.Equals(scenario, "recorded", StringComparison.Ordinal);
        var store = new NoticeStore(source, recorded);
        var result = await NotifyUser.ExecuteAsync(store, source, new(3),
            string.Equals(scenario, "invalid", StringComparison.Ordinal) ? """{"message":"Ready","approval":true}""" : """{"message":"Ready"}""",
            () => !string.Equals(scenario, "retired", StringComparison.Ordinal), TestContext.Current.CancellationToken);
        store.Calls.Should().Be(calls);
        result.Outcome.Should().Be(expected);
        result.Reason.Should().NotContain("Ready");
        CapabilityReplyWire.GetSerializedSize(result).Should().BeLessThanOrEqualTo(NotifyUserTool.Descriptor.Limits.MaximumOutputUtf8Bytes);
        if (recorded)
        {
            result.Reason.Should().Be("notice-recorded-not-acknowledged");
            result.Descriptor.Should().Be(NotifyUserTool.Descriptor);
        }
        else { result.Descriptor.Should().BeNull(); }
    }

    private sealed class NoticeStore(ModelTurnProvenance expected, bool recorded) : ISessionAttentionStore
    {
        internal int Calls { get; private set; }

        public ValueTask<bool> RecordNoticeAsync(ModelTurnProvenance execution, HostRevision generation,
            string message, Func<bool> admitted, CancellationToken token)
        {
            execution.Should().Be(expected);
            generation.Value.Should().Be(3);
            message.Should().Be("Ready");
            admitted().Should().BeTrue();
            Calls++;
            return ValueTask.FromResult(recorded);
        }

        public ValueTask<IReadOnlyList<SessionAttentionItem>> ReadAttentionAsync(CancellationToken token) =>
            throw new NotSupportedException();
        public ValueTask<SessionAttentionContent> ReadAttentionContentAsync(SessionAttentionItem item, CancellationToken token) =>
            throw new NotSupportedException();
        public ValueTask RecordDeliveryAsync(ConversationMessage message, ReplyDelivery delivery, CancellationToken token) =>
            throw new NotSupportedException();
        public ValueTask<bool> ChangeAttentionAsync(HostRequest control, SessionAttentionItem item, SessionAttentionAction action,
            Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
    }
}

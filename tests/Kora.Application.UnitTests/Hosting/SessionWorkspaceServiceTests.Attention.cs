using AwesomeAssertions;

using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Application.UnitTests.Hosting;

public sealed partial class SessionWorkspaceServiceTests
{
    [Fact]
    public async Task APrivateReturnHighlightsOnlyANewBatchAndNeverConsumesTheSource()
    {
        using var f = new AttentionFixture();
        using var root = HostActivity.BeginRoot(f.Request, HostActivityLayer.Application, HostOperation.Request);
        var item = f.Item;
        var items = await f.Service.ReadAttentionAsync(static () => true, f.Token);
        f.CanInspect = false;
        f.Service.TakeAttentionDigest(items).Should().BeNull();
        f.CanInspect = true;
        f.Service.TakeAttentionDigest(items)!.Text.Should().Be("You have a reminder.");
        f.Service.TakeAttentionDigest(items).Should().BeNull();
        (await f.Service.IsAttentionCurrentAsync(item, static () => true, f.Token)).Should().BeTrue();
        f.Item = item with { PresentationRevision = 2 };
        (await f.Service.IsAttentionCurrentAsync(item, static () => true, f.Token)).Should().BeFalse();
        f.Service.TakeAttentionDigest([f.Item])!.Text.Should().Be("You have a reminder.");
        f.TaskWrites.Should().BeEmpty();
    }

    [Theory]
    [InlineData("current")]
    [InlineData("revoked")]
    [InlineData("changed")]
    [InlineData("foreign")]
    [InlineData("question")]
    [InlineData("wrong-channel")]
    public async Task ListenRevalidatesExactPrivateContentWithoutAnAnswerOrGrant(string boundary)
    {
        using var f = new AttentionFixture();
        using var root = HostActivity.BeginRoot(f.Request, HostActivityLayer.Application, HostOperation.Request);
        var played = false;
        f.Service.BindAttentionPlayback(async (_, content, _, validate, token) =>
        {
            if (string.Equals(boundary, "revoked", StringComparison.Ordinal)) { f.CanInspect = false; }
            if (string.Equals(boundary, "changed", StringComparison.Ordinal)) { f.Item = f.Item with { Revision = 3 }; }
            await validate(token);
            content.Text.Should().Be("Private reminder");
            played = true;
            return "Finished.";
        });
        if (string.Equals(boundary, "foreign", StringComparison.Ordinal)) { f.Foreign = true; }
        if (string.Equals(boundary, "question", StringComparison.Ordinal)) { f.Item = f.Item with { Kind = SessionAttentionKind.Question }; }
        var action = () => f.Service.ActOnAttentionAsync(f.Item, SessionAttentionAction.Listen,
string.Equals(boundary, "wrong-channel", StringComparison.Ordinal) ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi, static () => true, f.Token);
        if (string.Equals(boundary, "current", StringComparison.Ordinal)) { (await action()).Should().Be("Finished."); }
        else { await action.Should().ThrowAsync<InvalidOperationException>(); }
        played.Should().Be(string.Equals(boundary, "current", StringComparison.Ordinal));
        f.TaskWrites.Should().BeEmpty();
    }

    private sealed class AttentionFixture : Fixture, ISessionAttentionStore
    {
        internal AttentionFixture() =>
            Item = new(new(Session, null), Request.RequestId.Value, 2, SessionAttentionKind.Notice, 1);

        internal SessionAttentionItem Item { get; set; }
        internal bool Foreign { get; set; }
        public ValueTask<IReadOnlyList<SessionAttentionItem>> ReadAttentionAsync(CancellationToken token) =>
            ValueTask.FromResult<IReadOnlyList<SessionAttentionItem>>([Item]);

        public ValueTask<SessionAttentionContent> ReadAttentionContentAsync(SessionAttentionItem item, CancellationToken token) =>
            item == Item ? ValueTask.FromResult(new SessionAttentionContent(
                Foreign ? HostRequest.Create(RequestOrigin.LocalUi) : Request, "Private reminder"))
                : throw new InvalidOperationException("Stale item.");

        public ValueTask<bool> RecordNoticeAsync(ModelTurnProvenance execution, HostRevision generation,
            string message, Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
        public ValueTask RecordDeliveryAsync(ConversationMessage message, ReplyDelivery delivery, CancellationToken token) =>
            throw new NotSupportedException();
        public ValueTask<bool> ChangeAttentionAsync(HostRequest control, SessionAttentionItem item, SessionAttentionAction action,
            Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
    }
}

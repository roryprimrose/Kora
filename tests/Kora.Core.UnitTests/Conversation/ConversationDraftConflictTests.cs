using AwesomeAssertions;

using Kora.Core.Authorization;
using Kora.Core.Conversation;
using Kora.Core.Hosting;

namespace Kora.Core.UnitTests.Conversation;

public sealed class ConversationDraftConflictTests
{
    [Fact]
    public void ArchivedCloseCannotBeReusedForAnotherBodySourceOrGeneration()
    {
        var active = new WorkSessionAuthorization(new(Guid.NewGuid()), new(1), true);
        var done = active with { IsActive = false, Generation = new(2) };
        var observed = new ConversationDraftSnapshot(done, new(done.SessionId, 1, "earlier"));
        observed.AllowsArchivedClose("first").Should().BeFalse();
        var bound = observed.ForArchivedClose(active, "first");
        bound.AllowsArchivedClose("first").Should().BeTrue();
        bound.AllowsArchivedClose("different").Should().BeFalse();
        bound.AllowsArchivedClose(null).Should().BeFalse();
        (bound with { Session = active }).AllowsArchivedClose("first").Should().BeFalse();
        (bound with { Draft = observed.Draft with { Revision = 2 } }).AllowsArchivedClose("first").Should().BeFalse();
        observed.ForArchivedClose(active, null).AllowsArchivedClose(null).Should().BeTrue();
        foreach (var previous in new[] { done, active with { SessionId = new(Guid.NewGuid()) }, active with { Generation = new(3) } })
        {
            observed.Invoking(snapshot => snapshot.ForArchivedClose(previous, "first")).Should().Throw<ConversationDraftConflictException>();
        }
        var resumed = observed with { Session = active };
        resumed.Invoking(snapshot => snapshot.ForArchivedClose(active, "first")).Should().Throw<ConversationDraftConflictException>();
    }

    [Fact]
    public void ExactPrewriteRejectionIsTypedAndRetainsExistingRecoveryMessage()
    {
        var conflict = new ConversationDraftConflictException();
        conflict.Should().BeAssignableTo<InvalidOperationException>();
        conflict.Message.Should().Be("Review the exact Active session, saved draft body and revision before saving or clearing.");
    }
}

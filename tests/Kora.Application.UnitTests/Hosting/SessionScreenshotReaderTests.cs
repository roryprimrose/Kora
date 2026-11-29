using System.Globalization;

using AwesomeAssertions;

using Kora.Application.Hosting;
using Kora.Core.Hosting;
using Kora.Core.Screen;
using Kora.Core.Storage;

namespace Kora.Application.UnitTests.Hosting;

public sealed class SessionScreenshotReaderTests
{
    private static readonly HostId<SessionIdentity> Session = new(Guid.NewGuid());
    private static readonly HostId<RequestIdentity> FirstTurn = new(Guid.NewGuid());
    private static readonly HostId<RequestIdentity> SecondTurn = new(Guid.NewGuid());
    private static readonly DateTimeOffset CapturedAt = new(2026, 11, 28, 1, 0, 0, TimeSpan.Zero);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ListGroupsEachTurnsScreenshotsInStoreOrderWithoutInventingOthers()
    {
        var first = Summary(FirstTurn, 0);
        var second = Summary(SecondTurn, 0);
        var third = Summary(FirstTurn, 1);
        var store = new Store { Listed = [first, second, third] };

        var index = await new SessionScreenshotReader(store).ListAsync(Session, Token);

        index.Session.Should().Be(Session);
        index.Screenshots.Should().Equal(first, second, third);
        index.ForRequest(FirstTurn).Should().Equal(first, third);
        index.ForRequest(SecondTurn).Should().Equal(second);
        index.ForRequest(new(Guid.NewGuid())).Should().BeEmpty();
        store.ListedSessions.Should().Equal(Session);
    }

    [Fact]
    public async Task ListRejectsAnInventoryThatCrossesTheExactSession()
    {
        var foreign = Summary(FirstTurn, 0) with { Session = new(Guid.NewGuid()) };
        var reader = new SessionScreenshotReader(new Store { Listed = [Summary(FirstTurn, 0), foreign] });
        await reader.Invoking(value => value.ListAsync(Session, Token)).Should().ThrowAsync<InvalidDataException>();
        var missing = new SessionScreenshotReader(new Store { Listed = [null!] });
        await missing.Invoking(value => value.ListAsync(Session, Token)).Should().ThrowAsync<InvalidDataException>();
    }

    [Fact]
    public async Task ReadReturnsOnlyTheExactListedCaptureAndNeverSubstitutes()
    {
        var listed = Summary(FirstTurn, 0);
        var exact = new RetainedScreenshot(listed, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var store = new Store { Content = exact };
        var reader = new SessionScreenshotReader(store);

        (await reader.ReadAsync(listed, Token)).Should().BeSameAs(exact);
        store.Reads.Should().Equal((Session, listed.Id));

        store.Content = null;
        await reader.Invoking(value => value.ReadAsync(listed, Token)).Should().ThrowAsync<InvalidOperationException>();
        store.Content = exact with { Summary = listed with { Label = "Other window" } };
        await reader.Invoking(value => value.ReadAsync(listed, Token)).Should().ThrowAsync<InvalidDataException>();
        await reader.Invoking(value => value.ReadAsync(null!, Token)).Should().ThrowAsync<ArgumentNullException>();
    }

    private static RetainedScreenshotSummary Summary(HostId<RequestIdentity> request, int index) =>
        new(Guid.NewGuid(), Session, request, CapturedAt, index, "Monitor " + index.ToString(CultureInfo.InvariantCulture), 1568, 882, new string('a', 64));

    private sealed class Store : ISessionScreenshotStore
    {
        internal IReadOnlyList<RetainedScreenshotSummary> Listed { get; init; } = [];
        internal RetainedScreenshot? Content { get; set; }
        internal List<HostId<SessionIdentity>> ListedSessions { get; } = [];
        internal List<(HostId<SessionIdentity>, Guid)> Reads { get; } = [];

        public Task<IReadOnlyList<RetainedScreenshotSummary>> RetainAsync(HostRequest request,
            IReadOnlyList<CapturedScreenImage> images, DateTimeOffset capturedAt, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Presentation never retains screenshots.");

        public Task<IReadOnlyList<RetainedScreenshotSummary>> ListAsync(HostId<SessionIdentity> session,
            CancellationToken cancellationToken)
        {
            ListedSessions.Add(session);
            return Task.FromResult(Listed);
        }

        public Task<RetainedScreenshot?> ReadAsync(HostId<SessionIdentity> session, Guid id, CancellationToken cancellationToken)
        {
            Reads.Add((session, id));
            return Task.FromResult(Content);
        }
    }
}

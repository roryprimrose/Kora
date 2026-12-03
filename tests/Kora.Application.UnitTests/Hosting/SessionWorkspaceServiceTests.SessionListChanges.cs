using AwesomeAssertions;

using Kora.Application.Hosting;
using Kora.Application.UnitTests.Configuration;
using Kora.Core.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Application.UnitTests.Hosting;

public sealed partial class SessionWorkspaceServiceTests
{
    [Fact]
    public void Session_list_changes_from_the_store_reach_list_subscribers_until_they_unsubscribe()
    {
        var store = new ListChangeStore();
        var service = new SessionWorkspaceService(store, new(store), new FullAccess(), NullLogger<SessionWorkspaceService>.Instance);
        var changes = 0;
        void Count(object? sender, EventArgs args) => changes++;

        service.SessionListChanged += Count;
        store.Raise();
        service.SessionListChanged -= Count;
        store.Raise();

        changes.Should().Be(1);
    }

    [Fact]
    public void A_store_without_list_changes_accepts_subscribers_without_raising()
    {
        var store = new AudioControlTestStore();
        var service = new SessionWorkspaceService(store, new(store), new FullAccess(), NullLogger<SessionWorkspaceService>.Instance);
        static void Ignore(object? sender, EventArgs args) { }

        var subscribe = () => { service.SessionListChanged += Ignore; service.SessionListChanged -= Ignore; };

        subscribe.Should().NotThrow();
    }

    private sealed class ListChangeStore : AudioControlTestStore, ISessionListChangeSource
    {
        public event EventHandler? SessionListChanged;
        internal void Raise() => SessionListChanged?.Invoke(this, EventArgs.Empty);
    }

    private sealed class FullAccess : ISessionWorkspaceAccess
    {
        public bool CanInspect => true;
        public bool CanControl => true;
        public long ControlRevision => 1;
    }
}

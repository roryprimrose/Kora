using AwesomeAssertions;
using Kora.Application.KnowledgeSources;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.KnowledgeSources;
using Kora.Windows.Context;
using Kora.Windows.IntegrationTests.Storage;
using Kora.Windows.KnowledgeSources;

namespace Kora.Windows.IntegrationTests.KnowledgeSources;

public sealed partial class WindowsKnowledgeSourceTests
{
    [Fact]
    public async Task ScopedNativeChangeCanPublishAnAuditedReplacementThatReopensWithExactMembership()
    {
        using var listener = Listen();
        using var fixture = new OwnedStorageFixture();
        var root = NewSourceRoot();
        var moved = root + "-moved";
        var completed = false;
        try
        {
            var child = Directory.CreateDirectory(Path.Combine(root, "Notes"));
            var first = Path.Combine(child.FullName, "before.md");
            var replacement = Path.Combine(child.FullName, "after.md");
            await File.WriteAllTextAsync(first, "old evidence", Token);
            var store = new WindowsKnowledgeSourceStore(fixture);
            var native = new WindowsLocalFileInspector(fixture);
            using var manager = new KnowledgeSourceManager(native, store, new Audit(), TimeProvider.System);
            KnowledgeSource saved;
            using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request))
            {
                var review = await manager.ReviewAsync("notes", root, null, KnowledgeSourceScope.BoundedDescendants,
                    () => true, Token);
                var snapshot = await manager.CaptureAsync(review.ReviewId, () => true, Token);
                saved = await manager.PublishAsync(snapshot, () => true, Token);
            }
            var changed = new TaskCompletionSource<KnowledgeSourceDirectoryChange>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (native.Watch(saved.Folder, kind => { if (kind == KnowledgeSourceDirectoryChange.Membership) { changed.TrySetResult(kind); } }, Token))
            {
                File.Delete(first);
                await File.WriteAllTextAsync(replacement, "current evidence", Token);
                (await changed.Task.WaitAsync(TimeSpan.FromSeconds(10), Token)).Should().Be(KnowledgeSourceDirectoryChange.Membership);
            }

            using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem), HostActivityLayer.Application, HostOperation.Request))
            {
                (await manager.RefreshAutomaticallyAsync(saved, reconcileOnly: false, () => true, Token))
                    .Should().Be(KnowledgeSourceRefreshIssue.None);
            }

            var reopened = new WindowsKnowledgeSourceStore(fixture);
            var current = (await reopened.ListAsync(Token)).Should().ContainSingle().Which;
            current.Id.Should().Be(saved.Id);
            current.Version.Should().BeGreaterThan(saved.Version);
            current.Folder.Files.Select(file => file.CanonicalPath).Should().Equal(replacement);
            var updated = await reopened.ReadAsync(current, Token);
            updated.Review.Request.Origin.Should().Be(RequestOrigin.HostSystem);
            updated.Files.Single().Text.Should().Be("current evidence");
            await FluentActions.Awaiting(() => reopened.ReadAsync(saved, Token)).Should().ThrowAsync<InvalidOperationException>();

            await RetryWhileHeldAsync(() => Directory.Move(root, moved));
            Directory.CreateDirectory(root);
            await File.WriteAllTextAsync(Path.Combine(root, "unsupported.bin"), "not in the registered root", Token);
            using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem), HostActivityLayer.Application, HostOperation.Request))
            {
                (await manager.RefreshAutomaticallyAsync(current, reconcileOnly: false, () => true, Token))
                    .Should().Be(KnowledgeSourceRefreshIssue.Replaced);
            }
            var pending = (await reopened.ListAsync(Token)).Should().ContainSingle().Which;
            pending.State.Should().Be(KnowledgeSourceState.AutomaticRefreshPending);
            pending.StoredBytes.Should().Be(current.StoredBytes);
            await FluentActions.Awaiting(() => reopened.ReadAsync(pending, Token)).Should().ThrowAsync<InvalidOperationException>();
            completed = true;
        }
        finally
        {
            await DeleteFixtureFoldersAsync(completed, root, moved);
        }
    }

    // Defender or the search indexer can briefly open a file after a rename; Windows then refuses to rename or
    // delete its folder. A cleanup failure must not hide the test's own failure.
    private static async Task DeleteFixtureFoldersAsync(bool reportFailure, params string[] folders)
    {
        foreach (var folder in folders)
        {
            try { await RetryWhileHeldAsync(() => { if (Directory.Exists(folder)) { Directory.Delete(folder, recursive: true); } }); }
            catch (Exception) when (!reportFailure) { }
        }
    }

    private static async Task RetryWhileHeldAsync(Action action)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                action();
                return;
            }
            catch (Exception exception) when (attempt < 50 && exception is UnauthorizedAccessException
                or IOException and not DirectoryNotFoundException and not FileNotFoundException)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(100), CancellationToken.None);
            }
        }
    }
}

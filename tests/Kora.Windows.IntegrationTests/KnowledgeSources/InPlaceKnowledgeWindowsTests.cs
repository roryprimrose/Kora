using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using AwesomeAssertions;
using Kora.Application.KnowledgeSources.InPlace;
using Kora.Core.Auditing;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.KnowledgeSources.InPlace;
using Kora.Windows.Context;
using Kora.Windows.IntegrationTests.Storage;

namespace Kora.Windows.IntegrationTests.KnowledgeSources;

[Collection("Host tracing")]
public sealed class InPlaceKnowledgeWindowsTests : IDisposable
{
    private readonly string fixture;
    private readonly string root;
    private readonly ActivityListener listener = new()
    {
        ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
        Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
    };

    public InPlaceKnowledgeWindowsTests()
    {
        // TEMP is the caller-owned scratch location; short 8.3 temp paths are not canonical, so use the repository scratch then.
        var parent = Path.GetTempPath().Contains('~', StringComparison.Ordinal) ? OwnedStorageFixture.ScratchParent() : Path.GetTempPath();
        fixture = Directory.CreateDirectory(Path.Combine(parent, "kora-in-place-" + Guid.NewGuid().ToString("N")[..8])).FullName;
        root = Directory.CreateDirectory(Path.Combine(fixture, "notes")).FullName;
        ActivitySource.AddActivityListener(listener);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        listener.Dispose();
        Directory.Delete(fixture, recursive: true);
    }

    private InPlaceKnowledgeSourceService Service() => new(new WindowsLocalFileInspector(new Paths(fixture)), new Audit(), TimeProvider.System);

    private static IDisposable Host() =>
        HostActivity.BeginOperation(HostActivityLayer.Application, HostOperation.Request, RequestOrigin.LocalUi);

    [Fact]
    public async Task NestedOriginalsAreIndexedInPlaceAndCitedFromAFreshReadWithoutCopies()
    {
        using var host = Host();
        for (var folder = 0; folder < 15; folder++)
        {
            var directory = Directory.CreateDirectory(Path.Combine(root, $"d{folder:00}", "inner")).FullName;
            for (var index = 0; index < 3; index++)
            { await File.WriteAllTextAsync(Path.Combine(directory, $"n{index}.md"), $"shared word{folder}x{index}\r\nsecond line", Token); }
        }
        var large = Path.Combine(root, "large.md");
        await File.WriteAllBytesAsync(large, Encoding.UTF8.GetBytes(new string('a', 256 * 1024 + 1)), Token);
        using var service = Service();
        var id = (await service.RegisterAsync("Notes", root, () => true, Token)).Id;

        var result = await service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token);

        result.Added.Should().Be(45);
        result.Issues.Should().Equal(new InPlaceKnowledgeIssue("large.md", InPlaceKnowledgeIssueKind.TooLarge));
        result.Source.Coverage.Should().Be(InPlaceCoverage.Partial);
        var found = await service.SearchAsync(id, "word7x2", () => true, Token);
        found.Citations.Single().Should().BeEquivalentTo(new
        {
            RelativePath = @"d07\inner\n2.md", Status = InPlaceCitationStatus.Verified, StartLine = 1, EndLine = 2,
            Excerpt = "shared word7x2\r\nsecond line",
        });
        (await service.SearchAsync(id, "shared", () => true, Token)).TotalMatches.Should().Be(45);
        Directory.EnumerateFileSystemEntries(fixture).Should().Equal([root], "nothing is copied beside the originals");
    }

    [Fact]
    public async Task SameLengthEditWithThePreservedTimestampIsRefusedRemovedAndRediscoveredByReconcile()
    {
        using var host = Host();
        var path = Path.Combine(root, "doc.md");
        await File.WriteAllTextAsync(path, "alpha beta", Token);
        var stamp = File.GetLastWriteTimeUtc(path);
        using var service = Service();
        var id = (await service.RegisterAsync("Notes", root, () => true, Token)).Id;
        await service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token);
        await File.WriteAllTextAsync(path, "gamma beta", Token);
        File.SetLastWriteTimeUtc(path, stamp);

        var stale = (await service.SearchAsync(id, "alpha", () => true, Token)).Citations.Single();

        stale.Should().BeEquivalentTo(new { Status = InPlaceCitationStatus.Changed, Excerpt = (string?)null });
        (await service.SearchAsync(id, "alpha", () => true, Token)).TotalMatches.Should().Be(0, "a refused entry leaves no postings");
        (await service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token)).Added.Should().Be(1);
        (await service.SearchAsync(id, "gamma", () => true, Token)).Citations.Single().Excerpt.Should().Be("gamma beta");
    }

    [Fact]
    public async Task SwappedRootFolderWithTheSameFileIsNeverReadAndRemovesTheRegistration()
    {
        using var host = Host();
        var path = Path.Combine(root, "doc.md");
        await File.WriteAllTextAsync(path, "moved secret", Token);
        using var service = Service();
        var id = (await service.RegisterAsync("Notes", root, () => true, Token)).Id;
        await service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token);
        var inspector = new WindowsLocalFileInspector(new Paths(fixture));
        var before = (await inspector.ListDirectoryAsync(new(root, await inspector.IdentifyRootAsync(root, Token)), root, 8, Token)).Files.Single();
        Directory.Move(root, root + "-old");
        Directory.CreateDirectory(root);
        File.Move(Path.Combine(root + "-old", "doc.md"), path);
        var after = (await inspector.ListDirectoryAsync(new(root, await inspector.IdentifyRootAsync(root, Token)), root, 8, Token)).Files.Single();
        after.Should().Be(before, "the moved file keeps its identity, length and timestamp");

        await FluentActions.Awaiting(() => service.SearchAsync(id, "secret", () => true, Token))
            .Should().ThrowAsync<InPlaceRootChangedException>();

        service.List().Should().BeEmpty();
        var second = (await service.RegisterAsync("Notes", root, () => true, Token)).Id;
        await service.ReconcileAsync(second, InPlaceReconcileMode.Incremental, () => true, Token);
        Directory.Move(root, root + "-older");
        Directory.CreateDirectory(root);
        await FluentActions.Awaiting(() => service.ReconcileAsync(second, InPlaceReconcileMode.Incremental, () => true, Token))
            .Should().ThrowAsync<InPlaceRootChangedException>();
        service.List().Should().BeEmpty();
    }

    [Fact]
    public async Task LostReadPermissionRemovesPostingsAndThenKeepsTheFileOutOfTheIndex()
    {
        using var host = Host();
        var path = Path.Combine(root, "private.md");
        await File.WriteAllTextAsync(path, "private words", Token);
        await File.WriteAllTextAsync(Path.Combine(root, "open.md"), "open words", Token);
        await File.WriteAllTextAsync(Path.Combine(root, "tool.exe"), "excluded words", Token);
        var hidden = Path.Combine(root, "hidden.md");
        await File.WriteAllTextAsync(hidden, "excluded words", Token);
        File.SetAttributes(hidden, FileAttributes.Hidden);
        using var service = Service();
        var id = (await service.RegisterAsync("Notes", root, () => true, Token)).Id;
        var first = await service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token);
        first.Should().BeEquivalentTo(new { Added = 2, SkippedEntries = 2, TotalIssues = 0, Source = new { Coverage = InPlaceCoverage.Complete } });
        using var identity = WindowsIdentity.GetCurrent();
        var rule = new FileSystemAccessRule(identity.User!, FileSystemRights.ReadData, AccessControlType.Deny);
        var info = new FileInfo(path);
        var security = info.GetAccessControl();
        security.AddAccessRule(rule);
        info.SetAccessControl(security);
        try
        {
            var denied = (await service.SearchAsync(id, "private", () => true, Token)).Citations.Single();
            denied.Should().BeEquivalentTo(new { Status = InPlaceCitationStatus.Unavailable, Excerpt = (string?)null });
            (await service.SearchAsync(id, "private", () => true, Token)).TotalMatches.Should().Be(0);

            var result = await service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token);

            result.Source.Should().BeEquivalentTo(new { IndexedFiles = 1, Coverage = InPlaceCoverage.Partial });
            result.Should().BeEquivalentTo(new { SkippedEntries = 2, TotalIssues = 1 });
            result.Issues.Should().Equal(new InPlaceKnowledgeIssue("private.md", InPlaceKnowledgeIssueKind.Unreadable));
            (await service.SearchAsync(id, "excluded", () => true, Token)).TotalMatches.Should().Be(0);
            (await service.SearchAsync(id, "private", () => true, Token)).TotalMatches.Should().Be(0);
            (await service.SearchAsync(id, "open", () => true, Token)).Citations.Single().Status.Should().Be(InPlaceCitationStatus.Verified);
        }
        finally
        {
            security.RemoveAccessRule(rule);
            info.SetAccessControl(security);
        }
    }

    private sealed class Paths(string fixture) : IApplicationDataPaths
    {
        public string LocalRoot => Path.Combine(fixture, "host-local");
        public string RoamingRoot => Path.Combine(fixture, "host-roaming");
    }

    private sealed class Audit : ISecurityAuditLog
    {
        public void Write(SecurityAuditEvent auditEvent) { }
    }
}

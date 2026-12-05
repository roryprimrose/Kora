using System.Diagnostics;

using AwesomeAssertions;

using Kora.Application.Interaction.FileAccess;
using Kora.Core.Authorization;
using Kora.Core.Authorization.FileAccess;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Windows.IntegrationTests.Audio;
using Kora.Windows.IntegrationTests.Storage;
using Kora.Windows.ScriptFileAccess;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests.ScriptFileAccess;

public sealed class WindowsFileAccessBrokerTests : IDisposable
{
    private readonly string root = Path.Combine(OwnedStorageFixture.ScratchParent(), $".kora-file-access-test-{Guid.NewGuid():N}");
    private readonly Paths paths;
    private readonly WindowsFileAccessBroker broker;

    public WindowsFileAccessBrokerTests()
    {
        paths = new(Path.Combine(root, "Local"), Path.Combine(root, "Roaming"));
        Directory.CreateDirectory(paths.LocalRoot);
        Directory.CreateDirectory(paths.RoamingRoot);
        Directory.CreateDirectory(Path.Combine(root, "Data", "photos"));
        Directory.CreateDirectory(Path.Combine(root, "Outside"));
        File.WriteAllText(Path.Combine(root, "Data", "photos", "a.jpg"), "a");
        File.WriteAllText(Path.Combine(root, "Outside", "secret.txt"), "secret");
        broker = new(paths);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private string At(params string[] parts) => Path.Combine([root, .. parts]);

    private async Task<FileAccessLocation> ResolvedAsync(string path, FileAccessTargetKind kind, FileAccessKind access = FileAccessKind.Read,
        bool exists = true)
    {
        var resolution = await broker.ResolveAsync(path, kind, access, Token);
        resolution.Status.Should().Be(FileAccessResolutionStatus.Resolved);
        resolution.Exists.Should().Be(exists);
        return resolution.Location!;
    }

    [WindowsFact]
    public async Task ExistingTargetsResolveToTheirFinalPathOnAVolumeIdentity()
    {
        var file = await ResolvedAsync(At("Data", "photos", "a.jpg"), FileAccessTargetKind.File);
        file.Volume.Should().NotBe(Guid.Empty);
        file.Path.Value.Should().BeEquivalentTo(At("Data", "photos", "a.jpg"));
        var folder = await ResolvedAsync(At("Data") + "\\", FileAccessTargetKind.Folder);
        folder.Contains(file).Should().BeTrue();
        (await broker.ResolveAsync(At("Data"), FileAccessTargetKind.File, FileAccessKind.Read, Token)).Status
            .Should().Be(FileAccessResolutionStatus.KindMismatch);
        (await broker.ResolveAsync(At("Data", "missing.txt"), FileAccessTargetKind.File, FileAccessKind.Read, Token)).Status
            .Should().Be(FileAccessResolutionStatus.NotFound);
        (await broker.ResolveAsync(At("Data", "missing.txt"), FileAccessTargetKind.File, FileAccessKind.Delete, Token)).Status
            .Should().Be(FileAccessResolutionStatus.NotFound);
    }

    [Theory]
    [InlineData(@"\\localhost\c$\Windows\win.ini")]
    [InlineData(@"\\?\C:\Windows\win.ini")]
    [InlineData(@"\\.\PhysicalDrive0")]
    [InlineData(@"C:\Windows\win.ini:stream")]
    [InlineData(@"relative\file.txt")]
    public async Task NetworkDeviceStreamAndRelativePathsAreRefusedBeforeAnyOpen(string path)
    {
        (await broker.ResolveAsync(path, FileAccessTargetKind.File, FileAccessKind.Read, Token)).Status
            .Should().Be(FileAccessResolutionStatus.InvalidPath);
        (await broker.ResolveAsync(At("Data"), (FileAccessTargetKind)9, FileAccessKind.Read, Token)).Status
            .Should().Be(FileAccessResolutionStatus.InvalidPath);
    }

    [WindowsFact]
    public async Task MissingWriteTargetsResolveUnderTheirNearestExistingFinalAncestor()
    {
        var target = await ResolvedAsync(At("Data", "new", "deep", "b.txt"), FileAccessTargetKind.File, FileAccessKind.Write, exists: false);
        target.Path.Value.Should().BeEquivalentTo(At("Data", "new", "deep", "b.txt"));
        var nearest = await broker.NearestExistingFolderAsync(target, Token);
        nearest!.Path.Value.Should().BeEquivalentTo(At("Data"));
        Directory.Exists(At("Data", "new")).Should().BeFalse();
    }

    [WindowsFact]
    public async Task AJunctionResolvesToItsActualTargetOutsideTheFolderItAppearsIn()
    {
        Junction(At("Data", "link"), At("Outside"));
        var through = await ResolvedAsync(At("Data", "link", "secret.txt"), FileAccessTargetKind.File);
        through.Path.Value.Should().BeEquivalentTo(At("Outside", "secret.txt"));
        (await ResolvedAsync(At("Data"), FileAccessTargetKind.Folder)).Contains(through).Should().BeFalse();
        var created = await ResolvedAsync(At("Data", "link", "new.txt"), FileAccessTargetKind.File, FileAccessKind.Write, exists: false);
        created.Path.Value.Should().BeEquivalentTo(At("Outside", "new.txt"));
    }

    [WindowsFact]
    public async Task OpenedHandlesReportTheirFinalLocationAndCreateOnlyUnderAVerifiedParent()
    {
        var file = await ResolvedAsync(At("Data", "photos", "a.jpg"), FileAccessTargetKind.File);
        using (var read = await broker.OpenAsync(file, FileAccessTargetKind.File, FileAccessKind.Read, Token))
        { read.FinalLocation.IsSame(file).Should().BeTrue(); }
        var created = await ResolvedAsync(At("Data", "photos", "b.txt"), FileAccessTargetKind.File, FileAccessKind.Write, exists: false);
        using (var write = await broker.OpenAsync(created, FileAccessTargetKind.File, FileAccessKind.Write, Token))
        { write.FinalLocation.IsSame(created).Should().BeTrue(); }
        File.Exists(At("Data", "photos", "b.txt")).Should().BeTrue();
        var folder = await ResolvedAsync(At("Data", "albums"), FileAccessTargetKind.Folder, FileAccessKind.Write, exists: false);
        using (var created2 = await broker.OpenAsync(folder, FileAccessTargetKind.Folder, FileAccessKind.Write, Token))
        { created2.FinalLocation.IsSame(folder).Should().BeTrue(); }
        Directory.Exists(At("Data", "albums")).Should().BeTrue();
        using (var delete = await broker.OpenAsync(file, FileAccessTargetKind.File, FileAccessKind.Delete, Token))
        { delete.FinalLocation.IsSame(file).Should().BeTrue(); }
        var missing = await ResolvedAsync(At("Data", "gone", "c.txt"), FileAccessTargetKind.File, FileAccessKind.Write, exists: false);
        await FluentActions.Awaiting(() => broker.OpenAsync(missing, FileAccessTargetKind.File, FileAccessKind.Write, Token).AsTask())
            .Should().ThrowAsync<IOException>();
        await FluentActions.Awaiting(() => broker.OpenAsync(file, FileAccessTargetKind.Folder, FileAccessKind.Read, Token).AsTask())
            .Should().ThrowAsync<IOException>();
        File.Delete(At("Data", "photos", "a.jpg"));
        await FluentActions.Awaiting(() => broker.OpenAsync(file, FileAccessTargetKind.File, FileAccessKind.Read, Token).AsTask())
            .Should().ThrowAsync<IOException>();
    }

    [WindowsFact]
    public async Task LocationsProtectKoraDataAndClassifyProfilesAndSystemFoldersAsBroad()
    {
        var locations = broker.ReadLocations();
        var local = await ResolvedAsync(paths.LocalRoot, FileAccessTargetKind.Folder);
        locations.IsProtected(local.Append("interaction.db")).Should().BeTrue();
        locations.IsProtected(await ResolvedAsync(AppContext.BaseDirectory, FileAccessTargetKind.Folder)).Should().BeTrue();
        locations.IsProtected(await ResolvedAsync(At("Data"), FileAccessTargetKind.Folder)).Should().BeFalse();
        var windows = await ResolvedAsync(Environment.GetFolderPath(Environment.SpecialFolder.Windows), FileAccessTargetKind.Folder);
        locations.IsBroad(new(windows.Append("System32"), FileAccessCoverage.Subtree)).Should().BeTrue();
        var profile = await ResolvedAsync(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), FileAccessTargetKind.Folder);
        locations.IsBroad(new(profile, FileAccessCoverage.Subtree)).Should().BeTrue();
        locations.IsBroad(new(profile.Parent!, FileAccessCoverage.Subtree)).Should().BeTrue();
        Directory.Delete(paths.RoamingRoot);
        ((Action)(() => broker.ReadLocations())).Should().Throw<InvalidDataException>();
    }

    [WindowsFact]
    public async Task AScriptRequestThroughAJunctionIsEvaluatedAtItsActualTargetAndGetsNoHandle()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        Junction(At("Data", "link"), At("Outside"));
        var prompt = new ClosingPrompt();
        using var service = new ScriptFileAccessService(f.Store, broker, new NoPicker(), prompt, f.Time, () => true,
            NullLogger<ScriptFileAccessService>.Instance);
        var script = new FileAccessScriptIdentity("user.scripts", "photo-tidy", new string('a', 64));
        using var run = service.RegisterRun(f.Request, script, ScriptExecutionContainment.Contained);
        var data = await ResolvedAsync(At("Data"), FileAccessTargetKind.Folder);
        await f.RunAsync(() => f.Store.TransactAsync(f.Request, FileAccessRuleSelector.ForScript(script), _ => new(
            [new(new(Guid.NewGuid()), new(1), FileAccessRuleEffect.Allow, OperationGrantScope.Perpetual, script, FileAccessKind.Read,
                new(data, FileAccessCoverage.Subtree), f.Request.SessionId, new(1), null, RequestOrigin.LocalUi, f.Time.Now)],
            FileAccessAuditAction.Decide, Kora.Core.Auditing.SecurityAuditOutcome.Succeeded, "user-always"), () => true, f.Token));

        var inside = await f.RunAsync(() => new ValueTask<FileAccessOutcome>(service.RequestAsync(run, At("Data", "photos", "a.jpg"), FileAccessTargetKind.File,
            FileAccessKind.Read, f.Token)));
        inside.Kind.Should().Be(FileAccessOutcomeKind.Granted);
        var escape = await f.RunAsync(() => new ValueTask<FileAccessOutcome>(service.RequestAsync(run, At("Data", "link", "secret.txt"), FileAccessTargetKind.File,
            FileAccessKind.Read, f.Token)));
        escape.Should().Be(FileAccessOutcome.Denied("no-answer"));
        prompt.Shown.Single().TargetText.Should().EndWith(Path.Combine("Outside", "secret.txt"));
        var kora = await f.RunAsync(() => new ValueTask<FileAccessOutcome>(service.RequestAsync(run, Path.Combine(paths.LocalRoot, "x.db"), FileAccessTargetKind.File,
            FileAccessKind.Write, f.Token)));
        kora.Should().Be(FileAccessOutcome.Denied("protected-resource"));
        prompt.Shown.Should().ContainSingle();
        await f.RunAsync(() => service.ReleaseRunAsync(run, f.Token));
    }

    private static void Junction(string link, string target)
    {
        using var process = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"")
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
        process.WaitForExit();
        process.ExitCode.Should().Be(0);
    }

    public void Dispose()
    {
        foreach (var link in Directory.EnumerateDirectories(root, "link", SearchOption.AllDirectories).ToArray()) { Directory.Delete(link); }
        Directory.Delete(root, recursive: true);
    }

    private sealed record Paths(string LocalRoot, string RoamingRoot) : IApplicationDataPaths;

    private sealed class NoPicker : IFileAccessFolderPicker
    {
        public Task<string?> PickFolderAsync(FileAccessLocation start, CancellationToken cancellationToken) => Task.FromResult<string?>(null);
    }

    private sealed class ClosingPrompt : IFileAccessPrompt
    {
        internal List<FileAccessCardViewModel> Shown { get; } = [];
        public Task PresentAsync(FileAccessCardViewModel card, CancellationToken cancellationToken)
        {
            Shown.Add(card);
            card.Cancel();
            return Task.CompletedTask;
        }
    }
}

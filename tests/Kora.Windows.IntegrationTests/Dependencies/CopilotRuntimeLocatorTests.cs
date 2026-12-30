using AwesomeAssertions;
using Kora.Windows.Dependencies;
using Kora.Windows.IntegrationTests.Storage;
using Kora.Windows.Skills.RuntimeSetup;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests.Dependencies;

public sealed class CopilotRuntimeLocatorTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Missing_runtime_reports_install_guidance_and_resolves_nothing()
    {
        using var paths = new OwnedStorageFixture();
        using var locator = Create(paths, [@"Q:\absent\GitHubCopilotCLI\copilot.exe", @"Q:\absent\WinGet\copilot.exe"]);
        var status = locator.Observe();
        status.State.Should().Be(CopilotRuntimeState.NotInstalled);
        status.Message.Should().Contain("Install GitHub Copilot CLI");
        status.UpdatablePath.Should().BeNull();
        (await locator.ResolveAsync(Token)).Should().BeNull();
    }

    [Theory]
    [InlineData("1.0.128", CopilotRuntimeState.Unsupported)]
    [InlineData("2.0.0", CopilotRuntimeState.Unsupported)]
    [InlineData(null, CopilotRuntimeState.Unsupported)]
    [InlineData("1.0.129", CopilotRuntimeState.Ready)]
    [InlineData("1.0.130-1", CopilotRuntimeState.Ready)]
    public async Task Only_a_1x_runtime_at_least_the_pinned_version_is_admitted(string? version, CopilotRuntimeState expected)
    {
        using var paths = new OwnedStorageFixture();
        var executable = await Executable(paths);
        using var locator = Create(paths, [executable], version: version);
        var status = locator.Observe();
        status.State.Should().Be(expected);
        if (version is "1.0.128")
        {
            status.Message.Should().Contain("too old").And.Contain("Update GitHub Copilot CLI");
            status.UpdatablePath.Should().Be(executable, "only a verified older 1.x CLI is offered its own update");
        }
        else
        {
            status.UpdatablePath.Should().BeNull();
            if (expected == CopilotRuntimeState.Unsupported) { status.Message.Should().Contain("isn't supported").And.Contain("winget install GitHub.Copilot"); }
        }
        ((await locator.ResolveAsync(Token)) is not null).Should().Be(expected == CopilotRuntimeState.Ready);
    }

    [Fact]
    public async Task A_verified_older_portable_CLI_reports_the_update_without_granting_execution_or_creating_runtime_storage()
    {
        using var paths = new OwnedStorageFixture();
        var executable = await Executable(paths);
        var before = Directory.GetFileSystemEntries(paths.LocalRoot, "*", SearchOption.AllDirectories);
        using var locator = Create(paths, [@"Q:\absent\GitHubCopilotCLI\copilot.exe", executable], version: "1.0.121");
        var inspection = locator.Inspect();
        inspection.State.Should().Be(CopilotRuntimeState.Unsupported);
        inspection.UpdatablePath.Should().Be(executable);
        var status = CopilotCliSetupService.Describe(locator.Observe());
        status.Readiness.Should().Be(Kora.Core.Dependencies.DependencyReadiness.Incompatible);
        status.Detail.Should().Contain("1.0.121").And.Contain("1.0.129").And.Contain("Settings > Models")
            .And.Contain("Update GitHub Copilot CLI").And.NotContain(executable);
        (await locator.ResolveAsync(Token)).Should().BeNull();
        Directory.GetFileSystemEntries(paths.LocalRoot, "*", SearchOption.AllDirectories).Should().BeEquivalentTo(before);
        await File.WriteAllTextAsync(executable, "not held for execution", Token);
    }

    [Fact]
    public async Task Verified_runtime_is_held_read_only_with_private_paths_and_a_stable_approval_until_expiry()
    {
        using var paths = new OwnedStorageFixture();
        var executable = await Executable(paths);
        var clock = new CopilotAccountBrokerTests.FixedTime { Now = DateTimeOffset.UnixEpoch };
        using var locator = Create(paths, [@"Q:\absent\copilot.exe", executable], clock);
        var approval = (await locator.ResolveAsync(Token))!;
        approval.ExecutablePath.Should().Be(executable);
        Directory.Exists(approval.WorkingDirectory).Should().BeTrue();
        approval.WorkingDirectory.Should().NotStartWith(Path.GetDirectoryName(executable)!);
        approval.Environment["TEMP"].Should().Be(approval.WorkingDirectory);
        (await locator.ResolveAsync(Token)).Should().BeSameAs(approval);
        Action write = () => File.OpenWrite(executable).Dispose();
        write.Should().Throw<IOException>("the verified runtime is held against replacement while admitted");
        clock.Now = clock.Now.AddDays(1);
        var renewed = await locator.ResolveAsync(Token);
        renewed.Should().NotBeNull().And.NotBeSameAs(approval);
        locator.Dispose();
        (await locator.ResolveAsync(Token)).Should().BeNull();
    }

    [Fact]
    public async Task InstallerInspectionChecksIdentityWithoutCreatingStorageOrHoldingTheExecutable()
    {
        using var paths = new OwnedStorageFixture();
        var executable = await Executable(paths);
        var before = Directory.GetFileSystemEntries(paths.LocalRoot, "*", SearchOption.AllDirectories);
        using var locator = Create(paths, [executable]);
        locator.Inspect().State.Should().Be(CopilotRuntimeState.Ready);
        Directory.GetFileSystemEntries(paths.LocalRoot, "*", SearchOption.AllDirectories).Should().BeEquivalentTo(before);
        await File.WriteAllTextAsync(executable, "changed-after-inspection", Token);
        var approval = await locator.ResolveAsync(Token);
        approval.Should().NotBeNull("inspection is not an approval; actual setup/use still prepares one");
        Directory.Exists(approval!.WorkingDirectory).Should().BeTrue();
    }

    [Fact]
    public async Task Runtime_not_signed_by_GitHub_is_untrusted_and_never_resolved()
    {
        using var paths = new OwnedStorageFixture();
        var executable = await Executable(paths);
        using var locator = Create(paths, [executable], verify: _ => throw new InvalidDataException("Synthetic unsigned runtime."));
        var status = locator.Observe();
        status.State.Should().Be(CopilotRuntimeState.Untrusted);
        status.Message.Should().Contain(executable).And.Contain("GitHub, Inc.");
        status.UpdatablePath.Should().BeNull("an unverified binary is never run, even to update it");
        (await locator.ResolveAsync(Token)).Should().BeNull();
    }

    [Fact]
    public void Real_authenticode_check_rejects_a_binary_from_another_publisher()
    {
        var microsoftSigned = typeof(object).Assembly.Location;
        Action verify = () => WindowsBundledRuntimeSignature.VerifyPublisher(microsoftSigned, "GitHub, Inc.");
        verify.Should().Throw<InvalidDataException>();
    }

    private static CopilotRuntimeLocator Create(OwnedStorageFixture paths, IReadOnlyList<string> candidates, TimeProvider? time = null,
        Action<string>? verify = null, string? version = "1.0.129") =>
        new(paths, time ?? TimeProvider.System, NullLogger<CopilotRuntimeLocator>.Instance, () => candidates,
            verify ?? (_ => { }), _ => version);

    private static async Task<string> Executable(OwnedStorageFixture paths)
    {
        var directory = Path.Combine(paths.LocalRoot, "Installed", "GitHubCopilotCLI");
        Directory.CreateDirectory(directory);
        var executable = Path.Combine(directory, "copilot.exe");
        await File.WriteAllTextAsync(executable, "synthetic-runtime-never-executed", Token);
        return executable;
    }
}

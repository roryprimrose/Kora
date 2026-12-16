using System.Security.Principal;

using AwesomeAssertions;

using Kora.Windows.Coordination;

namespace Kora.Windows.IntegrationTests.Coordination;

public sealed class OwnerContinuityTests
{
#if DEBUG
    [Fact]
    public void Departed_owner_with_external_work_opens_only_restricted_recovery_and_preserves_its_record()
    {
        if (!OperatingSystem.IsWindows()) { Assert.Skip("Requires Windows native APIs."); }
        using var identity = WindowsIdentity.GetCurrent();
        var path = Path.Combine(AppContext.BaseDirectory, $"Kora.test-recovery-{Guid.NewGuid():N}");
        try
        {
            using (var file = CoordinationNative.CreateUserContinuityFile(path, identity.User!.Value))
            { file.WriteByte(1); }
            var current = DebugOwnerRecovery.CurrentOwner();
            var previous = new DebugOwnerRecovery(path, identity.User.Value,
                current with { CreationTime = current.CreationTime - 1 });
            previous.Begin();
            using var work = previous.BeginWork();
            previous.End(false);
            var record = File.ReadAllBytes(path + ".debug-recovery");
            using var recovery = new OwnerContinuity(identity.User.Value, path);
            recovery.Begin();
            recovery.RequiresRecovery.Should().BeTrue();
            var launchExternalWork = recovery.DebugRecovery.BeginWork;
            launchExternalWork.Should().Throw<InvalidOperationException>();
            recovery.End(true);
            File.ReadAllBytes(path).Should().Equal([1]);
            File.ReadAllBytes(path + ".debug-recovery").Should().Equal(record);
        }
        finally
        {
            File.Delete(path);
            File.Delete(path + ".debug-recovery");
        }
    }
#endif

    [Fact]
    public void Legacy_owner_opens_exclusive_recovery_without_erasing_uncertainty_even_after_clean_exit()
    {
        if (!OperatingSystem.IsWindows()) { Assert.Skip("Requires Windows native APIs."); }
        using var identity = WindowsIdentity.GetCurrent();
        var path = Path.Combine(AppContext.BaseDirectory, $"Kora.test-recovery-{Guid.NewGuid():N}");
        try
        {
            using (var file = CoordinationNative.CreateUserContinuityFile(path, identity.User!.Value))
            {
                file.WriteByte(1);
                file.Flush(true);
            }
            using (var recovered = new OwnerContinuity(identity.User.Value, path))
            {
                recovered.Begin();
                recovered.RequiresRecovery.Should().BeTrue();
                using var competing = new OwnerContinuity(identity.User.Value, path);
                var enter = competing.Begin;
                enter.Should().Throw<IOException>();
                recovered.End(true);
            }
            File.ReadAllBytes(path).Should().Equal([1]);
            using var next = new OwnerContinuity(identity.User.Value, path);
            next.Begin();
            next.RequiresRecovery.Should().BeTrue();
            next.End(false);
            File.ReadAllBytes(path).Should().Equal([1]);
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void Malformed_or_maintenance_marker_does_not_open_recovery(int value)
    {
        if (!OperatingSystem.IsWindows()) { Assert.Skip("Requires Windows native APIs."); }
        using var identity = WindowsIdentity.GetCurrent();
        var path = Path.Combine(AppContext.BaseDirectory, $"Kora.test-recovery-{Guid.NewGuid():N}");
        try
        {
            using (var file = CoordinationNative.CreateUserContinuityFile(path, identity.User!.Value))
            { file.WriteByte((byte)value); }
            using var recovery = new OwnerContinuity(identity.User.Value, path);
            var enter = recovery.Begin;
            enter.Should().Throw<InvalidDataException>();
            recovery.RequiresRecovery.Should().BeFalse();
            File.ReadAllBytes(path).Should().Equal([(byte)value]);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Fresh_profile_creates_continuity_and_only_clean_exit_releases_ownership()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("Requires Windows native APIs.");
        }

        using var identity = WindowsIdentity.GetCurrent();
        var directory = Path.Combine(Path.GetTempPath(), $"Kora.test-continuity-{Guid.NewGuid():N}");
        var path = Path.Combine(directory, "Coordination", "unclean-owner");
        try
        {
            Directory.Exists(directory).Should().BeFalse();
            using var continuity = new OwnerContinuity(identity.User!.Value, path);
            continuity.HasUncleanOwner.Should().BeFalse();
            continuity.Begin();
            File.Exists(path).Should().BeTrue();
            continuity.HasUncleanOwner.Should().BeTrue();
            using var next = new OwnerContinuity(identity.User.Value, path);
            var begin = next.Begin;
#if DEBUG
            begin.Should().Throw<InvalidOperationException>().WithMessage("*no verified clean exit*");
#else
            begin.Should().Throw<IOException>();
#endif
            File.Exists(path).Should().BeTrue();
            continuity.End(true);
            File.Exists(path).Should().BeFalse();
            next.HasUncleanOwner.Should().BeFalse();
            next.Begin();
            next.End(true);
            Directory.GetFiles(Path.GetDirectoryName(path)!).Should().BeEmpty();
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Only_verified_clean_disposal_clears_the_non_sensitive_bit(bool clean)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var identity = WindowsIdentity.GetCurrent();
        var path = Path.Combine(AppContext.BaseDirectory, $"Kora.test-continuity-{Guid.NewGuid():N}");
        try
        {
            using var continuity = new OwnerContinuity(identity.User!.Value, path);
            continuity.Begin();
            continuity.HasUncleanOwner.Should().BeTrue();
            continuity.End(clean);
            File.Exists(path).Should().Be(!clean);
            if (!clean)
            {
                File.ReadAllBytes(path).Should().Equal([1]);
                using var next = new OwnerContinuity(identity.User.Value, path);
#if DEBUG
                var action = next.Begin;
                action.Should().Throw<InvalidOperationException>().WithMessage("*no verified clean exit*");
#else
                next.Begin();
                next.RequiresRecovery.Should().BeTrue();
                next.End(true);
                File.ReadAllBytes(path).Should().Equal([1]);
#endif
            }

        }
        finally
        {
            File.Delete(path);
        }
    }
}

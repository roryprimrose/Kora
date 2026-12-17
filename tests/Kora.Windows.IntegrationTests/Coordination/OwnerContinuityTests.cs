using System.Security.Principal;

using AwesomeAssertions;

using Kora.Windows.Coordination;

namespace Kora.Windows.IntegrationTests.Coordination;

public sealed class OwnerContinuityTests
{
#if DEBUG
    [Fact]
    public void Departed_owner_with_external_work_recovers_automatically_and_records_it_as_unverified()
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
            using var recovery = new OwnerContinuity(identity.User.Value, path);
            recovery.Begin();
            recovery.PreviousOwner.Should().Be(PreviousOwnerRecovery.ExternalWorkUnverified);
            using (var lease = recovery.DebugRecovery.BeginWork()) { lease.Complete(); }
            recovery.End(true);
            File.Exists(path).Should().BeFalse();
            File.Exists(path + ".debug-recovery").Should().BeFalse();
        }
        finally
        {
            File.Delete(path);
            File.Delete(path + ".debug-recovery");
        }
    }

    [Fact]
    public void Departed_idle_owner_recovers_as_stopped()
    {
        if (!OperatingSystem.IsWindows()) { Assert.Skip("Requires Windows native APIs."); }
        using var identity = WindowsIdentity.GetCurrent();
        var path = Path.Combine(AppContext.BaseDirectory, $"Kora.test-recovery-{Guid.NewGuid():N}");
        try
        {
            using (var file = CoordinationNative.CreateUserContinuityFile(path, identity.User!.Value))
            { file.WriteByte(1); }
            var current = DebugOwnerRecovery.CurrentOwner();
            new DebugOwnerRecovery(path, identity.User.Value, current with { CreationTime = current.CreationTime - 1 })
                .Begin();
            using var recovery = new OwnerContinuity(identity.User.Value, path);
            recovery.Begin();
            recovery.PreviousOwner.Should().Be(PreviousOwnerRecovery.ExternalWorkStopped);
            recovery.End(true);
            File.Exists(path).Should().BeFalse();
        }
        finally
        {
            File.Delete(path);
            File.Delete(path + ".debug-recovery");
        }
    }
#endif

    [Fact]
    public void Interrupted_owner_without_a_record_recovers_automatically_and_a_clean_exit_clears_it()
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
                recovered.PreviousOwner.Should().Be(PreviousOwnerRecovery.ExternalWorkUnverified);
                using var competing = new OwnerContinuity(identity.User.Value, path);
                var enter = competing.Begin;
                enter.Should().Throw<Exception>().Which.Should().Match<Exception>(
                    exception => exception is IOException || exception is InvalidOperationException);
                recovered.End(true);
            }
            File.Exists(path).Should().BeFalse();
            using var next = new OwnerContinuity(identity.User.Value, path);
            next.Begin();
            next.PreviousOwner.Should().Be(PreviousOwnerRecovery.None);
            next.End(true);
            File.Exists(path).Should().BeFalse();
        }
        finally
        {
            File.Delete(path);
            File.Delete(path + ".debug-recovery");
        }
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
            recovery.PreviousOwner.Should().Be(PreviousOwnerRecovery.None);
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
                // The record names this still-running process, so it is never treated as departed.
                var action = next.Begin;
                action.Should().Throw<InvalidOperationException>().WithMessage("*no verified clean exit*");
#else
                next.Begin();
                next.PreviousOwner.Should().Be(PreviousOwnerRecovery.ExternalWorkUnverified);
                next.End(true);
                File.Exists(path).Should().BeFalse();
#endif
            }

        }
        finally
        {
            File.Delete(path);
        }
    }
}

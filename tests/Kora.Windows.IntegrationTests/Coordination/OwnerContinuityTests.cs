using System.Security.Principal;

using AwesomeAssertions;

using Kora.Windows.Coordination;

namespace Kora.Windows.IntegrationTests.Coordination;

public sealed class OwnerContinuityTests
{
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
            begin.Should().Throw<InvalidOperationException>().WithMessage("*no verified clean exit*");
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
                var action = next.Begin;
                action.Should().Throw<InvalidOperationException>()
                    .WithMessage("*no verified clean exit*");
            }
        }
        finally
        {
            File.Delete(path);
        }
    }
}

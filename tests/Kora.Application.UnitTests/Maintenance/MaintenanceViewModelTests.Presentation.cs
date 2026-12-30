using AwesomeAssertions;
using Kora.Application.Maintenance;
using Kora.Application.Presentation;
using Kora.Core.Maintenance;

namespace Kora.Application.UnitTests.Maintenance;

public sealed partial class MaintenanceViewModelTests
{
    [Fact]
    public async Task Next_check_text_explains_off_ready_and_scheduled_states_without_checking()
    {
        using var f = new Fixture();
        var changed = new List<string?>();
        f.State.PropertyChanged += (_, args) => changed.Add(args.PropertyName);

        f.State.Status.Should().Be("Kora hasn't checked for updates yet.");
        f.State.NextCheck.Should().BeNull();
        f.State.NextCheckText.Should().Contain("Update checks are off")
            .And.Contain("Check for updates on GitHub at startup and regularly");

        f.State.NetworkEnabled = true;
        f.State.NextCheckText.Should().Be("You can check for updates now.");
        f.Client.Calls.Should().Be(0);

        await f.State.CheckAsync();
        f.Client.Calls.Should().Be(1);
        f.State.NextCheckText.Should().Be("Next automatic check: " + LocalTimeDisplay.Format(f.State.NextCheck!.Value)
            + ". You can't check sooner.");
        changed.Should().Contain(nameof(MaintenanceViewModel.NextCheckText));

        f.State.NetworkEnabled = false;
        f.State.NextCheckText.Should().Contain("Update checks are off");
    }

    [Fact]
    public async Task Next_check_text_never_offers_a_check_while_one_is_blocked_running_or_saving()
    {
        var preferences = new Preferences();
        using var f = new Fixture(preferences);
        f.State.NetworkEnabled = true;
        f.State.NextCheckText.Should().Be("You can check for updates now.");

        string? whileSaving = null;
        preferences.OnSave = () => whileSaving = f.State.NextCheckText;
        await f.State.SavePreferencesAsync();
        whileSaving.Should().Be("Update checks wait until your update settings finish saving.");
        preferences.OnSave = null;

        f.Admitted = false;
        f.State.NextCheckText.Should().StartWith("Update checks are on hold during a protected call")
            .And.NotContain("check for updates now");
        await f.State.CheckAsync();
        f.Client.Calls.Should().Be(0, "the blocked text matches the gate that refuses the check");
        f.Admitted = true;

        var response = new TaskCompletionSource<ReleaseCheck>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Client.Pending = response.Task;
        var check = f.State.CheckAsync();
        f.State.NextCheckText.Should().Be("Checking for updates now.");
        response.SetResult(f.Client.Success(f.Time.Now));
        await check;
        f.Client.Pending = null;
        var earliest = LocalTimeDisplay.Format(f.State.NextCheck!.Value);
        f.State.NextCheckText.Should().Be("Next automatic check: " + earliest + ". You can't check sooner.");

        f.State.PrivacyClosed();
        f.State.NextCheckText.Should().Be("Next automatic check: " + LocalTimeDisplay.Format(f.State.NextCheck!.Value)
            + ". You can't check sooner.", "saved checks are rescheduled after privacy closes");
        f.Client.Calls.Should().Be(1, "reading the text never starts a check");

        using var unsaved = new Fixture();
        unsaved.State.NetworkEnabled = true;
        await unsaved.State.CheckAsync();
        unsaved.State.PrivacyClosed();
        unsaved.State.NextCheckText.Should().Be("Automatic checks are paused because privacy or a call held one back. "
            + "The earliest you can check is " + LocalTimeDisplay.Format(unsaved.State.NextCheck!.Value) + ".");
        unsaved.Client.Calls.Should().Be(1);
    }

    [Fact]
    public async Task Next_check_text_never_offers_a_check_after_the_maintenance_view_is_disposed()
    {
        using var f = new Fixture();
        f.State.NetworkEnabled = true;
        f.State.NextCheckText.Should().Be("You can check for updates now.");

        f.State.Dispose();

        f.State.NextCheckText.Should().StartWith("Update checks are on hold")
            .And.NotContain("check for updates now");
        await f.State.CheckAsync();
        f.Client.Calls.Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Saved_check_setting_shows_plain_status_without_starting_a_check(bool enabled)
    {
        using var f = new Fixture(new Preferences { Settings = new(enabled, false, 6) },
            bindGate: false, initializeConfiguredChecks: false);

        f.State.Status.Should().StartWith("Kora hasn't checked for updates yet.");
        if (enabled) { f.State.Status.Should().Contain("once it has finished starting"); }
        else { f.State.Status.Should().Be("Kora hasn't checked for updates yet."); }
        f.Client.Calls.Should().Be(0);
        f.Audit.Events.Should().BeEmpty();
    }

    [Fact]
    public async Task Version_check_is_offered_only_for_an_entered_version_and_latest_check_stays_separate()
    {
        using var f = new Fixture();
        var changed = new List<string?>();
        f.State.PropertyChanged += (_, args) => changed.Add(args.PropertyName);
        f.State.CanCheckRequestedVersion.Should().BeFalse();
        f.State.RequestedVersionText = "  ";
        f.State.CanCheckRequestedVersion.Should().BeFalse();
        f.State.RequestedVersionText = "1.2.3";
        f.State.CanCheckRequestedVersion.Should().BeTrue();
        changed.Should().Contain(nameof(MaintenanceViewModel.CanCheckRequestedVersion));

        f.State.NetworkEnabled = true;
        await f.State.CheckSelectedVersionCommand.ExecuteAsync();
        f.Client.Calls.Should().Be(1);
        f.State.Availability.Should().Be(ReleaseAvailability.Available);

        f.Time.Now = f.State.NextCheck!.Value;
        await f.State.CheckCommand.ExecuteAsync();
        f.Client.Calls.Should().Be(2);
        f.Opener.Versions.Should().BeEmpty();
        f.State.UpgradeDisclosure.Should().Contain("unsigned").And.Contain("not an independent publisher")
            .And.Contain("Checking never installs automatically").And.Contain(".NET 11 Desktop Runtime")
            .And.Contain("non-production proof of concept")            .And.Contain("can't confirm whether it was approved for protected deployment")
                        .And.Contain("can't tell how your current copy of Kora was installed");
        f.State.UpgradeDisclosure.IndexOf("proof of concept", StringComparison.Ordinal)
            .Should().BeLessThan(f.State.UpgradeDisclosure.IndexOf("Approval downloads", StringComparison.Ordinal));
    }
}

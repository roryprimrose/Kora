using AwesomeAssertions;

using Kora.Core.Auditing;
using Kora.Core.Configuration;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Fact]
    public async Task Unconfirmed_startup_limits_are_not_presented_as_saved_or_unchecked()
    {
        var fixture = new Fixture(enableSessionRetention: true, enableDiagnosticRetention: true,
            prepareSessionRetention: (configuration, preferences) =>
            {
                preferences.Failure = new InvalidDataException("Private settings error");
                configuration.Invoking(value => value.Observe()).Should().Throw<InvalidDataException>();
            });
        await using var admission = fixture.DiagnosticAdmission;
        fixture.ViewModel.SessionRetentionStatus.Should().Contain("unavailable").And.Contain("defaults")
            .And.Contain("Refresh").And.NotContain("haven't been checked").And.NotContain("Private settings error");
        fixture.ViewModel.SavedSessionArchiveDays.Should().BeNull();
        fixture.ViewModel.SavedSessionDeleteDays.Should().BeNull();
        fixture.ViewModel.Dispose();
    }

    [Fact]
    public async Task Settings_use_confirmed_startup_limits_without_reloading_saving_or_previewing()
    {
        var fixture = new Fixture(enableSessionRetention: true, enableDiagnosticRetention: true,
            enableSessionRetentionPlanner: true, prepareSessionRetention: (configuration, preferences) =>
            {
                preferences.Value = new(7, 90);
                configuration.Observe();
                preferences.Failure = new IOException("Unexpected second read of startup limits.");
            });
        await using var admission = fixture.DiagnosticAdmission;
        var main = fixture.ViewModel;
        await main.InitializeAsync();
        main.BindDiagnosticRetentionNativeLifetime(static () => true);
        main.BindSessionRetentionNativeLifetime(static () => true);
        main.SelectedSessionArchiveDays.Should().Be(7);
        main.SelectedSessionDeleteDays.Should().Be(90);
        main.IsSessionRetentionDraftChanged.Should().BeFalse();
        main.SessionRetentionStatus.Should().Contain("Saved on this device").And.Contain("7").And.Contain("90");
        main.SessionRetentionPlanStatus.Should().BeEmpty();
        fixture.SessionRetentionPreferences.Value.Should().Be(new SessionRetentionSettings(7, 90));
        fixture.SessionPlanReader.Requests.Should().BeEmpty();
        await main.RefreshSessionRetentionCommand.ExecuteAsync();
        main.SavedSessionArchiveDays.Should().BeNull();
        main.SavedSessionDeleteDays.Should().BeNull();
        main.SessionRetentionStatus.Should().Contain("unavailable").And.Contain("Refresh").And.NotContain("Saved on this device");
        fixture.SessionRetentionPreferences.Failure = null;
        fixture.SessionRetentionPreferences.Value = new(5, 70);
        await main.RefreshSessionRetentionCommand.ExecuteAsync();
        main.SelectedSessionArchiveDays.Should().Be(5);
        main.SelectedSessionDeleteDays.Should().Be(70);
        main.SessionRetentionStatus.Should().Contain("Saved on this device");
        fixture.SessionPlanReader.Requests.Should().BeEmpty();
        main.Dispose();
    }

    [Fact]
    public async Task Native_session_preferences_save_refresh_reset_only_future_clock_settings()
    {
        var fixture = new Fixture(enableSessionRetention: true, enableDiagnosticRetention: true);
        await using var admission = fixture.DiagnosticAdmission;
        fixture.ViewModel.SessionRetentionChoices.Should().HaveCount(365);
        await fixture.ViewModel.InitializeAsync();
        fixture.ViewModel.SessionRetentionStatus.Should().Contain("default limits").And.Contain("Refresh");
        fixture.ViewModel.SavedSessionArchiveDays.Should().BeNull();
        fixture.ViewModel.SavedSessionDeleteDays.Should().BeNull();
        fixture.ViewModel.CanChangeSessionRetentionNative.Should().BeFalse();
        await fixture.ViewModel.SaveSessionRetentionCommand.ExecuteAsync();
        fixture.ViewModel.SessionRetentionStatus.Should().Contain("active, unlocked Kora window");
        fixture.ViewModel.BindSessionRetentionNativeLifetime(static () => true);
        fixture.ViewModel.CanChangeSessionRetentionNative.Should().BeFalse();
        fixture.ViewModel.BindDiagnosticRetentionNativeLifetime(static () => true);
        fixture.ViewModel.CanChangeSessionRetentionNative.Should().BeTrue();
        await fixture.ViewModel.RefreshSessionRetentionCommand.ExecuteAsync();
        fixture.ViewModel.SessionRetentionStatus.Should().Contain("Using the defaults").And.NotContain("Refresh");
        fixture.ViewModel.SelectedSessionArchiveDays.Should().Be(1);
        fixture.ViewModel.SelectedSessionDeleteDays.Should().Be(30);
        fixture.ViewModel.SavedSessionArchiveDays.Should().Be(1);
        fixture.ViewModel.SavedSessionDeleteDays.Should().Be(30);
        fixture.ViewModel.IsSessionRetentionDraftChanged.Should().BeFalse();
        fixture.ViewModel.SelectedSessionArchiveDays = 2;
        fixture.ViewModel.SelectedSessionDeleteDays = 60;
        fixture.ViewModel.IsSessionRetentionDraftChanged.Should().BeTrue();
        fixture.ViewModel.SavedSessionArchiveDays.Should().Be(1);
        fixture.ViewModel.SavedSessionDeleteDays.Should().Be(30);
        await fixture.ViewModel.SaveSessionRetentionCommand.ExecuteAsync();
        fixture.SessionRetentionPreferences.Value.Should().Be(new SessionRetentionSettings(2, 60));
        fixture.ViewModel.SavedSessionArchiveDays.Should().Be(2);
        fixture.ViewModel.SavedSessionDeleteDays.Should().Be(60);
        fixture.ViewModel.IsSessionRetentionDraftChanged.Should().BeFalse();
        fixture.ViewModel.SessionRetentionStatus.Should().Contain("Existing dates are not changed immediately");
        await fixture.ViewModel.ResetSessionRetentionCommand.ExecuteAsync();
        fixture.SessionRetentionPreferences.Value.Should().BeNull();
        fixture.ViewModel.SelectedSessionArchiveDays.Should().Be(1);
        fixture.ViewModel.SelectedSessionDeleteDays.Should().Be(30);
        fixture.ViewModel.SavedSessionArchiveDays.Should().Be(1);
        fixture.ViewModel.SavedSessionDeleteDays.Should().Be(30);
        fixture.ViewModel.IsSessionRetentionDraftChanged.Should().BeFalse();
        fixture.DiagnosticPreferences.Value.Should().BeNull();

        fixture.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("invalid")]
    [InlineData("io")]
    [InlineData("access")]
    [InlineData("state")]
    [InlineData("range")]
    [InlineData("revoked")]
    public async Task Invalid_unconfirmed_or_revoked_native_changes_are_explicit_not_success(string failure)
    {
        var fixture = new Fixture(enableSessionRetention: true, enableDiagnosticRetention: true);
        await using var admission = fixture.DiagnosticAdmission;
        await fixture.ViewModel.InitializeAsync();
        fixture.ViewModel.BindDiagnosticRetentionNativeLifetime(static () => true);
        fixture.ViewModel.BindSessionRetentionNativeLifetime(static () => true);
        fixture.SessionRetentionPreferences.Failure = failure switch
        {
            "invalid" => new InvalidDataException("invalid preference"),
            "io" => new IOException("write failed"),
            "access" => new UnauthorizedAccessException("access failed"),
            "state" => new InvalidOperationException("unconfirmed"),
            _ => null,
        };
        if (failure is "range") { fixture.ViewModel.SelectedSessionDeleteDays = 1; }
        if (failure is "revoked")
        {
            fixture.Audit.BeforeWrite = audit =>
            {
                if (string.Equals(audit.ActionId, "configuration.session-retention", StringComparison.Ordinal)
                    && audit.Outcome == SecurityAuditOutcome.Requested)
                {
                    fixture.ViewModel.BindSessionRetentionNativeLifetime(static () => false);
                }
            };
        }
        await fixture.ViewModel.SaveSessionRetentionCommand.ExecuteAsync();
        fixture.SessionRetentionPreferences.Value.Should().BeNull();
        fixture.ViewModel.SessionRetentionStatus.Should().Contain(failure is "revoked" ? "not allowed" : "unconfirmed")
            .And.Contain(failure is "range" ? "Deletion must be later" : "Refresh");
        fixture.ViewModel.Dispose();
    }

    private sealed class FakeSessionRetentionPreferences : ISessionRetentionPreferences
    {
        internal SessionRetentionSettings? Value { get; set; }
        internal Exception? Failure { get; set; }
        public SessionRetentionSettings? Load() => Failure is { } failure ? throw failure : Value;
        public SessionRetentionSettings? ReadBack() => Load();
        public void BeginWrite() { }
        public void ConfirmWrite() { }
        public void Save(SessionRetentionSettings settings) => Value = settings;
        public void Reset() => Value = null;
    }
}

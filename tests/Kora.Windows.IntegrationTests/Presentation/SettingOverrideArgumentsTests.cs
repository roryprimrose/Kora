using System.Globalization;
using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Core.Auditing;
using Kora.Core.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests.Presentation;

public sealed class SettingOverrideArgumentsTests
{
    [Fact]
    public void OrdinaryArgumentsRetainTheirOrderAndManualStartupMeaning()
    {
        var args = SettingOverrideArguments.Parse([
            "--manual-startup", "--ordinary-avalonia-option", "--future-option=value", "--provider.config=file"]);
        args.RemainingArguments.Should().Equal(
            "--manual-startup", "--ordinary-avalonia-option", "--future-option=value", "--provider.config=file");
        ManualStartupPresentationController.AppliesToLaunch(args.RemainingArguments).Should().BeFalse();
        ManualStartupPresentationController.AppliesToLaunch(
            SettingOverrideArguments.Parse(["--manual-startup"]).RemainingArguments).Should().BeTrue();
    }

    [Fact]
    public void EndOfOptionsPreservesSubsequentSettingShapedOperands()
    {
        var args = SettingOverrideArguments.Parse(["--", "--settings.appearance.theme-and-reading.theme=dark", "--settings.appearance.response-window.always-show=true"]);
        args.RemainingArguments.Should().Equal("--", "--settings.appearance.theme-and-reading.theme=dark", "--settings.appearance.response-window.always-show=true");
    }

#if DEBUG
    [Theory]
    [InlineData("never", EscapeHidesKoraMode.Never)]
    [InlineData("chat-window", EscapeHidesKoraMode.ChatWindow)]
    [InlineData("workbench", EscapeHidesKoraMode.Workbench)]
    [InlineData("both", EscapeHidesKoraMode.Both)]
    public async Task EscapeChoicePersistsWithoutReplacingOtherWindowFields(string value, EscapeHidesKoraMode mode)
    {
        var store = new Store();
        var saved = Preferences(store);
        var original = new ResponseWindowSettings(true, ResponseWindowTopmostMode.ExpandedOnly, new(30, 40));
        saved.SaveResponseWindowSettings(original);
        await SaveAsync(store, "--settings.appearance.response-window.escape-hides=" + value);
        Preferences(store).LoadResponseWindowSettings().Should().Be(original with { EscapeHides = mode });
    }

    [Fact]
    public async Task NormalAndManualLaunchesSaveOnlySuppliedSettingsAndDoNotPinThem()
    {
        var store = new Store();
        var saved = Preferences(store);
        var original = new ResponseWindowSettings(false, ResponseWindowTopmostMode.Never, new(10, 20));
        saved.SaveResponseWindowSettings(original);
        saved.SaveThemeMode(ApplicationThemeMode.Light);
        store.Writes = 0;
        await SaveAsync(store,
            "--settings.appearance.response-window.always-show=true",
            "--manual-startup",
            "--settings.appearance.theme-and-reading.theme=dark",
            "--settings.appearance.response-window.response-timeout=60");
        store.Writes.Should().Be(3);
        Preferences(store).LoadResponseWindowSettings().Should().Be(original with { AlwaysShow = true });
        Preferences(store).LoadThemeMode().Should().Be(ApplicationThemeMode.Dark);
        Preferences(store).LoadResponseTimeoutSeconds().Should().Be(60);

        await SaveAsync(store, "--settings.appearance.response-window.always-show=false");
        saved.LoadResponseWindowSettings().Should().Be(original);
        saved.SaveThemeMode(ApplicationThemeMode.Light);
        Preferences(store).LoadThemeMode().Should().Be(ApplicationThemeMode.Light);
        saved.ResetRegisteredOption(AppearanceOption.Theme);
        Preferences(store).LoadThemeMode().Should().BeNull();
        Preferences(store).LoadResponseTimeoutSeconds().Should().Be(60);
    }

    [Fact]
    public async Task MultipleWindowFieldsCommitAsOneAuditedWrite()
    {
        var store = new Store();
        await SaveAsync(store,
            "--settings.appearance.response-window.always-show=true",
            "--settings.appearance.response-window.topmost=always",
            "--settings.appearance.response-window.escape-hides=both");
        Preferences(store).LoadResponseWindowSettings().Should().Be(new ResponseWindowSettings(true,
            ResponseWindowTopmostMode.Always, null) { EscapeHides = EscapeHidesKoraMode.Both });
        store.Writes.Should().Be(1);
        store.Outcomes.Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded);
    }

    [Theory]
    [InlineData("settings.appearance.theme-and-reading.theme=dark", AppearanceOption.Theme)]
    [InlineData("settings.appearance.theme-and-reading.reader-text-scale=125", AppearanceOption.ReaderTextScale)]
    [InlineData("settings.appearance.theme-and-reading.reduced-motion=true", AppearanceOption.ReducedMotion)]
    [InlineData("settings.appearance.presence.show=false", AppearanceOption.PresenceDisplay)]
    [InlineData("settings.appearance.presence.presence-timeout=60", AppearanceOption.PresenceTimeout)]
    [InlineData("settings.appearance.response-window.response-timeout=1", AppearanceOption.ResponseTimeout)]
    [InlineData("settings.appearance.presence.presence-size=300", AppearanceOption.PresenceSize)]
    [InlineData("settings.appearance.presence.dot-size=100", AppearanceOption.DotSize)]
    [InlineData("settings.appearance.presence.dot-density=100", AppearanceOption.DotDensity)]
    [InlineData("settings.appearance.presence.movement-speed=100", AppearanceOption.MovementSpeed)]
    [InlineData("settings.appearance.presence.speech-scaling=false", AppearanceOption.SpeechScaling)]
    [InlineData("settings.appearance.presence.speech-scale-amount=100", AppearanceOption.SpeechScaleAmount)]
    [InlineData("settings.appearance.presence.native-presence-renderer=false", AppearanceOption.NativePresenceRenderer)]
    [InlineData("settings.appearance.response-window.conversation-on-right=true", AppearanceOption.ConversationOnRight)]
    public async Task AppearanceSettingsRoundTripThroughFreshPreferences(string assignment, AppearanceOption option)
    {
        var store = new Store();
        await SaveAsync(store, "--" + assignment);
        var effective = Preferences(store);
        var value = option switch
        {
            AppearanceOption.Theme => effective.LoadThemeMode()!.Value.ToString().ToLowerInvariant(),
            AppearanceOption.ReaderTextScale => effective.LoadReaderTextScalePercent()!.Value.ToString(CultureInfo.InvariantCulture),
            AppearanceOption.ReducedMotion => effective.LoadReducedMotionEnabled().ToString()!.ToLowerInvariant(),
            AppearanceOption.PresenceDisplay => effective.LoadPresenceDisplayEnabled().ToString()!.ToLowerInvariant(),
            AppearanceOption.PresenceTimeout => effective.LoadPresenceTimeoutSeconds()!.Value.ToString(CultureInfo.InvariantCulture),
            AppearanceOption.ResponseTimeout => effective.LoadResponseTimeoutSeconds()!.Value.ToString(CultureInfo.InvariantCulture),
            AppearanceOption.PresenceSize => effective.LoadPresenceSizePixels()!.Value.ToString(CultureInfo.InvariantCulture),
            AppearanceOption.DotSize => effective.LoadPresenceDotSizePercent()!.Value.ToString(CultureInfo.InvariantCulture),
            AppearanceOption.DotDensity => effective.LoadPresenceDotDensityPercent()!.Value.ToString(CultureInfo.InvariantCulture),
            AppearanceOption.MovementSpeed => effective.LoadPresenceMovementSpeedPercent()!.Value.ToString(CultureInfo.InvariantCulture),
            AppearanceOption.SpeechScaling => effective.LoadPresenceSpeechScalingEnabled().ToString()!.ToLowerInvariant(),
            AppearanceOption.SpeechScaleAmount => effective.LoadPresenceSpeechScaleAmountPercent()!.Value.ToString(CultureInfo.InvariantCulture),
            AppearanceOption.NativePresenceRenderer => effective.LoadNativePresenceRendererEnabled().ToString()!.ToLowerInvariant(),
            AppearanceOption.ConversationOnRight => effective.LoadConversationOnRight().ToString()!.ToLowerInvariant(),
            _ => throw new ArgumentOutOfRangeException(nameof(option)),
        };
        value.Should().Be(assignment[(assignment.IndexOf('=') + 1)..]);
        store.Outcomes.Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded);
    }

    [Theory]
    [InlineData("appearance-theme.txt")]
    [InlineData("response-window.txt")]
    public async Task MalformedSavedStateStopsTheWholeBatchBeforeWriting(string file)
    {
        var store = new Store();
        store.Values[file] = "invalid";
        var save = () => SaveAsync(store, "--settings.appearance.theme-and-reading.theme=dark",
            "--settings.appearance.response-window.always-show=true");
        await save.Should().ThrowAsync<InvalidDataException>();
        store.Writes.Should().Be(0);
    }

    [Theory]
    [InlineData("--settings.appearance.theme-and-reading.theme")]
    [InlineData("--Settings.appearance.theme-and-reading.theme=dark")]
    [InlineData("--settings.appearance.theme-and-reading.theme=")]
    [InlineData("--appearance.unknown=true")]
    [InlineData("--response-window.unknown=true")]
    [InlineData("--settings.appearance.theme-and-reading.theme=123")]
    [InlineData("--settings.appearance.response-window.response-timeout=0")]
    [InlineData("--settings.appearance.response-window.response-timeout=61")]
    [InlineData("--settings.appearance.response-window.always-show=1")]
    [InlineData("--settings.appearance.response-window.topmost=invalid")]
    [InlineData("--settings.appearance.response-window.escape-hides=invalid")]
    [InlineData("--settings.appearance.response-window.escape-hides=both --settings.appearance.response-window.escape-hides=never")]
    [InlineData("--settings.appearance.theme-and-reading.theme=dark --settings.appearance.theme-and-reading.theme=light")]
    [InlineData("--settings.appearance.response-window.always-show=true --settings.appearance.response-window.always-show=false")]
    public void MalformedUnsupportedAndDuplicateOverridesAreRefused(string command) =>
        FluentActions.Invoking(() => SettingOverrideArguments.Parse(command.Split(' '))).Should().Throw<ArgumentException>();

    [Theory]
    [InlineData("--appearance.theme=dark")]
    [InlineData("--appearance.presence-display=false")]
    [InlineData("--response-window.always-show=true")]
    public void OldSettingIdsCannotApplyDebugOverrides(string command) =>
        FluentActions.Invoking(() => SettingOverrideArguments.Parse([command])).Should().Throw<ArgumentException>();

    [Fact]
    public async Task ReaderScaleCanBeEditedAfterStartupWithTheNormalCommitProtocol()
    {
        var store = new Store();
        await SaveAsync(store, "--settings.appearance.theme-and-reading.reader-text-scale=125");
        var saved = Preferences(store);
        saved.LoadReaderTextScalePercent().Should().Be(125);
        saved.BeginReaderTextScaleWrite();
        saved.SaveReaderTextScalePercent(150);
        saved.ReadBackReaderTextScalePercent().Should().Be(150);
        saved.ConfirmReaderTextScaleWrite();
        Preferences(store).LoadReaderTextScalePercent().Should().Be(150);
    }

    [Theory]
    [InlineData("--exit")]
    [InlineData("--recover-evidence-cutover")]
    [InlineData("--future-option=value")]
    [InlineData("--settings.appearance.response-window.always-show=invalid")]
    [InlineData("--settings.appearance.theme-and-reading.theme=light")]
    public async Task InvalidOrSpecialLaunchDoesNotWriteEarlierValues(string argument)
    {
        var store = new Store();
        var save = () => SaveAsync(store, "--settings.appearance.theme-and-reading.theme=dark", argument);
        await save.Should().ThrowAsync<ArgumentException>();
        store.Writes.Should().Be(0);
        store.Outcomes.Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MissingOrLostOwnershipPreventsWrites(bool loseAfterRequest)
    {
        var store = new Store { Eligible = loseAfterRequest, RevokeOnRequest = loseAfterRequest };
        var save = () => SaveAsync(store, "--settings.appearance.response-window.always-show=true");
        await save.Should().ThrowAsync<InvalidOperationException>();
        store.Writes.Should().Be(0);
        store.Outcomes.Should().NotContain(SecurityAuditOutcome.Succeeded);
    }

    [Theory]
    [InlineData("--settings.appearance.theme-and-reading.theme=dark")]
    [InlineData("--settings.appearance.response-window.always-show=true")]
    public async Task PersistenceFailureStopsStartupWithoutReportingSuccess(string argument)
    {
        var store = new Store { FailWrite = true };
        var save = () => SaveAsync(store, argument);
        await save.Should().ThrowAsync<Exception>();
        store.Outcomes.Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Failed);
        store.Values.Should().BeEmpty();
    }

    private static Task SaveAsync(Store store, params string[] arguments)
    {
        var args = SettingOverrideArguments.Parse(arguments);
        var preferences = Preferences(store);
        return args.SaveAsync(preferences, new(preferences, store, NullLogger<AppearanceConfigurationService>.Instance),
            new(store), () => store.Eligible);
    }

    private static LocalAppearancePreferences Preferences(Store store) =>
        new(store, NullLogger<LocalAppearancePreferences>.Instance);

    private sealed class Store : IPreferenceStore, ISecurityAuditLog
    {
        internal bool FailWrite { get; init; }
        internal bool Eligible { get; set; } = true;
        internal bool RevokeOnRequest { get; init; }
        internal List<SecurityAuditOutcome> Outcomes { get; } = [];
        public void Write(SecurityAuditEvent auditEvent)
        {
            Outcomes.Add(auditEvent.Outcome);
            if (RevokeOnRequest && auditEvent.Outcome == SecurityAuditOutcome.Requested) { Eligible = false; }
        }
        internal Dictionary<string, string> Values { get; } = new(StringComparer.Ordinal);
        internal int Writes { get; set; }
        public string? ReadText(string fileName) => Values.GetValueOrDefault(fileName);
        public string[]? ReadLines(string fileName) => ReadText(fileName)?.Split('\n');
        public void WriteText(string fileName, string contents)
        {
            if (FailWrite) { throw new IOException("Fixture save failed."); }
            Values[fileName] = contents;
            Writes++;
        }
        public void WriteLines(string fileName, IEnumerable<string> contents) => WriteText(fileName, string.Join('\n', contents));
        public void Delete(string fileName) { Values.Remove(fileName); Writes++; }
    }
#else
    [Theory]
    [InlineData("--settings.appearance.theme-and-reading.theme")]
    [InlineData("--settings.appearance.theme-and-reading.theme=dark")]
    [InlineData("--settings.appearance.response-window.always-show=true")]
    [InlineData("--settings.appearance.response-window.escape-hides=both")]
    [InlineData("--Settings.appearance.theme-and-reading.theme=dark")]
    public void ReleaseRefusesOverridesRatherThanSilentlyStarting(string command) =>
        FluentActions.Invoking(() => SettingOverrideArguments.Parse(command.Split(' ')))
            .Should().Throw<ArgumentException>().WithMessage("*only in Debug*");
#endif
}

using System.Globalization;
using AwesomeAssertions;
using Kora.Application.Configuration;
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
    public void EscapeOverrideIsVolatileAndCannotBeSavedOrReset(string value, EscapeHidesKoraMode mode)
    {
        var store = new Store();
        var saved = Preferences(store);
        var original = ResponseWindowSettings.Default with { EscapeHides = EscapeHidesKoraMode.Workbench };
        saved.SaveResponseWindowSettings(original);
        store.Writes = 0;
        var effective = SettingOverrideArguments.Parse(["--settings.appearance.response-window.escape-hides=" + value]).Apply(saved);
        effective.LoadResponseWindowSettings()!.EscapeHides.Should().Be(mode);
        store.Writes.Should().Be(0);
        effective.SaveResponseWindowSettings(effective.LoadResponseWindowSettings()! with { Position = new(30, 40) });
        saved.LoadResponseWindowSettings().Should().Be(original with { Position = new(30, 40) });
        effective.Invoking(x => x.SaveResponseWindowSettings(effective.LoadResponseWindowSettings()! with
        { EscapeHides = mode == EscapeHidesKoraMode.Never ? EscapeHidesKoraMode.Both : EscapeHidesKoraMode.Never }))
            .Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void OverridesAreEffectiveBeforeStartupWithoutWritesAndUnrelatedResponseEditsPreserveSavedFields()
    {
        var store = new Store();
        var saved = Preferences(store);
        var original = new ResponseWindowSettings(false, ResponseWindowTopmostMode.Never, new(10, 20));
        saved.SaveResponseWindowSettings(original);
        saved.SaveThemeMode(ApplicationThemeMode.Light);
        store.Writes = 0;
        var args = SettingOverrideArguments.Parse([
            "--settings.appearance.response-window.always-show=true",
            "--manual-startup",
            "--settings.appearance.theme-and-reading.theme=dark",
            "--settings.appearance.response-window.response-timeout=60"]);
        ManualStartupPresentationController.AppliesToLaunch(args.RemainingArguments).Should().BeTrue();
        var effective = args.Apply(saved);
        effective.LoadResponseWindowSettings().Should().Be(original with { AlwaysShow = true });
        effective.LoadThemeMode().Should().Be(ApplicationThemeMode.Dark);
        effective.LoadResponseTimeoutSeconds().Should().Be(60);
        store.Writes.Should().Be(0);

        effective.SaveResponseWindowSettings(effective.LoadResponseWindowSettings()! with
        { TopmostMode = ResponseWindowTopmostMode.ExpandedOnly, Position = new(30, 40) });
        Preferences(store).LoadResponseWindowSettings().Should().Be(original with
        { TopmostMode = ResponseWindowTopmostMode.ExpandedOnly, Position = new(30, 40) });
        Preferences(store).LoadThemeMode().Should().Be(ApplicationThemeMode.Light);
        Preferences(store).LoadResponseTimeoutSeconds().Should().BeNull();
        effective.LoadResponseWindowSettings()!.AlwaysShow.Should().BeTrue();
    }

    [Fact]
    public void MissingSavedResponsePreferencesAndBothOverridesNeverLeakThroughPositionSaves()
    {
        var store = new Store();
        var effective = SettingOverrideArguments.Parse([
            "--settings.appearance.response-window.always-show=true",
            "--settings.appearance.response-window.topmost=always"]).Apply(Preferences(store));
        effective.SaveResponseWindowSettings(effective.LoadResponseWindowSettings()! with { Position = new(50, 60) });
        Preferences(store).LoadResponseWindowSettings().Should().Be(ResponseWindowSettings.Default with { Position = new(50, 60) });
        var writes = store.Writes;
        effective.Invoking(x => x.SaveResponseWindowSettings(effective.LoadResponseWindowSettings()! with { AlwaysShow = false }))
            .Should().Throw<InvalidOperationException>();
        effective.Invoking(x => x.SaveResponseWindowSettings(effective.LoadResponseWindowSettings()! with { TopmostMode = ResponseWindowTopmostMode.Never }))
            .Should().Throw<InvalidOperationException>();
        store.Writes.Should().Be(writes);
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
    public void AppearanceOverridesUseExistingValidationAndRefuseResetWithoutPersistence(string assignment, AppearanceOption option)
    {
        var store = new Store();
        var effective = SettingOverrideArguments.Parse(["--" + assignment]).Apply(Preferences(store));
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
        effective.Invoking(x => x.ResetRegisteredOption(option)).Should().Throw<InvalidOperationException>();
        store.Writes.Should().Be(0);
    }

    [Theory]
    [InlineData("appearance-theme.txt", "settings.appearance.theme-and-reading.theme=dark")]
    [InlineData("response-window.txt", "settings.appearance.response-window.always-show=true")]
    public void OverridesDoNotConcealMalformedSavedState(string file, string assignment)
    {
        var store = new Store();
        store.Values[file] = "invalid";
        var effective = SettingOverrideArguments.Parse(["--" + assignment]).Apply(Preferences(store));
        Action read = string.Equals(file, "response-window.txt", StringComparison.Ordinal)
            ? () => effective.LoadResponseWindowSettings() : () => effective.LoadThemeMode();
        read.Should().Throw<InvalidDataException>();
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
    public void OverriddenAppearanceWritesAndReaderCommitStartAreRefusedButUnrelatedWritesRemainAvailable()
    {
        var store = new Store();
        var effective = SettingOverrideArguments.Parse([
            "--settings.appearance.theme-and-reading.theme=dark",
            "--settings.appearance.theme-and-reading.reader-text-scale=125"]).Apply(Preferences(store));
        effective.Invoking(x => x.SaveThemeMode(ApplicationThemeMode.Light)).Should().Throw<InvalidOperationException>();
        effective.Invoking(x => x.BeginReaderTextScaleWrite()).Should().Throw<InvalidOperationException>();
        effective.Invoking(x => x.SaveReaderTextScalePercent(150)).Should().Throw<InvalidOperationException>();
        store.Writes.Should().Be(0);
        effective.SavePresenceDisplayEnabled(false);
        Preferences(store).LoadPresenceDisplayEnabled().Should().BeFalse();
        Preferences(store).LoadThemeMode().Should().BeNull();
        Preferences(store).LoadReaderTextScalePercent().Should().BeNull();
    }

    [Fact]
    public void MultipleSettingsAndUnrelatedOptionsAreRoutedIndependently()
    {
        var args = SettingOverrideArguments.Parse([
            "--future-option=value", "--settings.appearance.theme-and-reading.theme=dark", "--future-mode", "value",
            "--settings.appearance.response-window.always-show=true", "--provider.config=file"]);
        args.RemainingArguments.Should().Equal("--future-option=value", "--future-mode", "value", "--provider.config=file");
        var store = new Store();
        var effective = args.Apply(Preferences(store));
        effective.LoadThemeMode().Should().Be(ApplicationThemeMode.Dark);
        effective.LoadResponseWindowSettings()!.AlwaysShow.Should().BeTrue();
        store.Writes.Should().Be(0);
    }

    private static LocalAppearancePreferences Preferences(Store store) =>
        new(store, NullLogger<LocalAppearancePreferences>.Instance);

    private sealed class Store : IPreferenceStore
    {
        internal Dictionary<string, string> Values { get; } = new(StringComparer.Ordinal);
        internal int Writes { get; set; }
        public string? ReadText(string fileName) => Values.GetValueOrDefault(fileName);
        public string[]? ReadLines(string fileName) => ReadText(fileName)?.Split('\n');
        public void WriteText(string fileName, string contents) { Values[fileName] = contents; Writes++; }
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

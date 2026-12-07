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
        var args = SettingOverrideArguments.Parse(["--", "--appearance.theme=dark", "--response-window.always-show=true"]);
        args.RemainingArguments.Should().Equal("--", "--appearance.theme=dark", "--response-window.always-show=true");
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
        var effective = SettingOverrideArguments.Parse(["--response-window.escape-hides=" + value]).Apply(saved);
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
            "--response-window.always-show=true",
            "--manual-startup",
            "--appearance.theme=dark",
            "--appearance.response-timeout=60"]);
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
            "--response-window.always-show=true",
            "--response-window.topmost=always"]).Apply(Preferences(store));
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
    [InlineData("appearance.theme=dark", AppearanceOption.Theme)]
    [InlineData("appearance.reader-text-scale=125", AppearanceOption.ReaderTextScale)]
    [InlineData("appearance.reduced-motion=true", AppearanceOption.ReducedMotion)]
    [InlineData("appearance.presence-display=false", AppearanceOption.PresenceDisplay)]
    [InlineData("appearance.presence-timeout=60", AppearanceOption.PresenceTimeout)]
    [InlineData("appearance.response-timeout=1", AppearanceOption.ResponseTimeout)]
    [InlineData("appearance.presence-size=300", AppearanceOption.PresenceSize)]
    [InlineData("appearance.dot-size=100", AppearanceOption.DotSize)]
    [InlineData("appearance.dot-density=100", AppearanceOption.DotDensity)]
    [InlineData("appearance.movement-speed=100", AppearanceOption.MovementSpeed)]
    [InlineData("appearance.speech-scaling=false", AppearanceOption.SpeechScaling)]
    [InlineData("appearance.speech-scale-amount=100", AppearanceOption.SpeechScaleAmount)]
    [InlineData("appearance.native-presence-renderer=false", AppearanceOption.NativePresenceRenderer)]
    [InlineData("appearance.conversation-on-right=true", AppearanceOption.ConversationOnRight)]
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
    [InlineData("appearance-theme.txt", "appearance.theme=dark")]
    [InlineData("response-window.txt", "response-window.always-show=true")]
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
    [InlineData("--appearance.theme")]
    [InlineData("--Appearance.theme=dark")]
    [InlineData("--appearance.theme=")]
    [InlineData("--appearance.unknown=true")]
    [InlineData("--response-window.unknown=true")]
    [InlineData("--appearance.theme=123")]
    [InlineData("--appearance.response-timeout=0")]
    [InlineData("--appearance.response-timeout=61")]
    [InlineData("--response-window.always-show=1")]
    [InlineData("--response-window.topmost=invalid")]
    [InlineData("--response-window.escape-hides=invalid")]
    [InlineData("--response-window.escape-hides=both --response-window.escape-hides=never")]
    [InlineData("--appearance.theme=dark --appearance.theme=light")]
    [InlineData("--response-window.always-show=true --response-window.always-show=false")]
    public void MalformedUnsupportedAndDuplicateOverridesAreRefused(string command) =>
        FluentActions.Invoking(() => SettingOverrideArguments.Parse(command.Split(' '))).Should().Throw<ArgumentException>();

    [Fact]
    public void OverriddenAppearanceWritesAndReaderCommitStartAreRefusedButUnrelatedWritesRemainAvailable()
    {
        var store = new Store();
        var effective = SettingOverrideArguments.Parse([
            "--appearance.theme=dark",
            "--appearance.reader-text-scale=125"]).Apply(Preferences(store));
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
            "--future-option=value", "--appearance.theme=dark", "--future-mode", "value",
            "--response-window.always-show=true", "--provider.config=file"]);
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
    [InlineData("--appearance.theme")]
    [InlineData("--appearance.theme=dark")]
    [InlineData("--response-window.always-show=true")]
    [InlineData("--response-window.escape-hides=both")]
    [InlineData("--Appearance.theme=dark")]
    public void ReleaseRefusesOverridesRatherThanSilentlyStarting(string command) =>
        FluentActions.Invoking(() => SettingOverrideArguments.Parse(command.Split(' ')))
            .Should().Throw<ArgumentException>().WithMessage("*only in Debug*");
#endif
}

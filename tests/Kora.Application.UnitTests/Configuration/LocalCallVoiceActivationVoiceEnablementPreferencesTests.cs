using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Core.Configuration.RegisteredSettings;
using Kora.Core.Dependencies;

namespace Kora.Application.UnitTests.Configuration;

public sealed class LocalCallVoiceActivationVoiceEnablementPreferencesTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DefaultOffAndConfirmedVersionedChoiceSurviveReconstruction(bool enabled)
    {
        var value = new CallVoiceActivationVoiceEnablement(enabled);
        var store = new Store();
        var preferences = new LocalCallVoiceActivationVoiceEnablementPreferences(store);
        preferences.Load().Should().Be(CallVoiceActivationVoiceEnablement.Off);
        preferences.BeginWrite();
        preferences.Save(value);
        preferences.ReadBack().Should().Be(value);
        new LocalCallVoiceActivationVoiceEnablementPreferences(store).Invoking(p => p.Load()).Should().Throw<InvalidDataException>();
        preferences.ConfirmWrite();
        new LocalCallVoiceActivationVoiceEnablementPreferences(store).Load().Should().Be(value);
        store.Values.Should().ContainSingle().Which.Value.Should().Be("v1:" + value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("On")]
    [InlineData("v2:On")]
    [InlineData("v1:on")]
    [InlineData("v1:On\n")]
    public void MalformedValueCannotBecomeOffOrAuthority(string value)
    {
        var store = new Store();
        store.Values[Store.FileName] = value;
        new LocalCallVoiceActivationVoiceEnablementPreferences(store).Invoking(p => p.Load()).Should().Throw<InvalidDataException>();
        store.Values[Store.FileName].Should().Be(value);
    }

    [Fact]
    public void NativeOnlySettingHasNoRegisteredOrCallCommandRouteAndConstructionDoesNotWrite()
    {
        RegisteredSettingRegistry.Settings.Should().NotContain(s => s.Id.Contains("voice-enablement", StringComparison.Ordinal));
        InCallFeedbackCommand.Parse("set Allow voice to enable call voice activation to On", "Kora").Should().BeNull();
        InCallFeedbackCommand.Parse("set settings.calls.input.voice-activation-voice-enablement to On", "Kora")!.Operation
            .Should().Be(AppearanceCommandOperation.Clarify);
        var path = Path.GetFullPath("unused-call-voice-enablement");
        new LocalCallVoiceActivationVoiceEnablementPreferences(new Paths(path)).Load().Should().Be(CallVoiceActivationVoiceEnablement.Off);
        Directory.Exists(path).Should().BeFalse();
    }

    private sealed record Paths(string LocalRoot) : IApplicationDataPaths { public string RoamingRoot => LocalRoot; }
    internal sealed class Store : IPreferenceStore
    {
        internal const string FileName = "call-voice-activation-voice-enablement.txt";
        internal Dictionary<string, string> Values { get; } = new(StringComparer.Ordinal);
        internal Action<string>? BeforeRead { get; set; }
        internal Action<string>? BeforeWrite { get; set; }
        internal Action? BeforeConfirm { get; set; }
        public string? ReadText(string fileName) { BeforeRead?.Invoke(fileName); return Values.GetValueOrDefault(fileName); }
        public void WriteText(string fileName, string contents) { BeforeWrite?.Invoke(fileName); Values[fileName] = contents; }
        public void Delete(string fileName) { BeforeConfirm?.Invoke(); Values.Remove(fileName); }
        public string[]? ReadLines(string fileName) => throw new NotSupportedException();
        public void WriteLines(string fileName, IEnumerable<string> contents) => throw new NotSupportedException();
    }
}

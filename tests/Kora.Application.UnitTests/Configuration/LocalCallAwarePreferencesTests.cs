using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Core.Communication;
using Kora.Core.Dependencies;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Application.UnitTests.Configuration;

public sealed class LocalCallAwarePreferencesTests : IDisposable
{
    private readonly string root = Path.Combine(
        Path.GetTempPath(),
        $"Kora.Tests.{Guid.NewGuid():N}");

    [Fact]
    public void Load_returns_null_when_no_preference_exists()
    {
        var preferences = CreatePreferences();

        preferences.Load().Should().BeNull();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Save_atomically_replaces_and_loads_all_setting_combinations(
        bool showVisualText,
        bool allowVoiceActivation)
    {
        var preferences = CreatePreferences();
        var settings = new CallAwareSettings(showVisualText, allowVoiceActivation);

        preferences.Save(CallAwareSettings.Default);
        preferences.Save(settings);

        preferences.Load().Should().Be(settings);
        File.Exists(Path.Combine(root, "Preferences", "call-aware-settings.tmp")).Should().BeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData("true,true")]
    [InlineData("1")]
    [InlineData("1,1,1")]
    [InlineData("v3,1,1,1")]
    [InlineData("v3,1,1,1,2")]
    [InlineData("v3,1,1,1,true")]
    [InlineData("v3,1,1,1,0,1")]
    [InlineData("v3,1, 1,1,0")]
    public void Load_rejects_invalid_content(string content)
    {
        var preferences = CreatePreferences();
        var directory = Path.Combine(root, "Preferences");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "call-aware-settings.txt"), content);

        var action = preferences.Load;

        action.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void Save_rejects_null_settings()
    {
        var preferences = CreatePreferences();

        var action = () => preferences.Save(null!);

        action.Should().Throw<ArgumentNullException>();
    }

    [Theory]
    [InlineData("0,0", false, false)]
    [InlineData("0,1", false, true)]
    [InlineData("1,0", true, false)]
    [InlineData("1,1", true, true)]
    public void Known_older_preferences_migrate_with_spoken_approvals_disabled(string saved, bool visual, bool activation)
    {
        var preferences = CreatePreferences();
        var directory = Path.Combine(root, "Preferences");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "call-aware-settings.txt"), saved);
        preferences.Load().Should().Be(new CallAwareSettings(visual, activation, false));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void New_preferences_preserve_explicit_spoken_approval_setting(bool visual, bool activation)
    {
        var preferences = CreatePreferences();
        var settings = new CallAwareSettings(visual, activation, true);
        preferences.Save(settings);
        preferences.Load().Should().Be(settings);
    }

    [Theory]
    [InlineData("v2,0,0,0", false, false, false)]
    [InlineData("v2,0,0,1", false, false, true)]
    [InlineData("v2,0,1,0", false, true, false)]
    [InlineData("v2,0,1,1", false, true, true)]
    [InlineData("v2,1,0,0", true, false, false)]
    [InlineData("v2,1,0,1", true, false, true)]
    [InlineData("v2,1,1,0", true, true, false)]
    [InlineData("v2,1,1,1", true, true, true)]
    public void VersionTwoNeverEnablesSpokenAlways(string saved, bool visual, bool activation, bool spoken)
    {
        var preferences = CreatePreferences();
        var directory = Path.Combine(root, "Preferences");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "call-aware-settings.txt"), saved);
        preferences.Load().Should().Be(new CallAwareSettings(visual, activation, spoken, false));
    }

    [Theory]
    [InlineData(false, false, false, false)]
    [InlineData(false, true, false, true)]
    [InlineData(true, false, true, false)]
    [InlineData(true, true, true, true)]
    public void VersionThreePreservesIndependentAlwaysSetting(bool visual, bool activation, bool spoken, bool always)
    {
        var preferences = CreatePreferences();
        var settings = new CallAwareSettings(visual, activation, spoken, always);
        preferences.Save(settings);
        File.ReadAllText(Path.Combine(root, "Preferences", "call-aware-settings.txt")).Should().StartWith("v3,");
        preferences.Load().Should().Be(settings);
    }

    public void Dispose()
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private LocalCallAwarePreferences CreatePreferences() =>
        new(
            new TestPaths(root, Path.Combine(root, "Roaming")),
            NullLogger<LocalCallAwarePreferences>.Instance);

    private sealed record TestPaths(string LocalRoot, string RoamingRoot) : IApplicationDataPaths;
}

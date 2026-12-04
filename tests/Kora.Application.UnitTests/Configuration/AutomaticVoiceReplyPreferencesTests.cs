using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Core.Dependencies;

namespace Kora.Application.UnitTests.Configuration;

public sealed class AutomaticVoiceReplyPreferencesTests : IDisposable
{
    private readonly string root = Path.Combine(Environment.CurrentDirectory, ".net-test-artifacts", "automatic-replies-" + Guid.NewGuid().ToString("N"));
    private AutomaticVoiceReplyPreferences Create() => new(new Paths(root, root));
    private sealed record Paths(string LocalRoot, string RoamingRoot) : IApplicationDataPaths;

    [Theory]
    [InlineData(null, null, true)]
    [InlineData("On", null, true)]
    [InlineData(null, "On", true)]
    [InlineData("On", "On", true)]
    [InlineData("Off", null, false)]
    [InlineData(null, "Off", false)]
    [InlineData("Off", "On", false)]
    [InlineData("On", "Off", false)]
    [InlineData("Off", "Off", false)]
    public void MigrationPreservesEitherExplicitOffAndDefaultsOnWithoutAnUnauditedWrite(
        string? conversational, string? spokenSend, bool expected)
    {
        if (conversational is not null) { Write("conversational-replies.txt", conversational); }
        if (spokenSend is not null) { Write("spoken-send-replies.txt", spokenSend); }

        Create().Load().Should().Be(expected);
        new LocalConversationalReplyPreferences(new Paths(root, root)).Load().Should().Be(expected);
        new LocalSpokenSendReplyPreferences(new Paths(root, root)).Load().Should().Be(expected);
        File.Exists(Path.Combine(root, "Preferences", "automatic-voice-replies.txt")).Should().BeFalse();
    }

    [Theory]
    [InlineData("automatic-voice-replies.txt", "")]
    [InlineData("automatic-voice-replies.txt", "on")]
    [InlineData("automatic-voice-replies.txt", "True")]
    [InlineData("automatic-voice-replies.txt", "On\n")]
    [InlineData("conversational-replies.txt", "")]
    [InlineData("conversational-replies.txt", "on")]
    [InlineData("conversational-replies.txt", "True")]
    [InlineData("conversational-replies.txt", "On\n")]
    [InlineData("spoken-send-replies.txt", "")]
    [InlineData("spoken-send-replies.txt", "off")]
    [InlineData("spoken-send-replies.txt", "False")]
    [InlineData("spoken-send-replies.txt", "Off\n")]
    public void MalformedSavedValuesAreRejectedEvenWhenTheOtherLegacyChoiceIsOff(string fileName, string value)
    {
        Write("conversational-replies.txt", "Off");
        Write("spoken-send-replies.txt", "Off");
        Write(fileName, value);

        Create().Invoking(preferences => preferences.Load()).Should().Throw<InvalidDataException>();
        File.ReadAllText(Path.Combine(root, "Preferences", fileName)).Should().Be(value);
    }

    [Theory]
    [InlineData("automatic-voice-replies-unconfirmed.txt")]
    [InlineData("conversational-replies-unconfirmed.txt")]
    [InlineData("spoken-send-replies-unconfirmed.txt")]
    public void UnconfirmedChoicesCannotBecomeDefaultOnDuringMigration(string fileName)
    {
        Write(fileName, "1");
        Create().Invoking(preferences => preferences.Load()).Should().Throw<InvalidDataException>();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OneConfirmedAtomicChoiceOverridesLegacyValuesAndSurvivesRestart(bool enabled)
    {
        Write("conversational-replies.txt", "Off");
        Write("spoken-send-replies.txt", "On");
        var preferences = Create();
        preferences.Load().Should().BeFalse();
        preferences.BeginWrite();
        preferences.Save(enabled);
        preferences.ReadBack().Should().Be(enabled);
        Create().Invoking(value => value.Load()).Should().Throw<InvalidDataException>();
        preferences.ConfirmWrite();

        Create().Load().Should().Be(enabled);
        new LocalConversationalReplyPreferences(new Paths(root, root)).ReadBack().Should().Be(enabled);
        new LocalSpokenSendReplyPreferences(new Paths(root, root)).ReadBack().Should().Be(enabled);
        File.ReadAllText(Path.Combine(root, "Preferences", "conversational-replies.txt")).Should().Be("Off");
        File.ReadAllText(Path.Combine(root, "Preferences", "spoken-send-replies.txt")).Should().Be("On");
        Directory.GetFiles(Path.Combine(root, "Preferences")).Should().HaveCount(3);
    }

    private void Write(string fileName, string content)
    {
        Directory.CreateDirectory(Path.Combine(root, "Preferences"));
        File.WriteAllText(Path.Combine(root, "Preferences", fileName), content);
    }

    public void Dispose() { if (Directory.Exists(root)) { Directory.Delete(root, recursive: true); } }
}

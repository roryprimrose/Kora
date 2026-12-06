using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Core.Dependencies;

namespace Kora.Application.UnitTests.Configuration;

public sealed class LocalModelReplySizePreferencesTests : IDisposable
{
    private readonly string root = Path.Combine(Environment.CurrentDirectory, ".net-test-artifacts",
        "model-reply-size-" + Guid.NewGuid().ToString("N"));

    [Theory]
    [InlineData(ModelReplySize.Small)]
    [InlineData(ModelReplySize.Medium)]
    [InlineData(ModelReplySize.Large)]
    [InlineData(ModelReplySize.ExtraLarge)]
    public void EachSizeRoundTripsAndPersistsPerServiceWithoutChangingTheOther(ModelReplySize size)
    {
        var paths = new Paths(root);
        var store = new LocalPreferenceStore(paths);
        store.WriteText("other.txt", "unchanged");
        var preferences = new LocalModelReplySizePreferences(store);
        preferences.Load(ModelProviderIdentity.Claude).Should().Be(ModelReplySize.Medium);
        preferences.Load(ModelProviderIdentity.Ollama).Should().Be(ModelReplySize.Medium);

        preferences.Save(ModelProviderIdentity.Claude, size);
        var reloaded = new LocalModelReplySizePreferences(paths);
        reloaded.Load(ModelProviderIdentity.Claude).Should().Be(size);
        reloaded.Load(ModelProviderIdentity.Ollama).Should().Be(ModelReplySize.Medium);
        reloaded.CaptureOutputUtf8Bytes(ModelProviderIdentity.Claude).Should().Be(ModelReplySizes.OutputUtf8Bytes(size));

        preferences.Save(ModelProviderIdentity.Ollama, size);
        reloaded.Load(ModelProviderIdentity.Ollama).Should().Be(size);
        reloaded.CaptureOutputUtf8Bytes(ModelProviderIdentity.Ollama).Should().Be(
            ModelReplySizes.OutputUtf8Bytes(size == ModelReplySize.ExtraLarge ? ModelReplySize.Large : size),
            "the on-device model uses Large for Extra large");
        store.ReadText("other.txt").Should().Be("unchanged");
        Directory.GetFiles(Path.Combine(root, "Preferences"), "*.tmp").Should().BeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("Large")]
    [InlineData("large\n")]
    [InlineData("32768")]
    public void MalformedSavedSizeFailsClosedInsteadOfUsingTheDefault(string value)
    {
        var store = new LocalPreferenceStore(new Paths(root));
        store.WriteText("model-reply-size-on-device.txt", value);
        var preferences = new LocalModelReplySizePreferences(store);
        preferences.Invoking(item => item.Load(ModelProviderIdentity.Ollama)).Should().Throw<InvalidDataException>();
        preferences.Invoking(item => item.CaptureOutputUtf8Bytes(ModelProviderIdentity.Ollama)).Should().Throw<InvalidDataException>();
        preferences.Load(ModelProviderIdentity.Claude).Should().Be(ModelReplySize.Medium);
    }

    [Fact]
    public void OnlyClaudeAndTheOnDeviceModelHaveAReplySize()
    {
        var preferences = new LocalModelReplySizePreferences(new LocalPreferenceStore(new Paths(root)));
        preferences.Invoking(item => item.Load(ModelProviderIdentity.Copilot)).Should().Throw<ArgumentOutOfRangeException>();
        preferences.Invoking(item => item.Save(ModelProviderIdentity.Copilot, ModelReplySize.Large))
            .Should().Throw<ArgumentOutOfRangeException>();
        preferences.Invoking(item => item.Save(ModelProviderIdentity.Claude, (ModelReplySize)99))
            .Should().Throw<ArgumentOutOfRangeException>();
    }

    public void Dispose()
    {
        if (Directory.Exists(root)) { Directory.Delete(root, recursive: true); }
    }

    private sealed class Paths(string root) : IApplicationDataPaths
    {
        public string LocalRoot => root;
        public string RoamingRoot => root;
    }
}

using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Core.Dependencies;
using Kora.Core.Providers;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Application.UnitTests.Configuration;

public sealed class PinnedModelServiceTests : IDisposable
{
    private readonly string root = Path.Combine(Environment.CurrentDirectory, ".net-test-artifacts", $"pinned-models-{Guid.NewGuid():N}");
    private string PinsPath => Path.Combine(root, "Preferences", "pinned-models.json");

    [Fact]
    public void PinsPersistAtomicallyUnderTheApplicationDataRootAndSurviveRestart()
    {
        var preferences = new LocalPinnedModelPreferences(new Paths(root, root));
        preferences.Load().Should().BeNull();
        var service = new PinnedModelService(preferences, NullLogger<PinnedModelService>.Instance);

        service.Pin(ProviderService.Claude, new("sonnet")).Should().Be(PinnedModelChange.Pinned);

        File.ReadAllText(PinsPath).Should().Be(service.Current!.Serialize());
        Directory.GetFiles(Path.GetDirectoryName(PinsPath)!, "*.tmp").Should().BeEmpty();
        new PinnedModelService(new LocalPinnedModelPreferences(new Paths(root, root)), NullLogger<PinnedModelService>.Instance)
            .Current!.For(ProviderService.Claude).Should().Equal(new ProviderChoiceId("sonnet"));
        preferences.Reset();
        File.Exists(PinsPath).Should().BeFalse();
        preferences.Reset();
    }

    [Fact]
    public void MalformedSavedPinsAreUnavailableUntilAnExplicitResetAndAreNeverOverwrittenByAPin()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PinsPath)!);
        File.WriteAllText(PinsPath, "{\"Schema\":9}");
        var preferences = new LocalPinnedModelPreferences(new Paths(root, root));
        var service = new PinnedModelService(preferences, NullLogger<PinnedModelService>.Instance);
        var changes = 0;
        service.Changed += (_, _) => changes++;

        service.Current.Should().BeNull();
        service.Pin(ProviderService.Claude, new("sonnet")).Should().Be(PinnedModelChange.Unreadable);
        File.ReadAllText(PinsPath).Should().Be("{\"Schema\":9}");
        changes.Should().Be(1);

        service.Reset().Should().BeTrue();
        service.Current!.Serialize().Should().Be(PinnedModels.Empty.Serialize());
        File.Exists(PinsPath).Should().BeFalse();
        changes.Should().Be(2);
    }

    [Fact]
    public void OutcomesReportWithoutChangingTheSavedListUnlessPinnedOrUnpinned()
    {
        var preferences = new PinnedModelPreferencesFake();
        var service = new PinnedModelService(preferences, NullLogger<PinnedModelService>.Instance);
        var changes = 0;
        service.Changed += (_, _) => changes++;

        service.Unpin(ProviderService.Claude, new("sonnet")).Should().Be(PinnedModelChange.NotPinned);
        service.Toggle(ProviderService.Claude, new("sonnet")).Should().Be(PinnedModelChange.Pinned);
        service.Pin(ProviderService.Claude, new("sonnet")).Should().Be(PinnedModelChange.AlreadyPinned);
        var revision = service.Revision;
        service.Toggle(ProviderService.Claude, new("sonnet")).Should().Be(PinnedModelChange.Unpinned);
        service.Revision.Should().Be(revision + 1);
        changes.Should().Be(2);
        preferences.Saves.Should().Be(2);

        for (var index = 0; index < PinnedModels.MaximumPerService; index++)
        { service.Pin(ProviderService.Copilot, new("model-" + index)).Should().Be(PinnedModelChange.Pinned); }
        service.Pin(ProviderService.Copilot, new("one-more")).Should().Be(PinnedModelChange.Full);
        preferences.Value!.For(ProviderService.Copilot).Should().HaveCount(PinnedModels.MaximumPerService);
    }

    [Fact]
    public void ExternalCorruptionIsObservedBeforeAWriteAndSaveFailuresKeepThePreviousList()
    {
        var preferences = new PinnedModelPreferencesFake();
        var logger = new CommunicationActivityFixture.EnabledLogger<PinnedModelService>();
        var service = new PinnedModelService(preferences, logger);
        service.Pin(ProviderService.Local, new("qwen"));

        preferences.SaveFailure = new IOException("Synthetic locked file");
        service.Pin(ProviderService.Local, new("llama")).Should().Be(PinnedModelChange.NotSaved);
        service.Current!.For(ProviderService.Local).Should().Equal(new ProviderChoiceId("qwen"));
        preferences.SaveFailure = null;

        preferences.LoadFailure = new UnauthorizedAccessException("Synthetic denied");
        service.Unpin(ProviderService.Local, new("qwen")).Should().Be(PinnedModelChange.Unreadable);
        service.Current.Should().BeNull();

        preferences.ResetFailure = new IOException("Synthetic locked file");
        service.Reset().Should().BeFalse();
        service.Current.Should().BeNull();
        preferences.ResetFailure = new UnauthorizedAccessException("Synthetic denied");
        service.Reset().Should().BeFalse();
        preferences.ResetFailure = null;
        preferences.LoadFailure = null;
        service.Reset().Should().BeTrue();
        service.Current!.For(ProviderService.Local).Should().BeEmpty();
        // Diagnostics name only the failure type, never model IDs or exception text.
        logger.Messages.Should().Equal("Pinned models were not saved: IOException", "Pinned models are unreadable: UnauthorizedAccessException",
            "Pinned models were not saved: IOException", "Pinned models were not saved: UnauthorizedAccessException");
    }

    [Fact]
    public void UnreadableIoAtFirstReadIsUnavailableAndOtherFailuresPropagate()
    {
        var preferences = new PinnedModelPreferencesFake { LoadFailure = new IOException("Synthetic") };
        new PinnedModelService(preferences, NullLogger<PinnedModelService>.Instance).Current.Should().BeNull();

        preferences.LoadFailure = new InvalidOperationException("Not a storage failure");
        var service = new PinnedModelService(preferences, NullLogger<PinnedModelService>.Instance);
        service.Invoking(item => item.Current).Should().Throw<InvalidOperationException>();
        preferences.LoadFailure = null;
        preferences.SaveFailure = new UnauthorizedAccessException("Synthetic denied");
        service.Pin(ProviderService.Claude, new("sonnet")).Should().Be(PinnedModelChange.NotSaved);
    }

    public void Dispose() { if (Directory.Exists(root)) { Directory.Delete(root, recursive: true); } }

    private sealed record Paths(string LocalRoot, string RoamingRoot) : IApplicationDataPaths;
}

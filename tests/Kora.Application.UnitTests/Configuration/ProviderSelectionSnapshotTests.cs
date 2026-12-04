using System.Diagnostics;
using AwesomeAssertions;
using Kora.Core.Providers;

namespace Kora.Application.UnitTests.Configuration;

[Collection("Host tracing")]
public sealed class ProviderSelectionSnapshotTests : IDisposable
{
    private readonly ActivityListener listener = new()
    {
        ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
        Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
    };
    public ProviderSelectionSnapshotTests() => ActivitySource.AddActivityListener(listener);
    public void Dispose() => listener.Dispose();

    [Fact]
    public async Task RefreshReturnsTheConfirmedObservationAndSavedExplanationsEndWhenHeld()
    {
        await using var f = new ProviderProfileConfigurationFixture();
        f.Catalogue.Status = ProviderCatalogueStatus.Current;
        f.Preferences.Value = new(ProviderService.Local,
            [new(ProviderService.Local, new("account"), new(1), new("retired-model"), new("managed-effort"), new("managed-window"))]);

        var snapshot = await f.Service.RefreshAsync(Kora.Core.Hosting.RequestOrigin.LocalUi, () => f.Eligible, f.Token);

        snapshot.App.Service.Should().Be(ProviderService.Local);
        snapshot.Explain(ProviderService.Local).Should().Be(ProviderSelectionAvailability.ModelNotOffered);
        snapshot.DefaultModel(ProviderService.Local).Should().BeNull();
        snapshot.Models(ProviderService.Local).Should().ContainSingle();
        var choice = f.Service.Choices.Single(item => item.Service == ProviderService.Local);
        f.Service.ExplainSaved(choice).Should().Be(ProviderSelectionAvailability.ModelNotOffered);
        f.Service.HoldUnavailable();
        f.Service.ExplainSaved(choice).Should().BeNull();
        f.Preferences.Writes.Should().Be(0);
    }
}

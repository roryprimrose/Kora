using AwesomeAssertions;
using Kora.Application.Dependencies;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Providers;

namespace Kora.Application.UnitTests.Dependencies;

public sealed class ModelTurnVisionTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static ModelTurnProvenance Provenance() =>
        new(new(Guid.NewGuid()), HostRequest.Create(RequestOrigin.LocalUi), ModelProviderSelection.OllamaCandidate);

    [Fact]
    public async Task AbsentRegistrationReportsNoVisionAndANullCapabilityRegistersNothing()
    {
        var provenance = Provenance();
        (await ModelTurnVision.SupportsAsync(provenance, null, Token)).Should().BeFalse();
        using (ModelTurnVision.Register(provenance, null))
        { (await ModelTurnVision.SupportsAsync(provenance, null, Token)).Should().BeFalse(); }
        (await ModelTurnVision.SupportsAsync(provenance, null, Token)).Should().BeFalse();
        FluentActions.Invoking(() => ModelTurnVision.Register(null!, new Vision(true))).Should().Throw<ArgumentNullException>();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RegistrationAsksItsCapabilityForTheExactTurnUntilDisposed(bool supported)
    {
        var provenance = Provenance();
        var vision = new Vision(supported);
        var registration = ModelTurnVision.Register(provenance, vision);
        (await ModelTurnVision.SupportsAsync(provenance, null, Token)).Should().Be(supported);
        (await ModelTurnVision.SupportsAsync(Provenance(), null, Token)).Should().BeFalse("another turn has no registration");
        vision.Calls.Should().Equal(provenance);
        registration.Dispose();
        registration.Dispose();
        (await ModelTurnVision.SupportsAsync(provenance, null, Token)).Should().BeFalse();
        vision.Calls.Should().ContainSingle();
    }

    [Fact]
    public async Task ASupersededRegistrationCannotRemoveTheCurrentObservation()
    {
        var provenance = Provenance();
        var first = ModelTurnVision.Register(provenance, new Vision(false));
        using var second = ModelTurnVision.Register(provenance, new Vision(true));
        first.Dispose();
        (await ModelTurnVision.SupportsAsync(provenance, null, Token)).Should().BeTrue();
    }

    private sealed class Vision(bool supported) : IModelVisionCapability
    {
        internal List<ModelTurnProvenance> Calls { get; } = [];
        public ValueTask<bool> SupportsVisionAsync(ModelTurnProvenance provenance, ProviderProfileTuple? profile, CancellationToken token)
        {
            Calls.Add(provenance);
            return ValueTask.FromResult(supported);
        }
    }
}

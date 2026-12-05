using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Core.Dependencies;

namespace Kora.Application.UnitTests.Dependencies;

public sealed partial class ModelTurnHostTests
{
    [Fact]
    public async Task Chat_mode_view_reports_the_seeded_policy_otherwise_the_device_mode_and_fails_closed()
    {
        using var f = new Fixture();
        ISessionProviderModeSource modes = f.PolicyHost;
        f.ProviderPreferences.Mode = ModelProviderMode.HostedPreferred;
        modes.Observe(f.Session.SessionId).Should().Be(ModelProviderMode.HostedPreferred);
        using (f.Root()) { (await f.PolicyHost.InitializePolicyAsync(Token)).Policy!.Mode.Should().Be(ModelProviderMode.HostedPreferred); }

        f.ProviderPreferences.Mode = ModelProviderMode.LocalOnly;

        modes.Observe(f.Session.SessionId).Should().Be(ModelProviderMode.HostedPreferred, "a seeded chat keeps the mode it was admitted under");
        modes.Observe(new(Guid.NewGuid())).Should().Be(ModelProviderMode.LocalOnly, "an unseeded chat would be seeded from the device mode");
        f.ProviderPreferences.Corrupt = true;
        modes.Observe(new(Guid.NewGuid())).Should().Be(ModelProviderMode.Unknown);
        ((ISessionProviderModeSource)f.Host).Observe(f.Session.SessionId).Should().Be(ModelProviderMode.Unknown,
            "a host without a provider-mode policy can't confirm hosted use");
    }
}

using AwesomeAssertions;
using Kora.Core.Providers;
using Kora.Core.Storage;

namespace Kora.Core.UnitTests.Storage;

public sealed class SessionProviderProfileUpdateTests
{
    [Fact]
    public void ExplicitlyCapturedUnsetSurvivesReadbackAndDiffersFromLegacyMissingDefaults()
    {
        var legacy = new SessionProviderProfileUpdate(SessionProviderOverrides.Inherit, SessionHostedProcessingAuthorization.ExistingSessionMode);
        var captured = legacy with { Baseline = SessionProviderBaseline.Capture(null) };
        var restored = SessionProviderProfileUpdate.Parse(captured.Serialize());

        SessionProviderProfileUpdate.Parse(legacy.Serialize()).Baseline.Should().BeNull();
        restored.Baseline.Should().Be(captured.Baseline);
        restored.Desired.ResolveDesired(restored.Baseline!.Read()).Should().BeNull();
        restored.Desired.EffectiveService(restored.Baseline.Read()).Should().Be(ProviderService.Unset);
        var corrupt = () => SessionProviderProfileUpdate.Parse(captured.Serialize().Replace("\"Tuples\":[]", "\"Tuples\":null", StringComparison.Ordinal));
        corrupt.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void ProcessingAndDesiredChoiceRoundTripWithoutChangingLegacyDesiredBytes()
    {
        var desired = new SessionProviderOverrides(ProviderService.Copilot);
        var legacy = desired.Serialize();
        var original = new SessionProviderProfileUpdate(desired, SessionHostedProcessingAuthorization.AllowEligibleHistory);

        var restored = SessionProviderProfileUpdate.Parse(original.Serialize());

        restored.HostedProcessing.Should().Be(SessionHostedProcessingAuthorization.AllowEligibleHistory);
        restored.Desired.Serialize().Should().Be(legacy);
        SessionProviderProfileUpdate.Parse(legacy).HostedProcessing.Should().Be(SessionHostedProcessingAuthorization.ExistingSessionMode);
        desired.Serialize().Should().Be(legacy);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("not json")]
    [InlineData("{\"Schema\":\"3\"}")]
    [InlineData("{\"Schema\":4}")]
    [InlineData("{\"Schema\":5}")]
    [InlineData("null")]
    [InlineData("{\"Schema\":3,\"Desired\":{},\"HostedProcessing\":0}")]
    [InlineData("{\"Schema\":3,\"Desired\":null,\"HostedProcessing\":0}")]
    public void InvalidOrUnknownPayloadCannotSupplyAuthorization(string text)
    {
        var parse = () => SessionProviderProfileUpdate.Parse(text);
        parse.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void UnknownAuthorizationExtraFieldsAndOversizedPayloadFailClosed()
    {
        var valid = new SessionProviderProfileUpdate(SessionProviderOverrides.Inherit,
            SessionHostedProcessingAuthorization.AllowEligibleHistory).Serialize();
        var unknown = () => SessionProviderProfileUpdate.Parse(valid.Replace("\"HostedProcessing\":1", "\"HostedProcessing\":9", StringComparison.Ordinal));
        var additional = () => SessionProviderProfileUpdate.Parse(valid[..^1] + ",\"Extra\":true}");
        var oversized = () => SessionProviderProfileUpdate.Parse(new string(' ', SessionProviderProfileUpdate.MaximumUtf8Bytes + 1));
        var serialize = () => new SessionProviderProfileUpdate(SessionProviderOverrides.Inherit,
            (SessionHostedProcessingAuthorization)9).Serialize();

        unknown.Should().Throw<InvalidDataException>();
        additional.Should().Throw<InvalidDataException>();
        oversized.Should().Throw<InvalidDataException>();
        serialize.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void CompleteButUnknownOrNoncanonicalWrapperCannotSupplyProcessingAuthorization()
    {
        var valid = new SessionProviderProfileUpdate(SessionProviderOverrides.Inherit,
            SessionHostedProcessingAuthorization.AllowEligibleHistory).Serialize();
        var unknown = () => SessionProviderProfileUpdate.Parse(valid.Replace("\"Schema\":3", "\"Schema\":4", StringComparison.Ordinal));
        var spaced = () => SessionProviderProfileUpdate.Parse(" " + valid);

        unknown.Should().Throw<InvalidDataException>();
        spaced.Should().Throw<InvalidDataException>();
    }
}

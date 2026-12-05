using AwesomeAssertions;
using Kora.Core.Dependencies;
using Kora.Core.Providers;
using Kora.Testing;

namespace Kora.Core.UnitTests.Providers;

public sealed class ProviderSelectionAvailabilityTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch;

    private static ProviderCatalogueModel Model() => new(new("exact-model"), "Advertised model", ModelProviderSelection.OllamaCandidate,
        [new(new("effort"), "Effort", false)], [new(new("window"), "Window", false, 4096)], TestModelBindings.For("exact-model"));

    private static ProviderCapabilityCatalogue Empty(ProviderService service, ProviderCatalogueStatus status) =>
        new(service, status, null, new(1), Now.AddMinutes(-1), Now.AddMinutes(1), []);

    private static ProviderCatalogueObservation Observation(LocalProviderInstallation installation = LocalProviderInstallation.Installed,
        bool expired = false) => new(installation,
        [
            new(ProviderService.Local, ProviderCatalogueStatus.Current, new("account"), new(1),
                expired ? Now.AddMinutes(-2) : Now.AddMinutes(-1), expired ? Now.AddMinutes(-1) : Now.AddMinutes(1), [Model()]),
            Empty(ProviderService.Copilot, ProviderCatalogueStatus.AuthenticationRequired),
            Empty(ProviderService.Claude, ProviderCatalogueStatus.Unavailable),
            Empty(ProviderService.Codex, ProviderCatalogueStatus.Unavailable),
        ]);

    private static ProviderProfileTuple Tuple(string account = "account", long revision = 1, string model = "exact-model",
        string reasoning = "effort", string context = "window", ProviderService service = ProviderService.Local) =>
        new(service, new(account), new(revision), new(model), new(reasoning), new(context));

    [Theory]
    [InlineData("exact", ProviderSelectionAvailability.Available)]
    [InlineData("none", ProviderSelectionAvailability.NoSavedChoice)]
    [InlineData("account", ProviderSelectionAvailability.AccountChanged)]
    [InlineData("model", ProviderSelectionAvailability.ModelNotOffered)]
    [InlineData("reasoning", ProviderSelectionAvailability.OptionNotOffered)]
    [InlineData("context", ProviderSelectionAvailability.OptionNotOffered)]
    [InlineData("revision", ProviderSelectionAvailability.CatalogueChanged)]
    [InlineData("expired", ProviderSelectionAvailability.CatalogueExpired)]
    [InlineData("missing", ProviderSelectionAvailability.LocalNotInstalled)]
    public void ExplanationNamesTheFirstBlockingReasonAndAgreesWithResolution(string change, ProviderSelectionAvailability expected)
    {
        var tuple = change switch
        {
            "none" => null,
            "account" => Tuple(account: "other"),
            "model" => Tuple(model: "retired-model"),
            "reasoning" => Tuple(reasoning: "removed-effort"),
            "context" => Tuple(context: "removed-window"),
            "revision" => Tuple(revision: 2),
            _ => Tuple(),
        };
        var observation = Observation(change is "missing" ? LocalProviderInstallation.Missing : LocalProviderInstallation.Installed,
            expired: change is "expired");

        var result = ProviderProfileRules.Explain(ProviderService.Local, tuple, observation, Now);

        result.Should().Be(expected);
        var resolves = ProviderProfileRules.Resolve(tuple, observation.For(ProviderService.Local), Now) is not null
            && observation.Installation == LocalProviderInstallation.Installed;
        (result == ProviderSelectionAvailability.Available).Should().Be(resolves);
    }

    [Theory]
    [InlineData(ProviderService.Unset, ProviderSelectionAvailability.ServiceUnset)]
    [InlineData(ProviderService.Copilot, ProviderSelectionAvailability.SignInRequired)]
    [InlineData(ProviderService.Claude, ProviderSelectionAvailability.ServiceUnavailable)]
    public void ServiceStateIsReportedBeforeAnySavedChoice(ProviderService service, ProviderSelectionAvailability expected) =>
        ProviderProfileRules.Explain(service, null, Observation(), Now).Should().Be(expected);

    [Fact]
    public void AChoiceCannotBeExplainedForAnotherService() =>
        FluentActions.Invoking(() => ProviderProfileRules.Explain(ProviderService.Claude, Tuple(), Observation(), Now))
            .Should().Throw<InvalidDataException>();

    [Fact]
    public void SessionExplanationDistinguishesInheritedConflictAndMissingDefaults()
    {
        var app = new ProviderProfilePreferences(ProviderService.Local, [Tuple()]);
        var observation = Observation();

        SessionProviderOverrides.Inherit.Explain(app, observation, Now).Should().Be(ProviderSelectionAvailability.Available);
        new SessionProviderOverrides(ProviderService.Unset).Explain(app, observation, Now).Should().Be(ProviderSelectionAvailability.ServiceUnset);
        new SessionProviderOverrides(ProviderService.Copilot).Explain(app, observation, Now)
            .Should().Be(ProviderSelectionAvailability.SignInRequired);
        new SessionProviderOverrides(model: new("exact-model"), binding: Tuple())
            .Explain(new ProviderProfilePreferences(ProviderService.Copilot, []), observation, Now)
            .Should().Be(ProviderSelectionAvailability.SessionChoiceConflict);
        SessionProviderOverrides.Inherit.Explain(new ProviderProfilePreferences(ProviderService.Local, []), observation, Now)
            .Should().Be(ProviderSelectionAvailability.NoSavedChoice);
    }
}

using AwesomeAssertions;

using Kora.Application.Agents;
using Kora.Core.Artifacts;

namespace Kora.Application.UnitTests.Agents;

public sealed class AgentProfileProposalCurrencyTests
{
    [Theory]
    [InlineData("current", true)]
    [InlineData("just-before-expiry", true)]
    [InlineData("expired", false)]
    [InlineData("clock-before-start", false)]
    [InlineData("reload-failure", false)]
    [InlineData("candidates", false)]
    [InlineData("use-revision", false)]
    [InlineData("no-catalogue", true)]
    [InlineData("no-catalogue-expired", false)]
    public void ProposalCurrencyRequiresItsLifetimeAndUnchangedCatalogueObservation(string change, bool expected)
    {
        var time = new AgentRunSetTests.TestTime();
        var policy = new UsePolicy();
        using var catalogue = new ArtifactCatalogue([Definition("role")], policy);
        var currency = AgentProfileProposalCurrency.Capture(change.StartsWith("no-catalogue", StringComparison.Ordinal) ? null : catalogue, time);
        switch (change)
        {
            case "just-before-expiry": time.Now += AgentProfileProposalCurrency.Lifetime - TimeSpan.FromTicks(1); break;
            case "expired" or "no-catalogue-expired": time.Now += AgentProfileProposalCurrency.Lifetime; break;
            case "clock-before-start": time.Now -= TimeSpan.FromTicks(1); break;
            case "reload-failure": catalogue.ReportReloadFailure(new IOException("Synthetic reload failure")); break;
            case "candidates": catalogue.Publish([Definition("other")]); break;
            case "use-revision": policy.Revision++; break;
        }
        currency.IsCurrent().Should().Be(expected);
    }

    [Fact]
    public void RecoveredReloadIsNotTheCapturedObservation()
    {
        var time = new AgentRunSetTests.TestTime();
        using var catalogue = new ArtifactCatalogue([Definition("role")]);
        var currency = AgentProfileProposalCurrency.Capture(catalogue, time);
        catalogue.ReportReloadFailure(new IOException("Synthetic reload failure"));
        catalogue.Publish(catalogue.SourceCandidates.ToArray());
        catalogue.IsReloadUnavailable.Should().BeFalse();
        currency.IsCurrent().Should().BeFalse("a later recovery cannot renew a proposal captured before the failure");
    }

    [Fact]
    public void UnavailableCatalogueAtCaptureIsNeverCurrent()
    {
        var time = new AgentRunSetTests.TestTime();
        using var catalogue = new ArtifactCatalogue([Definition("role")]);
        catalogue.ReportReloadFailure(new IOException("Synthetic reload failure"));
        AgentProfileProposalCurrency.Capture(catalogue, time).IsCurrent().Should().BeFalse();
    }

    [Fact]
    public void CaptureRequiresAClock() =>
        ((Action)(() => AgentProfileProposalCurrency.Capture(null, null!))).Should().Throw<ArgumentNullException>();

    private static ArtifactDefinition Definition(string command) =>
        ArtifactFileDocument.Parse(ArtifactFileDocument.Encode($"---\nname: {command}\ndescription: Role\n---\nInert guidance.", false),
            ArtifactKind.Agent, "additional", command).Definition
            with { UseControlId = ArtifactUseIdentity.File(Path.GetFullPath(command + ".agent.md")) };

    private sealed class UsePolicy : IArtifactUsePolicy
    {
#pragma warning disable CS0067 // The catalogue subscribes; these tests change the revision directly.
        public event EventHandler? Changed;
#pragma warning restore CS0067
        public long Revision { get; set; }
        public bool IsDisabled(string identity) => false;
        public bool IsRevisionAllowed(string identity, string digest) => true;
    }
}

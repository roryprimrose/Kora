using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Fixture = Kora.Application.UnitTests.Configuration.SessionProviderProfileConfigurationTests.Fixture;

namespace Kora.Application.UnitTests.Configuration;

/// <summary>Spoken and typed changes agree with the picker: an on-device-only chat can't choose an online service.</summary>
[Collection("Host tracing")]
public sealed class ModelChangeOnDeviceOnlyTests
{
    private const string Prompt = " Say 'confirm model change' to apply, or 'cancel model change'.";
    private const string Because = " isn't available because this session uses on-device models only. Choose an on-device model instead. "
        + "Choose an online model in this chat's model picker and review the processing choice. Independent host restrictions still apply.";
    private const string Copilot = "GitHub Copilot Advertised fake model with Provider-managed reasoning and Provider-managed context";
    private const string Local = "On-device (Ollama) Advertised fake model with Provider-managed reasoning and Provider-managed context";

    private static Fixture Restricted()
    {
        var f = new Fixture(current: true);
        f.Modes.Mode = ModelProviderMode.LocalOnly;
        f.Modes.AllowHostedProcessingReview = false;
        return f;
    }

    private static ProviderProfileTuple Tuple(ProviderService service) =>
        new(service, new("account"), new(1), new("exact-model"), new("managed-effort"), new("managed-window"));

    private static Task<ModelChangeOutcome> Review(Fixture f, ModelChangeWorkflow workflow, ModelChangeCommand command) =>
        workflow.ReviewAsync(command, f.Session.SessionId, RequestOrigin.LocalUi, () => f.Eligible, f.Token);

    private static Task<ModelChangeOutcome> Confirm(Fixture f, ModelChangeWorkflow workflow) =>
        workflow.ConfirmAsync(f.Session.SessionId, RequestOrigin.LocalUi, Kora.Core.Auditing.SecurityAuditInitiator.TypedCommand,
            f.Profiles.Policy.Current.Revision, f.Profiles.Policy, () => f.Eligible, f.Token);

    [Theory]
    [InlineData(null, "use", "GitHub Copilot for this session")]
    [InlineData(ProviderService.Copilot, "advertised fake model", "Advertised fake model")]
    [InlineData(ProviderService.Copilot, "same inert label", "same inert label")]
    public async Task OnlineServicesAndModelsAreRefusedWithTheReason(ProviderService? only, string name, string subject)
    {
        await using var f = Restricted();
        f.Profiles.Catalogue.OnlyService = only;
        f.Profiles.Catalogue.FieldCatalogue = name is "same inert label";
        ModelChangeCommand command = only is null ? new(ModelChangeKind.SessionService, ProviderService.Copilot)
            : new(ModelChangeKind.SessionModel, Name: name);

        (await Review(f, new(f.Service, f.Profiles.Service), command)).Should().Be(new ModelChangeOutcome("Model not changed.", subject + Because));
        f.Snapshot.Revision.Should().Be(0);
    }

    [Fact]
    public async Task OnlyOnDeviceMatchesAreConsideredSoAnOnlineNameNeedNotBeQualified()
    {
        await using var f = Restricted();
        var workflow = new ModelChangeWorkflow(f.Service, f.Profiles.Service);

        (await Review(f, workflow, new(ModelChangeKind.SessionModel, Name: "advertised fake model"))).Text
            .Should().Be("Use " + Local + " for this session?" + Prompt);
        workflow.Cancel();
        f.Profiles.Catalogue.FieldCatalogue = true;
        var list = await Review(f, workflow, new(ModelChangeKind.SessionModel, Name: "same inert label"));

        list.Title.Should().Be("Choose a model");
        list.Text.Should().Contain("3: Same inert label on On-device (Ollama).").And.NotContain("GitHub Copilot").And.NotContain("Claude");
    }

    [Fact]
    public async Task ResetReadbackSaysWhenTheAppDefaultIsAnOnlineServiceTheChatCantUse()
    {
        await using var f = Restricted();
        f.Profiles.Preferences.Value = new(ProviderService.Copilot, [Tuple(ProviderService.Copilot)]);
        f.Snapshot = f.Snapshot with { Desired = new(ProviderService.Local) };
        var workflow = new ModelChangeWorkflow(f.Service, f.Profiles.Service);

        (await Review(f, workflow, new(ModelChangeKind.SessionReset))).Text.Should().Be("Use the app defaults for this session? The app default, "
            + Copilot + ", isn't available because this session uses on-device models only." + Prompt);
        (await Confirm(f, workflow)).Text.Should().Be("This session now uses the app defaults.");
        f.Snapshot.Desired.Service.Should().BeNull();
    }

    [Fact]
    public async Task ResetToAnOnDeviceAppDefaultReadsBackNormally()
    {
        await using var f = Restricted();

        (await Review(f, new(f.Service, f.Profiles.Service), new(ModelChangeKind.SessionReset))).Text
            .Should().Be("Use the app defaults for this session? That is " + Local + "." + Prompt);
    }

    [Fact]
    public async Task AChatThatBecomesOnDeviceOnlyBeforeConfirmationKeepsItsModel()
    {
        await using var f = new Fixture(current: true);
        f.Modes.AllowHostedProcessingReview = false;
        f.Profiles.Preferences.Value = new(ProviderService.Local, [Tuple(ProviderService.Local), Tuple(ProviderService.Copilot)]);
        var workflow = new ModelChangeWorkflow(f.Service, f.Profiles.Service);
        (await Review(f, workflow, new(ModelChangeKind.SessionService, ProviderService.Copilot))).Text
            .Should().Be("Use " + Copilot + " for this session?" + Prompt);
        f.Modes.Mode = ModelProviderMode.LocalOnly;

        (await Confirm(f, workflow)).Should().Be(new ModelChangeOutcome("Model not changed.",
            "This session now uses on-device models only, so an online service can't be chosen for it. Nothing was changed."));
        (await Confirm(f, workflow)).Title.Should().Be("Nothing to confirm.");
        f.Snapshot.Revision.Should().Be(0);
        // The refused review released its draft.
        for (var index = 0; index < 64; index++) { f.Service.Discard(await f.Inspect()); }
    }

    [Fact]
    public async Task AModeChangeDuringTheCommitStopsAnOnlineChange()
    {
        await using var f = new Fixture(current: true);
        f.Modes.AllowHostedProcessingReview = false;
        f.Profiles.Preferences.Value = new(ProviderService.Local, [Tuple(ProviderService.Local), Tuple(ProviderService.Copilot)]);
        var workflow = new ModelChangeWorkflow(f.Service, f.Profiles.Service);
        await Review(f, workflow, new(ModelChangeKind.SessionService, ProviderService.Copilot));
        var observed = f.Modes.Calls;
        f.Modes.OnObserve = () => { if (f.Modes.Calls > observed) { f.Modes.Mode = ModelProviderMode.LocalOnly; } };

        await workflow.Invoking(value => Confirm(f, value)).Should().ThrowAsync<InvalidOperationException>();
        f.Snapshot.Revision.Should().Be(0);
    }

    [Fact]
    public async Task AdmissionClosingDuringTheCommitStopsTheChange()
    {
        await using var f = new Fixture(current: true);
        var workflow = new ModelChangeWorkflow(f.Service, f.Profiles.Service);
        await Review(f, workflow, new(ModelChangeKind.SessionService, ProviderService.Local));
        f.Profiles.Catalogue.AfterObservation = () => f.Eligible = false;

        await workflow.Invoking(value => Confirm(f, value)).Should().ThrowAsync<InvalidOperationException>();
        f.Snapshot.Revision.Should().Be(0);
    }
}

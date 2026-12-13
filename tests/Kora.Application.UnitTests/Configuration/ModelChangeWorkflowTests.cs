using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Core.Auditing;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Testing;

namespace Kora.Application.UnitTests.Configuration;

[Collection("Host tracing")]
public sealed class ModelChangeWorkflowTests
{
    [Fact]
    public async Task OnlineProcessingConfirmationDoesNotOutliveItsOriginalCallPolicy()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        f.Modes.Mode = Kora.Core.Dependencies.ModelProviderMode.LocalOnly;
        f.Profiles.Catalogue.OnlyService = ProviderService.Copilot;
        var workflow = Workflow(f);
        await Review(f, workflow, new(ModelChangeKind.SessionModel, Name: "exact-model"), RequestOrigin.ActivatedVoice);

        var result = await Confirm(f, workflow, RequestOrigin.ActivatedVoice, callOffset: 1);

        result.Title.Should().Be("Model not changed.");
        result.Text.Should().Contain("Online processing couldn't be confirmed for this input channel");
        f.Snapshot.Revision.Should().Be(0);
        f.Store.Tasks.Should().BeEmpty();
        (await Confirm(f, workflow, RequestOrigin.ActivatedVoice)).Title.Should().Be("Nothing to confirm.");
    }

    [Theory]
    [InlineData(RequestOrigin.LocalUi)]
    [InlineData(RequestOrigin.ActivatedVoice)]
    public async Task OnlineProcessingReviewNamesTheModelAndHistoryAndRequiresTheOriginalChannel(RequestOrigin origin)
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        f.Modes.Mode = Kora.Core.Dependencies.ModelProviderMode.LocalOnly;
        f.Profiles.Catalogue.OnlyService = ProviderService.Copilot;
        var workflow = Workflow(f);
        var command = new ModelChangeCommand(ModelChangeKind.SessionModel, Name: "exact-model");

        var review = await Review(f, workflow, command, origin);
        review.Text.Should().Contain("GitHub Copilot").And.Contain("earlier messages you wrote").And.Contain("Changing the model sends nothing");
        f.Snapshot.Revision.Should().Be(0);
        var wrong = origin == RequestOrigin.LocalUi ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi;
        (await Confirm(f, workflow, wrong)).Title.Should().Be("Model not changed.");
        f.Snapshot.Revision.Should().Be(0);
        await Review(f, workflow, command, origin);
        (await Confirm(f, workflow, origin)).Title.Should().Be("Model changed.");
        f.Snapshot.HostedProcessing.Should().Be(Kora.Core.Storage.SessionHostedProcessingAuthorization.AllowEligibleHistory);
        f.Profiles.Preferences.Writes.Should().Be(0);
    }

    private const string Prompt = " Say 'confirm model change' to apply, or 'cancel model change'.";
    private const string Fake = "On-device (Ollama) Advertised fake model with Provider-managed reasoning and Provider-managed context";

    private static ModelChangeWorkflow Workflow(SessionProviderProfileConfigurationTests.Fixture f) => new(f.Service, f.Profiles.Service);

    private static Task<ModelChangeOutcome> Review(SessionProviderProfileConfigurationTests.Fixture f, ModelChangeWorkflow workflow,
        ModelChangeCommand command, RequestOrigin origin = RequestOrigin.LocalUi, bool chat = true) =>
        workflow.ReviewAsync(command, chat ? f.Session.SessionId : null, origin, () => f.Eligible, f.Token);

    private static Task<ModelChangeOutcome> Confirm(SessionProviderProfileConfigurationTests.Fixture f, ModelChangeWorkflow workflow,
        RequestOrigin origin = RequestOrigin.LocalUi, long callOffset = 0, bool chat = true) =>
        workflow.ConfirmAsync(chat ? f.Session.SessionId : null, origin,
            origin == RequestOrigin.ActivatedVoice ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.TypedCommand,
            f.Profiles.Policy.Current.Revision + callOffset, f.Profiles.Policy, () => f.Eligible, f.Token);

    [Fact]
    public async Task ServiceChangeIsReadBackAndAppliedOnlyOnSeparateConfirmation()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        var workflow = Workflow(f);

        var review = await Review(f, workflow, new(ModelChangeKind.SessionService, ProviderService.Local));
        f.Snapshot.Revision.Should().Be(0);
        var applied = await Confirm(f, workflow);

        review.Should().Be(new ModelChangeOutcome("Confirm model change", "Use " + Fake + " for this session?" + Prompt, true));
        applied.Should().Be(new ModelChangeOutcome("Model changed.", "This session now uses " + Fake + "."));
        f.Snapshot.Desired.Service.Should().Be(ProviderService.Local);
        f.Snapshot.Desired.Binding.Should().BeNull();
        f.Profiles.Preferences.Writes.Should().Be(0);
        (await Confirm(f, workflow)).Title.Should().Be("Nothing to confirm.");
    }

    [Fact]
    public async Task UnresolvableAndUntargetedChangesAreRefusedWithReasons()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        var workflow = Workflow(f);

        (await Review(f, workflow, new(ModelChangeKind.SessionService, ProviderService.Claude))).Should().Be(new ModelChangeOutcome("Model not changed.",
            "Claude for this session isn't available because no default Claude model is saved. "
            + "Choose a Claude model in Settings, Providers. Say 'what Claude models are available' to hear them."));
        (await Review(f, workflow, new(ModelChangeKind.SessionReset), chat: false)).Title.Should().Be("Select a session first.");
        (await new ModelChangeWorkflow(null, null).ReviewAsync(new(ModelChangeKind.SessionReset), f.Session.SessionId, RequestOrigin.LocalUi,
            () => true, f.Token)).Title.Should().Be("Model change unavailable.");
        (await new ModelChangeWorkflow(null, null).ReviewAsync(new(ModelChangeKind.AppService, ProviderService.Claude), null, RequestOrigin.LocalUi,
            () => true, f.Token)).Text.Should().Be("AI service settings aren't available in this host.");
        f.Snapshot.Revision.Should().Be(0);
    }

    [Fact]
    public async Task ResetCancelAndChannelMismatchNeverWrite()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        var workflow = Workflow(f);

        (await Review(f, workflow, new(ModelChangeKind.SessionReset))).Text
            .Should().Be("Use the app defaults for this session? That is " + Fake + "." + Prompt);
        workflow.Cancel().Should().Be(new ModelChangeOutcome("Model change cancelled.", "Nothing was changed."));
        workflow.Cancel().Title.Should().Be("Nothing to cancel.");
        await Review(f, workflow, new(ModelChangeKind.SessionReset));
        (await Confirm(f, workflow, RequestOrigin.ActivatedVoice)).Text.Should().StartWith("Confirm a model change the same way");
        (await Confirm(f, workflow)).Title.Should().Be("Nothing to confirm.");
        await Review(f, workflow, new(ModelChangeKind.SessionReset));
        (await Confirm(f, workflow, chat: false)).Text.Should().Be("The session changed since the readback. Nothing was changed.");
        (await Confirm(f, workflow)).Title.Should().Be("Nothing to confirm.");
        await Review(f, workflow, new(ModelChangeKind.AppService, ProviderService.Claude));
        workflow.Cancel().Title.Should().Be("Model change cancelled.");
        f.Snapshot.Revision.Should().Be(0);
        f.Profiles.Preferences.Writes.Should().Be(0);
    }

    [Fact]
    public async Task ResettingToAnUnavailableAppDefaultSaysSoAndStillApplies()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture();
        var workflow = Workflow(f);

        (await Review(f, workflow, new(ModelChangeKind.SessionReset))).Text
            .Should().Be("Use the app defaults for this session? The app default isn't available right now." + Prompt);
        (await Confirm(f, workflow)).Text.Should().Be("This session now uses the app defaults.");
        f.Snapshot.Revision.Should().Be(1);
    }

    [Theory]
    [InlineData(null, "managed-effort")]
    [InlineData("exact effort", "exact-effort")]
    public async Task SpokenModelNamesResolveToOneExactModelAndKeepOrNameItsEffort(string? effort, string expected)
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        f.Profiles.Catalogue.FieldCatalogue = true;
        f.Profiles.Catalogue.OnlyService = ProviderService.Local;
        var workflow = Workflow(f);

        (await Review(f, workflow, new(ModelChangeKind.SessionModel, Name: "compatible model", Option: effort))).Pending.Should().BeTrue();
        await Confirm(f, workflow);

        f.Snapshot.Desired.Model.Should().Be(new ProviderChoiceId("compatible-model"));
        f.Snapshot.Desired.Reasoning.Should().Be(new ProviderChoiceId(expected));
        f.Snapshot.Desired.Context.Should().Be(new ProviderChoiceId("managed-window"));
    }

    [Theory]
    [InlineData("gemini", null, "No available service offers gemini. Say 'what AI services can I use' to hear what's available. Nothing was changed.")]
    [InlineData("same inert label", null, "Several models match same inert label. 1: Same inert label on On-device (Ollama). 2: Same inert label on On-device (Ollama). 3: Same inert label on On-device (Ollama). Say 'number' and a number, like 'number 1', or say the full name. Nothing was changed yet.")]
    [InlineData("compatible model", "turbo", "Say one of these effort levels for Same inert label: Same inert label, Same inert label. Nothing was changed.")]
    public async Task UnknownAmbiguousOrUnadvertisedNamesAreNeverGuessed(string name, string? effort, string expected)
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        f.Profiles.Catalogue.FieldCatalogue = true;
        f.Profiles.Catalogue.OnlyService = ProviderService.Local;

        (await Review(f, Workflow(f), new(ModelChangeKind.SessionModel, Name: name, Option: effort))).Text.Should().Be(expected);
        f.Snapshot.Revision.Should().Be(0);
    }

    [Fact]
    public async Task TheSameModelOnSeveralServicesIsAmbiguous()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);

        (await Review(f, Workflow(f), new(ModelChangeKind.SessionModel, Name: "advertised fake model"))).Text
            .Should().StartWith("Several models match advertised fake model. 1: Advertised fake model on On-device (Ollama). 2: Advertised fake model on GitHub Copilot.");
    }

    [Fact]
    public async Task AModelNeedingChoicesAsksInsteadOfPickingTheFirstOption()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture();
        f.Profiles.Catalogue.Status = ProviderCatalogueStatus.Current;
        f.Profiles.Catalogue.FieldCatalogue = true;
        f.Profiles.Catalogue.OnlyService = ProviderService.Local;

        (await Review(f, Workflow(f), new(ModelChangeKind.SessionModel, Name: "compatible model"))).Text
            .Should().StartWith("Same inert label needs a choice I won't make for you.");
        f.Snapshot.Revision.Should().Be(0);
    }

    [Fact]
    public async Task ACatalogueThatExpiresDuringPlanningIsReported()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        f.Profiles.Catalogue.OnlyService = ProviderService.Local;
        f.Profiles.Time.AfterRead = () =>
        {
            f.Profiles.Time.AfterRead = null;
            f.Profiles.Time.Now = f.Profiles.Catalogue.Expiry.AddMinutes(1);
        };

        (await Review(f, Workflow(f), new(ModelChangeKind.SessionModel, Name: "advertised fake model"))).Text
            .Should().StartWith("Advertised fake model isn't available because On-device (Ollama)'s model list is out of date.");
    }

    [Theory]
    [InlineData(ModelChangeKind.SessionEffort, "exact effort", "exact-effort", "managed-window")]
    [InlineData(ModelChangeKind.SessionContext, "exact window", "managed-effort", "exact-window")]
    public async Task EffortAndContextPhrasesChangeOnlyThatFieldOfTheChatsModel(ModelChangeKind kind, string option, string reasoning, string context)
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        f.Profiles.Catalogue.FieldCatalogue = true;
        var workflow = Workflow(f);

        (await Review(f, workflow, new(kind, Option: option))).Pending.Should().BeTrue();
        await Confirm(f, workflow);

        f.Snapshot.Desired.Model.Should().BeNull();
        (f.Snapshot.Desired.Reasoning?.Value).Should().Be(kind == ModelChangeKind.SessionEffort ? reasoning : null);
        (f.Snapshot.Desired.Context?.Value).Should().Be(kind == ModelChangeKind.SessionContext ? context : null);
    }

    [Theory]
    [InlineData(ModelChangeKind.SessionEffort, "Say one of these effort levels: Same inert label, Same inert label. Nothing was changed.")]
    [InlineData(ModelChangeKind.SessionContext, "Say one of these context sizes: Same inert label, Same inert label. Nothing was changed.")]
    public async Task UnadvertisedOptionsListTheChoices(ModelChangeKind kind, string expected)
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        f.Profiles.Catalogue.FieldCatalogue = true;

        (await Review(f, Workflow(f), new(kind, Option: "turbo"))).Text.Should().Be(expected);
    }

    [Fact]
    public async Task OptionPhrasesNeedAnAvailableChatModel()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture();

        (await Review(f, Workflow(f), new(ModelChangeKind.SessionEffort, Option: "high"))).Text
            .Should().StartWith("This session's model isn't available because");
    }

    [Fact]
    public async Task AFailureAfterInspectionDiscardsTheDraft()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        var reads = 0;
        f.Profiles.Time.AfterRead = () => { if (++reads == 2) { f.Eligible = false; } };

        await Workflow(f).Invoking(workflow => Review(f, workflow, new(ModelChangeKind.SessionService, ProviderService.Local)))
            .Should().ThrowAsync<InvalidOperationException>();
        f.Eligible = true;
        f.Profiles.Time.AfterRead = null;
        for (var index = 0; index < 64; index++) { f.Service.Discard(await f.Inspect()); }
    }

    [Fact]
    public async Task StaleSessionConfirmationThrowsWithoutWriting()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        var workflow = Workflow(f);
        await Review(f, workflow, new(ModelChangeKind.SessionService, ProviderService.Local));
        f.Snapshot = f.Snapshot with { Revision = 5 };

        await workflow.Invoking(value => Confirm(f, value)).Should().ThrowAsync<InvalidOperationException>();
        f.Snapshot.Desired.Service.Should().BeNull();
    }

    [Theory]
    [InlineData(ProviderService.Claude, "Make Claude your default AI service? It has no available default model yet.")]
    [InlineData(ProviderService.Local, "Make On-device (Ollama) your default AI service? Its default model is Advertised fake model.")]
    public async Task AppServiceChangesAreReadBackAndSavedOnConfirmation(ProviderService service, string question)
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        var workflow = Workflow(f);

        (await Review(f, workflow, new(ModelChangeKind.AppService, service))).Text.Should().Be(question + Prompt);
        (await Confirm(f, workflow)).Text.Should().Be("Your default AI service is now " + Kora.Application.Presentation.SettingsText.Service(service) + ".");

        f.Profiles.Preferences.Value!.Service.Should().Be(service);
        f.Snapshot.Revision.Should().Be(0);
    }

    [Theory]
    [InlineData("compatible model", "compatible-model", "managed-effort", "managed-window")]
    [InlineData("incompatible model", "incompatible-model", "other-effort", "other-window")]
    public async Task AppModelChangesKeepSavedOptionsOrUseTheOnlyAdvertisedOnes(string name, string model, string reasoning, string context)
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        f.Profiles.Catalogue.FieldCatalogue = true;
        f.Profiles.Catalogue.OnlyService = ProviderService.Local;
        var workflow = Workflow(f);

        (await Review(f, workflow, new(ModelChangeKind.AppModel, ProviderService.Local, name))).Text
            .Should().EndWith("your default On-device (Ollama) model? Your default service stays On-device (Ollama)." + Prompt);
        await Confirm(f, workflow);

        var saved = f.Profiles.Preferences.Value!.For(ProviderService.Local)!;
        ProviderProfileRules.SameChoice(saved,
            new ProviderProfileTuple(ProviderService.Local, new("account"), new(1), new(model), new(reasoning), new(context))).Should().BeTrue();
        saved.ModelBinding.Should().Be(TestModelBindings.For(model));
        ProviderProfileRules.IsSnapshotBound(saved).Should().BeFalse();
    }

    [Theory]
    [InlineData(ProviderService.Claude, "x", "Claude's model list isn't available because Claude isn't available to me yet. Choose another service.")]
    [InlineData(ProviderService.Local, "gemini", "On-device (Ollama) doesn't offer gemini. Nothing was changed.")]
    [InlineData(ProviderService.Local, "same inert label", "Several models match same inert label. 1: Same inert label. 2: Same inert label. 3: Same inert label. Say 'number' and a number, like 'number 1', or say the full name. Nothing was changed yet.")]
    public async Task AppModelNamesThatCannotBeResolvedAreRefused(ProviderService service, string name, string expected)
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        f.Profiles.Catalogue.FieldCatalogue = true;
        f.Profiles.Catalogue.OnlyService = ProviderService.Local;

        (await Review(f, Workflow(f), new(ModelChangeKind.AppModel, service, name))).Text.Should().Be(expected);
        f.Profiles.Preferences.Writes.Should().Be(0);
    }

    [Theory]
    [InlineData("split model", "Make On-device (Ollama) Split model with Effort and Split window your default")]
    [InlineData("wide model", "Choose Wide model's effort level and context size in Settings, Providers. Nothing was changed.")]
    public async Task AppModelsKeepSavedOptionsOnlyWhenBothAreOfferedOtherwiseNeedSingleOptions(string name, string expected)
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        f.Profiles.Catalogue.OnlyService = ProviderService.Local;
        static ProviderProfileOption Effort(string id) => new(new(id), string.Equals(id, "managed-effort", StringComparison.Ordinal) ? "Effort" : "Solo", false);
        static ProviderProfileOption Window(string id, string label) => new(new(id), label, false, 4096);
        f.Profiles.Catalogue.Models = selection =>
        [
            new(new("exact-model"), "Exact model", selection, [Effort("managed-effort")], [Window("managed-window", "Window")],
                TestModelBindings.For("exact-model")),
            new(new("split-model"), "Split model", selection with { Model = new(Guid.Parse("33333333-3333-3333-3333-333333333333")) },
                [Effort("managed-effort")], [Window("split-window", "Split window")], TestModelBindings.For("split-model")),
            new(new("wide-model"), "Wide model", selection with { Model = new(Guid.Parse("44444444-4444-4444-4444-444444444444")) },
                [Effort("solo-effort")], [Window("a-window", "A"), Window("b-window", "B")], TestModelBindings.For("wide-model")),
        ];

        (await Review(f, Workflow(f), new(ModelChangeKind.AppModel, ProviderService.Local, name))).Text.Should().StartWith(expected);
        f.Profiles.Preferences.Writes.Should().Be(0);
    }

    [Fact]
    public async Task AppModelsNeedingChoicesPointToSettings()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture();
        f.Profiles.Catalogue.Status = ProviderCatalogueStatus.Current;
        f.Profiles.Catalogue.FieldCatalogue = true;
        f.Profiles.Catalogue.OnlyService = ProviderService.Local;

        (await Review(f, Workflow(f), new(ModelChangeKind.AppModel, ProviderService.Local, "compatible model"))).Text
            .Should().Be("Choose Same inert label's effort level and context size in Settings, Providers. Nothing was changed.");
    }

    [Fact]
    public async Task ADeniedAppWriteReportsThatNothingWasSaved()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        var workflow = Workflow(f);
        await Review(f, workflow, new(ModelChangeKind.AppService, ProviderService.Claude), RequestOrigin.ActivatedVoice);

        (await Confirm(f, workflow, RequestOrigin.ActivatedVoice, callOffset: 1)).Should()
            .Be(new ModelChangeOutcome("Model not changed.", "The default wasn't saved. Nothing else changed."));
        f.Profiles.Preferences.Writes.Should().Be(0);
    }

    private static async Task Suggest(SessionProviderProfileConfigurationTests.Fixture f, string input)
    {
        using var turn = SessionModelToolTests.Turn(f);
        (await SessionModelToolTests.Invoke(f, Kora.Core.Tools.ProviderSettingsTools.SessionPropose, input)).Outcome
            .Should().Be(Kora.Core.Tools.CapabilityOutcome.Succeeded);
    }

    [Fact]
    public async Task AToolSuggestionIsReadBackAndAppliedOnlyAfterOriginalReviewAndSeparateConfirmation()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        var workflow = Workflow(f);
        await Suggest(f, """{"service":"Claude","model":"exact-model","account":"account","binding":1}""");

        (await Confirm(f, workflow)).Title.Should().Be("Nothing to confirm.");
        f.Snapshot.Revision.Should().Be(0);
        var review = await Review(f, workflow, new(ModelChangeKind.ReviewSuggestion));
        f.Service.HasSuggestion(f.Session.SessionId).Should().BeFalse();
        f.Snapshot.Revision.Should().Be(0);
        var applied = await Confirm(f, workflow);

        const string claude = "Claude Advertised fake model with Provider-managed reasoning and Provider-managed context";
        review.Should().Be(new ModelChangeOutcome("Confirm model change", "Use " + claude + " for this session?" + Prompt, true));
        applied.Should().Be(new ModelChangeOutcome("Model changed.", "This session now uses " + claude + "."));
        f.Snapshot.Revision.Should().Be(1);
        ProviderProfileRules.SameChoice(f.Snapshot.Desired.Binding, new ProviderProfileTuple(ProviderService.Claude, new("account"), new(1),
            new("exact-model"), new("managed-effort"), new("managed-window"))).Should().BeTrue();
        f.Snapshot.Desired.Binding!.ModelBinding.Should().Be(TestModelBindings.For("exact-model"));
        ProviderProfileRules.IsSnapshotBound(f.Snapshot.Desired.Binding).Should().BeFalse();
        f.Profiles.Preferences.Writes.Should().Be(0);
        (await Review(f, workflow, new(ModelChangeKind.ReviewSuggestion))).Should()
            .Be(new ModelChangeOutcome("Nothing to review.", "No model suggestion is waiting for this session. Nothing was changed."));
    }

    [Fact]
    public async Task AResetSuggestionUsesTheSpokenResetReadback()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        f.Snapshot = f.Snapshot with { Desired = new(ProviderService.Local) };
        var workflow = Workflow(f);
        await Suggest(f, """{"reset":true}""");

        (await Review(f, workflow, new(ModelChangeKind.ReviewSuggestion))).Text
            .Should().Be("Use the app defaults for this session? That is " + Fake + "." + Prompt);
        await Confirm(f, workflow);

        f.Snapshot.Desired.Service.Should().BeNull();
        f.Snapshot.Revision.Should().Be(1);
    }

    [Theory]
    [InlineData("policy")]
    [InlineData("app")]
    [InlineData("catalogue")]
    [InlineData("unavailable")]
    [InlineData("expired")]
    public async Task AStaleSuggestionIsRefusedAndConsumedWithoutWriting(string change)
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        var workflow = Workflow(f);
        await Suggest(f, """{"service":"Claude","model":"exact-model","account":"account","binding":1}""");
        if (change is "policy") { f.Snapshot = f.Snapshot with { Revision = 3 }; }
        if (change is "app") { f.Profiles.Preferences.Value = new(ProviderService.Claude, f.Profiles.Preferences.Value!.Tuples); }
        if (change is "catalogue") { f.Profiles.Catalogue.BindingVariant = "changed"; }
        if (change is "unavailable") { f.Profiles.Catalogue.OnlyService = ProviderService.Local; }
        if (change is "expired") { f.Profiles.Time.Now = DateTimeOffset.UnixEpoch.AddMinutes(5); }

        var outcome = await Review(f, workflow, new(ModelChangeKind.ReviewSuggestion));

        outcome.Title.Should().Be(change is "expired" ? "Nothing to review." : "Model not changed.");
        if (change is not "expired") { outcome.Text.Should().StartWith("The suggestion is out of date"); }
        f.Service.HasSuggestion(f.Session.SessionId).Should().BeFalse();
        (await Confirm(f, workflow)).Title.Should().Be("Nothing to confirm.");
        f.Snapshot.Revision.Should().Be(change is "policy" ? 3 : 0);
        f.Snapshot.Desired.Should().BeSameAs(SessionProviderOverrides.Inherit);
    }

    [Fact]
    public async Task AnUnrelatedCatalogueRevisionKeepsTheModelBoundSuggestionReviewable()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        var workflow = Workflow(f);
        await Suggest(f, """{"service":"Claude","model":"exact-model","account":"account","binding":1}""");
        f.Profiles.Catalogue.Revision = 2;

        (await Review(f, workflow, new(ModelChangeKind.ReviewSuggestion))).Pending.Should().BeTrue();
        (await Confirm(f, workflow)).Title.Should().Be("Model changed.");
        f.Snapshot.Desired.Binding!.ModelBinding.Should().Be(TestModelBindings.For("exact-model"));
    }

    [Fact]
    public async Task ASuggestionCanOnlyBeReviewedInTheChatThatProposedIt()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        var workflow = Workflow(f);
        await Suggest(f, """{"service":"Local"}""");

        (await workflow.ReviewAsync(new(ModelChangeKind.ReviewSuggestion), f.SourceSnapshot.Session.SessionId, RequestOrigin.LocalUi,
            () => f.Eligible, f.Token)).Title.Should().Be("Nothing to review.");
        (await Review(f, workflow, new(ModelChangeKind.ReviewSuggestion), chat: false)).Title.Should().Be("Select a session first.");
        (await new ModelChangeWorkflow(null, null).ReviewAsync(new(ModelChangeKind.ReviewSuggestion), f.Session.SessionId,
            RequestOrigin.LocalUi, () => true, f.Token)).Title.Should().Be("Model change unavailable.");
        f.Service.HasSuggestion(f.Session.SessionId).Should().BeTrue();
        (await Review(f, workflow, new(ModelChangeKind.ReviewSuggestion), RequestOrigin.ActivatedVoice)).Pending.Should().BeTrue();
        (await Confirm(f, workflow)).Text.Should().StartWith("Confirm a model change the same way");
        f.Snapshot.Revision.Should().Be(0);
        f.SourceSnapshot.Revision.Should().Be(0);
    }

    [Fact]
    public async Task AFailedSuggestionReviewDiscardsItsDraft()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        await Suggest(f, """{"service":"Local"}""");
        var held = new List<SessionProviderDraft>();
        for (var index = 0; index < 63; index++) { held.Add(await f.Inspect()); }

        await Workflow(f).Invoking(workflow => Review(f, workflow, new(ModelChangeKind.ReviewSuggestion)))
            .Should().ThrowAsync<InvalidOperationException>();

        f.Service.Discard(await f.Inspect());
        held.ForEach(f.Service.Discard);
        f.Snapshot.Revision.Should().Be(0);
    }
}

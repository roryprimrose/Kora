using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Microsoft.Extensions.Logging.Abstractions;
using Fixture = Kora.Application.UnitTests.Configuration.SessionProviderProfileConfigurationTests.Fixture;

namespace Kora.Application.UnitTests.Configuration;

/// <summary>Numbered model lists: answers are bound to the exact presented entries, channel, chat and lifetime.</summary>
[Collection("Host tracing")]
public sealed class ModelChangeListTests
{
    private const string Prompt = " Say 'confirm model change' to apply, or 'cancel model change'.";
    private const string ListChanged = "That model changed since the list was read. Say the model name again. Nothing was changed.";
    private const string Same = "On-device (Ollama) Same inert label with Same inert label and Same inert label";

    private static Fixture Listed(ProviderService service = ProviderService.Local)
    {
        var f = new Fixture(current: true);
        f.Profiles.Catalogue.FieldCatalogue = true;
        f.Profiles.Catalogue.OnlyService = service;
        return f;
    }

    private static Task<ModelChangeOutcome> Review(Fixture f, ModelChangeWorkflow workflow, ModelChangeCommand command,
        RequestOrigin origin = RequestOrigin.LocalUi, HostId<SessionIdentity>? chat = null) =>
        workflow.ReviewAsync(command, chat ?? f.Session.SessionId, origin, () => f.Eligible, f.Token);

    private static Task<ModelChangeOutcome> List(Fixture f, ModelChangeWorkflow workflow, string name = "same inert label") =>
        Review(f, workflow, new(ModelChangeKind.SessionModel, Name: name));

    private static Task<ModelChangeOutcome> Choose(Fixture f, ModelChangeWorkflow workflow, int number,
        RequestOrigin origin = RequestOrigin.LocalUi, HostId<SessionIdentity>? chat = null) =>
        Review(f, workflow, new(ModelChangeKind.ChooseListed, Number: number), origin, chat);

    private static Task<ModelChangeOutcome> Confirm(Fixture f, ModelChangeWorkflow workflow, HostId<SessionIdentity>? chat = null) =>
        workflow.ConfirmAsync(chat ?? f.Session.SessionId, RequestOrigin.LocalUi, Kora.Core.Auditing.SecurityAuditInitiator.TypedCommand,
            f.Profiles.Policy.Current.Revision, f.Profiles.Policy, () => f.Eligible, f.Token);

    [Fact]
    public async Task ANumberContinuesToTheReadbackOfThatPinnedFirstEntryAndNeedsSeparateConfirmation()
    {
        await using var f = Listed();
        var pins = new PinnedModelService(new PinnedModelPreferencesFake(), NullLogger<PinnedModelService>.Instance);
        pins.Pin(ProviderService.Local, new("incompatible-model"));
        var workflow = new ModelChangeWorkflow(f.Service, f.Profiles.Service, pins);

        var list = await List(f, workflow);
        workflow.HasList.Should().BeTrue();
        var review = await Choose(f, workflow, 1);
        workflow.HasList.Should().BeFalse();
        f.Snapshot.Revision.Should().Be(0);
        await Confirm(f, workflow);

        list.Should().Be(new ModelChangeOutcome("Choose a model", "Several models match same inert label. 1: Same inert label on On-device (Ollama). "
            + "2: Same inert label on On-device (Ollama). 3: Same inert label on On-device (Ollama). Say 'number' and a number, like 'number 1', "
            + "or say the full name. Nothing was changed yet.", true));
        review.Should().Be(new ModelChangeOutcome("Confirm model change", "Use " + Same + " for this session?" + Prompt, true));
        f.Snapshot.Desired.Model.Should().Be(new ProviderChoiceId("incompatible-model"));
    }

    [Fact]
    public async Task OnlyOneSpokenPageIsNumberedAndAnOutOfRangeNumberKeepsTheList()
    {
        await using var f = new Fixture(current: true);
        f.Profiles.Catalogue.LargeCatalogue = true;
        f.Profiles.Catalogue.OnlyService = ProviderService.Local;
        var workflow = new ModelChangeWorkflow(f.Service, f.Profiles.Service);

        (await List(f, workflow, new string('m', 256))).Text.Should().Contain("6: " + new string('M', 256) + " on On-device (Ollama). "
            + "58 more match; say the full name for those.");
        (await Choose(f, workflow, 7)).Should().Be(new ModelChangeOutcome("Model not changed.",
            "Say a number from 1 to 6, or the full name. Nothing was changed."));
        workflow.HasList.Should().BeTrue();
        (await Choose(f, workflow, 6)).Text.Should().StartWith(new string('M', 256) + " needs a choice I won't make for you.");
        f.Snapshot.Revision.Should().Be(0);
    }

    [Theory]
    [InlineData("channel", "Answer the model list the same way you asked for it. Nothing was changed.")]
    [InlineData("session", "The session changed since the model list was read. Nothing was changed.")]
    [InlineData("expired", "That model list has expired. Say the model name again. Nothing was changed.")]
    public async Task StaleOrMisdirectedNumbersAreRefusedAndRetireTheList(string change, string expected)
    {
        await using var f = Listed();
        var workflow = new ModelChangeWorkflow(f.Service, f.Profiles.Service);
        await List(f, workflow);
        if (change is "expired") { f.Profiles.Time.Now = DateTimeOffset.UnixEpoch.Add(ModelChangeWorkflow.ListLifetime); }

        var outcome = await Choose(f, workflow, 1, change is "channel" ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi,
            change is "session" ? f.SourceSnapshot.Session.SessionId : null);

        outcome.Should().Be(new ModelChangeOutcome("Model not changed.", expected));
        workflow.HasList.Should().BeFalse();
        (await Choose(f, workflow, 1)).Should().Be(new ModelChangeOutcome("Nothing to choose.", "No model list is waiting. Nothing was changed."));
        f.Snapshot.Revision.Should().Be(0);
    }

    [Theory]
    [InlineData("binding")]
    [InlineData("removed")]
    public async Task AListedModelThatChangedBeforeTheAnswerIsRefused(string change)
    {
        await using var f = Listed();
        var workflow = new ModelChangeWorkflow(f.Service, f.Profiles.Service);
        await List(f, workflow);
        if (change is "binding") { f.Profiles.Catalogue.BindingVariant = "changed"; }
        else { f.Profiles.Catalogue.OnlyService = ProviderService.Claude; }

        (await Choose(f, workflow, 2)).Should().Be(new ModelChangeOutcome("Model not changed.", ListChanged));
        workflow.HasList.Should().BeFalse();
        f.Snapshot.Revision.Should().Be(0);
    }

    [Fact]
    public async Task AnOnlineEntryChosenAfterTheChatBecameOnDeviceOnlyIsRefused()
    {
        await using var f = Listed(ProviderService.Copilot);
        f.Modes.AllowHostedProcessingReview = false;
        var workflow = new ModelChangeWorkflow(f.Service, f.Profiles.Service);
        (await List(f, workflow)).Text.Should().Contain("1: Same inert label on GitHub Copilot.");
        f.Modes.Mode = Kora.Core.Dependencies.ModelProviderMode.LocalOnly;

        (await Choose(f, workflow, 1)).Text.Should().StartWith("Same inert label isn't available because this session uses on-device models only.");
        f.Snapshot.Revision.Should().Be(0);
    }

    [Fact]
    public async Task ANameIsResolvedAgainstTheWholeCurrentCatalogueNotJustTheList()
    {
        await using var f = Listed();
        var workflow = new ModelChangeWorkflow(f.Service, f.Profiles.Service);
        await List(f, workflow);
        // A list-bound answer would be refused after this change; a name uses the current catalogue instead.
        f.Profiles.Catalogue.BindingVariant = "changed";

        (await Review(f, workflow, new(ModelChangeKind.SessionModel, Name: "compatible model"))).Title.Should().Be("Confirm model change");
        workflow.HasList.Should().BeFalse();
        await Confirm(f, workflow);
        f.Snapshot.Desired.Model.Should().Be(new ProviderChoiceId("compatible-model"));
    }

    [Fact]
    public async Task AnExpiredListNoLongerWaitsForANumber()
    {
        await using var f = Listed();
        var workflow = new ModelChangeWorkflow(f.Service, f.Profiles.Service);
        await List(f, workflow);
        await Review(f, workflow, new(ModelChangeKind.AppModel, ProviderService.Local, "same inert label"));
        workflow.HasList.Should().BeTrue();

        f.Profiles.Time.Now = DateTimeOffset.UnixEpoch.Add(ModelChangeWorkflow.ListLifetime);

        workflow.HasList.Should().BeFalse();
    }

    [Fact]
    public async Task AppDefaultListsAreAnsweredByNumberWhicheverChatIsInFront()
    {
        await using var f = Listed();
        var workflow = new ModelChangeWorkflow(f.Service, f.Profiles.Service);
        var app = new ModelChangeCommand(ModelChangeKind.AppModel, ProviderService.Local, "same inert label");

        (await Review(f, workflow, app)).Text.Should().StartWith("Several models match same inert label. 1: Same inert label. 2:");
        (await Choose(f, workflow, 3, chat: f.SourceSnapshot.Session.SessionId)).Text
            .Should().StartWith("Make " + Same + " your default On-device (Ollama) model?");
        (await Confirm(f, workflow)).Title.Should().Be("Model changed.");
        f.Profiles.Preferences.Value!.For(ProviderService.Local)!.Model.Should().Be(new ProviderChoiceId("incompatible-model"));
    }

    [Theory]
    [InlineData("binding")]
    [InlineData("expired")]
    public async Task AppDefaultListsAreRefusedOnceStaleOrChanged(string change)
    {
        await using var f = Listed();
        var workflow = new ModelChangeWorkflow(f.Service, f.Profiles.Service);
        await Review(f, workflow, new(ModelChangeKind.AppModel, ProviderService.Local, "same inert label"));
        if (change is "binding") { f.Profiles.Catalogue.BindingVariant = "changed"; }
        else { f.Profiles.Time.Now = DateTimeOffset.UnixEpoch.Add(ModelChangeWorkflow.ListLifetime); }

        (await Choose(f, workflow, 1)).Text.Should().Be(change is "binding" ? ListChanged
            : "That model list has expired. Say the model name again. Nothing was changed.");
        f.Profiles.Preferences.Writes.Should().Be(0);
    }

    [Fact]
    public async Task CancelAndConfirmRetireAWaitingList()
    {
        await using var f = Listed();
        var workflow = new ModelChangeWorkflow(f.Service, f.Profiles.Service);

        await List(f, workflow);
        workflow.Cancel().Should().Be(new ModelChangeOutcome("Model change cancelled.", "Nothing was changed."));
        workflow.HasList.Should().BeFalse();
        await List(f, workflow);
        (await Confirm(f, workflow)).Title.Should().Be("Nothing to confirm.");
        workflow.HasList.Should().BeFalse();
        f.Snapshot.Revision.Should().Be(0);
    }
}

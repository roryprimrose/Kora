using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Application.UnitTests.Configuration;
using Kora.Core.Auditing;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Storage;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Fact]
    public async Task RequestOnlyReviewRetiresPersistentModelReviewWithoutApplyingItsSettings()
    {
        var (f, policy) = await ModelChangeHostAsync();
        await using var admission = f.OutputAdmission;
        await using var _ = policy;
        await f.RunAsync("use on-device for this session");
        f.ViewModel.ResponseTitle.Should().Be("Confirm model change");
        var invoked = false;
        f.ViewModel.BindRequestOnlyModelCommands((command, _, eligible, _, _) =>
        {
            command.Kind.Should().Be(ModelChangeKind.RequestOnly);
            eligible().Should().BeTrue();
            invoked = true;
            return Task.CompletedTask;
        });

        await f.RunAsync("use exact-model for this request only");
        invoked.Should().BeTrue();
        await f.RunAsync("confirm model change");

        f.ViewModel.ResponseTitle.Should().Be("Nothing to confirm.");
        policy.Snapshot.Revision.Should().Be(0);
        f.ProfilePreferences.Writes.Should().Be(0);
    }

    [Theory]
    [InlineData(true, false, SecurityAuditInitiator.TypedCommand)]
    [InlineData(false, true, SecurityAuditInitiator.LocalUser)]
    [InlineData(true, true, SecurityAuditInitiator.System)]
    public async Task RequestOnlyModelCommandsNeedOriginalUserForegroundAndNativeOwner(bool foreground, bool bound,
        SecurityAuditInitiator initiator)
    {
        var (f, policy) = await ModelChangeHostAsync();
        await using var admission = f.OutputAdmission;
        await using var _ = policy;
        var invoked = false;
        if (!foreground) { f.ViewModel.PublishForegroundConversationTarget(null); }
        if (bound)
        {
            f.ViewModel.BindRequestOnlyModelCommands((_, _, _, _, _) =>
            { invoked = true; return Task.CompletedTask; });
        }
        await f.ViewModel.ExecuteModelChangeAsync(new(ModelChangeKind.RequestOnly, Name: "exact-model"), initiator,
            TestContext.Current.CancellationToken);
        invoked.Should().BeFalse();
        f.ViewModel.ResponseBody.Should().Contain("Open a conversation").And.Contain("Nothing was sent");
        policy.Snapshot.Revision.Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RequestOnlyCommandsReachNativeOwnerWithOriginalChannelAndFreshEligibility(bool voice)
    {
        var (f, policy) = await ModelChangeHostAsync(voice: voice);
        await using var admission = f.OutputAdmission;
        await using var _ = policy;
        var kinds = new List<ModelChangeKind>();
        Func<bool>? captured = null;
        f.ViewModel.BindRequestOnlyModelCommands(async (command, origin, eligible, readback, token) =>
        {
            origin.Should().Be(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
            eligible().Should().BeTrue();
            captured = eligible;
            kinds.Add(command.Kind);
            if (voice) { await readback!("Exact request-only model review", eligible, token); }
            else { readback.Should().BeNull(); }
        });
        foreach (var phrase in new[] { "use exact-model for this request only", "confirm request model", "cancel request model" })
        {
            if (voice) { await f.RaiseActivatedTranscriptAsync("Kora, " + phrase, 1); }
            else { await f.RunAsync(phrase); }
        }
        kinds.Should().Equal(ModelChangeKind.RequestOnly, ModelChangeKind.RequestConfirm, ModelChangeKind.RequestCancel);
        policy.Snapshot.Revision.Should().Be(0);
        f.ViewModel.Dispose();
        captured!().Should().BeFalse();
    }

    private static async Task<(Fixture View, SessionProviderProfileConfigurationTests.Fixture Policy)> ModelChangeHostAsync(
        bool voice = false, bool appProfiles = false)
    {
        var f = new Fixture(enableQuestionReplies: voice, enableProviderProfiles: appProfiles);
        var policy = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        f.ViewModel.BindSessionProviderProfiles(policy.Service);
        if (voice)
        {
            f.VoiceConsent.Consent = true;
            f.Voice.Microphones = [new("mic", "Synthetic headset")];
            f.Voice.DefaultMicrophoneId = "mic";
            f.ViewModel.BindVoiceOwnershipGate(static () => true);
        }
        await f.ViewModel.InitializeAsync();
        f.ViewModel.PublishForegroundConversationTarget(new(new SessionWorkspaceEntry(policy.Session, null), static () => true));
        return (f, policy);
    }

    [Fact]
    public async Task ANumberedListIsAnsweredByNumberOnlyWhileItWaits()
    {
        var (f, policy) = await ModelChangeHostAsync();
        await using var admission = f.OutputAdmission;
        await using var _ = policy;
        policy.Profiles.Catalogue.FieldCatalogue = true;
        policy.Profiles.Catalogue.OnlyService = ProviderService.Local;

        await f.RunAsync("number two");
        f.ViewModel.ResponseTitle.Should().NotBe("Nothing to choose.", "without a waiting list a number is not a model answer");
        await f.RunAsync("use same inert label for this session");
        f.ViewModel.ResponseTitle.Should().Be("Choose a model");
        f.ViewModel.ResponseBody.Should().StartWith("Several models match same inert label. 1: Same inert label on On-device (Ollama).");
        await f.RunAsync("option 2");
        f.ViewModel.ResponseTitle.Should().Be("Confirm model change");
        policy.Snapshot.Revision.Should().Be(0);
        await f.RunAsync("confirm model change");

        f.ViewModel.ResponseTitle.Should().Be("Model changed.");
        policy.Snapshot.Desired.Model.Should().Be(new ProviderChoiceId("compatible-model"));
        await f.RunAsync("number one");
        f.ViewModel.ResponseTitle.Should().NotBe("Nothing to choose.");
        policy.Snapshot.Revision.Should().Be(1);
    }

    [Fact]
    public async Task AnExpiredListLeavesNumberPhrasesToOtherInput()
    {
        var (f, policy) = await ModelChangeHostAsync();
        await using var admission = f.OutputAdmission;
        await using var _ = policy;
        policy.Profiles.Catalogue.FieldCatalogue = true;
        policy.Profiles.Catalogue.OnlyService = ProviderService.Local;
        await f.RunAsync("use same inert label for this session");
        f.ViewModel.ResponseTitle.Should().Be("Choose a model");

        policy.Profiles.Time.Now = DateTimeOffset.UnixEpoch.Add(ModelChangeWorkflow.ListLifetime);
        await f.RunAsync("option 2");

        f.ViewModel.ResponseTitle.Should().NotBe("Model not changed.");
        f.ViewModel.ResponseBody.Should().NotContain("model list");
        policy.Snapshot.Revision.Should().Be(0);
    }

    [Fact]
    public async Task ASpokenListIsReadBackCompletelyAndAnsweredOnlyByVoice()
    {
        var (f, policy) = await ModelChangeHostAsync(voice: true);
        await using var admission = f.OutputAdmission;
        await using var _ = policy;
        policy.Profiles.Catalogue.FieldCatalogue = true;
        policy.Profiles.Catalogue.OnlyService = ProviderService.Local;

        await f.RaiseActivatedTranscriptAsync("Kora, use same inert label for this session", 1);
        f.TextToSpeech.SpokenText.Should().StartWith("Several models match same inert label. 1:").And.EndWith("Nothing was changed yet.");
        await f.RunAsync("number three");

        f.ViewModel.ResponseBody.Should().Be("Answer the model list the same way you asked for it. Nothing was changed.");
        policy.Snapshot.Revision.Should().Be(0);
    }

    [Fact]
    public async Task TypedModelChangeIsReviewedThenAppliedBySeparateConfirmation()
    {
        var (f, policy) = await ModelChangeHostAsync(appProfiles: true);
        await using var admission = f.OutputAdmission;
        await using var _ = policy;

        await f.RunAsync("use on-device for this session");
        f.ViewModel.ResponseTitle.Should().Be("Confirm model change");
        policy.Snapshot.Revision.Should().Be(0);
        await f.RunAsync("confirm model change");

        f.ViewModel.ResponseTitle.Should().Be("Model changed.");
        policy.Snapshot.Desired.Service.Should().Be(ProviderService.Local);
        policy.Store.Tasks.Should().OnlyContain(task => task.Request.Origin == Kora.Core.Hosting.RequestOrigin.LocalUi);
    }

    [Fact]
    public async Task SpokenModelChangeIsReadBackCompletelyBeforeASpokenConfirmation()
    {
        var (f, policy) = await ModelChangeHostAsync(voice: true);
        await using var admission = f.OutputAdmission;
        await using var _ = policy;

        await f.RaiseActivatedTranscriptAsync("Kora, use on-device for this session", 1);
        f.TextToSpeech.SpokenText.Should().StartWith("Use On-device (Ollama) Advertised fake model").And.EndWith("or 'cancel model change'.");
        f.ViewModel.Transcript.Should().Be(f.TextToSpeech.SpokenText);
        policy.Snapshot.Revision.Should().Be(0);
        await f.RaiseActivatedTranscriptAsync("Kora, confirm model change", 1);

        f.ViewModel.ResponseTitle.Should().Be("Model changed.");
        policy.Snapshot.Desired.Service.Should().Be(ProviderService.Local);
        policy.Store.Tasks.Should().Contain(task => task.Request.Origin == Kora.Core.Hosting.RequestOrigin.ActivatedVoice);
    }

    [Fact]
    public async Task ForbiddenReadbackRetiresTheSpokenReview()
    {
        var (f, policy) = await ModelChangeHostAsync(voice: true);
        await using var admission = f.OutputAdmission;
        await using var _ = policy;
        f.ViewModel.DefaultResponseMode = Kora.Core.Voice.ResponseOutputMode.VisualOnly;

        await f.RaiseActivatedTranscriptAsync("Kora, use on-device for this session", 1);
        f.ViewModel.ResponseTitle.Should().Be("Model not changed.");
        f.ViewModel.ResponseBody.Should().EndWith(" Nothing was changed.");
        await f.RaiseActivatedTranscriptAsync("Kora, confirm model change", 1);

        f.ViewModel.ResponseTitle.Should().Be("Nothing to confirm.");
        policy.Snapshot.Revision.Should().Be(0);
    }

    [Fact]
    public async Task AFailedConfirmationAsksForInspectionAndRebindingRetiresReviews()
    {
        var (f, policy) = await ModelChangeHostAsync();
        await using var admission = f.OutputAdmission;
        await using var _ = policy;

        await f.RunAsync("use on-device for this session");
        policy.Snapshot = policy.Snapshot with { Revision = 7 };
        await f.RunAsync("confirm model change");
        f.ViewModel.ResponseTitle.Should().Be("Model not changed.");
        f.ViewModel.ResponseBody.Should().EndWith("Check the session's model and Settings before trying again; nothing was retried.");

        await f.RunAsync("use the app default for this session");
        f.ViewModel.BindSessionProviderProfiles(policy.Service);
        await f.RunAsync("confirm model change");
        f.ViewModel.ResponseTitle.Should().Be("Nothing to confirm.");

        f.ViewModel.Dispose();
        await f.ViewModel.ExecuteModelChangeAsync(new(ModelChangeKind.SessionReset), SecurityAuditInitiator.TypedCommand,
            TestContext.Current.CancellationToken);
        policy.Snapshot.Revision.Should().Be(7);
    }

    [Fact]
    public async Task AppDefaultChangesNeedNoChatAndCancelRetiresTheReview()
    {
        var (f, policy) = await ModelChangeHostAsync(appProfiles: true);
        await using var admission = f.OutputAdmission;
        await using var _ = policy;
        f.ViewModel.PublishForegroundConversationTarget(null);

        await f.RunAsync("use Claude by default");
        f.ViewModel.ResponseBody.Should().StartWith("Make Claude your default AI service? It has no available default model yet.");
        await f.RunAsync("cancel model change");

        f.ViewModel.ResponseTitle.Should().Be("Model change cancelled.");
        f.ProfilePreferences.Writes.Should().Be(0);
    }

    [Fact]
    public async Task ATypedReviewOfAModelSuggestionReadsItBackAndOnlyConfirmationApplies()
    {
        var (f, policy) = await ModelChangeHostAsync();
        await using var admission = f.OutputAdmission;
        await using var _ = policy;
        using (SessionModelToolTests.Turn(policy))
        {
            await SessionModelToolTests.Invoke(policy, Kora.Core.Tools.ProviderSettingsTools.SessionPropose, """{"service":"Local"}""");
        }

        await f.RunAsync("which model is this session using?");
        f.ViewModel.ResponseBody.Should().EndWith(Kora.Application.Presentation.ModelSelectionText.SuggestionWaiting);
        await f.RunAsync("review model suggestion");
        f.ViewModel.ResponseTitle.Should().Be("Confirm model change");
        f.ViewModel.ResponseBody.Should().StartWith("Use On-device (Ollama) Advertised fake model");
        policy.Snapshot.Revision.Should().Be(0);
        await f.RunAsync("confirm model change");
        f.ViewModel.ResponseTitle.Should().Be("Model changed.");
        policy.Snapshot.Desired.Service.Should().Be(ProviderService.Local);
        await f.RunAsync("which model is this session using?");
        f.ViewModel.ResponseBody.Should().NotContain("suggested");
        await f.RunAsync("review model suggestion");
        f.ViewModel.ResponseTitle.Should().Be("Nothing to review.");
        policy.Snapshot.Revision.Should().Be(1);
    }

    [Theory]
    [InlineData("focus")]
    [InlineData("inspect")]
    public async Task AChatThatStopsBeingAddressedNeverReceivesTheChange(string change)
    {
        var (f, policy) = await ModelChangeHostAsync();
        await using var admission = f.OutputAdmission;
        await using var _ = policy;
        var addressed = true;
        f.ViewModel.PublishForegroundConversationTarget(new(new SessionWorkspaceEntry(policy.Session, null), () => addressed));
        if (change is "inspect") { policy.AfterProfileRead = _ => addressed = false; }

        await f.RunAsync("use on-device for this session");
        if (change is "focus")
        {
            addressed = false;
            await f.RunAsync("confirm model change");
            f.ViewModel.ResponseBody.Should().Be("The session changed since the readback. Nothing was changed.");
        }
        else { f.ViewModel.ResponseBody.Should().EndWith(" Nothing was changed."); }

        f.ViewModel.ResponseTitle.Should().Be("Model not changed.");
        policy.Snapshot.Revision.Should().Be(0);
    }
}

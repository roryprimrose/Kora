using System.Reflection;
using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Application.Hosting;
using Kora.Application.Presentation;
using Kora.Core.Auditing;
using Kora.Core.Commands;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    private const string CatalogueSessionId = "12345678-abcd-1234-abcd-123456789abc";
    private const string PrepareCatalogue = "prepare attachment catalogue " + CatalogueSessionId;

    [Theory]
    [InlineData(false, "success")]
    [InlineData(true, "success")]
    [InlineData(true, "missing")]
    [InlineData(true, "speech")]
    [InlineData(true, "changed-during-speech")]
    [InlineData(true, "changed-after-speech")]
    [InlineData(true, "changed-before-dispatch")]
    [InlineData(true, "presenter-failure")]
    [InlineData(true, "changed-in-presenter")]
    public async Task SelectedCataloguePreparationReadsNameAndAuditsTheOriginalChannel(bool voice, string boundary)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var target = SelectedDispositionRow();
        var current = true;
        model.BindEvidenceVoiceSelection(() => boundary is "missing" ? null : new(target, () => current));
        var presenter = new CataloguePreparationFake
        {
            Failure = boundary is "presenter-failure",
            AfterPrepare = boundary is "changed-in-presenter" ? () => current = false : null,
        };
        model.BindAttachmentCataloguePreparation(presenter);
        if (boundary is "speech") { model.DefaultResponseMode = Kora.Core.Voice.ResponseOutputMode.VisualOnly; }
        if (boundary is "changed-during-speech") { f.TextToSpeech.BeforeSpeak = () => current = false; }
        if (boundary is "changed-after-speech")
        {
            model.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName is nameof(model.IsSpeaking) && !model.IsSpeaking) { current = false; }
            };
        }
        if (boundary is "changed-before-dispatch") { f.Dispatcher.BeforeInvoke = () => current = false; }
        if (voice) { await f.RaiseActivatedTranscriptAsync("Kora, prepare attachment catalogue selected", 1); }
        else { await f.RunAsync("prepare attachment catalogue selected"); }
        presenter.Searches.Should().Be(0);
        presenter.Ids.Should().HaveCount(boundary is "success" or "changed-in-presenter" ? 1 : 0);
        if (boundary is "success")
        {
            presenter.Ids.Should().Equal(target.Authority.SessionId.Value);
            presenter.Origins.Should().Equal(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
            if (voice) { f.TextToSpeech.SpokenText.Should().Be("Selected conversation: Project conversation."); }
            model.Transcript.Should().Contain("No search or read has run");
        }
        else { model.Transcript.Should().NotContain("filters are ready"); }
        var events = f.Audit.Events.Where(item => item.ActionId is "attachment.catalogue.prepare").ToArray();
        if (boundary is "success" or "presenter-failure" or "changed-in-presenter")
        {
            events.Select(item => item.Outcome).Should().Equal(SecurityAuditOutcome.Requested,
                boundary is "success" ? SecurityAuditOutcome.Succeeded
                    : boundary is "changed-in-presenter" ? SecurityAuditOutcome.Cancelled : SecurityAuditOutcome.Failed);
            events.Should().OnlyContain(item => item.Initiator ==
                (voice ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.TypedCommand));
        }
        else { events.Should().BeEmpty(); }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task CatalogueSearchUsesOriginalPresenterChannelAndAuditsOnlyActualCompletion(bool voice, bool failure)
    {
        var f = new Fixture();
        var presenter = new CataloguePreparationFake { Failure = failure };
        f.ViewModel.BindAttachmentCataloguePreparation(presenter);
        if (voice) { await f.RaiseActivatedTranscriptAsync("Kora, search attachment catalogue", 1); }
        else { await f.RunAsync("search attachment catalogue"); }
        presenter.Ids.Should().BeEmpty();
        presenter.Searches.Should().Be(failure ? 0 : 1);
        if (!failure)
        {
            presenter.Origins.Should().Equal(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
            f.ViewModel.Transcript.Should().Contain("search completed").And.Contain("not spoken");
        }
        else { f.ViewModel.Transcript.Should().Contain("unavailable").And.NotContain("search completed"); }
        var audit = f.Audit.Events.Where(item => string.Equals(item.ActionId, "attachment.catalogue.search", StringComparison.Ordinal)).ToArray();
        audit.Select(item => item.Outcome).Should().Equal(SecurityAuditOutcome.Requested,
            failure ? SecurityAuditOutcome.Failed : SecurityAuditOutcome.Succeeded);
        audit.Should().OnlyContain(item => item.Initiator == (voice ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.TypedCommand));
        f.HostStore.Records.Should().BeEmpty();
        f.ClipboardReader.Calls.Should().Be(0);
    }

    [Fact]
    public async Task CatalogueSearchCannotClaimCompletionAfterPresenterRevokesOriginalAdmission()
    {
        var f = new Fixture();
        var presenter = new CataloguePreparationFake { AfterPrepare = () => f.Session.IsUnlocked = false };
        f.ViewModel.BindAttachmentCataloguePreparation(presenter);
        await f.RunAsync("search attachment catalogue");
        f.ViewModel.Transcript.Should().Contain("unavailable").And.NotContain("search completed");
        f.Audit.Events.Where(item => string.Equals(item.ActionId, "attachment.catalogue.search", StringComparison.Ordinal)).Select(item => item.Outcome)
            .Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Cancelled);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CataloguePreparationOnlyHandsOffFutureQueryWithoutResolvingOrChangingAnything(bool voice)
    {
        var f = new Fixture();
        var presenter = new CataloguePreparationFake();
        f.ViewModel.BindAttachmentCataloguePreparation(presenter);
        if (voice)
        {
            await f.RaiseActivatedTranscriptAsync("Kora, attachment catalogue help", 1);
        }
        var title = f.ViewModel.ResponseTitle;
        var body = f.ViewModel.ResponseBody;
        var audit = f.Audit.Events.ToArray();
        if (voice)
        {
            await f.ViewModel.BeginPushToTalkAsync();
            await f.ViewModel.EndPushToTalkAsync();
            title = f.ViewModel.ResponseTitle;
            body = f.ViewModel.ResponseBody;
            await f.Voice.RaiseTranscriptAsync("Kora, " + PrepareCatalogue, 1);
        }
        else { await f.RunAsync(PrepareCatalogue); }
        presenter.Ids.Should().Equal(Guid.Parse(CatalogueSessionId));
        presenter.Origins.Should().Equal(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
        f.ViewModel.Transcript.Should().Contain("filters are ready for review").And.Contain("No search or read has run")
            .And.Contain("The other filters still apply together").And.Contain("Check every visible filter, then choose Search")
            .And.NotContain(CatalogueSessionId);
        f.ViewModel.ResponseTitle.Should().Be(title);
        f.ViewModel.ResponseBody.Should().Be(body);
        f.HostStore.Records.Should().BeEmpty();
        f.Audit.Events.Should().Equal(audit);

        f.ClipboardReader.Calls.Should().Be(0);
    }

    [Theory]
    [InlineData("attachment catalogue help", true)]
    [InlineData("prepare attachment catalogue current", false)]
    [InlineData("attachment catalogue search \"private\"", false)]
    [InlineData("prepare\0attachment catalogue " + CatalogueSessionId, false)]
    [InlineData("pre\u200bpare attachment catalogue " + CatalogueSessionId, false)]
    public async Task CatalogueHelpAndMalformedFamilyNeverInvokeNativeOrModelRoutes(string text, bool help)
    {
        var f = new Fixture();
        var presenter = new CataloguePreparationFake();
        f.ViewModel.BindAttachmentCataloguePreparation(presenter);
        await f.RunAsync(text);
        presenter.Ids.Should().BeEmpty();
        presenter.Captures.Should().Be(0);
        if (help) { f.ViewModel.Transcript.Should().Be(AttachmentCataloguePreparationCommand.Syntax); }
        else { f.ViewModel.Transcript.Should().Contain("refused"); }
        f.HostStore.Records.Should().BeEmpty();

        f.Audit.Events.Should().BeEmpty();
    }

    [Theory]
    [InlineData("unbound")]
    [InlineData("lifetime")]
    [InlineData("locked")]
    [InlineData("private")]
    [InlineData("privacy")]
    [InlineData("owner")]
    [InlineData("owner-revision")]
    [InlineData("owner-rebound")]
    [InlineData("rebind")]
    [InlineData("disposed")]
    [InlineData("hide-reshow")]
    [InlineData("composer")]
    [InlineData("input")]
    [InlineData("name")]
    [InlineData("call")]
    public async Task CataloguePreparationRejectsOriginalAdmissionLossAcrossDispatch(string loss)
    {
        var f = new Fixture();
        var presenter = new CataloguePreparationFake();
        f.ViewModel.BindAttachmentCataloguePreparation(loss is "unbound" ? null : presenter);
        long owner = 1;
        Task? newerInput = null;
        f.ViewModel.BindCallOwnershipGate(static () => true, () => owner);
        f.Dispatcher.BeforeInvoke = () =>
        {
            switch (loss)
            {
                case "lifetime": presenter.Live = false; break;
                case "locked": f.Session.IsUnlocked = false; break;
                case "private": f.ViewModel.CloseForObservedPrivacyEvent("fixture", true); break;
                case "privacy": f.PrivacyObservation.Current = f.PrivacyObservation.Current with
                    { TopologyRevision = f.PrivacyObservation.Current.TopologyRevision + 1 }; break;
                case "owner": f.ViewModel.BindCallOwnershipGate(static () => false); break;
                case "owner-revision": owner++; break;
                case "owner-rebound": f.ViewModel.BindCallOwnershipGate(static () => true); break;
                case "rebind": f.ViewModel.BindAttachmentCataloguePreparation(presenter); break;
                case "disposed": f.ViewModel.Dispose(); break;
                case "hide-reshow": presenter.Revision += 2; break;
                case "composer": f.ViewModel.CommandText = "new unsent input"; break;
                case "name": newerInput = f.ViewModel.SetAssistantNameAsync("Nova"); break;
                case "call": newerInput = f.ViewModel.SetManualCallAsync(true, RequestOrigin.LocalUi,
                    f.ViewModel.CallPolicyRevision, TestContext.Current.CancellationToken); break;
                case "input":
                    newerInput = InvokeTranscriptForTest(f.ViewModel, "attachment catalogue help",
                        SecurityAuditInitiator.TypedCommand);
                    break;
            }
        };
        await f.RunAsync(PrepareCatalogue);
        if (newerInput is not null) { await newerInput; }
        presenter.Ids.Should().BeEmpty();
        f.ViewModel.Transcript.Should().Be(string.Equals(loss, "unbound", StringComparison.Ordinal)
            ? "The attachment search window isn't available in this app instance. No search or file read was started."
            : "The attachment search window or access to it changed. Open the current search window before making a new request.");

    }

    [Theory]
    [InlineData("native")]
    [InlineData("dispatch")]
    [InlineData("capture")]
    [InlineData("inside")]
    public async Task CataloguePreparationRequiresNativeAcknowledgement(string failure)
    {
        var f = new Fixture();
        var presenter = new CataloguePreparationFake
        {
            Failure = failure is "native",
            CaptureFailure = failure is "capture",
            AfterPrepare = failure is "inside" ? () => f.Session.IsUnlocked = false : null,
        };
        f.ViewModel.BindAttachmentCataloguePreparation(presenter);
        if (failure is "dispatch") { f.Dispatcher.InvokeException = new InvalidOperationException("dispatch unavailable"); }
        await f.RunAsync(PrepareCatalogue);
        f.ViewModel.Transcript.Should().Contain("not acknowledged").And.NotContain("PREPARED");
    }

    [Theory]
    [InlineData("unprefixed")]
    [InlineData("voice-owner")]
    [InlineData("generation-first")]
    [InlineData("generation-second")]
    [InlineData("consent")]
    [InlineData("voice-stop")]
    [InlineData("voice-rebound-first")]
    [InlineData("voice-rebound-second")]
    [InlineData("presenter-first")]
    [InlineData("lifetime-first")]
    [InlineData("composer-first")]
    [InlineData("name-first")]
    [InlineData("name-second")]
    [InlineData("capture")]
    [InlineData("owner-rebound-first")]
    [InlineData("input-first")]
    public async Task CatalogueVoicePreparationRequiresOriginalCurrentNameVoiceEpochAndConsent(string loss)
    {
        var f = new Fixture();
        var presenter = new CataloguePreparationFake();
        f.ViewModel.BindAttachmentCataloguePreparation(presenter);
        await f.RaiseActivatedTranscriptAsync("Kora, what can you do", 1);
        await f.ViewModel.BeginPushToTalkAsync();
        await f.ViewModel.EndPushToTalkAsync();
        Task? consentChange = null;
        if (loss is "voice-owner") { f.ViewModel.BindVoiceOwnershipGate(() => false); }
        if (loss is "generation-first") { f.Dispatcher.BeforeInvoke = f.Voice.AdvanceGeneration; }
        if (loss is "generation-second")
        { f.Dispatcher.BeforeInvoke = () => f.Dispatcher.BeforeInvoke = f.Voice.AdvanceGeneration; }
        if (loss is "consent")
        { f.Dispatcher.BeforeInvoke = () => f.Dispatcher.BeforeInvoke = () => consentChange = f.ViewModel.SetVoiceConsentAsync(false); }
        if (loss is "voice-stop")
        { f.Dispatcher.BeforeInvoke = () => f.Dispatcher.BeforeInvoke = () => f.ViewModel.BindCallOwnershipGate(() => false); }
        if (loss is "voice-rebound-first")
        { f.Dispatcher.BeforeInvoke = () => f.ViewModel.BindVoiceOwnershipGate(() => true); }
        if (loss is "voice-rebound-second")
        { f.Dispatcher.BeforeInvoke = () => f.Dispatcher.BeforeInvoke = () => f.ViewModel.BindVoiceOwnershipGate(() => true); }
        if (loss is "presenter-first")
        { f.Dispatcher.BeforeInvoke = () => f.ViewModel.BindAttachmentCataloguePreparation(presenter); }
        if (loss is "lifetime-first")
        { f.Dispatcher.BeforeInvoke = () => presenter.Revision++; }
        if (loss is "composer-first")
        { f.Dispatcher.BeforeInvoke = () => f.ViewModel.CommandText = "unsent draft"; }
        if (loss is "name-first")
        { f.Dispatcher.BeforeInvoke = () => consentChange = f.ViewModel.SetAssistantNameAsync("Nova"); }
        if (loss is "name-second")
        { f.Dispatcher.BeforeInvoke = () => f.Dispatcher.BeforeInvoke = () => consentChange = f.ViewModel.SetAssistantNameAsync("Nova"); }
        if (loss is "capture") { presenter.CaptureFailure = true; }
        if (loss is "owner-rebound-first")
        { f.Dispatcher.BeforeInvoke = () => f.ViewModel.BindCallOwnershipGate(() => true); }
        if (loss is "input-first")
        {
            f.Dispatcher.BeforeInvoke = () =>
            {
                consentChange = InvokeTranscriptForTest(f.ViewModel, "attachment catalogue help",
                    SecurityAuditInitiator.TypedCommand);
            };
        }
        await f.Voice.RaiseTranscriptAsync((loss is "unprefixed" ? "" : "Kora, ") + PrepareCatalogue, 1);
        if (consentChange is not null) { await consentChange; }
        presenter.Ids.Should().BeEmpty();
        f.ViewModel.Transcript.Should().BeOneOf(
            "To prepare the attachment search, type the request or begin speaking with the current assistant name.",
            "The attachment search window or access to it changed. Open the current search window before making a new request.",
            "Attachment preparation was not opened because the original voice input or app access changed. Use the control in the unlocked app, or make a new Push-to-talk request.",
            "Attachment catalogue preparation unavailable: native focus/preparation was not acknowledged. No search or read was authorized.");
    }

    [Fact]
    public async Task CataloguePreparationNeverAcceptsHostSystemOrigin()
    {
        var f = new Fixture();
        var presenter = new CataloguePreparationFake();
        f.ViewModel.BindAttachmentCataloguePreparation(presenter);
        await HostRequestRunner.RunAsync(RequestOrigin.HostSystem, () => f.RunAsync(PrepareCatalogue));
        presenter.Ids.Should().BeEmpty();
        f.ViewModel.Transcript.Should().Be("To prepare the attachment search, type the request or begin speaking with the current assistant name.");
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("protected")]
    [InlineData("name")]
    public async Task CataloguePreparationRefusesInitiallyUnavailableAuthority(string state)
    {
        var f = new Fixture();
        var presenter = new CataloguePreparationFake();
        f.ViewModel.BindAttachmentCataloguePreparation(presenter);
        if (state is "owner") { f.ViewModel.BindCallOwnershipGate(() => false); }
        if (state is "protected")
        {
            await f.ViewModel.SetManualCallAsync(true, RequestOrigin.LocalUi,
                f.ViewModel.CallPolicyRevision, TestContext.Current.CancellationToken);
        }
        if (state is "name")
        {
            f.NamePreferences.Name = "\0";
            await f.ViewModel.InitializeAsync();
        }
        await f.RunAsync(PrepareCatalogue);
        presenter.Ids.Should().BeEmpty();
        f.ViewModel.Transcript.Should().Be(string.Equals(state, "name", StringComparison.Ordinal)
            ? "To prepare the attachment search, type the request or begin speaking with the current assistant name."
            : "The attachment search window or access to it changed. Open the current search window before making a new request.");
    }

    [Theory]
    [InlineData(SecurityAuditInitiator.ModelSuggestion)]
    [InlineData(SecurityAuditInitiator.LocalUser)]
    public async Task CataloguePreparationRejectsNonCommandInitiators(SecurityAuditInitiator initiator)
    {
        var f = new Fixture();
        await InvokeTranscriptForTest(f.ViewModel, PrepareCatalogue, initiator);
        f.ViewModel.Transcript.Should().Be("To prepare the attachment search, type the request or begin speaking with the current assistant name.");
    }

    private sealed class CataloguePreparationFake : IAttachmentCataloguePreparation
    {
        public bool Live { get; set; } = true;
        public long Revision { get; set; }
        public bool Failure { get; init; }
        public bool CaptureFailure { get; set; }
        public Action? AfterPrepare { get; init; }
        public int Captures { get; private set; }
        public List<Guid> Ids { get; } = [];
        public List<RequestOrigin> Origins { get; } = [];
        public int Searches { get; private set; }
        public Task Search(RequestOrigin origin, Func<bool> admitted)
        {
            admitted().Should().BeTrue();
            if (Failure) { throw new InvalidOperationException("search unavailable"); }
            origin.Should().Be(HostActivity.RequireCurrent().Request.Origin);
            Origins.Add(origin);
            Searches++;
            AfterPrepare?.Invoke();
            return Task.CompletedTask;
        }
        public Func<bool> CaptureLifetime()
        {
            Captures++;
            if (CaptureFailure) { throw new InvalidOperationException("native lifetime unavailable"); }
            var revision = Revision;
            return () => Live && Revision == revision;
        }
        public void Prepare(Guid sessionId, Func<bool> admitted)
        {
            admitted().Should().BeTrue();
            if (Failure) { throw new InvalidOperationException("native focus unavailable"); }
            Ids.Add(sessionId);
            Origins.Add(HostActivity.RequireCurrent().Request.Origin);
            AfterPrepare?.Invoke();
        }
    }
}

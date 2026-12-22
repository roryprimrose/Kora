using AwesomeAssertions;

using Kora.Application.Hosting;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Storage;

namespace Kora.Application.UnitTests.Dependencies;

public sealed partial class ModelTurnHostTests
{
    [Fact]
    public async Task ARequestedOptionalTitleCannotPromoteANullProviderReply()
    {
        using var f = new Fixture();
        using var root = f.Root();
        var context = ConversationTitleProposal.Request(f.Context(toolMode: ModelToolMode.None));
        f.Adapter.Reply = null!;
        var turn = (await f.Host.AdmitAsync(ModelProviderSelection.OllamaCandidate, context, Token)).Turn!;
        var result = await f.Host.RunAsync(turn, Token);
        result.Outcome.Should().Be(ModelTurnOutcome.Unknown);
        result.Reason.Should().Be(ModelTurnReason.InvalidProviderResponse);
        result.Response.Should().BeNull();
        result.ProposedSessionTitle.Should().BeNull();
        f.Adapter.Calls.Should().Be(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MissingAnswerMetadataNeverCreatesAnAutomaticName(bool noMetadata)
    {
        using var f = new Fixture();
        f.Metadata = noMetadata ? null : new(f.Session.SessionId, new(1), new("First prompt"))
        { NameSource = SessionNameSource.FirstPrompt };
        f.Adapter.Reply = new(ModelTurnOutcome.Unavailable, ModelProviderSelection.OllamaCandidate);
        await using var service = f.ConversationService(f.PolicyHost, execution: f.PolicyHost);
        var target = new SessionWorkspaceEntry(f.Session, f.Metadata);
        var receipt = await service.SubmitAsync(target, "Original prompt", static () => true, Token);
        receipt.Message.AssistantResponse.Should().BeNull();
        (await service.ApplyRetainedTitleAsync(target, receipt.Message, RequestOrigin.LocalUi, static () => true, Token)).Should().BeFalse();
        f.AutomaticNameWrites.Should().Be(0);
        f.Adapter.Calls.Should().Be(1);
    }

    [Fact]
    public async Task UnpresentableOriginalTextCannotCreateAnEmptyAutomaticName()
    {
        using var f = new Fixture();
        f.Metadata = new(f.Session.SessionId, new(1), new(SessionName.NewConversationPlaceholder))
        { NameSource = SessionNameSource.AutomaticPlaceholder };
        await using var service = f.ConversationService(f.PolicyHost, execution: f.PolicyHost);
        await service.Invoking(owner => owner.NameFromPromptAsync(new(f.Session, f.Metadata), "\u200b",
            RequestOrigin.LocalUi, static () => true, Token)).Should().ThrowAsync<InvalidDataException>();
        f.AutomaticNameWrites.Should().Be(0);
        f.Adapter.Calls.Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RetirementAfterAnswerPublicationCannotOrphanTheOwnAdmissionTitleWait(bool dispose)
    {
        using var f = new Fixture();
        f.Metadata = new(f.Session.SessionId, new(1), new("First prompt")) { NameSource = SessionNameSource.FirstPrompt };
        await using var service = f.ConversationService(f.PolicyHost, execution: f.PolicyHost);
        using var cancellation = new CancellationTokenSource();
        Task? stopping = null;
        var publications = 0;
        f.Adapter.Reply = new(ModelTurnOutcome.Succeeded, ModelProviderSelection.OllamaCandidate, new("Exact genuine answer", null))
        { ProposedSessionTitle = new("Autumn travel"), TitleOutcome = ConversationTitleProposal.Outcome.Accepted };
        service.SubmittedConversationCompleted += (_, completion) =>
        {
            completion.Receipt!.Message.AssistantResponse!.Body.Should().Be("Exact genuine answer");
            publications++;
            if (dispose) { stopping = service.DisposeAsync().AsTask(); }
            else { cancellation.Cancel(); }
        };
        try { await service.SubmitAsync(new(f.Session, f.Metadata), "Original prompt", static () => true, cancellation.Token); }
        catch (ConversationSubmissionUnconfirmedException) when (cancellation.IsCancellationRequested) { }
        if (stopping is not null) { await stopping.WaitAsync(Token); }
        await service.DisposeAsync();
        publications.Should().Be(1);
        f.Retained!.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        f.Retained.AssistantResponse!.ProposedSessionTitle!.Value.Should().Be("Autumn travel");
        f.Metadata.Name.Value.Should().Be("First prompt");
        f.AutomaticNameWrites.Should().Be(0);
        f.Adapter.Calls.Should().Be(1);
    }

    [Fact]
    public async Task FailedAcceptanceReleasesItsOwnAdmissionBeforeAnotherNameOperationAndDisposal()
    {
        using var f = new Fixture();
        f.Metadata = new(f.Session.SessionId, new(1), new(SessionName.NewConversationPlaceholder))
        { NameSource = SessionNameSource.AutomaticPlaceholder };
        await using var service = f.ConversationService(f.PolicyHost, execution: f.PolicyHost);
        f.RetainError = new IOException("Synthetic original retention failure");
        var target = new SessionWorkspaceEntry(f.Session, f.Metadata);
        await service.Invoking(owner => owner.SubmitAsync(target, "Unretained prompt", static () => true, Token))
            .Should().ThrowAsync<IOException>();
        f.RetainError = null;
        var named = await service.NameFromPromptAsync(target, "Later retained input", RequestOrigin.LocalUi, static () => true, Token);
        named.Metadata!.Name.Value.Should().Be("Later retained input");
        f.AutomaticNameWrites.Should().Be(1);
        f.Adapter.Calls.Should().Be(0);
        await service.DisposeAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InvalidOptionalTitleIsDroppedWithoutRescuingAnInvalidAnswer(bool invalidAnswer)
    {
        using var f = new Fixture();
        f.Metadata = new(f.Session.SessionId, new(1), new("First prompt")) { NameSource = SessionNameSource.FirstPrompt };
        await using var service = f.ConversationService(f.PolicyHost, execution: f.PolicyHost);
        f.Adapter.Reply = new(ModelTurnOutcome.Succeeded, ModelProviderSelection.OllamaCandidate,
            new(invalidAnswer ? "ghp_" + new string('a', 36) : "Exact genuine answer", null))
        { ProposedSessionTitle = new(new string('T', SessionName.MaximumDerivedScalars + 1)),
            TitleOutcome = ConversationTitleProposal.Outcome.Accepted };

        var receipt = await service.SubmitAsync(new(f.Session, f.Metadata), "Original prompt", static () => true, Token);

        receipt.Message.Outcome.Should().Be(invalidAnswer ? ModelTurnOutcome.Unknown : ModelTurnOutcome.Succeeded);
        if (invalidAnswer)
        {
            receipt.Message.Reason.Should().Be(ModelTurnReason.InvalidProviderResponse);
            receipt.Message.AssistantResponse.Should().BeNull();
        }
        else
        {
            receipt.Message.AssistantResponse!.Body.Should().Be("Exact genuine answer");
            receipt.Message.AssistantResponse.ProposedSessionTitle.Should().BeNull();
        }
        f.Metadata.Name.Value.Should().Be("First prompt");
        f.AutomaticNameWrites.Should().Be(0);
        f.Adapter.Calls.Should().Be(1);
        f.Messages.Should().NotContain(text => text.Contains("ghp_", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OptionalTitleBudgetCannotAcceptAnOversizedUnparsedProviderAnswer(bool constrained)
    {
        using var f = new Fixture();
        using var root = f.Root();
        var plain = f.Context(toolMode: ModelToolMode.None);
        var context = ConversationTitleProposal.Request(constrained
            ? new(plain.Request, plain.SystemPolicy, plain.UserRequest, plain.Evidence, plain.CreatedAt, plain.ExpiresAt,
                ModelToolMode.None, new(2, [], 0, 1, ModelContextEnvelope.MaximumInputUtf8Bytes, 1024, 15000))
            : plain);
        f.Adapter.Reply = new(ModelTurnOutcome.Succeeded, ModelProviderSelection.OllamaCandidate,
            new(new string('a', ModelToolProtocol.MaximumOutputUtf8Bytes), null));
        var turn = (await f.Host.AdmitAsync(ModelProviderSelection.OllamaCandidate, context, Token)).Turn!;
        var result = await f.Host.RunAsync(turn, Token);
        result.Outcome.Should().Be(ModelTurnOutcome.Unknown);
        result.Reason.Should().Be(ModelTurnReason.InvalidProviderResponse);
        result.Response.Should().BeNull();
        f.Adapter.Calls.Should().Be(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnOwningAdapterAlreadyParsedTheOptionalFooterWithoutReparsingOrChangingTheAnswer(bool accepted)
    {
        using var f = new Fixture();
        using var root = f.Root();
        var context = ConversationTitleProposal.Request(f.Context(toolMode: ModelToolMode.None));
        f.Adapter.Reply = new(ModelTurnOutcome.Succeeded, ModelProviderSelection.OllamaCandidate, new("Exact genuine answer", null))
        { ProposedSessionTitle = accepted ? new("Autumn travel") : null,
            TitleOutcome = accepted ? ConversationTitleProposal.Outcome.Accepted : ConversationTitleProposal.Outcome.Rejected };
        var turn = (await f.Host.AdmitAsync(ModelProviderSelection.OllamaCandidate, context, Token)).Turn!;
        var result = await f.Host.RunAsync(turn, Token);
        result.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        result.Response!.Answer.Should().Be("Exact genuine answer");
        (result.ProposedSessionTitle?.Value).Should().Be(accepted ? "Autumn travel" : null);
        f.Adapter.Calls.Should().Be(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AutomaticTitleProgressesFromTheFirstLineToTheSameAnswersProposalWithoutAnExtraTurn(bool instructions)
    {
        using var f = new Fixture();
        f.Metadata = new(f.Session.SessionId, new(1), new(SessionName.NewConversationPlaceholder))
        { NameSource = SessionNameSource.AutomaticPlaceholder };
        var (sources, _, _) = InstructionBroker(f, new InstructionSource());
        using var scopes = new SessionInstructionScopeBroker(sources,
            new SessionWorkspaceService(f, new(f), f, Microsoft.Extensions.Logging.Abstractions.NullLogger<SessionWorkspaceService>.Instance),
            new Kora.Application.UnitTests.Configuration.ProviderProfileConfigurationFixture.ProfileAudit(), f.Time);
        await using var service = f.ConversationService(f.PolicyHost, execution: f.PolicyHost, instructionScopes: instructions ? scopes : null);
        var changed = new List<SessionWorkspaceEntry>();
        service.AutomaticSessionNameChanged += (_, after, _) => changed.Add(after);
        var first = await service.NameFromPromptAsync(new(f.Session, f.Metadata),
            "First useful line\nMore context stays in the message", RequestOrigin.LocalUi, static () => true, Token);
        first.Metadata!.Name.Value.Should().Be("First useful line");
        first.Metadata.NameSource.Should().Be(SessionNameSource.FirstPrompt);
        f.Adapter.OnRun = () => f.Adapter.Reply = new(ModelTurnOutcome.Succeeded, ModelProviderSelection.OllamaCandidate,
            new("Exact genuine answer\n<KoraSessionTitle v=1 id=" + f.Adapter.Provenance!.Request.RequestId.Value.ToString("N")
                + ">\n\"Autumn travel\"\n</KoraSessionTitle>", null));

        var receipt = await service.SubmitAsync(first, "First useful line\nMore context stays in the message", static () => true, Token);

        receipt.Message.AssistantResponse!.Body.Should().Be("Exact genuine answer");
        f.Metadata!.Name.Value.Should().Be("Autumn travel");
        f.Metadata.NameSource.Should().Be(SessionNameSource.Model);
        changed.Select(entry => entry.Metadata!.NameSource).Should().Equal(SessionNameSource.FirstPrompt, SessionNameSource.Model);
        f.AutomaticNameWrites.Should().Be(2);
        f.Adapter.Calls.Should().Be(1);
        (await service.ApplyRetainedTitleAsync(new(f.Session, f.Metadata), receipt.Message,
            RequestOrigin.LocalUi, static () => true, Token)).Should().BeFalse();
    }

    [Theory]
    [InlineData("protected")]
    [InlineData("old-placeholder")]
    [InlineData("unnamed")]
    [InlineData("already-model")]
    public async Task ExistingSessionNamesAndUnprovenPlaceholdersAreNeverAutomaticallyReplaced(string source)
    {
        using var f = new Fixture();
        f.Metadata = source is "unnamed" ? null : new(f.Session.SessionId, new(1),
            new(source is "old-placeholder" ? SessionName.Default : "Existing name"))
        { NameSource = source is "already-model" ? SessionNameSource.Model : SessionNameSource.Protected };
        var target = new SessionWorkspaceEntry(f.Session, f.Metadata);
        await using var service = f.ConversationService(f.Host, execution: f.Host);
        (await service.NameFromPromptAsync(target, "new prompt", RequestOrigin.LocalUi, static () => true, Token))
            .Should().BeSameAs(target);
        f.AutomaticNameWrites.Should().Be(0);
        f.Adapter.Calls.Should().Be(0);
    }

    [Theory]
    [InlineData("private")]
    [InlineData("initial-private")]
    [InlineData("cancelled")]
    [InlineData("readback")]
    public async Task AutomaticNamingDoesNotReportAnUnconfirmedCommitOrKeepItsAdmissionHeld(string fault)
    {
        using var f = new Fixture();
        f.Metadata = new(f.Session.SessionId, new(1), new(SessionName.NewConversationPlaceholder))
        { NameSource = SessionNameSource.AutomaticPlaceholder };
        var target = new SessionWorkspaceEntry(f.Session, f.Metadata);
        await using var service = f.ConversationService(f.Host, execution: f.Host);
        using var cancellation = new CancellationTokenSource();
        var events = 0;
        service.AutomaticSessionNameChanged += (_, _, _) => events++;
        f.BeforeAutomaticName = async _ =>
        {
            if (fault is "private") { f.CanControl = false; }
            if (fault is "cancelled") { await cancellation.CancelAsync(); }
        };
        f.AutomaticNameWrongReceipt = fault is "readback";
        if (fault is "initial-private") { f.CanControl = false; }
        await service.Invoking(owner => owner.NameFromPromptAsync(target, "First prompt", RequestOrigin.LocalUi,
            static () => true, cancellation.Token)).Should().ThrowAsync<Exception>();
        events.Should().Be(0);
        f.AutomaticNameWrites.Should().Be(fault is "readback" ? 1 : 0);
        if (fault is not "readback") { f.Metadata.Should().Be(target.Metadata); }
        f.BeforeAutomaticName = null;
        f.AutomaticNameWrongReceipt = false;
        f.CanControl = true;
        var observed = new SessionWorkspaceEntry(f.Session, f.Metadata);
        var recovered = await service.NameFromPromptAsync(observed, "Recovered first prompt", RequestOrigin.LocalUi, static () => true, Token);
        recovered.Metadata!.NameSource.Should().Be(SessionNameSource.FirstPrompt);
        f.Adapter.Calls.Should().Be(0);
    }

    [Fact]
    public async Task ASecondAutomaticNameCannotEnterWhileTheFirstCommitOwnsSessionAdmission()
    {
        using var f = new Fixture();
        f.Metadata = new(f.Session.SessionId, new(1), new(SessionName.NewConversationPlaceholder))
        { NameSource = SessionNameSource.AutomaticPlaceholder };
        var target = new SessionWorkspaceEntry(f.Session, f.Metadata);
        await using var service = f.ConversationService(f.Host, execution: f.Host);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.BeforeAutomaticName = async _ => { entered.TrySetResult(); await release.Task; };
        var first = service.NameFromPromptAsync(target, "First exact prompt", RequestOrigin.LocalUi, static () => true, Token);
        try
        {
            await entered.Task.WaitAsync(Token);
            await service.Invoking(owner => owner.NameFromPromptAsync(target, "Unrelated second prompt",
                RequestOrigin.LocalUi, static () => true, Token)).Should().ThrowAsync<InvalidOperationException>();
            await service.Invoking(owner => owner.SubmitAsync(target, "Unrelated submitted request", static () => true, Token))
                .Should().ThrowAsync<InvalidOperationException>();
            (await service.Invoking(owner => owner.ReviewApplicationLifecycleAsync(ApplicationLifecycleOperation.Exit,
                RequestOrigin.LocalUi, static () => true, Token)).Should().ThrowAsync<ApplicationLifecycleRefusedException>())
                .Which.Reason.Should().Be(ApplicationLifecycleRefusal.TitleCommitRunning);
            f.AutomaticNameWrites.Should().Be(0);
        }
        finally { release.TrySetResult(); await first; }
        f.AutomaticNameWrites.Should().Be(1);
        f.Metadata!.Name.Value.Should().Be("First exact prompt");
        f.Adapter.Calls.Should().Be(0);
        using var afterCommit = await service.ReviewApplicationLifecycleAsync(ApplicationLifecycleOperation.Exit,
            RequestOrigin.LocalUi, static () => true, Token);
        afterCommit.Work.Should().BeEmpty();
    }

    [Fact]
    public async Task AWorkspaceWithoutAutomaticCreationCannotSubstituteManualNamingOrExistingSessionAuthority()
    {
        using var f = new Fixture();
        var original = f.Session;
        var workspace = new SessionWorkspaceService(f, new(f), f,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<SessionWorkspaceService>.Instance);
        await workspace.Invoking(owner => owner.CreateAutomaticChatAsync(RequestOrigin.LocalUi, Token))
            .Should().ThrowAsync<InvalidOperationException>().WithMessage("The session store does not support automatic chat naming.");
        f.Session.Should().Be(original);
        f.Metadata.Should().BeNull();
        f.AutomaticNameWrites.Should().Be(0);
        f.Adapter.Calls.Should().Be(0);
    }

    private sealed partial class Fixture
    {
        internal int AutomaticNameWrites { get; private set; }
        internal Func<CancellationToken, Task>? BeforeAutomaticName { get; set; }
        internal bool AutomaticNameWrongReceipt { get; set; }

        public async ValueTask<SessionWorkspaceEntry> SetAutomaticSessionNameAsync(HostRequest request,
            SessionWorkspaceEntry expected, SessionName name, SessionNameSource source, string? prompt,
            ConversationMessage? answer, Func<bool> admitted, CancellationToken token)
        {
            if (BeforeAutomaticName is { } before) { await before(token); }
            token.ThrowIfCancellationRequested();
            if (!admitted() || expected != new SessionWorkspaceEntry(Session, Metadata))
            { throw new InvalidOperationException("The exact automatic-name source changed."); }
            Metadata = new(Session.SessionId, new((Metadata?.Revision.Value ?? 0) + 1), name) { NameSource = source };
            Task = Task! with { Task = Task.Task.Next(HostTaskState.Succeeded) };
            AutomaticNameWrites++;
            var changed = new SessionWorkspaceEntry(Session, Metadata);
            return AutomaticNameWrongReceipt ? changed with { Metadata = Metadata with { Name = new("Unconfirmed receipt") } } : changed;
        }
    }

    [Theory]
    [InlineData("valid")]
    [InlineData("malformed")]
    [InlineData("absent")]
    public async Task LocalTitleMetadataUsesOneAdmittedTurnAndNeverChangesTheAnswer(string scenario)
    {
        using var f = new Fixture();
        using var root = f.Root();
        var context = ConversationTitleProposal.Request(f.Context(toolMode: ModelToolMode.None));
        var raw = TitleReply(context, scenario);
        f.Adapter.Reply = new(ModelTurnOutcome.Succeeded, ModelProviderSelection.OllamaCandidate, new(raw, null));
        var turn = (await f.Host.AdmitAsync(ModelProviderSelection.OllamaCandidate, context, Token)).Turn!;
        var result = await f.Host.RunAsync(turn, Token);
        result.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        result.Response!.Answer.Should().Be("Exact genuine answer");
        (result.ProposedSessionTitle?.Value).Should().Be(scenario is "valid" ? "Autumn travel" : null);
        f.Adapter.Calls.Should().Be(1);
        f.Adapter.Wire.Should().Equal(context.Serialize());
        f.Messages.Should().NotContain(text => text.Contains("Autumn travel", StringComparison.Ordinal));
        f.Host.IsQuiescent.Should().BeTrue();
    }

    [Theory]
    [InlineData(ProviderService.Copilot, "valid")]
    [InlineData(ProviderService.Copilot, "malformed")]
    [InlineData(ProviderService.Claude, "valid")]
    [InlineData(ProviderService.Claude, "malformed")]
    public async Task HostedTitleMetadataKeepsTheActualAdmittedProviderProfileAndSingleTransmission(
        ProviderService service, string scenario)
    {
        using var f = new Fixture();
        using var root = f.Root();
        var context = ConversationTitleProposal.Request(f.Context(toolMode: ModelToolMode.None));
        var copilot = new HostedRuntime { Reply = new(ModelTurnOutcome.Succeeded, TitleReply(context, scenario)) };
        var claude = new TitleClaudeRuntime(TitleReply(context, scenario));
        var reviews = new Kora.Application.Dependencies.HostedTransmissionReviewService(f, f.Time);
        var host = service == ProviderService.Copilot ? f.CopilotProfiles(copilot, reviews) : f.ClaudeProfiles(claude, reviews);
        var admission = service == ProviderService.Copilot
            ? await host.AdmitCopilotAsync(context, Token) : await host.AdmitClaudeAsync(context, Token);
        var result = await host.RunAsync(admission.Turn!, Token);
        result.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        result.Response!.Answer.Should().Be("Exact genuine answer");
        (result.ProposedSessionTitle?.Value).Should().Be(scenario is "valid" ? "Autumn travel" : null);
        admission.Turn!.Profile.Should().Be(Profile(service));
        if (service == ProviderService.Copilot)
        {
            copilot.Transmissions.Should().Be(1);
            copilot.Sends.Should().ContainSingle().Which.Profile.Should().Be(Profile(service));
        }
        else
        {
            claude.Sends.Should().Be(1);
            claude.Profile.Should().Be(Profile(service));
        }
        host.IsQuiescent.Should().BeTrue();
        f.Messages.Should().NotContain(text => text.Contains("Autumn travel", StringComparison.Ordinal));
    }

    private static string TitleReply(ModelContextEnvelope context, string scenario) => scenario is "absent"
        ? "Exact genuine answer" : "Exact genuine answer\n<KoraSessionTitle v=1 id=" + context.SessionTitleNonce
            + ">\n\"Autumn travel\"" + (scenario is "valid" ? "\n</KoraSessionTitle>" : "");

    private sealed class TitleClaudeRuntime(string answer) : IClaudeTurnRuntime
    {
        public bool IsQuiescent => true;
        internal int Sends { get; private set; }
        internal ProviderProfileTuple? Profile { get; private set; }
        public async Task<ClaudeTurnReply> RunAsync(ModelTurnProvenance provenance, ProviderProfileTuple profile,
            ModelContextEnvelope context, Func<ClaudeTransmission, CancellationToken, ValueTask<bool>> admit,
            Func<CancellationToken, ValueTask<bool>> current, CancellationToken token)
        {
            if (!await current(token) || !await admit(new(provenance, profile,
                new("https://api.anthropic.com/v1/messages"), new byte[] { 123, 125 }, []), token))
            { return new(ModelTurnOutcome.DeniedEgress); }
            Sends++;
            Profile = profile;
            return new(ModelTurnOutcome.Succeeded, answer);
        }
    }
}

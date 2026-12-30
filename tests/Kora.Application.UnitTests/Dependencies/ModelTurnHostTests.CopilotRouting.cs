using System.Text.Json;
using System.Diagnostics;
using AwesomeAssertions;
using Kora.Application.Dependencies;
using Kora.Application.Hosting;
using Kora.Application.Interaction;
using Kora.Core.Authorization;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Tools;

namespace Kora.Application.UnitTests.Dependencies;

public sealed partial class ModelTurnHostTests
{
    [Theory]
    [InlineData("held")]
    [InlineData("session")]
    [InlineData("generation")]
    [InlineData("signed-out")]
    [InlineData("account")]
    [InlineData("expired")]
    [InlineData("disposed")]
    [InlineData("stopped")]
    [InlineData("completed")]
    [InlineData("final-admission")]
    public async Task CapturedToolValidationRechecksAuthorityAfterTheInitialHostAdmission(string boundary)
    {
        using var f = new Fixture();
        using var root = f.Root();
        var host = f.CopilotProfiles(new HostedRuntime(), new(f, f.Time));
        var catalogue = await SignedInCatalogue(f);
        var validator = new SignedInCopilotConversationToolAdmission(f, f.ProfilePreferences, catalogue, f.Time);
        await using var turn = (await host.AdmitCopilotAsync(f.Context(), Token)).Turn!;
        var captured = host.CaptureConversationToolContext(turn);
        var reads = 0;
        if (boundary is "held" or "session" or "generation")
        {
            f.ProfileRead = () =>
            {
                var changed = ++reads == 2;
                return new(f.Session with
                {
                    SessionId = changed && boundary is "session" ? new(Guid.NewGuid()) : f.Session.SessionId,
                    Generation = changed && boundary is "generation" ? new(2) : f.Session.Generation,
                }, f.SessionProfileRevision, f.SessionOverrides, changed && boundary is "held");
            };
        }
        if (boundary is "signed-out") { catalogue.Value = null; }
        if (boundary is "account" or "expired")
        {
            var before = catalogue.Value!;
            catalogue.Value = new(before.Service, before.Status,
                boundary is "account" ? new("another-account") : before.Account, before.Revision,
                before.ObservedAt, boundary is "expired" ? f.Time.Now : before.ValidUntil, before.Models);
        }
        catalogue.AfterRead = () =>
        {
            switch (boundary)
            {
                case "disposed": root.Dispose(); break;
                case "stopped": root.Activity!.Stop(); break;
                case "completed": root.Complete(HostOperationOutcome.Completed); break;
                case "final-admission": f.ControlRevision++; break;
            }
        };
        (await validator.ValidateCapturedAsync(f.Session, captured, Token)).Should().BeFalse();
        catalogue.Reads.Should().Be(1, "the initial host check must pass before this distinct captured-source boundary is checked");
        f.ProfilePreferences.Writes.Should().Be(0);
        f.ProfileCatalogue.Refreshes.Should().BeEmpty();
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("profile")]
    [InlineData("binding")]
    [InlineData("request")]
    [InlineData("stopped")]
    [InlineData("completed")]
    [InlineData("missing-source")]
    [InlineData("stopped-bound")]
    [InlineData("retired-issuer")]
    public async Task CapturedToolContextCannotBeIssuedByAForeignOrRetiredTurnSource(string fault)
    {
        using var f = new Fixture();
        using var root = f.Root();
        var runtime = new HostedRuntime();
        var host = f.CopilotProfiles(runtime, new(f, f.Time));
        await using var turn = (await host.AdmitCopilotAsync(f.Context(), Token)).Turn!;
        if (fault is "profile") { turn.Profile = null; }
        if (fault is "binding") { turn.CapturedModelBinding = null; }
        if (fault is "stopped") { root.Activity!.Stop(); }
        if (fault is "completed") { root.Complete(HostOperationOutcome.Completed); }
        if (fault is "missing-source") { root.Dispose(); }
        if (fault is "stopped-bound") { root.Activity!.Stop(); Activity.Current = root.Activity; }
        if (fault is "retired-issuer") { root.Activity!.Stop(); }
        using var replacement = fault is "request" or "retired-issuer" ? HostActivity.BeginRoot(
            fault is "request" ? HostRequest.Create(RequestOrigin.LocalUi) : f.Request,
            HostActivityLayer.Application, HostOperation.Request) : null;
        (fault is "owner" ? f.Host : host).Invoking(owner => owner.CaptureConversationToolContext(turn))
            .Should().Throw<InvalidOperationException>();
        runtime.Transmissions.Should().Be(0);
        f.ProfilePreferences.Writes.Should().Be(0);
    }

    [Fact]
    public async Task CapturedCopilotValidationRequiresHostIssuedContextAndLiveAdmissionNotAnArbitrarySnapshot()
    {
        using var f = new Fixture();
        using var root = f.Root();
        var host = f.CopilotProfiles(new HostedRuntime(), new(f, f.Time));
        var catalogue = await SignedInCatalogue(f);
        var validator = new SignedInCopilotConversationToolAdmission(f, f.ProfilePreferences, catalogue, f.Time);
        var turn = (await host.AdmitCopilotAsync(f.Context(), Token)).Turn!;
        var captured = host.CaptureConversationToolContext(turn);
        var ordinary = ModelToolProtocol.ReadContext(f.Context().Serialize(), turn.Provenance);

        (await validator.ValidateCapturedAsync(f.Session, ordinary, Token)).Should().BeFalse();
        (await validator.ValidateCapturedAsync(f.Session, captured, Token)).Should().BeTrue();
        f.SessionOverrides = new(ProviderService.Local);
        f.SessionProfileRevision++;
        (await validator.ValidateCapturedAsync(f.Session, captured, Token)).Should().BeTrue();
        f.ControlRevision++;
        (await validator.ValidateCapturedAsync(f.Session, captured, Token)).Should().BeFalse();
    }

    [Theory]
    [InlineData(false, "admitted")]
    [InlineData(false, "refused")]
    [InlineData(false, "absent")]
    [InlineData(true, "admitted")]
    [InlineData(true, "refused")]
    [InlineData(true, "absent")]
    public async Task CopilotSettingsAndRetryRoutesUseBufferedToolsOnlyForTheAdmittedProfile(bool retry, string admission)
    {
        using var f = new Fixture { TrackPendingRecords = true };
        var source = new CopilotConversationAdmission((_, _) => admission is "admitted" ? Profile(ProviderService.Copilot) : null);
        var transport = new CopilotToolTransport("success");
        var runtime = new RoutingCopilotRuntime(transport);
        var host = f.CopilotProfiles(runtime, new(f, f.Time));
        var cached = await SignedInCatalogue(f);
        ICopilotConversationToolAdmission? configuredAdmission = admission switch
        {
            "admitted" => new SignedInCopilotConversationToolAdmission(f, f.ProfilePreferences, cached, f.Time),
            "absent" => null,
            _ => source,
        };
        await using var service = f.ConversationService(host, execution: host,
            copilotToolAdmission: configuredAdmission);
        var previews = 0;
        service.ProvisionalAnswerChanged += (_, _) => { previews++; return ValueTask.CompletedTask; };
        Kora.Core.Conversation.ConversationSubmissionReceipt receipt;
        if (retry)
        {
            var failed = SeedFailedRetry(f);
            failed = failed with { Execution = failed.Execution! with
                { Selection = ModelProviderSelection.OllamaCandidate with { Provider = ModelProviderIdentity.Copilot } } };
            f.PendingRecords[failed.Request.RequestId] = f.PendingRecords[failed.Request.RequestId] with { Message = failed };
            var commands = service.CreateRequestCommands();
            var review = (await commands.ExecuteAsync(FailedReview(failed), RequestOrigin.LocalUi, () => true, Token)).RequestReview!;
            receipt = (await commands.ExecuteAsync(FailedConfirm(review), RequestOrigin.LocalUi, () => true, Token)).RequestSubmission!;
            receipt.Message.Body.Should().Be(failed.Body);
        }
        else { receipt = await service.SubmitAsync(new(f.Session, null), "original request", () => true, Token); }
        receipt.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        receipt.Message.AssistantResponse!.Body.Should().Be(admission is "admitted" ? "bounded Copilot answer" : "streamed answer");
        runtime.Streams.Should().Be(admission is "admitted" ? 0 : 1);
        previews.Should().Be(admission is "admitted" ? 0 : 1);
        source.Sessions.Should().OnlyContain(session => session == f.Session);
        if (admission is "admitted")
        {
            transport.Requests.Should().HaveCount(2);
            var context = transport.Requests[0].Context;
            context.ToolMode.Should().Be(ModelToolMode.InteractiveConversation);
            var expected = ReadOnlyCapabilityCatalog.Descriptors.Select(tool => tool.Id).Append(SettingsNavigationTool.Id);
            if (!retry) { expected = expected.Append(SurfaceVisibilityTool.Id); }
            context.Tools.Select(tool => tool.Id).Should().Equal(expected.Append(NotifyUserTool.Id)
                .Concat(ScreenTools.Descriptors.Select(tool => tool.Id)));
            context.Evidence.Should().BeEmpty();
            transport.Requests[0].Budget.InputUtf8Bytes.Should().Be(ModelToolProtocol.CopilotConversationInputUtf8Bytes);
            transport.Disposed.Should().BeTrue();
            cached.Reads.Should().BeGreaterThan(2);
            f.ProfilePreferences.Writes.Should().Be(0);
        }
        else { transport.Requests.Should().BeEmpty(); }
        f.Audits.Where(item => string.Equals(item.ActionId, "model.copilot.transmission", StringComparison.Ordinal)
                && item.Outcome == Kora.Core.Auditing.SecurityAuditOutcome.Succeeded)
            .Should().HaveCount(admission is "admitted" ? 2 : 1)
            .And.OnlyContain(item => item.ReasonCode == HostedTransmissionReviewService.AutomaticReason);
        host.IsQuiescent.Should().BeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Copilot_visibility_executes_only_on_an_original_turn_even_if_the_model_repeats_the_call(bool retry)
    {
        using var f = new Fixture { TrackPendingRecords = true };
        var transport = new CopilotToolTransport("success") { Replies = [HideWindowCall, FinalAnswer] };
        var host = f.CopilotProfiles(new RoutingCopilotRuntime(transport), new(f, f.Time));
        var effects = 0;
        host.BindVisibility((action, current, _) =>
        {
            current().Should().BeTrue();
            action.Should().Be(Kora.Core.Commands.SurfaceVisibility.HideWindow);
            effects++;
            return Task.FromResult(true);
        });
        await using var service = f.ConversationService(host, execution: host,
            copilotToolAdmission: new CopilotConversationAdmission((_, _) => Profile(ProviderService.Copilot)));
        Kora.Core.Conversation.ConversationSubmissionReceipt receipt;
        if (retry)
        {
            var failed = SeedFailedRetry(f);
            failed = failed with { Execution = failed.Execution! with
                { Selection = ModelProviderSelection.OllamaCandidate with { Provider = ModelProviderIdentity.Copilot } } };
            f.PendingRecords[failed.Request.RequestId] = f.PendingRecords[failed.Request.RequestId] with { Message = failed };
            var commands = service.CreateRequestCommands();
            var review = (await commands.ExecuteAsync(FailedReview(failed), RequestOrigin.LocalUi, () => true, Token)).RequestReview!;
            receipt = (await commands.ExecuteAsync(FailedConfirm(review), RequestOrigin.LocalUi, () => true, Token)).RequestSubmission!;
        }
        else { receipt = await service.SubmitAsync(new(f.Session, null), "Please hide the window", () => true, Token); }
        effects.Should().Be(retry ? 0 : 1);
        transport.Requests.Should().HaveCount(retry ? 1 : 2);
        receipt.Message.Outcome.Should().Be(retry ? ModelTurnOutcome.Denied : ModelTurnOutcome.Succeeded);
        if (retry)
        {
            receipt.Message.Reason.Should().Be(ModelTurnReason.ToolUseNotPermitted);
            receipt.Message.AssistantResponse.Should().BeNull();
        }
    }

    [Theory]
    [InlineData("wrong-service", false)]
    [InlineData("foreign-profile", false)]
    [InlineData("revoked-before-dispatch", false)]
    [InlineData("revoked-before-dispatch", true)]
    [InlineData("revoked-after-open", false)]
    public async Task CopilotRoutingRejectsInvalidChangedOrRevokedToolAdmissionWithoutPhysicalSends(string fault, bool retry)
    {
        using var f = new Fixture { TrackPendingRecords = true };
        var revoked = false;
        var source = new CopilotConversationAdmission((_, read) => revoked || fault is "revoked-before-dispatch" && read > 1
            ? null : Profile(fault is "wrong-service" ? ProviderService.Claude : ProviderService.Copilot) with
            { Account = fault is "foreign-profile" ? new("foreign-account") : Profile(ProviderService.Copilot).Account });
        var transport = new CopilotToolTransport("success");
        var runtime = new RoutingCopilotRuntime(transport)
        { AfterOpen = () => revoked = fault is "revoked-after-open" };
        var host = f.CopilotProfiles(runtime, new(f, f.Time));
        await using var service = f.ConversationService(host, execution: host, copilotToolAdmission: source);
        Kora.Core.Conversation.ConversationSubmissionReceipt receipt;
        if (retry)
        {
            var failed = SeedFailedRetry(f);
            failed = failed with { Execution = failed.Execution! with
                { Selection = ModelProviderSelection.OllamaCandidate with { Provider = ModelProviderIdentity.Copilot } } };
            f.PendingRecords[failed.Request.RequestId] = f.PendingRecords[failed.Request.RequestId] with { Message = failed };
            var commands = service.CreateRequestCommands();
            var review = (await commands.ExecuteAsync(FailedReview(failed), RequestOrigin.LocalUi, () => true, Token)).RequestReview!;
            receipt = (await commands.ExecuteAsync(FailedConfirm(review), RequestOrigin.LocalUi, () => true, Token)).RequestSubmission!;
        }
        else { receipt = await service.SubmitAsync(new(f.Session, null), "original", () => true, Token); }
        receipt.Message.Outcome.Should().NotBe(ModelTurnOutcome.Succeeded);
        receipt.Message.AssistantResponse.Should().BeNull();
        if (fault is "foreign-profile") { receipt.Message.Reason.Should().Be(ModelTurnReason.PolicyChanged); }
        transport.Requests.Should().BeEmpty();
        runtime.Streams.Should().Be(0);
        f.Audits.Should().NotContain(item => string.Equals(item.ActionId, "model.copilot.transmission", StringComparison.Ordinal));
        host.IsQuiescent.Should().BeTrue();
    }

    [Theory]
    [InlineData("settings", true)]
    [InlineData("screen", false)]
    [InlineData("page", false)]
    [InlineData("mcp", false)]
    [InlineData("metadata", false)]
    public async Task CopilotRoutingAllowsNativeNavigationButNeverUncomposedScreenOrResourceTools(string tool, bool allowed)
    {
        using var f = new Fixture();
        var transport = new CopilotToolTransport(tool);
        var host = f.CopilotProfiles(new RoutingCopilotRuntime(transport), new(f, f.Time));
        var navigation = 0;
        host.BindSettingsNavigation((query, current, _) =>
        {
            current().Should().BeTrue();
            query.Should().Be("speech");
            navigation++;
            return Task.CompletedTask;
        });
        await using var service = f.ConversationService(host, execution: host,
            copilotToolAdmission: new CopilotConversationAdmission((_, _) => Profile(ProviderService.Copilot)));
        var receipt = await service.SubmitAsync(new(f.Session, null), "original", () => true, Token);
        receipt.Message.Outcome.Should().Be(allowed ? ModelTurnOutcome.Succeeded
            : tool is "screen" ? ModelTurnOutcome.Unavailable : ModelTurnOutcome.Unknown);
        navigation.Should().Be(allowed ? 1 : 0);
        transport.Requests.Should().HaveCount(allowed ? 2 : 1);
        if (allowed)
        {
            using var result = JsonDocument.Parse(transport.Requests[1].Messages.OfType<ModelToolResultMessage>().Single().Result.ToArray());
            result.RootElement.GetProperty("reason").GetString().Should().Be(SettingsNavigationTool.ResultReason);
        }
        else { receipt.Message.AssistantResponse.Should().BeNull(); }
        transport.Disposed.Should().BeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OrdinaryCopilotWithOptionalQuestionsRechecksAuthorityAfterSlowStartup(bool revoked)
    {
        using var f = new Fixture();
        var transport = new CopilotToolTransport("success") { Replies = [FinalAnswer] };
        var opened = false;
        var runtime = new RoutingCopilotRuntime(transport)
        {
            AfterOpen = () =>
            {
                f.Time.AdvanceWithDeadline(TimeSpan.FromSeconds(17));
                opened = true;
            },
        };
        var host = f.CopilotProfiles(runtime, new(f, f.Time));
        f.Time.AdditionalExpectedDeadline = ModelToolProtocol.Deadline;
        var admission = new CopilotConversationAdmission((_, _) => opened && revoked ? null : Profile(ProviderService.Copilot));
        await using var service = f.ConversationService(host, execution: host,
            copilotToolAdmission: admission, interactions: f.Questions);

        var queued = await service.SubmitQueuedAsync(new(f.Session, null), "Original hosted question",
            static () => true, Token, questionPresenter: NeverPresent);
        var receipt = (await queued.Completion.WaitAsync(Token)).RequireReceipt();

        opened.Should().BeTrue();
        if (revoked) { transport.Requests.Should().BeEmpty(); }
        else
        {
            receipt.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded, "terminal reason: {0}", receipt.Message.Reason);
            transport.Requests.Should().ContainSingle().Which.ClarificationAllowed.Should().BeTrue();
        }
        receipt.Message.AssistantResponse?.Body.Should().Be(revoked ? null : "The observed version is 1.0.",
            "terminal reason: {0}", receipt.Message.Reason);
        f.Audits.Count(item => string.Equals(item.ActionId, "model.copilot.transmission", StringComparison.Ordinal)
            && item.Outcome == Kora.Core.Auditing.SecurityAuditOutcome.Succeeded).Should().Be(revoked ? 0 : 1);
        f.Time.CheckInTimers.Should().Be(1);
        f.Questions.Snapshot.Questions.Should().BeEmpty();
        transport.Disposed.Should().BeTrue();
        host.IsQuiescent.Should().BeTrue();
    }

    [Theory]
    [InlineData(RequestOrigin.LocalUi)]
    [InlineData(RequestOrigin.ActivatedVoice)]
    public async Task CopilotSettingsRoutingBindsOneOrdinaryClarificationAndResumesTheExactTurn(RequestOrigin origin)
    {
        using var f = new Fixture(origin);
        var earlier = Earlier(f, 1);
        f.HistoryMessages[earlier.Request.RequestId] = earlier;
        f.AfterRetain = () => f.Retained = f.Retained! with { Sequence = 2 };
        f.HostedHistoryPage = (_, cursor, limit) => new(f.Session, 4, 2,
            [.. new[] { earlier, f.Retained! }.Where(item => item.Sequence > (cursor?.After ?? 0)).Take(limit)], null);
        var transport = new CopilotToolTransport("before-observation");
        var runtime = new RoutingCopilotRuntime(transport);
        var host = f.CopilotProfiles(runtime, new(f, f.Time));
        f.Time.AdditionalExpectedDeadline = ModelToolProtocol.Deadline;
        await using var service = f.ConversationService(host, execution: host,
            copilotToolAdmission: new CopilotConversationAdmission((_, _) => Profile(ProviderService.Copilot)),
            interactions: f.Questions);
        ConversationQuestionPresenter presenter = async (request, _, spec, expiry, _, token) =>
        {
            f.Questions.Change(snapshot => snapshot with { Intent = f.Task!.Task, Session = f.Session });
            var questions = new HostQuestionService(f.Questions, f.Time);
            var initial = (await questions.CreateAsync(request, spec, expiry, token)).Question!;
            return new(initial, await questions.SubmitAsync(initial.Key, new(["option-1"]), origin, token));
        };
        var queued = await service.SubmitQueuedAsync(new(f.Session, null), "original", () => true, Token,
            origin: origin, questionPresenter: presenter);
        var receipt = (await queued.Completion.WaitAsync(Token)).RequireReceipt();
        receipt.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        transport.Requests.Should().HaveCount(3);
        transport.Requests[0].Context.Evidence.Should().ContainSingle()
            .Which.Disclosure.Should().Be(ModelEvidenceDisclosure.HostedEligible);
        transport.Requests.Should().OnlyContain(request => request.Provenance.Request == receipt.Message.Request);
        var answer = transport.Requests[^1].Messages.OfType<ModelQuestionAnswerMessage>().Single();
        answer.Answer.Choices.Should().Equal("option-1");
        answer.Channel.Should().Be(origin);
        f.Questions.Snapshot.Grants.Should().BeEmpty();
        runtime.Streams.Should().Be(0);
    }

    private sealed class CopilotConversationAdmission(Func<WorkSessionAuthorization, int, ProviderProfileTuple?> resolve)
        : ICopilotConversationToolAdmission
    {
        internal List<WorkSessionAuthorization> Sessions { get; } = [];
        private ProviderProfileTuple? captured;
        public async Task<bool> ValidateCapturedAsync(WorkSessionAuthorization session, ModelToolContext context, CancellationToken token) =>
            await ResolveAsync(session, token) == captured;
        public Task<ProviderProfileTuple?> ResolveAsync(WorkSessionAuthorization session, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Sessions.Add(session);
            var value = resolve(session, Sessions.Count);
            captured ??= value;
            return Task.FromResult(value);
        }
    }

    private sealed class RoutingCopilotRuntime(CopilotToolTransport transport) : ICopilotToolTurnRuntime, ICopilotAnswerTurnRuntime
    {
        private readonly CopilotToolRuntime tools = new() { Transport = transport };
        private readonly SegmentedCopilotStream stream = new() { Updates = [(0, "streamed answer")], Answer = "streamed answer" };
        internal Action? AfterOpen { get; init; }
        internal byte[]? Input { get; private set; }
        internal int Streams => stream.Streams;
        public bool IsQuiescent => tools.IsQuiescent && stream.IsQuiescent;
        public Task<CopilotTurnReply> RunAsync(ModelTurnProvenance provenance, ProviderProfileTuple profile,
            ReadOnlyMemory<byte> context, Func<CancellationToken, ValueTask<bool>> current,
            Func<string, string, CancellationToken, ValueTask<CapabilityReply>> invoke,
            Func<CopilotTransmission, CancellationToken, ValueTask<bool>> admit, CancellationToken token)
        {
            Input = context.ToArray();
            return stream.RunAsync(provenance, profile, context, current, invoke, admit, token);
        }
        public Task<CopilotTurnReply> RunWithAnswerAsync(ModelTurnProvenance provenance, ProviderProfileTuple profile,
            ReadOnlyMemory<byte> context, Func<CancellationToken, ValueTask<bool>> current,
            Func<string, string, CancellationToken, ValueTask<CapabilityReply>> invoke,
            Func<CopilotTransmission, CancellationToken, ValueTask<bool>> admit,
            Func<ModelAnswerUpdate, CancellationToken, ValueTask> publish, CancellationToken token)
        {
            Input = context.ToArray();
            return stream.RunWithAnswerAsync(provenance, profile, context, current, invoke, admit, publish, token);
        }
        public async Task<IModelToolTransport?> OpenToolTurnAsync(ModelTurnProvenance provenance, ProviderProfileTuple profile,
            ModelContextEnvelope context, Func<CopilotTransmission, CancellationToken, ValueTask<bool>> admit,
            Func<CancellationToken, ValueTask<bool>> current, CancellationToken token)
        {
            Input = context.Serialize();
            var result = await tools.OpenToolTurnAsync(provenance, profile, context, admit, current, token);
            AfterOpen?.Invoke();
            return result;
        }
    }
}

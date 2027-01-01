using System.Collections.Immutable;
using System.Text;

using AwesomeAssertions;

using Kora.Application.Dependencies;
using Kora.Application.Hosting;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Mcp;
using Kora.Core.Providers;
using Kora.Core.Storage;

namespace Kora.Application.UnitTests.Dependencies;

public sealed partial class ModelTurnHostTests
{
    private static Fixture NativeRetryFixture()
    {
        var fixture = new Fixture { NativeRetrySupported = true, TrackPendingRecords = true };
        fixture.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        fixture.ProfileCatalogue.Expiry = fixture.Time.Now.AddHours(1);
        fixture.ProfilePreferences.Value = new(ProviderService.Local, [Profile()]);
        return fixture;
    }

    [Theory]
    [InlineData("current")]
    [InlineData("changed-account")]
    [InlineData("changed-model")]
    [InlineData("changed-after-observation")]
    [InlineData("no-catalogue")]
    [InlineData("legacy")]
    [InlineData("changed-policy")]
    [InlineData("changed-after-capture")]
    [InlineData("changed-options")]
    [InlineData("manual")]
    [InlineData("later")]
    [InlineData("command")]
    [InlineData("generation")]
    [InlineData("effect")]
    public async Task NativeRetryOfFailedTailRevalidatesTheExactAccountModelPolicyAndPath(string boundary)
    {
        using var f = NativeRetryFixture();
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        var target = new SessionWorkspaceEntry(f.Session, null);
        f.Adapter.Reply = new(ModelTurnOutcome.Unavailable, ModelProviderSelection.OllamaCandidate);
        var original = await service.SubmitAsync(target, "failed question", static () => true, Token);
        original.Message.RetryModel.Should().NotBeNull();
        f.Adapter.Reply = new(ModelTurnOutcome.Succeeded, ModelProviderSelection.OllamaCandidate, new("second answer", null));
        using var root = f.Root();
        if (boundary is "later")
        {
            var queue = await service.ReadPendingConversationAsync(target, static () => true, Token);
            await service.ResumePendingConversationAsync(target, queue.Revision, static () => true, Token);
            await service.SubmitAsync(target, "later prompt", static () => true, Token);
        }
        if (boundary is "command")
        {
            f.NativeCommandEntries = [new(f.Request, f.Session.Generation, 1, original.Message.Sequence, f.Time.Now, f.Time.Now,
                "version", KoraEntryRetention.Content, KoraEntryOutcome.Information, "Version", "later command")];
        }
        if (boundary is "generation") { target = new(f.Session = f.Session with { Generation = new(2) }, null); }
        if (boundary is "effect")
        {
            var id = original.Message.Request.RequestId;
            f.NativeSettlements[id] = f.NativeSettlements[id] with { Effects = ConversationAttemptEffects.ConsequentialDispatchObserved };
        }
        if (boundary is "changed-account")
        {
            f.ProfileCatalogue.Account = "other";
            f.ProfileCatalogue.BindingVariant = "other-account";
        }
        if (boundary is "changed-model") { f.ProfileCatalogue.BindingVariant = "replaced-model"; }
        if (boundary is "changed-after-observation")
        { f.ProfileCatalogue.AfterObservation = () => f.ProfileCatalogue.BindingVariant = "replaced-model"; }
        if (boundary is "legacy")
        {
            original = original with { Message = original.Message with { RetryModel = null } };
            f.PendingRecords[original.Message.Request.RequestId] = original;
            await service.Invoking(value => value.ReviewNativeRetryAsync(target, original.Message, static () => true, Token))
                .Should().ThrowAsync<InvalidOperationException>().WithMessage("*original model was not recorded*");
        }
        else if (boundary is "no-catalogue")
        {
            await using var other = f.ConversationService(f.PolicyHost, execution: f.PolicyHost);
            await other.Invoking(value => value.ReviewNativeRetryAsync(target, original.Message, static () => true, Token))
                .Should().ThrowAsync<InvalidOperationException>().WithMessage("*original model*");
        }
        else if (boundary is "changed-account" or "changed-model" or "changed-after-observation" or "effect" or "later" or "command" or "generation")
        {
            await service.Invoking(value => value.ReviewNativeRetryAsync(target, original.Message, static () => true, Token))
                .Should().ThrowAsync<InvalidOperationException>();
        }
        else
        {
            var review = await service.ReviewNativeRetryAsync(target, original.Message, static () => true, Token);
            if (boundary is "manual")
            {
                var queue = await service.ReadPendingConversationAsync(target, static () => true, Token);
                await service.SetManualDispatchHoldAsync(queue.DispatchControl!, ConversationDispatchHoldReason.OriginalUser,
                    static () => true, Token);
            }
            if (boundary is "changed-policy") { f.SessionProfileRevision++; }
            if (boundary is "changed-after-capture") { f.ProfileCatalogue.BindingVariant = "definition-changed"; }
            if (boundary is "changed-options") { f.ProfileCatalogue.Reasoning = "new-option"; }
            if (boundary is "current")
            {
                var result = await service.ConfirmNativeRetryAsync(review, Token);
                result.Message.AssistantResponse!.Body.Should().Be("second answer");
                f.Adapter.Profile.Should().Be(Profile());
                f.Adapter.Calls.Should().Be(2);
                f.NativeLinks.Should().ContainSingle();
                return;
            }
            await service.Invoking(value => value.ConfirmNativeRetryAsync(review, Token)).Should().ThrowAsync<InvalidOperationException>();
        }
        f.Adapter.Calls.Should().Be(boundary is "later" ? 2 : 1);
        f.NativeLinks.Should().BeEmpty();
        f.PendingRecords[original.Message.Request.RequestId].Message.Should().Be(original.Message);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NativeRetryOfFailedHostedPromptRechecksFinalTransmissionAfterComposerSwitch(bool revoke)
    {
        using var f = NativeRetryFixture();
        var runtime = new HostedRuntime { Reply = new(ModelTurnOutcome.QuotaExceeded) };
        var host = f.CopilotProfiles(runtime, new(f, f.Time));
        f.HostedProcessing = SessionHostedProcessingAuthorization.AllowEligibleHistory;
        f.HostedHistoryPage = (_, _, _) => new(f.Session, 1, 1, [f.PendingRecords.Values.Single().Message], null);
        await using var service = f.ConversationService(host, execution: host);
        var target = new SessionWorkspaceEntry(f.Session, null);
        var failed = await service.SubmitAsync(target, "same hosted question", static () => true, Token);
        failed.Message.Outcome.Should().Be(ModelTurnOutcome.QuotaExceeded);
        f.SessionOverrides = new(ProviderService.Local);
        f.SessionProfileRevision++;
        using var root = f.Root();
        var review = await service.ReviewNativeRetryAsync(target, failed.Message, static () => true, Token);
        runtime.Reply = new(ModelTurnOutcome.Succeeded, "new hosted answer");
        if (revoke)
        {
            runtime.BeforeTransmission = () => f.ProfileCatalogue.BindingVariant = "revoked";
            await service.Invoking(value => value.ConfirmNativeRetryAsync(review, Token))
                .Should().ThrowAsync<ConversationSubmissionUnconfirmedException>();
            f.PendingRecords.Values.Should().NotContain(entry => entry.Message.AssistantResponse != null);
            host.IsQuiescent.Should().BeTrue();
        }
        else
        {
            var receipt = await service.ConfirmNativeRetryAsync(review, Token);
            receipt.Message.AssistantResponse!.Body.Should().Be("new hosted answer");
        }
        runtime.Transmissions.Should().Be(revoke ? 1 : 2);
        runtime.Sends.Should().OnlyContain(item => item.Profile == Profile(ProviderService.Copilot));
        f.Adapter.Calls.Should().Be(0);
    }

    [Fact]
    public async Task NativeRetryOfFailedClaudePromptMeasuresAndSendsWithTheSameHostedProfile()
    {
        using var f = NativeRetryFixture();
        var runtime = new ClaudeRuntime();
        var host = f.ClaudeProfiles(runtime, new(f, f.Time));
        f.HostedProcessing = SessionHostedProcessingAuthorization.AllowEligibleHistory;
        var model = (await f.ProfileCatalogue.ObserveAsync(Token)).For(ProviderService.Claude).Models.Single();
        var original = SeedFailedRetry(f);
        var execution = original.Execution! with { Selection = model.Selection };
        var failed = original with
        {
            Execution = execution,
            RetryModel = new(model.Id, model.Reasoning.Single().Id, model.Context.Single().Id, model.Binding),
        };
        f.PendingRecords[failed.Request.RequestId] = f.PendingRecords[failed.Request.RequestId] with { Message = failed };
        f.NativeSettlements[failed.Request.RequestId] = new(execution, failed.Generation, new(3), Guid.NewGuid(),
            ConversationAttemptEffects.NoConsequentialDispatch);
        f.SessionOverrides = new(ProviderService.Local);
        await using var service = f.ConversationService(host, execution: host);
        using var root = f.Root();
        var review = await service.ReviewNativeRetryAsync(new(f.Session, null), failed, static () => true, Token);
        var result = await service.ConfirmNativeRetryAsync(review, Token);
        result.Message.AssistantResponse!.Body.Should().Be("genuine Claude answer");
        runtime.Sends.Should().ContainSingle().Which.Profile.Should().Be(Profile(ProviderService.Claude));
        runtime.Context!.ToolMode.Should().Be(ModelToolMode.None);
        f.Adapter.Calls.Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OrdinaryLocalContinuationUsesEarlierUserAndAssistantTextAfterASessionModelChange(bool localAnswer)
    {
        using var f = NativeRetryFixture();
        f.ProfileCatalogue.ExtraModels = ["second-model"];
        var registrations = new RegistrationSource
        {
            Resolve = (selection, _, _) => Task.FromResult<ModelProviderRegistration?>(
                new(selection, Fixture.Gates(selection), f.Time.Now.AddHours(1), f.Adapter)),
        };
        var host = f.ConfiguredProfiles(registrationSource: registrations);
        await using var service = f.ConversationService(host, execution: host);
        var target = new SessionWorkspaceEntry(f.Session, null);
        f.Adapter.Reply = new(ModelTurnOutcome.Succeeded, ModelProviderSelection.OllamaCandidate, new("Earlier assistant answer", null));
        f.Adapter.OnRun = () => f.Adapter.Reply = f.Adapter.Reply with { ReportedSelection = f.Adapter.Provenance!.Selection };
        var earlier = await service.SubmitAsync(target, "Earlier user question", static () => true, Token);
        earlier.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        earlier.HistoryUsage.Should().BeNull();
        if (!localAnswer)
        {
            f.Adapter.OnTool = async invoke =>
                (await invoke(Kora.Core.Tools.ReadOnlyCapabilityCatalog.Version, "{}", Token)).Outcome.Should().Be(Kora.Core.Tools.CapabilityOutcome.Succeeded);
        }
        f.SessionOverrides = SessionProviderOverrides.Inherit.Select(Profile() with { Model = new("second-model") },
            SessionProviderField.Model);
        f.Adapter.Calls.Should().Be(1, "changing model settings must not submit another request");
        f.PendingRecords.Should().ContainSingle();
        var result = localAnswer
            ? await service.SubmitLocalAnswerAsync(target, "Continue this conversation", static () => true, Token)
            : await service.SubmitAsync(target, "Continue this conversation", static () => true, Token);
        result.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        result.HistoryUsage.Should().Be(new ConversationHistoryUsage(2, 0, 0));
        result.Message.OrdinaryText.Should().Be(localAnswer);
        if (localAnswer) { result.Message.Observations.Should().BeNull(); }
        else
        {
            result.Message.Observations!.Items.Should().ContainSingle().Which.CapabilityId
                .Should().Be(Kora.Core.Tools.ReadOnlyCapabilityCatalog.Version);
        }
        f.Adapter.Profile!.Model.Value.Should().Be("second-model");
        Encoding.UTF8.GetString(f.Adapter.Wire!).Should().Contain("Earlier user question")
            .And.Contain("Earlier assistant answer").And.Contain("Continue this conversation");
        using var wire = System.Text.Json.JsonDocument.Parse(f.Adapter.Wire!);
        wire.RootElement.GetProperty("ToolMode").GetInt32().Should().Be((int)(localAnswer
            ? ModelToolMode.None : ModelToolMode.InteractiveConversation));
        var policy = wire.RootElement.GetProperty("SystemPolicy").GetString()!;
        policy.Should().Contain(Kora.Application.Configuration.RegisteredSettings.RegisteredSettingSuggestions.ModelPolicy)
            .And.Contain(Kora.Core.Memory.ModelProposals.ModelMemoryProposal.ModelPolicy)
            .And.Contain(ModelHistoryContextProposal.ModelPolicy)
            .And.Contain(LocalConversationPathContext.Policy)
            .And.NotContain("no history, memory, attachment");
        var history = wire.RootElement.GetProperty("Evidence").EnumerateArray().ToArray();
        history.Should().HaveCount(2);
        for (var index = 0; index < history.Length; index++)
        {
            using var content = System.Text.Json.JsonDocument.Parse(history[index].GetProperty("Content").GetString()!);
            content.RootElement.GetProperty("Role").GetString().Should().Be(index == 0 ? "USER" : "ASSISTANT");
            content.RootElement.GetProperty("Body").GetString().Should().Be(index == 0 ? earlier.Message.Body : earlier.Message.AssistantResponse!.Body);
            content.RootElement.GetProperty("Sequence").GetInt64().Should().Be(earlier.Message.Sequence);
        }
        f.NativeLinks.Should().BeEmpty("ordinary continuation must not create a retry branch");
        f.ProfilePreferences.Writes.Should().Be(0);
        f.Adapter.Calls.Should().Be(2);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OrdinaryHistoryEvidenceBindsOnlyExactEarlierSourcesToTheCurrentRequest(bool metadataAvailable)
    {
        using var f = NativeRetryFixture();
        var host = f.ConfiguredProfiles();
        var target = new SessionWorkspaceEntry(f.Session, null);
        var workspace = new SessionWorkspaceService(f, new(f), f,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<SessionWorkspaceService>.Instance);
        var metadata = new Kora.Application.Tools.ConversationMetadataTool(workspace, f, f.Questions, f.Time);
        if (metadataAvailable)
        { metadata.BindPresenter((_, _, _, _) => throw new InvalidOperationException("No metadata operation was requested.")); }
        await using var earlierService = f.ConversationService(host, execution: host);
        var earlier = (await earlierService.SubmitAsync(target, "Exact earlier source", static () => true, Token)).Message;
        var admission = new TestAdmission(ModelTurnOutcome.Unavailable);
        await using var service = f.ConversationService(admission, metadataTool: metadata);
        var result = await service.SubmitAsync(target, "Current request is not history", static () => true, Token);
        var context = admission.Context!;
        context.UserRequest.Should().Be(result.Message.Body);
        context.Evidence.Select(item => item.HistorySource!.Role)
            .Should().Equal(ConversationHistoryRole.User, ConversationHistoryRole.Assistant);
        context.Evidence.Should().OnlyContain(item => item.Request == result.Message.Request
            && item.HistorySource!.Request == earlier.Request.RequestId
            && item.HistorySource.Revision == earlier.Revision && item.HistorySource.Sequence == earlier.Sequence
            && item.HistorySource.Generation == earlier.Generation);
        if (metadataAvailable)
        {
            context.SystemPolicy.Should().Contain(Kora.Core.Tools.SessionMetadataTool.ConversationPolicy);
            context.Tools.Should().Contain(tool => tool.Id == Kora.Core.Tools.SessionMetadataTool.Id);
        }
        f.Adapter.Calls.Should().Be(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RequestOnlyLocalChoiceUsesEarlierConversationWithoutChangingSessionOrApplicationDefaults(bool hostedDefault)
    {
        using var f = NativeRetryFixture();
        f.ProfileCatalogue.FieldCatalogue = true;
        var session = f.SessionOverrides.Serialize();
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        var target = new SessionWorkspaceEntry(f.Session, null);
        await service.SubmitLocalAnswerAsync(target, "Earlier local question", static () => true, Token);
        f.Adapter.Calls.Should().Be(1);
        f.ProfilePreferences.Value = new(hostedDefault ? ProviderService.Claude : ProviderService.Local, [Profile()]);
        var saved = f.ProfilePreferences.Value.Serialize();
        var commands = LocalProfileCommands(f, service);
        var chosen = Profile() with { Reasoning = new("exact-effort"), Context = new("exact-window") };
        var review = (await commands.ExecuteAsync(LocalProfileCommand(f, "Continue with this request-only choice", chosen),
            RequestOrigin.LocalUi, static () => true, Token)).RequestReview!;
        f.Adapter.Calls.Should().Be(1);
        var receipt = (await commands.ExecuteAsync(LocalProfileConfirm(review),
            RequestOrigin.LocalUi, static () => true, Token)).RequestSubmission!;
        receipt.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        receipt.HistoryUsage.Should().Be(new ConversationHistoryUsage(2, 0, 0));
        f.Adapter.Profile.Should().Be(chosen);
        using var wire = System.Text.Json.JsonDocument.Parse(f.Adapter.Wire!);
        wire.RootElement.GetProperty("ToolMode").GetInt32().Should().Be((int)ModelToolMode.None);
        Encoding.UTF8.GetString(f.Adapter.Wire!).Should().Contain("Earlier local question").And.Contain("answer");
        if (!hostedDefault)
        {
            await service.SubmitLocalAnswerAsync(target, "Next local send", static () => true, Token);
            f.Adapter.Calls.Should().Be(3);
            f.Adapter.Profile.Should().Be(Profile());
        }
        f.ProfilePreferences.Value.Serialize().Should().Be(saved);
        f.ProfilePreferences.Writes.Should().Be(0);
        f.SessionOverrides.Serialize().Should().Be(session);
    }

    [Fact]
    public async Task OrdinaryLocalContinuationReportsWholeHistoryOmittedAtTheInputBound()
    {
        using var f = NativeRetryFixture();
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        var target = new SessionWorkspaceEntry(f.Session, null);
        for (var index = 0; index < 10; index++)
        { (await service.SubmitAsync(target, "Earlier question " + index, static () => true, Token)).Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded); }
        var result = await service.SubmitAsync(target, "New question", static () => true, Token);
        result.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        var usage = result.HistoryUsage!;
        usage.Omitted.Should().BeGreaterThan(0);
        usage.Included.Should().BeLessThanOrEqualTo(ModelContextEnvelope.MaximumEvidenceItems);
        (usage.Included + usage.Omitted + usage.Ineligible).Should().Be(20);
        Encoding.UTF8.GetString(f.Adapter.Wire!).Should().Contain("Earlier question 9").And.NotContain("Earlier question 0");
        f.Adapter.Wire!.Length.Should().BeLessThanOrEqualTo(ModelContextEnvelope.MaximumInputUtf8Bytes);
    }

    [Fact]
    public async Task OrdinaryContinuationCannotFallBackToBareInputWhenPrivateHistoryAdmissionIsRevoked()
    {
        using var f = NativeRetryFixture();
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        var target = new SessionWorkspaceEntry(f.Session, null);
        await service.SubmitAsync(target, "Earlier private question", static () => true, Token);
        f.NativePathProjection = path => { f.ControlRevision++; return path; };
        await service.Invoking(owner => owner.SubmitAsync(target, "Must not run without history", static () => true, Token))
            .Should().ThrowAsync<InvalidOperationException>();
        f.Adapter.Calls.Should().Be(1);
        f.PendingRecords.Should().ContainSingle();
    }

    [Theory]
    [InlineData("ask about AI service settings: list models", ModelToolMode.ProviderSettings)]
    [InlineData("maintenance check", ModelToolMode.ApplicationMaintenance)]
    public async Task DedicatedLocalCommandModesDoNotAcquireOrdinaryConversationHistory(string body, ModelToolMode mode)
    {
        using var f = NativeRetryFixture();
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        var target = new SessionWorkspaceEntry(f.Session, null);
        await service.SubmitAsync(target, "Earlier unrelated private question", static () => true, Token);
        var admission = new TestAdmission(ModelTurnOutcome.Unavailable);
        await using var explicitService = f.ConversationService(admission);
        var result = await explicitService.SubmitAsync(target, body, static () => true, Token);
        result.Message.Outcome.Should().Be(ModelTurnOutcome.Unavailable);
        result.HistoryUsage.Should().BeNull();
        admission.Context!.ToolMode.Should().Be(mode);
        admission.Context.Evidence.Should().BeEmpty();
        f.Adapter.Calls.Should().Be(1);
    }

    [Theory]
    [InlineData(ProviderService.Copilot)]
    [InlineData(ProviderService.Claude)]
    [InlineData(ProviderService.Copilot, true)]
    public async Task HostedRetryIncludesGenuineHostedAssistantHistoryButNotAnEarlierUnavailableTurn(ProviderService provider, bool resourceAnswer = false)
    {
        using var f = NativeRetryFixture();
        f.ProviderPreferences.Mode = ModelProviderMode.HostedPreferred;
        f.HostedHistoryPage = (_, cursor, limit) =>
        {
            var messages = f.PendingRecords.Values.Select(item => item.Message).OrderBy(item => item.Sequence).ToArray();
            return new(f.Session, messages.Sum(message => message.Revision), messages.Last().Sequence,
                [.. messages.Where(message => message.Sequence > (cursor?.After ?? 0)).Take(limit)], null);
        };
        var local = f.ConfiguredProfiles();
        var target = new SessionWorkspaceEntry(f.Session, null);
        f.Adapter.Reply = new(ModelTurnOutcome.Unavailable, ModelProviderSelection.OllamaCandidate);
        await using (var old = f.ConversationService(local, execution: local))
        { await old.SubmitAsync(target, "Unavailable earlier user prompt", static () => true, Token); }
        var copilot = new HostedRuntime();
        var claude = new ClaudeRuntime();
        var host = provider == ProviderService.Copilot
            ? resourceAnswer ? f.CopilotProfiles(new RoutingCopilotRuntime(new CopilotToolTransport("success")), new(f, f.Time))
                : f.CopilotProfiles(copilot, new(f, f.Time))
            : f.ClaudeProfiles(claude, new(f, f.Time));
        f.HostedProcessing = SessionHostedProcessingAuthorization.AllowEligibleHistory;
        var workspace = new SessionWorkspaceService(f, new(f), f,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<SessionWorkspaceService>.Instance);
        var metadata = new Kora.Application.Tools.ConversationMetadataTool(workspace, f, f.Questions, f.Time);
        if (resourceAnswer)
        { metadata.BindPresenter((_, _, _, _) => throw new InvalidOperationException("No metadata operation was requested.")); }
        await using var service = f.ConversationService(host, execution: host, metadataTool: metadata,
            copilotToolAdmission: resourceAnswer ? new CopilotConversationAdmission((_, _) => Profile(ProviderService.Copilot)) : null);
        var earlierHosted = await service.SubmitAsync(target, "Earlier hosted prompt", static () => true, Token);
        earlierHosted.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        if (resourceAnswer)
        {
            f.PendingRecords[earlierHosted.Message.Request.RequestId] = earlierHosted with
            {
                Message = earlierHosted.Message with { ResourceLineage = new(1, earlierHosted.Message.Execution!,
                    [new(Kora.Core.Tools.SessionMetadataTool.Id, new(Guid.NewGuid()), new string('a', 64))]) },
            };
        }
        var source = await service.SubmitAsync(target, "Selected prompt", static () => true, Token);
        source.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        using var root = f.Root();
        var review = await service.ReviewNativeRetryAsync(target, source.Message, static () => true, Token);
        review.Included.Should().Be(resourceAnswer ? 1 : 2);
        review.Ineligible.Should().Be(resourceAnswer ? 3 : 2);
        (await service.ConfirmNativeRetryAsync(review, Token)).Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        f.PendingRecords.Should().HaveCount(4);
        f.NativeLinks.Should().ContainSingle();
    }

    [Fact]
    public async Task WithdrawalOfHistorySupportBeforeTheFirstReadCannotInventAnActivePath()
    {
        using var f = NativeRetryFixture();
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        var observations = 0;
        f.NativeRetryAvailability = () => ++observations == 1;
        var result = await service.SubmitAsync(new(f.Session, null), "Original ordinary prompt", static () => true, Token);
        result.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        f.NativeLinks.Should().BeEmpty();
        f.Adapter.Calls.Should().Be(1);
        Encoding.UTF8.GetString(f.Adapter.Wire!).Should().Contain("Original ordinary prompt");
    }

    [Fact]
    public async Task EarlierUnsettledInputIsCountedAsIneligibleRatherThanInventingHistoryOutput()
    {
        using var f = NativeRetryFixture();
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        var target = new SessionWorkspaceEntry(f.Session, null);
        var earlier = await service.SubmitAsync(target, "Earlier input", static () => true, Token);
        var selected = await service.SubmitAsync(target, "Selected prompt", static () => true, Token);
        f.PendingRecords[earlier.Message.Request.RequestId] = new(earlier.Message with
        { Revision = 2, Outcome = null, Reason = null, AssistantResponse = null },
            new(earlier.Message.Request, new(2), HostTaskState.DispatchRecorded));
        using var root = f.Root();
        var review = await service.ReviewNativeRetryAsync(target, selected.Message, static () => true, Token);
        review.Included.Should().Be(0);
        review.Ineligible.Should().Be(2);
        f.NativeLinks.Should().BeEmpty();
        f.Adapter.Calls.Should().Be(2);
    }

    [Theory]
    [InlineData("local", 1)]
    [InlineData("unrecorded", 1)]
    [InlineData("copilot", 0)]
    public async Task UnconfirmedEarlierInputIsLocalHistoryOnlyWhenNoCopilotNativeSessionMayHoldIt(string execution, int included)
    {
        using var f = NativeRetryFixture();
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        var target = new SessionWorkspaceEntry(f.Session, null);
        var earlier = await service.SubmitAsync(target, "Earlier input", static () => true, Token);
        var selected = await service.SubmitAsync(target, "Selected prompt", static () => true, Token);
        f.PendingRecords[earlier.Message.Request.RequestId] = earlier with
        {
            Message = earlier.Message with
            {
                Outcome = ModelTurnOutcome.Unknown, AssistantResponse = null,
                Version = execution is "unrecorded" ? 1 : 2,
                Revision = execution is "unrecorded" ? 2 : earlier.Message.Revision,
                ExecutionMetadataRevision = execution is "unrecorded" ? null : earlier.Message.ExecutionMetadataRevision,
                Execution = execution switch
                {
                    "unrecorded" => null,
                    "copilot" => earlier.Message.Execution! with { Selection = ModelProviderSelection.CopilotCandidate },
                    _ => earlier.Message.Execution,
                },
            },
        };
        using var root = f.Root();
        var review = await service.ReviewNativeRetryAsync(target, selected.Message, static () => true, Token);
        review.Included.Should().Be(included);
        review.Ineligible.Should().Be(2 - included);
        f.NativeLinks.Should().BeEmpty();
        f.Adapter.Calls.Should().Be(2);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AReviewedRequestOnlyProfileAfterNativeRetryStillUsesItsExactModelOptions(bool stale)
    {
        using var f = NativeRetryFixture();
        f.ProfileCatalogue.FieldCatalogue = true;
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        var target = new SessionWorkspaceEntry(f.Session, null);
        await service.SubmitAsync(target, "Earlier retained prefix", static () => true, Token);
        var original = await service.SubmitAsync(target, "Original prompt", static () => true, Token);
        using var root = f.Root();
        var retry = await service.ReviewNativeRetryAsync(target, original.Message, static () => true, Token);
        await service.ConfirmNativeRetryAsync(retry, Token);
        var chosen = Profile() with { Reasoning = new("exact-effort"), Context = new("exact-window") };
        var commands = LocalProfileCommands(f, service);
        var preview = await commands.ExecuteAsync(LocalProfileCommand(f, "New reviewed request", chosen),
            RequestOrigin.LocalUi, static () => true, Token);
        if (stale)
        {
            f.ProfileCatalogue.BindingVariant = "changed-definition";
            f.ProfileCatalogue.Revision++;
            await commands.Invoking(owner => owner.ExecuteAsync(LocalProfileConfirm(preview.RequestReview!),
                RequestOrigin.LocalUi, static () => true, Token)).Should().ThrowAsync<InvalidOperationException>();
            f.Adapter.Calls.Should().Be(3);
            f.PendingRecords.Should().HaveCount(3);
            f.ProfilePreferences.Writes.Should().Be(0);
            return;
        }
        var completed = await commands.ExecuteAsync(LocalProfileConfirm(preview.RequestReview!),
            RequestOrigin.LocalUi, static () => true, Token);
        completed.RequestSubmission!.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        f.Adapter.Profile!.Reasoning.Should().Be(chosen.Reasoning);
        f.Adapter.Profile.Context.Should().Be(chosen.Context);
        Encoding.UTF8.GetString(f.Adapter.Wire!).Should().Contain("Earlier retained prefix");
        using (var wire = System.Text.Json.JsonDocument.Parse(f.Adapter.Wire!))
        { wire.RootElement.GetProperty("ToolMode").GetInt32().Should().Be((int)ModelToolMode.None); }
        f.ProfilePreferences.Writes.Should().Be(0);
        f.SessionOverrides.Should().Be(SessionProviderOverrides.Inherit);
        f.Adapter.Calls.Should().Be(4);
        await service.SubmitLocalAnswerAsync(target, "An ordinary local answer", static () => true, Token);
        f.Adapter.Profile!.Reasoning.Should().Be(Profile().Reasoning);
        f.Adapter.Profile.Context.Should().Be(Profile().Context);
        using (var wire = System.Text.Json.JsonDocument.Parse(f.Adapter.Wire!))
        { wire.RootElement.GetProperty("ToolMode").GetInt32().Should().Be((int)ModelToolMode.None); }
        f.Adapter.Calls.Should().Be(5);
    }

    [Fact]
    public async Task StoreReadbackOfAnAlreadyCommittedRetryNeverStartsAnotherExecution()
    {
        using var f = NativeRetryFixture();
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        var target = new SessionWorkspaceEntry(f.Session, null);
        var original = await service.SubmitAsync(target, "Original prompt", static () => true, Token);
        using var root = f.Root();
        var review = await service.ReviewNativeRetryAsync(target, original.Message, static () => true, Token);
        f.NativeRetryAlreadyCommitted = true;
        await service.Invoking(owner => owner.ConfirmNativeRetryAsync(review, Token))
            .Should().ThrowAsync<ConversationSubmissionUnconfirmedException>();
        f.NativeLinks.Should().ContainSingle();
        f.PendingRecords.Should().HaveCount(2);
        f.Adapter.Calls.Should().Be(1);
    }

    [Fact]
    public async Task ANewUserSubmissionDuringRetryProviderValidationKeepsItsOwnAdmissionAndCannotBeHidden()
    {
        using var f = NativeRetryFixture();
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        var target = new SessionWorkspaceEntry(f.Session, null);
        var original = await service.SubmitAsync(target, "Original prompt", static () => true, Token);
        using var root = f.Root();
        var review = await service.ReviewNativeRetryAsync(target, original.Message, static () => true, Token);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<ConversationQueuedSubmission>? competing = null;
        f.ProfileCatalogue.BeforeObservation = () =>
        {
            f.ProfileCatalogue.BeforeObservation = null;
            competing = service.SubmitQueuedAsync(target, "A separate new user prompt", static () => true, Token,
                validateSource: async token => await release.Task.WaitAsync(token));
            return Task.CompletedTask;
        };
        try
        {
            await service.Invoking(owner => owner.ConfirmNativeRetryAsync(review, Token)).Should().ThrowAsync<InvalidOperationException>();
            competing.Should().NotBeNull();
            f.PendingRecords.Should().ContainSingle();
            f.NativeLinks.Should().BeEmpty();
            f.Adapter.Calls.Should().Be(1);
        }
        finally
        {
            release.TrySetResult();
            if (competing is not null)
            {
                var accepted = await competing;
                (await accepted.Completion).RequireReceipt().Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
            }
        }
        f.Adapter.Calls.Should().Be(2);
    }

    [Theory]
    [InlineData("current")]
    [InlineData("history-budget")]
    [InlineData("prompt-budget")]
    [InlineData("earlier-reference")]
    [InlineData("tools-disabled")]
    public async Task NativeClaudeRetryUsesTheExactMeasuredInputAndNeverExportsLocalAssistantAnswers(string boundary)
    {
        using var f = NativeRetryFixture();
        var local = f.ConfiguredProfiles();
        await using var earlier = f.ConversationService(local, execution: local);
        var target = new SessionWorkspaceEntry(f.Session, null);
        f.Adapter.Reply = new(ModelTurnOutcome.Succeeded, ModelProviderSelection.OllamaCandidate, new("LOCAL_ANSWER_EXCLUDED", null));
        ConversationSubmissionReceipt? first = null;
        for (var index = 0; index < 8; index++)
        {
            var message = await earlier.SubmitAsync(target, new string((char)('a' + index), 3200), static () => true, Token);
            first ??= message;
        }
        var original = await earlier.SubmitAsync(target, "Original prompt", static () => true, Token);
        var runtime = new ClaudeRuntime
        {
            HistoryInputBytes = context => boundary is "prompt-budget" ? SessionConversationService.ClaudeToolHistoryInputUtf8Bytes + 1
                : context.Serialize().Length * (boundary is "history-budget" ? 4 : 1),
        };
        var host = f.ClaudeProfiles(runtime, new(f, f.Time));
        f.HostedProcessing = SessionHostedProcessingAuthorization.AllowEligibleHistory;
        using var root = f.Root();
        using var mcpSource = boundary is "tools-disabled" ? new McpSource(audit: f.CancelAudit) : null;
        if (mcpSource is not null) { mcpSource.Capabilities!.SetServerEnabled(KoraMcpCatalog.ServerId, false); }
        await using var service = mcpSource is null ? f.ConversationService(host, execution: host)
            : McpService(f, host, mcpSource, new McpBroker(mcpSource.Account), new McpApprovals(f), await mcpSource.Policy());
        if (boundary is "earlier-reference")
        {
            var prefix = first!;
            f.NativePathProjection = path =>
            {
                f.PendingRecords[prefix.Message.Request.RequestId] = prefix with { Message = prefix.Message with { Revision = 2 } };
                return path;
            };
        }
        if (boundary is "prompt-budget" or "earlier-reference")
        {
            await service.Invoking(owner => owner.ReviewNativeRetryAsync(target, original.Message, static () => true, Token))
                .Should().ThrowAsync<InvalidOperationException>();
            runtime.Calls.Should().Be(0);
            f.NativeLinks.Should().BeEmpty();
        }
        else
        {
            var review = await service.ReviewNativeRetryAsync(target, original.Message, static () => true, Token);
            review.Ineligible.Should().Be(8);
            review.Included.Should().BeGreaterThan(0);
            if (boundary is "history-budget") { review.Omitted.Should().BeGreaterThan(0); }
            else { review.Omitted.Should().Be(0); }
            (await service.ConfirmNativeRetryAsync(review, Token)).Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
            Encoding.UTF8.GetString(runtime.Context!.Serialize()).Should().NotContain("LOCAL_ANSWER_EXCLUDED");
            runtime.HistoryInputBytes(runtime.Context).Should().BeLessThanOrEqualTo(SessionConversationService.ClaudeToolHistoryInputUtf8Bytes);
            runtime.Calls.Should().Be(1);
            if (boundary is "tools-disabled") { runtime.Context.ToolMode.Should().Be(ModelToolMode.None); }
        }
        f.Adapter.Calls.Should().Be(9);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [InlineData(false, "  changed prompt\r\nsecond line  ")]
    public async Task NativeRetryUsesTheActivePrefixAndPreservesEveryPhysicalOriginal(bool timedOut, string? edit = null)
    {
        using var f = NativeRetryFixture();
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        var target = new SessionWorkspaceEntry(f.Session, null);
        var prefix = await service.SubmitAsync(target, "earlier prefix", static () => true, Token);
        if (timedOut) { f.Adapter.Reply = new(ModelTurnOutcome.TimedOut, ModelProviderSelection.OllamaCandidate, Reason: ModelTurnReason.DeadlineExceeded); }
        var original = await service.SubmitAsync(target, "unchanged original prompt", static () => true, Token);
        f.Adapter.Reply = new(ModelTurnOutcome.Succeeded, ModelProviderSelection.OllamaCandidate, new("answer", null));
        var later = timedOut ? null : await service.SubmitAsync(target, "later excluded prompt", static () => true, Token);
        using var root = f.Root();

        var review = await service.ReviewNativeRetryAsync(target, original.Message, static () => true, Token, edit);
        review.Body.Should().Be(edit ?? original.Message.Body);
        review.Included.Should().Be(2);
        review.Omitted.Should().Be(0);
        review.Ineligible.Should().Be(0);
        review.LaterMessages.Should().Be(timedOut ? 0 : 1);
        review.LaterCommandReplies.Should().Be(0);
        review.Model.Should().Contain("exact-model");
        var retried = await service.ConfirmNativeRetryAsync(review, Token);

        retried.Message.Body.Should().Be(review.Body);
        using var sent = System.Text.Json.JsonDocument.Parse(f.Adapter.Wire!);
        sent.RootElement.GetProperty("UserRequest").GetString().Should().Be(review.Body);
        retried.Message.Request.Should().NotBe(original.Message.Request);
        retried.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        Encoding.UTF8.GetString(f.Adapter.Wire!).Should().Contain(prefix.Message.Body).And.NotContain("later excluded prompt");
        original.HistoryUsage.Should().Be(new ConversationHistoryUsage(2, 0, 0));
        f.PendingRecords[original.Message.Request.RequestId].Should().Be(original with { HistoryUsage = null });
        if (later is not null) { f.PendingRecords[later.Message.Request.RequestId].Should().Be(later with { HistoryUsage = null }); }
        (await service.ReadActivePathAsync(target, static () => true, Token))!.Active
            .Select(item => item.Request).Should().Equal(prefix.Message.Request, retried.Message.Request);
        await service.Invoking(value => value.ConfirmNativeRetryAsync(review, Token)).Should().ThrowAsync<InvalidOperationException>();
        await service.SubmitAsync(target, "ordinary next prompt", static () => true, Token);
        Encoding.UTF8.GetString(f.Adapter.Wire!).Should().Contain(prefix.Message.Body).And.NotContain("later excluded prompt");
        if (edit is not null) { Encoding.UTF8.GetString(f.Adapter.Wire!).Should().Contain("changed prompt").And.NotContain(original.Message.Body); }
        f.PendingRecords.Should().HaveCount(timedOut ? 4 : 5);
    }

    [Theory]
    [InlineData("unsupported")]
    [InlineData("done")]
    [InlineData("origin")]
    [InlineData("private")]
    [InlineData("changed-message")]
    [InlineData("running")]
    [InlineData("task")]
    [InlineData("settlement")]
    [InlineData("effect")]
    [InlineData("later-running")]
    [InlineData("later-settlement")]
    [InlineData("later-effect")]
    [InlineData("generation")]
    [InlineData("kora")]
    [InlineData("owner")]
    [InlineData("inactive")]
    [InlineData("foreign-task")]
    [InlineData("later-reference")]
    [InlineData("changed-at-readback")]
    [InlineData("inspect")]
    [InlineData("metadata")]
    [InlineData("control-at-readback")]
    [InlineData("task-missing")]
    [InlineData("task-nonterminal")]
    [InlineData("later-task-missing")]
    [InlineData("later-task-nonterminal")]
    [InlineData("manual-hold")]
    [InlineData("scheduled")]
    [InlineData("unknown")]
    [InlineData("later-unknown")]
    public async Task NativeRetryRefusesUnconfirmedOrChangedOriginalAndSuffixWithoutDispatch(string fault)
    {
        using var f = NativeRetryFixture();
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        var target = new SessionWorkspaceEntry(f.Session, null);
        var source = await service.SubmitAsync(target, "original prompt", static () => true, Token);
        var later = await service.SubmitAsync(target, "later prompt", static () => true, Token);
        var selected = source.Message;
        if (fault is "scheduled")
        {
            var scheduled = new HostRequest(selected.Request.RequestId, selected.Request.SessionId, selected.Request.TaskId, RequestOrigin.Scheduled);
            selected = selected with { Request = scheduled };
            f.PendingRecords[scheduled.RequestId] = source with { Message = selected };
        }
        if (fault is "unknown" or "later-unknown")
        {
            var affected = fault is "unknown" ? source : later;
            var unknown = affected.Message with { Outcome = ModelTurnOutcome.Unknown, Reason = ModelTurnReason.ProviderOutcome, AssistantResponse = null };
            f.PendingRecords[unknown.Request.RequestId] = new(unknown, new(unknown.Request, affected.Task.Revision, HostTaskState.Unknown));
            if (fault is "unknown") { selected = unknown; }
        }
        if (fault is "inactive") { selected = selected with { Revision = 2 }; }
        if (fault is "unsupported") { f.NativeRetrySupported = false; }
        if (fault is "done") { target = target with { Authority = target.Authority with { IsActive = false } }; }
        if (fault is "private") { f.CanControl = false; }
        if (fault is "inspect") { f.Inspect = false; }
        if (fault is "metadata") { f.Metadata = new(f.Session.SessionId, new(1), new("Changed metadata")); }
        if (fault is "control-at-readback")
        { f.NativePathProjection = path => { f.ControlRevision++; return path; }; }
        if (fault is "changed-message")
        { f.PendingRecords[selected.Request.RequestId] = source with { Message = selected with { Body = "different original" } }; }
        if (fault is "running")
        {
            selected = selected with { Revision = 2, Outcome = null, Reason = null, AssistantResponse = null };
            f.PendingRecords[selected.Request.RequestId] = new(selected, new(selected.Request, new(2), HostTaskState.DispatchRecorded));
        }
        if (fault is "task")
        { f.PendingRecords[selected.Request.RequestId] = source with { Task = new(selected.Request, new(2), HostTaskState.Succeeded) }; }
        if (fault is "foreign-task")
        {
            var foreign = new HostRequest(new(Guid.NewGuid()), selected.Request.SessionId, selected.Request.TaskId, RequestOrigin.LocalUi);
            f.PendingRecords[selected.Request.RequestId] = source with { Task = new(foreign, source.Task.Revision, source.Task.State) };
        }
        if (fault is "task-missing" or "later-task-missing")
        {
            var affected = fault is "task-missing" ? source : later;
            var foreign = new HostRequest(affected.Task.Request.RequestId, f.Session.SessionId, new(Guid.NewGuid()), RequestOrigin.LocalUi);
            f.PendingRecords[affected.Message.Request.RequestId] = affected with
            { Task = new(foreign, affected.Task.Revision, affected.Task.State) };
        }
        if (fault is "task-nonterminal" or "later-task-nonterminal")
        {
            var affected = fault is "task-nonterminal" ? source : later;
            f.PendingRecords[affected.Message.Request.RequestId] = affected with
            { Task = new(affected.Task.Request, new(2), HostTaskState.DispatchRecorded) };
        }
        if (fault is "settlement") { f.NativeSettlements.Remove(selected.Request.RequestId); }
        if (fault is "effect")
        { f.NativeSettlements[selected.Request.RequestId] = f.NativeSettlements[selected.Request.RequestId] with { Effects = ConversationAttemptEffects.ConsequentialDispatchObserved }; }
        if (fault is "later-running")
        {
            var running = later.Message with { Revision = 2, Outcome = null, Reason = null, AssistantResponse = null };
            f.PendingRecords[running.Request.RequestId] = new(running, new(running.Request, new(2), HostTaskState.DispatchRecorded));
        }
        if (fault is "later-settlement") { f.NativeSettlements.Remove(later.Message.Request.RequestId); }
        if (fault is "later-effect")
        { f.NativeSettlements[later.Message.Request.RequestId] = f.NativeSettlements[later.Message.Request.RequestId] with { Effects = ConversationAttemptEffects.ConsequentialDispatchObserved }; }
        if (fault is "generation") { f.NativePathProjection = path => path with { Head = path.Head with { Generation = new(2) } }; }
        if (fault is "kora") { f.NativePathProjection = path => path with { Head = path.Head with { KoraCeiling = 1 } }; }
        if (fault is "later-reference")
        {
            f.NativePathProjection = path =>
            {
                f.PendingRecords[later.Message.Request.RequestId] = later with { Message = later.Message with { Revision = 2 } };
                return path;
            };
        }
        if (fault is "changed-at-readback")
        {
            var reads = 0;
            f.NativePathProjection = path => ++reads == 1 ? path : path with { Head = path.Head with { RetryRevision = 1 } };
        }
        await using var unsupported = fault is "owner"
            ? f.ConversationService(new TestAdmission(ModelTurnOutcome.Unavailable), execution: host) : null;
        var reviewed = unsupported ?? service;
        var request = new HostRequest(new(Guid.NewGuid()), f.Session.SessionId, new(Guid.NewGuid()),
            fault is "origin" ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
        using var root = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
        if (fault is "manual-hold")
        {
            var pending = await service.ReadPendingConversationAsync(target, static () => true, Token);
            await service.SetManualDispatchHoldAsync(pending.DispatchControl!, ConversationDispatchHoldReason.OriginalUser,
                static () => true, Token);
        }

        await reviewed.Invoking(value => value.ReviewNativeRetryAsync(target, selected, static () => true, Token))
            .Should().ThrowAsync<InvalidOperationException>();

        f.Adapter.Calls.Should().Be(2);
        f.NativeLinks.Should().BeEmpty();
        f.PendingRecords.Should().HaveCount(2);
    }

    [Theory]
    [InlineData("source")]
    [InlineData("path")]
    [InlineData("privacy")]
    [InlineData("expired")]
    [InlineData("owner")]
    [InlineData("cancelled")]
    [InlineData("metadata")]
    [InlineData("consumed")]
    public async Task NativeRetryConfirmationCannotReuseAnObsoleteReview(string fault)
    {
        using var f = NativeRetryFixture();
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        var target = new SessionWorkspaceEntry(f.Session, null);
        var source = await service.SubmitAsync(target, "original prompt", static () => true, Token);
        using var root = f.Root();
        var review = await service.ReviewNativeRetryAsync(target, source.Message, static () => true, Token);
        if (fault is "source")
        { f.PendingRecords[source.Message.Request.RequestId] = source with { Message = source.Message with { Body = "changed prompt" } }; }
        if (fault is "path") { f.NativePathProjection = path => path with { Head = path.Head with { RetryRevision = 1 } }; }
        if (fault is "privacy") { f.ControlRevision++; }
        if (fault is "metadata") { f.Metadata = new(f.Session.SessionId, new(1), new("Changed metadata")); }
        if (fault is "expired") { f.Time.Now = review.ExpiresAt; }
        if (fault is "cancelled") { review.Retire(); }
        if (fault is "consumed") { review.Consume(service, f.Time.Now); }
        await using var other = fault is "owner" ? f.ConversationService(host, execution: host) : null;
        await (other ?? service).Invoking(value => value.ConfirmNativeRetryAsync(review, Token)).Should().ThrowAsync<InvalidOperationException>();
        f.Adapter.Calls.Should().Be(1);
        f.NativeLinks.Should().BeEmpty();
    }

    [Theory]
    [InlineData("current")]
    [InlineData("retired")]
    [InlineData("changed-history")]
    [InlineData("privacy-at-final-path")]
    [InlineData("store-withdrawn")]
    [InlineData("follow-up")]
    [InlineData("cleared-follow-up")]
    public async Task NativeRetryRetainsVerifiedInstructionsButRechecksTheirSourceAndTheSelectedHistoryBeforeDispatch(string boundary)
    {
        using var f = NativeRetryFixture();
        var host = f.ConfiguredProfiles();
        var (sources, catalogue, _) = InstructionBroker(f, new InstructionSource());
        var workspace = new SessionWorkspaceService(f, new(f), f,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<SessionWorkspaceService>.Instance);
        using var scopes = new SessionInstructionScopeBroker(sources, workspace,
            new Kora.Application.UnitTests.Configuration.ProviderProfileConfigurationFixture.ProfileAudit(), f.Time);
        await using var service = f.ConversationService(host, execution: host, instructionScopes: scopes);
        var target = new SessionWorkspaceEntry(f.Session, null);
        var prefix = await service.SubmitAsync(target, "earlier selected prefix", static () => true, Token);
        var original = await service.SubmitAsync(target, "original prompt", static () => true, Token);
        await scopes.ConfirmAsync(await scopes.ReviewAsync(target, catalogue.Artifacts.Single(),
            static () => true, static () => true, Token), static () => true, Token);
        using var root = f.Root();
        if (boundary is "store-withdrawn")
        {
            f.BeforeNativeKoraRead = () => f.NativeRetrySupported = false;
            await service.Invoking(owner => owner.ReviewNativeRetryAsync(target, original.Message, static () => true, Token))
                .Should().ThrowAsync<InvalidOperationException>();
            f.Adapter.Calls.Should().Be(2);
            f.NativeLinks.Should().BeEmpty();
            return;
        }
        if (boundary is "privacy-at-final-path")
        {
            var paths = 0;
            f.NativePathProjection = path => { paths++; return path; };
            f.BeforeRead = () =>
            {
                if (paths == 2) { f.ControlRevision++; }
                return Task.CompletedTask;
            };
            await service.Invoking(owner => owner.ReviewNativeRetryAsync(target, original.Message, static () => true, Token))
                .Should().ThrowAsync<InvalidOperationException>();
            f.Adapter.Calls.Should().Be(2);
            f.NativeLinks.Should().BeEmpty();
            return;
        }
        var review = await service.ReviewNativeRetryAsync(target, original.Message, static () => true, Token);
        review.Included.Should().Be(2);
        if (boundary is "retired") { scopes.RetireAll(); }
        if (boundary is "changed-history")
        {
            f.BeforeTaskRead = () =>
            {
                if (f.PendingRecords.Count == 3)
                { f.PendingRecords[prefix.Message.Request.RequestId] = prefix with { Message = prefix.Message with { Body = "changed prefix after review" } }; }
                return Task.CompletedTask;
            };
        }
        if (boundary is "current" or "follow-up" or "cleared-follow-up")
        {
            (await service.ConfirmNativeRetryAsync(review, Token)).Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
            Encoding.UTF8.GetString(f.Adapter.Wire!).Should().Contain("earlier selected prefix");
            f.Adapter.Calls.Should().Be(3);
            review.Retire();
            if (boundary is "follow-up" or "cleared-follow-up")
            {
                if (boundary is "cleared-follow-up") { scopes.RetireAll(); }
                (await service.SubmitAsync(target, "An ordinary follow-up", static () => true, Token))
                    .Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
                f.Adapter.Calls.Should().Be(4);
                Encoding.UTF8.GetString(f.Adapter.Wire!).Should().Contain("earlier selected prefix");
            }
        }
        else
        {
            await service.Invoking(owner => owner.ConfirmNativeRetryAsync(review, Token)).Should().ThrowAsync<Exception>();
            f.Adapter.Calls.Should().Be(2);
            f.PendingRecords.Should().HaveCount(3, "the separately confirmed prompt may be retained, but stale guidance or history must never dispatch it");
            f.NativeLinks.Should().ContainSingle();
        }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task NativeRetryAcceptsOnlyTheExactNeverDispatchedLegacyExpiry(bool laterLegacy, bool invalid)
    {
        using var f = NativeRetryFixture();
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        var target = new SessionWorkspaceEntry(f.Session, null);
        ConversationMessage? selected = null;
        if (laterLegacy)
        {
            selected = (await service.SubmitAsync(target, "earlier selected prompt", static () => true, Token)).Message;
            f.Request = new(new(Guid.NewGuid()), f.Session.SessionId, new(Guid.NewGuid()), RequestOrigin.LocalUi);
        }
        var legacy = SeedExpiredOrdinary(f);
        if (laterLegacy) { legacy = legacy with { Sequence = 2 }; }
        if (invalid) { legacy = legacy with { OrdinaryText = false }; }
        f.PendingRecords[legacy.Request.RequestId] = new(legacy, new(legacy.Request, new(2), HostTaskState.Denied));
        selected ??= legacy;
        using var root = f.Root();
        var calls = f.Adapter.Calls;
        if (invalid)
        {
            await service.Invoking(value => value.ReviewNativeRetryAsync(target, selected, static () => true, Token))
                .Should().ThrowAsync<InvalidOperationException>().WithMessage("UnsupportedProducer:*");
            f.Adapter.Calls.Should().Be(calls);
        }
        else
        {
            var review = await service.ReviewNativeRetryAsync(target, selected, static () => true, Token);
            (await service.ConfirmNativeRetryAsync(review, Token)).Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
            f.Adapter.Calls.Should().Be(calls + 1);
            f.PendingRecords[legacy.Request.RequestId].Message.Should().Be(legacy);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NativeRetryReportsOmittedHistoryInsteadOfExceedingItsBound(bool largeBodies)
    {
        using var f = NativeRetryFixture();
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        var target = new SessionWorkspaceEntry(f.Session, null);
        var count = largeBodies ? 12 : ModelContextEnvelope.MaximumEvidenceItems;
        for (var index = 0; index < count; index++)
        { await service.SubmitAsync(target, largeBodies ? new string((char)('\u4e00' + index), 3200) : "earlier prompt " + index, static () => true, Token); }
        var original = await service.SubmitAsync(target, "selected final prompt", static () => true, Token);
        using var root = f.Root();
        var review = await service.ReviewNativeRetryAsync(target, original.Message, static () => true, Token);
        if (largeBodies)
        {
            review.Included.Should().BeInRange(1, count * 2 - 1);
            review.Included.Should().BeLessThan(ModelContextEnvelope.MaximumEvidenceItems, "the byte limit, not the item limit, must decide this case");
            review.Omitted.Should().BeGreaterThan(0);
            (await service.ConfirmNativeRetryAsync(review, Token)).Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
            f.Adapter.Wire!.Length.Should().BeLessThanOrEqualTo(ModelContextEnvelope.MaximumInputUtf8Bytes);
        }
        else
        {
            review.Included.Should().Be(ModelContextEnvelope.MaximumEvidenceItems);
            review.Omitted.Should().Be(ModelContextEnvelope.MaximumEvidenceItems);
        }
        review.LaterMessages.Should().Be(0);
        f.Adapter.Calls.Should().Be(count + (largeBodies ? 2 : 1));
    }

    [Fact]
    public async Task NativeRetryDoesNotInventAnAssistantAnswerForAnEarlierUnavailableTurn()
    {
        using var f = NativeRetryFixture();
        var host = f.ConfiguredProfiles();
        var target = new SessionWorkspaceEntry(f.Session, null);
        f.Adapter.Reply = new(ModelTurnOutcome.Unavailable, ModelProviderSelection.OllamaCandidate);
        await using (var prior = f.ConversationService(host, execution: host))
        { await prior.SubmitAsync(target, "earlier unavailable prompt", static () => true, Token); }
        await using var service = f.ConversationService(host, execution: host);
        f.Adapter.Reply = new(ModelTurnOutcome.Succeeded, ModelProviderSelection.OllamaCandidate, new("answer", null));
        var original = await service.SubmitAsync(target, "current prompt", static () => true, Token);
        using var root = f.Root();
        var review = await service.ReviewNativeRetryAsync(target, original.Message, static () => true, Token);
        review.Included.Should().Be(1);
        review.Ineligible.Should().Be(1);
        f.Adapter.Calls.Should().Be(2);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task NativeRetryUsesTheCurrentHostedModelAndExcludesEarlierLocalAnswers(bool tools, bool mismatchedTools)
    {
        using var f = NativeRetryFixture();
        var local = f.ConfiguredProfiles();
        await using var earlier = f.ConversationService(local, execution: local);
        var target = new SessionWorkspaceEntry(f.Session, null);
        f.Adapter.Reply = new(ModelTurnOutcome.Succeeded, ModelProviderSelection.OllamaCandidate, new("private LOCAL answer marker", null));
        var prefix = await earlier.SubmitAsync(target, "earlier eligible USER", static () => true, Token);
        var source = await earlier.SubmitAsync(target, "original prompt", static () => true, Token);
        var transport = new CopilotToolTransport("native-retry") { Replies = [PageAnswer] };
        var runtime = new RoutingCopilotRuntime(transport);
        var host = f.CopilotProfiles(runtime, new(f, f.Time));
        f.HostedProcessing = SessionHostedProcessingAuthorization.AllowEligibleHistory;
        var admission = tools ? new CopilotConversationAdmission((_, _) => mismatchedTools
            ? Profile(ProviderService.Copilot) with { Account = new("foreign-account") } : Profile(ProviderService.Copilot)) : null;
        await using var service = f.ConversationService(host, execution: host, copilotToolAdmission: admission);
        using var root = f.Root();
        if (mismatchedTools)
        {
            await service.Invoking(value => value.ReviewNativeRetryAsync(target, source.Message, static () => true, Token))
                .Should().ThrowAsync<InvalidOperationException>();
            transport.Requests.Should().BeEmpty();
        }
        else
        {
            var review = await service.ReviewNativeRetryAsync(target, source.Message, static () => true, Token);
            review.Model.Should().Contain("Copilot");
            review.Included.Should().Be(1);
            review.Ineligible.Should().Be(1);
            var retried = await service.ConfirmNativeRetryAsync(review, Token);
            retried.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
            retried.Message.Execution!.Selection.Provider.Should().Be(ModelProviderIdentity.Copilot);
            Encoding.UTF8.GetString(runtime.Input!)
                .Should().Contain(prefix.Message.Body).And.NotContain("private LOCAL answer marker");
        }
        f.Adapter.Calls.Should().Be(2);
    }

    [Fact]
    public async Task NativeRetryCannotSubstituteTheCurrentModelForAJoinedFailureWithoutACapturedProfile()
    {
        using var f = NativeRetryFixture();
        var target = new SessionWorkspaceEntry(f.Session, null);
        await using var original = f.ConversationService(f.PolicyHost, execution: f.PolicyHost);
        f.Adapter.Reply = new(ModelTurnOutcome.Unavailable, ModelProviderSelection.OllamaCandidate);
        var failed = await original.SubmitAsync(target, "original prompt", static () => true, Token);
        failed.Message.Outcome.Should().Be(ModelTurnOutcome.Unavailable);
        failed.Message.RetryModel.Should().BeNull();
        f.NativeSettlements[failed.Message.Request.RequestId].Effects.Should().Be(ConversationAttemptEffects.NoConsequentialDispatch);

        var configured = f.ConfiguredProfiles();
        await using var current = f.ConversationService(configured, execution: configured);
        using var root = f.Root();
        await current.Invoking(service => service.ReviewNativeRetryAsync(target, failed.Message, static () => true, Token))
            .Should().ThrowAsync<InvalidOperationException>().WithMessage("*original model was not recorded*");
        f.Adapter.Calls.Should().Be(1);
        f.PendingRecords.Should().ContainSingle();
        f.NativeLinks.Should().BeEmpty();
    }

    [Fact]
    public async Task NativeRetryCanDescribeAnExistingQualifiedPolicyWithoutInventingAConfiguredTuple()
    {
        using var f = NativeRetryFixture();
        await using var service = f.ConversationService(f.PolicyHost, execution: f.PolicyHost);
        var target = new SessionWorkspaceEntry(f.Session, null);
        var original = await service.SubmitAsync(target, "original prompt", static () => true, Token);
        using var root = f.Root();
        var review = await service.ReviewNativeRetryAsync(target, original.Message, static () => true, Token);
        review.Model.Should().Be("Ollama (current model)");
        review.Included.Should().Be(0);
        review.Retire();
        await service.Invoking(value => value.ConfirmNativeRetryAsync(review, Token)).Should().ThrowAsync<InvalidOperationException>();
        f.Adapter.Calls.Should().Be(1);
    }

    private sealed partial class Fixture
    {
        internal bool NativeRetrySupported { get; set; }
        internal Func<bool>? NativeRetryAvailability { get; set; }
        internal bool NativeRetryAlreadyCommitted { get; set; }
        internal Action? BeforeNativeKoraRead { get; set; }
        public bool SupportsConversationRetry => NativeRetryAvailability?.Invoke() ?? NativeRetrySupported;
        internal List<ConversationRetryLink> NativeLinks { get; } = [];
        internal ImmutableArray<KoraConversationEntry> NativeCommandEntries { get; set; } = [];
        internal Dictionary<HostId<RequestIdentity>, ConversationAttemptSettlement> NativeSettlements { get; } = [];
        internal Func<ConversationPathSnapshot, ConversationPathSnapshot>? NativePathProjection { get; set; }
        private readonly Guid nativeRun = Guid.NewGuid();

        public ValueTask<ConversationPathSnapshot> ReadConversationPathAsync(HostId<SessionIdentity> session, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var messages = PendingRecords.Values.Select(item => ConversationMessageReference.From(item.Message))
                .OrderBy(item => item.Sequence).ToImmutableArray();
            var path = new ConversationPathSnapshot(new(session, Session.Generation, messages.Length,
                messages.Sum(item => item.Revision), NativeLinks.Count, NativeCommandEntries.Length), messages, [.. NativeLinks]);
            return ValueTask.FromResult(NativePathProjection?.Invoke(path) ?? path);
        }

        public ValueTask<ConversationAttemptSettlement?> ReadAttemptSettlementAsync(HostId<SessionIdentity> session,
            HostId<RequestIdentity> request, CancellationToken token) =>
            ValueTask.FromResult(NativeSettlements.GetValueOrDefault(request));

        public ValueTask<ImmutableArray<KoraConversationEntry>> ReadKoraEntriesAsync(HostId<SessionIdentity> session, CancellationToken token)
        {
            BeforeNativeKoraRead?.Invoke();
            return ValueTask.FromResult(NativeCommandEntries);
        }

        public async ValueTask<ConversationSubmissionReceipt> CompleteSettledConversationExecutionAsync(HostRequest request,
            ModelTurnResult result, ConversationAttemptJoinProof proof, Func<bool> admitted, CancellationToken token)
        {
            var source = ReadPendingRecord(request);
            proof.Require(source.Message.Execution!, source.Message.Generation, source.Task.Revision);
            var receipt = await CompleteConversationExecutionAsync(request, result, admitted, token);
            if (receipt.Message.IsConfirmedFailure && proof.Effects == ConversationAttemptEffects.NoConsequentialDispatch)
            {
                receipt = receipt with { Message = receipt.Message with { RetryModel = proof.RetryModel } };
                PendingRecords[request.RequestId] = receipt;
            }
            NativeSettlements.Add(request.RequestId, new(result.Provenance!, source.Message.Generation, receipt.Task.Revision, nativeRun, proof.Effects));
            return IssueAuthorityCommit(receipt, settled: true);
        }

        public async ValueTask<ConversationRetryRetention> RetainConversationRetryAsync(HostRequest request,
            SessionWorkspaceEntry target, ConversationPathHead expected, ConversationMessageReference source,
            Func<bool> admitted, CancellationToken token, string? editedBody = null)
        {
            if (PendingRecords.TryGetValue(request.RequestId, out var existing)) { return new(existing, false); }
            var path = await ReadConversationPathAsync(target.Authority.SessionId, token);
            var index = path.Active.IndexOf(source);
            if (path.Head != expected || index < 0 || !admitted())
            { throw new InvalidOperationException("The fake store's exact active path changed before retention."); }
            var original = PendingRecords[source.Request.RequestId].Message;
            var receipt = await RetainConversationMessageAsync(request, target.Authority.Generation,
                target.Metadata?.Revision.Value ?? 0, editedBody ?? original.Body, admitted, token);
            NativeLinks.Add(new(request, target.Authority.Generation, receipt.Message.Sequence, source,
                index == 0 ? null : path.Active[index - 1], path.Head));
            return new(receipt, !NativeRetryAlreadyCommitted);
        }
    }
}

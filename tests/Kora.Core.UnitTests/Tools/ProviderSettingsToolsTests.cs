using AwesomeAssertions;
using Kora.Core.Dependencies;
using Kora.Core.Providers;
using Kora.Core.Tools;
using Kora.Testing;

namespace Kora.Core.UnitTests.Tools;

public sealed class ProviderSettingsToolsTests
{
    [Fact]
    public void ProviderModeRequiresTheExplicitOriginalRequestAndCannotRunHosted()
    {
        ProviderSettingsTools.IsExplicitRequest("ordinary question").Should().BeFalse();
        ProviderSettingsTools.IsExplicitRequest("ask about AI service settings: List models").Should().BeTrue();
        FluentActions.Invoking(() => ProviderSettingsTools.IsExplicitRequest("ask about AI service settings: "))
            .Should().Throw<InvalidDataException>();
        var request = Kora.Core.Hosting.HostRequest.Create(Kora.Core.Hosting.RequestOrigin.LocalUi);
        var provenance = new ModelTurnProvenance(new(Guid.NewGuid()), request, ModelProviderSelection.CopilotCandidate);
        var envelope = new ModelContextEnvelope(request, "policy", "question", [], DateTimeOffset.UnixEpoch,
            DateTimeOffset.UnixEpoch.AddMinutes(1), ModelToolMode.ProviderSettings);
        var context = ModelToolProtocol.ReadContext(envelope.Serialize(), provenance);
        FluentActions.Invoking(() => ModelToolProtocol.CreateRequest(provenance, null, context, [], 1)).Should().Throw<InvalidDataException>();
        ModelToolProtocol.GetTools(ModelToolMode.ReadOnly).Should().Equal(ReadOnlyCapabilityCatalog.Descriptors);
    }

    [Theory]
    [InlineData(ProviderSettingsTools.Models, """{"service":"Claude"}""")]
    [InlineData(ProviderSettingsTools.Model, """{"service":"Local","model":"exact/V2"}""")]
    [InlineData(ProviderSettingsTools.Refresh, """{"service":"Copilot"}""")]
    [InlineData(ProviderSettingsTools.Propose, """{"service":"Unset"}""")]
    [InlineData(ProviderSettingsTools.Propose, """{"service":"Claude","clearModel":true}""")]
    [InlineData(ProviderSettingsTools.Propose, """{"service":"Claude","clearModel":false}""")]
    [InlineData(ProviderSettingsTools.Propose, """{"service":"Claude","model":"exact","reasoning":"low","context":"8192","account":"opaque","revision":42}""")]
    public void StrictInputsExposeOnlyBoundedAppConfiguration(string id, string input)
    {
        var parsed = CapabilityInputPolicy.Read(ProviderSettingsTools.FindExact(id)!, input);
        parsed.DenialReason.Should().BeNull();
        parsed.ProviderSettings.Should().NotBeNull();
        parsed.ProviderSettings!.Count.Should().Be(6);
        ProviderSettingsTools.FindExact(id.ToUpperInvariant()).Should().BeNull();
        ProviderSettingsTools.Descriptors.Select(tool => tool.Id).Should().OnlyHaveUniqueItems();
        ProviderSettingsTools.Descriptors.Should().HaveCount(7);
    }

    [Theory]
    [InlineData(ProviderSettingsTools.Get, """{"service":"Claude"}""")]
    [InlineData(ProviderSettingsTools.Models, "{}")]
    [InlineData(ProviderSettingsTools.Models, """{"service":"claude"}""")]
    [InlineData(ProviderSettingsTools.Models, """{"service":"1"}""")]
    [InlineData(ProviderSettingsTools.Models, """{"service":"Other"}""")]
    [InlineData(ProviderSettingsTools.Models, """{"service":"Codex"}""")]
    [InlineData(ProviderSettingsTools.Propose, """{"service":"Codex"}""")]
    [InlineData(ProviderSettingsTools.Models, """{"service":"999"}""")]
    [InlineData(ProviderSettingsTools.Models, """{"service":"Unset"}""")]
    [InlineData(ProviderSettingsTools.Models, """{"service":1}""")]
    [InlineData(ProviderSettingsTools.Models, """{"service":"Claude","offset":-1}""")]
    [InlineData(ProviderSettingsTools.Models, """{"service":"Claude","count":0}""")]
    [InlineData(ProviderSettingsTools.Models, """{"service":"Claude","count":7}""")]
    [InlineData(ProviderSettingsTools.Models, """{"service":"Claude","count":"1"}""")]
    [InlineData(ProviderSettingsTools.Models, """{"service":"Claude","offset":1.5}""")]
    [InlineData(ProviderSettingsTools.Models, """{"service":"Claude","service":"Local"}""")]
    [InlineData(ProviderSettingsTools.Model, """{"service":"Claude"}""")]
    [InlineData(ProviderSettingsTools.Model, """{"service":"Claude","model":1}""")]
    [InlineData(ProviderSettingsTools.Model, """{"service":"Claude","model":"two ids"}""")]
    [InlineData(ProviderSettingsTools.Refresh, """{"service":"Claude","credential":"not-admitted"}""")]
    [InlineData(ProviderSettingsTools.Refresh, """{"service":"Claude","sessionId":"foreign"}""")]
    [InlineData(ProviderSettingsTools.Propose, """{"service":"Claude","model":"exact"}""")]
    [InlineData(ProviderSettingsTools.Propose, """{"service":"Claude","model":"exact","reasoning":"low"}""")]
    [InlineData(ProviderSettingsTools.Propose, """{"service":"Claude","model":"exact","reasoning":"low","context":"8192"}""")]
    [InlineData(ProviderSettingsTools.Propose, """{"service":"Claude","reasoning":"low"}""")]
    [InlineData(ProviderSettingsTools.Propose, """{"service":"Claude","context":"8192"}""")]
    [InlineData(ProviderSettingsTools.Propose, """{"service":"Claude","account":"opaque"}""")]
    [InlineData(ProviderSettingsTools.Propose, """{"service":"Claude","revision":1}""")]
    [InlineData(ProviderSettingsTools.Propose, """{"service":"Claude","revision":"1"}""")]
    [InlineData(ProviderSettingsTools.Propose, """{"service":"Claude","revision":9223372036854775808}""")]
    [InlineData(ProviderSettingsTools.Propose, """{"service":"Claude","clearModel":"true"}""")]
    [InlineData(ProviderSettingsTools.Propose, """{"service":"Unset","clearModel":true}""")]
    [InlineData(ProviderSettingsTools.Propose, """{"service":"Unset","model":"exact","reasoning":"low","context":"8192","account":"opaque","revision":42}""")]
    [InlineData(ProviderSettingsTools.Propose, """{"service":"Claude","model":"exact","reasoning":"low","context":"8192","account":"opaque","revision":0}""")]
    [InlineData(ProviderSettingsTools.Propose, """{"service":"Claude","model":"exact","reasoning":"low","context":"8192","account":"opaque","revision":42,"clearModel":true}""")]
    public void UnknownPartialCrossSessionAndAuthorityInputsAreRejectedWhole(string id, string input) =>
        CapabilityInputPolicy.Read(ProviderSettingsTools.FindExact(id)!, input).DenialReason.Should().NotBeNull();

    [Fact]
    public void ProtocolAcceptsOnlyTheExactProviderResultAndNeverAcceptsItAsAnOriginalObservation()
    {
        var availability = new ProviderServiceAvailability(ProviderService.Claude, ProviderCatalogueStatus.Unavailable,
            null, new(1), DateTimeOffset.UnixEpoch.AddMinutes(1), 0);
        var input = """{"service":"Claude"}""";
        var call = new ModelToolCall("refresh_1", ProviderSettingsTools.Refresh, input);
        var result = new ProviderSettingsResult(Service: availability);
        var reply = new CapabilityReply(CapabilityOutcome.Succeeded, ProviderSettingsTools.ResultReason, ProviderSettings: result);
        ModelToolProtocol.CreateToolResult(call, reply).CapabilityId.Should().Be(ProviderSettingsTools.Refresh);
        result.PreferenceWritten.Should().BeFalse();
        result.RequiresOriginalUserConfirmation.Should().BeFalse();
        ProviderSettingsTools.Matches(reply, ProviderSettingsTools.Refresh, new(ProviderService.Local)).Should().BeFalse();
        ProviderSettingsTools.Matches(reply with { Reason = "invented" }, ProviderSettingsTools.Refresh, new(ProviderService.Claude)).Should().BeFalse();
        ProviderSettingsTools.Matches(reply with { Version = new("1", "unexpected") },
            ProviderSettingsTools.Refresh, new(ProviderService.Claude)).Should().BeFalse();
        FluentActions.Invoking(() => ModelToolProtocol.CreateToolResult(new("version", ReadOnlyCapabilityCatalog.Version, "{}"), reply))
            .Should().Throw<InvalidDataException>();
        FluentActions.Invoking(() => ModelToolProtocol.ValidateObservationResult(ProviderSettingsTools.Refresh, input, reply))
            .Should().Throw<InvalidDataException>();
        ModelToolProtocol.ParseAssistant(
            """{"kind":"toolCalls","calls":[{"callId":"refresh_1","capabilityId":"providers.refresh","input":{"service":"Claude"}}]}"""u8)
            .Should().BeOfType<ModelAssistantToolCalls>();
    }

    [Fact]
    public void ResultValidationRejectsMixedPayloadsWrongServiceBindingsAndInvalidPages()
    {
        var state = new ProviderServiceAvailability(ProviderService.Local, ProviderCatalogueStatus.Current,
            new("account"), new(1), DateTimeOffset.UnixEpoch.AddMinutes(1), 1);
        var tuple = new ProviderProfileTuple(ProviderService.Local, state.Account!, state.Revision,
            new("exact"), new("default"), new("default"));
        var model = new ProviderCatalogueModel(tuple.Model, "Exact", ModelProviderSelection.OllamaCandidate,
            [new(tuple.Reasoning, "Default", true)], [new(tuple.Context, "Default", true)], TestModelBindings.For("exact"));
        ProviderSettingsResult[] results =
        [
            new(Settings: new(new(ProviderService.Local, [tuple]), true, tuple, LocalProviderInstallation.Installed,
                [state, state with { Service = ProviderService.Copilot }, state with { Service = ProviderService.Claude }])),
            new(Models: new(state, [new(tuple.Model, "Exact")], null)),
            new(Model: new(state, model)),
            new(Service: state),
            new(Proposal: new(ProviderService.Local, [tuple])),
        ];
        var input = new ProviderSettingsInput(ProviderService.Local, Model: "exact");
        static CapabilityReply Reply(ProviderSettingsResult result) => new(CapabilityOutcome.Succeeded,
            ProviderSettingsTools.ResultReason, ProviderSettings: result);
        for (var index = 0; index < results.Length; index++)
        {
            var id = ProviderSettingsTools.Descriptors[index].Id;
            ProviderSettingsTools.Matches(Reply(results[index]), id, input).Should().BeTrue();
            ProviderSettingsTools.Matches(Reply(results[(index + 1) % results.Length]), id, input).Should().BeFalse();
            if (id is not ProviderSettingsTools.Get)
            { ProviderSettingsTools.Matches(Reply(results[index]), id).Should().BeFalse(); }
        }
        ProviderSettingsTools.Matches(Reply(results[0]), "unknown", input).Should().BeFalse();
        ProviderSettingsTools.Matches(Reply(new()), ProviderSettingsTools.Get, input).Should().BeFalse();
        ProviderSettingsTools.Matches(new(CapabilityOutcome.Succeeded, ProviderSettingsTools.ResultReason),
            ProviderSettingsTools.Get, input).Should().BeFalse();
        ProviderSettingsTools.Matches(Reply(results[0] with { Service = state }), ProviderSettingsTools.Get, input).Should().BeFalse();

        foreach (var invalid in new[]
        {
            state with { Service = ProviderService.Unset }, state with { Status = (ProviderCatalogueStatus)99 },
            state with { Revision = default }, state with { ModelCount = -1 }, state with { ModelCount = 65 },
            state with { Account = null }, state with { Status = ProviderCatalogueStatus.Unavailable },
        })
        { ProviderSettingsTools.Matches(Reply(new(Service: invalid)), ProviderSettingsTools.Refresh, input).Should().BeFalse(); }
        var snapshot = results[0].Settings!;
        foreach (var services in new[] { snapshot.Services.Take(2).ToArray(),
            snapshot.Services.Take(2).Append(state with { Service = ProviderService.Codex }).ToArray(),
            Enumerable.Repeat(state, 3).ToArray(), snapshot.Services.Select(service => service with { ModelCount = -1 }).ToArray() })
        { ProviderSettingsTools.Matches(Reply(new(Settings: snapshot with { Services = services })), ProviderSettingsTools.Get).Should().BeFalse(); }

        foreach (var page in new[]
        {
            results[1].Models! with { Service = state with { Revision = default } },
            results[1].Models! with { Service = state with { Service = ProviderService.Claude } },
            results[1].Models! with { Records = [] }, results[1].Models! with { NextOffset = 1 },
        })
        { ProviderSettingsTools.Matches(Reply(new(Models: page)), ProviderSettingsTools.Models, input).Should().BeFalse(); }
        ProviderSettingsTools.Matches(Reply(results[1]), ProviderSettingsTools.Models, input with { Offset = 2 }).Should().BeFalse();
        var six = Enumerable.Range(0, 6).Select(index => new ProviderModelSummary(new("model-" + index), "Exact")).ToArray();
        var more = new ProviderModelPage(state with { ModelCount = 7 }, six, 6);
        ProviderSettingsTools.Matches(Reply(new(Models: more)), ProviderSettingsTools.Models, input).Should().BeTrue();

        var details = results[2].Model!;
        foreach (var changed in new[]
        {
            details with { Service = state with { Revision = default } },
            details with { Service = state with { Status = ProviderCatalogueStatus.Unavailable, ModelCount = 0 } },
            details with { Service = state with { Service = ProviderService.Claude } },
            details with { Model = new(new("other"), model.Label, model.Selection, model.Reasoning, model.Context, model.Binding) },
            details with { Model = new(model.Id, model.Label, model.Selection with { Revision = new(2) }, model.Reasoning, model.Context, model.Binding) },
            details with { Model = new(model.Id, model.Label, model.Selection with { Provider = ModelProviderIdentity.Claude }, model.Reasoning, model.Context, model.Binding) },
        })
        { ProviderSettingsTools.Matches(Reply(new(Model: changed)), ProviderSettingsTools.Model, input).Should().BeFalse(); }
        ProviderSettingsTools.Matches(Reply(new(Proposal: new(ProviderService.Claude, []))), ProviderSettingsTools.Propose, input).Should().BeFalse();
        ProviderSettingsTools.Matches(Reply(new(Proposal: new(ProviderService.Local, []))), ProviderSettingsTools.Propose, input with { Tuple = tuple }).Should().BeFalse();
        ProviderSettingsTools.Matches(Reply(results[4]), ProviderSettingsTools.Propose, input with { Tuple = tuple }).Should().BeTrue();
        ProviderSettingsTools.Matches(Reply(results[4]), ProviderSettingsTools.Propose, input with { ClearModel = true }).Should().BeFalse();
        ProviderSettingsTools.Matches(Reply(new(Proposal: new(ProviderService.Local, []))), ProviderSettingsTools.Propose, input with { ClearModel = true }).Should().BeTrue();

        var original = Reply(new(Service: state));
        var request = Kora.Core.Hosting.HostRequest.Create(Kora.Core.Hosting.RequestOrigin.LocalUi);
        var address = new Uri("https://example.com");
        foreach (var mixed in new[]
        {
            original with { Capabilities = new([], 0, null) }, original with { Descriptor = ReadOnlyCapabilityCatalog.Descriptors[0] },
            original with { Version = new("1", "observed") }, original with { Readiness = new([], 0, null) },
            original with { Runtimes = new([], 0, null) },
            original with { Runtime = new("local.inference", RuntimeLocality.Local, CapabilityAvailability.Unavailable, null, "unavailable", null, false) },
            original with { WebPage = new(request, address, address, DateTimeOffset.UnixEpoch, "inert", false, "text/plain") },
            original with { Mcp = new("tool", new string('a', 64), DateTimeOffset.UnixEpoch, "inert", null) },
            original with { Sessions = new([], 0, null) }, original with { Customizations = new([], 0, null) },
           original with { SessionMetrics = new(DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, 0, 0, 0, 0, 0, []) },
        })
        { ProviderSettingsTools.Matches(mixed, ProviderSettingsTools.Refresh, input).Should().BeFalse(); }
        var metadata = new CustomizationMetadata(Guid.NewGuid().ToString("N"), Kora.Core.Customizations.CustomizationKind.Skill,
            "Fixture", "Read-only metadata", Kora.Core.Customizations.CustomizationScope.Kora, true, true, CapabilityAvailability.NotObserved);
        var clean = original with { Reason = CustomizationDiscoveryTools.ResultReason, ProviderSettings = null,
            Customizations = new([metadata], 1, null) };
        CustomizationDiscoveryTools.Matches(clean, CustomizationDiscoveryTools.List, new(null, Page: new(0, 1))).Should().BeTrue();
        CustomizationDiscoveryTools.Matches(clean with { ProviderSettings = original.ProviderSettings },
            CustomizationDiscoveryTools.List, new(null, Page: new(0, 1))).Should().BeFalse();
       FluentActions.Invoking(() => ModelToolProtocol.CreateToolResult(new("p", ProviderSettingsTools.Refresh, "{}"), original)).Should().Throw<InvalidDataException>();
        FluentActions.Invoking(() => ModelToolProtocol.CreateToolResult(new("p", ProviderSettingsTools.Refresh, """{"service":"Local"}"""),
            original with { Reason = "invented" })).Should().Throw<InvalidDataException>();
        using var json = System.Text.Json.JsonDocument.Parse("{}");
        FluentActions.Invoking(() => ProviderSettingsTools.ReadInput("unknown", json.RootElement)).Should().Throw<InvalidDataException>();
    }

    [Theory]
    [InlineData("""{"reset":true}""", null, null, null, null, null, 0L)]
    [InlineData("""{"service":"Claude"}""", ProviderService.Claude, null, null, null, null, 0L)]
    [InlineData("""{"service":"Local","model":"exact","account":"opaque","binding":42}""", ProviderService.Local, "exact", null, null, "opaque", 42L)]
    [InlineData("""{"service":"Copilot","model":"exact","reasoning":"high","context":"1m","account":"opaque","binding":1}""",
        ProviderService.Copilot, "exact", "high", "1m", "opaque", 1L)]
    public void SessionProposalsNameAServiceOneExactModelOrAResetButNeverAChat(string input, ProviderService? service,
        string? model, string? reasoning, string? context, string? account, long binding)
    {
        var parsed = CapabilityInputPolicy.Read(ProviderSettingsTools.FindExact(ProviderSettingsTools.SessionPropose)!, input);
        parsed.DenialReason.Should().BeNull();
        parsed.SessionModel.Should().Be(new SessionModelProposalInput(service, model is null ? null : new(model),
            reasoning is null ? null : new(reasoning), context is null ? null : new(context), account is null ? null : new(account),
            binding == 0 ? null : new Kora.Core.Hosting.HostRevision(binding)));
        parsed.SessionModel!.Reset.Should().Be(service is null);
        ProviderSettingsTools.IsSession(ProviderSettingsTools.SessionPropose).Should().BeTrue();
        ProviderSettingsTools.IsSession(ProviderSettingsTools.Propose).Should().BeFalse();
        CapabilityInputPolicy.Read(ProviderSettingsTools.FindExact(ProviderSettingsTools.SessionGet)!, "{}").DenialReason.Should().BeNull();
    }

    [Theory]
    [InlineData(ProviderSettingsTools.SessionGet, """{"session":"00000000-0000-0000-0000-000000000001"}""")]
    [InlineData(ProviderSettingsTools.SessionPropose, "{}")]
    [InlineData(ProviderSettingsTools.SessionPropose, """{"reset":false}""")]
    [InlineData(ProviderSettingsTools.SessionPropose, """{"reset":"true"}""")]
    [InlineData(ProviderSettingsTools.SessionPropose, """{"reset":true,"service":"Claude"}""")]
    [InlineData(ProviderSettingsTools.SessionPropose, """{"service":"Unset"}""")]
    [InlineData(ProviderSettingsTools.SessionPropose, """{"service":"claude"}""")]
    [InlineData(ProviderSettingsTools.SessionPropose, """{"service":"999"}""")]
    [InlineData(ProviderSettingsTools.SessionPropose, """{"service":1}""")]
    [InlineData(ProviderSettingsTools.SessionPropose, """{"model":"exact","account":"opaque","binding":1}""")]
    [InlineData(ProviderSettingsTools.SessionPropose, """{"service":"Claude","sessionId":"00000000-0000-0000-0000-000000000001"}""")]
    [InlineData(ProviderSettingsTools.SessionPropose, """{"service":"Claude","reasoning":"high"}""")]
    [InlineData(ProviderSettingsTools.SessionPropose, """{"service":"Codex"}""")]
    [InlineData(ProviderSettingsTools.SessionPropose, """{"service":"Claude","binding":1}""")]
    [InlineData(ProviderSettingsTools.SessionPropose, """{"service":"Claude","model":"exact"}""")]
    [InlineData(ProviderSettingsTools.SessionPropose, """{"service":"Claude","model":"exact","account":"opaque"}""")]
    [InlineData(ProviderSettingsTools.SessionPropose, """{"service":"Claude","model":"exact","binding":1}""")]
    [InlineData(ProviderSettingsTools.SessionPropose, """{"service":"Claude","model":"exact","account":"opaque","binding":0}""")]
    [InlineData(ProviderSettingsTools.SessionPropose, """{"service":"Claude","model":"exact","account":"opaque","binding":"1"}""")]
    [InlineData(ProviderSettingsTools.SessionPropose, """{"service":"Claude","model":"exact","account":"opaque","binding":1.5}""")]
    [InlineData(ProviderSettingsTools.SessionPropose, """{"service":"Claude","model":"two ids","account":"opaque","binding":1}""")]
    [InlineData(ProviderSettingsTools.SessionPropose, """{"service":"Claude","model":"exact","account":"opaque","binding":1,"confirm":true}""")]
    public void SessionInputsThatAddressAnotherChatConfirmOrArePartialAreRejectedWhole(string id, string input) =>
        CapabilityInputPolicy.Read(ProviderSettingsTools.FindExact(id)!, input).DenialReason.Should().NotBeNull();

    [Fact]
    public void SessionResultsMustReproduceTheExactObservationOrProposal()
    {
        var binding = new ProviderProfileTuple(ProviderService.Claude, new("account"), new(3), new("exact"), new("high"), new("window"));
        var labels = new SessionModelLabels("Exact", "High", "Window");
        var app = new ProviderProfilePreferences(ProviderService.Claude, [binding]);
        var observation = new SessionModelObservation(SessionProviderOverrides.Inherit, ProviderService.Claude, binding, labels,
            app.For(ProviderService.Claude), ProviderSelectionAvailability.Available);
        static CapabilityReply Reply(ProviderSettingsResult result) =>
            new(CapabilityOutcome.Succeeded, ProviderSettingsTools.ResultReason, ProviderSettings: result);
        ProviderSettingsTools.Matches(Reply(new(Session: observation)), ProviderSettingsTools.SessionGet).Should().BeTrue();
        ProviderSettingsTools.Matches(Reply(new(Session: observation with { Saved = new(ProviderService.Claude) })),
            ProviderSettingsTools.SessionGet).Should().BeTrue();
        (observation.ServiceInherited, observation.ModelInherited, observation.ReasoningInherited, observation.ContextInherited)
            .Should().Be((true, true, true, true));
        ProviderSettingsTools.Matches(Reply(new(Session: observation with
        {
            Saved = new(null, null, new("high"), null, binding), EffectiveService = ProviderService.Unset, Effective = null, Labels = null,
            AppTuple = null, Availability = ProviderSelectionAvailability.ServiceUnset,
        })), ProviderSettingsTools.SessionGet).Should().BeTrue();
        foreach (var invalid in new[]
        {
            observation with { EffectiveService = (ProviderService)99 },
            observation with { Availability = (ProviderSelectionAvailability)99 },
            observation with { Availability = ProviderSelectionAvailability.ServiceUnset },
            observation with { Saved = new(ProviderService.Copilot) },
            observation with { AppTuple = binding with { Service = ProviderService.Copilot } },
            observation with { Labels = null },
            observation with { Effective = null },
            observation with { Effective = binding with { Service = ProviderService.Copilot } },
            observation with { Availability = ProviderSelectionAvailability.SignInRequired },
        })
        { ProviderSettingsTools.Matches(Reply(new(Session: invalid)), ProviderSettingsTools.SessionGet).Should().BeFalse(); }

        var model = new SessionModelProposalInput(ProviderService.Claude, binding.Model, binding.Reasoning, binding.Context,
            binding.Account, binding.CatalogueRevision);
        var digest = Kora.Testing.TestModelBindings.For("exact");
        var bound = binding with { CatalogueRevision = default, ModelBinding = digest, ChosenPresentation = digest.Digest };
        var proposal = new SessionModelProposal(Guid.NewGuid(), new(ProviderService.Claude, binding.Model, binding.Reasoning,
            binding.Context, bound), bound, labels, ProviderSelectionAvailability.Available, DateTimeOffset.UnixEpoch);
        proposal.RequiresOriginalUserConfirmation.Should().BeTrue();
        proposal.Applied.Should().BeFalse();
        proposal.Review.Should().Contain(SessionModelProposal.ReviewPhrase);
        new ProviderSettingsResult(SessionProposal: proposal).RequiresOriginalUserConfirmation.Should().BeTrue();
        ProviderSettingsTools.Matches(Reply(new(SessionProposal: proposal)), ProviderSettingsTools.SessionPropose, session: model).Should().BeTrue();
        ProviderSettingsTools.Matches(Reply(new(SessionProposal: proposal)), ProviderSettingsTools.SessionPropose,
            session: model with { Reasoning = null, Context = null }).Should().BeTrue();
        ProviderSettingsTools.Matches(Reply(new(SessionProposal: proposal)), ProviderSettingsTools.SessionPropose).Should().BeFalse();
        ProviderSettingsTools.Matches(Reply(new(Session: observation)), ProviderSettingsTools.SessionPropose, session: model).Should().BeFalse();
        ProviderSettingsTools.Matches(Reply(new(SessionProposal: proposal)), ProviderSettingsTools.SessionGet).Should().BeFalse();
        foreach (var (changed, input) in new (SessionModelProposal, SessionModelProposalInput)[]
        {
            (proposal with { Id = Guid.Empty }, model),
            (proposal with { Availability = (ProviderSelectionAvailability)99 }, model),
            (proposal with { Labels = null }, model),
            (proposal with { Effective = null, Labels = null, Availability = ProviderSelectionAvailability.ModelNotOffered }, model),
            (proposal, model with { Service = ProviderService.Copilot }),
            (proposal with { Effective = bound with { Context = new("other") } }, model),
            (proposal with { Policy = new(ProviderService.Claude, binding.Model, binding.Reasoning, binding.Context, binding),
                Effective = binding }, model),
            (proposal, model with { Model = new("other") }),
            (proposal, model with { Account = new("other") }),
            (proposal, model with { Binding = null }),
            (proposal, model with { Reasoning = new("other") }),
            (proposal, model with { Context = new("other") }),
            (proposal with { Policy = new(ProviderService.Claude) }, model),
            (proposal with { Policy = new(ProviderService.Copilot) }, new(ProviderService.Copilot)),
        })
        { ProviderSettingsTools.MatchesSessionProposal(changed, input).Should().BeFalse(); }

        var service = proposal with { Policy = new(ProviderService.Claude) };
        ProviderSettingsTools.MatchesSessionProposal(service, new(ProviderService.Claude)).Should().BeTrue();
        ProviderSettingsTools.MatchesSessionProposal(proposal, new(ProviderService.Claude)).Should().BeFalse();
        var reset = proposal with { Policy = SessionProviderOverrides.Inherit, Effective = null, Labels = null,
            Availability = ProviderSelectionAvailability.NoSavedChoice };
        ProviderSettingsTools.MatchesSessionProposal(reset, new(null)).Should().BeTrue();
        ProviderSettingsTools.MatchesSessionProposal(service, new(null)).Should().BeFalse();
        ProviderSettingsTools.MatchesSessionProposal(proposal with { Policy = new(null, binding.Model, null, null, bound) }, new(null))
            .Should().BeFalse();
    }

    [Fact]
    public void SessionProposalSchemaOffersOnlyTheThreeExactFormsWithoutASessionField()
    {
        using var stream = new MemoryStream();
        using (var writer = new System.Text.Json.Utf8JsonWriter(stream))
        {
            CapabilityInputSchema.Write(writer, ProviderSettingsTools.FindExact(ProviderSettingsTools.SessionPropose)!, includeEmptyRequired: true);
        }
        using var schema = System.Text.Json.JsonDocument.Parse(stream.ToArray());
        var root = schema.RootElement;
        root.GetProperty("minProperties").GetInt32().Should().Be(1);
        root.GetProperty("required").GetArrayLength().Should().Be(0);
        var properties = root.GetProperty("properties");
        properties.EnumerateObject().Select(field => field.Name).Should()
            .Equal("service", "model", "reasoning", "context", "account", "binding", "reset");
        properties.GetProperty("service").GetProperty("enum").EnumerateArray().Select(value => value.GetString())
            .Should().Equal("Local", "Copilot", "Claude");
        properties.GetProperty("binding").GetProperty("minimum").GetInt32().Should().Be(1);
        properties.GetProperty("reset").GetProperty("const").GetBoolean().Should().BeTrue();
        ModelToolProtocol.GetTools(ModelToolMode.ProviderSettings).Select(tool => tool.Id).Should()
            .Contain([ProviderSettingsTools.SessionGet, ProviderSettingsTools.SessionPropose]);
        foreach (var mode in Enum.GetValues<ModelToolMode>().Where(mode => mode != ModelToolMode.ProviderSettings))
        {
            ModelToolProtocol.GetTools(mode).Should().NotContain(tool => ProviderSettingsTools.FindExact(tool.Id) != null,
                "ordinary and other turns stay fail-closed until a runtime's admitted tool phase includes provider tools");
        }
    }
}

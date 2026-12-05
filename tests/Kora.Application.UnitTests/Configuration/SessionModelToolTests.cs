using System.Text;
using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Tools;

namespace Kora.Application.UnitTests.Configuration;

[Collection("Host tracing")]
public sealed class SessionModelToolTests
{
    private const string ClaudeModel = """{"service":"Claude","model":"exact-model","account":"account","binding":1}""";

    internal static HostActivity Turn(SessionProviderProfileConfigurationTests.Fixture f, RequestOrigin origin = RequestOrigin.LocalUi,
        HostId<InvocationIdentity>? invocation = null, HostId<SessionIdentity>? session = null) =>
        HostActivity.BeginRoot(new HostRequest(new(Guid.NewGuid()), session ?? f.Session.SessionId, new(Guid.NewGuid()), origin, invocation),
            HostActivityLayer.Application, HostOperation.Request);

    internal static async Task<CapabilityReply> Invoke(SessionProviderProfileConfigurationTests.Fixture f, string id, string input,
        Func<bool>? eligible = null)
    {
        var reply = await f.Service.InvokeToolAsync(id, input, eligible ?? (() => f.Eligible), f.Token);
        if (reply.Outcome == CapabilityOutcome.Succeeded)
        {
            var message = (ModelAssistantToolCalls)ModelToolProtocol.ParseAssistant(Encoding.UTF8.GetBytes(
                $$"""{"kind":"toolCalls","calls":[{"callId":"session_1","capabilityId":"{{id}}","input":{{input}}}]}"""));
            ModelToolProtocol.CreateToolResult(message.Calls.Single(), reply).CapabilityId.Should().Be(id);
        }
        return reply;
    }

    [Fact]
    public async Task GetReportsOnlyTheTurnsOwnChatAndWritesNothing()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        f.Snapshot = f.Snapshot with { Desired = new(ProviderService.Local) };
        using var root = Turn(f);

        var reply = await Invoke(f, ProviderSettingsTools.SessionGet, "{}");

        var app = f.Profiles.Preferences.Value!.For(ProviderService.Local);
        reply.ProviderSettings!.Session.Should().Be(new SessionModelObservation(f.Snapshot.Desired, ProviderService.Local, app,
            new("Advertised fake model", "Provider-managed reasoning", "Provider-managed context"), app, ProviderSelectionAvailability.Available));
        reply.ProviderSettings.Session!.ServiceInherited.Should().BeFalse();
        reply.ProviderSettings.Session.ModelInherited.Should().BeTrue();
        f.Snapshot.Revision.Should().Be(0);
        f.Profiles.Preferences.Writes.Should().Be(0);
        f.Profiles.Audit.Events.Should().BeEmpty();
        f.Service.HasSuggestion(f.Session.SessionId).Should().BeFalse();
    }

    [Fact]
    public async Task WithoutAppDefaultsOrLocalInstallationTheChatReportsNoServiceInsteadOfAFallback()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture();
        f.Profiles.Catalogue.Installation = LocalProviderInstallation.Missing;
        using var root = Turn(f);

        var reply = await Invoke(f, ProviderSettingsTools.SessionGet, "{}");

        reply.ProviderSettings!.Session.Should().Be(new SessionModelObservation(SessionProviderOverrides.Inherit, ProviderService.Unset,
            null, null, null, ProviderSelectionAvailability.ServiceUnset));
    }

    [Fact]
    public async Task ProposalsAreInertOneSuggestionPerChatAndNeverWrite()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        var changes = 0;
        f.Service.SuggestionChanged += (_, _) => changes++;
        using var root = Turn(f);

        var service = await Invoke(f, ProviderSettingsTools.SessionPropose, """{"service":"Local"}""");
        var model = await Invoke(f, ProviderSettingsTools.SessionPropose, ClaudeModel);
        var reset = await Invoke(f, ProviderSettingsTools.SessionPropose, """{"reset":true}""");

        service.ProviderSettings!.SessionProposal!.Policy.Service.Should().Be(ProviderService.Local);
        service.ProviderSettings.SessionProposal.Policy.Binding.Should().BeNull();
        var claude = new ProviderProfileTuple(ProviderService.Claude, new("account"), new(1), new("exact-model"), new("managed-effort"), new("managed-window"));
        var bound = model.ProviderSettings!.SessionProposal!.Policy.Binding!;
        ProviderProfileRules.SameChoice(bound, claude).Should().BeTrue();
        bound.ModelBinding.Should().Be(Kora.Testing.TestModelBindings.For("exact-model"));
        ProviderProfileRules.IsSnapshotBound(bound).Should().BeFalse();
        model.ProviderSettings.SessionProposal.Effective.Should().Be(bound);
        model.ProviderSettings.SessionProposal.ExpiresAt.Should().Be(DateTimeOffset.UnixEpoch.AddMinutes(5));
        model.ProviderSettings.RequiresOriginalUserConfirmation.Should().BeTrue();
        model.ProviderSettings.PreferenceWritten.Should().BeFalse();
        reset.ProviderSettings!.SessionProposal!.Policy.Should().BeSameAs(SessionProviderOverrides.Inherit);
        changes.Should().Be(3);
        f.Service.HasSuggestion(f.Session.SessionId).Should().BeTrue();
        f.Service.HasSuggestion(f.SourceSnapshot.Session.SessionId).Should().BeFalse();
        f.Snapshot.Revision.Should().Be(0);
        f.Profiles.Preferences.Writes.Should().Be(0);
        f.Profiles.Audit.Events.Should().BeEmpty();
        f.Store.Tasks.Should().BeEmpty();
        f.Service.DiscardSuggestion(f.Session.SessionId);
        f.Service.HasSuggestion(f.Session.SessionId).Should().BeFalse();
        changes.Should().Be(4);
    }

    [Theory]
    [InlineData("""{"service":"Copilot"}""", "session-model-no-saved-choice", false, false)]
    [InlineData(ClaudeModel, "session-model-service-unavailable", true, false)]
    [InlineData("""{"service":"Claude","model":"exact-model","account":"account","binding":2}""", "session-model-binding-changed", false, false)]
    [InlineData("""{"service":"Claude","model":"exact-model","account":"other","binding":1}""", "session-model-binding-changed", false, false)]
    [InlineData("""{"service":"Claude","model":"missing","account":"account","binding":1}""", "session-model-model-not-offered", false, false)]
    [InlineData("""{"service":"Claude","model":"exact-model","reasoning":"turbo","account":"account","binding":1}""", "session-model-option-not-offered", false, false)]
    [InlineData("""{"service":"Claude","model":"compatible-model","account":"account","binding":1}""", "session-model-option-choice-required", false, true)]
    public async Task UnavailableStaleOrUnderspecifiedProposalsAreRefusedWithoutASuggestion(string input, string reason, bool localOnly, bool fields)
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        if (localOnly) { f.Profiles.Catalogue.OnlyService = ProviderService.Local; }
        f.Profiles.Catalogue.FieldCatalogue = fields;
        using var root = Turn(f);

        var reply = await Invoke(f, ProviderSettingsTools.SessionPropose, input);

        (reply.Outcome, reply.Reason).Should().Be((CapabilityOutcome.Unavailable, reason));
        reply.ProviderSettings.Should().BeNull();
        f.Service.HasSuggestion(f.Session.SessionId).Should().BeFalse();
        f.Snapshot.Revision.Should().Be(0);
    }

    [Theory]
    [InlineData("origin", "original-private-session-model-input-required")]
    [InlineData("invocation", "original-private-session-model-input-required")]
    [InlineData("ineligible", "original-private-session-model-input-required")]
    [InlineData("read", "session-model-admission-changed")]
    [InlineData("stopped", "session-model-admission-changed")]
    [InlineData("tool", "unknown-session-model-tool")]
    [InlineData("chat-input", "invalid-session-model-proposal")]
    public async Task ForeignRetiredOrAddressedInputsNeverDiscloseOrSuggest(string fault, string reason)
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        using var root = Turn(f, fault is "origin" ? RequestOrigin.HostSystem : RequestOrigin.LocalUi,
            fault is "invocation" ? new HostId<InvocationIdentity>(Guid.NewGuid()) : null);
        f.Eligible = fault is not "ineligible";
        if (fault is "read") { f.Profiles.Catalogue.AfterObservation = () => f.Eligible = false; }
        if (fault is "stopped") { f.Profiles.Catalogue.AfterObservation = root.Activity!.Stop; }

        var reply = await f.Service.InvokeToolAsync(fault is "tool" ? ProviderSettingsTools.Propose : ProviderSettingsTools.SessionPropose,
            fault is "chat-input" ? $$"""{"service":"Local","session":"{{f.SourceSnapshot.Session.SessionId.Value}}"}""" : """{"service":"Local"}""",
            () => f.Eligible, f.Token);

        (reply.Outcome, reply.Reason).Should().Be((CapabilityOutcome.Denied, reason));
        reply.ProviderSettings.Should().BeNull();
        f.Service.HasSuggestion(f.Session.SessionId).Should().BeFalse();
        f.Snapshot.Revision.Should().Be(0);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public async Task SuggestionPublicationRevalidatesAdmissionAtEveryBoundary(int revokeAt)
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        using var root = Turn(f);
        var reads = 0;

        var reply = await f.Service.InvokeToolAsync(ProviderSettingsTools.SessionPropose, """{"service":"Local"}""", () => ++reads < revokeAt, f.Token);

        reply.Outcome.Should().Be(CapabilityOutcome.Denied);
        reply.ProviderSettings.Should().BeNull();
        f.Service.HasSuggestion(f.Session.SessionId).Should().BeFalse();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task HeldOrRetiredChatPolicyIsUnavailable(bool held)
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        f.Snapshot = held ? f.Snapshot with { Held = true } : f.Snapshot with { Session = f.Session with { IsActive = false } };
        using var root = Turn(f);

        var reply = await Invoke(f, ProviderSettingsTools.SessionGet, "{}");

        (reply.Outcome, reply.Reason).Should().Be((CapabilityOutcome.Unavailable, "session-model-policy-unavailable"));
        reply.ProviderSettings.Should().BeNull();
    }

    [Fact]
    public async Task OversizedObservationFailsWithoutTruncation()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        f.Profiles.Catalogue.Label = new string('<', 256);
        using var root = Turn(f);

        var reply = await Invoke(f, ProviderSettingsTools.SessionGet, "{}");

        (reply.Outcome, reply.Reason).Should().Be((CapabilityOutcome.Failed, "provider-settings-output-limit-exceeded"));
        reply.ProviderSettings.Should().BeNull();
    }

    [Fact]
    public async Task SuggestionsExpireAndAreWithdrawnOnlyByTheirOwnTurnOrDiscard()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        var changes = 0;
        f.Service.SuggestionChanged += (_, _) => changes++;
        HostRequest source;
        using (var root = Turn(f))
        {
            source = root.Request;
            await Invoke(f, ProviderSettingsTools.SessionPropose, """{"service":"Local"}""");
        }

        f.Service.WithdrawSuggestion(HostRequest.Create(RequestOrigin.LocalUi));
        f.Service.HasSuggestion(f.Session.SessionId).Should().BeTrue();
        f.Service.WithdrawSuggestion(source);
        f.Service.HasSuggestion(f.Session.SessionId).Should().BeFalse();
        f.Service.DiscardSuggestion(f.Session.SessionId);
        changes.Should().Be(2);

        f.Profiles.Catalogue.Expiry = DateTimeOffset.UnixEpoch.AddMinutes(1);
        using (Turn(f)) { await Invoke(f, ProviderSettingsTools.SessionPropose, """{"service":"Local"}"""); }
        f.Service.HasSuggestion(f.Session.SessionId).Should().BeTrue();
        f.Profiles.Time.Now = DateTimeOffset.UnixEpoch.AddMinutes(1);
        f.Service.HasSuggestion(f.Session.SessionId).Should().BeFalse();
        f.Service.TakeSuggestion(f.Session.SessionId).Should().BeNull();
        f.Service.DiscardSuggestion(f.Session.SessionId);
        changes.Should().Be(4);
    }

    [Fact]
    public async Task ALateAdmissionChangeWithdrawsTheJustRecordedSuggestion()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        f.Service.SuggestionChanged += (_, _) => f.Eligible = false;
        using var root = Turn(f);

        var reply = await f.Service.InvokeToolAsync(ProviderSettingsTools.SessionPropose, """{"service":"Local"}""", () => f.Eligible, f.Token);

        (reply.Outcome, reply.Reason).Should().Be((CapabilityOutcome.Denied, "session-model-admission-changed"));
        f.Service.HasSuggestion(f.Session.SessionId).Should().BeFalse();
    }
}

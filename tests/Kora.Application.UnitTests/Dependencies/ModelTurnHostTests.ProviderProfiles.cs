using AwesomeAssertions;
using Kora.Core.Auditing;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Providers;

namespace Kora.Application.UnitTests.Dependencies;

public sealed partial class ModelTurnHostTests
{
    [Theory]
    [InlineData("label", true)]
    [InlineData("other-model", true)]
    [InlineData("binding", false)]
    [InlineData("account", false)]
    public async Task Captured_turn_keeps_its_profile_across_metadata_refresh_but_rejects_binding_or_account_loss(string change, bool succeeds)
    {
        using var f = new Fixture();
        using var root = f.Root();
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfilePreferences.Value = new(ProviderService.Local, [Profile()]);
        var host = f.ConfiguredProfiles();
        var admitted = await host.AdmitAsync(ModelTurnChoice.Default, f.Context(), null, Token);
        var original = admitted.Turn!.Profile;
        f.Adapter.OnRun = () =>
        {
            f.ProfileCatalogue.Revision++;
            if (change is "label") { f.ProfileCatalogue.Label = "Renamed model"; }
            if (change is "other-model") { f.ProfileCatalogue.ExtraModels = ["another-model"]; }
            if (change is "binding") { f.ProfileCatalogue.BindingVariant = "changed"; }
            if (change is "account") { f.ProfileCatalogue.Account = "other-account"; }
        };
        var result = await host.RunAsync(admitted.Turn, Token);
        (result.Outcome == ModelTurnOutcome.Succeeded).Should().Be(succeeds);
        admitted.Turn.Profile.Should().Be(original);
        f.Adapter.Calls.Should().Be(1);
    }

    [Theory]
    [InlineData(SessionProviderField.Model, "exact-model")]
    [InlineData(SessionProviderField.Reasoning, "exact-effort")]
    [InlineData(SessionProviderField.Context, "exact-window")]
    public async Task ConfirmedSessionFieldPolicyKeepsOtherCapturedFieldsAndTheAdmittedTurn(SessionProviderField field, string id)
    {
        using var f = new Fixture();
        await using var writer = new Kora.Application.UnitTests.Configuration.SessionProviderProfileConfigurationTests.Fixture(current: true);
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfileCatalogue.FieldCatalogue = true;
        f.ProfilePreferences.Value = new(ProviderService.Local, [Profile()]);
        f.SessionBaseline = SessionProviderBaseline.Capture(f.ProfilePreferences.Value);
        writer.Snapshot = writer.Snapshot with { Baseline = f.SessionBaseline };
        writer.Profiles.Catalogue.FieldCatalogue = true;
        var host = f.ConfiguredProfiles();
        using var root = f.Root();
        var admitted = await host.AdmitAsync(ModelTurnChoice.Default, f.Context(), null, Token);
        admitted.Turn!.Profile.Should().Be(Profile());
        var draft = await writer.Inspect();
        var saved = await writer.Service.Confirm(writer.Service.SelectField(draft, field, new(id)),
            Kora.Core.Hosting.RequestOrigin.LocalUi, () => writer.Eligible, Token);
        f.SessionOverrides = saved.Desired;
        f.SessionProfileRevision = saved.Revision;
        var publishedBytes = f.SessionOverrides.Serialize();
        var app = field == SessionProviderField.Context ? Profile() with { Reasoning = new("exact-effort") }
            : Profile() with { Context = new("exact-window") };
        f.ProfilePreferences.Value = new(ProviderService.Local, [app]);
        (await host.RunAsync(admitted.Turn, Token)).Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        f.Adapter.Profile.Should().Be(Profile());
        var next = await host.AdmitAsync(ModelTurnChoice.Default, f.Context(), null, Token);
        var expected = field switch
        {
            SessionProviderField.Model => Profile() with { Model = new(id) },
            SessionProviderField.Reasoning => Profile() with { Reasoning = new(id) },
            _ => Profile() with { Context = new(id) },
        };
        next.Turn!.Profile.Should().Be(expected);
        next.Turn.SessionPolicyRevision.Should().Be(saved.Revision);
        f.SessionOverrides.Serialize().Should().Be(publishedBytes);
        f.Adapter.Calls.Should().Be(1);
        writer.Profiles.Preferences.Writes.Should().Be(0);
    }

    [Theory]
    [InlineData(ProviderProfileField.Model)]
    [InlineData(ProviderProfileField.Reasoning)]
    [InlineData(ProviderProfileField.Context)]
    public async Task RealAppFieldWriterDoesNotChangeLaterTurnsInAnExistingChat(ProviderProfileField field)
    {
        using var f = new Fixture();
        using var root = f.Root();
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfileCatalogue.FieldCatalogue = true;
        f.ProfilePreferences.Value = new(ProviderService.Local, [Profile()]);
        f.SessionBaseline = SessionProviderBaseline.Capture(f.ProfilePreferences.Value);
        var host = f.ConfiguredProfiles();
        var captured = await host.AdmitAsync(ModelTurnChoice.Default, f.Context(), null, Token);
        captured.Turn!.Profile.Should().Be(Profile());
        using var call = new Kora.Application.Communication.CallCommunicationPolicy(
            new Kora.Application.UnitTests.Configuration.ProviderProfileConfigurationFixture.ProfileCall());
        f.ProfileCatalogue.BeforeObservation = () =>
        {
            f.ExpectedAuditRequest = HostActivity.RequireCurrent().Request;
            return System.Threading.Tasks.Task.CompletedTask;
        };
        await f.ProfileConfiguration.RefreshAsync(f.Request.Origin, () => f.Current, Token);
        var replacement = Kora.Application.UnitTests.Configuration.ProviderProfileFieldConfigurationTests.Replacement(field);
        var preview = f.ProfileConfiguration.CreateFieldChoice(field, new(replacement));
        await f.ProfileConfiguration.SelectAsync(preview, call.Current.Revision, f.Request.Origin,
            SecurityAuditInitiator.TypedCommand, call, () => f.Current, Token);
        f.ProfileCatalogue.BeforeObservation = null;
        f.ExpectedAuditRequest = null;
        var updated = ProviderProfileRules.ReplaceField(Profile(), field, new(replacement));
        var saved = f.ProfilePreferences.Value!.For(ProviderService.Local)!;
        ProviderProfileRules.SameChoice(saved, updated).Should().BeTrue();
        saved.ModelBinding.Should().NotBeNull();
        (await host.RunAsync(captured.Turn, Token)).Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        f.Adapter.Profile.Should().Be(Profile());
        var next = await host.AdmitAsync(ModelTurnChoice.Default, f.Context(), null, Token);
        next.Turn!.Profile.Should().Be(Profile());
        var sessionField = field switch
        {
            ProviderProfileField.Model => SessionProviderField.Model,
            ProviderProfileField.Reasoning => SessionProviderField.Reasoning,
            _ => SessionProviderField.Context,
        };
        f.SessionOverrides = SessionProviderOverrides.Inherit.Select(Profile(), sessionField);
        var unchangedSession = f.SessionOverrides.Serialize();
        var overridden = await host.AdmitAsync(ModelTurnChoice.Default, f.Context(), null, Token);
        overridden.Turn!.Profile.Should().Be(Profile());
        f.SessionOverrides.Serialize().Should().Be(unchangedSession);
        f.Adapter.Calls.Should().Be(1);
        f.ProviderPreferences.Mode.Should().BeNull();
    }

    [Fact]
    public async Task MissingSessionPolicyAuthorityNeverFallsBackToApp()
    {
        using var f = new Fixture();
        using var root = f.Root();
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfilePreferences.Value = new(ProviderService.Local, [Profile()]);
        (await f.ConfiguredProfiles(missingSessionStore: true).AdmitAsync(ModelTurnChoice.Default, f.Context(), null, Token))
            .Result.Reason.Should().Be(ModelTurnReason.SessionNotAdmitted);
        f.Adapter.Calls.Should().Be(0);
    }
    [Fact]
    public async Task SessionPolicyCaptureSurvivesLaterSessionAndAppEditsWithoutRerouteOrCancellation()
    {
        using var f = new Fixture();
        using var root = f.Root();
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfilePreferences.Value = new(ProviderService.Unset, [Profile()]);
        f.SessionOverrides = new(ProviderService.Local);
        f.SessionProfileRevision = 7;
        var host = f.ConfiguredProfiles();
        var admitted = await host.AdmitAsync(ModelTurnChoice.Default, f.Context(), null, Token);
        admitted.Turn!.Profile.Should().Be(Profile());
        admitted.Turn.SessionPolicyRevision.Should().Be(7);
        f.SessionOverrides = new(ProviderService.Claude);
        f.SessionProfileRevision = 8;
        f.ProfilePreferences.Value = new(ProviderService.Codex, [Profile(), Profile(ProviderService.Claude)]);
        (await host.RunAsync(admitted.Turn, Token)).Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        f.Adapter.Profile.Should().Be(Profile());
        (await host.AdmitAsync(ModelTurnChoice.Default, f.Context(), null, Token)).Result.Reason.Should().Be(ModelTurnReason.InvalidPolicy);
        f.Adapter.Calls.Should().Be(1);
    }

    [Theory]
    [InlineData("held")]
    [InlineData("done")]
    [InlineData("changed")]
    public async Task UnknownSessionPolicyOrChangedAdmissionSnapshotFailsClosed(string state)
    {
        using var f = new Fixture();
        using var root = f.Root();
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfilePreferences.Value = new(ProviderService.Local, [Profile()]);
        if (state is "held") { f.SessionProfileHeld = true; }
        if (state is "done") { f.Session = f.Session with { IsActive = false }; }
        if (state is "changed") { f.AfterProfileRead = () => f.SessionProfileRevision++; }
        var admission = await f.ConfiguredProfiles().AdmitAsync(ModelTurnChoice.Default, f.Context(), null, Token);
        admission.Turn.Should().BeNull();
        f.Adapter.Calls.Should().Be(0);
    }

    [Fact]
    public async Task PrivateSessionPolicyAuthorityLossBeforeDispatchPreventsCapturedTurnWithoutFallback()
    {
        using var f = new Fixture();
        using var root = f.Root();
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfilePreferences.Value = new(ProviderService.Local, [Profile()]);
        var host = f.ConfiguredProfiles();
        var admitted = await host.AdmitAsync(ModelTurnChoice.Default, f.Context(), null, Token);
        f.SessionProfileHeld = true;
        (await host.RunAsync(admitted.Turn!, Token)).Outcome.Should().Be(ModelTurnOutcome.Unavailable);
        f.Adapter.Calls.Should().Be(0);
    }

    private static ProviderProfileTuple Profile(ProviderService service = ProviderService.Local) =>
        new(service, new("account"), new(1), new("exact-model"), new("managed-effort"), new("managed-window"));

    [Theory]
    [InlineData(LocalProviderInstallation.Installed)]
    [InlineData(LocalProviderInstallation.Missing)]
    [InlineData(LocalProviderInstallation.Unknown)]
    public async Task ComposedDefaultNeverInventsAQualifiedModelFromInstallation(LocalProviderInstallation installation)
    {
        using var f = new Fixture();
        using var root = f.Root();
        f.ProfileCatalogue.Installation = installation;
        var host = f.ConfiguredProfiles(production: true);
        var admission = await host.AdmitAsync(ModelTurnChoice.Default, f.Context(), null, Token);
        admission.Result.Outcome.Should().Be(ModelTurnOutcome.Unavailable);
        admission.Turn.Should().BeNull();
        f.Adapter.Calls.Should().Be(0);
    }

    [Fact]
    public async Task AppProviderChangeDoesNotRerouteLaterOrAdmittedTurnsInAnExistingChat()
    {
        using var f = new Fixture();
        using var root = f.Root();
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfilePreferences.Value = new(ProviderService.Local, [Profile()]);
        f.SessionBaseline = SessionProviderBaseline.Capture(f.ProfilePreferences.Value);
        var host = f.ConfiguredProfiles();
        var admitted = await host.AdmitAsync(ModelTurnChoice.Default, f.Context(), null, Token);
        admitted.Turn!.Profile.Should().Be(Profile());
        f.ProfilePreferences.Value = new(ProviderService.Claude, [Profile(), Profile(ProviderService.Claude)]);
        (await host.RunAsync(admitted.Turn, Token)).Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        f.Adapter.Profile.Should().Be(Profile());
        f.Adapter.Provenance!.Selection.Provider.Should().Be(ModelProviderIdentity.Ollama);
        var subsequent = await host.AdmitAsync(ModelTurnChoice.Default, f.Context(), null, Token);
        subsequent.Turn!.Profile.Should().Be(Profile());
        f.Adapter.Calls.Should().Be(1);
        f.ProviderPreferences.Mode.Should().BeNull();
    }

    [Theory]
    [InlineData("account")]
    [InlineData("binding")]
    [InlineData("expiry")]
    [InlineData("installation")]
    public async Task AccountCatalogueOrInstallationLossBeforeDispatchFailsWithoutFallback(string field)
    {
        using var f = new Fixture();
        using var root = f.Root();
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfilePreferences.Value = new(ProviderService.Local, [Profile()]);
        var host = f.ConfiguredProfiles();
        var admitted = await host.AdmitAsync(ModelTurnChoice.Default, f.Context(), null, Token);
        if (field is "account") { f.ProfileCatalogue.Account = "other"; }
        if (field is "binding") { f.ProfileCatalogue.BindingVariant = "changed"; }
        if (field is "expiry") { f.ProfileCatalogue.Expiry = DateTimeOffset.UnixEpoch; }
        if (field is "installation") { f.ProfileCatalogue.Installation = LocalProviderInstallation.Unknown; }
        (await host.RunAsync(admitted.Turn!, Token)).Outcome.Should().Be(ModelTurnOutcome.Unavailable);
        f.Adapter.Calls.Should().Be(0);
    }

    [Fact]
    public async Task AdmittedTurnKeepsItsCapturedBindingAcrossHarmlessCataloguePublication()
    {
        using var f = new Fixture();
        using var root = f.Root();
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfilePreferences.Value = new(ProviderService.Local, [Profile()]);
        var host = f.ConfiguredProfiles();
        var admitted = await host.AdmitAsync(ModelTurnChoice.Default, f.Context(), null, Token);
        f.ProfileCatalogue.Revision++;

        (await host.RunAsync(admitted.Turn!, Token)).Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        f.Adapter.Profile.Should().Be(Profile());
        f.Adapter.Calls.Should().Be(1);
    }

    [Fact]
    public async Task LegacyCodexTupleCannotAdmitATurnOrChooseAnotherProvider()
    {
        using var f = new Fixture();
        using var root = f.Root();
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfilePreferences.Value = new(ProviderService.Codex, [Profile(ProviderService.Codex), Profile()]);
        f.ProviderPreferences.Mode = ModelProviderMode.HostedPreferred;
        var result = await f.ConfiguredProfiles().AdmitAsync(ModelTurnChoice.Default, f.Context(), null, Token);
        result.Result.Outcome.Should().Be(ModelTurnOutcome.Unavailable);
        result.Result.Reason.Should().Be(ModelTurnReason.UnregisteredModel);
        result.Turn.Should().BeNull();
        f.Adapter.Calls.Should().Be(0);
        f.ProfilePreferences.Value.Service.Should().Be(ProviderService.Codex);
    }

    [Theory]
    [InlineData(ProviderService.Copilot)]
    [InlineData(ProviderService.Claude)]
    public async Task ExplicitHostedTupleStillRequiresModeQualificationAndEgressAuthority(ProviderService service)
    {
        using var f = new Fixture();
        using var root = f.Root();
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfilePreferences.Value = new(service, [Profile(service)]);
        f.ProviderPreferences.Mode = ModelProviderMode.HostedPreferred;
        var host = f.ConfiguredProfiles();
        var result = await host.AdmitAsync(ModelTurnChoice.Default, f.Context(), null, Token);
        result.Result.Outcome.Should().Be(ModelTurnOutcome.DeniedEgress);
        result.Result.Provenance!.Selection.Provider.Should().Be(service == ProviderService.Copilot
            ? ModelProviderIdentity.Copilot : ModelProviderIdentity.Claude);
        result.Turn.Should().BeNull();
        f.Adapter.Calls.Should().Be(0);
        f.ProviderPreferences.Mode = ModelProviderMode.LocalFirst;
        var firstHost = f.ConfiguredProfiles();
        (await firstHost.AdmitAsync(ModelTurnChoice.Hosted, f.Context(), null, Token)).Result.Reason.Should().Be(ModelTurnReason.HandoffReviewRequired);
        (await firstHost.AdmitAsync(ModelTurnChoice.Local, f.Context(), null, Token)).Result.Reason.Should().Be(ModelTurnReason.InvalidPolicy);
    }

    [Theory]
    [InlineData(ModelTurnChoice.Hosted)]
    [InlineData((ModelTurnChoice)99)]
    public async Task ExplicitMismatchedOrUnknownTurnChoiceCannotSelectAnotherService(ModelTurnChoice choice)
    {
        using var f = new Fixture();
        using var root = f.Root();
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfilePreferences.Value = new(ProviderService.Local, [Profile()]);
        var host = f.ConfiguredProfiles();
        (await host.AdmitAsync(choice, f.Context(), null, Token)).Result.Reason.Should().Be(ModelTurnReason.InvalidPolicy);
    }

    [Theory]
    [InlineData("host")]
    [InlineData("origin")]
    [InlineData("session")]
    [InlineData("audit")]
    [InlineData("pending")]
    [InlineData("cancel")]
    [InlineData("changed")]
    [InlineData("publication")]
    public async Task AppProfileAdmissionNeverBypassesCurrentHostSessionIntentAndAudit(string field)
    {
        using var f = new Fixture(field is "origin" ? Kora.Core.Hosting.RequestOrigin.HostSystem : Kora.Core.Hosting.RequestOrigin.LocalUi);
        using var root = f.Root();
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfilePreferences.Value = new(ProviderService.Local, [Profile()]);
        var host = f.ConfiguredProfiles();
        if (field is "host") { f.Current = false; }
        if (field is "session") { f.Session = f.Session with { IsActive = false }; }
        if (field is "pending") { f.ProfilePreferences.Pending = true; }
        using var cancelled = new CancellationTokenSource();
        f.ProfileCatalogue.AfterObservation = () =>
        {
            if (field is "cancel") { cancelled.Cancel(); }
        };
        f.OnAudit = audit =>
        {
            if (field is "audit" && string.Equals(audit.ActionId, "model.app-profile", StringComparison.Ordinal) && audit.Outcome == SecurityAuditOutcome.Succeeded)
            { throw new IOException(); }
            if (field is "changed" && string.Equals(audit.ActionId, "model.turn", StringComparison.Ordinal) && audit.Outcome == SecurityAuditOutcome.Succeeded)
            { f.ProfilePreferences.Value = new(ProviderService.Unset, []); }
            if (field is "publication" && string.Equals(audit.ActionId, "model.app-profile", StringComparison.Ordinal) && audit.Outcome == SecurityAuditOutcome.Succeeded)
            { f.Current = false; }
        };
        if (field is "audit" or "pending" or "cancel")
        {
            if (field is "cancel")
            {
                (await host.AdmitAsync(ModelTurnChoice.Default, f.Context(), null, cancelled.Token)).Result.Outcome.Should().Be(ModelTurnOutcome.Cancelled);
            }
            else
            {
                await host.Invoking(item => item.AdmitAsync(ModelTurnChoice.Default, f.Context(), null, Token)).Should().ThrowAsync<Exception>();
            }
        }
        else
        {
            (await host.AdmitAsync(ModelTurnChoice.Default, f.Context(), null, Token)).Turn.Should().BeNull();
        }
        f.Adapter.Calls.Should().Be(0);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("completed")]
    [InlineData("stopped")]
    public async Task AppProfileEntryRequiresAnUnexpiredHostIssuedActivity(string field)
    {
        using var f = new Fixture();
        var host = f.ConfiguredProfiles();
        if (field is "missing")
        {
            (await host.AdmitAsync(ModelTurnChoice.Default, f.Context(), null, Token)).Result.Reason.Should().Be(ModelTurnReason.HostContextRequired);
            return;
        }
        using var root = f.Root();
        if (field is "completed") { root.Complete(HostOperationOutcome.Completed); }
        else { root.Activity!.Stop(); System.Diagnostics.Activity.Current = root.Activity; }
        (await host.AdmitAsync(ModelTurnChoice.Default, f.Context(), null, Token)).Result.Reason.Should().Be(ModelTurnReason.HostContextRequired);
    }

    [Fact]
    public async Task DriftDuringExactSavedReadCannotIssueATurnAndObservationPrivacyLossPreventsDispatch()
    {
        using var f = new Fixture();
        using var root = f.Root();
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfilePreferences.Value = new(ProviderService.Local, [Profile()]);
        var host = f.ConfiguredProfiles();
        f.ProfilePreferences.AfterRead = () => f.ProfilePreferences.Value = new(ProviderService.Unset, []);
        var stale = await host.AdmitAsync(ModelTurnChoice.Default, f.Context(), null, Token);
        stale.Result.Reason.Should().Be(ModelTurnReason.PolicyChanged);
        f.ProfilePreferences.AfterRead = null;
        f.ProfilePreferences.Value = new(ProviderService.Local, [Profile()]);
        var admitted = await host.AdmitAsync(ModelTurnChoice.Default, f.Context(), null, Token);
        f.ProfileCatalogue.AfterObservation = () => f.Current = false;
        (await host.RunAsync(admitted.Turn!, Token)).Outcome.Should().Be(ModelTurnOutcome.Denied);
        f.Adapter.Calls.Should().Be(0);
    }

    [Fact]
    public async Task ReviewFromAnotherHostPolicyCannotAuthorizeAnAppHostedProfile()
    {
        using var f = new Fixture();
        using var root = f.Root();
        var policy = await Configure(f);
        var offer = await Offer(f, policy);
        var reviewed = await f.Workflow.ReviewAsync(offer, policy, offer.Context, ModelHandoffDecision.Approve,
            Kora.Core.Hosting.RequestOrigin.LocalUi, Token);
        reviewed.Review.Should().NotBeNull();
        f.ProviderPreferences.Mode = ModelProviderMode.LocalFirst;
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfilePreferences.Value = new(ProviderService.Copilot, [Profile(ProviderService.Copilot)]);
        var host = f.ConfiguredProfiles();
        (await host.AdmitAsync(ModelTurnChoice.Hosted, f.Context(), reviewed.Review, Token)).Result.Reason.Should().Be(ModelTurnReason.HandoffReviewStale);
        f.Adapter.Calls.Should().Be(0);
    }

    [Fact]
    public async Task CancellationDuringTerminalProfileAuditSuppressesTheJustAdmittedCapability()
    {
        using var f = new Fixture();
        using var root = f.Root();
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfilePreferences.Value = new(ProviderService.Local, [Profile()]);
        using var cancellation = new CancellationTokenSource();
        f.OnAudit = audit =>
        {
            if (string.Equals(audit.ActionId, "model.app-profile", StringComparison.Ordinal) && audit.Outcome == SecurityAuditOutcome.Succeeded)
            { cancellation.Cancel(); }
        };
        var host = f.ConfiguredProfiles();
        var result = await host.AdmitAsync(ModelTurnChoice.Default, f.Context(), null, cancellation.Token);
        result.Result.Outcome.Should().Be(ModelTurnOutcome.Cancelled);
        result.Turn.Should().BeNull();
        f.Adapter.Calls.Should().Be(0);
    }
}

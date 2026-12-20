using System.Diagnostics;
using AwesomeAssertions;
using Kora.Core.Auditing;
using Kora.Core.Communication;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Testing;

namespace Kora.Application.UnitTests.Configuration;

[Collection("Host tracing")]
public sealed class ProviderProfileConfigurationServiceTests : IDisposable
{
    private readonly ActivityListener listener = new()
    {
        ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
        Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
    };
    public ProviderProfileConfigurationServiceTests() => ActivitySource.AddActivityListener(listener);
    public void Dispose() => listener.Dispose();

    [Fact]
    public async Task RetiredServiceRefreshFailsBeforeObservingTheProvider()
    {
        await using var f = new ProviderProfileConfigurationFixture();
        await f.Service.Invoking(service => service.RefreshAsync(RequestOrigin.LocalUi, static () => true, f.Token, ProviderService.Codex))
            .Should().ThrowAsync<InvalidOperationException>().WithMessage("*no longer supported*");
        f.Catalogue.Calls.Should().Be(0);
        f.Preferences.Writes.Should().Be(0);
    }

    [Theory]
    [InlineData("displayed-app")]
    [InlineData("saved-app")]
    [InlineData("expired")]
    [InlineData("account")]
    [InlineData("model-object")]
    [InlineData("reasoning-object")]
    [InlineData("context-object")]
    [InlineData("installation")]
    [InlineData("removed-model")]
    [InlineData("changed-binding")]
    public async Task Settings_model_row_cannot_save_after_its_app_account_model_or_option_provenance_changes(string boundary)
    {
        await using var f = new ProviderProfileConfigurationFixture();
        f.Catalogue.Status = ProviderCatalogueStatus.Current;
        await f.Refresh();
        var displayed = f.Service.Display!;
        var current = displayed.Observation.For(ProviderService.Local);
        var model = current.Models.Single();
        var reasoning = model.Reasoning[0];
        var context = model.Context[0];
        if (boundary is "displayed-app") { displayed = displayed with { App = new(ProviderService.Claude, []) }; }
        if (boundary is "saved-app") { f.Preferences.Value = new(ProviderService.Claude, []); }
        if (boundary is "expired") { f.Time.Now = current.ValidUntil; }
        if (boundary is "model-object")
        { model = new(model.Id, model.Label, model.Selection, model.Reasoning, model.Context, model.Binding); }
        if (boundary is "reasoning-object") { reasoning = reasoning with { }; }
        if (boundary is "context-object") { context = context with { }; }
        if (boundary is "account" or "installation" or "removed-model" or "changed-binding")
        {
            if (boundary is "account") { f.Catalogue.Account = "another-account"; }
            if (boundary is "installation") { f.Catalogue.Installation = LocalProviderInstallation.Missing; }
            if (boundary is "removed-model") { f.Catalogue.Model = "another-model"; }
            if (boundary is "changed-binding") { f.Catalogue.BindingVariant = "new-definition"; }
            await f.Refresh();
        }
        f.Service.Invoking(owner => owner.CreateDefaultChoice(displayed, ProviderService.Local, model, reasoning, context))
            .Should().Throw<InvalidOperationException>();
        f.Preferences.Writes.Should().Be(0);
        f.Audit.Events.Should().BeEmpty();
    }

    [Theory]
    [InlineData("confirmed")]
    [InlineData("no-saved-choice")]
    [InlineData("read-failure")]
    [InlineData("retired-during-read")]
    [InlineData("failure-after-retirement")]
    public async Task Cached_display_requires_a_successful_current_preference_read_and_never_opens_discovery(string boundary)
    {
        await using var f = new ProviderProfileConfigurationFixture();
        await using var cache = new Kora.Application.Configuration.ProviderCatalogueRefreshService(f.Catalogue, f.Time,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<Kora.Application.Configuration.ProviderCatalogueRefreshService>.Instance);
        var settings = new Kora.Application.Configuration.ProviderProfileConfigurationService(f.Preferences, cache,
            f.Admission, f.Audit, f.Time);
        settings.CachedDisplay.Should().BeNull();
        if (boundary is not "no-saved-choice") { f.Preferences.Value = new(ProviderService.Claude, []); }
        if (boundary is "read-failure") { f.Preferences.LoadFailure = new IOException("Synthetic preference read failure"); }
        if (boundary is "retired-during-read" or "failure-after-retirement")
        {
            f.Preferences.AfterRead = () =>
            {
                settings.HoldUnavailable();
                if (boundary is "failure-after-retirement") { throw new IOException("Synthetic retired read failure"); }
            };
        }

        if (boundary is "read-failure")
        { settings.Invoking(value => value.ObserveCachedDisplay()).Should().Throw<IOException>(); }
        else
        { settings.ObserveCachedDisplay().Should().Be(boundary is "confirmed" or "no-saved-choice"); }

        if (boundary is "confirmed" or "no-saved-choice")
        {
            settings.CachedDisplay!.App.Service.Should().Be(boundary is "confirmed" ? ProviderService.Claude : ProviderService.Unset);
            settings.Display.Should().NotBeNull();
        }
        else { settings.CachedDisplay.Should().BeNull(); }
        f.Catalogue.Calls.Should().Be(0);
        f.Preferences.Writes.Should().Be(0);
        f.Audit.Events.Should().BeEmpty();
    }

    [Fact]
    public async Task Preference_write_does_not_allow_a_passive_reader_to_publish_unconfirmed_defaults()
    {
        await using var f = new ProviderProfileConfigurationFixture();
        await f.Refresh();
        var observedDuringWrite = true;
        f.Preferences.AfterWrite = () => observedDuringWrite = f.Service.ObserveCachedDisplay();
        (await f.Select(ProviderService.Claude)).Should().BeTrue();
        observedDuringWrite.Should().BeFalse();
        f.Service.Get().Saved!.Service.Should().Be(ProviderService.Claude);
        f.Preferences.Writes.Should().Be(1);
        f.Service.ObserveCachedDisplay().Should().BeTrue();
        f.Service.CachedDisplay.Should().BeNull("a noncached catalogue does not provide passive display evidence");
    }

    [Theory]
    [InlineData("installation")]
    [InlineData("service")]
    [InlineData("binding")]
    [InlineData("reasoning")]
    [InlineData("unavailable")]
    [InlineData("no-proof")]
    [InlineData("changed-service")]
    [InlineData("changed-account")]
    [InlineData("changed-model")]
    [InlineData("changed-context")]
    [InlineData("changed-reasoning")]
    [InlineData("changed-binding")]
    public async Task Legacy_upgrade_planning_rejects_missing_proof_or_any_change_outside_the_exact_thinking_definition(string boundary)
    {
        await using var f = new ProviderProfileConfigurationFixture();
        var previous = f.PrepareLegacyThinking();
        var current = await f.Catalogue.ObserveAsync(f.Token);
        var upgraded = f.UpgradeLegacy!(previous, current.For(ProviderService.Local))!;
        if (boundary is "installation")
        { current = new(LocalProviderInstallation.Unknown, current.Catalogues); }
        if (boundary is "service") { previous = previous with { Service = ProviderService.Claude }; }
        if (boundary is "binding") { previous = previous with { ModelBinding = null }; }
        if (boundary is "reasoning") { previous = previous with { Reasoning = new("default") }; }
        if (boundary is "unavailable")
        {
            f.Catalogue.Status = ProviderCatalogueStatus.Unavailable;
            current = await f.Catalogue.ObserveAsync(f.Token);
        }
        f.UpgradeLegacy = (_, _) => boundary switch
        {
            "no-proof" => null,
            "changed-service" => upgraded with { Service = ProviderService.Claude },
            "changed-account" => upgraded with { Account = new("another-account") },
            "changed-model" => upgraded with { Model = new("another-model") },
            "changed-context" => upgraded with { Context = new("another-context") },
            "changed-reasoning" => upgraded with { Reasoning = new("off") },
            "changed-binding" => upgraded with { ModelBinding = TestModelBindings.For("another-definition") },
            _ => upgraded,
        };
        f.Service.PlanLegacyThinking(previous, current).Should().BeNull();
        f.Preferences.Writes.Should().Be(0);
        f.Audit.Events.Should().BeEmpty();
    }

    [Theory]
    [InlineData("voice")]
    [InlineData("model")]
    [InlineData("completed")]
    [InlineData("stopped")]
    [InlineData("hidden")]
    public async Task Thinking_migration_requires_an_original_live_visible_native_source(string boundary)
    {
        await using var f = new ProviderProfileConfigurationFixture();
        f.PrepareLegacyThinking();
        var request = HostRequest.Create(boundary is "voice" ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
        if (boundary is "model") { request = new(request.RequestId, request.SessionId, request.TaskId, request.Origin, new(Guid.NewGuid())); }
        using var root = HostActivity.BeginRoot(request, HostActivityLayer.Desktop, HostOperation.Request);
        if (boundary is "completed") { root.Complete(HostOperationOutcome.Completed); }
        if (boundary is "stopped") { root.Activity!.Stop(); }
        await f.Service.Invoking(owner => owner.UpgradeLegacyThinkingAsync(f.Policy.Current.Revision,
            f.Policy, () => boundary is not "hidden", f.Token)).Should().ThrowAsync<InvalidOperationException>();
        f.Catalogue.Calls.Should().Be(0);
        f.Preferences.Writes.Should().Be(0);
        f.Audit.Events.Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_newer_saved_choice_or_withdrawn_definition_wins_over_a_waiting_thinking_upgrade(bool definition)
    {
        await using var f = new ProviderProfileConfigurationFixture();
        f.PrepareLegacyThinking();
        f.Catalogue.BeforeObservation = () =>
        {
            if (f.Catalogue.Calls == 2)
            {
                if (definition) { f.UpgradeLegacy = null; }
                else { f.Preferences.Value = f.Preferences.Value!.Select(ProviderService.Claude); }
            }
            return Task.CompletedTask;
        };
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Desktop, HostOperation.Request);
        await f.Service.Invoking(owner => owner.UpgradeLegacyThinkingAsync(f.Policy.Current.Revision,
            f.Policy, static () => true, f.Token)).Should().ThrowAsync<InvalidOperationException>();
        f.Preferences.Writes.Should().Be(0);
        if (!definition) { f.Preferences.Value!.Service.Should().Be(ProviderService.Claude); }
        f.Audit.Events.Should().BeEmpty();
    }

    [Theory]
    [InlineData("requested")]
    [InlineData("write")]
    [InlineData("confirmation")]
    public async Task ThinkingDefinitionProofMustSurviveTheAuditWriteAndConfirmationFences(string boundary)
    {
        await using var f = new ProviderProfileConfigurationFixture();
        f.PrepareLegacyThinking();
        if (boundary is "requested")
        { f.Audit.BeforeWrite = audit => { if (audit.Outcome == SecurityAuditOutcome.Requested) { f.UpgradeLegacy = null; } }; }
        if (boundary is "write") { f.Preferences.AfterWrite = () => f.UpgradeLegacy = null; }
        if (boundary is "confirmation") { f.Preferences.AfterConfirm = () => f.UpgradeLegacy = null; }
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Desktop, HostOperation.Request);
        await f.Service.Invoking(owner => owner.UpgradeLegacyThinkingAsync(f.Policy.Current.Revision,
            f.Policy, static () => true, f.Token)).Should().ThrowAsync<Exception>();
        f.Preferences.Writes.Should().Be(boundary is "requested" ? 0 : 1);
        if (boundary is "requested")
        { f.Audit.Events.Should().NotContain(audit => audit.Outcome == SecurityAuditOutcome.Succeeded); }
        else
        {
            f.Preferences.Pending.Should().BeTrue();
            f.Service.Get().ConfigurationAvailable.Should().BeFalse();
        }
    }

    [Fact]
    public async Task ANewCurrentBindingCannotReplaceTheExactDefinitionReviewedForThinkingMigration()
    {
        await using var f = new ProviderProfileConfigurationFixture();
        var previous = f.PrepareLegacyThinking();
        var originalModels = f.Catalogue.Models!;
        f.UpgradeLegacy = (old, current) => old == previous
            ? ProviderProfileRules.Bind(new(ProviderService.Local, old.Account, current.Revision,
                old.Model, new("default"), old.Context), current, f.Time.GetUtcNow()) : null;
        f.Catalogue.BeforeObservation = () =>
        {
            if (f.Catalogue.Calls == 3)
            {
                f.Catalogue.Models = selection =>
                {
                    var model = originalModels(selection).Single();
                    return [new(model.Id, model.Label, model.Selection, model.Reasoning, model.Context,
                        TestModelBindings.For("new-definition"))];
                };
            }
            return Task.CompletedTask;
        };
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Desktop, HostOperation.Request);
        await f.Service.Invoking(owner => owner.UpgradeLegacyThinkingAsync(f.Policy.Current.Revision,
            f.Policy, static () => true, f.Token)).Should().ThrowAsync<InvalidOperationException>();
        f.Catalogue.Calls.Should().Be(3);
        f.Preferences.Value!.For(ProviderService.Local).Should().Be(previous);
        f.Preferences.Writes.Should().Be(0);
        f.Audit.Events.Should().NotContain(audit => audit.Outcome == SecurityAuditOutcome.Succeeded);
    }

    [Fact]
    public async Task ThinkingMigrationCannotTreatAnUntracedNativeContextAsALiveSource()
    {
        listener.Dispose();
        await using var f = new ProviderProfileConfigurationFixture();
        f.PrepareLegacyThinking();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Desktop, HostOperation.Request);
        root.Activity.Should().BeNull();
        await f.Service.Invoking(owner => owner.UpgradeLegacyThinkingAsync(f.Policy.Current.Revision,
            f.Policy, static () => true, f.Token)).Should().ThrowAsync<InvalidOperationException>();
        f.Preferences.Writes.Should().Be(0);
        f.Audit.Events.Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ANewOrHostedOnlyPreferenceHasNoLegacyLocalChoiceToUpgrade(bool hosted)
    {
        await using var f = new ProviderProfileConfigurationFixture();
        f.Catalogue.Status = ProviderCatalogueStatus.Current;
        if (hosted) { f.Preferences.Value = new(ProviderService.Claude, []); }
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Desktop, HostOperation.Request);
        (await f.Service.UpgradeLegacyThinkingAsync(f.Policy.Current.Revision, f.Policy, static () => true, f.Token)).Should().BeFalse();
        f.Preferences.Writes.Should().Be(0);
        f.Audit.Events.Should().BeEmpty();
    }

    [Fact]
    public async Task Retired_native_source_cannot_mint_a_new_migration_control_or_write_preferences()
    {
        await using var f = new ProviderProfileConfigurationFixture();
        f.PrepareLegacyThinking();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Desktop, HostOperation.Request);
        f.Catalogue.BeforeObservation = () => { root.Activity!.Stop(); return Task.CompletedTask; };
        await f.Service.Invoking(service => service.UpgradeLegacyThinkingAsync(f.Policy.Current.Revision, f.Policy, () => f.Eligible, f.Token))
            .Should().ThrowAsync<InvalidOperationException>();
        f.Preferences.Writes.Should().Be(0);
        f.Store.Tasks.Should().BeEmpty();
        f.Audit.Events.Should().BeEmpty();
    }

    [Fact]
    public async Task Visible_host_upgrades_verified_legacy_preferences_once_with_system_audit_and_preserves_other_choices()
    {
        await using var f = new ProviderProfileConfigurationFixture();
        var previous = f.PrepareLegacyThinking();
        var hosted = new ProviderProfileTuple(ProviderService.Claude, new("hosted-account"), new(1), new("hosted-model"), new("effort"), new("context"));
        f.Preferences.Value = new(ProviderService.Claude, [previous, hosted]);
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Desktop, HostOperation.Request);
        (await f.Service.UpgradeLegacyThinkingAsync(f.Policy.Current.Revision, f.Policy, () => f.Eligible, f.Token)).Should().BeTrue();
        var saved = f.Preferences.Load()!;
        saved.Service.Should().Be(ProviderService.Claude);
        saved.For(ProviderService.Claude).Should().Be(hosted);
        saved.For(ProviderService.Local)!.Reasoning.Value.Should().Be("default");
        saved.For(ProviderService.Local)!.Model.Should().Be(previous.Model);
        f.Preferences.Pending.Should().BeFalse();
        f.Audit.Events.Should().HaveCount(2).And.OnlyContain(audit => audit.Initiator == SecurityAuditInitiator.System
            && audit.ReasonCode == "legacy-ollama-thinking-default-v1" && audit.ActionId == "configuration.provider-profile");
        f.Preferences.Value = ProviderProfilePreferences.Parse(saved.Serialize());
        var reloaded = f.CreateService();
        (await reloaded.UpgradeLegacyThinkingAsync(f.Policy.Current.Revision, f.Policy, () => f.Eligible, f.Token)).Should().BeFalse();
        f.Preferences.Writes.Should().Be(1);
    }

    [Theory]
    [InlineData("unproven")]
    [InlineData("new-off")]
    [InlineData("schema-one")]
    [InlineData("revoked")]
    public async Task Unverified_or_new_definition_off_never_writes_or_relabels_preferences(string condition)
    {
        await using var f = new ProviderProfileConfigurationFixture();
        var previous = f.PrepareLegacyThinking();
        if (condition is "unproven") { f.UpgradeLegacy = null; }
        if (condition is "new-off") { f.Preferences.Value = new(ProviderService.Local, [previous with { ModelBinding = TestModelBindings.For("new") }]); }
        if (condition is "schema-one") { f.Preferences.Value = new(ProviderService.Local,
            [new(ProviderService.Local, previous.Account, new(1), previous.Model, previous.Reasoning, previous.Context)]); }
        if (condition is "revoked") { f.Catalogue.Status = ProviderCatalogueStatus.Unavailable; }
        var before = f.Preferences.Value!.Serialize();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Desktop, HostOperation.Request);
        (await f.Service.UpgradeLegacyThinkingAsync(f.Policy.Current.Revision, f.Policy, () => f.Eligible, f.Token)).Should().BeFalse();
        f.Preferences.Value.Serialize().Should().Be(before);
        f.Preferences.Writes.Should().Be(0);
        f.Audit.Events.Should().BeEmpty();
    }

    [Fact]
    public async Task Uncertain_migration_audit_keeps_the_pending_fence_and_never_retries()
    {
        await using var f = new ProviderProfileConfigurationFixture();
        f.PrepareLegacyThinking();
        f.Audit.BeforeWrite = audit => { if (audit.Outcome == SecurityAuditOutcome.Succeeded) { throw new IOException("Synthetic audit failure."); } };
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Desktop, HostOperation.Request);
        await f.Service.Invoking(service => service.UpgradeLegacyThinkingAsync(f.Policy.Current.Revision, f.Policy, () => f.Eligible, f.Token))
            .Should().ThrowAsync<IOException>();
        f.Preferences.Pending.Should().BeTrue();
        f.Service.Get().ConfigurationAvailable.Should().BeFalse();
        await f.Service.Invoking(service => service.UpgradeLegacyThinkingAsync(f.Policy.Current.Revision, f.Policy, () => f.Eligible, f.Token))
            .Should().ThrowAsync<InvalidOperationException>();
        f.Preferences.Writes.Should().Be(1);
        f.Audit.Events.Should().NotContain(audit => audit.Outcome == SecurityAuditOutcome.Succeeded);
    }

    [Theory]
    [InlineData(LocalProviderInstallation.Installed, ProviderService.Local)]
    [InlineData(LocalProviderInstallation.Missing, ProviderService.Unset)]
    [InlineData(LocalProviderInstallation.Unknown, ProviderService.Unset)]
    public async Task InitialDesiredServiceUsesInstallationOnlyAndInventsNoModels(LocalProviderInstallation installation, ProviderService desired)
    {
        await using var f = new ProviderProfileConfigurationFixture();
        f.Service.Get().ConfigurationAvailable.Should().BeFalse();
        f.Service.Get().Installation.Should().Be(LocalProviderInstallation.Unknown);
        f.Service.Models.Should().BeEmpty();
        f.Catalogue.Installation = installation;
        await f.Refresh();
        f.Service.Get().Saved.Should().BeNull();
        f.Service.Get().Desired!.Service.Should().Be(desired);
        f.Service.Get().Effective.Should().BeNull();
        f.Service.Get().AuthenticationAvailable.Should().BeFalse();
        f.Service.Get().ExecutionEnabled.Should().BeFalse();
        f.Service.Get().Installation.Should().Be(installation);
        f.Service.Choices.Select(choice => choice.Label).Should().Equal("Not selected", "On-device (Ollama)", "GitHub Copilot", "Claude");
        f.Service.Models.Should().BeEmpty();
        f.Preferences.Writes.Should().Be(0);
        f.Audit.Hosts.Should().OnlyContain(host => host != null);
    }

    [Theory]
    [InlineData(ProviderService.Unset)]
    [InlineData(ProviderService.Local)]
    [InlineData(ProviderService.Copilot)]
    [InlineData(ProviderService.Claude)]
    public async Task ExplicitServicePersistsWithoutAuthenticationOrFallback(ProviderService desired)
    {
        await using var f = new ProviderProfileConfigurationFixture();
        await f.Refresh();
        await f.Select(desired);
        f.Preferences.Pending.Should().BeFalse();
        f.Catalogue.Installation = LocalProviderInstallation.Missing;
        await f.Refresh();
        f.Service.Get().Saved!.Service.Should().Be(desired);
        f.Service.Get().Desired!.Service.Should().Be(desired);
        f.Service.Get().Effective.Should().BeNull();
        f.Service.Models.Should().BeEmpty();
        f.Audit.Events.Should().HaveCount(2);
        f.Audit.Events[0].Outcome.Should().Be(SecurityAuditOutcome.Requested);
        f.Audit.Events[1].Outcome.Should().Be(SecurityAuditOutcome.Succeeded);
        f.Audit.Events[1].CorrelationId.Should().Be(f.Audit.Events[0].CorrelationId);
    }

    [Theory]
    [InlineData(ProviderService.Local)]
    [InlineData(ProviderService.Copilot)]
    [InlineData(ProviderService.Claude)]
    public async Task CompleteCatalogueBackedTuplePreservesIndependentServiceSelectionsAndReset(ProviderService desired)
    {
        await using var f = new ProviderProfileConfigurationFixture();
        f.Catalogue.Status = ProviderCatalogueStatus.Current;
        await f.Refresh();
        await f.Select(desired);
        await f.Refresh();
        var choice = f.TupleChoice();
        await f.Apply(choice);
        var saved = choice.Value.For(desired)!;
        ProviderProfileRules.SameChoice(saved, choice.Tuple).Should().BeTrue();
        saved.ModelBinding.Should().NotBeNull();
        saved.CatalogueRevision.Should().Be(default(HostRevision));
        f.Service.Get().Effective.Should().Be(saved);
        f.Service.Get().ExecutionEnabled.Should().BeFalse();
        await f.Refresh();
        var other = desired == ProviderService.Claude ? ProviderService.Copilot : ProviderService.Claude;
        await f.Select(other);
        await f.Refresh();
        await f.Apply(f.TupleChoice());
        await f.Refresh();
        await f.Apply(f.Service.CreateResetChoice(tupleOnly: true));
        f.Preferences.Value!.For(other).Should().BeNull();
        f.Preferences.Value.For(desired).Should().Be(saved);
        await f.Refresh();
        await f.Apply(f.Service.CreateResetChoice(tupleOnly: false));
        f.Preferences.Value.Service.Should().Be(ProviderService.Local);
        f.Preferences.Value.For(desired).Should().Be(saved);
        f.Catalogue.Installation = LocalProviderInstallation.Unknown;
        await f.Refresh();
        await f.Apply(f.Service.CreateResetChoice(tupleOnly: false));
        f.Preferences.Value.Service.Should().Be(ProviderService.Unset);
    }

    [Theory]
    [InlineData("foreign")]
    [InlineData("lookalike")]
    [InlineData("revision")]
    [InlineData("session")]
    [InlineData("generation")]
    [InlineData("host")]
    [InlineData("origin")]
    [InlineData("saved")]
    [InlineData("held")]
    public async Task StalePreviewNeverWrites(string field)
    {
        await using var f = new ProviderProfileConfigurationFixture();
        await f.Refresh();
        var choice = f.Service.Choices[3];
        if (field is "foreign")
        {
            var other = f.CreateService();
            await other.RefreshAsync(RequestOrigin.LocalUi, () => f.Eligible, f.Token);
            choice = other.Choices[3];
        }
        if (field is "lookalike") { choice = new(choice.Value, choice.Revision, choice.Owner, choice.Session, choice.Origin, choice.RemainsAdmitted); }
        if (field is "revision") { await f.Refresh(); }
        if (field is "session") { f.Store.Authority = f.Store.Authority! with { SessionId = new(Guid.NewGuid()) }; }
        if (field is "generation") { f.Store.Authority = f.Store.Authority! with { Generation = new(2) }; }
        if (field is "host") { f.Eligible = false; }
        if (field is "saved") { f.Preferences.Value = new(ProviderService.Copilot, []); }
        if (field is "held") { f.Service.HoldUnavailable(); }
        await FluentActions.Awaiting(() => f.Apply(choice, field is "origin" ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi))
            .Should().ThrowAsync<InvalidOperationException>();
        f.Preferences.Writes.Should().Be(0);
        f.Service.Choices.Should().BeEmpty();
    }

    [Theory]
    [InlineData("account")]
    [InlineData("revision")]
    [InlineData("model")]
    [InlineData("reasoning")]
    [InlineData("context")]
    [InlineData("expired")]
    [InlineData("unavailable")]
    public async Task CatalogueDriftPreservesDesiredTupleButClosesEffectiveStateAndSave(string field)
    {
        await using var f = new ProviderProfileConfigurationFixture();
        f.Catalogue.Status = ProviderCatalogueStatus.Current;
        await f.Refresh();
        var choice = f.TupleChoice();
        f.Preferences.Value = choice.Value;
        await f.Refresh();
        var next = f.TupleChoice();
        if (field is "account") { f.Catalogue.Account = "changed-account"; }
        if (field is "revision") { f.Catalogue.Revision = 2; }
        if (field is "model") { f.Catalogue.Model = "retired-replacement"; }
        if (field is "reasoning") { f.Catalogue.Reasoning = "different-effort"; }
        if (field is "context") { f.Catalogue.Context = "different-window"; }
        if (field is "expired") { f.Time.Now = f.Catalogue.Expiry; }
        if (field is "unavailable") { f.Catalogue.Status = ProviderCatalogueStatus.Unavailable; }
        await FluentActions.Awaiting(() => f.Apply(next)).Should().ThrowAsync<InvalidOperationException>();
        await f.Refresh();
        var saved = choice.Value.For(ProviderService.Local);
        f.Service.Get().Desired!.For(ProviderService.Local).Should().Be(saved);
        // A revision change alone is unrelated catalogue churn: the reviewed snapshot is stale but the model-bound choice resolves.
        f.Service.Get().Effective.Should().Be(field is "revision" ? saved : null);
        f.Preferences.Writes.Should().Be(0);
    }

    [Theory]
    [InlineData("model")]
    [InlineData("reasoning")]
    [InlineData("context")]
    [InlineData("held")]
    [InlineData("host")]
    public async Task DraftRequiresExactImmutableCatalogueReferences(string field)
    {
        await using var f = new ProviderProfileConfigurationFixture();
        f.Catalogue.Status = ProviderCatalogueStatus.Current;
        await f.Refresh();
        var model = f.Service.Models.Single();
        var reasoning = model.Reasoning[0];
        var context = model.Context[0];
        if (field is "model") { model = new(model.Id, model.Label, model.Selection, model.Reasoning, model.Context, model.Binding); }
        if (field is "reasoning") { reasoning = reasoning with { }; }
        if (field is "context") { context = context with { }; }
        if (field is "held") { f.Service.HoldUnavailable(); }
        if (field is "host") { f.Eligible = false; }
        FluentActions.Invoking(() => f.Service.CreateTupleChoice(model, reasoning, context)).Should().Throw<InvalidOperationException>();
        f.Preferences.Writes.Should().Be(0);
    }

    [Theory]
    [InlineData("load")]
    [InlineData("save")]
    [InlineData("access")]
    [InlineData("readback")]
    [InlineData("requested-audit")]
    [InlineData("terminal-audit")]
    [InlineData("receipt")]
    [InlineData("confirm")]
    [InlineData("confirmed-readback")]
    [InlineData("confirmed-host")]
    [InlineData("confirmed-revision")]
    [InlineData("completion-account")]
    public async Task WriteAuditReceiptReadbackAndConfirmationFailuresCannotActivate(string field)
    {
        await using var f = new ProviderProfileConfigurationFixture();
        f.Catalogue.Status = ProviderCatalogueStatus.Current;
        await f.Refresh();
        var choice = f.TupleChoice();
        if (field is "load") { f.Preferences.LoadFailure = new InvalidDataException(); }
        if (field is "save") { f.Preferences.SaveFailure = new IOException(); }
        if (field is "access") { f.Preferences.SaveFailure = new UnauthorizedAccessException(); }
        if (field is "readback") { f.Preferences.AfterWrite = () => f.Preferences.Value = new(ProviderService.Unset, []); }
        if (field is "receipt") { f.Store.FailTerminal = true; }
        if (field is "confirm") { f.Preferences.ConfirmFailure = new IOException(); }
        f.Preferences.AfterConfirm = () =>
        {
            if (field is "confirmed-readback") { f.Preferences.Value = new(ProviderService.Unset, []); }
            if (field is "confirmed-host") { f.Eligible = false; }
            if (field is "confirmed-revision") { f.Service.HoldUnavailable(); }
        };
        f.Audit.BeforeWrite = audit =>
        {
            if (field is "requested-audit" && audit.Outcome == SecurityAuditOutcome.Requested
                || field is "terminal-audit" && audit.Outcome == SecurityAuditOutcome.Succeeded) { throw new IOException(); }
        };
        f.Store.BeforeCommit = task =>
        {
            if (task.State == HostTaskState.Succeeded && field is "completion-account") { f.Catalogue.Account = "other"; }
        };
        await FluentActions.Awaiting(() => f.Apply(choice)).Should().ThrowAsync<Exception>();
        f.Service.Get().ConfigurationAvailable.Should().BeFalse();
        f.Service.Get().Effective.Should().BeNull();
        if (field is not ("load" or "requested-audit")) { f.Preferences.Pending.Should().BeTrue(); }
    }

    [Theory]
    [InlineData(CallState.Active)]
    [InlineData(CallState.Unknown)]
    public async Task ProtectedAndUnknownVoiceWritesAreDeniedWithoutAuthenticationOrSave(CallState state)
    {
        await using var f = new ProviderProfileConfigurationFixture();
        f.Call.State = state;
        await f.Refresh(RequestOrigin.ActivatedVoice);
        var choice = f.Service.Choices[3];
        (await f.Apply(choice, RequestOrigin.ActivatedVoice, initiator: SecurityAuditInitiator.VoiceCommand)).Should().BeFalse();
        f.Preferences.Writes.Should().Be(0);
        f.Audit.Events.Last().Outcome.Should().Be(SecurityAuditOutcome.Denied);
    }

    [Theory]
    [InlineData(SecurityAuditInitiator.System)]
    [InlineData(SecurityAuditInitiator.VoiceCommand)]
    public async Task ForgedInitiatorCannotWrite(SecurityAuditInitiator initiator)
    {
        await using var f = new ProviderProfileConfigurationFixture();
        await f.Refresh();
        await FluentActions.Awaiting(() => f.Apply(f.Service.Choices[1], initiator: initiator)).Should().ThrowAsync<InvalidOperationException>();
        f.Preferences.Writes.Should().Be(0);
    }

    [Fact]
    public async Task ModelAndExpiredHostCallbacksCannotRelabelSettingsAsOriginalUserInput()
    {
        await using var f = new ProviderProfileConfigurationFixture();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem), HostActivityLayer.Application, HostOperation.Request);
        await FluentActions.Awaiting(() => f.Refresh()).Should().ThrowAsync<InvalidOperationException>();
        f.Catalogue.Calls.Should().Be(0);
        f.Preferences.Writes.Should().Be(0);
    }

    [Fact]
    public async Task CancellationAndObservationRevocationNeverPublishOrWrite()
    {
        await using var f = new ProviderProfileConfigurationFixture();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await FluentActions.Awaiting(() => f.Service.RefreshAsync(RequestOrigin.LocalUi, () => true, cancelled.Token)).Should().ThrowAsync<OperationCanceledException>();
        f.Catalogue.AfterObservation = () => f.Eligible = false;
        await FluentActions.Awaiting(() => f.Refresh()).Should().ThrowAsync<InvalidOperationException>();
        f.Preferences.Writes.Should().Be(0);
    }

    [Fact]
    public async Task AuthenticationRequiredIsExplicitAndExpiredCatalogueHasNoChoices()
    {
        await using var f = new ProviderProfileConfigurationFixture();
        f.Preferences.Value = new(ProviderService.Claude, []);
        f.Catalogue.Status = ProviderCatalogueStatus.AuthenticationRequired;
        await f.Refresh();
        f.Service.Get().Status.Should().Contain("Sign in to the selected service under Settings, Models.")
            .And.Contain("Sign-in does not approve a request");
        f.Service.Models.Should().BeEmpty();
        f.Catalogue.Status = ProviderCatalogueStatus.Current;
        await f.Refresh();
        f.Time.Now = f.Catalogue.Expiry;
        f.Service.Models.Should().BeEmpty();
    }

    [Fact]
    public async Task ReentrantOperationAndCompletionDriftFailClosed()
    {
        await using var f = new ProviderProfileConfigurationFixture();
        Task? reentrant = null;
        f.Service.Changed += (_, _) => { reentrant ??= f.Refresh(); };
        await f.Refresh();
        await reentrant!.Invoking(async operation => await operation).Should().ThrowAsync<InvalidOperationException>();
        f.Store.BeforeCommit = task => { if (task.State == HostTaskState.Succeeded) { f.Preferences.Value = new(ProviderService.Copilot, []); } };
        await FluentActions.Awaiting(() => f.Refresh()).Should().ThrowAsync<InvalidOperationException>();
        f.Service.Get().ConfigurationAvailable.Should().BeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CompletedReceiptRevocationOrCancellationRetainsUnconfirmedFence(bool cancel)
    {
        await using var f = new ProviderProfileConfigurationFixture();
        await f.Refresh();
        using var cancellation = new CancellationTokenSource();
        f.Store.BeforeCommit = task =>
        {
            if (task.State != HostTaskState.Succeeded) { return; }
            if (cancel) { cancellation.Cancel(); }
            else { f.Eligible = false; }
        };
        await FluentActions.Awaiting(() => f.Apply(f.Service.Choices[3], token: cancellation.Token)).Should().ThrowAsync<InvalidOperationException>();
        f.Preferences.Pending.Should().BeTrue();
    }

    [Fact]
    public async Task CommittingDiscoveryRejectsDraftCreationAndConcurrentTurnResolution()
    {
        await using var f = new ProviderProfileConfigurationFixture();
        await f.Refresh();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Catalogue.BeforeObservation = () => release.Task;
        var refresh = f.Refresh();
        FluentActions.Invoking(() => f.Service.CreateResetChoice(tupleOnly: false)).Should().Throw<InvalidOperationException>();
        f.Catalogue.BeforeObservation = null;
        await FluentActions.Awaiting(() => f.Service.ResolveTurnAsync(static () => true, SessionProviderOverrides.Inherit, f.Token)).Should().ThrowAsync<InvalidOperationException>();
        release.SetResult();
        await refresh;
    }

    [Theory]
    [InlineData("initial")]
    [InlineData("observation")]
    [InlineData("cancel")]
    public async Task TurnObservationRequiresCurrentHostFenceBeforeAndAfterAsynchronousBoundary(string stage)
    {
        await using var f = new ProviderProfileConfigurationFixture();
        using var cancellation = new CancellationTokenSource();
        var calls = 0;
        bool Eligible()
        {
            calls++;
            if (stage is "cancel" && calls == 2) { cancellation.Cancel(); }
            return stage is not "initial" && (stage is not "observation" || calls != 2);
        }
        await FluentActions.Awaiting(() => f.Service.ResolveTurnAsync(Eligible, SessionProviderOverrides.Inherit, cancellation.Token)).Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task InstallationLossClosesSavedLocalTupleAndMakesResetPreviewStaleWithoutFallback()
    {
        await using var f = new ProviderProfileConfigurationFixture();
        f.Catalogue.Status = ProviderCatalogueStatus.Current;
        await f.Refresh();
        var tuple = f.TupleChoice();
        f.Catalogue.Installation = LocalProviderInstallation.Unknown;
        await FluentActions.Awaiting(() => f.Apply(tuple)).Should().ThrowAsync<InvalidOperationException>();
        await f.Refresh();
        f.Catalogue.Installation = LocalProviderInstallation.Installed;
        await FluentActions.Awaiting(() => f.Apply(f.Service.CreateResetChoice(tupleOnly: false))).Should().ThrowAsync<InvalidOperationException>();
        f.Preferences.Value = tuple.Value;
        f.Catalogue.Installation = LocalProviderInstallation.Missing;
        await f.Refresh();
        f.Service.Get().Effective.Should().BeNull();
        f.Service.Models.Should().BeEmpty();
        f.Service.Get().Desired!.Service.Should().Be(ProviderService.Local);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ResetOnlyTheExplicitDraftServiceRetainsOtherTuplesAndRejectsForeignPreview(bool foreign)
    {
        await using var f = new ProviderProfileConfigurationFixture();
        await f.Refresh();
        var choice = f.Service.Choices.Single(item => item.Service == ProviderService.Claude);
        if (foreign)
        {
            var other = f.CreateService();
            await other.RefreshAsync(RequestOrigin.LocalUi, () => f.Eligible, f.Token);
            choice = other.Choices[2];
            FluentActions.Invoking(() => f.Service.CreateResetChoice(tupleOnly: true, choice)).Should().Throw<InvalidOperationException>();
        }
        else
        {
            var reset = f.Service.CreateResetChoice(tupleOnly: true, choice);
            reset.Value.Service.Should().Be(ProviderService.Local);
            await f.Apply(reset);
        }
    }

    [Fact]
    public async Task DraftCatalogueDoesNotAuthorizeForeignUnsetExpiredOrRevokedChoice()
    {
        await using var f = new ProviderProfileConfigurationFixture();
        f.Service.CatalogueFor(new(new(ProviderService.Local, []), 1, Guid.NewGuid(),
            new(new(Guid.NewGuid()), new(1), true), RequestOrigin.LocalUi, static () => true)).Should().BeNull();
        f.Catalogue.Status = ProviderCatalogueStatus.Current;
        await f.Refresh();
        var local = f.Service.Choices[1];
        f.Service.ModelsFor(local).Should().ContainSingle();
        f.Service.ModelsFor(f.Service.Choices[0]).Should().BeEmpty();
        var other = f.CreateService();
        await other.RefreshAsync(RequestOrigin.LocalUi, () => f.Eligible, f.Token);
        f.Service.ModelsFor(other.Choices[1]).Should().BeEmpty();
        f.Catalogue.Installation = LocalProviderInstallation.Unknown;
        await f.Refresh();
        f.Service.ModelsFor(f.Service.Choices[1]).Should().BeEmpty();
        f.Time.Now = f.Catalogue.Expiry;
        f.Service.ModelsFor(f.Service.Choices[3]).Should().BeEmpty();
        f.Eligible = false;
        f.Service.CatalogueFor(f.Service.Choices[1]).Should().BeNull();
    }

    [Fact]
    public async Task BoundedIssuedDraftsRequireExplicitRefreshWithoutEviction()
    {
        await using var f = new ProviderProfileConfigurationFixture();
        await f.Refresh();
        var original = f.Service.Choices[3];
        for (var index = f.Service.Choices.Count; index < 64; index++) { f.Service.CreateResetChoice(tupleOnly: false); }
        FluentActions.Invoking(() => f.Service.CreateResetChoice(tupleOnly: false)).Should().Throw<InvalidOperationException>();
        (await f.Apply(original)).Should().BeTrue();
        f.Preferences.Value!.Service.Should().Be(ProviderService.Claude);
    }

    [Theory]
    [InlineData("revision", true)]
    [InlineData("account", false)]
    [InlineData("binding", false)]
    [InlineData("expiry", false)]
    [InlineData("private", false)]
    public async Task NativeDefaultPickBindsServiceAndModelOnceAndRevalidatesWithoutTreatingMetadataChurnAsPreferenceDrift(
        string change, bool accepted)
    {
        await using var f = new ProviderProfileConfigurationFixture();
        f.Catalogue.Status = ProviderCatalogueStatus.Current;
        var snapshot = await f.Service.RefreshAsync(RequestOrigin.LocalUi, () => f.Eligible, f.Token);
        var model = snapshot.Models(ProviderService.Copilot).Single();
        var picked = f.Service.CreateDefaultChoice(snapshot, ProviderService.Copilot, model, model.Reasoning[0], model.Context[0]);
        if (change is "revision") { f.Catalogue.Revision++; }
        if (change is "account") { f.Catalogue.Account = "another-account"; }
        if (change is "binding") { f.Catalogue.BindingVariant = "changed"; }
        if (change is "expiry") { f.Time.Now = f.Catalogue.Expiry; }
        if (change is "private") { f.Eligible = false; }

        if (accepted)
        {
            (await f.Apply(picked)).Should().BeTrue();
            f.Preferences.Value!.Service.Should().Be(ProviderService.Copilot);
            f.Preferences.Value.For(ProviderService.Copilot)!.ModelBinding.Should().Be(model.Binding);
        }
        else { await FluentActions.Awaiting(() => f.Apply(picked)).Should().ThrowAsync<InvalidOperationException>(); }
        f.Preferences.Writes.Should().Be(accepted ? 1 : 0);
    }
}

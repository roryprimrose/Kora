using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Kora.Core.Auditing;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Windows.Credentials;
using Kora.Windows.Dependencies;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests.Dependencies;

[Collection("Host tracing")]
public sealed class ClaudeAccountBrokerTests : IDisposable
{
    private readonly ActivityListener listener = new()
    {
        ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
        Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
    };
    public ClaudeAccountBrokerTests() => ActivitySource.AddActivityListener(listener);
    public void Dispose() => listener.Dispose();
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Owned_metadata_refresh_preserves_captured_account_and_does_not_renew_its_lease()
    {
        var clock = new CopilotAccountBrokerTests.FixedTime { Now = DateTimeOffset.UnixEpoch };
        var f = new Fixture { Time = clock };
        await using var broker = f.Create();
        using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request))
        { await broker.SignInAsync(Fixture.Credential, static () => true, Token); }
        var before = broker.ReadCurrent()!;
        var profile = f.Profile(before);
        var captured = (await broker.ResolveAsync(profile, Token))!;
        var expiry = captured.LeaseExpiresAt;
        clock.Now += TimeSpan.FromMinutes(15);
        f.ModelsJson = Fixture.Page([Fixture.Model().Replace("Exact test model", "Renamed model", StringComparison.Ordinal)]);
        using var refresh = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem), HostActivityLayer.Windows, HostOperation.Runtime);
        await broker.RefreshCatalogueFromOwnedHostAsync(static () => true, Token);
        (await broker.CurrentAsync(captured, Token)).Should().BeTrue();
        (await broker.ResolveAsync(profile, Token)).Should().BeSameAs(captured);
        broker.IsLeaseCurrent(profile).Should().BeTrue();
        (await broker.ResolveAsync(f.Profile(before), Token)).Should().BeNull("a new legacy tuple is not upgraded by metadata refresh");
        captured.Revocation.IsCancellationRequested.Should().BeFalse();
        captured.LeaseExpiresAt.Should().Be(expiry);
        captured.CaptureMetadata().Catalogue.Models.Single().Label.Should().Be("Renamed model");
        clock.Now = expiry.AddSeconds(-30);
        (await broker.RenewAsync(captured, Token)).Should().BeTrue();
        broker.Revoke();
        (await broker.CurrentAsync(captured, Token)).Should().BeFalse();
        captured.Revocation.IsCancellationRequested.Should().BeTrue();
    }

    [Theory]
    [InlineData("voice")]
    [InlineData("privacy")]
    public async Task Sign_in_requires_private_original_native_input_and_otherwise_sends_and_saves_nothing(string fault)
    {
        var f = new Fixture();
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(fault is "voice" ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi),
            HostActivityLayer.Windows, HostOperation.Request);
        await Assert.ThrowsAsync<InvalidOperationException>(() => broker.SignInAsync(Fixture.Credential, () => fault is not "privacy", Token));
        f.Requests.Should().BeEmpty();
        f.Saved.Should().BeNull();
        broker.ReadStatus().State.Should().Be(ProviderSignInState.SignedOut);
        (await broker.ObserveAsync(Token)).Status.Should().Be(ProviderCatalogueStatus.AuthenticationRequired);
        broker.IsQuiescent.Should().BeTrue();
    }

    [Fact]
    public async Task Unavailable_credential_manager_is_reported_without_network_or_a_default_state()
    {
        var f = new Fixture { StoreUnavailable = true };
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request);
        broker.ReadStatus().State.Should().Be(ProviderSignInState.Unavailable);
        var catalogue = await broker.ObserveAsync(Token);
        catalogue.Status.Should().Be(ProviderCatalogueStatus.Unavailable);
        catalogue.Models.Should().BeEmpty();
        f.Requests.Should().BeEmpty();
        await Assert.ThrowsAsync<IOException>(() => broker.SignInAsync(Fixture.Credential, () => true, Token));
        (await broker.ObserveAsync(Token)).Models.Should().BeEmpty("a key that could not be saved is not published");
        f.Audits.Where(item => string.Equals(item.ActionId, "model.claude.sign-in", StringComparison.Ordinal)).Select(item => item.Outcome)
            .Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Unknown);
    }

    [Fact]
    public async Task Sign_in_verifies_with_models_only_then_saves_and_publishes_a_stable_account()
    {
        var f = new Fixture();
        await using var broker = f.Create();
        var changes = 0;
        broker.StatusChanged += (_, _) => changes++;
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request);
        await broker.SignInAsync("  " + Fixture.Credential + "  ", () => true, Token);
        f.Saved!.Secret.Should().Be(Fixture.Credential);
        f.Saved.ToString().Should().NotContain(Fixture.Credential);
        broker.ReadStatus().Should().Be(new ProviderSignInStatus(ProviderSignInState.SignedIn, "Signed in with an API key."));
        changes.Should().BeGreaterThan(0);
        var catalogue = await broker.ObserveAsync(Token);
        catalogue.Service.Should().Be(ProviderService.Claude);
        catalogue.Account.Should().Be(Fixture.Account);
        catalogue.ValidUntil.Should().Be(catalogue.ObservedAt + TimeSpan.FromHours(1));
        catalogue.Models.Should().ContainSingle();
        catalogue.Models[0].Reasoning.Single().Id.Value.Should().Be("disabled");
        f.Requests.Should().ContainSingle().Which.Method.Should().Be("GET");
        f.SeenCredential.Should().Be(Fixture.Credential);
        f.SeenWorkspaceHeader.Should().BeFalse("an API key already belongs to one workspace");
        (await broker.IsProfileCurrentAsync(f.Profile(catalogue), Token)).Should().BeTrue();
        f.Audits.Select(item => (item.ActionId, item.Outcome)).Should().Equal(
            ("model.claude.sign-in", SecurityAuditOutcome.Requested), ("model.claude.sign-in", SecurityAuditOutcome.Succeeded));
        JsonSerializer.Serialize(f.Audits).Should().NotContain(Fixture.Credential);
    }

    [Fact]
    public async Task Saved_key_is_used_automatically_after_restart_and_saved_choices_keep_resolving()
    {
        var f = new Fixture();
        ProviderCapabilityCatalogue before;
        await using (var first = f.Create())
        {
            using var setup = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request);
            await first.SignInAsync(Fixture.Credential, () => true, Token);
            before = await first.ObserveAsync(Token);
        }
        f.Audits.Clear();
        await using var restarted = f.Create();
        (await restarted.ObserveAsync(Token)).Models.Should().BeEmpty("passive observation never uses the key");
        f.Requests.Should().ContainSingle();
        restarted.ReadStatus().Should().Be(new ProviderSignInStatus(ProviderSignInState.SignedIn, "Signed in with a saved API key."));
        using var turn = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice), HostActivityLayer.Windows, HostOperation.Request);
        (await restarted.IsProfileCurrentAsync(f.Profile(before), Token)).Should().BeTrue();
        var after = await restarted.ObserveAsync(Token);
        after.Account.Should().Be(before.Account);
        after.Revision.Should().Be(before.Revision);
        after.Models[0].Selection.Should().Be(before.Models[0].Selection);
        f.Requests.Should().HaveCount(2);
        f.Audits.Select(item => (item.ActionId, item.Initiator, item.Outcome)).Should().Equal(
            ("model.claude.credential-use", SecurityAuditInitiator.System, SecurityAuditOutcome.Requested),
            ("model.claude.credential-use", SecurityAuditInitiator.System, SecurityAuditOutcome.Succeeded));
    }

    [Theory]
    [InlineData("added", true)]
    [InlineData("relabelled", true)]
    [InlineData("output-limit", false)]
    public async Task Saved_model_bound_choice_survives_unrelated_changes_but_not_changes_to_the_chosen_model(string change, bool available)
    {
        var f = new Fixture();
        await using var broker = f.Create();
        using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request))
        { await broker.SignInAsync(Fixture.Credential, () => true, Token); }
        var before = await broker.ObserveAsync(Token);
        var saved = ProviderProfileRules.Bind(f.Profile(before), before, f.Time.GetUtcNow())!;
        f.ModelsJson = change switch
        {
            "added" => Fixture.Page([Fixture.Model(), Fixture.Model("model-2")]),
            "relabelled" => Fixture.Page([Fixture.Model().Replace("Exact test model", "Renamed model", StringComparison.Ordinal)]),
            _ => Fixture.Page([Fixture.Model().Replace("\"max_tokens\":4096", "\"max_tokens\":2048", StringComparison.Ordinal)]),
        };
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice), HostActivityLayer.Windows, HostOperation.Request);

        await broker.RefreshAsync(() => true, Token);

        var after = await broker.ObserveAsync(Token);
        var now = f.Time.GetUtcNow();
        after.Revision.Should().NotBe(before.Revision);
        (after.Models[0].Binding == before.Models[0].Binding).Should().Be(available);
        (ProviderProfileRules.Resolve(saved, after, now) is not null).Should().Be(available);
        ProviderProfileRules.Resolve(f.Profile(before), after, now).Should().BeNull("a schema-1 choice keeps the whole-revision rule");
        if (available) { (await broker.IsProfileCurrentAsync(ProviderProfileRules.Capture(saved, after, now)!, Token)).Should().BeTrue(); }
    }

    [Fact]
    public async Task Refresh_keeps_the_revision_for_unchanged_models_and_changes_it_when_the_catalogue_changes()
    {
        var f = new Fixture();
        await using var broker = f.Create();
        using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request))
        { await broker.SignInAsync(Fixture.Credential, () => true, Token); }
        var before = await broker.ObserveAsync(Token);
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice), HostActivityLayer.Windows, HostOperation.Request);
        await broker.RefreshAsync(() => true, Token);
        (await broker.ObserveAsync(Token)).Revision.Should().Be(before.Revision);
        f.ModelsJson = Fixture.Page([Fixture.Model("model-2")]);
        await broker.RefreshAsync(() => true, Token);
        var after = await broker.ObserveAsync(Token);
        after.Models.Should().ContainSingle().Which.Id.Value.Should().Be("model-2");
        after.Account.Should().Be(before.Account);
        after.Revision.Should().NotBe(before.Revision);
        f.Requests.Should().HaveCount(3).And.OnlyContain(request => string.Equals(request.Method, "GET", StringComparison.Ordinal));
        f.Audits.Where(item => string.Equals(item.ActionId, "model.claude.catalogue-refresh", StringComparison.Ordinal))
            .Select(item => (item.Initiator, item.Outcome)).Should().Equal(
                (SecurityAuditInitiator.VoiceCommand, SecurityAuditOutcome.Requested), (SecurityAuditInitiator.VoiceCommand, SecurityAuditOutcome.Succeeded),
                (SecurityAuditInitiator.VoiceCommand, SecurityAuditOutcome.Requested), (SecurityAuditInitiator.VoiceCommand, SecurityAuditOutcome.Succeeded));
        (await broker.IsProfileCurrentAsync(f.Profile(before), Token)).Should().BeFalse();
    }

    [Fact]
    public async Task Refresh_without_a_saved_sign_in_does_not_authenticate_and_failed_refresh_does_not_reuse_old_models()
    {
        var f = new Fixture();
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request);
        await broker.RefreshAsync(() => true, Token);
        f.Requests.Should().BeEmpty();
        await broker.SignInAsync(Fixture.Credential, () => true, Token);
        f.ModelsJson = """{"data":[],"has_more":false}""";
        await Assert.ThrowsAsync<InvalidDataException>(() => broker.RefreshAsync(() => true, Token));
        f.Saved.Should().NotBeNull("an incomplete catalogue is not a credential rejection");
        broker.IsQuiescent.Should().BeTrue();
    }

    [Fact]
    public async Task Rejected_key_at_sign_in_is_reported_and_never_saved()
    {
        var f = new Fixture { Respond = _ => new HttpResponseMessage(HttpStatusCode.Unauthorized) { Content = new StringContent("{}") } };
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request);
        await Assert.ThrowsAsync<ProviderSignInRejectedException>(() => broker.SignInAsync(Fixture.Credential, () => true, Token));
        f.Saved.Should().BeNull();
        f.Writes.Should().Be(0);
        broker.ReadStatus().State.Should().Be(ProviderSignInState.SignedOut);
        f.Audits.Select(item => (item.ActionId, item.Outcome)).Should().Equal(
            ("model.claude.sign-in", SecurityAuditOutcome.Requested), ("model.claude.sign-in", SecurityAuditOutcome.Denied));
    }

    [Fact]
    public async Task Rejected_saved_key_is_removed_and_requires_sign_in_again_without_fallback()
    {
        var f = new Fixture { Saved = new(Fixture.Credential) };
        f.Respond = _ => new HttpResponseMessage(HttpStatusCode.Unauthorized) { Content = new StringContent("{}") };
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request);
        var catalogue = await broker.ObserveAsync(Token);
        catalogue.Status.Should().Be(ProviderCatalogueStatus.AuthenticationRequired);
        catalogue.Models.Should().BeEmpty();
        f.Saved.Should().BeNull();
        broker.ReadStatus().Should().Be(new ProviderSignInStatus(ProviderSignInState.SignInAgain,
            "Anthropic rejected the saved API key. Sign in again with a current key."));
        f.Audits.Select(item => (item.ActionId, item.Outcome)).Should().Equal(
            ("model.claude.credential-use", SecurityAuditOutcome.Requested), ("model.claude.credential-use", SecurityAuditOutcome.Denied),
            ("model.claude.credential-rejected", SecurityAuditOutcome.Requested), ("model.claude.credential-rejected", SecurityAuditOutcome.Succeeded));
        f.Requests.Should().ContainSingle();
        f.Respond = null;
        await broker.SignInAsync(Fixture.Credential, () => true, Token);
        broker.ReadStatus().State.Should().Be(ProviderSignInState.SignedIn);
    }

    [Fact]
    public async Task Transient_failure_keeps_the_saved_key_and_pauses_automatic_use_briefly()
    {
        var clock = new WindowsOllamaRuntimeResolverTests.Clock();
        var f = new Fixture { Time = clock, Saved = new(Fixture.Credential) };
        f.Respond = _ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Content = new StringContent("{}") };
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request);
        (await broker.ObserveAsync(Token)).Status.Should().Be(ProviderCatalogueStatus.Unavailable);
        f.Saved.Should().NotBeNull();
        broker.ReadStatus().Message.Should().Contain("couldn't reach Anthropic");
        (await broker.ObserveAsync(Token)).Models.Should().BeEmpty();
        f.Requests.Should().ContainSingle("automatic use pauses after a transient failure");
        clock.Now += TimeSpan.FromMinutes(1);
        f.Respond = null;
        (await broker.ObserveAsync(Token)).Status.Should().Be(ProviderCatalogueStatus.Current);
        f.Requests.Should().HaveCount(2);
        broker.ReadStatus().Message.Should().Be("Signed in with an API key.");
    }

    [Fact]
    public async Task Malformed_saved_sign_in_requires_sign_in_again_without_network()
    {
        var f = new Fixture { Malformed = true };
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request);
        broker.ReadStatus().State.Should().Be(ProviderSignInState.SignInAgain);
        (await broker.ObserveAsync(Token)).Status.Should().Be(ProviderCatalogueStatus.AuthenticationRequired);
        f.Requests.Should().BeEmpty();
    }

    [Theory]
    [InlineData(RequestOrigin.LocalUi)]
    [InlineData(RequestOrigin.ActivatedVoice)]
    public async Task Sign_out_is_native_only_deletes_the_saved_key_and_closes_live_use(RequestOrigin origin)
    {
        var f = new Fixture();
        await using var broker = f.Create();
        ProviderProfileTuple profile;
        using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request))
        {
            await broker.SignInAsync(Fixture.Credential, () => true, Token);
            profile = f.Profile(await broker.ObserveAsync(Token));
        }
        f.Audits.Clear();
        using var root = HostActivity.BeginRoot(HostRequest.Create(origin), HostActivityLayer.Windows, HostOperation.Request);
        if (origin == RequestOrigin.ActivatedVoice)
        {
            broker.Invoking(value => value.SignOut()).Should().Throw<InvalidOperationException>();
            f.Saved.Should().NotBeNull();
            broker.IsLeaseCurrent(profile).Should().BeTrue();
            f.Audits.Should().BeEmpty();
            return;
        }
        broker.SignOut();
        f.Saved.Should().BeNull();
        broker.IsLeaseCurrent(profile).Should().BeFalse();
        broker.ReadStatus().State.Should().Be(ProviderSignInState.SignedOut);
        (await broker.IsProfileCurrentAsync(profile, Token)).Should().BeFalse();
        f.Requests.Should().ContainSingle("sign-out makes no network request");
        f.Audits.Select(item => (item.ActionId, item.Outcome)).Should().Equal(
            ("model.claude.sign-out", SecurityAuditOutcome.Requested), ("model.claude.sign-out", SecurityAuditOutcome.Succeeded));
    }

    [Theory]
    [InlineData("duplicate")]
    [InlineData("null-limit")]
    [InlineData("unknown-lifecycle")]
    [InlineData("duplicate-retired")]
    [InlineData("only-retired")]
    [InlineData("malformed-date")]
    [InlineData("numeric-date")]
    [InlineData("date-only")]
    [InlineData("unzoned-date")]
    [InlineData("impossible-date")]
    [InlineData("thinking")]
    [InlineData("unknown-effort")]
    [InlineData("partial-page")]
    [InlineData("overflow")]
    [InlineData("duplicate-json")]
    [InlineData("missing-cursor")]
    [InlineData("empty-more-page")]
    public async Task Incomplete_unknown_and_oversized_catalogues_never_publish_partial_models_or_save_the_key(string fault)
    {
        var f = new Fixture();
        var model = Fixture.Model();
        f.ModelsJson = fault switch
        {
            "duplicate" => Fixture.Page([model, model]),
            "null-limit" => Fixture.Page([model.Replace("\"max_input_tokens\":8192", "\"max_input_tokens\":null", StringComparison.Ordinal)]),
            "unknown-lifecycle" => Fixture.Page([model.Replace("\"active\"", "\"sunset\"", StringComparison.Ordinal)]),
            "duplicate-retired" => Fixture.Page([model, Fixture.Model(lifecycle: "retired")]),
            "only-retired" => Fixture.Page([Fixture.Model(lifecycle: "retired")]),
            "malformed-date" => Fixture.Page([model, Fixture.Model("old", "deprecated", "\"not-a-date\"")]),
            "numeric-date" => Fixture.Page([model, Fixture.Model("old", "deprecated", "1767225600")]),
            "date-only" => Fixture.Page([model, Fixture.Model("old", "deprecated", "\"2027-01-05\"")]),
            "unzoned-date" => Fixture.Page([model, Fixture.Model("old", "deprecated", "\"2027-01-05T00:00:00\"")]),
            "impossible-date" => Fixture.Page([model, Fixture.Model("old", "deprecated", "\"2027-02-30T00:00:00Z\"")]),
            "thinking" => Fixture.Page([model.Replace("\"disabled\":{\"supported\":true}", "\"disabled\":{\"supported\":false}", StringComparison.Ordinal)]),
            "unknown-effort" => Fixture.Page([model.Replace("\"supported\":false", "\"supported\":true,\"future\":{\"supported\":true}", StringComparison.Ordinal)]),
            "partial-page" => Fixture.Page([model], more: true, last: "foreign"),
            "overflow" => Fixture.Page(Enumerable.Range(0, 65).Select(index => Fixture.Model("model-" + index))),
            "duplicate-json" => "{\"data\":[],\"data\":[],\"has_more\":false}",
            "missing-cursor" => "{\"data\":[" + model + "],\"has_more\":true}",
            "empty-more-page" => Fixture.Page([], more: true, last: "missing"),
            _ => throw new InvalidOperationException(),
        };
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request);
        await Assert.ThrowsAnyAsync<Exception>(() => broker.SignInAsync(Fixture.Credential, () => true, Token));
        (await broker.ObserveAsync(Token)).Models.Should().BeEmpty();
        f.Saved.Should().BeNull();
        broker.IsQuiescent.Should().BeTrue();
    }

    [Fact]
    public async Task Pagination_is_complete_and_uses_only_exact_readonly_cursor_requests()
    {
        var f = new Fixture();
        f.Respond = request => Fixture.Json(request.RequestUri!.Query.Contains("after_id=", StringComparison.Ordinal)
            ? Fixture.Page([Fixture.Model("model-2")])
            : Fixture.Page([Fixture.Model("model-1")], true, "model-1"));
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request);
        await broker.SignInAsync(Fixture.Credential, () => true, Token);
        (await broker.ObserveAsync(Token)).Models.Select(model => model.Id.Value).Should().Equal("model-1", "model-2");
        f.Requests.Count.Should().Be(2);
        f.Requests.Should().OnlyContain(request => string.Equals(request.Method, "GET", StringComparison.Ordinal));
        Uri.UnescapeDataString(f.Requests[0].Uri).Should().Contain("limit=64").And.Contain("lifecycle[]=active")
            .And.Contain("lifecycle[]=deprecated").And.NotContain("retired");
        f.Requests[1].Uri.Should().Contain("after_id=model-1");
    }

    [Fact]
    public async Task Release_metadata_is_optional_and_does_not_reorder_the_provider_catalogue()
    {
        var f = new Fixture
        {
            ModelsJson = Fixture.Page([
                Fixture.Model("missing"),
                Fixture.Model("epoch", createdAt: "1970-01-01T00:00:00Z"),
                Fixture.Model("ambiguous", createdAt: "2026-08-01"),
                Fixture.Model("dated", createdAt: "2026-08-02T01:00:00+02:00"),
                Fixture.Model("retiring", "deprecated", createdAt: "2026-09-01T00:00:00Z"),
            ]),
        };
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request);

        await broker.SignInAsync(Fixture.Credential, () => true, Token);

        var models = (await broker.ObserveAsync(Token)).Models;
        models.Select(model => (model.Id.Value, model.ReleasedAt, model.IsDeprecated)).Should().Equal(
            ("missing", null, false), ("epoch", null, false), ("ambiguous", null, false),
            ("dated", new DateTimeOffset(2026, 8, 1, 23, 0, 0, TimeSpan.Zero), false),
            ("retiring", new DateTimeOffset(2026, 9, 1, 0, 0, 0, TimeSpan.Zero), true));
        f.Requests.Should().ContainSingle();
    }

    [Fact]
    public async Task Deprecated_models_are_listed_after_active_ones_with_a_retirement_notice_and_retired_models_are_excluded()
    {
        var f = new Fixture
        {
            ModelsJson = Fixture.Page([
                Fixture.Model("scheduled", "deprecated", "\"2027-01-05T00:00:00Z\""),
                Fixture.Model("current"),
                Fixture.Model("gone", "retired", "\"2026-01-05T00:00:00Z\""),
                Fixture.Model("unscheduled", "deprecated", "null"),
                Fixture.Model("omitted", "deprecated"),
                Fixture.Model("overdue", "deprecated", "\"2020-01-01T10:00:00.5+11:00\""),
            ]),
            // Lifecycle, not the date, is the retirement signal: every listed date is already past on this clock.
            Time = new CopilotAccountBrokerTests.FixedTime { Now = new(2027, 6, 1, 0, 0, 0, TimeSpan.Zero) },
        };
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request);

        await broker.SignInAsync(Fixture.Credential, () => true, Token);

        var catalogue = await broker.ObserveAsync(Token);
        catalogue.Models.Select(model => (model.Id.Value, model.Notice)).Should().Equal(
            ("current", null), ("scheduled", "Retiring 5 January 2027"), ("unscheduled", "Retiring"), ("omitted", "Retiring"),
            ("overdue", "Retiring 31 December 2019"));
        catalogue.Models.Should().OnlyContain(model => model.Notice == null
            || Encoding.UTF8.GetByteCount(model.Notice) <= ProviderProfileRules.MaximumNoticeBytes);
        f.Saved.Should().NotBeNull("a catalogue with deprecated models is complete");
        var profile = new ProviderProfileTuple(ProviderService.Claude, catalogue.Account!, catalogue.Revision, new("overdue"),
            catalogue.Models[^1].Reasoning[0].Id, catalogue.Models[^1].Context[0].Id);
        (await broker.IsProfileCurrentAsync(profile, Token)).Should().BeTrue("a deprecated model stays usable until it is retired");
    }

    [Fact]
    public async Task Pagination_across_lifecycles_keeps_active_models_first_and_the_combined_bound()
    {
        var f = new Fixture();
        f.Respond = request => Fixture.Json(request.RequestUri!.Query.Contains("after_id=", StringComparison.Ordinal)
            ? Fixture.Page([Fixture.Model("gone", "retired"), Fixture.Model("active-2")])
            : Fixture.Page([Fixture.Model("active-1"), Fixture.Model("deprecated-1", "deprecated", "null")], true, "deprecated-1"));
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request);

        await broker.SignInAsync(Fixture.Credential, () => true, Token);

        (await broker.ObserveAsync(Token)).Models.Select(model => model.Id.Value).Should().Equal("active-1", "active-2", "deprecated-1");
        Uri.UnescapeDataString(f.Requests[1].Uri).Should().Contain("after_id=deprecated-1").And.Contain("lifecycle[]=deprecated");
    }

    [Theory]
    [InlineData("deprecated", true)]
    [InlineData("retired", false)]
    public async Task Combined_bound_counts_listed_models_across_pages_and_never_truncates(string extra, bool rejected)
    {
        var f = new Fixture();
        var first = Enumerable.Range(0, 64).Select(index => Fixture.Model("model-" + index, index % 2 == 0 ? "active" : "deprecated", "null"));
        f.Respond = request => Fixture.Json(request.RequestUri!.Query.Contains("after_id=", StringComparison.Ordinal)
            ? Fixture.Page([Fixture.Model("extra", extra, "null")])
            : Fixture.Page(first, true, "model-63"));
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request);

        var setup = broker.SignInAsync(Fixture.Credential, () => true, Token);

        if (rejected)
        {
            await Assert.ThrowsAsync<InvalidDataException>(() => setup);
            (await broker.ObserveAsync(Token)).Models.Should().BeEmpty();
            f.Saved.Should().BeNull();
        }
        else
        {
            await setup;
            (await broker.ObserveAsync(Token)).Models.Should().HaveCount(64).And.NotContain(model => model.Id.Value == "extra");
        }
    }

    [Theory]
    [InlineData("deprecated")]
    [InlineData("retired")]
    [InlineData("unrelated-deprecated")]
    [InlineData("unrelated-retired")]
    public async Task Lifecycle_changes_keep_a_bound_choice_until_its_model_retires(string change)
    {
        var f = new Fixture { ModelsJson = Fixture.Page([Fixture.Model(), Fixture.Model("other")]) };
        await using var broker = f.Create();
        using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request))
        { await broker.SignInAsync(Fixture.Credential, () => true, Token); }
        var before = await broker.ObserveAsync(Token);
        var saved = ProviderProfileRules.Bind(f.Profile(before), before, f.Time.GetUtcNow())!;
        var retiring = "\"2027-01-05T00:00:00Z\"";
        f.ModelsJson = change switch
        {
            "deprecated" => Fixture.Page([Fixture.Model("other"), Fixture.Model(lifecycle: "deprecated", retiresAt: retiring)]),
            "retired" => Fixture.Page([Fixture.Model("other"), Fixture.Model(lifecycle: "retired", retiresAt: retiring)]),
            "unrelated-deprecated" => Fixture.Page([Fixture.Model(), Fixture.Model("other", "deprecated", retiring)]),
            _ => Fixture.Page([Fixture.Model(), Fixture.Model("other", "retired", retiring)]),
        };
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice), HostActivityLayer.Windows, HostOperation.Request);

        await broker.RefreshAsync(() => true, Token);

        var after = await broker.ObserveAsync(Token);
        var now = f.Time.GetUtcNow();
        var availability = ProviderProfileRules.Explain(ProviderService.Claude, saved, new ProviderCatalogueObservation(
            LocalProviderInstallation.Missing, [after, .. new[] { ProviderService.Local, ProviderService.Copilot, ProviderService.Codex }
                .Select(service => new ProviderCapabilityCatalogue(service, ProviderCatalogueStatus.Unavailable, null, new(1),
                    now.AddMinutes(-1), now.AddMinutes(1), []))]), now);
        var chosen = after.Models.SingleOrDefault(model => model.Id == saved.Model);
        switch (change)
        {
            case "deprecated":
                availability.Should().Be(ProviderSelectionAvailability.Available, "a retirement notice is display-only, not a binding change");
                chosen!.Binding.Should().Be(before.Models[0].Binding);
                chosen.Notice.Should().Be("Retiring 5 January 2027");
                ProviderProfileRules.PresentationChanged(saved, after, now).Should().BeTrue("the user sees a non-blocking changed notice");
                (await broker.IsProfileCurrentAsync(ProviderProfileRules.Capture(saved, after, now)!, Token)).Should().BeTrue();
                break;
            case "retired":
                availability.Should().Be(ProviderSelectionAvailability.ModelNotOffered, "a retired model is never substituted");
                chosen.Should().BeNull();
                after.Models.Should().ContainSingle().Which.Id.Value.Should().Be("other");
                break;
            default:
                availability.Should().Be(ProviderSelectionAvailability.Available);
                chosen!.Notice.Should().BeNull();
                ProviderProfileRules.PresentationChanged(saved, after, now).Should().BeFalse();
                break;
        }
        // The revision excludes display notices, so only a membership or order change moves a schema-1 snapshot.
        (ProviderProfileRules.Resolve(f.Profile(before), after, now) is not null).Should().Be(change is "unrelated-deprecated");
    }

    [Theory]
    [InlineData(429)]
    [InlineData(500)]
    public async Task Models_sdk_failure_never_retries_saves_or_publishes_an_authenticated_catalogue(int status)
    {
        var f = new Fixture
        {
            Respond = _ => new HttpResponseMessage((HttpStatusCode)status)
            {
                Content = new StringContent("""{"error":{"type":"overloaded_error","message":"synthetic failure"}}"""),
                Headers = { { "Retry-After", "0" } },
            },
        };
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request);
        await Assert.ThrowsAnyAsync<Exception>(() => broker.SignInAsync(Fixture.Credential, () => true, Token));
        f.Requests.Should().ContainSingle().Which.Method.Should().Be("GET");
        (await broker.ObserveAsync(Token)).Models.Should().BeEmpty();
        f.Saved.Should().BeNull();
        f.Audits.Should().NotContain(item => item.Outcome == SecurityAuditOutcome.Succeeded);
        broker.IsQuiescent.Should().BeTrue();
    }

    [Fact]
    public async Task Account_revocation_between_sdk_pages_withholds_all_models_and_prevents_next_get()
    {
        var f = new Fixture();
        f.Respond = _ =>
        {
            f.Approved = false;
            return Fixture.Json(Fixture.Page([Fixture.Model("model-1")], more: true, last: "model-1"));
        };
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request);
        await Assert.ThrowsAnyAsync<InvalidOperationException>(() => broker.SignInAsync(Fixture.Credential, () => true, Token));
        f.Requests.Should().ContainSingle();
        (await broker.ObserveAsync(Token)).Models.Should().BeEmpty();
        f.Saved.Should().BeNull();
        f.Audits.Should().NotContain(item => item.Outcome == SecurityAuditOutcome.Succeeded);
        broker.IsQuiescent.Should().BeTrue();
    }

    [Fact]
    public async Task Cancellation_ignoring_setup_is_owned_until_real_http_completion_and_cannot_publish()
    {
        var f = new Fixture();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Send = (_, _) => { entered.TrySetResult(); return release.Task; };
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var setup = broker.SignInAsync(Fixture.Credential, () => true, cancellation.Token);
        await entered.Task.WaitAsync(Token);
        await cancellation.CancelAsync();
        var disposal = broker.DisposeAsync().AsTask();
        broker.IsQuiescent.Should().BeFalse(); setup.IsCompleted.Should().BeFalse(); disposal.IsCompleted.Should().BeFalse();
        release.SetResult(Fixture.Json(f.ModelsJson));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => setup);
        await disposal;
        (await broker.ObserveAsync(Token)).Models.Should().BeEmpty();
        f.Saved.Should().BeNull();
        broker.IsQuiescent.Should().BeTrue();
    }

    [Fact]
    public void Stable_identities_are_deterministic_and_distinguish_accounts_and_catalogues()
    {
        var account = ProviderStableIdentity.Account(ProviderService.Claude, "subject");
        account.Should().Be(ProviderStableIdentity.Account(ProviderService.Claude, "subject"));
        account.Value.Should().StartWith("claude.").And.HaveLength(39);
        ProviderStableIdentity.Account(ProviderService.Claude, "other").Should().NotBe(account);
        var revision = ProviderStableIdentity.Revision(account, "catalogue");
        revision.Value.Should().BePositive();
        ProviderStableIdentity.Revision(account, "catalogue").Should().Be(revision);
        ProviderStableIdentity.Revision(account, "changed").Should().NotBe(revision);
        var binding = ProviderModelBinding.Compute(ProviderService.Claude, account, new("model"), [], [], []);
        ProviderStableIdentity.Model(binding).Should().Be(ProviderStableIdentity.Model(new ProviderModelBinding(binding.Digest)));
        ProviderStableIdentity.Model(binding).Should().NotBe(ProviderStableIdentity.Model(
            ProviderModelBinding.Compute(ProviderService.Claude, account, new("other"), [], [], [])));
    }

    internal sealed class Fixture : IProviderCredentialStore, ISecurityAuditLog
    {
        internal const string Credential = "synthetic-test-only-credential";
        internal static ProviderAccountId Account { get; } = ProviderStableIdentity.Account(ProviderService.Claude,
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Credential))));
        private bool approved = true;
        internal TimeProvider Time { get; init; } = TimeProvider.System;
        internal ClaudeApiProfile Api { get; init; } = ClaudeApiProfile.Default;
        /// <summary>Setting <see langword="false"/> withdraws the live account's authority, as sign-out or privacy closure does.</summary>
        internal bool Approved
        {
            get => approved;
            set { approved = value; if (!value) { Broker?.Revoke(); } }
        }
        internal bool StoreUnavailable { get; set; }
        internal bool Malformed { get; set; }
        internal ProviderCredentialRecord? Saved { get; set; }
        internal int Writes { get; private set; }
        internal ClaudeAccountBroker? Broker { get; private set; }
        internal List<(string Method, string Uri, byte[] Body)> Requests { get; } = [];
        internal List<SecurityAuditEvent> Audits { get; } = [];
        internal string? SeenCredential { get; private set; }
        internal bool SeenWorkspaceHeader { get; private set; }
        internal string ModelsJson { get; set; } = Page([Model()]);
        internal Func<HttpRequestMessage, HttpResponseMessage>? Respond { get; set; }
        internal Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>? Send { get; set; }
        internal ClaudeAccountBroker Create() =>
            Broker = new(this, Time, this, NullLogger<ClaudeAccountBroker>.Instance, CreateHttp, Api);
        internal HttpClient CreateHttp() => new(new Handler(this));
        internal ProviderProfileTuple Profile(ProviderCapabilityCatalogue catalogue) => new(ProviderService.Claude,
            catalogue.Account!, catalogue.Revision, catalogue.Models[0].Id,
            catalogue.Models[0].Reasoning[0].Id, catalogue.Models[0].Context[0].Id);
        public ProviderCredentialRecord? Read(ProviderCredentialSlot slot)
        {
            slot.Should().Be(ProviderCredentialSlot.Claude);
            if (StoreUnavailable) { throw new IOException("Synthetic Credential Manager failure."); }
            return Malformed ? throw new InvalidDataException("Synthetic malformed sign-in.") : Saved;
        }
        public void Write(ProviderCredentialSlot slot, ProviderCredentialRecord record)
        {
            if (StoreUnavailable) { throw new IOException("Synthetic Credential Manager failure."); }
            Saved = record; Writes++; Malformed = false;
        }
        public bool Delete(ProviderCredentialSlot slot)
        {
            if (StoreUnavailable) { throw new IOException("Synthetic Credential Manager failure."); }
            var existed = Saved is not null || Malformed;
            Saved = null; Malformed = false;
            return existed;
        }
        public void Write(SecurityAuditEvent auditEvent) { HostActivity.RequireCurrent(); Audits.Add(auditEvent); }
        /// <summary>A Models entry; <paramref name="retiresAt"/> is raw JSON for <c>retires_at</c>, omitted when null.</summary>
        internal static string Model(string id = "exact-model", string lifecycle = "active", string? retiresAt = null, int maxTokens = 4096,
            int maxInputTokens = 8192, string? createdAt = null) =>
            "{\"type\":\"model\",\"id\":\"" + id
            + "\",\"display_name\":\"Exact test model\",\"lifecycle\":\"" + lifecycle + "\",\"max_input_tokens\":"
            + maxInputTokens.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",\"max_tokens\":"
            + maxTokens.ToString(System.Globalization.CultureInfo.InvariantCulture) + ","
            + (createdAt is null ? string.Empty : "\"created_at\":" + JsonSerializer.Serialize(createdAt) + ",")
            + (retiresAt is null ? string.Empty : "\"retires_at\":" + retiresAt + ",")
            + "\"capabilities\":{\"thinking\":{\"types\":{\"disabled\":{\"supported\":true}}},\"effort\":{\"supported\":false}}}";
        internal static string Page(IEnumerable<string> models, bool more = false, string? last = null) =>
            "{\"data\":[" + string.Join(",", models) + "],\"has_more\":" + (more ? "true" : "false")
            + ",\"last_id\":" + JsonSerializer.Serialize(last) + "}";
        internal static HttpResponseMessage Json(string text) => new(HttpStatusCode.OK) { Content = new StringContent(text, Encoding.UTF8, "application/json") };
        private sealed class Handler(Fixture fixture) : HttpMessageHandler
        {
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                fixture.SeenCredential = request.Headers.GetValues("x-api-key").Single();
                fixture.SeenWorkspaceHeader |= request.Headers.Contains("anthropic-workspace-id");
                fixture.Requests.Add((request.Method.Method, request.RequestUri!.AbsoluteUri,
                    request.Content is null ? [] : await request.Content.ReadAsByteArrayAsync(cancellationToken)));
                return fixture.Send is not null ? await fixture.Send(request, cancellationToken)
                    : fixture.Respond?.Invoke(request) ?? Json(fixture.ModelsJson);
            }
        }
    }
}

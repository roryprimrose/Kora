using AwesomeAssertions;
using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Windows.Credentials;
using Kora.Windows.Dependencies;

namespace Kora.Windows.IntegrationTests.Dependencies;

public sealed partial class CopilotAccountBrokerTests
{
    private static Fixture ExpiringAccount() => new()
    {
        Saved = new("ghu_first", "selected-user", DateTimeOffset.UnixEpoch.AddMinutes(10),
            "ghr_first", DateTimeOffset.UnixEpoch.AddDays(180)),
    };

    private static async Task RefuseRenewalAsync(Fixture f, CopilotAccountBroker broker)
    {
        f.Refresh = """{"error":"incorrect_client_credentials"}""";
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem), HostActivityLayer.Windows, HostOperation.Runtime);
        await Assert.ThrowsAsync<InvalidDataException>(() => broker.RefreshCatalogueFromOwnedHostAsync(static () => true, Token));
        broker.RenewalRefused.Should().BeTrue();
        f.Audits.Last().Outcome.Should().Be(SecurityAuditOutcome.Unknown);
        f.Audits.Clear();
        f.GitHub.Clear();
    }

    [Fact]
    public async Task Recovery_cannot_remove_a_new_sign_in_even_when_the_same_login_is_refused_again()
    {
        var f = ExpiringAccount();
        await using var broker = f.Create();
        await RefuseRenewalAsync(f, broker);
        broker.ReadStatus(out var reviewed);
        var remove = broker.PrepareSignOut(reviewed!, static () => true);
        var replacement = f.Saved = new("ghu_new", f.Saved!.Subject, f.Time.Now, "ghr_new", f.Time.Now.AddDays(2));
        await RefuseRenewalAsync(f, broker);
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request);
        Assert.Throws<InvalidOperationException>(remove);
        f.Audits.Select(item => item.Outcome).Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Denied);
        f.Saved.Should().BeSameAs(replacement);
        f.CredentialDeletes.Should().Be(0);
        broker.RenewalRefused.Should().BeTrue();
    }

    [Theory]
    [InlineData("replace")]
    [InlineData("withdraw")]
    [InlineData("revoke")]
    public async Task Recovery_revalidates_the_grant_and_native_permission_after_audit_and_consumes_the_confirmation(string change)
    {
        var f = ExpiringAccount();
        await using var broker = f.Create();
        await RefuseRenewalAsync(f, broker);
        var original = f.Saved!;
        var expected = original;
        broker.ReadStatus(out var reviewed);
        var live = true;
        var remove = broker.PrepareSignOut(reviewed!, () => live);
        f.FailWrite = entry =>
        {
            if (entry.Outcome == SecurityAuditOutcome.Requested)
            {
                if (change is "replace")
                {
                    expected = f.Saved = new(original.Secret, original.Subject, original.SecretExpiresAt,
                        "ghr_changed", original.RefreshExpiresAt);
                }
                else if (change is "withdraw") { live = false; }
                else { broker.Revoke(); }
            }
            return false;
        };
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request);
        Assert.Throws<InvalidOperationException>(remove);
        f.Saved.Should().BeSameAs(expected);
        broker.RenewalRefused.Should().Be(change is not "replace");
        live = true;
        f.FailWrite = null;
        Assert.Throws<InvalidOperationException>(remove);
        f.Audits.Select(item => item.Outcome).Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Denied);
        f.CredentialDeletes.Should().Be(0);
        f.CredentialWrites.Should().Be(0);
        f.GitHub.Should().BeEmpty();
    }

    [Fact]
    public async Task Recovery_cannot_delete_a_successfully_rotated_sign_in_or_use_a_voice_request()
    {
        var f = ExpiringAccount();
        var normal = f.Refresh;
        await using var broker = f.Create();
        await RefuseRenewalAsync(f, broker);
        broker.ReadStatus(out var reviewed);
        using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice), HostActivityLayer.Windows, HostOperation.Request))
        {
            Assert.Throws<InvalidOperationException>(broker.PrepareSignOut(reviewed!, static () => true));
            f.Audits.Should().BeEmpty();
        }
        var remove = broker.PrepareSignOut(reviewed!, static () => true);
        f.Refresh = normal;
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request);
        await broker.RefreshAsync(static () => true, Token);
        var current = broker.ReadCurrent();
        current.Should().NotBeNull();
        broker.RenewalRefused.Should().BeFalse();
        Assert.Throws<InvalidOperationException>(remove);
        broker.ReadCurrent().Should().BeSameAs(current);
        f.CredentialDeletes.Should().Be(0);
        f.Saved!.RefreshSecret.Should().Be("ghr_rotated");
    }

    [Theory]
    [InlineData("network")]
    [InlineData("timeout")]
    [InlineData("unknown")]
    public async Task Transient_or_unknown_renewal_failures_do_not_offer_account_replacement(string fault)
    {
        var f = ExpiringAccount();
        var original = f.Saved;
        f.Rotate = () => fault switch
        {
            "network" => throw new HttpRequestException(),
            "timeout" => throw new TimeoutException(),
            _ => Task.FromResult("""{"error":"unknown"}"""),
        };
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request);
        (await broker.ObserveAsync(Token)).Status.Should().Be(ProviderCatalogueStatus.Unavailable);
        broker.ReadStatus(out var review).State.Should().Be(ProviderSignInState.SignedIn);
        review!.RenewalRefused.Should().BeFalse();
        f.Saved.Should().BeSameAs(original);
        f.CredentialDeletes.Should().Be(0);
        f.GitHub.Should().ContainSingle();
    }

    [Fact]
    public async Task Direct_sign_out_revalidates_the_exact_displayed_grant_even_with_a_cached_catalogue()
    {
        var f = new Fixture();
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request);
        await f.SignInAsync(broker);
        broker.ReadStatus(out var reviewed).State.Should().Be(ProviderSignInState.SignedIn);
        var remove = broker.PrepareSignOut(reviewed!, static () => true);
        var replacement = new ProviderCredentialRecord("ghu_different", f.Saved!.Subject);
        f.FailWrite = entry =>
        {
            if (entry.Outcome == SecurityAuditOutcome.Requested) { f.Saved = replacement; }
            return false;
        };
        Assert.Throws<InvalidOperationException>(remove);
        f.Saved.Should().BeSameAs(replacement);
        f.CredentialDeletes.Should().Be(0);
        f.Audits.Last().Outcome.Should().Be(SecurityAuditOutcome.Denied);
        broker.ReadStatus(out var current).State.Should().Be(ProviderSignInState.SignedIn);
        current.Should().NotBeSameAs(reviewed);
    }

    [Fact]
    public async Task Explicit_native_sign_out_then_new_sign_in_restores_models_and_renews_after_storage_round_trip()
    {
        var f = ExpiringAccount();
        var normalRefresh = f.Refresh;
        await using (var broker = f.Create())
        {
            await RefuseRenewalAsync(f, broker);
            using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request);
            await Assert.ThrowsAsync<InvalidOperationException>(() => broker.BeginSignInAsync(static () => true, Token));
            f.GitHub.Should().BeEmpty();
            f.CredentialWrites.Should().Be(0);
            f.CredentialDeletes.Should().Be(0);
            broker.SignOut();
            f.Saved.Should().BeNull();
            broker.ReadCurrent().Should().BeNull();
            var code = await broker.BeginSignInAsync(static () => true, Token);
            f.Polls = [Fixture.TokenJson.Replace("ghr_synthetic", "ghr_new+pair/1=", StringComparison.Ordinal)];
            f.Client.Auth.Login = "new-user";
            await broker.CompleteSignInAsync(code, static () => true, Token);
            f.GitHub.Should().HaveCount(2).And.NotContain(form => form.Contains("grant_type=refresh_token", StringComparison.Ordinal));
            f.CredentialDeletes.Should().Be(1);
            f.CredentialWrites.Should().Be(1);
            f.Audits.Select(item => (item.ActionId, item.Outcome)).Should().Equal(
                ("model.copilot.sign-out", SecurityAuditOutcome.Requested), ("model.copilot.sign-out", SecurityAuditOutcome.Succeeded),
                ("model.copilot.sign-in", SecurityAuditOutcome.Requested), ("model.copilot.sign-in", SecurityAuditOutcome.Succeeded));
            broker.RenewalRefused.Should().BeFalse();
            var recovered = broker.ReadCurrent()!;
            (await broker.ResolveAsync(f.Profile(recovered), Token)).Should().NotBeNull();
            await Assert.ThrowsAsync<InvalidOperationException>(() => broker.CompleteSignInAsync(code, static () => true, Token));
        }

        f.Saved = ProviderCredentialRecord.Parse(f.Saved!.Serialize());
        f.Refresh = normalRefresh;
        f.Time.Now += TimeSpan.FromHours(8);
        await using var restarted = f.Create();
        using var refresh = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem), HostActivityLayer.Windows, HostOperation.Runtime);
        await restarted.RefreshCatalogueFromOwnedHostAsync(static () => true, Token);
        f.GitHub.Last().Should().EndWith("refresh_token=ghr_new%2Bpair%2F1%3D");
        f.Saved!.RefreshSecret.Should().Be("ghr_rotated");
        f.Options!.GitHub.Token.Should().Be("ghu_rotated");
        var current = restarted.ReadCurrent()!;
        (await restarted.ResolveAsync(f.Profile(current), Token)).Should().NotBeNull();
    }

    [Theory]
    [InlineData("selected-user")]
    [InlineData("other-login")]
    [InlineData(null)]
    public async Task A_saved_login_even_if_reassigned_or_missing_cannot_authorize_in_place_replacement(string? subject)
    {
        var f = ExpiringAccount();
        var prior = f.Saved = new("ghu_prior", subject);
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request);
        await Assert.ThrowsAsync<InvalidOperationException>(() => broker.BeginSignInAsync(static () => true, Token));
        f.GitHub.Should().BeEmpty();
        f.Saved.Should().BeSameAs(prior);
        f.CredentialDeletes.Should().Be(0);
        f.CredentialWrites.Should().Be(0);
        f.Audits.Should().BeEmpty();
        broker.ReadCurrent().Should().BeNull();
    }

    [Fact]
    public async Task Fresh_sign_in_after_sign_out_can_match_a_preference_but_never_renews_the_old_execution_account()
    {
        var f = new Fixture();
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request);
        await f.SignInAsync(broker);
        var previous = broker.ReadCurrent()!;
        var profile = f.Profile(previous);
        var savedChoice = ProviderProfileRules.Bind(profile, previous, f.Time.Now)!;
        var issued = (await broker.ResolveAsync(profile, Token))!;
        f.Time.Now += TimeSpan.FromMinutes(59);
        broker.SignOut();
        broker.ReadCurrent().Should().BeNull();
        (await broker.ResolveAsync(profile, Token)).Should().BeNull();
        f.Polls = [Fixture.TokenJson.Replace("synthetic", "distinct", StringComparison.Ordinal)];
        await f.SignInAsync(broker);
        var fresh = broker.ReadCurrent()!;
        ProviderProfileRules.Resolve(savedChoice, fresh, f.Time.Now).Should().NotBeNull();
        var replacement = await broker.ResolveAsync(profile, Token);
        replacement.Should().NotBeNull().And.NotBeSameAs(issued);
        (await broker.RenewAsync(issued, Token)).Should().BeFalse();

        broker.SignOut();
        f.Client.Auth.Login = "different-account";
        await f.SignInAsync(broker);
        ProviderProfileRules.Resolve(savedChoice, broker.ReadCurrent()!, f.Time.Now).Should().BeNull();
        (await broker.ResolveAsync(profile, Token)).Should().BeNull();
    }

    [Fact]
    public async Task Pending_sign_in_cannot_overwrite_a_newer_saved_grant_with_the_same_login()
    {
        var f = new Fixture();
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request);
        var code = await broker.BeginSignInAsync(static () => true, Token);
        var newer = new ProviderCredentialRecord("ghu_newer", f.Client.Auth.Login);
        f.Client.OnModels = () => f.Saved = newer;
        await Assert.ThrowsAsync<InvalidOperationException>(() => broker.CompleteSignInAsync(code, static () => true, Token));
        f.Saved.Should().BeSameAs(newer);
        f.CredentialWrites.Should().Be(0);
        f.CredentialDeletes.Should().Be(0);
        f.Audits.Last().Outcome.Should().Be(SecurityAuditOutcome.Unknown);
        broker.ReadCurrent().Should().BeNull();
    }

    [Fact]
    public async Task Consecutive_automatic_renewals_use_the_last_committed_pair_after_restart()
    {
        var f = ExpiringAccount();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem), HostActivityLayer.Windows, HostOperation.Runtime);
        await using (var first = f.Create())
        {
            await first.RefreshCatalogueFromOwnedHostAsync(static () => true, Token);
            var catalogue = first.ReadCurrent()!;
            (await first.ResolveAsync(f.Profile(catalogue), Token)).Should().NotBeNull();
        }
        f.Time.Now += TimeSpan.FromHours(8);
        f.Refresh = f.Refresh.Replace("rotated", "second", StringComparison.Ordinal);
        f.Client.Models[0].Id = "updated";
        await using var restarted = f.Create();
        await restarted.RefreshCatalogueFromOwnedHostAsync(static () => true, Token);

        f.GitHub.Should().HaveCount(2);
        f.GitHub[0].Should().EndWith("refresh_token=ghr_first");
        f.GitHub[1].Should().EndWith("refresh_token=ghr_rotated");
        f.Saved!.RefreshSecret.Should().Be("ghr_second");
        f.Options!.GitHub.Token.Should().Be("ghu_second");
        var updated = restarted.ReadCurrent()!;
        updated.Models.Should().ContainSingle().Which.Id.Value.Should().Be("updated");
        (await restarted.ResolveAsync(f.Profile(updated), Token)).Should().NotBeNull();
        f.Audits.Where(item => item.Outcome == SecurityAuditOutcome.Succeeded).Select(item => item.ActionId)
            .Should().Equal("model.copilot.token-refresh", "model.copilot.catalogue-refresh",
                "model.copilot.token-refresh", "model.copilot.catalogue-refresh");
    }

    [Fact]
    public async Task Automatic_use_during_catalogue_rotation_waits_for_committed_pair_instead_of_resending_it()
    {
        var f = ExpiringAccount();
        var pending = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Rotate = () => f.GitHub.Count == 1 ? pending.Task : Task.FromResult("""{"error":"bad_refresh_token"}""");
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem), HostActivityLayer.Windows, HostOperation.Runtime);
        var rotation = broker.RefreshCatalogueFromOwnedHostAsync(static () => true, Token);
        var observation = broker.ObserveAsync(Token);
        var quiescent = broker.IsQuiescent;
        pending.SetResult(f.Refresh);
        await rotation;
        var current = await observation;

        f.GitHub.Should().ContainSingle();
        quiescent.Should().BeFalse();
        f.CredentialDeletes.Should().Be(0);
        f.CredentialWrites.Should().Be(1);
        current.Models.Should().ContainSingle();
        f.Options!.GitHub.Token.Should().Be("ghu_rotated");
    }

    [Fact]
    public async Task A_late_rotation_cannot_undo_native_sign_out()
    {
        var f = ExpiringAccount();
        var pending = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Rotate = () => pending.Task;
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request);
        var rotation = broker.RefreshAsync(static () => true, Token);
        broker.SignOut();
        pending.SetResult(f.Refresh);
        await Assert.ThrowsAsync<InvalidOperationException>(() => rotation);

        f.Saved.Should().BeNull();
        f.CredentialWrites.Should().Be(0);
        f.Starts.Should().Be(0);
        broker.ReadCurrent().Should().BeNull();
        f.Audits.Last().Outcome.Should().Be(SecurityAuditOutcome.Unknown);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Changed_saved_account_is_not_overwritten_or_deleted_by_a_stale_response(bool rejected)
    {
        var f = ExpiringAccount();
        var replacement = new ProviderCredentialRecord("ghu_other", "other");
        f.Rotate = () =>
        {
            f.Saved = replacement;
            return Task.FromResult(rejected ? """{"error":"bad_refresh_token"}""" : f.Refresh);
        };
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem), HostActivityLayer.Windows, HostOperation.Runtime);
        await Assert.ThrowsAsync<InvalidOperationException>(() => broker.RefreshCatalogueFromOwnedHostAsync(static () => true, Token));
        f.Saved.Should().BeSameAs(replacement);
        f.CredentialDeletes.Should().Be(0);
        f.CredentialWrites.Should().Be(0);
        f.Starts.Should().Be(0);
    }

    [Fact]
    public async Task Failed_persistence_after_confirmed_rotation_cannot_replay_the_spent_pair_or_block_a_new_one()
    {
        var f = ExpiringAccount();
        var original = f.Saved;
        f.FailCredentialWrite = true;
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem), HostActivityLayer.Windows, HostOperation.Runtime);
        Task Refresh() => broker.RefreshCatalogueFromOwnedHostAsync(static () => true, Token);
        await Assert.ThrowsAsync<IOException>(Refresh);
        f.Audits.Last().Outcome.Should().Be(SecurityAuditOutcome.Failed);
        f.FailCredentialWrite = false;
        await Assert.ThrowsAsync<InvalidOperationException>(Refresh);
        f.Saved.Should().BeSameAs(original);
        f.GitHub.Should().ContainSingle();
        f.Starts.Should().Be(0);
        f.Saved = new("ghu_new", "selected-user", f.Time.Now, "ghr_new", f.Time.Now.AddDays(180));
        await Refresh();
        f.GitHub.Last().Should().EndWith("refresh_token=ghr_new");
        broker.ReadCurrent()!.Models.Should().ContainSingle();
    }

    [Fact]
    public async Task Withdrawal_during_exchange_discards_the_replacement_without_replaying_the_spent_pair()
    {
        var f = ExpiringAccount();
        var original = f.Saved;
        var live = true;
        f.Rotate = () => { live = false; return Task.FromResult(f.Refresh); };
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem), HostActivityLayer.Windows, HostOperation.Runtime);
        Task Refresh() => broker.RefreshCatalogueFromOwnedHostAsync(() => live, Token);
        await Assert.ThrowsAsync<InvalidOperationException>(Refresh);
        f.Audits.Last().Outcome.Should().Be(SecurityAuditOutcome.Unknown);
        live = true;
        await Assert.ThrowsAsync<InvalidOperationException>(Refresh);
        f.GitHub.Should().ContainSingle();
        f.Saved.Should().BeSameAs(original);
        f.CredentialWrites.Should().Be(0);
        f.Starts.Should().Be(0);
    }

    [Fact]
    public async Task Confirmed_exchange_is_not_replayed_after_a_terminal_audit_failure()
    {
        var f = ExpiringAccount();
        f.FailWrite = item => item.Outcome == SecurityAuditOutcome.Succeeded;
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem), HostActivityLayer.Windows, HostOperation.Runtime);
        Task Refresh() => broker.RefreshCatalogueFromOwnedHostAsync(static () => true, Token);
        await Assert.ThrowsAsync<IOException>(Refresh);
        f.Starts.Should().Be(0);
        f.Saved!.RefreshSecret.Should().Be("ghr_rotated");
        f.FailWrite = null;
        await Refresh();
        f.GitHub.Should().ContainSingle();
        broker.ReadCurrent()!.Models.Should().ContainSingle();
    }

    [Fact]
    public async Task Unsuccessful_HTTP_response_does_not_prevent_later_successful_renewal()
    {
        var f = ExpiringAccount();
        f.GitHubStatus = System.Net.HttpStatusCode.ServiceUnavailable;
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem), HostActivityLayer.Windows, HostOperation.Runtime);
        Task Refresh() => broker.RefreshCatalogueFromOwnedHostAsync(static () => true, Token);
        await Assert.ThrowsAsync<HttpRequestException>(Refresh);
        f.Audits.Last().Outcome.Should().Be(SecurityAuditOutcome.Unknown);
        f.CredentialWrites.Should().Be(0);
        f.GitHub.Should().ContainSingle();
        f.GitHubStatus = System.Net.HttpStatusCode.OK;
        await Refresh();
        f.GitHub.Should().HaveCount(2);
        f.Saved!.RefreshSecret.Should().Be("ghr_rotated");
        broker.ReadCurrent()!.Models.Should().ContainSingle();
    }

    [Fact]
    public async Task Cancellation_after_persistence_stops_enumeration_but_keeps_the_rotated_pair()
    {
        var f = ExpiringAccount();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        f.FailWrite = item =>
        {
            if (item.Outcome == SecurityAuditOutcome.Succeeded) { cancellation.Cancel(); }
            return false;
        };
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem), HostActivityLayer.Windows, HostOperation.Runtime);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            broker.RefreshCatalogueFromOwnedHostAsync(static () => true, cancellation.Token));
        f.Starts.Should().Be(0);
        f.Saved!.RefreshSecret.Should().Be("ghr_rotated");
        f.FailWrite = null;
        await broker.RefreshCatalogueFromOwnedHostAsync(static () => true, Token);
        f.GitHub.Should().ContainSingle();
        broker.ReadCurrent()!.Models.Should().ContainSingle();
    }
}

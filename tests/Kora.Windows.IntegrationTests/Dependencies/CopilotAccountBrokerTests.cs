using System.Diagnostics;
using System.Net;
using System.Text;
using AwesomeAssertions;
using Microsoft.Copilot;
using Microsoft.Copilot.Rpc;
using Kora.Core.Auditing;
using Kora.Core.Authorization;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Storage;
using Kora.Application.Dependencies;
using Kora.Windows.Credentials;
using Kora.Windows.Dependencies;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Kora.Windows.IntegrationTests.Dependencies;

[Collection("Host tracing")]
public sealed partial class CopilotAccountBrokerTests : IDisposable
{
    private readonly ActivityListener listener = new()
    {
        ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
        Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
    };
    public CopilotAccountBrokerTests() => ActivitySource.AddActivityListener(listener);
    public void Dispose() => listener.Dispose();
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Owned_metadata_refresh_keeps_a_captured_account_and_its_original_deadline()
    {
        var f = new Fixture();
        await using var broker = f.Create();
        using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request))
        { await f.SignInAsync(broker); }
        var before = broker.ReadCurrent()!;
        var profile = f.Profile(before);
        var captured = await broker.ResolveAsync(profile, Token);
        var expiry = captured!.ExpiresAt;
        f.Time.Now += TimeSpan.FromMinutes(15);
        using var refresh = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem), HostActivityLayer.Windows, HostOperation.Runtime);
        await broker.RefreshCatalogueFromOwnedHostAsync(static () => true, Token);
        (await broker.ResolveAsync(profile, Token)).Should().BeSameAs(captured);
        captured.ExpiresAt.Should().Be(expiry);
        broker.ReadCurrent()!.ObservedAt.Should().Be(f.Time.Now);
        f.Time.Now = expiry.AddSeconds(-30);
        (await broker.RenewAsync(captured, Token)).Should().BeTrue();
        broker.Revoke();
        (await broker.RenewAsync(captured, Token)).Should().BeFalse();
    }

    [Fact]
    public async Task FailedRenewalRestoresEachCapturedAccountDeadlineAfterCatalogueReplacement()
    {
        var f = new Fixture();
        await using var broker = f.Create();
        using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request))
        { await f.SignInAsync(broker); }
        var original = (await broker.ResolveAsync(f.Profile(broker.ReadCurrent()!), Token))!;
        var deadline = original.ExpiresAt;
        f.Time.Now += TimeSpan.FromMinutes(15);
        f.Client.Models.Add(new()
        {
            Id = "model-2", Policy = new() { State = ModelPolicyState.Enabled },
            Capabilities = new() { Limits = new() { MaxContextWindowTokens = 8192 } },
        });
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem), HostActivityLayer.Windows, HostOperation.Runtime);
        await broker.RefreshCatalogueFromOwnedHostAsync(static () => true, Token);
        var current = (await broker.ResolveAsync(f.Profile(broker.ReadCurrent()!), Token))!;
        current.Should().NotBeSameAs(original);
        f.Time.Now = deadline.AddSeconds(-30);
        (await broker.RenewAsync(current, Token)).Should().BeTrue();
        var catalogue = broker.ReadCurrent();
        var currentDeadline = current.ExpiresAt;
        f.FailWrite = entry => string.Equals(entry.ActionId, "model.copilot.lease-renew", StringComparison.Ordinal)
            && entry.Outcome == SecurityAuditOutcome.Succeeded;

        await broker.Invoking(value => value.RenewAsync(original, Token).AsTask()).Should().ThrowAsync<IOException>();

        original.ExpiresAt.Should().Be(deadline);
        current.ExpiresAt.Should().Be(currentDeadline);
        broker.ReadCurrent().Should().BeSameAs(catalogue);
    }

    [Fact]
    public async Task ExpiredCapturedAccountCannotBeRenewedFromFreshMetadata()
    {
        var f = new Fixture();
        await using var broker = f.Create();
        using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request))
        { await f.SignInAsync(broker); }
        var captured = (await broker.ResolveAsync(f.Profile(broker.ReadCurrent()!), Token))!;
        var expiry = captured.ExpiresAt;
        f.Time.Now += TimeSpan.FromMinutes(15);
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem), HostActivityLayer.Windows, HostOperation.Runtime);
        await broker.RefreshCatalogueFromOwnedHostAsync(static () => true, Token);
        f.Time.Now = expiry;
        (await broker.RenewAsync(captured, Token)).Should().BeFalse();
        captured.ExpiresAt.Should().Be(expiry);
    }

    [Theory]
    [InlineData(SecurityAuditOutcome.Requested, false)]
    [InlineData(SecurityAuditOutcome.Succeeded, false)]
    [InlineData(SecurityAuditOutcome.Succeeded, true)]
    public async Task RenewalCannotResurrectAnAccountRevokedByItsAuditObserver(SecurityAuditOutcome stage, bool fail)
    {
        var f = new Fixture();
        await using var broker = f.Create();
        using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request))
        { await f.SignInAsync(broker); }
        var captured = (await broker.ResolveAsync(f.Profile(broker.ReadCurrent()!), Token))!;
        var expiry = captured.ExpiresAt;
        f.Time.Now = expiry.AddSeconds(-30);
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem), HostActivityLayer.Windows, HostOperation.Runtime);
        f.FailWrite = entry =>
        {
            if (!string.Equals(entry.ActionId, "model.copilot.lease-renew", StringComparison.Ordinal) || entry.Outcome != stage)
            { return false; }
            broker.Revoke();
            return fail;
        };
        if (fail) { await broker.Invoking(value => value.RenewAsync(captured, Token).AsTask()).Should().ThrowAsync<IOException>(); }
        else { (await broker.RenewAsync(captured, Token)).Should().BeFalse(); }
        broker.ReadCurrent().Should().BeNull();
        (await broker.RenewAsync(captured, Token)).Should().BeFalse();
        if (fail || stage == SecurityAuditOutcome.Requested) { captured.ExpiresAt.Should().Be(expiry); }
    }

    [Fact]
    public async Task Owned_metadata_refresh_does_not_revoke_a_healthy_account_on_transient_failure()
    {
        var f = new Fixture();
        await using var broker = f.Create();
        using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request))
        { await f.SignInAsync(broker); }
        var before = broker.ReadCurrent();
        f.Client.Authenticate = _ => throw new IOException("Synthetic metadata transport failure");
        using var refresh = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem), HostActivityLayer.Windows, HostOperation.Runtime);
        var operation = () => broker.RefreshCatalogueFromOwnedHostAsync(static () => true, Token);
        await operation.Should().ThrowAsync<IOException>();
        broker.ReadCurrent().Should().BeSameAs(before);
        broker.IsQuiescent.Should().BeTrue();
    }

    [Theory]
    [InlineData("current")]
    [InlineData("unsigned")]
    [InlineData("saved-only")]
    [InlineData("expired")]
    [InlineData("revoked")]
    [InlineData("disposed")]
    public async Task CachedCatalogueReadNeverAcquiresOrRenewsSignInAuthority(string state)
    {
        var f = new Fixture();
        await using var broker = f.Create();
        ProviderCapabilityCatalogue? established = null;
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
            HostActivityLayer.Windows, HostOperation.Request);
        if (state is not ("unsigned" or "saved-only"))
        {
            await f.SignInAsync(broker);
            established = await broker.ObserveAsync(Token);
        }
        if (state is "saved-only")
        {
            f.Saved = new("ghu_synthetic", "selected-user", DateTimeOffset.UnixEpoch.AddHours(8),
                "ghr_synthetic", DateTimeOffset.UnixEpoch.AddDays(30));
        }
        if (state is "expired") { f.Time.Now = established!.ValidUntil; }
        if (state is "revoked") { broker.Revoke(); }
        if (state is "disposed") { await broker.DisposeAsync(); }
        var before = (f.CredentialReads, f.CredentialWrites, f.CredentialDeletes, f.Starts,
            f.Client.Authentications, f.GitHub.Count, f.Audits.Count);
        var saved = f.Saved;

        var current = ((ICopilotSignedInCatalogueSource)broker).ReadCurrent();

        current.Should().BeSameAs(state is "current" ? established : null);
        if (current is not null) { f.Profile(current).Account.Should().Be(established!.Account); }
        (f.CredentialReads, f.CredentialWrites, f.CredentialDeletes, f.Starts,
            f.Client.Authentications, f.GitHub.Count, f.Audits.Count).Should().Be(before);
        f.Saved.Should().BeSameAs(saved);
        HostActivity.Current.Should().BeSameAs(root);
    }

    [Theory]
    [InlineData(false, "token", "github.com", "octocat", null, "not-authenticated")]
    [InlineData(true, "gh-cli", "github.com", "octocat", null, "auth-type")]
    [InlineData(true, "token", "ghe.example", "octocat", null, "host")]
    [InlineData(true, "token", "github.com", null, null, "login-missing")]
    [InlineData(true, "token", "github.com", "octo cat", null, "login-format")]
    [InlineData(true, "token", "github.com", "octocat_contoso_extra", null, "login-format")]
    [InlineData(true, "token", "https://github.com", "octocat", "other", "subject-mismatch")]
    [InlineData(true, "env", "github.com", "OctoCat", "octocat", null)]
    [InlineData(true, "token", "github.com", "octo-cat_contoso", "octo-cat_contoso", null)]
    public void Account_rejection_names_the_failed_check_without_the_login(
        bool authenticated, string authType, string host, string? login, string? expected, string? reason) =>
        CopilotAccountBroker.RejectionOf(new() { IsAuthenticated = authenticated, AuthType = authType, Host = host, Login = login }, expected)
            .Should().Be(reason);

    [Fact]
    public void Runtime_failure_detail_is_bounded_and_never_contains_a_token()
    {
        var secret = "ghu_" + new string('s', 36);
        var failure = new InvalidOperationException("RPC failed for " + secret + " and ghr_" + new string('r', 20) + "\r\nline two",
            new HttpRequestException("github_pat_" + new string('p', 20) + " rejected"));

        var detail = CopilotAccountBroker.DescribeFailure(failure, secret);

        detail.Should().Be("RPC failed for [token] and [token]  line two | [token] rejected");
        CopilotAccountBroker.DescribeFailure(new InvalidOperationException(new string('x', 400)), "").Should().HaveLength(301).And.EndWith("…");
    }

    [Fact]
    public async Task CachedCatalogueReadDuringHeldAuthenticationDoesNotStartAnotherOperation()
    {
        var f = new Fixture();
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
            HostActivityLayer.Windows, HostOperation.Request);
        await f.SignInAsync(broker);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<GetAuthStatusResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Client.Authenticate = _ => { entered.TrySetResult(); return release.Task; };
        var refresh = broker.RefreshAsync(() => true, Token);
        await entered.Task.WaitAsync(Token);
        var before = (f.CredentialReads, f.CredentialWrites, f.Starts, f.Client.Authentications, f.GitHub.Count, f.Audits.Count);
        try
        {
            broker.ReadCurrent().Should().BeNull();
            (f.CredentialReads, f.CredentialWrites, f.Starts, f.Client.Authentications, f.GitHub.Count, f.Audits.Count)
                .Should().Be(before);
        }
        finally { release.TrySetResult(f.Client.Auth); await refresh; }
        broker.ReadCurrent().Should().NotBeNull();
    }

    [Fact]
    public async Task ProviderCompositionResolvesConversationToolAdmissionThroughTheSameReadOnlyBroker()
    {
        var f = new Fixture();
        await using var broker = f.Create();
        using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request))
        { await f.SignInAsync(broker); }
        var catalogue = broker.ReadCurrent()!;
        var session = new WorkSessionAuthorization(new(Guid.NewGuid()), new(1), true);
        var saved = new SessionProviderProfile(session, 0, SessionProviderOverrides.Inherit, false);
        var store = new AdmissionProfileStore(saved);
        var preferences = new AdmissionPreferences(new(ProviderService.Copilot, [f.Profile(catalogue)]));
        var services = new ServiceCollection();
        ProviderProfileComposition.Configure(services);
        services.AddSingleton(broker);
        services.AddSingleton<ISessionProviderProfileStore>(store);
        services.AddSingleton<IProviderProfilePreferences>(preferences);
        services.AddSingleton<TimeProvider>(f.Time);
        await using var provider = services.BuildServiceProvider();
        var admission = provider.GetRequiredService<ICopilotConversationToolAdmission>();
        var before = (f.CredentialReads, f.CredentialWrites, f.Starts, f.Client.Authentications, f.GitHub.Count, f.Audits.Count);

        (await admission.ResolveAsync(session, Token)).Should().Be(f.Profile(catalogue));

        admission.Should().BeOfType<SignedInCopilotConversationToolAdmission>();
        provider.GetRequiredService<ICopilotSignedInCatalogueSource>().Should().BeSameAs(broker);
        (f.CredentialReads, f.CredentialWrites, f.Starts, f.Client.Authentications, f.GitHub.Count, f.Audits.Count)
            .Should().Be(before);
        store.Reads.Should().Be(2);
    }

    private sealed class AdmissionProfileStore(SessionProviderProfile saved) : ISessionProviderProfileStore
    {
        internal int Reads { get; private set; }
        public ValueTask<SessionProviderProfile> ReadProviderProfile(HostId<SessionIdentity> session, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            session.Should().Be(saved.Session.SessionId);
            Reads++;
            return ValueTask.FromResult(saved);
        }
        public ValueTask<SessionProviderProfile> CommitProviderProfile(HostRequest request, SessionProviderProfile expected,
            SessionProviderProfileUpdate update, Func<bool> admitted, SessionProviderProfile? source, CancellationToken token) =>
            throw new NotSupportedException("Admission must not write session preferences.");
    }

    private sealed class AdmissionPreferences(ProviderProfilePreferences saved) : IProviderProfilePreferences
    {
        public ProviderProfilePreferences? Load() => saved;
        public ProviderProfilePreferences? ReadBack() => saved;
        public void BeginWrite() => throw new NotSupportedException("Admission must not begin preference writes.");
        public void Save(ProviderProfilePreferences preferences) => throw new NotSupportedException("Admission must not save preferences.");
        public void ConfirmWrite() => throw new NotSupportedException("Admission must not confirm preference writes.");
    }

    [Theory]
    [InlineData("runtime")]
    [InlineData("registration")]
    [InlineData("voice")]
    public async Task Sign_in_needs_a_verified_runtime_registration_and_native_input_before_any_request(string fault)
    {
        var f = new Fixture { Approved = fault is not "runtime", Registered = fault is not "registration" };
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(fault is "voice" ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi),
            HostActivityLayer.Windows, HostOperation.Request);
        await Assert.ThrowsAsync<InvalidOperationException>(() => broker.BeginSignInAsync(() => true, Token));
        f.GitHub.Should().BeEmpty();
        f.Starts.Should().Be(0);
        f.Saved.Should().BeNull();
        broker.ReadStatus().State.Should().Be(fault is "registration" ? ProviderSignInState.Unavailable : ProviderSignInState.SignedOut);
    }

    [Fact]
    public async Task Device_flow_sign_in_confirms_the_account_through_the_runtime_then_saves_and_publishes_stable_models()
    {
        var f = new Fixture();
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request);
        var code = await broker.BeginSignInAsync(() => true, Token);
        code.UserCode.Should().Be("ABCD-1234");
        code.VerificationUri.AbsoluteUri.Should().Be("https://github.com/login/device");
        code.ToString().Should().NotContain("synthetic-device");
        f.Saved.Should().BeNull("showing a code saves nothing");
        f.Polls = ["""{"error":"authorization_pending"}""", """{"error":"slow_down","interval":10}"""];
        await broker.CompleteSignInAsync(code, () => true, Token);
        f.Delays.Should().Equal(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10));
        f.Saved!.Secret.Should().Be("ghu_synthetic");
        f.Saved.Subject.Should().Be("selected-user");
        f.Saved.SecretExpiresAt.Should().Be(DateTimeOffset.UnixEpoch.AddHours(8));
        f.Saved.RefreshSecret.Should().Be("ghr_synthetic");
        broker.ReadStatus().Should().Be(new ProviderSignInStatus(ProviderSignInState.SignedIn, "Signed in to GitHub as selected-user."));
        f.Options!.GitHub.Token.Should().Be("ghu_synthetic");
        f.Options.GitHub.UseLoggedInUser.Should().BeFalse();
        f.Options.Mode.Should().Be(CopilotClientMode.Empty);
        var runtime = f.Options.Runtime.Should().BeOfType<SpawnedStdioRuntimeConnection>().Which;
        runtime.Path.Should().Be(@"Q:\owned\copilot.exe");
        runtime.WorkingDirectory.Should().Be(@"Q:\owned\work");
        runtime.BaseDirectory.Should().Be(@"Q:\owned\state");
        f.Client.Stops.Should().Be(1);
        f.Client.Disposals.Should().Be(1);
        var catalogue = await broker.ObserveAsync(Token);
        catalogue.Account.Should().Be(ProviderStableIdentity.Account(ProviderService.Copilot, "github.com\nselected-user"));
        catalogue.ValidUntil.Should().Be(DateTimeOffset.UnixEpoch.AddHours(1));
        catalogue.Models.Should().ContainSingle().Which.Id.Value.Should().Be("model-1");
        (await broker.ResolveAsync(f.Profile(catalogue), Token))!.Login.Should().Be("selected-user");
        f.GitHub.Should().OnlyContain(form => form.Contains("client_id=Iv23synthetic01", StringComparison.Ordinal)
            && !form.Contains("client_secret", StringComparison.Ordinal));
        f.Audits.Select(item => (item.ActionId, item.Outcome)).Should().Equal(
            ("model.copilot.sign-in", SecurityAuditOutcome.Requested), ("model.copilot.sign-in", SecurityAuditOutcome.Succeeded));
        System.Text.Json.JsonSerializer.Serialize(f.Audits).Should().NotContain("ghu_").And.NotContain("ghr_");
    }

    [Fact]
    public async Task Authenticated_catalogue_requires_a_context_limit_and_honours_each_supplied_policy()
    {
        var f = new Fixture();
        var models = f.Client.Models;
        models.Add(new() { Id = "optional", Capabilities = new() { Limits = new() { MaxContextWindowTokens = 8192 } } });
        models.Add(new() { Id = "no-limit", Capabilities = new() { Limits = new() } });
        models.Add(new() { Id = "zero-limit", Capabilities = new() { Limits = new() { MaxContextWindowTokens = 0 } } });
        foreach (var state in new[] { ModelPolicyState.Disabled, ModelPolicyState.Unconfigured, new("future"), default })
        {
            models.Add(new()
            {
                Id = "restricted-" + state.Value,
                Policy = new() { State = state },
                Capabilities = new() { Limits = new() { MaxContextWindowTokens = 8192 } },
            });
        }
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request);
        await f.SignInAsync(broker);
        var catalogue = broker.ReadCurrent()!;
        catalogue.Models.Select(model => model.Id.Value).Should().Equal("model-1", "optional");
        var selected = f.Profile(catalogue) with { Model = new("optional") };
        (await broker.ResolveAsync(selected, Token)).Should().NotBeNull();

        models[1].Policy = new() { State = ModelPolicyState.Disabled };
        await broker.RefreshAsync(static () => true, Token);
        broker.ReadCurrent()!.Models.Should().ContainSingle().Which.Id.Value.Should().Be("model-1");
        (await broker.ResolveAsync(selected, Token)).Should().BeNull();
    }

    [Fact]
    public async Task Sign_in_publishes_display_metadata_and_an_exact_account_for_each_advertised_effort()
    {
        var f = new Fixture();
        var model = f.Client.Models[0];
        model.Name = "Model One";
        model.SupportedReasoningEfforts = ["low", "xhigh"];
        model.DefaultReasoningEffort = "xhigh";
        model.WarningText = new() { DataRetention = "Prompts may be\n retained." };
        model.InfoMessages = [new() { Code = "retirement", Message = "Retiring soon." }];
        model.Billing = new() { Multiplier = 0.33 };
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request);
        await f.SignInAsync(broker);

        var catalogue = await broker.ObserveAsync(Token);

        var entry = catalogue.Models.Should().ContainSingle().Which;
        entry.Label.Should().Be("Model One");
        entry.Reasoning.Select(option => (option.Id.Value, option.Label, option.ProviderManaged, option.ProviderDefault)).Should().Equal(
            ("default", "Provider default (Extra high)", false, true), ("low", "Low", false, false), ("xhigh", "Extra high", false, false));
        entry.Context.Should().ContainSingle().Which.Should().Be(new ProviderProfileOption(new("default"), "Provider default", true, ProviderDefault: true));
        entry.Notice.Should().Be("Prompts may be retained. Retiring soon.");
        entry.CostMultiplier.Should().Be(0.33m);
        foreach (var effort in new[] { "default", "low", "xhigh" })
        {
            (await broker.ResolveAsync(f.Profile(catalogue) with { Reasoning = new(effort) }, Token))!.Profile.Reasoning.Value.Should().Be(effort);
        }
        (await broker.ResolveAsync(f.Profile(catalogue) with { Reasoning = new("max") }, Token)).Should().BeNull("unadvertised efforts are never prepared");
    }

    [Fact]
    public async Task Saved_model_bound_choice_survives_an_added_model_and_executes_only_through_a_captured_snapshot()
    {
        var f = new Fixture();
        f.Client.Models[0].SupportedReasoningEfforts = ["low", "high"];
        await using var broker = f.Create();
        using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request))
        { await f.SignInAsync(broker); }
        var before = await broker.ObserveAsync(Token);
        var now = f.Time.GetUtcNow();
        var snapshot = f.Profile(before) with { Reasoning = new("high") };
        var saved = ProviderProfileRules.Bind(snapshot, before, now)!;
        f.Client.Models.Add(new() { Id = "model-2", Policy = new() { State = ModelPolicyState.Enabled },
            Capabilities = new() { Limits = new() { MaxContextWindowTokens = 4096 } } });
        f.Client.Models[0].Name = "Renamed";
        f.Client.Models[0].Billing = new() { Multiplier = 2 };
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice), HostActivityLayer.Windows, HostOperation.Request);

        await broker.RefreshAsync(() => true, Token);

        var after = await broker.ObserveAsync(Token);
        after.Revision.Should().NotBe(before.Revision);
        after.Models[0].Binding.Should().Be(before.Models[0].Binding);
        after.Models[0].Selection.Model.Should().Be(before.Models[0].Selection.Model, "selection identity derives from the model binding");
        ProviderProfileRules.Resolve(saved, after, now).Should().NotBeNull();
        ProviderProfileRules.PresentationChanged(saved, after, now).Should().BeTrue();
        ProviderProfileRules.Resolve(snapshot, after, now).Should().BeNull("schema-1 and captured snapshots keep the whole-revision rule");
        var captured = ProviderProfileRules.Capture(saved, after, now)!;
        (await broker.ResolveAsync(captured, Token))!.Profile.Should().Be(captured);
        (await broker.ResolveAsync(saved, Token)).Should().BeNull("execution accounts are prepared only for captured snapshots");
        (await broker.ResolveAsync(snapshot, Token)).Should().BeNull();
    }

    [Theory]
    [InlineData("effort")]
    [InlineData("default-effort")]
    [InlineData("context-window")]
    [InlineData("vision")]
    public async Task Changes_to_the_chosen_models_request_semantics_make_only_the_model_bound_choice_unavailable(string change)
    {
        var f = new Fixture();
        f.Client.Models[0].SupportedReasoningEfforts = ["low", "high"];
        await using var broker = f.Create();
        using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request))
        { await f.SignInAsync(broker); }
        var before = await broker.ObserveAsync(Token);
        var now = f.Time.GetUtcNow();
        var saved = ProviderProfileRules.Bind(f.Profile(before), before, now)!;
        var model = f.Client.Models[0];
        switch (change)
        {
            case "effort": model.SupportedReasoningEfforts = ["low"]; break;
            case "default-effort": model.DefaultReasoningEffort = "high"; break;
            case "context-window": model.Capabilities!.Limits!.MaxContextWindowTokens = 4096; break;
            default:
                model.Capabilities = new()
                {
                    Limits = new()
                    {
                        MaxContextWindowTokens = 8192,
                        Vision = new() { MaxPromptImages = 4, MaxPromptImageSize = 1_000_000, SupportedMediaTypes = [Kora.Core.Screen.ScreenImageBounds.MediaType] },
                    },
                    Supports = new() { Vision = true },
                };
                break;
        }
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice), HostActivityLayer.Windows, HostOperation.Request);

        await broker.RefreshAsync(() => true, Token);

        var after = await broker.ObserveAsync(Token);
        after.Revision.Should().Be(before.Revision, "the snapshot revision keeps its established model-ID-set formula");
        after.Models[0].Binding.Should().NotBe(before.Models[0].Binding);
        ProviderProfileRules.Resolve(saved, after, now).Should().BeNull();
        var observation = new ProviderCatalogueObservation(LocalProviderInstallation.Missing,
        [
            after,
            new(ProviderService.Local, ProviderCatalogueStatus.Unavailable, null, new(1), now, now.AddMinutes(1), []),
            new(ProviderService.Claude, ProviderCatalogueStatus.Unavailable, null, new(1), now, now.AddMinutes(1), []),
            new(ProviderService.Codex, ProviderCatalogueStatus.Unavailable, null, new(1), now, now.AddMinutes(1), []),
        ]);
        ProviderProfileRules.Explain(ProviderService.Copilot, saved, observation, now).Should().Be(ProviderSelectionAvailability.ModelChanged);
        ProviderProfileRules.Resolve(f.Profile(before), after, now).Should().NotBeNull("a schema-1 choice is never reinterpreted");
    }

    [Fact]
    public async Task Refresh_that_changes_only_display_or_effort_metadata_keeps_the_revision_and_saved_tuple()
    {
        var f = new Fixture();
        await using var broker = f.Create();
        using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request))
        { await f.SignInAsync(broker); }
        var before = await broker.ObserveAsync(Token);
        f.Client.Models[0].Name = "Renamed";
        f.Client.Models[0].SupportedReasoningEfforts = ["high"];
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice), HostActivityLayer.Windows, HostOperation.Request);

        await broker.RefreshAsync(() => true, Token);

        var after = await broker.ObserveAsync(Token);
        after.Revision.Should().Be(before.Revision);
        after.Models[0].Label.Should().Be("Renamed");
        (await broker.ResolveAsync(f.Profile(before), Token)).Should().NotBeNull();
    }

    [Theory]
    [InlineData("effort-id")]
    [InlineData("cost")]
    [InlineData("notice")]
    public async Task Malformed_model_metadata_fails_closed_without_saving_or_publishing(string fault)
    {
        var f = new Fixture();
        var model = f.Client.Models[0];
        if (fault is "effort-id") { model.SupportedReasoningEfforts = ["not exact"]; }
        if (fault is "cost") { model.Billing = new() { Multiplier = double.NaN }; }
        if (fault is "notice") { model.WarningMessages = [new() { Code = "control", Message = "Bell\u0007" }]; }
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request);

        await Assert.ThrowsAsync<InvalidDataException>(() => f.SignInAsync(broker));

        f.Saved.Should().BeNull();
        (await broker.ObserveAsync(Token)).Models.Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Expired_device_code_never_polls_again_or_accepts_late_approval(bool expireDuringPoll)
    {
        var f = new Fixture();
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request);
        var code = await broker.BeginSignInAsync(static () => true, Token);
        f.Time.Now = code.ExpiresAt.AddSeconds(-1);
        if (expireDuringPoll) { f.OnPoll = () => f.Time.Now = code.ExpiresAt; }
        else { f.WaitForPoll = (wait, _) => { f.Time.Now += wait; return Task.CompletedTask; }; }
        var approved = false;
        await Assert.ThrowsAsync<TimeoutException>(() =>
            broker.CompleteSignInAsync(code, static () => true, Token, () => approved = true));
        f.Delays.Should().Equal(TimeSpan.FromSeconds(1));
        f.GitHub.Should().HaveCount(expireDuringPoll ? 2 : 1);
        approved.Should().BeFalse();
        f.CredentialWrites.Should().Be(0);
        f.Starts.Should().Be(0);
        f.Audits.Last().Outcome.Should().Be(SecurityAuditOutcome.Unknown);
        await Assert.ThrowsAsync<InvalidOperationException>(() => broker.CompleteSignInAsync(code, static () => true, Token));
    }

    [Theory]
    [InlineData("denied", typeof(ProviderSignInRejectedException))]
    [InlineData("expired", typeof(TimeoutException))]
    [InlineData("no-copilot", typeof(ProviderSignInRejectedException))]
    [InlineData("privacy", typeof(InvalidOperationException))]
    public async Task Denied_expired_refused_or_withdrawn_sign_in_saves_and_publishes_nothing(string fault, Type expected)
    {
        var f = new Fixture();
        var live = true;
        if (fault is "denied") { f.Polls = ["""{"error":"access_denied"}"""]; }
        if (fault is "expired") { f.Polls = ["""{"error":"expired_token"}"""]; }
        if (fault is "no-copilot") { f.Client.Auth.IsAuthenticated = false; }
        if (fault is "privacy") { f.Client.OnModels = () => live = false; }
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request);
        var code = await broker.BeginSignInAsync(() => true, Token);
        var thrown = await Assert.ThrowsAnyAsync<Exception>(() => broker.CompleteSignInAsync(code, () => live, Token));
        thrown.Should().BeOfType(expected);
        f.Saved.Should().BeNull();
        (await broker.ObserveAsync(Token)).Models.Should().BeEmpty();
        f.Audits.Last().Outcome.Should().Be(expected == typeof(ProviderSignInRejectedException) ? SecurityAuditOutcome.Denied : SecurityAuditOutcome.Unknown);
        broker.IsQuiescent.Should().BeTrue();
    }

    [Theory]
    [InlineData("verification")]
    [InlineData("token-type")]
    [InlineData("unknown-error")]
    public async Task Malformed_or_unexpected_GitHub_responses_fail_closed_without_saving(string fault)
    {
        var f = new Fixture();
        if (fault is "verification") { f.DeviceCodeJson = f.DeviceCodeJson.Replace("https://github.com/login/device", "https://example.com/device", StringComparison.Ordinal); }
        if (fault is "token-type") { f.Polls = [Fixture.TokenJson.Replace("ghu_synthetic", "ghp_classic", StringComparison.Ordinal)]; }
        if (fault is "unknown-error") { f.Polls = ["""{"error":"device_flow_disabled"}"""]; }
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request);
        await Assert.ThrowsAsync<InvalidDataException>(async () =>
            await broker.CompleteSignInAsync(await broker.BeginSignInAsync(() => true, Token), () => true, Token));
        f.Saved.Should().BeNull();
        f.Starts.Should().Be(0);
    }

    [Fact]
    public async Task Saved_sign_in_is_used_automatically_after_restart_with_the_same_account_and_revision()
    {
        var f = new Fixture();
        ProviderCapabilityCatalogue before;
        await using (var first = f.Create())
        {
            using var setup = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request);
            await f.SignInAsync(first);
            before = await first.ObserveAsync(Token);
        }
        f.Audits.Clear();
        await using var restarted = f.Create();
        (await restarted.ObserveAsync(Token)).Models.Should().BeEmpty("passive observation never uses the saved sign-in");
        restarted.ReadStatus().Message.Should().Be("Signed in to GitHub as selected-user.");
        using var turn = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice), HostActivityLayer.Windows, HostOperation.Request);
        var account = await restarted.ResolveAsync(f.Profile(before), Token);
        account.Should().NotBeNull();
        var after = await restarted.ObserveAsync(Token);
        after.Account.Should().Be(before.Account);
        after.Revision.Should().Be(before.Revision);
        after.Models[0].Selection.Should().Be(before.Models[0].Selection);
        f.Starts.Should().Be(2);
        f.Audits.Select(item => (item.ActionId, item.Initiator, item.Outcome)).Should().Equal(
            ("model.copilot.credential-use", SecurityAuditInitiator.System, SecurityAuditOutcome.Requested),
            ("model.copilot.credential-use", SecurityAuditInitiator.System, SecurityAuditOutcome.Succeeded));
    }

    [Fact]
    public async Task Near_expiry_saved_token_is_refreshed_and_rotated_before_use_without_a_secret()
    {
        var f = new Fixture();
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request);
        await f.SignInAsync(broker);
        f.Audits.Clear();
        f.Time.Now = DateTimeOffset.UnixEpoch.AddHours(7).AddMinutes(45);
        var catalogue = await broker.ObserveAsync(Token);
        catalogue.Status.Should().Be(ProviderCatalogueStatus.Current);
        f.Saved!.Secret.Should().Be("ghu_rotated");
        f.Saved.RefreshSecret.Should().Be("ghr_rotated");
        f.Saved.Subject.Should().Be("selected-user");
        f.Options!.GitHub.Token.Should().Be("ghu_rotated");
        f.GitHub.Last().Should().Contain("grant_type=refresh_token").And.Contain("refresh_token=ghr_synthetic").And.NotContain("client_secret");
        catalogue.ValidUntil.Should().Be(f.Time.Now.AddHours(1));
        f.Audits.Select(item => (item.ActionId, item.Outcome)).Should().Equal(
            ("model.copilot.token-refresh", SecurityAuditOutcome.Requested), ("model.copilot.token-refresh", SecurityAuditOutcome.Succeeded),
            ("model.copilot.credential-use", SecurityAuditOutcome.Requested), ("model.copilot.credential-use", SecurityAuditOutcome.Succeeded));
    }

    [Fact]
    public async Task Owned_catalogue_renews_expired_access_before_authenticating_and_listing_current_models()
    {
        var f = new Fixture();
        await using (var first = f.Create())
        {
            using var setup = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request);
            await f.SignInAsync(first);
        }
        f.Time.Now += TimeSpan.FromHours(9);
        f.GitHub.Clear();
        f.Audits.Clear();
        f.Client.Models[0].Id = "new-model";
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem), HostActivityLayer.Windows, HostOperation.Runtime);

        await broker.RefreshCatalogueFromOwnedHostAsync(static () => true, Token);

        f.GitHub.Should().ContainSingle().Which.Should().Be("client_id=Iv23synthetic01&grant_type=refresh_token&refresh_token=ghr_synthetic");
        f.Options!.GitHub.Token.Should().Be("ghu_rotated");
        f.Options.GitHub.UseLoggedInUser.Should().BeFalse();
        f.Saved!.RefreshSecret.Should().Be("ghr_rotated");
        var catalogue = broker.ReadCurrent()!;
        catalogue.Models.Should().ContainSingle().Which.Id.Value.Should().Be("new-model");
        (await broker.ResolveAsync(f.Profile(catalogue), Token)).Should().NotBeNull();
        f.Audits.Select(item => (item.ActionId, item.Outcome)).Should().Equal(
            ("model.copilot.token-refresh", SecurityAuditOutcome.Requested), ("model.copilot.token-refresh", SecurityAuditOutcome.Succeeded),
            ("model.copilot.catalogue-refresh", SecurityAuditOutcome.Requested), ("model.copilot.catalogue-refresh", SecurityAuditOutcome.Succeeded));
    }

    [Theory]
    [InlineData("""{"error":"incorrect_client_credentials","error_description":"private-detail"}""", "IncorrectClientCredentials")]
    [InlineData("""{"error":"private-detail"}""", "OtherOAuthError")]
    [InlineData("""{"error":{"detail":"private-detail"}}""", "InvalidError")]
    [InlineData("private-detail", "InvalidResponse")]
    [InlineData("""{"access_token":"ghu_private-detail","token_type":"bearer","expires_in":28800,"refresh_token":"ghr_private-detail"}""", "InvalidRefreshLifetime")]
    public async Task Unconfirmed_owned_renewal_reports_only_a_bounded_reason_without_erasure_or_replay(string response, string reason)
    {
        var log = new RenewalLogger();
        var f = new Fixture { Refresh = response, Logger = log };
        await using var broker = f.Create();
        using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request))
        { await f.SignInAsync(broker); }
        var saved = f.Saved;
        f.Time.Now += TimeSpan.FromHours(9);
        f.GitHub.Clear();
        f.Audits.Clear();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem), HostActivityLayer.Windows, HostOperation.Runtime);

        await Assert.ThrowsAsync<InvalidDataException>(() => broker.RefreshCatalogueFromOwnedHostAsync(static () => true, Token));

        log.Reasons.Should().Equal(reason);
        f.Audits.Select(item => (item.ActionId, item.Outcome)).Should().Equal(
            ("model.copilot.token-refresh", SecurityAuditOutcome.Requested), ("model.copilot.token-refresh", SecurityAuditOutcome.Unknown));
        f.GitHub.Should().ContainSingle();
        f.Saved.Should().BeSameAs(saved);
        f.CredentialWrites.Should().Be(1);
        f.CredentialDeletes.Should().Be(0);
        f.Starts.Should().Be(1);
        broker.ReadCurrent().Should().BeNull();
    }

    private sealed class RenewalLogger : ILogger<CopilotAccountBroker>
    {
        internal List<string> Reasons { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            exception.Should().BeNull();
            formatter(state, exception).Should().NotContain("private-detail");
            var fields = Assert.IsAssignableFrom<IEnumerable<KeyValuePair<string, object?>>>(state);
            Reasons.Add(fields.Single(pair => string.Equals(pair.Key, "RefreshFailure", StringComparison.Ordinal)).Value!.ToString()!);
        }
    }

    [Theory]
    [InlineData("bad-refresh")]
    [InlineData("refresh-expired")]
    [InlineData("revoked-token")]
    public async Task Rejected_saved_sign_in_is_removed_and_requires_sign_in_again_without_fallback(string fault)
    {
        var f = new Fixture();
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request);
        await f.SignInAsync(broker);
        f.Audits.Clear();
        if (fault is "bad-refresh") { f.Refresh = """{"error":"bad_refresh_token"}"""; f.Time.Now = DateTimeOffset.UnixEpoch.AddHours(7).AddMinutes(45); }
        if (fault is "refresh-expired") { f.Time.Now = DateTimeOffset.UnixEpoch.AddDays(200); }
        if (fault is "revoked-token") { f.Client.Auth.IsAuthenticated = false; f.Time.Now = DateTimeOffset.UnixEpoch.AddHours(2); }
        var catalogue = await broker.ObserveAsync(Token);
        catalogue.Status.Should().Be(ProviderCatalogueStatus.AuthenticationRequired);
        catalogue.Models.Should().BeEmpty();
        f.Saved.Should().BeNull();
        broker.ReadStatus().State.Should().Be(ProviderSignInState.SignInAgain);
        f.Audits.Where(item => string.Equals(item.ActionId, "model.copilot.credential-rejected", StringComparison.Ordinal))
            .Select(item => item.Outcome).Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded);
    }

    [Fact]
    public async Task Transient_refresh_failure_keeps_the_saved_sign_in_and_pauses_automatic_use()
    {
        var f = new Fixture();
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request);
        await f.SignInAsync(broker);
        f.Time.Now = DateTimeOffset.UnixEpoch.AddHours(7).AddMinutes(45);
        f.GitHubStatus = HttpStatusCode.ServiceUnavailable;
        (await broker.ObserveAsync(Token)).Status.Should().Be(ProviderCatalogueStatus.Unavailable);
        f.Saved!.Secret.Should().Be("ghu_synthetic");
        broker.ReadStatus().Message.Should().Contain("couldn't reach GitHub Copilot");
        var requests = f.GitHub.Count;
        (await broker.ObserveAsync(Token)).Models.Should().BeEmpty();
        f.GitHub.Should().HaveCount(requests, "automatic use pauses after a transient failure");
    }

    [Theory]
    [InlineData(RequestOrigin.LocalUi)]
    [InlineData(RequestOrigin.ActivatedVoice)]
    public async Task Sign_out_is_native_only_deletes_the_saved_sign_in_and_closes_live_use(RequestOrigin origin)
    {
        var f = new Fixture();
        await using var broker = f.Create();
        ProviderProfileTuple profile;
        using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request))
        {
            await f.SignInAsync(broker);
            profile = f.Profile(await broker.ObserveAsync(Token));
        }
        f.Audits.Clear();
        using var root = HostActivity.BeginRoot(HostRequest.Create(origin), HostActivityLayer.Windows, HostOperation.Request);
        if (origin == RequestOrigin.ActivatedVoice)
        {
            broker.Invoking(value => value.SignOut()).Should().Throw<InvalidOperationException>();
            f.Saved.Should().NotBeNull();
            return;
        }
        broker.SignOut();
        f.Saved.Should().BeNull();
        broker.ReadStatus().State.Should().Be(ProviderSignInState.SignedOut);
        (await broker.ResolveAsync(profile, Token)).Should().BeNull();
        f.Audits.Select(item => (item.ActionId, item.Outcome)).Should().Equal(
            ("model.copilot.sign-out", SecurityAuditOutcome.Requested), ("model.copilot.sign-out", SecurityAuditOutcome.Succeeded));
    }

    [Fact]
    public async Task Explicit_voice_refresh_requeries_the_saved_account_and_changed_models_change_the_revision()
    {
        var f = new Fixture();
        await using var broker = f.Create();
        using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request))
        { await f.SignInAsync(broker); }
        var before = await broker.ObserveAsync(Token);
        f.Client.Models[0].Id = "model-2";
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice), HostActivityLayer.Windows, HostOperation.Request);
        await broker.RefreshAsync(() => true, Token);
        var after = await broker.ObserveAsync(Token);
        after.Models.Should().ContainSingle().Which.Id.Value.Should().Be("model-2");
        after.Account.Should().Be(before.Account);
        after.Revision.Should().NotBe(before.Revision);
        f.Starts.Should().Be(2);
        (await broker.ResolveAsync(f.Profile(before), Token)).Should().BeNull();
    }

    [Fact]
    public async Task Cancelled_authentication_stays_nonquiescent_until_stop_and_ignored_late_auth_are_joined()
    {
        var f = new Fixture();
        var pending = new TaskCompletionSource<GetAuthStatusResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Client.Authenticate = _ => pending.Task;
        await using var broker = f.Create();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Request);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var code = await broker.BeginSignInAsync(() => true, Token);
        var setup = broker.CompleteSignInAsync(code, () => true, cancellation.Token);
        await f.Client.Entered.Task.WaitAsync(Token);
        await cancellation.CancelAsync();
        await f.Client.Stopped.Task.WaitAsync(Token);
        broker.IsQuiescent.Should().BeFalse();
        setup.IsCompleted.Should().BeFalse();
        pending.SetResult(f.Client.Auth);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => setup);
        broker.IsQuiescent.Should().BeTrue();
        f.Saved.Should().BeNull();
    }

    [Fact]
    public void Client_id_shape_is_validated_and_never_mistaken_for_a_secret()
    {
        GitHubAppClientId.TryCreate("Iv23lizkeU3RTmDszjYI")!.ToString().Should().Be("Iv23lizkeU3RTmDszjYI");
        GitHubAppClientId.TryCreate(null).Should().BeNull();
        GitHubAppClientId.TryCreate("").Should().BeNull();
        GitHubAppClientId.TryCreate("ghu_notanid").Should().BeNull();
        Action invalid = () => _ = new GitHubAppClientId("Iv23 has space");
        invalid.Should().Throw<InvalidDataException>();
    }

    internal sealed class Fixture : ICopilotDeploymentApprovalSource, IProviderCredentialStore, ISecurityAuditLog
    {
        internal const string TokenJson = """{"access_token":"ghu_synthetic","expires_in":28800,"refresh_token":"ghr_synthetic","refresh_token_expires_in":15897600,"token_type":"bearer","scope":""}""";
        internal bool Approved { get; set; } = true;
        internal ILogger<CopilotAccountBroker> Logger { get; init; } = NullLogger<CopilotAccountBroker>.Instance;
        internal bool Registered { get; init; } = true;
        internal int Starts { get; private set; }
        internal CopilotClientOptions? Options { get; private set; }
        internal FakeClient Client { get; } = new();
        internal FixedTime Time { get; } = new();
        internal List<SecurityAuditEvent> Audits { get; } = [];
        internal Func<SecurityAuditEvent, bool>? FailWrite { get; set; }
        internal DateTimeOffset ApprovalExpiresAt { get; init; } = DateTimeOffset.UnixEpoch.AddDays(1);
        internal ProviderCredentialRecord? Saved { get; set; }
        internal int CredentialReads { get; private set; }
        internal int CredentialWrites { get; private set; }
        internal int CredentialDeletes { get; private set; }
        internal List<string> GitHub { get; } = [];
        internal List<TimeSpan> Delays { get; } = [];
        internal Func<TimeSpan, CancellationToken, Task>? WaitForPoll { get; set; }
        internal Action? OnPoll { get; set; }
        internal List<string> Polls { get; set; } = [];
        internal string Refresh { get; set; } = """{"access_token":"ghu_rotated","expires_in":28800,"refresh_token":"ghr_rotated","refresh_token_expires_in":15897600,"token_type":"bearer","scope":""}""";
        internal Func<Task<string>>? Rotate { get; set; }
        internal bool FailCredentialWrite { get; set; }
        internal HttpStatusCode GitHubStatus { get; set; } = HttpStatusCode.OK;
        internal string DeviceCodeJson { get; set; } = """{"device_code":"synthetic-device","user_code":"ABCD-1234","verification_uri":"https://github.com/login/device","expires_in":900,"interval":5}""";
        private CopilotDeploymentApproval? deployment;
        private CopilotDeploymentApproval Deployment => deployment ??= new(@"Q:\owned\copilot.exe", @"Q:\owned\work",
            @"Q:\owned\state", new Dictionary<string, string>(StringComparer.Ordinal), ApprovalExpiresAt);
        internal CopilotAccountBroker Create() => new(this, this, Registered ? new GitHubAppClientId("Iv23synthetic01") : null, Time, this,
            options => { Starts++; Options = options; return Client; }, Logger,
            () => new HttpClient(new GitHubHandler(this)), (wait, token) =>
            {
                Delays.Add(wait);
                return WaitForPoll?.Invoke(wait, token) ?? Task.CompletedTask;
            });
        internal ProviderProfileTuple Profile(ProviderCapabilityCatalogue catalogue) => new(ProviderService.Copilot, catalogue.Account!,
            catalogue.Revision, catalogue.Models[0].Id, new("default"), new("default"));

        /// <summary>The complete native device flow with an immediately approved code.</summary>
        internal async Task SignInAsync(CopilotAccountBroker broker, Func<bool>? eligible = null)
        {
            var code = await broker.BeginSignInAsync(eligible ?? (() => true), TestContext.Current.CancellationToken);
            await broker.CompleteSignInAsync(code, eligible ?? (() => true), TestContext.Current.CancellationToken);
        }

        public ValueTask<CopilotDeploymentApproval?> ResolveAsync(CancellationToken token) => ValueTask.FromResult(Approved ? Deployment : null);
        public ProviderCredentialRecord? Read(ProviderCredentialSlot slot)
        { CredentialReads++; return slot == ProviderCredentialSlot.GitHubCopilot ? Saved : null; }
        public void Write(ProviderCredentialSlot slot, ProviderCredentialRecord record)
        {
            CredentialWrites++;
            if (FailCredentialWrite) { throw new IOException("Synthetic store failure."); }
            Saved = record;
        }
        public bool Delete(ProviderCredentialSlot slot) { CredentialDeletes++; var existed = Saved is not null; Saved = null; return existed; }
        public void Write(SecurityAuditEvent auditEvent)
        {
            HostActivity.RequireCurrent();
            if (FailWrite?.Invoke(auditEvent) == true) { throw new IOException("Synthetic audit unavailable"); }
            Audits.Add(auditEvent);
        }

        private sealed class GitHubHandler(Fixture fixture) : HttpMessageHandler
        {
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                request.Headers.Accept.Single().MediaType.Should().Be("application/json");
                var form = await request.Content!.ReadAsStringAsync(cancellationToken);
                fixture.GitHub.Add(form);
                if (fixture.GitHubStatus != HttpStatusCode.OK) { return new(fixture.GitHubStatus); }
                var body = request.RequestUri!.AbsoluteUri switch
                {
                    "https://github.com/login/device/code" => fixture.DeviceCodeJson,
                    "https://github.com/login/oauth/access_token" when form.Contains("grant_type=refresh_token", StringComparison.Ordinal) =>
                        fixture.Rotate is { } rotate ? await rotate() : fixture.Refresh,
                    "https://github.com/login/oauth/access_token" => Next(),
                    _ => throw new InvalidOperationException("Unexpected GitHub endpoint."),
                };
                return new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            }

            private string Next()
            {
                fixture.OnPoll?.Invoke();
                if (fixture.Polls.Count == 0) { return TokenJson; }
                var next = fixture.Polls[0];
                fixture.Polls.RemoveAt(0);
                return next;
            }
        }
    }
    internal sealed class FakeClient : ICopilotSdkClient
    {
        internal GetAuthStatusResponse Auth { get; } = new() { IsAuthenticated = true, Login = "selected-user", Host = "github.com", AuthType = "token" };
        internal IList<Model> Models { get; } = [new() { Id = "model-1", Policy = new() { State = ModelPolicyState.Enabled },
            Capabilities = new() { Limits = new() { MaxContextWindowTokens = 8192 } } }];
        internal int Stops { get; private set; }
        internal int Disposals { get; private set; }
        internal int Authentications { get; private set; }
        internal Action? OnModels { get; set; }
        internal Func<CancellationToken, Task<GetAuthStatusResponse>>? Authenticate { get; set; }
        internal TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Stopped { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<GetAuthStatusResponse> AuthenticateAsync(CancellationToken token)
        {
            Authentications++;
            Entered.TrySetResult();
            return Authenticate?.Invoke(token) ?? Task.FromResult(Auth);
        }
        public Task<IList<Model>> ModelsAsync(CancellationToken token) { OnModels?.Invoke(); return Task.FromResult(Models); }
        public Task<ICopilotSdkSession> CreateAsync(CreateSessionOptions configuration, CancellationToken token) => throw new NotSupportedException();
        public Task StopAsync() { Stops++; Stopped.TrySetResult(); return Task.CompletedTask; }
        public ValueTask DisposeAsync() { Disposals++; return ValueTask.CompletedTask; }
    }
    internal sealed class FixedTime : TimeProvider
    {
        internal DateTimeOffset Now { get; set; } = DateTimeOffset.UnixEpoch;
        public override DateTimeOffset GetUtcNow() => Now;
    }
}

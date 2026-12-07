using AwesomeAssertions;
using System.Diagnostics;
using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Maintenance;

namespace Kora.Application.UnitTests.Maintenance;

public sealed partial class MaintenanceViewModelTests
{
    [Theory]
    [InlineData(MaintenanceCommand.Open)]
    [InlineData(MaintenanceCommand.CheckNow)]
    [InlineData(MaintenanceCommand.NetworkOn)]
    [InlineData(MaintenanceCommand.NetworkOff)]
    [InlineData(MaintenanceCommand.Production)]
    [InlineData(MaintenanceCommand.Preview)]
    [InlineData(MaintenanceCommand.Interval)]
    public async Task Voice_actions_require_complete_readback_and_a_separate_consumed_confirmation(MaintenanceCommand command)
    {
        using var f = new Fixture();
        f.State.NetworkEnabled = true;
        await f.State.CheckAsync();
        await f.State.ReviewAsync();
        if (command == MaintenanceCommand.NetworkOn) { f.State.NetworkEnabled = false; }
        if (command == MaintenanceCommand.Production) { f.State.Channel = ReleaseChannel.Preview; }
        if (command == MaintenanceCommand.CheckNow)
        {
            f.Time.Now = f.State.NextCheck!.Value;
            f.Client.Result = f.Client.Success(f.Time.Now);
        }
        var calls = f.Client.Calls;
        var oldSettings = (f.State.NetworkEnabled, f.State.Channel, f.State.CheckIntervalHours);
        string? spoken = null;
        var request = new MaintenanceCommandParser.Request(command, command == MaintenanceCommand.Interval ? 168 : null);
        await f.Commands.ExecuteReviewedAsync(request, RequestOrigin.ActivatedVoice, () => true,
            (text, current, _) =>
            {
                current().Should().BeTrue();
                spoken = text;
                f.Opener.Versions.Should().BeEmpty();
                f.Client.Calls.Should().Be(calls);
                return Task.CompletedTask;
            }, TestContext.Current.CancellationToken);
        (f.State.NetworkEnabled, f.State.Channel, f.State.CheckIntervalHours).Should().Be(oldSettings);
        spoken.Should().Contain("maintenance confirm").And.Contain("maintenance cancel");
        if (command == MaintenanceCommand.Open)
        { spoken.Should().Contain("1.2.3").And.Contain(CanonicalRelease.Page(ReleaseVersion.Parse("1.2.3")).AbsoluteUri).And.Contain("outside this app"); }
        if (command is MaintenanceCommand.CheckNow or MaintenanceCommand.NetworkOn)
        { spoken.Should().Contain("contacts the network destination api.github.com").And.Contain("release-assets.githubusercontent.com"); }
        await f.Commands.ExecuteReviewedAsync(new(MaintenanceCommand.Confirm), RequestOrigin.ActivatedVoice, () => true,
            (_, _, _) => throw new InvalidOperationException("Confirmation must not replay speech."), TestContext.Current.CancellationToken);
        f.Opener.Versions.Should().HaveCount(command == MaintenanceCommand.Open ? 1 : 0);
        f.Client.Calls.Should().Be(calls + (command == MaintenanceCommand.CheckNow ? 1 : 0));
        if (command == MaintenanceCommand.Interval) { f.State.CheckIntervalHours.Should().Be(168); }
        if (command is MaintenanceCommand.NetworkOn or MaintenanceCommand.NetworkOff)
        { f.State.NetworkEnabled.Should().Be(command == MaintenanceCommand.NetworkOn); }
        if (command is MaintenanceCommand.Production or MaintenanceCommand.Preview)
        { f.State.Channel.Should().Be(command == MaintenanceCommand.Preview ? ReleaseChannel.Preview : ReleaseChannel.Production); }
        f.Audit.Events.Should().Contain(item => item.Initiator == SecurityAuditInitiator.VoiceCommand
            && item.Outcome == SecurityAuditOutcome.Succeeded && item.CorrelationId == f.Store.LastRequest!.RequestId.Value);
        var replay = () => f.Commands.ExecuteReviewedAsync(new(MaintenanceCommand.Confirm), RequestOrigin.ActivatedVoice,
            () => true, (_, _, _) => Task.CompletedTask, TestContext.Current.CancellationToken);
        await replay.Should().ThrowAsync<InvalidOperationException>();
    }

    [Theory]
    [InlineData("speech")]
    [InlineData("readback-privacy")]
    [InlineData("readback-expiry")]
    [InlineData("readback-channel")]
    [InlineData("confirmation-privacy")]
    [InlineData("confirmation-expiry")]
    [InlineData("confirmation-channel")]
    [InlineData("generation")]
    [InlineData("cancel")]
    [InlineData("cached-command")]
    [InlineData("receipt")]
    public async Task Voice_review_rejects_forbidden_speech_staleness_revocation_cancellation_and_failed_receipts(string boundary)
    {
        using var f = new Fixture();
        var sourceEligible = true;
        var request = new MaintenanceCommandParser.Request(MaintenanceCommand.NetworkOn);
        if (boundary is "receipt")
        {
            await f.Commands.ExecuteAsync(MaintenanceCommand.Status, RequestOrigin.LocalUi, () => true, CancellationToken.None);
            f.Store.FailTerminal = true;
        }
        var prepare = () => f.Commands.ExecuteReviewedAsync(request, RequestOrigin.ActivatedVoice, () => sourceEligible,
            (_, _, _) =>
            {
                if (boundary is "speech") { throw new InvalidOperationException("Speech policy refused."); }
                if (boundary is "readback-privacy") { sourceEligible = false; }
                if (boundary is "readback-expiry") { f.Time.Now = f.Time.Now.AddSeconds(60); }
                if (boundary is "readback-channel") { f.State.PrivacyClosed(); }
                return Task.CompletedTask;
            }, TestContext.Current.CancellationToken);
        if (boundary is "receipt") { await prepare.Should().ThrowAsync<IOException>(); f.Store.FailTerminal = false; }
        else if (boundary.StartsWith("readback-", StringComparison.Ordinal) || boundary is "speech")
        { await prepare.Should().ThrowAsync<InvalidOperationException>(); }
        else { await prepare(); }
        if (boundary is "confirmation-privacy") { sourceEligible = false; }
        if (boundary is "confirmation-expiry") { f.Time.Now = f.Time.Now.AddSeconds(60); }
        if (boundary is "confirmation-channel") { f.State.Channel = ReleaseChannel.Preview; }
        if (boundary is "generation") { f.Store.Authority = f.Store.Authority! with { Generation = new(2) }; }
        if (boundary is "cancel")
        {
            await f.Commands.ExecuteReviewedAsync(new(MaintenanceCommand.Cancel), RequestOrigin.ActivatedVoice,
                () => true, (_, _, _) => Task.CompletedTask, TestContext.Current.CancellationToken);
        }
        if (boundary is "cached-command")
        { await f.Commands.ExecuteAsync(MaintenanceCommand.Status, RequestOrigin.LocalUi, () => true, TestContext.Current.CancellationToken); }
        var confirm = () => f.Commands.ExecuteReviewedAsync(new(MaintenanceCommand.Confirm), RequestOrigin.ActivatedVoice,
            () => true, (_, _, _) => Task.CompletedTask, TestContext.Current.CancellationToken);
        await confirm.Should().ThrowAsync<InvalidOperationException>();
        f.State.NetworkEnabled.Should().BeFalse();
        f.Opener.Versions.Should().BeEmpty();
        f.Client.Calls.Should().Be(0);
        f.Audit.Events.Should().NotContain(item => item.Initiator == SecurityAuditInitiator.VoiceCommand
            && item.Outcome == SecurityAuditOutcome.Succeeded);
    }

    [Theory]
    [InlineData(RequestOrigin.LocalUi)]
    [InlineData(RequestOrigin.HostSystem)]
    public async Task Reviewed_voice_actions_cannot_be_requested_by_another_channel(RequestOrigin origin)
    {
        using var f = new Fixture();
        var action = () => f.Commands.ExecuteReviewedAsync(new(MaintenanceCommand.NetworkOn), origin, () => true,
            (_, _, _) => throw new InvalidOperationException("No readback allowed."), TestContext.Current.CancellationToken);
        await action.Should().ThrowAsync<InvalidOperationException>();
        f.State.NetworkEnabled.Should().BeFalse();
    }

    [Theory]
    [InlineData(MaintenanceCommand.Open, null)]
    [InlineData(MaintenanceCommand.CheckNow, null)]
    [InlineData(MaintenanceCommand.Interval, null)]
    [InlineData(MaintenanceCommand.Interval, 0)]
    [InlineData(MaintenanceCommand.Interval, 169)]
    [InlineData(MaintenanceCommand.Status, null)]
    [InlineData(MaintenanceCommand.Open, 1)]
    public async Task Invalid_or_unavailable_voice_target_never_speaks_or_performs_effects(MaintenanceCommand command, int? hours)
    {
        using var f = new Fixture();
        var action = () => f.Commands.ExecuteReviewedAsync(new(command, hours), RequestOrigin.ActivatedVoice, () => true,
            (_, _, _) => throw new IOException("Unavailable targets must not speak."), TestContext.Current.CancellationToken);
        await action.Should().ThrowAsync<InvalidOperationException>();
        f.Client.Calls.Should().Be(0);
        f.Opener.Versions.Should().BeEmpty();
    }

    [Theory]
    [InlineData("target")]
    [InlineData("origin")]
    [InlineData("eligible")]
    [InlineData("commit-eligible")]
    [InlineData("unknown")]
    [InlineData("dispatcher")]
    public async Task Voice_commit_rechecks_exact_target_origin_and_dispatch_before_effects(string boundary)
    {
        using var f = new Fixture();
        var target = f.State.CaptureCachedTarget();
        if (boundary is "target")
        {
            f.State.PrivacyClosed();
            var read = () => f.State.ReadVoiceAction(new(MaintenanceCommand.NetworkOn), target);
            read.Should().Throw<InvalidOperationException>();
        }
        f.Dispatcher.Skip = boundary is "dispatcher";
        using var activity = HostActivity.BeginRoot(HostRequest.Create(boundary is "origin" ? RequestOrigin.LocalUi
            : RequestOrigin.ActivatedVoice), HostActivityLayer.Application, HostOperation.Request);
        var observations = 0;
        var action = () => f.State.ApplyVoiceActionAsync(
            new(boundary is "unknown" ? MaintenanceCommand.Status : MaintenanceCommand.NetworkOn),
            target, () => boundary is not "eligible" && (boundary is not "commit-eligible" || ++observations < 2),
            () => Task.CompletedTask, TestContext.Current.CancellationToken);
        await action.Should().ThrowAsync<InvalidOperationException>();
        f.State.NetworkEnabled.Should().BeFalse();
    }

    [Theory]
    [InlineData("cancelled")]
    [InlineData("authority")]
    [InlineData("receipt-target")]
    [InlineData("receipt-eligible")]
    [InlineData("after-admission")]
    public async Task Review_lifecycle_never_arms_after_cancellation_or_late_terminal_change(string boundary)
    {
        using var f = new Fixture();
        await f.Commands.ExecuteAsync(MaintenanceCommand.Status, RequestOrigin.LocalUi, () => true, CancellationToken.None);
        using var cancellation = new CancellationTokenSource();
        var eligible = true;
        f.Store.BeforeCommit = record =>
        {
            if (record.State != HostTaskState.Succeeded) { return; }
            if (boundary is "cancelled") { cancellation.Cancel(); }
            if (boundary is "receipt-target") { f.State.PrivacyClosed(); }
            if (boundary is "receipt-eligible") { eligible = false; }
        };
        if (boundary is "authority") { f.Store.BeforeOperation = () => eligible = false; }
        if (boundary is "after-admission") { f.Store.AfterOperation = () => eligible = false; }
        var action = () => f.Commands.ExecuteReviewedAsync(new(MaintenanceCommand.NetworkOn), RequestOrigin.ActivatedVoice,
            () => eligible, (_, _, _) => Task.CompletedTask, cancellation.Token);
        if (boundary is "cancelled") { await action.Should().ThrowAsync<OperationCanceledException>(); }
        else { await action.Should().ThrowAsync<InvalidOperationException>(); }
        f.State.NetworkEnabled.Should().BeFalse();
    }

    [Theory]
    [InlineData("browser")]
    [InlineData("metadata")]
    [InlineData("http")]
    [InlineData("network-eligible")]
    [InlineData("network-admitted")]
    [InlineData("network-revision")]
    [InlineData("browser-eligible")]
    [InlineData("browser-admitted")]
    [InlineData("browser-revision")]
    [InlineData("check-privacy-after-network")]
    [InlineData("check-cancel")]
    [InlineData("mutation-audit")]
    public async Task Voice_effect_failure_and_last_moment_revocation_never_claim_success(string boundary)
    {
        using var f = new Fixture();
        f.State.NetworkEnabled = true;
        await f.State.CheckAsync();
        await f.State.ReviewAsync();
        var command = boundary.StartsWith("browser", StringComparison.Ordinal) ? MaintenanceCommand.Open
            : boundary is "mutation-audit" ? MaintenanceCommand.Interval : MaintenanceCommand.CheckNow;
        var eligible = true;
        using var cancellation = new CancellationTokenSource();
        var request = new MaintenanceCommandParser.Request(command, command == MaintenanceCommand.Interval ? 24 : null);
        if (command == MaintenanceCommand.CheckNow)
        {
            f.Time.Now = f.State.NextCheck!.Value;
            f.Client.Result = f.Client.Success(f.Time.Now);
        }
        await f.Commands.ExecuteReviewedAsync(request, RequestOrigin.ActivatedVoice, () => eligible,
            (_, _, _) => Task.CompletedTask, cancellation.Token);
        if (boundary is "browser") { f.Opener.Failure = new IOException("fixture"); }
        if (boundary is "metadata") { f.Client.Result = new(ReleaseAvailability.Unavailable, "fixture", f.Time.Now); }
        if (boundary is "http") { f.Client.Pending = Task.FromException<ReleaseCheck>(new HttpRequestException("fixture")); }
        var armed = true;
        f.State.PropertyChanged += (_, args) =>
        {
            if (!armed || !string.Equals(args.PropertyName, nameof(f.State.Status), StringComparison.Ordinal)) { return; }
            armed = false;
            if (boundary.EndsWith("-eligible", StringComparison.Ordinal)) { eligible = false; }
            if (boundary.EndsWith("-admitted", StringComparison.Ordinal)) { f.Admitted = false; }
            if (boundary.EndsWith("-revision", StringComparison.Ordinal)) { f.State.PrivacyClosed(); }
            if (boundary is "check-cancel") { cancellation.Cancel(); }
        };
        if (boundary is "mutation-audit")
        {
            f.Audit.BeforeWrite = record =>
            {
                if (record.ActionId is "maintenance.interval" && record.Outcome == SecurityAuditOutcome.Succeeded)
                { throw new InvalidOperationException("fixture"); }
            };
        }
        TaskCompletionSource<ReleaseCheck>? completion = null;
        if (boundary is "check-privacy-after-network")
        {
            completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
            f.Client.Pending = completion.Task;
        }
        var confirming = f.Commands.ExecuteReviewedAsync(new(MaintenanceCommand.Confirm), RequestOrigin.ActivatedVoice,
            () => eligible, (_, _, _) => Task.CompletedTask, cancellation.Token);
        if (completion is not null)
        {
            eligible = false;
            completion.SetResult(f.Client.Success(f.Time.Now));
        }
        var action = () => confirming;
        if (boundary is "check-cancel") { await action.Should().ThrowAsync<OperationCanceledException>(); }
        else if (boundary is "http") { await action.Should().ThrowAsync<HttpRequestException>(); }
        else { await action.Should().ThrowAsync<InvalidOperationException>(); }
        f.Audit.Events.Should().NotContain(item => item.Initiator == SecurityAuditInitiator.VoiceCommand
            && item.Outcome == SecurityAuditOutcome.Succeeded);
    }

    [Theory]
    [InlineData(RequestOrigin.LocalUi)]
    [InlineData(RequestOrigin.ActivatedVoice)]
    public async Task Original_native_typed_and_activated_cached_workflow_uses_same_record_and_no_network_or_browser(RequestOrigin origin)
    {
        using var f = new Fixture();
        var unknown = await f.Commands.ExecuteAsync(MaintenanceCommand.Status, origin, () => true, TestContext.Current.CancellationToken);
        unknown.Should().Contain("Unknown").And.Contain("No successful metadata verification").And.Contain("Production");
        f.Client.Calls.Should().Be(0);
        f.State.NetworkEnabled = true;
        await f.State.CheckAsync();
        var calls = f.Client.Calls;
        var snapshot = f.State.LastVerified;
        var review = await f.Commands.ExecuteAsync(MaintenanceCommand.Review, origin, () => true, TestContext.Current.CancellationToken);
        review.Should().Contain("Canonical cached record: 1").And.Contain(ReleaseFixture.Source)
            .And.Contain("Expected SHA-256").And.Contain("Unsigned POC").And.Contain("separate exact native approval");
        f.State.CanOpen.Should().BeTrue();
        var snooze = await f.Commands.ExecuteAsync(MaintenanceCommand.Snooze, origin, () => true, TestContext.Current.CancellationToken);
        snooze.Should().Contain("24 hours in this run").And.Contain("No approval or security prompt changed");
        f.State.LastVerified.Should().BeSameAs(snapshot);
        f.Client.Calls.Should().Be(calls);
        f.Opener.Versions.Should().BeEmpty();
        f.Store.LastRequest!.Origin.Should().Be(origin);
        f.Store.Authority!.SessionId.Should().Be(f.Store.LastRequest.SessionId);
        f.Audit.Events.Should().Contain(item => item.ActionId == "maintenance.snooze"
            && item.CorrelationId == f.Store.LastRequest.RequestId.Value && item.Outcome == SecurityAuditOutcome.Succeeded);
        f.Store.Tasks.Last().State.Should().Be(HostTaskState.Succeeded);
        await f.Commands.DisposeAsync();
        await f.Commands.DisposeAsync();
        var disposed = () => f.Commands.ExecuteAsync(MaintenanceCommand.Status, origin, () => true, CancellationToken.None);
        await disposed.Should().ThrowAsync<ObjectDisposedException>();
    }

    [Theory]
    [InlineData("origin")]
    [InlineData("ambient")]
    [InlineData("invalid")]
    [InlineData("unknown-command")]
    [InlineData("unavailable")]
    [InlineData("cancel")]
    public async Task No_synthetic_ambient_model_or_unadmitted_authority(string denial)
    {
        using var f = new Fixture();
        using var token = new CancellationTokenSource();
        if (denial is "cancel") { token.Cancel(); }
        using var activity = denial is "ambient"
            ? HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request) : null;
        var action = () => f.Commands.ExecuteAsync(denial is "invalid" ? MaintenanceCommand.Invalid
            : denial is "unknown-command" ? (MaintenanceCommand)99 : MaintenanceCommand.Status,
            denial is "origin" ? RequestOrigin.HostSystem : RequestOrigin.LocalUi, () => denial is not "unavailable", token.Token);
        if (denial is "cancel") { await action.Should().ThrowAsync<OperationCanceledException>(); }
        else { await action.Should().ThrowAsync<InvalidOperationException>(); }
        f.Client.Calls.Should().Be(0);
        f.Opener.Versions.Should().BeEmpty();
        f.Store.LastRequest.Should().BeNull();
        await f.Commands.DisposeAsync();
    }

    [Theory]
    [InlineData("create")]
    [InlineData("create-receipt")]
    [InlineData("receipt")]
    [InlineData("generation")]
    [InlineData("ended")]
    [InlineData("foreign-session")]
    [InlineData("channel")]
    [InlineData("privacy")]
    [InlineData("eligibility")]
    [InlineData("cancel")]
    public async Task Durable_failure_generation_target_and_late_admission_never_return_success(string failure)
    {
        using var f = new Fixture();
        using var cancellation = new CancellationTokenSource();
        var eligible = true;
        if (failure is "create") { f.Store.CreateFailure = new IOException("fixture"); }
        if (failure is "create-receipt") { f.Store.FailTerminal = true; }
        if (failure is not ("create" or "create-receipt"))
        {
            await f.Commands.ExecuteAsync(MaintenanceCommand.Status, RequestOrigin.LocalUi, () => true, CancellationToken.None);
        }
        if (failure is "receipt") { f.Store.FailTerminal = true; }
        f.Store.BeforeOperation = () =>
        {
            switch (failure)
            {
                case "generation": f.Store.Authority = f.Store.Authority! with { Generation = new(2) }; break;
                case "ended": f.Store.Authority = f.Store.Authority! with { IsActive = false }; break;
                case "foreign-session": f.Store.Authority = f.Store.Authority! with { SessionId = new(Guid.NewGuid()) }; break;
                case "channel": f.State.Channel = ReleaseChannel.Preview; break;
                case "privacy": f.State.PrivacyClosed(); break;
                case "eligibility": eligible = false; break;
                case "cancel": cancellation.Cancel(); break;
            }
        };
        var action = () => f.Commands.ExecuteAsync(MaintenanceCommand.Status, RequestOrigin.LocalUi, () => eligible, cancellation.Token);
        if (failure is "cancel") { await action.Should().ThrowAsync<OperationCanceledException>(); }
        else if (failure is "create" or "create-receipt" or "receipt") { await action.Should().ThrowAsync<IOException>(); }
        else { await action.Should().ThrowAsync<InvalidOperationException>(); }
        if (failure is "create" or "create-receipt" or "receipt")
        {
            f.Store.FailTerminal = false;
            var retry = () => f.Commands.ExecuteAsync(MaintenanceCommand.Status, RequestOrigin.LocalUi, () => true, CancellationToken.None);
            await retry.Should().ThrowAsync<InvalidOperationException>();
        }
        f.Opener.Versions.Should().BeEmpty();
        await f.Commands.DisposeAsync();
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("stale")]
    [InlineData("not-reviewed")]
    [InlineData("not-available")]
    [InlineData("error")]
    public async Task Snooze_targets_only_fresh_reviewed_available_notice_and_cached_status_is_truthful(string state)
    {
        using var f = new Fixture();
        if (state is not "unknown")
        {
            f.State.NetworkEnabled = true;
            if (state is "not-available")
            {
                f.Client.Result = f.Client.Success(f.Time.Now) with { Status = ReleaseAvailability.UpToDate };
            }
            await f.State.CheckAsync();
            if (state is not "not-reviewed") { await f.State.ReviewAsync(); }
            if (state is "stale") { f.Time.Now = f.Time.Now.AddHours(6); }
            if (state is "error")
            {
                f.Time.Now = f.State.NextCheck!.Value;
                f.Client.Result = new(ReleaseAvailability.Unavailable, "fixture metadata failure", f.Time.Now);
                await f.State.CheckAsync();
            }
        }
        var calls = f.Client.Calls;
        var action = () => f.Commands.ExecuteAsync(MaintenanceCommand.Snooze, RequestOrigin.LocalUi, () => true, CancellationToken.None);
        await action.Should().ThrowAsync<InvalidOperationException>();
        var output = await f.Commands.ExecuteAsync(MaintenanceCommand.Status, RequestOrigin.LocalUi, () => true, CancellationToken.None);
        if (state is "unknown") { output.Should().Contain("Unknown"); }
        if (state is "stale" or "error") { output.Should().Contain("stale"); }
        if (state is "error") { output.Should().Contain("Unavailable").And.Contain("failure"); }
        f.Audit.Events.Should().Contain(item => item.ActionId == "maintenance.snooze" && item.Outcome == SecurityAuditOutcome.Denied);
        f.Client.Calls.Should().Be(calls);
        f.Opener.Versions.Should().BeEmpty();
        await f.Commands.DisposeAsync();
    }

    [Fact]
    public async Task Exact_cached_record_identity_is_not_version_title_or_trace_identity()
    {
        using var f = new Fixture();
        f.State.NetworkEnabled = true;
        await f.State.CheckAsync();
        var original = f.State.LastVerified!;
        f.Store.BeforeOperation = () =>
        {
            f.Time.Now = f.State.NextCheck!.Value;
            f.Client.Result = original with { AttemptedAt = f.Time.Now, VerifiedAt = f.Time.Now };
            f.State.CheckAsync().IsCompletedSuccessfully.Should().BeTrue();
        };
        var action = () => f.Commands.ExecuteAsync(MaintenanceCommand.Review, RequestOrigin.LocalUi, () => true, CancellationToken.None);
        await action.Should().ThrowAsync<InvalidOperationException>();
        f.State.CanOpen.Should().BeFalse();
        await f.Commands.DisposeAsync();
    }

    [Theory]
    [InlineData(SecurityAuditOutcome.Requested)]
    [InlineData(SecurityAuditOutcome.Succeeded)]
    public async Task Required_audit_failure_cannot_mutate_review_or_snooze_or_claim_success(SecurityAuditOutcome failing)
    {
        using var f = new Fixture();
        f.State.NetworkEnabled = true;
        await f.State.CheckAsync();
        f.Audit.BeforeWrite = record =>
        {
            if (record.ActionId is "maintenance.review" && record.Outcome == failing) { throw new IOException("required audit fixture"); }
        };
        var action = () => f.Commands.ExecuteAsync(MaintenanceCommand.Review, RequestOrigin.LocalUi, () => true, CancellationToken.None);
        await action.Should().ThrowAsync<IOException>();
        f.State.CanOpen.Should().BeFalse();
        f.Audit.Events.Should().NotContain(item => item.ActionId == "maintenance.review" && item.Outcome == SecurityAuditOutcome.Succeeded);
        f.Audit.BeforeWrite = null;
        await f.State.ReviewAsync();
        f.Audit.BeforeWrite = record =>
        {
            if (record.ActionId is "maintenance.snooze" && record.Outcome == failing) { throw new IOException("required audit fixture"); }
        };
        var snooze = () => f.Commands.ExecuteAsync(MaintenanceCommand.Snooze, RequestOrigin.LocalUi, () => true, CancellationToken.None);
        await snooze.Should().ThrowAsync<IOException>();
        f.State.Status.Should().NotContain("snoozed");
        await f.Commands.DisposeAsync();
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("review")]
    [InlineData("age")]
    [InlineData("request")]
    [InlineData("invalid")]
    [InlineData("unknown")]
    public async Task Internal_cached_transition_rejects_foreign_lookalike_or_unregistered_target(string boundary)
    {
        using var f = new Fixture();
        using var other = new Fixture();
        var request = HostRequest.Create(RequestOrigin.LocalUi);
        using var activity = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
        var target = f.State.CaptureCachedTarget();
        if (boundary is "owner") { target = other.State.CaptureCachedTarget(); }
        if (boundary is "review") { target = target with { Reviewed = new(ReleaseAvailability.Unknown, "lookalike", f.Time.Now) }; }
        if (boundary is "age") { target = target with { Stale = !target.Stale }; }
        var apply = () => f.State.ApplyCached(boundary is "invalid" ? MaintenanceCommand.Invalid
                : boundary is "unknown" ? (MaintenanceCommand)99 : MaintenanceCommand.Status,
            target, boundary is "request" ? HostRequest.Create(RequestOrigin.LocalUi) : request, () => true, CancellationToken.None);
        apply.Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData("admission")]
    [InlineData("cancel")]
    public async Task Admission_changes_after_cache_observation_are_not_terminal_receipts(string boundary)
    {
        using var f = new Fixture();
        using var cancellation = new CancellationTokenSource();
        var eligible = true;
        f.Store.AfterOperation = () =>
        {
            if (boundary is "cancel") { cancellation.Cancel(); }
            else { eligible = false; }
        };
        var action = () => f.Commands.ExecuteAsync(MaintenanceCommand.Status, RequestOrigin.LocalUi, () => eligible, cancellation.Token);
        if (boundary is "cancel") { await action.Should().ThrowAsync<OperationCanceledException>(); }
        else { await action.Should().ThrowAsync<InvalidOperationException>(); }
        f.Store.Tasks.Last().State.Should().Be(HostTaskState.Failed);
        await f.Commands.DisposeAsync();
    }

    [Theory]
    [InlineData("privacy")]
    [InlineData("cancel")]
    public async Task Requested_audit_cannot_hold_a_stale_commit_or_cancelled_target(string boundary)
    {
        using var f = new Fixture();
        using var cancellation = new CancellationTokenSource();
        f.State.NetworkEnabled = true;
        await f.State.CheckAsync();
        f.Audit.BeforeWrite = record =>
        {
            if (record.ActionId is "maintenance.review" && record.Outcome == SecurityAuditOutcome.Requested)
            {
                if (boundary is "cancel") { cancellation.Cancel(); }
                else { f.State.PrivacyClosed(); }
            }
        };
        var action = () => f.Commands.ExecuteAsync(MaintenanceCommand.Review, RequestOrigin.LocalUi, () => true, cancellation.Token);
        if (boundary is "cancel") { await action.Should().ThrowAsync<OperationCanceledException>(); }
        else { await action.Should().ThrowAsync<InvalidOperationException>(); }
        f.State.CanOpen.Should().BeFalse();
        await f.Commands.DisposeAsync();
    }

    [Fact]
    public async Task Requested_audit_change_after_readiness_but_before_commit_is_revalidated()
    {
        using var f = new Fixture();
        f.State.NetworkEnabled = true;
        await f.State.CheckAsync();
        var eligible = true;
        f.Audit.BeforeWrite = record =>
        {
            if (record.ActionId is "maintenance.review" && record.Outcome == SecurityAuditOutcome.Requested) { eligible = false; }
        };
        var action = () => f.Commands.ExecuteAsync(MaintenanceCommand.Review, RequestOrigin.LocalUi,
            () => eligible, CancellationToken.None);
        await action.Should().ThrowAsync<InvalidOperationException>();
        f.State.CanOpen.Should().BeFalse();
        await f.Commands.DisposeAsync();
    }

    [Fact]
    public async Task Unbound_native_review_and_invalid_native_state_provide_explicit_recovery()
    {
        using var f = new Fixture();
        using var unbound = new Kora.Application.Maintenance.MaintenanceViewModel(f.Client,
            new AssemblyApplicationInfo(() => "1.0.0"), ReleaseArchitecture.X64, f.Opener, f.Time,
            new Dispatcher(), f.Audit, Microsoft.Extensions.Logging.Abstractions.NullLogger<Kora.Application.Maintenance.MaintenanceViewModel>.Instance);
        await unbound.ReviewAsync();
        unbound.Status.Should().Contain("outcome is unknown").And.Contain("failed");
        f.Audit.BeforeWrite = record =>
        {
            if (record.ActionId is "maintenance.network" && record.Outcome == SecurityAuditOutcome.Succeeded)
            {
                throw new InvalidDataException("fixture invalid native state");
            }
        };
        f.State.NetworkEnabled = true;
        f.State.Status.Should().Contain("failed");
        f.Audit.Events.Should().Contain(record => record.ActionId == "maintenance.network" && record.Outcome == SecurityAuditOutcome.Failed);
        f.Audit.BeforeWrite = null;
        await f.Commands.DisposeAsync();
    }

    [Fact]
    public async Task Disposal_cancels_active_and_waiting_admission_without_late_success_or_replay()
    {
        using var f = new Fixture();
        var pending = new TaskCompletionSource<Kora.Core.Authorization.WorkSessionAuthorization>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Store.PendingCreation = pending.Task;
        var active = f.Commands.ExecuteAsync(MaintenanceCommand.Status, RequestOrigin.LocalUi, () => true, CancellationToken.None);
        var waiting = f.Commands.ExecuteAsync(MaintenanceCommand.Status, RequestOrigin.LocalUi, () => true, CancellationToken.None);
        var disposing = f.Commands.DisposeAsync().AsTask();
        Func<Task> observeActive = () => active;
        Func<Task> observeWaiting = () => waiting;
        await observeActive.Should().ThrowAsync<OperationCanceledException>();
        await observeWaiting.Should().ThrowAsync<OperationCanceledException>();
        await disposing;
        pending.SetResult(f.Store.Authority!);
        f.Store.LastRequest.Should().BeNull();
        f.Audit.Events.Should().BeEmpty();
        f.Client.Calls.Should().Be(0);
    }

    [Theory]
    [InlineData("disposed")]
    [InlineData("busy")]
    [InlineData("admission")]
    [InlineData("owner")]
    [InlineData("revision")]
    [InlineData("channel")]
    [InlineData("result")]
    [InlineData("review")]
    [InlineData("age")]
    public void Receipt_requires_each_current_host_and_exact_cache_binding(string boundary)
    {
        using var f = new Fixture();
        using var other = new Fixture();
        var target = f.State.CaptureCachedTarget();
        f.State.IsCachedTargetCurrent(target, MaintenanceCommand.Status).Should().BeTrue();
        switch (boundary)
        {
            case "disposed": f.State.Dispose(); break;
            case "busy": typeof(Kora.Application.Maintenance.MaintenanceViewModel)
                .GetField("busy", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .SetValue(f.State, true); break;
            case "admission": f.Admitted = false; break;
            case "owner": target = other.State.CaptureCachedTarget(); break;
            case "revision": target = target with { Revision = target.Revision + 1 }; break;
            case "channel": target = target with { Channel = ReleaseChannel.Preview }; break;
            case "result": target = target with { Result = new(ReleaseAvailability.Unknown, "foreign", f.Time.Now) }; break;
            case "review": target = target with { Reviewed = new(ReleaseAvailability.Unknown, "lookalike", f.Time.Now) }; break;
            case "age": target = target with { Stale = !target.Stale }; break;
        }
        f.State.IsCachedTargetCurrent(target, MaintenanceCommand.Status).Should().BeFalse();
    }

    [Fact]
    public async Task Cached_asset_collection_is_immutable_and_does_not_borrow_provider_collection_authority()
    {
        using var f = new Fixture();
        var raw = f.Client.Success(f.Time.Now);
        var assets = raw.Release!.Assets.ToArray();
        f.Client.Result = raw with { Release = raw.Release with { Assets = assets } };
        f.State.NetworkEnabled = true;
        await f.State.CheckAsync();
        assets[0] = assets[0] with { Sha256 = new string('c', 64) };
        var output = await f.Commands.ExecuteAsync(MaintenanceCommand.Review, RequestOrigin.LocalUi, () => true, CancellationToken.None);
        output.Should().Contain(new string('b', 64)).And.NotContain(new string('c', 64));
        var edit = () => ((IList<ReleaseAsset>)f.State.LastVerified!.Release!.Assets)[0] = assets[0];
        edit.Should().Throw<NotSupportedException>();
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Native_cached_admission_is_separate_from_network_consent_and_requires_both_current_gates(bool host, bool native)
    {
        using var f = new Fixture();
        f.State.NetworkEnabled = true;
        await f.State.CheckAsync();
        var calls = f.Client.Calls;
        f.State.BindCachedCommands(f.Commands, () => native);
        f.Admitted = host;
        await f.State.ReviewAsync();
        f.State.CanOpen.Should().Be(host && native);
        f.State.NetworkEnabled.Should().BeTrue();
        f.Client.Calls.Should().Be(calls);
        f.Opener.Versions.Should().BeEmpty();
    }

    [Theory]
    [InlineData(MaintenanceCommand.Review)]
    [InlineData(MaintenanceCommand.Snooze)]
    public async Task Closure_during_terminal_audit_does_not_publish_stale_cached_success(MaintenanceCommand command)
    {
        using var f = new Fixture();
        f.State.NetworkEnabled = true;
        await f.State.CheckAsync();
        if (command == MaintenanceCommand.Snooze) { await f.State.ReviewAsync(); }
        f.Audit.BeforeWrite = record =>
        {
            if (record.ActionId.StartsWith("maintenance.", StringComparison.Ordinal)
                && record.Outcome == SecurityAuditOutcome.Succeeded) { f.State.PrivacyClosed(); }
        };
        var action = () => f.Commands.ExecuteAsync(command, RequestOrigin.LocalUi, () => true, CancellationToken.None);
        await action.Should().ThrowAsync<InvalidOperationException>();
        f.State.CanOpen.Should().BeFalse();
        f.State.Status.Should().Contain("Unknown");
    }

    [Theory]
    [InlineData("admission")]
    [InlineData("target")]
    [InlineData("cancel")]
    public async Task Terminal_receipt_io_revalidates_channel_target_and_cancellation_without_rewriting_success(string boundary)
    {
        using var f = new Fixture();
        using var cancellation = new CancellationTokenSource();
        var eligible = true;
        await f.Commands.ExecuteAsync(MaintenanceCommand.Status, RequestOrigin.LocalUi, () => true, CancellationToken.None);
        f.Store.BeforeCommit = record =>
        {
            if (record.State != HostTaskState.Succeeded) { return; }
            if (boundary is "cancel") { cancellation.Cancel(); }
            else if (boundary is "target") { f.State.PrivacyClosed(); }
            else { eligible = false; }
        };
        var action = () => f.Commands.ExecuteAsync(MaintenanceCommand.Status, RequestOrigin.LocalUi, () => eligible, cancellation.Token);
        if (boundary is "cancel") { await action.Should().ThrowAsync<OperationCanceledException>(); }
        else { await action.Should().ThrowAsync<InvalidOperationException>(); }
        f.Store.Tasks.Last().State.Should().Be(HostTaskState.Succeeded);
    }

    [Theory]
    [InlineData(MaintenanceCommand.Status)]
    [InlineData(MaintenanceCommand.Review)]
    [InlineData(MaintenanceCommand.Snooze)]
    public async Task Oversized_complete_cached_output_is_rejected_before_any_successful_mutation(MaintenanceCommand command)
    {
        using var f = new Fixture();
        f.Client.Result = f.Client.Success(f.Time.Now);
        if (command == MaintenanceCommand.Status)
        {
            f.Client.Result = f.Client.Result with { Reason = new string('x', MaintenanceCommandParser.MaximumOutputLength) };
        }
        else
        {
            f.Client.Result = f.Client.Result with
            {
                Release = f.Client.Result.Release! with { SourceRevision = new string('a', MaintenanceCommandParser.MaximumOutputLength) },
            };
        }
        f.State.NetworkEnabled = true;
        await f.State.CheckAsync();
        if (command == MaintenanceCommand.Snooze)
        {
            var request = HostRequest.Create(RequestOrigin.LocalUi);
            using var activity = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
            typeof(Kora.Application.Maintenance.MaintenanceViewModel)
                .GetField("reviewed", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .SetValue(f.State, f.State.LastVerified);
        }
        var action = () => f.Commands.ExecuteAsync(command, RequestOrigin.LocalUi, () => true, CancellationToken.None);
        await action.Should().ThrowAsync<InvalidDataException>();
        f.Audit.Events.Should().NotContain(record => (string.Equals(record.ActionId, "maintenance.review", StringComparison.Ordinal)
                || string.Equals(record.ActionId, "maintenance.snooze", StringComparison.Ordinal))
            && record.Outcome == SecurityAuditOutcome.Succeeded);
        if (command == MaintenanceCommand.Snooze)
        {
            f.Audit.Events.Should().Contain(record => record.ActionId == "maintenance.snooze" && record.Outcome == SecurityAuditOutcome.Failed);
            f.State.Status.Should().NotContain("snoozed");
        }
    }

    [Fact]
    public async Task Failed_terminal_audit_does_not_restore_private_cache_after_a_concurrent_closure()
    {
        using var f = new Fixture();
        f.State.NetworkEnabled = true;
        await f.State.CheckAsync();
        f.Audit.BeforeWrite = record =>
        {
            if (record.ActionId is "maintenance.review" && record.Outcome == SecurityAuditOutcome.Succeeded)
            {
                f.State.CanReview.Should().BeFalse();
                f.State.CanOpen.Should().BeFalse();
                f.State.Status.Should().Contain("commit is pending");
                f.State.PrivacyClosed();
                throw new IOException("fixture");
            }
        };
        var action = () => f.Commands.ExecuteAsync(MaintenanceCommand.Review, RequestOrigin.LocalUi, () => true, CancellationToken.None);
        await action.Should().ThrowAsync<IOException>();
        f.State.Status.Should().Contain("Unknown");
        f.State.CanOpen.Should().BeFalse();
    }

    [Fact]
    public async Task Durable_maintenance_activities_use_host_session_and_never_incoming_trace_identity_or_baggage()
    {
        using var f = new Fixture();
        var stopped = new List<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = stopped.Add,
        };
        ActivitySource.AddActivityListener(listener);
        using var incoming = new Activity("untrusted").SetParentId("00-11111111111111111111111111111111-1111111111111111-01").Start();
        incoming.AddBaggage("user.text", "foreign");
        await f.Commands.ExecuteAsync(MaintenanceCommand.Status, RequestOrigin.LocalUi, () => true, CancellationToken.None);
        await f.Commands.ExecuteAsync(MaintenanceCommand.Status, RequestOrigin.ActivatedVoice, () => true, CancellationToken.None);
        var roots = stopped.Where(activity => string.Equals(activity.OperationName, "session.request", StringComparison.Ordinal)).ToArray();
        roots.Should().HaveCount(2);
        roots.Should().OnlyContain(activity => activity.ParentSpanId == default
            && activity.TraceId != incoming.TraceId && !activity.Baggage.Any());
        roots.Select(activity => activity.GetTagItem("kora.session.id")).Should().OnlyContain(value => Equals(value, f.Store.Authority!.SessionId.Value));
        roots.Should().OnlyContain(activity => activity.Status == ActivityStatusCode.Ok);
        f.Store.Tasks.Last().Request.SessionId.Should().Be(f.Store.Authority!.SessionId);
    }

    [Theory]
    [InlineData(MaintenanceCommand.Status)]
    [InlineData(MaintenanceCommand.Review)]
    public async Task Expiry_during_terminal_receipt_cannot_return_a_fresh_cached_claim(MaintenanceCommand command)
    {
        using var f = new Fixture();
        f.State.NetworkEnabled = true;
        await f.State.CheckAsync();
        await f.Commands.ExecuteAsync(MaintenanceCommand.Status, RequestOrigin.LocalUi, () => true, CancellationToken.None);
        f.Store.BeforeCommit = record =>
        {
            if (record.State == HostTaskState.Succeeded) { f.Time.Now = f.Time.Now.AddHours(6); }
        };
        var action = () => f.Commands.ExecuteAsync(command, RequestOrigin.LocalUi, () => true, CancellationToken.None);
        await action.Should().ThrowAsync<InvalidOperationException>();
        f.State.IsStale.Should().BeTrue();
        f.State.CanOpen.Should().BeFalse();
        f.Store.BeforeCommit = null;
        var freshRequest = await f.Commands.ExecuteAsync(MaintenanceCommand.Status, RequestOrigin.LocalUi, () => true, CancellationToken.None);
        freshRequest.Should().Contain("stale");
    }
}

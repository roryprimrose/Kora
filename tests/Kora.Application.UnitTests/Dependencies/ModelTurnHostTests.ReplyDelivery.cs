using AwesomeAssertions;

using Kora.Application.Hosting;
using Kora.Core.Automations;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Storage;
using Kora.Core.Tools;
using Kora.Core.Voice;

namespace Kora.Application.UnitTests.Dependencies;

public sealed partial class ModelTurnHostTests
{
    [Fact]
    public async Task Only_the_live_visibility_turn_suppresses_automatic_presentation()
    {
        using var f = new Fixture();
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfilePreferences.Value = new(ProviderService.Local, [Profile()]);
        using var root = f.Root();
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        host.BindVisibility((action, current, _) =>
            Task.FromResult(current() && action == Kora.Core.Commands.SurfaceVisibility.HidePresence));
        f.Adapter.OnTool = async invoke =>
            (await invoke(SurfaceVisibilityTool.Id, """{"action":"hide-presence"}""", Token))
                .Outcome.Should().Be(CapabilityOutcome.Succeeded);
        var receipt = await service.SubmitAsync(new(f.Session, null), "Please hide the dots for now", static () => true, Token);
        receipt.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        receipt.VisibilityRequested.Should().BeTrue();
        receipt.Message.Observations.Should().BeNull();
    }

    [Theory]
    [InlineData("answer", 0)]
    [InlineData("Check the oven", 0)]
    public async Task ScheduledNoticeIsRecordedWithoutAnAutomaticReplyDelivery(string notice, int deliveries)
    {
        using var f = new Fixture();
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        var dispatcher = new AutomationDispatcher(service, new ScheduleOwner(), f.ProfileCatalogue, host, f.Time);
        CapabilityReply? observed = null;
        f.Adapter.OnTool = async invoke => observed = await invoke(NotifyUserTool.Id,
            "{\"message\":\"" + notice + "\"}", Token);
        (await dispatcher.DispatchAsync(ScheduledRequest(), Bound, Token)).Status.Should().Be(AutomationRunStatus.Completed);
        observed!.Outcome.Should().Be(CapabilityOutcome.Succeeded);
        f.Notices.Should().Equal(notice);
        f.Deliveries.Should().HaveCount(deliveries);
    }

    [Theory]
    [InlineData(ResponseOutputMode.Hybrid, false, null, 2)]
    [InlineData(ResponseOutputMode.VisualOnly, false, null, 0)]
    [InlineData(ResponseOutputMode.Hybrid, true, null, 0)]
    [InlineData(ResponseOutputMode.Hybrid, false, "answer", 0)]
    public async Task ReviewedTaskOutputRecordsReplyDeliveryAndReportsAnUnconfirmedRecord(ResponseOutputMode configured,
        bool deliveryFails, string? notice, int deliveries)
    {
        using var f = new Fixture();
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfilePreferences.Value = new(ProviderService.Local, [Profile()]);
        if (deliveryFails) { f.DeliveryFault = new IOException("delivery unavailable"); }
        using var root = f.Root();
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        var output = new TaskResponseOutputReview(TaskResponseMode.Inherit, configured, () => true,
            (_, _, _, _) => Task.CompletedTask);
        if (notice is not null)
        {
            f.Adapter.OnTool = async invoke => (await invoke(NotifyUserTool.Id, "{\"message\":\"" + notice + "\"}", Token))
                .Outcome.Should().Be(CapabilityOutcome.Succeeded);
        }
        var receipt = await service.SubmitAsync(new(f.Session, null), "original", static () => true, Token, taskOutput: output);
        receipt.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        f.Deliveries.Should().HaveCount(deliveries);
        if (deliveries > 0) { f.Deliveries[0].Should().Be(ReplyDelivery.Uncertain); }
        output.RepeatsNotice.Should().Be(notice is not null);
        if (deliveryFails) { output.Status.Should().Be("Playback couldn't be confirmed. Check the answer in Sessions."); }
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    [InlineData(null, 0)]
    public async Task VoiceRoutedAnswerWithoutASpeakerRecordsSuppressedDelivery(bool? voiceExpected, int deliveries)
    {
        using var f = new Fixture(RequestOrigin.ActivatedVoice);
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfilePreferences.Value = new(ProviderService.Local, [Profile()]);
        using var root = f.Root();
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        service.BindTaskResponseOutput((mode, _) => throw new InvalidOperationException("No output review."),
            voiceExpected is { } expected ? () => expected : null);
        var receipt = await service.SubmitAsync(new(f.Session, null), "original", static () => true, Token,
            origin: RequestOrigin.ActivatedVoice);
        receipt.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        f.Deliveries.Should().HaveCount(deliveries);
        if (deliveries > 0) { f.Deliveries[0].Should().Be(ReplyDelivery.Suppressed); }
    }

    [Theory]
    [InlineData("unavailable", "scheduled-review-unavailable", AutomationRunStatus.Completed)]
    [InlineData("unmanaged", "scheduled-review-retired", AutomationRunStatus.Uncertain)]
    [InlineData("revoked", "scheduled-review-retired", AutomationRunStatus.Uncertain)]
    public async Task ScheduledReviewToolNeverProceedsWithoutLivePrivateManagement(string fault, string reason,
        AutomationRunStatus status)
    {
        using var fixture = new MetadataOperationFixture();
        var f = fixture.F;
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host, metadataTool: fixture.Tool);
        var owner = new ScheduleOwner();
        owner.Wait = _ =>
        {
            if (string.Equals(fault, "revoked", StringComparison.Ordinal))
            {
                owner.CanManage = true;
                f.OnRead = () => f.ControlRevision++;
            }
            return Task.FromResult(!string.Equals(fault, "unavailable", StringComparison.Ordinal));
        };
        var dispatcher = new AutomationDispatcher(service, owner, f.ProfileCatalogue, host, f.Time);
        CapabilityReply? observed = null;
        f.Adapter.OnTool = async invoke => observed = await invoke(SessionMetadataTool.Id, "{}", Token);
        (await dispatcher.DispatchAsync(ScheduledRequest(), Bound, Token)).Status.Should().Be(status);
        observed!.Outcome.Should().Be(CapabilityOutcome.Denied);
        observed.Reason.Should().Be(reason);
        host.IsQuiescent.Should().BeTrue();
    }

    [Fact]
    public async Task ScheduledOriginCannotUseTheOrdinaryAdmissionRoute()
    {
        using var f = new Fixture(RequestOrigin.Scheduled);
        using var root = f.Root();
        var admission = await f.Host.AdmitAsync(ModelProviderSelection.OllamaCandidate, f.Context(), Token);
        admission.Turn.Should().BeNull();
        admission.Result.Reason.Should().Be(ModelTurnReason.HostContextRequired);
    }

    private sealed partial class Fixture : ISessionAttentionStore
    {
        internal List<string> Notices { get; } = [];
        internal List<ReplyDelivery> Deliveries { get; } = [];
        internal Exception? DeliveryFault { get; set; }

        public ValueTask<IReadOnlyList<SessionAttentionItem>> ReadAttentionAsync(CancellationToken token) =>
            ValueTask.FromResult<IReadOnlyList<SessionAttentionItem>>([]);

        public ValueTask<SessionAttentionContent> ReadAttentionContentAsync(SessionAttentionItem item, CancellationToken token) =>
            throw new NotSupportedException();

        public ValueTask<bool> RecordNoticeAsync(ModelTurnProvenance execution, HostRevision generation, string message,
            Func<bool> admitted, CancellationToken token)
        {
            if (!admitted()) { return ValueTask.FromResult(false); }
            Notices.Add(message);
            return ValueTask.FromResult(true);
        }

        public ValueTask RecordDeliveryAsync(ConversationMessage message, ReplyDelivery delivery, CancellationToken token)
        {
            if (DeliveryFault is { } fault) { throw fault; }
            Deliveries.Add(delivery);
            return ValueTask.CompletedTask;
        }

        public ValueTask<bool> ChangeAttentionAsync(HostRequest control, SessionAttentionItem item, SessionAttentionAction action,
            Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
    }
}

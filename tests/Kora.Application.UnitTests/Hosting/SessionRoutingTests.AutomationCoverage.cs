using AwesomeAssertions;

using Kora.Application.Hosting;
using Kora.Core.Automations;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Storage;

namespace Kora.Application.UnitTests.Hosting;

public sealed partial class SessionRoutingTests
{
    [Fact]
    public async Task AutomationListDescribesEachAutomationsNextStep()
    {
        var f = new Fixture();
        var scheduler = new Scheduler { Entries = [] };
        await using var service = scheduler.Bind(f);
        (await Turn(service, "List automations", null)).Text.Should().StartWith("You have no automations.");
        var entry = scheduler.Entry;
        scheduler.Entries =
        [
            entry with { Draft = entry.Draft with { Name = "Paused" }, Paused = true, NextUtc = null },
            entry with { Draft = entry.Draft with { Name = "Missed" }, MissedUtc = entry.NextUtc },
            entry with { Draft = entry.Draft with { Name = "Ended" }, NextUtc = null },
        ];
        (await Turn(service, "List automations", null)).Text.Should().Contain("Paused: paused")
            .And.Contain("Missed: missed a run").And.Contain("Ended: no future run");
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("duplicate")]
    [InlineData("no model")]
    [InlineData("credential")]
    [InlineData("paused skip")]
    [InlineData("no run to skip")]
    public async Task AutomationReviewRefusesChangesItCannotDescribeExactly(string reason)
    {
        var f = new Fixture();
        var scheduler = new Scheduler();
        await using var service = scheduler.Bind(f);
        var entry = scheduler.Entry;
        var text = "Skip automation Builds";
        switch (reason)
        {
            case "missing": text = "Pause automation Other"; break;
            case "duplicate": scheduler.Entries = [entry, entry with { Id = Guid.NewGuid() }]; break;
            case "no model": scheduler.Resolved = null; text = "Do XYZ at 9am on weekdays"; break;
            case "credential": text = "Use password=synthetic-value-123 at 9am on weekdays"; break;
            case "paused skip": scheduler.Entries = [entry with { Paused = true, NextUtc = null }]; break;
            default: scheduler.Entries = [entry with { NextUtc = null }]; break;
        }
        var reply = await Turn(service, text, null);
        reply.Success.Should().BeFalse();
        reply.Review.Should().BeNull();
        scheduler.Applied.Should().BeEmpty();
    }

    [Fact]
    public async Task AutomationReviewDescribesPausedEditsAndMissedSkips()
    {
        var f = new Fixture();
        var scheduler = new Scheduler();
        await using var service = scheduler.Bind(f);
        var entry = scheduler.Entry;
        scheduler.Entries = [entry with { Paused = true, NextUtc = null }];
        (await Turn(service, "Edit automation Builds to Check tests at 9am on weekdays", null)).Text
            .Should().Contain("stays paused until you resume it");
        scheduler.Entries = [entry with { MissedUtc = entry.NextUtc }];
        (await Turn(service, "Skip automation Builds", null)).Review!.Action.Should().Be(AutomationAction.Skip);
    }

    [Theory]
    [InlineData("invalid")]
    [InlineData("passed")]
    [InlineData("unsupported")]
    public async Task AutomationReviewFailsClosedForMalformedOrUnknownChanges(string reason)
    {
        var f = new Fixture();
        var scheduler = new Scheduler();
        await using var service = scheduler.Bind(f);
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request);
        var input = service.Capture("List automations", null, RequestOrigin.LocalUi)!;
        AutomationConversationCommand command = reason switch
        {
            "invalid" => new AutomationConversationCommand.Change(AutomationAction.Create, "Report", "Report",
                new(AutomationFrequency.Daily, TimeZoneInfo.Utc.Id)),
            "passed" => new AutomationConversationCommand.Change(AutomationAction.Create, "Report", "Report",
                new(AutomationFrequency.Once, TimeZoneInfo.Utc.Id, scheduler.Time.Now.AddMinutes(-1))),
            _ => new AutomationConversationCommand.Change((AutomationAction)99, "Builds"),
        };
        var execute = () => service.Execute(input with { Command = command }, static () => true, Token);
        if (reason is "unsupported")
        {
            await execute.Should().ThrowAsync<InvalidOperationException>().WithMessage("Unsupported automation change.");
        }
        else
        {
            (await execute()).Success.Should().BeFalse();
        }
        scheduler.Applied.Should().BeEmpty();
    }

    [Fact]
    public async Task AutomationRejectsAnUnknownRequestKind()
    {
        var f = new Fixture();
        await using var service = new Scheduler().Bind(f);
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request);
        var input = service.Capture("List automations", null, RequestOrigin.LocalUi)!;
        var execute = () => service.Execute(input with { Command = new UnknownCommand() }, static () => true, Token);
        await execute.Should().ThrowAsync<InvalidOperationException>().WithMessage("Unsupported management request.");
    }

    [Theory]
    [InlineData("follow-up")]
    [InlineData("clarify")]
    [InlineData("list")]
    public async Task AutomationAttentionReferencesStayWithTheirOriginalChat(string command)
    {
        var f = new Fixture();
        var scheduler = new Scheduler();
        await using var service = scheduler.Bind(f);
        f.Attention = [new(f.Entries[1], Guid.NewGuid(), 1, SessionAttentionKind.ScheduledResult)];
        await Turn(service, "What did I miss?", f.Entries[0]);
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request);
        var input = service.Capture(command is "list" ? "List automations" : "Why did they fail, item 1?", f.Entries[1], RequestOrigin.LocalUi)!;
        if (command is "clarify") { input = input with { Command = new AutomationConversationCommand.Clarify("Which?") }; }
        var execute = () => service.Execute(input, static () => true, Token);
        if (command is "list") { (await execute()).Text.Should().Contain("Builds"); }
        else { await execute.Should().ThrowAsync<InvalidOperationException>(); }
        f.Messages.Should().BeEmpty();
    }

    [Theory]
    [InlineData("superseded")]
    [InlineData("disposed")]
    [InlineData("owner")]
    [InlineData("inspect")]
    [InlineData("control")]
    public async Task AutomationPresentationBecomesCurrentOnlyForTheLiveOwner(string boundary)
    {
        var f = new Fixture();
        var scheduler = new Scheduler();
        var service = scheduler.Bind(f);
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request);
        var input = service.Capture("Do XYZ at 9am on weekdays", null, RequestOrigin.LocalUi)!;
        var reply = await service.Execute(input, static () => true, Token);
        var original = input;
        service.IsCurrent(input).Should().BeTrue("the execution is still the current attempt");
        switch (boundary)
        {
            case "superseded": service.Retire(); break;
            case "disposed":
                await service.DisposeAsync();
                input = input with { Revision = service.Capture("List automations", null, RequestOrigin.LocalUi)!.Revision - 1 };
                break;
            case "owner": f.ControlRevision++; break;
            case "inspect": f.CanInspect = false; break;
            default: f.CanControl = false; break;
        }
        var cleared = false;
        service.Presented(input, reply, () => cleared = true);
        cleared.Should().BeTrue();
        service.IsCurrent(original).Should().BeFalse();
        service.ReportFailure(new IOException("Synthetic."));
        await service.DisposeAsync();
        await service.DisposeAsync();
    }

    [Fact]
    public async Task AutomationListsOnlyTheFirstTenAttentionItems()
    {
        var f = new Fixture();
        await using var conversation = f.Conversation;
        await using var service = new Scheduler().Bind(f);
        f.Entries[1] = f.Entries[1] with { Metadata = null };
        f.Attention = [.. Enumerable.Range(0, 11).Select(index =>
            new SessionAttentionItem(f.Entries[1], Guid.NewGuid(), 1, SessionAttentionKind.ScheduledResult))];
        var reply = await Turn(service, "What did I miss?", null);
        reply.Items.Should().HaveCount(10);
        reply.Text.Should().Contain("1. " + SessionName.Default).And.Contain("Open Sessions for the remaining items.");
        (await Turn(service, "Why did they fail, item 1?", null)).Text.Should().Contain("Follow-up submitted to " + SessionName.Default);
    }

    [Theory]
    [InlineData("no list", SessionAttentionKind.ScheduledResult, "Why did they fail, item 1?")]
    [InlineData("range", SessionAttentionKind.ScheduledResult, "Why did they fail, item 2?")]
    [InlineData("not a question", SessionAttentionKind.ScheduledResult, "Open question 1")]
    [InlineData("inactive", SessionAttentionKind.Question, "Open question 1")]
    [InlineData("no focus", SessionAttentionKind.Question, "Open question 1")]
    [InlineData("unsupported", SessionAttentionKind.ScheduledResult, "Dismiss item 1")]
    [InlineData("notice", SessionAttentionKind.Notice, "Why did they fail, item 1?")]
    public async Task AutomationFollowUpRefusesItemsItCannotActOn(string reason, SessionAttentionKind kind, string text)
    {
        var f = new Fixture();
        await using var service = new Scheduler().Bind(f);
        var target = reason is "inactive" ? f.Entries[1] with { Authority = f.Entries[1].Authority with { IsActive = false } } : f.Entries[1];
        f.Attention = [new(target, Guid.NewGuid(), 1, kind)];
        if (reason is not "no list") { await Turn(service, "What did I miss?", null); }
        var reply = await Turn(service, text, null);
        reply.Success.Should().BeFalse();
        f.Messages.Should().BeEmpty();
        f.Changes.Should().BeEmpty();
    }

    [Theory]
    [InlineData(SessionAttentionKind.ScheduledResult, "Listen to item 1")]
    [InlineData(SessionAttentionKind.Notice, "Dismiss item 1")]
    public async Task AutomationAttentionActionUsesTheSharedPrivateRoute(SessionAttentionKind kind, string text)
    {
        var f = new Fixture();
        await using var service = new Scheduler().Bind(f);
        var played = 0;
        f.Workspace.BindAttentionPlayback((_, content, _, _, _) =>
        {
            played++;
            content.Text.Should().Be("Report text");
            return Task.FromResult("Playing.");
        });
        var item = new SessionAttentionItem(f.Entries[1], Guid.NewGuid(), 1, kind);
        f.Attention = [item];
        await Turn(service, "What did I miss?", null);
        var reply = await Turn(service, text, null);
        reply.Success.Should().BeTrue();
        if (kind == SessionAttentionKind.Notice)
        {
            reply.Items.Should().BeNull();
            f.Changes.Should().Equal(SessionAttentionAction.Dismiss);
        }
        else
        {
            reply.Items.Should().Equal(item);
            played.Should().Be(1);
        }
        f.Messages.Should().BeEmpty();
    }

    [Fact]
    public async Task AutomationAbandonsAnOperationWhoseOwnerChangedWhileItRan()
    {
        var f = new Fixture();
        var scheduler = new Scheduler();
        await using var service = scheduler.Bind(f);
        scheduler.BeforeList = () => f.ControlRevision++;
        var run = () => Turn(service, "List automations", null);
        await run.Should().ThrowAsync<OperationCanceledException>();
        scheduler.Events.Select(entry => entry.Outcome).Should().Equal(Kora.Core.Auditing.SecurityAuditOutcome.Requested,
            Kora.Core.Auditing.SecurityAuditOutcome.Cancelled);
    }

    [Fact]
    public async Task AutomationAnswersEmptyAttentionAndRedirectsDecisionWordsWithoutActing()
    {
        var f = new Fixture();
        await using var service = new Scheduler().Bind(f);
        (await Turn(service, "What did I miss?", f.Entries[0])).Text.Should().StartWith("No missed replies");
        f.Attention = [new(f.Entries[1], Guid.NewGuid(), 1, SessionAttentionKind.Question)];
        await Turn(service, "What did I miss?", f.Entries[0]);
        var reply = await Turn(service, "yes", f.Entries[0]);
        reply.Success.Should().BeFalse();
        reply.Text.Should().Contain("No decision was made");
        f.Messages.Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AutomationConsumesCapturedTextOnlyForALiveExecution(bool eligible)
    {
        var f = new Fixture();
        await using var service = new Scheduler().Bind(f);
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request);
        var input = service.Capture("List automations", null, RequestOrigin.LocalUi)!;
        var consumed = false;
        var execute = () => service.Execute(input, () => eligible, Token, consume: () => consumed = true);
        if (eligible) { (await execute()).Text.Should().Contain("Builds"); }
        else { await execute.Should().ThrowAsync<OperationCanceledException>(); }
        consumed.Should().Be(eligible);
    }

    [Fact]
    public async Task ScheduledRoutesRequireThePrivateScheduledStoreAndModelHost()
    {
        var f = new Fixture();
        var model = new Scheduler().Entry.Draft.Model;
        var scheduled = new ScheduledConversation(HostRequest.Create(RequestOrigin.Scheduled), model, new Admission());
        await f.Conversation.Invoking(c => c.MatchesScheduledIssue(scheduled.Request.SessionId, scheduled,
                ModelTurnReason.InvalidPolicy, Token).AsTask())
            .Should().ThrowAsync<InvalidOperationException>().WithMessage("*scheduled conversation store*");
        var catalogue = new ProviderCapabilityCatalogue(model.Service, ProviderCatalogueStatus.Unavailable, null, new(1),
            DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddMinutes(1), []);
        (await f.Conversation.ScheduledRegistrationReason(scheduled, catalogue, Token))
            .Should().Be(ModelTurnReason.GenerationNotEnabled);
    }

    private sealed class Admission : IAutomationAdmission
    {
        public long OwnerRevision => 1;
        public bool CanDispatch => true;
        public bool CanManage => true;
        public Task<bool> WaitForManagementAsync(CancellationToken token) => Task.FromResult(true);
    }

    private sealed record UnknownCommand : AutomationConversationCommand;
}

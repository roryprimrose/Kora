using AwesomeAssertions;

using Kora.Core.Automations;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Tools;

namespace Kora.Core.UnitTests.Automations;

public sealed class AutomationContractTests
{
    private static readonly DateTimeOffset Due = new(2026, 12, 28, 9, 0, 0, TimeSpan.Zero);

    private static ProviderProfileTuple Model(ProviderService service = ProviderService.Local) =>
        new(service, new("account"), default, new("model"), new("effort"), new("context"),
            new(new string('a', 64)), new string('b', 64));

    private static AutomationDraft Draft() => new("Daily report", "Review the latest report.",
        new(AutomationFrequency.Daily, "UTC", LocalTime: new(9, 0)), Model());

    private static AutomationRecord Record() => new(new(Guid.NewGuid(), 1, Draft(), false, Due, null, []), null, null, null);

    [Fact]
    public void ValidRecordWithALiveClaimAndHistoryIsAccepted()
    {
        var record = Record();
        record.Validate();
        (record with
        {
            Entry = record.Entry with
            {
                NextUtc = Due.AddDays(1),
                History = [new(Due, AutomationRunStatus.Running, new(Guid.NewGuid())), new(Due.AddDays(-1), AutomationRunStatus.Completed, null)],
            },
            ConsumedUtc = Due, ClaimId = Guid.NewGuid(), BlockedSessionId = new(Guid.NewGuid()),
        }).Validate();
        (record with { Entry = record.Entry with { Paused = true, NextUtc = null }, ConsumedUtc = Due }).Validate();
        (record with { Entry = record.Entry with { Paused = true, NextUtc = null } }).Validate();
        (record with { Entry = record.Entry with { MissedUtc = Due.AddDays(-1) }, ConsumedUtc = Due.AddDays(-1) }).Validate();
    }

    public static TheoryData<string> InvalidDrafts => ["name", "prompt", "schedule", "service"];

    [Theory]
    [MemberData(nameof(InvalidDrafts))]
    public void IncompleteOrUnavailableDraftIsRejected(string fault)
    {
        var draft = fault switch
        {
            "name" => Draft() with { Name = null! },
            "prompt" => Draft() with { Prompt = null! },
            "schedule" => Draft() with { Schedule = null! },
            _ => Draft() with { Model = Model(ProviderService.Codex) },
        };
        FluentActions.Invoking(draft.Validate).Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void PinnedModelComparisonIncludesTheModelBinding()
    {
        AutomationDraft.SamePinnedModel(Model(), Model()).Should().BeTrue();
        AutomationDraft.SamePinnedModel(Model(), Model() with { ModelBinding = new(new string('c', 64)) }).Should().BeFalse();
        AutomationDraft.SamePinnedModel(Model(), Model() with { Model = new("other") }).Should().BeFalse();
    }

    public static TheoryData<string> InvalidRecords => ["entry", "model", "null-claimed-run", "draft", "history", "revision", "id", "unbound", "snapshot",
        "paused-next", "paused-missed", "next-offset", "missed-offset", "consumed-offset", "next-not-after", "missed-cursor", "missed-unconsumed", "missed-minimum-unconsumed",
        "empty-claim", "claim-without-run", "run-without-claim", "null-run", "run-status", "run-offset", "late-running"];

    [Theory]
    [MemberData(nameof(InvalidRecords))]
    public void InvalidSavedAutomationIsRejected(string fault)
    {
        var valid = Record();
        var entry = valid.Entry;
        var local = TimeSpan.FromHours(1);
        var record = fault switch
        {
            "entry" => valid with { Entry = null! },
            "model" => valid with { Entry = entry with { Draft = entry.Draft with { Model = null! } } },
            "null-claimed-run" => valid with { ClaimId = Guid.NewGuid(), Entry = entry with { History = [null!] } },
            "draft" => valid with { Entry = entry with { Draft = null! } },
            "history" => valid with { Entry = entry with { History = null! } },
            "revision" => valid with { Entry = entry with { Revision = 0 } },
            "id" => valid with { Entry = entry with { Id = Guid.Empty } },
            "unbound" => valid with { Entry = entry with { Draft = entry.Draft with { Model = Model() with { ModelBinding = null } } } },
            "snapshot" => valid with { Entry = entry with { Draft = entry.Draft with { Model = Model() with { CatalogueRevision = new(1) } } } },
            "paused-next" => valid with { Entry = entry with { Paused = true } },
            "paused-missed" => valid with { Entry = entry with { Paused = true, NextUtc = null, MissedUtc = Due } },
            "next-offset" => valid with { Entry = entry with { NextUtc = Due.ToOffset(local) } },
            "missed-offset" => valid with { Entry = entry with { MissedUtc = Due.ToOffset(local) } },
            "consumed-offset" => valid with { ConsumedUtc = Due.AddDays(-1).ToOffset(local) },
            "next-not-after" => valid with { ConsumedUtc = Due },
            "missed-cursor" => valid with { Entry = entry with { MissedUtc = Due.AddDays(-1) }, ConsumedUtc = Due.AddDays(-2) },
            "missed-unconsumed" => valid with { Entry = entry with { MissedUtc = Due.AddDays(-1) } },
            "missed-minimum-unconsumed" => valid with { Entry = entry with { MissedUtc = DateTimeOffset.MinValue } },
            "empty-claim" => valid with { ClaimId = Guid.Empty },
            "claim-without-run" => valid with { ClaimId = Guid.NewGuid() },
            "run-without-claim" => valid with { Entry = entry with { History = [new(Due, AutomationRunStatus.Running, null)] } },
            "null-run" => valid with { Entry = entry with { History = [null!] } },
            "run-status" => valid with { Entry = entry with { History = [new(Due, (AutomationRunStatus)99, null)] } },
            "run-offset" => valid with { Entry = entry with { History = [new(Due.ToOffset(local), AutomationRunStatus.Completed, null)] } },
            _ => valid with
            {
                ClaimId = Guid.NewGuid(),
                Entry = entry with { History = [new(Due, AutomationRunStatus.Running, null), new(Due, AutomationRunStatus.Running, null)] },
            },
        };
        FluentActions.Invoking(record.Validate).Should().Throw<InvalidDataException>();
    }

    public static TheoryData<string> InvalidSchedules => ["once-missing", "once-offset", "once-time", "recurring-once",
        "recurring-time", "frequency", "zone-blank", "zone-unknown"];

    [Theory]
    [MemberData(nameof(InvalidSchedules))]
    public void InvalidScheduleIsRejected(string fault)
    {
        AutomationSchedule schedule = fault switch
        {
            "once-missing" => new(AutomationFrequency.Once, "UTC"),
            "once-offset" => new(AutomationFrequency.Once, "UTC", Due.ToOffset(TimeSpan.FromHours(1))),
            "once-time" => new(AutomationFrequency.Once, "UTC", Due, new(9, 0)),
            "recurring-once" => new(AutomationFrequency.Daily, "UTC", Due, new(9, 0)),
            "recurring-time" => new(AutomationFrequency.Weekdays, "UTC"),
            "frequency" => new((AutomationFrequency)99, "UTC", LocalTime: new(9, 0)),
            "zone-blank" => new(AutomationFrequency.Daily, " ", LocalTime: new(9, 0)),
            _ => new(AutomationFrequency.Daily, "Not/AZone", LocalTime: new(9, 0)),
        };
        FluentActions.Invoking(schedule.Validate).Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void LocalTimesSkipDaylightSavingGapsAndResolveRepeatedTimesToTheEarlierInstant()
    {
        const string zone = "America/New_York";
        AutomationSchedule.ResolveLocal(new(2026, 3, 8), new(2, 30), zone).Should().BeNull();
        AutomationSchedule.ResolveLocal(new(2026, 11, 1), new(1, 30), zone).Should().Be(new DateTimeOffset(2026, 11, 1, 5, 30, 0, TimeSpan.Zero));
        AutomationSchedule.ResolveLocal(new(2026, 12, 28), new(9, 0), zone).Should().Be(new DateTimeOffset(2026, 12, 28, 14, 0, 0, TimeSpan.Zero));
        new AutomationSchedule(AutomationFrequency.Daily, zone, LocalTime: new(2, 30))
            .NextAfter(new(2026, 3, 7, 8, 0, 0, TimeSpan.Zero)).Should().Be(new DateTimeOffset(2026, 3, 9, 6, 30, 0, TimeSpan.Zero));
        new AutomationSchedule(AutomationFrequency.Weekdays, zone, LocalTime: new(9, 0))
            .NextAfter(new(2027, 1, 1, 15, 0, 0, TimeSpan.Zero)).Should().Be(new DateTimeOffset(2027, 1, 4, 14, 0, 0, TimeSpan.Zero));
        new AutomationSchedule(AutomationFrequency.Weekdays, zone, LocalTime: new(9, 0))
            .NextAfter(new(2027, 1, 1, 13, 0, 0, TimeSpan.Zero)).Should().Be(new DateTimeOffset(2027, 1, 1, 14, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void ScheduleHasNoOccurrenceAfterItsOnceTimeOrTheLastRepresentableDate()
    {
        new AutomationSchedule(AutomationFrequency.Daily, "UTC", LocalTime: new(9, 0)).NextAfter(DateTimeOffset.MaxValue)
            .Should().BeNull();
        new AutomationSchedule(AutomationFrequency.Once, "UTC", Due).NextAfter(Due).Should().BeNull();
        new AutomationSchedule(AutomationFrequency.Once, "UTC", Due).NextAfter(Due.AddTicks(-1)).Should().Be(Due);
    }

    public static TheoryData<string> InvalidWrites => ["id", "negative", "unknown", "create-revision", "edit-zero",
        "delete-replacement", "edit-without-replacement", "other-id", "revision-gap", "create-without-record", "delete-zero",
        "null-action", "invalid-record"];

    [Theory]
    [MemberData(nameof(InvalidWrites))]
    public void WriteMustAdvanceTheInspectedRevision(string fault)
    {
        var record = Record();
        var id = record.Entry.Id;
        var write = fault switch
        {
            "id" => new AutomationWrite(Guid.Empty, 0, record, "automation.create"),
            "negative" => new(id, -1, record, "automation.create"),
            "unknown" => new(id, 1, record, "automation.other"),
            "create-revision" => new(id, 1, record, "automation.create"),
            "edit-zero" => new(id, 0, record, "automation.edit"),
            "delete-replacement" => new(id, 1, record, "automation.delete"),
            "edit-without-replacement" => new(id, 1, null, "automation.edit"),
            "other-id" => new(Guid.NewGuid(), 0, record, "automation.create"),
            "create-without-record" => new(id, 0, null, "automation.create"),
            "delete-zero" => new(id, 0, null, "automation.delete"),
            "null-action" => new(id, 1, null, null!),
            "invalid-record" => new(id, 0, record with { ClaimId = Guid.Empty }, "automation.create"),
            _ => new(id, 1, record, "automation.claim"),
        };
        FluentActions.Invoking(write.Validate).Should().Throw<InvalidDataException>();
    }

    [Theory]
    [InlineData("automation.claim", true, false)]
    [InlineData("automation.missed", true, false)]
    [InlineData("automation.bind", true, false)]
    [InlineData("automation.finish", true, false)]
    [InlineData("automation.interrupted", true, false)]
    [InlineData("automation.create", false, true)]
    [InlineData("automation.edit", false, true)]
    [InlineData("automation.pause", false, true)]
    [InlineData("automation.resume", false, true)]
    [InlineData("automation.skip", false, true)]
    [InlineData("automation.runnow", false, true)]
    [InlineData("automation.delete", false, true)]
    [InlineData(AutomationWrite.ControlSessionAction, false, false)]
    public void ActionsAreClassifiedExactly(string action, bool system, bool management)
    {
        AutomationWrite.IsSystemAction(action).Should().Be(system);
        AutomationWrite.IsManagementAction(action).Should().Be(management);
    }

    [Fact]
    public void ValidWritesCreateAdvanceOrDeleteTheInspectedRecord()
    {
        var record = Record();
        new AutomationWrite(record.Entry.Id, 0, record, "automation.create").Validate();
        new AutomationWrite(record.Entry.Id, 1, null, "automation.delete").Validate();
        new AutomationWrite(record.Entry.Id, 1, record with { Entry = record.Entry with { Revision = 2 } }, "automation.edit").Validate();
    }

    [Fact]
    public async Task DefaultAdmissionHasNoOwnerRevisionAndWaitsOnlyForCurrentManagement()
    {
        IAutomationAdmission admission = new Admission();
        admission.OwnerRevision.Should().Be(0);
        (await admission.WaitForManagementAsync(TestContext.Current.CancellationToken)).Should().BeTrue();
    }

    [Theory]
    [InlineData(null, false, AutomationRunStatus.Uncertain)]
    [InlineData(ModelTurnOutcome.Cancelled, true, AutomationRunStatus.Uncertain)]
    [InlineData(ModelTurnOutcome.TimedOut, true, AutomationRunStatus.Uncertain)]
    [InlineData(ModelTurnOutcome.Cancelled, false, AutomationRunStatus.Cancelled)]
    [InlineData(ModelTurnOutcome.TimedOut, false, AutomationRunStatus.Blocked)]
    [InlineData(ModelTurnOutcome.Denied, true, AutomationRunStatus.Failed)]
    [InlineData(ModelTurnOutcome.Succeeded, true, AutomationRunStatus.Completed)]
    [InlineData(ModelTurnOutcome.Unknown, false, AutomationRunStatus.NotSubmitted)]
    [InlineData(ModelTurnOutcome.Unknown, true, AutomationRunStatus.Uncertain)]
    public void DispatchOutcomeIsClassifiedFromTheRetainedTurn(ModelTurnOutcome? outcome, bool dispatched,
        AutomationRunStatus expected)
    {
        var request = HostRequest.Create(RequestOrigin.Scheduled);
        var message = new ConversationMessage(request, new(1), 1, 2, Due, "Review.", outcome,
            outcome is null ? null : ModelTurnReason.None)
        {
            Execution = dispatched ? new(new(Guid.NewGuid()), request, ModelProviderSelection.OllamaCandidate) : null,
        };
        AutomationDispatchResult.Classify(message).Should().Be(expected);
        AutomationDispatchResult.Classify(message with { Outcome = ModelTurnOutcome.Denied, Reason = ModelTurnReason.HostAdmissionClosed })
            .Should().Be(dispatched ? AutomationRunStatus.Uncertain : AutomationRunStatus.NotSubmitted);
    }

    [Fact]
    public void ScheduledConversationAcceptsOnlyItsFreshFirstTurn()
    {
        var request = HostRequest.Create(RequestOrigin.Scheduled);
        var provenance = new ModelTurnProvenance(new(Guid.NewGuid()), request, ModelProviderSelection.OllamaCandidate);
        var message = new ConversationMessage(request, new(1), 1, 1, Due, "Review.", null, null);
        message.Validate();
        foreach (var invalid in new[]
        {
            message with { Sequence = 2 },
            message with { Generation = new(2) },
            message with { OrdinaryText = true },
            message with { OriginalTextSource = HostRequest.Create(RequestOrigin.LocalUi) },
            message with { Handoff = new(Guid.Empty, provenance, default, null!, Due, Due, "", Model(), ModelProviderSelection.OllamaCandidate) },
            message with
            {
                SubmittedContext = new(1, provenance, new(1),
                    new(ProviderService.Local, new("device"), new(1), new("model"), new("default"), new("default")), Due, 1, []),
            },
            message with { Request = HostRequest.Create(RequestOrigin.HostSystem) },
        })
        { FluentActions.Invoking(invalid.Validate).Should().Throw<InvalidDataException>(); }
        var reference = ConversationMessageReference.From(message);
        reference.Validate();
        FluentActions.Invoking((reference with { Request = HostRequest.Create(RequestOrigin.HostSystem) }).Validate)
            .Should().Throw<InvalidDataException>();
        var system = provenance with { Request = HostRequest.Create(RequestOrigin.HostSystem) };
        var response = new ConversationResponse(provenance, "Done.");
        response.Validate();
        FluentActions.Invoking((response with { Provenance = system }).Validate).Should().Throw<InvalidDataException>();
        var lineage = new ConversationResourceLineage(1, provenance,
            [new(SessionMetadataTool.Id, new(Guid.NewGuid()), new string('a', 64))]);
        lineage.Validate();
        FluentActions.Invoking((lineage with { Provenance = system }).Validate).Should().Throw<InvalidDataException>();
    }

    private sealed class Admission : IAutomationAdmission
    {
        public bool CanDispatch => true;
        public bool CanManage => true;
    }
}

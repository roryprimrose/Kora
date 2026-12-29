using System.Diagnostics;
using System.Xml.Linq;

using AwesomeAssertions;

using Kora.Application.Diagnostics;
using Kora.Application.Presentation;
using Kora.Core.Auditing;
using Kora.Core.Authorization;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Windows.IntegrationTests.Audio;
using Kora.Windows.IntegrationTests.Storage;
using Kora.Windows.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection("Host tracing")]
public sealed class EvidenceViewModelTests
{
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public async Task LinkedReadFailureExplainsValidationInterruptionOrLeaseAndRestoresWithoutWidening(bool validation, bool exact)
    {
        using var listener = Listen();
        var origin = AuditRecord("session.provider-profile", SecurityAuditOutcome.Requested);
        var reference = new EvidenceReference(EvidenceSource.Span, new(Guid.NewGuid()));
        var segment = new EvidenceSegment(origin.Trace!.TraceId, origin.Trace.SpanId, EvidenceSegmentStatus.Present, reference);
        origin = origin with { RelatedSegments = [segment] };
        EvidenceQuery? linked = null;
        var reader = new CallbackReader((query, _) =>
        {
            if (query.Source == EvidenceSource.AuthorityAudit) { return ValueTask.FromResult(Batch(origin)); }
            linked = query;
            var cause = new IOException("private path");
            throw validation ? new EvidenceValidationInterruptedException(cause) : new StorageLeaseTimeoutException(cause);
        });
        var viewer = new EvidenceViewModel(new(reader, new Access(), TimeProvider.System, NullLogger<DurableEvidenceQuery>.Instance),
            () => true, NullLogger<EvidenceViewModel>.Instance, initialSource: EvidenceSource.AuthorityAudit);
        await viewer.SearchAsync();
        viewer.Select(origin);
        var records = viewer.Records;
        if (exact) { await viewer.NavigateAsync(segment); }
        else { await viewer.ReadActivityAsync(); }
        viewer.ActivityStatus.Should().StartWith(exact ? "Activity search failed." : "Application logs search failed.")
            .And.Contain(validation ? "interrupted while checking" : "still in use")
            .And.Contain("Back to results").And.NotContain("private").And.NotContain("cause is unknown")
            .And.NotContain("No application logs were found").And.NotContain("Choose Refresh");
        linked!.Source.Should().Be(EvidenceSource.All);
        linked.SessionId.Should().Be(origin.Host!.SessionId);
        if (exact) { linked.Record.Should().Be(reference); linked.TraceId.Should().BeNull(); linked.SpanId.Should().BeNull(); }
        else { linked.TraceId.Should().Be(origin.Trace!.TraceId); linked.SpanId.Should().Be(origin.Trace.SpanId); }
        viewer.CanBackToResults.Should().BeTrue();
        viewer.BackToResults().Should().BeSameAs(origin);
        viewer.Records.Should().BeSameAs(records);
        viewer.Close();
    }

    [Fact]
    public void Automatic_approval_details_describe_the_recorded_policy_without_inventing_a_grant_or_current_permission()
    {
        var record = AuditRecord("session.provider-profile", SecurityAuditOutcome.Succeeded);
        var original = record.Audit!;
        var host = record.Host!;
        var automatic = new AutomaticApprovalAudit(host,
            new(host.SessionId, new(1), new(1), SessionPermissionLevel.ApproveAll), original.ActionId,
            HostOperationEffect.BoundedWrite, "settings", new string('a', 64));
        record = record with
        {
            Audit = new(original.CorrelationId, original.Category, original.ActionId, original.Outcome,
                original.Initiator, original.TargetId, automaticApproval: automatic),
        };
        var details = AuditRecordDetails.Create(record);
        details.Sections.Single(section => string.Equals(section.Heading, "Approval", StringComparison.Ordinal))
            .Text.Should().Contain("Approve all").And.Contain("Limited write")
            .And.Contain("not current permission").And.NotContain("BoundedWrite");
        details.References.Should().Contain("Individual grants were not evaluated").And.Contain("does not grant permission now");
        record.Audit.ApprovalId.Should().BeNull();
    }

    [Theory]
    [InlineData("session.create.audio-control", "audio controls")]
    [InlineData("session.create.logon-startup-control", "startup settings")]
    public void Audit_details_explain_control_conversation_creation_without_inventing_settings_or_permission_values(string action, string purpose)
    {
        var record = AuditRecord(action, SecurityAuditOutcome.Succeeded);
        var details = AuditRecordDetails.Create(record);
        details.Summary.Should().Contain("Kora created a conversation for " + purpose)
            .And.Contain("does not confirm a change to those settings");
        details.Metadata.Should().StartWith(LocalTimeDisplay.Format(record.CommittedUtc))
            .And.EndWith("Committed interaction audit");
        details.References.Should()
            .Contain("Conversation state").And.Contain("Conversation details").And.Contain("Conversation permission policy")
            .And.NotContain("Approve all");
        details.Sections.Should().BeEmpty("creation is explained once, with supporting metadata on demand");
        details.References.Should().Contain("TypedCommand");
        details.Sections.Select(section => section.Text).Should().NotContain(text => text.Contains(record.Host!.SessionId.Value.ToString("D"), StringComparison.Ordinal));
        details.References.Should().Contain(record.Reference.Id.Value.ToString("D")).And.Contain(action);
        record.AuthorityProvenance!.Changes.Should().HaveCount(3);
    }

    [Theory]
    [InlineData(SecurityAuditOutcome.Requested, "requested a change")]
    [InlineData(SecurityAuditOutcome.Unknown, "was not confirmed")]
    [InlineData(SecurityAuditOutcome.Denied, "not allowed")]
    public void Formatted_audit_preserves_real_stage_reason_and_past_decision_without_claiming_current_permission(
        SecurityAuditOutcome outcome, string explanation)
    {
        var record = AuditRecord("session.provider-profile", outcome);
        record = record with
        {
            Audit = record.Audit!.WithOutcome(outcome, "provider.unavailable"),
            AuthorityProvenance = record.AuthorityProvenance! with { InteractionOutcome = HostInteractionOutcome.Approved },
        };
        var details = AuditRecordDetails.Create(record);
        details.Result.Should().Be(outcome.ToString());
        details.Summary.Should().Contain(explanation);
        details.Sections.Single(section => string.Equals(section.Heading, "Reason", StringComparison.Ordinal)).Text.Should()
            .Contain("AI service was unavailable");
        details.Sections.Single(section => string.Equals(section.Heading, "Decision", StringComparison.Ordinal)).Text.Should()
            .Contain("Allowed").And.Contain("not confirmation that the operation finished");
    }

    [Fact]
    public void Audit_summary_uses_the_actual_request_and_does_not_invent_a_reason_or_approval_from_its_category()
    {
        var record = AuditRecord("session.provider-profile", SecurityAuditOutcome.Requested);
        var details = AuditRecordDetails.Create(record);
        details.Summary.Should().Be("A typed command requested a change to a conversation's AI settings.");
        details.Sections.Should().BeEmpty();
        details.References.Should().Contain("SecurityApproval").And.Contain("TypedCommand");
        details.Summary.Should().NotContain("allowed").And.NotContain("completed").And.NotContain("No reason");
        record = record with { Audit = record.Audit!.WithOutcome(SecurityAuditOutcome.Unknown, "opaque-code") };
        details = AuditRecordDetails.Create(record);
        details.Summary.Should().Contain("was not confirmed");
        details.Sections.Should().BeEmpty("an unknown technical code is not a human explanation");
        details.References.Should().Contain("opaque-code");
    }

    [Fact]
    public void Profile_write_request_is_distinguished_only_by_its_typed_change_without_claiming_completion()
    {
        var request = AuditRecord("session.provider-profile", SecurityAuditOutcome.Requested);
        var writing = request with { AuthorityProvenance = request.AuthorityProvenance! with
            { Changes = [new("session-provider-profile", request.Host!.SessionId.Value.ToString("D"), 2, new string('a', 64))] } };
        ActivityDisplay.Statement(request).Should().Contain("requested a change to a conversation's AI settings");
        ActivityDisplay.Statement(writing).Should().Be("A typed command requested saving a conversation's AI settings.")
            .And.NotContain("Kora changed").And.NotContain("Succeeded");
        ActivityDisplay.Statement(writing with { Audit = writing.Audit!.WithOutcome(SecurityAuditOutcome.Succeeded) })
            .Should().Contain("Kora changed").And.Contain("changed values aren't included");
        ActivityDisplay.Statement(writing with { Audit = writing.Audit!.WithOutcome(SecurityAuditOutcome.Failed, "io-error") })
            .Should().Contain("failed").And.Contain("required read or write failed").And.NotContain("Kora changed");
    }

    [Fact]
    public void Linked_approval_names_the_recorded_policy_and_action_only_for_the_verified_audit()
    {
        var record = AuditRecord("approval.automatic", SecurityAuditOutcome.Succeeded);
        var audit = record.Audit!;
        var host = record.Host!;
        var automatic = new AutomaticApprovalAudit(host,
            new(host.SessionId, new(1), new(1), SessionPermissionLevel.ApproveAll), "conversation.voice-readback",
            HostOperationEffect.BoundedWrite, "request-readback", new string('e', 64));
        var origin = record with
        {
            Reference = new(EvidenceSource.AuthorityAudit, new(audit.CorrelationId)), Trace = null,
            Audit = new(audit.CorrelationId, audit.Category, audit.ActionId, audit.Outcome,
                audit.Initiator, audit.TargetId, reasonCode: "approve-all", automaticApproval: automatic),
        };
        var step = new EvidenceRecord(new(EvidenceSource.Span, new(Guid.NewGuid())), origin.CommittedUtc, null,
            EvidenceSegmentStatus.Present, host, record.Trace! with { Name = "policy.evaluate" }, audit.CorrelationId,
            null, null, null, null, null, origin.Properties, null, HostOperationOutcome.Completed, []);
        ActivityDisplay.Relationship(EvidenceViewModel.LinkedView.Diagnostics, origin).Should()
            .Contain("Reading a message aloud").And.Contain("Approve all").And.Contain("Limited write")
            .And.Contain("not current permission").And.NotContain(automatic.ActionId).And.NotContain(automatic.ContentDigest);
        ActivityDisplay.Statement(step, origin).Should().Contain("recorded the approval").And.Contain("not completion");
        foreach (var stale in new[]
        {
            origin with { Host = HostRequest.Create(RequestOrigin.LocalUi) },
            origin with { AuthorityProvenance = null },
            origin with { ContentOmitted = true },
            origin with { Retention = EvidenceSegmentStatus.ExpiredButPresent },
        })
        {
            ActivityDisplay.Relationship(EvidenceViewModel.LinkedView.Diagnostics, stale).Should().NotContain("Approve all");
            ActivityDisplay.Statement(step, stale).Should().NotContain("approval");
        }
        ActivityDisplay.Statement(step with { ApprovalId = Guid.NewGuid() }, origin).Should().NotContain("approval");
        ActivityDisplay.Statement(step with { Trace = step.Trace! with { SpanId = new string('f', 16) } }, origin)
            .Should().NotContain("approval");
    }

    [Fact]
    public void Successful_approval_receipt_does_not_claim_that_AI_settings_were_applied()
    {
        var record = AuditRecord("session.provider-profile", SecurityAuditOutcome.Succeeded);
        record = record with { AuthorityProvenance = record.AuthorityProvenance! with { InteractionOutcome = HostInteractionOutcome.Approved } };
        var details = AuditRecordDetails.Create(record);
        details.Result.Should().Be("Succeeded");
        details.Summary.Should().Contain("was allowed").And.Contain("approval, not completion")
            .And.NotContain("settings changed").And.NotContain("was recorded as successful");
        ActivityDisplay.Outcome(record).Should().Be("Succeeded · Allowed");
    }

    [Fact]
    public async Task Request_link_keeps_one_audit_correlation_without_claiming_the_full_action_history()
    {
        using var listener = Listen();
        var origin = AuditRecord("session.provider-profile", SecurityAuditOutcome.Requested);
        var audit = origin.Audit!;
        var otherAudit = new SecurityAuditEvent(Guid.NewGuid(), audit.Category, audit.ActionId,
            SecurityAuditOutcome.Requested, audit.Initiator, audit.TargetId);
        var completedAudit = new SecurityAuditEvent(Guid.NewGuid(), audit.Category, audit.ActionId,
            SecurityAuditOutcome.Succeeded, audit.Initiator, audit.TargetId);
        var other = origin with
        {
            Reference = new(EvidenceSource.AuthorityAudit, new(Guid.NewGuid())),
            Audit = otherAudit, CorrelationId = otherAudit.CorrelationId,
        };
        var completed = other with
        {
            Reference = new(EvidenceSource.AuthorityAudit, new(Guid.NewGuid())),
            Audit = completedAudit, CorrelationId = completedAudit.CorrelationId,
        };
        var queries = new List<EvidenceQuery>();
        var reader = new CallbackReader((query, _) =>
        {
            queries.Add(query);
            var records = query.CorrelationId is null ? new[] { origin, other, completed } : [origin];
            return ValueTask.FromResult(new EvidenceReadBatch(new(0, 0, 0, 0),
                records.Select((record, index) => new EvidenceCandidate(
                    new(index + 1, record.Reference.Source, record.Reference.Id.Value.ToString("D"), -1), record)).ToArray(),
                null, false, false));
        });
        var viewer = new EvidenceViewModel(new(reader, new Access(), TimeProvider.System, NullLogger<DurableEvidenceQuery>.Instance),
            () => true, NullLogger<EvidenceViewModel>.Instance, initialSource: EvidenceSource.AuthorityAudit);
        await viewer.SearchAsync();
        var page = viewer.Records;
        viewer.Records.Should().HaveCount(3);
        viewer.Select(origin);
        await viewer.ReadRequestAsync();
        viewer.Records.Should().ContainSingle().Which.Should().BeSameAs(origin);
        viewer.DestinationTitle.Should().Be("Matching request records");
        viewer.DestinationDescription.Should().Contain("this request and audit reference, not the full history");
        viewer.RequestSummary.Should().NotContain("Saved final outcomes").And.NotContain("Succeeded");
        queries.Should().HaveCount(2);
        queries[1].Source.Should().Be(EvidenceSource.AuthorityAudit);
        queries[1].SessionId.Should().Be(origin.Host!.SessionId);
        queries[1].RequestId.Should().Be(origin.Host.RequestId);
        queries[1].CorrelationId.Should().Be(audit.CorrelationId);
        viewer.BackToResults().Should().BeSameAs(origin);
        viewer.Records.Should().BeSameAs(page);
        viewer.Close();
    }

    [Fact]
    public async Task Related_records_with_equal_display_names_keep_distinct_actions_and_partial_results()
    {
        using var listener = Listen();
        var origin = AuditRecord("example.action", SecurityAuditOutcome.Requested);
        var audit = origin.Audit!;
        var otherAudit = new SecurityAuditEvent(Guid.NewGuid(), audit.Category, "example-action",
            SecurityAuditOutcome.Denied, audit.Initiator, audit.TargetId);
        var other = origin with
        {
            Reference = new(EvidenceSource.AuthorityAudit, new(Guid.NewGuid())),
            Audit = otherAudit, CorrelationId = otherAudit.CorrelationId,
        };
        var queries = new List<EvidenceQuery>();
        var reader = new CallbackReader((query, _) =>
        {
            queries.Add(query);
            return query.TraceId is null ? ValueTask.FromResult(Batch(origin))
                : ValueTask.FromResult(new EvidenceReadBatch(new(0, 0, 0, 0),
                    [new(new(1, origin.Reference.Source, origin.Reference.Id.Value.ToString("D"), -1), origin),
                        new(new(2, other.Reference.Source, other.Reference.Id.Value.ToString("D"), -1), other)],
                    null, false, false, EvidencePageStatus.Partial));
        });
        var viewer = new EvidenceViewModel(new(reader, new Access(), TimeProvider.System, NullLogger<DurableEvidenceQuery>.Instance),
            () => true, NullLogger<EvidenceViewModel>.Instance, initialSource: EvidenceSource.AuthorityAudit);
        await viewer.SearchAsync();
        viewer.Select(origin);
        await viewer.ReadTraceAsync();
        ActivityDisplay.Title(origin).Should().Be(ActivityDisplay.Title(other));
        viewer.Records.Should().HaveCount(2);
        AuditRecordDetails.Create(origin).References.Should().Contain(origin.Audit!.ActionId);
        AuditRecordDetails.Create(other).References.Should().Contain(other.Audit!.ActionId, "a display-name match is not action identity");
        viewer.ActivityStatus.Should().Contain("incomplete").And.NotContain("End of these results");
        viewer.SelectedRecord.Should().BeSameAs(origin);
        viewer.IsStartingRecord(other).Should().BeFalse();
        queries.Should().HaveCount(2);
        queries[1].Source.Should().Be(EvidenceSource.AuthorityAudit);
        queries[1].SessionId.Should().Be(origin.Host!.SessionId);
        queries[1].TraceId.Should().Be(origin.Trace!.TraceId);
        viewer.Close();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Pending_link_exit_restores_immediately_and_stale_success_failure_and_finally_cannot_replace_a_new_search(
        bool back, bool lateFailure)
    {
        using var listener = Listen();
        var origin = AuditRecord("session.provider-profile", SecurityAuditOutcome.Requested);
        var reader = new DelayedLinkedReader(origin);
        var viewer = new EvidenceViewModel(new(reader, new Access(), TimeProvider.System, NullLogger<DurableEvidenceQuery>.Instance),
            () => true, NullLogger<EvidenceViewModel>.Instance, initialSource: EvidenceSource.AuthorityAudit);
        await viewer.SearchAsync();
        viewer.Select(origin);
        var original = viewer.Records;
        var state = (viewer.LoadedPageStatus, viewer.Status, viewer.CanNext);
        var pending = viewer.ReadActivityAsync();
        viewer.CanBackToResults.Should().BeTrue();
        viewer.CanCancelSearch.Should().BeTrue();
        var restored = back ? viewer.BackToResults() : viewer.CancelSearch();
        restored.Should().BeSameAs(origin);
        reader.LinkedToken.IsCancellationRequested.Should().BeTrue();
        pending.IsCompleted.Should().BeFalse("restoration must not wait for an unresponsive reader");
        viewer.Records.Should().BeSameAs(original);
        (viewer.LoadedPageStatus, viewer.Status, viewer.CanNext).Should().Be(state);
        viewer.SelectedRecord.Should().BeSameAs(origin);
        viewer.Source.Should().Be(EvidenceSource.AuthorityAudit);
        viewer.IsLinked.Should().BeFalse();
        var fresh = viewer.SearchAsync();
        viewer.CanCancelSearch.Should().BeTrue();
        if (lateFailure) { reader.Linked.SetException(new IOException("private-error")); }
        else { reader.Linked.SetResult(Batch(origin)); }
        await pending;
        viewer.CanQuery.Should().BeFalse("a retired read's finally must not release a newer search");
        viewer.CanCancelSearch.Should().BeTrue();
        viewer.ActivityStatus.Should().Contain("Searching").And.NotContain("failed").And.NotContain("private");
        var replacement = origin with { Reference = new(EvidenceSource.AuthorityAudit, new(Guid.NewGuid())) };
        reader.Fresh.SetResult(Batch(replacement));
        await fresh;
        viewer.Records.Should().ContainSingle().Which.Should().BeSameAs(replacement);
        viewer.CanQuery.Should().BeTrue();
        viewer.Close();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cancelling_a_link_after_revocation_or_closing_does_not_restore_private_content(bool close)
    {
        using var listener = Listen();
        var access = new Access();
        var origin = AuditRecord("session.provider-profile", SecurityAuditOutcome.Requested);
        var reader = new DelayedLinkedReader(origin);
        var viewer = new EvidenceViewModel(new(reader, access, TimeProvider.System, NullLogger<DurableEvidenceQuery>.Instance),
            () => access.CanInspect, NullLogger<EvidenceViewModel>.Instance, initialSource: EvidenceSource.AuthorityAudit);
        await viewer.SearchAsync();
        viewer.Select(origin);
        var pending = viewer.ReadActivityAsync();
        if (close) { viewer.Close(); }
        else { access.CanInspect = false; viewer.CancelSearch(); }
        reader.LinkedToken.IsCancellationRequested.Should().BeTrue();
        viewer.Records.Should().BeEmpty();
        viewer.LoadedPageStatus.Should().BeNull();
        viewer.SelectedAudit.Should().BeNull();
        reader.Linked.SetResult(Batch(origin));
        await pending;
        viewer.Records.Should().BeEmpty();
        viewer.LoadedPageStatus.Should().BeNull();
        viewer.SelectedRecord.Should().BeNull();
        viewer.Close();
    }

    [Theory]
    [InlineData(EvidencePageStatus.Available, false, true)]
    [InlineData(EvidencePageStatus.Partial, false, false)]
    [InlineData(EvidencePageStatus.Unavailable, false, false)]
    [InlineData(EvidencePageStatus.ScanLimitReached, false, false)]
    [InlineData(EvidencePageStatus.Available, true, false)]
    public async Task Only_complete_empty_linked_diagnostics_say_no_application_logs_were_found(
        EvidencePageStatus status, bool gap, bool complete)
    {
        using var listener = Listen();
        var origin = AuditRecord("session.provider-profile", SecurityAuditOutcome.Requested);
        var reader = new CallbackReader((query, _) => ValueTask.FromResult(query.Source == EvidenceSource.AuthorityAudit
            ? Batch(origin)
            : new EvidenceReadBatch(new(0, 0, 0, 0), [], null, false, false, status,
                gap ? new(null, 0, 0, 0, 0, 0, 1) : null)));
        var viewer = new EvidenceViewModel(new(reader, new Access(), TimeProvider.System, NullLogger<DurableEvidenceQuery>.Instance),
            () => true, NullLogger<EvidenceViewModel>.Instance, initialSource: EvidenceSource.AuthorityAudit);
        await viewer.SearchAsync();
        viewer.Select(origin);
        await viewer.ReadActivityAsync();
        if (complete)
        {
            viewer.ActivityStatus.Should().StartWith("No application logs were found for this audit record.")
                .And.NotContain("linked record is missing").And.NotContain("removed");
        }
        else { viewer.ActivityStatus.Should().NotContain("No application logs were found"); }
        if (gap) { viewer.ActivityStatus.Should().Contain("coverage is incomplete"); }
        viewer.BackToResults().Should().BeSameAs(origin);
        viewer.Close();
    }

    [Fact]
    public async Task Logs_read_failure_names_refresh_without_inventing_access_failure_or_an_empty_result()
    {
        using var listener = Listen();
        var reader = new CallbackReader((_, _) => throw new IOException("private-path"));
        var viewer = new EvidenceViewModel(new(reader, new Access(), TimeProvider.System, NullLogger<DurableEvidenceQuery>.Instance),
            () => true, NullLogger<EvidenceViewModel>.Instance, initialSource: EvidenceSource.Log);
        await viewer.SearchAsync();
        viewer.ActivityStatus.Should().StartWith("Logs search failed.").And.Contain("Choose Refresh")
            .And.NotContain("Choose Search").And.NotContain("storage is accessible").And.NotContain("private")
            .And.NotContain("No application logs were found");
        viewer.HasPage.Should().BeFalse();
        viewer.IsSearching.Should().BeFalse();
        viewer.CanQuery.Should().BeTrue();
        viewer.Close();
    }

    private static EvidenceRecord AuditRecord(string action, SecurityAuditOutcome outcome)
    {
        var host = HostRequest.Create(RequestOrigin.LocalUi);
        var trace = new TraceSnapshot(new string('a', 32), new string('b', 16), null,
            ActivityTraceFlags.Recorded, "Kora.Application", "1", "session.request", ActivityKind.Internal);
        var audit = new SecurityAuditEvent(Guid.NewGuid(), SecurityAuditCategory.SecurityApproval, action,
            outcome, SecurityAuditInitiator.TypedCommand, host.TaskId.Value.ToString("D"));
        return new(new(EvidenceSource.AuthorityAudit, new(Guid.NewGuid())), DateTimeOffset.UtcNow, null,
            EvidenceSegmentStatus.Present, host, trace, audit.CorrelationId, null, null, null, null, null,
            new Dictionary<string, EvidenceValue>(StringComparer.Ordinal), audit, null, [], AuditSequence: 1,
            AuthorityProvenance: new(1, "authority_audit", 1, new string('c', 64), trace.TraceId, trace.SpanId,
                new(1), new(1), null, null, null, null, null,
                [new("session", host.SessionId.Value.ToString("D"), 1, new string('d', 64)),
                    new("metadata", host.SessionId.Value.ToString("D"), 1, new string('e', 64)),
                    new("session-permission", host.SessionId.Value.ToString("D"), 1, new string('f', 64))]));
    }

    private static EvidenceReadBatch Batch(EvidenceRecord record) => new(new(0, 0, 0, 0),
        [new(new(1, record.Reference.Source, record.Reference.Id.Value.ToString("D"), -1), record)], null, false, false);

    private sealed class CallbackReader(Func<EvidenceQuery, CancellationToken, ValueTask<EvidenceReadBatch>> read) : IEvidenceReader
    {
        public ValueTask<EvidenceReadBatch> ReadAsync(EvidenceQuery query, EvidenceReadCheckpoint? checkpoint,
            HostRequest request, DateTimeOffset now, CancellationToken cancellationToken) => read(query, cancellationToken);
    }

    private sealed class DelayedLinkedReader(EvidenceRecord origin) : IEvidenceReader
    {
        private int calls;
        internal TaskCompletionSource<EvidenceReadBatch> Linked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource<EvidenceReadBatch> Fresh { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal CancellationToken LinkedToken { get; private set; }
        public ValueTask<EvidenceReadBatch> ReadAsync(EvidenceQuery query, EvidenceReadCheckpoint? checkpoint,
            HostRequest request, DateTimeOffset now, CancellationToken cancellationToken)
        {
            if (++calls == 1) { return ValueTask.FromResult(Batch(origin)); }
            if (calls == 2) { LinkedToken = cancellationToken; return new(Linked.Task); }
            return new(Fresh.Task);
        }
    }

    [Fact]
    public void Activity_rows_separate_action_outcome_message_and_local_source_metadata()
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(20000);
        var log = new EvidenceRecord(new(EvidenceSource.Log, new(Guid.NewGuid())), now, null,
            EvidenceSegmentStatus.Present, null, null, null, null, "Error", "Connection", 1, "Connection refused",
            new Dictionary<string, EvidenceValue>(StringComparer.Ordinal), null, null, [], EventName: "Connect");
        ActivityDisplay.Title(log).Should().Be("Connection refused");
        ActivityDisplay.Severity(log).Should().Be("Error");
        ActivityDisplay.Outcome(log).Should().Be("Error", "diagnostic rows lead with their recorded severity");
        ActivityDisplay.Metadata(log).Should().Be(LocalTimeDisplay.Format(now) + " · Diagnostic log");
        ActivityDisplay.Explanation(log).Should().Be("Connection refused");
        ActivityDisplay.References(log).Should().Contain("Event: Connect").And.Contain("Source: Connection");
        var audit = log with
        {
            Reference = new(EvidenceSource.AuthorityAudit, new(Guid.NewGuid())),
            Audit = new SecurityAuditEvent(Guid.NewGuid(), SecurityAuditCategory.ApplicationExecution,
                "host.query.version", SecurityAuditOutcome.Failed, SecurityAuditInitiator.LocalUser, "application.current"),
        };
        ActivityDisplay.Title(audit).Should().Be("Check the app version");
        ActivityDisplay.Outcome(audit).Should().Be("Failed");
        ActivityDisplay.Severity(audit).Should().BeEmpty();
        ActivityDisplay.Metadata(audit).Should().EndWith("Committed interaction audit");
        ActivityDisplay.Title(log with { Text = null }).Should().Be("Diagnostic log: no message is available on this page.");
        ActivityDisplay.Metadata(log with { ObservedUtc = null, CommittedUtc = null }).Should().Be("Diagnostic log");
    }

    private sealed class ActivityClock : TimeProvider
    {
        internal DateTimeOffset Now { get; set; } = new(2026, 12, 14, 16, 30, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
        public override TimeZoneInfo LocalTimeZone { get; } =
            TimeZoneInfo.CreateCustomTimeZone("Test", TimeSpan.FromHours(10), "Test", "Test");
    }

    [Fact]
    public async Task Local_today_freezes_the_range_for_next_page_and_clear_filters_retires_the_snapshot()
    {
        using var listener = Listen();
        var clock = new ActivityClock();
        var reader = new RecoverableReader { Available = true, ScanLimit = true };
        var viewer = new EvidenceViewModel(new(reader, new Access(), clock, NullLogger<DurableEvidenceQuery>.Instance),
            () => true, NullLogger<EvidenceViewModel>.Instance, clock, EvidenceSource.Log)
        {
            FromFilter = "2025-01-01T00:00:00Z", Period = "Today", Severity = EvidenceSeverity.Information, SafeText = "test",
        };
        reader.Queries.Should().BeEmpty();
        await viewer.SearchAsync();
        var search = reader.Queries.Single();
        search.FromUtc.Should().Be(new DateTimeOffset(2026, 12, 14, 14, 0, 0, TimeSpan.Zero));
        search.UntilUtc.Should().Be(clock.Now);
        search.Severity.Should().Be(EvidenceSeverity.Information);
        viewer.ActivityStatus.Should().Contain("scan limit").And.Contain("More records are available").And.NotContain("End of");
        clock.Now = clock.Now.AddMinutes(2);
        await viewer.NextAsync();
        reader.Queries[1].Should().Be(search);
        reader.Checkpoints[1].Should().NotBeNull();
        viewer.Select(viewer.Records.Single());
        viewer.ResetSearch(EvidenceSource.Log);
        viewer.SelectionDetails.Should().BeEmpty();
        viewer.CanNext.Should().BeFalse();
        reader.Queries.Should().HaveCount(2);
        await viewer.SearchAsync();
        reader.Queries[2].Should().Be(new EvidenceQuery
        {
            Source = EvidenceSource.Log, Order = EvidenceOrder.NewestFirst, Severity = EvidenceSeverity.Information,
            FromUtc = clock.Now.AddHours(-1), UntilUtc = clock.Now,
        });
        viewer.Close();
    }

    [Theory]
    [InlineData(EvidenceSource.Log)]
    [InlineData(EvidenceSource.Audit)]
    [InlineData(EvidenceSource.Span)]
    [InlineData(EvidenceSource.Link)]
    [InlineData(EvidenceSource.DailyLog)]
    [InlineData(EvidenceSource.CombinedLog)]
    [InlineData(EvidenceSource.AuthorityAudit)]
    [InlineData(EvidenceSource.All)]
    public async Task Missing_source_requires_explicit_fresh_search_and_truthful_terminal_outcomes(EvidenceSource source)
    {
        var completed = new List<Activity>();
        using var listener = Listen(completed);
        var reader = new RecoverableReader();
        var viewer = new EvidenceViewModel(new(reader, new Access(), TimeProvider.System,
            NullLogger<DurableEvidenceQuery>.Instance), () => true, NullLogger<EvidenceViewModel>.Instance)
        {
            Source = source,
            SafeText = "private-query-never-tagged",
        };
        await viewer.SearchAsync();
        viewer.Status.Should().StartWith("Unavailable: 0 records.")
            .And.Contain("could not be read").And.Contain("A complete or empty result is not confirmed")
            .And.Contain("Verify source access").And.Contain("fresh search").And.NotContain("End of this filtered snapshot");
        viewer.LoadedPageStatus.Should().Be(EvidencePageStatus.Unavailable);
        viewer.Records.Should().BeEmpty();
        viewer.CanNext.Should().BeFalse();
        viewer.CanQuery.Should().BeTrue();
        AssertTerminal(completed, HostOperationOutcome.Failed);
        reader.Queries.Should().ContainSingle();
        reader.Checkpoints.Should().Equal([null]);
        var unavailable = viewer.CaptureVoicePage();
        reader.Available = true;
        unavailable().Should().BeTrue();
        viewer.LoadedPageStatus.Should().Be(EvidencePageStatus.Unavailable);
        reader.Queries.Should().ContainSingle();

        completed.Clear();
        await viewer.SearchAsync();
        viewer.Records.Should().ContainSingle().Which.Should().BeSameAs(reader.Record);
        unavailable().Should().BeFalse();
        viewer.LoadedPageStatus.Should().Be(EvidencePageStatus.Available);
        viewer.Records.Single().Text.Should().Be("private-evidence-never-tagged");
        viewer.Status.Should().StartWith("Available: 1 records. End of this filtered snapshot.")
            .And.NotContain("could not be read");
        reader.Queries.Should().HaveCount(2);
        reader.Queries[1].Should().NotBeSameAs(reader.Queries[0]);
        reader.Checkpoints.Should().Equal([null, null]);
        AssertTerminal(completed, HostOperationOutcome.Completed);
        viewer.Close();
    }

    [Theory]
    [InlineData(EvidenceSource.Log)]
    [InlineData(EvidenceSource.Audit)]
    [InlineData(EvidenceSource.Span)]
    [InlineData(EvidenceSource.Link)]
    [InlineData(EvidenceSource.DailyLog)]
    [InlineData(EvidenceSource.CombinedLog)]
    [InlineData(EvidenceSource.AuthorityAudit)]
    [InlineData(EvidenceSource.All)]
    public async Task Available_empty_source_is_a_completed_zero_record_snapshot(EvidenceSource source)
    {
        var completed = new List<Activity>();
        using var listener = Listen(completed);
        var reader = new RecoverableReader { Available = true, Empty = true };
        var viewer = new EvidenceViewModel(new(reader, new Access(), TimeProvider.System,
            NullLogger<DurableEvidenceQuery>.Instance), () => true, NullLogger<EvidenceViewModel>.Instance) { Source = source };
        await viewer.SearchAsync();
        viewer.Status.Should().StartWith("Available: 0 records. End of this filtered snapshot.")
            .And.NotContain("could not be read");
        viewer.Records.Should().BeEmpty();
        viewer.LoadedPageStatus.Should().Be(EvidencePageStatus.Available);
        viewer.CanNext.Should().BeFalse();
        if (source == EvidenceSource.All)
        {
            viewer.Status.Should().Contain("Session/conversation sources are unavailable");
        }
        AssertTerminal(completed, HostOperationOutcome.Completed);
        viewer.Close();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Identical_empty_pages_do_not_renew_voice_disclosure_after_refresh_or_retirement(bool refresh)
    {
        using var listener = Listen();
        var reader = new RecoverableReader { Available = true, Empty = true };
        var viewer = new EvidenceViewModel(new(reader, new Access(), TimeProvider.System,
            NullLogger<DurableEvidenceQuery>.Instance), () => true, NullLogger<EvidenceViewModel>.Instance);
        using var input = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
            HostActivityLayer.Application, HostOperation.Request);
        var session = HostActivity.RequireCurrent().Request.SessionId;
        (await viewer.ReadLogAsync(false, session, () => true, () => true)).Should().BeTrue();
        var original = viewer.CaptureVoicePage();
        original().Should().BeTrue();
        var revision = viewer.FilterRevision;
        if (refresh)
        {
            await viewer.SearchAsync();
            viewer.FilterRevision.Should().Be(revision);
            viewer.LoadedPageStatus.Should().Be(EvidencePageStatus.Available);
            viewer.Records.Should().BeEmpty();
        }
        else
        {
            viewer.RetirePresentation();
            viewer.LoadedPageStatus.Should().BeNull();
        }
        original().Should().BeFalse();
        viewer.Close();
    }

    [Theory]
    [InlineData(EvidencePageStatus.Unavailable, false, false)]
    [InlineData(EvidencePageStatus.Unavailable, true, false)]
    [InlineData(EvidencePageStatus.Available, true, false)]
    [InlineData(EvidencePageStatus.Partial, true, false)]
    [InlineData(EvidencePageStatus.ScanLimitReached, true, true)]
    public async Task Typed_page_and_included_source_failures_never_claim_success_even_with_records(
        EvidencePageStatus status, bool includedFailure, bool scanLimit)
    {
        var completed = new List<Activity>();
        using var listener = Listen(completed);
        var reader = new RecoverableReader
        {
            Available = true, Status = status, IncludedFailure = includedFailure, ScanLimit = scanLimit,
        };
        var viewer = new EvidenceViewModel(new(reader, new Access(), TimeProvider.System,
            NullLogger<DurableEvidenceQuery>.Instance), () => true, NullLogger<EvidenceViewModel>.Instance);
        await viewer.SearchAsync();
        viewer.Status.Should().StartWith(status + ": 1 records.").And.Contain("could not be read")
            .And.Contain("fresh search").And.NotContain("End of this filtered snapshot");
        viewer.Records.Should().ContainSingle();
        viewer.Status.Should().EndWith(EvidencePage.StorageDisclosure);
        var desktop = completed.Single(activity => string.Equals(activity.Source.Name, "Kora.Desktop", StringComparison.Ordinal));
        desktop.GetTagItem("kora.outcome").Should().Be(nameof(HostOperationOutcome.Failed));
        desktop.Status.Should().Be(ActivityStatusCode.Error);
        viewer.Close();
    }

    [Theory]
    [InlineData(EvidenceSource.CombinedLog)]
    [InlineData(EvidenceSource.AuthorityAudit)]
    public async Task Bounded_scan_disclosure_and_continuation_remain_available_without_source_failure(EvidenceSource source)
    {
        var completed = new List<Activity>();
        using var listener = Listen(completed);
        var reader = new RecoverableReader { Available = true, ScanLimit = true };
        var viewer = new EvidenceViewModel(new(reader, new Access(), TimeProvider.System,
            NullLogger<DurableEvidenceQuery>.Instance), () => true, NullLogger<EvidenceViewModel>.Instance) { Source = source };
        await viewer.SearchAsync();
        viewer.Status.Should().StartWith("ScanLimitReached: 1 records. More pages are available.")
            .And.EndWith(source == EvidenceSource.AuthorityAudit ? EvidencePage.AuthorityDisclosure : EvidencePage.StorageDisclosure);
        viewer.CanNext.Should().BeTrue();
        AssertTerminal(completed, HostOperationOutcome.Completed);
        viewer.Close();
    }

    [WindowsFact]
    public async Task Native_view_model_reads_current_user_store_pages_filters_and_segments_without_model_or_window()
    {
        using var fixture = new OwnedStorageFixture();
        using var listener = Listen();
        var sink = new WindowsSqliteEvidenceSink(fixture);
        var request = HostRequest.Create(RequestOrigin.LocalUi);
        var trace = new TraceSnapshot(new string('a', 32), new string('b', 16), null,
            ActivityTraceFlags.Recorded, "Kora.Application", "1.0.0", "session.request", ActivityKind.Internal);
        sink.WriteActivity(new(new(Guid.NewGuid()), trace, request, DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow, HostOperationOutcome.Completed, [new(new string('c', 32), new string('d', 16))]));
        var service = new DurableEvidenceQuery(new WindowsSqliteEvidenceReader(sink), new Access(),
            TimeProvider.System, NullLogger<DurableEvidenceQuery>.Instance);
        var viewer = new EvidenceViewModel(service, () => true, NullLogger<EvidenceViewModel>.Instance)
        {
            Source = EvidenceSource.Span, SessionFilter = request.SessionId.Value.ToString("D"),
            TaskFilter = request.TaskId.Value.ToString("D"), TraceFilter = trace.TraceId, SafeText = "session.request",
        };
        await viewer.SearchAsync();
        viewer.Records.Should().ContainSingle();
        viewer.Records[0].Reference.Citation.Should().StartWith("kora-evidence:span:");
        viewer.Records[0].Reference.Source.Should().Be(EvidenceSource.Span);
        viewer.Records[0].Retention.Should().Be(EvidenceSegmentStatus.Present);
        viewer.Records[0].Trace.Should().Be(trace);
        viewer.Select(viewer.Records[0]);
        viewer.CanReadTrace.Should().BeTrue();
        viewer.Segments.Should().ContainSingle();
        await viewer.ReadTraceAsync();
        viewer.Records.Should().HaveCount(2);
        viewer.Select(viewer.Records.First(record => record.Reference.Source == EvidenceSource.Span));
        await viewer.NavigateAsync(viewer.Segments[0]);
        viewer.Status.Should().Contain("failed");
        viewer.LoadedPageStatus.Should().BeNull();
        viewer.Source = EvidenceSource.Conversation;
        await viewer.SearchAsync();
        viewer.Status.Should().StartWith("Unavailable");
        viewer.SessionFilter = "not-a-guid";
        await viewer.SearchAsync();
        viewer.Status.Should().Contain("nonzero hyphenated GUIDs").And.NotContain("FormatException");
        viewer.Close();
        viewer.Close();
        viewer.CanQuery.Should().BeFalse();
        viewer.Records.Should().BeEmpty();
        viewer.LoadedPageStatus.Should().BeNull();
        viewer.SafeText.Should().BeEmpty();
    }

    [Fact]
    public async Task Late_content_cancellation_gate_revoke_and_parallel_queries_do_not_restore_closed_presentation()
    {
        using var listener = Listen();
        var reader = new HeldReader();
        var access = new Access();
        var service = new DurableEvidenceQuery(reader, access, TimeProvider.System, NullLogger<DurableEvidenceQuery>.Instance);
        var viewer = new EvidenceViewModel(service, () => access.CanInspect, NullLogger<EvidenceViewModel>.Instance);
        viewer.EventIdFilter = "0";
        viewer.TraceFilter = new string('a', 32);
        viewer.CategoryFilter = "Exact.Category";
        viewer.ActionIdFilter = "Exact Action";
        var pending = viewer.SearchAsync();
        await viewer.SearchAsync();
        reader.Calls.Should().Be(1);
        viewer.Close();
        viewer.EventIdFilter.Should().BeEmpty();
        viewer.TraceFilter.Should().BeEmpty();
        viewer.CategoryFilter.Should().BeEmpty();
        viewer.ActionIdFilter.Should().BeEmpty();
        reader.Token.WaitHandle.SafeWaitHandle.IsClosed.Should().BeFalse();
        reader.Completion.SetResult(new(new(0, 0, 0, 0), [], null, false, false));
        await pending;
        var retiredToken = () => reader.Token.WaitHandle;
        retiredToken.Should().Throw<ObjectDisposedException>();
        viewer.LoadedPageStatus.Should().BeNull();
        viewer.Status.Should().Contain("cancelled");
        var denied = new EvidenceViewModel(service, () => false, NullLogger<EvidenceViewModel>.Instance);
        await denied.SearchAsync();
        denied.Status.Should().Contain("failed");
        denied.Close();
        var incomplete = new EvidenceViewModel(service, () => true, NullLogger<EvidenceViewModel>.Instance);
        await incomplete.NextAsync();
        incomplete.Status.Should().Contain("failed");
        var invalid = () => incomplete.Select(new(new(EvidenceSource.Log, new(Guid.NewGuid())),
            DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, EvidenceSegmentStatus.Present, null, null, null, null,
            null, null, null, null, new Dictionary<string, EvidenceValue>(StringComparer.Ordinal), null, null, []));
        invalid.Should().Throw<InvalidOperationException>();
        incomplete.Close();
    }

    [Fact]
    public void Native_evidence_contract_uses_accessible_inert_themed_controls_and_no_clipboard_or_model_surface()
    {
        var source = Read("EvidenceView.axaml");
        var document = XDocument.Parse(source);
        source.Should().Contain("DynamicResource").And.Contain("AutomationProperties.Name")
            .And.NotContain("View raw data").And.NotContain("Ask about this page")
            .And.NotContain("Technical tools").And.NotContain("Export this page")
            .And.NotContain("WebView").And.NotContain("SelectableTextBlock").And.NotContain("MaxLength");
        document.Descendants().Where(element => element.Name.LocalName is "TextBox")
            .Select(element => element.Attribute("Text")!.Value).Should().BeEquivalentTo(["{Binding ScopeSearch}", "{Binding SafeText}"]);
        source.Should().NotContain("Advanced filters (optional)").And.NotContain("Search by exact fields")
            .And.NotContain("{Binding Sources}").And.Contain("{Binding Severity}").And.Contain("{Binding AuditOutcome}");
        foreach (var field in document.Descendants().Where(element => string.Equals(element.Name.LocalName, "TextBox", StringComparison.Ordinal)))
        {
            field.Attribute("ContextMenu")!.Value.Should().Be("{x:Null}");
            field.Attribute("ContextFlyout")!.Value.Should().Be("{x:Null}");
            field.Attribute("AutomationProperties.Name")!.Value.Should().NotBeNullOrWhiteSpace();
        }
        Read("EvidenceView.axaml.cs").Should().Contain("RoutingStrategies.Tunnel")
            .And.Contain("CopyingToClipboard").And.Contain("CuttingToClipboard").And.NotContain("Clipboard.");
        Read("SystemTrayController.cs").Should().Contain("new NativeMenuItem(\"Diagnostics\")");
        Read("Program.cs").Should().Contain("new WindowsSegmentedEvidenceReader(provider.GetRequiredService<WindowsSegmentedEvidenceSink>(),")
            .And.Contain("provider.GetRequiredService<ILogger<WindowsSegmentedEvidenceReader>>())");
        Read("App.axaml.cs").Should().Contain("evidenceWindow?.Dispose()");
        Read("DesktopEvidenceAccess.cs").Should().Contain("IsReady").And.Contain("IsHandoffRecoveryRequired")
            .And.Contain("CanRevealPrivatePresentation");
        Read("EvidenceWindowController.cs").Should().Contain("PrivacyClosureRequested +=")
            .And.Contain("CloseView()").And.Contain("oldView.Dispose()").And.NotContain("ShowDialog");
    }

    private static string Read(string name)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, ".github", "copilot-instructions.md")))
        {
            directory = directory.Parent;
        }
        return File.ReadAllText(Path.Combine(directory!.FullName, "src", "Kora", name));
    }

    private static void AssertTerminal(List<Activity> completed, HostOperationOutcome outcome)
    {
        completed.Should().HaveCount(2);
        var desktop = completed.Single(activity => string.Equals(activity.Source.Name, "Kora.Desktop", StringComparison.Ordinal));
        var query = completed.Single(activity => string.Equals(activity.Source.Name, "Kora.Application", StringComparison.Ordinal));
        query.ParentSpanId.Should().Be(desktop.SpanId);
        completed.Should().OnlyContain(activity => string.Equals(activity.OperationName, "evidence.query", StringComparison.Ordinal)
            && Equals(activity.GetTagItem("kora.outcome"), outcome.ToString())
            && activity.Status == (outcome == HostOperationOutcome.Completed ? ActivityStatusCode.Ok : ActivityStatusCode.Error));
        completed.SelectMany(activity => activity.Baggage).Should().BeEmpty();
        completed.SelectMany(activity => activity.Tags).Should().NotContain(tag => tag.Value != null
            && (tag.Value.Contains("private-query", StringComparison.Ordinal)
                || tag.Value.Contains("private-evidence", StringComparison.Ordinal)
                || tag.Value.Contains("private-path", StringComparison.Ordinal)));
    }

    private static ActivityListener Listen(List<Activity>? completed = null)
    {
        var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = activity => completed?.Add(activity),
        };
        ActivitySource.AddActivityListener(listener);
        return listener;
    }

    private sealed class Access : IEvidenceQueryAccess { public bool CanInspect { get; set; } = true; }
    private sealed class RecoverableReader : IEvidenceReader
    {
        internal bool Available { get; set; }
        internal bool Empty { get; init; }
        internal bool IncludedFailure { get; init; }
        internal bool ScanLimit { get; init; }
        internal EvidencePageStatus? Status { get; init; }
        internal List<EvidenceQuery> Queries { get; } = [];
        internal List<EvidenceReadCheckpoint?> Checkpoints { get; } = [];
        internal EvidenceRecord Record { get; private set; } = null!;

        public ValueTask<EvidenceReadBatch> ReadAsync(EvidenceQuery query, EvidenceReadCheckpoint? checkpoint,
            HostRequest request, DateTimeOffset now, CancellationToken cancellationToken)
        {
            Queries.Add(query);
            Checkpoints.Add(checkpoint);
            if (!Available) { throw new FileNotFoundException("private-path-never-tagged"); }
            var source = query.Source is EvidenceSource.All or EvidenceSource.CombinedLog ? EvidenceSource.Log : query.Source;
            Record = new(new(source, new(Guid.NewGuid())), now, null, EvidenceSegmentStatus.Present,
                request, null, null, null, source == EvidenceSource.Log ? "Information" : null, null, null, "private-evidence-never-tagged",
                new Dictionary<string, EvidenceValue>(StringComparer.Ordinal), null, null, []);
            return new(new EvidenceReadBatch(new(1, 1, 1, 1),
                Empty ? [] : [new(new(1, source, Record.Reference.Id.Value.ToString("D"), 0), Record)],
                null, ScanLimit, ScanLimit, Status, UnavailableSources: IncludedFailure ? [source] : null));
        }
    }

    private sealed class HeldReader : IEvidenceReader
    {
        internal TaskCompletionSource<EvidenceReadBatch> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal int Calls { get; private set; }
        internal CancellationToken Token { get; private set; }
        public ValueTask<EvidenceReadBatch> ReadAsync(EvidenceQuery query, EvidenceReadCheckpoint? checkpoint,
            HostRequest request, DateTimeOffset now, CancellationToken cancellationToken)
        {
            Calls++;
            Token = cancellationToken;
            return new(Completion.Task);
        }
    }
}

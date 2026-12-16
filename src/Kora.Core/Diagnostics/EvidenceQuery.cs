using System.Diagnostics;

using Kora.Core.Auditing;
using Kora.Core.Hosting;

namespace Kora.Core.Diagnostics;

public sealed record EvidenceQuery
{
    private static readonly Dictionary<string, EvidenceSeverity> Levels =
        Enum.GetValues<EvidenceSeverity>().ToDictionary(level => level.ToString(), StringComparer.Ordinal);

    public EvidenceSource Source { get; init; } = EvidenceSource.All;
    public int Limit { get; init; } = 50;
    public EvidenceOrder Order { get; init; }
    public bool ApplicationOnly { get; init; }
    public EvidenceReference? Record { get; init; }
    public HostId<SessionIdentity>? SessionId { get; init; }
    public HostId<TaskIdentity>? TaskId { get; init; }
    public HostId<RequestIdentity>? RequestId { get; init; }
    public HostId<InvocationIdentity>? InvocationId { get; init; }
    public Guid? ApprovalId { get; init; }
    public Guid? CorrelationId { get; init; }
    public string? TraceId { get; init; }
    public string? SpanId { get; init; }
    public string? ParentSpanId { get; init; }
    public TraceParentKind TraceParentKind { get; init; }
    public string? TraceSource { get; init; }
    public TraceSourceVersionAvailability TraceSourceVersionAvailability { get; init; }
    public string? TraceSourceVersion { get; init; }
    public string? ActivityName { get; init; }
    public ActivityKind? ActivityKind { get; init; }
    public ActivityTraceFlags? TraceFlags { get; init; }
    public HostOperationOutcome? Outcome { get; init; }
    public EvidenceContentAvailability ContentAvailability { get; init; }
    public string? EventName { get; init; }
    public string? ExceptionType { get; init; }
    public long? FromAuditSequence { get; init; }
    public long? UntilAuditSequence { get; init; }
    public DateTimeOffset? FromUtc { get; init; }
    public DateTimeOffset? UntilUtc { get; init; }
    public DateTimeOffset? FromDueUtc { get; init; }
    public DateTimeOffset? UntilDueUtc { get; init; }
    /// <summary>Inclusive minimum diagnostic level. Null leaves the level unrestricted.</summary>
    public EvidenceSeverity? Severity { get; init; }
    public int? EventId { get; init; }
    public string? Category { get; init; }
    public string? ActionId { get; init; }
    public SecurityAuditOutcome? AuditOutcome { get; init; }
    public EvidencePropertyFilter? Property { get; init; }
    public string? Text { get; init; }

    public bool MatchesSeverity(string? level) => Severity is not { } minimum
        || level is not null && Levels.TryGetValue(level, out var actual) && actual >= minimum;

    public bool MatchesRetainedMetadata(EvidenceRecord record)
    {
        record.Trace?.Validate();
        return (!ApplicationOnly || record.Host is null)
        && (TraceParentKind switch
        {
            TraceParentKind.Any => true,
            TraceParentKind.ObservedRoot => record.Trace is { ParentSpanId: null },
            TraceParentKind.ObservedChild => record.Trace?.ParentSpanId is not null,
            _ => throw new InvalidOperationException("The trace parent kind is invalid."),
        })
        && (TraceSource is null || string.Equals(record.Trace?.Source, TraceSource, StringComparison.Ordinal))
        && (ActivityName is null || string.Equals(record.Trace?.Name, ActivityName, StringComparison.Ordinal))
        && (ActivityKind is null || record.Trace?.Kind == ActivityKind)
        && (TraceFlags is null || record.Trace?.Flags == TraceFlags)
        && (TraceSourceVersionAvailability switch
        {
            TraceSourceVersionAvailability.Any => true,
            TraceSourceVersionAvailability.Absent => record.Trace is { SourceVersion: null },
            TraceSourceVersionAvailability.Present => record.Trace?.SourceVersion is not null,
            TraceSourceVersionAvailability.Exact => record.Trace is { SourceVersion: { } version }
                && string.Equals(version, TraceSourceVersion, StringComparison.Ordinal),
            _ => throw new InvalidOperationException("The trace source version availability is invalid."),
        })
        && (ParentSpanId is null || string.Equals(record.Trace?.ParentSpanId, ParentSpanId, StringComparison.Ordinal))
        && MatchesSeverity(record.Level)
        && (Outcome is null || record.Outcome == Outcome)
        && (EventName is null || string.Equals(record.EventName, EventName, StringComparison.Ordinal))
        && (ExceptionType is null || string.Equals(record.ExceptionType, ExceptionType, StringComparison.Ordinal))
        && (FromAuditSequence is null || record.AuditSequence >= FromAuditSequence)
        && (UntilAuditSequence is null || record.AuditSequence <= UntilAuditSequence)
        && (FromDueUtc is null || record.DueUtc >= FromDueUtc)
        && (UntilDueUtc is null || record.DueUtc <= UntilDueUtc)
        && (ContentAvailability switch
        {
            EvidenceContentAvailability.Any => true,
            EvidenceContentAvailability.Present => !record.ContentOmitted,
            EvidenceContentAvailability.Omitted => record.ContentOmitted,
            _ => throw new InvalidOperationException("The evidence content availability is invalid."),
        });
    }
}

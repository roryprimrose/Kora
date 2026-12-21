using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;

using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora;

internal sealed partial class EvidenceViewModel
{
    private EvidenceSource source = initialSource;
    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private const string LastHour = "Last hour";
    private const string Today = "Today";
    private const string Retained = "Any time";
    private const string LastDay = "Last 24 hours";
    private const string LastQuarterHour = "Last 15 minutes";
    private const string LastWeek = "Last 7 days";
    private const string Custom = "Custom";
    public static IReadOnlyList<string> Periods { get; } = [LastQuarterHour, LastHour, LastDay, Today, LastWeek, Retained, Custom];
    private string period = initialSource == EvidenceSource.AuthorityAudit ? LastDay
        : initialSource == EvidenceSource.Log ? LastHour : Retained;
    private string safeText = string.Empty;
    private string sessionFilter = string.Empty;
    private string taskFilter = string.Empty;
    private string traceFilter = string.Empty;
    private string spanFilter = string.Empty;
    private string parentSpanFilter = string.Empty;
    private TraceParentKindChoice traceParentKind = TraceParentKindChoices[0];
    private string traceSourceFilter = string.Empty;
    private string traceSourceVersionFilter = string.Empty;
    private TraceSourceVersionAvailability traceVersionAvailability;
    private string activityNameFilter = string.Empty;
    private ActivityKindChoice activityKind = ActivityKindChoices[0];
    private TraceFlagsChoice traceFlags = TraceFlagsChoices[0];
    private OutcomeChoice outcome = OutcomeChoices[0];
    private EvidenceContentAvailability contentAvailability;
    private string requestFilter = string.Empty;
    private string invocationFilter = string.Empty;
    private string approvalFilter = string.Empty;
    private string correlationFilter = string.Empty;
    private string fromFilter = string.Empty;
    private string untilFilter = string.Empty;
    private string fromDueFilter = string.Empty;
    private string untilDueFilter = string.Empty;
    private string eventIdFilter = string.Empty;
    private string categoryFilter = string.Empty;
    private string actionIdFilter = string.Empty;
    private string eventNameFilter = string.Empty;
    private string exceptionTypeFilter = string.Empty;
    private string fromAuditSequenceFilter = string.Empty;
    private string untilAuditSequenceFilter = string.Empty;
    private EvidenceSeverity? severity = initialSource == EvidenceSource.Log ? EvidenceSeverity.Information : null;
    private SecurityAuditOutcome? auditOutcome;
    private bool applicationOnly;
    private DateTimeOffset? fromLocalDate;
    private DateTimeOffset? untilLocalDate;
    private TimeSpan? fromLocalTime;
    private TimeSpan? untilLocalTime;
    internal event EventHandler? FiltersChanged;

    public static IReadOnlyList<EvidenceSeverity> Severities { get; } = Enum.GetValues<EvidenceSeverity>();
    public static IReadOnlyList<SecurityAuditOutcome> AuditOutcomes { get; } = Enum.GetValues<SecurityAuditOutcome>();
    public sealed record OutcomeChoice(HostOperationOutcome? Value, string Label)
    {
        public override string ToString() => Label;
    }
    public static IReadOnlyList<OutcomeChoice> OutcomeChoices { get; } =
        [new(null, "Any"), .. Enum.GetValues<HostOperationOutcome>().Select(value => new OutcomeChoice(value, value.ToString()))];
    public sealed record ActivityKindChoice(ActivityKind? Value, string Label)
    {
        public override string ToString() => Label;
    }
    public sealed record TraceFlagsChoice(ActivityTraceFlags? Value, string Label)
    {
        public override string ToString() => Label;
    }
    public static IReadOnlyList<ActivityKindChoice> ActivityKindChoices { get; } =
        [new(null, "Any"), .. Enum.GetValues<ActivityKind>().Select(value => new ActivityKindChoice(value, value.ToString()))];
    public static IReadOnlyList<TraceFlagsChoice> TraceFlagsChoices { get; } =
        [new(null, "Any"), .. Enum.GetValues<ActivityTraceFlags>().Where(TraceSnapshot.IsValidFlags)
            .Select(value => new TraceFlagsChoice(value, value.ToString()))];
    public sealed record TraceParentKindChoice(TraceParentKind Value, string Label)
    {
        public override string ToString() => Label;
    }
    public static IReadOnlyList<TraceParentKindChoice> TraceParentKindChoices { get; } =
        [new(TraceParentKind.Any, "Any"), new(TraceParentKind.ObservedRoot, "Root"), new(TraceParentKind.ObservedChild, "Child")];

    public EvidenceSource Source
    {
        get => source;
        set
        {
            ChangeFilter(ref source, value);
            OnPropertyChanged(nameof(SearchHint));
            OnPropertyChanged(nameof(IsAudit));
            OnPropertyChanged(nameof(IsLogs));
            OnPropertyChanged(nameof(SearchLabel));
            OnPropertyChanged(nameof(DestinationTitle));
            OnPropertyChanged(nameof(DestinationDescription));
        }
    }
    public bool IsAudit => Source is EvidenceSource.AuthorityAudit or EvidenceSource.Audit;
    public bool IsLogs => Source == EvidenceSource.Log;
    public string DestinationTitle => linkedView switch
    {
        LinkedView.Trace => "Events for this operation",
        LinkedView.Diagnostics => "Application logs",
        LinkedView.Request => "Matching request records",
        LinkedView.Segment => "Referenced event",
        _ => IsLogs ? "Logs" : "Audit",
    };
    public string DestinationDescription => linkedView == LinkedView.Request
        ? "Records matching this request and audit reference, not the full history."
        : linkedView == LinkedView.Trace ? "Saved events for the same conversation and recorded operation, across retained dates and without the previous search filters. More records may be available. This is not a parent-and-child view or a complete action history."
        : linkedView == LinkedView.Segment ? "One exact saved event from a recorded reference. The reference does not establish a parent-and-child relationship."
        : IsLinked ? string.Empty : IsLogs ? "App events, warnings and errors."
        : Source == EvidenceSource.Audit ? "Recorded diagnostic audit details; not committed interaction receipts."
        : "Requests, decisions and recorded outcomes.";
    public string SearchLabel => IsAudit ? "Search audit" : "Search logs";
    public string SearchHint => IsAudit ? "Search recorded actions" : "Search messages or saved values";
    public string Period
    {
        get => period;
        set
        {
            if (!string.Equals(value, Retained, StringComparison.Ordinal))
            {
                FromFilter = string.Empty;
                UntilFilter = string.Empty;
            }
            ChangeFilter(ref period, value);
            OnPropertyChanged(nameof(ShowCustomPeriod));
        }
    }
    public bool ShowCustomPeriod => string.Equals(Period, Custom, StringComparison.Ordinal);
    public DateTimeOffset? FromLocalDate { get => fromLocalDate; set => ChangeFilter(ref fromLocalDate, value); }
    public DateTimeOffset? UntilLocalDate { get => untilLocalDate; set => ChangeFilter(ref untilLocalDate, value); }
    public TimeSpan? FromLocalTime { get => fromLocalTime; set => ChangeFilter(ref fromLocalTime, value); }
    public TimeSpan? UntilLocalTime { get => untilLocalTime; set => ChangeFilter(ref untilLocalTime, value); }
    public bool ApplicationOnly
    {
        get => applicationOnly;
        set
        {
            if (value) { SessionFilter = string.Empty; }
            ChangeFilter(ref applicationOnly, value);
            SynchronizeScopeChoice();
        }
    }
    public string SafeText { get => safeText; set => ChangeFilter(ref safeText, value); }
    public string SessionFilter
    {
        get => sessionFilter;
        set
        {
            if (value.Length != 0) { ApplicationOnly = false; }
            ChangeFilter(ref sessionFilter, value);
            SynchronizeScopeChoice();
        }
    }
    public string TaskFilter { get => taskFilter; set => ChangeFilter(ref taskFilter, value); }
    public string TraceFilter { get => traceFilter; set => ChangeFilter(ref traceFilter, value); }
    public string SpanFilter { get => spanFilter; set => ChangeFilter(ref spanFilter, value); }
    public string ParentSpanFilter { get => parentSpanFilter; set => ChangeFilter(ref parentSpanFilter, value); }
    public TraceParentKindChoice ParentKind { get => traceParentKind; set => ChangeFilter(ref traceParentKind, value); }
    public string TraceSourceFilter { get => traceSourceFilter; set => ChangeFilter(ref traceSourceFilter, value); }
    public string TraceSourceVersionFilter { get => traceSourceVersionFilter; set => ChangeFilter(ref traceSourceVersionFilter, value); }
    public TraceSourceVersionAvailability TraceVersionAvailability { get => traceVersionAvailability; set => ChangeFilter(ref traceVersionAvailability, value); }
    public string ActivityNameFilter { get => activityNameFilter; set => ChangeFilter(ref activityNameFilter, value); }
    public ActivityKindChoice ActivityKind { get => activityKind; set => ChangeFilter(ref activityKind, value); }
    public TraceFlagsChoice TraceFlags { get => traceFlags; set => ChangeFilter(ref traceFlags, value); }
    public OutcomeChoice Outcome { get => outcome; set => ChangeFilter(ref outcome, value); }
    public EvidenceContentAvailability ContentAvailability { get => contentAvailability; set => ChangeFilter(ref contentAvailability, value); }
    public string RequestFilter { get => requestFilter; set => ChangeFilter(ref requestFilter, value); }
    public string InvocationFilter { get => invocationFilter; set => ChangeFilter(ref invocationFilter, value); }
    public string ApprovalFilter { get => approvalFilter; set => ChangeFilter(ref approvalFilter, value); }
    public string CorrelationFilter { get => correlationFilter; set => ChangeFilter(ref correlationFilter, value); }
    public string FromFilter
    {
        get => fromFilter;
        set
        {
            if (!string.IsNullOrEmpty(value)) { Period = Retained; }
            ChangeFilter(ref fromFilter, value);
        }
    }
    public string UntilFilter
    {
        get => untilFilter;
        set
        {
            if (!string.IsNullOrEmpty(value)) { Period = Retained; }
            ChangeFilter(ref untilFilter, value);
        }
    }
    public string FromDueFilter { get => fromDueFilter; set => ChangeFilter(ref fromDueFilter, value); }
    public string UntilDueFilter { get => untilDueFilter; set => ChangeFilter(ref untilDueFilter, value); }
    public string EventIdFilter { get => eventIdFilter; set => ChangeFilter(ref eventIdFilter, value); }
    public string CategoryFilter { get => categoryFilter; set => ChangeFilter(ref categoryFilter, value); }
    public string ActionIdFilter { get => actionIdFilter; set => ChangeFilter(ref actionIdFilter, value); }
    public string EventNameFilter { get => eventNameFilter; set => ChangeFilter(ref eventNameFilter, value); }
    public string ExceptionTypeFilter { get => exceptionTypeFilter; set => ChangeFilter(ref exceptionTypeFilter, value); }
    public string FromAuditSequenceFilter { get => fromAuditSequenceFilter; set => ChangeFilter(ref fromAuditSequenceFilter, value); }
    public string UntilAuditSequenceFilter { get => untilAuditSequenceFilter; set => ChangeFilter(ref untilAuditSequenceFilter, value); }
    public EvidenceSeverity? Severity { get => severity; set => ChangeFilter(ref severity, value); }
    public SecurityAuditOutcome? AuditOutcome { get => auditOutcome; set => ChangeFilter(ref auditOutcome, value); }

    internal void ResetSearch(EvidenceSource target)
    {
        voiceLogSelection = null;
        sessionCurrent = null;
        RetireFilterResults();
        SafeText = string.Empty;
        SessionFilter = string.Empty;
        TaskFilter = string.Empty;
        TraceFilter = string.Empty;
        SpanFilter = string.Empty;
        ApplicationOnly = false;
        Period = target == EvidenceSource.AuthorityAudit ? LastDay : LastHour;
        ClearAdvancedFilters();
        Severity = target == EvidenceSource.Log ? EvidenceSeverity.Information : null;
        Source = target;
        Notify();
    }

    public void ClearAdvancedFilters()
    {
        ParentSpanFilter = string.Empty;
        ParentKind = TraceParentKindChoices[0];
        TraceSourceFilter = string.Empty;
        TraceSourceVersionFilter = string.Empty;
        TraceVersionAvailability = TraceSourceVersionAvailability.Any;
        ActivityNameFilter = string.Empty;
        ActivityKind = ActivityKindChoices[0];
        TraceFlags = TraceFlagsChoices[0];
        Outcome = OutcomeChoices[0];
        ContentAvailability = EvidenceContentAvailability.Any;
        RequestFilter = string.Empty;
        InvocationFilter = string.Empty;
        ApprovalFilter = string.Empty;
        CorrelationFilter = string.Empty;
        FromFilter = string.Empty;
        UntilFilter = string.Empty;
        FromDueFilter = string.Empty;
        UntilDueFilter = string.Empty;
        EventIdFilter = string.Empty;
        CategoryFilter = string.Empty;
        ActionIdFilter = string.Empty;
        EventNameFilter = string.Empty;
        ExceptionTypeFilter = string.Empty;
        FromAuditSequenceFilter = string.Empty;
        UntilAuditSequenceFilter = string.Empty;
        Severity = null;
        AuditOutcome = null;
    }

    private void ChangeFilter<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) { return; }
        field = value;
        if (!closed)
        {
            RetireFilterResults();
        }
        OnPropertyChanged(name);
        Notify();
        if (!closed) { FiltersChanged?.Invoke(this, EventArgs.Empty); }
    }

    internal int FilterRevision => filterRevision;
    internal bool IsClosed => closed;

    internal void PrepareTraceFilter(string traceId)
    {
        if (closed || !canInspect() || !TraceSnapshot.IsValidW3CId(traceId, 32))
        {
            throw new InvalidOperationException("Exact trace preparation is no longer admitted.");
        }

        if (string.Equals(TraceFilter, traceId, StringComparison.Ordinal))
        {
            RetireFilterResults();
            Notify();
        }
        else { TraceFilter = traceId; }
    }

    private string FilterHelp(Exception failure, EvidenceQuery? target)
    {
        if (failure is FilterFormatException invalid) { return invalid.Guidance; }
        if (SafeText.Length > 256 || SafeText.Any(char.IsControl))
        { return "Enter up to 256 characters on one line in the search box."; }
        if (CategoryFilter.Length > 256 || ExceptionTypeFilter.Length > 256)
        { return "Exact text must fit its limits. Use up to 256 characters for Category and Exception type."; }
        if (EventNameFilter.Length > 128 || ActionIdFilter.Length > 128)
        { return "Exact text must fit its limits. Use up to 128 characters for Event name and Audit action ID."; }
        if (failure is InvalidDataException && (FromDueFilter.Length != 0 || UntilDueFilter.Length != 0))
        { return "For deletion dates, use UTC yyyy-MM-ddTHH:mm:ss.fffffff+00:00."; }
        if (target?.FromDueUtc > target?.UntilDueUtc)
        { return "Due bounds must be ordered. Enter the earlier date first."; }
        if (SpanFilter.Length != 0 && !TraceSnapshot.IsValidW3CId(SpanFilter, 16)
            || ParentSpanFilter.Length != 0 && !TraceSnapshot.IsValidW3CId(ParentSpanFilter, 16)
            || TraceFilter.Length != 0 && !TraceSnapshot.IsValidW3CId(TraceFilter, 32))
        { return "Use lowercase, nonzero hexadecimal trace IDs (32 characters) and span IDs (16)."; }
        return "Verify the ranges and filter values, or use the X in the search box to clear filters.";
    }

    private sealed class FilterFormatException(string guidance) : FormatException
    {
        internal string Guidance { get; } = guidance;
    }

    private void RetireFilterResults()
    {
        InterruptRead();
        Clear("Filters changed. Updating the displayed results.");
    }

    private EvidenceQuery CreateQuery()
    {
        var now = time.GetUtcNow();
        var start = Period switch
        {
            Retained => Timestamp(FromFilter),
            LastHour => now.AddHours(-1),
            LastQuarterHour => now.AddMinutes(-15),
            LastDay => now.AddDays(-1),
            LastWeek => now.AddDays(-7),
            Custom => LocalTimestamp(FromLocalDate, FromLocalTime),
            Today => new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(
                TimeZoneInfo.ConvertTime(now, time.LocalTimeZone).Date, time.LocalTimeZone)),
            _ => throw new InvalidOperationException("Choose an available time range."),
        };
        return CreateQuery(start, string.Equals(Period, Retained, StringComparison.Ordinal) ? Timestamp(UntilFilter)
            : string.Equals(Period, Custom, StringComparison.Ordinal) ? LocalTimestamp(UntilLocalDate, UntilLocalTime) : now);
    }

    private DateTimeOffset? LocalTimestamp(DateTimeOffset? date, TimeSpan? clockTime)
    {
        if (date is null && clockTime is null) { return null; }
        if (date is null) { throw new FilterFormatException("Choose a local date for the selected time."); }
        var local = DateTime.SpecifyKind(date.Value.Date + (clockTime ?? TimeSpan.Zero), DateTimeKind.Unspecified);
        if (time.LocalTimeZone.IsInvalidTime(local) || time.LocalTimeZone.IsAmbiguousTime(local))
        { throw new FilterFormatException("This local time is skipped or repeated by a daylight-saving change. Choose an unambiguous time."); }
        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, time.LocalTimeZone));
    }

    private EvidenceQuery CreateQuery(DateTimeOffset? start, DateTimeOffset? end) => new()
    {
        Source = Source, Order = EvidenceOrder.NewestFirst, ApplicationOnly = ApplicationOnly,
        Text = string.IsNullOrEmpty(SafeText) ? null : SafeText,
        SessionId = Identity<SessionIdentity>(SessionFilter),
        TaskId = Identity<TaskIdentity>(TaskFilter),
        TraceId = string.IsNullOrEmpty(TraceFilter) ? null : TraceFilter,
        SpanId = string.IsNullOrEmpty(SpanFilter) ? null : SpanFilter,
        ParentSpanId = string.IsNullOrEmpty(ParentSpanFilter) ? null : ParentSpanFilter,
        TraceParentKind = ParentKind.Value,
        TraceSource = ExactText(TraceSourceFilter),
        TraceSourceVersion = ExactText(TraceSourceVersionFilter),
        TraceSourceVersionAvailability = TraceVersionAvailability,
        ActivityName = ExactText(ActivityNameFilter),
        ActivityKind = ActivityKind.Value,
        TraceFlags = TraceFlags.Value,
        Outcome = Outcome.Value,
        ContentAvailability = ContentAvailability,
        RequestId = Identity<RequestIdentity>(RequestFilter),
        InvocationId = Identity<InvocationIdentity>(InvocationFilter),
        ApprovalId = Identifier(ApprovalFilter),
        CorrelationId = Identifier(CorrelationFilter),
        FromUtc = start,
        UntilUtc = end,
        FromDueUtc = OptionalCanonicalUtc.Parse(FromDueFilter),
        UntilDueUtc = OptionalCanonicalUtc.Parse(UntilDueFilter),
        Severity = Severity,
        AuditOutcome = AuditOutcome,
        EventId = EventIdentifier(EventIdFilter),
        Category = ExactText(CategoryFilter),
        ActionId = ExactText(ActionIdFilter),
        EventName = ExactText(EventNameFilter),
        ExceptionType = ExactText(ExceptionTypeFilter),
        FromAuditSequence = AuditSequence(FromAuditSequenceFilter),
        UntilAuditSequence = AuditSequence(UntilAuditSequenceFilter),
    };

    private static long? AuditSequence(string value)
    {
        if (string.IsNullOrEmpty(value)) { return null; }
        if (!long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var sequence)
            || sequence <= 0 || !string.Equals(value, sequence.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal))
        {
            throw new FilterFormatException("Enter a positive whole audit sequence number without leading zeros.");
        }
        return sequence;
    }

    private static int? EventIdentifier(string value)
    {
        if (string.IsNullOrEmpty(value)) { return null; }
        if (!int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var id)
            || !string.Equals(value, id.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal))
        {
            throw new FilterFormatException("Use standard signed 32-bit event IDs without spaces, a plus sign or leading zeros.");
        }
        return id;
    }

    private static string? ExactText(string value)
    {
        if (string.IsNullOrEmpty(value)) { return null; }
        if (char.IsWhiteSpace(value[0]) || char.IsWhiteSpace(value[^1]))
        {
            throw new FilterFormatException("Remove spaces at the start or end of exact text fields.");
        }
        return value;
    }

    private static HostId<T>? Identity<T>(string value) =>
        Identifier(value) is { } id ? new HostId<T>(id) : null;

    private static Guid? Identifier(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) { return null; }
        if (!Guid.TryParseExact(value, "D", out var id) || id == Guid.Empty
            || !string.Equals(value, id.ToString("D"), StringComparison.OrdinalIgnoreCase))
        {
            throw new FilterFormatException("Use nonzero hyphenated GUIDs for the selected identifiers.");
        }
        return id;
    }

    private static DateTimeOffset? Timestamp(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) { return null; }
        var fraction = value.IndexOf('.');
        string[] formats = ["yyyy-MM-dd'T'HH:mm:ss'Z'", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'",
            "yyyy-MM-dd'T'HH:mm:sszzz", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz"];
        if (fraction >= 0 && (fraction + 1 == value.Length || !char.IsAsciiDigit(value[fraction + 1]))
            || !DateTimeOffset.TryParseExact(value, formats, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var timestamp))
        {
            throw new FilterFormatException("Enter timestamps with Z or an explicit offset in From and To.");
        }
        return timestamp;
    }
}

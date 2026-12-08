using System.Diagnostics;
using System.Globalization;
using System.Text;

using Kora.Application.Hosting;
using Kora.Application.Infrastructure;
using Kora.Application.Presentation;
using Kora.Core.Commands;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

using Microsoft.Extensions.Logging;

namespace Kora;

internal sealed partial class AllWorkViewModel(
    SessionWorkspaceService service, ISessionWorkspaceAccess access, ILogger<AllWorkViewModel> logger,
    Func<HostId<SessionIdentity>, Func<bool>, CancellationToken, Task> navigate) : ObservableObject, IDisposable
{
    private readonly HostRequest viewer = HostRequest.Create(RequestOrigin.LocalUi);
    private readonly CancellationTokenSource lifetime = new();
    private CancellationTokenSource? operation;
    private SessionWorkOverviewPage? page;
    private long pageControlRevision;
    private SessionWorkOverviewRow? selected;
    private SessionListFilter filter;
    private HostTaskState? taskState;
    private string queryText = string.Empty;
    private SessionListSearchKind queryKind;
    private bool needsAnswer;
    private bool busy;
    private bool hadNext;
    private bool closed;
    private bool closing;
    private long epoch;
    private string status = "Choose Refresh to inspect one page of saved work. Opening this view gives no permission to act. " + SessionWorkOverviewPage.Scope;

    public IReadOnlyList<SessionWorkOverviewRow> Records
    {
        get { RetireWaitingQuestionsIfStale(); return orderedRecords; }
    }
    public SessionWorkOverviewRow? SelectedRecord
    {
        get { RetireWaitingQuestionsIfStale(); return selected; }
    }
    public IReadOnlyList<SessionListFilter> Filters { get; } = Enum.GetValues<SessionListFilter>();
    public IReadOnlyList<SessionListSearchKind> QueryKinds { get; } =
        [SessionListSearchKind.NameSubstring, SessionListSearchKind.ExactId];
    public sealed record TaskStateChoice(HostTaskState? Value, string Label)
    {
        public override string ToString() => Label;
    }
    public IReadOnlyList<TaskStateChoice> TaskStateChoices { get; } =
        [new(null, "Any"), .. Enum.GetValues<HostTaskState>().Select(state => new TaskStateChoice(state, state.ToString()))];
    public string Status => status;
    public bool CanRead => !closed && !busy && access.CanInspect;
    public bool CanEdit => !closed && access.CanInspect;
    public bool CanSearch => CanEdit && (queryText.Length == 0 || SessionListSearch.IsValid(queryKind, filter, queryText));
    public bool CanNext => CanSearch && (busy ? hadNext : page?.Next is not null);
    public bool CanCancel => !closed && operation is not null;
    public bool CanNavigate => CanEdit && selected is { Availability: SessionWorkOverviewAvailability.Observed };
    public string SelectedDetails
    {
        get { RetireWaitingQuestionsIfStale(); return selectedDetails; }
    }
    public string QueryHint => queryText.Length == 0
        ? "This reads a page of the overview. Typing reads nothing; choose Search or Refresh to start a fresh read."
        : SessionListSearch.IsValid(queryKind, filter, queryText)
            ? "Searches saved metadata only, not message content. Names match the exact case-sensitive substring; session IDs must match exactly."
            : "For NameSubstring, enter nonblank text on one line, in NFC Unicode form, without control or format characters or surrounding spaces: "
                + "at most 120 Unicode characters and 480 UTF-8 bytes. For ExactId, enter a nonzero lowercase hyphenated GUID in D format. Input is not normalized or replaced with another search.";
    public string QueryText
    {
        get => queryText;
        set
        {
            if (!CanEdit || string.Equals(queryText, value, StringComparison.Ordinal)) { return; }
            Invalidate();
            queryText = value;
            status = QueryHint;
            Notify();
        }
    }
    public SessionListSearchKind QueryKind
    {
        get => queryKind;
        set
        {
            if (!CanEdit || !QueryKinds.Contains(value) || queryKind == value) { return; }
            Invalidate();
            queryKind = value;
            status = QueryHint;
            Notify();
        }
    }
    public void ClearQuery()
    {
        if (!CanEdit) { return; }
        Invalidate();
        queryText = string.Empty;
        status = "The private metadata query was cleared. Choose Refresh to read a fresh page. Nothing was read.";
        Notify();
    }
    public SessionListFilter Filter
    {
        get => filter;
        set
        {
            if (!CanEdit || !Enum.IsDefined(value) || filter == value) { return; }
            Invalidate();
            filter = value;
            status = "The filter changed. Choose Refresh to read a fresh page of private metadata.";
            Notify();
        }
    }
    public bool NeedsAnswer
    {
        get => needsAnswer;
        set
        {
            if (!CanEdit || needsAnswer == value) { return; }
            Invalidate();
            needsAnswer = value;
            status = "Needs-answer filter changed. Observed pending metadata only; unavailable rows remain explicit. Refresh.";
            Notify();
        }
    }
    public HostTaskState? TaskState
    {
        get => taskState;
        set
        {
            SessionWorkOverviewFilter.ValidateTaskState(value);
            if (!CanEdit || taskState == value) { return; }
            Invalidate();
            taskState = value;
            status = "The task-state filter changed. Choose Refresh; nothing has been read. Only checked saved tasks can match. "
                + "Missing or unavailable records do not prove that no work exists, that it finished or that it is running now, and give no permission to act.";
            Notify();
        }
    }
    public TaskStateChoice SelectedTaskStateChoice
    {
        get => TaskStateChoices.Single(choice => choice.Value == taskState);
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            TaskState = value.Value;
        }
    }

    public void Select(SessionWorkOverviewRow? row)
    {
        if (closed || busy || notifyingOrder || row is not null && !Records.Any(current => ReferenceEquals(current, row))) { return; }
        RetireFind();
        selected = row;
        selectedDetails = row is null ? string.Empty : Describe(row);
        AdmitFind();
        Notify();
    }
    public void Cancel()
    {
        RetireFind();
        operation?.Cancel();
        if (waitingQuestionAdmission is not null) { ClearPage(); }
        NotifyFind();
    }

    internal Func<bool> CaptureMetadataSearchVoiceAdmission()
    {
        var source = page;
        var row = selected;
        var read = operation;
        var revision = access.ControlRevision;
        var sourceEpoch = epoch;
        return () => !closed && access.CanInspect && revision == access.ControlRevision && sourceEpoch == epoch
            && ReferenceEquals(page, source) && ReferenceEquals(selected, row) && ReferenceEquals(operation, read);
    }

    internal async Task<SessionMetadataSearchVoiceTarget.Outcome?> ApplyMetadataSearchVoiceAsync(
        SessionMetadataSearchVoiceCommand.Operation action, RequestOrigin origin, Func<bool> admitted)
    {
        var current = HostActivity.RequireCurrent();
        if (origin != RequestOrigin.ActivatedVoice || current.Request.Origin != origin)
        { throw new InvalidOperationException("Metadata search requires the live original voice channel."); }
        if (!admitted()) { return null; }
        switch (action)
        {
            case SessionMetadataSearchVoiceCommand.Operation.Cancel when CanCancel:
                Cancel();
                return new();
            case SessionMetadataSearchVoiceCommand.Operation.Clear when CanEdit:
                ClearQuery();
                return new();
            case SessionMetadataSearchVoiceCommand.Operation.Search when CanRead && CanSearch:
            case SessionMetadataSearchVoiceCommand.Operation.Next when CanRead && CanNext:
                return await RefreshAsync(action == SessionMetadataSearchVoiceCommand.Operation.Next, origin, admitted)
                    ? new(page!.Records.Length) : null;
            default:
                return null;
        }
    }

    public Task RefreshAsync(bool next = false) => RefreshAsync(next, RequestOrigin.LocalUi, null);

    private async Task<bool> RefreshAsync(bool next, RequestOrigin origin, Func<bool>? admitted)
    {
        var published = false;
        await RunAsync(async token =>
        {
            if (admitted?.Invoke() == false) { throw new OperationCanceledException("Metadata search admission changed."); }
            var cursor = next ? page?.Next ?? throw new InvalidOperationException("Refresh before Next.") : null;
            var query = queryText.Length == 0 ? null : new SessionListSearch(queryKind, filter, queryText);
            ClearPage();
            var revision = access.ControlRevision;
            var searchEpoch = epoch;
            var result = await service.ReadWorkOverviewAsync(filter, needsAnswer, cursor, token, query, taskState: taskState);
            token.ThrowIfCancellationRequested();
            if (admitted is not null && (!admitted() || revision != access.ControlRevision || searchEpoch != epoch))
            { throw new OperationCanceledException("Metadata search admission changed."); }
            PublishPage(result, revision);
            published = true;
        }, origin, admitted);
        return published && page is not null;
    }

    private void PublishPage(SessionWorkOverviewPage result, long revision)
    {
        var projection = ProjectRows(result, order);
        page = result;
        pageControlRevision = revision;
        orderedRecords = projection;
        status = "This page: " + result.Records.Length.ToString(CultureInfo.InvariantCulture) + " groups; "
                + result.Scanned.ToString(CultureInfo.InvariantCulture) + " consumed/scanned; "
                + result.Nonmatches.ToString(CultureInfo.InvariantCulture) + " filter nonmatches; "
                + result.Records.Count(row => row.Availability != SessionWorkOverviewAvailability.Observed)
                    .ToString(CultureInfo.InvariantCulture) + " explicitly unavailable. "
                + (result.OutputLimited ? "Complete byte bound reached; Next retries the unconsumed session. "
                    : result.Next is not null ? "Session scan bound reached; Next continues even with zero matches. "
                        : "End of current metadata observation; not a global all-clear. ")
                + SessionWorkOverviewPage.Scope;
    }

    public Task NavigateAsync() => RunAsync(async token =>
    {
        var target = selected ?? throw new InvalidOperationException("Select an observed exact session.");
        var admittedEpoch = epoch;
        var revision = access.ControlRevision;
        bool Admitted() => !closed && access.CanInspect && revision == access.ControlRevision
            && epoch == admittedEpoch && selected == target;
        await navigate(target.Session.Authority.SessionId, Admitted, token);
        token.ThrowIfCancellationRequested();
        if (!Admitted()) { throw new OperationCanceledException("The exact navigation source changed."); }
        status = "Fresh passive exact-session navigation. No resume, queue action, cancellation target, voice/question retarget or activity renewal.";
    });

    private async Task RunAsync(Func<CancellationToken, Task> read,
        RequestOrigin origin = RequestOrigin.LocalUi, Func<bool>? admitted = null)
    {
        if (closed || busy) { return; }
        if (!access.CanInspect) { Close(); return; }
        waitingQuestionAdmission = null;
        var revision = access.ControlRevision;
        var admittedEpoch = epoch;
        hadNext = page?.Next is not null;
        RetireFind();
        busy = true;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        operation = cancellation;
        ActivityLink[]? links = origin == RequestOrigin.ActivatedVoice && HostActivity.Current?.Activity is { } parent
            ? [new(parent.Context)] : null;
        var request = origin == RequestOrigin.LocalUi ? viewer
            : new HostRequest(new(Guid.NewGuid()), viewer.SessionId, viewer.TaskId, origin);
        using var activity = HostActivity.BeginRoot(request,
            HostActivityLayer.Desktop, HostOperation.Request, links);
        Notify();
        try
        {
            await read(cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested();
            if (closed || !access.CanInspect || revision != access.ControlRevision || admittedEpoch != epoch
                || admitted?.Invoke() == false)
            {
                throw new OperationCanceledException("Private overview admission/source changed.");
            }
            activity.Complete(HostOperationOutcome.Completed);
        }
        catch (OperationCanceledException)
        {
            if (orderRetirementEpoch != epoch || admittedEpoch == epoch || page is null || closed
                || !access.CanInspect || revision != access.ControlRevision)
            {
                ClearPage();
                if (!closed) { status = "Overview cancelled/source changed. No late or partial page is current; Refresh."; }
            }
            activity.Complete(HostOperationOutcome.Cancelled);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            ClearPage();
            if (!closed) { status = "The work overview could not be read. No complete result or all-clear is available. Choose Refresh when private access is available."; }
            Failure(logger, exception.GetType().Name);
            activity.Complete(HostOperationOutcome.Failed);
        }
        finally
        {
            operation = null;
            busy = false;
            Notify();
            if (closed && !closing && !stopAllBusy) { lifetime.Dispose(); }
        }
    }

    internal void Revoke()
    {
        if (closed) { return; }
        Invalidate();
        status = "The session's lifecycle, availability or retention source changed. Its page and page position were cleared. Choose Refresh for a fresh read.";
        Notify();
    }
    private void ClearPage()
    {
        RetireFind();
        page = null;
        orderedRecords = [];
        selected = null;
        selectedDetails = string.Empty;
    }
    private void Invalidate() { epoch++; hadNext = false; waitingQuestionAdmission = null; operation?.Cancel(); ClearPage(); }
    public void Close()
    {
        if (closed) { return; }
        closed = true;
        closing = true;
        epoch++;
        ClearPage();
        order = SessionWorkOverviewPageOrder.Source;
        filter = SessionListFilter.All;
        taskState = null;
        queryText = string.Empty;
        queryKind = SessionListSearchKind.NameSubstring;
        needsAnswer = false;
        status = string.Empty;
        RetireStopAllPresentation();
        lifetime.Cancel();
        closing = false;
        if (!busy && !stopAllBusy) { lifetime.Dispose(); }
        Notify();
    }

    public void Dispose()
    {
        Close();
        GC.SuppressFinalize(this);
    }

    private void Notify()
    {
        NotifyStopAll();
        if (find is not null && !FindCurrent()) { RetireFind(); }
        OnPropertyChanged(nameof(Records));
        OnPropertyChanged(nameof(Order));
        OnPropertyChanged(nameof(SelectedOrderChoice));
        OnPropertyChanged(nameof(SelectedRecord));
        OnPropertyChanged(nameof(SelectedDetails));
        NotifyFind();
        OnPropertyChanged(nameof(Filter));
        OnPropertyChanged(nameof(TaskState));
        OnPropertyChanged(nameof(SelectedTaskStateChoice));
        OnPropertyChanged(nameof(QueryText));
        OnPropertyChanged(nameof(QueryKind));
        OnPropertyChanged(nameof(QueryHint));
        OnPropertyChanged(nameof(CanSearch));
        OnPropertyChanged(nameof(NeedsAnswer));
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(CanRead));
        OnPropertyChanged(nameof(CanEdit));
        OnPropertyChanged(nameof(CanNext));
        OnPropertyChanged(nameof(CanCancel));
        OnPropertyChanged(nameof(CanNavigate));
    }

    private static string Describe(SessionWorkOverviewRow row)
    {
        var text = new StringBuilder().Append("Exact session ").Append(row.Session.Authority.SessionId.Value.ToString("D"))
            .Append(" | generation ").Append(row.Session.Authority.Generation.Value)
            .Append(" | stored ").Append(row.Session.Authority.IsActive ? "Active" : "Done")
            .Append(" | ").AppendLine(row.Availability.ToString());
        if (row.Work is not { } work)
        {
            return text.Append("Current work unavailable; not an empty queue. OutputBound means the complete session projection was omitted, never truncated.").ToString();
        }
        text.Append("Observed ").Append(LocalTimeDisplay.Format(work.ObservedAt))
            .Append(" | authority revision ").Append(work.AuthorityRevision).Append(" | queue revision ").AppendLine(work.QueueRevision.ToString(CultureInfo.InvariantCulture))
            .Append("Fixed-profile effective slots ").Append(work.ExecutionSlots).Append(" | observed current fixed reads in this session ")
            .Append(work.ObservedCurrentFixedReads).Append(" | pending ").Append(work.PendingCount).Append('/').AppendLine(work.PendingCapacity.ToString(CultureInfo.InvariantCulture))
            .Append("Omitted: queue receipts ").Append(work.OmittedQueueRecords).Append(", tasks ").Append(work.OmittedTasks)
            .Append(", pending questions ").AppendLine(work.OmittedQuestions.ToString(CultureInfo.InvariantCulture));
        if (work.DispatchControl is { } control)
        {
            text.Append("Dispatch run ").Append(control.RunId.ToString("D")).Append(" | pause revision ").Append(control.Revision)
                .Append(" | paused ").Append(control.Paused).Append(" | held ").Append(control.Held)
                .Append(" | ").AppendLine(control.Reason);
        }
        foreach (var observation in work.QueueRecords)
        {
            var entry = observation.Entry;
            text.Append("Queue task ").Append(entry.Request.TaskId.Value.ToString("D")).Append(" | entry revision ").Append(entry.Revision.Value)
                .Append(" | ").Append(entry.State).Append(" | reason ").Append(observation.Eligibility)
                .Append(" | original arrival ").Append(entry.Position).Append(" | pending dispatch order ").Append(observation.PendingOrder?.ToString(CultureInfo.InvariantCulture) ?? "not pending")
                .Append(" | dependency ").Append(entry.Dependency?.Value.ToString("D") ?? "none")
                .Append(" | pending expiry ").Append(LocalTimeDisplay.Format(entry.ExpiresAt))
                .Append(" | active deadline ").AppendLine((observation.ActiveDeadline is { } deadline ? LocalTimeDisplay.Format(deadline) : "not admitted"));
        }
        foreach (var task in work.Tasks)
        {
            text.Append("Durable task ").Append(task.Request.TaskId.Value.ToString("D")).Append(" | revision ").Append(task.Revision.Value)
                .Append(" | generation ").Append(task.Generation.Value).Append(" | ").Append(task.State)
                .Append(" | current source ").AppendLine(task.CurrentSource.ToString());
        }
        foreach (var question in work.PendingQuestions)
        {
            text.Append("Observed question ").Append(question.Key.QuestionId.Value.ToString("D")).Append(" | task ")
                .Append(question.Key.Request.TaskId.Value.ToString("D")).Append(" | revision ").Append(question.Key.Revision.Value)
                .Append(" | generation ").Append(question.Generation.Value).Append(" | ").Append(question.Status).Append(" | ").Append(question.Kind)
                .Append(" | source ").Append(question.Key.Request.Origin).Append(" | answer channel ").Append(question.AnswerChannel)
                .Append(" | expiry ").AppendLine(LocalTimeDisplay.Format(question.ExpiresAt));
        }
        return text.Append("Question IDs are saved metadata only, not permission to answer. Reply in the separate question window after its fresh permission checks.").ToString();
    }
}

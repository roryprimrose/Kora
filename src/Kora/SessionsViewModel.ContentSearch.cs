using System.Collections.Immutable;

using Avalonia.Threading;

using Kora.Core.Context;
using Kora.Core.Conversation;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private readonly SemaphoreSlim contentReader = new(1, 1);
    private string contentQuery = string.Empty;
    private ImmutableArray<ContentSessionMatch> contentSessions = [];
    private SessionWorkspaceEntry? selectedTitleResult;
    private ImmutableArray<ContentOccurrence> contentOccurrences = [];
    private int contentOrdinal = -1;
    private long contentEpoch;
    private long contentControl;
    private bool contentPending;
    private bool contentSearching;
    private bool contentOpening;
    private bool contentSourcesObserved;
    private bool contentReaderDisposed;
    private bool contentSearchUsed;
    private CancellationTokenSource? contentCancellation;
    private CancellationTokenSource? contentNavigationCancellation;
    private Task contentNavigation = Task.CompletedTask;
    private string contentSearchStatus = string.Empty;
    private ConversationPage? locatedContentPage;

    internal Task ContentSearchOperation { get; private set; } = Task.CompletedTask;
    public bool HasContentSearch => !closed && access.CanInspect && contentControl == access.ControlRevision
        && contentQuery.Length != 0;
    public bool CanEditContentQuery => !closed && access.CanInspect && conversation is not null;
    public bool CanFilterContentSessions => CanRead && !HasContentSearch;
    public bool ContentQueryInvalid => HasContentSearch && !LocalFileRetrievalPolicy.TryQuery(contentQuery, out _);
    public string ContentQuery
    {
        get => !closed && access.CanInspect && contentControl == access.ControlRevision ? contentQuery : string.Empty;
        set
        {
            if (!CanEditContentQuery || string.Equals(value, ContentQuery, StringComparison.Ordinal)) { return; }
            if (rowDeleteTarget is not null) { CancelSidebarLifecycleReviews(); }
            RetireContentSearch();
            contentSearchUsed = true;
            contentControl = access.ControlRevision;
            contentQuery = value;
            contentSearchStatus = ContentQueryInvalid
                ? "Enter up to 32 words, no more than 256 characters or 512 UTF-8 bytes, with no word longer than 64 characters."
                : value.Length == 0 ? string.Empty : "Searching all sessions...";
            if (value.Length != 0 && !ContentQueryInvalid)
            {
                ObserveContentSources();
                contentPending = true;
                StartContentSearch();
            }
            NotifyContentSearch();
        }
    }

    public string ContentSearchStatus => contentSearchStatus;
    public bool CanCancelContentSearch => contentSearching || contentOpening || contentPending;
    public ContentOccurrence? SelectedContentOccurrence => HasContentSearch && contentOrdinal >= 0
        && contentOrdinal < contentOccurrences.Length
        && contentOccurrences[contentOrdinal].Target == selected ? contentOccurrences[contentOrdinal] : null;
    public string ContentMatchPosition => SelectedContentOccurrence is null ? string.Empty
        : $"Match {contentOrdinal + 1} of {contentOccurrences.Length}";
    public SessionWorkspaceEntry? SelectedListSession => HasContentSearch
        ? SelectedContentOccurrence?.Target ?? selectedTitleResult : selected;
    public bool CanPreviousContentMatch => SelectedContentOccurrence is not null && !contentOpening && contentOrdinal > 0;
    public bool CanNextContentMatch => SelectedContentOccurrence is not null && !contentOpening
        && contentOrdinal + 1 < contentOccurrences.Length;
    private IReadOnlyList<SessionWorkspaceEntry> ContentSessionRecords => HasContentSearch
        ? contentSessions.Select(match => match.Target).OrderByDescending(row => row.Authority.IsActive).ToArray() : [];

    public void ClearContentSearch()
    {
        RetireContentSearch();
        contentQuery = string.Empty;
        contentSearchStatus = string.Empty;
        NotifyContentSearch();
    }

    private void RetireContentSearch()
    {
        contentEpoch++;
        contentPending = false;
        contentCancellation?.Cancel();
        contentNavigationCancellation?.Cancel();
        contentSessions = [];
        selectedTitleResult = null;
        contentOccurrences = [];
        contentOrdinal = -1;
        ClearLocatedCommand(keepVisible: !closed && access.CanInspect && contentControl == access.ControlRevision
            && ReferenceEquals(conversationPage, locatedContentPage));
    }

    private void StartContentSearch()
    {
        if (!ContentSearchOperation.IsCompleted) { return; }
        ContentSearchOperation = PumpContentSearchAsync();
    }

    private async Task PumpContentSearchAsync()
    {
        while (contentPending && !closed)
        {
            contentPending = false;
            var epoch = contentEpoch;
            var control = contentControl;
            var query = contentQuery;
            bool Live() => !closed && access.CanInspect && access.ControlRevision == control && contentEpoch == epoch;
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            contentCancellation = cancellation;
            contentSearching = true;
            using var activity = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
                HostActivityLayer.Desktop, HostOperation.Request);
            try
            {
                await Task.Delay(TimeSpan.FromMilliseconds(150), contentSearchTime ?? TimeProvider.System, cancellation.Token);
                var search = new SessionContentSearch(query);
                SessionListSearchCursor? cursor = null;
                do
                {
                    var page = await ReadContentAsync(token => service.SearchListAsync(SessionListSearchKind.Browse,
                        SessionListFilter.All, string.Empty, cursor, 50, token), cancellation.Token);
                    RequireContentCurrent(Live, cancellation.Token);
                    if (page.Next is { } next && cursor is { } previous
                        && string.CompareOrdinal(next.After.ToString("D"), previous.After.ToString("D")) <= 0)
                    { throw new InvalidDataException("Content search metadata did not advance."); }
                    foreach (var target in page.Records)
                    {
                        var first = await FindContentSessionAsync(target, search, Live, cancellation.Token);
                        RequireContentCurrent(Live, cancellation.Token);
                        if (first is not null || target.Metadata is { } metadata
                            && search.MatchesText(metadata.Name.Value, cancellation.Token))
                        {
                            contentSessions = contentSessions.Add(new(target, first));
                            NotifyContentSearch();
                        }
                    }
                    cursor = page.Next;
                } while (cursor is not null);
                RequireContentCurrent(Live, cancellation.Token);
                contentSearchStatus = contentSessions.IsEmpty ? "No sessions match. Change or clear the search."
                    : string.Empty;
                activity.Complete(HostOperationOutcome.Completed);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                if (Live())
                {
                    RetireContentSearch();
                    contentSearchStatus = exception is OperationCanceledException ? "Search stopped. Change or clear the search."
                        : "The search couldn't finish, so its results were cleared. Change or clear the search to start again.";
                }
                if (exception is not OperationCanceledException) { Failure(logger, exception.GetType().Name); }
                activity.Complete(exception is OperationCanceledException ? HostOperationOutcome.Cancelled : HostOperationOutcome.Failed);
            }
            finally
            {
                contentCancellation = null;
                contentSearching = false;
                NotifyContentSearch();
            }
        }
    }

    private async Task<T> ReadContentAsync<T>(Func<CancellationToken, Task<T>> read, CancellationToken token)
    {
        await contentReader.WaitAsync(token);
        try { return await Task.Run(() => read(token), token); }
        finally { contentReader.Release(); }
    }

    private static void RequireContentCurrent(Func<bool> live, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!live()) { throw new OperationCanceledException("Private content search was retired."); }
    }

    private async Task<ContentStamp?> FindContentSessionAsync(SessionWorkspaceEntry target, SessionContentSearch search,
        Func<bool> live, CancellationToken token)
    {
        var user = await ReadContentAsync(cancel => conversation!.SearchContentAsync(target.Authority.SessionId,
            search, null, 1, ConversationSearchRole.USER, cancel), token);
        RequireContentCurrent(live, token);
        if (user.Session != target.Authority) { throw new ConversationSnapshotChangedException(); }
        ContentStamp? first = user.Messages.IsEmpty ? null : ContentStamp.From(user.Messages[0], ContentField.User,
            user.Ceiling, user.HeadRevision);
        if (first is null && user.Ceiling > 0)
        {
            var assistant = await ReadContentAsync(cancel => conversation!.SearchContentAsync(target.Authority.SessionId,
                search, ContentCursor(target, search, ConversationSearchRole.ASSISTANT, user.Ceiling, user.HeadRevision),
                1, ConversationSearchRole.ASSISTANT, cancel), token);
            RequireContentCurrent(live, token);
            if (assistant.Session != target.Authority || assistant.Ceiling != user.Ceiling || assistant.HeadRevision != user.HeadRevision)
            { throw new ConversationSnapshotChangedException(); }
            if (!assistant.Messages.IsEmpty)
            { first = ContentStamp.From(assistant.Messages[0], ContentField.Assistant, user.Ceiling, user.HeadRevision); }
        }
        if (first is null)
        {
            var entries = await ReadContentAsync(cancel => service.ReadKoraEntriesAsync(target.Authority.SessionId, cancel), token);
            RequireContentCurrent(live, token);
            first = await Task.Run(() =>
            {
                ContentStamp? found = null;
                foreach (var entry in entries)
                {
                    ValidateContentEntry(target, entry, token);
                    if (entry.AfterMessageSequence > user.Ceiling) { throw new ConversationSnapshotChangedException(); }
                    foreach (var field in CommandFields)
                    {
                        if (search.MatchesText(CommandText(entry, field), token))
                        { found ??= ContentStamp.From(entry, field, user.Ceiling, user.HeadRevision); }
                    }
                }
                return found;
            }, token);
            RequireContentCurrent(live, token);
        }
        await ValidateContentTargetAsync(target, live, token);
        return first;
    }

    private static ConversationSearchCursor? ContentCursor(SessionWorkspaceEntry target, SessionContentSearch search,
        ConversationSearchRole role, long ceiling, long head) => ceiling == 0 ? null
        : new(new(target.Authority.SessionId, target.Authority.Generation, ceiling, 0, head),
            new ConversationSearch(role, search).Digest, role);

    private async Task ValidateContentTargetAsync(SessionWorkspaceEntry target, Func<bool> live, CancellationToken token)
    {
        var exact = await ReadContentAsync(cancel => service.SearchListAsync(SessionListSearchKind.ExactId,
            SessionListFilter.All, target.Authority.SessionId.Value.ToString("D"), null, 1, cancel), token);
        RequireContentCurrent(live, token);
        if (exact.Records.Length != 1 || exact.Records[0] != target) { throw new ConversationSnapshotChangedException(); }
    }

    public Task OpenContentSessionAsync(SessionWorkspaceEntry target)
    {
        if (contentOpening) { return Task.CompletedTask; }
        contentNavigation = OpenContentSessionCoreAsync(target);
        return contentNavigation;
    }

    private async Task OpenContentSessionCoreAsync(SessionWorkspaceEntry target)
    {
        var match = contentSessions.FirstOrDefault(row => ReferenceEquals(row.Target, target));
        if (!HasContentSearch || match is null)
        {
            contentSearchStatus = "That session is no longer in the results. Select a session from the current search.";
            NotifyContentSearch();
            return;
        }
        var epoch = contentEpoch;
        var control = access.ControlRevision;
        var selection = selectionEpoch;
        bool Live() => !closed && access.CanInspect && access.ControlRevision == control && contentEpoch == epoch
            && (selectionEpoch == selection || selectionEpoch == selection + 1 && selected == target);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        contentNavigationCancellation = cancellation;
        contentOpening = true;
        NotifyContentSearch();
        using var activity = HostActivity.BeginRoot(new(new(Guid.NewGuid()), target.Authority.SessionId,
            new(Guid.NewGuid()), RequestOrigin.LocalUi), HostActivityLayer.Desktop, HostOperation.Request);
        try
        {
            ImmutableArray<ContentOccurrence> occurrences = [];
            if (match.First is { } first)
            { occurrences = await ReadContentOccurrencesAsync(target, first, Live, cancellation.Token); }
            else { await ValidateContentTargetAsync(target, Live, cancellation.Token); }
            RequireContentCurrent(Live, cancellation.Token);
            await contentReader.WaitAsync(cancellation.Token);
            try
            {
                await SelectExactAsync(target.Authority.SessionId, Live, cancellation.Token, expected: target);
                RequireContentCurrent(Live, cancellation.Token);
                if (selected != target) { throw new ConversationSnapshotChangedException(); }
                if (match.First is null)
                {
                    await ReadConversationAsync(admitted: Live, repairTitle: false);
                    RequireContentCurrent(Live, cancellation.Token);
                    selectedTitleResult = target;
                }
            }
            finally { contentReader.Release(); }
            contentOccurrences = occurrences;
            if (!occurrences.IsEmpty) { await PlaceContentOccurrenceAsync(0, Live, cancellation.Token); }
            activity.Complete(HostOperationOutcome.Completed);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            ContentNavigationFailed(target, epoch, exception);
            activity.Complete(exception is OperationCanceledException ? HostOperationOutcome.Cancelled : HostOperationOutcome.Failed);
        }
        finally
        {
            contentNavigationCancellation = null;
            contentOpening = false;
            NotifyContentSearch();
        }
    }

    private async Task<ImmutableArray<ContentOccurrence>> ReadContentOccurrencesAsync(SessionWorkspaceEntry target, ContentStamp first,
        Func<bool> live, CancellationToken token)
    {
        var search = new SessionContentSearch(contentQuery);
        var results = new List<ContentOccurrence>();
        foreach (var role in new[] { ConversationSearchRole.USER, ConversationSearchRole.ASSISTANT })
        {
            if (first.Ceiling == 0) { continue; }
            var cursor = ContentCursor(target, search, role, first.Ceiling, first.HeadRevision);
            do
            {
                var page = await ReadContentAsync(cancel => conversation!.SearchContentAsync(target.Authority.SessionId,
                    search, cursor, 25, role, cancel), token);
                RequireContentCurrent(live, token);
                if (page.Session != target.Authority || page.Ceiling != first.Ceiling
                    || page.HeadRevision != first.HeadRevision
                    || page.Next is { } next && cursor is { } previous && next.Conversation.After <= previous.Conversation.After)
                { throw new ConversationSnapshotChangedException(); }
                foreach (var message in page.Messages)
                {
                    var field = role == ConversationSearchRole.USER ? ContentField.User : ContentField.Assistant;
                    var text = field == ContentField.User ? message.Body : message.AssistantResponse!.Body;
                    results.AddRange(search.FindTextMatches(text, token).Select(span =>
                        new ContentOccurrence(target, message, null, field, span, page.Ceiling, page.HeadRevision)));
                }
                cursor = page.Next;
            } while (cursor is not null);
        }
        var commands = await ReadContentAsync(cancel => service.ReadKoraEntriesAsync(target.Authority.SessionId, cancel), token);
        RequireContentCurrent(live, token);
        var commandOccurrences = await Task.Run(() =>
        {
            var found = new List<ContentOccurrence>();
            foreach (var entry in commands)
            {
                ValidateContentEntry(target, entry, token);
                if (entry.AfterMessageSequence > first.Ceiling) { throw new ConversationSnapshotChangedException(); }
                foreach (var field in CommandFields)
                {
                    found.AddRange(search.FindTextMatches(CommandText(entry, field), token).Select(span =>
                        new ContentOccurrence(target, null, entry, field, span, first.Ceiling, first.HeadRevision)));
                }
            }
            return found;
        }, token);
        RequireContentCurrent(live, token);
        results.AddRange(commandOccurrences);
        await ValidateContentTargetAsync(target, live, token);
        if (!results.Any(occurrence => occurrence.Stamp == first))
        { throw new ConversationSnapshotChangedException(); }
        return [.. results.OrderBy(row => row.Message?.Sequence ?? row.Command!.AfterMessageSequence)
            .ThenBy(row => row.Command is null ? 0 : 1).ThenBy(row => row.Command?.Sequence ?? 0)
            .ThenBy(row => row.Field).ThenBy(row => row.Span.Start)];
    }

    private static readonly ContentField[] CommandFields = [ContentField.Command, ContentField.Title, ContentField.Reply];
    private static string CommandText(KoraConversationEntry entry, ContentField field) => field switch
    {
        ContentField.Command => entry.Command,
        ContentField.Title => entry.Title,
        ContentField.Reply => entry.Body,
        _ => throw new ArgumentOutOfRangeException(nameof(field)),
    };
    private static void ValidateContentEntry(SessionWorkspaceEntry target, KoraConversationEntry entry, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        entry.Validate();
        if (entry.Request.SessionId != target.Authority.SessionId || entry.Generation.Value > target.Authority.Generation.Value)
        { throw new InvalidDataException("The command belongs to another retained session."); }
    }

    public Task MoveContentMatchAsync(bool previous)
    {
        if (previous ? !CanPreviousContentMatch : !CanNextContentMatch) { return Task.CompletedTask; }
        contentNavigation = MoveContentMatchCoreAsync(previous ? contentOrdinal - 1 : contentOrdinal + 1);
        return contentNavigation;
    }

    private async Task MoveContentMatchCoreAsync(int ordinal)
    {
        var epoch = contentEpoch;
        var control = access.ControlRevision;
        var selection = selectionEpoch;
        var target = contentOccurrences[ordinal].Target;
        bool Live() => !closed && access.CanInspect && access.ControlRevision == control && contentEpoch == epoch
            && selectionEpoch == selection && selected == target;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        contentNavigationCancellation = cancellation;
        contentOpening = true;
        NotifyContentSearch();
        using var activity = HostActivity.BeginRoot(new(new(Guid.NewGuid()), target.Authority.SessionId,
            new(Guid.NewGuid()), RequestOrigin.LocalUi), HostActivityLayer.Desktop, HostOperation.Request);
        try
        {
            await PlaceContentOccurrenceAsync(ordinal, Live, cancellation.Token);
            activity.Complete(HostOperationOutcome.Completed);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            ContentNavigationFailed(target, epoch, exception);
            activity.Complete(exception is OperationCanceledException ? HostOperationOutcome.Cancelled : HostOperationOutcome.Failed);
        }
        finally
        {
            contentNavigationCancellation = null;
            contentOpening = false;
            NotifyContentSearch();
        }
    }

    private async Task PlaceContentOccurrenceAsync(int ordinal, Func<bool> live, CancellationToken token)
    {
        var occurrence = contentOccurrences[ordinal];
        var target = occurrence.Target;
        await ValidateContentTargetAsync(target, live, token);
        var sequence = occurrence.Message?.Sequence ?? occurrence.Command!.AfterMessageSequence;
        ConversationPage page;
        if (sequence == 0)
        {
            var cursor = occurrence.Ceiling == 0 ? null : new ConversationCursor(target.Authority.SessionId,
                target.Authority.Generation, occurrence.Ceiling, 0, occurrence.HeadRevision);
            var snapshot = await ReadContentAsync(cancel => conversation!.ReadPageAsync(target.Authority.SessionId, cursor, 1, cancel), token);
            RequireContentCurrent(live, token);
            if (snapshot.Session != target.Authority || snapshot.Ceiling != occurrence.Ceiling
                || snapshot.HeadRevision != occurrence.HeadRevision)
            { throw new ConversationSnapshotChangedException(); }
            page = new(target.Authority, occurrence.HeadRevision, occurrence.Ceiling, [], null);
        }
        else
        {
            var cursor = new ConversationCursor(target.Authority.SessionId, target.Authority.Generation,
                occurrence.Ceiling, sequence - 1, occurrence.HeadRevision);
            page = await ReadContentAsync(cancel => conversation!.ReadPageAsync(target.Authority.SessionId, cursor, 1, cancel), token);
            RequireContentCurrent(live, token);
            if (page.Session != target.Authority || page.Ceiling != occurrence.Ceiling || page.HeadRevision != occurrence.HeadRevision
                || page.Messages.Length != 1 || page.Messages[0].Sequence != sequence
                || occurrence.Message is { } original && page.Messages[0] != original)
            { throw new ConversationSnapshotChangedException(); }
        }
        if (occurrence.Message is { } message)
        {
            await ReadContentAsync(cancel => conversation!.ReadDetailAsync(target, message, live, cancel,
                occurrence.Field == ContentField.Assistant), token);
        }
        else
        {
            await ReadContentAsync(cancel => service.ReadExactKoraEntryAsync(target, occurrence.Command!, live, cancel), token);
        }
        RequireContentCurrent(live, token);
        await ValidateContentTargetAsync(target, live, token);
        activeConversationPath = await ReadContentAsync(cancel => conversation!.ReadActivePathAsync(target, live, cancel), token);
        await contentReader.WaitAsync(token);
        bool restored;
        try { restored = await RestoreSavedUnsentAsync(target, live); }
        finally { contentReader.Release(); }
        RequireContentCurrent(live, token);
        conversationPage = page;
        locatedContentPage = page;
        conversationReadingControl = access.ControlRevision;
        completedConversationMessage = null;
        conversationSourceHeld = false;
        composerAuthority = target.Authority;
        if (occurrence.Command is { } command) { PublishLocatedCommand(target, command); }
        else { ClearLocatedCommand(); }
        SelectedAnswerRecord = occurrence.Message;
        contentOrdinal = ordinal;
        conversationStatus = restored ? string.Empty : "Your saved unsent message couldn't be restored. It's still saved; open this conversation again.";
        NotifyConversation();
        NotifyContentSearch();
    }

    private void ContentNavigationFailed(SessionWorkspaceEntry target, long epoch, Exception exception)
    {
        if (!closed && contentEpoch == epoch)
        {
            RevokeLocatedContent(target.Authority.SessionId);
            selectedTitleResult = null;
            contentOccurrences = [];
            contentOrdinal = -1;
            contentSessions = [];
            contentSearchStatus = "That match or its session changed. Change or clear the search; no replacement was opened.";
        }
        if (exception is not OperationCanceledException) { Failure(logger, exception.GetType().Name); }
    }

    private void ObserveContentSources()
    {
        if (contentSourcesObserved) { return; }
        contentSourcesObserved = true;
        service.SessionMetadataChanging += OnContentSourceChanging;
        service.SessionLifecycleChanged += OnContentSourceChanging;
        service.SessionRetired += OnContentSourceChanging;
    }

    private void OnContentSourceChanging(HostId<SessionIdentity> session)
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Invoke(() => OnContentSourceChanging(session));
            return;
        }
        if (contentQuery.Length == 0 && !contentSearching && !contentOpening) { return; }
        RevokeLocatedContent(session);
        ClearContentSearch();
        contentSearchStatus = "A session changed, so the search was cleared. Enter your search again.";
        NotifyContentSearch();
    }

    private void RevokeLocatedContent(HostId<SessionIdentity> session)
    {
        if (locatedContentPage is null || !ReferenceEquals(conversationPage, locatedContentPage)
            || selected?.Authority.SessionId != session) { return; }
        locatedContentPage = null;
        conversationPage = null;
        completedConversationMessage = null;
        SelectedAnswerRecord = null;
        ClearLocatedCommand();
        conversationSourceHeld = true;
        revokeConversationDetails?.Invoke(session);
        conversationStatus = "The match changed. Open the conversation again. Your unsent message is unchanged.";
        NotifyConversation();
    }

    private void CloseContentSearch()
    {
        if (contentSourcesObserved)
        {
            service.SessionMetadataChanging -= OnContentSourceChanging;
            service.SessionLifecycleChanged -= OnContentSourceChanging;
            service.SessionRetired -= OnContentSourceChanging;
            contentSourcesObserved = false;
        }
        locatedContentPage = null;
        ClearContentSearch();
    }

    private async Task JoinContentSearchAsync()
    {
#pragma warning disable VSTHRD003 // These are this model's own reads; cancellation alone cannot release their store.
        await ContentSearchOperation;
        await contentNavigation;
#pragma warning restore VSTHRD003
        if (closed && !contentReaderDisposed)
        {
            contentReader.Dispose();
            contentReaderDisposed = true;
        }
    }

    private void NotifyContentSearch()
    {
        if (selectedTitleResult != selected) { selectedTitleResult = null; }
        if (!contentOccurrences.IsEmpty && contentOccurrences[0].Target != selected)
        {
            contentOccurrences = [];
            contentOrdinal = -1;
        }
        if (!ReferenceEquals(conversationPage, locatedContentPage)) { locatedContentPage = null; }
        if (closed || !access.CanInspect || contentControl != access.ControlRevision)
        {
            var hadSearch = contentQuery.Length != 0;
            RetireContentSearch();
            contentQuery = string.Empty;
            if (hadSearch && !closed)
            { contentSearchStatus = "Private access changed, so the search was cleared. Enter your search again when sessions are available."; }
            // The cleared search now belongs to the current access, so later notifications don't retire it again.
            if (!closed && access.CanInspect) { contentControl = access.ControlRevision; }
        }
        var previous = notifying;
        notifying = true;
        try
        {
            foreach (var name in new[] { nameof(ContentQuery), nameof(ContentQueryInvalid), nameof(HasContentSearch),
                nameof(CanEditContentQuery), nameof(CanFilterContentSessions), nameof(ContentSearchStatus), nameof(CanCancelContentSearch), nameof(Sessions),
                nameof(SelectedContentOccurrence), nameof(SelectedListSession), nameof(ContentMatchPosition), nameof(CanPreviousContentMatch), nameof(CanNextContentMatch),
                nameof(HasNextSessionsPage), nameof(CanNext), nameof(DisplayedConversationMessages), nameof(HasDisplayedConversationContent), nameof(LeadingKoraEntries) })
            { OnPropertyChanged(name); }
        }
        finally { notifying = previous; }
    }

    internal enum ContentField { User, Assistant, Command, Title, Reply }
    internal sealed record ContentStamp(HostRequest Request, HostRevision Generation, long Sequence, long Revision,
        ContentField Field, long Ceiling, long HeadRevision)
    {
        internal static ContentStamp From(ConversationMessage message, ContentField field, long ceiling, long head) =>
            new(message.Request, message.Generation, message.Sequence, message.Revision, field, ceiling, head);
        internal static ContentStamp From(KoraConversationEntry entry, ContentField field, long ceiling, long head) =>
            new(entry.Request, entry.Generation, entry.Sequence, 1, field, ceiling, head);
    }
    private sealed record ContentSessionMatch(SessionWorkspaceEntry Target, ContentStamp? First);
    internal sealed record ContentOccurrence(SessionWorkspaceEntry Target, ConversationMessage? Message,
        KoraConversationEntry? Command, ContentField Field, SessionHistorySearch.TextMatch Span, long Ceiling, long HeadRevision)
    {
        public string Text => Message is { } message
            ? Field == ContentField.User ? message.Body : message.AssistantResponse!.Body : CommandText(Command!, Field);
        internal ContentStamp Stamp => Message is { } message ? ContentStamp.From(message, Field, Ceiling, HeadRevision)
            : ContentStamp.From(Command!, Field, Ceiling, HeadRevision);
    }
}

using System.Runtime.InteropServices;

using Avalonia.Controls;
using Avalonia.Threading;

using Kora.Application.Documentation;
using Kora.Application.Presentation;
using Kora.Application.ViewModels;
using Kora.Core.Hosting;
using Kora.Core.Presentation;
using static Kora.Application.Presentation.IDetailCopyVoiceTarget;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora;

public sealed partial class DetailWindowController : IDisposable
{
    private static readonly System.Text.Json.JsonSerializerOptions ObservationDisplayOptions = new() { WriteIndented = true };
    private readonly MainViewModel? viewModel;
    private readonly IUserDocumentationProvider documentation;
    private readonly Func<bool> canAccess;
    private readonly NativeDetailRenderer renderer;
    private readonly NativeDetailFormat finalizedMarkdownFormat;
    private readonly StaticHtmlDetailRenderer staticHtmlRenderer;
    private readonly IDetailClipboard clipboard;
    private readonly Func<DetailViewerState, NativeDocumentResult, DetailCopy, IDetailView> createView;
    private readonly ILogger<DetailWindowController> logger;
    private readonly Func<Func<bool>, CancellationToken, Task<MarkdownDisplayMode>>? markdownDisplay;
    private readonly Lock preferenceGate = new();
    private readonly List<CancellationTokenSource> preferenceReads = [];
    private readonly HashSet<Task> preferenceCompletions = [];

    internal Task JoinPreferenceReadsAsync()
    {
        lock (preferenceGate) { return Task.WhenAll(preferenceCompletions); }
    }
    private readonly DetailViewerRegistry registry = new();
    private readonly Dictionary<DetailContentReference, (DetailViewerState State, IDetailView View, NativeDocumentResult Document)> windows = [];
    private readonly Dictionary<string, (HostId<EvidenceIdentity> Id, long Revision, string Digest, string Title)> pages =
        new(StringComparer.Ordinal);
    private volatile bool disposed;
    private long sourceEpoch;
    internal SettingsFeedbackActions? OpenFailureFeedback { get; private set; }
    private long conversationLease;
    private bool validatingConversation;
    private readonly CancellationTokenSource conversationLifetime = new();
    private readonly DispatcherTimer? conversationValidation;
    private readonly Dictionary<DetailContentReference, (long Lease, AdmittedDetailContent Content, Func<bool> Admitted,
        Func<CancellationToken, Task<AdmittedDetailContent>> Resolve)> conversationSources = [];
    private Func<bool> historyAccess = () => false;
    private Func<DetailContentReference, AdmittedDetailContent?> webResultSource = _ => null;
    private readonly Dictionary<DetailContentReference, (AdmittedDetailContent Content, Func<bool> Admitted)> currentResponses = [];

    internal void BindHistoryAccess(Func<bool> admission) => historyAccess = admission;
    internal void BindWebResultSource(Func<DetailContentReference, AdmittedDetailContent?> resolve) => webResultSource = resolve;
    private bool CanAccess(AdmittedDetailContent content) =>
        canAccess() && (content.Origin != DetailContentOrigin.SessionHistory || historyAccess())
        && (content.Origin != DetailContentOrigin.FinalizedResponse
            || currentResponses.TryGetValue(content.Reference, out var response)
                && response.Content.IsSameSnapshot(content) && response.Admitted())
        && (content.Origin != DetailContentOrigin.RetrievedWebResult
            || ReferenceEquals(webResultSource(content.Reference), content))
        && (content.Origin is not (DetailContentOrigin.RetainedConversation or DetailContentOrigin.RetainedAssistant
            or DetailContentOrigin.RetainedLocalObservation or DetailContentOrigin.RetainedAnswerContext)
            || conversationSources.TryGetValue(content.Reference, out var source)
                && source.Content.IsSameSnapshot(content) && source.Admitted());

    internal DetailWindowController(
        IUserDocumentationProvider documentation, MainViewModel viewModel,
        ILogger<DetailWindowController> logger, ILogger<NativeDetailRenderer> rendererLogger,
        ILogger<StaticHtmlDetailRenderer> staticHtmlLogger,
        Kora.Application.Configuration.MarkdownDisplayConfigurationService? markdownDisplay = null)
        : this(documentation, () => viewModel.CanRevealPrivatePresentation,
            new NativeDetailRenderer(rendererLogger), new NativeDetailClipboard(),
            (state, result, copy) => new DetailWindow(state, result, copy, viewModel), logger,
            new StaticHtmlDetailRenderer(staticHtmlLogger),
            finalizedMarkdownFormat: NativeDetailFormat.MarkdownStrikethroughV4,
            markdownDisplay: markdownDisplay is null ? null : markdownDisplay.CaptureAsync, voiceHost: viewModel)
    {
        viewModel.PrivacyClosureRequested += OnPrivacyClosureRequested;
        BindWebResultSource(viewModel.ResolveWebResultDetails);
        viewModel.WebResultDetailsChanged += OnWebResultDetailsChanged;
        conversationValidation = new() { Interval = TimeSpan.FromSeconds(5) };
        conversationValidation.Tick += OnConversationValidation;
    }

    internal DetailWindowController(
        IUserDocumentationProvider documentation, Func<bool> canAccess, NativeDetailRenderer renderer,
        IDetailClipboard clipboard, Func<DetailViewerState, NativeDocumentResult, DetailCopy, IDetailView> createView,
        ILogger<DetailWindowController> logger, StaticHtmlDetailRenderer? staticHtmlRenderer = null,
        NativeDetailFormat finalizedMarkdownFormat = NativeDetailFormat.MarkdownChecklistsV3,
        Func<Func<bool>, CancellationToken, Task<MarkdownDisplayMode>>? markdownDisplay = null,
        MainViewModel? voiceHost = null)
    {
        viewModel = voiceHost;
        this.documentation = documentation;
        this.canAccess = canAccess;
        this.renderer = renderer;
        this.finalizedMarkdownFormat = finalizedMarkdownFormat;
        this.staticHtmlRenderer = staticHtmlRenderer ?? new(NullLogger<StaticHtmlDetailRenderer>.Instance);
        this.clipboard = clipboard;
        this.createView = createView;
        this.logger = logger;
        this.markdownDisplay = markdownDisplay;
    }

    // Host-only embedded reader, never an action/schema/model route.
    internal string OpenEmbeddedPage(UserDocumentationPage page, Window? owner)
    {
        OpenFailureFeedback = null;
        if (disposed || !canAccess()) { return "This Details viewer is closed, or private display and input are unavailable. No content was opened. No safe opening is available from this request."; }
        if (!documentation.GetPages().Contains(page))
        {
            return "Details unavailable: this is not the current immutable embedded page.";
        }
        AdmittedDetailContent content;
        try
        {
            content = Admit(page);
        }
        catch (InvalidDataException) { return "Embedded page admission failed; nothing was truncated or opened."; }
        catch (ArgumentException) { return "Embedded page labels or Unicode source are invalid; nothing was opened."; }
        return OpenContent(content, owner, embeddedImages: documentation.GetImages());
    }

    internal string OpenHistoryDetail(AdmittedDetailContent content, Window? owner)
    {
        OpenFailureFeedback = null;
        if (content.Origin != DetailContentOrigin.SessionHistory || content.HistorySession is null)
        {
            throw new InvalidDataException("Only freshly resolved retained history may enter this detail route.");
        }

        return OpenContent(content, owner);
    }

    internal async Task<string> OpenConversationDetailAsync(AdmittedDetailContent content, Window? owner,
        Func<bool> admitted, Func<CancellationToken, Task<AdmittedDetailContent>> resolve, CancellationToken token)
    {
        OpenFailureFeedback = null;
        if (content.Origin is not (DetailContentOrigin.RetainedConversation or DetailContentOrigin.RetainedAssistant
            or DetailContentOrigin.RetainedLocalObservation or DetailContentOrigin.RetainedAnswerContext) || content.ConversationMessage is null)
        { throw new InvalidDataException("Only an exact retained original conversation record may enter this detail route."); }
        if (disposed) { throw new InvalidOperationException("The conversation detail owner is disposed."); }
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token, conversationLifetime.Token);
        token = cancellation.Token;
        var epoch = sourceEpoch;
        var current = await resolve(token);
        token.ThrowIfCancellationRequested();
        if (disposed || epoch != sourceEpoch || !canAccess() || !admitted() || !content.IsSameSnapshot(current))
        { throw new InvalidOperationException("Exact conversation detail admission changed before opening."); }
        if (conversationSources.TryGetValue(content.Reference, out var previous)
            && !previous.Content.IsSameSnapshot(content))
        { throw new InvalidDataException("An exact retained conversation revision cannot change."); }
        if (windows.TryGetValue(content.Reference, out var stale) && stale.State.Content is null)
        { RevokeReference(content.Reference); }
        var activateOnly = windows.ContainsKey(content.Reference);
        var lease = ++conversationLease;
        conversationSources[content.Reference] = (lease, content, admitted, resolve);
        try
        {
            var initialMode = await CaptureMarkdownModeAsync(content, token);
            token.ThrowIfCancellationRequested();
            if (disposed || epoch != sourceEpoch || !CanAccess(content))
            { throw new InvalidOperationException("Exact conversation admission changed during Markdown preference capture."); }
            var result = OpenContent(content, owner, deferPublication: true, initialMode: initialMode);
            if (!windows.TryGetValue(content.Reference, out _))
            {
                conversationSources.Remove(content.Reference);
                throw new InvalidOperationException(result);
            }
            current = await resolve(token);
            token.ThrowIfCancellationRequested();
            if (disposed || epoch != sourceEpoch || !CanAccess(content) || !content.IsSameSnapshot(current)
                || !windows.TryGetValue(content.Reference, out var prepared)
                || !conversationSources.TryGetValue(content.Reference, out var finalSource) || finalSource.Lease != lease)
            { throw new InvalidOperationException("Exact conversation detail admission changed at final publication."); }
            var acknowledged = false;
            result = PublishContent(content, owner, prepared, result, activateOnly, () => acknowledged = true);
            if (!acknowledged) { throw new InvalidOperationException(result); }
            conversationValidation?.Start();
            return prepared.State.RenderState == DetailRenderState.SourceFallback
                ? prepared.Document.Status : string.Empty;
        }
        catch (Exception exception)
        {
            try
            {
                if (exception is Kora.Application.Configuration.MarkdownDisplayConfigurationService.CaptureUnavailableException)
                {
                    current = await resolve(token);
                    token.ThrowIfCancellationRequested();
                    if (disposed || epoch != sourceEpoch || !CanAccess(content) || !content.IsSameSnapshot(current)
                        || !conversationSources.TryGetValue(content.Reference, out var failedSource) || failedSource.Lease != lease)
                    { throw new InvalidOperationException("Exact conversation source admission changed while preference capture failed.", exception); }
                }
            }
            finally
            {
                if (conversationSources.TryGetValue(content.Reference, out var failed) && failed.Lease == lease)
                { RevokeReference(content.Reference); }
            }
            throw;
        }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100",
        Justification = "DispatcherTimer.Tick requires void; failures are logged and revoke retained conversation details.")]
    private async void OnConversationValidation(object? sender, EventArgs args)
    {
        try { await RevalidateConversationDetailsAsync(); }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            ConversationSourceFailure(logger, exception.GetType().Name);
            foreach (var reference in conversationSources.Keys.ToArray()) { RevokeReference(reference); }
        }
    }

    internal async Task RevalidateConversationDetailsAsync()
    {
        if (disposed || validatingConversation) { return; }
        var token = conversationLifetime.Token;
        validatingConversation = true;
        try
        {
            foreach (var entry in conversationSources.ToArray())
            {
                try
                {
                    if (!CanAccess(entry.Value.Content))
                    { throw new InvalidOperationException("Retained conversation private/source admission ended."); }
                    var current = await entry.Value.Resolve(token);
                    if (!CanAccess(entry.Value.Content) || !entry.Value.Content.IsSameSnapshot(current))
                    { throw new InvalidDataException("The retained conversation source changed."); }
                }
                catch (Exception exception) when (exception is not OutOfMemoryException)
                {
                    ConversationSourceFailure(logger, exception.GetType().Name);
                    if (conversationSources.TryGetValue(entry.Key, out var failed) && failed.Lease == entry.Value.Lease)
                    { RevokeReference(entry.Key); }
                }
            }
        }
        finally
        {
            validatingConversation = false;
            if (conversationSources.Count == 0) { conversationValidation?.Stop(); }
        }
    }

    private async Task<bool> ValidateFinalSourceAsync(AdmittedDetailContent content, CancellationToken token)
    {
        if (disposed || !CanAccess(content) || !conversationSources.TryGetValue(content.Reference, out var source))
        { return false; }
        try
        {
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token, conversationLifetime.Token);
            var current = await source.Resolve(cancellation.Token);
            if (!cancellation.IsCancellationRequested && !disposed && CanAccess(content)
                && conversationSources.TryGetValue(content.Reference, out var latest) && latest.Lease == source.Lease
                && content.IsSameSnapshot(current)) { return true; }
        }
        catch (Exception exception) when (exception is InvalidOperationException or InvalidDataException or IOException or UnauthorizedAccessException
            or OperationCanceledException or ArgumentException)
        {
            ConversationSourceFailure(logger, exception.GetType().Name);
        }
        if (conversationSources.TryGetValue(content.Reference, out var failed) && failed.Lease == source.Lease)
        { RevokeReference(content.Reference); }
        return false;
    }

    private void RevokeReference(DetailContentReference reference)
    {
        currentResponses.Remove(reference);
        conversationSources.Remove(reference);
        registry.Close(reference);
        if (windows.Remove(reference, out var entry)) { entry.View.ClearAndClose(); }
    }

    internal async Task<bool> OpenCurrentResponseAsync(AdmittedDetailContent content, Window? owner, Func<bool> admitted,
        CancellationToken token = default)
    {
        OpenFailureFeedback = null;
        if (disposed || content.Origin != DetailContentOrigin.FinalizedResponse || !admitted() || !canAccess()) { return false; }
        if (currentResponses.TryGetValue(content.Reference, out var previous)
            && !previous.Content.IsSameSnapshot(content)) { return false; }
        if (windows.TryGetValue(content.Reference, out var stale) && stale.State.Content is null)
        { RevokeReference(content.Reference); }
        currentResponses[content.Reference] = (content, admitted);
        var epoch = sourceEpoch;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token, conversationLifetime.Token);
        try
        {
            var mode = await CaptureMarkdownModeAsync(content, cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested();
            if (disposed || epoch != sourceEpoch || !admitted() || !CanAccess(content))
            { throw new InvalidOperationException("Exact final-answer admission changed during Markdown preference capture."); }
            var acknowledged = false;
            _ = OpenContent(content, owner, acknowledge: () => acknowledged = true, initialMode: mode);
            if (!acknowledged) { RevokeReference(content.Reference); }
            return acknowledged;
        }
        catch
        {
            if (epoch == sourceEpoch) { RevokeReference(content.Reference); }
            throw;
        }
    }

    internal async Task<bool> PublishAutomaticDetailsAsync(AutomaticDetailIntent intent, ResponseWindow owner)
    {
        OpenFailureFeedback = null;
        var content = intent.Content;
        if (disposed || !intent.IsCurrent() || !owner.IsVisible || !owner.IsActive
            || !owner.IsSessionListPresented || windows.ContainsKey(content.Reference))
        { return false; }
        currentResponses[content.Reference] = (content, intent.IsSourceCurrent);
        var epoch = sourceEpoch;
        try
        {
            var mode = await CaptureMarkdownModeAsync(content, conversationLifetime.Token);
            if (disposed || epoch != sourceEpoch || !intent.IsCurrent() || !CanAccess(content)
                || !owner.IsVisible || !owner.IsActive || !owner.IsSessionListPresented
                || windows.ContainsKey(content.Reference))
            { throw new InvalidOperationException("Automatic final-answer admission changed during Markdown preference capture."); }
            var acknowledged = false;
            _ = OpenContent(content, owner, acknowledge: () => acknowledged = true, automatic: intent, initialMode: mode);
            if (!acknowledged) { AutomaticPublicationUnavailable(logger); RevokeReference(content.Reference); }
            return acknowledged;
        }
        catch
        {
            if (epoch == sourceEpoch) { RevokeReference(content.Reference); }
            throw;
        }
    }

    private async Task<MarkdownDisplayMode?> CaptureMarkdownModeAsync(AdmittedDetailContent content, CancellationToken token)
    {
        if (content.Kind != DetailContentKind.Markdown
            || content.Origin is not (DetailContentOrigin.FinalizedResponse or DetailContentOrigin.RetainedAssistant)
            || windows.ContainsKey(content.Reference))
        { return null; }
        var admittedEpoch = Interlocked.Read(ref sourceEpoch);
        try { return await CaptureAsync(); }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or InvalidDataException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            token.ThrowIfCancellationRequested();
            if (disposed || admittedEpoch != Interlocked.Read(ref sourceEpoch) || !CanAccess(content))
            { throw new InvalidOperationException("Exact source admission changed while Markdown preference capture failed.", exception); }
            throw new Kora.Application.Configuration.MarkdownDisplayConfigurationService.CaptureUnavailableException(exception);
        }

        async Task<MarkdownDisplayMode?> CaptureAsync()
        {
            var capture = markdownDisplay ?? throw new InvalidOperationException("Markdown display preference is not composed; no saved default was applied.");
            if (!CanAccess(content)) { throw new InvalidOperationException("Markdown preference capture requires exact current source admission."); }
            var epoch = Interlocked.Read(ref sourceEpoch);
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
            var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (preferenceGate)
            {
                preferenceReads.Add(cancellation);
                preferenceCompletions.Add(completed.Task);
            }
            try
            {
                // Native source callbacks are UI-owned; every caller revalidates them after this physically joined read.
                var mode = await capture(() => !disposed && epoch == Interlocked.Read(ref sourceEpoch), cancellation.Token).ConfigureAwait(false);
                cancellation.Token.ThrowIfCancellationRequested();
                _ = MarkdownDisplayPreference.Format(mode);
                if (disposed || epoch != Interlocked.Read(ref sourceEpoch))
                { throw new InvalidOperationException("Markdown preference capture lost exact source admission."); }
                return mode;
            }
            finally
            {
                lock (preferenceGate)
                {
                    preferenceReads.Remove(cancellation);
                    preferenceCompletions.Remove(completed.Task);
                    completed.SetResult();
                }
            }
        }
    }

    internal void RetireUnavailableCurrentResponses()
    {
        foreach (var source in currentResponses.Values.Where(source => !CanAccess(source.Content)).ToArray())
        { RevokeReference(source.Content.Reference); }
    }

    internal string OpenWebResult(DetailContentReference reference, Window? owner)
    {
        OpenFailureFeedback = null;
        var content = webResultSource(reference);
        if (content?.Origin != DetailContentOrigin.RetrievedWebResult || content.WebResult is null
            || content.Reference != reference)
        {
            return "These web-result details are unavailable because this temporary reference is no longer current. No safe opening is available from this reference.";
        }
        if (owner is ResponseWindow primary && viewModel is not null) { primary.PrepareDocumentHost?.Invoke(); }
        return OpenContent(content, owner);
    }

    private void OnWebResultDetailsChanged(object? sender, EventArgs eventArgs) => RetireUnavailableWebResults();

    internal void RetireUnavailableWebResults()
    {
        foreach (var entry in windows.Where(pair => pair.Value.State.Content is not { } content
            || content.Origin == DetailContentOrigin.RetrievedWebResult && !CanAccess(content)).ToArray())
        {
            windows.Remove(entry.Key);
            registry.Close(entry.Key);
            entry.Value.View.ClearAndClose();
        }
    }

    private string OpenContent(AdmittedDetailContent content, Window? owner, bool deferPublication = false,
        Action? acknowledge = null, AutomaticDetailIntent? automatic = null, MarkdownDisplayMode? initialMode = null,
        IReadOnlyDictionary<string, UserDocumentationImage>? embeddedImages = null)
    {
        OpenFailureFeedback = null;
        if (disposed || !CanAccess(content)) { return "Details unavailable: the privacy/input gate is closed."; }
        DetailViewerState state;
        try
        {
            state = registry.Open(content, CanAccess(content),
                content.Origin is DetailContentOrigin.RetrievedWebResult or DetailContentOrigin.RetainedConversation or DetailContentOrigin.RetainedAssistant
                    or DetailContentOrigin.RetainedLocalObservation or DetailContentOrigin.RetainedAnswerContext or DetailContentOrigin.FinalizedResponse
                    ? () => CanAccess(content) : null,
                () => !disposed && CanAccess(content),
                content.Origin == DetailContentOrigin.RetainedAssistant ? token => ValidateFinalSourceAsync(content, token) : null);
        }
        catch (InvalidDataException) { return "Details unavailable: the immutable receipt changed. Close it and refresh history."; }
        catch (InvalidOperationException) { return "Details unavailable: close a viewer or check the privacy/input gate."; }
        if (windows.TryGetValue(content.Reference, out var existing))
        {
            if (!CanAccess(content) || existing.State.Content is null)
            {
                RetireUnavailableWebResults();
                return "Details unavailable: the exact source admission changed.";
            }
            return deferPublication ? "Exact immutable revision prepared; source validation pending."
                : PublishContent(content, owner, existing, existing.State.Status, activateOnly: true, acknowledge);
        }
        var generation = state.Generation;
        // Rendering availability and rich clipboard qualification are independent.
        var result = content.Kind == DetailContentKind.StaticHtml
            ? staticHtmlRenderer.Render(content)
            : renderer.Render(ReaderSource(content), content.Kind, content.Reference,
                automatic is null ? SelectNativeFormat(content) : NativeDetailFormat.TextV1,
                content.Origin == DetailContentOrigin.EmbeddedDocument ? embeddedImages : null);
        if (automatic is not null && result.IsFallback)
        {
            registry.Close(content.Reference);
            return "Automatic details unavailable: the native profile did not admit this source. Manual details remain available.";
        }
        if (!state.CompleteRender(generation, result.SemanticText, result.Status, result.IsFallback) || !CanAccess(content))
        {
            registry.Close(content.Reference);
            return "Details unavailable: the privacy/input gate closed.";
        }
        if (initialMode is { } mode)
        { state.SetSource(mode == MarkdownDisplayMode.Source); }
        var reference = content.Reference;
        IDetailView view;
        try
        {
            Task Copy(bool confirmed, int? selectionStart, int selectionLength, DetailCopyRepresentation representation) =>
                CopyAsync(reference, generation, confirmed, selectionStart, selectionLength, representation);
            view = owner is ResponseWindow primary && viewModel is not null
                ? new SessionDetailView(primary.SessionView, state, result, Copy, viewModel)
                : createView(state, result, Copy);
            var reader = view switch
            {
                DetailWindow window => window.Reader,
                SessionDetailView pane => pane.Reader,
                _ => null,
            };
            if (reader is not null && viewModel is not null)
            {
                reader.BindDetailCopyVoice(viewModel,
                    (start, length, representation) => InspectCopy(reference, generation, start, length, representation),
                    (start, length, representation, current) =>
                        CopyCoreAsync(reference, generation, true, start, length, representation, current));
            }
        }
        catch (InvalidOperationException exception)
        {
            registry.Close(reference);
            viewModel?.LogSettingsFeedbackFailure(exception);
            var epoch = sourceEpoch;
            SettingsFeedbackActions? feedback = null;
            feedback = new([new(ResponseActionKind.OpenSettings, "Check Reading text size",
                "settings.appearance.theme-and-reading.reader-text-scale")],
                () => !disposed && epoch == sourceEpoch && CanAccess(content)
                    && ReferenceEquals(OpenFailureFeedback, feedback));
            OpenFailureFeedback = feedback;
            return "Details cannot open because the native controls or reading text size could not be confirmed. No viewer or private displayed content was kept. Check Reading text size and reopen the current source.";
        }
        if (!CanAccess(content) || state.Generation != generation || state.Content is null)
        {
            registry.Close(reference);
            view.ClearAndClose();
            return "Details unavailable: the exact source admission changed before opening.";
        }
        view.Closed += (_, _) =>
        {
            currentResponses.Remove(reference);
            conversationSources.Remove(reference);
            windows.Remove(reference);
            registry.Close(reference);
        };
        windows.Add(reference, (state, view, result));
        return deferPublication ? result.Status : PublishContent(content, owner, (state, view, result), result.Status,
            activateOnly: false, acknowledge, automatic);
    }

    private static string ReaderSource(AdmittedDetailContent content)
    {
        if (content.Origin != DetailContentOrigin.RetainedLocalObservation) { return content.Source; }
        using var document = System.Text.Json.JsonDocument.Parse(content.Source);
        return System.Text.Json.JsonSerializer.Serialize(document.RootElement, ObservationDisplayOptions);
    }

    private NativeDetailFormat SelectNativeFormat(AdmittedDetailContent content) =>
        content.Kind == DetailContentKind.Markdown && content.Origin == DetailContentOrigin.FinalizedResponse
            ? finalizedMarkdownFormat
            : NativeDetailFormat.PipeTablesV2;

    private string PublishContent(AdmittedDetailContent content, Window? owner,
        (DetailViewerState State, IDetailView View, NativeDocumentResult Document) entry, string status, bool activateOnly,
        Action? acknowledge = null, AutomaticDetailIntent? automatic = null)
    {
        var reference = content.Reference;
        var (state, view, _) = entry;
        var generation = state.Generation;
        if (disposed || !CanAccess(content) || state.Content is null)
        {
            RevokeReference(reference);
            return "Details could not be shown because permission to use this exact source changed. No safe opening is available from this review.";
        }
        try
        {
            if (automatic is not null)
            {
                if (owner is not ResponseWindow primary || view is not SessionDetailView pane
                    || !pane.ShowWithoutActivation(primary, automatic))
                {
                    RevokeReference(reference);
                    return "Automatic details unavailable: the exact native foreground presentation changed. Manual details remain available.";
                }
            }
            else if (!activateOnly) { view.ShowOwned(owner); }
            if (!CanAccess(content) || state.Generation != generation || state.Content is null)
            {
                windows.Remove(reference);
                registry.Close(reference);
                view.ClearAndClose();
                return "Details unavailable: the exact source admission changed while opening.";
            }
            if (automatic is null) { view.Activate(); }
            if (!CanAccess(content) || state.Generation != generation || state.Content is null)
            {
                RevokeReference(reference);
                return "Details unavailable: the exact source admission changed while activating.";
            }
        }
        catch (InvalidOperationException)
        {
            registry.Close(reference);
            windows.Remove(reference);
            view.ClearAndClose();
            return activateOnly ? "Native detail activation failed; no viewer or private render state was retained."
                : "Native detail window unavailable; no viewer or private render state was retained.";
        }
        acknowledge?.Invoke();
        return activateOnly ? "Activated the existing immutable detail revision." : status;
    }

    private AdmittedDetailContent Admit(UserDocumentationPage page)
    {
        var item = pages.GetValueOrDefault(page.Id);
        if (item.Id.Value == Guid.Empty) { item = (new(Guid.NewGuid()), 1, string.Empty, string.Empty); }
        var candidate = new AdmittedDetailContent(new(item.Id, item.Revision), DetailContentKind.Markdown,
            DetailContentOrigin.EmbeddedDocument, DetailSensitivity.Public, page.Title,
            "Immutable embedded Kora documentation; not a session/task result.", page.Markdown);
        if (item.Digest.Length != 0 && (!string.Equals(item.Digest, candidate.Digest, StringComparison.Ordinal)
            || !string.Equals(item.Title, candidate.Title, StringComparison.Ordinal)))
        {
            item.Revision++;
            candidate = new(new(item.Id, item.Revision), candidate.Kind, candidate.Origin, candidate.Sensitivity,
                candidate.Title, candidate.Provenance, candidate.Source);
        }
        pages[page.Id] = (item.Id, item.Revision, candidate.Digest, candidate.Title);
        return candidate;
    }

    internal async Task CopyAsync(DetailContentReference reference, long generation, bool confirmed,
        int? selectionStart = null, int selectionLength = 0,
        DetailCopyRepresentation representation = DetailCopyRepresentation.ActiveView) =>
        _ = await CopyCoreAsync(reference, generation, confirmed, selectionStart, selectionLength, representation);

    private sealed record PreparedDetailCopy(DetailViewerState State, IDetailView View, string Text, string? Html,
        string? Markdown, bool Rendered);

    private PreparedDetailCopy? PrepareCopy(DetailContentReference reference, long generation, bool confirmed,
        int? selectionStart, int selectionLength, DetailCopyRepresentation representation, out DetailCopyRefusal refusal)
    {
        refusal = DetailCopyRefusal.Unavailable;
        if (disposed || !windows.TryGetValue(reference, out var entry)) { return null; }
        var state = entry.State;
        if (currentResponses.ContainsKey(reference))
        {
            refusal = DetailCopyRefusal.CurrentResponse;
            state.ReportStatus("Copy unavailable: current response details grant no clipboard authority.");
            return null;
        }
        if (state.Generation != generation || state.Reference != reference)
        {
            refusal = DetailCopyRefusal.Stale;
            state.ReportStatus("Copy blocked: the requested immutable revision or generation is stale.");
            return null;
        }
        if (!Enum.IsDefined(representation)
            || representation == DetailCopyRepresentation.ExactSource && selectionStart is not null)
        {
            refusal = DetailCopyRefusal.Representation;
            state.ReportStatus("Copy blocked: the requested representation is invalid.");
            return null;
        }
        string? source;
        var accessible = state.Content is { } content && CanAccess(content);
        var allowed = selectionStart is { } start
            ? state.TryGetCopySelection(accessible, confirmed, start, selectionLength, out source)
            : state.TryGetCopySource(accessible, confirmed, out source);
        refusal = DetailCopyRefusal.DisclosureOrAccess;
        if (!allowed) { return null; }
        var rendered = representation == DetailCopyRepresentation.ActiveView
            && !state.IsSource && state.RenderState == DetailRenderState.Rendered
            && state.Content?.Kind is DetailContentKind.Markdown or DetailContentKind.StaticHtml;
        var markdown = selectionStart is null && rendered && state.Content?.Kind == DetailContentKind.Markdown ? source : null;
        if (selectionStart is null && rendered) { source = state.ActiveText; }
        string? html = null;
        if (rendered)
        {
            if (selectionStart is { } selectedStart && state.Content?.Kind == DetailContentKind.Markdown)
            {
                var selection = entry.Document.ClipboardSelection;
                if (selection is null || !string.Equals(selection.SemanticText, state.ActiveText, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("The selected clipboard representation is unavailable.");
                }
                html = selection.Serialize(selectedStart, selectionLength);
            }
            else if (selectionStart is null) { html = entry.Document.ClipboardHtml; }
        }
        return new(state, entry.View, source!, html, markdown, rendered);
    }

    internal DetailCopyMetadata? InspectCopy(DetailContentReference reference, long generation,
        int? selectionStart = null, int selectionLength = 0,
        DetailCopyRepresentation representation = DetailCopyRepresentation.ActiveView)
    {
        var prepared = PrepareCopy(reference, generation, true, selectionStart, selectionLength, representation, out _);
        return prepared is null ? null : new(prepared.Text.Length, prepared.Html is not null);
    }

    internal async Task<DetailCopyResult> CopyCoreAsync(DetailContentReference reference, long generation, bool confirmed,
        int? selectionStart = null, int selectionLength = 0,
        DetailCopyRepresentation representation = DetailCopyRepresentation.ActiveView, Func<bool>? extraCurrent = null)
    {
        DetailViewerState? state = null;
        try
        {
            var prepared = PrepareCopy(reference, generation, confirmed, selectionStart, selectionLength, representation, out var refusal);
            if (prepared is null) { return new(DetailCopyOutcome.Refused, refusal); }
            state = prepared.State;
            var html = prepared.Html;
            // Revalidate the exact live state immediately before invoking the platform write.
            if (disposed || state.Content is null || !CanAccess(state.Content) || state.Generation != generation
                || !windows.TryGetValue(reference, out var current) || !ReferenceEquals(current.State, state))
            {
                state.ReportStatus("Copy blocked: revision/access/privacy changed.");
                return new(DetailCopyOutcome.Refused, DetailCopyRefusal.Stale);
            }
            if (extraCurrent is not null && !extraCurrent())
            {
                state.ReportStatus("Copy blocked: the spoken review, focus, selection or permission changed. Request a new review.");
                return new(DetailCopyOutcome.Refused, DetailCopyRefusal.ReviewChanged);
            }
            await clipboard.WriteAsync(prepared.View, prepared.Text, html, prepared.Markdown);
            if (state.Generation == generation && state.Content is not null && CanAccess(state.Content))
            {
                var format = state.Content.Kind == DetailContentKind.StaticHtml ? "static HTML" : "Markdown";
                state.ReportStatus(selectionStart is null
                    ? (prepared.Rendered
                        ? $"Complete rendered {format} copied as semantic Unicode plain text outside {AssistantNameDisplay.Current.Name}."
                        : $"Exact source copied as Unicode plain text outside {AssistantNameDisplay.Current.Name}.")
                        + (html is null ? string.Empty : $" Supported {format} formatting included as sanitized HTML.")
                        + (prepared.Markdown is null ? string.Empty : " Original Markdown included for compatible editors.")
                    : $"Selected text copied as Unicode plain text outside {AssistantNameDisplay.Current.Name}."
                        + (html is null ? string.Empty : " Supported selected Markdown formatting included as sanitized HTML."));
            }
            return new(DetailCopyOutcome.Copied);
        }
        catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException
            or IOException or ExternalException or System.Text.EncoderFallbackException)
        {
            // No exception message or source text enters logs.
            ClipboardFailure(logger, reference.ItemId.Value, reference.Revision, NativeDetailProfile.Name);
            if (state is null && windows.TryGetValue(reference, out var failed)) { state = failed.State; }
            if (state?.Generation == generation && state.Content is not null)
            {
                state.ReportStatus("The clipboard copy failed. No successful copy is confirmed. Check the clipboard before another copy.");
            }
            return new(DetailCopyOutcome.Failed);
        }
    }

    private void OnPrivacyClosureRequested(object? sender, EventArgs eventArgs) => ClearForPrivacy();

    internal void RevokeConversationSession(HostId<SessionIdentity> session)
    {
        Interlocked.Increment(ref sourceEpoch);
        foreach (var source in conversationSources.Where(pair =>
            pair.Value.Content.ConversationMessage?.Request.SessionId == session).ToArray())
        { RevokeReference(source.Key); }
    }

    internal void RevokeSession(HostId<SessionIdentity> session)
    {
        Interlocked.Increment(ref sourceEpoch);
        foreach (var entry in windows.Where(pair => pair.Value.State.Content?.HistorySession == session
            || pair.Value.State.Content?.SessionSource?.SessionId == session
            || conversationSources.TryGetValue(pair.Key, out var source)
                && source.Content.ConversationMessage?.Request.SessionId == session).ToArray())
        {
            conversationSources.Remove(entry.Key);
            windows.Remove(entry.Key);
            registry.Close(entry.Key);
            entry.Value.View.ClearAndClose();
        }
    }

    internal void ClearForPrivacy()
    {
        Interlocked.Increment(ref sourceEpoch);
        lock (preferenceGate)
        {
            foreach (var read in preferenceReads) { read.Cancel(); }
        }
        conversationValidation?.Stop();
        conversationSources.Clear();
        currentResponses.Clear();
        registry.ClearForPrivacy();
        var owned = windows.Values.Select(entry => entry.View).ToArray();
        windows.Clear();
        pages.Clear();
        foreach (var view in owned) { view.ClearAndClose(); }
    }

    public void Dispose()
    {
        if (disposed) { return; }
        disposed = true;
        OpenFailureFeedback = null;
        conversationLifetime.Cancel();
        conversationLifetime.Dispose();
        if (conversationValidation is not null) { conversationValidation.Tick -= OnConversationValidation; }
        if (viewModel is not null)
        {
            viewModel.PrivacyClosureRequested -= OnPrivacyClosureRequested;
            viewModel.WebResultDetailsChanged -= OnWebResultDetailsChanged;
        }
        ClearForPrivacy();
    }
}

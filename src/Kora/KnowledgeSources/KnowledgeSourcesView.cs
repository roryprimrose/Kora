using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Data;
using Kora.Application.Hosting;
using Kora.Application.Configuration;
using Kora.Application.Infrastructure;
using Kora.Application.KnowledgeSources;
using Kora.Application.Presentation;
using Kora.Application.ViewModels;
using Kora.Core.Context;
using Kora.Core.Hosting;
using Kora.Core.KnowledgeSources;

namespace Kora.KnowledgeSources;

internal sealed partial class KnowledgeSourcesView : UserControl, IDisposable
{
    internal Window Owner { get; }
    internal bool IsQuiescent => !running;
    private readonly NativeViewLifetime presentation;
    private Func<bool>? operationPresentation;
    private bool closeOwnerWhenJoined;
    internal event EventHandler? Closed;
    internal void Activate() => Owner.Activate();
    internal void Show()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (Owner is ResponseWindow primary)
        {
            primary.ShowSessions(expanded: true, preservePresentation: true);
            primary.ShowNativeReview(this, "Knowledge sources", this, OriginalEligible,
                shown => { if (!shown) { Close(); } });
        }
        else { Owner.Show(); }
        presentation.Refresh();
    }

    private readonly MainViewModel host;
    private readonly KnowledgeSourceManager manager;
    private readonly IUserFolderPicker picker;
    private readonly CancellationTokenSource lifetime = new();
    private readonly StackPanel body = new() { Spacing = 10, Margin = new Thickness(20) };
    private readonly ListBox sources = new() { SelectionMode = SelectionMode.Multiple | SelectionMode.Toggle };
    private readonly TextBox sourceName = new() { PlaceholderText = "Name for this folder", MaxLength = 80 };
    private readonly CheckBox descendants = new() { Content = "Include subfolders (up to 4 levels deep)" };
    private readonly TextBlock status = new() { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly StackPanel review = new() { Spacing = 8 };
    private readonly TextBox preview = new() { IsReadOnly = true, AcceptsReturn = true, MinHeight = 120, MaxHeight = 320 };
    private readonly TextBox query = new() { PlaceholderText = "Words to search for in the open source" };
    private readonly TextBlock results = new() { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly StackPanel citationLinks = new() { Spacing = 4 };
    private readonly WrapPanel selectionActions = new() { Orientation = Orientation.Horizontal };
    private readonly StackPanel search = new() { Spacing = 6 };
    private KnowledgeSourceRevision? opened;
    private KnowledgeSource? openedSource;
    private bool running;
    private bool closing;
    private long epoch;
    private TaskCompletionSource? joined;
    private bool disposed;

    internal KnowledgeSourcesView(Window owner, MainViewModel host, KnowledgeSourceManager manager, IUserFolderPicker? picker = null,
        KnowledgeSourceAnswerWorkflow? answers = null, KnowledgeSourceCaptureLimitsConfigurationService? captureLimits = null,
        bool spokenManagement = false, TimeProvider? managementTime = null)
    {
        Owner = owner;
        this.host = host;
        this.manager = manager;
        this.answers = answers;
        this.captureLimits = captureLimits;
        spokenManagementPresentation = spokenManagement;
        this.managementTime = managementTime ?? TimeProvider.System;
        this.picker = picker ?? new KnowledgeSourceFolderPicker(owner);
        presentation = new(this, owner, OriginalEligible);
        presentation.PresentationChanged += (_, _) => { if (!presentation.IsPresented && !closing) { Close(); } };
        sources.ItemTemplate = new FuncDataTemplate<KnowledgeSource>((item, _) => new TextBlock
        {
            Text = item is null ? string.Empty : $"{item.Name} - {DescribeState(item.State)}\n{item.Folder.CanonicalPath}\n"
                + $"{Count(item.Folder.Files.Count, "file")}, {item.Folder.CombinedBytes} bytes; "
                + $"last changed {LocalTimeDisplay.Format(item.ChangedAt)}",
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
        });
        sources.SelectionChanged += (_, _) => RetirePresentation();
        AutomationProperties.SetName(sources, "Knowledge sources");
        AutomationProperties.SetName(sourceName, "Source name");
        AutomationProperties.SetName(preview, "File contents");
        AutomationProperties.SetName(query, "Words to search for in the open source");
        AutomationProperties.SetName(status, "Knowledge sources status");
        status.FontWeight = Avalonia.Media.FontWeight.SemiBold;
        status.Text = "Choose Reload list to see your knowledge sources. To add one, enter a name under Add a knowledge source, "
            + "then select the Choose folder button.";
        body.Children.Add(status);
        body.Children.Add(Button("Reload list", LoadAsync));
        sources.IsVisible = false;
        body.Children.Add(sources);
        selectionActions.Children.Add(Button("Refresh selected source", RefreshAsync));
        selectionActions.Children.Add(Button("Turn off selected source", DisableAsync));
        selectionActions.Children.Add(Button("Remove selected source", ReviewRemovalAsync));
        selectionActions.Children.Add(Button("Open selected source", InspectAsync));
        selectionActions.IsVisible = false;
        body.Children.Add(selectionActions);
        var add = new StackPanel { Spacing = 6 };
        add.Children.Add(new TextBlock { Text = "Add a knowledge source", FontWeight = Avalonia.Media.FontWeight.SemiBold });
        add.Children.Add(new TextBlock
        {
            [!TextBlock.TextProperty] = new Binding(nameof(AssistantNameDisplay.Name))
            {
                Source = AssistantNameDisplay.Current,
                StringFormat = "{0} keeps a private copy of a folder of text files on this PC, for your Windows account only. "
                + "AI only uses a copy when you ask a question about it. Your original files are never changed.\n"
                + "Only plain text and Markdown files (.txt, .md, .markdown) are copied: up to 32 files, 256 KB each and 1 MB in total, "
                + "and up to 32 folders. If any file or subfolder can't be copied, the whole folder is rejected.\n"
                + "Copies stay until you remove them, even if you delete conversations. A turned-off source keeps its copy but isn't used. "
                + "{0} doesn't watch the folder for changes; refresh a source to update its copy.",
            },
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
        });
        add.Children.Add(sourceName);
        AutomationProperties.SetName(descendants, "Include subfolders");
        add.Children.Add(descendants);
        add.Children.Add(Button("Choose folder", AddAsync));
        body.Children.Add(add);
        BindCaptureLimits(selectionActions);
        body.Children.Add(review);
        preview.IsVisible = false;
        preview.PropertyChanged += (_, args) =>
        {
            if (args.Property == TextBox.TextProperty) { preview.IsVisible = !string.IsNullOrEmpty(preview.Text); }
        };
        body.Children.Add(preview);
        SearchClear.Attach(query, "Clear source search", () =>
        {
            query.Text = string.Empty;
            results.Text = string.Empty;
            citationLinks.Children.Clear();
        });
        search.Children.Add(query);
        search.Children.Add(Button("Search", SearchAsync));
        search.Children.Add(results);
        search.Children.Add(citationLinks);
        search.IsVisible = false;
        body.Children.Add(search);
        BindAnswers();
        Content = new ScrollViewer { Content = body };
        host.PropertyChanged += OnHostChanged;
        owner.Closing += OnClosing;
        owner.Closed += OnOwnerClosed;
        host.BindKnowledgeSourcesShutdown(StopAsync);
    }

    private Button Button(string text, Func<Task> operation)
    {
        var button = new Button { Content = text, Margin = new Thickness(2) };
        AutomationProperties.SetName(button, text);
        button.Command = new AsyncCommand(() => RunAsync(operation), exception =>
            host.ReportHostInteractionFailure("That knowledge source action didn't finish. Try again."));
        return button;
    }

    private async Task RunAsync(Func<Task> operation, RequestOrigin origin = RequestOrigin.LocalUi, bool management = false)
    {
        if (running || closing) { throw new InvalidOperationException("The previous source operation must finish first."); }
        if (host.IsProtectedCall && !(management && origin == RequestOrigin.ActivatedVoice && host.CallObservation.Settings.AllowSpokenApprovalsDuringCalls))
        { throw new InvalidOperationException("Native source management remains unavailable during a protected call."); }
        if (!presentation.IsPresented) { throw new InvalidOperationException("The original private source view is no longer presented. Open a fresh view."); }
        operationPresentation = presentation.Capture();
        running = true;
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        joined = completion;
        body.IsEnabled = false;
        try { await HostRequestRunner.RunAsync(origin, operation); }
        catch (Exception exception) when (exception is IOException or InvalidDataException or InvalidOperationException
            or System.Text.DecoderFallbackException
            or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException or OperationCanceledException)
        {
            RetirePresentation();
            status.Text = "That didn't finish, and the source may no longer be usable. Reload the list and try again. "
                + "If a source still shows as being removed, choose Remove selected source again to finish removing it.";
            host.ReportHostInteractionFailure("That knowledge source action didn't finish. Reload the list and try again.");
        }
        finally
        {
            running = false;
            body.IsEnabled = true;
            UpdateActions();
            if (closing) { Close(); }
            operationPresentation = null;
            completion.SetResult();
        }
    }

    private bool OriginalEligible() => !closing && !lifetime.IsCancellationRequested
        && host.CanRevealPrivatePresentation && (!host.IsProtectedCall
            || spokenManagementPresentation && host.CallObservation.Settings.AllowSpokenApprovalsDuringCalls && host.AllowVoiceActivationDuringCalls);
    private bool Eligible() => OriginalEligible() && operationPresentation?.Invoke() != false;

    private async Task LoadAsync()
    {
        RetirePresentation();
        sources.ItemsSource = await manager.ListAsync(Eligible, lifetime.Token);
        status.Text = sources.ItemCount == 0
            ? "You don't have any knowledge sources yet. To add one, enter a name under Add a knowledge source, then select the Choose folder button."
            : null;
        UpdateActions();
    }

    // Shows only the controls that apply to what's loaded, selected and open; hiding a control never runs or cancels anything.
    private void UpdateActions()
    {
        var selected = sources.SelectedItems?.OfType<KnowledgeSource>().ToArray() ?? [];
        sources.IsVisible = sources.ItemCount > 0;
        selectionActions.IsVisible = selected.Length == 1;
        search.IsVisible = opened is not null;
        UpdateAnswerActions(selected);
    }

    private KnowledgeSource Selected() => sources.SelectedItems?.Count == 1 && sources.SelectedItem is KnowledgeSource exact ? exact
        : throw new InvalidOperationException("Select exactly one current named source for this operation.");

    private async Task AddAsync()
    {
        RetirePresentation();
        if (!Eligible())
        { throw new InvalidOperationException("Private native folder selection is unavailable."); }
        var generation = epoch;
        var scope = descendants.IsChecked == true ? KnowledgeSourceScope.BoundedDescendants : KnowledgeSourceScope.ImmediateFiles;
        var name = sourceName.Text ?? string.Empty;
        var path = await picker.SelectFolderAsync(lifetime.Token);
        if (!Eligible() || generation != epoch) { throw new InvalidOperationException("Native folder selection was revoked."); }
        if (path is null) { status.Text = "No folder chosen. Nothing was added."; return; }
        ShowReview(await manager.ReviewAsync(name, path, null, scope,
            () => Eligible() && epoch == generation, lifetime.Token));
    }

    internal async Task OpenRegistrationPickerAsync(Func<bool> admitted, Action presented, Func<Task<bool>> selectionAdmitted, CancellationToken token)
    {
        if (running || !presentation.IsPresented || !OriginalEligible() || !admitted())
        { throw new InvalidOperationException("The native knowledge registration view is unavailable."); }
        var selected = presentation.Capture();
        RetirePresentation();
        var generation = epoch;
        bool Current() => OriginalEligible() && selected() && admitted() && generation == epoch;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token);
        var selecting = picker.SelectFolderAsync(cancellation.Token);
        presented();
        var path = await selecting;
        cancellation.Token.ThrowIfCancellationRequested();
        if (path is null) { return; }
        if (!await selectionAdmitted()) { throw new InvalidOperationException("The knowledge picker opener did not complete."); }
        if (!Current()) { throw new InvalidOperationException("The knowledge folder selection was revoked."); }
        // The picker cannot supply the source's required name. Keep name/scope input and
        // the existing metadata review native, without turning voice into path authority.
        status.Text = "Folder selected. Enter a name and choose whether to include subfolders, then select Check folder. Nothing has been read or saved yet.";
        review.Children.Add(Button("Check folder", async () =>
        {
            if (!Current()) { throw new InvalidOperationException("The folder you chose has changed. Choose it again."); }
            var scope = descendants.IsChecked == true ? KnowledgeSourceScope.BoundedDescendants : KnowledgeSourceScope.ImmediateFiles;
            ShowReview(await manager.ReviewAsync(sourceName.Text ?? string.Empty, path, null, scope, Current, lifetime.Token));
        }));
    }

    private async Task RefreshAsync()
    {
        var source = Selected();
        RetirePresentation();
        var generation = epoch;
        ShowReview(await manager.ReviewAsync(source.Name, source.Folder.CanonicalPath, source,
            () => Eligible() && epoch == generation, lifetime.Token));
    }

    private void ShowReview(KnowledgeSourceReview exact)
    {
        var generation = epoch;
        review.Children.Clear();
        review.Children.Add(new TextBlock
        {
            Text = $"Check these files before {AssistantNameDisplay.Current.Name} reads them. This expires in 2 minutes.\n" + exact.Metadata.CanonicalPath
                + $"\n{DescribeScope(exact.Metadata.Scope)}. "
                + $"Limits: {exact.Metadata.CaptureLimits.MaximumFiles} files, {exact.Metadata.CaptureLimits.MaximumFileBytes} bytes each, "
                + $"{exact.Metadata.CaptureLimits.MaximumCombinedBytes} bytes in total. "
                + "If anything can't be read, the whole folder is rejected. Files may contain private information.\n"
                + string.Join("\n", exact.Metadata.Directories.Select(item => "Folder: "
                    + (string.Equals(item.CanonicalPath, exact.Metadata.CanonicalPath, StringComparison.Ordinal) ? "(top folder)"
                        : KnowledgeSourcePolicy.RelativePath(exact.Metadata.CanonicalPath, item.CanonicalPath))))
                + "\n" + string.Join("\n", exact.Metadata.Files.Select(item =>
                    $"{KnowledgeSourcePolicy.RelativePath(exact.Metadata.CanonicalPath, item.CanonicalPath)} - {item.ByteLength} bytes, changed {LocalTimeDisplay.Format(item.LastWrite)}"))
                + $"\nTotal: {Count(exact.Metadata.Directories.Count, "folder")}, {Count(exact.Metadata.Files.Count, "file")}, {exact.Metadata.CombinedBytes} bytes. "
                + "You'll see the contents before anything is saved.",
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
        });
        review.Children.Add(Button("Read these files", async () =>
        {
            var candidate = await manager.CaptureAsync(exact.ReviewId,
                () => Eligible() && epoch == generation, lifetime.Token);
            review.Children.Clear();
            ShowFiles(candidate);
            review.Children.Add(new TextBlock
            {
                Text = "Check each file above. Saving keeps a private copy on this PC until you remove it, even if you delete conversations. "
                    + "The copy doesn't change when the original files change. Saving doesn't share anything with AI. "
                    + "This expires in 2 minutes.",
                TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            });
            review.Children.Add(Button("Save copy", async () =>
            {
                await manager.PublishAsync(candidate, () => Eligible() && epoch == generation, lifetime.Token);
                await LoadAsync();
                status.Text = "Source saved.";
            }));
        }));
    }

    private void ShowFiles(KnowledgeSourceRevision snapshot)
    {
        var files = new ComboBox
        {
            ItemsSource = snapshot.Files,
            ItemTemplate = new FuncDataTemplate<LocalFileRevision>((item, _) => new TextBlock
            {
                Text = item is null ? string.Empty
                    : KnowledgeSourcePolicy.RelativePath(snapshot.Review.Metadata.CanonicalPath, item.Review.Metadata.CanonicalPath),
            }),
        };
        var generation = epoch;
        files.SelectionChanged += (_, _) =>
        {
            preview.Text = null;
            if (Eligible() && epoch == generation && files.SelectedItem is LocalFileRevision file)
            { preview.Text = file.Text; }
        };
        AutomationProperties.SetName(files, "Files in this source");
        review.Children.Add(files);
        files.SelectedIndex = 0;
    }

    private async Task InspectAsync()
    {
        var source = Selected();
        RetirePresentation();
        var generation = epoch;
        opened = await manager.OpenAsync(source, () => Eligible() && epoch == generation, lifetime.Token);
        openedSource = source;
        ShowFiles(opened);
        status.Text = "Showing the saved copy. It may differ from the files on disk now.";
    }

    private async Task SearchAsync()
    {
        citationLinks.Children.Clear();
        var source = openedSource ?? throw new InvalidOperationException("Explicitly inspect an enabled source first.");
        var snapshot = opened ?? throw new InvalidOperationException("No exact inspected snapshot is current.");
        var generation = epoch;
        _ = await manager.OpenAsync(source, Eligible, lifetime.Token);
        var question = query.Text ?? string.Empty;
        var found = await Task.Run(() => new LocalFileLexicalRetrieval().Search(snapshot, snapshot.Reference,
            question, DateTimeOffset.UtcNow, lifetime.Token), lifetime.Token);
        _ = await manager.OpenAsync(source, Eligible, lifetime.Token);
        if (!Eligible() || epoch != generation) { throw new InvalidOperationException("The inspected source was retired."); }
        results.Text = DescribeSearch(found.Outcome, found.Citations.Count, found.Truncated) + "\n"
            + string.Join("\n\n", found.Citations.Select(item =>
                $"{item.DisplayIdentity}, lines {item.StartLine}-{item.EndLine}\n{item.Excerpt}"));
        foreach (var citation in found.Citations)
        {
            citationLinks.Children.Add(Button($"Show match: {citation.DisplayIdentity}, line {citation.StartLine}", async () =>
            {
                _ = await manager.OpenAsync(source, Eligible, lifetime.Token);
                if (!Eligible() || epoch != generation || !ReferenceEquals(opened, snapshot))
                { throw new InvalidOperationException("The exact cited snapshot was retired."); }
                var span = snapshot.ResolveCitation(citation);
                preview.Text = span.File.Text;
                preview.SelectionStart = citation.Start;
                preview.SelectionEnd = citation.Start + citation.Length;
                preview.CaretIndex = citation.Start;
                preview.Focus();
            }));
        }
    }

    private async Task DisableAsync()
    {
        var source = Selected();
        RetirePresentation();
        await manager.DisableAsync(source, Eligible, lifetime.Token);
        await LoadAsync();
        status.Text = "Source turned off. Its copy is kept. Refresh it to use it again.";
    }

    private Task ReviewRemovalAsync()
    {
        var source = Selected();
        RetirePresentation();
        var reviewedAt = DateTimeOffset.UtcNow;
        var generation = epoch;
        review.Children.Add(new TextBlock
        {
            Text = $"Remove '{source.Name}'?\n{source.Folder.CanonicalPath}\n"
                + $"{AssistantNameDisplay.Current.Name} deletes its saved copy ({source.StoredBytes} bytes) and the limits you set for this source. "
                + "Your original files aren't changed. The source stops being used straight away. "
                + "If removal doesn't finish, the source stays unusable and you can try again. This expires in 2 minutes.",
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
        });
        review.Children.Add(Button("Remove copy", async () =>
        {
            if (epoch != generation) { throw new InvalidOperationException("Removal review changed."); }
            RetirePresentation();
            await manager.RemoveAsync(source, reviewedAt, Eligible, lifetime.Token);
            await LoadAsync();
            status.Text = "Source removed. Your original files weren't changed.";
        }));
        return Task.CompletedTask;
    }

    internal static string Count(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count} {noun}s";

    internal static string DescribeScope(KnowledgeSourceScope scope) => scope switch
    {
        KnowledgeSourceScope.BoundedDescendants => "Includes subfolders",
        _ => "Top-level files only",
    };

    private static string DescribeState(KnowledgeSourceState state) => state switch
    {
        KnowledgeSourceState.Enabled => "ready",
        KnowledgeSourceState.Disabled => "turned off",
        KnowledgeSourceState.Unavailable => "not usable until refreshed",
        KnowledgeSourceState.Removing => "being removed",
        _ => "unknown",
    };

    private static string DescribeSearch(LocalFileSearchOutcome outcome, int excerpts, bool truncated) => outcome switch
    {
        LocalFileSearchOutcome.Matched => $"Found {Count(excerpts, "matching excerpt")}."
            + (truncated ? " There are more matches than can be shown." : string.Empty),
        LocalFileSearchOutcome.NoMatch => "No matches.",
        LocalFileSearchOutcome.InvalidQuery => "That search cannot be used. Enter a nonempty query within the displayed search limits, then choose Find excerpts.",
        LocalFileSearchOutcome.Stale => "The source changed. Open it again, then search.",
        LocalFileSearchOutcome.Denied => "Searching this source isn't allowed right now.",
        LocalFileSearchOutcome.Busy => "Another source operation is still running. Wait for it to finish before starting a new search.",
        LocalFileSearchOutcome.Cancelled => "Search cancelled.",
        _ => "Search isn't available right now.",
    };

    private void RetirePresentation(bool keepLimitEditor = false)
    {
        manageReview = null;
        captureLimitsReview = null;
        if (!keepLimitEditor) { limitEditor.IsVisible = false; }
        RetireAnswer();
        epoch++;
        opened = null;
        openedSource = null;
        preview.Text = null;
        query.Text = null;
        results.Text = null;
        citationLinks.Children.Clear();
        review.Children.Clear();
        UpdateActions();
    }

    private void OnHostChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (!OriginalEligible() || manageReview is { } pending && !pending.Current()
            || manageOperationCurrent?.Invoke() == false
            || string.Equals(args.PropertyName, nameof(MainViewModel.KnowledgeSourceAnswerRevision), StringComparison.Ordinal)) { Close(); }
    }

    private void OnClosing(object? sender, WindowClosingEventArgs args)
    {
        if (running) { args.Cancel = true; closeOwnerWhenJoined = true; }
        Close();
    }

    private void OnOwnerClosed(object? sender, EventArgs args) => Close();

    internal void Close()
    {
        if (disposed) { return; }
        closing = true;
        lifetime.Cancel();
        RetirePresentation();
        sources.ItemsSource = null;
        sourceName.Text = null;
        answerQuestion.Text = null;
        status.Text = null;
        IsVisible = false;
        if (running) { return; }
        Dispose();
        Closed?.Invoke(this, EventArgs.Empty);
        if (Owner is ResponseWindow primary)
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() => primary.RemoveNativeReview(this));
            if (closeOwnerWhenJoined) { Owner.Close(); }
        }
        else if (Owner is KnowledgeSourcesWindow) { Owner.Close(); }
    }

    internal async Task StopAsync()
    {
        if (disposed) { return; }
        Close();
#pragma warning disable VSTHRD003 // This completion signal has no dispatcher work; it joins the already owned operation.
        if (joined is { } completion) { await completion.Task; }
#pragma warning restore VSTHRD003
    }

    public void Dispose()
    {
        if (disposed) { return; }
        if (running) { throw new InvalidOperationException("Source work must terminate before native disposal."); }
        disposed = true;
        Owner.Closing -= OnClosing;
        Owner.Closed -= OnOwnerClosed;
        presentation.Dispose();
        host.BindKnowledgeSourcesShutdown(null);
        host.PropertyChanged -= OnHostChanged;
        manager.Dispose();
        lifetime.Dispose();
        RetirePresentation();
        Content = null;
    }
}

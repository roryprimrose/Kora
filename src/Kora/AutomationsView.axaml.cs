using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

using Kora.Application.Hosting;
using Kora.Application.Presentation;
using Kora.Application.ViewModels;
using Kora.Core.Automations;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Storage;

namespace Kora;

internal sealed partial class AutomationsView : UserControl, IDisposable
{
    private readonly MainViewModel host;
    private readonly IAutomationService automations;
    private readonly ISessionWorkspaceAccess access;
    private readonly IProviderProfilePreferences preferences;
    private readonly IProviderCapabilityCatalogue catalogue;
    private readonly Func<ModelProviderMode> newSessionMode;
    private readonly TimeProvider time;
    private readonly Func<HostId<SessionIdentity>, Func<bool>, CancellationToken, Task> navigate;
    private readonly NativeViewLifetime presentation;
    private CancellationTokenSource? operationCancellation;
    private AutomationChange? reviewed;
    private AutomationEntry? editing;
    private ProviderCatalogueObservation? observation;
    private bool refreshPending;
    private bool disposed;

    public AutomationsView() => throw new InvalidOperationException("Automations requires the owning workbench.");

    internal AutomationsView(ResponseWindow owner, MainViewModel host, IAutomationService automations,
        ISessionWorkspaceAccess access, IProviderProfilePreferences preferences, IProviderCapabilityCatalogue catalogue,
        Func<ModelProviderMode> newSessionMode, TimeProvider time, Func<HostId<SessionIdentity>, Func<bool>, CancellationToken, Task> navigate)
    {
        this.host = host;
        this.automations = automations;
        this.access = access;
        this.preferences = preferences;
        this.catalogue = catalogue;
        this.newSessionMode = newSessionMode;
        this.time = time;
        this.navigate = navigate;
        InitializeComponent();
        Viewport.SizeChanged += (_, args) => BodyFrame.Margin = BodyGutter(args.NewSize.Width);
        presentation = new(this, owner, () => access.CanInspect && host.CanRevealPrivatePresentation);
        presentation.PresentationChanged += OnPresentationChanged;
        DetachedFromVisualTree += (_, _) => Dispose();
        Loaded += (_, _) =>
        {
            if (presentation.IsPresented && Overview.IsVisible) { NewAutomation.Focus(); }
        };
        Schedules.SelectionChanged += (_, _) => ShowDetails();
        BindEditor();
        RefreshList.Click += (_, _) => Refresh();
        NewAutomation.Click += (_, _) => Edit(null);
        EditAutomation.Click += (_, _) => Edit(Selected);
        ChangeModel.Click += (_, _) => Edit(Selected, changeModel: true);
        RunNow.Click += (_, _) => Manage(AutomationAction.RunNow);
        Skip.Click += (_, _) => Manage(AutomationAction.Skip);
        PauseResume.Click += (_, _) => Manage(Selected?.Paused == true ? AutomationAction.Resume : AutomationAction.Pause);
        DeleteAutomation.Click += (_, _) => Manage(AutomationAction.Delete);
        Review.Click += (_, _) => ReviewDraft();
        CancelEdit.Click += (_, _) =>
        {
            if (!Editor.IsVisible) { return; }
            operationCancellation?.Cancel();
            ReturnToList();
        };
        Back.Click += (_, _) => CancelReview();
        Confirm.Click += (_, _) => Apply();
    }

    internal Task Operation { get; private set; } = Task.CompletedTask;
    private AutomationEntry? Selected => (Schedules.SelectedItem as ScheduleRow)?.Entry;

    // Matches WorkbenchPaneHeader so the body starts under the heading icon.
    private const double MaxBodyWidth = 800;

    private static Thickness BodyGutter(double width)
    {
        var gutter = width < 460 ? 12 : 30;
        return new(gutter, 8, Math.Max(gutter, width - gutter - MaxBodyWidth), 16);
    }

    private void OnPresentationChanged(object? sender, EventArgs args)
    {
        if (presentation.IsPresented)
        {
            automations.Changed += OnChanged;
            if (Overview.IsVisible) { Refresh(); }
            if (Confirmation.IsVisible) { CancelReview(); }
        }
        else
        {
            automations.Changed -= OnChanged;
            operationCancellation?.Cancel();
            reviewed = null;
        }
    }

    private void OnChanged(object? sender, EventArgs args) => Dispatcher.UIThread.Post(() =>
    {
        if (!disposed && presentation.IsPresented && Overview.IsVisible) { Refresh(); }
    });

    private void Refresh()
    {
        if (operationCancellation is not null) { refreshPending = true; return; }
        Start(async (current, token) =>
        {
            var selected = Selected?.Id;
            var entries = await automations.ListAsync(token);
            if (!current()) { return; }
            var snapshot = await catalogue.ObserveAsync(token);
            if (!current()) { return; }
            observation = snapshot;
            var rows = entries.Select(entry => new ScheduleRow(entry)).ToArray();
            Schedules.ItemsSource = rows;
            Schedules.SelectedItem = rows.FirstOrDefault(row => row.Entry.Id == selected) ?? rows.FirstOrDefault();
            Schedules.IsVisible = rows.Length != 0;
            EmptyList.IsVisible = rows.Length == 0;
            ShowDetails();
        });
    }

    private void ShowDetails()
    {
        Details.IsVisible = Selected is not null;
        if (Selected is not { } entry || observation is null) { return; }
        SavedDetails.Text = AutomationReview.Format(entry.Draft, entry.NextUtc);
        ModelIssue.Text = string.Join("\n", new[] { Availability(entry.Draft.Model, observation),
            ProcessingWarning(entry.Draft.Model.Service) }.Where(text => !string.IsNullOrEmpty(text)));
        ModelIssue.IsVisible = !string.IsNullOrEmpty(ModelIssue.Text);
        PauseResume.Content = entry.Paused ? "Resume" : "Pause";
        Skip.IsVisible = !entry.Paused && (entry.NextUtc is not null || entry.MissedUtc is not null);
        Skip.Content = entry.MissedUtc is null ? "Skip next" : "Skip";
        History.ItemsSource = entry.History.Select(run => new RunRow(run)).ToArray();
        NoRuns.IsVisible = entry.History.Count == 0;
    }

    private void Manage(AutomationAction action)
    {
        if (!CanReview() || !Overview.IsVisible || Selected is not { } entry) { return; }
        var next = action == AutomationAction.Resume ? entry.Draft.Schedule.NextAfter(time.GetUtcNow()) : entry.NextUtc;
        if (action == AutomationAction.Resume && next is null)
        { Notify("This time has passed. Choose Edit to set a future time before resuming."); return; }
        var (label, consequence) = action switch
        {
            AutomationAction.RunNow => ("Run now", "Start a new session now with this saved prompt and model."),
            AutomationAction.Resume => ("Resume", "Start future runs again. Kora won't catch up on runs while paused."),
            AutomationAction.Skip => ("Skip", "Skip only the run at " + LocalTimeDisplay.Format(entry.MissedUtc ?? next) + " (local time)."),
            AutomationAction.Pause => ("Pause", "Stop future starts. Existing sessions will continue."),
            AutomationAction.Delete => ("Delete automation", "Delete the saved prompt and schedule. Existing sessions won't be stopped or deleted."),
            _ => throw new ArgumentOutOfRangeException(nameof(action)),
        };
        ShowReview(new(action, entry.Id, entry.Revision,
            ReviewedNextUtc: action == AutomationAction.Resume ? next : null), entry.Draft, next, label, consequence);
    }

    private bool CanReview()
    {
        if (disposed || operationCancellation is not null || !presentation.IsPresented) { return false; }
        if (access.CanControl) { return true; }
        Notify("Kora can't confirm private access. Return to the unlocked window that owns these automations.");
        return false;
    }

    private void ShowReview(AutomationChange change, AutomationDraft draft, DateTimeOffset? next, string label, string consequence)
    {
        var original = presentation.Capture();
        var revision = access.ControlRevision;
        reviewed = change with { Eligible = () => original() && access.CanControl && access.ControlRevision == revision };
        Consequence.Text = draft.Model.Service == ProviderService.Local ? consequence
            : consequence + " Kora will use only the selected account, even if you sign in with a different one.";
        if (change.Action is AutomationAction.Create or AutomationAction.Edit or AutomationAction.Resume or AutomationAction.RunNow
            && ProcessingWarning(draft.Model.Service) is { } warning)
        { Consequence.Text += "\n" + warning; }
        ReviewText.Text = AutomationReview.Format(draft, next);
        Confirm.Content = label;
        Confirm.IsEnabled = Back.IsEnabled = true;
        Back.Content = change.Draft is null ? "Cancel" : "Back to edit";
        ShowPage(Confirmation, Consequence);
    }

    private void CancelReview()
    {
        if (operationCancellation is not null || !Confirmation.IsVisible) { return; }
        var wasEditing = reviewed?.Draft is not null;
        reviewed = null;
        ReviewText.Text = null;
        if (wasEditing) { ShowPage(Editor, AutomationName); }
        else { ReturnToList(); }
    }

    private void Apply()
    {
        if (!CanReview() || !Confirmation.IsVisible || reviewed is not { } change) { return; }
        if (change.Eligible?.Invoke() != true)
        {
            CancelReview();
            Notify("Access changed. Review the automation again before confirming.");
            return;
        }
        reviewed = null;
        Confirm.IsEnabled = Back.IsEnabled = false;
        Confirm.Content = "Applying change...";
        Start(async (current, token) =>
        {
            var result = await automations.ApplyAsync(change, token);
            if (!current()) { return; }
            ReturnToList();
            Notify(result.Message);
        });
    }

    private void ReturnToList()
    {
        editing = null;
        reviewed = null;
        ReviewText.Text = null;
        AutomationName.Text = null;
        Prompt.Text = null;
        ShowPage(Overview, NewAutomation);
        Refresh();
    }

    private void OnOpenSession(object? sender, RoutedEventArgs args)
    {
        if (sender is not Button { DataContext: RunRow { Run.SessionId: { } id } }
            || !Overview.IsVisible || Selected?.History.Any(run => run.SessionId == id) != true) { return; }
        Start(async (current, token) =>
        {
            try { await navigate(id, current, token); }
            catch (Exception exception) when (current() && exception is InvalidOperationException or IOException
                or InvalidDataException or OperationCanceledException or KeyNotFoundException)
            { Notify("Kora couldn't open this run. Check whether the session is still available in Sessions."); }
        });
    }

    private void Start(Func<Func<bool>, CancellationToken, Task> operation)
    {
        if (disposed || operationCancellation is not null || !presentation.IsPresented) { return; }
        Operation = Run(operation);
    }

    private async Task Run(Func<Func<bool>, CancellationToken, Task> operation)
    {
        using var cancellation = new CancellationTokenSource();
        operationCancellation = cancellation;
        var original = presentation.Capture();
        var revision = access.ControlRevision;
        bool Current() => original() && access.ControlRevision == revision && !cancellation.IsCancellationRequested;
        try
        {
            await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, () => host.RunNativeSettingsFeedbackOperationAsync(
                () => operation(Current, cancellation.Token)));
        }
        catch (OperationCanceledException) when (!Current()) { }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException
            or InvalidOperationException or OperationCanceledException or TimeoutException or TimeZoneNotFoundException
            or InvalidTimeZoneException)
        {
            if (Current())
            {
                if (Editor.IsVisible) { ModelHelp.Text = null; }
                if (Confirmation.IsVisible) { ReturnToList(); }
                Notify(Editor.IsVisible
                    ? "Kora couldn't check the model. Check access under Settings > Models before choosing Check availability."
                    : "Kora couldn't confirm the result. Choose Refresh to check saved automations before repeating a change.");
            }
        }
        finally
        {
            operationCancellation = null;
            if (!disposed && presentation.IsPresented && Confirmation.IsVisible && reviewed is null)
            {
                ReturnToList();
                Notify("This review expired. Check the saved automation before making another change.");
            }
            if (refreshPending)
            {
                refreshPending = false;
                if (!disposed && presentation.IsPresented && Overview.IsVisible) { Refresh(); }
            }
        }
    }

    private void ShowPage(StackPanel page, Control focus)
    {
        Feedback.Text = null;
        Overview.IsVisible = page == Overview;
        Editor.IsVisible = page == Editor;
        Confirmation.IsVisible = page == Confirmation;
        Viewport.ScrollToHome();
        focus.Focus();
        focus.BringIntoView();
    }

    private void Notify(string message)
    {
        Feedback.Text = message;
        Viewport.ScrollToHome();
        Feedback.Focus();
    }

    public void Dispose()
    {
        if (disposed) { return; }
        disposed = true;
        automations.Changed -= OnChanged;
        presentation.PresentationChanged -= OnPresentationChanged;
        presentation.Dispose();
        operationCancellation?.Cancel();
        reviewed = null;
    }

    private sealed record ScheduleRow(AutomationEntry Entry)
    {
        public string State => Entry.Paused ? "Paused"
            : Entry.MissedUtc is { } missed ? $"Missed {LocalTimeDisplay.Format(missed)}. Choose Run now or Skip."
            : Entry.NextUtc is { } next ? $"Next: {LocalTimeDisplay.Format(next)} (local time)"
            : "No future run";
        public override string ToString() => $"{Entry.Draft.Name}. {State}";
    }

    private sealed record RunRow(AutomationRun Run)
    {
        public string Summary => LocalTimeDisplay.Format(Run.DueUtc) + " - " + (Run.Status switch
        {
            AutomationRunStatus.NotSubmitted => "Not submitted",
            AutomationRunStatus.Uncertain => "Outcome unknown",
            _ => Run.Status.ToString(),
        });
        public bool HasSession => Run.SessionId is not null;
        public string LinkLabel => "Open session for " + Summary;
    }
}

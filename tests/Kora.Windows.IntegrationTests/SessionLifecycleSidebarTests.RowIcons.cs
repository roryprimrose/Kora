using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Styling;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Core.Hosting;
using Kora.Core.Storage;

using Microsoft.Extensions.Logging;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionLifecycleSidebarTests
{
    [Theory]
    [InlineData(false, "pointer")]
    [InlineData(true, "pointer")]
    [InlineData(false, "keyboard")]
    [InlineData(false, "menu")]
    public Task Mark_done_acts_on_the_invoked_row_without_switching_chat(bool selected, string gesture) =>
        HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            await f.Initialize();
            var duplicate = await f.Native.Sessions.CreateAsync(new(f.Target.Metadata!.Name.Value), RequestOrigin.LocalUi, f.Native.Token);
            await f.Settle();
            await f.Select(duplicate);
            f.Model.ComposerBody = "still writing";
            if (selected) { await f.Select(f.Target); }
            var done = f.View.FindControl<Expander>("DoneSessionGroup")!;
            done.IsExpanded = selected;
            var row = f.Row(f.Target);
            var tick = row.GetVisualDescendants().OfType<Button>().Single(button => button.Classes.Contains("row-done"));
            if (gesture is "menu") { await f.Choose(f.RightClick(f.Target), "Mark done"); }
            else if (gesture is "keyboard")
            {
                row.Focus(NavigationMethod.Tab).Should().BeTrue();
                tick.Focus(NavigationMethod.Tab).Should().BeTrue();
                f.Window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                f.Window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            }
            else
            {
                f.Window.MouseMove(row.TranslatePoint(new Point(12, 12), f.Window)!.Value);
                using (f.Window.CaptureRenderedFrame()) { }
                tick.IsEffectivelyVisible.Should().BeTrue();
                f.Model.SelectedSessionRecord.Should().Be(selected ? f.Target : duplicate);
                var point = tick.TranslatePoint(new Point(11, 11), f.Window)!.Value;
                f.Window.MouseMove(point);
                f.Window.MouseDown(point, MouseButton.Left);
                tick.IsPressed.Should().BeTrue();
                f.Window.MouseUp(point, MouseButton.Left);
            }
            await f.Settle();
            var changed = await f.Native.Interactions.ReadMetadataAsync(f.Target.Authority.SessionId, f.Native.Token);
            changed.Authority.IsActive.Should().BeFalse(f.Model.Status);
            changed.Authority.Generation.Value.Should().Be(f.Target.Authority.Generation.Value + 1);
            (await f.Native.Interactions.ReadMetadataAsync(duplicate.Authority.SessionId, f.Native.Token)).Should().Be(duplicate);
            done.IsExpanded.Should().Be(selected);
            f.View.FindControl<ListBox>("DoneSessionList")!.Items.Should().Contain(changed);
            f.View.FindControl<ListBox>("ActiveSessionList")!.Items.Should().NotContain(f.Target);
            f.Model.SelectedSessionRecord.Should().Be(selected ? changed : duplicate);
            f.View.FindControl<Button>("ResumeDoneConversation")!.IsEffectivelyVisible.Should().Be(selected);
            f.View.FindControl<TextBox>("SessionComposer")!.IsEffectivelyEnabled.Should().Be(!selected);
            f.DeleteQuestion.IsEffectivelyVisible.Should().BeFalse();
            if (selected) { await f.Select(duplicate); }
            f.Model.ComposerBody.Should().Be("still writing");
            f.Admission.Calls.Should().Be(0);
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task One_pointer_click_restores_only_the_hovered_done_session(bool selected) =>
        HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            await f.Initialize();
            var duplicate = await f.Native.Sessions.CreateAsync(new(f.Done.Metadata!.Name.Value), RequestOrigin.LocalUi, f.Native.Token);
            var other = await f.Native.Sessions.ChangeLifecycleAsync(duplicate.Authority.SessionId,
                duplicate.Authority.Generation, false, RequestOrigin.LocalUi, f.Native.Token);
            (f.Done.Authority.SessionId != other.SessionId).Should().BeTrue();
            bool PageReady(out string state)
            {
                var page = f.Model.Sessions;
                var targetReady = page.Any(item => item.Authority == f.Target.Authority && item.Authority.IsActive);
                var doneReady = page.Any(item => item.Authority == f.Done.Authority && !item.Authority.IsActive);
                var otherReady = page.Any(item => item.Authority == other && !item.Authority.IsActive);
                state = $"page={f.Model.HasSessionListPage}, count={page.Count}, active={targetReady}, done={doneReady}, "
                    + $"other={otherReady}, reload={f.Model.ListReloadOperation.Status}";
                return targetReady && doneReady && otherReady;
            }

            var published = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void OnPublished(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
            {
                if (args.PropertyName is nameof(SessionsViewModel.Sessions) && PageReady(out _)) { published.TrySetResult(); }
            }
            f.Model.PropertyChanged += OnPublished;
            try
            {
                if (!PageReady(out _)) { await published.Task.WaitAsync(TimeSpan.FromSeconds(10), f.Native.Token); }
            }
            catch (TimeoutException exception)
            {
                PageReady(out var readiness);
                throw new TimeoutException($"The sidebar did not publish the committed sessions: {readiness}", exception);
            }
            finally { f.Model.PropertyChanged -= OnPublished; }
            await f.Settle();
            PageReady(out var currentPage).Should().BeTrue("the same sessions must remain available before selection: {0}", currentPage);
            await f.Select(f.Target);
            f.Model.ComposerBody = "keep my current conversation";
            if (selected) { await f.Select(f.Done); }
            var active = f.View.FindControl<Expander>("ActiveSessionGroup")!;
            active.IsExpanded = selected;
            var row = f.Row(f.Done);
            f.Window.MouseMove(row.TranslatePoint(new Point(12, 12), f.Window)!.Value);
            using (f.Window.CaptureRenderedFrame()) { }
            var restore = row.GetVisualDescendants().OfType<Button>().Single(button => button.Classes.Contains("row-restore"));
            restore.IsEffectivelyVisible.Should().BeTrue();
            var original = selected ? f.Done : f.Target;
            f.Model.SelectedSessionRecord.Should().Be(original);
            var point = restore.TranslatePoint(new Point(11, 11), f.Window)!.Value;
            f.Window.MouseMove(point);
            f.Window.MouseDown(point, MouseButton.Left);
            f.Window.MouseUp(point, MouseButton.Left);
            await f.Settle();

            var restored = await f.Native.Interactions.ReadMetadataAsync(f.Done.Authority.SessionId, f.Native.Token);
            restored.Authority.IsActive.Should().BeTrue("one click must restore the hovered row, not just select it or ask for confirmation: {0}", f.Model.Status);
            restored.Authority.Generation.Value.Should().Be(f.Done.Authority.Generation.Value + 1);
            (await f.Native.Interactions.ReadMetadataAsync(other.SessionId, f.Native.Token)).Authority.Should().Be(other);
            f.Model.HasSessionDeleteReview.Should().BeFalse();
            f.Window.UpdateLayout();
            f.View.FindControl<ListBox>("ActiveSessionList")!.Items.Should().Contain(restored);
            f.View.FindControl<ListBox>("DoneSessionList")!.Items.Should().NotContain(f.Done);
            active.IsExpanded.Should().Be(selected);
            f.Model.SelectedSessionRecord.Should().Be(selected ? restored : f.Target);
            f.View.FindControl<Button>("ResumeDoneConversation")!.IsEffectivelyVisible.Should().BeFalse();
            f.View.FindControl<TextBox>("SessionComposer")!.IsEffectivelyEnabled.Should().BeTrue();
            if (selected) { await f.Select(f.Target); }
            f.Model.ComposerBody.Should().Be("keep my current conversation");
            f.Admission.Calls.Should().Be(0);
        });

    [Theory]
    [InlineData(SessionListFilter.All, false, 1100, false)]
    [InlineData(SessionListFilter.All, true, 490, true)]
    [InlineData(SessionListFilter.Done, false, 490, true)]
    [InlineData(SessionListFilter.Done, true, 1100, false)]
    public Task Done_row_icons_preserve_unsent_text_and_review_only_the_exact_deletion(
        SessionListFilter filter, bool dark, int width, bool keyboard) =>
        HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            await f.Initialize(doneInput: "target unsent text");
            var duplicate = await f.Native.Sessions.CreateAsync(new(f.Done.Metadata!.Name.Value), RequestOrigin.LocalUi, f.Native.Token);
            f.Model.SessionFilter = SessionListFilter.All;
            await f.Model.RefreshAsync();
            duplicate = await f.MarkDoneWithInput(duplicate, "other same-name session text");
            f.Model.SessionFilter = filter;
            await f.Settle();
            await f.Select(duplicate);
            f.Window.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
            f.Window.Resources.MergedDictionaries.Add(new ResourceInclude(new Uri("avares://Kora/"))
            { Source = new Uri("avares://Kora/Assets/ThemeResources.axaml") });
            f.Window.Width = width;
            f.Window.UpdateLayout();
            await ShowSidebar();
            var row = f.Row(f.Done);
            var title = row.GetVisualDescendants().OfType<TextBlock>().Single(text =>
                string.Equals(text.Text, f.Done.Metadata.Name.Value, StringComparison.Ordinal));
            var titleBounds = title.Bounds;
            f.Window.MouseMove(new Point(2, 2));
            var restore = Icon("row-restore");
            var delete = Icon("row-delete");
            restore.IsEffectivelyVisible.Should().BeFalse();
            delete.IsEffectivelyVisible.Should().BeFalse();
            if (keyboard)
            {
                row.Focus(NavigationMethod.Tab).Should().BeTrue("the row is visible={0}, enabled={1}, focusable={2}; sidebar={3}, filter={4}, Done expanded={5}",
                    row.IsEffectivelyVisible, row.IsEnabled, row.Focusable, f.View.IsSessionSidebarPresented,
                    f.Model.SessionFilter, f.View.FindControl<Expander>("DoneSessionGroup")!.IsExpanded);
            }
            else { f.Window.MouseMove(title.TranslatePoint(new Point(12, 12), f.Window)!.Value); }
            using (f.Window.CaptureRenderedFrame()) { }
            restore.IsEffectivelyVisible.Should().BeTrue();
            delete.IsEffectivelyVisible.Should().BeTrue();
            title.Bounds.Should().Be(titleBounds);
            AutomationProperties.GetName(restore).Should().Be("Restore session");
            ToolTip.GetTip(restore).Should().Be("Restore session");
            AutomationProperties.GetName(delete).Should().Be("Delete session");
            ToolTip.GetTip(delete).Should().Be("Delete session");
            restore.Bounds.Size.Should().Be(new Size(22, 22));
            delete.Bounds.Size.Should().Be(restore.Bounds.Size);
            restore.TranslatePoint(default, row)!.Value.X.Should().BeLessThan(delete.TranslatePoint(default, row)!.Value.X);
            delete.TranslatePoint(new Point(delete.Bounds.Width, 0), row)!.Value.X.Should().BeLessThanOrEqualTo(row.Bounds.Width);
            f.Model.SelectedSessionRecord!.Authority.SessionId.Should().Be(duplicate.Authority.SessionId);
            f.Window.FindControl<Avalonia.Controls.Shapes.Path>("LogsIcon")!.Data.Should().BeSameAs(Kora.Controls.WorkbenchIcons.Logs);

            f.Model.ComposerBody.Should().BeEmpty();
            (await f.Native.Interactions.ReadMetadataAsync(f.Done.Authority.SessionId, f.Native.Token)).Authority.IsActive.Should().BeFalse();
            var originalDetail = f.Model.Detail;
            await Invoke(delete);
            f.Model.SelectedSessionRecord!.Authority.SessionId.Should().Be(duplicate.Authority.SessionId);
            f.Model.HasRowDeleteReview.Should().BeTrue(f.Model.Status);
            f.View.IsSessionSidebarPresented.Should().BeTrue();
            f.View.IsConversationPresented.Should().Be(width >= 1000);
            f.DeleteQuestion.IsEffectivelyVisible.Should().BeTrue();
            f.DeleteQuestion.FindControl<Button>("CancelSessionDelete")!.IsFocused.Should().BeTrue();
            f.Model.SessionDeletePrompt.Should().Be("Delete \"" + f.Done.Metadata.Name.Value + "\"?");
            f.Model.SessionDeleteReviewText.Should().Be("You can't undo this.");
            f.Model.HasSessionDeleteDetails.Should().BeFalse();
            f.Model.Detail.Should().Be(originalDetail, "the other session's inventory must not replace the open chat's details");
            (await f.Native.Interactions.ReadHistoryAsync(f.Done.Authority.SessionId, null, 25, f.Native.Token))
                .Disposed.Should().BeFalse("the icon only opens a review");
            await f.Click("CancelSessionDelete");
            f.Model.HasSessionDeleteReview.Should().BeFalse();
            f.Model.ComposerBody.Should().BeEmpty();
            (await f.Native.Interactions.ReadMetadataAsync(duplicate.Authority.SessionId, f.Native.Token)).Authority.Should().Be(duplicate.Authority);

            await ShowSidebar();
            row = f.Row(f.Done);
            row.Focus(NavigationMethod.Tab).Should().BeTrue();
            await Invoke(Icon("row-restore"));
            await f.Settle();
            var restored = await f.Native.Interactions.ReadMetadataAsync(f.Done.Authority.SessionId, f.Native.Token);
            restored.Authority.IsActive.Should().BeTrue();
            f.Model.SelectedSessionRecord!.Authority.SessionId.Should().Be(duplicate.Authority.SessionId);
            await f.Select(restored);
            f.Model.ComposerBody.Should().Be("target unsent text");
            (await f.Native.Interactions.ReadMetadataAsync(duplicate.Authority.SessionId, f.Native.Token)).Authority.Should().Be(duplicate.Authority);
            await ShowSidebar();
            await f.Select(duplicate);
            f.Model.ComposerBody.Should().BeEmpty();
            await f.Click("ResumeDoneConversation");
            f.Model.ComposerBody.Should().Be("other same-name session text");
            f.Admission.Calls.Should().Be(0);
            f.Logger.StaleChecks.Should().BeEmpty("every row action above reached its intended review or change");

            Button Icon(string name) => row.GetVisualDescendants().OfType<Button>().Single(button => button.Classes.Contains(name));
            async Task ShowSidebar()
            {
                await f.Settle();
                using (f.Window.CaptureRenderedFrame()) { }
                f.Window.UpdateLayout();
                if (!f.View.IsSessionSidebarPresented) { await f.Click("ToggleSessionSidebar"); }
                f.Window.UpdateLayout();
                f.View.IsSessionSidebarPresented.Should().BeTrue("the narrow-layout Sessions control opens the sidebar");
            }
            async Task Invoke(Button button)
            {
                if (keyboard)
                {
                    button.Focus(NavigationMethod.Tab).Should().BeTrue();
                    f.Window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                    f.Window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                }
                else
                {
                    var point = button.TranslatePoint(new Point(11, 11), f.Window)!.Value;
                    f.Window.MouseMove(point);
                    f.Window.MouseDown(point, MouseButton.Left);
                    f.Window.MouseUp(point, MouseButton.Left);
                }
                await f.Settle();
            }
        });

    [Theory]
    [InlineData("row-restore")]
    [InlineData("row-delete")]
    public Task A_late_done_row_icon_gesture_cannot_retarget_after_selection_changes(string icon) =>
        HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            await f.Initialize();
            await f.Select(f.Other);
            var row = f.Row(f.Done);
            row.Focus(NavigationMethod.Tab).Should().BeTrue();
            var button = row.GetVisualDescendants().OfType<Button>().Single(control => control.Classes.Contains(icon));
            button.Focus(NavigationMethod.Tab).Should().BeTrue();
            f.Window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            await f.Select(f.Target);
            f.Window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            await f.Settle();
            f.Model.SelectedSessionRecord!.Authority.SessionId.Should().Be(f.Target.Authority.SessionId);
            f.Model.HasSessionDeleteReview.Should().BeFalse();
            (await f.Native.Interactions.ReadMetadataAsync(f.Target.Authority.SessionId, f.Native.Token)).Authority.Should().Be(f.Target.Authority);
            (await f.Native.Interactions.ReadHistoryAsync(f.Done.Authority.SessionId, null, 25, f.Native.Token)).Disposed.Should().BeFalse();
            (await f.Native.Interactions.ReadMetadataAsync(f.Done.Authority.SessionId, f.Native.Token)).Authority.Should().Be(f.Done.Authority);
            f.Admission.Calls.Should().Be(0);
        });

    [Theory]
    [InlineData(false, "none")]
    [InlineData(true, "none")]
    [InlineData(true, "search")]
    public Task One_click_on_an_unselected_done_row_delete_opens_its_review_after_private_access_reopens(bool reopened, string change) =>
        HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture(reopenedAccess: reopened);
            await f.Initialize();
            f.Native.Access.ControlRevision.Should().Be(reopened ? 2 : 0);
            await f.Select(f.Other);
            f.Model.ContentQuery.Should().BeEmpty();
            f.Model.HasContentSearch.Should().BeFalse();
            var row = f.Row(f.Done);
            f.Window.MouseMove(row.TranslatePoint(new Point(12, 12), f.Window)!.Value);
            using (f.Window.CaptureRenderedFrame()) { }
            var delete = row.GetVisualDescendants().OfType<Button>().Single(button => button.Classes.Contains("row-delete"));
            delete.IsEffectivelyVisible.Should().BeTrue();
            var point = delete.TranslatePoint(new Point(11, 11), f.Window)!.Value;
            f.Window.MouseMove(point);
            f.Window.MouseDown(point, MouseButton.Left);
            switch (change)
            {
                case "search": f.Model.ContentQuery = "conversation"; break;
            }
            f.Window.MouseUp(point, MouseButton.Left);
            await f.Settle();

            if (change is not "none")
            {
                f.Model.HasSessionDeleteReview.Should().BeFalse("a genuine {0} change between press and release must stop the action", change);
            }
            else
            {
                f.Logger.StaleChecks.Select(entry => entry.State.Single(value => string.Equals(value.Key, "StaleCheck", StringComparison.Ordinal)).Value)
                    .Should().BeEmpty("one click must open the exact review, not stop as stale (B selected={0}, review={1}): {2}",
                        f.Model.SelectedSessionRecord == f.Done, f.Model.HasSessionDeleteReview, f.Model.Status);
                f.Model.SelectedSessionRecord.Should().Be(f.Other);
                f.Model.HasRowDeleteReview.Should().BeTrue(f.Model.Status);
                f.Model.SessionDeletePrompt.Should().Be("Delete \"" + f.Done.Metadata!.Name.Value + "\"?");
                f.DeleteQuestion.FindControl<Button>("CancelSessionDelete")!.IsFocused.Should().BeTrue();
                await f.Click("CancelSessionDelete");
                f.Model.HasSessionDeleteReview.Should().BeFalse();
            }
            (await f.Native.Interactions.ReadHistoryAsync(f.Done.Authority.SessionId, null, 25, f.Native.Token)).Disposed.Should().BeFalse();
            (await f.Native.Interactions.ReadMetadataAsync(f.Done.Authority.SessionId, f.Native.Token)).Authority.Should().Be(f.Done.Authority);
            (await f.Native.Interactions.ReadMetadataAsync(f.Other.Authority.SessionId, f.Native.Token)).Authority.Should().Be(f.Other.Authority);
            f.Admission.Calls.Should().Be(0);
        });

    [Theory]
    [InlineData("none")]
    [InlineData("access")]
    [InlineData("search")]
    [InlineData("selection")]
    public Task A_pending_row_navigation_still_stops_for_genuine_changes_when_search_starts_off(string change) =>
        HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture(reopenedAccess: true);
            await f.Initialize();
            await f.Select(f.Other);
            f.Model.HasContentSearch.Should().BeFalse();
            f.Model.ContentQuery.Should().BeEmpty();
            var control = f.Native.Access.ControlRevision;
            control.Should().Be(2);

            // Rename and permission actions still navigate to the exact row.
            var reached = f.Model.CaptureRowNavigation(f.Done);
            await f.Model.SelectAsync(f.Done);
            await f.Settle();
            switch (change)
            {
                case "access": f.Native.Access.SetOpen(false); f.Native.Access.SetOpen(true); Avalonia.Threading.Dispatcher.UIThread.RunJobs(); break;
                case "search": f.Model.ContentQuery = "conversation"; break;
                case "selection": await f.Model.SelectAsync(f.Other); await f.Settle(); break;
            }

            reached().Should().Be(change switch
            {
                // A private-access change no longer closes Sessions, but the guard still stops the pending action.
                "access" => SessionLifecycleStaleCheck.NavigationAccessChanged,
                "search" => SessionLifecycleStaleCheck.NavigationSearchChanged,
                "selection" => SessionLifecycleStaleCheck.NavigationSelectionChanged,
                _ => (SessionLifecycleStaleCheck?)null,
            });
            if (change is "access")
            {
                f.Native.Access.ControlRevision.Should().BeGreaterThan(control);
                f.Model.CanRead.Should().BeTrue("Sessions stays open and readable once access returns");
                f.Model.ContentQuery.Should().BeEmpty();
            }
            f.Model.HasSessionDeleteReview.Should().BeFalse();
            (await f.Native.Interactions.ReadHistoryAsync(f.Done.Authority.SessionId, null, 25, f.Native.Token)).Disposed.Should().BeFalse();
            (await f.Native.Interactions.ReadMetadataAsync(f.Done.Authority.SessionId, f.Native.Token)).Authority.Should().Be(f.Done.Authority);
            f.Admission.Calls.Should().Be(0);
        });

    [Fact]
    public Task Changed_input_between_delete_press_and_release_logs_only_the_failed_check() =>
        HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            await f.Initialize();
            await f.Select(f.Other);
            f.Model.ComposerBody = "private unsent words";
            var row = f.Row(f.Done);
            f.Window.MouseMove(row.TranslatePoint(new Point(12, 12), f.Window)!.Value);
            using (f.Window.CaptureRenderedFrame()) { }
            var delete = row.GetVisualDescendants().OfType<Button>().Single(button => button.Classes.Contains("row-delete"));
            delete.IsEffectivelyVisible.Should().BeTrue();
            var point = delete.TranslatePoint(new Point(11, 11), f.Window)!.Value;
            f.Window.MouseMove(point);
            f.Window.MouseDown(point, MouseButton.Left);
            f.Model.ComposerBody = "private unsent words, edited";
            f.Window.MouseUp(point, MouseButton.Left);
            await f.Settle();

            var logged = f.Logger.StaleChecks.Should().ContainSingle().Subject;
            logged.Level.Should().Be(LogLevel.Information);
            logged.State.Should().Contain(new KeyValuePair<string, object?>("StaleCheck", SessionLifecycleStaleCheck.RowComposerInputChanged));
            logged.Message.Should().Be("Session action stopped because check RowComposerInputChanged no longer matched.");
            var recorded = string.Join('|', logged.State.Select(value => value.Value)) + logged.Message;
            foreach (var secret in new[] { "private unsent", f.Done.Metadata!.Name.Value, f.Other.Metadata!.Name.Value,
                f.Done.Authority.SessionId.Value.ToString("D"), f.Other.Authority.SessionId.Value.ToString("D") })
            { recorded.Should().NotContain(secret); }
            f.Model.Status.Should().Be("The session or action changed. Select the session again before continuing.");
            f.Model.HasSessionDeleteReview.Should().BeFalse();
            f.Model.SelectedSessionRecord.Should().Be(f.Other);
            f.Model.ComposerBody.Should().Be("private unsent words, edited");
            (await f.Native.Interactions.ReadHistoryAsync(f.Done.Authority.SessionId, null, 25, f.Native.Token)).Disposed.Should().BeFalse();
            (await f.Native.Interactions.ReadMetadataAsync(f.Done.Authority.SessionId, f.Native.Token)).Authority.Should().Be(f.Done.Authority);
            f.Admission.Calls.Should().Be(0);
        });
}

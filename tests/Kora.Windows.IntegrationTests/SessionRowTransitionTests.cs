using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Diagnostics;
using Kora.Application.Hosting;
using Kora.Application.UnitTests.Configuration;
using Kora.Controls;
using Kora.Core.Authorization;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Storage;
using Kora.Windows.IntegrationTests.Storage;

using Microsoft.Extensions.Logging.Abstractions;

using SkiaSharp;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class SessionRowTransitionTests
{
    [Theory]
    [InlineData(100)]
    [InlineData(150)]
    [InlineData(200)]
    public Task Rendered_indicators_follow_the_title_line_at_each_text_size(int percent) =>
        HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            var window = f.Window;
            window.RequestedThemeVariant = ThemeVariant.Dark;
            window.FontFamily = new FontFamily("avares://Avalonia.Fonts.Inter/Assets#Inter");
            window.Resources.MergedDictionaries.Add(new ResourceInclude(new Uri("avares://Kora/"))
                { Source = new Uri("avares://Kora/Assets/ThemeResources.axaml") });
            var scale = percent / 100d;
            window.Resources["KoraSize14"] = window.Resources["ControlContentThemeFontSize"] = 14 * scale;
            window.Resources["KoraSize11"] = 11 * scale;
            await f.OpenAsync();
            await f.Model.OpenAsync(f.Store.Target);
            await f.SettleAsync();
            var selected = Row(f.Store.Target);
            var done = Row(f.Store.Done);
            var longTitle = Row(f.Store.Unrelated);
            selected.IsSelected.Should().BeTrue();
            done.IsSelected.Should().BeFalse();
            Title(longTitle).TextLayout.TextLines.Should().ContainSingle().Which.HasCollapsed.Should().BeTrue();

            using var assertions = new AwesomeAssertions.Execution.AssertionScope();
            Measure(selected, "selected");
            Measure(done, "done");
            Measure(longTitle, "truncated");
            var titleBounds = Title(longTitle).Bounds;
            window.MouseMove(longTitle.TranslatePoint(new Point(12, 12), window)!.Value);
            await f.SettleAsync();
            Title(longTitle).Bounds.Should().Be(titleBounds);
            CheckAction("row-restore");
            CheckAction("row-delete");
            selected.Tag = new SessionRowState(SessionRowKind.Unseen, string.Empty, true, "Unseen output");
            Measure(selected, "unseen");
            foreach (var kind in new[] { SessionRowKind.Failure, SessionRowKind.Working })
            {
                selected.Tag = new SessionRowState(kind, "A longer status that wraps onto another line", false, "Status");
                Measure(selected, kind.ToString());
                selected.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Classes.Contains("session-reason"))
                    .TextLayout.TextLines.Count.Should().BeGreaterThan(1);
            }

            ListBoxItem Row(SessionWorkspaceEntry entry) => (ListBoxItem)f.View.SessionListFor(entry).ContainerFromItem(entry)!;
            static TextBlock Title(ListBoxItem row) => row.GetVisualDescendants().OfType<TextBlock>()
                .Single(text => text.Classes.Contains("session-title"));

            void CheckAction(string icon)
            {
                var action = longTitle.GetVisualDescendants().OfType<Button>().Single(button => button.Classes.Contains(icon));
                action.IsEffectivelyVisible.Should().BeTrue();
                action.Bounds.Size.Should().Be(new Size(22, 22));
                action.TranslatePoint(new Point(11, 11), longTitle)!.Value.Y
                    .Should().BeApproximately(longTitle.Bounds.Height / 2, 0.5);
            }

            void Measure(ListBoxItem row, string state)
            {
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                using var frame = window.CaptureRenderedFrame();
                using var stream = new MemoryStream();
                frame!.Save(stream, PngBitmapEncoderOptions.Default);
                stream.Position = 0;
                using var pixels = SKBitmap.Decode(stream);
                var title = Title(row);
                title.FontSize.Should().Be(14 * scale);
                var marker = row.GetVisualDescendants().OfType<Panel>().Single(panel => panel.Classes.Contains("session-indicator"));
                var titleY = InkCenter(title);
                var markerY = InkCenter(marker);
                var rowY = row.TranslatePoint(new Point(0, row.Bounds.Height / 2), window)!.Value.Y;
                TestContext.Current.TestOutputHelper!.WriteLine($"{percent}% {state}: title={titleY}, marker={markerY}, row={rowY}, delta={markerY - titleY}");
                markerY.Should().BeApproximately(titleY, 1, "{0} should align with the painted title", state);
                if (row.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Classes.Contains("session-reason")).IsVisible) { return; }
                markerY.Should().BeApproximately(rowY, 0.5, "{0} should be centered in a single-line row", state);
                titleY.Should().BeApproximately(rowY, 1, "the {0} title should be centered in its row", state);

                double InkCenter(Control control)
                {
                    var origin = control.TranslatePoint(default, window)!.Value;
                    var bounds = PixelRect.FromRect(new Rect(origin, control.Bounds.Size), window.RenderScaling);
                    var painted = Enumerable.Range(bounds.Y, bounds.Height).Where(y =>
                        Enumerable.Range(bounds.X, bounds.Width).Any(x => pixels.GetPixel(x, y).Green >= 75)).ToArray();
                    painted.Should().NotBeEmpty("{0} must render in the dark theme", state);
                    return (painted.First() + painted.Last() + 1) / (2 * window.RenderScaling);
                }
            }
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Selected_row_context_menu_delete_keeps_survivors_until_the_next_chat_is_open(bool cleanupFails) =>
        HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            await f.OpenAsync();
            f.View.KeepChatSelected();
            var list = f.View.SessionListFor(f.Store.Open);
            var selectedRow = (ListBoxItem)list.ContainerFromItem(f.Store.Open)!;
            var survivor = list.ContainerFromItem(f.Store.Target)!;
            var create = f.View.FindControl<Button>("NewConversation")!;
            var cancel = f.Question.FindControl<Button>("CancelSessionDelete")!;
            var reset = false;
            var warned = false;
            var focusedCreate = false;
            create.GotFocus += (_, _) => focusedCreate = true;
            f.Model.PropertyChanged += (_, _) =>
            {
                reset |= f.Model.Sessions.Count == 0;
                warned |= f.Model.ProjectSessionRow(f.Store.Target).Kind == SessionRowKind.Failure;
            };

            f.Store.PreviewGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
            f.ChooseRowDelete(selectedRow);
            f.View.Operation.IsCompleted.Should().BeFalse();
            var enabledDuringPreview = list.IsEffectivelyEnabled;
            f.Store.PreviewGate.SetResult();
            await f.View.Operation;
            await f.SettleAsync();
            f.Question.IsEffectivelyVisible.Should().BeTrue(f.Model.Status);
            f.Model.SessionDeletePrompt.Should().Be("Delete \"Open\"?");
            f.View.FindControl<SessionDeleteQuestion>("DeleteQuestion")!.IsEffectivelyVisible.Should().BeFalse();
            cancel.IsFocused.Should().BeTrue();
            f.Key(Key.Escape, PhysicalKey.Escape);
            selectedRow.IsFocused.Should().BeTrue();
            f.Store.LastMutation.Should().BeNull();
            f.Model.ComposerBody.Should().Be("still writing");

            f.ChooseRowDelete(selectedRow);
            await f.View.Operation;
            await f.SettleAsync();
            cancel.IsFocused.Should().BeTrue();
            var confirm = f.Question.FindControl<Button>("ConfirmSessionDelete")!;
            Fixture.Click(confirm);
            var deletion = f.View.Operation;
            var progress = f.View.FindControl<TextBlock>("RowDeleteProgress")!;
            progress.IsEffectivelyVisible.Should().BeTrue();
            progress.Text.Should().Be("Deleting session…");
            f.Store.LastMutation.Should().Be(f.Store.Open.Authority.SessionId);
            f.Store.ReloadGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
            f.FailCleanup = cleanupFails;
            f.Store.Commit.SetResult(true);
            await f.Store.ReloadStarted.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            f.Model.Sessions.Should().NotContain(f.Store.Open);
            f.Model.ComposerBody.Should().BeEmpty();
            f.Model.SessionDeletePrompt.Should().BeEmpty();
            progress.IsEffectivelyVisible.Should().BeTrue();
            progress.Text.Should().Be("Updating the session list…");
            var completedBeforeReload = deletion.IsCompleted;
            var enabledDuringReload = list.IsEffectivelyEnabled;
            f.Store.ReloadGate.SetResult();
            await deletion;
            await f.SettleAsync();
            await f.View.AutomaticSelection;
            enabledDuringPreview.Should().BeTrue("preparing the selected row's review must not dim the groups");
            enabledDuringReload.Should().BeTrue();
            completedBeforeReload.Should().BeFalse("the gesture owns the handover to the next conversation");
            focusedCreate.Should().BeFalse("the fallback button is not the next conversation");
            reset.Should().BeFalse("the target's retirement does not invalidate the surviving rows");
            warned.Should().BeFalse();
            list.ContainerFromItem(f.Store.Target).Should().BeSameAs(survivor);
            f.Model.SelectedSessionRecord.Should().Be(f.Store.Target);
            list.SelectedItem.Should().Be(f.Store.Target);
            progress.IsEffectivelyVisible.Should().BeFalse();
            survivor.IsFocused.Should().BeTrue();
            f.Store.ConversationReads.Should().Equal(f.Store.Open.Authority.SessionId, f.Store.Target.Authority.SessionId);
            f.Store.CreatedChats.Should().BeEmpty();
            f.Store.ActiveChecks.Should().BeLessThanOrEqualTo(1);
            f.Store.CreationAttempts.Should().Be(0, "an Active survivor means no creation task is recorded");
            f.Store.Tasks.Should().OnlyContain(task => task.Request.SessionId == f.Store.Open.Authority.SessionId);
            if (cleanupFails) { f.Model.Status.Should().Contain("Couldn't confirm whether the session was deleted"); }
            else { f.Model.Status.Should().BeEmpty(); }
        });

    [Fact]
    public Task Consecutive_last_chat_context_menu_deletes_replace_even_unviewed_chats_without_a_workbench_binding() =>
        HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            f.Store.RemoveInitialSurvivor();
            await f.OpenAsync(selectConversation: false);
            f.Model.SelectedSessionRecord.Should().BeNull();
            f.Store.Commit.SetResult(true);
            var target = f.Store.Open;

            for (var count = 1; count <= 2; count++)
            {
                var row = (ListBoxItem)f.View.SessionListFor(target).ContainerFromItem(target)!;
                f.ChooseRowDelete(row);
                await f.View.Operation;
                await f.SettleAsync();
                f.Question.IsEffectivelyVisible.Should().BeTrue(f.Model.Status);
                Fixture.Click(f.Question.FindControl<Button>("ConfirmSessionDelete")!);
                await f.View.Operation;
                await f.SettleAsync();

                f.Store.LastMutation.Should().Be(target.Authority.SessionId);
                f.Store.CreatedChats.Should().HaveCount(count);
                f.Model.Sessions.Should().NotContain(target);
                f.Model.Sessions.Where(entry => entry.Authority.IsActive).Should().ContainSingle()
                    .Which.Should().Be(f.Store.CreatedChats[^1]);
                target = f.Store.CreatedChats[^1];
                f.Model.SelectedSessionRecord.Should().Be(target, f.Model.Status);
                f.View.SessionListFor(target).SelectedItem.Should().Be(target);
                f.Model.ConversationMessages.Should().BeEmpty();
                f.Model.ComposerBody.Should().BeEmpty();
                f.Model.CanCompose.Should().BeTrue(f.Model.ConversationStatus);
                f.Model.Sessions.Should().Contain([f.Store.Done, f.Store.Unrelated]);
            }
            f.Store.ConversationReads.Should().BeEmpty("the initial chat was not opened and replacements use their blank receipts");
            f.Store.ActiveChecks.Should().Be(2);
            f.Store.CreationAttempts.Should().Be(2);
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Unselected_row_delete_creates_only_after_an_authoritative_check_finds_no_active_chat(bool checkFails) =>
        HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            if (checkFails)
            {
                f.Store.RemoveInitialSurvivor();
                f.Store.ActiveCheckFailure = new IOException("Deterministic Active check failure.");
            }
            await f.OpenAsync(selectConversation: false);
            f.Store.Commit.SetResult(true);
            var target = checkFails ? f.Store.Open : f.Store.Target;

            f.ChooseRowDelete((ListBoxItem)f.View.SessionListFor(target).ContainerFromItem(target)!);
            await f.View.Operation;
            await f.SettleAsync();
            Fixture.Click(f.Question.FindControl<Button>("ConfirmSessionDelete")!);
            await f.View.Operation;
            await f.SettleAsync();

            f.Store.LastMutation.Should().Be(target.Authority.SessionId);
            f.Model.Sessions.Should().NotContain(target);
            f.Store.ActiveChecks.Should().Be(1);
            f.Store.CreationAttempts.Should().Be(0);
            f.Store.CreatedChats.Should().BeEmpty();
            f.Store.Tasks.Should().OnlyContain(task => task.Request.SessionId == target.Authority.SessionId);
            f.Model.SelectedSessionRecord.Should().BeNull();
            if (checkFails)
            {
                f.Model.Status.Should().Be("The session was deleted, but Kora couldn't check for other active sessions, so it didn't start a new one. Check the session list, then choose New session if there isn't one.");
            }
            else
            {
                f.Model.Status.Should().BeEmpty();
                f.Model.Sessions.Should().Contain(f.Store.Open);
            }
        });

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public Task Other_row_commit_keeps_the_open_chat_and_the_realized_sidebar(bool delete, bool fails) =>
        HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            await f.OpenAsync();
            var open = f.Model.SelectedSessionRecord!;
            var editor = f.View.FindControl<TextBox>("SessionComposer")!;
            editor.Focus().Should().BeTrue("the editor is enabled={0}, visible={1}, status={2}",
                editor.IsEffectivelyEnabled, editor.IsEffectivelyVisible, f.Model.ConversationStatus);
            var active = f.View.FindControl<ListBox>("ActiveSessionList")!;
            var done = f.View.FindControl<ListBox>("DoneSessionList")!;
            var openRow = active.ContainerFromItem(open)!;
            var otherDone = done.ContainerFromItem(f.Store.Unrelated)!;
            var lostSelection = false;
            var showedWarning = false;
            var reset = false;
            f.Model.PropertyChanged += (_, _) =>
            {
                lostSelection |= !ReferenceEquals(f.Model.SelectedSessionRecord, open);
                showedWarning |= f.Model.ProjectSessionRow(open).Kind == SessionRowKind.Failure;
                reset |= f.Model.Sessions.Count == 0;
            };
            var target = delete ? f.Store.Done : f.Store.Target;
            f.ClickIcon(target, delete ? "row-delete" : "row-done");
            if (delete)
            {
                await f.View.Operation;
                Dispatcher.UIThread.RunJobs();
                f.Question.IsEffectivelyVisible.Should().BeTrue(f.Model.Status);
                f.Model.SessionDeletePrompt.Should().Be("Delete \"Archived\"?");
                f.Confirm();
                f.Model.Status.Should().Be("Deleting session…");
                f.Model.CanConfirmDisposition.Should().BeFalse();
            }
            var operation = f.View.Operation;
            operation.IsCompleted.Should().BeFalse(f.Model.Status);
            f.Store.LastMutation.Should().Be(target.Authority.SessionId);
            f.Model.CanControlSessionRows.Should().BeFalse();
            f.Model.CanRead.Should().BeFalse();
            active.IsEffectivelyEnabled.Should().BeTrue("the Active group must not dim while waiting");
            done.IsEffectivelyEnabled.Should().BeTrue("the Done group must not dim while waiting");
            active.IsHitTestVisible.Should().BeFalse();
            editor.IsEffectivelyEnabled.Should().BeTrue("the open editor must not be disabled by another row's operation");
            editor.IsReadOnly.Should().BeTrue();
            if (!delete) { editor.IsFocused.Should().BeTrue(); }
            AssertUnchanged();
            f.Store.Commit.SetResult(!fails);
            await operation;
            await f.SettleAsync();
            AssertUnchanged();
            f.Model.CanControlSessionRows.Should().BeTrue();
            f.Model.CanCompose.Should().BeTrue();
            editor.IsReadOnly.Should().BeFalse();
            if (fails)
            {
                f.Model.Status.Should().Contain(delete ? "deleted" : "marked done");
                f.Model.Sessions.Should().Contain(target);
                f.Revoked.Should().BeNull();
            }
            else
            {
                f.Model.Status.Should().BeEmpty();
                f.WasWorkerNotification.Should().BeTrue();
                f.Revoked.Should().Be(target.Authority.SessionId);
                f.Model.Sessions.Should().NotContain(target);
                if (delete) { done.ItemCount.Should().Be(1); }
                else
                {
                    done.Items.Cast<SessionWorkspaceEntry>().Should().ContainSingle(row =>
                        row.Authority.SessionId == target.Authority.SessionId && row.Authority.Generation.Value == 2);
                    editor.IsFocused.Should().BeTrue();
                }
            }

            void AssertUnchanged()
            {
                lostSelection.Should().BeFalse();
                showedWarning.Should().BeFalse();
                reset.Should().BeFalse();
                active.SelectedItem.Should().Be(open);
                active.ContainerFromItem(open).Should().BeSameAs(openRow);
                done.ContainerFromItem(f.Store.Unrelated).Should().BeSameAs(otherDone);
                editor.Text.Should().Be("still writing");
                f.Store.ConversationReads.Should().Equal(open.Authority.SessionId);
            }
        });

    [Fact]
    public Task Closing_the_private_view_during_a_row_delete_blocks_late_publication() =>
        HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            await f.OpenAsync();
            f.ClickIcon(f.Store.Done, "row-delete");
            await f.View.Operation;
            f.Model.HasRowDeleteReview.Should().BeTrue();
            f.Confirm();
            f.Store.LastMutation.Should().Be(f.Store.Done.Authority.SessionId);
            f.Model.Close();
            f.Store.Commit.SetResult(true);
            await f.View.Operation;
            f.Revoked.Should().BeNull();
            f.Model.Sessions.Should().BeEmpty();
            f.Model.ComposerBody.Should().BeEmpty();
            f.Model.SessionDeletePrompt.Should().BeEmpty();
            f.Model.CanRead.Should().BeFalse();
            f.Model.Status.Should().Contain("Sessions closed");
        });

    [Fact]
    public Task Narrow_overlay_keeps_focus_on_the_question_and_discards_stale_confirmation() =>
        HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            await f.OpenAsync();
            f.Window.Width = 490;
            f.Window.UpdateLayout();
            f.View.FindControl<Button>("ToggleSessionSidebar")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            f.Window.UpdateLayout();
            var row = f.View.SessionListFor(f.Store.Done).ContainerFromItem(f.Store.Done)!;
            f.ClickIcon(f.Store.Done, "row-delete");
            await f.View.Operation;
            Dispatcher.UIThread.RunJobs();
            f.Window.UpdateLayout();
            using var frame = f.Window.CaptureRenderedFrame();
            f.Question.IsEffectivelyVisible.Should().BeTrue(f.Model.Status);
            f.Question.Bounds.Width.Should().BeInRange(1, 420);
            f.View.IsSessionSidebarPresented.Should().BeTrue();
            f.View.IsConversationPresented.Should().BeFalse();
            var cancel = f.Question.FindControl<Button>("CancelSessionDelete")!;
            cancel.IsFocused.Should().BeTrue();
            f.Key(Key.Tab, PhysicalKey.Tab);
            f.Question.FindControl<Button>("ConfirmSessionDelete")!.IsFocused.Should().BeTrue();
            f.Key(Key.Tab, PhysicalKey.Tab);
            cancel.IsFocused.Should().BeTrue();
            f.Key(Key.Escape, PhysicalKey.Escape);
            f.Question.IsEffectivelyVisible.Should().BeFalse();
            row.IsFocused.Should().BeTrue();
            f.ClickIcon(f.Store.Done, "row-delete");
            await f.View.Operation;
            f.Model.HasRowDeleteReview.Should().BeTrue();
            f.Model.ComposerBody = "new input";
            f.Confirm();
            f.Store.LastMutation.Should().BeNull();
            f.Model.SelectedSessionRecord.Should().Be(f.Store.Open);
            f.Model.ComposerBody.Should().Be("new input");
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Open_session_delete_shows_progress_until_commit_and_reports_an_actual_reload_failure(bool failRead) =>
        HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            await f.OpenAsync();
            await f.Model.ReviewNativeDeleteAsync(static () => true);
            f.Model.HasInlineDeleteReview.Should().BeTrue(f.Model.Status);
            var operation = f.Model.ConfirmDispositionAsync();
            operation.IsCompleted.Should().BeFalse();
            f.Model.Status.Should().Be("Deleting session…");
            f.Model.CanConfirmDisposition.Should().BeFalse();
            f.Model.CanControlSessionRows.Should().BeFalse();
            f.Store.FailRead = failRead;
            f.Store.Commit.SetResult(true);
            await operation;
            await f.SettleAsync();
            f.Model.SelectedSessionRecord.Should().BeNull();
            f.Model.ComposerBody.Should().BeEmpty();
            f.Model.Sessions.Should().NotContain(f.Store.Open);
            if (failRead)
            {
                f.Model.Status.Should().Contain("Sessions could not be read").And.Contain("Refresh the session list");
                f.Store.FailRead = false;
                await f.Model.RefreshAsync();
            }
            f.Model.Status.Should().BeEmpty();
            f.Model.Sessions.Should().HaveCount(3);
        });

    private sealed class Fixture : IAsyncDisposable
    {
        private readonly System.Diagnostics.ActivityListener listener = WindowsDailyEvidenceReaderTests.Listen();
        private readonly PresenceControl presence = new();
        private readonly SessionConversationService conversation;
        internal RowStore Store { get; } = new();
        internal SessionsViewModel Model { get; }
        internal SessionInteractionView View { get; } = new();
        internal Window Window { get; } = new() { Width = 1200, Height = 760 };
        internal SessionDeleteQuestion Question => View.FindControl<SessionDeleteQuestion>("RowDeleteQuestion")!;
        internal bool WasWorkerNotification { get; private set; }
        internal bool FailCleanup { get; set; }
        internal HostId<SessionIdentity>? Revoked { get; private set; }

        internal Fixture()
        {
            var access = new WindowsSqliteSessionWorkspaceTests.Access();
            var service = new SessionWorkspaceService(Store, new(Store), access, NullLogger<SessionWorkspaceService>.Instance);
            conversation = new(Store, Store, service, access, new UnavailableModelAdmission(), TimeProvider.System,
                NullLogger<SessionConversationService>.Instance);
            Model = new(service, new(Store, access, TimeProvider.System, NullLogger<DurableEvidenceQuery>.Instance),
                access, NullLogger<SessionsViewModel>.Instance, conversation: conversation);
            service.CaptureLifecycleInput = Model.CaptureLifecycleInput;
            service.LifecyclePresentationChanged += (id, next) => Dispatcher.UIThread.Invoke(() => Model.RevokeSessionPresentation(id, next));
            service.SessionRetired += id => Dispatcher.UIThread.Invoke(() => Model.RevokeSessionPresentation(id));
            service.SessionLifecycleChanged += ObserveThread;
            service.SessionRetired += ObserveThread;
            var revoke = App.SessionRevocation(id =>
            {
                // MainWindow sets this Avalonia property synchronously when the presentation is revoked.
                presence.IsPresentationEligible = true;
                Revoked = id;
            });
            service.SessionLifecycleChanged += revoke;
            service.SessionRetired += revoke;
            service.SessionRetired += _ =>
            {
                if (FailCleanup) { throw new IOException("Notification failed after the deletion committed."); }
            };
            void ObserveThread(HostId<SessionIdentity> _) => WasWorkerNotification = !Dispatcher.UIThread.CheckAccess();
        }

        internal async Task OpenAsync(bool selectConversation = true)
        {
            View.DataContext = Model;
            Window.Content = View;
            Window.Show();
            Window.Activate();
            await SettleAsync();
            await Model.RefreshAsync();
            if (!selectConversation) { await SettleAsync(); return; }
            Model.Sessions.Should().HaveCount(4, Model.Status);
            await Model.OpenAsync(Store.Open);
            Model.SelectedSessionRecord.Should().Be(Store.Open, Model.Status);
            Model.CanCompose.Should().BeTrue("session status: {0}; conversation: {1}", Model.Status, Model.ConversationStatus);
            Model.ComposerBody = "still writing";
            await SettleAsync();
        }

        internal async Task SettleAsync()
        {
            Dispatcher.UIThread.RunJobs();
            await Model.ListReloadOperation;
            Window.UpdateLayout();
            using var frame = Window.CaptureRenderedFrame();
        }

        internal void ClickIcon(SessionWorkspaceEntry entry, string name)
        {
            var list = View.SessionListFor(entry);
            list.IsEffectivelyVisible.Should().BeTrue(Model.Status);
            var row = list.ContainerFromIndex(list.Items.IndexOf(entry))!;
            row.IsEffectivelyVisible.Should().BeTrue();
            Window.MouseMove(row.TranslatePoint(new Point(12, 12), Window)!.Value);
            using var frame = Window.CaptureRenderedFrame();
            var button = row.GetVisualDescendants().OfType<Button>().Single(item => item.Classes.Contains(name));
            button.IsEffectivelyVisible.Should().BeTrue();
            Click(button);
        }

        internal void ChooseRowDelete(ListBoxItem row)
        {
            var point = row.TranslatePoint(new Point(50, 12), Window)!.Value;
            Window.MouseMove(point);
            Window.MouseDown(point, MouseButton.Right);
            Window.MouseUp(point, MouseButton.Right);
            Dispatcher.UIThread.RunJobs();
            row.ContextMenu!.IsOpen.Should().BeTrue();
            Click(row.ContextMenu.Items.OfType<MenuItem>().Single(item => item.Header is "Delete session..."));
        }

        internal static void Click(Control control)
        {
            var host = TopLevel.GetTopLevel(control)!;
            host.UpdateLayout();
            var point = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), host)!.Value;
            host.MouseMove(point);
            host.MouseDown(point, MouseButton.Left);
            host.MouseUp(point, MouseButton.Left);
        }

        internal void Confirm() => Question.FindControl<Button>("ConfirmSessionDelete")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        internal void Key(Key key, PhysicalKey physical)
        {
            Window.KeyPress(key, RawInputModifiers.None, physical, null);
            Window.KeyRelease(key, RawInputModifiers.None, physical, null);
            Dispatcher.UIThread.RunJobs();
        }

        public async ValueTask DisposeAsync()
        {
            Store.PreviewGate?.TrySetResult();
            Store.ReloadGate?.TrySetResult();
            Store.Commit.TrySetResult(false);
            await View.Operation;
            Model.Close();
            Window.Close();
            presence.Dispose();
            await conversation.DisposeAsync();
            listener.Dispose();
        }
    }

    private sealed class RowStore : AudioControlTestStore, ISessionWorkspaceStore, ISessionWorkStore,
        ISessionRetentionControlStore, ISessionConversationStore, IEvidenceReader
    {
        internal SessionWorkspaceEntry Open { get; } = Entry("Open", true);
        internal SessionWorkspaceEntry Target { get; } = Entry("New session", true);
        internal SessionWorkspaceEntry Done { get; } = Entry("Archived", false);
        internal SessionWorkspaceEntry Unrelated { get; } = Entry("What is the time in a different timezone?", false);
        internal List<HostId<SessionIdentity>> ConversationReads { get; } = [];
        internal List<SessionWorkspaceEntry> CreatedChats { get; } = [];
        internal TaskCompletionSource<bool> Commit { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource? PreviewGate { get; set; }
        internal TaskCompletionSource? ReloadGate { get; set; }
        internal TaskCompletionSource ReloadStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal HostId<SessionIdentity>? LastMutation { get; private set; }
        internal bool FailRead { get; set; }
        private readonly List<SessionWorkspaceEntry> rows;
        internal RowStore() => rows = [Target, Open, Done, Unrelated];
        internal void RemoveInitialSurvivor() => rows.Remove(Target);
        private static SessionWorkspaceEntry Entry(string name, bool active)
        {
            var id = new HostId<SessionIdentity>(Guid.NewGuid());
            return new(new(id, new(1), active), new(id, new(1), new(name)));
        }

        private SessionWorkspaceEntry Find(HostId<SessionIdentity> id) => rows.Single(row => row.Authority.SessionId == id);
        internal int CreationAttempts { get; private set; }
        internal int ActiveChecks { get; private set; }
        internal Exception? ActiveCheckFailure { get; set; }
        public ValueTask<bool> HasListedActiveConversationAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ActiveChecks++;
            if (ActiveCheckFailure is { } failure) { throw failure; }
            return ValueTask.FromResult(rows.Any(row => row.Authority.IsActive));
        }
        public ValueTask<NewChatReceipt?> CreateAutomaticSessionIfNoActiveAsync(HostRequest request, Func<bool> canControl,
            CancellationToken cancellationToken)
        {
            CreationAttempts++;
            cancellationToken.ThrowIfCancellationRequested();
            if (!canControl()) { throw new InvalidOperationException("Chat creation is not admitted."); }
            if (rows.Any(row => row.Authority.IsActive)) { return ValueTask.FromResult<NewChatReceipt?>(null); }
            var id = request.SessionId;
            var authority = new WorkSessionAuthorization(id, new(1), true);
            var created = new SessionWorkspaceEntry(authority, new(id, new(1), new(SessionName.Default))
                { NameSource = SessionNameSource.AutomaticPlaceholder });
            rows.Add(created);
            CreatedChats.Add(created);
            return ValueTask.FromResult<NewChatReceipt?>(new(created, new(authority, 0, 0, [], null),
                SessionPermissionPolicy.Default(authority)));
        }
        public override ValueTask<SessionWorkspaceEntry> ReadMetadataAsync(HostId<SessionIdentity> session, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Find(session));
        public override async ValueTask<SessionPage<SessionWorkspaceEntry>> ReadMetadataPageAsync(Guid? after, int limit, CancellationToken cancellationToken)
        {
            if (ReloadGate is { } gate)
            {
                ReloadStarted.TrySetResult();
                await gate.Task.WaitAsync(cancellationToken);
            }
            if (FailRead) { throw new IOException("List unavailable"); }
            return new([.. rows.Select(row => row with { })], null);
        }
        public ValueTask<SessionWorkSnapshot> ReadWorkAsync(HostId<SessionIdentity> session, long admissionRevision,
            SessionQueueLimits limits, CancellationToken token) => ValueTask.FromResult(new SessionWorkSnapshot(Find(session), admissionRevision,
                DateTimeOffset.UnixEpoch, new(session, Find(session).Authority.Generation, 1, []), 0, 1, 1, [], 0, [], 0, [], 0));
        ValueTask<SessionPage<HostQuestionRecord>> ISessionWorkspaceStore.ReadQuestionPageAsync(HostId<SessionIdentity> session,
            Guid? after, int limit, CancellationToken cancellationToken) => ValueTask.FromResult(new SessionPage<HostQuestionRecord>([], null));
        ValueTask<SessionPage<HostTaskRecord>> ISessionWorkspaceStore.ReadTaskPageAsync(HostId<SessionIdentity> session,
            Guid? after, int limit, CancellationToken cancellationToken) => ValueTask.FromResult(new SessionPage<HostTaskRecord>([], null));
        public ValueTask<SessionRetentionObservation> ReadRetentionObservationAsync(HostId<SessionIdentity> session, CancellationToken token) =>
            ValueTask.FromResult(new SessionRetentionObservation(new(session, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddDays(1),
                DateTimeOffset.UnixEpoch.AddDays(30), false, false), Find(session).Authority.Generation, 0, false));
        public ValueTask<ConversationPage> ReadConversationPageAsync(HostId<SessionIdentity> session, ConversationCursor? cursor,
            int limit, CancellationToken token)
        {
            ConversationReads.Add(session);
            return ValueTask.FromResult(new ConversationPage(Find(session).Authority, 0, 0, [], null));
        }
        public ValueTask<ConversationDraftSnapshot> ReadConversationDraftAsync(HostId<SessionIdentity> session, CancellationToken token) =>
            ValueTask.FromResult(new ConversationDraftSnapshot(Find(session).Authority, new(session, 0, null)));
        async ValueTask<SessionDispositionPreview> ISessionWorkspaceStore.PreviewDispositionAsync(HostId<SessionIdentity> session,
            HostRevision expectedGeneration, long expectedMetadataRevision, CancellationToken cancellationToken)
        {
            if (PreviewGate is { } gate) { await gate.Task.WaitAsync(cancellationToken); }
            return new(Guid.NewGuid(), Find(session), "snapshot", 0, 0, 0, 0);
        }
        async ValueTask<SessionDispositionReceipt> ISessionWorkspaceStore.DisposeSessionAsync(HostRequest request,
            SessionDispositionPreview preview, Func<bool> canControl, CancellationToken cancellationToken)
        {
            await WaitForCommitAsync(request, canControl, cancellationToken).ConfigureAwait(false);
            rows.Remove(preview.Session);
            return new(request.SessionId, new(2), preview);
        }
        async ValueTask<WorkSessionAuthorization> ISessionWorkspaceStore.ChangeIdleLifecycleAsync(HostRequest request,
            HostRevision expectedGeneration, bool active, Func<bool> canControl, CancellationToken cancellationToken)
        {
            await WaitForCommitAsync(request, canControl, cancellationToken).ConfigureAwait(false);
            var row = Find(request.SessionId);
            var next = new WorkSessionAuthorization(request.SessionId, new(expectedGeneration.Value + 1), active);
            rows[rows.IndexOf(row)] = row with { Authority = next };
            return next;
        }
        private async Task WaitForCommitAsync(HostRequest request, Func<bool> admitted, CancellationToken token)
        {
            LastMutation = request.SessionId;
            if (!await Commit.Task.WaitAsync(token).ConfigureAwait(false) || !admitted()) { throw new InvalidOperationException(); }
        }
        public ValueTask<long> ValidatePassiveInspectionAsync(CancellationToken token) => throw new NotSupportedException();
        public ValueTask<SessionRetentionObservation> SetRetentionHoldAsync(HostRequest request, SessionRetentionObservation expected,
            bool perpetual, Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<EvidenceReadBatch> ReadAsync(EvidenceQuery query, EvidenceReadCheckpoint? checkpoint,
            HostRequest request, DateTimeOffset now, CancellationToken cancellationToken) => throw new NotSupportedException();
        public ValueTask<HostTaskRecord> RecordConversationCredentialRejectionAsync(HostRequest request, HostRevision generation,
            Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<ConversationDraftSnapshot> CommitConversationDraftAsync(HostRequest control,
            ConversationDraftSnapshot expected, string? body, Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<ConversationSubmissionReceipt> RetainConversationMessageAsync(HostRequest request, HostRevision generation,
            long expectedMetadataRevision, string body, Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<ConversationSubmissionReceipt> CompleteConversationSubmissionAsync(HostRequest request, ModelTurnOutcome outcome,
            ModelTurnReason reason, Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<ConversationMessage> ReadConversationMessageAsync(HostId<SessionIdentity> session,
            HostId<RequestIdentity> request, CancellationToken token) => throw new NotSupportedException();
    }
}

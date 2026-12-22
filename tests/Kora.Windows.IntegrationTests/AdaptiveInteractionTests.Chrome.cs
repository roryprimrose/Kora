using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Core.Configuration;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class AdaptiveInteractionTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Compact_expand_button_opens_same_workbench_without_selecting_or_submitting(bool selected, bool keyboard)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            var windows = new List<Window>();
            using var opened = Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) => windows.Add(window));
            if (selected)
            {
                await f.Run("show sessions");
                await f.Run("select the first session");
                f.Model.ComposerBody = "Unsent selected-conversation input";
                f.Window!.FindControl<Button>("CollapseWorkbench")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            else { await f.Sessions.ShowInteractionAsync(false, static () => true); }
            var window = f.Window!;
            // The compact window opens the most recent chat when nothing is selected; join that before the gesture.
            await window.SessionView.Operation;
            var originalSelection = f.Model.SelectedSessionRecord;
            f.Native.Main.CommandText = "Unsent global input";
            var expand = window.FindControl<Button>("ExpandSessions")!;
            window.IsExpanded.Should().BeFalse();
            expand.IsEffectivelyVisible.Should().BeTrue();
            expand.Content.Should().BeOfType<Avalonia.Controls.Shapes.Path>();
            ToolTip.GetTip(expand).Should().Be("Open the workbench");
            AutomationProperties.GetName(expand).Should().Be("Open the workbench");
            expand.BringIntoView();
            window.UpdateLayout();
            CompactResponseWorkingAreaTests.AssertCompactFrameContainsControls(window);
            expand.Focus().Should().BeTrue();
            if (keyboard)
            {
                window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            }
            else { expand.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
            await f.Sessions.InteractionOperation;
            f.Window.Should().BeSameAs(window);
            window.IsExpanded.Should().BeTrue();
            window.CanResize.Should().BeTrue();
            expand.IsEffectivelyVisible.Should().BeFalse();
            window.FindControl<Button>("CollapseWorkbench")!.IsEffectivelyVisible.Should().BeTrue();
            f.Model.SelectedSessionRecord.Should().Be(originalSelection);
            f.Model.ComposerBody.Should().Be(selected ? "Unsent selected-conversation input" : string.Empty);
            f.Native.Main.CommandText.Should().Be("Unsent global input");
            f.Model.ConversationMessages.Should().BeEmpty();
            f.Admission.Calls.Should().Be(0);
            windows.Distinct().Should().Equal(window);
        });
    }

    [Fact]
    public async Task Compact_caption_and_resizing_preserve_normal_bounds_across_minimize_mode_switch_and_reopen()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            // The unanswered first-launch greeting supplies real, usable actions inside the compact frame.
            await f.Initialize(firstLaunch: true);
            f.Native.Main.CommandText = "Unsent resized input";
            var saved = new MemoryPlacement();
            var area = new PixelRect(0, 0, 1920, 1080);
            var window = new ResponseWindow(f.Native.Main, null, null, _ => (area, 1), saved);
            try
            {
                window.ShowResponse();
                await window.PlacementOperation;
                HeadlessSession.SetActivation(window, true);
                window.UpdateLayout();
                window.FindControl<Border>("KoraStatusLine")!.GetVisualDescendants().OfType<HyperlinkButton>()
                    .Where(link => link.IsEffectivelyVisible && link.IsEffectivelyEnabled).Select(AutomationProperties.GetName)
                    .Should().Equal("Continue without voice", "Review listening permission");
                window.CanResize.Should().BeTrue();
                window.ShowInTaskbar.Should().BeTrue();
                window.CanMinimize.Should().BeTrue();
                window.CanMaximize.Should().BeFalse();
                window.WindowDecorations.Should().Be(WindowDecorations.BorderOnly);
                window.ExtendClientAreaToDecorationsHint.Should().BeTrue();
                var caption = window.FindControl<Border>("WorkbenchCaption")!;
                caption.IsEffectivelyVisible.Should().BeTrue();
                WindowDecorationProperties.GetElementRole(caption).Should().Be(WindowDecorationsElementRole.TitleBar);
                var expand = window.FindControl<Button>("ExpandSessions")!;
                var minimize = window.FindControl<Button>("MinimizeWorkbench")!;
                var maximize = window.FindControl<Button>("MaximizeWorkbench")!;
                var close = window.FindControl<Button>("CloseWorkbench")!;
                var expandGlyph = (Avalonia.Controls.Shapes.Path)expand.Content!;
                var closeGlyph = (Avalonia.Controls.Shapes.Path)close.Content!;
                expandGlyph.Bounds.Width.Should().BeGreaterThan(closeGlyph.Bounds.Width).And.BeLessThan(16);
                expandGlyph.Bounds.Height.Should().Be(expandGlyph.Bounds.Width);
                expandGlyph.StrokeThickness.Should().BeGreaterThan(closeGlyph.StrokeThickness).And.BeLessThan(2);
                expandGlyph.Stroke.Should().Be(closeGlyph.Stroke);
                AssertCaptionSpacing(expand);
                ((StackPanel)expand.Parent!).Children.Where(control => control.IsVisible)
                    .Should().Equal(expand, minimize, maximize, close);
                WindowDecorationProperties.GetElementRole(expand).Should().Be(WindowDecorationsElementRole.User);
                maximize.IsEnabled.Should().BeFalse();
                maximize.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                window.WindowState.Should().Be(WindowState.Normal);

                window.Width = 660;
                window.Height = 640;
                window.Position = new(100, 50);
                // Headless resizes are posted and skipped when the stale client size already matches;
                // apply each one before the next mode switch, as Win32 does synchronously.
                Dispatcher.UIThread.RunJobs();
                CompactResponseWorkingAreaTests.AssertCompactFrameFillsViewport(window);
                minimize.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                window.WindowState.Should().Be(WindowState.Minimized);
                window.ShowResponse(restoreMinimized: true);
                window.WindowState.Should().Be(WindowState.Normal);
                window.ShowSessions(true, activate: false);
                window.UpdateLayout();
                Dispatcher.UIThread.RunJobs();
                var collapse = window.FindControl<Button>("CollapseWorkbench")!;
                AssertCaptionSpacing(collapse);
                var collapseGlyph = (Avalonia.Controls.Shapes.Path)collapse.Content!;
                collapseGlyph.Bounds.Size.Should().Be(expandGlyph.Bounds.Size);
                collapseGlyph.StrokeThickness.Should().Be(expandGlyph.StrokeThickness);
                collapseGlyph.Stroke.Should().Be(closeGlyph.Stroke);
                var pen = new Pen(Brushes.Black, collapseGlyph.StrokeThickness);
                Point[] inwardHeads = [new(5, 1), new(11, 7)];
                foreach (var point in inwardHeads)
                {
                    collapseGlyph.Data!.StrokeContains(pen, point).Should().BeTrue();
                    expandGlyph.Data!.StrokeContains(pen, point).Should().BeFalse();
                }
                Point[] outwardHeads = [new(0, 4), new(8, 12)];
                foreach (var point in outwardHeads)
                {
                    expandGlyph.Data!.StrokeContains(pen, point).Should().BeTrue();
                    collapseGlyph.Data!.StrokeContains(pen, point).Should().BeFalse();
                }
                collapse.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Dispatcher.UIThread.RunJobs();
                window.Width.Should().Be(660);
                window.Height.Should().Be(640);
                window.Position.Should().Be(new PixelPoint(100, 50));
                window.HideResponse();
                await window.PlacementOperation;

                void AssertCaptionSpacing(Button toggle)
                {
                    Button[] buttons = [toggle, minimize, maximize, close];
                    Point? previousCenter = null;
                    foreach (var button in buttons)
                    {
                        button.Bounds.Size.Should().Be(new Size(46, 32));
                        var center = button.TranslatePoint(new Point(23, 16), caption)!.Value;
                        var glyph = (Avalonia.Controls.Shapes.Path)button.Content!;
                        var glyphCenter = glyph.TranslatePoint(
                            new Point(glyph.Bounds.Width / 2, glyph.Bounds.Height / 2), caption)!.Value;
                        glyphCenter.Should().Be(center, "caption glyphs stay centred within their full hover targets");
                        if (previousCenter is { } previous)
                        {
                            (center.X - previous.X).Should().BeApproximately(46, 0.01);
                            center.Y.Should().Be(previous.Y);
                        }
                        previousCenter = center;
                    }
                }
            }
            finally
            {
                window.Close();
                await window.PlacementOperation;
            }

            var restored = new ResponseWindow(f.Native.Main, null, null, _ => (area, 1), saved);
            try
            {
                restored.ShowResponse();
                await restored.PlacementOperation;
                restored.Width.Should().Be(660);
                restored.Height.Should().Be(640);
                restored.Position.Should().Be(new PixelPoint(100, 50));
                HeadlessSession.SetActivation(restored, true);
                CompactResponseWorkingAreaTests.AssertCompactFrameFillsViewport(restored);
                restored.FindControl<Border>("KoraStatusLine")!.GetVisualDescendants().OfType<HyperlinkButton>()
                    .Where(link => link.IsEffectivelyVisible && link.IsEffectivelyEnabled).Select(AutomationProperties.GetName)
                    .Should().Equal("Continue without voice", "Review listening permission");
                f.Native.Main.CommandText.Should().Be("Unsent resized input");
                f.Admission.Calls.Should().Be(0);
                f.Native.Main.NeedsVoiceConsent.Should().BeTrue("showing the greeting never answers the listening question");
                f.Window.Should().BeNull("the greeting was presented before the chat controller could open a session window");
            }
            finally
            {
                restored.Close();
                await restored.PlacementOperation;
            }
        });
    }

    [Fact]
    public async Task Caption_roles_are_native_and_collapse_keeps_one_window_and_unsent_input()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.Run("select the first session");
            f.Model.ComposerBody = "unchanged by caption actions";
            var window = f.Window!;
            window.ShowInTaskbar.Should().BeTrue();
            window.ExtendClientAreaToDecorationsHint.Should().BeTrue();
            window.CanMaximize.Should().BeTrue();
            window.FindControl<Button>("HideInteraction").Should().BeNull(
                "the title-bar Close button replaces the redundant content Hide button");
            var collapse = window.FindControl<Button>("CollapseWorkbench")!;
            var minimize = window.FindControl<Button>("MinimizeWorkbench")!;
            var maximize = window.FindControl<Button>("MaximizeWorkbench")!;
            var close = window.FindControl<Button>("CloseWorkbench")!;
            var buttons = ((StackPanel)collapse.Parent!).Children.Where(control => control.IsVisible);
            buttons.Should().Equal(collapse, minimize, maximize, close);
            WindowDecorationProperties.GetElementRole(collapse).Should().Be(WindowDecorationsElementRole.User);
            WindowDecorationProperties.GetElementRole(minimize).Should().Be(WindowDecorationsElementRole.MinimizeButton);
            WindowDecorationProperties.GetElementRole(maximize).Should().Be(WindowDecorationsElementRole.MaximizeButton);
            WindowDecorationProperties.GetElementRole(close).Should().Be(WindowDecorationsElementRole.CloseButton);
            maximize.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.WindowState.Should().Be(WindowState.Maximized);
            AutomationProperties.GetName(maximize).Should().Be("Restore");
            maximize.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.WindowState.Should().Be(WindowState.Normal);
            collapse.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.IsExpanded.Should().BeFalse();
            collapse.IsEffectivelyVisible.Should().BeFalse();
            window.CanResize.Should().BeTrue();
            window.ShowInTaskbar.Should().BeTrue();
            window.CanMinimize.Should().BeTrue();
            window.CanMaximize.Should().BeFalse();
            maximize.IsEnabled.Should().BeFalse();
            maximize.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.WindowState.Should().Be(WindowState.Normal);
            f.Model.ComposerBody.Should().Be("unchanged by caption actions");
            await f.Run("show sessions");
            f.Window.Should().BeSameAs(window);
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Fact]
    public async Task Narrow_navigation_is_reachable_and_captured_ordinals_do_not_revive_after_resize()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            var window = f.Window!;
            var chat = f.Model.SelectedSessionRecord;
            chat.Should().NotBeNull("showing Sessions opens the most recently active chat");
            var captured = f.Sessions.CaptureSessionSelection(1, static () => true);
            window.Width = 640;
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            window.IsSessionListPresented.Should().BeFalse();
            window.IsExpanded.Should().BeTrue();
            var show = window.SessionView.FindControl<Button>("ToggleSessionSidebar")!;
            show.IsEffectivelyVisible.Should().BeTrue();
            show.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.IsSessionListPresented.Should().BeTrue();
            var back = window.SessionView.FindControl<Button>("HideSessionSidebar")!;
            back.IsEffectivelyVisible.Should().BeTrue();
            back.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.Width = 1120;
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            await captured();
            f.Model.SelectedSessionRecord.Should().Be(chat, "a retired ordinal never replaces the open chat");
            f.Model.ConversationMessages.Should().BeEmpty();
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Fact]
    public async Task Minimize_restore_and_unhandled_Escape_do_not_cancel_or_retarget_the_composer()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.Run("select the first session");
            f.Model.ComposerBody = "keep through minimize";
            await f.Native.Main.SetEscapeHidesKoraAsync(EscapeHidesKoraMode.Both);
            var window = f.Window!;
            window.FindControl<Button>("MinimizeWorkbench")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.WindowState.Should().Be(WindowState.Minimized);
            window.IsSessionWorkspacePresented.Should().BeFalse();
            f.Native.Main.ShowPresentation();
            window.WindowState.Should().Be(WindowState.Minimized, "passive response presentation cannot restore a minimized shell");
            f.Native.Main.ShowApplication();
            window.WindowState.Should().Be(WindowState.Normal);
            f.Model.ComposerBody.Should().Be("keep through minimize");
            window.Activate();
            window.Focus();
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            window.IsVisible.Should().BeFalse();
            f.Model.ComposerBody.Should().Be("keep through minimize");
            f.Admission.Calls.Should().Be(0);
        });
    }

    // SetRenderScaling's public wrapper drains the dispatcher around every call. Drive the same
    // headless backend directly to deliver Win32's scale and rectangle changes in one UI turn.
    private static Action<double> HeadlessScaleChange(Window window) =>
        window.PlatformImpl?.GetType().GetInterface("Avalonia.Headless.IHeadlessWindow")?
            .GetMethod("SetRenderScaling")?.CreateDelegate<Action<double>>(window.PlatformImpl)
        ?? throw new InvalidOperationException("The headless scale change callback is unavailable.");

    [Fact]
    public async Task Expanded_monitor_crossing_waits_for_the_native_rectangle_and_keeps_caption_targets_aligned()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            var laptop = new PixelRect(-2400, 0, 2400, 1800);
            var desktop = new PixelRect(0, 0, 5120, 1440);
            var saved = new MemoryPlacement();
            var observations = 0;
            var destination = (laptop, 2d);
            var window = new ResponseWindow(f.Native.Main, null, null,
                point => laptop.Contains(point) ? (laptop, 2) : (desktop, 1), saved,
                liveWorkingArea: () => { observations++; return destination; });
            try
            {
                window.SetRenderScaling(2);
                window.ShowResponse();
                await window.PlacementOperation;
                window.Position = new(-2300, 70);
                window.ShowSessions(true, activate: false);
                window.Position = new(-2200, 90);
                Dispatcher.UIThread.RunJobs();
                var notifyScale = HeadlessScaleChange(window);
                notifyScale(1);
                observations.Should().Be(0, "fitting inside ScalingChanged can move the HWND back to the old monitor");
                // Most of the window is on the desktop; the top-left corner is still on the laptop.
                destination = (desktop, 1);
                window.Position = new(-50, 200);
                window.Width = 916;
                window.Height = 1100;
                Dispatcher.UIThread.RunJobs();
                observations.Should().Be(1);
                window.Position.Should().Be(new PixelPoint(0, 200));
                AssertFrameAndCaption(916, 1100, 1);

                window.Width = 1000;
                window.Height = 760;
                Dispatcher.UIThread.RunJobs();
                AssertFrameAndCaption(1000, 760, 1);
                observations = 0;
                notifyScale(1.5);
                notifyScale(2);
                destination = (laptop, 2);
                window.Position = new(-1800, 400);
                Dispatcher.UIThread.RunJobs();
                observations.Should().Be(1, "only the final monitor is fitted");
                window.Position.Should().Be(new PixelPoint(-2000, 280));
                AssertFrameAndCaption(1000, 760, 2);
                window.HideResponse();
                await window.PlacementOperation;
                saved.Value!.Expanded.Should().Be(new WorkbenchBounds(-2000, 280, 1000, 760, 2));
                saved.Value.Compact!.X.Should().Be(-2300);
                f.Admission.Calls.Should().Be(0);

                void AssertFrameAndCaption(int width, int height, int scale)
                {
                    window.UpdateLayout();
                    using (window.CaptureRenderedFrame()) { }
                    using var frame = window.CaptureRenderedFrame();
                    frame!.PixelSize.Should().Be(new PixelSize(width * scale, height * scale));
                    var surface = window.FindControl<Grid>("WindowSurface")!;
                    surface.Bounds.Size.Should().Be(new Size(width, height));
                    var maximize = window.FindControl<Button>("MaximizeWorkbench")!;
                    var center = maximize.TranslatePoint(new Point(23, 16), window)!.Value;
                    center.X.Should().BeApproximately(width - 69, 0.5);
                    var hit = (Visual)window.InputHitTest(center)!;
                    hit.GetSelfAndVisualAncestors().Should().Contain(maximize);
                }
            }
            finally
            {
                window.Close();
                await window.PlacementOperation;
            }
        });
    }

    [Fact]
    public async Task Pending_monitor_fit_cannot_reposition_a_restored_mode_or_closed_window()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            var reads = 0;
            var window = new ResponseWindow(f.Native.Main, null, null, _ =>
            {
                reads++;
                return (new PixelRect(0, 0, 3200, 2400), 1);
            });
            try
            {
                window.ShowSessions(true, activate: false);
                Dispatcher.UIThread.RunJobs();
                var notifyScale = HeadlessScaleChange(window);
                var moves = 0;
                window.PositionChanged += (_, _) => moves++;
                notifyScale(1.5);
                Dispatcher.UIThread.RunJobs();
                moves.Should().Be(0, "an in-bounds window must not be sent back through the native Move path");

                notifyScale(2);
                window.ShowSessions(false, activate: false);
                window.ShowSessions(true, activate: false);
                var afterModeSwitch = reads;
                Dispatcher.UIThread.RunJobs();
                reads.Should().Be(afterModeSwitch);

                notifyScale(1);
                window.WindowState = WindowState.Maximized;
                window.WindowState = WindowState.Normal;
                var afterRestore = reads;
                Dispatcher.UIThread.RunJobs();
                reads.Should().Be(afterRestore);
                notifyScale(2);
            }
            finally { window.Close(); }
            var afterClose = reads;
            Dispatcher.UIThread.RunJobs();
            reads.Should().Be(afterClose);
        });
    }

    [Fact]
    public async Task Mode_switch_restores_each_monitors_placement_before_native_scaling_catches_up_and_rehomes_a_removed_display()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            f.Native.Main.CommandText = "Unsent multi-display input";
            var left = new PixelRect(-1920, -100, 1920, 1440);
            var right = new PixelRect(0, 0, 2560, 1440);
            var leftConnected = true;
            var saved = new MemoryPlacement
            {
                Value = new(new(-1700, 20, 560, 650, 1.5), new(200, 100, 1120, 820, 1), false),
            };
            var window = new ResponseWindow(f.Native.Main, null, null,
                point => leftConnected && left.Contains(point) ? (left, 1.5) : (right, 1), saved);
            try
            {
                window.ShowResponse();
                await window.PlacementOperation;
                window.Position.Should().Be(new PixelPoint(-1700, 20));
                window.SetRenderScaling(1.5);
                window.ShowSessions(true, activate: false);
                window.Position.Should().Be(new PixelPoint(200, 100));
                window.Width.Should().Be(1120);
                window.SetRenderScaling(1);
                window.Position = new(400, 200);

                window.ShowSessions(false, activate: false);

                window.Position.Should().Be(new PixelPoint(-1700, 20));
                window.Width.Should().Be(560);
                window.Height.Should().Be(650);
                window.SetRenderScaling(1.5);
                window.Position.Should().Be(new PixelPoint(-1700, 20));
                CompactResponseWorkingAreaTests.AssertCompactFrameFillsViewport(window);
                window.ShowSessions(true, activate: false);
                window.Position.Should().Be(new PixelPoint(400, 200));
                window.SetRenderScaling(1);
                leftConnected = false;

                window.ShowSessions(false, activate: false);

                window.Position.Should().Be(new PixelPoint(0, 20));
                right.Contains(new PixelRect(window.Position, new PixelSize(560, 650))).Should().BeTrue();
                window.HideResponse();
                await window.PlacementOperation;
                saved.Value!.Compact!.X.Should().Be(0);
                saved.Value.Expanded!.X.Should().Be(400);
                f.Native.Main.CommandText.Should().Be("Unsent multi-display input");
                f.Native.Voice.StartCalls.Should().Be(0);
                f.Admission.Calls.Should().Be(0);
            }
            finally
            {
                window.Close();
                await window.PlacementOperation;
            }
        });
    }

    [Fact]
    public async Task Mode_switch_preserves_observed_placement_even_without_a_loaded_preference()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            var window = new ResponseWindow(f.Native.Main, null, null,
                _ => (new PixelRect(-1920, 0, 3840, 1440), 1));
            try
            {
                window.ShowResponse();
                window.Position = new(-1700, 40);
                window.ShowSessions(true, activate: false);
                window.Position = new(100, 80);

                window.ShowSessions(false, activate: false);

                window.Position.Should().Be(new PixelPoint(-1700, 40));
                window.ShowSessions(true, activate: false);
                window.Position.Should().Be(new PixelPoint(100, 80));
                f.Admission.Calls.Should().Be(0);
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public async Task Placement_readback_preserves_separate_mode_bounds_and_normal_restore_rectangle()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            var saved = new MemoryPlacement
            {
                Value = new(new(30, 40, 500, 600, 1), new(100, 50, 1280, 820, 1), false),
            };
            var window = new ResponseWindow(f.Native.Main, null, null, _ => (new PixelRect(0, 0, 1920, 1080), 1), saved);
            try
            {
                window.ShowResponse();
                await window.PlacementOperation;
                window.Position.Should().Be(new PixelPoint(30, 40));
                window.Width.Should().Be(500);
                window.ShowSessions(true);
                window.Position.Should().Be(new PixelPoint(100, 50));
                window.Width.Should().Be(1280);
                window.FindControl<Button>("MaximizeWorkbench")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                window.FindControl<Button>("MinimizeWorkbench")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                window.ShowSessions(true);
                window.WindowState.Should().Be(WindowState.Maximized);
                window.FindControl<Button>("CollapseWorkbench")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                window.WindowState.Should().Be(WindowState.Normal);
                window.Position.Should().Be(new PixelPoint(30, 40));
                window.HideResponse();
                await window.PlacementOperation;
                saved.Value!.Expanded!.Width.Should().Be(1280);
                saved.Value.ExpandedMaximized.Should().BeTrue();
                saved.Value.Compact!.X.Should().Be(30);
            }
            finally
            {
                window.Close();
                await window.PlacementOperation;
            }
        });
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1.5)]
    public async Task Compact_frame_tracks_restored_client_size_and_scaled_negative_screen_coordinates(double scale)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            // The unanswered first-launch greeting supplies real, usable actions inside the compact frame.
            await f.Initialize(firstLaunch: true);
            f.Native.Main.CommandText = "Unsent geometry regression input";
            var area = new PixelRect(-1800, -200, 1600, 1200);
            var saved = new MemoryPlacement
            {
                Value = new(new(-250, 800, 860, 720, scale), null, false),
            };
            var window = new ResponseWindow(f.Native.Main, null, null, _ => (area, scale), saved);
            try
            {
                window.SetRenderScaling(scale);
                window.ShowResponse();
                await window.PlacementOperation;
                window.Width.Should().Be(860);
                window.Height.Should().Be(720);
                window.Position.Should().Be(new PixelPoint(area.Right - (int)Math.Ceiling(860 * scale),
                    area.Bottom - (int)Math.Ceiling(720 * scale)));
                HeadlessSession.SetActivation(window, true);
                AssertCompactGeometry();
                window.FindControl<Border>("KoraStatusLine")!.GetVisualDescendants().OfType<HyperlinkButton>()
                    .Where(link => link.IsEffectivelyVisible && link.IsEffectivelyEnabled).Select(AutomationProperties.GetName)
                    .Should().Equal("Continue without voice", "Review listening permission");

                window.Width = 740;
                window.Height = 650;
                AssertCompactGeometry();

                scale = 2;
                window.SetRenderScaling(scale);
                window.Height.Should().Be(600);
                window.Position.Should().Be(new PixelPoint(-1680, -200));
                AssertCompactGeometry();

                window.ShowSessions(true, activate: false);
                window.ShowSessions(false, activate: false);
                AssertCompactGeometry();
                f.Native.Main.CommandText.Should().Be("Unsent geometry regression input");
                f.Admission.Calls.Should().Be(0);
                f.Native.Main.NeedsVoiceConsent.Should().BeTrue("showing the greeting never answers the listening question");
                f.Window.Should().BeNull("the greeting was presented before the chat controller could open a session window");

                void AssertCompactGeometry()
                {
                    CompactResponseWorkingAreaTests.AssertCompactFrameFillsViewport(window);
                    var size = new PixelSize((int)Math.Ceiling(window.Width * window.RenderScaling),
                        (int)Math.Ceiling(window.Height * window.RenderScaling));
                    area.Contains(new PixelRect(window.Position, size)).Should().BeTrue();
                }
            }
            finally
            {
                window.Close();
                await window.PlacementOperation;
            }
        });
    }

    [Theory]
    [InlineData(320)]
    [InlineData(640)]
    public async Task Narrow_Details_and_chat_switch_release_private_reader_and_keep_unsent_input(int width)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            var view = await OpenExpansionResult(f);
            var window = f.Window!;
            var originalReader = view.GetVisualDescendants().OfType<DetailContentView>().Single();
            var source = originalReader.FindControl<TextBox>("ContentReader")!;
            window.Width = width;
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            view.DetailsVisible.Should().BeTrue();
            view.FindControl<Grid>("ConversationPane")!.IsEffectivelyVisible.Should().BeFalse();
            var chat = view.FindControl<Button>("ShowChatPane")!;
            chat.IsEffectivelyVisible.Should().BeTrue();
            source.Text.Should().Be("An exact report with wide source and an exact ending.");
            var admissionCalls = f.Admission.Calls;
            chat.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();
            source.Text.Should().BeEmpty();
            view.DetailsVisible.Should().BeFalse();
            view.FindControl<TextBox>("SessionComposer")!.IsEffectivelyVisible.Should().BeTrue();
            f.Model.ComposerBody.Should().Be("independent unsent input");
            f.Admission.Calls.Should().Be(admissionCalls);
            window.IsExpanded.Should().BeTrue();
        });
    }

    [Fact]
    public async Task Delayed_placement_read_does_not_overwrite_user_geometry_in_either_mode()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            using var preferences = new DelayedPlacement();
            var window = new ResponseWindow(f.Native.Main, null, null,
                _ => (new PixelRect(0, 0, 1920, 1080), 1), preferences);
            try
            {
                window.ShowResponse();
                await preferences.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
                window.Position = new(55, 65);
                window.Width = 520;
                window.Height = 630;
                window.ShowSessions(true);
                window.Position = new(220, 30);
                window.Width = 1360;
                window.Height = 900;
                preferences.Release();
                await window.PlacementOperation;
                window.Position.Should().Be(new PixelPoint(220, 30));
                window.Width.Should().Be(1360);
                window.FindControl<Button>("CollapseWorkbench")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                window.Position.Should().Be(new PixelPoint(55, 65));
                window.Width.Should().Be(520);
                window.HideResponse();
                await window.PlacementOperation;
                preferences.Saved!.Compact!.Width.Should().Be(520);
                preferences.Saved.Expanded!.Width.Should().Be(1360);
            }
            finally
            {
                preferences.Release();
                window.Close();
                await window.PlacementOperation;
            }
        });
    }

    [Fact]
    public async Task Recreated_window_opens_at_its_predecessors_placement_without_a_reread()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            var saved = new MemoryPlacement
            {
                Value = new(new(30, 40, 500, 600, 1), new(100, 50, 1280, 820, 1), false),
            };
            using var responses = new ResponseWindowController(f.Native.Main,
                NullLogger<ResponseWindowController>.Instance, null, saved);
            var first = responses.PrepareWorkbenchOwner();
            first.ShowResponse();
            await first.PlacementOperation;
            first.Close();
            await responses.PlacementOperation;
            var loads = saved.Loads;
            var second = responses.PrepareWorkbenchOwner();
            second.Should().NotBeSameAs(first);
            var opened = new List<(PixelPoint Position, double Width)>();
            second.Opened += (_, _) => opened.Add((second.Position, second.Width));
            try
            {
                second.ShowSessions(expanded: true);
                await second.PlacementOperation;
                opened.Should().Equal((new PixelPoint(100, 50), 1280d));
                second.Position.Should().Be(new PixelPoint(100, 50));
                saved.Loads.Should().Be(loads, "the confirmed placement is reused rather than re-read after showing");
            }
            finally
            {
                second.Close();
                await responses.PlacementOperation;
            }
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Generic_show_restores_last_chat_mode_after_close_or_restart(bool restart, bool expanded)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            var saved = new MemoryPlacement();
            using var responses = new ResponseWindowController(f.Native.Main,
                NullLogger<ResponseWindowController>.Instance, null, saved);
            var first = responses.PrepareWorkbenchOwner();
            first.ShowResponse();
            await first.PlacementOperation;
            first.ShowSessions(true, activate: false);
            if (!expanded)
            { first.FindControl<Button>("CollapseWorkbench")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
            first.Close();
            await responses.PlacementOperation;

            using var restarted = restart ? new ResponseWindowController(f.Native.Main,
                NullLogger<ResponseWindowController>.Instance, null, saved) : null;
            if (restart) { responses.Dispose(); }
            var owner = restarted ?? responses;
            var restored = owner.PrepareWorkbenchOwner();
            restored.Should().NotBeSameAs(first);
            restored.IsVisible.Should().BeFalse("restoring mode does not admit startup visibility");
            try
            {
                f.Native.Main.ShowApplication();
                await restored.PlacementOperation;
                restored.IsVisible.Should().BeTrue();
                restored.IsExpanded.Should().Be(expanded);
                restored.FindControl<Button>("CollapseWorkbench")!.IsVisible.Should().Be(expanded);
                restored.HideResponse();
                f.Native.Main.ShowApplication();
                restored.IsExpanded.Should().Be(expanded);
                f.Native.Voice.StartCalls.Should().Be(0);
                f.Admission.Calls.Should().Be(0);
            }
            finally
            {
                restored.Close();
                await owner.PlacementOperation;
            }
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Explicit_mode_choice_wins_over_delayed_saved_mode(bool expanded)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            using var preferences = new DelayedPlacement(!expanded);
            var window = new ResponseWindow(f.Native.Main, null, null,
                _ => (new PixelRect(0, 0, 1920, 1080), 1), preferences);
            try
            {
                window.ShowResponse();
                await preferences.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
                window.ShowSessions(expanded, activate: false);
                preferences.Release();
                await window.PlacementOperation;
                window.IsExpanded.Should().Be(expanded);
                window.HideResponse();
                await window.PlacementOperation;
                preferences.Saved!.IsExpanded.Should().Be(expanded);
                f.Native.Voice.StartCalls.Should().Be(0);
                f.Admission.Calls.Should().Be(0);
            }
            finally
            {
                preferences.Release();
                window.Close();
                await window.PlacementOperation;
            }
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Delayed_mode_restore_never_reopens_a_hidden_or_private_window(bool privacy)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            using var preferences = new DelayedPlacement(expanded: true);
            var window = new ResponseWindow(f.Native.Main, null, null,
                _ => (new PixelRect(0, 0, 1920, 1080), 1), preferences);
            try
            {
                window.ShowResponse();
                await preferences.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
                if (privacy) { f.Native.Access.SetLocked(); }
                window.HideResponse();
                preferences.Release();
                await window.PlacementOperation;
                window.IsVisible.Should().BeFalse();
                window.IsExpanded.Should().BeFalse();
                preferences.Saved.Should().BeNull();
                if (privacy)
                {
                    window.ShowResponse();
                    window.IsVisible.Should().BeFalse();
                    await f.Native.Main.PrivacyClosureTask;
                    f.Native.Access.SetOpen(true);
                    Dispatcher.UIThread.RunJobs();
                    window.IsVisible.Should().BeFalse("unlock must not replay a held show");
                    f.Native.Main.ShowApplication();
                }
                window.ShowResponse();
                window.IsVisible.Should().BeTrue();
                window.IsExpanded.Should().BeTrue();
                f.Native.Voice.StartCalls.Should().Be(0);
                f.Admission.Calls.Should().Be(0);
            }
            finally
            {
                preferences.Release();
                window.Close();
                await window.PlacementOperation;
            }
        });
    }

    private sealed class DelayedPlacement(bool expanded = false) : IWorkbenchPlacementPreferences, IDisposable
    {
        private readonly ManualResetEventSlim release = new(false);
        internal TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal WorkbenchPlacement? Saved { get; private set; }

        [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD002",
            Justification = "Blocks only the deterministic preference fake on its Task.Run worker; the UI owns the release barrier.")]
        public WorkbenchPlacement? Load()
        {
            Started.TrySetResult();
            release.Wait();
            return new(new(10, 10, 480, 570, 1), new(20, 20, 1120, 820, 1), false, expanded);
        }

        public void Save(WorkbenchPlacement placement) => Saved = placement;
        internal void Release() => release.Set();
        public void Dispose() => release.Dispose();
    }

    private sealed class MemoryPlacement : IWorkbenchPlacementPreferences
    {
        internal WorkbenchPlacement? Value { get; set; }
        internal int Loads { get; private set; }
        public WorkbenchPlacement? Load()
        {
            Loads++;
            return Value;
        }
        public void Save(WorkbenchPlacement placement) => Value = placement;
    }
}

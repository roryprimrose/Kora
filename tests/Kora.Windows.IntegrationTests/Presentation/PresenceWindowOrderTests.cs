using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading.Channels;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

using AwesomeAssertions;

using Kora.Application.Visuals;
using Kora.Application.ViewModels;
using Kora.Controls;
using Kora.Core;
using Kora.Core.Presentation;
using Kora.NativeUxFixture;
using Kora.Windows.Presentation;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests.Presentation;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class PresenceWindowOrderTests
{
    [Fact]
    public Task Main_window_binds_actual_presentation_and_chat_workbench_topmost_transitions() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new NativeUxFixtureSession(Path.GetTempPath());
            await fixture.InitializeAsync();
            var platform = new CompositionPlatform();
            var target = new Target(20);
            var host = new MainWindow(fixture.Main, NullLogger<MainWindow>.Instance, false, false,
                NullLogger<PresenceRenderWorker>.Instance, new Motion(), _ => new Input(), _ => target, platform);
            var chat = new ResponseWindow(fixture.Main);
            try
            {
                var source = host.FindControl<PresenceControl>("Presence")!;
                var presented = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                source.FrameReady += (_, _) =>
                {
                    if (host.PresenceFrameOpacity > 0) { presented.TrySetResult(); }
                };
                host.Show();
                host.Opacity = 1;
                host.UpdateLayout();
                await presented.Task.WaitAsync(TimeSpan.FromSeconds(5));
                Drain();
                platform.Pairs.Should().NotBeEmpty().And.OnlyContain(pair => pair.Drawing == target.Handle);
                for (var mode = 0; mode < 3; mode++)
                {
                    var expanded = mode == 1;
                    platform.Pairs.Clear();
                    chat.ShowSessions(expanded, activate: false);
                    Drain();
                    chat.Topmost.Should().Be(!expanded);
                    platform.Pairs.Should().ContainSingle();
                    host.IsActive.Should().BeFalse();
                    host.Owner.Should().BeNull();
                }
                var windowActions = new List<WindowAction>();
                fixture.Main.WindowActionRequested += (_, action) => windowActions.Add(action);
                platform.Fail = true;
                platform.BeforeFailure = host.Hide;
                chat.Topmost = !chat.Topmost;
                Drain();
                host.IsVisible.Should().BeFalse("reporting an ordering failure must not undo an explicit hide");
                windowActions.Should().BeEmpty();
                fixture.Main.PresenceRendererStatus.Should().Contain("may be covered");
            }
            finally
            {
                chat.Close();
                ((IPresenceWindow)host).CloseForReplacement();
            }
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task First_actual_frame_rearms_pending_order_and_unchanged_frames_do_not_reorder(bool native) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new Fixture(native);
            fixture.Host.Show();
            fixture.Host.UpdateLayout();
            Drain();
            fixture.Platform.Calls.Should().BeEmpty("a visible shell is not a presented presence");
            await fixture.PresentAsync();
            Drain();
            fixture.AssertPair();
            fixture.Platform.Clear();
            for (var index = 0; index < 3; index++)
            {
                await fixture.PresentAsync(freshFrame: true);
                Drain();
            }
            fixture.Platform.Calls.Should().BeEmpty("frame notifications are not a native ordering loop");
            fixture.Failures.Should().BeEmpty();
        });

    [Fact]
    public Task Current_and_future_chat_events_coalesce_without_focus_geometry_or_owner_changes() =>
        HeadlessSession.RunAsync(async () =>
        {
            var input = new TextBox();
            var chat = new Window { Width = 500, Height = 600, Content = input, Topmost = true };
            chat.Show();
            try
            {
                using var fixture = new Fixture(false, [chat]);
                fixture.Host.Show();
                fixture.Host.UpdateLayout();
                await fixture.PresentAsync();
                Drain();
                fixture.Platform.Clear();
                HeadlessSession.SetActivation(chat, true);
                input.Focus().Should().BeTrue();
                var hostBounds = (fixture.Host.Position, fixture.Host.Width, fixture.Host.Height);
                var chatBounds = (chat.Position, chat.Width, chat.Height);
                var hostOwner = fixture.Host.Owner;
                var drawingOwner = fixture.Platform.Inspect(fixture.Target.Handle).Owner;

                chat.Topmost = false;
                chat.Topmost = true;
                chat.WindowState = WindowState.Minimized;
                chat.WindowState = WindowState.Normal;
                chat.Hide();
                chat.Show();
                fixture.Platform.Emit(chat, 0x0006, 1);
                fixture.Platform.Emit(chat, 0x0018, 1);
                fixture.Platform.Calls.Should().BeEmpty();
                Drain();
                fixture.AssertPair();
                fixture.Host.IsActive.Should().BeFalse();
                input.IsFocused.Should().BeTrue();
                (fixture.Host.Position, fixture.Host.Width, fixture.Host.Height).Should().Be(hostBounds);
                (chat.Position, chat.Width, chat.Height).Should().Be(chatBounds);
                fixture.Host.Owner.Should().BeSameAs(hostOwner);
                fixture.Platform.Inspect(fixture.Target.Handle).Owner.Should().Be(drawingOwner);

                fixture.Platform.Clear();
                var later = new Window { ShowActivated = false, Topmost = true };
                later.Show();
                try
                {
                    Drain();
                    fixture.AssertPair();
                    fixture.Platform.Clear();
                    later.WindowState = WindowState.Minimized;
                    later.Close();
                    Drain();
                    fixture.Host.IsVisible.Should().BeTrue();
                    fixture.Target.Visible.Should().BeTrue();
                    fixture.Host.Owner.Should().BeSameAs(hostOwner);
                }
                finally { later.Close(); }
            }
            finally { chat.Close(); }
        });

    [Fact]
    public Task Native_nonordering_move_resize_and_dpi_placement_messages_do_not_churn() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new Fixture(false);
            fixture.Host.Show();
            fixture.Host.UpdateLayout();
            await fixture.PresentAsync();
            var chat = new Window { ShowActivated = false };
            chat.Show();
            try
            {
                Drain();
                fixture.Platform.Clear();
                chat.Width = 800;
                chat.Height = 650;
                chat.Position = new(420, -100);
                fixture.Platform.EmitPosition(chat, 0x0015);
                fixture.Platform.Emit(chat, 0x02E0, 144);
                Drain();
                fixture.Platform.Calls.Should().BeEmpty();
                fixture.Platform.EmitPosition(chat, 0x0013);
                fixture.Platform.EmitPosition(chat, 0x0013);
                Drain();
                fixture.AssertPair();
                chat.Position.Should().Be(new PixelPoint(420, -100));
                chat.Width.Should().Be(800);
                chat.Height.Should().Be(650);
            }
            finally { chat.Close(); }
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Privacy_between_actual_present_and_queued_repair_prevents_native_calls_and_fresh_show_rearms(bool native) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new Fixture(native);
            var presented = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            fixture.OnFirstVisiblePresentation(() =>
            {
                fixture.SetAdmission(false);
                presented.SetResult();
            });
            fixture.Host.Show();
            fixture.Host.UpdateLayout();
            fixture.StartPresentation();
            await presented.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Drain();
            fixture.Platform.Calls.Should().BeEmpty();
            fixture.SetAdmission(true);
            await fixture.PresentAsync();
            Drain();
            fixture.AssertPair();
        });

    [Fact]
    public Task Hidden_zero_opacity_disabled_minimized_and_retiring_presence_never_orders_or_reappears() =>
        HeadlessSession.RunAsync(async () =>
        {
            foreach (var suppress in new Action<Fixture>[]
            {
                fixture => fixture.Host.Hide(),
                fixture => fixture.Host.Opacity = 0,
                fixture => fixture.SetAdmission(false),
                fixture => fixture.Enabled = false,
                fixture => fixture.Host.WindowState = WindowState.Minimized,
                fixture => fixture.Retiring = true,
                fixture => fixture.Target.Hide(),
            })
            {
                using var fixture = new Fixture(false);
                fixture.Host.Show();
                fixture.Host.UpdateLayout();
                await fixture.PresentAsync();
                suppress(fixture);
                fixture.Platform.Emit(fixture.Host, 0x0006, 1);
                Drain();
                fixture.Platform.Calls.Should().BeEmpty();
            }
        });

    [Fact]
    public Task Reentrant_hide_dispose_privacy_or_handle_replacement_after_host_never_raises_stale_popup() =>
        HeadlessSession.RunAsync(async () =>
        {
            foreach (var retire in new Action<Fixture>[]
            {
                fixture => fixture.Host.Hide(),
                fixture => fixture.Order.Dispose(),
                fixture => fixture.SetAdmission(false),
                fixture => fixture.Target.Handle = 99,
                fixture =>
                {
                    fixture.SetAdmission(false);
                    fixture.SetAdmission(true);
                },
            })
            {
                using var fixture = new Fixture(false);
                fixture.Host.Show();
                fixture.Host.UpdateLayout();
                await fixture.PresentAsync();
                fixture.Platform.AfterPosition = () =>
                {
                    fixture.Platform.AfterPosition = null;
                    retire(fixture);
                };
                Drain();
                fixture.Platform.Calls.Should().Equal((10, -1, 0x0213u));
            }
        });

    [Fact]
    public Task Native_detachment_invalidates_then_new_visible_drawing_handle_rearms_same_order_owner() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new Fixture(true);
            fixture.Host.Show();
            fixture.Host.UpdateLayout();
            await fixture.PresentAsync();
            Drain();
            fixture.AssertPair();
            fixture.Platform.Clear();
            var previous = fixture.Target;
            fixture.Host.Content = null;
            fixture.Platform.Emit(fixture.Host, 0x0006, 1);
            Drain();
            fixture.Platform.Calls.Should().BeEmpty();
            previous.Disposed.Should().BeTrue();

            fixture.Host.Content = fixture.Renderer;
            fixture.Host.UpdateLayout();
            fixture.Target.Handle.Should().NotBe(previous.Handle);
            Drain();
            fixture.Platform.Calls.Should().BeEmpty();
            await fixture.PresentAsync();
            Drain();
            fixture.AssertPair();
            fixture.Platform.Calls.Should().NotContain(call => call.Window == previous.Handle);
            fixture.Failures.Should().BeEmpty();
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Close_unhooks_and_late_native_or_frame_callbacks_cannot_order_a_new_owner(bool native) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new Fixture(native);
            fixture.Host.Show();
            fixture.Host.UpdateLayout();
            await fixture.PresentAsync();
            Drain();
            fixture.Platform.Clear();
            fixture.Platform.Emit(fixture.Host, 0x0006, 1);
            var retiredHook = fixture.Platform.Hooks[fixture.Host];
            fixture.Order.Dispose();
            fixture.Host.Close();
            Drain();
            fixture.Platform.Calls.Should().BeEmpty();
            fixture.Platform.Hooks.Should().BeEmpty();
            var handled = false;
            retiredHook(10, 0x0006, 1, 0, ref handled);
            fixture.Clock.Advance(TimeSpan.FromSeconds(1));
            Drain();
            fixture.Platform.Calls.Should().BeEmpty();
            using var replacement = new Fixture(native);
            replacement.Host.Show();
            replacement.Host.UpdateLayout();
            await replacement.PresentAsync();
            Drain();
            replacement.AssertPair();
            fixture.Platform.Calls.Should().BeEmpty();
        });

    [Fact]
    public Task Corrective_notifications_do_not_recurse_and_native_failure_is_reported_once_without_hiding() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new Fixture(false);
            fixture.Host.Show();
            fixture.Host.UpdateLayout();
            await fixture.PresentAsync();
            fixture.Platform.AfterPosition = () => fixture.Platform.EmitPosition(fixture.Host, 0x0213);
            Drain();
            fixture.AssertPair();
            fixture.Platform.Clear();
            fixture.Platform.AfterPosition = null;
            fixture.Platform.Error = 5;
            fixture.Platform.Emit(fixture.Host, 0x0006, 1);
            Drain();
            fixture.Failures.Should().ContainSingle().Which.Should().BeOfType<Win32Exception>()
                .Which.NativeErrorCode.Should().Be(5);
            fixture.Host.IsVisible.Should().BeTrue();
            fixture.Target.Visible.Should().BeTrue();
            fixture.Platform.Clear();
            fixture.Platform.Emit(fixture.Host, 0x0006, 1);
            fixture.Clock.Advance(TimeSpan.FromSeconds(1));
            Drain();
            fixture.Platform.Calls.Should().BeEmpty();
        });

    [Fact]
    public Task Headless_backend_without_explicit_fake_capability_never_uses_native_ordering() =>
        HeadlessSession.RunAsync(() =>
        {
            using var source = new PresenceControl { IsPresentationEligible = true };
            var host = new Window { Content = source };
            var captures = 0;
            using var order = new PresenceWindowOrder(host, source, null,
                _ => { captures++; return new(1, 2, 0); },
                _ => throw new InvalidOperationException("Headless must not invoke Win32."));
            host.Show();
            host.Topmost = true;
            Drain();
            captures.Should().Be(0);
            host.Close();
        });

    private static void Drain() => Dispatcher.UIThread.RunJobs();

    private sealed class Fixture : IDisposable
    {
        private readonly AvaloniaPresencePresenter? presenter;
        private readonly List<Target> targets = [];
        internal Fixture(bool native, IEnumerable<Window>? existing = null)
        {
            Source = new(Clock) { IsPresentationEligible = true, IsMotionEnabled = false };
            Host = new() { Width = 360, Height = 360, ShowActivated = false, Topmost = true };
            if (native)
            {
                Source.SetAnimationEnabled(false);
                Renderer = new(() => Admitted && Enabled && !Retiring && Host.IsVisible && Host.Opacity > 0
                        ? Source.CaptureRenderInputs(false, 360, 360, 1) : null,
                    () => throw new InvalidOperationException("Ordering must not sample playback."), Failures.Add,
                    NullLogger<PresenceRenderWorker>.Instance, _ => NewTarget());
                Host.Content = Renderer;
            }
            else
            {
                Host.Content = Source;
                presenter = new(Host, Source, () => Admitted && Enabled && !Retiring, Failures.Add, _ => NewTarget());
            }
            Platform = new(this);
            Order = new(Host, Source, Renderer, Capture, Failures.Add, Platform, existing ?? []);
        }

        internal Window Host { get; }
        internal PresenceControl Source { get; }
        internal NativePresenceHost? Renderer { get; }
        internal PresenceWindowOrder Order { get; }
        internal Platform Platform { get; }
        internal Clock Clock { get; } = new();
        internal List<Exception> Failures { get; } = [];
        internal Target Target => targets[^1];
        internal bool Admitted { get; private set; } = true;
        internal bool Enabled { get; set; } = true;
        internal bool Retiring { get; set; }
        internal double PresentedOpacity => Renderer?.PresentedOpacity ?? presenter?.PresentedOpacity ?? 0;

        private Target NewTarget()
        {
            var target = new Target(20 + targets.Count);
            targets.Add(target);
            afterTargetCreated?.Invoke(target);
            return target;
        }

        private WindowsPresenceWindowOrder.WindowPair? Capture(nint host) =>
            Admitted && Enabled && !Retiring && Host.IsVisible && Host.Opacity > 0
                && Host.WindowState != WindowState.Minimized
                && PresentedOpacity > 0
                    ? new(host, Target.Handle, 0) : null;

        internal void SetAdmission(bool admitted)
        {
            Admitted = admitted;
            Source.IsPresentationEligible = admitted;
            Renderer?.Refresh(false);
        }

        internal void OnFirstVisiblePresentation(Action action)
        {
            void Presented()
            {
                if ((Renderer is null ? Source.CurrentFrame.Opacity : Target.DrawnOpacity) <= 0) { return; }
                Target.AfterPresent = null;
                action();
            }
            if (targets.Count > 0) { Target.AfterPresent = Presented; }
            else { afterTargetCreated = target => target.AfterPresent = Presented; }
        }

        private Action<Target>? afterTargetCreated;

        internal void StartPresentation()
        {
            if (Renderer is null) { Clock.Advance(TimeSpan.FromSeconds(1)); }
            else { Renderer.Refresh(false); }
        }

        internal async Task PresentAsync(bool freshFrame = false)
        {
            if (Renderer is null)
            {
                Clock.Advance(TimeSpan.FromSeconds(1));
                return;
            }
            if (freshFrame)
            {
                Source.State = Source.State == AssistantState.Information ? AssistantState.Executing : AssistantState.Information;
            }
            Renderer.Refresh(false);
            while (true)
            {
                var opacity = await Target.Draws.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
                Dispatcher.UIThread.RunJobs(DispatcherPriority.Render);
                if (opacity > 0 && Renderer.PresentedOpacity > 0) { return; }
            }
        }

        internal void AssertPair() => Platform.Calls.Should().Equal((10, -1, 0x0213u), (Target.Handle, -1, 0x0213u));

        public void Dispose()
        {
            Order.Dispose();
            Renderer?.Dispose();
            presenter?.Dispose();
            Source.Dispose();
            Host.Close();
        }
    }

    private sealed class Platform(Fixture fixture) : PresenceWindowOrder.IPlatform, WindowsPresenceWindowOrder.INative
    {
        internal Dictionary<Window, Win32Properties.CustomWndProcHookCallback> Hooks { get; } = [];
        internal List<(nint Window, nint After, uint Flags)> Calls { get; } = [];
        internal Action? AfterPosition { get; set; }
        internal int? Error { get; set; }
        public uint CurrentThreadId => 42;
        public bool Supports(Window window) => true;
        public nint GetHandle(Window window) => 10;
        public void AddHook(Window window, Win32Properties.CustomWndProcHookCallback hook) => Hooks.Add(window, hook);
        public void RemoveHook(Window window, Win32Properties.CustomWndProcHookCallback hook) => Hooks.Remove(window);
        public void Restore(Func<WindowsPresenceWindowOrder.WindowPair?> captureCurrent) =>
            new WindowsPresenceWindowOrder(this).Restore(captureCurrent);

        public WindowsPresenceWindowOrder.WindowState Inspect(nint window) =>
            new(true, window == 10 ? fixture.Host.IsVisible : fixture.Target.Visible, false,
                (uint)Environment.ProcessId, 42, window, window == 10 ? 0 : 10);

        public bool Position(nint window, nint after, uint flags, out int error)
        {
            fixture.Target.Visible.Should().BeTrue();
            fixture.PresentedOpacity.Should().BeGreaterThan(0, "ordering must follow a completed visible presentation");
            Calls.Add((window, after, flags));
            error = Error ?? 0;
            if (Error.HasValue) { return false; }
            AfterPosition?.Invoke();
            return true;
        }
        internal void Clear() => Calls.Clear();
        internal void Emit(Window window, uint message, nint wparam = 0, nint lparam = 0)
        {
            var handled = false;
            Hooks[window](10, message, wparam, lparam, ref handled);
            handled.Should().BeFalse();
        }
        internal void EmitPosition(Window window, uint flags)
        {
            var pointer = Marshal.AllocHGlobal(Marshal.SizeOf<WindowsPresenceWindowOrder.WindowPosition>());
            try
            {
                Marshal.StructureToPtr(new WindowsPresenceWindowOrder.WindowPosition { Flags = flags }, pointer, false);
                Emit(window, 0x0047, 0, pointer);
            }
            finally { Marshal.FreeHGlobal(pointer); }
        }
    }

    private sealed class CompositionPlatform : PresenceWindowOrder.IPlatform
    {
        internal List<WindowsPresenceWindowOrder.WindowPair> Pairs { get; } = [];
        internal bool Fail { get; set; }
        internal Action? BeforeFailure { get; set; }
        public bool Supports(Window window) => true;
        public nint GetHandle(Window window) => 10;
        public void AddHook(Window window, Win32Properties.CustomWndProcHookCallback hook) { }
        public void RemoveHook(Window window, Win32Properties.CustomWndProcHookCallback hook) { }
        public void Restore(Func<WindowsPresenceWindowOrder.WindowPair?> captureCurrent)
        {
            if (captureCurrent() is not { } pair) { return; }
            if (Fail)
            {
                BeforeFailure?.Invoke();
                throw new Win32Exception(5, "Synthetic order failure");
            }
            Pairs.Add(pair);
        }
    }

    private sealed class Motion : IMotionPreferenceSource
    {
        public MotionPreference Read() => MotionPreference.ReducedMotion;
        public IDisposable Subscribe(Action changed) => new Subscription();
        private sealed class Subscription : IDisposable
        {
            public void Dispose() { }
        }
    }

    private sealed class Input : IWindowsPresenceWindowInput
    {
        public bool InterceptsMouse => false;
        public bool IsGestureActive => false;
        public bool Refresh(bool canInteract) => false;
    }

    private sealed class Target(nint handle) : AvaloniaPresencePresenter.IBitmapTarget, NativePresenceHost.IRenderTarget
    {
        public nint Handle { get; set; } = handle;
        public long FramesPresented { get; private set; }
        internal bool Visible { get; private set; }
        internal bool Disposed { get; private set; }
        internal double DrawnOpacity { get; private set; }
        internal Action? AfterPresent { get; set; }
        internal Channel<double> Draws { get; } = Channel.CreateUnbounded<double>();
        public void Move(int x, int y) { }
        public void Move(Control control, TopLevel host) { }
        public void CopyFrame(int width, int height, Action<nint, int, int> copyPixels) { }
        public void Draw(ReadOnlySpan<PresenceParticle> particles, double width, double height, double scaling,
            byte red, byte green, byte blue, double opacity)
        {
            DrawnOpacity = opacity;
            Draws.Writer.TryWrite(opacity);
        }
        public void Present() { Visible = true; FramesPresented++; AfterPresent?.Invoke(); }
        public void Hide() => Visible = false;
        public void ReleaseDrawingResources() { }
        public void Dispose() => Disposed = true;
    }

    private sealed class Clock : IPresenceFrameScheduler
    {
        private readonly List<Request> requests = [];
        public TimeSpan Now { get; private set; }
        public IDisposable Schedule(TimeSpan delay, Action callback)
        {
            var request = new Request(Now + delay, callback);
            requests.Add(request);
            return request;
        }
        internal void Advance(TimeSpan elapsed)
        {
            var end = Now + elapsed;
            while (requests.FirstOrDefault(request => !request.Cancelled && request.Due <= end) is { } request)
            {
                Now = request.Due;
                request.Dispose();
                request.Callback();
            }
            Now = end;
        }
        private sealed class Request(TimeSpan due, Action callback) : IDisposable
        {
            internal TimeSpan Due { get; } = due;
            internal Action Callback { get; } = callback;
            internal bool Cancelled { get; private set; }
            public void Dispose() => Cancelled = true;
        }
    }
}

using System.ComponentModel;
using System.Runtime.InteropServices;

using AwesomeAssertions;

using Kora.Windows.Presentation;

namespace Kora.Windows.IntegrationTests.Presentation;

public sealed class WindowsPresenceWindowOrderTests
{
    [Fact]
    public void Current_visible_pair_is_raised_host_then_drawing_without_show_move_resize_or_activation()
    {
        var native = new Native();
        var order = new WindowsPresenceWindowOrder(native);
        order.Restore(() => new(10, 20, 1));
        native.Calls.Should().Equal((10, -1, 0x0213u), (20, -1, 0x0213u));
    }

    [Fact]
    public void Missing_hidden_or_minimized_pair_never_orders_either_window()
    {
        var native = new Native();
        var order = new WindowsPresenceWindowOrder(native);
        order.Restore(() => null);
        order.Restore(() => new(10, 0, 1));
        foreach (var window in new nint[] { 10, 20 })
        {
            var saved = native.Windows[window];
            native.Windows[window] = saved with { Visible = false };
            order.Restore(() => new(10, 20, 1));
            native.Windows[window] = saved with { Minimized = true };
            order.Restore(() => new(10, 20, 1));
            native.Windows[window] = saved;
        }
        native.Calls.Should().BeEmpty();
    }

    [Fact]
    public void Invalid_native_identity_fails_explicitly_before_either_ordering_call()
    {
        foreach (var invalid in new[]
        {
            new WindowsPresenceWindowOrder.WindowState(),
            Native.Drawing with { ProcessId = (uint)Environment.ProcessId + 1 },
            Native.Drawing with { ThreadId = 99 },
            Native.Drawing with { Owner = 30 },
            Native.Drawing with { Root = 10 },
        })
        {
            var native = new Native();
            native.Windows[20] = invalid;
            var restore = () => new WindowsPresenceWindowOrder(native).Restore(() => new(10, 20, 1));
            restore.Should().Throw<InvalidOperationException>();
            native.Calls.Should().BeEmpty();
        }
    }

    [Fact]
    public void Reentrant_admission_identity_or_generation_loss_after_host_suppresses_popup()
    {
        foreach (var next in new WindowsPresenceWindowOrder.WindowPair?[]
        {
            null, new(11, 20, 1), new(10, 21, 1), new(10, 20, 2),
        })
        {
            var native = new Native();
            WindowsPresenceWindowOrder.WindowPair? current = new(10, 20, 1);
            native.AfterPosition = () => current = next;
            new WindowsPresenceWindowOrder(native).Restore(() => current);
            native.Calls.Should().Equal((10, -1, 0x0213u));
        }
    }

    [Fact]
    public void Reentrant_native_hide_or_owner_change_is_rechecked_after_host()
    {
        var native = new Native();
        native.AfterPosition = () => native.Windows[20] = Native.Drawing with { Visible = false };
        new WindowsPresenceWindowOrder(native).Restore(() => new(10, 20, 1));
        native.Calls.Should().Equal((10, -1, 0x0213u));

        native = new Native();
        native.AfterPosition = () => native.Windows[20] = Native.Drawing with { Owner = 30 };
        var restore = () => new WindowsPresenceWindowOrder(native).Restore(() => new(10, 20, 1));
        restore.Should().Throw<InvalidOperationException>();
        native.Calls.Should().Equal((10, -1, 0x0213u));
    }

    [Fact]
    public void Native_failure_is_not_swallowed_and_never_uses_a_fallback_window()
    {
        var native = new Native { Error = 5 };
        var restore = () => new WindowsPresenceWindowOrder(native).Restore(() => new(10, 20, 1));
        restore.Should().Throw<Win32Exception>().Which.NativeErrorCode.Should().Be(5);
        native.Calls.Should().Equal((10, -1, 0x0213u));
    }

    [Fact]
    public void Failed_native_call_with_zero_last_error_never_reports_a_success_shaped_exception()
    {
        var native = new Native { Error = 0 };
        var restore = () => new WindowsPresenceWindowOrder(native).Restore(() => new(10, 20, 1));
        restore.Should().Throw<InvalidOperationException>().WithMessage("*could not confirm*");
        native.Calls.Should().Equal((10, -1, 0x0213u));
    }

    [Fact]
    public void Native_messages_ignore_nonordering_moves_and_accept_show_activation_and_order_changes()
    {
        var pointer = Marshal.AllocHGlobal(Marshal.SizeOf<WindowsPresenceWindowOrder.WindowPosition>());
        try
        {
            Marshal.StructureToPtr(new WindowsPresenceWindowOrder.WindowPosition { Flags = 0x0015 }, pointer, false);
            WindowsPresenceWindowOrder.IsOrderingMessage(0x0047, 0, pointer).Should().BeFalse();
            Marshal.StructureToPtr(new WindowsPresenceWindowOrder.WindowPosition { Flags = 0x0055 }, pointer, false);
            WindowsPresenceWindowOrder.IsOrderingMessage(0x0047, 0, pointer).Should().BeTrue();
            Marshal.StructureToPtr(new WindowsPresenceWindowOrder.WindowPosition { Flags = 0x0013 }, pointer, false);
            WindowsPresenceWindowOrder.IsOrderingMessage(0x0047, 0, pointer).Should().BeTrue();
            WindowsPresenceWindowOrder.IsOrderingMessage(0x0006, 1, 0).Should().BeTrue();
            WindowsPresenceWindowOrder.IsOrderingMessage(0x0006, 0, 0).Should().BeFalse();
            WindowsPresenceWindowOrder.IsOrderingMessage(0x0018, 1, 0).Should().BeTrue();
            WindowsPresenceWindowOrder.IsOrderingMessage(0x0018, 0, 0).Should().BeFalse();
            WindowsPresenceWindowOrder.IsOrderingMessage(0x0047, 0, 0).Should().BeFalse();
            WindowsPresenceWindowOrder.IsOrderingMessage(0x000F, 0, 0).Should().BeFalse();
        }
        finally { Marshal.FreeHGlobal(pointer); }
    }

    private sealed class Native : WindowsPresenceWindowOrder.INative
    {
        internal static WindowsPresenceWindowOrder.WindowState Drawing =>
            new(true, true, false, (uint)Environment.ProcessId, 42, 20, 10);

        internal Dictionary<nint, WindowsPresenceWindowOrder.WindowState> Windows { get; } = new()
        {
            [10] = new(true, true, false, (uint)Environment.ProcessId, 42, 10, 0),
            [20] = Drawing,
        };
        internal List<(nint Window, nint After, uint Flags)> Calls { get; } = [];
        internal Action? AfterPosition { get; set; }
        internal int? Error { get; init; }
        public uint CurrentThreadId => 42;
        public WindowsPresenceWindowOrder.WindowState Inspect(nint window) => Windows[window];
        public bool Position(nint window, nint after, uint flags, out int error)
        {
            Calls.Add((window, after, flags));
            error = Error ?? 0;
            if (Error.HasValue) { return false; }
            AfterPosition?.Invoke();
            return true;
        }
    }
}

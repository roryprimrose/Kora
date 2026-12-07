using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

using AwesomeAssertions;

using Kora.Core.Configuration;

namespace Kora.Windows.IntegrationTests;

public sealed partial class AdaptiveInteractionTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UnhandledEscapeUsesTheCurrentPreferenceAndHandledEscapeNeverHides(bool expanded)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.Run("select the first session");
            var window = f.Window!;
            window.ShowSessions(expanded, activate: false);
            await window.SessionView.Operation;
            f.Model.ComposerBody = "Unsent Escape regression";
            f.Model.ComposerBody.Should().Be("Unsent Escape regression");
            foreach (var mode in Enum.GetValues<EscapeHidesKoraMode>())
            {
                (await f.Native.Main.SetEscapeHidesKoraAsync(mode)).Should().BeTrue();
                window.ShowResponse();
                var handled = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape, Handled = true };
                window.RaiseEvent(handled);
                window.IsVisible.Should().BeTrue();
                var unhandled = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape };
                window.RaiseEvent(unhandled);
                var hides = mode == EscapeHidesKoraMode.Both
                    || mode == (expanded ? EscapeHidesKoraMode.Workbench : EscapeHidesKoraMode.ChatWindow);
                window.IsVisible.Should().Be(!hides);
                unhandled.Handled.Should().Be(hides);
                f.Model.ComposerBody.Should().Be("Unsent Escape regression");
                f.Admission.Calls.Should().Be(0);
            }
        });
    }

    [Fact]
    public async Task OpenModelDropdownConsumesEscapeBeforeTheWindowCanHide()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.Run("select the first session");
            (await f.Native.Main.SetEscapeHidesKoraAsync(EscapeHidesKoraMode.Both)).Should().BeTrue();
            var window = f.Window!;
            HeadlessSession.SetActivation(window, true);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var chip = window.SessionView.FindControl<ToggleButton>("ModelChip")!;
            chip.IsChecked = true;
            Dispatcher.UIThread.RunJobs();
            await window.SessionView.Operation;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var menu = window.SessionView.FindControl<Popup>("ModelMenu")!;
            menu.IsOpen.Should().BeTrue();
            window.SessionView.FindControl<TextBox>("ChatModelSearchBox")!.Focus().Should().BeTrue();
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            menu.IsOpen.Should().BeFalse();
            window.IsVisible.Should().BeTrue();
            f.Admission.Calls.Should().Be(0);
        });
    }
}

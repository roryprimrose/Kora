using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;

using AwesomeAssertions;

using Kora.Core.Hosting;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionLifecycleSidebarTests
{
    [Fact]
    public async Task Next_page_keeps_focus_the_user_moves_elsewhere_while_the_page_is_read()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            await f.Initialize();
            for (var index = 0; index < 30; index++)
            { await f.Native.Sessions.CreateAsync(new($"Paged conversation {index}"), RequestOrigin.LocalUi, f.Native.Token); }
            await SettleList(f);
            f.Window.Width = 490;
            f.Window.UpdateLayout();
            await f.Click("ToggleSessionSidebar");
            await SettleList(f);
            f.Model.HasNextSessionsPage.Should().BeTrue("the fixture has more sessions than one page holds");
            var next = f.View.FindControl<Button>("NextSessions")!;
            next.Focus(NavigationMethod.Tab).Should().BeTrue();

            f.Window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
            f.Window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
            f.View.Operation.IsCompleted.Should().BeFalse("the next page is still being read");
            var elsewhere = f.View.FindControl<Button>("NewConversation")!;
            elsewhere.Focus(NavigationMethod.Tab).Should().BeTrue("New conversation stays available while a page is read");
            await SettleList(f);

            f.View.Operation.IsCompleted.Should().BeTrue();
            f.Model.HasNextSessionsPage.Should().BeFalse("the second page is the last one");
            next.IsEffectivelyVisible.Should().BeFalse();
            elsewhere.IsFocused.Should().BeTrue("finishing the read does not take focus back from where the user moved it");
            f.Admission.Calls.Should().Be(0);
        });
    }
}

using Avalonia.Controls;
using Avalonia.Interactivity;

using AwesomeAssertions;

using Kora.Core.Hosting;
using Kora.Windows.IntegrationTests.Storage;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SessionPermissionNavigationCapturesOnlyTheOriginalSelectedSessionAndRetiresOnSwitch(bool primary)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var first = f.Request.SessionId;
            f.Request = InteractionStorageFixture.NewRequest();
            await f.AdmitAsync(newSession: true);
            await WindowsSqliteConversationTests.FinishInitial(f);
            await using var composition = new Composition(f);
            var model = composition.Model;
            Window window = primary
                ? new Window { Content = new SessionInteractionView { DataContext = model }, DataContext = model }
                : new ChatTestWindow(model);
            window.Show();
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single(row => row.Authority.SessionId == first));
                HostId<SessionIdentity>? opened = null;
                string? openedName = null;
                Func<bool>? admitted = null;
                model.InspectPermissionGrants = (target, name, eligibility) =>
                { opened = target; openedName = name; admitted = eligibility; };
                var chat = (SessionInteractionView)window.Content!;
                var button = chat.FindControl<Button>("ConversationPermissions")!;
                button.IsEnabled.Should().BeTrue();
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await chat.Operation;
                opened.Should().Be(first);
                openedName.Should().Be(model.Sessions.Single(row => row.Authority.SessionId == first)
                    .Metadata?.Name.Value ?? "Unnamed conversation");
                admitted.Should().NotBeNull();
                admitted!().Should().BeTrue();
                await model.SelectAsync(model.Sessions.Single(row => row.Authority.SessionId != first));
                admitted().Should().BeFalse();
                f.Count("scoped_grants").Should().Be(0);
                f.Count("host_questions").Should().Be(0);
            }
            finally { window.Close(); }
        });
    }
}

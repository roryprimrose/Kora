using Avalonia.Controls;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Hosting;
using Kora.Core.Conversation.SessionRouting;
using Kora.Core.Hosting;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionRoutingTests
{
    [Theory]
    [InlineData(OneOffDestination.NewChat, false, "New conversation")]
    [InlineData(OneOffDestination.QuickQuestions, true, "Quick questions")]
    public async Task IdleLastSelectedChatPreselectsNewAndOneOffNamesTheFreshChat(
        OneOffDestination oneOff, bool classifiedOneOff, string createdName)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture
            {
                AutoAllowAdvice = false, Match = SessionRouteMatch.NoMatch, OneOff = classifiedOneOff,
                VoiceRouting = new(30, 60, oneOff), Time = new OffsetTime(TimeSpan.FromHours(3)),
            };
            await f.Initialize(expanded: true);
            var opening = new TaskCompletionSource<SessionRoutingWindow>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var opened = Window.WindowOpenedEvent.AddClassHandler<SessionRoutingWindow>((view, _) => opening.TrySetResult(view));
            var last = new ForegroundConversationTarget(f.Second, static () => true);
            last.ReleaseForeground();
            var operation = f.Routing.RouteAsync("what is 5 miles in km", RequestOrigin.ActivatedVoice,
                static () => true, lastSelected: last);
            var window = await AwaitOpening(operation, opening.Task);
            var expectedNew = classifiedOneOff
                ? "New conversation named \"Quick questions\" (fresh session)" : "New conversation (fresh session)";
            var destinations = Find<ComboBox>(window, "RoutingDestinations");
            destinations.Items.Cast<object>().Select(item => item.ToString()).Should().Equal("1: Beta", expectedNew);
            destinations.SelectedItem!.ToString().Should().Be(expectedNew);
            var text = window.GetVisualDescendants().OfType<TextBlock>().Select(item => item.Text ?? string.Empty).ToArray();
            text.Should().Contain(item => item.Contains("A new conversation is proposed", StringComparison.Ordinal)
                && item.Contains("idle longer than your new-chat setting. It was last used 3 hours ago.", StringComparison.Ordinal)
                && item.Contains("one-off", StringComparison.Ordinal) == classifiedOneOff);
            f.Matches.Should().Be(1);
            Click(window, "RoutingSubmit");
            operation.IsCompleted.Should().BeFalse();
            f.Admission.Calls.Should().Be(0);
            await Choose(window);
            Click(window, "RoutingSubmit");
            var receipt = (await operation)!;
            receipt.Target.Metadata!.Name.Value.Should().Be(createdName);
            receipt.Target.Authority.SessionId.Should().NotBe(f.Second.Authority.SessionId);
            receipt.Submission.Message.Body.Should().Be("what is 5 miles in km");
            f.Admission.Calls.Should().Be(1);
        });
    }

    private sealed class OffsetTime(TimeSpan offset) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => System.GetUtcNow() + offset;
    }
}

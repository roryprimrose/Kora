using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Dependencies;
using Kora.Core.Dependencies;
using Kora.Core.Providers;
using Kora.Core.Tools;
using Kora.NativeUxFixture;
using Kora.Windows.IntegrationTests.Storage;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    [Fact]
    public async Task OrdinaryTimeoutDoesNotAppendHistoryAdviceForAnAnswerThatNeverArrived()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        await WindowsSqliteConversationTests.Submit(f, f.Request.SessionId, "earlier unavailable request");
        var adapter = new NoAnswerAdapter(true);
        await using var composed = new Composition(f, adapter: adapter);
        var model = composed.Model;
        await model.RefreshAsync();
        await model.SelectAsync(model.Sessions.Single());
        model.ComposerBody = "current request";
        await model.SubmitConversationAsync();
        adapter.Calls.Should().Be(1);
        model.ConversationStatus.Should().Be("The request timed out.");
        model.Close();
    }

    [Theory]
    [InlineData(false, "No answer was available. Open Activity and choose Read activity to check what happened.", "ReadActivity")]
    [InlineData(true, "The request timed out.", "CheckWork")]
    public async Task CompactNoAnswerRecoveryNamesTheWorkbenchRouteAndExpandedNamesActivity(bool timedOut, string expanded, string action)
    {
        const string shown = "Open Activity and choose";
        const string throughWorkbench = "Open the workbench, then open Activity and choose";
        await HeadlessSession.RunAsync(async () =>
        {
            using var native = new NativeUxFixtureSession(Path.GetFullPath("."), silentCaption: true);
            await native.InitializeAsync();
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var adapter = new NoAnswerAdapter(timedOut);
            await using var composed = new Composition(f, adapter: adapter);
            var model = composed.Model;
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            model.ComposerBody = "provider gave no answer";
            await model.SubmitConversationAsync();
            model.ComposerBody = "kept unsent text";
            adapter.Calls.Should().Be(1, model.ConversationStatus);
            var window = new ResponseWindow(native.Main);
            var presentation = new SessionsPresentationOwner(model);
            var requested = 0;
            native.Main.SessionsRequested += (_, _) => requested++;
            window.AttachSessions(model, presentation);
            window.ShowSessions(expanded: false);
            try
            {
                var view = window.SessionView;
                string[] Outcomes()
                {
                    window.UpdateLayout();
                    Dispatcher.UIThread.RunJobs();
                    return view.FindControl<ItemsControl>("ConversationMessageItems")!.GetVisualDescendants()
                        .OfType<TextBlock>().Where(block => block.Name is "MessageOutcome" && block.IsEffectivelyVisible)
                        .Select(block => block.Text!).ToArray();
                }

                view.IsCompactPresentation.Should().BeTrue();
                var status = model.ConversationStatus;
                if (timedOut) { status.Should().Be(expanded); }
                var statusLine = view.FindControl<TextBlock>("ConversationStatusMessage")!;
                string RoutedStatus() { window.UpdateLayout(); Dispatcher.UIThread.RunJobs(); return statusLine.Text!; }
                RoutedStatus().Should().Be(status.Replace(shown, throughWorkbench, StringComparison.Ordinal));
                view.FindControl<TabItem>("ActivityTab")!.IsVisible.Should().BeFalse();
                view.FindControl<Button>("ShowActivity")!.IsVisible.Should().BeFalse();
                var expand = window.FindControl<Button>("ExpandSessions")!;
                expand.IsEffectivelyVisible.Should().BeTrue();
                Avalonia.Automation.AutomationProperties.GetName(expand).Should().Be("Open the workbench");
                var compact = expanded.Replace(shown, throughWorkbench, StringComparison.Ordinal);
                Outcomes().Should().Equal(compact);

                expand.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                requested.Should().Be(1, "the button asks the window controller to open the workbench");
                window.ShowSessions(expanded: true);
                view.IsCompactPresentation.Should().BeFalse();
                RoutedStatus().Should().Be(status);
                model.ConversationStatus.Should().Be(status);
                Outcomes().Should().Equal(expanded);
                view.FindControl<TabItem>("ActivityTab")!.IsVisible.Should().BeTrue();
                view.FindControl<Button>("ShowActivity")!.IsEffectivelyVisible.Should().BeTrue();
                view.FindControl<Button>("ShowActivity")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                window.UpdateLayout();
                view.FindControl<Button>(action)!.IsEffectivelyVisible.Should().BeTrue();

                window.ShowSessions(expanded: false);
                Outcomes().Should().Equal(compact);
                RoutedStatus().Should().Be(status.Replace(shown, throughWorkbench, StringComparison.Ordinal));
                adapter.Calls.Should().Be(1, "showing recovery text never retries or starts work");
                model.ComposerBody.Should().Be("kept unsent text");
                await model.ReadConversationAsync();
                model.ConversationStatus.Should().NotBe(status);
                Outcomes().Should().Equal(compact);
                model.ShowsRunningConversationStatus.Should().BeFalse();
                model.RouteConversationStatus(status, Kora.Application.Presentation.ConversationActivityRoute.ThroughWorkbench)
                    .Should().Be(status, "a recovery sentence from an earlier status is never reworded");
            }
            finally
            {
                window.Close();
                await presentation.CloseOperation;
            }
        });
    }

    private sealed class NoAnswerAdapter(bool timedOut) : IModelTurnAdapter
    {
        internal int Calls { get; private set; }
        public Task<ModelProviderReply> RunAsync(ModelTurnProvenance provenance, ProviderProfileTuple? profile,
            ReadOnlyMemory<byte> context, Func<string, string, CancellationToken, ValueTask<CapabilityReply>> invokeTool,
            CancellationToken token)
        {
            Calls++;
            return Task.FromResult(timedOut
                ? new ModelProviderReply(ModelTurnOutcome.TimedOut, provenance.Selection, Reason: ModelTurnReason.DeadlineExceeded)
                : new ModelProviderReply(ModelTurnOutcome.Unavailable, provenance.Selection));
        }
    }
}

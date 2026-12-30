using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Core.Automations;
using Kora.Core.Dependencies;
using Kora.Core.Providers;
using Kora.Windows.IntegrationTests.Storage;

namespace Kora.Windows.IntegrationTests;

public sealed partial class AdaptiveInteractionTests
{
    [Theory]
    [InlineData(ModelProviderMode.LocalOnly, "On-device only")]
    [InlineData(ModelProviderMode.LocalFirst, "Prefer on-device")]
    [InlineData(ModelProviderMode.HostedPreferred, null)]
    public Task AutomationsReviewPinsTheConfirmedDefaultAndDelayWithoutSending(ModelProviderMode mode, string? blockedMode) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            f.Model.ComposerBody = "unsent text in the current chat";
            var defaults = new LocalProviderProfilePreferences(f.Native);
            var hosted = new ProviderProfileTuple(ProviderService.Copilot, new("account"), new(1),
                new("copilot-model"), new("effort"), new("window"));
            defaults.Save(new(ProviderService.Copilot, [hosted]));
            var service = new AutomationStore();
            var view = await OpenAutomations(f, service, defaults, mode);
            await ClickAutomation(view, "NewAutomation");
            view.FindControl<TextBlock>("ModelNotice")!.Text.Should().Contain("Retiring next month");
            var warning = view.FindControl<TextBlock>("ModeWarning")!;
            warning.IsVisible.Should().Be(blockedMode is not null);
            if (blockedMode is not null)
            {
                warning.Text.Should().Contain(blockedMode).And.Contain("can't send this prompt online automatically")
                    .And.Contain("Prefer online").And.Contain("all new sessions");
            }
            const string body = "Read the latest build report.\nList failures by project.";
            view.FindControl<TextBox>("AutomationName")!.Text = "Build report";
            view.FindControl<TextBox>("Prompt")!.Text = body;
            var delay = view.FindControl<TextBox>("Minutes")!;
            delay.Text = "0";
            await ClickAutomation(view, "Review");
            view.FindControl<StackPanel>("Confirmation")!.IsVisible.Should().BeFalse();
            delay.Text = "45";
            await ClickAutomation(view, "Review");
            view.FindControl<SelectableTextBlock>("ReviewText")!.Text.Should().Contain(body)
                .And.Contain("GitHub Copilot").And.Contain("online").And.Contain("locked");
            if (blockedMode is not null)
            { view.FindControl<TextBlock>("Consequence")!.Text.Should().Contain(warning.Text!); }
            service.Changes.Should().BeEmpty();
            defaults.Save(new(ProviderService.Local, []));
            var reviewed = service.Time.Now.AddMinutes(45);
            service.Time.Now = service.Time.Now.AddMinutes(1);
            await ClickAutomation(view, "Confirm");
            var change = service.Changes.Should().ContainSingle().Which;
            change.Action.Should().Be(AutomationAction.Create);
            change.ReviewedNextUtc.Should().Be(reviewed);
            change.Draft!.Schedule.OnceUtc.Should().Be(reviewed);
            change.Draft.Prompt.Should().Be(body);
            ProviderProfileRules.SameChoice(change.Draft.Model, hosted).Should().BeTrue();
            change.Draft.Model.ModelBinding.Should().NotBeNull();
            f.Model.ComposerBody.Should().Be("unsent text in the current chat");
            f.Admission.Calls.Should().Be(0);
        });

    [Fact]
    public Task AutomationsNeverReplaceAnUnavailableSavedAccountAndRejectAStaleReview() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            var defaults = new LocalProviderProfilePreferences(f.Native);
            var current = new ProviderProfileTuple(ProviderService.Local, new("account"), new(1),
                new("model"), new("effort"), new("window"));
            defaults.Save(new(ProviderService.Local, [current]));
            var service = new AutomationStore();
            var draft = new AutomationDraft("Morning", "Summarise today's builds.",
                new(AutomationFrequency.Weekdays, TimeZoneInfo.Utc.Id, LocalTime: new(9, 0)),
                current with { Account = new("old-account") });
            var saved = new AutomationEntry(Guid.NewGuid(), 17, draft, false, draft.Schedule.NextAfter(service.Time.Now), null, []);
            service.Set(saved);
            var view = await OpenAutomations(f, service, defaults);
            view.FindControl<TextBlock>("ModelIssue")!.Text.Should().Contain("account changed");
            await ClickAutomation(view, "ChangeModel");
            var model = view.FindControl<ComboBox>("Model")!;
            model.Items.Cast<ProviderCatalogueModel>().Select(item => item.Label).Should()
                .Equal("Synthetic next model", "Synthetic original model");
            model.SelectedItem.Should().BeNull();
            await ClickAutomation(view, "Review");
            view.FindControl<StackPanel>("Confirmation")!.IsVisible.Should().BeFalse();
            model.SelectedIndex = 0;
            view.FindControl<ComboBox>("Effort")!.SelectedIndex = 0;
            view.FindControl<ComboBox>("ContextSize")!.SelectedIndex = 0;
            await ClickAutomation(view, "Review");
            view.FindControl<StackPanel>("Confirmation")!.IsVisible.Should().BeTrue();
            f.Native.Access.SetOpen(true);
            await ClickAutomation(view, "Confirm");
            service.Changes.Should().BeEmpty();
            await ClickAutomation(view, "Review");
            await ClickAutomation(view, "Confirm");
            var change = service.Changes.Should().ContainSingle().Which;
            change.Action.Should().Be(AutomationAction.Edit);
            change.Id.Should().Be(saved.Id);
            change.Revision.Should().Be(17);
            change.Draft!.Schedule.Should().Be(draft.Schedule);
            change.Draft.Model.Model.Value.Should().Be("model-next");
            change.Draft.Model.Account.Should().Be(current.Account);
            change.Draft.Model.Reasoning.Value.Should().Be("effort-next");
            change.Draft.Model.Context.Value.Should().Be("window-next");
            f.Admission.Calls.Should().Be(0);
        });

    [Fact]
    public Task AutomationsShowMissedChoicesAndOpenOnlyTheRetainedRunFromHistory() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.SelectConversation();
            var service = new AutomationStore();
            var view = await OpenAutomations(f, service, new LocalProviderProfilePreferences(f.Native));
            var window = f.Window!;
            var session = f.Conversation.Authority.SessionId;
            f.Model.MarkAttention(session, SessionAttentionReason.Question);
            f.Model.MarkAttention(session, SessionAttentionReason.Approval);
            window.FindControl<Border>("SessionsAttentionCount")!.IsEffectivelyVisible.Should().BeTrue();
            AutomationProperties.GetName(window.FindControl<Button>("SessionsActivity")!)
                .Should().Be("Sessions: one conversation needs your attention");
            f.Model.ClearAttention(session, SessionAttentionReason.Question);
            f.Model.ClearAttention(session, SessionAttentionReason.Approval);
            window.FindControl<Border>("SessionsAttentionCount")!.IsEffectivelyVisible.Should().BeFalse();
            var due = service.Time.Now.AddMinutes(-31);
            var draft = new AutomationDraft("Daily", "Generate the report.",
                new(AutomationFrequency.Daily, TimeZoneInfo.Utc.Id, LocalTime: new(9, 0)),
                new(ProviderService.Local, new("account"), new(1), new("model"), new("effort"), new("window")));
            var target = f.Done!.Authority.SessionId;
            service.Set(new(Guid.NewGuid(), 5, draft, false, draft.Schedule.NextAfter(service.Time.Now), due,
                [new(due.AddDays(-1), AutomationRunStatus.Completed, target)]));
            Dispatcher.UIThread.RunJobs();
            await view.Operation;
            view.FindControl<Button>("Skip")!.Content.Should().Be("Skip");
            await ClickAutomation(view, "RunNow");
            await ClickAutomation(view, "Back");
            service.Changes.Should().BeEmpty();
            await ClickAutomation(view, "Skip");
            await ClickAutomation(view, "Confirm");
            var change = service.Changes.Should().ContainSingle().Which;
            change.Action.Should().Be(AutomationAction.Skip);
            change.Revision.Should().Be(5);
            window.UpdateLayout();
            var link = view.FindControl<ItemsControl>("History")!.GetVisualDescendants().OfType<Button>().Single();
            link.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await view.Operation;
            window.ActiveActivity.Should().Be(WorkbenchActivity.Sessions);
            f.Model.SelectedSessionRecord!.Authority.SessionId.Should().Be(target);
            f.Model.SelectedSessionRecord.Authority.IsActive.Should().BeFalse();
            f.Admission.Calls.Should().Be(0);
        });

    [Theory]
    [InlineData(1600)]
    [InlineData(480)]
    public Task AutomationsBodyStartsUnderTheHeadingIconAndStretchesToItsCap(double width) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            var service = new AutomationStore();
            var view = await OpenAutomations(f, service, new LocalProviderProfilePreferences(f.Native));
            var window = f.Window!;
            window.Width = width;
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var header = window.FindControl<Kora.Controls.WorkbenchPaneHeader>("PaneHeader")!;
            var badge = header.GetVisualDescendants().OfType<Border>().Single(border => border.Name is "Badge");
            var body = view.FindControl<StackPanel>("Body")!;
            var viewport = view.FindControl<ScrollViewer>("Viewport")!;
            var narrow = header.Bounds.Width < 460;
            narrow.Should().Be(width < 1000, "the case must exercise the intended header gutter");
            body.TranslatePoint(default, window)!.Value.X.Should().BeApproximately(badge.TranslatePoint(default, window)!.Value.X, 0.5);
            body.Bounds.Width.Should().BeApproximately(Math.Min(800, viewport.Bounds.Width - (narrow ? 24 : 60)), 0.5);
            body.Bounds.Width.Should().BeLessThanOrEqualTo(800, "the body is capped at 800 DIPs");
            view.FindControl<Button>("NewAutomation")!.IsEffectivelyVisible.Should().BeTrue();
        });

    private static async Task<AutomationsView> OpenAutomations(Fixture f, AutomationStore service,
        IProviderProfilePreferences defaults, ModelProviderMode mode = ModelProviderMode.LocalOnly)
    {
        var window = f.Window!;
        window.BindAutomationNavigation(() => window.ShowHostedView(WorkbenchActivity.Automations,
            new AutomationsView(window, f.Native.Main, service, f.Native.Access, defaults,
                new SessionsProviderProfileTests.CopilotChatCatalogue(service.Time, "Retiring next month."),
                () => mode, service.Time, f.Sessions.OpenAutomationRun)));
        window.FindControl<Button>("AutomationsActivity")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var view = window.PresentedHostedView.Should().BeOfType<AutomationsView>().Which;
        await view.Operation;
        return view;
    }

    private static async Task ClickAutomation(AutomationsView view, string name)
    {
        var button = view.FindControl<Button>(name)!;
        button.IsEffectivelyVisible.Should().BeTrue(name);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await view.Operation;
    }

    private sealed class AutomationStore : IAutomationService
    {
        private IReadOnlyList<AutomationEntry> entries = [];
        internal InteractionStorageFixture.Clock Time { get; } = new();
        internal List<AutomationChange> Changes { get; } = [];
        public event EventHandler? Changed;
        internal void Set(AutomationEntry entry)
        {
            entries = [entry];
            Changed?.Invoke(this, EventArgs.Empty);
        }
        public Task<IReadOnlyList<AutomationEntry>> ListAsync(CancellationToken cancellationToken) => Task.FromResult(entries);
        public Task<AutomationResult> ApplyAsync(AutomationChange change, CancellationToken cancellationToken)
        {
            Changes.Add(change);
            return Task.FromResult(new AutomationResult(true, "Saved."));
        }
    }
}

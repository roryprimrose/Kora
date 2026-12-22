using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Threading;

using AwesomeAssertions;

using Kora.Application.Diagnostics;
using Kora.Application.Hosting;
using Kora.Core.Hosting;
using Kora.Core.Storage;
using Kora.Windows.IntegrationTests.Storage;
using Kora.Windows.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class AdaptiveInteractionTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Startup_leaves_existing_chats_unread_until_navigation_and_cannot_replace_a_manual_selection(bool expanded)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            f.Sessions.ShowStartupWorkspace(expanded, static () => true);
            var window = f.Window!;
            await window.SessionView.AutomaticSelection;
            f.Model.HasSessionListPage.Should().BeFalse();
            f.Model.SelectedSessionRecord.Should().BeNull();
            f.Model.CanCompose.Should().BeFalse();

            await f.Run("show sessions");
            f.Window.Should().BeSameAs(window);
            var selected = f.Model.SelectedSessionRecord;
            selected.Should().NotBeNull();
            f.Model.CanCompose.Should().BeTrue();
            f.Model.ComposerBody = "keep this message";
            Action replace = () => f.Sessions.ShowStartupWorkspace(false, static () => true);
            replace.Should().Throw<InvalidOperationException>();
            window.IsExpanded.Should().BeTrue();
            f.Model.SelectedSessionRecord.Should().BeSameAs(selected);
            f.Model.ComposerBody.Should().Be("keep this message");
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Fact]
    public async Task AutomaticChatSelectionJoinsTheOpeningChatInsteadOfReenteringAfterItsListLoads()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            var create = f.Sessions.CreateInteraction!;
            Task? opening = null;
            Task? joined = null;
            f.Sessions.CreateInteraction = (model, owner) =>
            {
                var surface = create(model, owner);
                model.PropertyChanged += (_, args) =>
                {
                    if (joined is not null || args.PropertyName is not nameof(model.CanRead)
                        || !model.CanRead || !model.HasSessionListPage || model.SelectedSessionRecord is not null
                        || surface.SessionView.AutomaticSelection.IsCompleted) { return; }
                    opening = surface.SessionView.AutomaticSelection;
                    joined = surface.SessionView.OpenMostRecentChat();
                };
                return surface;
            };
            await f.Run("show sessions");
            joined.Should().NotBeNull("opening a chat loads its list before selecting the conversation");
            joined.Should().BeSameAs(opening, "the current opening owns both list loading and chat selection");
            await joined!;
            f.Model.SelectedSessionRecord.Should().NotBeNull();
            f.Model.CanCompose.Should().BeTrue();
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Fact]
    public async Task ExpandedChatOpensTheMostRecentChatAndHidesTheTitleOfAnEmptyConversation()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            var view = f.Window!.SessionView;
            f.Model.Sessions.Should().NotBeEmpty();
            f.Model.SelectedSessionRecord.Should().NotBeNull("listed sessions always have one chat open");
            f.Model.SelectedSessionRecord!.Authority.IsActive.Should().BeTrue();
            f.Model.ConversationMessages.Should().BeEmpty();
            view.FindControl<TextBlock>("ConversationHeading")!.IsEffectivelyVisible
                .Should().BeFalse("an empty conversation has no title; Sessions titles only the list");
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Fact]
    public async Task OnlyDoneChatsStartOneNewChatSoTheMessageBoxAcceptsInput()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        var access = new WindowsSqliteSessionWorkspaceTests.Access();
        var service = new SessionWorkspaceService(f.Store, new(f.Tasks), access, NullLogger<SessionWorkspaceService>.Instance);
        var done = await service.CreateAsync(new(SessionsViewModel.NewChatName), RequestOrigin.LocalUi, f.Token);
        foreach (var active in (await f.Store.ReadMetadataPageAsync(null, 25, f.Token)).Records.Where(row => row.Authority.IsActive))
        {
            await service.ChangeLifecycleAsync(active.Authority.SessionId, active.Authority.Generation, false,
                RequestOrigin.LocalUi, f.Token);
        }
        var admission = new NoAdmission();
        var conversation = new SessionConversationService(f.Store, f.Store, service, access, admission, f.Time,
            NullLogger<SessionConversationService>.Instance);
        var sink = new WindowsSqliteEvidenceSink(f.Paths);
        sink.Initialize();
        var model = new SessionsViewModel(service,
            new(new WindowsSqliteEvidenceReader(sink), access, f.Time, NullLogger<DurableEvidenceQuery>.Instance),
            access, NullLogger<SessionsViewModel>.Instance, conversation: conversation);
        try
        {
            await model.OpenMostRecentChatAsync();
            var created = model.SelectedSessionRecord!;
            created.Authority.SessionId.Should().NotBe(done.Authority.SessionId, "a Done chat cannot accept a message");
            created.Metadata!.Name.Value.Should().Be(SessionsViewModel.NewChatName);
            created.Authority.IsActive.Should().BeTrue();
            model.CanCompose.Should().BeTrue("a conversation that accepts messages is always open");
            model.HasConversationContent.Should().BeFalse();

            model.SessionFilter = SessionListFilter.Done;
            model.SelectedSessionRecord.Should().BeNull();
            await model.OpenMostRecentChatAsync();
            (await f.Store.ReadMetadataPageAsync(null, 25, f.Token)).Records
                .Count(entry => entry.Authority.IsActive).Should().Be(1, "once an Active chat exists none is created");
            admission.Calls.Should().Be(0);
        }
        finally { model.Close(); }
    }

    [Fact]
    public async Task RemovingTheSelectedChatOpensAnotherListedChat()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            var removed = f.Model.SelectedSessionRecord!;
            await f.Model.PreviewDispositionAsync();
            f.Model.CanConfirmDisposition.Should().BeTrue(f.Model.Status);
            await f.Model.ConfirmDispositionAsync();
            // The list reloads on its own after the removal, then the chat opens another listed session.
            for (var attempt = 0; attempt < 200 && f.Model.SelectedSessionRecord is null; attempt++)
            {
                Dispatcher.UIThread.RunJobs();
                await f.Model.ListReloadOperation;
                await f.Window!.SessionView.AutomaticSelection;
                await Task.Delay(10, TestContext.Current.CancellationToken);
            }
            f.Model.Sessions.Should().NotContain(row => row.Authority.SessionId == removed.Authority.SessionId);
            f.Model.SelectedSessionRecord.Should().NotBeNull("the reloaded list opens its most recently active chat");
            f.Model.SelectedSessionRecord!.Authority.SessionId.Should().NotBe(removed.Authority.SessionId);
            f.Model.Sessions.Should().Contain(f.Model.SelectedSessionRecord!);
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Fact]
    public async Task ChatTitleIsHiddenUntilTheFirstMessageNamesThePlaceholderChatInBothModes()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            var view = f.Window!.SessionView;
            view.FindControl<Button>("NewConversation")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await view.Operation;
            var created = f.Model.SelectedSessionRecord!;
            created.Metadata!.Name.Value.Should().Be(SessionsViewModel.NewChatName);
            var title = view.FindControl<TextBlock>("ConversationHeading")!;
            var switcherTitle = view.FindControl<TextBlock>("SessionSwitcherTitle")!;
            title.IsEffectivelyVisible.Should().BeFalse("an empty expanded conversation has no title");
            await f.Run("collapse conversation");
            f.Window.IsExpanded.Should().BeFalse();
            f.Model.SelectedSessionRecord.Should().Be(created);
            // Compact shows its title in the session switcher, which stays available without one.
            view.FindControl<ToggleButton>("SessionSwitcherButton")!.IsEffectivelyVisible.Should().BeTrue();
            switcherTitle.IsEffectivelyVisible.Should().BeFalse("an empty compact conversation has no title");
            title.IsEffectivelyVisible.Should().BeFalse("compact never shows the title twice");

            f.Admission.AllowUnavailable = true;
            const string body = "  Plan the trip to Paris\nwith hotel options";
            view.FindControl<TextBox>("SessionComposer")!.Text = body;
            view.FindControl<Button>("SubmitMessage")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await view.Operation;
            Dispatcher.UIThread.RunJobs();

            var named = await f.Native.Interactions.ReadMetadataAsync(created.Authority.SessionId, f.Native.Token);
            named.Metadata!.Name.Value.Should().Be("Plan the trip to Paris", "the first message names a placeholder chat durably");
            named.Authority.Should().Be(created.Authority);
            f.Model.SelectedSessionRecord.Should().Be(named);
            f.Model.Sessions.Should().Contain(named);
            f.Model.ConversationMessages.Should().ContainSingle(f.Model.ConversationStatus).Which.Body.Should().Be(body);
            switcherTitle.Text.Should().Be("Plan the trip to Paris");
            switcherTitle.IsEffectivelyVisible.Should().BeTrue();
            title.IsEffectivelyVisible.Should().BeFalse();
            f.Admission.Calls.Should().Be(1);

            f.Native.Main.ShowSessions();
            await f.Sessions.InteractionOperation;
            f.Window.IsExpanded.Should().BeTrue();
            f.Model.SelectedSessionRecord.Should().Be(named);
            title.Text.Should().Be("Plan the trip to Paris", "expanded and compact share the chat title");
            title.IsEffectivelyVisible.Should().BeTrue();
        });
    }

    [Theory]
    [InlineData("named")]
    [InlineData("credential")]
    public async Task FirstMessageNeverRenamesANamedChatOrUsesRejectedText(string scenario)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            var view = f.Window!.SessionView;
            if (scenario is "named") { await f.SelectConversation(); }
            else
            {
                view.FindControl<Button>("NewConversation")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await view.Operation;
            }
            var target = f.Model.SelectedSessionRecord!;
            f.Admission.AllowUnavailable = true;
            view.FindControl<TextBox>("SessionComposer")!.Text = scenario is "named" ? "Different first line"
                : "-----BEGIN PRIVATE KEY-----\n" + new string('A', 64) + "\n-----END PRIVATE KEY-----";
            view.FindControl<Button>("SubmitMessage")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await view.Operation;

            var current = await f.Native.Interactions.ReadMetadataAsync(target.Authority.SessionId, f.Native.Token);
            current.Should().Be(target, "only admitted text may replace a placeholder name");
            f.Model.SelectedSessionRecord.Should().Be(target);
        });
    }
}

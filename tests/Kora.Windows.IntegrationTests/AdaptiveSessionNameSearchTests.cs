using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

using AwesomeAssertions;

using Kora.Application.Dependencies;
using Kora.Application.Hosting;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;
using Kora.NativeUxFixture;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class AdaptiveSessionNameSearchTests
{
    [Theory]
    [InlineData(860, 75)]
    [InlineData(860, 200)]
    [InlineData(1200, 100)]
    public Task InlineClearRestoresSessionsAndRefocusesSearchWithoutSelectingOrSubmitting(int width, int percent) =>
        HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            await f.Initialize();
            using var typography = HeadlessTestApp.Typography.Bind(f.Native.Main);
            f.Native.Main.ReaderTextScalePercent = percent;
            await f.Native.Main.AppearanceUpdate;
            f.Window.Width = width;
            Dispatcher.UIThread.RunJobs();
            f.Window.UpdateLayout();
            if (!f.View.IsSessionSidebarPresented)
            {
                f.View.FindControl<Button>("ToggleSessionSidebar")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                f.Window.UpdateLayout();
            }
            f.Field.Focus().Should().BeTrue();
            var size = f.Field.Bounds.Size;
            var clear = f.Field.InnerRightContent.Should().BeOfType<Button>().Which;
            clear.IsVisible.Should().BeFalse();
            var selected = f.Model.SelectedSessionRecord;
            var ordinary = f.Model.Sessions.ToArray();
            f.Model.ComposerBody = "unsent";
            await f.Search("aFÉ s");
            f.Model.Sessions.Should().ContainSingle().Which.Authority.Should().Be(f.Second.Authority);
            SearchClearInteraction.Click(f.Window, f.Field, size, "Clear search");
            f.Model.Sessions.Should().Equal(ordinary);
            f.Field.Text = new string('w', 60);
            f.Window.UpdateLayout();
            f.Window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, "\t");
            f.Window.KeyRelease(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, "\t");
            clear.IsFocused.Should().BeTrue();
            f.Window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
            f.Window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
            await f.Model.ContentSearchOperation;
            f.Model.ContentQuery.Should().BeEmpty();
            f.Field.IsFocused.Should().BeTrue();
            f.View.FindControl<ToggleButton>("ToggleSessionSearch")!.IsChecked.Should().BeTrue();
            f.Model.Sessions.Should().Equal(ordinary);
            f.Model.SelectedSessionRecord.Should().Be(selected);
            f.Model.ComposerBody.Should().Be("unsent");
            f.Admission.Calls.Should().Be(0);
        });

    [Fact]
    public Task NativeSearchCombinesTitlesAndRetainedWordsWithoutAutomaticallyChangingTheConversation() =>
        HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            await f.Initialize();
            var selected = f.Model.SelectedSessionRecord;
            f.Model.ComposerBody = "current unsent";
            ControlAutomationPeer.CreatePeerForElement(f.Field)!.GetName().Should().Contain("titles").And.Contain("as you type");
            f.Field.IsFocused.Should().BeTrue();
            await f.Search("cafe\u0301");
            f.Model.Sessions.Select(row => row.Authority.SessionId).Should()
                .BeEquivalentTo([f.First.Authority.SessionId, f.Second.Authority.SessionId, f.Done.Authority.SessionId]);
            f.Model.SelectedSessionRecord.Should().Be(selected);
            f.Model.ComposerBody.Should().Be("current unsent");
            await f.Select(f.First.Authority.SessionId);
            f.Model.SelectedContentOccurrence!.Text.Should().Be("café first");
            f.Model.ContentMatchPosition.Should().Be("Match 1 of 1");
            f.Field.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
            await f.View.Operation;
            f.Model.SelectedSessionRecord!.Authority.Should().Be(f.First.Authority);
            await f.Search("SAME");
            f.Model.Sessions.Select(row => row.Authority.SessionId).Should()
                .BeEquivalentTo([f.First.Authority.SessionId, f.Second.Authority.SessionId]);
            f.Model.SelectedSessionRecord!.Authority.Should().Be(f.First.Authority);
            await f.Select(f.Second.Authority.SessionId);
            f.Model.SelectedListSession!.Authority.Should().Be(f.Second.Authority);
            f.Model.ConversationMessages.Should().ContainSingle().Which.Body.Should().Be("CAFÉ second");
            f.Model.SelectedContentOccurrence.Should().BeNull();
            f.Model.ContentMatchPosition.Should().BeEmpty();
            f.View.FindControl<Button>("NextContentMatch")!.IsEffectivelyVisible.Should().BeFalse();
            await f.Search(f.First.Authority.SessionId.Value.ToString("D"));
            f.Model.Sessions.Should().BeEmpty("session IDs are not search fields");
            f.Field.Focus().Should().BeTrue();
            f.Field.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape });
            f.Field.Text.Should().BeEmpty();
            f.Field.IsFocused.Should().BeTrue();
            f.Model.SelectedSessionRecord!.Authority.Should().Be(f.Second.Authority);
            f.Model.AutomaticSelectionSource.Should().BeNull();
            f.Admission.Calls.Should().Be(0);
        });

    [Fact]
    public Task NativeDoneResultRemainsReadOnlyAndCollapsingSearchClearsOnlyItsPrivateQuery() =>
        HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            await f.Initialize();
            f.Model.SessionFilter = SessionListFilter.Active;
            await f.Search("completed");
            f.Model.Sessions.Should().ContainSingle().Which.Authority.Should().Be(f.Done.Authority);
            await f.Select(f.Done.Authority.SessionId);
            f.Model.CanCompose.Should().BeFalse();
            f.Model.ContentMatchPosition.Should().Be("Match 1 of 1");
            f.View.FindControl<ToggleButton>("ToggleSessionSearch")!.IsChecked = false;
            f.Model.ContentQuery.Should().BeEmpty();
            f.Model.SelectedContentOccurrence.Should().BeNull();
            f.Model.SelectedSessionRecord!.Authority.Should().Be(f.Done.Authority);
            f.Model.SessionFilter.Should().Be(SessionListFilter.Active);
            (await f.Native.Interactions.ReadMetadataAsync(f.Done.Authority.SessionId, f.Native.Token))
                .Authority.Should().Be(f.Done.Authority);
            f.Admission.Calls.Should().Be(0);
        });

    [Theory]
    [InlineData("!")]
    [InlineData("oversized")]
    [InlineData("long-word")]
    public Task InvalidNativeQueryRemainsVisibleWithRedBorderAndEscapeDoesNotCloseTheConversation(string query) =>
        HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            await f.Initialize();
            await f.Search("café");
            await f.Select(f.First.Authority.SessionId);
            var selected = f.Model.SelectedSessionRecord;
            f.Model.ComposerBody = "first unsent";
            query = string.Equals(query, "oversized", StringComparison.Ordinal) ? new string('x', 257)
                : string.Equals(query, "long-word", StringComparison.Ordinal) ? new string('x', 65) : query;
            f.Field.Text = query;
            Dispatcher.UIThread.RunJobs();
            f.Model.ContentQuery.Should().Be(query);
            f.Field.Text.Should().Be(query);
            f.Field.Classes.Should().Contain("invalid");
            f.Model.Sessions.Should().BeEmpty();
            f.Model.SelectedSessionRecord.Should().Be(selected);
            f.Model.ComposerBody.Should().Be("first unsent");
            f.Model.ContentSearchStatus.Should().Contain("Enter up to");
            var escape = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape };
            f.Field.RaiseEvent(escape);
            escape.Handled.Should().BeTrue();
            f.Field.Text.Should().BeEmpty();
            f.Window.IsVisible.Should().BeTrue();
            f.Model.SelectedSessionRecord.Should().Be(selected);
            f.Admission.Calls.Should().Be(0);
        });

    [Fact]
    public Task NativePrivacyClosureClearsSearchAndUnsentTextWithoutTransferringASelection() =>
        HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            await f.Initialize();
            await f.Search("café");
            await f.Select(f.First.Authority.SessionId);
            f.Model.ComposerBody = "private unsent";
            f.Native.Main.CloseForObservedPrivacyEvent("Synthetic search privacy closure", hidePresentation: true);
            await f.Native.Main.PrivacyClosureTask;
            f.Model.ContentQuery.Should().BeEmpty();
            f.Model.Sessions.Should().BeEmpty();
            f.Model.SelectedContentOccurrence.Should().BeNull();
            f.Model.SelectedSessionRecord.Should().BeNull();
            f.Model.ComposerBody.Should().BeEmpty();
            f.Model.HasUnsentMessages.Should().BeFalse();
            f.Admission.Calls.Should().Be(0);
        });

    private sealed class Fixture : IAsyncDisposable
    {
        internal NativeUxFixtureSession Native { get; } = new(Path.GetFullPath("."), silentCaption: true);
        internal Admission Admission { get; } = new();
        internal SessionsWindowController Sessions { get; private set; } = null!;
        private ResponseWindowController? responses;
        private WorkspaceSurfaceCommandController? commands;
        internal ResponseWindow Window { get; private set; } = null!;
        internal SessionInteractionView View => Window.SessionView;
        internal TextBox Field => View.FindControl<TextBox>("ContentQuery")!;
        internal SessionsViewModel Model => (SessionsViewModel)View.DataContext!;
        internal SessionWorkspaceEntry First { get; private set; } = null!;
        internal SessionWorkspaceEntry Second { get; private set; } = null!;
        internal SessionWorkspaceEntry Done { get; private set; } = null!;

        internal async Task Initialize()
        {
            await Native.InitializeAsync();
            Native.Main.HostedModelsEnabled = true;
            await Native.Main.PreferenceUpdate;
            First = await Native.Sessions.CreateAsync(new("Same name"), RequestOrigin.LocalUi, Native.Token);
            Second = await Native.Sessions.CreateAsync(new("Same name"), RequestOrigin.LocalUi, Native.Token);
            await Retain(First, "café first");
            await Retain(Second, "CAFÉ second");
            var done = await Native.Sessions.CreateAsync(new("Completed conversation"), RequestOrigin.LocalUi, Native.Token);
            await Retain(done, "café completed");
            var authority = await Native.Sessions.ChangeLifecycleAsync(done.Authority.SessionId, done.Authority.Generation,
                false, RequestOrigin.LocalUi, Native.Token);
            Done = done with { Authority = authority };
            await Native.Sessions.CreateAsync(new("unrelated"), RequestOrigin.LocalUi, Native.Token);
            var conversation = new SessionConversationService(Native.Interactions, Native.Interactions, Native.Sessions,
                Native.Access, Admission, TimeProvider.System, NullLogger<SessionConversationService>.Instance);
            responses = new(Native.Main, NullLogger<ResponseWindowController>.Instance);
            Sessions = new(Native.Main, Native.Sessions, Native.Evidence, Native.Access,
                NullLogger<SessionsViewModel>.Instance, conversation: conversation);
            Sessions.CreateInteraction = (model, owner) => Window = responses.PrepareSessions(model, owner);
            Sessions.Bind();
            commands = new(Native.Main, Native.Access, Sessions);
            commands.Bind();
            Native.Main.CommandText = "show sessions";
            await Native.Main.RunTypedCommand.ExecuteAsync();
            Dispatcher.UIThread.RunJobs();
            View.FindControl<ToggleButton>("ToggleSessionSearch")!.IsChecked = true;
            Window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
        }

        private async Task Retain(SessionWorkspaceEntry target, string body)
        {
            var request = new HostRequest(new(Guid.NewGuid()), target.Authority.SessionId, new(Guid.NewGuid()), RequestOrigin.LocalUi);
            using var root = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
            await Native.Interactions.RetainConversationMessageAsync(request, target.Authority.Generation,
                target.Metadata!.Revision.Value, body, static () => true, Native.Token);
            await Native.Interactions.CompleteConversationSubmissionAsync(request, ModelTurnOutcome.Unavailable,
                ModelTurnReason.UnregisteredModel, static () => true, Native.Token);
        }
        internal async Task Search(string query)
        {
            Field.Text = query;
            Dispatcher.UIThread.RunJobs();
            await Model.ContentSearchOperation;
            Dispatcher.UIThread.RunJobs();
        }
        internal async Task Select(HostId<SessionIdentity> session)
        {
            var entry = Model.Sessions.Single(row => row.Authority.SessionId == session);
            View.SessionListFor(entry).SelectedItem = entry;
            await View.Operation;
        }
        public async ValueTask DisposeAsync()
        {
            commands?.Dispose();
            Sessions?.Dispose();
            responses?.Dispose();
            await Native.DisposeAsync();
        }
    }

    private sealed class Admission : IModelTurnAdmission
    {
        internal int Calls { get; private set; }
        public bool IsQuiescent => true;
        public Task<ModelTurnAdmission> AdmitAsync(ModelTurnChoice choice, ModelContextEnvelope context,
            ModelHandoffReview? review, CancellationToken token)
        {
            Calls++;
            return Task.FromResult(new ModelTurnAdmission(new(ModelTurnOutcome.Unavailable, ModelTurnReason.GenerationNotEnabled)));
        }
    }
}

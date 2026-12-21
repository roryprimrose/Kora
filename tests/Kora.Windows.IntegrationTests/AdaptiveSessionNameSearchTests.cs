using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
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
    [Fact]
    public Task NativeGenericSearchUsesRetainedWordsNotNamesAndNeverAutomaticallyChangesTheConversation() =>
        HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            await f.Initialize();
            var selected = f.Model.SelectedSessionRecord;
            f.Model.ComposerBody = "current unsent";
            ControlAutomationPeer.CreatePeerForElement(f.Field)!.GetName().Should().Contain("as you type");
            f.Field.Focus().Should().BeTrue();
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
            await f.Search("Same name");
            f.Model.Sessions.Should().BeEmpty("session metadata is not retained conversation content");
            f.Model.SelectedSessionRecord!.Authority.Should().Be(f.First.Authority);
            await f.Click("ClearContentSearch");
            f.Field.Text.Should().BeEmpty();
            f.Field.IsFocused.Should().BeTrue();
            f.Model.SelectedSessionRecord!.Authority.Should().Be(f.First.Authority);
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
            Sessions.CreateInteraction = (model, owner) => Window = responses.PrepareSessions(model, owner, Sessions.Open);
            Sessions.Bind();
            commands = new(Native.Main, Native.Access, Sessions);
            commands.Bind();
            Native.Main.CommandText = "show sessions";
            await Native.Main.RunTypedCommand.ExecuteAsync();
            Dispatcher.UIThread.RunJobs();
            View.FindControl<ToggleButton>("ToggleSessionSearch")!.IsChecked = true;
            Window.UpdateLayout();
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
        internal async Task Click(string name)
        {
            View.FindControl<Button>(name)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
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

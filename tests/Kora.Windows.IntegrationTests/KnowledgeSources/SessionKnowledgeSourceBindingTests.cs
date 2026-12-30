using AwesomeAssertions;
using System.Text.Json;
using System.Reflection;
using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kora.Application.Hosting;
using Kora.Application.Infrastructure;
using Kora.Application.KnowledgeSources;
using Kora.Application.ViewModels;
using Kora.Application.Context;
using Kora.Application.Dependencies;
using Kora.Core.Context;
using Kora.Core.Dependencies;
using Kora.KnowledgeSources;
using Kora.NativeUxFixture;
using Kora.Windows.Context;
using Kora.Windows.KnowledgeSources;
using Microsoft.Extensions.Logging.Abstractions;
using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.KnowledgeSources;
using Kora.Core.Storage;
using Kora.Windows.IntegrationTests.Storage;

namespace Kora.Windows.IntegrationTests.KnowledgeSources;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class SessionKnowledgeSourceBindingTests
{
    [Theory]
    [InlineData(RequestOrigin.LocalUi)]
    [InlineData(RequestOrigin.ActivatedVoice)]
    public Task ExactOpenerSelectsActiveConversationWithoutLinkingReadingOrAnswering(RequestOrigin origin) =>
        HeadlessSession.RunAsync(async () =>
        {
            await using var native = new NativeUxFixtureSession(OwnedStorageFixture.ScratchParent(), syntheticVoice: true);
            await native.InitializeAsync();
            native.Main.BindClipboardOwnershipGate(static () => true);
            await HostRequestRunner.RunAsync(origin, async () =>
            {
                var target = await native.Sessions.CreateAsync(new("Opener conversation"), origin, native.Token);
                var retention = await native.Interactions.ReadRetentionAsync(target.Authority.SessionId, native.Token);
                var parent = new Window();
                parent.Show();
                var sources = new SessionKnowledgeSourceController(native.Main, () => parent,
                    () => SourceWorkflow(native), native.Time);
                await using var sessions = new SessionsWindowController(native.Main, native.Sessions, native.Evidence,
                    native.Access, NullLogger<SessionsViewModel>.Instance, knowledgeSources: sources);
                sessions.Bind();
                Window? shown = null;
                ResponseWindow? workspace = null;
                using var notification = Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) =>
                {
                    if (window.Title is "Knowledge source for this conversation") { shown = window; }
                    if (window is ResponseWindow selected) { workspace = selected; }
                });
                sessions.Open();
                string? readback = null;
                try
                {
                    await ((ISessionKnowledgeSourceOpener)sessions).OpenAsync(target.Authority.SessionId, origin, () => true,
                        (text, current, _) =>
                        {
                            current().Should().BeTrue();
                            readback = text;
                            return Task.CompletedTask;
                        }, native.Token);
                    shown.Should().NotBeNull();
                    var model = (SessionsViewModel)workspace!.SessionView.DataContext!;
                    model.SelectedSessionRecord.Should().Be(target);
                    shown!.ShowActivated.Should().Be(origin != RequestOrigin.ActivatedVoice);
                    if (origin == RequestOrigin.ActivatedVoice)
                    { readback.Should().Contain("Opener conversation").And.Contain("No source will be linked or read"); }
                    else { readback.Should().BeNull(); }
                    (await native.Interactions.ReadBinding(target.Authority.SessionId, native.Token)).Should().BeNull();
                    (await native.Interactions.ReadRetentionAsync(target.Authority.SessionId, native.Token)).Should().Be(retention);
                    (await native.Interactions.ReadConversationPageAsync(target.Authority.SessionId, null, 25, native.Token))
                        .Messages.Should().BeEmpty();
                    sources.Close();
                    await sessions.KnowledgeSourceOperation;
                }
                finally
                {
                    sources.Close();
                    await sessions.KnowledgeSourceOperation;
                    workspace?.Close();
                    parent.Close();
                }
            });
        });

    [Theory]
    [InlineData("unknown")]
    [InlineData("done")]
    [InlineData("foreign")]
    [InlineData("hidden")]
    [InlineData("privacy")]
    [InlineData("late-hide")]
    [InlineData("late-done")]
    [InlineData("readback")]
    public Task ExactOpenerRefusesUnavailableSessionsAndRevocationBeforePresentation(string boundary) =>
        HeadlessSession.RunAsync(async () =>
        {
            await using var native = new NativeUxFixtureSession(OwnedStorageFixture.ScratchParent(), syntheticVoice: true);
            await native.InitializeAsync();
            await using var foreign = boundary is "foreign"
                ? new NativeUxFixtureSession(OwnedStorageFixture.ScratchParent(), syntheticVoice: true) : null;
            if (foreign is not null) { await foreign.InitializeAsync(); }
            native.Main.BindClipboardOwnershipGate(static () => true);
            await HostRequestRunner.RunAsync(RequestOrigin.ActivatedVoice, async () =>
            {
                var target = await native.Sessions.CreateAsync(new("Original opener target"), RequestOrigin.ActivatedVoice, native.Token);
                if (boundary is "done")
                { await native.Sessions.ChangeLifecycleAsync(target.Authority.SessionId, target.Authority.Generation,
                    false, RequestOrigin.ActivatedVoice, native.Token); }
                var parent = new Window();
                parent.Show();
                var sources = new SessionKnowledgeSourceController(native.Main, () => parent,
                    () => SourceWorkflow(native), native.Time);
                await using var sessions = new SessionsWindowController(native.Main, native.Sessions, native.Evidence,
                    native.Access, NullLogger<SessionsViewModel>.Instance, knowledgeSources: sources);
                sessions.Bind();
                var shown = 0;
                ResponseWindow? workspace = null;
                using var notification = Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) =>
                {
                    if (window.Title is "Knowledge source for this conversation") { shown++; }
                    if (window is ResponseWindow selected) { workspace = selected; }
                });
                if (boundary is not "hidden") { sessions.Open(); }
                if (boundary is "privacy") { native.Access.SetOpen(false); }
                var id = boundary is "unknown" ? new HostId<SessionIdentity>(Guid.NewGuid())
                    : foreign is not null
                        ? (await foreign.Sessions.CreateAsync(new("Other instance"), RequestOrigin.ActivatedVoice, foreign.Token)).Authority.SessionId
                        : target.Authority.SessionId;
                try
                {
                    await FluentActions.Awaiting(() => ((ISessionKnowledgeSourceOpener)sessions).OpenAsync(id,
                        RequestOrigin.ActivatedVoice, () => true, async (_, current, _) =>
                        {
                            current().Should().BeTrue();
                            if (boundary is "late-hide") { workspace!.Hide(); }
                            if (boundary is "late-done")
                            { await native.Sessions.ChangeLifecycleAsync(target.Authority.SessionId, target.Authority.Generation,
                                false, RequestOrigin.ActivatedVoice, native.Token); }
                            if (boundary is "readback") { throw new InvalidOperationException("Readback unavailable."); }
                        }, native.Token)).Should().ThrowAsync<Exception>();
                    shown.Should().Be(0);
                    (await native.Interactions.ReadBinding(target.Authority.SessionId, native.Token)).Should().BeNull();
                    (await native.Interactions.ReadConversationPageAsync(target.Authority.SessionId, null, 25, native.Token))
                        .Messages.Should().BeEmpty();
                }
                finally
                {
                    sources.Close();
                    await sessions.KnowledgeSourceOperation;
                    workspace?.Close();
                    parent.Close();
                }
            });
        });

    [Fact]
    public Task ChatMenuOpensTheSourceWindowOverSessionsWhilePresenceIsHidden() =>
        HeadlessSession.RunAsync(async () =>
        {
            await using var native = new NativeUxFixtureSession(OwnedStorageFixture.ScratchParent());
            await native.InitializeAsync();
            native.Main.BindClipboardOwnershipGate(static () => true);
            await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, async () =>
            {
                var target = await native.Sessions.CreateAsync(new("Menu conversation"), RequestOrigin.LocalUi, native.Token);
                var retention = await native.Interactions.ReadRetentionAsync(target.Authority.SessionId, native.Token);
                // Production owns this controller with the presence window, which is hidden while Sessions is expanded.
                var presence = new Window();
                var admission = new ForbiddenAdmission();
                await using var conversation = new SessionConversationService(native.Interactions, native.Interactions,
                    native.Sessions, native.Access, admission, native.Time, NullLogger<SessionConversationService>.Instance);
                var sources = new SessionKnowledgeSourceController(native.Main, () => presence,
                    () => SourceWorkflow(native), native.Time);
                await using var sessions = new SessionsWindowController(native.Main, native.Sessions, native.Evidence,
                    native.Access, NullLogger<SessionsViewModel>.Instance, conversation: conversation, knowledgeSources: sources);
                sessions.Bind();
                var shown = new TaskCompletionSource<Window>(TaskCreationOptions.RunContinuationsAsynchronously);
                ResponseWindow? workspace = null;
                using var notification = Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) =>
                {
                    if (window.Title is SessionKnowledgeSourceController.WindowTitle) { shown.TrySetResult(window); }
                    if (window is ResponseWindow selected) { workspace = selected; }
                });
                sessions.Open();
                var chat = workspace!.SessionView;
                var model = (SessionsViewModel)chat.DataContext!;
                try
                {
                    await model.SelectExactAsync(target.Authority.SessionId, static () => true, native.Token);
                    await model.ReadConversationAsync();
                    model.ComposerBody = "unsent question";
                    Dispatcher.UIThread.RunJobs();
                    model.CanCompose.Should().BeTrue(model.ConversationStatus);

                    await model.OpenKnowledgeSourceAsync(static () => true, presence);
                    model.Status.Should().Be(SessionsViewModel.KnowledgeSourceSurfaceHidden);
                    shown.Task.IsCompleted.Should().BeFalse();
                    model.SelectedSessionRecord.Should().Be(target);

                    chat.FindControl<ToggleButton>("ChatMenuButton")!.IsChecked = true;
                    Dispatcher.UIThread.RunJobs();
                    var button = chat.FindControl<Button>("ConversationKnowledgeSource")!;
                    foreach (var group in button.GetLogicalAncestors().OfType<Expander>()) { group.IsExpanded = true; }
                    Dispatcher.UIThread.RunJobs();
                    button.IsEffectivelyVisible.Should().BeTrue();
                    button.IsEffectivelyEnabled.Should().BeTrue();
                    button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    var window = await shown.Task.WaitAsync(TimeSpan.FromSeconds(30), native.Token);

                    window.Owner.Should().BeSameAs(workspace);
                    window.IsVisible.Should().BeTrue();
                    window.GetVisualDescendants().OfType<TextBlock>().Select(item => item.Text)
                        .Should().Contain(text => text != null && text.Contains("Menu conversation", StringComparison.Ordinal));
                    chat.Operation.IsCompleted.Should().BeFalse();
                    model.SelectedSessionRecord.Should().Be(target);
                    model.ComposerBody.Should().Be("unsent question");
                    (await native.Interactions.ReadBinding(target.Authority.SessionId, native.Token)).Should().BeNull();
                    (await native.Interactions.ReadRetentionAsync(target.Authority.SessionId, native.Token)).Should().Be(retention);
                    (await native.Interactions.ReadConversationPageAsync(target.Authority.SessionId, null, 25, native.Token))
                        .Messages.Should().BeEmpty();
                    sources.Close();
                    await chat.Operation;
                    model.SelectedSessionRecord.Should().Be(target);
                    model.ComposerBody.Should().Be("unsent question");
                    admission.Calls.Should().Be(0);
                }
                finally
                {
                    sources.Close();
                    await chat.Operation;
                    workspace?.Close();
                    presence.Close();
                }
            });
        });

    private sealed class ForbiddenAdmission : IModelTurnAdmission
    {
        internal int Calls { get; private set; }
        public bool IsQuiescent => true;
        public Task<ModelTurnAdmission> AdmitAsync(ModelTurnChoice choice, ModelContextEnvelope context,
            ModelHandoffReview? review, CancellationToken token)
        {
            Calls++;
            throw new InvalidOperationException("Opening the knowledge source window must not ask a model.");
        }
    }

    private static SessionKnowledgeSourceWorkflow SourceWorkflow(NativeUxFixtureSession native)
    {
        var store = new WindowsKnowledgeSourceStore(native);
        var manager = new KnowledgeSourceManager(new WindowsLocalFileInspector(native), store, native.Audit, native.Time);
        var answers = new KnowledgeSourceAnswerWorkflow(manager, new LocalFileLexicalRetrieval(), LocalSourceUsePolicy.Instance,
            new NoAnswerRunner(), native.Audit, native.Time, NullLogger<KnowledgeSourceAnswerWorkflow>.Instance);
        return new(native.Sessions, manager, store, answers, native.Time);
    }

    [Fact]
    public Task OpenWindowVoiceReviewSharesNativeConfirmationAndRetiresOnClose() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var listener = new ActivityListener
            {
                ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
                Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            };
            ActivitySource.AddActivityListener(listener);
            await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, async () =>
            {
                await using var native = new NativeUxFixtureSession(OwnedStorageFixture.ScratchParent());
                await native.InitializeAsync();
                native.Main.BindClipboardOwnershipGate(static () => true);
                using var originals = new OwnedStorageFixture();
                await File.WriteAllTextAsync(Path.Combine(originals.LocalRoot, "notes.md"), "private document content", native.Token);
                var store = new WindowsKnowledgeSourceStore(native);
                await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, async () =>
                {
                    using var registration = new KnowledgeSourceManager(new WindowsLocalFileInspector(native), store, native.Audit, native.Time);
                    var review = await registration.ReviewAsync("Team notes", originals.LocalRoot, null, () => true, native.Token);
                    var captured = await registration.CaptureAsync(review.ReviewId, () => true, native.Token);
                    await registration.PublishAsync(captured, () => true, native.Token);
                });
                var source = (await store.ListAsync(native.Token)).Single();
                var revision = await store.ReadAsync(source, native.Token);
                var target = await native.Sessions.CreateAsync(new("Alpha conversation"), RequestOrigin.LocalUi, native.Token);
                SessionKnowledgeSourceWorkflow Workflow()
                {
                    var manager = new KnowledgeSourceManager(new WindowsLocalFileInspector(native), store, native.Audit, native.Time);
                    var answers = new KnowledgeSourceAnswerWorkflow(manager, new LocalFileLexicalRetrieval(), LocalSourceUsePolicy.Instance,
                        new NoAnswerRunner(), native.Audit, native.Time, NullLogger<KnowledgeSourceAnswerWorkflow>.Instance);
                    return new(native.Sessions, manager, store, answers, native.Time);
                }
                var parent = new Window();
                parent.Show();
                var controller = new SessionKnowledgeSourceController(native.Main, () => parent, Workflow, native.Time);
                var shown = new TaskCompletionSource<Window>(TaskCreationOptions.RunContinuationsAsynchronously);
                using var notification = Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) =>
                {
                    if (window.Title is "Knowledge source for this conversation") { shown.TrySetResult(window); }
                });
                var opening = controller.OpenAsync(target, () => true, native.Token);
                try
                {
                    var window = await shown.Task.WaitAsync(TimeSpan.FromSeconds(30), native.Token);
                    // Capture the production registration only; all operations below use its public contract.
                    var field = typeof(MainViewModel).GetField("knowledgeSourceLinkVoiceTargets", BindingFlags.NonPublic | BindingFlags.Instance)!;
                    var targets = (HashSet<IKnowledgeSourceLinkVoiceTarget>)field.GetValue(native.Main)!;
                    var voice = targets.Single();
                    await HostRequestRunner.RunAsync(RequestOrigin.ActivatedVoice, async () =>
                    {
                        var text = await voice.PrepareVoiceReviewAsync(new(KnowledgeSourceLinkVoiceCommand.Operation.ReviewLink, "Team notes"),
                            () => true, native.Token);
                        text.Should().Contain("Alpha conversation").And.Contain("Team notes").And.Contain(originals.LocalRoot)
                            .And.Contain("1 files").And.Contain(source.Version.ToString(System.Globalization.CultureInfo.InvariantCulture))
                            .And.Contain(revision.Reference.RevisionId.ToString()).And.NotContain("private document content");
                        await FluentActions.Awaiting(() => voice.ConfirmVoiceReviewAsync(KnowledgeSourceLinkVoiceCommand.Operation.ConfirmLink,
                            native.Token)).Should().ThrowAsync<InvalidOperationException>();
                        (await native.Interactions.ReadBinding(target.Authority.SessionId, native.Token)).Should().BeNull();
                        voice.CompleteVoiceReadback();
                    });
                    window.UpdateLayout();
                    var link = window.GetVisualDescendants().OfType<Button>().Single(button => button.Content is "Link source");
                    await ((AsyncCommand)link.Command!).ExecuteAsync();
                    (await native.Interactions.ReadBinding(target.Authority.SessionId, native.Token))!.Source.Should().Be(revision.Reference);
                    await HostRequestRunner.RunAsync(RequestOrigin.ActivatedVoice, async () =>
                    {
                        var text = await voice.PrepareVoiceReviewAsync(new(KnowledgeSourceLinkVoiceCommand.Operation.ReviewUnlink),
                            () => true, native.Token);
                        text.Should().Contain("Only the link is removed").And.Contain("Alpha conversation");
                        voice.CompleteVoiceReadback();
                    });
                    await HostRequestRunner.RunAsync(RequestOrigin.ActivatedVoice,
                        () => voice.ConfirmVoiceReviewAsync(KnowledgeSourceLinkVoiceCommand.Operation.ConfirmUnlink, native.Token));
                    (await native.Interactions.ReadBinding(target.Authority.SessionId, native.Token)).Should().BeNull();
                    controller.Close();
                    await opening;
                    targets.Should().BeEmpty();
                    voice.IsCurrent.Should().BeFalse();
                    (await store.ReadAsync(source, native.Token)).Reference.Should().Be(revision.Reference);
                }
                finally { controller.Close(); await opening; parent.Close(); }
            });
        });

    [Fact]
    public Task WindowShowsOnlyActionsForCurrentLinkStateWithoutReadingOrAsking() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var listener = new ActivityListener
            {
                ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
                Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            };
            ActivitySource.AddActivityListener(listener);
            await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, async () =>
            {
                await using var native = new NativeUxFixtureSession(OwnedStorageFixture.ScratchParent());
                await native.InitializeAsync();
                native.Main.BindClipboardOwnershipGate(static () => true);
                using var originals = new OwnedStorageFixture();
                await File.WriteAllTextAsync(Path.Combine(originals.LocalRoot, "notes.md"), "private document content", native.Token);
                var store = new WindowsKnowledgeSourceStore(native);
                using var registration = new KnowledgeSourceManager(new WindowsLocalFileInspector(native), store, native.Audit, native.Time);
                var review = await registration.ReviewAsync("Team notes", originals.LocalRoot, null, () => true, native.Token);
                var captured = await registration.CaptureAsync(review.ReviewId, () => true, native.Token);
                await registration.PublishAsync(captured, () => true, native.Token);
                var target = await native.Sessions.CreateAsync(new("Alpha conversation"), RequestOrigin.LocalUi, native.Token);
                var parent = new Window();
                parent.Show();
                var unlinkClock = new UnlinkClock();
                var controller = new SessionKnowledgeSourceController(native.Main, () => parent, () => SourceWorkflow(native), unlinkClock);
                TaskCompletionSource<Window> shown = new(TaskCreationOptions.RunContinuationsAsynchronously);
                using var notification = Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) =>
                {
                    if (window.Title is SessionKnowledgeSourceController.WindowTitle) { shown.TrySetResult(window); }
                });
                var opening = controller.OpenAsync(target, () => true, native.Token);
                try
                {
                    var window = await shown.Task.WaitAsync(TimeSpan.FromSeconds(30), native.Token);
                    var choices = window.GetVisualDescendants().OfType<ComboBox>().Single();
                    await WaitUntil(() => choices.ItemCount == 1, native.Token);
                    window.UpdateLayout();
                    StatusText(window).Should().Contain("No knowledge source is linked").And.Contain("Review link");
                    Visible(window).Should().BeEquivalentTo("Close");
                    choices.IsVisible.Should().BeTrue();
                    DetailBox(window).IsVisible.Should().BeFalse();

                    choices.SelectedIndex = 0;
                    StatusText(window).Should().Contain("Choose Review link to check Team notes");
                    Visible(window).Should().BeEquivalentTo("Review link", "Close");
                    await PressButton(window, "Review link");
                    Visible(window).Should().BeEquivalentTo("Link source", "Close");
                    DetailBox(window).IsVisible.Should().BeTrue();
                    (await native.Interactions.ReadBinding(target.Authority.SessionId, native.Token)).Should().BeNull();

                    await PressButton(window, "Link source");
                    (await native.Interactions.ReadBinding(target.Authority.SessionId, native.Token)).Should().NotBeNull();
                    StatusText(window).Should().Contain("Knowledge source linked: Team notes");
                    Visible(window).Should().BeEquivalentTo("Open linked source", "Review unlink", "Close");
                    choices.IsVisible.Should().BeFalse();
                    var linked = await native.Interactions.ReadBinding(target.Authority.SessionId, native.Token);
                    var registeredSource = (await store.ListAsync(native.Token)).Single();
                    var retention = await native.Interactions.ReadRetentionAsync(target.Authority.SessionId, native.Token);

                    await PressButton(window, "Review unlink");
                    Visible(window).Should().BeEquivalentTo("Unlink source", "Cancel unlink", "Close");
                    unlinkClock.Offset += TimeSpan.FromMinutes(2);
                    await PressButton(window, "Unlink source");
                    StatusText(window).Should().Contain("expired").And.Contain("still linked").And.Contain("Review unlink");
                    Visible(window).Should().BeEquivalentTo("Open linked source", "Review unlink", "Close");
                    (await native.Interactions.ReadBinding(target.Authority.SessionId, native.Token)).Should().BeEquivalentTo(linked);
                    (await store.ListAsync(native.Token)).Single().Should().BeEquivalentTo(registeredSource);
                    (await native.Interactions.ReadRetentionAsync(target.Authority.SessionId, native.Token)).Should().Be(retention);

                    await PressButton(window, "Review unlink");
                    unlinkClock.Offset -= TimeSpan.FromMinutes(1);
                    await PressButton(window, "Unlink source");
                    StatusText(window).Should().Contain("no longer current").And.NotContain("expired").And.Contain("Review unlink");
                    Visible(window).Should().BeEquivalentTo("Open linked source", "Review unlink", "Close");
                    (await native.Interactions.ReadBinding(target.Authority.SessionId, native.Token)).Should().BeEquivalentTo(linked);
                    (await store.ListAsync(native.Token)).Single().Should().BeEquivalentTo(registeredSource);
                    (await native.Interactions.ReadRetentionAsync(target.Authority.SessionId, native.Token)).Should().Be(retention);

                    await PressButton(window, "Review unlink");
                    await PressButton(window, "Cancel unlink");
                    StatusText(window).Should().Contain("Unlink cancelled").And.Contain("still linked");
                    Visible(window).Should().BeEquivalentTo("Open linked source", "Review unlink", "Close");
                    window.IsVisible.Should().BeTrue();
                    (await native.Interactions.ReadBinding(target.Authority.SessionId, native.Token)).Should().BeEquivalentTo(linked);
                    (await store.ListAsync(native.Token)).Single().Should().BeEquivalentTo(registeredSource);
                    (await native.Interactions.ReadRetentionAsync(target.Authority.SessionId, native.Token)).Should().Be(retention);

                    // An opened preview survives question edits; unlink review retires it and expiry restores an exact reopen.
                    await PressButton(window, "Open linked source");
                    DetailBox(window).Text.Should().Contain("private document content");
                    Visible(window).Should().BeEquivalentTo("Find excerpts", "Review unlink", "Close");
                    QuestionBox(window).Text = "What is private?";
                    StatusText(window).Should().Contain("Question changed");
                    DetailBox(window).Text.Should().Contain("private document content");
                    DetailBox(window).IsVisible.Should().BeTrue();
                    Visible(window).Should().BeEquivalentTo("Find excerpts", "Review unlink", "Close");
                    await PressButton(window, "Review unlink");
                    DetailBox(window).IsVisible.Should().BeFalse();
                    Visible(window).Should().BeEquivalentTo("Unlink source", "Cancel unlink", "Close");
                    unlinkClock.Offset += TimeSpan.FromMinutes(2);
                    await PressButton(window, "Unlink source");
                    StatusText(window).Should().Contain("expired").And.Contain("still linked");
                    DetailBox(window).IsVisible.Should().BeFalse();
                    Visible(window).Should().BeEquivalentTo("Open linked source", "Review unlink", "Close");
                    await PressButton(window, "Open linked source");
                    DetailBox(window).Text.Should().Contain("private document content");
                    Visible(window).Should().BeEquivalentTo("Find excerpts", "Review unlink", "Close");
                    (await native.Interactions.ReadBinding(target.Authority.SessionId, native.Token)).Should().BeEquivalentTo(linked);
                    (await store.ListAsync(native.Token)).Single().Should().BeEquivalentTo(registeredSource);
                    (await native.Interactions.ReadRetentionAsync(target.Authority.SessionId, native.Token)).Should().Be(retention);

                    await PressButton(window, "Review unlink");
                    await PressButton(window, "Unlink source");
                    (await native.Interactions.ReadBinding(target.Authority.SessionId, native.Token)).Should().BeNull();
                    StatusText(window).Should().Contain("Knowledge source unlinked");
                    (await store.ListAsync(native.Token)).Single().Should().BeEquivalentTo(registeredSource);
                    (await native.Interactions.ReadRetentionAsync(target.Authority.SessionId, native.Token)).Should().Be(retention);

                    choices.SelectedIndex = 0;
                    await PressButton(window, "Review link");
                    await PressButton(window, "Link source");
                    controller.Close();
                    await opening;

                    await registration.DisableAsync((await store.ListAsync(native.Token)).Single(), () => true, native.Token);
                    shown = new(TaskCreationOptions.RunContinuationsAsynchronously);
                    opening = controller.OpenAsync(target, () => true, native.Token);
                    window = await shown.Task.WaitAsync(TimeSpan.FromSeconds(30), native.Token);
                    await WaitUntil(() => StatusText(window).Length > 0, native.Token);
                    window.UpdateLayout();
                    StatusText(window).Should().Contain("Team notes, was turned off").And.Contain("no longer works");
                    Visible(window).Should().BeEquivalentTo("Review unlink", "Close");
                }
                finally { controller.Close(); await opening; parent.Close(); }
            });
        });

    private static string StatusText(Window window) => window.GetVisualDescendants().OfType<TextBlock>()
        .Single(item => string.Equals(Avalonia.Automation.AutomationProperties.GetName(item), "Knowledge source status", StringComparison.Ordinal)).Text ?? string.Empty;

    private static TextBox DetailBox(Window window) => window.GetVisualDescendants().OfType<TextBox>()
        .Single(item => string.Equals(Avalonia.Automation.AutomationProperties.GetName(item), "Source details", StringComparison.Ordinal));

    private static TextBox QuestionBox(Window window) => window.GetVisualDescendants().OfType<TextBox>()
        .Single(item => string.Equals(Avalonia.Automation.AutomationProperties.GetName(item), "Question about the linked source", StringComparison.Ordinal));

    private static string[] Visible(Window window) => [.. window.GetVisualDescendants().OfType<Button>()
        .Where(button => button.IsEffectivelyVisible).Select(button => (string)button.Content!)];

    private static Task PressButton(Window window, string caption) => ((AsyncCommand)window.GetVisualDescendants().OfType<Button>()
        .Single(button => string.Equals(button.Content as string, caption, StringComparison.Ordinal)).Command!).ExecuteAsync();

    private static async Task WaitUntil(Func<bool> condition, CancellationToken token)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) { throw new TimeoutException("The knowledge source window did not reach the expected state."); }
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, token);
        }
    }

    private sealed class UnlinkClock : TimeProvider
    {
        public TimeSpan Offset { get; set; }

        public override DateTimeOffset GetUtcNow() => System.GetUtcNow() + Offset;
    }

    private sealed class NoAnswerRunner : IModelContextRunner
    {
        public Task<ModelContextAdmission> AdmitAsync(LocalContextSessionTarget target, Func<bool> sourceCurrent,
            CancellationToken token, Func<CancellationToken, Task>? validateSource = null) =>
            throw new InvalidOperationException("Linking must never ask a model.");
    }

    [Fact]
    public async Task VoiceBindingAndDetachPreserveChannelAuditWithoutSourceOrConversationChanges()
    {
        using var f = await Initialize();
        var retention = await f.Store.ReadRetentionAsync(f.Request.SessionId, f.Token);
        var source = new KnowledgeSourceReference(Guid.NewGuid(), Guid.NewGuid());
        var request = new HostRequest(new(Guid.NewGuid()), f.Request.SessionId, new(Guid.NewGuid()), RequestOrigin.ActivatedVoice);
        SessionKnowledgeSourceBinding binding;
        using (HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request))
        {
            await f.Store.RecordControlIntentAsync(request, f.Token);
            binding = await f.Store.Bind(request, new(1), source, 1, () => true, f.Token);
        }
        var detach = new HostRequest(new(Guid.NewGuid()), f.Request.SessionId, new(Guid.NewGuid()), RequestOrigin.ActivatedVoice);
        using (HostActivity.BeginRoot(detach, HostActivityLayer.Application, HostOperation.Request))
        {
            await f.Store.RecordControlIntentAsync(detach, f.Token);
            await f.Store.Detach(detach, binding, () => true, f.Token);
        }
        var audit = WindowsSqliteConversationTests.AuditText(f);
        audit.Should().Contain("session.source.bind").And.Contain("session.source.detach")
            .And.NotContain(source.SourceId.ToString()).And.NotContain(source.RevisionId.ToString());
        var mutations = audit.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line =>
        {
            using var envelope = JsonDocument.Parse(line);
            return envelope.RootElement.GetProperty("Audit").Deserialize<SecurityAuditEvent>()!;
        }).Where(item => item.ActionId is "session.source.bind" or "session.source.detach").ToArray();
        mutations.Should().HaveCount(2).And.OnlyContain(item => item.Initiator == SecurityAuditInitiator.VoiceCommand
            && item.Outcome == SecurityAuditOutcome.Succeeded);
        (await f.Store.ReadBinding(f.Request.SessionId, f.Token)).Should().BeNull();
        (await f.Store.ReadRetentionAsync(f.Request.SessionId, f.Token)).Should().Be(retention);
        (await f.Store.ReadMetadataAsync(f.Request.SessionId, f.Token)).Authority.IsActive.Should().BeTrue();
        f.Count("conversation_messages").Should().Be(0);
    }

    [Fact]
    public async Task VoiceInvocationCannotBindOrDetach()
    {
        using var f = await Initialize();
        var binding = await Bind(f, new(Guid.NewGuid(), Guid.NewGuid()));
        var request = new HostRequest(new(Guid.NewGuid()), f.Request.SessionId, new(Guid.NewGuid()),
            RequestOrigin.ActivatedVoice, new(Guid.NewGuid()));
        using var root = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
        await f.Store.RecordControlIntentAsync(request, f.Token);
        var audits = f.Count("security_audit_events");
        await FluentActions.Awaiting(() => f.Store.Bind(request, new(1), new(Guid.NewGuid(), Guid.NewGuid()), 1,
            () => true, f.Token).AsTask()).Should().ThrowAsync<InvalidOperationException>();
        await FluentActions.Awaiting(() => f.Store.Detach(request, binding, () => true, f.Token).AsTask())
            .Should().ThrowAsync<InvalidOperationException>();
        f.Count("security_audit_events").Should().Be(audits);
        (await f.Store.ReadBinding(f.Request.SessionId, f.Token)).Should().Be(binding);
    }

    [Fact]
    public async Task AuditedMetadataSurvivesRestartWithoutRenewingRetentionAndDetachPreservesIndependentData()
    {
        using var f = await Initialize();
        var session = f.Request.SessionId;
        var retention = await f.Store.ReadRetentionAsync(session, f.Token);
        f.Time.Now = f.Time.Now.AddHours(1);
        var source = new KnowledgeSourceReference(Guid.NewGuid(), Guid.NewGuid());
        var binding = await Bind(f, source);
        binding.Source.Should().Be(source);
        binding.StorageRevision.Value.Should().Be(1);
        (await f.Store.ReadRetentionAsync(session, f.Token)).Should().Be(retention);
        f.Count("conversation_messages").Should().Be(0);
        f.Reopen();
        await f.Store.InitializeAsync(f.Token);
        (await f.Store.ReadBinding(session, f.Token)).Should().Be(binding);
        (await f.Store.ReadRetentionAsync(session, f.Token)).Should().Be(retention);
        var audit = WindowsSqliteConversationTests.AuditText(f);
        audit.Should().Contain("session.source.bind").And.NotContain(source.SourceId.ToString());
        await Detach(f, binding);
        (await f.Store.ReadBinding(session, f.Token)).Should().BeNull();
        (await f.Store.ReadMetadataAsync(session, f.Token)).Authority.IsActive.Should().BeTrue();
        (await f.Store.ReadRetentionAsync(session, f.Token)).Should().Be(retention);
        f.Count("session_knowledge_source").Should().Be(1, "an audited tombstone prevents association resurrection");
        var replacement = await Bind(f, new(Guid.NewGuid(), Guid.NewGuid()));
        replacement.StorageRevision.Value.Should().Be(3);
        replacement.BindingId.Should().NotBe(binding.BindingId);
    }

    [Theory]
    [InlineData("occupied")]
    [InlineData("generation")]
    [InlineData("origin")]
    [InlineData("invocation")]
    [InlineData("admission")]
    public async Task UnknownStaleOrNonOriginalAuthorityCannotBind(string fault)
    {
        using var f = await Initialize();
        var original = fault is "occupied" ? await Bind(f, new(Guid.NewGuid(), Guid.NewGuid())) : null;
        var request = new HostRequest(new(Guid.NewGuid()), f.Request.SessionId, new(Guid.NewGuid()),
            fault is "origin" ? RequestOrigin.HostSystem : RequestOrigin.LocalUi,
            fault is "invocation" ? new(Guid.NewGuid()) : null);
        using var root = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
        await f.Store.RecordControlIntentAsync(request, f.Token);
        var auditCount = f.Count("security_audit_events");
        await FluentActions.Awaiting(() => f.Store.Bind(request, new(fault is "generation" ? 2 : 1),
            new(Guid.NewGuid(), Guid.NewGuid()), 1, () => fault is not "admission", f.Token).AsTask())
            .Should().ThrowAsync<InvalidOperationException>();
        f.Count("security_audit_events").Should().Be(auditCount);
        (await f.Store.ReadBinding(f.Request.SessionId, f.Token)).Should().Be(original);
    }

    [Theory]
    [InlineData("payload")]
    [InlineData("missing-row")]
    [InlineData("audit")]
    [InlineData("revision")]
    public async Task CorruptOrUnprovenAssociationNeverReopensAsAuthority(string fault)
    {
        using var f = await Initialize();
        await Bind(f, new(Guid.NewGuid(), Guid.NewGuid()));
        f.Mutate(fault switch
        {
            "payload" => "UPDATE session_knowledge_source SET payload='null';",
            "missing-row" => "DELETE FROM session_knowledge_source;",
            "audit" => "UPDATE session_knowledge_source SET audit_sequence=1;",
            _ => "UPDATE session_knowledge_source SET revision=revision+1;",
        });
        await FluentActions.Awaiting(() => f.Store.ReadBinding(f.Request.SessionId, f.Token).AsTask())
            .Should().ThrowAsync<InvalidDataException>();
        f.Reopen();
        await FluentActions.Awaiting(() => f.Store.InitializeAsync(f.Token).AsTask())
            .Should().ThrowAsync<InvalidDataException>();
    }

    [Fact]
    public async Task Version16MigratesEmptyMetadataAndCommittedAssociationsCannotBeDowngradedAway()
    {
        using var f = await Initialize();
        f.RestoreLegacyObservationSchema();
        f.Mutate("DROP TABLE session_screenshots; DROP TABLE conversation_kora_entries; DROP TABLE session_knowledge_source; PRAGMA user_version=16;");
        f.Reopen();
        await f.Store.InitializeAsync(f.Token);
        (await f.Store.ReadBinding(f.Request.SessionId, f.Token)).Should().BeNull();
        await Bind(f, new(Guid.NewGuid(), Guid.NewGuid()));
        f.Invoking(value => value.DropEmptyModelUsageSchemaForLegacy()).Should().Throw<InvalidOperationException>();
        f.RestoreLegacyObservationSchema();
        f.Mutate("DROP TABLE session_screenshots; DROP TABLE conversation_kora_entries; DROP TABLE session_knowledge_source; PRAGMA user_version=16;");
        f.Reopen();
        await FluentActions.Awaiting(() => f.Store.InitializeAsync(f.Token).AsTask())
            .Should().ThrowAsync<InvalidDataException>();
    }

    [Fact]
    public async Task ReviewedSessionDeletionInventoriesAndInvalidatesOnlyAssociationMetadata()
    {
        using var f = await Initialize();
        await Bind(f, new(Guid.NewGuid(), Guid.NewGuid()));
        var target = await f.Store.ReadMetadataAsync(f.Request.SessionId, f.Token);
        var preview = await f.Store.PreviewDispositionAsync(f.Request.SessionId, target.Authority.Generation, (await f.Store.ReadMetadataAsync(f.Request.SessionId, f.Token)).Metadata?.Revision.Value ?? 0, f.Token);
        preview.KnowledgeSourceBindings.Should().Be(1);
        SessionDispositionPreview.Scope.Should().Contain("association");
        var request = WindowsSqliteConversationTests.Fresh(f.Request.SessionId);
        using var root = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
        await f.Store.RecordControlIntentAsync(request, f.Token);
        await f.Store.DisposeSessionAsync(request, preview, () => true, f.Token);
        f.Count("session_knowledge_source").Should().Be(1);
        (await f.Store.ReadHistoryAsync(request.SessionId, null, 50, f.Token)).Disposed.Should().BeTrue();
        f.Reopen();
        await f.Store.InitializeAsync(f.Token);
    }

    private static async Task<InteractionStorageFixture> Initialize()
    {
        var f = new InteractionStorageFixture();
        try
        {
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            return f;
        }
        catch { f.Dispose(); throw; }
    }

    private static async Task<SessionKnowledgeSourceBinding> Bind(InteractionStorageFixture f, KnowledgeSourceReference source)
    {
        var request = WindowsSqliteConversationTests.Fresh(f.Request.SessionId);
        using var root = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
        await f.Store.RecordControlIntentAsync(request, f.Token);
        return await f.Store.Bind(request, new(1), source, 1, () => true, f.Token);
    }

    private static async Task Detach(InteractionStorageFixture f, SessionKnowledgeSourceBinding binding)
    {
        var request = WindowsSqliteConversationTests.Fresh(f.Request.SessionId);
        using var root = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
        await f.Store.RecordControlIntentAsync(request, f.Token);
        await f.Store.Detach(request, binding, () => true, f.Token);
    }
}
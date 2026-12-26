using Avalonia.Controls;

using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Application.Definitions;
using Kora.Application.Documentation;
using Kora.Application.Presentation;
using Kora.Application.ViewModels;
using Kora.Core.Conversation;
using Kora.Core.Artifacts;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Presentation;
using Kora.Core.Providers;
using Kora.Windows.IntegrationTests.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    [Fact]
    public async Task SubmittedContextVoiceReusesExactNativeInspectorWithVoiceOriginAndNoNewSourceUse()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            new LocalProviderProfilePreferences(f.Paths).Save(new(ProviderService.Local, [HandoffCatalogue.Local]));
            var instructions = new NativeInstructionSource();
            var revisions = new InstructionRevisionCatalogue(f.Paths);
            var catalogue = new ArtifactCatalogue(revisions.Reconcile(
                [instructions.Snapshot!.Document.Definition with { OwnedInstructionRevision = instructions.Snapshot.Revision }]));
            var adapter = new MemoryAnswerAdapter();
            var opened = new List<AdmittedDetailContent>();
            var origins = new List<RequestOrigin>();
            var resolvedOrigins = new List<RequestOrigin>();
            await using var composition = new Composition(f, async (content, admitted, resolve, token) =>
            {
                admitted().Should().BeTrue();
                origins.Add(HostActivity.RequireCurrent().Request.Origin);
                opened.Add(content);
                (await resolve(token)).IsSameSnapshot(content).Should().BeTrue();
                resolvedOrigins.Add(HostActivity.RequireCurrent().Request.Origin);
                return "Context opened.";
            }, adapter: adapter, memoryContext: true, localRequestCatalogue: new HandoffCatalogue(f),
                instructionFactory: access => new(catalogue, revisions, instructions, f.Store, access, f.Time));
            var model = composition.Model;
            await PrepareMemoryContext(model);
            model.ComposerBody = "earlier original";
            await model.SubmitConversationAsync();
            await model.ReadConversationAsync();
            model.OpenMixedContext();
            model.SelectMixedHistory(model.MixedHistoryChoices);
            model.SelectMixedMemories(model.MixedMemoryChoices);
            model.MixedSelectedMemories.Should().ContainSingle();
            model.MixedInstruction = model.MixedInstructionChoices.Single();
            model.MixedBody = "genuine latest answer";
            await model.ReviewMixedContextAsync();
            model.CanConfirmMixedContext.Should().BeTrue(model.ConversationStatus);
            await model.ConfirmMixedContextAsync();
            await model.ReadConversationAsync();
            var latest = model.ConversationMessages.MaxBy(message => message.Sequence)!;
            latest.SubmittedContext.Should().NotBeNull(model.ConversationStatus);
            var source = model.CaptureLatestAnswerContext(static () => true)!.Value;
            source.Message.Should().BeSameAs(latest);
            model.ComposerBody = "unsent private text";
            var tasks = f.Count("host_tasks");
            var audit = WindowsSqliteConversationTests.AuditText(f);
            await model.OpenConversationDetailAsync(latest, submittedContext: true);
            await model.OpenConversationDetailAsync(source.Message, detailAdmission: source.IsCurrent,
                submittedContext: true, origin: RequestOrigin.ActivatedVoice);
            opened.Should().HaveCount(2, model.ConversationStatus);
            opened[1].IsSameSnapshot(opened[0]).Should().BeTrue();
            opened[1].Origin.Should().Be(DetailContentOrigin.RetainedAnswerContext);
            opened[1].Source.Should().Contain("Selected SESSION memory").And.NotContain("private reviewed session decision");
            origins.Should().Equal(RequestOrigin.LocalUi, RequestOrigin.ActivatedVoice);
            resolvedOrigins.Should().Equal(RequestOrigin.LocalUi, RequestOrigin.ActivatedVoice);
            source.IsCurrent().Should().BeTrue();
            model.ComposerBody.Should().Be("unsent private text");
            adapter.Calls.Should().Be(2);
            f.Count("host_tasks").Should().Be(tasks);
            WindowsSqliteConversationTests.AuditText(f).Should().Be(audit);
            model.Close();
        });
    }

    [Theory]
    [InlineData("no-selection")]
    [InlineData("unread")]
    [InlineData("no-answer")]
    [InlineData("selection")]
    [InlineData("page")]
    [InlineData("close")]
    [InlineData("privacy")]
    public async Task SubmittedContextVoiceCannotAcquireAbsentOrChangedConversationSource(string boundary)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        var adapter = new MemoryAnswerAdapter();
        var opens = 0;
        await using var composition = new Composition(f, (_, _, _, _) =>
        { opens++; return Task.FromResult("Context opened."); }, adapter: adapter);
        var model = composition.Model;
        await model.RefreshAsync();
        if (boundary is not "no-selection") { await model.SelectAsync(model.Sessions.Single()); }
        if (boundary is not ("no-selection" or "unread" or "no-answer"))
        {
            model.ComposerBody = "original";
            await model.SubmitConversationAsync();
        }
        if (boundary is not ("no-selection" or "unread")) { await model.ReadConversationAsync(); }
        var source = model.CaptureLatestAnswerContext(static () => true);
        if (boundary is "no-selection" or "unread" or "no-answer") { source.Should().BeNull(); }
        else
        {
            source.Should().NotBeNull(model.ConversationStatus);
            if (boundary is "selection")
            {
                var selected = model.Sessions.Single();
                await model.SelectAsync(null);
                await model.SelectAsync(selected);
            }
            if (boundary is "page") { await model.ReadConversationAsync(); }
            if (boundary is "close") { model.Close(); }
            if (boundary is "privacy") { composition.Access.CanInspect = false; composition.Access.ControlRevision++; }
            source!.Value.IsCurrent().Should().BeFalse();
        }
        opens.Should().Be(0);
        model.Close();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SubmittedContextControllerSpeaksOnlyConversationNameAndRefusesChangedSelection(bool changed)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var storage = new InteractionStorageFixture();
            await storage.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(storage);
            var adapter = new MemoryAnswerAdapter();
            await using var composed = new Composition(storage, adapter: adapter);
            await composed.Model.RefreshAsync();
            await composed.Model.SelectAsync(composed.Model.Sessions.Single());
            composed.Model.ComposerBody = "private original request";
            await composed.Model.SubmitConversationAsync();
            using var native = new Kora.NativeUxFixture.NativeUxFixtureSession(Path.GetFullPath("."), syntheticVoice: true);
            var speech = new SkillReadSpeech();
            native.SpeechOverride = speech;
            await native.InitializeAsync();
            var main = native.Main;
            DetailViewerState? reader = null;
            using var details = new DetailWindowController(new EmbeddedUserDocumentationProvider(), () => true,
                new(NullLogger<NativeDetailRenderer>.Instance), new ReaderRetirementClipboard(),
                (state, result, copy) =>
                {
                    reader = state;
                    HostActivity.RequireCurrent().Request.Origin.Should().Be(RequestOrigin.ActivatedVoice);
                    return new DetailWindow(state, result, copy);
                }, NullLogger<DetailWindowController>.Instance);
            await using var controller = new SessionsWindowController(main, composed.Workspace, native.Evidence,
                composed.Access, NullLogger<SessionsViewModel>.Instance, details: details, conversation: composed.Conversation);
            controller.Bind();
            ChatTestWindow.Bind(controller, main);
            ResponseWindow? surface = null;
            using var opened = Window.WindowOpenedEvent.AddClassHandler<ResponseWindow>((window, _) => surface = window);
            await controller.ShowInteractionAsync(true, static () => true);
            var model = (SessionsViewModel)surface!.SessionView.DataContext!;
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            await model.ReadConversationAsync();
            model.ComposerBody = "unsent native text";
            var name = model.SelectedSessionRecord!.Metadata!.Name.Value;
            if (changed)
            {
                main.PropertyChanged += (_, args) =>
                {
                    if (args.PropertyName is nameof(main.IsSpeaking) && main.IsSpeaking)
                    { composed.Access.ControlRevision++; }
                };
            }
            using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
                HostActivityLayer.Desktop, HostOperation.Request);
            var shown = await controller.ShowLatestAnswerContextAsync(RequestOrigin.ActivatedVoice, static () => true);
            shown.Should().Be(!changed, main.ResponseBody + model.ConversationStatus);
            if (changed) { reader.Should().BeNull(); }
            else
            {
                reader!.Content!.Origin.Should().Be(DetailContentOrigin.RetainedAnswerContext);
                speech.Texts.Should().ContainSingle().Which.Should().Be(name
                    + ": showing the context submitted for its latest answer. Source text will not be spoken.");
                model.ComposerBody.Should().Be("unsent native text");
            }
            speech.Texts.Should().NotContain(text => text.Contains("private original request", StringComparison.Ordinal));
            adapter.Calls.Should().Be(1);
            details.ClearForPrivacy();
            surface.Close();
            await main.ExitAsync();
        });
    }
}
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using AwesomeAssertions;
using Kora.Application.Hosting;
using Kora.Core.Commands;
using Kora.Core.Communication;
using Kora.Core.Context;
using Kora.Core.Hosting;
using Kora.Core.Storage;
using Kora.Tools.Files;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData("confirm")]
    [InlineData("cancel")]
    [InlineData("held")]
    [InlineData("swap-held")]
    [InlineData("removed")]
    [InlineData("unnamed")]
    [InlineData("cancel-without-callback")]
    [InlineData("automatic-confirm")]
    [InlineData("automatic-cancel")]
    public async Task AttachmentRemovalVoiceReadsMetadataOnlyThenRequiresSeparateExactConfirmation(string scenario)
    {
        var automatic = scenario is "automatic-confirm" or "automatic-cancel";
        var cancel = scenario is "cancel" or "automatic-cancel" or "cancel-without-callback";
        var f = automatic ? await AutomaticConfirmationHost() : await ReplyHostAsync();
        try
        {
            var store = BindSessions(f);
            var request = new HostRequest(new(Guid.NewGuid()), store.Session.Authority.SessionId, new(Guid.NewGuid()), RequestOrigin.LocalUi);
            var bytes = Encoding.UTF8.GetBytes(FakeFileInspector.Text);
            var file = new LocalFileRevision(new(Guid.NewGuid(), Guid.NewGuid(), request,
                new(@"C:\Private\never-read.md", "fake", bytes.Length, DateTimeOffset.UnixEpoch)), bytes, DateTimeOffset.UnixEpoch);
            var summary = new SessionAttachmentSummary(Guid.NewGuid(), new(Guid.NewGuid()), request.SessionId,
                store.Session.Authority.Generation, new(1), new(1), AttachmentSessionState.Active, file.Reference,
                bytes.Length, "text/markdown", DateTimeOffset.UnixEpoch, AttachmentCopyStatus.Confirmed);
            var removal = new SessionFileRemoval(Guid.NewGuid(), request.SessionId, summary.SessionGeneration,
                summary.StorageRevision, file.Reference, "inventory")
            {
                BodyRetained = scenario is not "removed",
                ReplacementCopyVerificationPending = scenario is "held",
                ReplacementSwapUnconfirmed = scenario is "swap-held",
            };
            var target = scenario is "unnamed" ? store.Session : store.Session with
            { Metadata = new(request.SessionId, new(1), new("Team notes")) };
            var exact = new SessionFileAttachmentService.SessionAttachmentRemovalReview(target, summary, removal);
            var removes = 0;
            var cancels = 0;
            f.ViewModel.BindAttachmentRemovalVoiceTarget((session, admitted, _) =>
            {
                session.Should().Be(request.SessionId);
                admitted().Should().BeTrue();
                return Task.FromResult(new Kora.Application.ViewModels.MainViewModel.AttachmentRemovalVoiceReview(exact,
                    () => true, (admittedConfirm, _) =>
                    {
                        admittedConfirm().Should().BeTrue();
                        Kora.Core.Diagnostics.HostActivity.RequireCurrent().Request.Origin.Should().Be(RequestOrigin.ActivatedVoice);
                        removes++;
                        return Task.CompletedTask;
                    }));
            }, scenario is "cancel-without-callback" ? null : () => cancels++);
            var suffix = request.SessionId.Value.ToString("D");
            if (automatic) { f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript =
                "attachment removal " + (cancel ? "cancel " : "confirm ") + suffix; }
            await f.RaiseActivatedTranscriptAsync("Kora, attachment removal review " + suffix, 1);
            removes.Should().Be(automatic && !cancel ? 1 : 0, f.ViewModel.Transcript);
            f.TextToSpeech.SpokenText.Should().Contain("text/markdown").And.Contain("stored bytes").And.Contain("No undo")
                .And.NotContain(FakeFileInspector.Text).And.NotContain("never-read").And.NotContain(file.Digest);
            f.TextToSpeech.SpokenText.Should().Contain(scenario is "unnamed" ? SessionName.Default : "Team notes");
            f.TextToSpeech.SpokenText.Should().Contain(scenario is "held" or "swap-held" ? "held" : scenario is "removed" ? "no longer retained" : "retained");
            if (!automatic) { await f.RaiseActivatedTranscriptAsync("Kora, attachment removal " + (cancel ? "cancel " : "confirm ") + suffix, 1); }
            removes.Should().Be(cancel ? 0 : 1, f.ViewModel.Transcript);
            cancels.Should().Be(cancel && scenario is not "cancel-without-callback" ? 1 : 0);
            await f.RaiseActivatedTranscriptAsync("Kora, attachment removal confirm " + suffix, 1);
            removes.Should().Be(cancel ? 0 : 1);
            f.ViewModel.Transcript.Should().Contain("refused");
        }
        finally { await f.ViewModel.DisposeAsync(); }
    }

    [Theory]
    [InlineData("unbound")]
    [InlineData("typed")]
    [InlineData("unprefixed")]
    [InlineData("call")]
    [InlineData("playback")]
    [InlineData("forbidden-speech")]
    [InlineData("output-unavailable")]
    [InlineData("call-output")]
    [InlineData("binding")]
    [InlineData("stale")]
    [InlineData("wrong-session")]
    [InlineData("wrong-review-session")]
    [InlineData("yes")]
    [InlineData("failure")]
    [InlineData("late-owner")]
    [InlineData("after-playback")]
    [InlineData("speech-after-review")]
    [InlineData("malformed")]
    public async Task AttachmentRemovalVoiceRefusesWithoutExactCompletedCurrentReadback(string boundary)
    {
        var f = boundary is "call-output" or "output-unavailable" ? new Fixture(enableQuestionReplies: true) : await ReplyHostAsync();
        try
        {
            if (boundary is "call-output" or "output-unavailable")
            {
                if (boundary is "call-output") { f.CallPreferences.Settings = new(true, true, AllowSpokenApprovalsDuringCalls: true); }
                if (boundary is "output-unavailable")
                {
                    f.TextToSpeech.OutputDevices = [];
                    f.TextToSpeech.DefaultOutputDeviceId = null;
                }
                f.VoiceConsent.Consent = true;
                f.Voice.Microphones = [new("mic", "Synthetic headset")];
                f.Voice.DefaultMicrophoneId = "mic";
                f.ViewModel.BindVoiceOwnershipGate(static () => true);
                await f.ViewModel.InitializeAsync();
                if (boundary is "output-unavailable") { f.ViewModel.IsSpeechOutputAvailable.Should().BeFalse(); }
                if (boundary is "call-output")
                {
                    BindCallVoiceEnablement(f);
                    f.CallState.SetState(CallState.Active);
                    await f.ViewModel.CallClosureTask;
                }
            }
            var store = BindSessions(f);
            var request = new HostRequest(new(Guid.NewGuid()), store.Session.Authority.SessionId, new(Guid.NewGuid()), RequestOrigin.LocalUi);
            byte[] bytes = [(byte)'a'];
            var file = new LocalFileRevision(new(Guid.NewGuid(), Guid.NewGuid(), request,
                new(@"C:\Private\source.txt", "fake", 1, DateTimeOffset.UnixEpoch)), bytes, DateTimeOffset.UnixEpoch);
            var summary = new SessionAttachmentSummary(Guid.NewGuid(), new(Guid.NewGuid()), request.SessionId,
                store.Session.Authority.Generation, new(1), new(1), AttachmentSessionState.Active, file.Reference,
                1, "text/plain", DateTimeOffset.UnixEpoch, AttachmentCopyStatus.Confirmed);
            var removal = new SessionFileRemoval(Guid.NewGuid(), boundary is "wrong-review-session" ? new(Guid.NewGuid()) : request.SessionId,
                summary.SessionGeneration, summary.StorageRevision, file.Reference, "inventory");
            var exact = new SessionFileAttachmentService.SessionAttachmentRemovalReview(store.Session, summary, removal);
            var current = true;
            var removes = 0;
            f.ViewModel.BindAttachmentRemovalVoiceTarget((_, _, _) =>
                Task.FromResult(new Kora.Application.ViewModels.MainViewModel.AttachmentRemovalVoiceReview(exact, () => current, (_, _) =>
                {
                    if (boundary is "failure") { throw new IOException("Synthetic removal failure"); }
                    removes++;
                    return Task.CompletedTask;
                })));
            if (boundary is "unbound") { f.ViewModel.BindAttachmentRemovalVoiceTarget(null); }
            if (boundary is "call")
            { await f.ViewModel.SetManualCallAsync(true, RequestOrigin.LocalUi, f.ViewModel.CallPolicyRevision, TestContext.Current.CancellationToken); }
            if (boundary is "playback") { f.TextToSpeech.SpeakException = new IOException("Synthetic playback failure"); }
            if (boundary is "forbidden-speech") { f.ViewModel.DefaultResponseMode = Kora.Core.Voice.ResponseOutputMode.VisualOnly; }
            if (boundary is "late-owner") { f.TextToSpeech.BeforeSpeak = () => current = false; }
            if (boundary is "after-playback")
            {
                f.ViewModel.PropertyChanged += (_, args) =>
                {
                    if (args.PropertyName is nameof(f.ViewModel.IsSpeaking) && !f.ViewModel.IsSpeaking) { current = false; }
                };
            }
            var suffix = request.SessionId.Value.ToString("D");
            if (boundary is "typed") { await f.RunAsync("attachment removal review " + suffix); }
            else { await f.RaiseActivatedTranscriptAsync((boundary is "unprefixed" ? "" : "Kora, ")
                + "attachment removal " + (boundary is "malformed" ? "review all" : "review " + suffix), 1); }
            if (boundary is "binding") { f.ViewModel.BindAttachmentRemovalVoiceTarget(null); }
            if (boundary is "stale") { current = false; }
            if (boundary is "speech-after-review") { f.ViewModel.DefaultResponseMode = Kora.Core.Voice.ResponseOutputMode.VisualOnly; }
            if (boundary is "yes") { await f.RaiseActivatedTranscriptAsync("Kora, yes", 1); }
            await f.RaiseActivatedTranscriptAsync("Kora, attachment removal confirm "
                + (boundary is "wrong-session" ? Guid.NewGuid().ToString("D") : suffix), 1);
            removes.Should().Be(0, f.ViewModel.Transcript);
        }
        finally { await f.ViewModel.DisposeAsync(); }
    }

    [Theory]
    [InlineData("typed")]
    [InlineData("voice")]
    [InlineData("unprefixed")]
    [InlineData("protected")]
    [InlineData("renamed")]
    [InlineData("renamed-clock")]
    [InlineData("late-call")]
    [InlineData("late-name")]
    [InlineData("late-owner")]
    [InlineData("late-dispose")]
    [InlineData("failure")]
    [InlineData("late-failure")]
    [InlineData("unbound")]
    public async Task RetainedInspectionRoutingNeverPublishesSourceInResponseTranscriptSpeechOrModel(string boundary)
    {
        var log = new RetentionPreviewLogger(enabled: boundary is not "unbound");
        var fixture = new Fixture(logger: log);
        await fixture.ViewModel.InitializeAsync();
        var store = BindSessions(fixture);
        var activities = new ConcurrentBag<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = activity =>
            {
                if (activity.GetTagItem("kora.session.id") is Guid id && id == store.Session.Authority.SessionId.Value)
                { activities.Add(activity); }
            },
        };
        ActivitySource.AddActivityListener(listener);
        var workspace = new SessionWorkspaceService(store, new(fixture.HostStore), store, NullLogger<SessionWorkspaceService>.Instance);
        var capture = new FakeFileInspector();
        using var preview = new LocalFilePreview(capture, fixture.Audit, TimeProvider.System, NullLogger<LocalFilePreview>.Instance);
        await using var files = new SessionFileAttachmentService(workspace, store,
            new(capture, fixture.Audit, TimeProvider.System, NullLogger<LocalFilePreview>.Instance),
            new(preview, new LocalFileLexicalRetrieval(), fixture.Audit, TimeProvider.System, NullLogger<LocalFileSearch>.Instance),
            TimeProvider.System, fixture.Audit, NullLogger<SessionFileAttachmentService>.Instance);
        var request = new HostRequest(new(Guid.NewGuid()), store.Session.Authority.SessionId, new(Guid.NewGuid()), RequestOrigin.LocalUi);
        var bytes = Encoding.UTF8.GetBytes(FakeFileInspector.Text);
        store.CommandAttachment = new(request.SessionId, new(1), new(1), new(
            new(Guid.NewGuid(), Guid.NewGuid(), request, new(@"C:\Private\never-read.md", "fake", bytes.Length, DateTimeOffset.UnixEpoch)),
            bytes, DateTimeOffset.UnixEpoch));
        var viewer = new RoutingAttachmentViewer(async () =>
        {
            if (boundary is "late-call") { fixture.CallState.SetState(CallState.Active); }
            if (boundary is "late-name")
            {
                fixture.ViewModel.AssistantNameInput = "Nova";
                await fixture.ViewModel.ApplyAssistantNameCommand.ExecuteAsync();
            }
            if (boundary is "late-owner") { store.AttachmentInspectionEligible = false; }
            if (boundary is "late-dispose" or "late-failure") { fixture.ViewModel.Dispose(); }
            if (boundary is "failure" or "late-failure") { throw new IOException(FakeFileInspector.Text); }
        });
        if (boundary is not "unbound") { fixture.ViewModel.BindSessionAttachmentCommands(new(workspace, files, store, viewer)); }
        var command = "session attachment inspect " + request.SessionId.Value.ToString("D");
        if (boundary is "protected")
        {
            fixture.CallState.SetState(CallState.Active);
            await fixture.Dispatcher.LastInvocation;
        }
        if (boundary is "renamed" or "renamed-clock")
        {
            fixture.ViewModel.AssistantNameInput = boundary is "renamed-clock" ? "What Time" : "Nova";
            await fixture.ViewModel.ApplyAssistantNameCommand.ExecuteAsync();
        }
        if (boundary is "typed" or "failure" or "late-failure" or "late-owner" or "late-dispose" or "unbound")
        { await fixture.RunAsync(command); }
        else { await fixture.RaiseActivatedTranscriptAsync((boundary is "unprefixed" ? "" : boundary is "renamed" ? "Nova, "
            : boundary is "renamed-clock" ? "What Time, " : "Kora, ") + command, 1); }
        if (boundary is "typed" or "voice" or "renamed" or "renamed-clock")
        {
            viewer.Calls.Should().Be(1);
            fixture.ViewModel.ResponseTitle.Should().Be("Retained attachment inspection opened.");
        }
        else { fixture.ViewModel.ResponseTitle.Should().NotBe("Retained attachment inspection opened."); }
        fixture.ViewModel.ResponseBody.Should().NotContain(FakeFileInspector.Text).And.NotContain("never-read.md");
        fixture.ViewModel.Transcript.Should().NotContain(FakeFileInspector.Text);
        fixture.TextToSpeech.SpokenText.Should().BeNull();

        capture.Reads.Should().Be(0);
        fixture.HostStore.Records.Should().BeEmpty();
        string.Join("\n", log.Events.Select(entry => entry.Message)).Should().NotContain(FakeFileInspector.Text).And.NotContain("never-read.md");
        log.Events.Where(entry => entry.Name is "RetainedAttachmentInspectionFailed").Should()
            .OnlyContain(entry => entry.Exception == null);
        foreach (var activity in activities)
        {
            string.Join("\n", activity.TagObjects.Select(tag => tag.Key + "=" + tag.Value))
                .Should().NotContain(FakeFileInspector.Text).And.NotContain("never-read.md").And.NotContain(@"C:\Private");
            activity.Baggage.Should().BeEmpty();
            activity.Status.Should().NotBe(ActivityStatusCode.Unset);
        }
    }

    private sealed class RoutingAttachmentViewer(Func<Task> opened) : IRetainedAttachmentViewer
    {
        internal int Calls { get; private set; }
        public Task Open(SessionWorkspaceEntry target, SessionAttachmentSummary exact, Func<bool> admitted, CancellationToken token)
        {
            Calls++;
            return opened();
        }
    }

    private sealed partial class SessionCommandStore : ISessionAttachmentCatalogueStore, ISessionAttachmentInspectionStore, ISessionFileStore
    {
        internal bool AttachmentInspectionEligible { get; set; } = true;
        internal SessionFileAttachment? CommandAttachment { get; set; }
        public async ValueTask<SessionAttachmentSummary?> ReadAttachmentInspection(HostId<SessionIdentity> session,
            Func<bool> admitted, CancellationToken token) =>
            (await ReadAttachmentPage(new(exactSessionId: session.Value.ToString("D")), null, admitted, token)).Records[0];
        public ValueTask<SessionAttachmentPage> ReadAttachmentPage(SessionAttachmentQuery query, string? cursor, Func<bool> admitted, CancellationToken token)
        {
            var attachment = CommandAttachment!;
            SessionAttachmentSummary summary = new(Guid.NewGuid(), new(Guid.NewGuid()), attachment.Session,
                Session.Authority.Generation, attachment.Generation, attachment.StorageRevision, AttachmentSessionState.Active,
                attachment.File.Reference, attachment.File.Review.Metadata.ByteLength, "text/markdown", attachment.File.AdmittedAt, AttachmentCopyStatus.Confirmed);
            return ValueTask.FromResult(new SessionAttachmentPage(query, [summary], null, DateTimeOffset.UnixEpoch, 1, new string('a', 64), 1, false));
        }
        public ValueTask VerifyAttachmentSummary(SessionAttachmentSummary exact, Func<bool> admitted, CancellationToken token) => ValueTask.CompletedTask;
        public ValueTask<SessionFileAttachment?> ReadAttachment(HostId<SessionIdentity> session, CancellationToken token) => ValueTask.FromResult(CommandAttachment);
        public ValueTask<SessionFileAttachment> Attach(HostRequest request, HostRevision generation, LocalFileRevision revision, ReadOnlyMemory<byte> originalBytes, Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<SessionFileAttachment> Replace(HostRequest request, SessionFileRemoval previous, LocalFileRevision revision, ReadOnlyMemory<byte> originalBytes, Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<SessionFileRemoval> PreviewRemoval(HostId<SessionIdentity> session, CancellationToken token) => throw new NotSupportedException();
        public ValueTask Remove(HostRequest request, SessionFileRemoval review, Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
    }
}

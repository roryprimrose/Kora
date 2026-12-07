using System.Text.Json;
using AwesomeAssertions;
using Kora.Application.Dependencies;
using Kora.Core.Context;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Tools.Files;
using Microsoft.Extensions.Logging.Abstractions;
using Kora.Application.ViewModels;
using Kora.Core.Auditing;
using Kora.Core.Communication;
using Kora.Core.Voice;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData("confirm file answer", "success", LocalFileAnswerOutcome.Succeeded)]
    [InlineData("confirm file answer", "unsupported", LocalFileAnswerOutcome.Unsupported)]
    [InlineData("confirm file answer", "unavailable", LocalFileAnswerOutcome.Unavailable)]
    [InlineData("confirm file answer", "cancelled", LocalFileAnswerOutcome.Cancelled)]
    [InlineData("confirm file answer", "none", LocalFileAnswerOutcome.NoEvidence)]
    [InlineData("cancel file answer", "success", null)]
    [InlineData("yes", "success", null)]
    public async Task VoiceFileAnswerReviewsOnlyMetadataAndUsesOneExactLocalTarget(
        string reply, string kind, LocalFileAnswerOutcome? expected)
    {
        var f = await AutomaticConfirmationHost();
        await using var host = f.ViewModel;
        using var preview = new LocalFilePreview(new FakeFileInspector(), f.Audit, TimeProvider.System,
            NullLogger<LocalFilePreview>.Instance);
        var model = new NativeFileAnswerModel { Kind = kind };
        host.BindFilePreview(preview, new FakeFilePicker());
        host.BindFileAnswer(new(preview, new LocalFileLexicalRetrieval(), new NativeFileAnswerPolicy(), model,
            f.Audit, TimeProvider.System, NullLogger<LocalFileAnswer>.Instance));
        await host.PreviewFileAsync();
        await host.ConfirmFilePreviewAsync(host.FileReview!.ReviewId);
        var current = true;
        MainViewModel.LocalFileAnswerVoiceEventArgs? captured = null;
        LocalFileAnswerResult? actual = null;
        host.FileAnswerVoiceRequested += (_, request) =>
        {
            captured = request;
            request.TryBind(() => current, async () =>
            {
                actual = await host.AnswerFileAsync(request.Source, request.Question, request.Target,
                    () => current, TestContext.Current.CancellationToken);
                return actual;
            }, () => current = false).Should().BeTrue();
            request.TryBind(() => true, () => throw new InvalidOperationException(), () => { }).Should().BeFalse();
        };
        f.TextToSpeech.BeforeSpeak = () =>
        {
            model.AdmissionCalls.Should().Be(0);
            f.Voice.EarlyTranscript = reply;
        };
        var question = kind is "none" ? "absent" : "  PrIvAtE marker?  ";
        await f.RaiseActivatedTranscriptAsync("Kora, answer file question " + question, 1);
        captured!.Question.Should().Be(question);
        f.TextToSpeech.SpokenText.Should().Contain("guide.txt").And.Contain("bytes")
            .And.Contain(LocalContextSessionTarget.FreshSessionDisclosure)
            .And.NotContain(question).And.NotContain(FakeFileInspector.Text).And.NotContain(@"C:\");
        f.Voice.StartedPhrases.Should().Equal("confirm file answer", "cancel file answer");
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
        (actual?.Outcome).Should().Be(expected);
        var expectedModelCalls = expected is null or LocalFileAnswerOutcome.NoEvidence ? 0 : 1;
        model.AdmissionCalls.Should().Be(expectedModelCalls);
        if (expectedModelCalls != 0)
        {
            model.Context!.UserRequest.Should().Be(question);
            model.Context.Request.Should().BeSameAs(captured.Target.Request);
            model.Context.Request.Origin.Should().Be(RequestOrigin.ActivatedVoice);
            f.Audit.Events.Where(item => string.Equals(item.ActionId, "file.answer.local", StringComparison.Ordinal)).Should().HaveCount(2)
                .And.OnlyContain(item => item.Initiator == SecurityAuditInitiator.VoiceCommand);
        }
        else { model.Context.Should().BeNull(); }
        f.HostStore.Records.Should().BeEmpty();
        await f.RaiseActivatedTranscriptAsync("Kora, confirm file answer", 1);
        model.AdmissionCalls.Should().Be(expectedModelCalls);
    }

    [Theory]
    [InlineData("confirm")]
    [InlineData("cancel")]
    [InlineData("question")]
    [InlineData("source")]
    [InlineData("owner")]
    [InlineData("owner-rebind")]
    [InlineData("privacy")]
    [InlineData("call")]
    [InlineData("speech")]
    [InlineData("input")]
    [InlineData("name")]
    [InlineData("expired")]
    [InlineData("clock-backward")]
    [InlineData("typed")]
    [InlineData("unprefixed")]
    public async Task ExplicitVoiceFileAnswerConfirmationRevalidatesOriginalReview(string change)
    {
        var f = await AutomaticConfirmationHost(false);
        await using var host = f.ViewModel;
        var time = new FileReadClock();
        using var preview = new LocalFilePreview(new FakeFileInspector(), f.Audit, time, NullLogger<LocalFilePreview>.Instance);
        var model = new NativeFileAnswerModel();
        host.BindFilePreview(preview, new FakeFilePicker());
        host.BindFileAnswer(new(preview, new LocalFileLexicalRetrieval(), new NativeFileAnswerPolicy(), model,
            f.Audit, time, NullLogger<LocalFileAnswer>.Instance), time);
        await host.PreviewFileAsync();
        await host.ConfirmFilePreviewAsync(host.FileReview!.ReviewId);
        var current = true;
        host.FileAnswerVoiceRequested += (_, request) => request.TryBind(() => current,
            async () => await host.AnswerFileAsync(request.Source, request.Question, request.Target, () => current,
                TestContext.Current.CancellationToken), () => current = false);
        await f.RaiseActivatedTranscriptAsync("Kora, answer file question private", 1);
        host.Transcript.Should().Contain("Readback complete");
        switch (change)
        {
            case "question": current = false; break;
            case "source": host.ClearFilePreview(); break;
            case "owner": host.BindVoiceOwnershipGate(() => false); break;
            case "owner-rebind": host.BindVoiceOwnershipGate(() => true); break;
            case "privacy": host.CloseForObservedPrivacyEvent("fixture", true); break;
            case "call": await host.SetManualCallAsync(true, RequestOrigin.LocalUi, host.CallPolicyRevision,
                TestContext.Current.CancellationToken); break;
            case "speech": host.DefaultResponseMode = ResponseOutputMode.VisualOnly; break;
            case "input": await f.RunAsync("inspect file"); break;
            case "name": await host.SetAssistantNameAsync("Nova"); break;
            case "expired": time.Now = time.Now.AddMinutes(2); break;
            case "clock-backward": time.Now = time.Now.AddSeconds(-1); break;
        }
        if (change is "typed") { await f.RunAsync("confirm file answer"); }
        else { await f.RaiseActivatedTranscriptAsync((change is "unprefixed" ? "" : "Kora, ")
            + (change is "cancel" ? "cancel file answer" : "confirm file answer"), 1); }
        model.AdmissionCalls.Should().Be(change is "confirm" ? 1 : 0, host.Transcript);
        if (change is "cancel") { current.Should().BeFalse(); }
    }

    [Theory]
    [InlineData("speech")]
    [InlineData("call")]
    [InlineData("missing")]
    [InlineData("native-unbound")]
    [InlineData("native-stale")]
    [InlineData("native-source")]
    [InlineData("invalid")]
    [InlineData("typed")]
    [InlineData("unprefixed")]
    [InlineData("playback")]
    [InlineData("prepare-fault")]
    [InlineData("source-during-readback")]
    public async Task VoiceFileAnswerRefusesBeforeModelWhenReviewOrReadbackIsUnavailable(string boundary)
    {
        var f = await AutomaticConfirmationHost(false);
        await using var host = f.ViewModel;
        using var preview = new LocalFilePreview(new FakeFileInspector(), f.Audit, TimeProvider.System,
            NullLogger<LocalFilePreview>.Instance);
        var model = new NativeFileAnswerModel();
        host.BindFilePreview(preview, new FakeFilePicker());
        host.BindFileAnswer(new(preview, new LocalFileLexicalRetrieval(), new NativeFileAnswerPolicy(), model,
            f.Audit, TimeProvider.System, NullLogger<LocalFileAnswer>.Instance));
        if (boundary is not "missing")
        {
            await host.PreviewFileAsync();
            await host.ConfirmFilePreviewAsync(host.FileReview!.ReviewId);
        }
        if (boundary is not "native-unbound")
        {
            host.FileAnswerVoiceRequested += (_, request) =>
            {
                if (boundary is "prepare-fault") { throw new IOException("private question"); }
                if (boundary is "native-source") { host.ClearFilePreview(); }
                request.TryBind(() => boundary is not "native-stale", () => throw new InvalidOperationException(), () => { });
            };
        }
        if (boundary is "speech") { host.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
        if (boundary is "call") { await host.SetManualCallAsync(true, RequestOrigin.LocalUi, host.CallPolicyRevision,
            TestContext.Current.CancellationToken); }
        if (boundary is "playback") { f.TextToSpeech.SpeakException = new IOException("private question"); }
        if (boundary is "source-during-readback") { f.TextToSpeech.BeforeSpeak = host.ClearFilePreview; }
        var phrase = "answer file question " + (boundary is "invalid" ? "!!!" : "private");
        if (boundary is "typed") { await f.RunAsync(phrase); }
        else { await f.RaiseActivatedTranscriptAsync((boundary is "unprefixed" ? "" : "Kora, ") + phrase, 1); }
        model.AdmissionCalls.Should().Be(0);
        host.Transcript.Should().NotContain("private question");
        await f.RaiseActivatedTranscriptAsync("Kora, confirm file answer", 1);
        model.AdmissionCalls.Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task VoiceFileAnswerJoinsRetiredAutomaticReplyWithoutModelUse(bool sourceChange)
    {
        var f = await AutomaticConfirmationHost();
        await using var host = f.ViewModel;
        using var preview = new LocalFilePreview(new FakeFileInspector(), f.Audit, TimeProvider.System,
            NullLogger<LocalFilePreview>.Instance);
        var model = new NativeFileAnswerModel();
        host.BindFilePreview(preview, new FakeFilePicker());
        host.BindFileAnswer(new(preview, new LocalFileLexicalRetrieval(), new NativeFileAnswerPolicy(), model,
            f.Audit, TimeProvider.System, NullLogger<LocalFileAnswer>.Instance));
        await host.PreviewFileAsync();
        await host.ConfirmFilePreviewAsync(host.FileReview!.ReviewId);
        var current = true;
        host.FileAnswerVoiceRequested += (_, request) => request.TryBind(() => current,
            () => throw new InvalidOperationException(), () => current = false);
        var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.TextToSpeech.BeforeSpeak = () => f.Voice.AfterStart = () =>
        {
            f.Voice.AfterStart = null;
            if (sourceChange) { host.ClearFilePreview(); }
            else { current = false; }
            opened.TrySetResult();
        };
        var run = f.RaiseActivatedTranscriptAsync("Kora, answer file question private", 1);
        await opened.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        f.Voice.PublishCompletion(new(f.Voice.Generation, VoiceRecognitionCompletionReason.NoSpeechRecognized));
        await run.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        host.Transcript.Should().Be("The voice confirmation window closed without the required reply. Nothing was confirmed.");
        model.AdmissionCalls.Should().Be(0);
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
        await f.RaiseActivatedTranscriptAsync("Kora, confirm file answer", 1);
        model.AdmissionCalls.Should().Be(0);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("stale")]
    [InlineData("exception")]
    public async Task VoiceFileAnswerNeverClaimsLateOrMissingNativeResult(string boundary)
    {
        var f = await AutomaticConfirmationHost();
        await using var host = f.ViewModel;
        using var preview = new LocalFilePreview(new FakeFileInspector(), f.Audit, TimeProvider.System,
            NullLogger<LocalFilePreview>.Instance);
        var current = true;
        var model = new NativeFileAnswerModel { OnRun = () => current = false };
        host.BindFilePreview(preview, new FakeFilePicker());
        host.BindFileAnswer(new(preview, new LocalFileLexicalRetrieval(), new NativeFileAnswerPolicy(), model,
            f.Audit, TimeProvider.System, NullLogger<LocalFileAnswer>.Instance));
        await host.PreviewFileAsync();
        await host.ConfirmFilePreviewAsync(host.FileReview!.ReviewId);
        host.FileAnswerVoiceRequested += (_, request) => request.TryBind(() => current, async () =>
        {
            if (boundary is "exception") { throw new IOException("private marker"); }
            if (boundary is "null") { return null; }
            return await host.AnswerFileAsync(request.Source, request.Question, request.Target, () => current,
                TestContext.Current.CancellationToken);
        }, () => current = false);
        f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript = "confirm file answer";
        await f.RaiseActivatedTranscriptAsync("Kora, answer file question private", 1);
        host.Transcript.Should().NotContain("Local file answer: Succeeded").And.NotContain("private marker");
        await f.RaiseActivatedTranscriptAsync("Kora, confirm file answer", 1);
        model.AdmissionCalls.Should().Be(boundary is "stale" ? 1 : 0);
    }

    [Theory]
    [InlineData("answer file")]
    [InlineData("Kora, answer file")]
    public async Task ExactAnswerRequestOpensOnlyCurrentSingleFileNativeQuestionWithoutModelUse(string command)
    {
        var fixture = new Fixture();
        using var preview = new LocalFilePreview(new FakeFileInspector(), fixture.Audit,
            TimeProvider.System, NullLogger<LocalFilePreview>.Instance);
        fixture.ViewModel.BindFilePreview(preview, new FakeFilePicker());
        var opened = 0;
        fixture.ViewModel.FileAnswerRequested += (_, _) => opened++;
        await fixture.RunAsync(command);
        opened.Should().Be(0);
        await fixture.ViewModel.PreviewFileAsync();
        await fixture.ViewModel.ConfirmFilePreviewAsync(fixture.ViewModel.FileReview!.ReviewId);
        await fixture.RunAsync(command);
        opened.Should().Be(1);

        fixture.HostStore.Records.Should().BeEmpty();
        fixture.ClipboardReader.Calls.Should().Be(0);
        fixture.ViewModel.ClearFilePreview();
        await fixture.RunAsync(command);
        opened.Should().Be(1);
    }

    [Fact]
    public async Task FileAnswerIsDeniedWithoutBoundActionAndStaleSourceNeverGetsImplicitlyChosen()
    {
        var fixture = new Fixture();
        var source = new LocalFileReference(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "unadmitted");
        (await fixture.ViewModel.AnswerFileAsync(source, "question",
            LocalContextSessionTarget.ReviewedFresh(HostRequest.Create(RequestOrigin.LocalUi)), () => true, TestContext.Current.CancellationToken))
            .Outcome.Should().Be(LocalFileAnswerOutcome.Denied);
    }

    [Fact]
    public async Task ProductionSourcePolicyRefusesBeforeSharedAdmissionEvidenceProviderOrBodyPersistence()
    {
        var f = new Fixture();
        using var preview = new LocalFilePreview(new FakeFileInspector(), f.Audit, TimeProvider.System, NullLogger<LocalFilePreview>.Instance);
        var runner = new NativeFileAnswerModel();
        f.ViewModel.BindFilePreview(preview, new FakeFilePicker());
        f.ViewModel.BindFileAnswer(new(preview, new LocalFileLexicalRetrieval(), new UnavailableLocalFileModelUsePolicy(), runner,
            f.Audit, TimeProvider.System, NullLogger<LocalFileAnswer>.Instance));
        await f.ViewModel.PreviewFileAsync();
        await f.ViewModel.ConfirmFilePreviewAsync(f.ViewModel.FileReview!.ReviewId);
        var source = f.ViewModel.FileRevision!;
        const string question = "private marker";
        var result = await f.ViewModel.AnswerFileAsync(source.Reference, question, ReviewedFileTarget(source), () => true, TestContext.Current.CancellationToken);
        result.Outcome.Should().Be(LocalFileAnswerOutcome.SourceUseUnavailable);
        result.SourceUseDecision.Should().Be(LocalFileModelUseDecision.SourceUsePolicyMissing);
        result.Claims.Should().BeEmpty();
        result.ExecutionReason.Should().BeNull();
        result.ExecutionState.Should().BeNull();
        runner.AdmissionCalls.Should().Be(0);
        runner.Context.Should().BeNull();
        f.HostStore.Records.Should().BeEmpty();

        f.ClipboardReader.Calls.Should().Be(0);
        f.ViewModel.ResponseBody.Should().NotContain(FakeFileInspector.Text);
        f.ViewModel.Transcript.Should().NotContain(question);
    }

    [Theory]
    [InlineData("unsupported", LocalFileAnswerOutcome.Unsupported)]
    [InlineData("success", LocalFileAnswerOutcome.Succeeded)]
    [InlineData("cancelled", LocalFileAnswerOutcome.Cancelled)]
    [InlineData("unavailable", LocalFileAnswerOutcome.Unavailable)]
    [InlineData("none", LocalFileAnswerOutcome.NoEvidence)]
    public async Task NativeFileAnswerUsesNewLinkedProvenanceAndNeverConversationOrLegacyReasoner(string outcome, LocalFileAnswerOutcome expected)
    {
        var f = new Fixture();
        using var preview = new LocalFilePreview(new FakeFileInspector(), f.Audit, TimeProvider.System, NullLogger<LocalFilePreview>.Instance);
        var model = new NativeFileAnswerModel { Kind = outcome };
        var action = new LocalFileAnswer(preview, new LocalFileLexicalRetrieval(), new NativeFileAnswerPolicy(), model,
            f.Audit, TimeProvider.System, NullLogger<LocalFileAnswer>.Instance);
        f.ViewModel.BindFilePreview(preview, new FakeFilePicker());
        f.ViewModel.BindFileAnswer(action);
        var duplicate = () => f.ViewModel.BindFileAnswer(action);
        duplicate.Should().Throw<InvalidOperationException>();
        var openings = 0;
        f.ViewModel.FileAnswerRequested += (_, _) => openings++;
        await f.ViewModel.PreviewFileAsync();
        await f.ViewModel.ConfirmFilePreviewAsync(f.ViewModel.FileReview!.ReviewId);
        var source = f.ViewModel.FileRevision!;
        await f.ViewModel.RequestFileAnswerAsync();
        openings.Should().Be(1);
        const string question = "  private marker? ";
        var target = ReviewedFileTarget(source);
        var result = await f.ViewModel.AnswerFileAsync(source.Reference,
            string.Equals(outcome, "none", StringComparison.Ordinal) ? "absent" : question, target, () => true, TestContext.Current.CancellationToken);
        result.Outcome.Should().Be(expected);
        if (model.Context is { } context)
        {
            context.UserRequest.Should().Be(question);
            context.Request.Origin.Should().Be(RequestOrigin.LocalUi);
            context.Request.Should().BeSameAs(target.Request);
            context.Request.SessionId.Should().NotBe(source.Review.Request.SessionId);
            context.Request.TaskId.Should().NotBe(source.Review.Request.TaskId);
            context.Request.RequestId.Should().NotBe(source.Review.Request.RequestId);
        }
        f.ViewModel.Transcript.Should().NotContain(question);
        f.ViewModel.ResponseBody.Should().NotContain(FakeFileInspector.Text);

        f.HostStore.Records.Should().BeEmpty();
        using var scope = HostActivity.BeginRoot(source.Review.Request, HostActivityLayer.Application, HostOperation.Request);
        await f.ViewModel.RequestFileAnswerAsync();
        openings.Should().Be(2);
        (await f.ViewModel.AnswerFileAsync(source.Reference, "private", ReviewedFileTarget(source), () => true, TestContext.Current.CancellationToken))
            .Outcome.Should().Be(string.Equals(outcome, "none", StringComparison.Ordinal) ? LocalFileAnswerOutcome.Unsupported : expected);
    }

    [Theory]
    [InlineData("native", LocalFileAnswerOutcome.Denied)]
    [InlineData("owner", LocalFileAnswerOutcome.Denied)]
    [InlineData("system", LocalFileAnswerOutcome.Denied)]
    [InlineData("foreign", LocalFileAnswerOutcome.Denied)]
    [InlineData("task", LocalFileAnswerOutcome.Denied)]
    [InlineData("invocation", LocalFileAnswerOutcome.Denied)]
    [InlineData("stopped", LocalFileAnswerOutcome.Denied)]
    [InlineData("missing", LocalFileAnswerOutcome.Stale)]
    [InlineData("revision", LocalFileAnswerOutcome.Stale)]
    public async Task NativeFileAnswerCannotRebindForeignContextOrImplicitlySelectMissingSource(string boundary, LocalFileAnswerOutcome expected)
    {
        var f = new Fixture();
        using var preview = new LocalFilePreview(new FakeFileInspector(), f.Audit, TimeProvider.System, NullLogger<LocalFilePreview>.Instance);
        var model = new NativeFileAnswerModel();
        f.ViewModel.BindFilePreview(preview, new FakeFilePicker());
        f.ViewModel.BindFileAnswer(new(preview, new LocalFileLexicalRetrieval(), new NativeFileAnswerPolicy(), model,
            f.Audit, TimeProvider.System, NullLogger<LocalFileAnswer>.Instance));
        await f.ViewModel.PreviewFileAsync();
        await f.ViewModel.ConfirmFilePreviewAsync(f.ViewModel.FileReview!.ReviewId);
        var source = f.ViewModel.FileRevision!;
        var original = source.Review.Request;
        using var scope = boundary switch
        {
            "system" => HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem), HostActivityLayer.Application, HostOperation.Request),
            "foreign" => HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request),
            "task" => HostActivity.BeginRoot(new(original.RequestId, original.SessionId, new(Guid.NewGuid()), RequestOrigin.LocalUi),
                HostActivityLayer.Application, HostOperation.Request),
            "invocation" => HostActivity.BeginRoot(new(original.RequestId, original.SessionId, original.TaskId, RequestOrigin.LocalUi, new(Guid.NewGuid())),
                HostActivityLayer.Application, HostOperation.Request),
            "stopped" => HostActivity.BeginRoot(original, HostActivityLayer.Application, HostOperation.Request),
            _ => null,
        };
        if (string.Equals(boundary, "stopped", StringComparison.Ordinal)) { scope!.Activity!.Stop(); }
        if (string.Equals(boundary, "missing", StringComparison.Ordinal)) { f.ViewModel.ClearFilePreview(); }
        if (string.Equals(boundary, "owner", StringComparison.Ordinal)) { f.ViewModel.BindClipboardOwnershipGate(() => false); }
        var exact = string.Equals(boundary, "revision", StringComparison.Ordinal) ? source.Reference with { RevisionId = Guid.NewGuid() } : source.Reference;
        (await f.ViewModel.AnswerFileAsync(exact, "private", ReviewedFileTarget(source), () => !string.Equals(boundary, "native", StringComparison.Ordinal),
            TestContext.Current.CancellationToken)).Outcome.Should().Be(expected);
        model.Context.Should().BeNull();
    }

    [Theory]
    [InlineData("session")]
    [InlineData("task")]
    [InlineData("origin")]
    [InlineData("invocation")]
    public async Task NativeFileAnswerRejectsReviewedTargetWithForeignSourceLineage(string defect)
    {
        var f = new Fixture();
        using var preview = new LocalFilePreview(new FakeFileInspector(), f.Audit, TimeProvider.System, NullLogger<LocalFilePreview>.Instance);
        var runner = new NativeFileAnswerModel();
        f.ViewModel.BindFilePreview(preview, new FakeFilePicker());
        f.ViewModel.BindFileAnswer(new(preview, new LocalFileLexicalRetrieval(), new NativeFileAnswerPolicy(), runner,
            f.Audit, TimeProvider.System, NullLogger<LocalFileAnswer>.Instance));
        await f.ViewModel.PreviewFileAsync();
        await f.ViewModel.ConfirmFilePreviewAsync(f.ViewModel.FileReview!.ReviewId);
        var file = f.ViewModel.FileRevision!;
        var original = file.Review.Request;
        var source = new HostRequest(new(Guid.NewGuid()), defect is "session" ? new(Guid.NewGuid()) : original.SessionId,
            defect is "task" ? new(Guid.NewGuid()) : original.TaskId,
            defect is "origin" ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi,
            defect is "invocation" ? new HostId<InvocationIdentity>(Guid.NewGuid()) : null);
        var target = LocalContextSessionTarget.ReviewedFresh(source, HostRequest.Create(source.Origin));
        (await f.ViewModel.AnswerFileAsync(file.Reference, "private", target, () => true, TestContext.Current.CancellationToken))
            .Outcome.Should().Be(LocalFileAnswerOutcome.Denied);
        runner.AdmissionCalls.Should().Be(0);
    }

    [Theory]
    [InlineData("source")]
    [InlineData("question")]
    [InlineData("privacy")]
    [InlineData("call")]
    [InlineData("ownership")]
    public async Task NativeFileAnswerFinalPresentationFencesSourceQuestionAndHostRevocationAfterFakeAllow(string change)
    {
        var f = new Fixture();
        using var preview = new LocalFilePreview(new FakeFileInspector(), f.Audit, TimeProvider.System, NullLogger<LocalFilePreview>.Instance);
        var current = true;
        var model = new NativeFileAnswerModel
        {
            OnRunAsync = async () =>
            {
                switch (change)
                {
                    case "question": current = false; break;
                    case "privacy": f.ViewModel.CloseForObservedPrivacyEvent("fixture", hidePresentation: true); break;
                    case "call":
                        await f.ViewModel.SetManualCallAsync(true, RequestOrigin.LocalUi, f.ViewModel.CallPolicyRevision,
                            TestContext.Current.CancellationToken);
                        break;
                    case "ownership": f.ViewModel.BindClipboardOwnershipGate(() => false); break;
                    default: f.ViewModel.ClearFilePreview(); break;
                }
            },
        };
        f.ViewModel.BindFilePreview(preview, new FakeFilePicker());
        f.ViewModel.BindFileAnswer(new(preview, new LocalFileLexicalRetrieval(), new NativeFileAnswerPolicy(), model,
            f.Audit, TimeProvider.System, NullLogger<LocalFileAnswer>.Instance));
        await f.ViewModel.PreviewFileAsync();
        await f.ViewModel.ConfirmFilePreviewAsync(f.ViewModel.FileReview!.ReviewId);
        await f.ViewModel.RequestFileAnswerAsync();
        var source = f.ViewModel.FileRevision!;
        var result = await f.ViewModel.AnswerFileAsync(source.Reference, "private", ReviewedFileTarget(source), () => current,
            TestContext.Current.CancellationToken);
        result.Outcome.Should().Be(LocalFileAnswerOutcome.Stale);
        result.Claims.Should().BeEmpty();
        model.Context.Should().NotBeNull();

    }

    private sealed class NativeFileAnswerPolicy : ILocalFileModelUsePolicy
    {
        public Task<LocalFileModelUseDecision> AdmitAsync(LocalFileRevision source, string question,
            LocalFileSearchResult excerpts, CancellationToken cancellationToken) => Task.FromResult(LocalFileModelUseDecision.Allowed);
    }

    private static LocalContextSessionTarget ReviewedFileTarget(LocalFileRevision source) =>
        LocalContextSessionTarget.ReviewedFresh(new(new(Guid.NewGuid()), source.Review.Request.SessionId,
            source.Review.Request.TaskId, RequestOrigin.LocalUi), HostRequest.Create(RequestOrigin.LocalUi));

    private sealed class NativeFileAnswerModel : IModelContextRunner
    {
        internal int AdmissionCalls { get; private set; }
        internal string Kind { get; init; } = "unsupported";
        internal Action? OnRun { get; init; }
        internal Func<Task>? OnRunAsync { get; init; }
        internal ModelContextEnvelope? Context { get; private set; }
        public Task<ModelContextAdmission> AdmitAsync(LocalContextSessionTarget target, Func<bool> sourceCurrent,
            CancellationToken token, Func<CancellationToken, Task>? validateSource = null)
        {
            AdmissionCalls++;
            sourceCurrent().Should().BeTrue();
            target.SourceRequest.Should().BeSameAs(HostActivity.RequireCurrent().Request);
            return Task.FromResult(new ModelContextAdmission(new Lease(this, target.Request)));
        }
        private sealed class Lease(NativeFileAnswerModel owner, HostRequest request) : IAdmittedModelContextTurn
        {
            public HostRequest Request => request;
            public HostRevision SessionGeneration => new(1);
            public Task<LocalContextTurnReceipt> Completion { get; private set; } = Task.FromResult(
                new LocalContextTurnReceipt(request, ModelTurnOutcome.Cancelled, LocalContextTurnReason.Cancelled));
            public Task<LocalContextTurnReceipt> RunAsync(ModelContextEnvelope context, CancellationToken token) =>
                Completion = owner.RunModel(context);
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
        private async Task<LocalContextTurnReceipt> RunModel(ModelContextEnvelope context)
        {
            Context = context;
            OnRun?.Invoke();
            if (OnRunAsync is { } callback) { await callback(); }
            var outcome = Kind switch
            {
                "cancelled" => ModelTurnOutcome.Cancelled,
                "unavailable" => ModelTurnOutcome.Unavailable,
                _ => ModelTurnOutcome.Succeeded,
            };
            var answer = string.Equals(Kind, "success", StringComparison.Ordinal)
                ? JsonSerializer.Serialize(new { unsupported = false, claims = new[] { new { text = "Exact marker", evidenceIds = new[] { context.Evidence[0].Id.Value } } } })
                : "{\"unsupported\":true,\"claims\":[]}";
            var result = new ModelTurnResult(outcome, ModelTurnReason.None,
                new(new(Guid.NewGuid()), context.Request, ModelProviderSelection.OllamaCandidate), new(answer, null));
            return new LocalContextTurnReceipt(context.Request, outcome, LocalContextTurnReason.Completed,
                HostTaskState.Succeeded, result);
        }
    }
}

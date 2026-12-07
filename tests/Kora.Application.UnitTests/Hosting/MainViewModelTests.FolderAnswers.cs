using AwesomeAssertions;
using Kora.Application.Context;
using Kora.Application.Dependencies;
using Kora.Core.Context;
using Kora.Core.Context.FolderAnswers;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Tools.Files;
using Kora.Tools.Files.FolderAnswers;
using Microsoft.Extensions.Logging.Abstractions;
using System.Diagnostics;
using Kora.Application.ViewModels;
using Kora.Core.Auditing;
using Kora.Core.Communication;
using Kora.Core.Voice;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData("invalid-question")]
    [InlineData("unbound")]
    [InlineData("bind-native")]
    [InlineData("bind-authority")]
    [InlineData("binding-fault")]
    [InlineData("null-preparation")]
    [InlineData("no-evidence")]
    [InlineData("prepare-native")]
    [InlineData("prepare-source")]
    [InlineData("prepare-target")]
    [InlineData("prepare-question")]
    [InlineData("prepare-selected")]
    [InlineData("prepare-fork")]
    [InlineData("prepare-foreign")]
    [InlineData("prepare-uncorrelated")]
    [InlineData("prepare-ambient-retired")]
    [InlineData("search-completion-source")]
    [InlineData("invalid-choice")]
    [InlineData("absent-number")]
    [InlineData("confirm-before-choice")]
    [InlineData("choose-null")]
    [InlineData("choose-native")]
    [InlineData("choose-source")]
    [InlineData("choose-unselected")]
    [InlineData("choose-expired")]
    [InlineData("choose-fork")]
    [InlineData("choose-target")]
    [InlineData("choose-question")]
    [InlineData("choose-retrieval")]
    [InlineData("choose-other")]
    [InlineData("readback-native")]
    [InlineData("readback-source")]
    [InlineData("readback-expired")]
    [InlineData("readback-completion-expired")]
    [InlineData("playback")]
    [InlineData("null-result")]
    [InlineData("result-native")]
    [InlineData("result-source")]
    [InlineData("result-expired")]
    [InlineData("execute-fault")]
    [InlineData("model-native")]
    [InlineData("model-call")]
    public async Task VoiceFolderWorkflowRefusesIncompleteChangedOrUnavailableReviewWithoutModel(string fault)
    {
        var f = await AutomaticConfirmationHost(false);
        await using var host = f.ViewModel;
        using var preview = new LocalFilePreview(new FolderInspector(), f.Audit, TimeProvider.System, NullLogger<LocalFilePreview>.Instance);
        var current = true;
        var model = new NativeFileAnswerModel
        {
            Kind = "success",
            OnRunAsync = async () =>
            {
                await Task.Yield();
                if (fault is "model-native") { current = false; }
                if (fault is "model-call")
                {
                    await host.SetManualCallAsync(true, RequestOrigin.LocalUi, host.CallPolicyRevision,
                        TestContext.Current.CancellationToken);
                }
            },
        };
        host.BindFilePreview(preview, new FakeFilePicker(), folders: new NativeFolderPicker());
        host.BindFolderAnswer(new(preview, new LocalFileLexicalRetrieval(), new NativeFileAnswerPolicy(), model,
            f.Audit, TimeProvider.System, NullLogger<LocalFolderAnswer>.Instance));
        await host.PreviewFolderAsync();
        await host.ConfirmFilePreviewAsync(host.FolderReview!.ReviewId);
        FolderAnswerReview? raw = null;
        FolderAnswerReview? chosen = null;
        var retireAmbient = false;
        LocalFileAnswerResult? executed = null;
        host.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(MainViewModel.IsSpeaking) && !host.IsSpeaking)
            {
                if (fault is "search-completion-source") { host.ClearFilePreview(); }
                if (fault is "readback-completion-expired" && chosen is not null) { chosen.Invalidate(); }
            }
        };
        static FolderAnswerReview Fork(FolderAnswerReview review, string kind) => new(
            kind.EndsWith("fork", StringComparison.Ordinal) ? new(review.Source.Review, review.Source.Files) : review.Source,
            kind.EndsWith("question", StringComparison.Ordinal) ? "private marker" : review.Question, review.Search,
            kind.EndsWith("target", StringComparison.Ordinal)
                ? LocalContextSessionTarget.ReviewedFresh(review.Target.SourceRequest, HostRequest.Create(RequestOrigin.ActivatedVoice))
                : review.Target);
        host.FolderAnswerVoiceRequested += (_, request) =>
        {
            if (fault is "unbound") { return; }
            if (fault is "binding-fault") { throw new IOException("private source path"); }
            if (fault is "bind-authority") { host.ClearFilePreview(); }
            request.TryBind(() =>
            {
                if (retireAmbient) { Activity.Current = null; }
                return fault is not "bind-native" && current;
            }, async () =>
            {
                if (fault is "null-preparation") { return null; }
                if (fault is "no-evidence") { return new(LocalFileAnswerOutcome.NoEvidence); }
                if (fault is "prepare-foreign")
                {
                    using var other = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
                        HostActivityLayer.Application, HostOperation.Request);
                    var denied = await host.PrepareFolderAnswerAsync(request.Source, request.Question, () => current,
                        TestContext.Current.CancellationToken);
                    denied.Outcome.Should().Be(LocalFileAnswerOutcome.Denied);
                    return denied;
                }
                if (fault is "prepare-uncorrelated")
                {
                    Task<FolderAnswerPreparation> preparation;
                    using (ExecutionContext.SuppressFlow())
                    {
                        preparation = Task.Run(() => host.PrepareFolderAnswerAsync(request.Source, request.Question, () => current,
                            CancellationToken.None));
                    }
                    var denied = await preparation;
                    denied.Outcome.Should().Be(LocalFileAnswerOutcome.Denied);
                    return denied;
                }
                if (fault is "prepare-ambient-retired") { retireAmbient = true; }
                var result = await host.PrepareFolderAnswerAsync(request.Source, request.Question, () => current,
                    TestContext.Current.CancellationToken);
                if (fault is "prepare-ambient-retired")
                {
                    result.Outcome.Should().Be(LocalFileAnswerOutcome.Denied);
                    return result;
                }
                raw = result.Review!;
                if (fault is "prepare-native") { current = false; }
                if (fault is "prepare-source") { host.ClearFilePreview(); }
                if (fault is "prepare-target" or "prepare-question" or "prepare-fork") { return result with { Review = Fork(raw, fault) }; }
                if (fault is "prepare-selected") { return result with { Review = raw.SelectEvidence([raw.Search.Citations[0]]) }; }
                return result;
            }, numbers =>
            {
                if (fault is "choose-null") { return Task.FromResult<FolderAnswerReview?>(null); }
                if (fault is "choose-unselected") { return Task.FromResult(raw); }
                var owner = fault is "choose-fork" or "choose-target" or "choose-question" or "choose-retrieval" ? Fork(raw!, fault) : raw!;
                chosen = owner.SelectEvidence([owner.RetrievedSearch.Citations[fault is "choose-other" ? 1 : numbers[0] - 1]]);
                if (fault is "choose-native") { current = false; }
                if (fault is "choose-source") { host.ClearFilePreview(); }
                if (fault is "choose-expired") { chosen.Invalidate(); }
                return Task.FromResult<FolderAnswerReview?>(chosen);
            }, async () =>
            {
                if (fault is "execute-fault") { throw new IOException("private source path"); }
                if (fault is "null-result") { return null; }
                if (fault is "model-native" or "model-call")
                {
                    executed = await host.AnswerFolderAsync(chosen!, () => true, TestContext.Current.CancellationToken);
                    return executed;
                }
                if (fault is "result-native") { current = false; }
                if (fault is "result-source") { host.ClearFilePreview(); }
                if (fault is "result-expired") { chosen!.Invalidate(); }
                return LocalFileAnswerResult.Empty(LocalFileAnswerOutcome.Unavailable);
            }, () => current = false);
        };
        if (fault is "playback") { f.TextToSpeech.SpeakException = new IOException("private source path"); }
        await f.RaiseActivatedTranscriptAsync("Kora, answer folder question " + (fault is "invalid-question" ? "!!!" : "private"), 1);
        if (fault is "confirm-before-choice") { await f.RaiseActivatedTranscriptAsync("Kora, confirm folder answer", 1); }
        else
        {
            f.TextToSpeech.BeforeSpeak = () =>
            {
                if (fault is "readback-native") { current = false; }
                if (fault is "readback-source") { host.ClearFilePreview(); }
                if (fault is "readback-expired") { chosen!.Invalidate(); }
            };
            await f.RaiseActivatedTranscriptAsync("Kora, choose folder excerpts "
                + (fault is "invalid-choice" ? "0" : fault is "absent-number" ? "8" : "1"), 1);
            await f.RaiseActivatedTranscriptAsync("Kora, confirm folder answer", 1);
        }
        model.AdmissionCalls.Should().Be(fault is "model-native" or "model-call" ? 1 : 0);
        if (fault is "model-native" or "model-call")
        {
            executed!.Outcome.Should().Be(LocalFileAnswerOutcome.Stale);
            executed.Claims.Should().BeEmpty();
            host.Transcript.Should().Be("Local folder answer did not complete. No answer claimed.");
        }
        host.Transcript.Should().NotContain("private source path");
        f.HostStore.Records.Should().BeEmpty();
    }

    [Theory]
    [InlineData("confirm folder answer", "success", LocalFileAnswerOutcome.Succeeded)]
    [InlineData("confirm folder answer", "unsupported", LocalFileAnswerOutcome.Unsupported)]
    [InlineData("confirm folder answer", "unavailable", LocalFileAnswerOutcome.Unavailable)]
    [InlineData("cancel folder answer", "success", null)]
    [InlineData("yes", "success", null)]
    public async Task VoiceFolderAnswerSearchesThenChoosesOnlyExactEvidenceBeforeOneShotModelUse(
        string reply, string kind, LocalFileAnswerOutcome? expected)
    {
        var f = await AutomaticConfirmationHost();
        await using var host = f.ViewModel;
        var inspector = new FolderInspector();
        using var preview = new LocalFilePreview(inspector, f.Audit, TimeProvider.System, NullLogger<LocalFilePreview>.Instance);
        var model = new NativeFileAnswerModel { Kind = kind };
        host.BindFilePreview(preview, new FakeFilePicker(), folders: new NativeFolderPicker());
        host.BindFolderAnswer(new(preview, new LocalFileLexicalRetrieval(), new NativeFileAnswerPolicy(), model,
            f.Audit, TimeProvider.System, NullLogger<LocalFolderAnswer>.Instance));
        await host.PreviewFolderAsync();
        await host.ConfirmFilePreviewAsync(host.FolderReview!.ReviewId);
        FolderAnswerReview? retrieved = null;
        FolderAnswerReview? chosen = null;
        LocalFileAnswerResult? actual = null;
        MainViewModel.LocalFolderAnswerVoiceEventArgs? captured = null;
        var current = true;
        host.FolderAnswerVoiceRequested += (_, request) =>
        {
            captured = request;
            request.TryBind(() => current, async () =>
            {
                var result = await host.PrepareFolderAnswerAsync(request.Source, request.Question,
                    () => current, TestContext.Current.CancellationToken);
                retrieved = result.Review;
                return result;
            }, numbers =>
            {
                chosen = retrieved!.SelectEvidence(numbers.Select(number => retrieved.RetrievedSearch.Citations[number - 1]).ToArray());
                return Task.FromResult<FolderAnswerReview?>(chosen);
            }, async () => actual = await host.AnswerFolderAsync(chosen!, () => current, TestContext.Current.CancellationToken),
                () => current = false).Should().BeTrue();
            request.TryBind(() => true, () => throw new IOException(), _ => throw new IOException(),
                () => throw new IOException(), () => { }).Should().BeFalse();
        };
        await f.RaiseActivatedTranscriptAsync("Kora, answer folder question  PrIvAtE folder?  ", 1);
        retrieved.Should().NotBeNull();
        retrieved!.IsUserSelected.Should().BeFalse();
        chosen.Should().BeNull();
        model.AdmissionCalls.Should().Be(0);
        host.Transcript.Should().Contain("None is chosen");
        f.TextToSpeech.BeforeSpeak = () =>
        {
            model.AdmissionCalls.Should().Be(0);
            f.Voice.EarlyTranscript = reply;
        };
        await f.RaiseActivatedTranscriptAsync("Kora, choose folder excerpts 2", 1);
        f.TextToSpeech.SpokenText.Should().Contain("Guides").And.Contain("2 files")
            .And.Contain("1 chosen excerpts").And.Contain("1 omitted")
            .And.Contain(LocalContextSessionTarget.FreshSessionDisclosure).And.NotContain("PrIvAtE")
            .And.NotContain(FolderInspector.Text).And.NotContain(@"C:\");
        f.Voice.StartedPhrases.Should().Equal("confirm folder answer", "cancel folder answer");
        (actual?.Outcome).Should().Be(expected);
        model.AdmissionCalls.Should().Be(expected is null ? 0 : 1);
        if (model.Context is { } context)
        {
            context.Request.Should().BeSameAs(captured!.Target.Request);
            context.Request.Origin.Should().Be(RequestOrigin.ActivatedVoice);
            context.Tools.Should().BeEmpty();
            context.Evidence.Select(item => item.Content).Should().Equal(chosen!.Search.Citations.Select(item => item.Excerpt));
            f.Audit.Events.Where(item => item.ActionId.StartsWith("folder.answer.", StringComparison.Ordinal))
                .Should().OnlyContain(item => item.Initiator == SecurityAuditInitiator.VoiceCommand);
        }
        inspector.Reads.Should().Be(2);
        f.HostStore.Records.Should().BeEmpty();
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
        await f.RaiseActivatedTranscriptAsync("Kora, confirm folder answer", 1);
        model.AdmissionCalls.Should().Be(expected is null ? 0 : 1);
    }

    [Theory]
    [InlineData("confirm")]
    [InlineData("cancel")]
    [InlineData("question")]
    [InlineData("selection")]
    [InlineData("source")]
    [InlineData("owner")]
    [InlineData("owner-rebind")]
    [InlineData("privacy")]
    [InlineData("call")]
    [InlineData("speech")]
    [InlineData("input")]
    [InlineData("name")]
    [InlineData("expired")]
    [InlineData("typed")]
    [InlineData("unprefixed")]
    public async Task ManualFolderConfirmationRevalidatesSourceChosenSetAndVoiceAuthority(string change)
    {
        var f = await AutomaticConfirmationHost(false);
        await using var host = f.ViewModel;
        using var preview = new LocalFilePreview(new FolderInspector(), f.Audit, TimeProvider.System, NullLogger<LocalFilePreview>.Instance);
        var model = new NativeFileAnswerModel();
        host.BindFilePreview(preview, new FakeFilePicker(), folders: new NativeFolderPicker());
        host.BindFolderAnswer(new(preview, new LocalFileLexicalRetrieval(), new NativeFileAnswerPolicy(), model,
            f.Audit, TimeProvider.System, NullLogger<LocalFolderAnswer>.Instance));
        await host.PreviewFolderAsync();
        await host.ConfirmFilePreviewAsync(host.FolderReview!.ReviewId);
        FolderAnswerReview? raw = null;
        FolderAnswerReview? chosen = null;
        var current = true;
        host.FolderAnswerVoiceRequested += (_, request) => request.TryBind(() => current, async () =>
        {
            var result = await host.PrepareFolderAnswerAsync(request.Source, request.Question, () => current, TestContext.Current.CancellationToken);
            raw = result.Review;
            return result;
        }, numbers =>
        {
            chosen = raw!.SelectEvidence(numbers.Select(number => raw.RetrievedSearch.Citations[number - 1]).ToArray());
            return Task.FromResult<FolderAnswerReview?>(chosen);
        }, async () => await host.AnswerFolderAsync(chosen!, () => current, TestContext.Current.CancellationToken), () => current = false);
        await f.RaiseActivatedTranscriptAsync("Kora, answer folder question private", 1);
        await f.RaiseActivatedTranscriptAsync("Kora, choose folder excerpts 1", 1);
        host.Transcript.Should().Contain("Readback complete");
        switch (change)
        {
            case "question": current = false; break;
            case "selection": chosen!.InvalidateSelection(); break;
            case "source": host.ClearFilePreview(); break;
            case "owner": host.BindVoiceOwnershipGate(() => false); break;
            case "owner-rebind": host.BindVoiceOwnershipGate(() => true); break;
            case "privacy": host.CloseForObservedPrivacyEvent("fixture", true); break;
            case "call": await host.SetManualCallAsync(true, RequestOrigin.LocalUi, host.CallPolicyRevision,
                TestContext.Current.CancellationToken); break;
            case "speech": host.DefaultResponseMode = ResponseOutputMode.VisualOnly; break;
            case "input": await f.RunAsync("inspect folder"); break;
            case "name": await host.SetAssistantNameAsync("Nova"); break;
            case "expired": raw!.Invalidate(); break;
        }
        if (change is "typed") { await f.RunAsync("confirm folder answer"); }
        else { await f.RaiseActivatedTranscriptAsync((change is "unprefixed" ? "" : "Kora, ")
            + (change is "cancel" ? "cancel folder answer" : "confirm folder answer"), 1); }
        model.AdmissionCalls.Should().Be(change is "confirm" ? 1 : 0, host.Transcript);
        if (change is "cancel") { current.Should().BeFalse(); }
    }

    [Theory]
    [InlineData("success", LocalFileAnswerOutcome.Succeeded)]
    [InlineData("unsupported", LocalFileAnswerOutcome.Unsupported)]
    [InlineData("cancelled", LocalFileAnswerOutcome.Cancelled)]
    [InlineData("unavailable", LocalFileAnswerOutcome.Unavailable)]
    [InlineData("policy", LocalFileAnswerOutcome.SourceUseUnavailable)]
    public async Task FolderAnswerCompletesSeparateExactReviewAndConfirmationWithoutConversationOrPersistence(
        string kind, LocalFileAnswerOutcome expected)
    {
        var f = new Fixture();
        var inspector = new FolderInspector();
        using var preview = new LocalFilePreview(inspector, f.Audit, TimeProvider.System, NullLogger<LocalFilePreview>.Instance);
        var model = new NativeFileAnswerModel { Kind = kind };
        var action = new LocalFolderAnswer(preview, new LocalFileLexicalRetrieval(),
            string.Equals(kind, "policy", StringComparison.Ordinal) ? new UnavailableLocalFileModelUsePolicy() : LocalSourceUsePolicy.Instance,
            model, f.Audit, TimeProvider.System, NullLogger<LocalFolderAnswer>.Instance);
        f.ViewModel.BindFilePreview(preview, new FakeFilePicker(), folders: new NativeFolderPicker());
        f.ViewModel.BindFolderAnswer(action);
        var duplicate = () => f.ViewModel.BindFolderAnswer(action);
        duplicate.Should().Throw<InvalidOperationException>();
        await f.ViewModel.PreviewFolderAsync();
        inspector.Reads.Should().Be(0);
        await f.ViewModel.ConfirmFilePreviewAsync(f.ViewModel.FolderReview!.ReviewId);
        var source = f.ViewModel.FolderRevision!;
        var prepared = await f.ViewModel.PrepareFolderAnswerAsync(source.Reference, "private folder?", () => true, TestContext.Current.CancellationToken);
        prepared.Outcome.Should().Be(LocalFileAnswerOutcome.Succeeded);
        var review = prepared.Review!.SelectEvidence([prepared.Review.Search.Citations[1]]);
        model.AdmissionCalls.Should().Be(0);
        review.Search.Citations.Should().ContainSingle();
        review.RetrievedSearch.Citations.Should().HaveCount(2);
        var result = await f.ViewModel.AnswerFolderAsync(review, () => true, TestContext.Current.CancellationToken);
        result.Outcome.Should().Be(expected);
        inspector.Reads.Should().Be(2);
        f.ViewModel.Transcript.Should().NotContain("private folder");
        f.ViewModel.ResponseBody.Should().NotContain(FolderInspector.Text);
        f.HostStore.Records.Should().BeEmpty();
        f.ClipboardReader.Calls.Should().Be(0);
        if (model.Context is { } context)
        {
            context.Request.Should().BeSameAs(review.Target.Request);
            context.Request.SessionId.Should().NotBe(source.Review.Request.SessionId);
            context.Tools.Should().BeEmpty();
            context.Evidence.Select(item => item.Content).Should().Equal(review.Search.Citations.Select(citation => citation.Excerpt));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SubsetCannotHideCredentialRiskElsewhereInWholeEvidenceFileOrOriginalQuestion(bool questionRisk)
    {
        var f = new Fixture();
        var inspector = new FolderInspector
        {
            Content = questionRisk ? FolderInspector.Text : "private folder marker\n" + new string('z', 2048) + "\napi_key=example",
        };
        using var preview = new LocalFilePreview(inspector, f.Audit, TimeProvider.System, NullLogger<LocalFilePreview>.Instance);
        var model = new NativeFileAnswerModel { Kind = "success" };
        f.ViewModel.BindFilePreview(preview, new FakeFilePicker(), folders: new NativeFolderPicker());
        f.ViewModel.BindFolderAnswer(new(preview, new LocalFileLexicalRetrieval(), LocalSourceUsePolicy.Instance,
            model, f.Audit, TimeProvider.System, NullLogger<LocalFolderAnswer>.Instance));
        await f.ViewModel.PreviewFolderAsync();
        await f.ViewModel.ConfirmFilePreviewAsync(f.ViewModel.FolderReview!.ReviewId);
        var raw = (await f.ViewModel.PrepareFolderAnswerAsync(f.ViewModel.FolderRevision!.Reference,
            questionRisk ? "private api_key=example" : "private", () => true, TestContext.Current.CancellationToken)).Review!;
        var selected = raw.SelectEvidence([raw.Search.Citations[0]]);
        selected.Search.Citations.Single().Excerpt.Should().NotContain("api_key");
        var result = await f.ViewModel.AnswerFolderAsync(selected, () => true, TestContext.Current.CancellationToken);
        result.Outcome.Should().Be(LocalFileAnswerOutcome.Denied);
        result.SourceUseDecision.Should().Be(LocalFileModelUseDecision.Denied);
        result.Claims.Should().BeEmpty();
        model.AdmissionCalls.Should().Be(0);
        model.Context.Should().BeNull();
        inspector.Reads.Should().Be(2);
        f.HostStore.Records.Should().BeEmpty();
    }

    [Fact]
    public async Task FolderAnswerNeedsBoundActionAndCurrentExactSourceBeforeAnyReview()
    {
        var f = new Fixture();
        var reference = new LocalFolderReference(Guid.NewGuid(), Guid.NewGuid());
        (await f.ViewModel.PrepareFolderAnswerAsync(reference, "question", () => true, TestContext.Current.CancellationToken))
            .Outcome.Should().Be(LocalFileAnswerOutcome.Denied);
        using var preview = new LocalFilePreview(new FolderInspector(), f.Audit, TimeProvider.System, NullLogger<LocalFilePreview>.Instance);
        var model = new NativeFileAnswerModel();
        f.ViewModel.BindFilePreview(preview, new FakeFilePicker(), folders: new NativeFolderPicker());
        f.ViewModel.BindFolderAnswer(new(preview, new LocalFileLexicalRetrieval(), new NativeFileAnswerPolicy(), model,
            f.Audit, TimeProvider.System, NullLogger<LocalFolderAnswer>.Instance));
        (await f.ViewModel.PrepareFolderAnswerAsync(reference, "private", () => true, TestContext.Current.CancellationToken))
            .Outcome.Should().Be(LocalFileAnswerOutcome.Denied);
        await f.ViewModel.PreviewFolderAsync();
        await f.ViewModel.ConfirmFilePreviewAsync(f.ViewModel.FolderReview!.ReviewId);
        var source = f.ViewModel.FolderRevision!;
        (await f.ViewModel.PrepareFolderAnswerAsync(reference, "private", () => true, TestContext.Current.CancellationToken))
            .Outcome.Should().Be(LocalFileAnswerOutcome.Denied);
        (await f.ViewModel.PrepareFolderAnswerAsync(source.Reference, "absent", () => true, TestContext.Current.CancellationToken))
            .Outcome.Should().Be(LocalFileAnswerOutcome.NoEvidence);
        model.AdmissionCalls.Should().Be(0);
    }

    [Theory]
    [InlineData("native")]
    [InlineData("owner")]
    [InlineData("call")]
    [InlineData("privacy")]
    [InlineData("clear")]
    [InlineData("system")]
    [InlineData("foreign")]
    [InlineData("task")]
    [InlineData("invocation")]
    [InlineData("stopped")]
    [InlineData("voice")]
    public async Task FolderAnswerRejectsChangedNativePrivateOwnershipCallAndInputAuthority(string boundary)
    {
        var f = new Fixture();
        using var preview = new LocalFilePreview(new FolderInspector(), f.Audit, TimeProvider.System, NullLogger<LocalFilePreview>.Instance);
        var model = new NativeFileAnswerModel();
        f.ViewModel.BindFilePreview(preview, new FakeFilePicker(), folders: new NativeFolderPicker());
        f.ViewModel.BindFolderAnswer(new(preview, new LocalFileLexicalRetrieval(), new NativeFileAnswerPolicy(), model,
            f.Audit, TimeProvider.System, NullLogger<LocalFolderAnswer>.Instance));
        await f.ViewModel.PreviewFolderAsync();
        await f.ViewModel.ConfirmFilePreviewAsync(f.ViewModel.FolderReview!.ReviewId);
        var source = f.ViewModel.FolderRevision!;
        var review = (await f.ViewModel.PrepareFolderAnswerAsync(source.Reference, "private", () => true,
            TestContext.Current.CancellationToken)).Review!;
        var current = true;
        HostActivity? scope = null;
        try
        {
            switch (boundary)
            {
                case "native": current = false; break;
                case "owner": f.ViewModel.BindClipboardOwnershipGate(() => false); break;
                case "call":
                    await f.ViewModel.SetManualCallAsync(true, RequestOrigin.LocalUi, f.ViewModel.CallPolicyRevision, TestContext.Current.CancellationToken);
                    break;
                case "privacy": f.ViewModel.CloseForObservedPrivacyEvent("fixture", hidePresentation: true); break;
                case "clear": f.ViewModel.ClearFilePreview(); break;
                default:
                    var input = review.Target.SourceRequest;
                    var request = boundary switch
                    {
                        "system" => new(input.RequestId, input.SessionId, input.TaskId, RequestOrigin.HostSystem),
                        "voice" => new(input.RequestId, input.SessionId, input.TaskId, RequestOrigin.ActivatedVoice),
                        "invocation" => new(input.RequestId, input.SessionId, input.TaskId, input.Origin, new(Guid.NewGuid())),
                        "task" => new(input.RequestId, input.SessionId, new(Guid.NewGuid()), input.Origin),
                        _ => HostRequest.Create(RequestOrigin.LocalUi),
                    };
                    scope = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
                    if (string.Equals(boundary, "stopped", StringComparison.Ordinal)) { scope.Complete(HostOperationOutcome.Completed); }
                    break;
            }
            (await f.ViewModel.PrepareFolderAnswerAsync(source.Reference, "private", () => current, TestContext.Current.CancellationToken))
                .Outcome.Should().Be(LocalFileAnswerOutcome.Denied);
            (await f.ViewModel.AnswerFolderAsync(review, () => current, TestContext.Current.CancellationToken))
                .Outcome.Should().Be(LocalFileAnswerOutcome.Denied);
        }
        finally { scope?.Dispose(); }
        model.AdmissionCalls.Should().Be(0);
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("call")]
    [InlineData("privacy")]
    [InlineData("native")]
    [InlineData("clear")]
    public async Task LateFolderModelCompletionNeverRendersAfterRevocation(string boundary)
    {
        var f = new Fixture();
        using var preview = new LocalFilePreview(new FolderInspector(), f.Audit, TimeProvider.System, NullLogger<LocalFilePreview>.Instance);
        var current = true;
        var model = new NativeFileAnswerModel
        {
            Kind = "success",
            OnRunAsync = async () =>
            {
                switch (boundary)
                {
                    case "owner": f.ViewModel.BindClipboardOwnershipGate(() => false); break;
                    case "call":
                        await f.ViewModel.SetManualCallAsync(true, RequestOrigin.LocalUi, f.ViewModel.CallPolicyRevision, TestContext.Current.CancellationToken);
                        break;
                    case "privacy": f.ViewModel.CloseForObservedPrivacyEvent("fixture", hidePresentation: true); break;
                    case "native": current = false; break;
                    default: f.ViewModel.ClearFilePreview(); break;
                }
            },
        };
        f.ViewModel.BindFilePreview(preview, new FakeFilePicker(), folders: new NativeFolderPicker());
        f.ViewModel.BindFolderAnswer(new(preview, new LocalFileLexicalRetrieval(), new NativeFileAnswerPolicy(), model,
            f.Audit, TimeProvider.System, NullLogger<LocalFolderAnswer>.Instance));
        await f.ViewModel.PreviewFolderAsync();
        await f.ViewModel.ConfirmFilePreviewAsync(f.ViewModel.FolderReview!.ReviewId);
        var source = f.ViewModel.FolderRevision!;
        var review = (await f.ViewModel.PrepareFolderAnswerAsync(source.Reference, "private", () => current,
            TestContext.Current.CancellationToken)).Review!;
        review = review.SelectEvidence([review.Search.Citations[0]]);
        var result = await f.ViewModel.AnswerFolderAsync(review, () => current, TestContext.Current.CancellationToken);
        result.Outcome.Should().Be(LocalFileAnswerOutcome.Stale);
        result.Claims.Should().BeEmpty();
        preview.IsQuiescent.Should().BeTrue();
    }

    [Theory]
    [InlineData("native", LocalFileAnswerOutcome.Stale)]
    [InlineData("source", LocalFileAnswerOutcome.Stale)]
    [InlineData("cancel", LocalFileAnswerOutcome.Cancelled)]
    [InlineData("invalid", LocalFileAnswerOutcome.InvalidQuestion)]
    public async Task FolderPreparationRechecksAuthorityAndReportsCancellationAfterLexicalWork(
        string boundary, LocalFileAnswerOutcome expected)
    {
        var f = new Fixture();
        using var preview = new LocalFilePreview(new FolderInspector(), f.Audit, TimeProvider.System, NullLogger<LocalFilePreview>.Instance);
        using var cancellation = new CancellationTokenSource();
        var current = true;
        var retrieval = new CallbackFolderRetrieval(() =>
        {
            switch (boundary)
            {
                case "native": current = false; break;
                case "source": preview.Clear(); break;
                case "cancel": cancellation.Cancel(); break;
            }
        });
        var model = new NativeFileAnswerModel();
        f.ViewModel.BindFilePreview(preview, new FakeFilePicker(), folders: new NativeFolderPicker());
        f.ViewModel.BindFolderAnswer(new(preview, retrieval, new NativeFileAnswerPolicy(), model,
            f.Audit, TimeProvider.System, NullLogger<LocalFolderAnswer>.Instance));
        await f.ViewModel.PreviewFolderAsync();
        await f.ViewModel.ConfirmFilePreviewAsync(f.ViewModel.FolderReview!.ReviewId);
        var source = f.ViewModel.FolderRevision!;
        var result = await f.ViewModel.PrepareFolderAnswerAsync(source.Reference,
            string.Equals(boundary, "invalid", StringComparison.Ordinal) ? "!!!" : "private",
            () => current, cancellation.Token);
        result.Outcome.Should().Be(expected);
        result.Review.Should().BeNull();
        model.AdmissionCalls.Should().Be(0);
    }
}

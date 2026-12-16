using System.Reflection;
using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Application.Definitions;
using Kora.Application.Presentation;
using static Kora.Application.Presentation.IPickerOpenerTarget;
using Kora.Application.ViewModels;
using Kora.Core.Auditing;
using Kora.Core.Communication;
using Kora.Core.Context;
using Kora.Core.Commands;
using Kora.Core.Hosting;
using Kora.Core.Voice;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData("attach a file", PickerOpenerCommand.Operation.AttachFile)]
    [InlineData("export this answer", PickerOpenerCommand.Operation.ExportAnswer)]
    [InlineData("register skill folder", PickerOpenerCommand.Operation.RegisterSkillFolder)]
    [InlineData("register knowledge folder", PickerOpenerCommand.Operation.RegisterKnowledgeFolder)]
    public async Task PickerOpenerEndsAtPresentationWithVoiceAuditAndNoRetainedReply(string phrase, PickerOpenerCommand.Operation action)
    {
        var f = await ReplyHostAsync();
        var replies = new RecordingReplies(admit: true);
        f.ViewModel.BindChatReplyRecorder(replies);
        var port = new PickerPort();
        f.ViewModel.BindPickerOpeners(port);
        await f.RaiseActivatedTranscriptAsync("Kora, " + phrase, 1);
        port.Action.Should().Be(action);
        port.Captures.Should().Be(1, f.ViewModel.Transcript);
        port.Calls.Should().Be(1, f.ViewModel.ResponseBody);
        f.TextToSpeech.SpokenText.Should().Be("Open only the exact native picker. No source or path is spoken.");
        f.ViewModel.PickerOpenerStatus.Should().Be(PickerOpenerOutcome.Presented);
        f.ViewModel.Transcript.Should().Contain("Native picker opened");
        var receipts = f.Audit.Events.Where(item => item.ActionId is "picker.open").ToArray();
        receipts.Select(item => item.Outcome).Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded);
        receipts.Should().OnlyContain(item => item.Initiator == SecurityAuditInitiator.VoiceCommand
            && string.Equals(item.TargetId, action.ToString().ToLowerInvariant(), StringComparison.Ordinal));
        replies.Admitted.Should().BeEmpty();
        replies.Retained.Should().BeEmpty();
        await f.ViewModel.DisposeAsync();
    }

    [Fact]
    public async Task PickerOpenerRejectsRetiredEvidenceExportBeforeCaptureForTypedAndVoiceInput()
    {
        var f = await ReplyHostAsync();
        var port = new PickerPort();
        f.ViewModel.BindPickerOpeners(port);
        await f.RunAsync("export evidence page");
        await f.RaiseActivatedTranscriptAsync("Kora, export evidence page", 1);
        port.Captures.Should().Be(0);
        port.Calls.Should().Be(0);
        f.Audit.Events.Should().NotContain(item => string.Equals(item.ActionId, "picker.open", StringComparison.Ordinal));
        f.ViewModel.PickerOpenerStatus.Should().Be(PickerOpenerOutcome.Unavailable);
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("no-target")]
    [InlineData("stale")]
    [InlineData("unprefixed")]
    [InlineData("invalid")]
    [InlineData("output")]
    [InlineData("call")]
    [InlineData("ownership")]
    [InlineData("readback-retired")]
    [InlineData("binding")]
    [InlineData("audit-retired")]
    [InlineData("present-stale")]
    [InlineData("capture-error")]
    [InlineData("open-error")]
    public async Task PickerOpenerRefusesWithoutFallbackOrSuccessfulEffectReceipt(string boundary)
    {
        var f = await ReplyHostAsync();
        var replies = new RecordingReplies(admit: true);
        f.ViewModel.BindChatReplyRecorder(replies);
        var port = new PickerPort
        {
            Current = boundary is not "stale",
            Missing = boundary is "no-target",
            CaptureError = boundary is "capture-error",
            OpenError = boundary is "open-error",
            Outcome = boundary is "present-stale" ? PickerOpenerOutcome.Stale : PickerOpenerOutcome.Presented,
        };
        if (boundary is not "missing") { f.ViewModel.BindPickerOpeners(port); }
        if (boundary is "output") { f.ViewModel.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
        if (boundary is "call") { f.CallState.SetState(CallState.Active); }
        if (boundary is "ownership") { f.ViewModel.BindVoiceOwnershipGate(static () => false); }
        f.TextToSpeech.BeforeSpeak = () =>
        {
            if (boundary is "readback-retired") { port.Current = false; }
            if (boundary is "binding") { f.ViewModel.BindPickerOpeners(null); }
        };
        f.Audit.BeforeWrite = item =>
        {
            if (boundary is "audit-retired" && item.ActionId is "picker.open"
                && item.Outcome == SecurityAuditOutcome.Requested) { port.Current = false; }
        };
        var phrase = boundary is "invalid" ? @"attach a file C:\private\source" : "attach a file";
        await f.RaiseActivatedTranscriptAsync(boundary is "unprefixed" ? phrase : "Kora, " + phrase, 1);
        port.Calls.Should().Be(boundary is "open-error" or "present-stale" ? 1 : 0);
        f.Audit.Events.Should().NotContain(item => string.Equals(item.ActionId, "picker.open", StringComparison.Ordinal)
            && item.Outcome == SecurityAuditOutcome.Succeeded);
        replies.Admitted.Should().BeEmpty();
        replies.Retained.Should().BeEmpty();
        f.Session.LockCalls.Should().Be(0);
        await f.ViewModel.DisposeAsync();
    }

    [Fact]
    public async Task TypedPickerOpenerRetainsTypedOriginWithoutSpokenReadback()
    {
        var f = await ReplyHostAsync();
        var port = new PickerPort();
        f.ViewModel.BindPickerOpeners(port);
        await f.RunAsync("register skill folder");
        port.Captures.Should().Be(1, f.ViewModel.Transcript);
        port.Calls.Should().Be(1, f.ViewModel.ResponseBody);
        f.TextToSpeech.SpokenText.Should().BeNullOrEmpty();
        f.Audit.Events.Where(item => item.ActionId is "picker.open")
            .Should().OnlyContain(item => item.Initiator == SecurityAuditInitiator.TypedCommand);
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DeferredReadbackWaitsForCompletionAndTerminalAuditFailureWithholdsSelection(bool failAudit)
    {
        var f = await ReplyHostAsync();
        var port = new PickerPort();
        f.ViewModel.BindPickerOpeners(port);
        f.TextToSpeech.SpeakGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        f.TextToSpeech.SpeakStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        f.TextToSpeech.HoldSpeechCompletionOnStop = true;
        var opening = f.RaiseActivatedTranscriptAsync("Kora, attach a file", 1);
        await f.TextToSpeech.SpeakStarted.Task;
        port.Captures.Should().Be(1);
        port.Calls.Should().Be(0, "the original spoken readback must complete first");
        f.Audit.BeforeWrite = item =>
        {
            if (failAudit && item.ActionId is "picker.open" && item.Outcome == SecurityAuditOutcome.Succeeded)
            { throw new IOException("terminal audit unavailable"); }
        };
        f.TextToSpeech.SpeakGate.SetResult();
        if (failAudit)
        {
            await ((Func<Task>)(async () => await opening)).Should().ThrowAsync<IOException>();
            f.ViewModel.PickerOpenerStatus.Should().Be(PickerOpenerOutcome.Failed);
            f.ViewModel.Transcript.Should().NotContain("Native picker opened");
        }
        else { await opening; }
        port.Calls.Should().Be(1);
        (await port.Completion!).Should().Be(!failAudit);
        f.Audit.Events.Count(item => item.ActionId is "picker.open" && item.Outcome == SecurityAuditOutcome.Succeeded)
            .Should().Be(failAudit ? 0 : 1);
        if (failAudit)
        { await ((Func<Task>)(async () => await f.ViewModel.DisposeAsync())).Should().ThrowAsync<IOException>(); }
        else { await f.ViewModel.DisposeAsync(); }
    }

    [Fact]
    public async Task PickerOpenerRefusesATargetRetiredAfterItsCapture()
    {
        var f = await ReplyHostAsync();
        var checkedOnce = false;
        var port = new PickerPort
        {
            CurrentCheck = () =>
            {
                if (checkedOnce) { return false; }
                checkedOnce = true;
                return true;
            },
        };
        f.ViewModel.BindPickerOpeners(port);
        await f.RunAsync("attach a file");
        port.Captures.Should().Be(1);
        port.Calls.Should().Be(0);
        f.ViewModel.PickerOpenerStatus.Should().Be(PickerOpenerOutcome.Stale);
        f.Audit.Events.Should().NotContain(item => item.ActionId == "picker.open");
        await f.ViewModel.DisposeAsync();
    }

    [Fact]
    public async Task PickerOpenerUnexpectedCaptureFaultIsPropagatedWithoutPresentationOrReplay()
    {
        var f = await ReplyHostAsync();
        var port = new PickerPort { UnexpectedCaptureError = true };
        f.ViewModel.BindPickerOpeners(port);
        await ((Func<Task>)(async () => await f.RaiseActivatedTranscriptAsync("Kora, attach a file", 1)))
            .Should().ThrowAsync<NotSupportedException>();
        port.Captures.Should().Be(1);
        port.Calls.Should().Be(0);
        f.ViewModel.PickerOpenerStatus.Should().Be(PickerOpenerOutcome.Unavailable);
        f.ViewModel.Transcript.Should().NotContain("Native picker opened");
        f.Audit.Events.Should().NotContain(item => item.ActionId == "picker.open");
        await f.ViewModel.DisposeAsync();
    }

    [Fact]
    public void PickerOpenersAreDisjointFromFixedPhrasesAndBothDynamicParserDirections()
    {
        var phrases = typeof(PickerOpenerCommand).Assembly.GetTypes().Concat(typeof(MainViewModel).Assembly.GetTypes())
            .Where(type => type != typeof(PickerOpenerCommand))
            .Select(type => type.GetProperty("FixedPhrases", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
            .Where(property => property is not null && typeof(IEnumerable<string>).IsAssignableFrom(property.PropertyType))
            .SelectMany(property => (IEnumerable<string>)property!.GetValue(null)!)
            .Concat(AttachmentCataloguePreparationCommand.DiscoveryPhrases);
        foreach (var phrase in phrases)
        {
            PickerOpenerCommand.Parse(phrase).Should().BeNull(phrase);
            foreach (var opener in PickerOpenerCommand.FixedPhrases)
            {
                opener.StartsWith(phrase + " ", StringComparison.OrdinalIgnoreCase).Should().BeFalse(phrase);
                phrase.StartsWith(opener + " ", StringComparison.OrdinalIgnoreCase).Should().BeFalse(phrase);
            }
        }
        foreach (var opener in PickerOpenerCommand.FixedPhrases)
        {
            ModelChangeCommand.Parse(opener, "Kora").Should().BeNull();
            ModelSelectionCommand.Parse(opener, "Kora").Should().BeNull();
            ModelPinCommand.Parse(opener, "Kora").Should().BeNull();
            FileAccessSpokenReply.Parse(opener, "Kora").Should().BeNull();
            LiteralFindVoiceCommand.Parse(opener, "Kora").Should().BeNull();
            SpeechInputCommand.Parse(opener, "Kora").Should().BeNull();
            CustomizationCommand.Parse(opener, "Kora").Should().BeNull();
            AttachmentCataloguePreparationCommand.Parse(opener, "Kora").Should().BeNull();
            PreapprovedUriCommand.Parse(opener, "Kora").Should().BeNull();
            Kora.Application.Skills.OwnedSkillAuthoringCommand.Parse(opener, "Kora").Should().BeNull();
            foreach (var prefix in new[] { "use", "make", "switch this chat to", "pin", "unpin", "allow",
                "never allow", "deny", "choose another folder", "find text", "settings.speech-audio.input.components", "add a", "add an", "create",
                "add preapproved address", "remove preapproved address", "create a skill that", "owned skill request:",
                "owned skill create", "owned skill input purpose:", "owned skill workflow" })
            { PickerOpenerCommand.Parse(prefix + " " + opener).Should().BeNull(); }
        }
    }

    private sealed class PickerPort : IPickerOpenerTarget
    {
        public bool Current { get; set; } = true;
        public bool Missing { get; init; }
        public bool CaptureError { get; init; }
        public bool UnexpectedCaptureError { get; init; }
        public Func<bool>? CurrentCheck { get; init; }
        public bool OpenError { get; init; }
        public PickerOpenerOutcome Outcome { get; init; } = PickerOpenerOutcome.Presented;
        public PickerOpenerCommand.Operation Action { get; private set; }
        public int Calls { get; private set; }
        public int Captures { get; private set; }
        public Task<bool>? Completion { get; private set; }
        public Task<PickerOpenerTarget?> CaptureAsync(PickerOpenerCommand.Operation operation)
        {
            Captures++;
            Action = operation;
            if (CaptureError) { throw new InvalidOperationException("native unavailable"); }
            if (UnexpectedCaptureError) { throw new NotSupportedException("synthetic unexpected capture failure"); }
            return Task.FromResult<PickerOpenerTarget?>(Missing ? null : new(
                "Open only the exact native picker. No source or path is spoken.", () => Current && (CurrentCheck?.Invoke() ?? true),
                (_, _, _, _) => Task.CompletedTask));
        }
        public Task<PickerOpenerOutcome> PresentAsync(PickerOpenerTarget target, Func<bool> admitted, Task<bool> openerCompleted)
        {
            Completion = openerCompleted;
            openerCompleted.IsCompleted.Should().BeFalse("the picker receipt must finish before native selection admission");
            admitted().Should().BeTrue();
            Calls++;
            if (OpenError) { throw new IOException("native unavailable"); }
            return Task.FromResult(Outcome);
        }
    }
}

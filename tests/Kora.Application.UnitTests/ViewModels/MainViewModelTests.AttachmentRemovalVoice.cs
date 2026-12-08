using AwesomeAssertions;
using Kora.Application.Hosting;
using Kora.Application.ViewModels;
using Kora.Core.Diagnostics;
using Kora.Core.Context;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData("confirm")]
    [InlineData("selection-after-review")]
    [InlineData("selection-during-name")]
    [InlineData("selection-after-name")]
    [InlineData("selection-during-capture")]
    [InlineData("wrong-target")]
    [InlineData("missing")]
    [InlineData("no-attachment")]
    public async Task SelectedAttachmentRemovalKeepsOriginalTargetReadbackAndSeparateConfirmation(string boundary)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var target = SelectedDispositionRow();
        var current = true;
        model.BindEvidenceVoiceSelection(() => boundary is "missing" ? null : new(target, () => current));
        var request = new HostRequest(new(Guid.NewGuid()), target.Authority.SessionId, new(Guid.NewGuid()), RequestOrigin.LocalUi);
        var revision = new LocalFileRevision(new(Guid.NewGuid(), Guid.NewGuid(), request,
            new(@"C:\Private\unspoken.txt", "fake", 1, DateTimeOffset.UnixEpoch)), [(byte)'a'], DateTimeOffset.UnixEpoch);
        var summary = new SessionAttachmentSummary(Guid.NewGuid(), new(Guid.NewGuid()), request.SessionId,
            target.Authority.Generation, new(1), new(1), AttachmentSessionState.Active, revision.Reference,
            1, "text/plain", DateTimeOffset.UnixEpoch, AttachmentCopyStatus.Confirmed);
        var removal = new SessionFileRemoval(Guid.NewGuid(), request.SessionId, summary.SessionGeneration,
            summary.StorageRevision, revision.Reference, "inventory");
        var exact = new SessionFileAttachmentService.SessionAttachmentRemovalReview(
            boundary is "wrong-target" ? target with { Metadata = null } : target, summary, removal);
        var captures = 0;
        var removes = 0;
        model.BindAttachmentRemovalVoiceTarget((session, admitted, _) =>
        {
            captures++;
            admitted().Should().BeTrue();
            session.Should().Be(target.Authority.SessionId);
            f.TextToSpeech.SpokenText.Should().Be("Selected conversation: Project conversation.");
            if (boundary is "no-attachment") { throw new InvalidOperationException("No single retained attachment."); }
            if (boundary is "selection-during-capture") { current = false; }
            return Task.FromResult(new MainViewModel.AttachmentRemovalVoiceReview(exact, static () => true, (confirm, _) =>
            {
                confirm().Should().BeTrue();
                HostActivity.RequireCurrent().Request.Origin.Should().Be(RequestOrigin.ActivatedVoice);
                removes++;
                return Task.CompletedTask;
            }));
        });
        if (boundary is "selection-during-name") { f.TextToSpeech.BeforeSpeak = () => current = false; }
        if (boundary is "selection-after-name")
        {
            model.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName is nameof(model.IsSpeaking) && !model.IsSpeaking) { current = false; }
            };
        }
        await f.RaiseActivatedTranscriptAsync("Kora, attachment removal review selected", 1);
        removes.Should().Be(0);
        if (boundary is "selection-after-review") { current = false; }
        if (boundary is "confirm" or "selection-after-review")
        {
            f.TextToSpeech.SpokenText.Should().Contain("No undo").And.NotContain("unspoken.txt");
        }
        await f.RaiseActivatedTranscriptAsync("Kora, attachment removal confirm " + request.SessionId.Value.ToString("D"), 2);
        removes.Should().Be(boundary is "confirm" ? 1 : 0, model.Transcript);
        captures.Should().Be(boundary is "missing" or "selection-during-name" or "selection-after-name" ? 0 : 1);
    }
}

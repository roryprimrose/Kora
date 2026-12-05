using AwesomeAssertions;
using Kora.Application.UnitTests.Interaction;
using Kora.Core.Commands;
using Kora.Core.Context;
using Kora.Core.Hosting;
using Kora.Application.Configuration;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GrantVoiceReadsOneExactInspectedRecordThenSeparatelyConfirmsOrCancels(bool cancel)
    {
        var f = await ReplyHostAsync();
        await using var grants = new ExactGrantsViewModelTests.Fixture();
        try
        {
            await grants.InspectAsync();
            f.ViewModel.BindGrantVoiceTarget(() => grants.State);
            await f.RaiseActivatedTranscriptAsync("Kora, grant revocation review", 1);
            f.TextToSpeech.SpokenText.Should().Contain(grants.Preview.Grant.Id.Value.ToString("D"))
                .And.Contain("bounded.read").And.Contain("Perpetual").And.Contain("no automatic expiry")
                .And.Contain("Original session");
            grants.Store.Revokes.Should().Be(0);
            await f.RaiseActivatedTranscriptAsync("Kora, grant revocation " + (cancel ? "cancel" : "confirm"), 1);
            grants.Store.Revokes.Should().Be(cancel ? 0 : 1, f.ViewModel.Transcript);
            if (!cancel) { grants.Store.RevokeRequest!.Origin.Should().Be(RequestOrigin.ActivatedVoice); }
            await f.RaiseActivatedTranscriptAsync("Kora, grant revocation confirm", 1);
            grants.Store.Revokes.Should().Be(cancel ? 0 : 1);
            f.ViewModel.Transcript.Should().Contain("refused");
        }
        finally { await f.ViewModel.DisposeAsync(); }
    }

    [Theory]
    [InlineData("no-preview")]
    [InlineData("selection")]
    [InlineData("batch")]
    [InlineData("binding")]
    [InlineData("call")]
    [InlineData("typed")]
    [InlineData("unprefixed")]
    [InlineData("playback")]
    [InlineData("storage")]
    [InlineData("no-target")]
    [InlineData("closed-target")]
    [InlineData("after-playback")]
    public async Task GrantVoiceNeverRevokesWithoutCurrentCompletedSingleReadback(string boundary)
    {
        var f = await ReplyHostAsync();
        await using var grants = new ExactGrantsViewModelTests.Fixture();
        try
        {
            await grants.InspectAsync();
            f.ViewModel.BindGrantVoiceTarget(() => grants.State);
            if (boundary is "no-target") { f.ViewModel.BindGrantVoiceTarget(null); }
            if (boundary is "closed-target") { f.ViewModel.BindGrantVoiceTarget(() => null); }
            if (boundary is "after-playback")
            {
                f.ViewModel.PropertyChanged += (_, args) =>
                {
                    if (string.Equals(args.PropertyName, nameof(f.ViewModel.IsSpeaking), StringComparison.Ordinal) && !f.ViewModel.IsSpeaking)
                    { grants.State.Selected = null; }
                };
            }
            if (boundary is "no-preview") { grants.State.Selected = null; }
            if (boundary is "batch") { grants.State.SetBatchSelection([grants.Preview]); }
            if (boundary is "playback") { f.TextToSpeech.SpeakException = new InvalidOperationException("Synthetic playback failure"); }
            if (boundary is "typed") { await f.RunAsync("grant revocation review"); }
            else { await f.RaiseActivatedTranscriptAsync((boundary is "unprefixed" ? "" : "Kora, ") + "grant revocation review", 1); }
            if (boundary is "selection") { grants.State.Selected = null; }
            if (boundary is "binding") { f.ViewModel.BindGrantVoiceTarget(null); }
            if (boundary is "call")
            { await f.ViewModel.SetManualCallAsync(true, RequestOrigin.LocalUi, f.ViewModel.CallPolicyRevision, TestContext.Current.CancellationToken); }
            if (boundary is "storage") { grants.Store.RevokeFailure = new IOException("Synthetic storage failure"); }
            await f.RaiseActivatedTranscriptAsync("Kora, grant revocation confirm", 1);
            grants.Store.Revokes.Should().Be(0);
        }
        finally { await f.ViewModel.DisposeAsync(); }
    }

    [Fact]
    public void NewVoiceFamiliesAreDisjointFromAllExistingFixedPhrasesAndModelPrefixesBothWays()
    {
        var fresh = GrantVoiceCommand.FixedPhrases.Concat(ClipboardQuestionVoiceCommand.FixedPhrases).ToArray();
        var types = typeof(GrantVoiceCommand).Assembly.GetTypes()
            .Concat(typeof(Kora.Application.ViewModels.MainViewModel).Assembly.GetTypes());
        foreach (var type in types.Where(type => type != typeof(GrantVoiceCommand) && type != typeof(ClipboardQuestionVoiceCommand)))
        {
            var property = type.GetProperty("FixedPhrases", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            if (property?.GetValue(null) is not IEnumerable<string> phrases) { continue; }
            foreach (var phrase in phrases)
            {
                GrantVoiceCommand.Parse(phrase, "Kora").Should().BeNull(type.FullName + ": " + phrase);
                ClipboardQuestionVoiceCommand.Parse(phrase, "Kora").Should().BeNull(type.FullName + ": " + phrase);
                foreach (var added in fresh)
                {
                    added.StartsWith(phrase, StringComparison.OrdinalIgnoreCase).Should().BeFalse(type.FullName + ": " + phrase);
                    phrase.StartsWith(added, StringComparison.OrdinalIgnoreCase).Should().BeFalse(type.FullName + ": " + phrase);
                }
            }
        }
        foreach (var phrase in fresh)
        {
            ModelSelectionCommand.Parse(phrase, "Kora").Should().BeNull();
            ModelChangeCommand.Parse(phrase, "Kora").Should().BeNull();
        }
    }
}

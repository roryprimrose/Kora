using AwesomeAssertions;

using Kora.Core.Conversation;

namespace Kora.Core.UnitTests.Conversation;

public sealed class PromptSubmissionTests
{
    [Theory]
    [InlineData("stop and explain the new exception", PromptSubmissionMode.StopAndSend, "explain the new exception")]
    [InlineData("Stop this and explain the new exception instead", PromptSubmissionMode.StopAndSend, "explain the new exception instead")]
    [InlineData("  stop, and: summarise it", PromptSubmissionMode.StopAndSend, "summarise it")]
    [InlineData("stop it and\r\nlist files", PromptSubmissionMode.StopAndSend, "list files")]
    [InlineData("Instead, show the log", PromptSubmissionMode.StopAndSend, "show the log")]
    [InlineData("queue this check the build", PromptSubmissionMode.Queue, "check the build")]
    [InlineData("Queue: check the build", PromptSubmissionMode.Queue, "check the build")]
    [InlineData("after this, update the docs", PromptSubmissionMode.Queue, "update the docs")]
    [InlineData("When you're done: update the docs", PromptSubmissionMode.Queue, "update the docs")]
    [InlineData("when you’re finished, update the docs", PromptSubmissionMode.Queue, "update the docs")]
    [InlineData("when you are done, update the docs", PromptSubmissionMode.Queue, "update the docs")]
    public void LeadingSpokenChoiceIsRemovedAndOnlyThatPhraseIsConsumed(string utterance, PromptSubmissionMode mode, string body)
    {
        SpokenSubmissionDirective.Parse(utterance).Should().Be(new SpokenSubmission(mode, body));
    }

    [Theory]
    [InlineData("stop")]
    [InlineData("stop and")]
    [InlineData("stopping and starting services")]
    [InlineData("stop andrew from editing")]
    [InlineData("instead of tabs use spaces")]
    [InlineData("queue theory basics")]
    [InlineData("queue thistle")]
    [InlineData("after this meeting remind me")]
    [InlineData("when you're done with tests run lint")]
    [InlineData("please stop and think")]
    public void OrdinaryTextKeepsEveryCharacterAndNoSpokenChoice(string utterance)
    {
        SpokenSubmissionDirective.Parse(utterance).Should().Be(new SpokenSubmission(null, utterance));
    }

    [Fact]
    public void VoiceResolutionPrefersTheSpokenChoiceOverTheVoiceDefault()
    {
        var defaults = new PromptSubmissionDefaults(PromptSubmissionMode.Queue, PromptSubmissionMode.StopAndSend);
        defaults.ResolveVoice("explain this").Should().Be(new SpokenSubmission(PromptSubmissionMode.StopAndSend, "explain this"));
        defaults.ResolveVoice("queue this explain that").Should().Be(new SpokenSubmission(PromptSubmissionMode.Queue, "explain that"));
        FluentActions.Invoking(() => SpokenSubmissionDirective.Parse(null!)).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void SavedDefaultsRoundTripAndDescribeEachMode()
    {
        PromptSubmissionDefaults.Default.Should().Be(new PromptSubmissionDefaults(PromptSubmissionMode.Queue, PromptSubmissionMode.Queue));
        PromptSubmissionDefaults.Parse(null).Should().BeNull();
        var defaults = new PromptSubmissionDefaults(PromptSubmissionMode.StopAndSend, PromptSubmissionMode.Queue);
        defaults.Format().Should().Be("Send=StopAndSend;Voice=Queue;EnterSubmits=True");
        PromptSubmissionDefaults.Parse(defaults.Format()).Should().Be(defaults);
        PromptSubmissionDefaults.Describe(PromptSubmissionMode.Queue).Should().Be("Queue after the running answer");
        PromptSubmissionDefaults.Describe(PromptSubmissionMode.StopAndSend).Should().Be("Stop the running answer and send");
        FluentActions.Invoking(() => PromptSubmissionDefaults.Describe((PromptSubmissionMode)9)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => new PromptSubmissionDefaults((PromptSubmissionMode)9, PromptSubmissionMode.Queue).Format())
            .Should().Throw<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EnterPreferenceRoundTripsWithoutChangingSendOrVoice(bool enterSubmits)
    {
        var defaults = new PromptSubmissionDefaults(PromptSubmissionMode.StopAndSend, PromptSubmissionMode.Queue)
        { EnterSubmits = enterSubmits };

        PromptSubmissionDefaults.Parse(defaults.Format()).Should().Be(defaults);
        PromptSubmissionDefaults.Parse("Send=StopAndSend;Voice=Queue").Should().Be(defaults with { EnterSubmits = true },
            "older saved defaults adopt Enter to send without rewriting their other choices");
    }

    [Theory]
    [InlineData("")]
    [InlineData("Send=Queue")]
    [InlineData("Send=Queue;Voice=Queue;Extra=1")]
    [InlineData("Voice=Queue;Send=Queue")]
    [InlineData("Send=Queue;Mode=Queue")]
    [InlineData("Send=queue;Voice=Queue")]
    [InlineData("Send=Queue;Voice=Steer")]
    [InlineData("Send=Queue; Voice=Queue")]
    [InlineData("Send=Queue;Voice=Queue;EnterSubmits=invalid")]
    [InlineData("Send=Queue;Voice=Queue;EnterSubmits=true")]
    [InlineData("Send=Queue;Voice=Queue;EnterSubmits=")]
    [InlineData("Send=Queue;Voice=Queue;EnterSubmits=True;Extra=1")]
    public void MalformedSavedDefaultsAreRejectedNotReinterpreted(string saved)
    {
        FluentActions.Invoking(() => PromptSubmissionDefaults.Parse(saved)).Should().Throw<InvalidDataException>();
    }
}

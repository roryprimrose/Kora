using AwesomeAssertions;

using Kora.Core.Conversation.SessionRouting;

namespace Kora.Core.UnitTests.Conversation;

public sealed class VoiceRoutingPreferencesTests
{
    [Theory]
    [InlineData(OneOffDestination.NewChat, "new")]
    [InlineData(OneOffDestination.QuickQuestions, "quick-questions")]
    [InlineData(OneOffDestination.LastChat, "last")]
    public void CanonicalTextRoundTripsEveryDestination(OneOffDestination oneOff, string text)
    {
        var value = new VoiceRoutingPreferences(1, VoiceRoutingPreferences.MaximumMinutes, oneOff);
        var format = value.Format();
        format.Should().Be("continue-minutes=1\nnew-after-minutes=10080\none-off=" + text);
        VoiceRoutingPreferences.Parse(format).Should().Be(value);
        value.Continuation.Should().Be(TimeSpan.FromMinutes(1));
        value.FreshStart.Should().Be(TimeSpan.FromDays(7));
    }

    [Fact]
    public void DefaultsAreThirtyMinutesOneHourAndNewChat()
    {
        VoiceRoutingPreferences.Default.Should().Be(new VoiceRoutingPreferences(30, 60, OneOffDestination.NewChat));
        VoiceRoutingPreferences.QuickQuestionsName.Value.Should().Be("Quick questions");
        new VoiceRoutingPreferences(45, 45, OneOffDestination.NewChat).FreshStartMinutes.Should().Be(45);
    }

    [Theory]
    [InlineData(0, 60, OneOffDestination.NewChat)]
    [InlineData(10081, 10081, OneOffDestination.NewChat)]
    [InlineData(30, 0, OneOffDestination.NewChat)]
    [InlineData(30, 10081, OneOffDestination.NewChat)]
    [InlineData(61, 60, OneOffDestination.NewChat)]
    [InlineData(30, 60, (OneOffDestination)3)]
    public void InvalidValuesAreRejectedNotClamped(int continuation, int freshStart, OneOffDestination oneOff) =>
        FluentActions.Invoking(() => new VoiceRoutingPreferences(continuation, freshStart, oneOff))
            .Should().Throw<ArgumentOutOfRangeException>();

    [Theory]
    [InlineData("")]
    [InlineData("continue-minutes=30\nnew-after-minutes=60")]
    [InlineData("continue-minutes=30\nnew-after-minutes=60\none-off=new\n")]
    [InlineData("continue=30\nnew-after-minutes=60\none-off=new")]
    [InlineData("continue-minutes=30\nnew-after=60\none-off=new")]
    [InlineData("continue-minutes=30\nnew-after-minutes=60\noneoff=new")]
    [InlineData("continue-minutes=30\nnew-after-minutes=60\none-off=New")]
    [InlineData("continue-minutes=030\nnew-after-minutes=60\none-off=new")]
    [InlineData("continue-minutes=+30\nnew-after-minutes=60\none-off=new")]
    [InlineData("continue-minutes=30\nnew-after-minutes=x\none-off=new")]
    [InlineData("continue-minutes=90\nnew-after-minutes=60\none-off=new")]
    [InlineData("continue-minutes=30\r\nnew-after-minutes=60\r\none-off=new")]
    public void MalformedSavedTextIsInvalidData(string text) =>
        FluentActions.Invoking(() => VoiceRoutingPreferences.Parse(text)).Should().Throw<InvalidDataException>();
}

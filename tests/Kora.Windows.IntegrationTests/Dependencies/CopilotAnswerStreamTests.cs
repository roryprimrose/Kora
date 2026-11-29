using AwesomeAssertions;
using Microsoft.Copilot;
using Kora.Windows.Dependencies;

namespace Kora.Windows.IntegrationTests.Dependencies;

public sealed class CopilotAnswerStreamTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Coalesced_deltas_preserve_complete_unicode_and_ignore_replayed_events()
    {
        var stream = new CopilotAnswerStream();
        var first = Delta("answer ");
        stream.Observe(first);
        stream.Observe(first);
        stream.Observe(Delta("\uD83D"));
        stream.Observe(Delta("\uDE00"));
        stream.Complete();
        var answers = new List<string>();
        await stream.PublishAsync((_, answer, _) =>
        {
            answers.Add(answer);
            return ValueTask.CompletedTask;
        }, Token);
        answers.Should().Equal("answer \uD83D\uDE00");
        stream.RequireFinal("answer \uD83D\uDE00");
        var different = () => stream.RequireFinal("other");
        different.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public async Task A_new_assistant_message_starts_a_reset_segment_and_the_final_must_match_it()
    {
        var stream = new CopilotAnswerStream();
        stream.Observe(Delta("before tool"));
        var next = Delta("after");
        next.Data.MessageId = "message-2";
        stream.Observe(next);
        stream.Complete();
        var answers = new List<(int, string)>();
        await stream.PublishAsync((segment, answer, _) =>
        {
            answers.Add((segment, answer));
            return ValueTask.CompletedTask;
        }, Token);
        answers.Should().Equal((1, "after"));
        stream.RequireFinal("after");
        var earlier = () => stream.RequireFinal("before toolafter");
        earlier.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public async Task Answer_messages_beyond_the_round_bound_fail_publication()
    {
        var stream = new CopilotAnswerStream();
        for (var index = 0; index <= Kora.Core.Dependencies.ModelToolProtocol.MaximumRounds + 1; index++)
        {
            var delta = Delta("segment");
            delta.Data.MessageId = "message-" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
            stream.Observe(delta);
        }
        stream.Complete();
        await Assert.ThrowsAsync<InvalidDataException>(() => stream.PublishAsync((_, _, _) => ValueTask.CompletedTask, Token));
    }

    [Theory]
    [InlineData("missing-message")]
    [InlineData("subagent")]
    [InlineData("tool")]
    [InlineData("unicode")]
    [InlineData("control")]
    [InlineData("bytes")]
    public async Task Invalid_delta_fails_publication_instead_of_flattening_or_truncating(string fault)
    {
        var stream = new CopilotAnswerStream();
        stream.Observe(Delta("prefix"));
        var delta = Delta(fault switch
        {
            "unicode" => "\uDE00",
            "control" => "\0",
            "bytes" => new string('\u20AC', 1400),
            _ => "next",
        });
        if (fault is "missing-message") { delta.Data.MessageId = " "; }
        if (fault is "subagent") { delta.AgentId = "subagent"; }
        if (fault is "tool") { delta.AgentId = "tool-origin-agent"; }
        stream.Observe(delta);
        stream.Complete();
        await Assert.ThrowsAsync<InvalidDataException>(() => stream.PublishAsync(
            (_, _, _) => ValueTask.CompletedTask, Token));
    }

    [Fact]
    public async Task Cancellation_does_not_drain_pending_content_into_a_retired_presentation()
    {
        var stream = new CopilotAnswerStream();
        stream.Observe(Delta("unpublished"));
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => stream.PublishAsync(
            (_, _, _) => throw new InvalidOperationException("No cancelled content may publish"), cancellation.Token));
        stream.Complete();
    }

    private static AssistantMessageDeltaEvent Delta(string text) => new()
    {
        Id = Guid.NewGuid(),
        Data = new() { MessageId = "message-1", DeltaContent = text },
    };
}

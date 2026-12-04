using System.Reflection;

using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Application.Hosting;
using Kora.Application.ViewModels;
using Kora.Core.Auditing;
using Kora.Core.Commands;
using Kora.Core.Communication;
using Kora.Core.Hosting;
using Kora.Core.Voice;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    private static readonly string[] ExactSessionConfirmationSamples =
    [
        "confirm session disposition 12345678-1234-1234-abcd-123456789012 7 3",
        "confirm session stop-and-delete 12345678-1234-1234-abcd-123456789012 7 3",
    ];
    private static readonly string[] ModelTemplateAndPrefixSamples =
    [
        "what claude models are available", "which models can i use with copilot",
        "use Sonnet 5.5 for this chat", "make Sonnet my default for Claude",
        "switch this chat to Claude", "use high effort for this chat",
        "use Sonnet with high effort", "use the 1M context for this chat",
    ];
    [Theory]
    [InlineData("mark answer reviewed", false, true)]
    [InlineData("unmark answer reviewed", true, true)]
    [InlineData("confirm session disposition 12345678-1234-1234-abcd-123456789012 7 3", true, true)]
    [InlineData("confirm session stop-and-delete 12345678-1234-1234-abcd-123456789012 7 3", false, true)]
    [InlineData("mark answer reviewed", true, false)]
    [InlineData("confirm session disposition 12345678-1234-1234-abcd-123456789012 7 3", false, false)]
    public async Task SessionsDecisionReadsBackBeforeSameChannelExecution(string input, bool voice, bool confirmed)
    {
        var f = await ReplyHostAsync();
        var executions = 0;
        var presenter = new DispositionPresenter
        {
            Decision = new("Conversation Alpha. Retained answer sequence 4. Exact inventory.",
                () => true, (origin, admitted, _) =>
                {
                    admitted().Should().BeTrue();
                    origin.Should().Be(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
                    if (voice)
                    {
                        f.TextToSpeech.SpokenText.Should().Contain("Conversation Alpha");
                        f.TextToSpeech.IsSpeaking.Should().BeFalse();
                    }
                    executions++;
                    return Task.FromResult(confirmed);
                }),
        };
        f.ViewModel.BindSessionDispositionReview(presenter);
        if (voice) { await f.RaiseActivatedTranscriptAsync("Kora, " + input, 1); }
        else { await f.RunAsync(input); }
        executions.Should().Be(1);
        f.ViewModel.ResponseTitle.Should().Contain(confirmed ? input.StartsWith("confirm", StringComparison.Ordinal) ? "confirmed" : "updated" : "unconfirmed");
        if (!voice) { f.TextToSpeech.SpokenText.Should().BeNull(); }
        f.HostStore.Records.Should().BeEmpty();
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData("mark answer reviewed")]
    [InlineData("confirm session disposition 12345678-1234-1234-abcd-123456789012 7 3")]
    public async Task SessionsDecisionRefusesForbiddenSpeechOrStaleTargetAfterReadback(string input)
    {
        foreach (var boundary in new[] { "output", "call", "owner", "activation", "target", "binding", "none", "stale", "late" })
        {
            var f = await ReplyHostAsync();
            var current = boundary is not "stale";
            var executed = false;
            f.ViewModel.BindSessionDispositionReview(new DispositionPresenter
            {
                Decision = boundary is "none" ? null : new("Exact private choice.", () => current, (_, _, _) =>
                {
                    executed = true;
                    return Task.FromResult(true);
                }),
            });
            if (boundary is "output") { f.ViewModel.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
            if (boundary is "call") { f.CallState.SetState(CallState.Active); }
            if (boundary is "owner") { f.ViewModel.BindVoiceOwnershipGate(static () => false); }
            f.TextToSpeech.BeforeSpeak = () =>
            {
                if (boundary is "target") { current = false; }
                if (boundary is "binding") { f.ViewModel.BindSessionDispositionReview(null); }
            };
            f.ViewModel.PropertyChanged += (_, args) =>
            {
                if (boundary is "late" && args.PropertyName is nameof(MainViewModel.IsSpeaking) && !f.ViewModel.IsSpeaking)
                { current = false; }
            };
            await f.RaiseActivatedTranscriptAsync((boundary is "activation" ? "" : "Kora, ") + input, 1);
            executed.Should().BeFalse(boundary);
            f.HostStore.Records.Should().BeEmpty();
            await f.ViewModel.DisposeAsync();
        }
    }

    [Theory]
    [InlineData("mark answer reviewed extra")]
    [InlineData("mark answer reviewed")]
    public async Task MissingAnswerReviewOrMalformedChoiceNeverFallsThrough(string input)
    {
        var f = await Fixture.CreateInitializedAsync();
        await f.RunAsync(input);
        f.ViewModel.ResponseTitle.Should().Be("Answer review refused.");
        f.HostStore.Records.Should().BeEmpty();
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData("io")]
    [InlineData("unexpected")]
    public async Task AnswerReviewFailureIsNotReportedAsSuccess(string failure)
    {
        var f = await Fixture.CreateInitializedAsync();
        f.ViewModel.BindSessionDispositionReview(new DispositionPresenter
        {
            Decision = new("Exact answer.", () => true, (_, _, _) => throw failure switch
            {
                "io" => new IOException("private source unavailable"),
                _ => new NotSupportedException("programming error"),
            }),
        });
        var action = () => f.RunAsync("mark answer reviewed");
        if (failure is "unexpected") { await action.Should().ThrowAsync<NotSupportedException>(); }
        else
        {
            await action();
            f.ViewModel.ResponseTitle.Should().Be("Answer review unavailable.");
            f.ViewModel.ResponseBody.Should().NotContain("private source");
        }
        f.ViewModel.Dispose();
        await f.ViewModel.ExecuteAnswerReviewVoiceAsync(new(true), SecurityAuditInitiator.TypedCommand, false);
    }

    [Theory]
    [InlineData("mark answer reviewed")]
    [InlineData("confirm session disposition 12345678-1234-1234-abcd-123456789012 7 3")]
    public async Task PreviewOnlyPresenterCannotAuthorizeNewSessionDecisions(string input)
    {
        var f = await Fixture.CreateInitializedAsync();
        f.ViewModel.BindSessionDispositionReview(new PreviewOnlyDispositionPresenter());
        await f.RunAsync(input);
        f.ViewModel.ResponseTitle.Should().Be(input.StartsWith("confirm", StringComparison.Ordinal)
            ? "Session disposition review unavailable." : "Answer review unavailable.");
        f.HostStore.Records.Should().BeEmpty();
        await f.ViewModel.DisposeAsync();
    }

    [Fact]
    public async Task AnswerReviewCompletionCannotPublishIntoAReplacedPresenter()
    {
        var f = await Fixture.CreateInitializedAsync();
        string? titleAtRetirement = null;
        f.ViewModel.BindSessionDispositionReview(new DispositionPresenter
        {
            Decision = new("Exact answer.", static () => true, (_, _, _) =>
            {
                f.ViewModel.BindSessionDispositionReview(null);
                titleAtRetirement = f.ViewModel.ResponseTitle;
                return Task.FromResult(true);
            }),
        });
        await f.RunAsync("mark answer reviewed");
        titleAtRetirement.Should().NotBeNull();
        f.ViewModel.ResponseTitle.Should().Be(titleAtRetirement);
        f.ViewModel.ResponseTitle.Should().NotBe("Answer review updated.");
        f.HostStore.Records.Should().BeEmpty();
        await f.ViewModel.DisposeAsync();
    }

    private sealed class PreviewOnlyDispositionPresenter : ISessionDispositionReviewPresenter
    {
        public Task<bool> ReviewDispositionAsync(SessionDispositionReviewCommand command, RequestOrigin origin,
            Func<bool> admitted, CancellationToken token) => throw new InvalidOperationException("Confirmation cannot fall back to navigation.");
    }

    [Fact]
    public void SessionsPhrasesAreDisjointFromEveryExistingFixedPhraseFamily()
    {
        var types = typeof(SessionCommand).Assembly.GetTypes().Concat(typeof(MainViewModel).Assembly.GetTypes());
        var phrases = types.Where(type => type != typeof(AnswerReviewVoiceCommand))
            .Select(type => type.GetProperty("FixedPhrases", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
            .Where(property => property is not null && typeof(IEnumerable<string>).IsAssignableFrom(property.PropertyType))
            .SelectMany(property => (IEnumerable<string>)property!.GetValue(null)!).ToArray();
        phrases.Should().Contain("answer question").And.Contain("approve once").And.Contain("prompt form preview")
            .And.Contain("read exact result").And.Contain("confirm model change").And.Contain("cancel model change");
        foreach (var phrase in ModelSelectionCommand.FixedPhrases.Concat(ModelChangeCommand.FixedPhrases))
        { phrases.Should().Contain(phrase); }
        foreach (var phrase in phrases)
        {
            AnswerReviewVoiceCommand.Parse(phrase, "Kora").Should().BeNull(phrase);
            SessionDispositionReviewCommand.Parse(phrase, "Kora").Should().BeNull(phrase);
            AnswerReviewVoiceCommand.FixedPhrases.Should().NotContain(phrase);
            foreach (var choice in AnswerReviewVoiceCommand.FixedPhrases)
            {
                choice.StartsWith(phrase, StringComparison.OrdinalIgnoreCase).Should().BeFalse(phrase);
                phrase.StartsWith(choice, StringComparison.OrdinalIgnoreCase).Should().BeFalse(phrase);
            }
        }

    }

    [Fact]
    public void SessionsDecisionsAndModelTemplatesOrPrefixCommandsCannotCaptureEachOther()
    {
        var choices = AnswerReviewVoiceCommand.FixedPhrases.Concat(ExactSessionConfirmationSamples).ToArray();
        var modelInputs = ModelSelectionCommand.FixedPhrases.Concat(ModelChangeCommand.FixedPhrases)
            .Concat(ModelTemplateAndPrefixSamples).ToArray();
        foreach (var choice in choices)
        {
            foreach (var input in new[] { choice, "Kora, " + choice })
            {
                ModelSelectionCommand.Parse(input, "Kora").Should().BeNull(input);
                ModelChangeCommand.Parse(input, "Kora").Should().BeNull(input);
            }
        }
        foreach (var model in modelInputs)
        {
            (ModelSelectionCommand.Parse(model, "Kora") is not null || ModelChangeCommand.Parse(model, "Kora") is not null)
                .Should().BeTrue(model);
            foreach (var input in new[] { model, "Kora, " + model })
            {
                AnswerReviewVoiceCommand.Parse(input, "Kora").Should().BeNull(input);
                SessionDispositionReviewCommand.Parse(input, "Kora").Should().BeNull(input);
            }
            foreach (var choice in choices)
            {
                choice.StartsWith(model, StringComparison.OrdinalIgnoreCase).Should().BeFalse(model);
                model.StartsWith(choice, StringComparison.OrdinalIgnoreCase).Should().BeFalse(model);
            }
        }
    }
}

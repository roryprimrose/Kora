using System.Collections.Immutable;

using AwesomeAssertions;

using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Voice;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task OriginalTypedAndRenamedActivatedVoiceAssistantSearchPresentsCompleteAnswersWithoutModelOrSpeech(
        bool voice, bool assistant)
    {
        var fixture = await Fixture.CreateInitializedAsync();
        fixture.ViewModel.AssistantNameInput = "Nova";
        await fixture.ViewModel.ApplyAssistantNameCommand.ExecuteAsync();
        var store = BindConversationSearch(fixture);
        const string answer = "  complete café e\u0301\r\n<script>inert</script>  ";
        store.SeedAssistantSearchAnswers(answer);
        fixture.ViewModel.TaskResponseMode = ResponseOutputMode.VoiceOnly;
        var session = store.Session.Authority.SessionId.Value.ToString("D");
        var command = "conversation search " + session + (assistant ? " --role ASSISTANT" : "") + " --   CAFE\u0301  ";
        Task Send(string text) => voice ? fixture.RaiseActivatedTranscriptAsync("Nova, " + text, 1) : fixture.RunAsync(text);
        await Send(command);
        fixture.ViewModel.ResponseTitle.Should().Be("Exact conversation search.");
        fixture.ViewModel.ResponseBody.Split(answer, StringSplitOptions.None).Should().HaveCount(assistant ? 26 : 1);
        fixture.ViewModel.ResponseBody.Should().Contain(assistant ? "matches on this page: 25" : "matches on this page: 0");
        if (assistant)
        {
            fixture.ViewModel.ResponseBody.Should().Contain("search: ASSISTANT").And.Contain("conversation search next " + session);
            await Send("conversation search next " + session);
            fixture.ViewModel.ResponseBody.Split(answer, StringSplitOptions.None).Should().HaveCount(6);
            fixture.ViewModel.ResponseBody.Should().Contain("search: ASSISTANT").And.Contain("matches on this page: 5")
                .And.Contain(ConversationResponse.OnDeviceAnswerNotice).And.NotContain("conversation search next");
        }
        store.SearchOrigins.Should().OnlyContain(origin => origin == (voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi));
        fixture.ViewModel.IsSpeechResponseEnabled.Should().BeFalse();
        fixture.ViewModel.IsVisualResponseVisible.Should().BeTrue();
        fixture.TextToSpeech.SpokenText.Should().BeNull();

        fixture.HostStore.Records.Should().BeEmpty();
        fixture.ViewModel.Transcript.Should().NotContain("CAFE").And.NotContain(answer);
    }

    private sealed partial class SessionCommandStore
    {
        internal void SeedAssistantSearchAnswers(string body)
        {
            SearchMessageCount = 30;
            searchMessages = Enumerable.Range(1, SearchMessageCount).Select(index =>
            {
                var request = new HostRequest(new(Guid.NewGuid()), Session.Authority.SessionId,
                    new(Guid.NewGuid()), RequestOrigin.LocalUi);
                var provenance = new ModelTurnProvenance(new(Guid.NewGuid()), request, ModelProviderSelection.OllamaCandidate);
                return new ConversationMessage(request, new(1), index, 3, DateTimeOffset.UnixEpoch, "original USER",
                    ModelTurnOutcome.Succeeded, ModelTurnReason.ProviderOutcome)
                {
                    Version = 2, Execution = provenance, ExecutionMetadataRevision = 0,
                    AssistantResponse = new(provenance, body)
                };
            }).ToImmutableArray();
        }
    }
}

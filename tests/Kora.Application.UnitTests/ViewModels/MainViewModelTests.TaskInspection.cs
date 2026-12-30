using AwesomeAssertions;

using Kora.Application.Presentation;
using Kora.Core.Authorization;
using Kora.Core.Customizations;
using Kora.Core.Hosting;
using Kora.Core.Interaction;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Fact]
    public async Task Exact_task_inspection_shows_recorded_answer_and_approval_binding_on_typed_and_voice_routes_without_effects()
    {
        var fixture = await Fixture.CreateInitializedAsync();
        var store = BindSessions(fixture);
        var request = new HostRequest(new(Guid.NewGuid()), store.Session.Authority.SessionId,
            new(Guid.NewGuid()), RequestOrigin.LocalUi);
        var invocation = new HostRequest(request.RequestId, request.SessionId, request.TaskId, request.Origin, new(Guid.NewGuid()));
        static string Digest(char value) => new(value, 64);
        var binding = new ExactOperationBinding("files.write", "built-in", "files", Digest('1'), Digest('2'), Digest('3'),
            Digest('4'), Digest('5'), Digest('6'), Digest('7'), Digest('8'), Digest('9'), new(4),
            new PermissionGrantTarget(PermissionGrantArtifactKind.FileAccess, CustomizationScope.User, @"C:\Notes"));
        var proposal = new HostOperationProposal(invocation, new(Guid.NewGuid()), new(2), binding,
            HostOperationEffect.BoundedWrite, DateTimeOffset.UtcNow.AddMinutes(2));
        var question = new HostQuestionRecord(new(request, new(Guid.NewGuid()), new(3)),
            new QuestionSpec("Allow writing to Notes?", QuestionKind.SingleChoice, [new("allow", "Allow"), new("deny", "Deny")]),
            new(1), DateTimeOffset.UtcNow.AddMinutes(1), QuestionStatus.Answered, new(["allow"]),
            RequestOrigin.ActivatedVoice, proposal);
        var observation = new HostTaskObservation(new(request, new(4), HostTaskState.DispatchRecorded), new(1),
            "approval-test", true, question);
        store.TaskResult = observation;
        var ids = request.SessionId.Value.ToString("D") + " " + request.TaskId.Value.ToString("D");
        string[] expected =
        [
            "Answer type: Choose one", "Answered by voice:\nChosen: Allow",
            $"Approval: Limited write using files.write | approval expires {LocalTimeDisplay.Format(proposal.ExpiresAt)}",
            @"Target: File access | User scope | C:\Notes",
        ];
        string[] hidden =
        [
            Digest('1'), Digest('9'), proposal.ProposalId.Value.ToString("D"),
            invocation.InvocationId.GetValueOrDefault().Value.ToString("D"), "\"proposal\":",
            request.RequestId.Value.ToString("D"), nameof(RequestOrigin.LocalUi), nameof(RequestOrigin.ActivatedVoice),
        ];

        await fixture.RunAsync("task inspect " + ids);
        fixture.ViewModel.ResponseTitle.Should().Be("Session command observed.");
        fixture.ViewModel.ResponseBody.Should().ContainAll(expected).And.NotContainAny(hidden);
        await fixture.RaiseActivatedTranscriptAsync("Kora, task status " + ids, 1);
        fixture.ViewModel.ResponseTitle.Should().Be("Session command observed.");
        fixture.ViewModel.ResponseBody.Should().ContainAll(expected).And.NotContainAny(hidden);

        store.TaskResult.Should().BeSameAs(observation);
        fixture.TextToSpeech.SpokenText.Should().BeNull();
        store.Origins.Should().Equal(RequestOrigin.LocalUi, RequestOrigin.ActivatedVoice);
        fixture.HostStore.Records.Should().NotContain(record => record.Request.TaskId == request.TaskId
            || record.State == HostTaskState.Cancelled);
    }
}

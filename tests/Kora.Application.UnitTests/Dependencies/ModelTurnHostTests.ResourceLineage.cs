using AwesomeAssertions;

using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Tools;

namespace Kora.Application.UnitTests.Dependencies;

public sealed partial class ModelTurnHostTests
{
    [Theory]
    [InlineData("success")]
    [InlineData("failure")]
    [InlineData("wrong-turn")]
    [InlineData("readback")]
    public async Task HostRecordedResourceLineageRequiresSuccessfulBoundCompletionAndExactStorageReadback(string outcome)
    {
        using var f = new Fixture();
        var host = ConfigureCancellation(f);
        Kora.Application.Dependencies.ModelTurn? turn = null;
        var admission = new TransformedAdmission(host, admitted =>
        {
            turn = admitted.Turn!;
            return admitted;
        }, static () => true);
        ConversationResourceLineage? lineage = null;
        f.Adapter.OnRun = () =>
        {
            var actual = turn ?? throw new InvalidOperationException("The owning turn was not admitted.");
            lineage = new(1, outcome is "wrong-turn"
                ? actual.Provenance with { Turn = new(Guid.NewGuid()) } : actual.Provenance,
                [new(SessionMetadataTool.Id, new(Guid.NewGuid()), new string('a', 64))]);
            actual.ResourceLineage = lineage;
            f.Adapter.Reply = outcome is "failure"
                ? new(ModelTurnOutcome.Unknown, actual.Provenance.Selection)
                : new(ModelTurnOutcome.Succeeded, actual.Provenance.Selection, new("derived answer", null));
        };
        if (outcome is "readback") { f.TerminalReceiptFault = "resource-lineage"; }
        var submit = () => f.ConversationService(admission, execution: host).SubmitAsync(new(f.Session, null),
            "original request", static () => true, Token);
        if (outcome is "readback")
        {
            await submit.Should().ThrowAsync<ConversationSubmissionUnconfirmedException>();
        }
        else
        {
            var receipt = await submit();
            receipt.Message.Validate();
            if (outcome is "success")
            {
                receipt.Message.ResourceLineage.Should().Be(lineage).And.NotBeNull();
                receipt.Message.AssistantResponse!.Body.Should().Be("derived answer");
            }
            else
            {
                receipt.Message.Outcome.Should().Be(ModelTurnOutcome.Unknown);
                receipt.Message.ResourceLineage.Should().BeNull();
                receipt.Message.AssistantResponse.Should().BeNull();
            }
        }
        f.Adapter.Calls.Should().Be(1);
        f.ExecutionCompletions.Should().Be(1);
        host.IsQuiescent.Should().BeTrue();
    }
}

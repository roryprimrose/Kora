using AwesomeAssertions;

using Kora.Application.ViewModels;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData("open new request")]
    [InlineData("Kora, open new request; submit private text")]
    [InlineData("open-new-request")]
    public async Task RetiredDraftCommandAnswersLocallyAndNeverRoutesOrCreatesWork(string input)
    {
        var f = await Fixture.CreateInitializedAsync();
        var routes = 0;
        f.ViewModel.BindSessionRouting((_, _, _) =>
        {
            routes++;
            return Task.FromResult<Kora.Application.Hosting.SessionRouting.SessionRoutingReceipt?>(null);
        });
        var auditCount = f.Audit.Events.Count;

        var result = await f.ViewModel.RunChatCommandAsync(input, static () => true);

        result.Should().NotBe(ChatCommandResult.NotACommand);
        f.ViewModel.Transcript.Should().Contain("no longer available").And.Contain("New session")
            .And.NotContain("private text");
        routes.Should().Be(0);
        f.HostStore.Records.Should().BeEmpty();
        f.Audit.Events.Should().HaveCount(auditCount);
    }

    [Fact]
    public async Task RetiredDraftCommandDoesNotChangeAnOpenDetailsDecision()
    {
        var f = await Fixture.CreateInitializedAsync();
        await using var details = new PendingDetailsQuestion(f);
        await details.PresentAsync();
        var title = f.ViewModel.ResponseTitle;
        var body = f.ViewModel.ResponseBody;
        var question = f.ViewModel.CurrentDetailsOffer;
        var auditCount = f.Audit.Events.Count;

        await f.RunAsync("open new request");

        f.ViewModel.Transcript.Should().Contain("no longer available");
        f.ViewModel.ResponseTitle.Should().Be(title);
        f.ViewModel.ResponseBody.Should().Be(body);
        f.ViewModel.CurrentDetailsOffer.Should().BeSameAs(question);
        f.ViewModel.IsResponseInteractionPending.Should().BeTrue();
        f.Audit.Events.Should().HaveCount(auditCount);
    }
}

using AwesomeAssertions;

using Kora.Application.Interaction.FileAccess;
using Kora.Application.UnitTests.Interaction.FileAccess;
using Kora.Core.Authorization.FileAccess;
using Kora.Core.Hosting;

using static Kora.Application.UnitTests.Interaction.FileAccess.FileAccessHarness;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    private static FileAccessCardViewModel FileAccessCard(FakeClock clock, FakePicker picker, string path = @"C:\Data\photos\a.jpg")
    {
        var card = new FileAccessCardViewModel(new(new(new("user.scripts", "photo-tidy", HashA), At(path),
            FileAccessTargetKind.File, FileAccessKind.Read), Locations(), true), new FakeBroker(), picker, clock);
        card.MarkPresented();
        clock.Advance(FileAccessCardViewModel.ArmingDelay);
        return card;
    }

    [Theory]
    [InlineData("Kora, allow once", FileAccessDecision.AllowOnce, FileAccessScopeChoice.Target)]
    [InlineData("Kora, allow for this session for the parent folder", FileAccessDecision.AllowSession, FileAccessScopeChoice.ParentFolder)]
    [InlineData("Kora, never allow", FileAccessDecision.NeverAllow, FileAccessScopeChoice.Target)]
    [InlineData("Kora, deny", FileAccessDecision.Deny, FileAccessScopeChoice.Target)]
    public async Task SpokenFileAccessAnswersFollowCompleteReadbackOfTheCurrentCard(string command, FileAccessDecision decision,
        FileAccessScopeChoice choice)
    {
        var f = await ReplyHostAsync();
        var card = FileAccessCard(new(), new());
        f.ViewModel.BindFileAccessCards(() => card);
        await f.RaiseActivatedTranscriptAsync(command, 1);
        var answer = await card.Completion;
        answer!.Answer.Decision.Should().Be(decision);
        answer.Answer.Choice.Should().Be(choice);
        answer.Channel.Should().Be(RequestOrigin.ActivatedVoice);
        f.TextToSpeech.SpokenText.Should().Contain(@"C:\Data\photos\a.jpg").And.Contain("photo-tidy from user.scripts");
        f.ViewModel.Transcript.Should().Contain("recorded for the current card only");
        f.ViewModel.Dispose();
    }

    [Fact]
    public async Task TypedFileAccessAnswersKeepTheNativeChannelWithoutSpeech()
    {
        var f = new Fixture();
        var card = FileAccessCard(new(), new());
        f.ViewModel.BindFileAccessCards(() => card);
        await f.RunAsync("allow always");
        (await card.Completion)!.Channel.Should().Be(RequestOrigin.LocalUi);
        f.TextToSpeech.SpokenText.Should().BeNull();
        f.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("privacy")]
    [InlineData("stale")]
    [InlineData("unarmed")]
    [InlineData("broad")]
    [InlineData("selected-missing")]
    [InlineData("parent-missing")]
    [InlineData("malformed")]
    [InlineData("no-activation")]
    [InlineData("reentrant")]
    public async Task FileAccessRepliesThatCannotCoverTheCurrentCardAnswerNothing(string boundary)
    {
        var f = await ReplyHostAsync();
        var clock = new FakeClock();
        var card = FileAccessCard(clock, new(), boundary switch
        {
            "broad" => @"C:\a.txt",
            _ => @"C:\Data\photos\a.jpg",
        });
        if (boundary is "parent-missing")
        {
            card = new FileAccessCardViewModel(new(new(new("user.scripts", "photo-tidy", HashA), At(@"C:\"),
                FileAccessTargetKind.Folder, FileAccessKind.Read), Locations(), true), new FakeBroker(), new FakePicker(), clock);
            card.MarkPresented();
        }
        var current = card;
        f.ViewModel.BindFileAccessCards(() => current);
        if (boundary is "privacy") { f.ViewModel.DefaultResponseMode = Kora.Core.Voice.ResponseOutputMode.VisualOnly; }
        if (boundary is "stale") { f.TextToSpeech.BeforeSpeak = () => current = null; }
        if (boundary is "reentrant")
        {
            f.TextToSpeech.BeforeSpeakAsync = async () =>
            {
                await f.ViewModel.RunChatCommandAsync("Kora, deny");
                f.ViewModel.Transcript.Should().Contain("reply refused");
                card.IsCompleted.Should().BeFalse();
            };
        }
        var command = boundary switch
        {
            "broad" => "Kora, allow always for the parent folder",
            "selected-missing" => "Kora, allow once for the selected folder",
            "parent-missing" => "Kora, allow once for the parent folder",
            "malformed" => "Kora, allow twice",
            "no-activation" => "allow once",
            _ => "Kora, allow once",
        };
        if (boundary is "unarmed")
        {
            card.MarkPresented();
            await f.RunAsync("allow once");
        }
        else { await f.RaiseActivatedTranscriptAsync(command, 1); }
        if (boundary is "reentrant")
        {
            (await card.Completion)!.Answer.Decision.Should().Be(FileAccessDecision.AllowOnce);
        }
        else
        {
            card.IsCompleted.Should().BeFalse();
            f.ViewModel.Transcript.Should().Match(text => text.Contains("refused", StringComparison.Ordinal)
                || text.Contains("allowed once only", StringComparison.Ordinal));
        }
        f.ViewModel.Dispose();
    }

    [Fact]
    public async Task ChooseAnotherFolderOnlyOpensThePickerAndTheSelectionNeedsItsOwnAnswer()
    {
        var f = await ReplyHostAsync();
        var picker = new FakePicker { Result = @"C:\Data" };
        var card = FileAccessCard(new(), picker);
        f.ViewModel.BindFileAccessCards(() => card);
        await f.RaiseActivatedTranscriptAsync("Kora, choose another folder", 1);
        picker.Start.Should().NotBeNull();
        card.IsCompleted.Should().BeFalse();
        card.Choice.Should().Be(FileAccessScopeChoice.OtherFolder);
        await f.RaiseActivatedTranscriptAsync("Kora, allow once for the selected folder", 1);
        (await card.Completion)!.Answer.OtherFolder!.IsSame(At(@"C:\Data")).Should().BeTrue();
        f.TextToSpeech.SpokenText.Should().Contain(@"the folder C:\Data and its contents");
        f.ViewModel.Dispose();
    }

    [Fact]
    public async Task WithoutACurrentCardFileAccessPhrasesAreNotClaimed()
    {
        var f = new Fixture();
        f.ViewModel.BindFileAccessCards(() => null);
        await f.RunAsync("Kora, deny");
        f.ViewModel.Transcript.Should().Contain("Tool approval reply refused");
        var unbind = () => f.ViewModel.BindFileAccessCards(null!);
        unbind.Should().Throw<ArgumentNullException>();
        f.ViewModel.Dispose();
    }
}

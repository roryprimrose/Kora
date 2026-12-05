using AwesomeAssertions;

using Kora.Application.Interaction.FileAccess;
using Kora.Core.Authorization.FileAccess;
using Kora.Core.Hosting;

using static Kora.Application.UnitTests.Interaction.FileAccess.FileAccessHarness;

namespace Kora.Application.UnitTests.Interaction.FileAccess;

public sealed class FileAccessCardViewModelTests
{
    private readonly FakeClock clock = new();
    private readonly FakeBroker broker = new();
    private readonly FakePicker picker = new();
    private static readonly FileAccessScriptIdentity Script = new("user.scripts", "photo-tidy", HashA);

    private FileAccessCardViewModel Card(string path = @"C:\Data\photos\a.jpg", FileAccessTargetKind kind = FileAccessTargetKind.File,
        FileAccessKind access = FileAccessKind.Read, bool session = true) =>
        new(new(new(Script, At(path), kind, access), Locations(), session), broker, picker, clock);

    private FileAccessCardViewModel Armed(FileAccessCardViewModel card)
    {
        card.MarkPresented();
        clock.Advance(FileAccessCardViewModel.ArmingDelay);
        return card;
    }

    [Fact]
    public void FileCardsNameScriptAccessTargetAndScopes()
    {
        var card = Card(access: FileAccessKind.Write);
        card.ScriptText.Should().Be("photo-tidy from user.scripts");
        card.AccessText.Should().Be("write (create, modify or rename)");
        card.TargetText.Should().Be(@"File: C:\Data\photos\a.jpg");
        card.TargetScopeLabel.Should().Be("This file");
        card.IsParentOffered.Should().BeTrue();
        card.ParentScopeLabel.Should().Be(@"Parent folder: C:\Data\photos");
        card.OtherFolderLabel.Should().Be("Another folder...");
        card.SelectedScope.Should().Be(Exact(@"C:\Data\photos\a.jpg"));
        card.OffersAllowSession.Should().BeTrue();
        card.OffersAllowAlways.Should().BeTrue();
        FileAccessCardViewModel.HandleDisclosure.Should().Contain("stays usable until it is closed");
    }

    [Fact]
    public void DriveRootFolderCardsOfferNoParentAndOnlyOnce()
    {
        var card = Card(@"C:\", FileAccessTargetKind.Folder, FileAccessKind.Delete);
        card.AccessText.Should().Be("delete");
        card.TargetText.Should().Be(@"Folder: C:\");
        card.TargetScopeLabel.Should().Be("This folder and its contents");
        card.IsParentOffered.Should().BeFalse();
        card.ParentScopeLabel.Should().Be("Parent folder (not available for a drive root)");
        card.OffersAllowSession.Should().BeFalse();
        card.OffersAllowAlways.Should().BeFalse();
        var parent = () => card.Choice = FileAccessScopeChoice.ParentFolder;
        parent.Should().Throw<ArgumentOutOfRangeException>();
        var unknown = () => card.Choice = (FileAccessScopeChoice)9;
        unknown.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void ChangingScopeClearsTheExplanationAndUpdatesOfferedAnswers()
    {
        var card = Armed(Card(@"C:\a.txt"));
        var changes = new List<string?>();
        card.PropertyChanged += (_, args) => changes.Add(args.PropertyName);
        card.Choice = FileAccessScopeChoice.OtherFolder;
        card.SelectedScope.Should().BeNull();
        card.OffersAllowAlways.Should().BeFalse();
        card.Answer(FileAccessDecision.AllowOnce, RequestOrigin.LocalUi, () => true).Should().BeFalse();
        card.Explanation.Should().Contain("Choose another folder first");
        card.Choice = FileAccessScopeChoice.ParentFolder;
        card.Explanation.Should().BeEmpty();
        card.OffersAllowAlways.Should().BeFalse();
        card.Answer(FileAccessDecision.AllowAlways, RequestOrigin.LocalUi, () => true).Should().BeFalse();
        card.Explanation.Should().Contain("Broad locations can be allowed once only");
        changes.Should().Contain([nameof(card.Choice), nameof(card.SelectedScope), nameof(card.OffersAllowSession)]);
        changes.Clear();
        card.Choice = FileAccessScopeChoice.ParentFolder;
        changes.Should().BeEmpty();
    }

    [Fact]
    public async Task NativeAnswersStayUnarmedForTheFirst500Milliseconds()
    {
        var card = Card();
        card.IsArmed.Should().BeFalse();
        card.Answer(FileAccessDecision.AllowOnce, RequestOrigin.LocalUi, () => true).Should().BeFalse();
        card.MarkPresented();
        clock.Advance(FileAccessCardViewModel.ArmingDelay - TimeSpan.FromTicks(1));
        card.IsArmed.Should().BeFalse();
        card.Answer(FileAccessDecision.AllowOnce, RequestOrigin.LocalUi, () => true).Should().BeFalse();
        clock.Advance(TimeSpan.FromTicks(1));
        card.IsArmed.Should().BeTrue();
        card.Answer(FileAccessDecision.AllowOnce, RequestOrigin.LocalUi, () => false).Should().BeFalse();
        card.Answer(FileAccessDecision.AllowOnce, RequestOrigin.HostSystem, () => true).Should().BeFalse();
        card.Answer(FileAccessDecision.AllowOnce, RequestOrigin.LocalUi, () => true).Should().BeTrue();
        card.IsArmed.Should().BeFalse();
        card.Answer(FileAccessDecision.Deny, RequestOrigin.LocalUi, () => true).Should().BeFalse();
        (await card.Completion)!.Answer.Decision.Should().Be(FileAccessDecision.AllowOnce);
    }

    [Fact]
    public void RepresentationReArmsTheCard()
    {
        var card = Armed(Card());
        card.MarkPresented();
        card.IsArmed.Should().BeFalse();
    }

    [Fact]
    public async Task SpokenAnswersNeedAPresentedCardButNotTheClickDelay()
    {
        var card = Card();
        card.Answer(FileAccessDecision.Deny, RequestOrigin.ActivatedVoice, () => true).Should().BeFalse();
        card.MarkPresented();
        card.Answer(FileAccessDecision.Deny, RequestOrigin.ActivatedVoice, () => true).Should().BeTrue();
        (await card.Completion)!.Channel.Should().Be(RequestOrigin.ActivatedVoice);
        ((Action)(() => card.Answer(FileAccessDecision.Deny, RequestOrigin.LocalUi, null!))).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public async Task BrowsingStartsAtTheNearestExistingFolderAndAcceptsAnAncestor()
    {
        var card = Armed(Card(@"C:\Data\new\deep\a.txt", access: FileAccessKind.Write));
        broker.Nearest = At(@"C:\Data");
        picker.Result = @"C:\Data";
        await card.BrowseAsync(TestContext.Current.CancellationToken);
        picker.Start!.IsSame(At(@"C:\Data")).Should().BeTrue();
        card.Choice.Should().Be(FileAccessScopeChoice.OtherFolder);
        card.OtherFolder!.IsSame(At(@"C:\Data")).Should().BeTrue();
        card.OtherFolderLabel.Should().Be(@"Another folder: C:\Data");
        card.SelectedScope.Should().Be(Folder(@"C:\Data"));
        card.Answer(FileAccessDecision.AllowAlways, RequestOrigin.LocalUi, () => true).Should().BeTrue();
        (await card.Completion)!.Answer.OtherFolder!.IsSame(At(@"C:\Data")).Should().BeTrue();
    }

    [Fact]
    public async Task BrowsingStartsAtARequestedFolderItself()
    {
        var card = Card(@"C:\Data\photos", FileAccessTargetKind.Folder);
        await card.BrowseAsync(TestContext.Current.CancellationToken);
        picker.Start!.IsSame(At(@"C:\Data\photos")).Should().BeTrue();
        card.Choice.Should().Be(FileAccessScopeChoice.Target);
    }

    [Theory]
    [InlineData(@"C:\Data\video", "must be the requested folder or a folder that contains")]
    [InlineData(@"\\server\share", "Choose an existing folder on a local drive")]
    public async Task FoldersThatCannotCoverTheRequestKeepTheCardOpen(string picked, string explanation)
    {
        var card = Card();
        picker.Result = picked;
        await card.BrowseAsync(TestContext.Current.CancellationToken);
        card.Explanation.Should().Contain(explanation);
        card.OtherFolder.Should().BeNull();
        card.IsCompleted.Should().BeFalse();
    }

    [Fact]
    public async Task MissingOrProtectedFoldersAreExplained()
    {
        var card = Card(@"C:\Users\me\AppData\Local\Kora\x\a.txt");
        picker.Result = @"C:\Users\me\AppData\Local\Kora";
        await card.BrowseAsync(TestContext.Current.CancellationToken);
        card.Explanation.Should().Contain("protected Kora location");
        picker.Result = @"C:\Data\missing";
        broker.Resolutions[@"C:\Data\missing"] = new(FileAccessResolutionStatus.Resolved, At(@"C:\Data\missing"), false);
        await card.BrowseAsync(TestContext.Current.CancellationToken);
        card.Explanation.Should().Contain("Choose an existing folder");
        broker.NearestMissing = true;
        await card.BrowseAsync(TestContext.Current.CancellationToken);
        card.Explanation.Should().Contain("No existing folder");
    }

    [Fact]
    public async Task CancellingThePickerOrAnsweringMeanwhileChangesNothing()
    {
        var card = Card();
        await card.BrowseAsync(TestContext.Current.CancellationToken);
        card.Choice.Should().Be(FileAccessScopeChoice.Target);
        card.Explanation.Should().BeEmpty();

        picker.Result = @"C:\Data";
        picker.During = () =>
        {
            card.MarkPresented();
            card.Answer(FileAccessDecision.Deny, RequestOrigin.ActivatedVoice, () => true).Should().BeTrue();
            return Task.CompletedTask;
        };
        await card.BrowseAsync(TestContext.Current.CancellationToken);
        card.OtherFolder.Should().BeNull();
        await card.BrowseAsync(TestContext.Current.CancellationToken);
        picker.Start.Should().NotBeNull();
    }

    [Fact]
    public async Task ResolutionCompletingAfterAnAnswerIsIgnoredAndBrowsingIsNotReentrant()
    {
        var card = Card();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        picker.Result = @"C:\Data";
        picker.During = async () =>
        {
            calls++;
            await gate.Task;
        };
        var first = card.BrowseAsync(TestContext.Current.CancellationToken);
        await card.BrowseAsync(TestContext.Current.CancellationToken);
        calls.Should().Be(1);
        gate.SetResult();
        await first;
        card.OtherFolder!.IsSame(At(@"C:\Data")).Should().BeTrue();

        picker.During = null;
        var lateBroker = new LateBroker(broker);
        var lateCard = new FileAccessCardViewModel(Card().Review, lateBroker, picker, clock);
        lateBroker.Card = lateCard;
        await lateCard.BrowseAsync(TestContext.Current.CancellationToken);
        lateCard.OtherFolder.Should().BeNull();
        lateCard.Explanation.Should().BeEmpty();
    }

    [Fact]
    public async Task CancelCompletesWithoutAnAnswerAndConstructorsRejectMissingCollaborators()
    {
        var card = Card();
        card.Cancel();
        (await card.Completion).Should().BeNull();
        card.IsCompleted.Should().BeTrue();
        var review = card.Review;
        ((Action)(() => _ = new FileAccessCardViewModel(null!, broker, picker, clock))).Should().Throw<ArgumentNullException>();
        ((Action)(() => _ = new FileAccessCardViewModel(review, null!, picker, clock))).Should().Throw<ArgumentNullException>();
        ((Action)(() => _ = new FileAccessCardViewModel(review, broker, null!, clock))).Should().Throw<ArgumentNullException>();
        ((Action)(() => _ = new FileAccessCardViewModel(review, broker, picker, null!))).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void ReadbackNamesScriptAccessTargetScopeAndAnswer()
    {
        var card = Card();
        FileAccessReadback.For(card, FileAccessDecision.AllowOnce).Should().Be(
            @"Script photo-tidy from user.scripts requests read access to the file C:\Data\photos\a.jpg. "
            + "Scope: this file only. Answer: allow once, for the rest of this script run.");
        card.Choice = FileAccessScopeChoice.ParentFolder;
        FileAccessReadback.For(card, FileAccessDecision.AllowSession).Should().EndWith(
            @"Scope: the folder C:\Data\photos and its contents. Answer: allow for this session.");
        FileAccessReadback.For(card, FileAccessDecision.AllowAlways).Should().EndWith("Answer: always allow.");
        FileAccessReadback.For(card, FileAccessDecision.NeverAllow).Should().EndWith("Answer: never allow.");
        FileAccessReadback.For(card, FileAccessDecision.Deny).Should().EndWith("Scope: this request only. Answer: deny this request.");
        card.Choice = FileAccessScopeChoice.OtherFolder;
        FileAccessReadback.For(card, FileAccessDecision.AllowOnce).Should().Contain("Scope: no folder chosen.");
        FileAccessReadback.For(Card(@"C:\Data", FileAccessTargetKind.Folder), FileAccessDecision.AllowOnce)
            .Should().Contain(@"access to the folder C:\Data. Scope: the folder C:\Data and its contents.");
        ((Action)(() => FileAccessReadback.For(null!, FileAccessDecision.Deny))).Should().Throw<ArgumentNullException>();
    }

    private sealed class LateBroker(FakeBroker inner) : IFileAccessBroker
    {
        internal FileAccessCardViewModel? Card { get; set; }

        public ValueTask<FileAccessResolution> ResolveAsync(string path, FileAccessTargetKind kind, FileAccessKind access,
            CancellationToken cancellationToken)
        {
            Card!.MarkPresented();
            Card.Answer(FileAccessDecision.Deny, RequestOrigin.ActivatedVoice, () => true).Should().BeTrue();
            return inner.ResolveAsync(path, kind, access, cancellationToken);
        }

        public ValueTask<FileAccessLocation?> NearestExistingFolderAsync(FileAccessLocation location, CancellationToken cancellationToken) =>
            inner.NearestExistingFolderAsync(location, cancellationToken);
        public ValueTask<IFileAccessHandle> OpenAsync(FileAccessLocation target, FileAccessTargetKind kind, FileAccessKind access,
            CancellationToken cancellationToken) => inner.OpenAsync(target, kind, access, cancellationToken);
        public FileAccessLocations ReadLocations() => inner.ReadLocations();
    }
}

using AwesomeAssertions;

using Kora.Core.Authorization;
using Kora.Core.Authorization.FileAccess;

using static Kora.Core.UnitTests.Authorization.FileAccess.FileAccessFixture;

namespace Kora.Core.UnitTests.Authorization.FileAccess;

public sealed class FileAccessReviewTests
{
    private static FileAccessReview Review(FileAccessRequest request, bool session = true) => new(request, Locations(), session);

    [Fact]
    public void PickerStartsAtTheParentOfAFileOrAtTheRequestedFolder()
    {
        Review(Request(@"C:\Data\a.txt")).PickerStart.IsSame(At(@"C:\Data")).Should().BeTrue();
        Review(Request(@"C:\Data\photos", FileAccessTargetKind.Folder)).PickerStart.IsSame(At(@"C:\Data\photos")).Should().BeTrue();
    }

    [Fact]
    public void ParentScopeIsNotOfferedForADriveRoot()
    {
        var root = Review(Request(@"C:\", FileAccessTargetKind.Folder));
        root.ParentScope.Should().BeNull();
        root.Validate(new(FileAccessDecision.AllowOnce, FileAccessScopeChoice.ParentFolder), out var scope)
            .Should().Be(FileAccessAnswerError.ScopeNotOffered);
        scope.Should().BeNull();
        Review(Request()).ParentScope.Should().Be(Folder(@"C:\Data\photos"));
    }

    [Fact]
    public void BroadScopesOfferOnlyOnceNeverAndDeny()
    {
        var review = Review(Request(@"C:\a.txt"));
        review.DecisionsFor(Folder(@"C:\")).Should().Equal(
            FileAccessDecision.AllowOnce, FileAccessDecision.NeverAllow, FileAccessDecision.Deny);
        review.DecisionsFor(Exact(@"C:\Data\a.txt")).Should().HaveCount(5);
        Review(Request(@"C:\Data\a.txt"), session: false).DecisionsFor(Exact(@"C:\Data\a.txt"))
            .Should().NotContain(FileAccessDecision.AllowSession).And.HaveCount(4);
        review.Validate(new(FileAccessDecision.AllowAlways, FileAccessScopeChoice.ParentFolder), out _)
            .Should().Be(FileAccessAnswerError.DecisionNotOffered);
        review.Validate(new(FileAccessDecision.AllowSession, FileAccessScopeChoice.ParentFolder), out _)
            .Should().Be(FileAccessAnswerError.DecisionNotOffered);
        review.Validate(new(FileAccessDecision.NeverAllow, FileAccessScopeChoice.ParentFolder), out var never)
            .Should().Be(FileAccessAnswerError.None);
        never.Should().Be(Folder(@"C:\"));
    }

    [Fact]
    public void ChosenScopeAppliesToAllowAndNeverButDenyCoversOnlyTheIdenticalRequest()
    {
        var review = Review(Request());
        review.Validate(new(FileAccessDecision.AllowAlways, FileAccessScopeChoice.Target), out var target).Should().Be(FileAccessAnswerError.None);
        target.Should().Be(Exact(@"C:\Data\photos\a.jpg"));
        review.Validate(new(FileAccessDecision.AllowSession, FileAccessScopeChoice.ParentFolder), out var parent).Should().Be(FileAccessAnswerError.None);
        parent.Should().Be(Folder(@"C:\Data\photos"));
        review.Validate(new(FileAccessDecision.Deny, FileAccessScopeChoice.OtherFolder, At(@"C:\Elsewhere")), out var deny)
            .Should().Be(FileAccessAnswerError.None);
        deny.Should().Be(Exact(@"C:\Data\photos\a.jpg"));
        Review(Request(@"C:\Data", FileAccessTargetKind.Folder))
            .Validate(new(FileAccessDecision.Deny, FileAccessScopeChoice.Target), out var folderDeny).Should().Be(FileAccessAnswerError.None);
        folderDeny.Should().Be(Exact(@"C:\Data"));
    }

    [Fact]
    public void AnotherFolderMustBeAnAncestorOnTheSameVolumeAndNotProtected()
    {
        var review = Review(Request());
        review.Validate(new(FileAccessDecision.AllowAlways, FileAccessScopeChoice.OtherFolder), out _)
            .Should().Be(FileAccessAnswerError.OtherFolderMissing);
        review.Validate(new(FileAccessDecision.AllowAlways, FileAccessScopeChoice.OtherFolder, At(@"C:\Data\video")), out _)
            .Should().Be(FileAccessAnswerError.OtherFolderOutsideRequest);
        review.Validate(new(FileAccessDecision.AllowAlways, FileAccessScopeChoice.OtherFolder, At(@"C:\Data", RemovableVolume)), out _)
            .Should().Be(FileAccessAnswerError.OtherFolderOutsideRequest);
        review.Validate(new(FileAccessDecision.AllowAlways, FileAccessScopeChoice.OtherFolder, At(@"C:\Data")), out var chosen)
            .Should().Be(FileAccessAnswerError.None);
        chosen.Should().Be(Folder(@"C:\Data"));
        var inside = Review(Request(@"C:\Users\me\AppData\Local\Kora\x\a.txt"));
        inside.Validate(new(FileAccessDecision.AllowOnce, FileAccessScopeChoice.OtherFolder, At(@"C:\Users\me\AppData\Local\Kora")), out _)
            .Should().Be(FileAccessAnswerError.OtherFolderProtected);
    }

    [Fact]
    public void UnknownAnswersAndDecisionsFailClosed()
    {
        var review = Review(Request());
        review.Validate(new((FileAccessDecision)9, FileAccessScopeChoice.Target), out _).Should().Be(FileAccessAnswerError.DecisionNotOffered);
        review.Validate(new(FileAccessDecision.AllowOnce, (FileAccessScopeChoice)9), out _).Should().Be(FileAccessAnswerError.DecisionNotOffered);
        ((Action)(() => review.Validate(null!, out _))).Should().Throw<ArgumentNullException>();
        ((Action)(() => FileAccessReview.RuleFor((FileAccessDecision)9))).Should().Throw<InvalidDataException>();
        ((Action)(() => _ = new FileAccessReview(null!, Locations(), true))).Should().Throw<ArgumentNullException>();
        ((Action)(() => _ = new FileAccessReview(Request(), null!, true))).Should().Throw<ArgumentNullException>();
    }

    [Theory]
    [InlineData(FileAccessDecision.AllowOnce, FileAccessRuleEffect.Allow, OperationGrantScope.Once)]
    [InlineData(FileAccessDecision.AllowSession, FileAccessRuleEffect.Allow, OperationGrantScope.Session)]
    [InlineData(FileAccessDecision.AllowAlways, FileAccessRuleEffect.Allow, OperationGrantScope.Perpetual)]
    [InlineData(FileAccessDecision.NeverAllow, FileAccessRuleEffect.Never, OperationGrantScope.Perpetual)]
    [InlineData(FileAccessDecision.Deny, FileAccessRuleEffect.Deny, OperationGrantScope.Session)]
    public void DecisionsMapToPersistedEffectAndLifetime(FileAccessDecision decision, FileAccessRuleEffect effect, OperationGrantScope lifetime)
    {
        FileAccessReview.RuleFor(decision).Should().Be((effect, lifetime));
    }
}

using AwesomeAssertions;

using Kora.Application.Skills;
using Kora.Core.Artifacts;
using Kora.Core.Commands;
using SkillRuntimeSetupAction = Kora.Application.Skills.SkillReviewCommand.RuntimeOperation;

namespace Kora.Application.UnitTests.Skills;

public sealed class SkillReviewCommandTests
{
    [Theory]
    [InlineData("open skill packages", SkillReviewSurface.BundledPackages)]
    [InlineData("show skill package review", SkillReviewSurface.BundledPackages)]
    [InlineData("open shared skill sources", SkillReviewSurface.SharedSources)]
    [InlineData("show shared skill sources", SkillReviewSurface.SharedSources)]
    [InlineData("open skill runtime setup", SkillReviewSurface.RuntimeSetup)]
    [InlineData(" NOVA PRIME, OPEN SKILL PACKAGES ", SkillReviewSurface.BundledPackages)]
    public void ExactWholeUtterancesSelectOnlyTheRequestedReview(string input, SkillReviewSurface surface) =>
        SkillReviewCommand.Parse(input, "Nova Prime")!.Surface.Should().Be(surface);

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("Nova Prime")]
    [InlineData("Aria, open skill packages")]
    [InlineData("please open skill packages")]
    [InlineData("run skill packages")]
    [InlineData("use shared skill sources")]
    [InlineData("apply skill package review")]
    [InlineData("/skill lock")]
    [InlineData("open settings")]
    public void UnrelatedOrArtifactInvocationInputDoesNotSelectReview(string input) =>
        SkillReviewCommand.Parse(input, "Nova Prime").Should().BeNull();

    [Theory]
    [InlineData("open skill packages lock")]
    [InlineData("show skill package review please")]
    [InlineData("open shared skill sources C:\\private")]
    [InlineData("show shared skill sources first")]
    [InlineData("open skill")]
    [InlineData("open skill packages.")]
    [InlineData("open skill packages\t")]
    [InlineData("open skill packages\0")]
    [InlineData("open skill runtime setup for sleep")]
    [InlineData("open skill runtime setup for kora.session.lock")]
    [InlineData("open skill runtime setup for lock please")]
    [InlineData("open skill runtime setup for lock\0")]
    public void ReservedMalformedInputClarifiesWithoutFallingThrough(string input) =>
        SkillReviewCommand.Parse(input, "Kora")!.Surface.Should().BeNull();

    [Fact]
    public void OversizedReservedInputIsNotTruncatedIntoAnAction()
    {
        var boundary = "open skill packages".PadLeft(SessionCommand.MaximumInputBytes);
        SkillReviewCommand.Parse(boundary, "Kora")!.Surface.Should().Be(SkillReviewSurface.BundledPackages);
        SkillReviewCommand.Parse(" " + boundary, "Kora")!.Surface.Should().BeNull();
        SkillReviewCommand.Parse("open skill packages" + new string('é', SessionCommand.MaximumInputBytes), "Kora")!
            .Surface.Should().BeNull();
        var catalogue = new ArtifactCatalogue([new("bundled.test", ArtifactKind.Skill, "Test", "Inert test",
            "test", ["test"], "bundled", "1", new string('a', 64), "Inert instructions.")]);
        foreach (var phrase in SkillReviewCommand.FixedPhrases)
        {
            new ArtifactCommandRouter(catalogue).Match(phrase, "Kora").IsArtifactCommand.Should().BeFalse();
        }
    }

    [Theory]
    [InlineData("lock", "kora.session.lock")]
    [InlineData("shutdown", "kora.computer.shutdown")]
    [InlineData("restart", "kora.computer.restart")]
    public void RuntimeOpenersSelectOnlyOneExactBundledPackageWithoutARuntimeOperation(string name, string id)
    {
        var command = SkillReviewCommand.Parse("Nova Prime, OPEN SKILL RUNTIME SETUP FOR " + name, "Nova Prime")!;
        command.Surface.Should().Be(SkillReviewSurface.RuntimeSetup);
        command.PackageId.Should().Be(id);
        command.RuntimeAction.Should().BeNull();
    }

        [Theory]
        [InlineData("inspect skill runtime", SkillRuntimeSetupAction.Inspect)]
        [InlineData("review skill runtime prepare", SkillRuntimeSetupAction.Prepare)]
        [InlineData("review skill runtime verify", SkillRuntimeSetupAction.Verify)]
        [InlineData("review skill runtime forget", SkillRuntimeSetupAction.Forget)]
        [InlineData("confirm skill runtime setup", SkillRuntimeSetupAction.Confirm)]
        [InlineData("cancel skill runtime setup", SkillRuntimeSetupAction.Cancel)]
        public void RuntimeCommandsSelectOnlyTheExactOpenWindowOperation(string phrase, SkillRuntimeSetupAction action)
        {
            SkillReviewCommand.Parse("Nova Prime, " + phrase.ToUpperInvariant(), "Nova Prime")!.RuntimeAction.Should().Be(action);
            SkillReviewCommand.Parse(phrase + " please", "Kora")!.RuntimeAction.Should().BeNull();
            SkillReviewCommand.Parse(phrase + "\0", "Kora")!.RuntimeAction.Should().BeNull();
        }

        [Fact]
        public void RuntimePhrasesAreDisjointFromTheActualFixedPhraseAndParserInventory()
        {
            var fresh = SkillReviewCommand.FixedPhrases.Where(phrase => phrase.Contains("runtime", StringComparison.Ordinal)).ToArray();
            var types = typeof(SessionCommand).Assembly.GetTypes()
                .Concat(typeof(SkillReviewCommand).Assembly.GetTypes()).Where(type => type != typeof(SkillReviewCommand));
            foreach (var type in types)
            {
                var phrases = type.GetProperty("FixedPhrases",
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
                    ?.GetValue(null) as IEnumerable<string>;
                if (phrases is null) { continue; }
                var parser = type.GetMethod("Parse", [typeof(string), typeof(string)]);
                foreach (var phrase in phrases)
                {
                    var command = SkillReviewCommand.Parse(phrase, "Kora");
                    command?.RuntimeAction.Should().BeNull(type.FullName + ": " + phrase);
                    command?.Surface.Should().NotBe(SkillReviewSurface.RuntimeSetup, type.FullName + ": " + phrase);
                    foreach (var added in fresh)
                    {
                        added.StartsWith(phrase, StringComparison.OrdinalIgnoreCase).Should().BeFalse(type.FullName + ": " + phrase);
                        phrase.StartsWith(added, StringComparison.OrdinalIgnoreCase).Should().BeFalse(type.FullName + ": " + phrase);
                    }
                }
                if (parser is not null)
                {
                    foreach (var added in fresh)
                    { parser.Invoke(null, [added, "Kora"]).Should().BeNull(type.FullName + ": " + added); }
                }
            }
            foreach (var added in fresh)
            {
                Kora.Application.Definitions.CustomizationCommand.Parse(added, "Kora").Should().BeNull();
                Kora.Application.Configuration.SpeechInputCommand.Parse(added, "Kora").Should().BeNull();
                Kora.Core.Context.LiteralFindVoiceCommand.Parse(added, "Kora").Should().BeNull();
            }
    }
}

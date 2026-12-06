using AwesomeAssertions;

using Kora.Application.Skills;
using Kora.Core.Artifacts;
using Kora.Core.Commands;
using SkillRuntimeSetupAction = Kora.Application.Skills.SkillReviewCommand.RuntimeOperation;

namespace Kora.Application.UnitTests.Skills;

public sealed class SkillReviewCommandTests
{
    private static readonly string[] PhraseProperties = ["FixedPhrases", "DiscoveryPhrases"];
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
        [InlineData("refresh shared skill sources", SkillReviewCommand.SharedSourceOperation.Refresh, null)]
        [InlineData("discover shared skill source 1", SkillReviewCommand.SharedSourceOperation.Discover, 1)]
        [InlineData("verify shared skill package 2147483647", SkillReviewCommand.SharedSourceOperation.Verify, 2147483647)]
        [InlineData("review shared skill source unregister 4", SkillReviewCommand.SharedSourceOperation.ReviewUnregister, 4)]
        [InlineData("confirm shared skill source unregister", SkillReviewCommand.SharedSourceOperation.ConfirmUnregister, null)]
        [InlineData("cancel shared skill source unregister", SkillReviewCommand.SharedSourceOperation.CancelUnregister, null)]
        public void SharedSourceCommandsBindOnlyExactOperationsAndCanonicalDisplayedNumbers(string phrase,
            SkillReviewCommand.SharedSourceOperation operation, int? number)
        {
            var parsed = SkillReviewCommand.Parse("Nova Prime, " + phrase.ToUpperInvariant(), "Nova Prime")!;
            parsed.SharedSourceAction.Should().Be(operation);
            parsed.Number.Should().Be(number);
            parsed.RuntimeAction.Should().BeNull();
            parsed.Surface.Should().BeNull();
            SharedSkillInvocationCommand.Parse("Nova Prime, " + phrase.ToUpperInvariant(), "Nova Prime").Should().BeNull();
        }

        [Theory]
        [InlineData("discover shared skill source ")]
        [InlineData("discover shared skill source 0")]
        [InlineData("discover shared skill source 01")]
        [InlineData("discover shared skill source -1")]
        [InlineData("discover shared skill source +1")]
        [InlineData("discover shared skill source 2147483648")]
        [InlineData("discover shared skill source 1 please")]
        [InlineData("discover shared skill source C:\\private")]
        [InlineData("discover shared skill source Test")]
        [InlineData("verify shared skill package 1.0")]
        [InlineData("verify shared skill package ١")]
        [InlineData("verify shared skill package 1\t")]
        [InlineData("review shared skill source unregister 2\0")]
        [InlineData("review shared skill source unregister")]
        [InlineData("review shared skill source unregister ")]
        [InlineData("refresh shared skill sources please")]
        [InlineData("confirm shared skill source unregister yes")]
        [InlineData("cancel shared skill source unregister 1")]
        public void MalformedSharedSourceCommandsNeverSelectOrConfirmAnOperation(string phrase)
        {
            SkillReviewCommand.Parse(phrase, "Kora")!.SharedSourceAction.Should().BeNull();
            SharedSkillInvocationCommand.Parse(phrase, "Kora").Should().BeNull();
        }

        [Theory]
        [InlineData("review shared skill concise-review")]
        [InlineData("review shared skill source unregisterOther")]
        [InlineData("review tool skill source unregister 1")]
        [InlineData("shared skill request unchanged")]
        [InlineData("shared skill target exact-id")]
        [InlineData("shared skill enable")]
        [InlineData("shared skill targets")]
        [InlineData("shared skill next targets")]
        [InlineData("shared skill review invocation")]
        [InlineData("shared skill confirm invocation")]
        [InlineData("shared skill close")]
        [InlineData("tool skill review tool revision")]
        [InlineData("tool skill mcp confirm answer")]
        public void ExistingSharedInvocationNamespaceRemainsDisjointInBothDirections(string phrase)
        {
            SharedSkillInvocationCommand.Parse("Nova Prime, " + phrase, "Nova Prime").Should().NotBeNull();
            SkillReviewCommand.Parse("Nova Prime, " + phrase, "Nova Prime").Should().BeNull();
        }

        [Theory]
        [InlineData("Read this exact source")]
        [InlineData("Authorize this exact hosted copy")]
        [InlineData("Retain and submit this one request")]
        [InlineData("Cancel selected hosted request")]
        [InlineData("Continue deletion")]
        [InlineData("Delete exact owned file")]
        [InlineData("Continue to separate save confirmation")]
        [InlineData("Save new skill")]
        [InlineData("Save")]
        [InlineData("Cancel customization review")]
        public void CustomizationReplyPhrasesRemainDisjointFromSharedSourceAndInvocationCommands(string phrase)
        {
            var input = "Nova Prime, " + phrase;
            Kora.Application.Definitions.CustomizationCommand.Parse(input, "Nova Prime")!.Operation.Should().Be("HostedDecision");
            SkillReviewCommand.Parse(input, "Nova Prime").Should().BeNull();
            SharedSkillInvocationCommand.Parse(input, "Nova Prime").Should().BeNull();
        }

        [Fact]
        public void SharedSourcePhrasesAreDisjointFromAllCurrentFixedDiscoveryAndSessionFamilies()
        {
            var added = SkillReviewCommand.FixedPhrases.Concat(SkillReviewCommand.DiscoveryPhrases)
                .Where(phrase => SkillReviewCommand.Parse(phrase, "Kora")!.SharedSourceAction is not null).ToArray();
            var inventory = typeof(SessionCommand).Assembly.GetTypes().Concat(typeof(SkillReviewCommand).Assembly.GetTypes())
                .Where(type => type != typeof(SkillReviewCommand))
                .Select(type => (Type: type, Phrases: PhraseProperties
                    .SelectMany(name => type.GetProperty(name, System.Reflection.BindingFlags.Public
                        | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)?.GetValue(null)
                        as IEnumerable<string> ?? []))).ToArray();
            inventory.SelectMany(entry => entry.Phrases).Should().Contain(SessionCommand.DiscoveryPhrases)
                .And.Contain(NamedSkillCommand.FixedPhrases);
            inventory.Select(entry => entry.Type).Should().Contain(typeof(Kora.Core.Context.PreparedLocalSearchCommand))
                .And.Contain(typeof(GrantVoiceCommand))
                .And.Contain(typeof(Kora.Application.KnowledgeSources.KnowledgeSourceLinkVoiceCommand))
                .And.Contain(typeof(Kora.Application.KnowledgeSources.KnowledgeSourceQuestionVoiceCommand))
                .And.Contain(typeof(WorkspaceSurfaceCommand));
            foreach (var (type, phrases) in inventory)
            {
                var parser = type.GetMethod("Parse", [typeof(string), typeof(string)]);
                if (type == typeof(Kora.Core.Context.LocalFileCommand)
                    || type == typeof(Kora.Core.Context.ClipboardCommand)
                    || type == typeof(Kora.Core.Context.PickerOpenerCommand))
                { parser = type.GetMethod("Parse", [typeof(string)]); }
                foreach (var existing in phrases)
                {
                    SkillReviewCommand.Parse(existing, "Kora")?.SharedSourceAction.Should().BeNull(type.FullName + ": " + existing);
                    foreach (var phrase in added)
                    {
                        existing.StartsWith(phrase, StringComparison.OrdinalIgnoreCase).Should().BeFalse(type.FullName + ": " + existing);
                        phrase.StartsWith(existing, StringComparison.OrdinalIgnoreCase).Should().BeFalse(type.FullName + ": " + existing);
                    }
                }
                if (parser is null || !phrases.Any() && !type.Name.EndsWith("Command", StringComparison.Ordinal)
                    && !type.Name.EndsWith("CommandParser", StringComparison.Ordinal)) { continue; }
                foreach (var phrase in added)
                {
                    parser.Invoke(null, parser.GetParameters().Length == 1 ? [phrase] : [phrase, "Kora"])
                        .Should().BeNull(type.FullName + ": " + phrase);
                }
            }
            foreach (var phrase in SkillReviewCommand.FixedPhrases.Where(phrase => phrase.Contains("runtime", StringComparison.Ordinal)))
            { SkillReviewCommand.Parse(phrase, "Kora")!.SharedSourceAction.Should().BeNull(); }
            foreach (var phrase in added)
            {
                SessionCommand.Parse(phrase, "Kora").Should().BeNull();
                SharedSkillInvocationCommand.Parse(phrase, "Kora").Should().BeNull();
                Kora.Application.Configuration.NaturalAppearanceCommand.Parse(phrase, "Kora").Should().BeNull();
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

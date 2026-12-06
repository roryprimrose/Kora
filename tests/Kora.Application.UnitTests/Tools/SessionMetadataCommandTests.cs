using AwesomeAssertions;
using Kora.Application.Tools;
using Kora.Core.Tools;
using Kora.Core.Storage;
using System.Globalization;

namespace Kora.Application.UnitTests.Tools;

public sealed class SessionMetadataCommandTests
{
    [Fact]
    public void Original_question_and_exact_ids_are_preserved_and_bad_grammar_never_becomes_a_generic_request()
    {
        var command = SessionMetadataCommand.Parse(
            "Kora, review session metadata 10000000-0000-0000-0000-000000000001 for 10000000-0000-0000-0000-000000000002: What work and observed expiry?", "Kora");
        command!.Error.Should().BeNull();
        command.Question.Should().Be("What work and observed expiry?");
        command.Subject.Should().EndWith("001");
        command.Caller.Should().EndWith("002");
        SessionMetadataCommand.Parse("review session metadata", "Kora")!.Error.Should().NotBeNull();
        SessionMetadataCommand.Parse("review session metadata bad for bad: q", "Kora")!.Error.Should().NotBeNull();
        SessionMetadataCommand.Parse("ordinary", "Kora").Should().BeNull();
    }

    [Theory]
    [InlineData("10000000-0000-0000-0000-000000000001 for caller: question")]
    [InlineData("10000000-0000-0000-0000-000000000001 for 10000000-0000-0000-0000-000000000002: ")]
    [InlineData("10000000-0000-0000-0000-000000000001 for 10000000-0000-0000-0000-000000000002")]
    public void Malformed_caller_or_missing_question_remains_an_explicit_command_error(string input)
    {
        var command = SessionMetadataCommand.Parse("review session metadata " + input, "Kora");
        command.Should().NotBeNull();
        command.Error.Should().NotBeNullOrWhiteSpace();
        command.Subject.Should().BeEmpty();
        command.Caller.Should().BeEmpty();
        command.Question.Should().BeEmpty();
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("Subject notes", "Caller notes")]
    public void DisclosureReadbackContainsOnlyNamesScopeAndBoundDisclosureExpiry(string? subjectName, string? callerName)
    {
        var snapshot = new SessionMetadataSnapshot("10000000-0000-0000-0000-000000000001", subjectName, false,
            SessionWorkOverviewAvailability.ReadUnavailable, null, null, null, null, null, null, null, null,
            new DateTimeOffset(2031, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var original = new SessionMetadataReview("PRIVATE_QUESTION", snapshot);
        original.Invoking(review => review.VoiceReadback(callerName)).Should().Throw<InvalidOperationException>();
        var expiry = new DateTimeOffset(2032, 12, 1, 16, 17, 18, TimeSpan.Zero);
        var bound = original.WithExpiry(expiry);
        original.ExpiresAt.Should().BeNull("binding must not mutate an earlier review");
        bound.ExpiresAt.Should().Be(expiry);
        bound.Snapshot.Should().BeSameAs(snapshot);
        bound.OriginalQuestion.Should().Be("PRIVATE_QUESTION");
        bound.VoiceReadback(callerName).Should().Contain(subjectName ?? "unnamed conversation")
            .And.Contain(callerName ?? "unnamed conversation")
            .And.Contain("one LOCAL disclosure of a content-free snapshot (state, work counts, pending questions)")
            .And.Contain(expiry.ToLocalTime().ToString("h:mm:ss tt 'on' d MMMM yyyy", CultureInfo.CurrentCulture))
            .And.NotContain("PRIVATE_QUESTION").And.NotContain("2031").And.NotContain(snapshot.SessionId)
            .And.NotContain("ReadUnavailable");
    }

    [Fact]
    public void DisclosureReplyPhrasesDoNotCollideWithTheActualCurrentFixedPhraseInventory()
    {
        var properties = typeof(Kora.Core.Commands.SessionCommand).Assembly.GetTypes()
            .Concat(typeof(Kora.Application.ViewModels.MainViewModel).Assembly.GetTypes())
            .Select(type => type.GetProperty("FixedPhrases", System.Reflection.BindingFlags.Public
                | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static))
            .Where(property => property is not null && typeof(IEnumerable<string>).IsAssignableFrom(property.PropertyType))
            .ToArray();
        properties.Select(property => property!.DeclaringType).Should().Contain(typeof(Kora.Application.Skills.NamedSkillCommand));
        var phrases = properties.SelectMany(property => (IEnumerable<string>)property!.GetValue(null)!)
            .Concat(Kora.Core.Commands.SessionCommand.DiscoveryPhrases)
            .Concat(Kora.Application.Skills.SkillReviewCommand.DiscoveryPhrases)
            .Concat(Kora.Application.KnowledgeSources.KnowledgeSourceManageCommand.DiscoveryPhrases)
            .Concat(["session retention policy review archive 2 delete 30", "session retention policy confirm",
                "session retention policy cancel", "Read this exact source", "Authorize this exact hosted copy",
                "Retain and submit this one request", "Cancel selected hosted request", "Continue deletion",
                "Delete exact owned file", "Continue to separate save confirmation", "Save new skill", "Save",
                "Cancel customization review", "save skill adaptation", "delete selected owned definition"]).ToArray();
        phrases.Should().Contain("skill confirm invocation").And.Contain("skill close");
        phrases.Should().Contain("owned skill confirm publish").And.Contain("owned skill confirm rename")
            .And.Contain("source turn off").And.Contain("source remove").And.Contain("source manage confirm");
        phrases.Should().Contain("confirm shared skill source unregister").And.Contain("cancel shared skill source unregister")
            .And.Contain("discover shared skill source 1").And.Contain("verify shared skill package 1")
            .And.Contain("review shared skill source unregister 1");
        foreach (var existing in phrases)
        {
            foreach (var reply in new[] { SessionMetadataCommand.ConfirmPhrase, SessionMetadataCommand.CancelPhrase })
            {
                reply.StartsWith(existing, StringComparison.OrdinalIgnoreCase).Should().BeFalse(existing);
                existing.StartsWith(reply, StringComparison.OrdinalIgnoreCase).Should().BeFalse(existing);
                SessionMetadataCommand.Parse(reply, "Kora").Should().BeNull("reply grammar belongs only to the owned capture");
                Kora.Application.Skills.NamedSkillCommand.Parse(reply, "Kora").Should().BeNull();
                Kora.Core.Commands.SessionCommand.Parse(reply, "Kora").Should().BeNull();
                Kora.Application.Skills.OwnedSkillAuthoringCommand.Parse(reply, "Kora").Should().BeNull();
                Kora.Application.Definitions.CustomizationCommand.Parse(reply, "Kora").Should().BeNull();
                Kora.Application.KnowledgeSources.KnowledgeSourceManageCommand.Parse(reply, "Kora").Should().BeNull();
                Kora.Application.Skills.SkillReviewCommand.Parse(reply, "Kora").Should().BeNull();
            }
        }
    }
}

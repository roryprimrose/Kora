using System.Collections.Immutable;

using AwesomeAssertions;

using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;

namespace Kora.Core.UnitTests.Conversation;

public sealed class ConversationPathTests
{
    private static readonly HostId<SessionIdentity> Session = new(Guid.NewGuid());
    private static ConversationMessageReference Message(long sequence) =>
        new(new(new(Guid.NewGuid()), Session, new(Guid.NewGuid()), RequestOrigin.LocalUi), new(1), sequence, 3);
    private static ConversationPathSnapshot Snapshot(ConversationMessageReference[] messages, params ConversationRetryLink[] links) =>
        new(new(Session, new(1), messages.Length, messages.Sum(message => message.Revision), links.Length, 0),
            [.. messages], [.. links]);
    private static ConversationRetryLink Retry(ConversationMessageReference attempt, ConversationMessageReference source,
        ConversationMessageReference? parent, int before) =>
        new(attempt.Request, attempt.Generation, attempt.Sequence, source, parent, new(Session, new(1), before, before * 3, 0, 0));

    [Fact]
    public void HistoricalRetryAndNormalAppendPreservePhysicalReferencesAndUseOnlyTheNewActivePrefix()
    {
        var messages = Enumerable.Range(1, 5).Select(index => Message(index)).ToArray();
        var path = Snapshot(messages, Retry(messages[3], messages[1], messages[0], 3));
        path.Active.Should().Equal(messages[0], messages[3], messages[4]);
        path.Retired(messages[1].Request).Should().BeTrue();
        path.Retired(messages[2].Request).Should().BeTrue();
        path.Messages.Should().Equal(messages);
    }

    [Fact]
    public void RepeatedRewindUsesThePreviousActiveAncestorRatherThanPhysicalSequenceMinusOne()
    {
        var messages = Enumerable.Range(1, 7).Select(index => Message(index)).ToArray();
        var links = new[]
        {
            Retry(messages[3], messages[1], messages[0], 3),
            Retry(messages[5], messages[3], messages[0], 5),
            Retry(messages[6], messages[0], null, 6),
        };
        var path = Snapshot(messages, links);
        path.Active.Should().Equal(messages[6]);
        path.Retired(messages[1].Request).Should().BeTrue("a previously retired attempt stays classified after another rewind");
        path.Retired(messages[5].Request).Should().BeTrue();
    }

    [Theory]
    [InlineData("source")]
    [InlineData("parent")]
    [InlineData("head")]
    [InlineData("foreign")]
    [InlineData("duplicate")]
    public void InvalidGraphCannotFallBackToLinearHistory(string fault)
    {
        var messages = Enumerable.Range(1, 3).Select(index => Message(index)).ToArray();
        var link = Retry(messages[2], messages[1], messages[0], 2);
        if (fault is "source") { link = link with { Source = messages[2] }; }
        if (fault is "parent") { link = link with { PrefixTail = null }; }
        if (fault is "head") { link = link with { Before = link.Before with { MessageRevision = 1 } }; }
        if (fault is "foreign") { messages[0] = messages[0] with { Request = HostRequest.Create(RequestOrigin.LocalUi) }; }
        var path = Snapshot(messages, fault is "duplicate" ? [link, link] : [link]);
        path.Invoking(value => _ = value.Active).Should().Throw<InvalidDataException>();
    }

    [Theory]
    [InlineData("generation")]
    [InlineData("messages")]
    [InlineData("links")]
    [InlineData("null-message")]
    [InlineData("negative-ceiling")]
    [InlineData("large-ceiling")]
    [InlineData("count")]
    [InlineData("revision")]
    [InlineData("retry-revision")]
    [InlineData("negative-kora")]
    [InlineData("large-kora")]
    [InlineData("too-many-links")]
    [InlineData("null-link")]
    [InlineData("sequence")]
    [InlineData("future-generation")]
    [InlineData("duplicate-request")]
    [InlineData("duplicate-id")]
    [InlineData("dangling-low")]
    [InlineData("dangling-high")]
    public void InvalidCompleteSnapshotCannotHideMissingOrForeignPhysicalRecords(string fault)
    {
        var messages = Enumerable.Range(1, 3).Select(index => Message(index)).ToArray();
        var path = Snapshot(messages);
        var link = Retry(messages[2], messages[1], messages[0], 2);
        path = fault switch
        {
            "generation" => path with { Head = path.Head with { Generation = default } },
            "messages" => path with { Messages = default },
            "links" => path with { Links = default },
            "null-message" => path with { Messages = path.Messages.SetItem(0, null!) },
            "negative-ceiling" => path with { Head = path.Head with { Ceiling = -1 } },
            "large-ceiling" => path with { Head = path.Head with { Ceiling = ConversationText.MaximumSessionMessages + 1 } },
            "count" => path with { Head = path.Head with { Ceiling = 2 } },
            "revision" => path with { Head = path.Head with { MessageRevision = 1 } },
            "retry-revision" => path with { Head = path.Head with { RetryRevision = -1 } },
            "negative-kora" => path with { Head = path.Head with { KoraCeiling = -1 } },
            "large-kora" => path with { Head = path.Head with { KoraCeiling = KoraConversationEntry.MaximumSessionEntries + 1 } },
            "too-many-links" => path with { Links = [link, link, link, link] },
            "null-link" => path with { Links = [null!] },
            "sequence" => path with { Messages = path.Messages.SetItem(1, messages[1] with { Sequence = 1 }) },
            "future-generation" => path with { Messages = path.Messages.SetItem(0, messages[0] with { Generation = new(2) }) },
            "duplicate-request" => path with { Messages = path.Messages.SetItem(1, messages[1] with { Request = messages[0].Request }) },
            "duplicate-id" => path with
            { Messages = path.Messages.SetItem(1, messages[1] with
                { Request = new(messages[0].Request.RequestId, messages[1].Request.SessionId, messages[1].Request.TaskId, messages[1].Request.Origin) }) },
            "dangling-low" => path with { Links = [link with { Sequence = 0 }] },
            _ => path with { Links = [link with { Sequence = 4 }] },
        };
        path.Invoking(value => _ = value.Active).Should().Throw<InvalidDataException>();
    }

    [Theory]
    [InlineData("attempt")]
    [InlineData("generation")]
    [InlineData("session")]
    [InlineData("before-generation")]
    [InlineData("ceiling")]
    [InlineData("empty-revision")]
    [InlineData("future-source")]
    [InlineData("unknown-source")]
    public void RetryCannotSubstituteTheReviewedAttemptSourceOrPrefix(string fault)
    {
        var messages = Enumerable.Range(1, 3).Select(index => Message(index)).ToArray();
        var link = Retry(messages[2], messages[1], messages[0], 2);
        link = fault switch
        {
            "attempt" => link with { Attempt = messages[0].Request },
            "generation" => link with { Generation = new(2) },
            "session" => link with { Before = link.Before with { Session = new(Guid.NewGuid()) } },
            "before-generation" => link with { Before = link.Before with { Generation = new(2) } },
            "ceiling" => link with { Before = link.Before with { Ceiling = 1 } },
            "empty-revision" => link with { Before = link.Before with { MessageRevision = 0 } },
            "future-source" => link with { Source = messages[2] },
            _ => link with { Source = Message(1) },
        };
        Snapshot(messages, link).Invoking(value => _ = value.Active).Should().Throw<InvalidDataException>();
    }

    [Theory]
    [InlineData("request")]
    [InlineData("invocation")]
    [InlineData("origin")]
    [InlineData("generation")]
    [InlineData("sequence-low")]
    [InlineData("sequence-high")]
    [InlineData("revision-low")]
    [InlineData("revision-high")]
    public void ExactMessageReferencesRejectUnadmittedProducerAndRevisionShapes(string fault)
    {
        var valid = Message(1);
        var invalid = fault switch
        {
            "request" => valid with { Request = null! },
            "invocation" => valid with
                { Request = new(valid.Request.RequestId, valid.Request.SessionId, valid.Request.TaskId, valid.Request.Origin, new(Guid.NewGuid())) },
            "origin" => valid with { Request = new(valid.Request.RequestId, valid.Request.SessionId, valid.Request.TaskId, RequestOrigin.HostSystem) },
            "generation" => valid with { Generation = default },
            "sequence-low" => valid with { Sequence = 0 },
            "sequence-high" => valid with { Sequence = ConversationText.MaximumSessionMessages + 1 },
            "revision-low" => valid with { Revision = 0 },
            _ => valid with { Revision = 4 },
        };
        invalid.Invoking(value => value.Validate()).Should().Throw<InvalidDataException>();
        (valid with { Request = new(valid.Request.RequestId, valid.Request.SessionId, valid.Request.TaskId, RequestOrigin.ActivatedVoice) }).Validate();
    }

    [Fact]
    public void ActiveProjectionExcludesARetiredMessageWithoutChangingItsReference()
    {
        var messages = Enumerable.Range(1, 3).Select(index => Message(index)).ToArray();
        var path = Snapshot(messages, Retry(messages[2], messages[1], messages[0], 2));
        var reference = messages[1];
        var retired = new ConversationMessage(reference.Request, reference.Generation, reference.Sequence, reference.Revision,
            DateTimeOffset.UnixEpoch, "retained original", ModelTurnOutcome.TimedOut, ModelTurnReason.DeadlineExceeded)
        {
            Version = 2, Execution = new(new(Guid.NewGuid()), reference.Request, ModelProviderSelection.OllamaCandidate),
            ExecutionMetadataRevision = 0,
        };
        retired.Validate();
        path.IsActive(retired).Should().BeFalse();
        ConversationMessageReference.From(retired).Should().Be(reference);
    }

    [Fact]
    public void InactiveAttemptsStillCountAgainstThePhysicalQuota()
    {
        var messages = Enumerable.Range(1, ConversationText.MaximumSessionMessages + 1).Select(index => Message(index)).ToArray();
        var path = Snapshot(messages, Retry(messages[^1], messages[0], null, messages.Length - 1));
        path.Invoking(value => _ = value.Active).Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void LocalPathContextSupportsEmptyFirstPrefixAndRejectsOversizedRequiredPrompt()
    {
        var request = HostRequest.Create(RequestOrigin.LocalUi);
        var now = DateTimeOffset.UnixEpoch;
        var context = LocalConversationPathContext.Create(request, "original prompt", [], now, now.AddSeconds(15), ModelToolMode.None);
        context.UserRequest.Should().Be("original prompt");
        context.Evidence.Should().BeEmpty();
        var invalid = () => LocalConversationPathContext.Create(request, new string('x', 4097), [],
            now, now.AddSeconds(15), ModelToolMode.None);
        invalid.Should().Throw<InvalidDataException>();
    }

    [Theory]
    [InlineData(ModelToolMode.ReadOnly, false)]
    [InlineData(ModelToolMode.InteractiveConversation, true)]
    [InlineData(ModelToolMode.None, true)]
    [InlineData(ModelToolMode.InteractiveConversation, false)]
    public void LocalPathGuidanceKeepsTheExactModeAndDoesNotGrantTools(ModelToolMode mode, bool guidance)
    {
        var request = HostRequest.Create(RequestOrigin.LocalUi);
        var instruction = guidance ? new ModelContextEvidence(new(Guid.NewGuid()), request, new(1),
            "reviewed guidance", ModelEvidenceDisclosure.LocalOnly) : null;
        var create = () => LocalConversationPathContext.Create(request, "original prompt", [],
            DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddSeconds(15), mode, instruction: instruction);
        if (mode == ModelToolMode.ReadOnly || guidance && mode != ModelToolMode.None)
        { create.Should().Throw<InvalidDataException>(); }
        else
        {
            var context = create();
            context.Evidence.Should().HaveCount(guidance ? 1 : 0);
            context.ToolMode.Should().Be(mode);
        }
    }
}

using AwesomeAssertions;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

using Kora.Core.Conversation;
using Kora.Core.Hosting;

namespace Kora.Core.UnitTests.Conversation;

public sealed class KoraConversationEntryTests
{
    private static readonly DateTimeOffset Submitted = new(2026, 11, 28, 1, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ContentEntryKeepsTheExactCommandAndReplyAtItsSubmittedPosition()
    {
        var admission = Admission();
        var entry = KoraConversationEntry.Create(admission, 3, Submitted.AddSeconds(2), KoraEntryRetention.Content,
            KoraEntryOutcome.Information, "Kora version", "Kora 1.2.3");
        entry.Request.Should().Be(admission.Request);
        entry.Generation.Should().Be(admission.Generation);
        entry.AfterMessageSequence.Should().Be(4);
        entry.Command.Should().Be("Kora, what version are you running");
        entry.Title.Should().Be("Kora version");
        entry.Body.Should().Be("Kora 1.2.3");
    }

    [Fact]
    public void SpokenCommandEntryIsAcceptedForTheCurrentChat()
    {
        var admission = Admission() with { Request = Request(RequestOrigin.ActivatedVoice), Command = "what version are you running" };
        admission.Validate();
        KoraConversationEntry.Create(admission, 1, Submitted, KoraEntryRetention.Content, KoraEntryOutcome.Information,
            "Kora version", "Kora 1.2.3").Request.Origin.Should().Be(RequestOrigin.ActivatedVoice);
    }

    [Fact]
    public void MarkerKeepsNoReplyContent()
    {
        var entry = KoraConversationEntry.Create(Admission(), 1, Submitted, KoraEntryRetention.Marker,
            KoraEntryOutcome.Failure, "Clipboard: private text", "private text");
        entry.Title.Should().Be(KoraConversationEntry.MarkerTitle);
        entry.Body.Should().Be(KoraConversationEntry.MarkerBody);
    }

    [Fact]
    public void ContentKeepsInertSettingsLinksWithoutRetainingCallerMutation()
    {
        var links = new List<SettingsLink> { new("Review microphone", "settings.speech-audio.input.device") };
        var entry = KoraConversationEntry.Create(Admission(), 1, Submitted, KoraEntryRetention.Content,
            KoraEntryOutcome.Information, "Microphone not found", "Connect a microphone.", links);
        links.Clear();
        var restored = JsonSerializer.Deserialize<KoraConversationEntry>(JsonSerializer.Serialize(entry))!;
        restored.Validate();
        restored.SettingsLinks.Should().Equal(new SettingsLink("Review microphone", "settings.speech-audio.input.device"));
        restored.Request.Should().Be(entry.Request);
        restored.Should().Be(entry, "codec readback must compare the retained link values, not collection identity");
        restored.GetHashCode().Should().Be(entry.GetHashCode());
        entry.Equals(entry with { }).Should().BeTrue();
        entry.Equals(null).Should().BeFalse();
    }

    [Theory]
    [InlineData("request")]
    [InlineData("generation")]
    [InlineData("sequence")]
    [InlineData("position")]
    [InlineData("submitted")]
    [InlineData("completed")]
    [InlineData("retention")]
    [InlineData("outcome")]
    [InlineData("version")]
    [InlineData("command")]
    [InlineData("title")]
    [InlineData("body")]
    [InlineData("destination")]
    [InlineData("label")]
    [InlineData("null-links")]
    public void ReadbackEqualityDetectsChangedEntryOrRecoveryMetadata(string changed)
    {
        var entry = KoraConversationEntry.Create(Admission(), 1, Submitted, KoraEntryRetention.Content,
            KoraEntryOutcome.Information, "Title", "Body", [new("Open Readiness", "settings.readiness")]);
        var different = changed switch
        {
            "request" => entry with { Request = Request(RequestOrigin.LocalUi) },
            "generation" => entry with { Generation = new(3) },
            "sequence" => entry with { Sequence = 2 },
            "position" => entry with { AfterMessageSequence = 5 },
            "submitted" => entry with { SubmittedAt = Submitted.AddSeconds(1) },
            "completed" => entry with { CompletedAt = Submitted.AddSeconds(1) },
            "retention" => entry with { Retention = KoraEntryRetention.Marker },
            "outcome" => entry with { Outcome = KoraEntryOutcome.Failure },
            "version" => entry with { Version = 2 },
            "command" => entry with { Command = "show status" },
            "title" => entry with { Title = "Other title" },
            "body" => entry with { Body = "Other body" },
            "destination" => entry with { SettingsLinks = [new("Open Readiness", "settings.providers")] },
            "label" => entry with { SettingsLinks = [new("Review setup", "settings.readiness")] },
            _ => entry with { SettingsLinks = null! },
        };
        entry.Equals(different).Should().BeFalse();
        different.Equals(entry).Should().BeFalse();
    }

    [Fact]
    public void MarkerDoesNotRetainLinkLabelsOrDestinations()
    {
        var entry = KoraConversationEntry.Create(Admission(), 1, Submitted, KoraEntryRetention.Marker,
            KoraEntryOutcome.Failure, "Private title", "Private body",
            [new("Private recovery label", "settings.readiness")]);
        entry.SettingsLinks.Should().BeEmpty();
        JsonSerializer.Serialize(entry).Should().NotContain("Private recovery label").And.NotContain("settings.readiness");
    }

    [Fact]
    public void EmptyLinkMetadataPreservesLegacyEncodingAndTheExactStorageBound()
    {
        var options = new JsonSerializerOptions
        {
            TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { KoraConversationEntry.ConfigureSerialization } },
        };
        var empty = KoraConversationEntry.Create(Admission(), 1, Submitted, KoraEntryRetention.Content,
            KoraEntryOutcome.Information, new string('\u4e2d', 2000), string.Empty);
        JsonSerializer.Serialize(empty, options).Should().NotContain("SettingsLinks");
        var available = KoraConversationEntry.MaximumStorageUtf8Bytes - JsonSerializer.SerializeToUtf8Bytes(empty, options).Length;
        var atLimit = empty with { Body = new string('\u4e2d', available / 6) + new string('x', available % 6) };
        JsonSerializer.SerializeToUtf8Bytes(atLimit, options).Length.Should().Be(KoraConversationEntry.MaximumStorageUtf8Bytes);
        atLimit.Invoking(value => value.Validate()).Should().NotThrow();
        (atLimit with { Body = atLimit.Body + "x" }).Invoking(value => value.Validate())
            .Should().Throw<InvalidDataException>().WithMessage("*32768*");
        FluentActions.Invoking(() => KoraConversationEntry.ConfigureSerialization(null!)).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void ExplicitlyNullLinkMetadataIsNotReinterpretedAsLegacyAbsence()
    {
        var options = new JsonSerializerOptions
        {
            TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { KoraConversationEntry.ConfigureSerialization } },
        };
        var entry = KoraConversationEntry.Create(Admission(), 1, Submitted, KoraEntryRetention.Content,
            KoraEntryOutcome.Information, "Title", "Body") with { SettingsLinks = null! };
        var json = JsonSerializer.Serialize(entry, options);
        json.Should().Contain("\"SettingsLinks\":null");
        var restored = JsonSerializer.Deserialize<KoraConversationEntry>(json, options)!;
        restored.Invoking(value => value.Validate()).Should().Throw<InvalidDataException>();
    }

    [Theory]
    [InlineData("null-links")]
    [InlineData("null-link")]
    [InlineData("null-label")]
    [InlineData("blank-label")]
    [InlineData("invalid-path")]
    [InlineData("marker-links")]
    public void InvalidRetainedLinksAreRejectedRatherThanReinterpreted(string fault)
    {
        var entry = KoraConversationEntry.Create(Admission(), 1, Submitted,
            string.Equals(fault, "marker-links", StringComparison.Ordinal) ? KoraEntryRetention.Marker : KoraEntryRetention.Content,
            KoraEntryOutcome.Information, "Title", "Body");
        entry = fault switch
        {
            "null-links" => entry with { SettingsLinks = null! },
            "null-link" => entry with { SettingsLinks = [null!] },
            "null-label" => entry with { SettingsLinks = [new(null!, "settings.readiness")] },
            "blank-label" => entry with { SettingsLinks = [new(" ", "settings.readiness")] },
            "invalid-path" => entry with { SettingsLinks = [new("Review microphone", "speech.input")] },
            _ => entry with { SettingsLinks = [new("Review Readiness", "settings.readiness")] },
        };
        entry.Invoking(value => value.Validate()).Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void ContentBodyMayBeEmptyButTitleMayNot()
    {
        KoraConversationEntry.Create(Admission(), 1, Submitted, KoraEntryRetention.Content,
            KoraEntryOutcome.Information, "Done", string.Empty).Body.Should().BeEmpty();
        FluentActions.Invoking(() => KoraConversationEntry.Create(Admission(), 1, Submitted, KoraEntryRetention.Content,
            KoraEntryOutcome.Information, " ", "body")).Should().Throw<InvalidDataException>();
    }

    [Theory]
    [InlineData("sequence-zero")]
    [InlineData("sequence-over")]
    [InlineData("completed-before")]
    [InlineData("completed-offset")]
    [InlineData("retention")]
    [InlineData("outcome")]
    [InlineData("marker-title")]
    [InlineData("marker-body")]
    [InlineData("version")]
    [InlineData("system")]
    [InlineData("invocation")]
    [InlineData("generation")]
    [InlineData("anchor")]
    [InlineData("anchor-negative")]
    [InlineData("submitted-offset")]
    [InlineData("null-request")]
    [InlineData("null-command")]
    [InlineData("null-body")]
    [InlineData("null-title")]
    public void InvalidEntriesAreRejected(string fault)
    {
        var valid = KoraConversationEntry.Create(Admission(), 1, Submitted, KoraEntryRetention.Content,
            KoraEntryOutcome.Information, "Title", "Body");
        var marker = KoraConversationEntry.Create(Admission(), 1, Submitted, KoraEntryRetention.Marker,
            KoraEntryOutcome.Information, "Title", "Body");
        var entry = fault switch
        {
            "sequence-zero" => valid with { Sequence = 0 },
            "sequence-over" => valid with { Sequence = KoraConversationEntry.MaximumSessionEntries + 1 },
            "completed-before" => valid with { CompletedAt = Submitted.AddSeconds(-1) },
            "completed-offset" => valid with { CompletedAt = new DateTimeOffset(Submitted.DateTime, TimeSpan.FromHours(11)) },
            "retention" => valid with { Retention = (KoraEntryRetention)9 },
            "outcome" => valid with { Outcome = (KoraEntryOutcome)9 },
            "marker-title" => marker with { Title = "Other" },
            "marker-body" => marker with { Body = "Other" },
            "version" => valid with { Version = 2 },
            "system" => valid with { Request = Request(RequestOrigin.HostSystem) },
            "invocation" => valid with { Request = Request(RequestOrigin.LocalUi, new(Guid.NewGuid())) },
            "generation" => valid with { Generation = default },
            "anchor" => valid with { AfterMessageSequence = ConversationText.MaximumSessionMessages + 1 },
            "anchor-negative" => valid with { AfterMessageSequence = -1 },
            "submitted-offset" => valid with { SubmittedAt = new DateTimeOffset(Submitted.DateTime, TimeSpan.FromHours(1)) },
            "null-request" => valid with { Request = null! },
            "null-command" => valid with { Command = null! },
            "null-body" => valid with { Body = null! },
            _ => valid with { Title = null! },
        };
        entry.Invoking(value => value.Validate()).Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void CredentialLikeReplyIsNeverRetained() =>
        FluentActions.Invoking(() => KoraConversationEntry.Create(Admission(), 1, Submitted, KoraEntryRetention.Content,
            KoraEntryOutcome.Information, "Key", "-----BEGIN PRIVATE KEY-----\n" + new string('A', 64) + "\n-----END PRIVATE KEY-----"))
            .Should().Throw<ConversationCredentialException>();

    [Fact]
    public void OversizedEntryIsRejectedWhole() =>
        FluentActions.Invoking(() => KoraConversationEntry.Create(Admission(), 1, Submitted, KoraEntryRetention.Content,
            KoraEntryOutcome.Information, new string('\u4e2d', 4000), new string('\u4e2d', 4000)))
            .Should().Throw<InvalidDataException>().WithMessage("*32768*");

    [Theory]
    [InlineData("system")]
    [InlineData("invocation")]
    [InlineData("generation")]
    [InlineData("metadata")]
    [InlineData("anchor-negative")]
    [InlineData("anchor-over")]
    [InlineData("offset")]
    [InlineData("blank")]
    [InlineData("null-request")]
    [InlineData("null")]
    public void InvalidAdmissionsAreRejected(string fault)
    {
        var valid = Admission();
        var admission = fault switch
        {
            "system" => valid with { Request = Request(RequestOrigin.HostSystem) },
            "invocation" => valid with { Request = Request(RequestOrigin.LocalUi, new(Guid.NewGuid())) },
            "generation" => valid with { Generation = default },
            "metadata" => valid with { MetadataRevision = -1 },
            "anchor-negative" => valid with { AfterMessageSequence = -1 },
            "anchor-over" => valid with { AfterMessageSequence = ConversationText.MaximumSessionMessages + 1 },
            "offset" => valid with { SubmittedAt = new DateTimeOffset(Submitted.DateTime, TimeSpan.FromHours(1)) },
            "blank" => valid with { Command = "  " },
            "null-request" => valid with { Request = null! },
            _ => valid with { Command = null! },
        };
        admission.Invoking(value => value.Validate()).Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void CreateRequiresAnAdmission() =>
        FluentActions.Invoking(() => KoraConversationEntry.Create(null!, 1, Submitted, KoraEntryRetention.Marker,
            KoraEntryOutcome.Information, "t", "b")).Should().Throw<ArgumentNullException>();

    [Fact]
    public void CapacityExceptionExplainsThatNothingRan() =>
        new KoraEntryCapacityException().Message.Should().Contain("nothing was run");

    private static KoraEntryAdmission Admission() =>
        new(Request(RequestOrigin.LocalUi), new(2), 5, 4, Submitted, "Kora, what version are you running");

    private static HostRequest Request(RequestOrigin origin, HostId<InvocationIdentity>? invocation = null) =>
        new(new(Guid.NewGuid()), new(Guid.NewGuid()), new(Guid.NewGuid()), origin, invocation);
}

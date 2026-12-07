using AwesomeAssertions;

using Kora.Core.Conversation;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;
using Kora.Windows.Storage;

namespace Kora.Windows.IntegrationTests.Storage;

public sealed class WindowsSqliteKoraEntryTests
{
    [Fact]
    public async Task SettingsLinksSurviveReadbackAndRestartButNeverEnterAuditOrMarkers()
    {
        using var f = await Initialize();
        SettingsLink[] links = [new("Review microphone", "settings.speech-audio.input.device")];
        var entry = await Retain(f, "show microphone", KoraEntryRetention.Content, "Microphone unavailable",
            "Choose another microphone.", settingsLinks: links);
        entry.SettingsLinks.Should().Equal(links);
        var marker = await Retain(f, "show readiness", KoraEntryRetention.Marker, "Private title", "Private body",
            settingsLinks: links);
        marker.SettingsLinks.Should().BeEmpty();
        HostInteractionCodec.Encode(marker).Should().NotContain("SettingsLinks",
            "entries without links must keep their original canonical persisted encoding");
        WindowsSqliteConversationTests.AuditText(f).Should().NotContain("Review microphone")
            .And.NotContain("settings.speech-audio.input.device").And.NotContain("Choose another microphone.");
        f.Reopen();
        await f.Store.InitializeAsync(f.Token);
        (await f.Store.ReadKoraEntriesAsync(f.Request.SessionId, f.Token)).Should().Equal(entry, marker);
    }

    [Fact]
    public async Task InvalidSettingsLinkIsRejectedBeforeAnyAuditOrEntry()
    {
        using var f = await Initialize();
        var request = WindowsSqliteConversationTests.Fresh(f.Request.SessionId);
        using var root = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
        var admission = await f.Store.AdmitKoraEntryAsync(request,
            await f.Store.ReadMetadataAsync(f.Request.SessionId, f.Token), "show readiness", f.Token);
        await f.Store.RecordControlIntentAsync(request, f.Token);
        var audits = f.Count("security_audit_events");
        var tasks = f.Count("host_tasks");
        await FluentActions.Awaiting(() => f.Store.RetainKoraEntryAsync(admission, KoraEntryRetention.Content,
                KoraEntryOutcome.Information, "Setup needed", "Review setup.", static () => true, f.Token,
                [new("Open setup", "legacy.readiness")]).AsTask())
            .Should().ThrowAsync<InvalidDataException>();
        f.Count("security_audit_events").Should().Be(audits);
        f.Count("host_tasks").Should().Be(tasks);
        f.Count("conversation_kora_entries").Should().Be(0);
    }

    [Fact]
    public async Task EntriesKeepTheirChatPositionAreAuditedWithoutContentAndSurviveRestart()
    {
        using var f = await Initialize();
        var first = await Retain(f, "Kora, what version are you running", KoraEntryRetention.Content, "Kora version", "Kora 1.2.3");
        first.Sequence.Should().Be(1);
        first.AfterMessageSequence.Should().Be(0);
        var message = WindowsSqliteConversationTests.Fresh(f.Request.SessionId);
        using (HostActivity.BeginRoot(message, HostActivityLayer.Application, HostOperation.Request))
        { await f.Store.RetainConversationMessageAsync(message, new(1), 1, "an ordinary message", static () => true, f.Token); }
        var second = await Retain(f, "/clipboard", KoraEntryRetention.Marker, "Clipboard", "private clipboard text");
        second.Sequence.Should().Be(2);
        second.AfterMessageSequence.Should().Be(1, "the entry is placed after the messages sent before it");
        second.Title.Should().Be(KoraConversationEntry.MarkerTitle);

        (await f.Store.ReadKoraEntriesAsync(f.Request.SessionId, f.Token)).Should().Equal(first, second);
        f.Count("conversation_messages").Should().Be(1, "Kora entries never become model-turn messages");
        var audit = WindowsSqliteConversationTests.AuditText(f);
        audit.Should().Contain("conversation.kora-entry").And.NotContain("Kora 1.2.3")
            .And.NotContain("what version").And.NotContain("private clipboard text");
        f.Reopen();
        await f.Store.InitializeAsync(f.Token);
        (await f.Store.ReadKoraEntriesAsync(f.Request.SessionId, f.Token)).Should().Equal(first, second);
    }

    [Fact]
    public async Task SpokenCommandReplyIsAuditedAsVoiceAndSurvivesRestart()
    {
        using var f = await Initialize();
        var entry = await Retain(f, "what version are you running", KoraEntryRetention.Content, "Kora version", "Kora 1.2.3",
            RequestOrigin.ActivatedVoice);
        entry.Request.Origin.Should().Be(RequestOrigin.ActivatedVoice);
        WindowsSqliteConversationTests.AuditText(f).Should().Contain("conversation.kora-entry").And.NotContain("Kora 1.2.3");
        f.Reopen();
        await f.Store.InitializeAsync(f.Token);
        (await f.Store.ReadKoraEntriesAsync(f.Request.SessionId, f.Token)).Should().Equal(entry);
    }

    [Theory]
    [InlineData("invocation")]
    [InlineData("other-session")]
    [InlineData("stale-generation")]
    [InlineData("reused-task")]
    public async Task AdmissionRequiresAFreshOriginalRequestForTheExactActiveChat(string fault)
    {
        using var f = await Initialize();
        var target = await f.Store.ReadMetadataAsync(f.Request.SessionId, f.Token);
        var request = fault switch
        {
            "invocation" => InteractionStorageFixture.NewRequest(f.Request.SessionId, RequestOrigin.ActivatedVoice),
            "reused-task" => new(new(Guid.NewGuid()), f.Request.SessionId, f.Request.TaskId, RequestOrigin.LocalUi),
            _ => WindowsSqliteConversationTests.Fresh(f.Request.SessionId),
        };
        if (fault is "other-session") { target = target with { Authority = target.Authority with { SessionId = new(Guid.NewGuid()) } }; }
        if (fault is "stale-generation") { target = target with { Authority = target.Authority with { Generation = new(9) } }; }
        using var root = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
        var admit = () => f.Store.AdmitKoraEntryAsync(request, target, "Kora, show status", f.Token).AsTask();
        if (fault is "invocation") { await admit.Should().ThrowAsync<InvalidDataException>(); }
        else { await admit.Should().ThrowAsync<InvalidOperationException>(); }
    }

    [Fact]
    public async Task ReplyIsNeverRetargetedWhenTheChatChangedAfterTheCommandWasSent()
    {
        using var f = await Initialize();
        var request = WindowsSqliteConversationTests.Fresh(f.Request.SessionId);
        using var root = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
        var admission = await f.Store.AdmitKoraEntryAsync(request,
            await f.Store.ReadMetadataAsync(f.Request.SessionId, f.Token), "Kora, show status", f.Token);
        await f.Store.RecordControlIntentAsync(request, f.Token);
        await FluentActions.Awaiting(() => f.Store.RetainKoraEntryAsync(admission with { Generation = new(2) },
                KoraEntryRetention.Content, KoraEntryOutcome.Information, "Status", "Ready", static () => true, f.Token).AsTask())
            .Should().ThrowAsync<InvalidOperationException>();
        f.Count("conversation_kora_entries").Should().Be(0);
    }

    [Fact]
    public async Task CredentialLikeReplyIsRejectedBeforeAnyAuditOrEntry()
    {
        using var f = await Initialize();
        var request = WindowsSqliteConversationTests.Fresh(f.Request.SessionId);
        using var root = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
        var admission = await f.Store.AdmitKoraEntryAsync(request,
            await f.Store.ReadMetadataAsync(f.Request.SessionId, f.Token), "Kora, show key", f.Token);
        await f.Store.RecordControlIntentAsync(request, f.Token);
        var audits = f.Count("security_audit_events");
        var tasks = f.Count("host_tasks");
        await FluentActions.Awaiting(() => f.Store.RetainKoraEntryAsync(admission, KoraEntryRetention.Content,
                KoraEntryOutcome.Information, "Key", "-----BEGIN PRIVATE KEY-----\n" + new string('A', 64) + "\n-----END PRIVATE KEY-----",
                static () => true, f.Token).AsTask())
            .Should().ThrowAsync<ConversationCredentialException>();
        f.Count("security_audit_events").Should().Be(audits);
        f.Count("host_tasks").Should().Be(tasks);
        f.Count("conversation_kora_entries").Should().Be(0);
    }

    [Fact]
    public async Task FullChatRefusesTheCommandBeforeItRuns()
    {
        using var f = await Initialize();
        for (var index = 0; index < KoraConversationEntry.MaximumSessionEntries; index++)
        { await Retain(f, "Kora, show status", KoraEntryRetention.Content, "Status", "Ready"); }
        var request = WindowsSqliteConversationTests.Fresh(f.Request.SessionId);
        using var root = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
        await FluentActions.Awaiting(async () => await f.Store.AdmitKoraEntryAsync(request,
                await f.Store.ReadMetadataAsync(f.Request.SessionId, f.Token), "Kora, show status", f.Token))
            .Should().ThrowAsync<KoraEntryCapacityException>();
    }

    [Theory]
    [InlineData("payload")]
    [InlineData("missing-row")]
    [InlineData("audit")]
    [InlineData("sequence")]
    public async Task CorruptOrUnprovenEntriesNeverReopen(string fault)
    {
        using var f = await Initialize();
        await Retain(f, "Kora, show status", KoraEntryRetention.Content, "Status", "Ready");
        f.Mutate(fault switch
        {
            "payload" => "UPDATE conversation_kora_entries SET payload=replace(payload,'Ready','Changed');",
            "missing-row" => "DELETE FROM conversation_kora_entries;",
            "audit" => "UPDATE conversation_kora_entries SET audit_sequence=1;",
            _ => "UPDATE conversation_kora_entries SET sequence=2;",
        });
        await FluentActions.Awaiting(() => f.Store.ReadKoraEntriesAsync(f.Request.SessionId, f.Token).AsTask())
            .Should().ThrowAsync<InvalidDataException>();
        if (fault is "payload") { return; }
        f.Reopen();
        await FluentActions.Awaiting(() => f.Store.InitializeAsync(f.Token).AsTask())
            .Should().ThrowAsync<InvalidDataException>();
    }

    [Fact]
    public async Task Version17MigratesEmptyEntriesAndCommittedEntriesCannotBeDowngradedAway()
    {
        using var f = await Initialize();
        f.RestoreLegacyObservationSchema();
        f.Mutate("DROP TABLE session_screenshots; DROP TABLE conversation_kora_entries; PRAGMA user_version=17;");
        f.Reopen();
        await f.Store.InitializeAsync(f.Token);
        (await f.Store.ReadKoraEntriesAsync(f.Request.SessionId, f.Token)).Should().BeEmpty();
        await Retain(f, "Kora, show status", KoraEntryRetention.Content, "Status", "Ready");
        f.Invoking(value => value.DropEmptyKoraEntrySchemaForLegacy()).Should().Throw<InvalidOperationException>();
        f.RestoreLegacyObservationSchema();
        f.Mutate("DROP TABLE session_screenshots; DROP TABLE conversation_kora_entries; PRAGMA user_version=17;");
        f.Reopen();
        await FluentActions.Awaiting(() => f.Store.InitializeAsync(f.Token).AsTask())
            .Should().ThrowAsync<InvalidDataException>();
    }

    [Fact]
    public async Task ReviewedSessionDeletionInventoriesAndRemovesEntries()
    {
        using var f = await Initialize();
        await Retain(f, "Kora, show status", KoraEntryRetention.Content, "Status", "Ready");
        var target = await f.Store.ReadMetadataAsync(f.Request.SessionId, f.Token);
        var preview = await f.Store.PreviewDispositionAsync(f.Request.SessionId, target.Authority.Generation, target.Metadata?.Revision.Value ?? 0, f.Token);
        preview.KoraEntries.Should().Be(1);
        SessionDispositionPreview.Scope.Should().Contain("Kora chat replies");
        var request = WindowsSqliteConversationTests.Fresh(f.Request.SessionId);
        using (HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request))
        {
            await f.Store.RecordControlIntentAsync(request, f.Token);
            await f.Store.DisposeSessionAsync(request, preview, () => true, f.Token);
        }
        f.Count("conversation_kora_entries").Should().Be(0);
        f.Reopen();
        await f.Store.InitializeAsync(f.Token);
        await FluentActions.Awaiting(() => f.Store.ReadKoraEntriesAsync(f.Request.SessionId, f.Token).AsTask())
            .Should().ThrowAsync<InvalidOperationException>();
    }

    private static async Task<KoraConversationEntry> Retain(InteractionStorageFixture f, string command,
        KoraEntryRetention retention, string title, string body, RequestOrigin origin = RequestOrigin.LocalUi,
        IReadOnlyList<SettingsLink>? settingsLinks = null)
    {
        var request = new HostRequest(new(Guid.NewGuid()), f.Request.SessionId, new(Guid.NewGuid()), origin);
        using var root = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
        var admission = await f.Store.AdmitKoraEntryAsync(request,
            await f.Store.ReadMetadataAsync(f.Request.SessionId, f.Token), command, f.Token);
        await f.Store.RecordControlIntentAsync(request, f.Token);
        return await f.Store.RetainKoraEntryAsync(admission, retention, KoraEntryOutcome.Information, title, body,
            static () => true, f.Token, settingsLinks);
    }

    private static async Task<InteractionStorageFixture> Initialize()
    {
        var f = new InteractionStorageFixture();
        try
        {
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            return f;
        }
        catch { f.Dispose(); throw; }
    }
}

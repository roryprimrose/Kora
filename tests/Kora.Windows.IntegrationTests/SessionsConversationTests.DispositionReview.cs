using AwesomeAssertions;

using Kora.Core.Commands;
using Kora.Core.Hosting;
using Kora.Core.Storage;
using Kora.Windows.IntegrationTests.Audio;
using Kora.Windows.IntegrationTests.Storage;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    [Theory]
    [InlineData(RequestOrigin.LocalUi)]
    [InlineData(RequestOrigin.ActivatedVoice)]
    public async Task ExactConfirmationConsumesOnlyTheOpenPreviewAndKeepsItsInputChannel(RequestOrigin origin)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        await using var composition = new Composition(f);
        var model = composition.Model;
        await model.RefreshAsync();
        await model.SelectAsync(model.Sessions.Single());
        var target = model.SelectedSessionRecord!;
        var command = new SessionDispositionReviewCommand(target.Authority.SessionId.Value, 1, 1) { Confirm = true };
        model.CaptureDispositionConfirmation(command).Should().BeNull();
        await model.PreviewDispositionAsync();
        model.CaptureDispositionConfirmation(command with { Generation = 2 }).Should().BeNull();
        model.CaptureDispositionConfirmation(command with { MetadataRevision = 2 }).Should().BeNull();
        var decision = model.CaptureDispositionConfirmation(command)!;
        decision.Readback.Should().Contain("conversation").And.Contain("Questions 0").And.Contain("session grants 0")
            .And.Contain("observations 1").And.Contain("waits 0").And.Contain("attachments 0")
            .And.Contain("knowledge-source bindings 0").And.Contain("provider overrides 0")
            .And.Contain("retained conversation messages 0").And.Contain("Kora replies 0")
            .And.Contain("saved legacy text 0").And.Contain("screenshots 0");
        (await decision.Execute(origin, static () => true, f.Token)).Should().BeTrue();
        model.Status.Should().Be(origin == RequestOrigin.ActivatedVoice ? "Kora started a new conversation." : string.Empty);
        AssertBlankReplacement(model, target.Authority.SessionId);
        (await f.Store.ReadHistoryAsync(target.Authority.SessionId, null, 50, f.Token)).Disposed.Should().BeTrue();
        AssertSessionCommandAudit(f, "session.disposition", origin);
        decision.IsCurrent().Should().BeFalse();
    }

    private static void AssertBlankReplacement(SessionsViewModel model, HostId<SessionIdentity> deleted)
    {
        var replacement = model.SelectedSessionRecord!;
        replacement.Should().NotBeNull();
        replacement.Authority.SessionId.Should().NotBe(deleted);
        replacement.Authority.IsActive.Should().BeTrue();
        replacement.Metadata!.NameSource.Should().Be(SessionNameSource.AutomaticPlaceholder);
        model.ComposerBody.Should().BeEmpty();
        model.ConversationMessages.Should().BeEmpty();
    }

    private static void AssertSessionCommandAudit(InteractionStorageFixture f, string action, RequestOrigin origin)
    {
        var matches = 0;
        foreach (var line in WindowsSqliteConversationTests.AuditText(f).Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            using var document = System.Text.Json.JsonDocument.Parse(line);
            var audit = document.RootElement.GetProperty("Audit");
            if (!string.Equals(audit.GetProperty("ActionId").GetString(), action, StringComparison.Ordinal)) { continue; }
            matches++;
            document.RootElement.GetProperty("Request").GetProperty("Origin").GetInt32().Should().Be((int)origin);
            audit.GetProperty("Initiator").GetInt32().Should().Be((int)(origin == RequestOrigin.ActivatedVoice
                ? Kora.Core.Auditing.SecurityAuditInitiator.VoiceCommand : Kora.Core.Auditing.SecurityAuditInitiator.TypedCommand));
        }
        matches.Should().BeGreaterThan(0);
    }

    [Theory]
    [InlineData("replace")]
    [InlineData("admission")]
    [InlineData("metadata")]
    public async Task CapturedConfirmationCannotFollowAReplacementOrStalePreview(string change)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        await using var composition = new Composition(f);
        var model = composition.Model;
        await model.RefreshAsync();
        await model.SelectAsync(model.Sessions.Single());
        await model.PreviewDispositionAsync();
        var decision = model.CaptureDispositionConfirmation(new(f.Request.SessionId.Value, 1, 1) { Confirm = true })!;
        if (change is "replace") { await model.PreviewDispositionAsync(); }
        if (change is "metadata")
        { await composition.Workspace.RenameAsync(f.Request.SessionId, new(1), 1, new("Changed"), RequestOrigin.LocalUi, f.Token); }
        (await decision.Execute(RequestOrigin.ActivatedVoice, () => change is not "admission", f.Token)).Should().BeFalse();
        (await f.Store.ReadHistoryAsync(f.Request.SessionId, null, 50, f.Token)).Disposed.Should().BeFalse();
    }

    [WindowsFact]
    public async Task Native_name_only_confirmation_waits_for_actual_owned_store_erasure()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        await using var composed = new Composition(f);
        const string sentinel = "NATIVE_NAME_ERASURE_7EB864E8";
        // Keep an Active chat so no replacement write repopulates the rollback journal after erasure.
        var remaining = await composed.Workspace.CreateAsync(new("Other conversation"), RequestOrigin.LocalUi, f.Token);
        await composed.Workspace.RenameAsync(f.Request.SessionId, new(1), 1, new(sentinel), RequestOrigin.LocalUi, f.Token);
        var model = composed.Model;
        await model.RefreshAsync();
        await model.SelectAsync(model.Sessions.Single(row => row.Authority.SessionId == f.Request.SessionId));
        await model.PreviewDispositionAsync();
        model.Detail.Should().Contain(SessionDispositionPreview.Scope)
            .And.Contain("owned SQLite cells/free pages")
            .And.Contain("verified empty before completion")
            .And.Contain("uninventoried copies hold completion");
        System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(f.DatabasePath)).Should().Contain(sentinel);
        await model.ConfirmDispositionAsync();
        model.Status.Should().BeEmpty("a confirmed deletion is routine");
        model.Detail.Should().Be(SessionDispositionPreview.Scope);
        foreach (var path in new[] { f.DatabasePath, f.DatabasePath + "-journal" })
        {
            File.ReadAllBytes(path).AsSpan().IndexOf(System.Text.Encoding.UTF8.GetBytes(sentinel)).Should().Be(-1);
        }
        new FileInfo(f.DatabasePath + "-journal").Length.Should().Be(0);
        (await f.Store.ReadSessionAsync(f.Request.SessionId, f.Token))!.Generation.Value.Should().Be(2);
        (await f.Store.ReadSessionsAsync(null, 25, f.Token)).Records.Should().ContainSingle().Which.Should().Be(remaining.Authority);
    }

    [Theory]
    [InlineData(RequestOrigin.LocalUi)]
    [InlineData(RequestOrigin.ActivatedVoice)]
    public async Task ExactCommandDispositionReviewSharesCompleteNativeInventoryAndNeverDisposesOrSubmits(RequestOrigin origin)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        await using var composed = new Composition(f);
        var model = composed.Model;
        await model.RefreshAsync();
        await model.SelectAsync(model.Sessions.Single());
        await model.ReadConversationAsync();
        await WindowsSqliteConversationTests.Save(f,
            await f.Store.ReadConversationDraftAsync(f.Request.SessionId, f.Token), "explicitly saved private draft");
        var subject = model.SelectedSessionRecord!;
        var before = f.Count("host_tasks");
        var audits = f.Count("security_audit_events");
        var preview = await model.ReviewDispositionAsync(new(subject.Authority.SessionId.Value, subject.Authority.Generation.Value,
            subject.Metadata?.Revision.Value ?? 0), origin, () => true, () => true, f.Token);
        preview.Should().BeTrue();
        model.SelectedSessionRecord.Should().Be(subject);
        model.Detail.Should().Contain(subject.Authority.SessionId.Value.ToString("D"))
            .And.Contain("Generation: " + subject.Authority.Generation.Value)
            .And.Contain("Metadata revision: " + (subject.Metadata?.Revision.Value ?? 0))
            .And.Contain("questions 0").And.Contain("scoped grants 0").And.Contain("observations 1")
            .And.Contain("waits 0").And.Contain("durable file attachments 0")
            .And.Contain("provider overrides 0").And.Contain("conversation messages 0")
            .And.Contain("saved conversation drafts 1").And.Contain(SessionDispositionPreview.Scope);
        model.SessionDeletePrompt.Should().Contain(subject.Metadata!.Name.Value);
        model.SessionDeleteReviewText.Should().Contain("cannot be undone");
        model.HasSessionDeleteDetails.Should().BeTrue("command reviews keep the inventory and exclusions visible");
        model.SessionDeleteConfirmLabel.Should().Be("Delete session");
        model.CanConfirmDisposition.Should().BeTrue();
        var commandDetail = model.Detail;
        await model.PreviewDispositionAsync();
        model.Detail.Should().Be(commandDetail, "native and command launch disclose the same authoritative inventory");
        f.Count("host_tasks").Should().Be(before);
        f.Count("security_audit_events").Should().Be(audits);
        (await f.Store.ReadMetadataAsync(subject.Authority.SessionId, f.Token)).Should().Be(subject);
        (await f.Store.ReadConversationDraftAsync(subject.Authority.SessionId, f.Token)).Draft.Body
            .Should().Be("explicitly saved private draft");
        f.Count("conversation_messages").Should().Be(0);
    }

    [Theory]
    [InlineData("generation")]
    [InlineData("metadata")]
    [InlineData("missing")]
    [InlineData("control")]
    [InlineData("native")]
    [InlineData("admission")]
    [InlineData("cancel")]
    [InlineData("closed")]
    public async Task ExactDispositionLaunchNeverFollowsNewerMetadataOrLosesPrivateNativeAdmission(string failure)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        await using var composed = new Composition(f);
        var model = composed.Model;
        var target = new SessionDispositionReviewCommand(f.Request.SessionId.Value, 1, 1);
        if (failure is "generation") { target = target with { Generation = 2 }; }
        if (failure is "metadata") { target = target with { MetadataRevision = 2 }; }
        if (failure is "missing") { target = target with { SessionId = Guid.NewGuid() }; }
        if (failure is "control") { composed.Access.CanControl = false; }
        if (failure is "closed") { model.Close(); }
        using var cancellation = new CancellationTokenSource();
        if (failure is "cancel") { cancellation.Cancel(); }
        if (failure is "closed")
        {
            var act = () => model.ReviewDispositionAsync(target, RequestOrigin.LocalUi, () => true, () => true, f.Token);
            await act.Should().ThrowAsync<InvalidOperationException>();
        }
        else
        {
            (await model.ReviewDispositionAsync(target, RequestOrigin.ActivatedVoice,
                () => failure is not "admission", () => failure is not "native", cancellation.Token)).Should().BeFalse();
        }
        model.CanConfirmDisposition.Should().BeFalse();
        model.Detail.Should().BeEmpty();
        f.Count("host_tasks").Should().Be(1);
        f.Count("conversation_messages").Should().Be(0);
        (await f.Store.ReadMetadataAsync(f.Request.SessionId, f.Token)).Authority.Generation.Value.Should().Be(1);
    }

    [Fact]
    public async Task DispositionLaunchPreservesDirtyComposerUntilASeparateNativeDecision()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        await using var composed = new Composition(f);
        var model = composed.Model;
        await model.RefreshAsync();
        await model.SelectAsync(model.Sessions.Single());
        await model.ReadConversationAsync();
        var target = model.SelectedSessionRecord!;
        model.ComposerBody = "private original unsaved buffer";
        var decisions = 0;
        model.DecideComposerDraft = () => { decisions++; return Task.FromResult(ComposerDraftDecision.Cancel); };
        var shown = await model.ReviewDispositionAsync(new(target.Authority.SessionId.Value, 1, 1),
            RequestOrigin.ActivatedVoice, () => true, () => true, f.Token);
        shown.Should().BeTrue();
        decisions.Should().Be(0);
        model.SelectedSessionRecord.Should().Be(target);
        model.ComposerBody.Should().Be("private original unsaved buffer");
        var draft = (await f.Store.ReadConversationDraftAsync(f.Request.SessionId, f.Token)).Draft;
        draft.Body.Should().BeNull();
        draft.Revision.Should().Be(0);
        f.Count("conversation_messages").Should().Be(0);
        f.Count("host_tasks").Should().Be(1);
    }

    [Fact]
    public async Task NativeOwnerLossAndReplacedPreviewCannotAuthorizeTheOldConfirmation()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        await using var composed = new Composition(f);
        var model = composed.Model;
        var native = true;
        var target = new SessionDispositionReviewCommand(f.Request.SessionId.Value, 1, 1);
        (await model.ReviewDispositionAsync(target, RequestOrigin.ActivatedVoice, () => true, () => native, f.Token)).Should().BeTrue();
        native = false;
        model.CanConfirmDisposition.Should().BeFalse();
        // Exercise the existing deliberate native action only against this owned private fixture.
        await model.ConfirmDispositionAsync();
        model.CanConfirmDisposition.Should().BeFalse();
        f.Count("host_tasks").Should().Be(1);
        (await f.Store.ReadMetadataAsync(f.Request.SessionId, f.Token)).Authority.Generation.Value.Should().Be(1);
        native = true;
        (await model.ReviewDispositionAsync(target, RequestOrigin.LocalUi, () => true, () => native, f.Token)).Should().BeTrue();
        await f.RunAsync(() => composed.Workspace.PreviewDispositionAsync(f.Request.SessionId, new(1), 1, f.Token));
        model.CanConfirmDisposition.Should().BeFalse();
        await model.ConfirmDispositionAsync();
        f.Count("host_tasks").Should().Be(1);
    }

    [Fact]
    public async Task ReplacingNativeDisclosureWithOtherDetailsRetiresThePendingDispositionPreview()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        await using var composed = new Composition(f);
        var model = composed.Model;
        (await model.ReviewDispositionAsync(new(f.Request.SessionId.Value, 1, 1),
            RequestOrigin.LocalUi, () => true, () => true, f.Token)).Should().BeTrue();
        model.CanConfirmDisposition.Should().BeTrue();
        await model.ReadHistoryAsync();
        model.CanConfirmDisposition.Should().BeFalse();
        await model.ConfirmDispositionAsync();
        f.Count("host_tasks").Should().Be(1);
    }

}

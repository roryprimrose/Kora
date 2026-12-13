using Avalonia.Controls;

using AwesomeAssertions;

using Kora.Application.Documentation;
using Kora.Application.Presentation;
using Kora.Core.Hosting;
using Kora.Core.Presentation;
using Kora.Core.Diagnostics;
using Kora.Core.Storage;
using Kora.Windows.IntegrationTests.Audio;
using Kora.Windows.IntegrationTests.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed partial class DetailWindowControllerTests
{
    [Theory]
    [InlineData("")]
    [InlineData("exact 😀 <script>not code</script> https://example.com/image ![x](https://example.com/x)")]
    public async Task WebResultOpensSameInertExactViewerSearchSourceAndPrivateCopyWithoutRetrieval(string text)
    {
        using var f = new Fixture();
        var content = WebContent(text);
        AdmittedDetailContent? current = content;
        f.Controller.BindWebResultSource(reference => current?.Reference == reference ? current : null);
        f.Controller.OpenWebResult(content.Reference, null).Should().Contain("plain text");
        f.Controller.OpenWebResult(content.Reference, null).Should().Contain("Activated");
        var view = f.Views.Single();
        view.State.Content.Should().BeSameAs(content);
        view.State.ActiveText.Should().Be(content.Source);
        view.State.Search("VOLATILE").Should().BeTrue();
        view.State.SetSource(true);
        view.State.ActiveText.Should().Be(content.Source);
        view.Activations.Should().Be(2);
        await f.Controller.CopyAsync(content.Reference, view.State.Generation, false);
        f.Clipboard.Writes.Should().BeEmpty();
        await f.Controller.CopyAsync(content.Reference, view.State.Generation, true);
        f.Clipboard.Writes.Should().ContainSingle().Which.Should().Be(content.Source);
        view.ClearAndClose();
        content.WebResult!.Text.Should().Be(text);
        f.Controller.OpenWebResult(content.Reference, null).Should().Contain("plain text");
        f.Views.Should().HaveCount(2);
        current = WebContent("different later response");
        var generation = f.Views[1].State.Generation;
        // Resolving/inspecting a stale owner never grants it new content.
        f.Controller.OpenWebResult(content.Reference, null).Should().Contain("no longer current");
        f.Views[1].State.Search("exact").Should().BeFalse();
        f.Views[1].State.Content.Should().BeNull();
        await f.Controller.CopyAsync(content.Reference, generation, true);
        f.Clipboard.Writes.Should().ContainSingle();
        f.Controller.RetireUnavailableWebResults();
        f.Views[1].Cleared.Should().BeTrue();
        f.Controller.OpenWebResult(current.Reference, null).Should().Contain("plain text");
        f.Views.Should().HaveCount(3);
        current = null;
        f.Controller.RetireUnavailableWebResults();
        f.Views[2].State.ActiveText.Should().BeEmpty();
        f.Views[2].Cleared.Should().BeTrue();
    }

    [Fact]
    public void WebDetailRouteFailsClosedForUnboundForeignReclassifiedAndFailedNativeSources()
    {
        using var f = new Fixture();
        var content = WebContent("text");
        f.Controller.OpenWebResult(content.Reference, null).Should().Contain("unavailable");
        f.Controller.BindWebResultSource(_ => new(content.Reference, DetailContentKind.PlainText,
            DetailContentOrigin.EmbeddedDocument, DetailSensitivity.Public, "Not web", "Embedded", "other"));
        f.Controller.OpenWebResult(content.Reference, null).Should().Contain("unavailable");
        f.Controller.BindWebResultSource(reference => reference == content.Reference ? content : null);
        f.Controller.OpenWebResult(new(new(Guid.NewGuid()), 1), null).Should().Contain("unavailable");
        f.Accessible = false;
        f.Controller.OpenWebResult(content.Reference, null).Should().Contain("privacy");
        f.Views.Should().BeEmpty();
        f.Accessible = true;
        f.FailCreate = true;
        f.Controller.OpenWebResult(content.Reference, null).Should().Contain("native controls or reading text size could not be confirmed")
            .And.Contain("No viewer or private displayed content was kept.");
        f.Views.Should().BeEmpty();
        f.FailCreate = false;
        f.Controller.OpenWebResult(content.Reference, null).Should().Contain("plain text");
        f.Views.Single().FailActivation = true;
        f.Controller.OpenWebResult(content.Reference, null).Should().Contain("activation failed");
        f.Views.Single().Cleared.Should().BeTrue();
        f.Controller.OpenWebResult(content.Reference, null).Should().Contain("plain text");
        f.Controller.Dispose();
        f.Views.Should().OnlyContain(view => view.Cleared);
    }

    private static AdmittedDetailContent WebContent(string text) =>
        WebResultSnapshot.Capture(new(new(Guid.NewGuid()), 1), HostRequest.Create(RequestOrigin.LocalUi), 1,
            new("https://example.com/request"),
            new(Kora.Core.Network.WebPageGetOutcome.Succeeded, "retrieved", new("https://example.com/final"),
                "text/plain", text), DateTimeOffset.UtcNow);

    [WindowsFact]
    public async Task Due_retention_clears_history_viewers_before_inventoried_deletion_and_never_resolves_purged_identity()
    {
        using var store = new InteractionStorageFixture();
        await store.InitializeAsync();
        await WindowsSqliteSessionWorkspaceTests.FinishAsync(store, HostTaskState.Succeeded);
        using var root = HostActivity.BeginRoot(store.Request, HostActivityLayer.Application, HostOperation.Request);
        var service = WindowsSqliteSessionWorkspaceTests.Service(store, new());
        var page = await service.ReadHistoryAsync(store.Request.SessionId, null, 25, store.Token);
        var content = await service.ReadHistoryDetailAsync(store.Request.SessionId, page.Records[0].Id, store.Token);
        using var f = new Fixture();
        f.Controller.BindHistoryAccess(() => true);
        f.Controller.OpenHistoryDetail(content, null);
        var view = f.Views.Single();
        view.State.Search("history");
        var clock = await store.Store.ReadRetentionAsync(store.Request.SessionId, store.Token);
        store.Time.Now = clock.DeleteDue;
        var revoked = false;
        using var retention = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem),
            HostActivityLayer.Application, HostOperation.Retention);
        var batch = await store.Store.ApplyRetentionAsync(() => true, (session, _) =>
        {
            view.State.Content.Should().NotBeNull();
            f.Controller.RevokeSession(session);
            view.State.Content.Should().BeNull();
            view.State.ActiveText.Should().BeEmpty();
            view.State.SearchQuery.Should().BeEmpty();
            revoked = true;
            return ValueTask.CompletedTask;
        }, store.Token);
        revoked.Should().BeTrue();
        batch.Deleted.Should().Be(1);
        var purged = () => service.ReadHistoryDetailAsync(store.Request.SessionId, page.Records[0].Id, store.Token);
        await purged.Should().ThrowAsync<InvalidOperationException>().WithMessage("*unavailable*");
        (await service.ReadHistoryAsync(store.Request.SessionId, null, 25, store.Token)).Records
            .Should().OnlyContain(record => record.Availability == SessionHistoryAvailability.Redacted);
        await f.Controller.CopyAsync(content.Reference, view.State.Generation, true);
        f.Clipboard.Writes.Should().BeEmpty();
    }

    [Fact]
    public async Task History_viewers_reuse_exact_receipts_require_private_admission_and_revoke_only_owned_sessions()
    {
        using var f = new Fixture();
        var session = new HostId<SessionIdentity>(Guid.NewGuid());
        var content = new AdmittedDetailContent(new(new(Guid.NewGuid()), 1), DetailContentKind.PlainText,
            DetailContentOrigin.SessionHistory, DetailSensitivity.DisclosureConfirmationRequired,
            "Receipt", "Persisted history", "immutable receipt", historySession: session);
        f.Controller.OpenHistoryDetail(content, null).Should().Contain("privacy");
        f.Controller.BindHistoryAccess(() => true);
        f.Controller.OpenHistoryDetail(content, null);
        f.Controller.OpenHistoryDetail(content, null).Should().Contain("Activated");
        var receipt = f.Views.Single();
        receipt.Activations.Should().Be(2);
        await f.Controller.CopyAsync(content.Reference, receipt.State.Generation, false);
        f.Clipboard.Writes.Should().BeEmpty();
        f.Controller.BindHistoryAccess(() => false);
        await f.Controller.CopyAsync(content.Reference, receipt.State.Generation, true);
        f.Clipboard.Writes.Should().BeEmpty();
        f.Controller.BindHistoryAccess(() => true);
        await f.Controller.CopyAsync(content.Reference, receipt.State.Generation, true);
        f.Clipboard.Writes.Should().ContainSingle().Which.Should().Be(content.Source);
        f.Controller.OpenEmbeddedPage(f.Documents.GetStartPage(), null);
        f.Controller.RevokeSession(new(Guid.NewGuid()));
        receipt.Cleared.Should().BeFalse();
        f.Controller.RevokeSession(session);
        receipt.State.Content.Should().BeNull();
        receipt.State.ActiveText.Should().BeEmpty();
        receipt.Cleared.Should().BeTrue();
        f.Views[1].Cleared.Should().BeFalse();
        await f.Controller.CopyAsync(content.Reference, receipt.State.Generation, true);
        f.Clipboard.Writes.Should().ContainSingle();
    }

    [Fact]
    public void SameRevisionActivatesExistingViewerWithoutRerenderOrNewWindow()
    {
        using var fixture = new Fixture();
        var page = fixture.Documents.GetStartPage();
        fixture.Controller.OpenEmbeddedPage(page, null);
        fixture.Controller.OpenEmbeddedPage(page, null);
        fixture.Views.Should().ContainSingle();
        fixture.Views[0].Activations.Should().Be(2);
        fixture.Views[0].State.Content!.Source.Should().Be(page.Markdown);
        fixture.Views[0].State.Content!.SessionSource.Should().BeNull();
    }

    [Fact]
    public void ChangingEmbeddedRevisionOpensSeparatelyWithoutUpdatingExistingViewer()
    {
        using var fixture = new Fixture();
        var original = fixture.Documents.GetStartPage();
        fixture.Controller.OpenEmbeddedPage(original, null);
        var first = fixture.Views[0].State.Content!;
        fixture.Documents.Pages[0] = original with { Markdown = "Second immutable revision" };
        fixture.Controller.OpenEmbeddedPage(fixture.Documents.GetStartPage(), null);
        fixture.Views.Should().HaveCount(2);
        var second = fixture.Views[1].State.Content!;
        second.Reference.ItemId.Should().Be(first.Reference.ItemId);
        second.Reference.Revision.Should().Be(first.Reference.Revision + 1);
        fixture.Views[0].State.Content!.Source.Should().Be(original.Markdown);
        fixture.Views[1].State.Content!.Source.Should().Be("Second immutable revision");
        fixture.Controller.OpenEmbeddedPage(original, null).Should().Contain("not the current");
    }

    [Fact]
    public void EmbeddedTitleChangesAlsoReceiveSeparateImmutableRevision()
    {
        using var fixture = new Fixture();
        var original = fixture.Documents.GetStartPage();
        fixture.Controller.OpenEmbeddedPage(original, null);
        fixture.Documents.Pages[0] = original with { Title = "New native title" };
        fixture.Controller.OpenEmbeddedPage(fixture.Documents.GetStartPage(), null);
        fixture.Views.Should().HaveCount(2);
        fixture.Views[1].State.Reference.Revision.Should().Be(2);
        fixture.Views[0].State.Content!.Title.Should().Be(original.Title);
    }

    [Fact]
    public void OpenRejectsUntrustedPagePrivacyClosureAndNinthViewer()
    {
        using var fixture = new Fixture();
        fixture.Controller.OpenEmbeddedPage(new("untrusted", "Injected", "source"), null).Should().Contain("not the current");
        fixture.Accessible = false;
        fixture.Controller.OpenEmbeddedPage(fixture.Documents.GetStartPage(), null).Should()
            .Be("This Details viewer is closed, or private display and input are unavailable. No content was opened. No safe opening is available from this request.");
        fixture.Views.Should().BeEmpty();
        fixture.Accessible = true;
        for (var index = 1; index < 9; index++)
        {
            fixture.Documents.Pages.Add(new("page" + index, "Page", "source"));
        }
        foreach (var page in fixture.Documents.Pages.Take(8)) { fixture.Controller.OpenEmbeddedPage(page, null); }
        fixture.Controller.OpenEmbeddedPage(fixture.Documents.Pages[8], null).Should().Contain("close a viewer");
        fixture.Views.Should().HaveCount(8);
    }

    [Fact]
    public async Task PrivacyClearsEveryStateAndWindowIncludingSelectionsAndBlocksStaleCopy()
    {
        using var fixture = new Fixture();
        fixture.Controller.OpenEmbeddedPage(fixture.Documents.GetStartPage(), null);
        var view = fixture.Views[0];
        var reference = view.State.Reference;
        var generation = view.State.Generation;
        view.State.Search("immutable");
        view.State.MatchStart.Should().BeGreaterThanOrEqualTo(0);
        fixture.Controller.ClearForPrivacy();
        view.Cleared.Should().BeTrue();
        view.State.Content.Should().BeNull();
        view.State.ActiveText.Should().BeEmpty();
        view.State.MatchLength.Should().Be(0);
        view.State.SearchQuery.Should().BeEmpty();
        view.State.RenderState.Should().Be(DetailRenderState.Closed);
        await fixture.Controller.CopyAsync(reference, generation, confirmed: true);
        fixture.Clipboard.Writes.Should().BeEmpty();
        fixture.Controller.OpenEmbeddedPage(fixture.Documents.GetStartPage(), null);
        fixture.Views.Should().HaveCount(2);
        fixture.Views[1].State.Reference.ItemId.Should().NotBe(reference.ItemId);
    }

    [Fact]
    public async Task CopyRechecksAccessExactLiveGenerationAndOnlyReportsActualPlatformSuccess()
    {
        using var fixture = new Fixture();
        var page = fixture.Documents.GetStartPage();
        fixture.Controller.OpenEmbeddedPage(page, null);
        var state = fixture.Views[0].State;
        await fixture.Controller.CopyAsync(state.Reference, state.Generation + 1, confirmed: true);
        fixture.Clipboard.Writes.Should().BeEmpty();
        fixture.Accessible = false;
        await fixture.Controller.CopyAsync(state.Reference, state.Generation, confirmed: true);
        fixture.Clipboard.Writes.Should().BeEmpty();
        state.Status.Should().Contain("blocked");
        fixture.Accessible = true;
        await fixture.Controller.CopyAsync(state.Reference, state.Generation, confirmed: false);
        fixture.Clipboard.Writes.Should().ContainSingle().Which.Should().Be("Guide" + Environment.NewLine + Environment.NewLine + "An immutable source 😀 é.");
        state.Status.Should().Contain("copied as semantic Unicode plain text");
        fixture.Clipboard.Fail = true;
        await fixture.Controller.CopyAsync(state.Reference, state.Generation, confirmed: false);
        state.Status.Should().Contain("failed").And.NotContain("copied");
    }

    [Fact]
    public async Task CopyRevalidatesPrivacyImmediatelyBeforeWriterWithoutPlatformEffects()
    {
        using var fixture = new Fixture();
        fixture.Controller.OpenEmbeddedPage(fixture.Documents.GetStartPage(), null);
        var state = fixture.Views[0].State;
        var checks = 0;
        fixture.AccessGate = () => ++checks < 2;
        await fixture.Controller.CopyAsync(state.Reference, state.Generation, confirmed: true);
        fixture.Clipboard.Writes.Should().BeEmpty();
        state.Status.Should().Contain("privacy changed");
    }

    [Fact]
    public async Task SelectionCopyNeverSubstitutesTheWholeSourceAndUsesTheSamePrivacyGate()
    {
        using var fixture = new Fixture();
        fixture.Controller.OpenEmbeddedPage(fixture.Documents.GetStartPage(), null);
        var state = fixture.Views[0].State;
        state.SetSource(true);
        await fixture.Controller.CopyAsync(state.Reference, state.Generation, false, 2, 5);
        fixture.Clipboard.Writes.Should().ContainSingle().Which.Should().Be("Guide");
        state.Status.Should().Contain("Selected text");
        await fixture.Controller.CopyAsync(state.Reference, state.Generation, false, 0, 0);
        fixture.Clipboard.Writes.Should().ContainSingle();
        fixture.Accessible = false;
        await fixture.Controller.CopyAsync(state.Reference, state.Generation, true, 0, 1);
        fixture.Clipboard.Writes.Should().ContainSingle();
        fixture.Accessible = true;
        await fixture.Controller.CopyAsync(state.Reference, state.Generation + 1, true, 0, 1);
        state.Status.Should().Contain("stale");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void InvalidEmbeddedSourceIsVisibleRejectionNotAWindowOrUnhandledFailure(bool invalidUnicode)
    {
        var source = invalidUnicode ? new string('\ud800', 1) : " ";
        using var fixture = new Fixture();
        fixture.Documents.Pages[0] = fixture.Documents.GetStartPage() with { Markdown = source };
        fixture.Controller.OpenEmbeddedPage(fixture.Documents.GetStartPage(), null)
            .Should().Contain("invalid");
        fixture.Views.Should().BeEmpty();
    }

    [Fact]
    public async Task WindowCloseAndControllerDisposeForgetPresentationWithoutModifyingSource()
    {
        using var fixture = new Fixture();
        var page = fixture.Documents.GetStartPage();
        fixture.Controller.OpenEmbeddedPage(page, null);
        var view = fixture.Views[0];
        var generation = view.State.Generation;
        view.ClearAndClose();
        view.State.Content.Should().BeNull();
        page.Markdown.Should().Be("# Guide\n\nAn immutable source 😀 é.\r\n");
        await fixture.Controller.CopyAsync(view.State.Reference, generation, confirmed: true);
        fixture.Clipboard.Writes.Should().BeEmpty();
        fixture.Controller.OpenEmbeddedPage(page, null);
        fixture.Controller.Dispose();
        fixture.Views.Should().OnlyContain(item => item.Cleared);
        fixture.Controller.OpenEmbeddedPage(page, null).Should()
            .Be("This Details viewer is closed, or private display and input are unavailable. No content was opened. No safe opening is available from this request.");
    }

    [Fact]
    public void MissingRendererShowsLabelledExactSourceWithoutPlatform()
    {
        using var fixture = new Fixture(rendererAvailable: false);
        fixture.Controller.OpenEmbeddedPage(fixture.Documents.GetStartPage(), null).Should().Contain("Renderer unavailable");
        fixture.Views[0].State.RenderState.Should().Be(DetailRenderState.SourceFallback);
        fixture.Views[0].State.ActiveText.Should().Be(fixture.Documents.GetStartPage().Markdown);
    }

    [Fact]
    public void NativeDisclosureGateRequiresAdditionalConfirmationAndExactUnicodeSource()
    {
        const string source = "private exact Unicode 😀 é\r\n";
        var content = new AdmittedDetailContent(new(new HostId<EvidenceIdentity>(Guid.NewGuid()), 1),
            DetailContentKind.PlainText, DetailContentOrigin.EmbeddedDocument,
            DetailSensitivity.DisclosureConfirmationRequired, "Private", "Host-admitted native test snapshot", source);
        var state = new DetailViewerState(content);
        state.TryGetCopySource(canAccess: false, disclosureConfirmed: true, out _).Should().BeFalse();
        state.TryGetCopySource(canAccess: true, disclosureConfirmed: false, out _).Should().BeFalse();
        state.Status.Should().Contain("Confirm disclosure");
        state.TryGetCopySource(canAccess: true, disclosureConfirmed: true, out var copied).Should().BeTrue();
        copied.Should().Be(source);
        state.Close();
        state.TryGetCopySource(canAccess: true, disclosureConfirmed: true, out _).Should().BeFalse();
    }

    private sealed class Fixture : IDisposable
    {
        public Fixture(bool rendererAvailable = true, bool pipeTablesAvailable = false, bool checklistsAvailable = false,
            Func<Func<bool>, CancellationToken, Task<MarkdownDisplayMode>>? markdownDisplay = null)
        {
            Controller = new(Documents, () => AccessGate?.Invoke() ?? Accessible,
                new(NullLogger<NativeDetailRenderer>.Instance, rendererAvailable, pipeTablesAvailable, checklistsAvailable), Clipboard,
                (state, _, _) =>
                {
                    if (FailCreate) { throw new InvalidOperationException("fake unavailable native controls"); }
                    var view = new FakeView(state);
                    OnViewCreated?.Invoke(view);
                    Views.Add(view);
                    return view;
                }, NullLogger<DetailWindowController>.Instance,
                markdownDisplay: markdownDisplay ?? ((_, _) => Task.FromResult(MarkdownDisplayMode.Rendered)));
        }
        public FakeDocumentation Documents { get; } = new();
        public FakeClipboard Clipboard { get; } = new();
        public List<FakeView> Views { get; } = [];
        public bool Accessible { get; set; } = true;
        public bool FailCreate { get; set; }
        public Action<FakeView>? OnViewCreated { get; set; }
        public Func<bool>? AccessGate { get; set; }
        public DetailWindowController Controller { get; }
        public void Dispose() => Controller.Dispose();
    }

    private sealed class FakeDocumentation : IUserDocumentationProvider
    {
        public List<UserDocumentationPage> Pages { get; } = [new("guide", "Guide", "# Guide\n\nAn immutable source 😀 é.\r\n")];
        public IReadOnlyList<UserDocumentationPage> GetPages() => Pages;
        public UserDocumentationPage GetStartPage() => Pages[0];
    }

    private sealed class FakeView(DetailViewerState state) : IDetailView
    {
        public DetailViewerState State { get; } = state;
        public bool Cleared { get; private set; }
        public int Activations { get; private set; }
        public bool FailActivation { get; set; }
        public bool Shown { get; private set; }
        public Action? OnShow { get; set; }
        public Action? OnActivate { get; set; }
        public event EventHandler? Closed;
        public void ShowOwned(Window? owner) { Shown = true; OnShow?.Invoke(); }
        public void Activate()
        {
            if (FailActivation) { throw new InvalidOperationException("fake activation unavailable"); }
            Activations++;
            OnActivate?.Invoke();
        }
        public void ClearAndClose()
        {
            if (Cleared) { return; }
            Cleared = true;
            State.Close();
            Closed?.Invoke(this, EventArgs.Empty);
        }
    }

    private sealed class FakeClipboard : IDetailClipboard
    {
        public List<string> Writes { get; } = [];
        public List<string?> HtmlWrites { get; } = [];
        public List<string?> MarkdownWrites { get; } = [];
        public bool Fail { get; set; }
        public bool FailEncoding { get; set; }
        public Task WriteAsync(IDetailView view, string source, string? htmlFragment, string? markdownSource)
        {
            if (Fail) { throw new InvalidOperationException("fake platform failure"); }
            if (FailEncoding) { throw new System.Text.EncoderFallbackException("fake encoding failure"); }
            Writes.Add(source);
            HtmlWrites.Add(htmlFragment);
            MarkdownWrites.Add(markdownSource);
            return Task.CompletedTask;
        }
    }
}

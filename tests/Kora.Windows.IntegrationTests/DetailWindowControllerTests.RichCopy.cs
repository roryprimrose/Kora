using AwesomeAssertions;

using Kora.Core.Hosting;
using Kora.Core.Presentation;
using static Kora.Application.Presentation.IDetailCopyVoiceTarget;

namespace Kora.Windows.IntegrationTests;

public sealed partial class DetailWindowControllerTests
{
    [Fact]
    public async Task VoiceCopyCoreReportsTypedOutcomesAndChecksExtraCurrentnessAtTheWriteBoundary()
    {
        using var f = new Fixture();
        f.Documents.Pages[0] = f.Documents.GetStartPage() with { Markdown = "# Secret\n\n**value**" };
        f.Controller.OpenEmbeddedPage(f.Documents.GetStartPage(), null);
        var state = f.Views.Single().State;
        var metadata = f.Controller.InspectCopy(state.Reference, state.Generation);
        metadata.Should().Be(new DetailCopyMetadata(state.ActiveText.Length, true));
        var checks = 0;
        var refused = await f.Controller.CopyCoreAsync(state.Reference, state.Generation, true,
            extraCurrent: () => { checks++; return false; });
        refused.Should().Be(new DetailCopyResult(DetailCopyOutcome.Refused, DetailCopyRefusal.ReviewChanged));
        checks.Should().Be(1);
        f.Clipboard.Writes.Should().BeEmpty();
        var copied = await f.Controller.CopyCoreAsync(state.Reference, state.Generation, true, extraCurrent: () => true);
        copied.Outcome.Should().Be(DetailCopyOutcome.Copied);
        f.Clipboard.Writes.Should().ContainSingle().Which.Should().Be(state.ActiveText);
        f.Clipboard.Fail = true;
        (await f.Controller.CopyCoreAsync(state.Reference, state.Generation, true)).Outcome.Should().Be(DetailCopyOutcome.Failed);
        f.Clipboard.Writes.Should().ContainSingle();
        f.Controller.InspectCopy(state.Reference, state.Generation, -1, 2).Should().BeNull();
        (await f.Controller.CopyCoreAsync(state.Reference, state.Generation + 1, true)).Refusal.Should().Be(DetailCopyRefusal.Stale);
        (await f.Controller.CopyCoreAsync(state.Reference, state.Generation, true, 0, 1, DetailCopyRepresentation.ExactSource))
            .Refusal.Should().Be(DetailCopyRefusal.Representation);
        f.Controller.ClearForPrivacy();
        (await f.Controller.CopyCoreAsync(state.Reference, state.Generation, true)).Refusal.Should().Be(DetailCopyRefusal.Unavailable);
    }

    [Fact]
    public async Task AuthorizedRenderedMarkdownCopiesCompleteSemanticTextAndFormattingInOneWrite()
    {
        const string markdown = "# Heading\n\n**Strong** and *emphasis* with `code & text`.\n\n"
            + "> Quote\n\n3. Third\n4. Fourth\n\n- Bullet\n\n---\n\n"
            + "```text\n<script>inert & exact</script>\n```\n";
        using var f = new Fixture();
        f.Documents.Pages[0] = f.Documents.GetStartPage() with { Markdown = markdown };
        f.Controller.OpenEmbeddedPage(f.Documents.GetStartPage(), null);
        var state = f.Views.Single().State;
        state.Search("Heading").Should().BeTrue();
        await f.Controller.CopyAsync(state.Reference, state.Generation, false);
        f.Clipboard.Writes.Should().ContainSingle().Which.Should().Be(string.Join(Environment.NewLine + Environment.NewLine,
            "Heading", "Strong and emphasis with code & text.", "> Quote", "3. Third", "4. Fourth",
            "- Bullet", "—", "<script>inert & exact</script>"));
        f.Clipboard.Writes.Single().Should().Be(state.ActiveText).And.NotBe(markdown);
        f.Clipboard.MarkdownWrites.Should().ContainSingle().Which.Should().Be(markdown);
        var html = f.Clipboard.HtmlWrites.Should().ContainSingle().Which;
        html.Should().Contain("<h1>Heading</h1>")
            .And.Contain("<strong>Strong</strong>").And.Contain("<em>emphasis</em>")
            .And.Contain("<code>code &amp; text</code>")
            .And.Contain("<blockquote>").And.Contain("<ol start=\"3\">")
            .And.Contain("<ul>").And.Contain("<hr>")
            .And.Contain("<pre><code>&lt;script&gt;inert &amp; exact&lt;/script&gt;");
        html.Should().NotContain("<script>").And.NotContain("SHA-256").And.NotContain("Origin:")
            .And.NotContain("match").And.NotContain("Immutable embedded");
        state.Status.Should().Contain("sanitized HTML").And.Contain("Original Markdown included");
        state.MatchStart.Should().Be(0);
    }

    [Fact]
    public async Task RenderedSelectionCopiesOnlyExactSelectedTextWithoutReinterpretingItAsMarkup()
    {
        using var f = new Fixture();
        f.Documents.Pages[0] = f.Documents.GetStartPage() with { Markdown = "# Heading\n\n`<img src=x>` tail" };
        f.Controller.OpenEmbeddedPage(f.Documents.GetStartPage(), null);
        var state = f.Views.Single().State;
        var start = state.ActiveText.IndexOf("<img", StringComparison.Ordinal);
        await f.Controller.CopyAsync(state.Reference, state.Generation, false, start, 11);
        f.Clipboard.Writes.Should().ContainSingle().Which.Should().Be("<img src=x>");
        f.Clipboard.HtmlWrites.Should().ContainSingle().Which.Should().Be("<p><code>&lt;img src=x&gt;</code></p>");
        f.Clipboard.MarkdownWrites.Should().ContainSingle().Which.Should().BeNull();
        await f.Controller.CopyAsync(state.Reference, state.Generation, false, -1, 3);
        f.Clipboard.Writes.Should().ContainSingle();
        state.Status.Should().Contain("blocked");
    }

    [Fact]
    public async Task SelectionClipsNestedFormattingAcrossBlocksWithoutIncludingUnselectedContent()
    {
        const string markdown = "# Hidden heading\n\nbefore **bold *nested é 😀* end** after\n\n"
            + "> quote `code & text` tail\n\n3. third\n4. fourth\n\nunselected tail";
        using var f = new Fixture();
        f.Documents.Pages[0] = f.Documents.GetStartPage() with { Markdown = markdown };
        f.Controller.OpenEmbeddedPage(f.Documents.GetStartPage(), null);
        var state = f.Views.Single().State;
        var start = state.ActiveText.IndexOf("nested", StringComparison.Ordinal);
        var end = state.ActiveText.IndexOf("fourth", StringComparison.Ordinal) + "four".Length;
        var selected = state.ActiveText[start..end];
        var identity = (state.Reference, state.Generation, state.Content!.Source, state.ActiveText);
        await f.Controller.CopyAsync(state.Reference, state.Generation, false, start, end - start);
        f.Clipboard.Writes.Should().ContainSingle().Which.Should().Be(selected);
        var html = f.Clipboard.HtmlWrites.Should().ContainSingle().Which;
        html.Should().Contain("<strong><em>" + System.Net.WebUtility.HtmlEncode("nested é 😀") + "</em> end</strong> after")
            .And.Contain("<blockquote>").And.Contain("<code>code &amp; text</code>")
            .And.Contain("<ol start=\"3\">").And.Contain("four");
        html.Should().NotContain("Hidden").And.NotContain("before").And.NotContain("bold")
            .And.NotContain("fourth").And.NotContain("unselected").And.NotContain("href=")
            .And.NotContain("style=").And.NotContain("data-");
        state.Status.Should().Contain("Selected").And.Contain("sanitized HTML");
        (state.Reference, state.Generation, state.Content!.Source, state.ActiveText).Should().Be(identity);
    }

    [Fact]
    public async Task SelectedRichWriteFailureHasNoRetryAndRetirementPreventsAnyFurtherTransfer()
    {
        using var f = new Fixture();
        f.Documents.Pages[0] = f.Documents.GetStartPage() with { Markdown = "**selected** unselected" };
        f.Controller.OpenEmbeddedPage(f.Documents.GetStartPage(), null);
        var state = f.Views.Single().State;
        var generation = state.Generation;
        await f.Controller.CopyAsync(state.Reference, generation, false, 0, 0);
        await f.Controller.CopyAsync(state.Reference, generation + 1, false, 0, 8);
        f.Clipboard.Writes.Should().BeEmpty();
        f.Clipboard.Fail = true;
        await f.Controller.CopyAsync(state.Reference, generation, false, 0, 8);
        state.Status.Should().Contain("failed").And.NotContain("copied");
        f.Clipboard.Writes.Should().BeEmpty();
        f.Clipboard.HtmlWrites.Should().BeEmpty();
        f.Controller.ClearForPrivacy();
        await f.Controller.CopyAsync(state.Reference, generation, true, 0, 8);
        f.Clipboard.Writes.Should().BeEmpty();
    }

    [Theory]
    [InlineData("# Heading\n\n**Strong**", true)]
    [InlineData("<script>not executable</script>", false)]
    [InlineData("![Alternative](https://example.test/asset)", false)]
    [InlineData("```mermaid\ngraph TD; A-->B\n```", false)]
    public async Task SourceAndUnsupportedMarkdownKeepExactPlainTextWithoutRichFormats(string markdown, bool sourceView)
    {
        using var f = new Fixture();
        f.Documents.Pages[0] = f.Documents.GetStartPage() with { Markdown = markdown };
        f.Controller.OpenEmbeddedPage(f.Documents.GetStartPage(), null);
        var state = f.Views.Single().State;
        state.SetSource(sourceView);
        await f.Controller.CopyAsync(state.Reference, state.Generation, true);
        f.Clipboard.Writes.Should().ContainSingle().Which.Should().Be(markdown);
        f.Clipboard.HtmlWrites.Should().ContainSingle().Which.Should().BeNull();
        f.Clipboard.MarkdownWrites.Should().ContainSingle().Which.Should().BeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TableClipboardHonorsExistingProfileAvailabilityAndCompleteCellOrder(bool available)
    {
        using var f = new Fixture(pipeTablesAvailable: available);
        // Help pages always render tables, so retained history exercises the table profile's availability.
        var history = new AdmittedDetailContent(new(new(Guid.NewGuid()), 1), DetailContentKind.Markdown,
            DetailContentOrigin.SessionHistory, DetailSensitivity.DisclosureConfirmationRequired,
            "History", "Exact receipt", TableSource, historySession: new(Guid.NewGuid()));
        f.Controller.BindHistoryAccess(() => true);
        f.Controller.OpenHistoryDetail(history, null);
        var state = f.Views.Single().State;
        await f.Controller.CopyAsync(state.Reference, state.Generation, true);
        f.Clipboard.Writes.Should().ContainSingle().Which.Should().Be(available
            ? string.Join(Environment.NewLine, "Table 1: 2 columns, 1 data rows. Headers:", "Column 1: Name", "Column 2: State",
                "", "Table 1, data row 1:", "Column 1 (Name): Alpha", "Column 2 (State): Ready")
            : TableSource);
        if (available)
        {
            f.Clipboard.HtmlWrites.Should().ContainSingle().Which.Should().Be(
                "<table><tr><th><p>Name</p></th><th><p>State</p></th></tr>"
                + "<tr><td><p>Alpha</p></td><td><p>Ready</p></td></tr></table>");
        }
        else { f.Clipboard.HtmlWrites.Should().ContainSingle().Which.Should().BeNull(); }
    }

    [Theory]
    [InlineData("https://example.test/path?q=1&x=2")]
    [InlineData("javascript:alert%281%29")]
    [InlineData("file:///C:/private/secret")]
    [InlineData("//example.test/beacon")]
    public async Task LinkDestinationsRemainVisibleInertEncodedTextAndNeverBecomeResourceAttributes(string destination)
    {
        using var f = new Fixture();
        var markdown = "[`<label>`](" + destination + ")";
        f.Documents.Pages[0] = f.Documents.GetStartPage() with { Markdown = markdown };
        f.Controller.OpenEmbeddedPage(f.Documents.GetStartPage(), null);
        var state = f.Views.Single().State;
        await f.Controller.CopyAsync(state.Reference, state.Generation, false);
        f.Clipboard.Writes.Should().ContainSingle().Which.Should().Be("<label> (destination: " + destination + ")");
        f.Clipboard.HtmlWrites.Should().ContainSingle().Which.Should().Be(
            "<p><code>&lt;label&gt;</code> (destination: " + System.Net.WebUtility.HtmlEncode(destination) + ")</p>");
    }

    [Fact]
    public async Task PrivateMarkdownRequiresExistingConfirmationAndRevalidatesHistoryAdmission()
    {
        using var f = new Fixture();
        var content = new AdmittedDetailContent(new(new(Guid.NewGuid()), 1), DetailContentKind.Markdown,
            DetailContentOrigin.SessionHistory, DetailSensitivity.DisclosureConfirmationRequired,
            "Private", "Original history", "# Private\n\nexact source",
            historySession: new(Guid.NewGuid()));
        var admitted = true;
        f.Controller.BindHistoryAccess(() => admitted);
        f.Controller.OpenHistoryDetail(content, null);
        var state = f.Views.Single().State;
        await f.Controller.CopyAsync(state.Reference, state.Generation, false);
        f.Clipboard.Writes.Should().BeEmpty();
        state.Status.Should().Contain("Confirm disclosure");
        await f.Controller.CopyAsync(state.Reference, state.Generation, true);
        f.Clipboard.Writes.Should().ContainSingle().Which.Should().Be("Private" + Environment.NewLine + Environment.NewLine + "exact source");
        f.Clipboard.HtmlWrites.Should().ContainSingle().Which.Should().Be("<h1>Private</h1><p>exact source</p>");
        f.Clipboard.MarkdownWrites.Should().ContainSingle().Which.Should().Be(content.Source);
        admitted = false;
        await f.Controller.CopyAsync(state.Reference, state.Generation, true);
        f.Clipboard.Writes.Should().ContainSingle();
        f.Clipboard.HtmlWrites.Should().ContainSingle();
        f.Clipboard.MarkdownWrites.Should().ContainSingle();
        state.Status.Should().Contain("blocked");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RichProjectionNeverAuthorizesCurrentResponseCopyAndFailedWriteRetainsSelection(bool encodingFailure)
    {
        using var f = new Fixture(checklistsAvailable: true);
        var request = HostRequest.Create(RequestOrigin.LocalUi);
        var content = new AdmittedDetailContent(new(new(Guid.NewGuid()), 1), DetailContentKind.Markdown,
            DetailContentOrigin.FinalizedResponse, DetailSensitivity.DisclosureConfirmationRequired,
            "Final", "Original response", "# Final",
            new(request.SessionId, request.RequestId, request.TaskId));
        (await f.Controller.OpenCurrentResponseAsync(content, null, static () => true, TestContext.Current.CancellationToken)).Should().BeTrue();
        var denied = f.Views.Single().State;
        await f.Controller.CopyAsync(denied.Reference, denied.Generation, true);
        await f.Controller.CopyAsync(denied.Reference, denied.Generation, true, 0, 3);
        await f.Controller.CopyAsync(denied.Reference, denied.Generation, true,
            representation: DetailCopyRepresentation.ExactSource);
        f.Clipboard.Writes.Should().BeEmpty();
        f.Clipboard.HtmlWrites.Should().BeEmpty();
        f.Clipboard.MarkdownWrites.Should().BeEmpty();
        denied.Status.Should().Contain("no clipboard authority");
        f.Controller.OpenEmbeddedPage(f.Documents.GetStartPage(), null);
        var state = f.Views[1].State;
        state.Search("Guide").Should().BeTrue();
        await f.Controller.CopyAsync(state.Reference, state.Generation, false);
        var previousHtml = f.Clipboard.HtmlWrites.Single();
        f.Clipboard.Fail = !encodingFailure;
        f.Clipboard.FailEncoding = encodingFailure;
        await f.Controller.CopyAsync(state.Reference, state.Generation, false);
        state.Status.Should().Contain("failed").And.NotContain("copied");
        state.MatchStart.Should().Be(0);
        f.Clipboard.Writes.Should().ContainSingle();
        f.Clipboard.HtmlWrites.Should().ContainSingle().Which.Should().Be(previousHtml);
        f.Controller.ClearForPrivacy();
        await f.Controller.CopyAsync(state.Reference, state.Generation, true);
        f.Clipboard.Writes.Should().ContainSingle();
        state.Content.Should().BeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExplicitCopySourcePreservesEveryCharacterWithoutChangingTheActiveView(bool sourceView)
    {
        const string markdown = "# Exact é 😀\r\n\r\n**Strong**\n\n```text\n\tone\r\n\ttwo\n```\r\n";
        using var f = new Fixture();
        f.Documents.Pages[0] = f.Documents.GetStartPage() with { Markdown = markdown };
        f.Controller.OpenEmbeddedPage(f.Documents.GetStartPage(), null);
        var state = f.Views.Single().State;
        state.SetSource(sourceView);
        state.Search("Strong").Should().BeTrue();
        var previous = (state.IsSource, state.ActiveText, state.Generation, state.MatchStart);
        await f.Controller.CopyAsync(state.Reference, state.Generation, false,
            representation: DetailCopyRepresentation.ExactSource);
        f.Clipboard.Writes.Should().ContainSingle().Which.Should().Be(markdown);
        f.Clipboard.HtmlWrites.Should().ContainSingle().Which.Should().BeNull();
        f.Clipboard.MarkdownWrites.Should().ContainSingle().Which.Should().BeNull();
        state.Status.Should().StartWith("Exact source copied");
        (state.IsSource, state.ActiveText, state.Generation, state.MatchStart).Should().Be(previous);
    }

    [Fact]
    public async Task InvalidRepresentationAndSourceSelectionCannotWriteOrClaimSuccess()
    {
        using var f = new Fixture();
        f.Controller.OpenEmbeddedPage(f.Documents.GetStartPage(), null);
        var state = f.Views.Single().State;
        await f.Controller.CopyAsync(state.Reference, state.Generation, true, representation: (DetailCopyRepresentation)42);
        await f.Controller.CopyAsync(state.Reference, state.Generation, true, 0, 1, DetailCopyRepresentation.ExactSource);
        f.Clipboard.Writes.Should().BeEmpty();
        state.Status.Should().Contain("blocked").And.Contain("representation");
    }
}

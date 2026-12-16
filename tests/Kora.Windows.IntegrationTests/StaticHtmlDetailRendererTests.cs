using System.Diagnostics;

using Avalonia.Controls;

using AwesomeAssertions;

using Kora.Application.Documentation;
using Kora.Application.Presentation;
using Kora.Core.Hosting;
using Kora.Core.Presentation;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection("Host tracing")]
public sealed class StaticHtmlDetailRendererTests
{
    [Fact]
    public void NativeRenderAndParserShareParentageHostIdsAndTruthfulTerminalStatus()
    {
        var stopped = new List<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name is "Kora.Core" or "Kora.Desktop",
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = stopped.Add,
        };
        ActivitySource.AddActivityListener(listener);
        using var parent = new Activity("test-request").Start();
        var content = Content("<p>private-source-marker</p>");
        Available().Render(content, TestContext.Current.CancellationToken);
        var render = stopped.Single(activity => activity.OperationName is "presentation.static-html.render");
        var parse = stopped.Single(activity => activity.OperationName is "presentation.static-html.parse");
        render.ParentId.Should().Be(parent.Id);
        parse.ParentId.Should().Be(render.Id);
        render.Status.Should().Be(ActivityStatusCode.Ok);
        parse.Status.Should().Be(ActivityStatusCode.Ok);
        render.GetTagItem("kora.session.id").Should().Be(content.SessionSource!.SessionId.Value);
        render.GetTagItem("kora.request.id").Should().Be(content.SessionSource.RequestId.Value);
        render.GetTagItem("kora.task.id").Should().Be(content.SessionSource.TaskId.Value);
        stopped.SelectMany(activity => activity.TagObjects).Should().NotContain(pair =>
            pair.Value != null && pair.Value.ToString()!.Contains("private-source-marker", StringComparison.Ordinal));
        stopped.Should().OnlyContain(activity => !activity.Baggage.Any());
        stopped.Clear();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        listener.ActivityStarted = activity =>
        {
            if (activity.OperationName is "presentation.static-html.parse") { cancellation.Cancel(); }
        };
        var cancelled = () => Available().Render(content, cancellation.Token);
        cancelled.Should().Throw<OperationCanceledException>();
        stopped.Where(activity => activity.OperationName is "presentation.static-html.render" or "presentation.static-html.parse")
            .Should().OnlyContain(activity => activity.Status == ActivityStatusCode.Error);
    }
    [Fact]
    public void ExplicitlyUnavailableAndUnknownProfilesReturnTheEntireAdmittedSource()
    {
        var content = Content("<h1>Exact &amp; source</h1>\r\n");
        var unavailable = new StaticHtmlDetailRenderer(NullLogger<StaticHtmlDetailRenderer>.Instance, available: false);
        var result = unavailable.Render(content, TestContext.Current.CancellationToken);
        result.IsFallback.Should().BeTrue();
        result.Source.Should().Be(content.Source);
        result.SemanticText.Should().Be(content.Source);
        result.Status.Should().Contain("rendering is unavailable");
        result.StaticHtml.Should().BeNull();
        result.ClipboardHtml.Should().BeNull();
        var unknown = new StaticHtmlDetailRenderer(NullLogger<StaticHtmlDetailRenderer>.Instance, true, "unknown");
        unknown.Render(content, TestContext.Current.CancellationToken).Status.Should().Contain("profile unknown");
    }

    [Fact]
    public void OrdinaryRendererUsesRealParserAndDoesNotAdmitOtherKindsOrIgnoreCancellation()
    {
        var renderer = Available();
        var content = Content("<h3>Heading</h3><p>Text &amp; source</p>");
        var result = renderer.Render(content, TestContext.Current.CancellationToken);
        result.IsFallback.Should().BeFalse();
        result.Source.Should().Be(content.Source);
        result.SemanticText.Should().Be("Heading\n\nText & source");
        result.StaticHtml.Should().NotBeNull();
        result.StaticHtml!.Sections[0].Kind.Should().Be(StaticHtmlSectionKind.Heading3);
        result.ClipboardHtml.Should().BeNull();
        result.Status.Should().Contain("Rich clipboard formatting is unavailable");
        result.Sections.Should().BeEmpty("static HTML does not masquerade as the existing native-text-v1 result");
        var wrong = new AdmittedDetailContent(content.Reference, DetailContentKind.Markdown, content.Origin,
            content.Sensitivity, content.Title, content.Provenance, content.Source, sessionSource: content.SessionSource);
        var reclassify = () => renderer.Render(wrong, TestContext.Current.CancellationToken);
        reclassify.Should().Throw<InvalidDataException>();
        var cancelled = () => renderer.Render(content, new CancellationToken(true));
        cancelled.Should().Throw<OperationCanceledException>();
    }

    [Theory]
    [InlineData("<p>Before</p><script>hostile()</script><p>After</p>", "UnsupportedMarkup")]
    [InlineData("<p>unclosed", "MalformedSource")]
    public void InvalidContentNeverPublishesAPartialProjection(string source, string failure)
    {
        var result = Available().Render(Content(source), TestContext.Current.CancellationToken);
        result.IsFallback.Should().BeTrue();
        result.Source.Should().Be(source);
        result.SemanticText.Should().Be(source);
        result.Status.Should().Contain(failure).And.Contain("Nothing was stripped or truncated");
        result.StaticHtml!.Sections.Should().BeEmpty();
        result.ClipboardHtml.Should().BeNull();
    }

    [Theory]
    [InlineData(StaticHtmlProfile.MaximumUtf8Bytes + 1)]
    [InlineData(NativeDetailProfile.MaximumUtf8Bytes)]
    public void OversizeProfileFallsBackToWholeSourceWithinExistingAdmissionEnvelope(int bytes)
    {
        var content = Content(new string('x', bytes));
        var result = Available().Render(content, TestContext.Current.CancellationToken);
        result.IsFallback.Should().BeTrue();
        result.Status.Should().Contain("ByteLimit");
        result.Source.Length.Should().Be(bytes);
        result.SemanticText.Should().Be(content.Source);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ActualControllerRoutesAdmittedHtmlSeparatelyAndRetiresItsExactPrivateGeneration(bool available)
    {
        var views = new List<FakeView>();
        var results = new List<NativeDocumentResult>();
        var clipboard = new NoClipboard();
        var sourceLive = true;
        using var controller = new DetailWindowController(new NoDocuments(), () => true,
            new(NullLogger<NativeDetailRenderer>.Instance, available: false), clipboard,
            (state, result, _) =>
            {
                results.Add(result);
                var view = new FakeView(state);
                views.Add(view);
                return view;
            }, NullLogger<DetailWindowController>.Instance,
            new StaticHtmlDetailRenderer(NullLogger<StaticHtmlDetailRenderer>.Instance, available: available));
        var content = Content("<h2>Exact result</h2><p>Private source</p>");
        (await controller.OpenCurrentResponseAsync(content, null, () => sourceLive, TestContext.Current.CancellationToken)).Should().BeTrue();
        var view = views.Single();
        results.Single().IsFallback.Should().Be(!available);
        view.State.ActiveText.Should().Be(available ? "Exact result\n\nPrivate source" : content.Source);
        (await controller.OpenCurrentResponseAsync(content, null, () => sourceLive, TestContext.Current.CancellationToken)).Should().BeTrue();
        views.Should().ContainSingle();
        var foreign = new AdmittedDetailContent(content.Reference, content.Kind, content.Origin, content.Sensitivity,
            content.Title, content.Provenance, "<p>foreign</p>", sessionSource: content.SessionSource);
        (await controller.OpenCurrentResponseAsync(foreign, null, () => true, TestContext.Current.CancellationToken)).Should().BeFalse();
        var generation = view.State.Generation;
        view.State.SetSource(true);
        view.State.ActiveText.Should().Be(content.Source);
        await controller.CopyAsync(content.Reference, generation, true);
        clipboard.Writes.Should().Be(0, "current-response details grant no new clipboard authority");
        sourceLive = false;
        controller.RetireUnavailableCurrentResponses();
        view.Cleared.Should().BeTrue();
        view.State.ActiveText.Should().BeEmpty();
        view.State.CompleteRender(generation, "late private text", "Late", false).Should().BeFalse();
        (await controller.OpenCurrentResponseAsync(content, null, () => sourceLive, TestContext.Current.CancellationToken)).Should().BeFalse();
        sourceLive = true;
        (await controller.OpenCurrentResponseAsync(Content("<p>New exact source</p>"), null, () => sourceLive, TestContext.Current.CancellationToken)).Should().BeTrue();
        controller.ClearForPrivacy();
        views.Should().OnlyContain(item => item.Cleared);
        views.Should().OnlyContain(item => item.State.Content == null);
    }

    private static StaticHtmlDetailRenderer Available(bool richClipboardQualified = false) =>
        new(NullLogger<StaticHtmlDetailRenderer>.Instance, richClipboardQualified: richClipboardQualified);

    [Fact]
    public async Task DefaultControllerRendersAdmittedHtmlWithoutQualifyingRichClipboard()
    {
        var views = new List<FakeView>();
        var results = new List<NativeDocumentResult>();
        var clipboard = new RecordingClipboard();
        using var controller = new DetailWindowController(new NoDocuments(), () => true,
            new(NullLogger<NativeDetailRenderer>.Instance), clipboard,
            (state, result, _) =>
            {
                results.Add(result);
                var view = new FakeView(state);
                views.Add(view);
                return view;
            }, NullLogger<DetailWindowController>.Instance);
        controller.BindHistoryAccess(() => true);
        const string source = "<h2>Ordinary result</h2><p>Exact &amp; bounded</p>";
        var content = new AdmittedDetailContent(new(new(Guid.NewGuid()), 1), DetailContentKind.StaticHtml,
            DetailContentOrigin.SessionHistory, DetailSensitivity.DisclosureConfirmationRequired,
            "Exact HTML", "Retained immutable source", source, historySession: new(Guid.NewGuid()));
        controller.OpenHistoryDetail(content, null);
        var state = views.Single().State;
        state.RenderState.Should().Be(DetailRenderState.Rendered);
        state.ActiveText.Should().Be("Ordinary result\n\nExact & bounded");
        results.Single().ClipboardHtml.Should().BeNull();
        state.Status.Should().Contain(StaticHtmlProfile.Name).And.Contain("Rich clipboard formatting is unavailable");
        await controller.CopyAsync(state.Reference, state.Generation, true);
        clipboard.Writes.Should().ContainSingle().Subject.Text.Should().Be(state.ActiveText);
        clipboard.Writes.Single().Html.Should().BeNull();
        state.SetSource(true);
        state.ActiveText.Should().Be(source);
        controller.ClearForPrivacy();
        state.Content.Should().BeNull();
        state.ActiveText.Should().BeEmpty();
    }

    [Fact]
    public void RichClipboardSerializesOnlyValidatedSemanticSectionsAndEncodesMarkupAsText()
    {
        const string source = "<div><h1>Title</h1><p>Plain <strong>emphasis</strong></p>"
            + "<pre>&lt;script&gt;hostile()&lt;/script&gt;</pre><ul><li>Item</li></ul>"
            + "<blockquote>Quote</blockquote><hr/></div>";
        var result = Available(richClipboardQualified: true).Render(Content(source), TestContext.Current.CancellationToken);
        result.IsFallback.Should().BeFalse();
        result.ClipboardHtml.Should().Be("<h1>Title</h1><p>Plain emphasis</p>"
            + "<pre>&lt;script&gt;hostile()&lt;/script&gt;</pre><p>- Item</p>"
            + "<blockquote>&gt; Quote</blockquote><hr>");
        result.ClipboardHtml.Should().NotContain("<script>").And.NotContain("<div>")
            .And.NotContain("<strong>").And.NotContain("style=").And.NotContain("href=");
        result.Source.Should().Be(source);
    }

    [Theory]
    [InlineData(true, false, "<div><h2>Heading</h2><p>Text <strong>&amp;</strong> source</p></div>", true)]
    [InlineData(true, true, "<div><h2>Heading</h2><p>Text <strong>&amp;</strong> source</p></div>", true)]
    [InlineData(false, true, "<h2>Heading</h2><p>Text &amp; source</p>", false)]
    [InlineData(true, true, "<p>Before</p><script>hostile()</script>", false)]
    public async Task ActualControllerCopiesOnlyAdmittedCompleteHtmlAndKeepsSourceSelectionAndPrivacyBoundaries(
        bool available, bool richClipboardQualified, string source, bool rendered)
    {
        var views = new List<FakeView>();
        var clipboard = new RecordingClipboard();
        var privateAccess = true;
        using var controller = new DetailWindowController(new NoDocuments(), () => privateAccess,
            new(NullLogger<NativeDetailRenderer>.Instance), clipboard,
            (state, _, _) =>
            {
                var view = new FakeView(state);
                views.Add(view);
                return view;
            }, NullLogger<DetailWindowController>.Instance,
            new StaticHtmlDetailRenderer(NullLogger<StaticHtmlDetailRenderer>.Instance,
                available: available, richClipboardQualified: richClipboardQualified));
        controller.BindHistoryAccess(() => privateAccess);
        var content = new AdmittedDetailContent(new(new(Guid.NewGuid()), 1), DetailContentKind.StaticHtml,
            DetailContentOrigin.SessionHistory, DetailSensitivity.DisclosureConfirmationRequired,
            "Exact HTML", "Retained immutable source", source, historySession: new(Guid.NewGuid()));
        controller.OpenHistoryDetail(content, null);
        var state = views.Single().State;
        var generation = state.Generation;
        await controller.CopyAsync(state.Reference, generation, false);
        clipboard.Writes.Should().BeEmpty("rendering does not grant disclosure consent");
        await controller.CopyAsync(state.Reference, generation, true);
        var complete = clipboard.Writes.Should().ContainSingle().Subject;
        complete.Text.Should().Be(rendered ? "Heading\n\nText & source" : source);
        complete.Html.Should().Be(rendered && richClipboardQualified ? "<h2>Heading</h2><p>Text &amp; source</p>" : null);
        complete.Markdown.Should().BeNull();
        state.Status.Should().Contain(rendered ? "rendered static HTML" : "Exact source");
        await controller.CopyAsync(state.Reference, generation, true, 0, 3);
        clipboard.Writes[1].Text.Should().Be(state.ActiveText[..3]);
        clipboard.Writes[1].Html.Should().BeNull("static HTML rich selection is not admitted");
        await controller.CopyAsync(state.Reference, generation, true, representation: DetailCopyRepresentation.ExactSource);
        clipboard.Writes[2].Text.Should().Be(source);
        clipboard.Writes[2].Html.Should().BeNull();
        state.SetSource(true);
        await controller.CopyAsync(state.Reference, generation, true);
        clipboard.Writes[3].Text.Should().Be(source);
        clipboard.Writes[3].Html.Should().BeNull();
        await controller.CopyAsync(state.Reference, generation + 1, true);
        privateAccess = false;
        await controller.CopyAsync(state.Reference, generation, true);
        controller.ClearForPrivacy();
        await controller.CopyAsync(state.Reference, generation, true);
        clipboard.Writes.Should().HaveCount(4);
        views.Single().Cleared.Should().BeTrue();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task HtmlAvailabilityAndChecklistQualificationKeepIndependentExactPrivateLifetimes(
        bool htmlAvailable, bool checklistQualified)
    {
        var views = new List<FakeView>();
        var htmlLive = true;
        var clipboard = new NoClipboard();
        using var controller = new DetailWindowController(new NoDocuments(), () => true,
            new(NullLogger<NativeDetailRenderer>.Instance, pipeTablesAvailable: true,
                checklistsAvailable: checklistQualified), clipboard,
            (state, _, _) =>
            {
                var view = new FakeView(state);
                views.Add(view);
                return view;
            }, NullLogger<DetailWindowController>.Instance,
            new(NullLogger<StaticHtmlDetailRenderer>.Instance, available: htmlAvailable),
            markdownDisplay: (_, _) => Task.FromResult(MarkdownDisplayMode.Rendered));
        var html = Content("<h2>Private HTML</h2>");
        var request = HostRequest.Create(RequestOrigin.LocalUi);
        const string checklistSource = "- [ ] Private checklist\r\n";
        var checklist = new AdmittedDetailContent(new(new(Guid.NewGuid()), 1), DetailContentKind.Markdown,
            DetailContentOrigin.FinalizedResponse, DetailSensitivity.DisclosureConfirmationRequired,
            "Exact assistant answer", "Host-issued immutable test answer", checklistSource,
            new(request.SessionId, request.RequestId, request.TaskId));
        (await controller.OpenCurrentResponseAsync(html, null, () => htmlLive, TestContext.Current.CancellationToken)).Should().BeTrue();
        (await controller.OpenCurrentResponseAsync(checklist, null, () => true, TestContext.Current.CancellationToken)).Should().BeTrue();
        views[0].State.ActiveText.Should().Be(htmlAvailable ? "Private HTML" : html.Source);
        views[0].State.Status.Should().Contain(StaticHtmlProfile.Name);
        views[1].State.RenderState.Should().Be(checklistQualified ? DetailRenderState.Rendered : DetailRenderState.SourceFallback);
        views[1].State.Status.Should().Contain(NativeMarkdownChecklistProfile.Name);
        views[1].State.ActiveText.Should().Contain(checklistQualified ? "Unchecked: Private checklist" : checklistSource);
        views[1].State.SetSource(true);
        views[1].State.ActiveText.Should().Be(checklistSource);
        var htmlGeneration = views[0].State.Generation;
        htmlLive = false;
        controller.RetireUnavailableCurrentResponses();
        views[0].Cleared.Should().BeTrue();
        views[0].State.ActiveText.Should().BeEmpty();
        views[0].State.CompleteRender(htmlGeneration, "late HTML", "Late", false).Should().BeFalse();
        views[1].Cleared.Should().BeFalse();
        views[1].State.ActiveText.Should().Be(checklistSource);
        await controller.CopyAsync(checklist.Reference, views[1].State.Generation, true);
        clipboard.Writes.Should().Be(0);
        controller.ClearForPrivacy();
        views.Should().OnlyContain(view => view.Cleared && view.State.Content == null);
    }

    private static AdmittedDetailContent Content(string source)
    {
        var request = HostRequest.Create(RequestOrigin.LocalUi);
        return new(new(new(Guid.NewGuid()), 1), DetailContentKind.StaticHtml,
            DetailContentOrigin.FinalizedResponse, DetailSensitivity.DisclosureConfirmationRequired,
            "Static result", "Exact host snapshot", source,
            sessionSource: new(request.SessionId, request.RequestId, request.TaskId));
    }

    private sealed class NoDocuments : IUserDocumentationProvider
    {
        public IReadOnlyList<UserDocumentationPage> GetPages() => [];
        public UserDocumentationPage GetStartPage() => throw new InvalidOperationException("No guide source is admitted by this result test.");
    }

    private sealed class NoClipboard : IDetailClipboard
    {
        public int Writes { get; private set; }
        public Task WriteAsync(IDetailView view, string source, string? htmlFragment, string? markdownSource)
        {
            Writes++;
            throw new InvalidOperationException("A static result must not acquire clipboard authority.");
        }
    }

    private sealed class RecordingClipboard : IDetailClipboard
    {
        internal List<(string Text, string? Html, string? Markdown)> Writes { get; } = [];
        public Task WriteAsync(IDetailView view, string source, string? htmlFragment, string? markdownSource)
        {
            Writes.Add((source, htmlFragment, markdownSource));
            return Task.CompletedTask;
        }
    }

    private sealed class FakeView(DetailViewerState state) : IDetailView
    {
        public DetailViewerState State { get; } = state;
        public bool Cleared { get; private set; }
        public event EventHandler? Closed;
        public void ShowOwned(Window? owner) { }
        public void Activate() { }
        public void ClearAndClose()
        {
            Cleared = true;
            State.Close();
            Closed?.Invoke(this, EventArgs.Empty);
        }
    }
}

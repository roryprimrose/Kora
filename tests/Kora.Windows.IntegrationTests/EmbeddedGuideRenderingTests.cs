using AwesomeAssertions;

using Kora.Application.Documentation;
using Kora.Core.Presentation;
using Kora.Controls;
using Kora.NativeUxFixture;

using Avalonia.Controls;

using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class EmbeddedGuideRenderingTests
{
    private static readonly EmbeddedUserDocumentationProvider Documents = new();

    public static TheoryData<string> PageIds => new(Documents.GetPages().Select(page => page.Id));

    [Fact]
    public void EveryGuideLinkNamesAnEmbeddedPageAndExistingHeadingOrASetting()
    {
        var pages = Documents.GetPages();
        var renderer = new NativeDetailRenderer(NullLogger<NativeDetailRenderer>.Instance);
        var results = pages.ToDictionary(page => page.Id,
            page => renderer.Render(page.Markdown, images: Documents.GetImages(), guide: true), StringComparer.Ordinal);
        foreach (var page in pages)
        {
            var result = results[page.Id];
            result.IsFallback.Should().BeFalse($"{page.Id}: {result.Status}");
            var links = result.Sections.SelectMany(section => section.GuideLinks).ToArray();
            var destinations = Markdown.Parse(page.Markdown).Descendants<Inline>()
                .Where(node => node is LinkInline { IsImage: false } or AutolinkInline)
                .Select(node => node is LinkInline link ? link.Url : ((AutolinkInline)node).Url);
            links.Select(link => link.Destination).Should().Equal(destinations, page.Id);
            foreach (var link in links)
            {
                var reason = $"{page.Id}.md links to {link.Destination}";
                link.LabelEnd.Should().BeGreaterThan(link.Start, reason);
                if (link.SettingId is not null) { continue; }
                var target = link.ResolvePage(page, pages);
                target.Should().NotBeNull(reason);
                if (target!.Value.Heading is { } heading)
                {
                    results[target.Value.Page.Id].Sections.Select(section => section.HeadingId)
                        .Should().ContainSingle(id => id == heading, reason);
                }
            }
        }
    }

    [Fact]
    public Task EveryGuideSettingLinkShowsOneCurrentSetting() => HeadlessSession.RunAsync(async () =>
    {
        using var fixture = new NativeUxFixtureSession(Path.GetTempPath());
        await fixture.InitializeAsync();
        var window = new SettingsWindow(fixture.Main);
        try
        {
            window.Show();
            var browser = window.FindControl<SettingsBrowser>("SettingsTabs")!;
            var renderer = new NativeDetailRenderer(NullLogger<NativeDetailRenderer>.Instance);
            var targets = Documents.GetPages().SelectMany(page => renderer.Render(page.Markdown,
                    images: Documents.GetImages(), guide: true).Sections.SelectMany(section => section.GuideLinks)
                .Where(link => link.Destination.StartsWith("setting:", StringComparison.Ordinal))
                .Select(link => (page.Id, Link: link))).ToArray();
            targets.Should().NotBeEmpty();
            foreach (var (page, link) in targets)
            {
                var reason = $"{page}.md links to {link.Destination}";
                var id = link.SettingId;
                id.Should().NotBeNull(reason);
                browser.SettingIds.Should().Contain(id!, reason);
                window.ShowFilter(id!);
                browser.MatchCount.Should().Be(1, reason);
                browser.IsSettingVisible(id!).Should().BeTrue(reason);
            }
        }
        finally { window.Close(); }
    });

    [Theory]
    [MemberData(nameof(PageIds))]
    public Task GuideRendersNativelyInTheDocumentationWindowAndDetails(string pageId) => HeadlessSession.RunAsync(() =>
    {
        var page = Documents.GetPages().Single(item => string.Equals(item.Id, pageId, StringComparison.Ordinal));
        // Production composes both surfaces with the default profile set; tables remain unqualified.
        var renderer = new NativeDetailRenderer(NullLogger<NativeDetailRenderer>.Instance);

        var guide = renderer.Render(page.Markdown, images: Documents.GetImages());
        var details = renderer.Render(page.Markdown, DetailContentKind.Markdown, format: NativeDetailFormat.PipeTablesV2,
            images: Documents.GetImages());

        guide.IsFallback.Should().BeFalse(guide.Status);
        details.IsFallback.Should().BeFalse(details.Status);
        MarkdownDocumentRenderer.RequiresFinalSourceFallback(details).Should().BeFalse();
    });
}

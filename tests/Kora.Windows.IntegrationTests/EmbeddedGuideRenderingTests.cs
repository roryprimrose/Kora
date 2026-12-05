using AwesomeAssertions;

using Kora.Application.Documentation;
using Kora.Core.Presentation;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class EmbeddedGuideRenderingTests
{
    private static readonly EmbeddedUserDocumentationProvider Documents = new();

    [Theory]
    [InlineData("windows-and-tray")]
    [InlineData("sessions-window")]
    [InlineData("commands")]
    [InlineData("commands-records-and-devices")]
    [InlineData("commands-window-tasks")]
    [InlineData("commands-tasks")]
    [InlineData("commands-settings-tasks")]
    [InlineData("settings")]
    [InlineData("settings-appearance-and-voice")]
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

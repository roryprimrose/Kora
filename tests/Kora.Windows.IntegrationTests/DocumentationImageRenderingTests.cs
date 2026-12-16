using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Styling;

using AwesomeAssertions;

using Kora.Application.Documentation;
using Kora.Core.Presentation;
using Kora.NativeUxFixture;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class DocumentationImageRenderingTests
{
    private const string Listening = "images/presence-listening.png";
    private const string PresenceStatesPage = "presence-states";
    private const string ListeningAlternative = "Kora presence in the listening state: teal dots";
    private static readonly EmbeddedUserDocumentationProvider Documents = new();

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "WFO2000",
        Justification = "Each test operation intentionally receives an independent renderer.")]
    private static NativeDetailRenderer Renderer => new(NullLogger<NativeDetailRenderer>.Instance, pipeTablesAvailable: true);

    [Fact]
    public Task EmbeddedPresenceGuideRendersBundledImagesWithTextAlternatives() => HeadlessSession.RunAsync(() =>
    {
        var page = Documents.GetPages().Single(item => string.Equals(item.Id, PresenceStatesPage, StringComparison.Ordinal));

        var result = Renderer.Render(page.Markdown, images: Documents.GetImages());

        result.IsFallback.Should().BeFalse(result.Status);
        result.Status.Should().Contain("Bundled images appear with their text alternatives.")
            .And.Contain("Nothing is loaded from external files or the network.");
        result.Sections.Where(section => section.Image is not null).Select(section => section.Image!.Asset.Reference)
            .Should().BeEquivalentTo(Documents.GetImages().Keys);
        result.SemanticText.Should().Contain("Image: " + ListeningAlternative)
            .And.NotContain("destination: images/");
        result.ClipboardHtml.Should().Contain("<p>Image: " + ListeningAlternative + "</p>")
            .And.NotContain("<img").And.NotContain(Listening);
        var controls = MarkdownDocumentRenderer.CreateControls(result);
        controls.Should().HaveCount(result.Sections.Count);
        controls.OfType<NativeDocumentImage>().Should().HaveCount(7);
    });

    [Fact]
    public Task EmbeddedImagesStayUnsupportedWithoutTheHostCatalogue() => HeadlessSession.RunAsync(() =>
    {
        var page = Documents.GetPages().Single(item => string.Equals(item.Id, PresenceStatesPage, StringComparison.Ordinal));

        var result = Renderer.Render(page.Markdown);

        result.IsFallback.Should().BeTrue();
        result.Status.Should().Contain("Unsupported image");
        result.Sections.Should().BeEmpty();
    });

    [Fact]
    public Task EveryEmbeddedGuideImageReferenceResolves() => HeadlessSession.RunAsync(() =>
    {
        foreach (var page in Documents.GetPages())
        {
            Renderer.Render(page.Markdown, images: Documents.GetImages()).Status
                .Should().NotContain("Unsupported image", because: $"{page.Id} must reference only bundled images");
        }
    });

    [Fact]
    public Task StandaloneImageInsideListKeepsItsPrefixAndImageControl() => HeadlessSession.RunAsync(() =>
    {
        var result = Renderer.Render($"- ![{ListeningAlternative}]({Listening})", images: Documents.GetImages());

        result.IsFallback.Should().BeFalse(result.Status);
        result.SemanticText.Should().Be("- Image: " + ListeningAlternative);
        result.Sections.Single().Image!.AlternativeText.Should().Be(ListeningAlternative);
        MarkdownDocumentRenderer.CreateControls(result).Single().Should().BeOfType<NativeDocumentImage>();
    });

    [Theory]
    [InlineData("![Missing](images/presence-missing.png)", false)]
    [InlineData("![Listening](IMAGES/presence-listening.png)", false)]
    [InlineData("![Listening](./images/presence-listening.png)", false)]
    [InlineData("Before ![Listening](images/presence-listening.png)", false)]
    [InlineData("![](images/presence-listening.png)", false)]
    [InlineData("![   ](images/presence-listening.png)", false)]
    [InlineData("![*Listening*](images/presence-listening.png)", false)]
    [InlineData("![Listening](images/presence-listening.png \"title\")", false)]
    [InlineData("[![Listening](images/presence-listening.png)](https://example.invalid)", false)]
    [InlineData("# ![Listening](images/presence-listening.png)", false)]
    [InlineData("| a |\n| --- |\n| ![Listening](images/presence-listening.png) |", true)]
    public Task ImagesOutsideTheAdmittedShapeKeepExactSourceFallback(string source, bool tables) =>
        HeadlessSession.RunAsync(() =>
        {
            var result = Renderer.Render(source,
                format: tables ? NativeDetailFormat.PipeTablesV2 : NativeDetailFormat.TextV1, images: Documents.GetImages());

            result.IsFallback.Should().BeTrue();
            result.Status.Should().Contain("Unsupported image");
            result.Source.Should().Be(source);
            result.Sections.Should().BeEmpty();
        });

    [Fact]
    public Task ImageDecodesWhileAttachedFollowsThemeAndReleasesOnDetach() => HeadlessSession.RunAsync(() =>
    {
        var asset = Documents.GetImages()[Listening];
        var control = new NativeDocumentImage(new(asset, ListeningAlternative));
        control.Bitmap.Should().BeNull("nothing is decoded before the control is shown");
        var window = new Window { Content = control, RequestedThemeVariant = ThemeVariant.Dark };
        window.Show();
        try
        {
            var image = control.Child.Should().BeOfType<Image>().Subject;
            AutomationProperties.GetName(image).Should().Be(ListeningAlternative);
            control.Bitmap!.PixelSize.Width.Should().Be(asset.PixelWidth);
            control.MaxWidth.Should().Be(asset.PixelWidth / 2d);
            control.ShowsLightThemeVariant.Should().BeFalse();
            var dark = control.Bitmap;

            window.RequestedThemeVariant = ThemeVariant.Light;

            control.ShowsLightThemeVariant.Should().BeTrue();
            control.Bitmap.Should().NotBeSameAs(dark);
            image.Source.Should().BeSameAs(control.Bitmap);

            window.Content = null;

            control.Bitmap.Should().BeNull();
            image.Source.Should().BeNull();
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task ImageWithoutLightVariantKeepsDefaultPictureInLightTheme() => HeadlessSession.RunAsync(() =>
    {
        var listening = Documents.GetImages()[Listening];
        var asset = new UserDocumentationImage("images/single.png", listening.Png.ToArray(), null);
        var control = new NativeDocumentImage(new(asset, "Single"));
        var window = new Window { Content = control, RequestedThemeVariant = ThemeVariant.Light };
        window.Show();
        try
        {
            control.Bitmap.Should().NotBeNull();
            control.ShowsLightThemeVariant.Should().BeFalse();
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task UndecodableImageShowsExplicitUnavailableTextInsteadOfAPicture() => HeadlessSession.RunAsync(() =>
    {
        var bytes = Documents.GetImages()[Listening].Png.ToArray();
        Array.Fill(bytes, (byte)0, 33, bytes.Length - 33);
        var control = new NativeDocumentImage(new(new UserDocumentationImage("images/broken.png", bytes, null), "Broken"));
        var window = new Window { Content = control };
        window.Show();
        try
        {
            control.Bitmap.Should().BeNull();
            control.Child.Should().BeOfType<TextBlock>().Which.Text.Should().Be("Image unavailable: Broken");
            window.RequestedThemeVariant = ThemeVariant.Light;
            control.Child.Should().BeOfType<TextBlock>();
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task DetailsShowBundledImagesOnlyForTheEmbeddedPageRoute() => HeadlessSession.RunAsync(() =>
    {
        var page = Documents.GetPages().Single(item => string.Equals(item.Id, PresenceStatesPage, StringComparison.Ordinal));
        var rendered = new List<NativeDocumentResult>();
        var windows = new List<DetailWindow>();
        using var controller = new DetailWindowController(Documents, () => true,
            new(NullLogger<NativeDetailRenderer>.Instance, pipeTablesAvailable: true), new NoClipboard(),
            (state, result, copy) =>
            {
                rendered.Add(result);
                var window = new DetailWindow(state, result, copy);
                windows.Add(window);
                return window;
            }, NullLogger<DetailWindowController>.Instance);
        var owner = new Window();
        owner.Show();
        try
        {
            controller.OpenEmbeddedPage(page, owner).Should().Contain("Bundled images appear with their text alternatives.")
                .And.Contain("Nothing is loaded from external files or the network.");
            rendered.Single().Sections.Count(section => section.Image is not null).Should().Be(7);
            windows.Single().GetLogicalDescendants().OfType<NativeDocumentImage>().Should().HaveCount(7);

            controller.BindHistoryAccess(() => true);
            var history = new AdmittedDetailContent(new(new(Guid.NewGuid()), 1), DetailContentKind.Markdown,
                DetailContentOrigin.SessionHistory, DetailSensitivity.DisclosureConfirmationRequired,
                "History", "Exact receipt", page.Markdown, historySession: new(Guid.NewGuid()));
            controller.OpenHistoryDetail(history, owner).Should().Contain("Unsupported image");
            rendered[1].IsFallback.Should().BeTrue();
            windows[1].GetLogicalDescendants().OfType<NativeDocumentImage>().Should().BeEmpty();
        }
        finally { owner.Close(); }
    });

    [Fact]
    public async Task DocumentationWindowShowsBundledImagesForTheSelectedGuide()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new NativeUxFixtureSession(Path.GetTempPath());
            await fixture.InitializeAsync();
            var page = fixture.Documents.GetPages()
                .Single(item => string.Equals(item.Id, PresenceStatesPage, StringComparison.Ordinal));
            var guide = new DocumentationWindow(fixture.Documents, fixture.Main);
            try
            {
                guide.Show();
                var navigation = guide.FindControl<StackPanel>("NavigationPanel")!;
                navigation.Children.OfType<Button>().Single(button => Equals(button.Content, page.Title))
                    .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

                var images = guide.FindControl<StackPanel>("DocumentPanel")!.Children.OfType<NativeDocumentImage>().ToArray();

                images.Should().HaveCount(7);
                images.Should().OnlyContain(image => image.Bitmap != null);
            }
            finally { guide.Close(); }
        });
    }

    private sealed class NoClipboard : IDetailClipboard
    {
        public Task WriteAsync(IDetailView view, string source, string? htmlFragment, string? markdownSource) =>
            throw new InvalidOperationException("No clipboard write is expected.");
    }
}

using AwesomeAssertions;

using Kora.Application.Documentation;
using Kora.Application.Visuals;
using Kora.Core;
using Kora.Core.Configuration;
using Kora.Core.Presentation;
using Kora.Windows.IntegrationTests.Audio;
using Kora.Windows.Presentation;

using SkiaSharp;

namespace Kora.Windows.IntegrationTests.Presentation;

// Bundled help pictures are produced by the production presence projection and DIB drawing path.
// Set KORA_UPDATE_DOCUMENTATION_IMAGES=1 to rewrite docs/images, then rebuild and rerun to verify.
public sealed class PresenceDocumentationImageTests
{
    private const string UpdateVariable = "KORA_UPDATE_DOCUMENTATION_IMAGES";
    private const double DisplaySize = 200;
    private const int ChannelTolerance = 2;
    // Matches the light-theme particle colour used by PresenceRenderWorker and PresenceControl.
    private const double LightThemeColorFactor = 0.55;
    private static readonly TimeSpan WarmUp = TimeSpan.FromSeconds(60);

    private static readonly AssistantState[] States =
    [
        AssistantState.Information, AssistantState.Listening, AssistantState.Calculating, AssistantState.Waiting,
        AssistantState.Executing, AssistantState.Success, AssistantState.Failure,
    ];

    [WindowsFact]
    public void BundledPresenceStateImagesMatchProductionPresenceDrawing()
    {
        var rendered = States.ToDictionary(
            state => $"images/presence-{state.ToString().ToLowerInvariant()}.png",
            state => (Default: Render(state, lightTheme: false), Light: Render(state, lightTheme: true)),
            StringComparer.Ordinal);
        if (string.Equals(Environment.GetEnvironmentVariable(UpdateVariable), "1", StringComparison.Ordinal))
        {
            var directory = FindDocumentationImageDirectory();
            foreach (var (reference, images) in rendered)
            {
                var name = Path.GetFileNameWithoutExtension(reference);
                File.WriteAllBytes(Path.Combine(directory, name + ".png"), images.Default);
                File.WriteAllBytes(Path.Combine(directory, name + ".light.png"), images.Light);
            }
            Assert.Skip($"Rewrote {rendered.Count * 2} presence images in {directory}; rebuild and rerun to verify.");
        }

        var bundled = new EmbeddedUserDocumentationProvider().GetImages();
        bundled.Keys.Where(key => key.StartsWith("images/presence-", StringComparison.Ordinal))
            .Should().BeEquivalentTo(rendered.Keys);
        foreach (var (reference, images) in rendered)
        {
            var image = bundled[reference];
            image.PixelWidth.Should().Be((int)DisplaySize * UserDocumentationImage.PixelsPerDisplayUnit);
            image.LightThemePng.HasValue.Should().BeTrue(because: $"{reference} needs a light-theme variant");
            AssertSamePixels(reference, image.Png.ToArray(), images.Default);
            AssertSamePixels(reference + " (light)", image.LightThemePng!.Value.ToArray(), images.Light);
        }
    }

    private static byte[] Render(AssistantState state, bool lightTheme)
    {
        var field = new PresenceParticleField();
        for (var elapsed = TimeSpan.Zero; elapsed < WarmUp; elapsed += PresenceAnimation.FrameInterval)
        {
            field.Advance(AssistantState.Information, PresenceAnimation.FrameInterval,
                PresenceSettings.DefaultDotDensityPercent, PresenceSettings.DefaultMovementSpeedPercent, reducedMotion: false);
        }
        var particles = new PresenceParticle[PresenceSettings.GetParticleCount(PresenceSettings.MaximumDotDensityPercent)];
        var count = field.Project(particles, PresenceSettings.DefaultDotDensityPercent,
            PresenceSettings.DefaultDotSizePercent, DisplaySize, DisplaySize, speechScale: 1);
        var color = new PresenceAnimation(state).Current.Color;
        var factor = lightTheme ? LightThemeColorFactor : 1;
        var pixels = (int)DisplaySize * UserDocumentationImage.PixelsPerDisplayUnit;
        using var dib = new WindowsPresenceDib(pixels, pixels);
        dib.Draw(particles.AsSpan(0, count), UserDocumentationImage.PixelsPerDisplayUnit,
            (byte)Math.Round(color.Red * factor), (byte)Math.Round(color.Green * factor),
            (byte)Math.Round(color.Blue * factor), opacity: 1);
        var info = new SKImageInfo(pixels, pixels, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var image = SKImage.FromPixelCopy(info, dib.CopyPixels(), dib.Stride);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private static void AssertSamePixels(string reference, byte[] bundled, byte[] rendered)
    {
        using var expected = SKBitmap.Decode(rendered);
        using var actual = SKBitmap.Decode(bundled);
        actual.Should().NotBeNull(because: $"{reference} must decode");
        (actual.Width, actual.Height).Should().Be((expected.Width, expected.Height), because: reference);
        var differing = actual.Bytes.Zip(expected.Bytes).Count(pair => Math.Abs(pair.First - pair.Second) > ChannelTolerance);
        differing.Should().Be(0,
            because: $"{reference} must match production presence drawing; set {UpdateVariable}=1 to regenerate");
    }

    private static string FindDocumentationImageDirectory()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Kora.slnx")))
            {
                var images = Path.Combine(directory.FullName, "docs", "images");
                Directory.CreateDirectory(images);
                return images;
            }
        }
        throw new DirectoryNotFoundException("The Kora repository root containing Kora.slnx was not found.");
    }
}

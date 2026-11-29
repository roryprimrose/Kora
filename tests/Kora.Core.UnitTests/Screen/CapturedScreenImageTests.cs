using System.Collections.Immutable;
using System.Security.Cryptography;
using AwesomeAssertions;
using Kora.Core.Screen;
using static Kora.Core.UnitTests.Screen.ScreenTestData;

namespace Kora.Core.UnitTests.Screen;

public sealed class CapturedScreenImageTests
{
    [Fact]
    public void Valid_png_keeps_its_exact_bytes_and_host_computed_digest()
    {
        var png = Png(7);

        var image = new CapturedScreenImage("Display 1 (primary)", 1568, 1, png);

        image.Label.Should().Be("Display 1 (primary)");
        image.Width.Should().Be(1568);
        image.Height.Should().Be(1);
        image.Png.Should().Equal(png);
        image.Digest.Should().Be(Convert.ToHexStringLower(SHA256.HashData(png.AsSpan())))
            .And.HaveLength(64).And.NotBe(Image(marker: 8).Digest);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Display\n1")]
    [InlineData("Display\u00071")]
    public void Labels_must_be_printable(string label) =>
        FluentActions.Invoking(() => Image(label)).Should().Throw<InvalidDataException>();

    [Fact]
    public void Label_length_is_bounded_inclusively()
    {
        Image(new string('a', CapturedScreenImage.MaximumLabelLength)).Label.Should().HaveLength(160);
        FluentActions.Invoking(() => Image(new string('a', CapturedScreenImage.MaximumLabelLength + 1)))
            .Should().Throw<InvalidDataException>();
        FluentActions.Invoking(() => Image(null!)).Should().Throw<InvalidDataException>();
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(1569, 10)]
    [InlineData(10, 0)]
    [InlineData(10, 1569)]
    public void Dimensions_must_fit_the_host_bound(int width, int height) =>
        FluentActions.Invoking(() => Image(width: width, height: height)).Should().Throw<InvalidDataException>();

    [Fact]
    public void Only_bounded_png_bytes_are_admitted()
    {
        foreach (var bytes in new ImmutableArray<byte>[]
        {
            default,
            [],
            [0x89, 0x50, 0x4E, 0x47],
            [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46],
            Png().AddRange(new byte[ScreenImageBounds.MaximumPngBytes]),
        })
        {
            FluentActions.Invoking(() => new CapturedScreenImage("Display 1", 10, 10, bytes)).Should().Throw<InvalidDataException>();
        }
        var limit = Png().AddRange(new byte[ScreenImageBounds.MaximumPngBytes - Png().Length]);
        new CapturedScreenImage("Display 1", 10, 10, limit).Png.Length.Should().Be(ScreenImageBounds.MaximumPngBytes);
    }

    [Fact]
    public void Display_monitor_validity_requires_every_native_field_in_range()
    {
        var valid = Monitor(1, 0);
        valid.IsValid.Should().BeTrue();
        (valid with { Number = 64, ScalePercent = 500, OrientationDegrees = 270 }).IsValid.Should().BeTrue();
        foreach (var orientation in new[] { 90, 180 }) { (valid with { OrientationDegrees = orientation }).IsValid.Should().BeTrue(); }
        foreach (var invalid in new[]
        {
            valid with { Number = 0 },
            valid with { Number = 65 },
            valid with { DeviceName = " " },
            valid with { DeviceName = new string('a', 65) },
            valid with { Bounds = new(0, 0, 0, 1080) },
            valid with { Bounds = new(0, 0, 1920, 0) },
            valid with { ScalePercent = 99 },
            valid with { ScalePercent = 501 },
            valid with { OrientationDegrees = 45 },
        })
        {
            invalid.IsValid.Should().BeFalse();
        }
        (valid with { DeviceName = new string('a', 64) }).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Rectangle_centres_use_integer_halves() =>
        new ScreenRectangle(-1920, 100, 1921, 1081).Should().Match<ScreenRectangle>(rectangle =>
            rectangle.CenterX == -960 && rectangle.CenterY == 640 && !rectangle.IsEmpty);
}

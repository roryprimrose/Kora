using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Application.ViewModels;
using Kora.Core.Auditing;
using Kora.Core.Configuration;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData(75)]
    [InlineData(100)]
    [InlineData(200)]
    public async Task ReaderTypographyUsesExactBoundsAndOneCanonicalNativeCommandResetService(int percent)
    {
        var fixture = await Fixture.CreateInitializedAsync();
        fixture.ViewModel.ReaderTextScaleMinimum.Should().Be(75);
        fixture.ViewModel.ReaderTextScaleMaximum.Should().Be(200);
        fixture.ViewModel.ReaderTextScalePercent.Should().Be(100);
        var original = (fixture.ViewModel.ResponseTitle, fixture.ViewModel.ResponseBody);
        fixture.ViewModel.ReaderTextScalePercent = percent;
        await fixture.ViewModel.AppearanceUpdate;
        fixture.ViewModel.ReaderTextScalePercent.Should().Be(percent);
        fixture.ViewModel.EnsureReaderTypographyAvailable();
        await fixture.ViewModel.ResetReaderTextScaleCommand.ExecuteAsync();
        fixture.ViewModel.ReaderTextScalePercent.Should().Be(100);
        (fixture.ViewModel.ResponseTitle, fixture.ViewModel.ResponseBody).Should().Be(original);
        await fixture.ViewModel.ExecuteAppearanceCommandAsync(
            AppearanceCommand.Parse("set settings.appearance.theme-and-reading.reader-text-scale to 200", "Kora")!, SecurityAuditInitiator.TypedCommand);
        fixture.ViewModel.ReaderTextScalePercent.Should().Be(200);
        fixture.ViewModel.ResponseTitle.Should().Be("Appearance setting saved.");
        await fixture.ViewModel.ExecuteAppearanceCommandAsync(
            AppearanceCommand.Parse("status settings.appearance.theme-and-reading.reader-text-scale", "Kora")!, SecurityAuditInitiator.TypedCommand);
        fixture.ViewModel.ResponseBody.Should().Contain("settings.appearance.theme-and-reading.reader-text-scale = 200 percent").And.Contain("Saved preference");
    }

    [Fact]
    public async Task CorrectingReadingSizeRetiresOnlyItsOwnCurrentFailure()
    {
        var fixture = await Fixture.CreateInitializedAsync();
        var main = fixture.ViewModel;
        main.ReaderTextScalePercent = 201;
        await main.AppearanceUpdate;
        var error = main.ResponseTitle;
        error.Should().Contain("App text size");

        main.IsReducedMotionEnabled = true;
        await main.AppearanceUpdate;
        main.ResponseTitle.Should().Be(error);
        main.ReaderTextScalePercent = 125;
        await main.AppearanceUpdate;
        fixture.AppearancePreferences.ReaderTextScalePercent.Should().Be(125);
        main.ResponseTitle.Should().BeEmpty();
        main.ResponseBody.Should().BeEmpty();

        main.ReaderTextScalePercent = 201;
        await main.AppearanceUpdate;
        main.ResponseTitle.Should().Be(error);
        await fixture.RunAsync("get settings.appearance.theme-and-reading.theme");
        var reply = main.ResponseBody;
        reply.Should().Contain("settings.appearance.theme-and-reading.theme");
        await main.ResetReaderTextScaleCommand.ExecuteAsync();
        main.ResponseBody.Should().Be(reply, "an intervening response no longer belongs to the invalid edit");
    }

    [Theory]
    [InlineData("disk")]
    [InlineData("access")]
    [InlineData("data")]
    [InlineData("origin")]
    [InlineData("range")]
    public async Task ReaderTypographyFailureIsExplicitAndNeverReportedAsSaved(string failure)
    {
        var fixture = await Fixture.CreateInitializedAsync();
        fixture.AppearancePreferences.SaveException = failure switch
        {
            "disk" => new IOException("reader disk full"),
            "access" => new UnauthorizedAccessException("reader access denied"),
            "data" => new InvalidDataException("reader corrupt"),
            "origin" => new InvalidOperationException("reader admission changed"),
            _ => null,
        };
        fixture.ViewModel.ReaderTextScalePercent = string.Equals(failure, "range", StringComparison.Ordinal) ? 201 : 75;
        await fixture.ViewModel.AppearanceUpdate;
        fixture.ViewModel.ReaderTextScalePercent.Should().Be(100);
        fixture.ViewModel.ResponseTitle.Should().Be("Text size isn't available. Check App text size in Settings > Appearance before opening the reader.");
        fixture.ViewModel.AppearanceSettingStatus.Should().Be("The appearance change couldn't be confirmed. Check the saved setting and its audit result before changing it again.");
        if (!string.Equals(failure, "range", StringComparison.Ordinal))
        {
            var open = fixture.ViewModel.EnsureReaderTypographyAvailable;
            open.Should().Throw<InvalidOperationException>().WithMessage("*text scale is unavailable*");
        }
    }

    [Fact]
    public async Task LockedHostCannotChangeReaderScaleOrUseItsPreferenceAsContentAuthority()
    {
        var fixture = await Fixture.CreateInitializedAsync();
        fixture.Session.IsUnlocked = false;
        fixture.ViewModel.ReaderTextScalePercent = 75;
        fixture.ViewModel.ReaderTextScalePercent.Should().Be(100);
        fixture.AppearancePreferences.ReaderTextScalePercent.Should().BeNull();
        fixture.ViewModel.ResponseTitle.Should().Be("Appearance settings are unavailable.");
    }
}

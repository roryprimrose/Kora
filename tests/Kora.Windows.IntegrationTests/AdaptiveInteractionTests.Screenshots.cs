using System.Collections.Immutable;

using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Screen;

namespace Kora.Windows.IntegrationTests;

public sealed partial class AdaptiveInteractionTests
{
    private const string ScreenshotLabel = "Monitor 2 (right)";

    [Fact]
    public async Task RetainedTurnScreenshotShowsAccessibleThumbnailAndOpensExactImageInExpandedDetails()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture(screenshots: true);
            await f.Initialize();
            var request = await RetainScreenshotTurn(f);
            await f.Run("show sessions");
            await f.SelectConversation();
            await f.Model.ReadConversationAsync();
            await f.Model.ScreenshotOperation;
            Dispatcher.UIThread.RunJobs();
            f.Window!.UpdateLayout();
            var view = f.Window.SessionView;

            var thumbnail = RequireThumbnail(view);
            ControlAutomationPeer.CreatePeerForElement(thumbnail)!.GetName().Should().Be(ScreenshotLabel);
            ToolTip.GetTip(thumbnail).Should().Be(ScreenshotLabel + " - open in Details");
            thumbnail.Focusable.Should().BeTrue();
            var preview = (Bitmap)thumbnail.GetVisualDescendants().OfType<Image>().Single().Source!;
            preview.PixelSize.Width.Should().Be(160, "thumbnails are decoded at their presentation width");
            thumbnail.Focus().Should().BeTrue();
            thumbnail.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await view.Operation;
            Dispatcher.UIThread.RunJobs();
            f.Window.UpdateLayout();

            view.DetailsVisible.Should().BeTrue(f.Model.Status);
            view.ActiveScreenshot!.Summary.Request.Should().Be(request.RequestId);
            view.FindControl<TextBlock>("DetailsHeading")!.Text.Should().Be(ScreenshotLabel);
            var panes = view.FindControl<Grid>("ReadingPanes")!;
            panes.ColumnDefinitions[0].ActualWidth.Should().BeApproximately(320, 1);
            var full = view.FindControl<ContentControl>("DetailsContent")!.GetVisualDescendants().OfType<Image>().Single();
            ((Bitmap)full.Source!).PixelSize.Should().Be(new PixelSize(320, 180));
            ControlAutomationPeer.CreatePeerForElement(full)!.GetName().Should().Be(ScreenshotLabel);

            f.Window.FindControl<Button>("HideSessionDetails")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            f.Window.UpdateLayout();
            panes.ColumnDefinitions[0].ActualWidth.Should().BeApproximately(panes.Bounds.Width, 1);
            view.DetailsVisible.Should().BeFalse();
            view.ActiveScreenshot.Should().BeNull();
        });
    }

    [Fact]
    public async Task ScreenshotThumbnailsAndDetailsRetireWithSelectionAndPrivateAdmission()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture(screenshots: true);
            await f.Initialize();
            await RetainScreenshotTurn(f);
            await f.Run("show sessions");
            await f.SelectConversation();
            await f.Model.ReadConversationAsync();
            await f.Model.ScreenshotOperation;
            Dispatcher.UIThread.RunJobs();
            var view = f.Window!.SessionView;
            var thumbnail = RequireThumbnail(view);
            var choice = (ScreenshotThumbnail)thumbnail.DataContext!;
            thumbnail.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await view.Operation;
            view.ActiveScreenshot.Should().BeSameAs(choice);

            await f.Model.SelectAsync(f.Model.Sessions.First(row => row.Authority != f.Conversation.Authority));
            Dispatcher.UIThread.RunJobs();

            view.DetailsVisible.Should().BeFalse();
            view.ActiveScreenshot.Should().BeNull();
            f.Model.ScreenshotThumbnails.Should().BeEmpty();
            var stale = () => f.Model.OpenScreenshotAsync(choice);
            await stale.Should().ThrowAsync<InvalidOperationException>("a retired thumbnail cannot reopen its image");

            await f.SelectConversation();
            await f.Model.ReadConversationAsync();
            await f.Model.ScreenshotOperation;
            f.Model.ScreenshotThumbnails.Should().ContainSingle();
            f.Native.Access.SetOpen(false);
            f.Native.Main.CloseForObservedPrivacyEvent("Synthetic screenshot privacy closure", hidePresentation: true);
            await f.Native.Main.PrivacyClosureTask;
            Dispatcher.UIThread.RunJobs();
            f.Model.ScreenshotThumbnails.Should().BeEmpty("private presentation closure hides retained screenshots");
        });
    }

    private static Button RequireThumbnail(SessionInteractionView view) =>
        view.GetVisualDescendants().OfType<Button>().Should().ContainSingle(button =>
            string.Equals(button.Name, "OpenScreenshot", StringComparison.Ordinal)).Which;

    private static async Task<HostRequest> RetainScreenshotTurn(Fixture f)
    {
        var store = f.Native.Interactions;
        var entry = f.Conversation;
        var metadata = entry.Metadata?.Revision.Value ?? 0;
        var request = new HostRequest(new(Guid.NewGuid()), entry.Authority.SessionId, new(Guid.NewGuid()), RequestOrigin.LocalUi);
        var turn = new ModelTurnProvenance(new(Guid.NewGuid()), request, ModelProviderSelection.OllamaCandidate);
        using var root = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
        await store.RetainConversationMessageAsync(request, entry.Authority.Generation, metadata, "Capture my right monitor",
            static () => true, f.Native.Token);
        await store.BeginConversationExecutionAsync(request, turn, metadata, static () => true, f.Native.Token);
        await store.RetainAsync(request, [new CapturedScreenImage(ScreenshotLabel, 320, 180, Png(320, 180))],
            DateTimeOffset.UtcNow, f.Native.Token);
        await store.CompleteConversationExecutionAsync(request,
            new(ModelTurnOutcome.Succeeded, ModelTurnReason.ProviderOutcome, turn, new("The right monitor shows a dashboard.", null)),
            static () => true, f.Native.Token);
        return request;
    }

    private static ImmutableArray<byte> Png(int width, int height)
    {
        using var bitmap = new WriteableBitmap(new PixelSize(width, height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using var stream = new MemoryStream();
        bitmap.Save(stream, PngBitmapEncoderOptions.Default);
        return [.. stream.ToArray()];
    }
}

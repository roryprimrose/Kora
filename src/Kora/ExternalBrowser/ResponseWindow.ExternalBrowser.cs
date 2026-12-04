using Avalonia.Controls;
using Kora.Application.Network.ExternalBrowser;
using Kora.Application.ViewModels;
using Avalonia.Interactivity;
using Kora.Application.Hosting;
using Kora.Core.Hosting;
using Kora.Core.Presentation;

namespace Kora;

public sealed partial class ResponseWindow
{
    private ExternalBrowserReviewWindow? externalBrowserReviewWindow;
    private MainViewModel? browserVoiceHost;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (browserVoiceHost is not null) { browserVoiceHost.ExternalBrowserVoiceReviewRequested -= OnBrowserVoiceReview; }
        browserVoiceHost = DataContext as MainViewModel;
        if (browserVoiceHost is not null) { browserVoiceHost.ExternalBrowserVoiceReviewRequested += OnBrowserVoiceReview; }
    }

    protected override void OnClosed(EventArgs e)
    {
        if (browserVoiceHost is not null) { browserVoiceHost.ExternalBrowserVoiceReviewRequested -= OnBrowserVoiceReview; }
        browserVoiceHost = null;
        base.OnClosed(e);
    }

    private void OnBrowserVoiceReview(object? sender, ExternalBrowserReview review)
    {
        if (!IsVisible) { throw new InvalidOperationException("The exact web-result presentation is not visible."); }
        ShowExternalBrowserReview(review);
    }

    private void ShowExternalBrowserReview(ExternalBrowserReview review)
    {
        externalBrowserReviewWindow?.Close();
        var opened = new ExternalBrowserReviewWindow(viewModel, review);
        externalBrowserReviewWindow = opened;
        void CloseReview(object? source, EventArgs args) => opened.Close();
        Closed += CloseReview;
        opened.Closed += (_, _) =>
        {
            Closed -= CloseReview;
            if (ReferenceEquals(externalBrowserReviewWindow, opened)) { externalBrowserReviewWindow = null; }
        };
        opened.Show(this);
    }

    private void OnExternalBrowserClicked(object? sender, RoutedEventArgs eventArgs)
    {
        try
        {
            HostRequestRunner.Run(RequestOrigin.LocalUi, () =>
            {
                externalBrowserReviewWindow?.Close();
                if (sender is not Button { Tag: DetailContentReference reference })
                { throw new InvalidOperationException("The exact web-result control was retired."); }
                var review = viewModel.PrepareExternalBrowser(reference);
                ShowExternalBrowserReview(review);
            });
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            viewModel.CancelExternalBrowserReview();
            viewModel.ReportWebResultDetailStatus("External browser unavailable: the exact source was retired or native host/network admission failed. "
                + "Offline/local-only mode denies opening; no mode was changed. Retrieve a fresh source and review again when eligible.");
        }
    }
}

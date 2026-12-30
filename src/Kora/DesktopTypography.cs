using System.ComponentModel;

using Avalonia.Controls;
using Avalonia.Markup.Xaml.MarkupExtensions;

using Kora.Application.ViewModels;
using Kora.Core.Configuration;

namespace Kora;

internal sealed class DesktopTypography
{
    private int currentPercent = ReaderTextScaleSettings.DefaultPercent;

    internal ResourceDictionary Resources { get; } = new()
    {
        MergedDictionaries = { Sizes(ReaderTextScaleSettings.DefaultPercent) },
    };

    internal static DynamicResourceExtension Size(int baseline) => new($"KoraSize{baseline}");

    internal static void BindDocument(TextBlock paragraph)
    {
        var baseline = paragraph.FontSize;
        paragraph.Bind(TextBlock.FontSizeProperty, new DynamicResourceExtension($"KoraSize{baseline}"));
        paragraph.Bind(TextBlock.LineHeightProperty, new DynamicResourceExtension($"KoraDocumentLine{baseline}"));
    }

    internal IDisposable Bind(MainViewModel host)
    {
        Apply(host.ReaderTextScalePercent);
        host.PropertyChanged += OnChanged;
        return new Subscription(host, OnChanged);

        void OnChanged(object? sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName is nameof(MainViewModel.ReaderTextScalePercent)) { Apply(host.ReaderTextScalePercent); }
        }
    }

    private sealed class Subscription(MainViewModel host, PropertyChangedEventHandler handler) : IDisposable
    {
        public void Dispose() => host.PropertyChanged -= handler;
    }

    private void Apply(int percent)
    {
        if (currentPercent == percent) { return; }
        // Replace the whole palette at once so a view never sees mixed font sizes and line heights.
        Resources.MergedDictionaries[0] = Sizes(percent);
        currentPercent = percent;
    }

    private static ResourceDictionary Sizes(int percent)
    {
        ReaderTextScaleSettings.ValidatePercent(percent);
        var values = new ResourceDictionary { ["KoraTextScalePercent"] = percent };
        ReadOnlySpan<int> baselines = [10, 11, 12, 13, 14, 15, 16, 17, 18, 20, 22, 23, 24, 28, 32];
        foreach (var size in baselines)
        {
            var scaled = size * percent / (double)ReaderTextScaleSettings.DefaultPercent;
            values[$"KoraSize{size}"] = scaled;
            values[$"KoraDocumentLine{size}"] = scaled * 1.55;
        }
        values["ControlContentThemeFontSize"] = values["KoraSize14"];
        values["ToolTipContentThemeFontSize"] = values["KoraSize12"];
        return values;
    }
}

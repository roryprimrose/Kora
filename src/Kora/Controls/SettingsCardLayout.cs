using Avalonia;
using Avalonia.Controls;

namespace Kora.Controls;

internal sealed class SettingsCardLayout : IDisposable
{
    private readonly Grid grid;
    private readonly GridLength[] columns;
    private readonly GridLength[] rows;
    private readonly double columnSpacing;
    private readonly Placement[] placements;
    private bool narrow;

    internal SettingsCardLayout(Grid grid)
    {
        this.grid = grid;
        columns = grid.ColumnDefinitions.Select(column => column.Width).ToArray();
        rows = grid.RowDefinitions.Select(row => row.Height).ToArray();
        columnSpacing = grid.ColumnSpacing;
        placements = grid.Children.Select(control => new Placement(control, Grid.GetColumn(control),
            Grid.GetRow(control), Grid.GetColumnSpan(control))).ToArray();
        grid.SizeChanged += OnSizeChanged;
    }

    public void Dispose() => grid.SizeChanged -= OnSizeChanged;

    private void OnSizeChanged(object? sender, SizeChangedEventArgs args)
    {
        var stack = args.NewSize.Width < 620;
        if (stack == narrow) { return; }
        narrow = stack;
        grid.Classes.Set("narrow-settings-card", stack);
        var restoredColumns = new ColumnDefinitions();
        foreach (var width in columns) { restoredColumns.Add(new ColumnDefinition { Width = width }); }
        var restoredRows = new RowDefinitions();
        foreach (var height in rows) { restoredRows.Add(new RowDefinition { Height = height }); }
        grid.ColumnDefinitions = stack ? new("*,0,32") : restoredColumns;
        grid.RowDefinitions = stack ? new("Auto,Auto,Auto") : restoredRows;
        grid.ColumnSpacing = stack ? 12 : columnSpacing;
        foreach (var placement in placements)
        {
            Grid.SetRow(placement.Control, stack && placement.Column > 0 ? 2 : placement.Row);
            Grid.SetColumn(placement.Control, stack && placement.Column == 1 ? 0 : placement.Column);
            Grid.SetColumnSpan(placement.Control, stack
                ? placement.Column == 0 ? 3 : placement.Column == 1 ? 2 : 1
                : placement.ColumnSpan);
        }
    }

    private sealed record Placement(Control Control, int Column, int Row, int ColumnSpan);
}

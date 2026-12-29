using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Media;

namespace Kora;

internal sealed class ChatMarkdownTable : Grid
{
    internal ChatMarkdownTable(NativeTableData data, double scale)
    {
        ColumnSpacing = 16;
        Margin = new Thickness(0, 2, 0, 6);
        AutomationProperties.SetName(this, $"Table {data.Number}, {data.Headers.Length} columns, {data.Rows.Length} data rows");
        foreach (var header in data.Headers)
        {
            ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto) { MinWidth = 72 * scale, MaxWidth = 320 * scale });
        }
    }

    internal void AddCell(TextBlock cell, NativeTableData data, int row, int column)
    {
        cell.MaxWidth = ColumnDefinitions[column].MaxWidth;
        cell.TextAlignment = data.Alignments[column];
        var value = AutomationProperties.GetName(cell) ?? cell.Text;
        if (row == 0)
        {
            cell.FontWeight = FontWeight.SemiBold;
            AutomationProperties.SetName(cell, $"Column {column + 1}: {value}");
        }
        else
        {
            AutomationProperties.SetLabeledBy(cell, Children[column]);
            var header = data.Headers[column];
            AutomationProperties.SetName(cell, $"Row {row}, column {column + 1} ({(header.Length == 0 ? "empty header" : header)}): {value}");
        }
        SetRow(cell, row);
        SetColumn(cell, column);
        Children.Add(cell);
    }

    internal void Retire()
    {
        foreach (var cell in Children.OfType<TextBlock>())
        {
            cell.ClearValue(AutomationProperties.LabeledByProperty);
            AutomationProperties.SetName(cell, string.Empty);
            cell.Inlines?.Clear();
            cell.Text = string.Empty;
        }
        Children.Clear();
        AutomationProperties.SetName(this, string.Empty);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new TablePeer(this);

    private sealed class TablePeer(ChatMarkdownTable owner) : ControlAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Table;
    }
}

using System.Collections.Immutable;

using Kora.Application.Infrastructure;

namespace Kora.Application.Interaction;

public sealed class PermissionTypeChoice : ObservableObject
{
    internal PermissionTypeChoice(string label)
    {
        Label = label;
        IsSelectable = label is PermissionGrantRow.AllTypes;
    }

    public string Label { get; }
    public ImmutableArray<PermissionGrantRow> Rows { get; private set; } = [];
    public bool HasCount { get; private set; }
    public string SectionName => HasCount ? $"{Label} ({Rows.Length})" : Label;
    public bool IsExpanded
    {
        get;
        set => SetProperty(ref field, value);
    }
    public bool ShowSection
    {
        get;
        internal set => SetProperty(ref field, value);
    }
    public bool IsSelectable
    {
        get;
        internal set => SetProperty(ref field, value);
    }

    internal void SetRows(ImmutableArray<PermissionGrantRow> rows, bool show, bool loaded)
    {
        Rows = rows;
        HasCount = loaded;
        OnPropertyChanged(nameof(HasCount));
        OnPropertyChanged(nameof(Rows));
        OnPropertyChanged(nameof(SectionName));
        ShowSection = show;
        IsExpanded = !rows.IsEmpty;
    }

    public override string ToString() => Label;
}

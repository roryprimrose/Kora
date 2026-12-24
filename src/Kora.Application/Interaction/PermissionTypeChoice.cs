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
    public string? RequestHint => Label switch
    {
        "Scripts" => "Review a script before it runs.",
        "Programs" => "A script must request a program.",
        "File access" => "Script file and folder requests aren’t available yet.",
        "Skills" => "Start a skill that needs permission.",
        "Tools" => "Request an action that uses a tool.",
        "MCP servers" => "Request an action that uses an MCP server.",
        _ => null,
    };
    public bool HasRequestHint => RequestHint is not null;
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
        private set => SetProperty(ref field, value);
    } = true;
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

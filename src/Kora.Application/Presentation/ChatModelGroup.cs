using System.Globalization;
using Kora.Core.Providers;

namespace Kora.Application.Presentation;

/// <summary>
/// One service group: availability and recovery text when its models cannot be listed, default rows, then Pinned and a
/// collapsible Other section. Other stays expanded while searching or when nothing in the group is pinned.
/// </summary>
public sealed class ChatModelGroup(ProviderService service, string title, string? status, IReadOnlyList<ChatModelRow> defaults,
    IReadOnlyList<ChatModelRow> pinned, IReadOnlyList<ChatModelRow> other, bool searching, ModelPickerSections sections)
{
    public ProviderService Service { get; } = service;
    public string Title { get; } = title;
    public string? Status { get; } = status;
    public IReadOnlyList<ChatModelRow> Defaults { get; } = defaults;
    public IReadOnlyList<ChatModelRow> Pinned { get; } = pinned;
    public IReadOnlyList<ChatModelRow> Other { get; } = other;
    public IReadOnlyList<ChatModelRow> Rows => [.. Defaults, .. Pinned, .. Other];
    public bool HasPinned => Pinned.Count != 0;
    public bool CollapsibleOther => HasPinned && !searching && Other.Count != 0;
    public bool PlainOther => !CollapsibleOther;
    public string OtherTitle => "Other models (" + Other.Count.ToString(CultureInfo.InvariantCulture) + ")";

    public bool OtherExpanded
    {
        get => sections.IsExpanded(Service);
        set => sections.SetExpanded(Service, value);
    }
}

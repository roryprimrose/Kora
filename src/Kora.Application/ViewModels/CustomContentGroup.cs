namespace Kora.Application.ViewModels;

// One location's items in Settings > Custom content, such as Built-in, Kora or User.
public sealed record CustomContentGroup(string Label, IReadOnlyList<CustomContentItem> Items)
{
    public int Count => Items.Count;
    public bool IsEmpty => Items.Count == 0;
}
